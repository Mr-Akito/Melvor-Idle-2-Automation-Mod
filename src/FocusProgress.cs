#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Goals;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Farming;
using GamesByMalcs.Melvor2.Entities.Quests;

namespace Melvor2MultiSkillMod.Automation
{
    internal static class FocusProgress
    {
        internal sealed record LiveEstimate(string Summary, string Target, string Prefix, double TotalSeconds, bool CanCountdown);

        internal static string FormatCountdown(double seconds)
        {
            double clamped = Math.Max(0, seconds);
            if (clamped >= 3600) return OfflineSummary.Duration(clamped);
            int total = (int)Math.Ceiling(clamped);
            int mins = total / 60;
            int secs = total % 60;
            return mins > 0 ? $"{mins}m {secs:D2}s" : $"{secs}s";
        }

        internal static string Describe(AutoContext ctx) => DescribeLive(ctx).Summary;

        internal static LiveEstimate DescribeLive(AutoContext ctx)
        {
            var cache = ctx.Cache;
            var settings = AutomationConfigStore.Settings;
            var now = ModClock.UtcNow;
            var quest = QuestFocus.Selected(ctx.Game, settings.FocusQuestId);
            if (quest?.State == QuestState.Completed)
                return new("Completed · rewards ready in the Journal", "Quest complete", "", 0, false);
            if (settings.FocusQuestId != null && quest == null
                && ctx.Game.Entities.GetAllObjects().OfType<QuestsEntity>().FirstOrDefault()?.Quests.ActiveQuests.Values
                    .Any(q => q.Data.Id == settings.FocusQuestId && q.State == QuestState.Claimed) == true)
                return new("Completed · quest rewards claimed", "Quest complete", "", 0, false);

            var assignments = cache.CachedFocusOverrides;
            var loads = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            bool blocked = false;
            bool waitingGold = false;
            foreach (var (id, work) in assignments)
            {
                if (work.IsUpkeep || work.Objective == "Completion Log" || work.TargetItem is not { } item || work.Source is not { } source
                    || work.ContainerOutput != null || work.TargetQuantity <= 0) continue;
                int need = work.TargetQuantity - ctx.GetUsableItemCount(item);
                if (need <= 0) continue;
                double unit = cache.Metrics.AdjustUnitMs(id, source.Payload, item, FocusSupplyPlanner.SourceUnitMs(source), now);
                loads[id] = loads.GetValueOrDefault(id) + need * unit;
                blocked |= !work.Ready;
            }
            long goalGold = Math.Max(cache.CachedFocusShopGoldNeeded,
                Math.Max(0, cache.ActiveQuestGold - ctx.GetCurrencyCount(cache.GoldCurrency)));
            if (goalGold > 0)
            {
                double gpPerHour = cache.Metrics.WalletGoldRate(now);
                if (gpPerHour <= 0) waitingGold = blocked = true;
                else loads["Gold"] = goalGold * 3_600_000d / gpPerHour;
            }

            if (cache.FocusOwnSkillId is { } owner)
                foreach (var (item, quantity) in cache.FocusOwnTargets)
                {
                    int need = quantity - ctx.GetUsableItemCount(item);
                    if (need <= 0) continue;
                    if (!cache.ProducersByItem.TryGetValue(item, out var sources)) { blocked = true; continue; }
                    var source = sources.Where(s => s.SkillEntityId == owner)
                        .OrderByDescending(s => s.Weight).FirstOrDefault();
                    if (source == null) { blocked = true; continue; }
                    double unit = cache.Metrics.AdjustUnitMs(owner, source.Payload, item, FocusSupplyPlanner.SourceUnitMs(source), now);
                    loads[owner] = loads.GetValueOrDefault(owner) + need * unit;
                }

            foreach (var (item, quantity) in cache.ReservedFocusItems.Concat(cache.ActiveQuestItems))
                if (ctx.GetUsableItemCount(item) < quantity && !assignments.Values.Any(work => work.TargetItem == item)
                    && !cache.FocusOwnTargets.ContainsKey(item)) blocked = true;

            string targetLabel = cache.PlanView is { HasTarget: true } plan ? plan.Target : quest?.DisplayName?.Text
                ?? (!string.IsNullOrEmpty(cache.CachedFocusShopTargetName) ? cache.CachedFocusShopTargetName
                    : settings.FocusSkillId != null && cache.SkillById.TryGetValue(settings.FocusSkillId, out var focusEnt)
                        ? focusEnt.DisplayName?.Text ?? focusEnt.LocalId
                        : "Focus goal");

            // Helper groups can run in parallel. Count all queued work within a group, and use the sum for single-action mode.
            if (loads.Count > 0)
            {
                // A blocked chain has unmeasured work. Report the known minimum without promising the finish time.
                double ms = Melvor2MultiSkill.ModController.MultiSkillEnabled ? loads.Values.Max() : loads.Values.Sum();
                string time = Estimate(ms);
                if (time.Length == 0) return new("ETA pending · measuring rates", $"Next: {targetLabel}", "Measuring rates", 0, false);
                string summary = blocked ? $"~ {time} for known work · waiting on supplies/rates"
                    : $"~ {time} at current rates";
                return new(summary, $"Next: {targetLabel}", blocked ? ">= " : "about ", ms / 1000d, !blocked);
            }
            if (blocked)
                return new(waitingGold ? "ETA pending · waiting for GP income" : "ETA pending · waiting for measured rates or supplies",
                    $"Next: {targetLabel}", waitingGold ? "Waiting for GP income" : "Waiting for rates", 0, false);
            if (SelectedGoal(ctx.Game, cache) is { } goal)
            {
                double ms = cache.Metrics.GoalTimeMs(goal, now);
                string time = Estimate(ms);
                return time.Length > 0
                    ? new($"~ {time} for the current objective", $"Next: {targetLabel}", "about ", ms / 1000d, true)
                    : new("ETA pending · measuring objective progress", $"Next: {targetLabel}", "Measuring", 0, false);
            }
            if (quest != null)
                return new("ETA pending · waiting for quest progress", $"Next: {targetLabel}", "Waiting for quest progress", 0, false);
            if (!string.IsNullOrEmpty(cache.CachedFocusShopTargetName))
                return new("ETA pending · waiting for upgrade", $"Next: {targetLabel}", "Waiting for upgrade", 0, false);
            if (settings.FocusSkillId is not { } idFocus
                || !cache.SkillById.TryGetValue(idFocus, out var skill)
                || skill is not ILeveledEntity<ExperienceComponent> { Experience: { IsAtLevelCap: false } xp })
                return settings.FocusSkillId == null ? new("", "", "", 0, false)
                    : new("ETA pending · waiting for skill progress", $"Next: {targetLabel}", "Waiting for skill progress", 0, false);
            if (cache.SelectedFocusTask != null)
                return new("ETA pending · tracking the Mastery objective", $"Next: {targetLabel}", "Tracking Mastery", 0, false);
            string task = ProductionMetrics.TaskName(SkillAutomationEngine.ActionFor(skill));
            double rate = cache.Metrics.XpRate(idFocus, task, now);
            if (rate <= 0)
                return new("ETA pending · measuring XP rate", "Next level", "Measuring XP", 0, false);
            var (earned, needed) = xp.ProgressToNextLevel;
            double levelMs = Math.Max(0, needed - earned) * 3_600_000 / rate;
            string levelTime = Estimate(levelMs);
            return levelTime.Length == 0
                ? new("", "", "", 0, false)
                : new($"Next level · ~ {levelTime} at current rate", "Next level", "about ", levelMs / 1000d, true);
        }

        internal static IActiveGoal? SelectedGoal(Game game, StaticGameCache cache)
        {
            string? questId = AutomationConfigStore.Settings.FocusQuestId;
            var quest = QuestFocus.Selected(game, questId);
            if (quest == null) return cache.SelectedFocusTask?.ActiveGoal is { IsComplete: false } mastery ? mastery : null;
            var step = quest == null ? null : QuestFocus.CurrentStep(quest);
            return QuestFocus.CurrentTask(step)?.ActiveGoals.FirstOrDefault(goal => !goal.IsComplete);
        }

        internal static string Estimate(double milliseconds) =>
            milliseconds > 0 && double.IsFinite(milliseconds) ? OfflineSummary.Duration(Math.Max(60, milliseconds / 1000)) : "";
    }

    internal static class FarmingPlannerForecast
    {
        internal sealed record CategoryForecast(
            string CategoryId,
            string CategoryName,
            string Strategy,
            string? CropName,
            int PurchasedPlots,
            int EmptyPlots,
            int GrowingPlots,
            Item? SeedItem,
            int SeedPerPlot,
            double EffectiveSeedsPerPlot,
            double PreservationChance,
            int SpendableSeeds,
            int PlantingsLeft,
            bool LowStock,
            long SeedGpPerCycle,
            long CompostGpPerCycle,
            long UnlockPlotGp,
            double IntervalSec);

        internal sealed record ForecastSummary(
            IReadOnlyList<CategoryForecast> Categories,
            long SeedGpPerCycle,
            long CompostGpPerCycle,
            long UnlockPlotGp,
            int LowStockCount,
            string SummaryLine);

        internal static ForecastSummary Analyze(AutoContext ctx, FarmingEntity? farm, FarmingControls? controls, FocusSupplyRequest? focusReq = null)
        {
            if (farm?.Passive?.ActiveCategories == null || controls == null)
                return new(Array.Empty<CategoryForecast>(), 0, 0, 0, 0, "");

            var rows = new List<CategoryForecast>();
            long totalSeedGp = 0;
            long totalCompostGp = 0;
            long totalPlotGp = 0;
            int lowStockCount = 0;
            int seedReserve = Math.Clamp(controls.SeedReserve, 0, 100_000);
            int lowThreshold = Math.Max(2, controls.MinPlantingsReserve);

            Item? chosenCompost = null;
            if (controls.Compost && farm.Passive.CompostItems != null)
            {
                chosenCompost = farm.Passive.CompostItems
                    .Where(ci => !ctx.IsBankItemLocked(ci) && (string.IsNullOrEmpty(controls.CompostId) || ci.Id == controls.CompostId))
                    .OrderByDescending(ci => ctx.GetSpendableItemCount(ci) > Math.Clamp(controls.CompostReserve, 0, 100_000))
                    .ThenByDescending(ci => ci.SellsFor.Quantity)
                    .FirstOrDefault();
            }

            long ShopUnitGold(Item item, int qtyNeeded)
            {
                var shop = ctx.Shop?.Shop;
                if (qtyNeeded <= 0 || shop == null || !shop.PurchaseableItems.TryGetValue(item, out var offers)) return 0;
                long best = long.MaxValue;
                foreach (var p in offers)
                {
                    if (!AutoContext.AreMet(p.Requirements) || !AutoContext.AreMet(p.DisplayRequirements)) continue;
                    if (p.DefaultBuyLimit > 0 && shop.IsPurchased(p)) continue;
                    int packQty = p.Provides.Items.Where(i => i.Item == item).Sum(i => Math.Max(0, i.Quantity));
                    if (packQty <= 0) continue;
                    long gp = AutomationBudget.GoldCost(p.Costs.Currencies);
                    if (gp <= 0) continue;
                    long packs = (qtyNeeded + packQty - 1L) / packQty;
                    long total = (long)Math.Min(long.MaxValue, (decimal)gp * packs);
                    if (total < best) best = total;
                }
                return best == long.MaxValue ? 0 : best;
            }

            foreach (var cat in farm.Passive.ActiveCategories.Values)
            {
                if (!AutoContext.AreMet(cat.Data.Requirements) || !AutoContext.AreMet(cat.Data.DisplayRequirements))
                    continue;
                int purchased = cat.Plots.Count(p => p.IsPurchased);
                int empty = cat.Plots.Count(p => p.IsPurchased && p.State.CanPlant && !p.CanHarvest);
                int growing = cat.Plots.Count(p => p.IsPurchased && p.PlantedRecipe != null && !p.CanHarvest);
                long unlockPlotGp = 0;
                if (controls.BuyPlots)
                {
                    foreach (var p in cat.Plots)
                    {
                        if (!p.IsPurchased && AutoContext.AreMet(p.Plot.Requirements) && AutoContext.AreMet(p.Plot.DisplayRequirements))
                            unlockPlotGp = AutomationBudget.AddReserve(unlockPlotGp, AutomationBudget.GoldCost(p.Plot.Costs?.Currencies));
                    }
                }
                totalPlotGp = AutomationBudget.AddReserve(totalPlotGp, unlockPlotGp);
                if (purchased == 0 && unlockPlotGp == 0) continue;

                string strategy = controls.GetCategoryStrategy(cat.Data.Id, cat.Data.LocalId);
                var ranked = SkillAutomationHandlers.RankCategoryRecipes(ctx, farm, cat, controls, focusReq, false);
                var bestCrop = ranked.FirstOrDefault(r => SkillAutomationHandlers.CanPlantWithReserve(ctx, r.Ingredients, seedReserve))
                    ?? ranked.FirstOrDefault();
                if (bestCrop == null) continue;

                var cycle = SkillAutomationHandlers.EstimateCropCycle(ctx, cat, bestCrop);
                double preservation = cycle.PreservationChance;
                double intervalMs = cycle.CycleMs;
                var seedCost = bestCrop.Ingredients?.Items.GroupBy(i => i.Item)
                    .Select(g => (Item: g.Key, Qty: g.Sum(x => Math.Max(0, x.Quantity))))
                    .FirstOrDefault(x => x.Qty > 0);
                Item? seedItem = seedCost?.Item;
                int perPlot = seedCost?.Qty ?? 0;
                double effectivePerPlot = perPlot > 0 ? Math.Max(0.01, perPlot * (1.0 - preservation)) : 0;
                bool isCompostBin = cat.Data.LocalId == "CompostBins";
                int spendableSeeds = seedItem != null ? Math.Max(0, ctx.GetSpendableItemCount(seedItem) - (isCompostBin ? 0 : seedReserve)) : 0;
                int plotsPerCycle = Math.Max(1, purchased);
                int plantingsLeft = effectivePerPlot <= 0 ? 0 : (int)Math.Floor(spendableSeeds / (effectivePerPlot * plotsPerCycle));
                bool lowStock = !isCompostBin && purchased > 0 && seedItem != null && plantingsLeft < lowThreshold && bestCrop.Regrows < 5;
                if (lowStock) lowStockCount++;

                long cycleSeedGp = 0;
                if (!isCompostBin && seedItem != null && controls.BuySeeds && purchased > 0)
                {
                    int netCycleNeed = (int)Math.Ceiling(effectivePerPlot * plotsPerCycle);
                    int shortQty = Math.Max(0, netCycleNeed - spendableSeeds);
                    cycleSeedGp = shortQty > 0 ? ShopUnitGold(seedItem, shortQty) : ShopUnitGold(seedItem, netCycleNeed);
                }
                long cycleCompostGp = 0;
                if (controls.Compost && cat.Data.CanCompost && chosenCompost != null && purchased > 0)
                    cycleCompostGp = ShopUnitGold(chosenCompost, purchased);

                totalSeedGp = AutomationBudget.AddReserve(totalSeedGp, cycleSeedGp);
                totalCompostGp = AutomationBudget.AddReserve(totalCompostGp, cycleCompostGp);

                rows.Add(new CategoryForecast(
                    cat.Data.Id,
                    cat.Data.DisplayName?.Text ?? cat.Data.LocalId,
                    strategy,
                    bestCrop.DisplayName?.Text ?? bestCrop.LocalId,
                    purchased, empty, growing,
                    seedItem, perPlot, effectivePerPlot, preservation, spendableSeeds,
                    plantingsLeft, lowStock, cycleSeedGp, cycleCompostGp, unlockPlotGp,
                    intervalMs / 1000.0));
            }

            if (rows.Count == 0)
                return new(rows, totalSeedGp, totalCompostGp, totalPlotGp, 0, "");

            var parts = new List<string>();
            if (lowStockCount > 0) parts.Add($"Low seed stock: {lowStockCount} {(lowStockCount == 1 ? "category" : "categories")}");
            long maintenanceGp = AutomationBudget.AddReserve(totalSeedGp, totalCompostGp);
            if (maintenanceGp > 0) parts.Add($"Cycle GP: ~{maintenanceGp:N0}");
            if (totalPlotGp > 0) parts.Add($"Next plots: {totalPlotGp:N0} GP");
            var minRow = rows.Where(r => r.PurchasedPlots > 0 && r.SeedItem != null).OrderBy(r => r.PlantingsLeft).FirstOrDefault();
            if (minRow != null)
                parts.Add($"Min plantings: {minRow.CategoryName} {minRow.PlantingsLeft} ({minRow.SpendableSeeds:N0} {minRow.SeedItem!.DisplayName?.Singular ?? minRow.SeedItem.LocalId})");
            return new(rows, totalSeedGp, totalCompostGp, totalPlotGp, lowStockCount, string.Join(" · ", parts));
        }
    }
}
