#nullable enable
using System;
using System.Diagnostics;
using System.Linq;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// Lightweight long-session health log: pass timing, planner rebuilds, action switches and memory.
    /// Writes one summary line every ten minutes and a rate-limited line for unusually slow passes.
    /// Allocation-free on the hot path.
    /// </summary>
    internal static class PerfMonitor
    {
        internal const double SlowPassMs = 8.0;
        private const double VerySlowPassMs = 40.0;
        private static readonly TimeSpan ReportEvery = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan SlowLogEvery = TimeSpan.FromMinutes(1);

        private static DateTime _windowStart = DateTime.UtcNow;
        private static DateTime _lastSlowLog = DateTime.MinValue;
        private static long _passes;
        private static long _slowPasses;
        private static double _totalMs;
        private static double _maxMs;
        private static long _hudPasses;
        private static double _hudTotalMs;
        private static double _hudMaxMs;
        private static long _plans;
        private static long _lastSwitches;
        private static long _startHeap = -1;
        // native memory and Godot object counts, so a slow climb towards an out-of-memory crash can be attributed.
        private static long _startPrivate = -1;
        private static double _startNodes = -1;
        private static bool _engineMonitors;
        private static long _lastPrivate = -1;
        private static double _lastNodes = -1;
        private static DateTime _lastMemoryWarning = DateTime.MinValue;
        private static int _overReports;
        /// <summary>growth since the first report that is logged as a warning (once an hour at most).</summary>
        internal const long MemoryGrowthWarningBytes = 1536L * 1024 * 1024;
        internal const double NodeGrowthWarning = 5000;

        private const int MaxMarks = 64;
        private static readonly string[] MarkNames = new string[MaxMarks];
        private static readonly long[] MarkTimes = new long[MaxMarks];
        private static int _markCount;
        private static long _traceStart;

        internal static long PlanRebuilds => _plans;

        // Measure actual main-loop frame gaps, not just the time spent in the automation timer.
        // Stopwatch counters are allocation-free; only a rare severe gap formats a diagnostic.
        private static long _lastFrame;
        private static long _frames, _frames50, _frames100, _frames1000;
        private static double _frameTotalMs, _frameMaxMs, _frameWorkMs, _frameModMaxMs;
        private static long _lastFrameLog;
        private static long _lastLocalSave;
        private static int _frameGc0, _frameGc1, _frameGc2;

        internal static void RecordAuxiliaryWork(long started) => _frameWorkMs += Elapsed(started);

        internal static void RecordLocalSave() =>
            System.Threading.Interlocked.Exchange(ref _lastLocalSave, Stopwatch.GetTimestamp());

        internal static void ObserveFrame(bool active)
        {
            long timestamp = Stopwatch.GetTimestamp();
            if (!active)
            {
                _lastFrame = 0;
                _frameWorkMs = 0;
                return;
            }
            int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
            if (_lastFrame != 0)
            {
                double elapsed = (timestamp - _lastFrame) * 1000.0 / Stopwatch.Frequency;
                if (elapsed > 0)
                {
                    _frames++;
                    _frameTotalMs += elapsed;
                    _frameMaxMs = Math.Max(_frameMaxMs, elapsed);
                    _frameModMaxMs = Math.Max(_frameModMaxMs, _frameWorkMs);
                    if (elapsed >= 50) _frames50++;
                    if (elapsed >= 100) _frames100++;
                    if (elapsed >= 1000) _frames1000++;
                    if (elapsed >= 100 && (timestamp - _lastFrameLog) / (double)Stopwatch.Frequency >= 30.0)
                    {
                        _lastFrameLog = timestamp;
                        long localSave = System.Threading.Interlocked.Read(ref _lastLocalSave);
                        string saveNote = localSave > _lastFrame && localSave <= timestamp ? "; local save completed during gap" : "";
                        Melvor2MultiSkill.ModLogger.Info($"Frame gap: {elapsed:F1}ms; measured mod callbacks {_frameWorkMs:F1}ms; GC delta {gc0 - _frameGc0}/{gc1 - _frameGc1}/{gc2 - _frameGc2}{saveNote} (includes native/game/OS time; not a cause attribution)");
                    }
                }
            }
            _lastFrame = timestamp;
            _frameWorkMs = 0;
            _frameGc0 = gc0; _frameGc1 = gc1; _frameGc2 = gc2;
        }

        internal static string DescribeFrames() => _frames == 0 ? " frames=no samples"
            : $" frames={_frames} frameAvg={_frameTotalMs / _frames:F2}ms frameMax={_frameMaxMs:F1}ms frame50+={_frames50} frame100+={_frames100} frame1000+={_frames1000} modFrameMax={_frameModMaxMs:F1}ms";

        /// <summary>Records the end of a named step in the current automation pass. Allocation-free.</summary>
        internal static void Mark(string stage)
        {
            if (_markCount >= MaxMarks) return;
            long prev = _markCount > 0 ? MarkTimes[_markCount - 1] : _traceStart;
            long nowTs = Stopwatch.GetTimestamp();
            MarkNames[_markCount] = stage;
            MarkTimes[_markCount++] = nowTs;
            if (prev > 0)
            {
                double stepMs = (nowTs - prev) * 1000.0 / Stopwatch.Frequency;
                if (stepMs >= ModWatchdog.ModuleSpikeMs)
                    ModWatchdog.RecordStageTiming(stage, stepMs, ModClock.UtcNow);
            }
        }

        private static string DescribeSlowPass()
        {
            var totals = new System.Collections.Generic.Dictionary<string, double>(StringComparer.Ordinal);
            long previous = _traceStart;
            for (int i = 0; i < _markCount; i++)
            {
                double ms = (MarkTimes[i] - previous) * 1000.0 / Stopwatch.Frequency;
                previous = MarkTimes[i];
                totals.TryGetValue(MarkNames[i], out double sofar); totals[MarkNames[i]] = sofar + ms;
            }
            double rest = (Stopwatch.GetTimestamp() - previous) * 1000.0 / Stopwatch.Frequency;
            if (rest > 0.5) totals["after last step"] = rest;
            return string.Join(", ", System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(totals, pair => pair.Value), 8)
                .Select(pair => $"{pair.Key} {pair.Value:F1}"));
        }

        internal static void CountPlanRebuild() => _plans++;

        private static long _equipChanges;
        private static DateTime _lastEquipLog = DateTime.MinValue;

        private static int _equipDetails;
        private const int MaxEquipDetails = 20;

        /// <summary>The automation step running now (last stage mark), or "game" outside an automation pass.</summary>
        internal static string CurrentStage => _markCount > 0 ? MarkNames[_markCount - 1] ?? "game" : "game";

        /// <summary>
        /// Counts combat equipment changes. The first 20 per 10-minute period are logged with slot, old and new item and
        /// the automation step that made them; after that only the count, at most every 10 s, so churn can't flood the log.
        /// </summary>
        internal static void CountEquipChange(string status, string? detail = null)
        {
            _equipChanges++;
            if (detail != null && _equipDetails < MaxEquipDetails)
            {
                _equipDetails++;
                Melvor2MultiSkill.ModLogger.Info($"Combat equip: {detail} · by {CurrentStage} (mod status: {status})");
                return;
            }
            var now = DateTime.UtcNow;
            if (now - _lastEquipLog < TimeSpan.FromSeconds(10)) return;
            _lastEquipLog = now;
            Melvor2MultiSkill.ModLogger.Info($"Combat equipment changed (mod status: {status}); {_equipChanges} changes this period");
        }

        internal static long Start() => Stopwatch.GetTimestamp();

        internal static long StartAutomationPass()
        {
            _markCount = 0;
            _traceStart = Stopwatch.GetTimestamp();
            return _traceStart;
        }

        internal static double Elapsed(long started) =>
            (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;

        internal static void EndAutomationPass(long started, long switchCount)
        {
            double ms = Elapsed(started);
            _frameWorkMs += ms;
            _passes++;
            _totalMs += ms;
            if (ms > _maxMs) _maxMs = ms;
            if (ms >= SlowPassMs) _slowPasses++;
            var now = DateTime.UtcNow;
            if (ms >= VerySlowPassMs && now - _lastSlowLog >= SlowLogEvery)
            {
                _lastSlowLog = now;
                Melvor2MultiSkill.ModLogger.Info($"Perf: slow automation pass {ms:F1} ms · {DescribeSlowPass()} (ms by step); "
                    + $"gc {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}");
            }
            MaybeReport(now, switchCount);
        }

        internal static void EndHudPass(long started)
        {
            double ms = Elapsed(started);
            _engineMonitors = true; // only ever called from the Godot main loop
            _frameWorkMs += ms;
            _hudPasses++;
            _hudTotalMs += ms;
            if (ms > _hudMaxMs) _hudMaxMs = ms;
        }

        /// <summary>Process private bytes, handles and threads, plus Godot's object, node, orphan-node, resource and texture
        /// counters (only inside the game loop). Called once per 10-minute report; never throws.</summary>
        internal static string DescribeNativeMemory()
        {
            var text = new System.Text.StringBuilder();
            try
            {
                using var process = Process.GetCurrentProcess();
                long privateBytes = process.PrivateMemorySize64;
                if (_startPrivate < 0) _startPrivate = privateBytes;
                _lastPrivate = privateBytes;
                text.Append($" private={privateBytes / 1048576.0:F0}MB (first {_startPrivate / 1048576.0:F0}MB) handles={process.HandleCount} threads={process.Threads.Count}");
            }
            catch { }
            if (!_engineMonitors) return text.ToString();
            try
            {
                double nodes = Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectNodeCount);
                if (_startNodes < 0) _startNodes = nodes;
                _lastNodes = nodes;
                text.Append($" objects={Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectCount):F0}"
                    + $" nodes={nodes:F0} (first {_startNodes:F0})"
                    + $" orphans={Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectOrphanNodeCount):F0}"
                    + $" resources={Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectResourceCount):F0}"
                    + $" texMem={Godot.Performance.GetMonitor(Godot.Performance.Monitor.RenderTextureMemUsed) / 1048576.0:F0}MB"
                    + $" vidMem={Godot.Performance.GetMonitor(Godot.Performance.Monitor.RenderVideoMemUsed) / 1048576.0:F0}MB");
            }
            catch { }
            return text.ToString();
        }

        /// <summary>the game twice closed by itself after 10-12 hours with no error. If process memory or the Godot
        /// node count keeps climbing during a session, say so in mod.log and Mod health while the game is still running.</summary>
        internal static string? CheckMemoryGrowth(DateTime now)
        {
            long privateGrowth = _startPrivate >= 0 && _lastPrivate >= 0 ? _lastPrivate - _startPrivate : 0;
            double nodeGrowth = _startNodes >= 0 && _lastNodes >= 0 ? _lastNodes - _startNodes : 0;
            bool over = privateGrowth >= MemoryGrowthWarningBytes || nodeGrowth >= NodeGrowthWarning;
            // only growth that lasts two reports in a row (20 min) counts; open menus briefly add thousands of
            // nodes (live: 11.6k -> 15.7k -> 11.7k), which is not a leak.
            _overReports = over ? _overReports + 1 : 0;
            string? warning = _overReports >= 2
                ? $"Memory growing: private {_startPrivate / 1048576.0:F0} -> {_lastPrivate / 1048576.0:F0} MB, nodes {_startNodes:F0} -> {_lastNodes:F0} since the first report"
                : null;
            ModHealth.SetWarning("perf:memory-growth", warning);
            if (warning != null && now - _lastMemoryWarning >= TimeSpan.FromHours(1))
            {
                _lastMemoryWarning = now;
                Melvor2MultiSkill.ModLogger.Warn("Self-check: " + warning);
            }
            return warning;
        }

        internal const int EquipChangeWarningThreshold = 20;
        internal const long SwitchWarningThreshold = 30;

        private static void MaybeReport(DateTime now, long switchCount)
        {
            if (now - _windowStart < ReportEvery) return;
            long heap = GC.GetTotalMemory(false);
            if (_startHeap < 0) _startHeap = heap;
            double avg = _passes == 0 ? 0 : _totalMs / _passes;
            double hudAvg = _hudPasses == 0 ? 0 : _hudTotalMs / _hudPasses;
            long windowSwitches = Math.Max(0, switchCount - _lastSwitches);
            bool equipThrash = _equipChanges > EquipChangeWarningThreshold;
            bool switchThrash = windowSwitches > SwitchWarningThreshold;
            ModHealth.SetWarning("perf:equip-thrash", equipThrash
                ? $"Gear swap thrash: {_equipChanges} combat equipment swaps in last 10m" : null);
            ModHealth.SetWarning("perf:switch-thrash", switchThrash
                ? $"Action switch thrash: {windowSwitches} action switches in last 10m" : null);
            if (equipThrash || switchThrash)
                Melvor2MultiSkill.ModLogger.Warn($"Self-check (10m): equipChanges={_equipChanges}, switches={windowSwitches}");
            Melvor2MultiSkill.ModLogger.Info(
                $"Perf {(now - _windowStart).TotalMinutes:F0}m: passes={_passes} avg={avg:F2}ms max={_maxMs:F1}ms " +
                $"slow(>={SlowPassMs:F0}ms)={_slowPasses} hud avg={hudAvg:F2}ms max={_hudMaxMs:F1}ms " +
                $"plans={_plans} switches={windowSwitches} equipChanges={_equipChanges} " +
                $"heap={heap / 1048576.0:F1}MB (first report {_startHeap / 1048576.0:F1}MB) " +
                $"process={Environment.WorkingSet / 1048576.0:F0}MB gc={GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}"
                + DescribeNativeMemory() + DescribeFrames());
            CheckMemoryGrowth(now);
            _windowStart = now;
            _passes = _slowPasses = _hudPasses = _plans = _equipChanges = 0;
            _equipDetails = 0;
            _totalMs = _maxMs = _hudTotalMs = _hudMaxMs = 0;
            _lastSwitches = switchCount;
            _frames = _frames50 = _frames100 = _frames1000 = 0;
            _frameTotalMs = _frameMaxMs = _frameModMaxMs = 0;
        }
    }
}
