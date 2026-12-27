#nullable enable
using System;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Entities.Astrology;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Entities.Woodcutting;

namespace Melvor2MultiSkill
{
    internal enum SkillActivityKind
    {
        Idle, Manual, Paused, Training, Pinned, Experience, Profit, Mastery, Upkeep, Helping, Finishing, Waiting, Error, Transition
    }

    internal readonly record struct SkillActivityLine(SkillActivityKind Kind, string State, string Detail, string Assignment);

    internal static class SkillActivity
    {
        internal static object? NativePayload(ActionComponent? action) => action switch
        {
            WoodcuttingActionComponent woodcutting => woodcutting.CuttingTree,
            MiningActionComponent mining => mining.CurrentRock,
            FishingActionComponent fishing => fishing.CurrentRecipe,
            HuntingActionComponent hunting => hunting.CurrentAnimal,
            ThievingActionComponent thieving => thieving.CurrentRecipe,
            AgilityActionComponent agility => agility.CurrentCourse,
            AstrologyActionComponent astrology => astrology.StudiedConstellation,
            CombatActionComponent combat => combat.Enemy.Enemy,
            ArtisanActionComponent artisan => artisan.CreatingRecipe,
            CookingActionComponent cooking => cooking.CreatingRecipe,
            FiremakingActionComponent fire => fire.CreatingRecipe,
            HerbloreActionComponent herbs => herbs.CreatingRecipe,
            _ => null
        };

        internal static string? NativeTarget(ActionComponent? action) => (action switch
            {
                WoodcuttingActionComponent woodcutting => woodcutting.CuttingTree?.Recipe.DisplayName?.Text,
                MiningActionComponent mining => mining.CurrentRock?.Recipe.DisplayName?.Text,
                FishingActionComponent fishing => fishing.CurrentRecipe?.Recipe.DisplayName?.Text ?? fishing.CurrentLocation?.Location.DisplayName?.Text,
                HuntingActionComponent hunting => hunting.CurrentAnimal?.Animal.DisplayName?.Text,
                ThievingActionComponent thieving => thieving.CurrentRecipe?.Recipe.DisplayName?.Text,
                AgilityActionComponent agility => agility.CurrentCourse?.Course.DisplayName?.Text,
                AstrologyActionComponent astrology => astrology.StudiedConstellation?.Constellation.DisplayName?.Text,
                CombatActionComponent combat => combat.Enemy.Enemy?.DisplayName?.Text,
                ArtisanActionComponent artisan => artisan.CreatingRecipe?.Recipe.DisplayName?.Text,
                CookingActionComponent cooking => cooking.CreatingRecipe?.Recipe.DisplayName?.Text,
                FiremakingActionComponent fire => fire.CreatingRecipe?.Recipe.DisplayName?.Text,
                HerbloreActionComponent herbs => herbs.CreatingRecipe?.Recipe.DisplayName?.Text,
                _ => null
            }) ?? action?.CurrentDescription?.DisplayName?.Text;

        internal static string DescribeHuntingStep(ActiveHuntingAnimal hunt)
        {
            int trapPct = 0;
            try { trapPct = (int)Math.Round(Math.Clamp(hunt.Stats.TrappingSuccessChance.Value, 0.0, 1.0) * 100.0); }
            catch { trapPct = (int)Math.Round(Math.Clamp(hunt.Animal.BaseTrapSuccessChance, 0.0, 1.0) * 100.0); }
            string trapSuffix = hunt.TrapFailCount > 0 ? $", {hunt.TrapFailCount} miss" : "";
            return hunt.State switch
            {
                HuntState.Surveying => "Surveying",
                HuntState.Tracking => hunt.RequiredSteps > 0
                    ? $"Tracking {hunt.CurrentStep}/{hunt.RequiredSteps}{trapSuffix}"
                    : $"Tracking{trapSuffix}",
                HuntState.Trapping => trapPct > 0 ? $"Trapping · {trapPct}%{trapSuffix}" : $"Trapping{trapSuffix}",
                _ => "Idle"
            };
        }

        internal static SkillActivityLine Describe(AutomationSkillViewModel skill, ActionComponent? action, bool autoRunning)
        {
            return Describe(skill, action?.IsStarted == true, NativeTarget(action), action?.QueueStop == true, autoRunning,
                action is CombatActionComponent { IsPaused: true } || AutomationConfigStore.Settings.IsPaused);
        }

        internal static SkillActivityLine Describe(AutomationSkillViewModel skill, bool running, string? nativeTarget,
            bool stopQueued, bool autoRunning, bool paused = false)
        {
            if (skill.Transition.Length > 0 && (!running || skill.Transition is "Recovering" or "Starting up"
                || skill.Transition.StartsWith("Cooldown", StringComparison.Ordinal))
                && !(skill.IsHelperMode && skill.Transition == "Completed"))
                return new(SkillActivityKind.Transition, skill.Transition, skill.ProgressionReason, "");
            if (!skill.IsUnlocked)
                return new(SkillActivityKind.Idle, "Locked", skill.UnlockHint, "");

            if (skill.LocalId == "Hitpoints")
                return new(running && paused ? SkillActivityKind.Paused : SkillActivityKind.Training,
                    running ? (paused ? "Combat Paused" : "Training in Combat") : "Trains in Combat",
                    running ? nativeTarget ?? "" : "", "");

            // "<task> · using <inputs> as delivered": the skill crafts an input another skill delivers a few units at
            // a time. The short waits between units are part of that task, so the card shows the task either way.
            string result = skill.Status;
            string delivered = "";
            int using_ = result.IndexOf(Melvor2MultiSkillMod.Automation.SkillAutomationEngine.TrickleSuffix, StringComparison.Ordinal);
            int asDelivered = using_ >= 0 ? result.IndexOf(" as delivered", using_, StringComparison.Ordinal) : -1;
            if (asDelivered > using_ && using_ >= 0)
            {
                int start = using_ + Melvor2MultiSkillMod.Automation.SkillAutomationEngine.TrickleSuffix.Length;
                delivered = $"Using {result[start..asDelivered]} as delivered";
                result = result[..using_] + result[(asDelivered + " as delivered".Length)..];
                if (!running && autoRunning && !paused)
                {
                    int colon = result.IndexOf(": ", StringComparison.Ordinal);
                    running = true;
                    stopQueued = false;
                    nativeTarget = colon >= 0 ? result[(colon + 2)..].Split(" · ")[0] : nativeTarget;
                }
            }

            var request = autoRunning ? skill.SupplyRequest : null;
            if (request != null && ((!string.IsNullOrEmpty(request.ForSkillId) && string.Equals(request.ForSkillId, skill.EntityId, StringComparison.OrdinalIgnoreCase))
                || string.Equals(request.ForSkillName, skill.DisplayName, StringComparison.OrdinalIgnoreCase)))
                request = null;
            bool sameTarget = request?.ActionName is { Length: > 0 } planned
                && string.Equals(nativeTarget, planned, StringComparison.CurrentCultureIgnoreCase);
            string assignment = request == null ? ""
                : !request.Ready && skill.HelperBlocker.Length > 0
                    ? $"Waiting for {skill.HelperBlocker}\n{skill.HelperDetails}"
                    : sameTarget ? skill.HelperDetails : $"Next · {request.ForSkillName} · {skill.HelperDetails}";
            string actual = running ? nativeTarget ?? "" : "";
            if (delivered.Length > 0)
                assignment = assignment.Length > 0 ? $"{assignment}\n{delivered}" : delivered;

            if (paused && (running || skill.IsEnabled))
                return new(SkillActivityKind.Paused, "Paused", actual, assignment);
            if (!autoRunning && (skill.IsEnabled || skill.IsHelperMode && !running))
                return new(SkillActivityKind.Paused, "Auto Paused", actual, "");
            if (running && (stopQueued || result.StartsWith("Finish:", StringComparison.Ordinal) && !sameTarget))
                return new(SkillActivityKind.Finishing, "Finishing", actual, assignment);
            if (result.StartsWith("Err:", StringComparison.Ordinal))
                return new(SkillActivityKind.Error, "Needs Attention", result[4..].Trim(), assignment);
            if (request?.Ready == true && running && !result.StartsWith("Waiting", StringComparison.Ordinal)
                && (sameTarget || request.ActionName.Length == 0 && result.StartsWith("Focus", StringComparison.Ordinal)))
                return new(SkillActivityKind.Helping, $"Helping {request.ForSkillName}", actual, skill.HelperDetails);
            if (request != null && !running)
            {
                if (result.StartsWith("Need ", StringComparison.OrdinalIgnoreCase)
                    || result.StartsWith("Hunt unavailable", StringComparison.OrdinalIgnoreCase))
                    return new(SkillActivityKind.Waiting, "Waiting for Supplies", result, assignment);
                return new(SkillActivityKind.Waiting, request.Ready ? "Helper Queued" : "Waiting for Supplies",
                    skill.HelperBlocker.Length > 0 ? $"Waiting for {skill.HelperBlocker}" : "", assignment);
            }
            if (result.StartsWith("Need ", StringComparison.Ordinal) && actual.Length > 0)
                assignment = assignment.Length > 0 ? $"{assignment}\n{result}" : result;

            if (skill.IsHelperMode)
            {
                if (running && result.StartsWith("Helper mode: finishing", StringComparison.Ordinal))
                    return new(SkillActivityKind.Finishing, "Finishing", actual, "Helper mode · stops after this action");
                return new(running ? SkillActivityKind.Manual : SkillActivityKind.Idle,
                    running ? "Manual Action" : "Helper Standby", actual,
                    assignment.Length > 0 ? assignment : "Helper mode · runs only when something needs help");
            }
            if (!skill.IsEnabled)
                return new(running ? SkillActivityKind.Manual : SkillActivityKind.Idle,
                    running ? "Manual Action" : skill.CanHelp ? "Waiting for Assignment" : "Manual", actual, assignment);

            if (skill.LocalId is "Farming" or "Ranching")
                return new(SkillActivityKind.Upkeep, "Upkeep", result, assignment);

            if (!running)
            {
                if (skill.IsStalled)
                    return new(SkillActivityKind.Waiting, "Stalled",
                        skill.StallReason.Length > 0 ? skill.StallReason : result, assignment);
                if (result.StartsWith("Need ", StringComparison.OrdinalIgnoreCase))
                    return new(SkillActivityKind.Waiting, "Waiting for Supplies", result, assignment);
                return new(SkillActivityKind.Waiting, "Waiting", result is "Idle" or "Off"
                    ? "Checking for an eligible action" : result, assignment);
            }
            if (result.StartsWith("Support:", StringComparison.Ordinal))
            {
                string support = result[8..].Trim();
                return new(SkillActivityKind.Training, skill.LocalId == "Prayer" && support == "prayer active" ? "Prayer Active" : "Combat Support",
                    skill.LocalId == "Prayer" && support != "prayer active" ? support : actual, assignment);
            }

            static string MergeNote(string extra, string existing) =>
                string.IsNullOrEmpty(extra) ? existing
                : string.IsNullOrEmpty(existing) ? extra
                : $"{extra}\n{existing}";

            int separator = result.IndexOf(": ", StringComparison.Ordinal);
            string tag = separator >= 0 ? result[..separator].Trim() : "";
            string reportedTarget = separator >= 0 ? result[(separator + 2)..] : "";
            if (tag.Equals("Quest", StringComparison.OrdinalIgnoreCase))
            {
                int nestedSep = reportedTarget.IndexOf(": ", StringComparison.Ordinal);
                if (nestedSep >= 0) reportedTarget = reportedTarget[(nestedSep + 2)..];
            }
            int noteSep = reportedTarget.IndexOf(" · ", StringComparison.Ordinal);
            string targetHead = noteSep >= 0 ? reportedTarget[..noteSep] : reportedTarget;
            string trailingNote = noteSep >= 0 ? reportedTarget[(noteSep + 3)..].Trim() : "";
            int stateParen = targetHead.IndexOf(" (", StringComparison.Ordinal);
            if (stateParen > 0) targetHead = targetHead[..stateParen];
            bool reportMatches = actual.Length == 0
                || string.Equals(targetHead, actual, StringComparison.CurrentCultureIgnoreCase)
                || string.Equals(reportedTarget, actual, StringComparison.CurrentCultureIgnoreCase)
                || (skill.IsCombat && reportedTarget.StartsWith(actual + " ", StringComparison.CurrentCultureIgnoreCase));
            string reportedAction = actual.Length > 0 ? actual : targetHead;
            if (reportMatches && separator >= 0)
            {
                if (tag is "ModeXP" or "MaxXP"
                    || tag.StartsWith("MaxXP ", StringComparison.Ordinal)
                    || (tag == "Pin" && skill.ManualTargetKey == "BEST_XP"))
                    return new(SkillActivityKind.Experience, "Best XP", reportedAction, assignment);
                if (tag is "ModeGP" or "MaxGP"
                    || tag.StartsWith("MaxGP ", StringComparison.Ordinal)
                    || (tag == "Pin" && skill.ManualTargetKey == "BEST_GP"))
                    return new(SkillActivityKind.Profit, "Best Profit", reportedAction, assignment);
                if (tag == "Pin")
                    return new(SkillActivityKind.Pinned, "Pinned Action", reportedAction, assignment);
                if (tag == "Focus upgrade")
                    return new(SkillActivityKind.Mastery, "Focus Upgrade", reportedAction, assignment);
                if (tag.StartsWith("Prerequisite", StringComparison.OrdinalIgnoreCase)
                    || tag.Contains(" Prep", StringComparison.OrdinalIgnoreCase))
                {
                    string extra = tag.Equals("Prerequisite", StringComparison.OrdinalIgnoreCase) ? "" : tag;
                    return new(SkillActivityKind.Mastery, "Prerequisite", reportedAction, MergeNote(extra, assignment));
                }
                if (tag.StartsWith("Meanwhile", StringComparison.OrdinalIgnoreCase))
                    return new(SkillActivityKind.Training, "Meanwhile", reportedAction, MergeNote(trailingNote, assignment));
                if (tag.StartsWith("Prep ", StringComparison.OrdinalIgnoreCase))
                    return new(SkillActivityKind.Helping, "Preparing Helper", reportedAction, assignment);
                if (tag.StartsWith("Focus supplies", StringComparison.OrdinalIgnoreCase)
                    || tag.StartsWith("Focus->", StringComparison.OrdinalIgnoreCase))
                {
                    if (request?.Objective == "Completion Log")
                        return new(SkillActivityKind.Helping, $"Completion · {request.ForSkillName}", reportedAction, assignment);
                    if (request != null)
                        return new(SkillActivityKind.Helping, $"Helping {request.ForSkillName}", reportedAction, assignment);
                    return new(SkillActivityKind.Helping, "Focus Support", reportedAction, assignment);
                }
                if (tag.StartsWith("Quest", StringComparison.OrdinalIgnoreCase))
                    return new(SkillActivityKind.Helping, request != null ? $"Quest · {request.ForSkillName}" : "Quest Step", reportedAction, assignment);
                if (tag.EndsWith(" GP", StringComparison.Ordinal))
                    return new(SkillActivityKind.Mastery, "Mastery Gold", reportedAction, assignment);
                if (tag.EndsWith(" Drop", StringComparison.Ordinal))
                    return new(SkillActivityKind.Mastery, "Mastery Drop", reportedAction, assignment);
                if (tag.EndsWith(" Pet", StringComparison.Ordinal))
                    return new(SkillActivityKind.Mastery, "Mastery Pet", reportedAction, assignment);
                if (tag.EndsWith(" Event", StringComparison.Ordinal))
                    return new(SkillActivityKind.Mastery, "Mastery Event", reportedAction, assignment);
                if (tag.EndsWith(" Pass", StringComparison.Ordinal))
                    return new(SkillActivityKind.Mastery, "Mastery Passive", reportedAction, assignment);
                if (tag.EndsWith(" XP", StringComparison.Ordinal))
                    return new(SkillActivityKind.Mastery, "Mastery XP", reportedAction, assignment);
                if (skill.MasteryTotal > skill.MasteryDone && tag != "Finish"
                    && !tag.StartsWith("Pin Locked", StringComparison.Ordinal))
                    return new(SkillActivityKind.Mastery, "Mastery Task", reportedAction, assignment);
            }
            return new(SkillActivityKind.Training, skill.LocalId is "Prayer" or "Hitpoints" or "Slayer" ? "Combat Support" : "Training", actual, assignment);
        }
    }
}
