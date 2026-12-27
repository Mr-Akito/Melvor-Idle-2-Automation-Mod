#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Core;

namespace Melvor2MultiSkillMod.Automation
{
    internal enum ProgressionState { Active, Temporary, Complete }

    internal static class SkillProgression
    {
        internal static string WaitReason(string status)
        {
            if (status.Contains("Bank full", StringComparison.OrdinalIgnoreCase)) return "Bank full";
            if (status.Contains("food", StringComparison.OrdinalIgnoreCase)) return "Waiting for food";
            if (status.StartsWith("Need ", StringComparison.OrdinalIgnoreCase) || status.Contains("seed", StringComparison.OrdinalIgnoreCase))
                return "Waiting for Supplies";
            if (status.Contains("Cooldown", StringComparison.OrdinalIgnoreCase) || status.Contains("resting", StringComparison.OrdinalIgnoreCase))
                return "Cooldown";
            if (status.Contains("Gold", StringComparison.OrdinalIgnoreCase) || status.Contains(" GP", StringComparison.OrdinalIgnoreCase))
                return "Waiting for GP";
            if (status.Contains("quest", StringComparison.OrdinalIgnoreCase)) return "Quest or unlock";
            if (status.Contains("another", StringComparison.OrdinalIgnoreCase) || status.Contains("Finishing other", StringComparison.OrdinalIgnoreCase))
                return "Waiting for another action";
            if (status.StartsWith("Err:", StringComparison.Ordinal)) return "Action error";
            return "Waiting for an available action";
        }

        internal static void Update(AutoContext ctx, GameEntity entity, AutomationSkillViewModel view, FocusSupplyRequest? request, bool capped)
        {
            var cache = ctx.Cache;
            var now = ModClock.UtcNow;
            bool autoplay = AutomationConfigStore.AutomationRunning;
            var action = SkillAutomationEngine.ActionFor(entity);
            bool running = action is { IsStarted: true } && action is not CombatActionComponent { IsPaused: true };
            bool passive = view.LocalId is "Farming" or "Ranching";
            var status = view.Status;
            var gate = view.IsFocusSelected && cache.GatedUnlockFor == view.EntityId ? cache.GatedUnlock : null;
            bool noAutomation = !view.IsEnabled && !view.IsFocusSupply && view.LocalId != "Hitpoints";
            (view.Progression, view.ProgressionReason) = Classify(view, capped, autoplay, running, passive,
                noAutomation, gate is { } gated && gated.Quests.Count > 0 ? cache.GatedUnlockNote : "",
                view.IsFocusSelected && cache.CachedFocusOverrides.Values.Any(work => work.ForSkillId == view.EntityId && work.Ready));

            if (view.Progression == ProgressionState.Complete) view.Transition = "Completed";
            if (!autoplay || noAutomation || !view.IsUnlocked || view.Transition.Length > 0) return;
            if (!cache.HasPlanned) { view.Transition = "Starting up"; return; }
            if (now < cache.RecoveringUntil || now < cache.SkillRecoveryUntil.GetValueOrDefault(view.EntityId)
                || view.IsCombat && (cache.CombatPausedForSafety
                || status.Contains("Replanning", StringComparison.OrdinalIgnoreCase)))
            {
                view.Transition = "Recovering";
                return;
            }
            DateTime until = ModHealth.CooldownUntil(view.IsCombat ? "Combat" : view.EntityId);
            if (until > now)
            {
                view.Transition = $"Cooldown · {Math.Ceiling((until - now).TotalSeconds):N0}s";
                return;
            }
            if (action is ThievingActionComponent { StunState: ThievingStunState.Stunned } theft)
            {
                double seconds = Math.Ceiling(theft.ActionTimer.TicksLeft * Constants.TickInterval / 1000d);
                if (seconds > 0) view.Transition = $"Cooldown · {seconds:N0}s";
                return;
            }
            if (running) return;
            until = cache.HelperHoldUntil?.GetValueOrDefault(view.EntityId) ?? DateTime.MinValue;
            if (view.IsCombat && cache.DeferredCombatPreparation is { } target && target.Until > now) until = target.Until;
            if (view.IsCombat && until <= now && status.StartsWith("Waiting", StringComparison.OrdinalIgnoreCase))
                until = cache.SlowCombatTargets.Values.Where(time => time > now).DefaultIfEmpty().Min();
            if (until > now) view.Transition = $"Cooldown · {Math.Ceiling((until - now).TotalSeconds):N0}s";
        }

        private static (ProgressionState, string) Classify(AutomationSkillViewModel view, bool capped, bool autoplay,
            bool running, bool passive, bool noAutomation, string questGate, bool helperReady)
        {
            string status = view.Status;
            if (capped && view.MasteryDone >= view.MasteryTotal)
                return (ProgressionState.Complete, "Level cap and all Mastery tasks reached");
            if (!view.IsUnlocked)
                return (ProgressionState.Temporary, view.UnlockHint.Length > 0 ? view.UnlockHint : "Locked");
            if (noAutomation)
                return (ProgressionState.Temporary, view.IsHelperMode ? "Helper mode · standby"
                    : view.CanHelp ? "Waiting for an assignment" : "Skill automation is off");
            if (!autoplay) return (ProgressionState.Temporary, "Automation is paused");
            if (questGate.Length > 0) return (ProgressionState.Temporary, questGate);
            if (status.Contains("no food", StringComparison.OrdinalIgnoreCase) && !helperReady)
                return (ProgressionState.Temporary, status);
            if (status.StartsWith("Err:", StringComparison.Ordinal)
                || status.Contains("Bank full", StringComparison.OrdinalIgnoreCase)
                || status.Contains("bank locked", StringComparison.OrdinalIgnoreCase)
                || status.Contains("turned off", StringComparison.OrdinalIgnoreCase))
                return (ProgressionState.Temporary, status);
            if (running || passive && (status.Contains(" newly planted", StringComparison.Ordinal)
                && !status.Contains(" · 0 growing", StringComparison.Ordinal))) return (ProgressionState.Active, "");
            if (view.IsStalled && !helperReady && view.SupplyRequest == null)
                return (ProgressionState.Temporary, view.StallReason.Length > 0 ? view.StallReason : status);
            if (view.SupplyRequest is { Ready: false })
                return (ProgressionState.Temporary, view.HelperBlocker);
            return (ProgressionState.Temporary, status is "Idle" or "Off" ? "Checking for an eligible action" : status);
        }
    }
}
