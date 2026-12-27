#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Hunting;
using Melvor2MultiSkill;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>Tracks assignment progress, not a skill's unrelated XP. Recovery is advisory to the planner:
    /// release a stalled assignment temporarily, never forcibly interrupt the native action.</summary>
    internal sealed class HelperWatchdog
    {
        internal sealed class Observation
        {
            internal string Key = "";
            internal string Worker = "";
            internal string Objective = "";
            internal string Actual = "";
            internal string State = "";
            internal string Phase = "";
            internal long Produced;
            internal double? Progress;
            internal DateTime LastProgress;
            internal DateTime LastProduction;
            internal DateTime LastSeen;
            internal DateTime RetryAfter;
            internal int Recoveries;
        }

        private sealed class PersistentOverrideTracker
        {
            internal string Signature = "";
            internal DateTime SinceUtc;
            internal long BaselineProduced;
            internal long BaselineCurrencyBalance;
            internal double BaselineQuestProgress;
            internal bool Warned;
        }

        private readonly Dictionary<string, Observation> _jobs = new(StringComparer.Ordinal);
        private readonly Dictionary<string, PersistentOverrideTracker> _persistentOverrides = new(StringComparer.OrdinalIgnoreCase);
        private int _settingsKey = int.MinValue;
        private DateTime _lastSample = DateTime.MinValue;
        internal int ActiveRecoveryCount => _jobs.Count(p => p.Value.Recoveries > 0 || p.Value.RetryAfter != DateTime.MinValue);
        internal IEnumerable<Observation> Observations => _jobs.Values.OrderBy(o => o.Worker).ThenBy(o => o.Key);
        internal static string Key(string helper, FocusSupplyRequest req) =>
            $"{helper}|{req.ForSkillId}|{req.Objective}|{req.TargetItem?.Id}|{req.ContainerOutput?.Id}|{req.GearProjectItem?.Id}|{req.ActionName}";

        internal bool Allows(string worker, FocusSupplyRequest req, DateTime now) =>
            !_jobs.TryGetValue(Key(worker, req), out var old) || now >= old.RetryAfter;

        internal static double StallLimitSeconds(double unitMs, double actionMs)
        {
            // Yield rates include rarity and batch size; long native cycles are never judged by a small fixed timeout.
            double estimate = Math.Max(double.IsFinite(unitMs) ? unitMs : 0, double.IsFinite(actionMs) ? actionMs : 0);
            return Math.Max(30, Math.Min(3600, 3 * estimate / 1000));
        }

        internal bool ObserveSample(string key, string worker, string objective, bool ready,
            bool eligible, bool matching, bool finishing, long produced, double? progress,
            double expectedMs, double actionMs, string actual, string blocker, DateTime now) =>
            ObserveSampleCore(key, worker, objective, ready, eligible, matching, finishing, produced, progress,
                expectedMs, actionMs, actual, blocker, now, phaseToken: string.Empty, productionExpectedMs: 0);

        internal bool ObserveSampleCore(string key, string worker, string objective, bool ready,
            bool eligible, bool matching, bool finishing, long produced, double? progress,
            double expectedMs, double actionMs, string actual, string blocker, DateTime now,
            string phaseToken, double productionExpectedMs)
        {
            if (!_jobs.TryGetValue(key, out var sample))
            {
                _jobs[key] = sample = new Observation { Key = key, Worker = worker, Objective = objective,
                    LastProgress = now, LastProduction = now, Produced = produced, Progress = progress, Phase = phaseToken };
            }
            sample.LastSeen = now;
            sample.Actual = actual;
            if (now < sample.RetryAfter)
            {
                sample.State = "Retry cooldown";
                if (phaseToken.Length > 0) sample.Phase = phaseToken;
                return false;
            }
            if (sample.RetryAfter != DateTime.MinValue)
            {
                // A fresh attempt gets a full window, never immediately retriggers after the rest.
                sample.RetryAfter = DateTime.MinValue;
                sample.LastProgress = now;
                sample.LastProduction = now;
            }
            bool delivered = produced > sample.Produced;
            bool advanced = progress.HasValue && sample.Progress.HasValue
                && Math.Abs(progress.Value - sample.Progress.Value) > 0.001;
            bool phaseMoved = phaseToken.Length > 0 && sample.Phase.Length > 0
                && !string.Equals(phaseToken, sample.Phase, StringComparison.Ordinal);
            sample.Produced = produced;
            sample.Progress = progress;
            if (phaseToken.Length > 0) sample.Phase = phaseToken;
            else if (sample.Phase.Length > 0) sample.Phase = string.Empty;
            if (!eligible || !ready || delivered || ((matching || finishing) && (advanced || phaseMoved)))
                sample.LastProgress = now;
            if (delivered || !eligible || !ready || finishing)
                sample.LastProduction = now;
            if (delivered) sample.Recoveries = 0;
            sample.State = !eligible ? "Observe only (passive, rare, quest or manual)"
                : !ready ? "Waiting for " + blocker
                : finishing ? (phaseToken.Length > 0 ? $"Finishing native cycle ({phaseToken})" : "Finishing native cycle")
                : matching ? (phaseToken.Length > 0 ? $"Running ({phaseToken})" : "Running requested action")
                : "Ready; waiting for worker/action";
            double grace = StallLimitSeconds(expectedMs, actionMs);
            double noOutputGrace = productionExpectedMs > 0
                ? Math.Max(90, Math.Min(3600, 3.0 * productionExpectedMs / 1000.0))
                : Math.Max(90, 2 * grace);
            bool noOutput = matching && !finishing
                && (now - sample.LastProduction).TotalSeconds >= noOutputGrace;
            if (!eligible || !ready || (!noOutput && (now - sample.LastProgress).TotalSeconds < grace))
                return false;
            sample.Recoveries = Math.Min(4, sample.Recoveries + 1);
            sample.RetryAfter = now.AddSeconds(Math.Min(120, 30 * (1 << (sample.Recoveries - 1))));
            sample.State = noOutput ? "No delivered output; released for alternate helper" : "Stalled; released for alternate helper";
            return true;
        }

        internal void RefreshAssignmentWindow(string key, DateTime now)
        {
            if (_jobs.TryGetValue(key, out var old) && now >= old.RetryAfter
                && now - old.LastSeen > TimeSpan.FromSeconds(3))
            {
                // Time spent on another job (or with the game paused) is not stalled time.
                old.LastProgress = now;
                old.LastProduction = now;
            }
        }

        private static bool IsFinishingNativeCycle(StaticGameCache cache, ActionComponent? action)
        {
            if (action?.IsStarted != true) return false;
            if (action.QueueStop) return true;
            object? payload = SkillActivity.NativePayload(action);
            if (payload == null) return false;
            return (cache.PendingHuntFinish?.Animal is { } pendingHunt && ReferenceEquals(pendingHunt, payload))
                || (cache.PendingTreeFinish?.Tree is { } pendingTree && ReferenceEquals(pendingTree, payload));
        }

        internal bool Observe(AutoContext ctx, IReadOnlyDictionary<string, FocusSupplyRequest> assignments, int settingsKey, DateTime now)
        {
            if (_settingsKey != settingsKey)
            {
                _jobs.Clear();
                _settingsKey = settingsKey;
                _lastSample = DateTime.MinValue;
            }
            if (!AutomationConfigStore.AutomationRunning)
            {
                _jobs.Clear();
                if (_persistentOverrides.Count > 0)
                {
                    _persistentOverrides.Clear();
                    ModHealth.ClearWarnings("helper-stall:");
                }
                return false;
            }
            if ((now - _lastSample).TotalSeconds < 1) return false;
            _lastSample = now;
            ObservePersistentOverrides(ctx, assignments, now);
            bool changed = false;
            foreach (var (worker, req) in assignments)
            {
                if (req.TargetItem is not { } item || req.Source is not { } src || !ctx.Cache.SkillById.TryGetValue(worker, out var ent))
                    continue;
                string key = Key(worker, req);
                RefreshAssignmentWindow(key, now);
                var action = SkillAutomationEngine.ActionFor(ent);
                // Hunting marks IsTimerIndeterminate = true globally, yet runs a real TickTimer for each step.
                bool determinateTimer = action != null && (!action.IsTimerIndeterminate || action is HuntingActionComponent);
                var timer = determinateTimer ? action!.ActionTimer : null;
                string actual = Melvor2MultiSkill.SkillActivity.NativeTarget(action) ?? "Idle";
                bool matching = action?.IsStarted == true && (ReferenceEquals(Melvor2MultiSkill.SkillActivity.NativePayload(action), src.Payload)
                    || string.Equals(actual, req.ActionName, StringComparison.CurrentCultureIgnoreCase));
                bool manual = ctx.GetManualTarget(worker) is { } target && target != "AUTO" && target != "BEST_XP" && target != "BEST_GP";
                double estimate = FocusSupplyPlanner.SourceUnitMs(src);
                bool eligible = !req.IsQuestWork && !PullMath.PassiveHelperSkills.Contains(worker)
                    && !CombatFocusAutomation.CombatIdsSet.Contains(worker) && !manual
                    && src.Chance >= 0.5 && src.Weight >= 0.25 && double.IsFinite(estimate)
                    && estimate <= 1_200_000 && (timer?.WaitTime ?? 0) <= 1_200_000;
                double? progress = timer is { IsRunning: true, IsPaused: false } ? timer.Progress : null;
                bool finishing = IsFinishingNativeCycle(ctx.Cache, action);
                string blocker = req.Ready ? "" : req.DescribeBlocker(ctx);
                string phaseToken = action is HuntingActionComponent { IsStarted: true, CurrentAnimal: { } activeHunt }
                    ? $"{Melvor2MultiSkill.SkillActivity.DescribeHuntingStep(activeHunt)} ({activeHunt.Tracks}t, {activeHunt.SelectedTrap?.LocalId ?? (activeHunt.TraplessEnabled ? "trapless" : "none")})"
                    : string.Empty;
                double stepExpectedMs = estimate;
                double prodExpectedMs = 0;
                if (src.Payload is ActiveHuntingAnimal reqAnimal)
                {
                    stepExpectedMs = Math.Max(timer?.WaitTime ?? 0, FocusSupplyPlanner.HuntingMaxStepMs(reqAnimal));
                    double catchMs = FocusSupplyPlanner.HuntingCatchMs(reqAnimal);
                    // Hunting catches have geometric trap-miss tails (3-6 consecutive misses on ~42-50% traps); allow 2x cycles on top of ObserveSampleCore's 3x window so unlucky streaks still complete while frozen steps recover at 3x stepGrace.
                    prodExpectedMs = Math.Max(estimate, (2.0 * catchMs) / Math.Clamp(src.Chance, 0.01, 1.0));
                }
                else if (src.Payload is GamesByMalcs.Melvor2.Entities.Fishing.ActiveFishingRecipe reqFish && (src.Weight < 0.99 || src.Chance < 0.99))
                {
                    var (_, maxCastMs) = reqFish.Stats.Interval.Value;
                    stepExpectedMs = Math.Max(timer?.WaitTime ?? 0, Math.Max(250.0, maxCastMs));
                    // Multi-drop Fishing spots roll each species per catch; give probabilistic tables 2x expected intervals on top of ObserveSampleCore's 3x window while recovering frozen timers at stepGrace.
                    prodExpectedMs = Math.Max(estimate, 2.0 * Math.Max(stepExpectedMs, estimate));
                }
                if (ObserveSampleCore(key, worker, req.Objective, req.Ready, eligible, matching, finishing,
                    ctx.Cache.ProducedBy(worker, item), progress, stepExpectedMs, timer?.WaitTime ?? 0, actual,
                    string.IsNullOrWhiteSpace(blocker) ? "materials or requirements" : blocker, now,
                    phaseToken, prodExpectedMs))
                {
                    changed = true;
                    ctx.Cache.HelperHoldUntil.Remove(worker);
                    ctx.Cache.HelperJobs.Remove(worker);
                    AutomationConfigStore.Settings.ActiveHelperJobs.Remove(worker);
                    ctx.Cache.LastFocusPlanUtc = DateTime.MinValue;
                    Melvor2MultiSkill.ModLogger.Info($"Helper watchdog: released {worker} / {req.ActionName}; actual={actual}" + (phaseToken.Length > 0 ? $" [{phaseToken}]" : string.Empty));
                }
            }
            foreach (var pair in _jobs.Where(p => now >= p.Value.RetryAfter && now - p.Value.LastSeen > TimeSpan.FromMinutes(10)).ToArray())
                _jobs.Remove(pair.Key);
            if (_jobs.Count > 128)
                foreach (var pair in _jobs.OrderBy(p => p.Value.LastSeen).Take(_jobs.Count - 128).ToArray()) _jobs.Remove(pair.Key);
            return changed;
        }

        private void ObservePersistentOverrides(AutoContext ctx, IReadOnlyDictionary<string, FocusSupplyRequest> assignments, DateTime now)
        {
            foreach (string staleWorker in _persistentOverrides.Keys.Where(k => !assignments.ContainsKey(k)).ToArray())
            {
                _persistentOverrides.Remove(staleWorker);
                ModHealth.SetWarning("helper-stall:" + staleWorker, null);
            }
            double questProgressSum = 0;
            if (QuestFocus.Selected(ctx.Game, AutomationConfigStore.Settings.FocusQuestId) is { } selectedQuest
                && QuestFocus.CurrentTask(QuestFocus.CurrentStep(selectedQuest)) is { } activeQuestTask)
            {
                foreach (var g in activeQuestTask.ActiveGoals)
                    if (g != null) questProgressSum += g.CurrentProgress;
            }
            foreach (var (worker, req) in assignments)
            {
                // A quest can keep its pending request visible while a worker independently trains.
                // Start monitoring the assignment when its prerequisites are ready.
                if (req.IsQuestWork && !req.Ready)
                {
                    if (_persistentOverrides.Remove(worker)) ModHealth.SetWarning("helper-stall:" + worker, null);
                    continue;
                }
                long produced = req.TargetItem != null ? ctx.Cache.ProducedBy(worker, req.TargetItem)
                    : req.TargetCurrency?.LocalId == "GoldPieces" ? ctx.Cache.GoldTotal(worker) : 0;
                // Funding is a shared wallet goal. Direct skill earnings are measured separately,
                // but sold items and other legitimate GP inflow can also advance the goal.
                long wallet = req.TargetCurrency is { } currency ? ctx.GetCurrencyCount(currency) : 0;
                double qProg = req.IsQuestWork ? questProgressSum : 0;
                string sig = $"{req.ForSkillId}|{req.Objective}|{req.TargetItem?.Id}|{req.TargetCurrency?.Id}|{req.PreferredRecipeId}|{req.TargetEnemy?.Id}|{req.ActionName}";
                if (!_persistentOverrides.TryGetValue(worker, out var tracker) || !string.Equals(tracker.Signature, sig, StringComparison.Ordinal))
                {
                    _persistentOverrides[worker] = new PersistentOverrideTracker
                    {
                        Signature = sig,
                        SinceUtc = now,
                        BaselineProduced = produced,
                        BaselineCurrencyBalance = wallet,
                        BaselineQuestProgress = qProg
                    };
                    ModHealth.SetWarning("helper-stall:" + worker, null);
                    continue;
                }
                if (produced > tracker.BaselineProduced || wallet > tracker.BaselineCurrencyBalance
                    || qProg > tracker.BaselineQuestProgress + 0.0001)
                {
                    tracker.SinceUtc = now;
                    tracker.BaselineProduced = produced;
                    tracker.BaselineCurrencyBalance = wallet;
                    tracker.BaselineQuestProgress = qProg;
                    if (tracker.Warned)
                    {
                        tracker.Warned = false;
                        ModHealth.SetWarning("helper-stall:" + worker, null);
                    }
                    continue;
                }
                double stalledMin = (now - tracker.SinceUtc).TotalMinutes;
                if (stalledMin >= 30.0)
                {
                    string shortWorker = worker.StartsWith("MelvorBase:", StringComparison.Ordinal) ? worker["MelvorBase:".Length..] : worker;
                    string targetLabel = !string.IsNullOrWhiteSpace(req.ActionName) ? req.ActionName : req.Requirements;
                    string blocker = req.Ready ? req.Objective : req.DescribeBlocker(ctx);
                    string msg = $"Helper override stalled >=30m: {shortWorker} -> {targetLabel} ({blocker})";
                    ModHealth.SetWarning("helper-stall:" + worker, msg);
                    if (!tracker.Warned)
                    {
                        tracker.Warned = true;
                        Melvor2MultiSkill.ModLogger.Warn($"Self-check: {msg}");
                    }
                }
            }
        }

        internal void Clear()
        {
            _jobs.Clear();
            _persistentOverrides.Clear();
            ModHealth.ClearWarnings("helper-stall:");
            _settingsKey = int.MinValue;
            _lastSample = DateTime.MinValue;
        }
    }
}
