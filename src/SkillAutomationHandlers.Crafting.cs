#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.CategorizedCraftingAction;
using GamesByMalcs.Melvor2.Components.Characters;
using GamesByMalcs.Melvor2.Components.Characters.Conditions;
using GamesByMalcs.Melvor2.Components.CombatAreas;
using GamesByMalcs.Melvor2.Components.CombatFood;
using GamesByMalcs.Melvor2.Components.CombatLevels;
using GamesByMalcs.Melvor2.Components.CombatLoot;
using GamesByMalcs.Melvor2.Components.CombatStats;
using GamesByMalcs.Melvor2.Components.CraftingAction;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.ItemOpening.Triggers;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Components.Pets;
using GamesByMalcs.Melvor2.Components.Prayers;
using GamesByMalcs.Melvor2.Components.Prayers.Conditions;
using GamesByMalcs.Melvor2.Components.Prayers.Goals;
using GamesByMalcs.Melvor2.Components.Shop;
using GamesByMalcs.Melvor2.Components.SlayerTasks;
using GamesByMalcs.Melvor2.Components.SlayerTasks.Conditions;
using GamesByMalcs.Melvor2.Components.Statistics;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Components.Toolbelt.Conditions;
using GamesByMalcs.Melvor2.Components.Toolbelt.Triggers;
using GamesByMalcs.Melvor2.Components.ToolbeltEquipping;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Core.InventoryWalletTransactions;
using GamesByMalcs.Melvor2.Data;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Data.Recipes;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Entities.Agility.Statistics;
using GamesByMalcs.Melvor2.Entities.Astrology;
using GamesByMalcs.Melvor2.Entities.Astrology.Conditions;
using GamesByMalcs.Melvor2.Entities.Astrology.Statistics;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Beastcrafting;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Combat.Goals;
using GamesByMalcs.Melvor2.Entities.Combat.Statistics;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Cooking.Goals;
using GamesByMalcs.Melvor2.Entities.Crafting;
using GamesByMalcs.Melvor2.Entities.Farming;
using GamesByMalcs.Melvor2.Entities.Farming.Goals;
using GamesByMalcs.Melvor2.Entities.Farming.Statistics;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Fletching;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Entities.Herblore.Goals;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Hunting.Goals;
using GamesByMalcs.Melvor2.Entities.Hunting.Statistics;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Mining.Goals;
using GamesByMalcs.Melvor2.Entities.Ranching;
using GamesByMalcs.Melvor2.Entities.Ranching.Goals;
using GamesByMalcs.Melvor2.Entities.Ranching.Statistics;
using GamesByMalcs.Melvor2.Entities.Ranching.Triggers;
using GamesByMalcs.Melvor2.Entities.Runecrafting;
using GamesByMalcs.Melvor2.Entities.Shop;
using GamesByMalcs.Melvor2.Entities.Slayer;
using GamesByMalcs.Melvor2.Entities.Smithing;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Entities.Thieving.Goals;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using GamesByMalcs.Melvor2.Entities.Woodcutting.Goals;
using GamesByMalcs.Melvor2.GameMenus.Pages;
using GamesByMalcs.Melvor2.Goals;

namespace Melvor2MultiSkillMod.Automation
{
    internal static partial class SkillAutomationHandlers
    {
        /// <summary>(GP safety): a bonfire upgrade costs up to 30M GP. legacy settings bought the next one whenever
        /// Prepare was on and the GP was not reserved, even with Firemaking not focused and even with the Bonfire still locked
        /// in the game (4,000,000 GP spent on the Magic bonfire on 2026-12-09). Now it is bought only once the game has
        /// unlocked the Bonfire, and only while Firemaking is the Focus skill or with the "Buy Firemaking bonfires" spending
        /// switch on, never in a read-only pass, and every purchase is logged.</summary>
        internal static bool MayBuyBonfires(AutoContext ctx, FiremakingEntity entity)
        {
            var settings = AutomationConfigStore.Settings;
            return ctx.AutoPrepare && !ctx.ReadOnly && !ModVersion.ReducedSafeMode
                && (settings.BuyFiremakingBonfires
                    || string.Equals(settings.FocusSkillId, entity.Id, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Tests only: stands in for the game's BonfireUnlocked stat.</summary>
        internal static bool? BonfireUnlockedOverrideForTest { get; set; }

        /// <summary>whether the game has unlocked the Bonfire for this character. While it is locked the game hides
        /// it ("Bonfire is coming soon"), yet PurchaseNextBonfire still took the GP: on the live save the Bonfire is locked
        /// and the mod had bought Oak..Magic (5,265,000 GP) that the player can neither see nor use.</summary>
        internal static bool IsBonfireUnlocked(FiremakingEntity entity)
        {
            if (BonfireUnlockedOverrideForTest is { } forced) return forced;
            try { return entity.Bonfire?.Stats?.BonfireUnlocked?.Value == true; }
            catch { return false; }
        }

        internal static bool TryBuyNextBonfire(AutoContext ctx, FiremakingEntity entity)
        {
            var bonfire = entity.Bonfire;
            if (bonfire == null || !MayBuyBonfires(ctx, entity) || !IsBonfireUnlocked(entity)) return false;
            var nextBon = bonfire.NextBonfire;
            if (nextBon == null || !AutoContext.AreMet(nextBon.Requirements) || !ctx.CanAfford(nextBon.Costs)
                || !ctx.HasSpendableGoldFor(nextBon.Costs?.Currencies)
                || nextBon.Costs?.Items.Any(cost => ctx.IsBankItemLocked(cost.Item)) == true)
                return false;
            var before = bonfire.CurrentBonfire;
            long goldBefore = ctx.Cache.GoldCurrency != null ? ctx.GetCurrencyCount(ctx.Cache.GoldCurrency) : 0;
            bonfire.PurchaseNextBonfire();
            if (bonfire.CurrentBonfire == before) return false;
            long goldAfter = ctx.Cache.GoldCurrency != null ? ctx.GetCurrencyCount(ctx.Cache.GoldCurrency) : 0;
            bool focused = string.Equals(AutomationConfigStore.Settings.FocusSkillId, entity.Id, StringComparison.OrdinalIgnoreCase);
            Melvor2MultiSkill.ModLogger.Info($"Firemaking: bought the {nextBon.DisplayName?.Text ?? nextBon.LocalId} bonfire for "
                + $"{AutomationBudget.GoldCost(nextBon.Costs?.Currencies):N0} GP (GP {goldBefore:N0} -> {goldAfter:N0}; "
                + (focused ? "Firemaking is the Focus skill)" : "Buy Firemaking bonfires is on)"));
            return true;
        }

        public static string HandleFiremaking(AutoContext ctx, FiremakingEntity entity, FocusSupplyRequest? focusReq = null)
        {
            var action = entity.Action;
            TryBuyNextBonfire(ctx, entity);

            var unlocked = action.ActiveRecipes.Values
                .Where(r => IsRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements))
                .ToList();
            static bool IsPrayerFuel(ActiveFiremakingRecipe r) =>
                r.Category?.LocalId == "Prayer" || r.Recipe.CurrencyReward?.Currency.LocalId == "PrayerPoints";
            IEnumerable<Item> GetProd(ActiveFiremakingRecipe r) => r.Recipe.Products?.Select(p => p.Item) ?? Enumerable.Empty<Item>();
            double FireDropScore(ActiveFiremakingRecipe r, Item item)
            {
                double s = 0;
                foreach (var p in r.Recipe.Products)
                    if (p.Item == item) s += Math.Max(0.01, p.Chance) * Math.Max(1, p.Quantity);
                return s / Math.Max(0.2, r.Stats.Interval.Value);
            }

            var fallbackCtx = ctx.WithAuthorization(allowRecipeInputSpend: false, allowGearInputSpend: false);
            bool CanFire(ActiveFiremakingRecipe r) => CanCraftWithReserve(ctx, action, r);
            bool CanFireFallback(ActiveFiremakingRecipe r) => CanCraftWithReserve(fallbackCtx, action, r);
            AutoContext PlanCtx(ActiveFiremakingRecipe r) => AuthorizePlannedRecipeContext(ctx, fallbackCtx, r, GetProd);
            bool CanFirePlanned(ActiveFiremakingRecipe r) => CanCraftWithReserve(PlanCtx(r), action, r);
            var affordable = unlocked.Where(CanFireFallback).ToList();
            List<ActiveFiremakingRecipe> PreferNonPrayer(List<ActiveFiremakingRecipe> pool)
            {
                var regular = pool.Where(r => !IsPrayerFuel(r)).ToList();
                return regular.Count > 0 ? regular : pool;
            }
            ActiveFiremakingRecipe? BestAffordableXp() => RecipePicker.BestXp(PreferNonPrayer(affordable), XpRate);
            ActiveFiremakingRecipe? BestAffordableGp() => RecipePicker.BestProfit(PreferNonPrayer(affordable), ProfitRate, XpRate);

            double ScoreXp(ActiveFiremakingRecipe r) => r.Stats.Experience.XpToAdd.Value > 0 ? r.Stats.Experience.XpToAdd.Value : r.Recipe.BaseExperience;
            double Duration(ActiveFiremakingRecipe recipe) => recipe.Stats.Interval.Value;
            double XpRate(ActiveFiremakingRecipe recipe) => ctx.Cache.Metrics.AdjustXp(entity.Id, recipe.Recipe, PerHour(ScoreXp(recipe), Duration(recipe)), ModClock.UtcNow);
            double ProfitRate(ActiveFiremakingRecipe recipe) => CraftProfitRate(recipe);

            string? manualKey = focusReq != null ? null : ctx.GetManualTarget(entity.Id);
            if (!string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                ActiveFiremakingRecipe? pin = RecipePicker.Pick(manualKey, affordable, unlocked, XpRate, ProfitRate)
                    ?? unlocked.FirstOrDefault(r => r.Recipe.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase));
                pin = PreferPlannedGoal(ctx, action.Entity?.Id, manualKey?.ToUpperInvariant(), pin, unlocked, CanFirePlanned);
                if (pin != null)
                {
                    var pinCtx = PlanCtx(pin);
                    var run = ResolveCraftingPrerequisite(pinCtx, action, unlocked, pin, GetProd, new HashSet<ActiveFiremakingRecipe>());
                    if (run != null)
                    {
                        StartCraftingTarget(pinCtx, action, run, run.Category, forceSwitch: true);
                        return $"{(run != pin ? "Prerequisite" : manualKey == "BEST_XP" ? "ModeXP" : manualKey == "BEST_GP" ? "ModeGP" : "Pin")}: {run.Recipe.DisplayName?.Text}"
                            + GoalSuffix(ctx, action.Entity?.Id, run);
                    }
                    // Never idle while the target waits for supplies: run the best recipe that can be made now.
                    if (RecipePicker.BestForMode(manualKey, PreferNonPrayer(affordable), XpRate, ProfitRate) is { } filler && !ReferenceEquals(filler, pin))
                    {
                        StartCraftingTarget(fallbackCtx, action, filler, filler.Category, forceSwitch: manualKey is "BEST_GP" or "BEST_XP");
                        return $"Meanwhile: {filler.Recipe.DisplayName?.Text} · "
                            + MissingForRecipeUnwound(ctx, unlocked, pin, GetProd, pin.Recipe.Ingredients, pin.Recipe.DisplayName?.Text);
                    }
                    StopUnaffordableCraft(ctx, action);
                    return MissingForRecipeUnwound(ctx, unlocked, pin, GetProd, pin.Recipe.Ingredients, pin.Recipe.DisplayName?.Text);
                }
                StopUnaffordableCraft(ctx, action);
                return $"Pin Locked: {manualKey}";
            }

            var questPool = focusReq?.IsQuestWork == true
                ? action.ActiveRecipes.Values.Where(r => IsQuestRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Category?.Requirements, r.Category?.DisplayRequirements)
                    && (r.Recipe.ShowInMilestones
                        || (!string.IsNullOrEmpty(focusReq.PreferredRecipeId) && r.Recipe.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase))
                        || ReferenceEquals(r, focusReq.Source?.Payload)
                        || (focusReq.TargetItem != null && GetProd(r).Contains(focusReq.TargetItem)))).ToList()
                : unlocked;

            if (focusReq?.TargetCurrency is { } currency && focusReq.PreferredRecipeId != null)
            {
                var plan = questPool.FirstOrDefault(r => r.Recipe.Id == focusReq.PreferredRecipeId
                    && r.Recipe.CurrencyReward?.Currency == currency
                    && (focusReq.Objective != "Prayer supply" || CombatFocusAutomation.PrayerFuelAllowed(r, AutomationConfigStore.Settings)));
                if (plan != null && ctx.GetCurrencyCount(currency) < focusReq.TargetQuantity)
                {
                    var supplied = ResolveCraftingPrerequisite(ctx, action, questPool, plan, GetProd, new HashSet<ActiveFiremakingRecipe>());
                    if (supplied != null)
                    {
                        StartCraftingTarget(ctx, action, supplied, supplied.Category);
                        return $"Prep {focusReq.ForSkillName}: {supplied.Recipe.DisplayName?.Text ?? supplied.Recipe.LocalId}";
                    }
                    if (action.IsStarted && action.CreatingRecipe is { } running && CanCraftWithReserve(ctx, action, running))
                        StopCraftingAfterRecipe(ctx.Cache, action, running);
                    else
                        StopUnaffordableCraft(ctx, action);
                    return MissingForRecipe(ctx, plan, plan.Recipe.Ingredients, plan.Recipe.DisplayName?.Text);
                }
            }
            else if (focusReq != null)
            {
                if (!string.IsNullOrEmpty(focusReq.PreferredRecipeId)
                    && questPool.FirstOrDefault(r => r.Recipe.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase)) is { } prefRecipe)
                {
                    var run = ResolveCraftingPrerequisite(ctx, action, questPool, prefRecipe, GetProd, new HashSet<ActiveFiremakingRecipe>());
                    if (run != null)
                    {
                        StartCraftingTarget(ctx, action, run, run.Category, forceSwitch: true);
                        return $"Focus->{focusReq.ForSkillName}: {run.Recipe.DisplayName?.Text}";
                    }
                }
                if (focusReq.TargetItem != null)
                {
                    var cands = questPool
                        .Select(r => (r, s: MatchItemSourceScore(ctx, focusReq.TargetItem, it => FireDropScore(r, it))))
                        .Where(x => x.s > 0)
                        .OrderByDescending(x => ReferenceEquals(x.r, focusReq.Source?.Payload))
                        .ThenByDescending(x => CanFire(x.r))
                        .ThenByDescending(x => x.s)
                        .Select(x => x.r);
                    foreach (var cand in cands)
                    {
                        var run = ResolveCraftingPrerequisite(ctx, action, questPool, cand, GetProd, new HashSet<ActiveFiremakingRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(ctx, action, run, run.Category, forceSwitch: true);
                            return $"Focus->{focusReq.ForSkillName}: {run.Recipe.DisplayName?.Text}";
                        }
                    }
                }
                else if (focusReq.TrainBestXpForLevel > 0)
                {
                    var bx = BestAffordableXp();
                    if (bx != null)
                    {
                        StartCraftingTarget(ctx, action, bx, bx.Category, forceSwitch: true);
                        return $"{focusReq.ForSkillName}: {bx.Recipe.DisplayName?.Text}";
                    }
                }
            }

            if (focusReq != null)
            {
                FinishHelperAction(ctx, action, action.Entity?.Id ?? "", requireSkillOptIn: true);
                return "Waiting for " + focusReq.Requirements;
            }
            if (TryCraftFocusOwnTarget(ctx, action.Entity?.Id, unlocked, GetProd,
                (runCtx, cand) => ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveFiremakingRecipe>()),
                (runCtx, run) => StartCraftingTarget(runCtx, action, run, run.Category, forceSwitch: true),
                run => run.Recipe.DisplayName?.Text,
                out string ownStatus))
                return ownStatus;

            string pickedStatus = string.Empty;
            bool ok = TryRunAcrossCategories(ctx, entity.MasteryGuild, entity, entity.Toolbelt, entity.ToolbeltEquipping,
                tryDirect: (task, tier) =>
                {
                    if (task.Task.Goal is not BurnRecipeGoal brg) return false;
                    var target = unlocked.FirstOrDefault(r => r.Recipe == brg.Recipe);
                    if (target == null) return false;
                    var runCtx = PlanCtx(target);
                    var run = ResolveCraftingPrerequisite(runCtx, action, unlocked, target, GetProd, new HashSet<ActiveFiremakingRecipe>());
                    if (run == null) return false;
                    StartCraftingTarget(runCtx, action, run, run.Category);
                    pickedStatus = run != target
                        ? $"{tier} Prep ({target.Recipe.DisplayName?.Text ?? target.Recipe.LocalId}): {run.Recipe.DisplayName?.Text}"
                        : $"{tier}: {run.Recipe.DisplayName?.Text}";
                    return true;
                },
                tryDrop: (task, tier) =>
                {
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    ctx.TryOpenContainersFor(targetItem);
                    if (targetItem == null) return false;
                    var cands = unlocked
                        .Select(r => (r, s: MatchItemSourceScore(ctx, targetItem, it => FireDropScore(r, it))))
                        .Where(x => x.s > 0)
                        .OrderByDescending(x => CanFirePlanned(x.r))
                        .ThenByDescending(x => x.s)
                        .Select(x => x.r);
                    foreach (var cand in cands)
                    {
                        var runCtx = PlanCtx(cand);
                        var run = ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveFiremakingRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(runCtx, action, run, run.Category);
                            pickedStatus = run != cand
                                ? $"{tier} Prep ({cand.Recipe.DisplayName?.Text ?? cand.Recipe.LocalId}): {run.Recipe.DisplayName?.Text}"
                                : $"{tier} Drop: {run.Recipe.DisplayName?.Text}";
                            return true;
                        }
                    }
                    return false;
                },
                tryMoney: (_, tier) =>
                {
                    var bestGp = BestAffordableGp();
                    if (bestGp == null) return false;
                    StartCraftingTarget(fallbackCtx, action, bestGp, bestGp.Category);
                    pickedStatus = $"{tier} GP: {bestGp.Recipe.DisplayName?.Text}";
                    return true;
                },
                tryPassive: (task, tier) =>
                {
                    IEnumerable<ActiveFiremakingRecipe> cands = task.Task.Goal is PreserveFiremakingItemGoal pg && pg.Item != null
                        ? unlocked.Where(r => GetCraftingItemCosts(r).Any(cost => cost.Item == pg.Item))
                        : PreferNonPrayer(affordable);
                    foreach (var cand in cands.OrderByDescending(CanFirePlanned).ThenByDescending(ScoreXp))
                    {
                        var runCtx = PlanCtx(cand);
                        var run = ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveFiremakingRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(runCtx, action, run, run.Category);
                            pickedStatus = $"{tier} Pass: {run.Recipe.DisplayName?.Text}";
                            return true;
                        }
                    }
                    return false;
                },
                tryPet: (_, tier) =>
                {
                    var fb = affordable.OrderBy(r => Math.Max(0.1, r.Stats.Interval.Value)).FirstOrDefault();
                    if (fb == null) return false;
                    StartCraftingTarget(fallbackCtx, action, fb, fb.Category);
                    pickedStatus = $"{tier} Pet: {fb.Recipe.DisplayName?.Text}";
                    return true;
                },
                tryXp: (_, tier) =>
                {
                    var fb = BestAffordableXp();
                    if (fb == null) return false;
                    StartCraftingTarget(fallbackCtx, action, fb, fb.Category);
                    pickedStatus = $"{tier} XP: {fb.Recipe.DisplayName?.Text}";
                    return true;
                },
                isDirectCraftOverride: t => t.Task.ConditionGoal is ItemStatisticCondition isc && unlocked.Any(r => r.Recipe.Products.Any(p => p.Item == isc.Item && p.Chance >= 0.99)));

            if (ok) return pickedStatus;

            var max = BestAffordableXp();
            if (max == null)
            {
                var desired = PreferNonPrayer(unlocked).MaxBy(XpRate)!;
                max = ResolveCraftingPrerequisite(fallbackCtx, action, unlocked, desired, GetProd, new HashSet<ActiveFiremakingRecipe>());
                if (max == null)
                {
                    StopUnaffordableCraft(ctx, action);
                    return MissingForRecipe(ctx, desired, desired.Recipe.Ingredients, desired.Recipe.DisplayName?.Text);
                }
            }
            StartCraftingTarget(fallbackCtx, action, max, max.Category);
            return $"MaxXP: {max.Recipe.DisplayName?.Text}";
        }

        private static bool ProducesNeededRanchItem(AutoContext ctx, ActiveCookingRecipe recipe)
        {
            if (ctx.Cache.Ranching is not { } ranch || AutomationConfigStore.Settings.Ranching is not { } policy || !policy.RestockFeed)
                return false;
            var products = recipe.Recipe.Products;
            if (products == null || products.Count == 0) return false;
            var produced = products.Select(p => p.Item).ToHashSet();
            foreach (var feed in SkillAutomationHandlers.RanchFeedDemand(ranch, policy.FeedCycles))
            {
                if (produced.Contains(feed.Item) && !ctx.IsBankItemLocked(feed.Item) && ctx.GetSpendableItemCount(feed.Item) < feed.Quantity)
                    return true;
            }
            foreach (var land in ranch.Passive.ActiveLand.Values)
            {
                if (!land.IsPurchased || land.ActiveEnclosure == null) continue;
                foreach (var animal in land.ActiveEnclosure.ActiveAnimals)
                {
                    foreach (var treat in animal.Recipe.Treats)
                    {
                        if (!animal.TreatTracker.GetValueOrDefault(treat.Item) && !ranch.Passive.BlacklistedTreats.Contains(treat.Item)
                            && produced.Contains(treat.Item) && !ctx.IsBankItemLocked(treat.Item)
                            && ctx.GetSpendableItemCount(treat.Item) < Math.Max(1, treat.Quantity))
                            return true;
                    }
                }
            }
            return false;
        }

        public static string HandleCooking(AutoContext ctx, CookingEntity entity, FocusSupplyRequest? focusReq = null)
        {
            var action = entity.Action;
            var unlocked = action.ActiveRecipes.Values
                .Where(r => IsRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements))
                .ToList();
            IEnumerable<Item> GetIng(ActiveCookingRecipe r) => r.Recipe.Ingredients?.Items.Select(i => i.Item) ?? Enumerable.Empty<Item>();
            IEnumerable<Item> GetProd(ActiveCookingRecipe r) => r.Recipe.Products?.Select(p => p.Item) ?? Enumerable.Empty<Item>();

            var fallbackCtx = ctx.WithAuthorization(allowRecipeInputSpend: false, allowGearInputSpend: false);
            bool CanCook(ActiveCookingRecipe r) => CanCraftWithReserve(ctx, action, r);
            bool CanCookFallback(ActiveCookingRecipe r) => CanCraftWithReserve(fallbackCtx, action, r);
            AutoContext PlanCtx(ActiveCookingRecipe r) => AuthorizePlannedRecipeContext(ctx, fallbackCtx, r, GetProd);
            bool CanCookPlanned(ActiveCookingRecipe r) => CanCraftWithReserve(PlanCtx(r), action, r);
            var affordable = unlocked.Where(CanCookFallback).ToList();
            ActiveCookingRecipe? BestAffordableXp() => RecipePicker.BestXp(affordable, XpRate);
            ActiveCookingRecipe? BestAffordableGp() => RecipePicker.BestProfit(affordable, ProfitRate, XpRate);

            double ScoreXp(ActiveCookingRecipe r) => r.Stats.Experience.XpToAdd.Value > 0 ? r.Stats.Experience.XpToAdd.Value : r.Recipe.BaseExperience;
            double Duration(ActiveCookingRecipe recipe) => recipe.Stats.Interval.Value;
            double XpRate(ActiveCookingRecipe recipe) => ctx.Cache.Metrics.AdjustXp(entity.Id, recipe.Recipe, PerHour(ScoreXp(recipe) * CraftSuccess(recipe), Duration(recipe)), ModClock.UtcNow);
            double ProfitRate(ActiveCookingRecipe recipe) => CraftProfitRate(recipe);

            string? manualKey = focusReq != null ? null : ctx.GetManualTarget(entity.Id);
            if (!string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                ActiveCookingRecipe? pin = RecipePicker.Pick(manualKey, affordable, unlocked, XpRate, ProfitRate)
                    ?? unlocked.FirstOrDefault(r => r.Recipe.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase));
                pin = PreferPlannedGoal(ctx, action.Entity?.Id, manualKey?.ToUpperInvariant(), pin, unlocked, CanCookPlanned);
                if (pin != null)
                {
                    var pinCtx = PlanCtx(pin);
                    var run = ResolveCraftingPrerequisite(pinCtx, action, unlocked, pin, GetProd, new HashSet<ActiveCookingRecipe>());
                    if (run != null)
                    {
                        StartCraftingTarget(pinCtx, action, run, run.Category, forceSwitch: true);
                        return $"{(run != pin ? "Prerequisite" : manualKey == "BEST_XP" ? "ModeXP" : manualKey == "BEST_GP" ? "ModeGP" : "Pin")}: {run.Recipe.DisplayName?.Text}"
                            + GoalSuffix(ctx, action.Entity?.Id, run);
                    }
                    // Never idle while the target waits for supplies: run the best recipe that can be made now.
                    if (RecipePicker.BestForMode(manualKey, affordable, XpRate, ProfitRate) is { } filler && !ReferenceEquals(filler, pin))
                    {
                        StartCraftingTarget(fallbackCtx, action, filler, filler.Category, forceSwitch: manualKey is "BEST_GP" or "BEST_XP");
                        return $"Meanwhile: {filler.Recipe.DisplayName?.Text} · "
                            + MissingForRecipeUnwound(ctx, unlocked, pin, GetProd, pin.Recipe.Ingredients, pin.Recipe.DisplayName?.Text);
                    }
                    StopUnaffordableCraft(ctx, action);
                    return MissingForRecipeUnwound(ctx, unlocked, pin, GetProd, pin.Recipe.Ingredients, pin.Recipe.DisplayName?.Text);
                }
                StopUnaffordableCraft(ctx, action);
                return $"Pin Locked: {manualKey}";
            }

            if (focusReq != null)
            {
                if (focusReq.ForSkillId == "MelvorBase:Ranching" && action.IsStarted && action.CreatingRecipe is { } currentBatch
                    && CanCook(currentBatch) && ProducesNeededRanchItem(ctx, currentBatch))
                {
                    return $"Focus->{focusReq.ForSkillName}: {currentBatch.Recipe.DisplayName?.Text}";
                }
                var questPool = focusReq.IsQuestWork
                    ? action.ActiveRecipes.Values.Where(r => IsQuestRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Category?.Requirements, r.Category?.DisplayRequirements)
                        && (r.Recipe.ShowInMilestones
                            || (!string.IsNullOrEmpty(focusReq.PreferredRecipeId) && r.Recipe.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase))
                            || ReferenceEquals(r, focusReq.Source?.Payload)
                            || (focusReq.TargetItem != null && GetProd(r).Contains(focusReq.TargetItem)))).ToList()
                    : unlocked;
                if (!string.IsNullOrEmpty(focusReq.PreferredRecipeId)
                    && questPool.FirstOrDefault(r => r.Recipe.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase)) is { } prefCook)
                {
                    var run = ResolveCraftingPrerequisite(ctx, action, questPool, prefCook, GetProd, new HashSet<ActiveCookingRecipe>());
                    if (run != null)
                    {
                        StartCraftingTarget(ctx, action, run, run.Category, forceSwitch: true);
                        return $"Focus->{focusReq.ForSkillName}: {run.Recipe.DisplayName?.Text}";
                    }
                }
                if (focusReq.TargetItem != null)
                {
                    var fMatches = questPool.Where(r => GetProd(r).Contains(focusReq.TargetItem))
                        .OrderByDescending(recipe => ReferenceEquals(recipe, focusReq.Source?.Payload)).ThenByDescending(CanCook)
                        .ThenByDescending(ScoreXp);
                    foreach (var cand in fMatches)
                    {
                        var run = ResolveCraftingPrerequisite(ctx, action, questPool, cand, GetProd, new HashSet<ActiveCookingRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(ctx, action, run, run.Category, forceSwitch: true);
                            return $"Focus->{focusReq.ForSkillName}: {run.Recipe.DisplayName?.Text}";
                        }
                    }
                    // When helping Combat healing food reserve and the preferred dish has reserved/unaffordable inputs
                    // (e.g. Chicken Sandwich with Raw Chicken reserved), cook any affordable healing food or recipe now.
                    if (string.Equals(focusReq.Objective, "Healing food reserve", StringComparison.OrdinalIgnoreCase)
                        || focusReq.TargetItem.Capabilities.TryGet<FoodCapability>(out var targetFood) && targetFood.BaseHealing > 0)
                    {
                        var fallbackFood = RecipePicker.BestXp(
                            affordable.Where(r => r.Recipe.Products.Any(p => p.Item.Capabilities.TryGet<FoodCapability>(out var fc) && fc.BaseHealing > 0)).ToList(),
                            XpRate) ?? BestAffordableXp();
                        if (fallbackFood != null)
                        {
                            StartCraftingTarget(fallbackCtx, action, fallbackFood, fallbackFood.Category, forceSwitch: true);
                            return $"Meanwhile ({focusReq.ForSkillName}): {fallbackFood.Recipe.DisplayName?.Text}";
                        }
                    }
                }
                else if (focusReq.TrainBestXpForLevel > 0)
                {
                    var bx = BestAffordableXp();
                    if (bx != null)
                    {
                        StartCraftingTarget(ctx, action, bx, bx.Category, forceSwitch: true);
                        return $"{focusReq.ForSkillName}: {bx.Recipe.DisplayName?.Text}";
                    }
                }
            }

            if (focusReq != null)
            {
                FinishHelperAction(ctx, action, action.Entity?.Id ?? "", requireSkillOptIn: true);
                return "Waiting for " + focusReq.Requirements;
            }
            if (TryCraftFocusOwnTarget(ctx, action.Entity?.Id, unlocked, GetProd,
                (runCtx, cand) => ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveCookingRecipe>()),
                (runCtx, run) => StartCraftingTarget(runCtx, action, run, run.Category, forceSwitch: true),
                run => run.Recipe.DisplayName?.Text,
                out string ownStatus))
                return ownStatus;

            string pickedStatus = string.Empty;
            bool ok = TryRunAcrossCategories(ctx, entity.MasteryGuild, entity, entity.Toolbelt, entity.ToolbeltEquipping,
                tryDirect: (task, tier) =>
                {
                    if (task.Task.Goal is not CookRecipeGoal crg) return false;
                    var matches = unlocked.Where(r =>
                        (crg.Recipe != null && r.Recipe == crg.Recipe) ||
                        (crg.Recipe == null && crg.Subcategory != null && r.Subcategory == crg.Subcategory && (crg.Category == null || r.Category == crg.Category)) ||
                        (crg.Recipe == null && crg.Subcategory == null && crg.Category != null && r.Category == crg.Category));
                    foreach (var cand in matches.OrderByDescending(CanCookPlanned).ThenByDescending(ScoreXp))
                    {
                        var runCtx = PlanCtx(cand);
                        var run = ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveCookingRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(runCtx, action, run, run.Category);
                            pickedStatus = run != cand
                                ? $"{tier} Prep ({cand.Recipe.DisplayName?.Text ?? cand.Recipe.LocalId}): {run.Recipe.DisplayName?.Text}"
                                : $"{tier}: {run.Recipe.DisplayName?.Text}";
                            return true;
                        }
                    }
                    return false;
                },
                tryDrop: (task, tier) =>
                {
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    ctx.TryOpenContainersFor(targetItem);
                    if (targetItem == null) return false;
                    var matches = unlocked.Where(r => GetProd(r).Contains(targetItem) || ctx.GetOpenableContainersFor(targetItem).Any(c => GetProd(r).Contains(c)));
                    foreach (var cand in matches.OrderByDescending(CanCookPlanned).ThenByDescending(ScoreXp))
                    {
                        var runCtx = PlanCtx(cand);
                        var run = ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveCookingRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(runCtx, action, run, run.Category);
                            pickedStatus = run != cand
                                ? $"{tier} Prep ({cand.Recipe.DisplayName?.Text ?? cand.Recipe.LocalId}): {run.Recipe.DisplayName?.Text}"
                                : $"{tier} Drop: {run.Recipe.DisplayName?.Text}";
                            return true;
                        }
                    }
                    return false;
                },
                tryMoney: (_, tier) =>
                {
                    var bestGp = BestAffordableGp();
                    if (bestGp == null) return false;
                    StartCraftingTarget(fallbackCtx, action, bestGp, bestGp.Category);
                    pickedStatus = $"{tier} GP: {bestGp.Recipe.DisplayName?.Text}";
                    return true;
                },
                tryPassive: (task, tier) =>
                {
                    IEnumerable<ActiveCookingRecipe> cands = task.Task.Goal is PreserveCookingItemGoal pg && pg.Item != null
                        ? affordable.Where(r => GetIng(r).Contains(pg.Item))
                        : affordable;
                    var run = cands.OrderByDescending(ScoreXp).FirstOrDefault() ?? BestAffordableXp();
                    if (run == null) return false;
                    StartCraftingTarget(fallbackCtx, action, run, run.Category);
                    pickedStatus = $"{tier} Pass: {run.Recipe.DisplayName?.Text}";
                    return true;
                },
                tryPet: (_, tier) =>
                {
                    var fb = affordable.OrderBy(r => Math.Max(0.1, r.Stats.Interval.Value)).FirstOrDefault();
                    if (fb == null) return false;
                    StartCraftingTarget(fallbackCtx, action, fb, fb.Category);
                    pickedStatus = $"{tier} Pet: {fb.Recipe.DisplayName?.Text}";
                    return true;
                },
                tryXp: (_, tier) =>
                {
                    var fb = BestAffordableXp();
                    if (fb == null) return false;
                    StartCraftingTarget(fallbackCtx, action, fb, fb.Category);
                    pickedStatus = $"{tier} XP: {fb.Recipe.DisplayName?.Text}";
                    return true;
                },
                isDirectCraftOverride: t => t.Task.ConditionGoal is ItemStatisticCondition isc && unlocked.Any(r => r.Recipe.Products.Any(p => p.Item == isc.Item && p.Chance >= 0.99)));

            if (ok) return pickedStatus;

            var max = BestAffordableXp();
            if (max == null)
            {
                var desired = unlocked.MaxBy(XpRate)!;
                max = ResolveCraftingPrerequisite(fallbackCtx, action, unlocked, desired, GetProd, new HashSet<ActiveCookingRecipe>());
                if (max == null)
                {
                    StopUnaffordableCraft(ctx, action);
                    return MissingForRecipe(ctx, desired, desired.Recipe.Ingredients, desired.Recipe.DisplayName?.Text);
                }
            }
            StartCraftingTarget(fallbackCtx, action, max, max.Category);
            return $"MaxXP: {max.Recipe.DisplayName?.Text}";
        }

        public static string HandleHerblore(AutoContext ctx, HerbloreEntity entity, FocusSupplyRequest? focusReq = null)
        {
            var action = entity.Action;
            if (ctx.AutoPrepare)
            {
                var vial = ctx.Cache.EmptyVialItem;
                if (vial != null && ctx.GetUsableItemCount(vial) < 15)
                    ctx.TryAcquireMissingIngredient(vial, 40);
            }

            var unlocked = action.ActiveRecipes.Values
                .Where(r => IsRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements))
                .ToList();
            IEnumerable<Item> GetIng(ActiveHerbloreRecipe r) => r.Recipe.Ingredients?.Items.Select(i => i.Item) ?? Enumerable.Empty<Item>();
            IEnumerable<Item> GetProd(ActiveHerbloreRecipe r) => r.Recipe.Products?.Select(p => p.Item) ?? Enumerable.Empty<Item>();

            var fallbackCtx = ctx.WithAuthorization(allowRecipeInputSpend: false, allowGearInputSpend: false);
            bool CanBrew(ActiveHerbloreRecipe r) => CanCraftWithReserve(ctx, action, r);
            bool CanBrewFallback(ActiveHerbloreRecipe r) => CanCraftWithReserve(fallbackCtx, action, r);
            AutoContext PlanCtx(ActiveHerbloreRecipe r) => AuthorizePlannedRecipeContext(ctx, fallbackCtx, r, GetProd);
            bool CanBrewPlanned(ActiveHerbloreRecipe r) => CanCraftWithReserve(PlanCtx(r), action, r);
            var affordable = unlocked.Where(CanBrewFallback).ToList();
            ActiveHerbloreRecipe? BestAffordableXp() => RecipePicker.BestXp(affordable, XpRate);
            ActiveHerbloreRecipe? BestAffordableGp() => RecipePicker.BestProfit(affordable, ProfitRate, XpRate);

            double ScoreXp(ActiveHerbloreRecipe r) => r.Stats.Experience.XpToAdd.Value > 0 ? r.Stats.Experience.XpToAdd.Value : r.Recipe.BaseExperience;
            double Duration(ActiveHerbloreRecipe recipe) => CraftDurationMs(recipe);
            double XpRate(ActiveHerbloreRecipe recipe) => ctx.Cache.Metrics.AdjustXp(entity.Id, recipe.Recipe, PerHour(ScoreXp(recipe), Duration(recipe)), ModClock.UtcNow);
            double ProfitRate(ActiveHerbloreRecipe recipe) => CraftProfitRate(recipe);

            void SelectGroup(ActiveHerbloreRecipe r)
            {
                if (r.Recipe.PotionGroup != null && action.ActivePotionGroups.TryGetValue(r.Recipe.PotionGroup, out var grp))
                {
                    if (action.SelectedPotionGroup != grp) action.SelectPotionGroup(grp);
                    grp.SelectPotion(r);
                }
            }

            string? manualKey = focusReq != null ? null : ctx.GetManualTarget(entity.Id);
            if (!string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                ActiveHerbloreRecipe? pin = RecipePicker.Pick(manualKey, affordable, unlocked, XpRate, ProfitRate)
                    ?? unlocked.FirstOrDefault(r => r.Recipe.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase));
                pin = PreferPlannedGoal(ctx, action.Entity?.Id, manualKey?.ToUpperInvariant(), pin, unlocked, CanBrewPlanned);
                if (pin != null)
                {
                    var pinCtx = PlanCtx(pin);
                    var run = ResolveCraftingPrerequisite(pinCtx, action, unlocked, pin, GetProd, new HashSet<ActiveHerbloreRecipe>());
                    if (run != null)
                    {
                        StartCraftingTarget(pinCtx, action, run, run.Category, () => SelectGroup(run), forceSwitch: true);
                        return $"{(run != pin ? "Prerequisite" : manualKey == "BEST_XP" ? "ModeXP" : manualKey == "BEST_GP" ? "ModeGP" : "Pin")}: {run.Recipe.DisplayName?.Text}"
                            + GoalSuffix(ctx, action.Entity?.Id, run);
                    }
                    // Never idle while the target waits for supplies: run the best recipe that can be made now.
                    if (RecipePicker.BestForMode(manualKey, affordable, XpRate, ProfitRate) is { } filler && !ReferenceEquals(filler, pin))
                    {
                        StartCraftingTarget(fallbackCtx, action, filler, filler.Category, () => SelectGroup(filler), forceSwitch: manualKey is "BEST_GP" or "BEST_XP");
                        return $"Meanwhile: {filler.Recipe.DisplayName?.Text} · "
                            + MissingForRecipeUnwound(ctx, unlocked, pin, GetProd, pin.Recipe.Ingredients, pin.Recipe.DisplayName?.Text);
                    }
                    StopUnaffordableCraft(ctx, action);
                    return MissingForRecipeUnwound(ctx, unlocked, pin, GetProd, pin.Recipe.Ingredients, pin.Recipe.DisplayName?.Text);
                }
                StopUnaffordableCraft(ctx, action);
                return $"Pin Locked: {manualKey}";
            }

            if (focusReq != null)
            {
                var questPool = focusReq.IsQuestWork
                    ? action.ActiveRecipes.Values.Where(r => IsQuestRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Category?.Requirements, r.Category?.DisplayRequirements)
                        && (r.Recipe.ShowInMilestones
                            || (!string.IsNullOrEmpty(focusReq.PreferredRecipeId) && r.Recipe.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase))
                            || ReferenceEquals(r, focusReq.Source?.Payload)
                            || (focusReq.TargetItem != null && GetProd(r).Contains(focusReq.TargetItem)))).ToList()
                    : unlocked;
                if (!string.IsNullOrEmpty(focusReq.PreferredRecipeId)
                    && questPool.FirstOrDefault(r => r.Recipe.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase)) is { } prefBrew)
                {
                    var run = ResolveCraftingPrerequisite(ctx, action, questPool, prefBrew, GetProd, new HashSet<ActiveHerbloreRecipe>());
                    if (run != null)
                    {
                        StartCraftingTarget(ctx, action, run, run.Category, () => SelectGroup(run), forceSwitch: true);
                        return $"Focus->{focusReq.ForSkillName}: {run.Recipe.DisplayName?.Text}";
                    }
                }
                if (focusReq.TargetItem != null)
                {
                    var fMatches = questPool.Where(r => GetProd(r).Contains(focusReq.TargetItem))
                        .OrderByDescending(recipe => ReferenceEquals(recipe, focusReq.Source?.Payload)).ThenByDescending(CanBrew)
                        .ThenByDescending(ScoreXp);
                    foreach (var cand in fMatches)
                    {
                        var run = ResolveCraftingPrerequisite(ctx, action, questPool, cand, GetProd, new HashSet<ActiveHerbloreRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(ctx, action, run, run.Category, () => SelectGroup(run), forceSwitch: true);
                            return $"Focus->{focusReq.ForSkillName}: {run.Recipe.DisplayName?.Text}";
                        }
                    }
                }
                else if (focusReq.TrainBestXpForLevel > 0)
                {
                    var bx = BestAffordableXp();
                    if (bx != null)
                    {
                        StartCraftingTarget(ctx, action, bx, bx.Category, () => SelectGroup(bx), forceSwitch: true);
                        return $"{focusReq.ForSkillName}: {bx.Recipe.DisplayName?.Text}";
                    }
                }
            }

            if (focusReq != null)
            {
                FinishHelperAction(ctx, action, action.Entity?.Id ?? "", requireSkillOptIn: true);
                return "Waiting for " + focusReq.Requirements;
            }
            if (TryCraftFocusOwnTarget(ctx, action.Entity?.Id, unlocked, GetProd,
                (runCtx, cand) => ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveHerbloreRecipe>()),
                (runCtx, run) => StartCraftingTarget(runCtx, action, run, run.Category, () => SelectGroup(run), forceSwitch: true),
                run => run.Recipe.DisplayName?.Text,
                out string ownStatus))
                return ownStatus;

            string pickedStatus = string.Empty;
            bool ok = TryRunAcrossCategories(ctx, entity.MasteryGuild, entity, entity.Toolbelt, entity.ToolbeltEquipping,
                tryDirect: (task, tier) =>
                {
                    IEnumerable<ActiveHerbloreRecipe> matches = task.Task.Goal switch
                    {
                        BrewPotionGroupGoal bpg => unlocked.Where(r => r.Recipe.PotionGroup == bpg.PotionGroup && (bpg.Potency == null || r.Recipe.Potency == bpg.Potency)),
                        BrewPotionCategoryGoal bpc => unlocked.Where(r => (bpc.Category == null || r.Category == bpc.Category) && (bpc.Potency == null || r.Recipe.Potency == bpc.Potency)),
                        _ => Enumerable.Empty<ActiveHerbloreRecipe>()
                    };
                    foreach (var cand in matches.OrderByDescending(CanBrewPlanned).ThenByDescending(ScoreXp))
                    {
                        var runCtx = PlanCtx(cand);
                        var run = ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveHerbloreRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(runCtx, action, run, run.Category, () => SelectGroup(run));
                            pickedStatus = run != cand
                                ? $"{tier} Prep ({cand.Recipe.DisplayName?.Text ?? cand.Recipe.LocalId}): {run.Recipe.DisplayName?.Text}"
                                : $"{tier}: {run.Recipe.DisplayName?.Text}";
                            return true;
                        }
                    }
                    return false;
                },
                tryDrop: (task, tier) =>
                {
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    ctx.TryOpenContainersFor(targetItem);
                    if (targetItem == null) return false;
                    var matches = unlocked.Where(r => GetProd(r).Contains(targetItem) || ctx.GetOpenableContainersFor(targetItem).Any(c => GetProd(r).Contains(c)));
                    foreach (var cand in matches.OrderByDescending(CanBrewPlanned).ThenByDescending(ScoreXp))
                    {
                        var runCtx = PlanCtx(cand);
                        var run = ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveHerbloreRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(runCtx, action, run, run.Category, () => SelectGroup(run));
                            pickedStatus = run != cand
                                ? $"{tier} Prep ({cand.Recipe.DisplayName?.Text ?? cand.Recipe.LocalId}): {run.Recipe.DisplayName?.Text}"
                                : $"{tier} Drop: {run.Recipe.DisplayName?.Text}";
                            return true;
                        }
                    }
                    return false;
                },
                tryMoney: (_, tier) =>
                {
                    var bestGp = BestAffordableGp();
                    if (bestGp == null) return false;
                    StartCraftingTarget(fallbackCtx, action, bestGp, bestGp.Category, () => SelectGroup(bestGp));
                    pickedStatus = $"{tier} GP: {bestGp.Recipe.DisplayName?.Text}";
                    return true;
                },
                tryPassive: (task, tier) =>
                {
                    IEnumerable<ActiveHerbloreRecipe> cands = task.Task.Goal is PreserveHerbloreItemGoal phg && phg.Item != null
                        ? unlocked.Where(r => GetIng(r).Contains(phg.Item))
                        : affordable;
                    foreach (var cand in cands.OrderByDescending(CanBrewPlanned).ThenByDescending(ScoreXp))
                    {
                        var runCtx = PlanCtx(cand);
                        var run = ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveHerbloreRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(runCtx, action, run, run.Category, () => SelectGroup(run));
                            pickedStatus = $"{tier} Pass: {run.Recipe.DisplayName?.Text}";
                            return true;
                        }
                    }
                    return false;
                },
                tryPet: (_, tier) =>
                {
                    var fb = affordable.OrderBy(r => Math.Max(0.1, r.Stats.Interval.Value)).FirstOrDefault();
                    if (fb == null) return false;
                    StartCraftingTarget(fallbackCtx, action, fb, fb.Category, () => SelectGroup(fb));
                    pickedStatus = $"{tier} Pet: {fb.Recipe.DisplayName?.Text}";
                    return true;
                },
                tryXp: (_, tier) =>
                {
                    var fb = BestAffordableXp();
                    if (fb == null) return false;
                    StartCraftingTarget(fallbackCtx, action, fb, fb.Category, () => SelectGroup(fb));
                    pickedStatus = $"{tier} XP: {fb.Recipe.DisplayName?.Text}";
                    return true;
                },
                isDirectCraftOverride: t => t.Task.ConditionGoal is ItemStatisticCondition isc && unlocked.Any(r => r.Recipe.Products.Any(p => p.Item == isc.Item && p.Chance >= 0.99)));

            if (ok) return pickedStatus;

            var max = BestAffordableXp();
            if (max == null)
            {
                var desired = unlocked.MaxBy(XpRate)!;
                max = ResolveCraftingPrerequisite(fallbackCtx, action, unlocked, desired, GetProd, new HashSet<ActiveHerbloreRecipe>());
                if (max == null)
                {
                    StopUnaffordableCraft(ctx, action);
                    return MissingForRecipe(ctx, desired, desired.Recipe.Ingredients, desired.Recipe.DisplayName?.Text);
                }
            }
            StartCraftingTarget(fallbackCtx, action, max, max.Category, () => SelectGroup(max));
            return $"MaxXP: {max.Recipe.DisplayName?.Text}";
        }

        public static string HandleArtisan(
            AutoContext ctx,
            ArtisanActionComponent action,
            MasteryGuildComponent? masteryGuild,
            ToolbeltComponent? toolbelt,
            ToolbeltEquippingComponent? toolbeltEquipping,
            FocusSupplyRequest? focusReq = null)
        {
            var unlocked = action.ActiveRecipes.Values
                .Where(r => IsRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements))
                .ToList();
            if (unlocked.Count == 0 && focusReq?.IsQuestWork != true) return "No unlocked recipes";
            IEnumerable<Item> GetIng(ActiveArtisanRecipe r) => r.Recipe.Ingredients?.Items.Select(i => i.Item) ?? Enumerable.Empty<Item>();
            IEnumerable<Item> GetProd(ActiveArtisanRecipe r) => r.Recipe.Products?.Select(p => p.Item) ?? Enumerable.Empty<Item>();

            var fallbackCtx = ctx.WithAuthorization(allowRecipeInputSpend: false, allowGearInputSpend: false);
            bool CanCraftFallback(ActiveArtisanRecipe r) => CanCraftWithReserve(fallbackCtx, action, r);
            AutoContext PlanCtx(ActiveArtisanRecipe r) => AuthorizePlannedRecipeContext(ctx, fallbackCtx, r, GetProd);
            bool CanCraftPlanned(ActiveArtisanRecipe r) => CanCraftWithReserve(PlanCtx(r), action, r);
            var affordable = unlocked.Where(CanCraftFallback).ToList();
            ActiveArtisanRecipe? BestAffordableXp() => RecipePicker.BestXp(affordable, XpRate);
            ActiveArtisanRecipe? BestAffordableGp() => RecipePicker.BestProfit(affordable, ProfitRate, XpRate);

            double ScoreXp(ActiveArtisanRecipe r) => r.Stats.Experience.XpToAdd.Value > 0 ? r.Stats.Experience.XpToAdd.Value : r.Recipe.BaseExperience;
            double Duration(ActiveArtisanRecipe recipe) => CraftDurationMs(recipe);
            double XpRate(ActiveArtisanRecipe recipe) => ctx.Cache.Metrics.AdjustXp(action.Entity?.Id ?? "", recipe.Recipe, PerHour(ScoreXp(recipe), Duration(recipe)), ModClock.UtcNow);
            double ProfitRate(ActiveArtisanRecipe recipe) => CraftProfitRate(recipe);

            string? skillId = action.Entity?.Id;
            string? manualKey = focusReq != null || string.IsNullOrEmpty(skillId) ? null : ctx.GetManualTarget(skillId);
            if (!string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                ActiveArtisanRecipe? pin = RecipePicker.Pick(manualKey, affordable, unlocked, XpRate, ProfitRate)
                    ?? unlocked.FirstOrDefault(r => r.Recipe.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase));
                pin = PreferPlannedGoal(ctx, action.Entity?.Id, manualKey?.ToUpperInvariant(), pin, unlocked, CanCraftPlanned);
                if (pin != null)
                {
                    var pinCtx = PlanCtx(pin);
                    var run = ResolveCraftingPrerequisite(pinCtx, action, unlocked, pin, GetProd, new HashSet<ActiveArtisanRecipe>());
                    if (run != null)
                    {
                        StartCraftingTarget(pinCtx, action, run, run.Category, forceSwitch: true);
                        return $"{(run != pin ? "Prerequisite" : manualKey == "BEST_XP" ? "ModeXP" : manualKey == "BEST_GP" ? "ModeGP" : "Pin")}: {run.Recipe.DisplayName?.Text}"
                            + GoalSuffix(ctx, action.Entity?.Id, run);
                    }
                    // Never idle while the target waits for supplies: run the best recipe that can be made now.
                    if (RecipePicker.BestForMode(manualKey, affordable, XpRate, ProfitRate) is { } filler && !ReferenceEquals(filler, pin))
                    {
                        StartCraftingTarget(fallbackCtx, action, filler, filler.Category, forceSwitch: manualKey is "BEST_GP" or "BEST_XP");
                        return $"Meanwhile: {filler.Recipe.DisplayName?.Text} · "
                            + MissingForRecipeUnwound(ctx, unlocked, pin, GetProd, pin.Recipe.Ingredients, pin.Recipe.DisplayName?.Text);
                    }
                    StopUnaffordableCraft(ctx, action);
                    return MissingForRecipeUnwound(ctx, unlocked, pin, GetProd, pin.Recipe.Ingredients, pin.Recipe.DisplayName?.Text);
                }
                StopUnaffordableCraft(ctx, action);
                return $"Pin Locked: {manualKey}";
            }

            bool PrereqFulfilled(ActiveArtisanRecipe desired, ActiveArtisanRecipe next) =>
                action.IsStarted && action.CreatingRecipe is { } cur && !ReferenceEquals(cur, next)
                && GetCraftingItemCosts(desired).Any(iq => GetProd(cur).Contains(iq.Item)
                    && ctx.GetSpendableItemCount(iq.Item) >= iq.Quantity);

            if (focusReq != null)
            {
                var questPool = focusReq.IsQuestWork
                    ? action.ActiveRecipes.Values.Where(r => IsQuestRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Category?.Requirements, r.Category?.DisplayRequirements)
                        && (r.Recipe.ShowInMilestones
                            || (!string.IsNullOrEmpty(focusReq.PreferredRecipeId) && r.Recipe.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase))
                            || ReferenceEquals(r, focusReq.Source?.Payload)
                            || (focusReq.TargetItem != null && GetProd(r).Contains(focusReq.TargetItem)))).ToList()
                    : unlocked;
                bool allowLastEquip = (focusReq.GearPriority || focusReq.IsQuestWork)
                    && focusReq.TargetItem != null && AutoContext.IsEquipmentUpgradeTarget(focusReq.TargetItem);
                var prefMatch = !string.IsNullOrEmpty(focusReq.PreferredRecipeId)
                    ? questPool.Where(r => r.Recipe.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase)).ToList()
                    : new List<ActiveArtisanRecipe>();
                IEnumerable<ActiveArtisanRecipe> fMatches = focusReq.TargetItem != null
                    ? prefMatch.Concat(questPool.Where(r => GetProd(r).Contains(focusReq.TargetItem) && !prefMatch.Contains(r))
                        .OrderByDescending(recipe => ReferenceEquals(recipe, focusReq.Source?.Payload))
                        .ThenByDescending(recipe => CanCraftWithReserveCore(ctx, action, recipe, allowLastEquip))
                        .ThenByDescending(ScoreXp))
                    : prefMatch;
                foreach (var cand in fMatches)
                {
                    var run = ResolveCraftingPrerequisite(ctx, action, questPool, cand, GetProd, new HashSet<ActiveArtisanRecipe>(),
                        allowEquipmentLastCopy: allowLastEquip);
                    if (run != null)
                    {
                        StartCraftingTarget(ctx, action, run, run.Category, forceSwitch: true);
                        return $"Focus->{focusReq.ForSkillName}: {run.Recipe.DisplayName?.Text}";
                    }
                }
                if (focusReq.TrainBestXpForLevel > 0)
                {
                    var bx = BestAffordableXp();
                    if (bx != null)
                    {
                        StartCraftingTarget(ctx, action, bx, bx.Category, forceSwitch: true);
                        return $"{focusReq.ForSkillName}: {bx.Recipe.DisplayName?.Text}";
                    }
                }
            }

            if (focusReq != null)
            {
                FinishHelperAction(ctx, action, action.Entity?.Id ?? "", requireSkillOptIn: true);
                return "Waiting for " + focusReq.Requirements;
            }
            if (TryCraftFocusOwnTarget(ctx, skillId, unlocked, GetProd,
                (runCtx, cand) => ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveArtisanRecipe>()),
                (runCtx, run) => StartCraftingTarget(runCtx, action, run, run.Category, forceSwitch: true),
                run => run.Recipe.DisplayName?.Text,
                out string ownStatus))
                return ownStatus;

            string pickedStatus = string.Empty;
            bool ok = TryRunAcrossCategories(ctx, masteryGuild, action.Entity, toolbelt, toolbeltEquipping,
                tryDirect: (task, tier) =>
                {
                    IEnumerable<ActiveArtisanRecipe> matches = task.Task.Goal switch
                    {
                        CreateRecipeGoal crg => unlocked.Where(r =>
                            (crg.Recipe != null && r.Recipe == crg.Recipe) ||
                            (crg.Recipe == null && crg.Subcategory != null && r.Subcategory == crg.Subcategory && (crg.Category == null || r.Category == crg.Category)) ||
                            (crg.Recipe == null && crg.Subcategory == null && crg.Category != null && r.Category == crg.Category)),
                        CompleteStepGoal csg => unlocked.Where(r =>
                            (csg.Recipe != null && r.Recipe == csg.Recipe) ||
                            (csg.Recipe == null && csg.Subcategory != null && r.Subcategory == csg.Subcategory && (csg.Category == null || r.Category == csg.Category)) ||
                            (csg.Recipe == null && csg.Subcategory == null && csg.Category != null && r.Category == csg.Category)),
                        SkipStepGoal ssg when ssg.Recipe != null => unlocked.Where(r => r.Recipe == ssg.Recipe),
                        CreateRecipeGoalCategoryGoal gcg => unlocked.Where(r => r.Recipe.GoalCategories.Contains(gcg.GoalCategory)),
                        GainItemGoal agi when agi.Item != null => unlocked.Where(r => GetProd(r).Contains(agi.Item)),
                        _ => Enumerable.Empty<ActiveArtisanRecipe>()
                    };
                    foreach (var cand in matches.OrderByDescending(CanCraftPlanned).ThenByDescending(ScoreXp))
                    {
                        var runCtx = PlanCtx(cand);
                        var run = ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveArtisanRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(runCtx, action, run, run.Category, forceSwitch: PrereqFulfilled(cand, run));
                            pickedStatus = run != cand
                                ? $"{tier} Prep ({cand.Recipe.DisplayName?.Text ?? cand.Recipe.LocalId}): {run.Recipe.DisplayName?.Text}"
                                : $"{tier}: {run.Recipe.DisplayName?.Text}";
                            return true;
                        }
                    }
                    return false;
                },
                tryDrop: (task, tier) =>
                {
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    ctx.TryOpenContainersFor(targetItem);
                    if (targetItem == null) return false;
                    var matches = unlocked.Where(r => GetProd(r).Contains(targetItem) || ctx.GetOpenableContainersFor(targetItem).Any(c => GetProd(r).Contains(c)));
                    foreach (var cand in matches.OrderByDescending(CanCraftPlanned).ThenByDescending(ScoreXp))
                    {
                        var runCtx = PlanCtx(cand);
                        var run = ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveArtisanRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(runCtx, action, run, run.Category);
                            pickedStatus = run != cand
                                ? $"{tier} Prep ({cand.Recipe.DisplayName?.Text ?? cand.Recipe.LocalId}): {run.Recipe.DisplayName?.Text}"
                                : $"{tier} Drop: {run.Recipe.DisplayName?.Text}";
                            return true;
                        }
                    }
                    return false;
                },
                tryMoney: (_, tier) =>
                {
                    var bestGp = BestAffordableGp();
                    if (bestGp == null) return false;
                    StartCraftingTarget(fallbackCtx, action, bestGp, bestGp.Category);
                    pickedStatus = $"{tier} GP: {bestGp.Recipe.DisplayName?.Text}";
                    return true;
                },
                tryPassive: (task, tier) =>
                {
                    IEnumerable<ActiveArtisanRecipe> cands = task.Task.Goal switch
                    {
                        PreserveItemGoal pig when pig.Item != null => unlocked.Where(r => GetIng(r).Contains(pig.Item)),
                        SkipStepGoal ssg when ssg.Recipe != null => unlocked.Where(r => r.Recipe == ssg.Recipe),
                        _ => affordable
                    };
                    foreach (var cand in cands.OrderByDescending(CanCraftPlanned).ThenByDescending(ScoreXp))
                    {
                        var runCtx = PlanCtx(cand);
                        var run = ResolveCraftingPrerequisite(runCtx, action, unlocked, cand, GetProd, new HashSet<ActiveArtisanRecipe>());
                        if (run != null)
                        {
                            StartCraftingTarget(runCtx, action, run, run.Category);
                            pickedStatus = $"{tier} Pass: {run.Recipe.DisplayName?.Text}";
                            return true;
                        }
                    }
                    return false;
                },
                tryPet: (_, tier) =>
                {
                    var fb = affordable.OrderBy(r => Math.Max(0.1, r.Stats.Interval.Value)).FirstOrDefault();
                    if (fb == null) return false;
                    StartCraftingTarget(fallbackCtx, action, fb, fb.Category);
                    pickedStatus = $"{tier} Pet: {fb.Recipe.DisplayName?.Text}";
                    return true;
                },
                tryXp: (_, tier) =>
                {
                    var fb = BestAffordableXp();
                    if (fb == null) return false;
                    StartCraftingTarget(fallbackCtx, action, fb, fb.Category);
                    pickedStatus = $"{tier} XP: {fb.Recipe.DisplayName?.Text}";
                    return true;
                },
                isDirectCraftOverride: t => t.Task.ConditionGoal is ItemStatisticCondition isc && unlocked.Any(r => r.Recipe.Products.Any(p => p.Item == isc.Item && p.Chance >= 0.99)));

            if (ok) return pickedStatus;

            var max = BestAffordableXp();
            if (max == null)
            {
                ActiveArtisanRecipe? desired = null;
                if (masteryGuild != null)
                {
                    foreach (var cat in AutoContext.GetOrderedCategories(masteryGuild))
                    {
                        if (!AutoContext.AreMet(cat.Category.Requirements)) continue;
                        foreach (var task in GetOrderedTasksForSkill(ctx, action.Entity, cat))
                        {
                            if (task.IsComplete) continue;
                            if (task.Task.Goal is CreateRecipeGoal crg)
                                desired = unlocked.FirstOrDefault(r =>
                                    (crg.Recipe != null && r.Recipe == crg.Recipe) ||
                                    (crg.Recipe == null && crg.Subcategory != null && r.Subcategory == crg.Subcategory && (crg.Category == null || r.Category == crg.Category)) ||
                                    (crg.Recipe == null && crg.Subcategory == null && crg.Category != null && r.Category == crg.Category));
                            else if (task.Task.Goal is CompleteStepGoal csg && csg.Recipe != null)
                                desired = unlocked.FirstOrDefault(r => r.Recipe == csg.Recipe);
                            else if (AutoContext.ExtractTargetItem(task) is { } ti)
                                desired = unlocked.Where(r => GetProd(r).Contains(ti)).OrderByDescending(ScoreXp).FirstOrDefault();
                            if (desired != null) break;
                        }
                        if (desired != null) break;
                    }
                }
                desired ??= unlocked.MaxBy(XpRate)!;
                max = ResolveCraftingPrerequisite(fallbackCtx, action, unlocked, desired, GetProd, new HashSet<ActiveArtisanRecipe>());
                if (max == null)
                {
                    StopUnaffordableCraft(ctx, action);
                    return MissingForRecipeUnwound(ctx, unlocked, desired, GetProd, desired.Recipe.Ingredients, desired.Recipe.DisplayName?.Text);
                }
            }
            StartCraftingTarget(fallbackCtx, action, max, max.Category);
            return $"MaxXP: {max.Recipe.DisplayName?.Text}";
        }

        private static AutoContext AuthorizePlannedRecipeContext<TRecipe>(
            AutoContext ctx,
            AutoContext fallbackCtx,
            TRecipe recipe,
            Func<TRecipe, IEnumerable<Item>> getProd)
        {
            foreach (var prod in getProd(recipe))
            {
                if (ctx.Cache.AuthorizedFocusTargetItems.Contains(prod) || ctx.Cache.FocusOwnTargets.ContainsKey(prod))
                    return ctx.WithAuthorization(allowRecipeInputSpend: true, authorizedTargetItem: prod);
            }
            if (recipe != null && ctx.Cache.AuthorizedFocusRecipes.Contains(recipe))
                return ctx.WithAuthorization(allowRecipeInputSpend: true);
            return fallbackCtx;
        }

        private static bool TryCraftFocusOwnTarget<TRecipe>(
            AutoContext ctx,
            string? skillId,
            List<TRecipe> unlocked,
            Func<TRecipe, IEnumerable<Item>> getProd,
            Func<AutoContext, TRecipe, TRecipe?> resolvePrereq,
            Action<AutoContext, TRecipe> startTarget,
            Func<TRecipe, string?> getName,
            out string status) where TRecipe : class
        {
            status = string.Empty;
            if (string.IsNullOrEmpty(skillId)
                || !string.Equals(skillId, ctx.Cache.FocusOwnSkillId, StringComparison.OrdinalIgnoreCase)
                || ctx.Cache.FocusOwnTargets.Count == 0)
                return false;

            foreach (var (targetItem, targetQty) in ctx.Cache.FocusOwnTargets)
            {
                if (ctx.GetUsableItemCount(targetItem) >= targetQty
                    || FocusSupplyPlanner.IsActivelyConsumingInput(ctx, skillId, targetItem))
                    continue;
                var targetCtx = ctx.WithAuthorization(allowRecipeInputSpend: true, authorizedTargetItem: targetItem);
                foreach (var cand in unlocked.Where(r => getProd(r).Contains(targetItem)))
                {
                    var run = resolvePrereq(targetCtx, cand);
                    if (run != null)
                    {
                        startTarget(targetCtx, run);
                        status = $"Focus upgrade: {getName(run)}";
                        return true;
                    }
                }
            }
            return false;
        }

        // ---------------- 5. THIEVING ----------------
    }
}
