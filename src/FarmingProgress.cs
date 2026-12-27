#nullable enable
using System;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2.Core.QueuedTimers;
using GamesByMalcs.Melvor2.Entities.Farming;

namespace Melvor2MultiSkill
{
    internal readonly record struct FarmingProgress(double Fraction, string Caption, string Detail, string Subject = "")
    {
        internal static FarmingProgress Read(FarmingEntity? farm)
        {
            if (farm == null) return new(0, "Idle", "");
            ActiveFarmingPlot? next = null;
            QueuedTimer? soonest = null;
            int ready = 0;
            foreach (var category in farm.Passive.ActiveCategories.Values)
            {
                foreach (var plot in category.Plots)
                {
                    if (!plot.IsPurchased) continue;
                    if (plot.CanHarvest) ready++;
                    if (plot.State.Timer is not { WaitTicks: > 0, TicksLeft: > 0 } timer) continue;
                    if (soonest != null && (timer.IsPaused && !soonest.IsPaused
                        || timer.IsPaused == soonest.IsPaused && soonest.TicksLeft <= timer.TicksLeft)) continue;
                    next = plot;
                    soonest = timer;
                }
            }

            if (ready != 0)
            {
                string plots = $"{ready} {(ready == 1 ? "plot" : "plots")} ready to harvest";
                return new(1, "Harvest ready", plots, plots);
            }
            if (soonest == null || next?.PlantedRecipe is not { } planted)
            {
                if (farm.GrainMill is { IsActive: true, SelectedRecipe: { } millRecipe, GrainTimer: { WaitTicks: > 0, TicksLeft: > 0 } millTimer })
                {
                    double mSec = Math.Max(0, Math.Ceiling(millTimer.TicksLeft * Constants.TickInterval / 1000.0));
                    var mLeft = TimeSpan.FromSeconds(mSec);
                    string mCompact = mLeft.TotalHours >= 1
                        ? $"{(int)mLeft.TotalHours}h {mLeft.Minutes:D2}m {mLeft.Seconds:D2}s"
                        : mLeft.Minutes > 0 ? $"{mLeft.Minutes}m {mLeft.Seconds:D2}s" : $"{mLeft.Seconds}s";
                    string mName = millRecipe.Recipe.DisplayName?.Text ?? millRecipe.Recipe.LocalId;
                    return new(Math.Clamp(millTimer.Progress, 0, 1), millTimer.IsPaused ? "Paused" : mCompact,
                        $"Grain Mill · {mName}", $"Grain Mill · {mName}");
                }
                return new(0, "Idle", "");
            }
            double seconds = Math.Max(0, Math.Ceiling(soonest.TicksLeft * Constants.TickInterval / 1000.0));
            var left = TimeSpan.FromSeconds(seconds);
            string compact = left.TotalHours >= 1
                ? $"{(int)left.TotalHours}h {left.Minutes:D2}m {left.Seconds:D2}s"
                : left.Minutes > 0 ? $"{left.Minutes}m {left.Seconds:D2}s" : $"{left.Seconds}s";
            string name = planted.Recipe.DisplayName?.Text ?? planted.Recipe.LocalId;
            if (next.State.ProvidedBonuses != null && next.State.ProvidedBonusesMultiplier > 0)
            {
                string bonus = Melvor2MultiSkillMod.Automation.SkillAutomationHandlers.FormatFlowerBonus(planted.Recipe);
                string bonusDetail = $"Flower buff active ({bonus}) · {compact} remaining";
                string bonusSubject = $"Bonus active · {name} ({bonus})";
                return new(Math.Clamp(soonest.Progress, 0, 1), soonest.IsPaused ? "Paused" : compact, bonusDetail, bonusSubject);
            }
            string regrowNote = next.State.RegrowsRemaining >= 0
                ? $" (regrow · {next.State.RegrowsRemaining} left)" : "";
            string watered = next.Plot.Category?.CanWater == true && next.IsWatered ? " \u00b7 watered" : "";
            string detail = soonest.IsPaused ? $"{name}{regrowNote} timer paused with {compact} remaining{watered}"
                : $"Next harvest in {compact} \u00b7 {name}{regrowNote}{watered}";
            string subject = soonest.IsPaused ? $"{name}{regrowNote} timer paused{watered}" : $"Next harvest · {name}{regrowNote}{watered}";
            return new(Math.Clamp(soonest.Progress, 0, 1), soonest.IsPaused ? "Paused" : compact, detail, subject);
        }
    }
}
