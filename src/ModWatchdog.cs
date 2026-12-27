#nullable enable
using System;
using System.Collections.Generic;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// Monitors automation liveness (tick heartbeat gaps), repeated step latency spikes,
    /// and ties into <see cref="SkillStallDetector"/> for zero-progress skill alerts.
    /// </summary>
    internal static class ModWatchdog
    {
        internal const double HeartbeatWarnSeconds = 15.0;
        internal const double ModuleSpikeMs = 25.0;
        private const int SpikeCountThreshold = 3;
        private static readonly TimeSpan SpikeWindow = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan SpikeNoticeCooldown = TimeSpan.FromMinutes(5);

        private static DateTime _lastActiveTickUtc = DateTime.MinValue;
        private static DateTime _lastHeartbeatAlertUtc = DateTime.MinValue;
        private static readonly Dictionary<string, (int Count, DateTime WindowStart, DateTime LastAlert)> StageSpikes =
            new(StringComparer.OrdinalIgnoreCase);

        internal static string? LastHeartbeatAlert { get; private set; }
        internal static string? LastModuleSpikeAlert { get; private set; }
        internal static int HeartbeatGapCount { get; private set; }
        internal static int RepeatedSpikeAlerts { get; private set; }

        internal static void RecordTick(DateTime nowUtc, bool automationRunning, bool gamePaused)
        {
            if (!automationRunning || gamePaused)
            {
                _lastActiveTickUtc = DateTime.MinValue;
                return;
            }
            if (_lastActiveTickUtc != DateTime.MinValue)
            {
                double gap = (nowUtc - _lastActiveTickUtc).TotalSeconds;
                if (gap >= HeartbeatWarnSeconds && (nowUtc - _lastHeartbeatAlertUtc).TotalSeconds >= 60.0)
                {
                    _lastHeartbeatAlertUtc = nowUtc;
                    HeartbeatGapCount++;
                    LastHeartbeatAlert = $"Automation paused/stalled for {gap:F0}s";
                    ModNotifications.Post(NoticeLevel.Warning, $"Watchdog: {LastHeartbeatAlert}.");
                    Melvor2MultiSkill.ModLogger.Info($"Watchdog heartbeat gap: {gap:F1}s");
                }
            }
            _lastActiveTickUtc = nowUtc;
        }

        internal static void CheckExternalHeartbeat(DateTime nowUtc, bool automationRunning, bool gamePaused)
        {
            if (!automationRunning || gamePaused || _lastActiveTickUtc == DateTime.MinValue) return;
            double gap = (nowUtc - _lastActiveTickUtc).TotalSeconds;
            if (gap >= HeartbeatWarnSeconds && (nowUtc - _lastHeartbeatAlertUtc).TotalSeconds >= 60.0)
            {
                _lastHeartbeatAlertUtc = nowUtc;
                HeartbeatGapCount++;
                LastHeartbeatAlert = $"No automation tick for {gap:F0}s while active";
                ModNotifications.Post(NoticeLevel.Warning, $"Watchdog: {LastHeartbeatAlert}.");
                Melvor2MultiSkill.ModLogger.Info($"Watchdog heartbeat stalled: {gap:F1}s without TickSlice");
            }
        }

        internal static void RecordStageTiming(string stage, double ms, DateTime nowUtc)
        {
            if (ms < ModuleSpikeMs || string.IsNullOrEmpty(stage)) return;
            if (!StageSpikes.TryGetValue(stage, out var state) || nowUtc - state.WindowStart > SpikeWindow)
                state = (0, nowUtc, state.LastAlert);
            int nextCount = state.Count + 1;
            var lastAlert = state.LastAlert;
            if (nextCount >= SpikeCountThreshold && nowUtc - state.LastAlert >= SpikeNoticeCooldown)
            {
                lastAlert = nowUtc;
                RepeatedSpikeAlerts++;
                LastModuleSpikeAlert = $"{stage} took {ms:F1} ms ({nextCount}x in 2m)";
                ModNotifications.Post(NoticeLevel.Warning, $"Watchdog perf spike: {LastModuleSpikeAlert}.");
                Melvor2MultiSkill.ModLogger.Info($"Watchdog perf spike: {LastModuleSpikeAlert}");
            }
            StageSpikes[stage] = (nextCount, state.WindowStart, lastAlert);
        }

        internal static void ResetSessionState()
        {
            _lastActiveTickUtc = DateTime.MinValue;
            _lastHeartbeatAlertUtc = DateTime.MinValue;
            StageSpikes.Clear();
            LastHeartbeatAlert = null;
            LastModuleSpikeAlert = null;
            HeartbeatGapCount = 0;
            RepeatedSpikeAlerts = 0;
        }

        internal static string Describe(StaticGameCache? cache)
        {
            int stalledCount = 0;
            if (cache?.StallTrackers is { } trackers)
            {
                foreach (var tracker in trackers.Values)
                    if (tracker.IsStalled) stalledCount++;
            }
            if (LastHeartbeatAlert == null && LastModuleSpikeAlert == null && stalledCount == 0)
                return "Watchdog · OK";

            var parts = new List<string>(3);
            if (stalledCount > 0) parts.Add($"{stalledCount} stalled skill(s)");
            if (LastModuleSpikeAlert != null) parts.Add(LastModuleSpikeAlert);
            if (LastHeartbeatAlert != null) parts.Add(LastHeartbeatAlert);
            return "Watchdog · " + string.Join(" · ", parts);
        }
    }
}
