#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using HarmonyLib;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// Keeps the mod running after a game update. Each game hook is installed on its own and recorded; a hook that can't
    /// be found or installed turns off only the feature it serves. Repeatedly failing skills escalate backoff
    /// (10 min -> 30 min -> 2 h) and can trigger an optional global safe stop. Also detects other mods patching the same targets.
    /// </summary>
    internal static class ModHealth
    {
        internal sealed record Feature(string Name, bool Ok, string Detail);
        internal sealed record HarmonyOverlap(string TargetName, string Owners);

        internal static readonly TimeSpan[] BackoffSteps =
        {
            TimeSpan.FromMinutes(10),
            TimeSpan.FromMinutes(30),
            TimeSpan.FromHours(2)
        };

        private static readonly List<Feature> Features = new();
        private static readonly List<(MethodBase Target, string TargetName)> PatchedTargets = new();
        private static readonly List<HarmonyOverlap> Overlaps = new();
        private static readonly Dictionary<string, (int Count, DateTime First, string Last)> Failures = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, (DateTime Until, string Reason, int Strikes)> Suspended = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> SuspensionStrikes = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> CleanPassesAfterResume = new(StringComparer.OrdinalIgnoreCase);
        private static readonly List<DateTime> RecentSuspensionTimes = new();
        private const int FailureLimit = 5;
        private const int SafeStopModuleThreshold = 3;
        private static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan SafeStopWindow = TimeSpan.FromMinutes(10);

        internal static IReadOnlyList<Feature> All => Features;
        internal static IEnumerable<Feature> Broken => Features.Where(f => !f.Ok);
        internal static IReadOnlyList<HarmonyOverlap> OverlapsFound => Overlaps;
        internal static string? GlobalSafeStopReason { get; private set; }
        internal static Action<string>? GlobalSafeStopHandler { get; set; }

        private static readonly object WarningGate = new();
        private static readonly Dictionary<string, string> ActiveWarnings = new(StringComparer.OrdinalIgnoreCase);

        internal static IReadOnlyList<string> Warnings
        {
            get { lock (WarningGate) return ActiveWarnings.Values.OrderBy(v => v, StringComparer.Ordinal).ToArray(); }
        }

        internal static void SetWarning(string key, string? message)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            lock (WarningGate)
            {
                if (string.IsNullOrWhiteSpace(message))
                    ActiveWarnings.Remove(key);
                else
                    ActiveWarnings[key] = message;
            }
        }

        internal static void ClearWarnings(string? prefix = null)
        {
            lock (WarningGate)
            {
                if (string.IsNullOrEmpty(prefix))
                {
                    ActiveWarnings.Clear();
                    return;
                }
                foreach (string key in ActiveWarnings.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray())
                    ActiveWarnings.Remove(key);
            }
        }

        /// <summary>Maps common runtime/mod exceptions into plain-English guidance with a suggested next step.</summary>
        internal static string ExplainException(string context, Exception ex)
        {
            var inner = ex.GetBaseException();
            string label = string.IsNullOrWhiteSpace(context) ? "automation" : context;
            if (inner is MissingMethodException or MissingFieldException or MissingMemberException
                or TypeLoadException or EntryPointNotFoundException)
            {
                return $"Game updated: {label} paused until the mod is updated (see Settings > Mod health).";
            }
            if (inner is JsonException)
                return $"Settings file issue in {label}: check Melvor2Mods JSON or corrupt backup.";
            if (inner is IOException or UnauthorizedAccessException)
                return $"File access issue in {label}: check folder permissions or another app using the file.";
            if (inner is NullReferenceException && ModVersion.ReducedSafeMode)
                return $"Game build mismatch in {label}: running in safe mode until updated.";
            return $"{inner.GetType().Name} in {label}: check mod.log or Copy diagnostics.";
        }

        internal static string FormatDuration(TimeSpan span)
        {
            if (span.TotalHours >= 1)
                return Math.Abs(span.TotalHours - Math.Round(span.TotalHours)) < 0.05
                    ? $"{span.TotalHours:F0} h"
                    : $"{span.TotalMinutes:F0} min";
            return $"{Math.Max(1, Math.Round(span.TotalMinutes)):F0} min";
        }

        internal static void Record(string name, bool ok, string detail = "")
        {
            Features.RemoveAll(f => f.Name == name);
            Features.Add(new Feature(name, ok, detail));
            if (!ok) Melvor2MultiSkill.ModLogger.Error($"Mod health: {name} is off · {detail}");
        }

        /// <summary>Installs one Harmony hook; a missing target or a failed patch only disables <paramref name="feature"/>.</summary>
        internal static bool TryPatch(Harmony harmony, string feature, MethodBase? target, MethodInfo? prefix = null,
            MethodInfo? postfix = null, MethodInfo? finalizer = null, string? targetName = null)
        {
            string name = targetName ?? (target == null ? "?" : $"{target.DeclaringType?.Name}.{target.Name}");
            if (target == null)
            {
                Record(feature, false, $"game method {name} not found (game updated?)");
                return false;
            }
            try
            {
                harmony.Patch(target, prefix: prefix == null ? null : new HarmonyMethod(prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(postfix),
                    finalizer: finalizer == null ? null : new HarmonyMethod(finalizer));
                PatchedTargets.RemoveAll(t => ReferenceEquals(t.Target, target));
                PatchedTargets.Add((target, name));
                Melvor2MultiSkill.ModLogger.Info($"Patched {name}");
                if (!Features.Any(f => f.Name == feature && !f.Ok)) Record(feature, true, name);
                return true;
            }
            catch (Exception ex)
            {
                Record(feature, false, $"{name}: {ExplainException(feature, ex)} ({ex.Message})");
                return false;
            }
        }

        /// <summary>Inspects every patched game target via <see cref="Harmony.GetPatchInfo"/> for other mods' patches.</summary>
        internal static IReadOnlyList<HarmonyOverlap> DetectHarmonyOverlaps(string ownHarmonyId,
            IEnumerable<(MethodBase Target, string TargetName)>? extraTargets = null)
        {
            Overlaps.Clear();
            var checkedSet = new HashSet<MethodBase>();
            var allTargets = extraTargets == null ? PatchedTargets : PatchedTargets.Concat(extraTargets);
            foreach (var (target, targetName) in allTargets)
            {
                if (target == null || !checkedSet.Add(target)) continue;
                try
                {
                    var info = Harmony.GetPatchInfo(target);
                    if (info == null) continue;
                    var others = info.Owners
                        .Where(owner => !string.IsNullOrEmpty(owner) && !string.Equals(owner, ownHarmonyId, StringComparison.OrdinalIgnoreCase))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(owner => owner, StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    if (others.Length == 0) continue;
                    string ownerText = string.Join(", ", others);
                    Overlaps.Add(new HarmonyOverlap(targetName, ownerText));
                    Melvor2MultiSkill.ModLogger.Info($"Mod health: Harmony overlap on {targetName} with {ownerText}");
                }
                catch
                {
                    // Ignore inspection errors cleanly on synthetic test targets
                }
            }
            if (Overlaps.Count > 0)
            {
                ModNotifications.Post(NoticeLevel.Warning,
                    $"Other mod Harmony patches share {Overlaps.Count} hook(s); see Settings > Mod health.");
            }
            return Overlaps;
        }

        internal static string? SuspendedReason(string id, string name, DateTime now)
        {
            if (!Suspended.TryGetValue(id, out var entry)) return null;
            if (now < entry.Until) return entry.Reason;
            Suspended.Remove(id);
            Failures.Remove(id);
            CleanPassesAfterResume[id] = 0;
            Features.RemoveAll(f => f.Name == $"{name} automation");
            Melvor2MultiSkill.ModLogger.Info($"Mod health: {name} automation resumed");
            return null;
        }

        internal static bool IsOk(string name) => !Features.Any(f => f.Name == name && !f.Ok);

        internal static DateTime CooldownUntil(string id) => Suspended.TryGetValue(id, out var entry) ? entry.Until : DateTime.MinValue;

        internal static int CurrentStrikes(string id) => SuspensionStrikes.GetValueOrDefault(id);

        internal static void Success(string id)
        {
            Failures.Remove(id);
            if (!SuspensionStrikes.ContainsKey(id)) return;
            int passes = CleanPassesAfterResume.GetValueOrDefault(id) + 1;
            if (passes >= 12)
            {
                CleanPassesAfterResume.Remove(id);
                SuspensionStrikes.Remove(id);
            }
            else
            {
                CleanPassesAfterResume[id] = passes;
            }
        }

        internal static void ResetRuntimeState()
        {
            Failures.Clear();
            Suspended.Clear();
            SuspensionStrikes.Clear();
            CleanPassesAfterResume.Clear();
            RecentSuspensionTimes.Clear();
            GlobalSafeStopReason = null;
            ClearWarnings();
            Features.RemoveAll(f => f.Name == "Safe stop" || f.Name.EndsWith(" automation", StringComparison.Ordinal));
        }

        /// <summary>
        /// Counts failures; after 5 in 2 min pauses that module with escalating backoff (10m -> 30m -> 2h),
        /// posts a plain-English notice on repeated suspensions, and optionally triggers global safe stop if multiple fail together.
        /// </summary>
        internal static bool Failure(string id, string name, Exception ex, DateTime now)
        {
            if (!Failures.TryGetValue(id, out var entry) || now - entry.First > FailureWindow)
                entry = (0, now, "");
            entry = (entry.Count + 1, entry.First, ExplainException(name, ex));
            Failures[id] = entry;
            if (entry.Count < FailureLimit) return false;

            int strikes = SuspensionStrikes.GetValueOrDefault(id) + 1;
            SuspensionStrikes[id] = strikes;
            CleanPassesAfterResume.Remove(id);
            TimeSpan duration = BackoffSteps[Math.Clamp(strikes - 1, 0, BackoffSteps.Length - 1)];
            string reason = $"paused for {FormatDuration(duration)} after {entry.Count} errors ({entry.Last})";
            Suspended[id] = (now + duration, reason, strikes);
            Record($"{name} automation", false, reason);
            Failures.Remove(id);

            if (strikes >= 2)
            {
                ModNotifications.Post(NoticeLevel.Warning,
                    $"{name} suspended {strikes}x ({FormatDuration(duration)} backoff): {entry.Last}");
            }

            RecentSuspensionTimes.RemoveAll(t => now - t > SafeStopWindow);
            RecentSuspensionTimes.Add(now);
            if (AutomationConfigStore.Settings.PauseAutomationOnRepeatedErrors
                && (Suspended.Count >= SafeStopModuleThreshold || RecentSuspensionTimes.Count >= SafeStopModuleThreshold)
                && GlobalSafeStopReason == null)
            {
                string stopReason = $"Safe stop: {Math.Max(Suspended.Count, RecentSuspensionTimes.Count)} module errors/suspensions; automation paused.";
                GlobalSafeStopReason = stopReason;
                Record("Safe stop", false, stopReason);
                ModNotifications.Post(NoticeLevel.Error, stopReason);
                Melvor2MultiSkill.ModLogger.Error(stopReason);
                GlobalSafeStopHandler?.Invoke(stopReason);
            }
            return true;
        }

        /// <summary>every health detail the Mod health panel no longer shows, for Copy diagnostics.</summary>
        internal static string DescribeForDiagnostics()
        {
            var build = All.FirstOrDefault(f => f.Name == "Game build");
            var lines = new List<string> { "Mod health: " + Summary() + (build != null ? $" · {build.Detail}" : "") };
            foreach (var feature in Broken) lines.Add($"  Off: {feature.Name}: {feature.Detail}");
            foreach (string warning in Warnings) lines.Add("  Warning: " + warning);
            lines.Add(OverlapsFound.Count == 0 ? "  No Harmony overlaps" : $"  {OverlapsFound.Count} Harmony overlap(s)");
            if (!string.IsNullOrEmpty(GlobalSafeStopReason)) lines.Add("  Stopped: " + GlobalSafeStopReason);
            foreach (var warning in new[] { AutomationConfigStore.ConfigLoadWarning, AutomationConfigStore.ConfigSaveWarning,
                Melvor2MultiSkill.ModController.ConfigLoadWarning, Melvor2MultiSkill.ModController.ConfigSaveWarning })
                if (!string.IsNullOrWhiteSpace(warning)) lines.Add("  Config: " + warning);
            return string.Join("\n", lines);
        }

        internal static string Summary()
        {
            int total = Features.Count, broken = Features.Count(f => !f.Ok);
            if (total == 0) return "Checking…";
            string core = broken == 0 ? $"All {total} game hooks working" : $"{broken} of {total} features off";
            if (Overlaps.Count > 0) core += $" · {Overlaps.Count} mod overlap(s)";
            return core;
        }
    }
}
