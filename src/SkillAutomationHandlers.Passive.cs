#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
using GamesByMalcs.Melvor2.Entities.Farming.Triggers;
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
using GamesByMalcs.Melvor2.Modifiers;
using GamesByMalcs.Melvor2.Stats;

namespace Melvor2MultiSkillMod.Automation
{
    internal static partial class SkillAutomationHandlers
    {
        internal static (ActiveMasteryGuildTask? Task, FarmingRecipe[] Crops, Item? Compost) FarmingTaskPlan(AutoContext ctx, FarmingEntity entity, FarmingControls controls)
        {
            if (ctx.GetManualTarget(entity.Id) != null || !string.IsNullOrEmpty(controls.CropId))
                return (null, Array.Empty<FarmingRecipe>(), null);
            var categories = entity.Passive.ActiveCategories.Values;
            foreach (var guild in AutoContext.GetOrderedCategories(entity.MasteryGuild))
            {
                if (!AutoContext.AreMet(guild.Category.Requirements)) continue;
                foreach (var task in GetOrderedTasksForSkill(ctx, entity, guild)
                    .OrderBy(t => TaskKindTierOrder(AutoContext.ClassifyTaskForSkill(entity, t))))
                {
                    var recipe = (task.Task.Goal as HarvestRecipeGoal)?.Recipe
                        ?? (task.Task.Goal as PlantRecipeGoal)?.Recipe
                        ?? (task.Task.ConditionGoal as FarmingRecipeHarvestedStatisticCondition)?.Recipe
                        ?? (task.Task.TriggerGoal as RecipePlantedTrigger)?.Recipe
                        ?? (task.Task.TriggerGoal as RecipeGrownTrigger)?.Recipe
                        ?? (task.Task.TriggerGoal as RecipeHarvestedTrigger)?.Recipe
                        ?? (task.Task.TriggerGoal as RecipeWateredTrigger)?.Recipe;
                    var category = (task.Task.Goal as HarvestRecipeGoal)?.Category
                        ?? (task.Task.ConditionGoal as FarmingCategoryStatisticCondition)?.Category
                        ?? (task.Task.TriggerGoal as RecipePlantedTrigger)?.Category
                        ?? (task.Task.TriggerGoal as RecipeGrownTrigger)?.Category
                        ?? (task.Task.TriggerGoal as RecipeHarvestedTrigger)?.Category
                        ?? (task.Task.TriggerGoal as RecipeWateredTrigger)?.Category
                        ?? (task.Task.TriggerGoal as PlotCompostedTrigger)?.Category
                        ?? (task.Task.TriggerGoal as AutomationCostsConsumedTrigger)?.Category;
                    var product = AutoContext.ExtractTargetItem(task);
                    var consumed = (task.Task.TriggerGoal as AutomationCostsConsumedTrigger)?.Item;
                    var compostItems = entity.Passive.CompostItems;
                    var compost = (task.Task.TriggerGoal as PlotCompostedTrigger)?.Item
                        ?? (consumed != null && compostItems.Contains(consumed) ? consumed : null);
                    if (compost == null && task.Task.TriggerGoal is PlotCompostedTrigger)
                    {
                        compost = compostItems
                            .Where(item => !ctx.IsBankItemLocked(item)
                                && (string.IsNullOrEmpty(controls.CompostId) || item.Id == controls.CompostId))
                            .OrderByDescending(item => ctx.GetUsableItemCount(item) > controls.CompostReserve)
                            .ThenBy(item => item.SellsFor.Quantity)
                            .FirstOrDefault();
                    }
                    var subcategory = (task.Task.Goal as HarvestRecipeGoal)?.Subcategory;
                    if (recipe == null && category == null && product == null && compost == null && consumed == null && subcategory == null
                        && task.Task.TriggerGoal is not (PlotCompostedTrigger or AutomationCostsConsumedTrigger or RecipePlantedTrigger or RecipeHarvestedTrigger or RecipeGrownTrigger or RecipeWateredTrigger))
                        continue;
                    var crops = categories.Where(c => category == null || c.Data == category)
                        .SelectMany(c => GetPlantableCrops(c, controls, null))
                        .Where(r => (recipe == null || r == recipe)
                            && (product == null || (r.Product.Quantity > 0 && r.Product.Item == product))
                            && (subcategory == null || r.Subcategory == subcategory)
                            && (consumed == null || compostItems.Contains(consumed)
                                || (r.Product.Quantity > 0 && r.Product.Item == consumed)
                                || r.Ingredients?.Items.Any(i => i.Item == consumed) == true)).ToArray();
                    if (crops.Length == 0 && consumed != null && !compostItems.Contains(consumed))
                    {
                        crops = categories.Where(c => category == null || c.Data == category)
                            .SelectMany(c => GetPlantableCrops(c, controls, null)).ToArray();
                    }
                    if (crops.Length > 0) return (task, crops, compost);
                }
            }
            return (null, Array.Empty<FarmingRecipe>(), null);
        }

        internal static (ActiveMasteryGuildTask? Task, RanchingAnimal[] Animals, int SameAnimalMinimum) RanchTaskPlan(
            AutoContext ctx, RanchingEntity entity, RanchingControls controls)
        {
            if (ctx.GetManualTarget(entity.Id) != null)
                return (null, Array.Empty<RanchingAnimal>(), 0);
            var sites = entity.Passive.ActiveLand.Values.OrderBy(land => land.Land.Id, StringComparer.Ordinal).ToArray();
            var animals = new HashSet<RanchingAnimal>();
            foreach (var category in AutoContext.GetOrderedCategories(entity.MasteryGuild))
            {
                if (!AutoContext.AreMet(category.Category.Requirements)) continue;
                foreach (var task in GetOrderedTasksForSkill(ctx, entity, category)
                    .OrderBy(t => TaskKindTierOrder(AutoContext.ClassifyTaskForSkill(entity, t))))
                {
                    if (!ctx.ReadOnly) ctx.PrepareToolbeltForTask(task, entity.Toolbelt, entity.ToolbeltEquipping);
                    animals.Clear();
                    if (task.Task.Goal is PetAnimalGoal pet && pet.Animal != null) animals.Add(pet.Animal);
                    if (task.Task.ConditionGoal is RanchingAnimalStatisticCondition stat && stat.Animal != null)
                        animals.Add(stat.Animal);
                    int sameMin = 0;
                    if (task.Task.TriggerGoal is SameAnimalCountTrigger count && count.Animal != null)
                    {
                        animals.Add(count.Animal);
                        sameMin = count.MinimumCount;
                    }
                    if (task.Task.TriggerGoal is AnimalDiedTrigger died && died.Animal != null) animals.Add(died.Animal);
                    if (task.Task.TriggerGoal is AnimalFedTrigger fed && fed.Animal != null) animals.Add(fed.Animal);
                    if (task.Task.TriggerGoal is AnimalGrewUpTrigger grew && grew.Animal != null) animals.Add(grew.Animal);
                    if (task.Task.TriggerGoal is AnimalPurchasedTrigger purchased && purchased.Animal != null) animals.Add(purchased.Animal);
                    if (task.Task.TriggerGoal is PetAnimalTrigger petTrigger && petTrigger.Animal != null) animals.Add(petTrigger.Animal);
                    var variant = (task.Task.Goal as FindAnimalVariantGoal)?.Variant
                        ?? (task.Task.Goal as PetAnimalGoal)?.Variant
                        ?? (task.Task.TriggerGoal as AnimalGrewUpTrigger)?.Variant
                        ?? (task.Task.TriggerGoal as PetAnimalTrigger)?.Variant;
                    if (variant != null && AutoContext.AreMet(variant.Requirements))
                        foreach (var animal in sites.SelectMany(site => site.Animals))
                            if (animal.BaseVariant == variant || animal.Variants.Items.Any(v => v.Variant == variant))
                                animals.Add(animal);
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    if (targetItem != null)
                        foreach (var animal in sites.SelectMany(site => site.Animals))
                            if (animal.Products.Any(product => product.Item == targetItem)) animals.Add(animal);
                    animals.RemoveWhere(animal => !AutoContext.AreMet(animal.Requirements) || !AutoContext.AreMet(animal.DisplayRequirements)
                        || (!string.IsNullOrEmpty(controls.AnimalId) && controls.AnimalId != animal.Id));
                    if (animals.Count == 0 && (task.Task.Goal is PetAnimalGoal || task.Task.TriggerGoal is PetAnimalTrigger))
                    {
                        foreach (var present in sites.Where(s => s.ActiveEnclosure != null)
                            .SelectMany(s => s.ActiveEnclosure!.ActiveAnimals).Select(a => a.Recipe))
                        {
                            if (string.IsNullOrEmpty(controls.AnimalId) || controls.AnimalId == present.Id)
                                animals.Add(present);
                        }
                    }
                    if (animals.Count > 0)
                        return (task, animals.ToArray(), sameMin);
                }
            }
            return (null, Array.Empty<RanchingAnimal>(), 0);
        }

        private static string PassiveTaskStatus(ActiveMasteryGuildTask? task)
        {
            if (task == null) return "";
            string progress = task.ActiveGoal is { } goal
                ? $" ({goal.CurrentProgress:N0}/{goal.MaxProgress:N0})" : "";
            return FocusSupplyPlanner.TaskObjective(task) + progress;
        }

        internal readonly record struct FarmingCycleStats(
            double GrowMs,
            double CycleMs,
            int Harvests,
            double XpPerHour,
            double ProfitPerHour,
            double ProductPerHarvest,
            double PreservationChance,
            double DoublingChance,
            double QuantityAdjustment,
            double UnmitigatedDisease,
            double UnmitigatedPest);

        internal static bool CanFitHarvest(AutoContext ctx, ItemQuantity? product)
        {
            if (product?.Item is not { } item || product.Quantity <= 0) return true;
            if (ctx.Bank?.Inventory is not { } inv) return true;
            return inv.StackCount < inv.MaxStacks || inv.Stacks.Any(stack => stack.Item == item);
        }

        internal static double GrainMillYieldPerInput(ActiveGrainMillRecipe recipe)
        {
            int inputs = recipe.Recipe.Ingredients?.Items.Sum(i => Math.Max(1, i.Quantity)) ?? 1;
            double prod = recipe.Stats?.Product.Value.Quantity > 0 ? recipe.Stats.Product.Value.Quantity : Math.Max(1, recipe.Recipe.Product.Quantity);
            return prod / Math.Max(1, inputs);
        }

        internal static bool EnsureGrainMillStockedAndStarted(AutoContext ctx, FarmingGrainMillComponent mill, ActiveGrainMillRecipe recipe, bool start)
        {
            if (!IsRecipeUnlocked(recipe.Recipe.Requirements, recipe.Recipe.DisplayRequirements, recipe.Recipe.ShowInMilestones,
                    recipe.Recipe.Category?.Requirements, recipe.Recipe.Category?.DisplayRequirements))
                return false;
            if (!ctx.ReadOnly && mill.ReadyToCollect != null && mill.ReadyToCollect.Quantity > 0 && CanFitHarvest(ctx, mill.ReadyToCollect))
                mill.CollectReadyItems();

            var reqs = recipe.Stats?.ItemCost?.Values is { Count: > 0 } statCosts
                ? statCosts.Select(node => node.Value)
                : (recipe.Recipe.Ingredients?.Items ?? (IEnumerable<ItemQuantity>)Array.Empty<ItemQuantity>());

            var inv = mill.GrainMillInventory;
            foreach (var group in reqs.Where(c => c.Item != null && c.Quantity > 0).GroupBy(c => c.Item))
            {
                int needed = group.Sum(c => c.Quantity);
                int inMill = inv?.GetQuantity(group.Key) ?? 0;
                if (inMill >= needed) continue;
                if (ctx.IsBankItemLocked(group.Key)) return false;
                int spendable = ctx.GetSpendableItemCount(group.Key);
                int missing = needed - inMill;
                if (spendable < missing) return false;
                if (!ctx.ReadOnly && start && inv != null)
                {
                    int room = Math.Max(0, inv.GetMaxStackQuantityAvailable(group.Key));
                    int desiredBatch = Math.Max(missing, Math.Min(needed * 25, 2500));
                    int transfer = Math.Min(spendable, Math.Min(room, desiredBatch));
                    if (transfer < missing) return false;
                    mill.DepositItemToGrainMill(group.Key, transfer);
                }
            }

            if (ctx.ReadOnly || !start) return true;
            if (!mill.CanCreateRecipe(recipe)) return false;
            if (mill.SelectedRecipe != recipe) mill.SelectRecipe(recipe);
            if (!mill.IsActive) mill.ToggleGrainMillTimer(true);
            return mill.IsActive || mill.SelectedRecipe == recipe;
        }

        private static readonly ConcurrentDictionary<Type, PropertyInfo[]> ChildComponentStatsProps = new();

        // Game ActionStats subclasses (e.g. FarmingActionStats) hold separate ComponentStats properties
        // such as ExperienceStats that subscribe ModifierSystem queries without being registered in ComponentStats.Stats.
        internal static void DestroyActionStats(object? statsObj)
        {
            if (statsObj is not ComponentStats stats) return;
            try
            {
                var childProps = ChildComponentStatsProps.GetOrAdd(stats.GetType(), static type => type
                    .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && typeof(ComponentStats).IsAssignableFrom(p.PropertyType))
                    .ToArray());
                foreach (var prop in childProps)
                {
                    try
                    {
                        if (prop.GetValue(stats) is ComponentStats child && !ReferenceEquals(child, stats))
                            DestroyActionStats(child);
                    }
                    catch { }
                }
                stats.Destroy();
            }
            catch { }
        }

        internal static FarmingCycleStats EstimateCropCycle(AutoContext ctx, ActiveFarmingCategory fCat, FarmingRecipe recipe)
        {
            double growMs = Math.Max(1000.0, recipe.BaseInterval);
            int regrows = Math.Max(0, recipe.Regrows);
            double regrowMs = Math.Max(0.0, recipe.RegrowInterval);
            double doubling = 0.0;
            double pres = 0.0;
            double adj = 1.0;
            double prodPerHarvest = Math.Max(0, recipe.Product.Quantity);
            double xpPerHarvest = recipe.BaseExperience;
            double disGap = 0.0;
            double pestGap = 0.0;

            var key = (fCat.Data.Id, recipe.Id);
            if (ctx.Cache.FarmingCycleEstimates.TryGetValue(key, out var cached)
                && (ModClock.UtcNow - cached.ComputedAt).TotalSeconds < 10)
            {
                return cached.Stats;
            }

            void ReadStats(FarmingActionStats stats)
            {
                if (stats.Interval.Value > 0) growMs = Math.Max(1000.0, stats.Interval.Value);
                regrows = Math.Max(0, stats.Regrows.Value);
                if (stats.RegrowInterval.Value > 0) regrowMs = stats.RegrowInterval.Value;
                doubling = Math.Clamp(stats.DoublingChance.Total.Value, 0.0, 1.0);
                pres = Math.Clamp(stats.PreservationChance.Total.Value, 0.0, 0.99);
                if (stats.ProductQuantityAdjustment.Value > 0) adj = stats.ProductQuantityAdjustment.Value;
                if (stats.Product.Value.Quantity > 0) prodPerHarvest = stats.Product.Value.Quantity;
                if (stats.Experience.XpToAdd.Value > 0) xpPerHarvest = stats.Experience.XpToAdd.Value;
                if (fCat.Data.AttractsDisease)
                    disGap = Math.Max(0.0, stats.DiseaseValue.Value - stats.DiseaseProtection.Value);
                if (fCat.Data.AttractsPests)
                    pestGap = Math.Max(0.0, stats.PestValue.Value - stats.PestProtection.Value);
            }

            var samplePlot = fCat.Plots.FirstOrDefault(p => p.IsPurchased) ?? fCat.Plots.FirstOrDefault();
            if (samplePlot != null)
            {
                FarmingActionStats? stats = null;
                try
                {
                    stats = samplePlot.CreateStats(recipe);
                    if (stats != null) ReadStats(stats);
                }
                catch { }
                finally { DestroyActionStats(stats); }
            }

            double cycleMs = Math.Max(1000.0, growMs + (double)regrows * regrowMs);
            int harvests = 1 + regrows;
            double xpPerHour = PerHour(xpPerHarvest * harvests, cycleMs);
            double outVal = recipe.Product.Quantity > 0
                ? ItemValue(recipe.Product.Item, prodPerHarvest) * harvests * (1.0 + doubling)
                : 0.0;
            double inVal = InputValue(recipe.Ingredients?.Items.Select(cost => (cost.Item, cost.Quantity))
                ?? Enumerable.Empty<(Item, int)>(), recipe.Ingredients) * (1.0 - pres);
            double profitPerHour = PerHour(outVal - inVal, cycleMs);
            var result = new FarmingCycleStats(growMs, cycleMs, harvests, xpPerHour, profitPerHour, prodPerHarvest, pres, doubling, adj, disGap, pestGap);
            ctx.Cache.FarmingCycleEstimates[key] = (ModClock.UtcNow, result);
            return result;
        }

        internal static string FormatFlowerBonus(FarmingRecipe recipe)
        {
            if (recipe.BonusesWhenGrown?.Component is not { Count: > 0 } mods) return "Passive buff";
            var parts = new List<string>();
            foreach (var m in mods)
            {
                string name = m.Stat?.Name ?? "";
                bool neg = m.Kind == ModifierKind.Negative;
                double v = neg ? -Math.Abs(m.Value) : m.Value;
                if (name.Contains("ProductQuantity", StringComparison.OrdinalIgnoreCase)) parts.Add($"+{Math.Abs(v):P0} Yield");
                else if (name.Contains("PercentXPGained", StringComparison.OrdinalIgnoreCase)) parts.Add($"+{Math.Abs(v):P0} XP");
                else if (name.Contains("DiseaseProtection", StringComparison.OrdinalIgnoreCase)) parts.Add($"+{Math.Abs(v):N0} Disease def");
                else if (name.Contains("PestProtection", StringComparison.OrdinalIgnoreCase)) parts.Add($"+{Math.Abs(v):N0} Pest def");
                else if (name.Contains("CompostPreservation", StringComparison.OrdinalIgnoreCase)) parts.Add($"+{Math.Abs(v):P0} Compost save");
                else if (name.Contains("AutomationCost", StringComparison.OrdinalIgnoreCase)) parts.Add($"-{Math.Abs(v):P0} Wine cost");
                else parts.Add($"{name} {(v >= 0 ? "+" : "-")}{Math.Abs(v):0.##}");
            }
            return parts.Count > 0 ? string.Join(", ", parts) : "Passive buff";
        }

        internal static bool IsCompostInputSafe(AutoContext ctx, FarmingRecipe recipe, bool explicitlyWanted)
        {
            if (recipe.Ingredients?.Items is not { Count: > 0 } costs) return true;
            foreach (var group in costs.GroupBy(c => c.Item))
            {
                if (ctx.IsBankItemLocked(group.Key)) return false;
                if (!explicitlyWanted && group.Key.LocalId == "Coal")
                {
                    int needed = group.Sum(c => c.Quantity);
                    bool coalReserved = ctx.ReservedItemCount(group.Key) > 0
                        || ctx.ReservedRecipeItemCount(group.Key) > 0
                        || ctx.QuestReservedItemCount(group.Key) > 0
                        || ctx.Cache.PlannedSupplyTargets.ContainsKey(group.Key);
                    if (coalReserved || ctx.GetSpendableItemCount(group.Key) < needed + 500)
                        return false;
                }
            }
            return true;
        }

        private static bool TryBuyFarmingShopUpgrades(AutoContext ctx, FarmingEntity entity, FarmingControls controls)
        {
            if (ctx.ReadOnly || !ctx.AutoPrepare || !controls.BuyUpgrades || ModVersion.ReducedSafeMode || ctx.Shop?.Shop is not { } shop)
                return false;
            bool isFocusedFarming = string.Equals(AutomationConfigStore.Settings.FocusSkillId, entity.Id, StringComparison.OrdinalIgnoreCase);
            bool allowOwnUpcoming = isFocusedFarming && ctx.Cache.ReservedFocusItems.Count == 0;
            long walletGp = ctx.Cache.GoldCurrency != null ? ctx.GetCurrencyCount(ctx.Cache.GoldCurrency) : 0;
            long availableGp = AutomationBudget.Available(entity.Id, walletGp, ctx.ReservedUpgradeGold, skillUpgrade: true);

            int AvailableShopInput(Item item)
            {
                if (!allowOwnUpcoming) return ctx.GetSpendableItemCount(item);
                long held = (long)ctx.ReservedActiveGoalCount(item)
                    + ctx.QuestReservedItemCount(item)
                    + ctx.ReservedGearInputCount(item)
                    + ctx.Cache.ReservedRecipeItems.GetValueOrDefault(item);
                return (int)Math.Max(0L, ctx.GetUsableItemCount(item) - held);
            }

            var candidates = ctx.Cache.SkillShopUpgrades
                .Where(entry => !entry.IsGeneral
                    && string.Equals(entry.SkillLocalId, "Farming", StringComparison.OrdinalIgnoreCase)
                    && !shop.IsPurchased(entry.Purchase)
                    && entry.Purchase.DefaultBuyLimit == 1)
                .Select(entry => (
                    Purchase: entry.Purchase,
                    CostGp: AutomationBudget.GoldCost(entry.Purchase.Costs.Currencies),
                    Benefit: FocusSupplyPlanner.ScoreSkillShopUpgrade(ctx, entry.Purchase, entity)))
                .OrderByDescending(c => c.Benefit > 0.01)
                .ThenByDescending(c => c.Benefit)
                .ThenBy(c => c.CostGp)
                .ThenBy(c => c.Purchase.Id, StringComparer.Ordinal)
                .ToArray();

            bool boughtAny = false;
            foreach (var candidate in candidates)
            {
                var purchase = candidate.Purchase;
                if (!AutoContext.AreMet(purchase.Requirements) || !AutoContext.AreMet(purchase.DisplayRequirements)) continue;
                var category = purchase.Subcategory?.Category ?? purchase.Category;
                if (category != null && (!AutoContext.AreMet(category.Requirements) || !AutoContext.AreMet(category.DisplayRequirements))) continue;
                if (purchase.Costs.Items.Any(cost => ctx.IsBankItemLocked(cost.Item))) continue;
                bool itemsReady = purchase.Costs.Items.GroupBy(cost => cost.Item)
                    .All(group => AvailableShopInput(group.Key) >= group.Sum(cost => (long)cost.Quantity));
                if (!itemsReady) continue;
                if (candidate.CostGp > availableGp) continue;
                bool otherReady = purchase.Costs.Currencies.All(cost =>
                    cost.Currency.LocalId == "GoldPieces" || ctx.GetCurrencyCount(cost.Currency) >= cost.Quantity);
                if (!otherReady) continue;

                string name = purchase.DisplayName?.Text ?? purchase.LocalId;
                if (FocusSupplyPlanner.TryPurchaseShopUpgrade(ctx, shop, purchase, entity.Id, candidate.CostGp, name,
                    reserveGold: ctx.ReservedUpgradeGold, progression: false, skillUpgrade: true, allowUpcomingSpend: allowOwnUpcoming))
                {
                    boughtAny = true;
                    walletGp = ctx.Cache.GoldCurrency != null ? ctx.GetCurrencyCount(ctx.Cache.GoldCurrency) : 0;
                    availableGp = AutomationBudget.Available(entity.Id, walletGp, ctx.ReservedUpgradeGold, skillUpgrade: true);
                }
            }
            return boughtAny;
        }

        public static string HandleFarming(AutoContext ctx, FarmingEntity entity, bool guildAutoEnabled, FarmingControls controls, FocusSupplyRequest? focusReq = null)
        {
            var farming = entity.Passive;
            bool allowExpansion = entity.Id != AutomationConfigStore.Settings.FocusSkillId
                || ctx.Cache.CurrentFocusWork == FocusWork.Upgrades;
            TryBuyFarmingShopUpgrades(ctx, entity, controls);
            var mill = entity.GrainMill;
            int seedReserve = Math.Clamp(controls.SeedReserve, 0, 100000);
            int compostReserve = Math.Clamp(controls.CompostReserve, 0, 100000);
            string millBlocker = "";
            string millStatus = "";
            if (mill != null && controls.GrainMill)
            {
                if (mill.ReadyToCollect != null && mill.ReadyToCollect.Quantity > 0 && CanFitHarvest(ctx, mill.ReadyToCollect))
                    mill.CollectReadyItems();
                long MillNeed(ActiveGrainMillRecipe r)
                {
                    if (r.Recipe.Product.Item is not { } prod) return 0;
                    long need = (long)ctx.ReservedItemCount(prod)
                        + ctx.ReservedRecipeItemCount(prod)
                        + ctx.QuestReservedItemCount(prod)
                        + ctx.ReservedGearInputCount(prod)
                        + ctx.Cache.PlannedSupplyTargets.GetValueOrDefault(prod);
                    return Math.Max(0L, need - ctx.GetUsableItemCount(prod));
                }
                if (mill.IsActive && mill.SelectedRecipe is { } runningMill)
                {
                    // Ensure buffered inventory stays topped up while running
                    EnsureGrainMillStockedAndStarted(ctx, mill, runningMill, start: true);
                    millStatus = runningMill.Recipe.DisplayName?.Text ?? runningMill.Recipe.LocalId;
                }
                else if (focusReq == null && ctx.AutoPrepare && !mill.IsActive)
                {
                    var unlockedMill = mill.ActiveRecipes.Values
                        .Where(r => IsRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones,
                            r.Recipe.Category?.Requirements, r.Recipe.Category?.DisplayRequirements))
                        .ToList();
                    var millRecipe = unlockedMill
                        .OrderByDescending(r => MillNeed(r) > 0 ? 1 : 0)
                        .ThenByDescending(MillNeed)
                        .ThenByDescending(GrainMillYieldPerInput)
                        .ThenByDescending(r => r.Stats.Experience.XpToAdd.Value > 0 ? r.Stats.Experience.XpToAdd.Value : r.Recipe.BaseExperience)
                        .FirstOrDefault(r => EnsureGrainMillStockedAndStarted(ctx, mill, r, start: false));
                    if (millRecipe != null && EnsureGrainMillStockedAndStarted(ctx, mill, millRecipe, start: true))
                        millStatus = millRecipe.Recipe.DisplayName?.Text ?? millRecipe.Recipe.LocalId;
                    else if (unlockedMill.Count > 0)
                    {
                        var sampleMill = unlockedMill.OrderByDescending(MillNeed).ThenByDescending(GrainMillYieldPerInput).First();
                        var missingMill = sampleMill.Recipe.Ingredients?.Items
                            .Where(c => c.Item != null && (mill.GrainMillInventory?.GetQuantity(c.Item) ?? 0) + ctx.GetSpendableItemCount(c.Item) < c.Quantity)
                            .Select(c => (c.Item, c.Quantity - (mill.GrainMillInventory?.GetQuantity(c.Item) ?? 0))).ToArray();
                        if (missingMill is { Length: > 0 })
                        {
                            string missDesc = ctx.DescribeMissing(missingMill, null);
                            if (missDesc.Length > 0) millBlocker = "Grain Mill needs " + missDesc;
                        }
                    }
                }
            }
            ctx.Cache.GrainMillSummary = millStatus.Length > 0 ? "Milling " + millStatus : millBlocker;

            // Collect ordered Mastery Guild crop targets when guildAutoEnabled is ON (plus Focus / Manual target crop if requested)
            var manualPreferred = new List<FarmingRecipe>();
            var focusPreferred = new List<FarmingRecipe>();
            var directPreferred = new List<FarmingRecipe>();
            var dropPreferred = new List<FarmingRecipe>();
            bool wantMoney = false;
            string? manualKey = ctx.GetManualTarget(entity.Id);
            bool hasManualPin = !string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase);
            string summaryTier = hasManualPin ? manualKey == "BEST_GP" ? "Most profit per hour" : "Best XP per hour"
                : focusReq != null ? $"Helping {focusReq.ForSkillName}" : "Growing";

            if (hasManualPin)
            {
                if (manualKey!.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase)) wantMoney = true;
                else if (!manualKey.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var fc in farming.ActiveCategories.Values)
                    {
                        var pin = fc.Recipes.FirstOrDefault(r => r.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase));
                        if (pin != null) manualPreferred.Add(pin);
                    }
                }
            }

            if (!hasManualPin && focusReq != null)
            {
                if (focusReq.TargetItem != null) ctx.TryOpenContainersFor(focusReq.ContainerOutput ?? focusReq.TargetItem, includeTarget: false);
                foreach (var fc in farming.ActiveCategories.Values)
                {
                    foreach (var rec in fc.Recipes)
                    {
                        if ((!string.IsNullOrEmpty(focusReq.PreferredRecipeId) && rec.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase))
                            || (focusReq.TargetItem != null && rec.Product.Quantity > 0 && rec.Product.Item == focusReq.TargetItem))
                        {
                            focusPreferred.Add(rec);
                        }
                    }
                }
            }

            var taskPlan = !hasManualPin && guildAutoEnabled && focusReq == null
                ? FarmingTaskPlan(ctx, entity, controls) : (Task: (ActiveMasteryGuildTask?)null, Crops: Array.Empty<FarmingRecipe>(), Compost: (Item?)null);
            if (taskPlan.Compost != null) ctx.TryOpenContainersFor(taskPlan.Compost);
            if (taskPlan.Task?.Task.TriggerGoal is AutomationCostsConsumedTrigger farmCostTrigger && farmCostTrigger.Item != null)
                ctx.TryOpenContainersFor(farmCostTrigger.Item);
            ctx.Cache.FarmingTaskStatus = PassiveTaskStatus(taskPlan.Task);
            if (!hasManualPin && guildAutoEnabled)
            {
                string? firstIncompleteTier = null;
                foreach (var cat in AutoContext.GetOrderedCategories(entity.MasteryGuild))
                {
                    if (cat.CompletedTasks >= cat.TotalTasks || !AutoContext.AreMet(cat.Category.Requirements)) continue;
                    firstIncompleteTier ??= AutoContext.ShortTier(cat.Category.DisplayName?.Text);
                    int beforeDirect = directPreferred.Count;
                    int beforeDrop = dropPreferred.Count;
                    foreach (var task in GetOrderedTasksForSkill(ctx, entity, cat)
                        .OrderBy(t => TaskKindTierOrder(AutoContext.ClassifyTaskForSkill(entity, t))))
                    {
                        ctx.PrepareToolbeltForTask(task, entity.Toolbelt, entity.ToolbeltEquipping);
                        var kind = AutoContext.ClassifyTaskForSkill(entity, task);
                        if (kind == TaskKind.SpecificDirect)
                        {
                            if (task.Task.Goal is HarvestRecipeGoal hrg && hrg.Recipe != null) directPreferred.Add(hrg.Recipe);
                            else if (task.Task.Goal is PlantRecipeGoal prg && prg.Recipe != null) directPreferred.Add(prg.Recipe);
                            else if (task.Task.ConditionGoal is FarmingRecipeHarvestedStatisticCondition frc && frc.Recipe != null) directPreferred.Add(frc.Recipe);
                            else if (task.Task.TriggerGoal is RecipePlantedTrigger rp && rp.Recipe != null) directPreferred.Add(rp.Recipe);
                            else if (task.Task.TriggerGoal is RecipeGrownTrigger rg && rg.Recipe != null) directPreferred.Add(rg.Recipe);
                            else if (task.Task.TriggerGoal is RecipeHarvestedTrigger rh && rh.Recipe != null) directPreferred.Add(rh.Recipe);
                            else if (task.Task.TriggerGoal is RecipeWateredTrigger rw && rw.Recipe != null) directPreferred.Add(rw.Recipe);
                        }
                        else if (kind == TaskKind.ConcreteDrop)
                        {
                            var ti = AutoContext.ExtractTargetItem(task);
                            ctx.TryOpenContainersFor(ti);
                            if (ti != null)
                            {
                                foreach (var fc in farming.ActiveCategories.Values)
                                {
                                    var match = fc.Recipes.FirstOrDefault(r => r.Product.Quantity > 0 && r.Product.Item == ti);
                                    if (match != null) dropPreferred.Add(match);
                                }
                            }
                        }
                        else if (kind == TaskKind.Money)
                        {
                            wantMoney = true;
                        }
                    }
                    if (directPreferred.Count > beforeDirect || dropPreferred.Count > beforeDrop)
                        break;
                }
                if (focusReq == null && !string.IsNullOrEmpty(firstIncompleteTier))
                    summaryTier = firstIncompleteTier;
            }

            // Buy seeds from Shop ONLY with spendable GP (never spends Shop Upgrade Reserve!)
            if (ctx.AutoPrepare && controls.BuySeeds && (focusReq != null || controls.Plant))
            {
                var preferredCrops = focusReq != null ? focusPreferred.AsEnumerable()
                    : manualPreferred.Concat(directPreferred).Concat(dropPreferred);
                if (focusReq == null && !string.IsNullOrEmpty(controls.CropId))
                    preferredCrops = farming.ActiveCategories.Values.SelectMany(c => c.Recipes)
                        .Where(recipe => recipe.Id == controls.CropId && AutoContext.AreMet(recipe.Requirements)
                            && AutoContext.AreMet(recipe.DisplayRequirements));
                foreach (var pref in preferredCrops.Distinct().Take(3))
                {
                    if (pref.Ingredients == null || pref.Category?.LocalId == "CompostBins") continue;
                    foreach (var iq in pref.Ingredients.Items)
                    {
                        int target = iq.Quantity + seedReserve;
                        if (ctx.GetSpendableItemCount(iq.Item) < target && !ctx.IsBankItemLocked(iq.Item))
                            ctx.TryAcquireMissingIngredient(iq.Item, target);
                    }
                }
            }

            int spendableTotalCompost = farming.CompostItems.Where(ci => !ctx.IsBankItemLocked(ci))
                .Sum(ci => Math.Max(0, ctx.GetSpendableItemCount(ci) - compostReserve));
            int spendableHighCompost = farming.CompostItems.Where(ci => !ctx.IsBankItemLocked(ci)
                    && ci.LocalId is "Coalmpost" or "UltraCompost" or "SuperCompost" or "Compost")
                .Sum(ci => Math.Max(0, ctx.GetSpendableItemCount(ci) - compostReserve));

            static double ScoreCompostForPlot(Item item, FarmingRecipe plant, ActiveFarmingCategory cat, bool highTierScarce)
            {
                if (!item.Capabilities.TryGet<CompostCapability>(out _)) return -1;
                bool longOrRegrow = cat.Data.LocalId is "Trees" or "Orchard" || plant.Regrows > 0 || plant.BaseInterval >= 14_400_000;
                return item.LocalId switch
                {
                    // Coalmpost cuts interval by 50%, adds +50% XP and +50% yield: massive value on Trees/Orchards/Herbs
                    "Coalmpost" => longOrRegrow ? 900 : (highTierScarce ? 120 : 620),
                    "UltraCompost" => longOrRegrow ? 800 : (highTierScarce ? 150 : 600),
                    "SuperCompost" => longOrRegrow ? 650 : (highTierScarce ? 180 : 480),
                    "Compost" => longOrRegrow ? 520 : (highTierScarce ? 200 : 420),
                    "Fertiliser" => 350,
                    _ => Math.Max(100, item.SellsFor.Quantity)
                };
            }

            Item? PickBestOwnedCompost(FarmingRecipe plant, ActiveFarmingCategory cat)
            {
                bool highTierScarce = spendableHighCompost > 0 && spendableHighCompost <= 8 && spendableTotalCompost > spendableHighCompost + 8;
                Item? best = null;
                double bestScore = -1;
                foreach (var ci in farming.CompostItems)
                {
                    if (ctx.IsBankItemLocked(ci) || ctx.GetSpendableItemCount(ci) <= compostReserve
                        || (!string.IsNullOrEmpty(controls.CompostId) && ci.Id != controls.CompostId)) continue;
                    double sc = ci == taskPlan.Compost ? 10000 : ScoreCompostForPlot(ci, plant, cat, highTierScarce);
                    if (sc > bestScore) { bestScore = sc; best = ci; }
                }
                return best;
            }

            int activeGrowing = 0;
            int wateredGrowing = 0;
            int bonusActiveCount = 0;
            var growingCrops = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
            var activeFlowerBonuses = new List<string>();
            int plantedCount = 0;
            int compostedCount = 0;
            int harvestedCount = 0;
            int waitingPlots = 0;
            var seedBlockers = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            var bankFullItems = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            bool boughtPlot = false;
            bool eligiblePlot = false;
            bool eligibleCrop = false;
            bool harvestReady = false;
            bool hasStarterPlot = farming.ActiveCategories.Values.SelectMany(cat => cat.Plots).Any(p => p.IsPurchased);
            long heldPlotGpCost = 0;
            long walletGp = ctx.Cache.GoldCurrency != null ? ctx.GetCurrencyCount(ctx.Cache.GoldCurrency) : 0;

            foreach (var fCat in farming.ActiveCategories.Values)
            {
                if (!AutoContext.AreMet(fCat.Data.Requirements) || !AutoContext.AreMet(fCat.Data.DisplayRequirements))
                    continue;

                bool useDirect = directPreferred.Count > 0;
                bool useDrop = !useDirect && dropPreferred.Count > 0;
                bool useMoney = !useDirect && !useDrop && wantMoney;

                var catRecipes = RankCategoryRecipes(ctx, entity, fCat, controls, focusReq, useMoney,
                    manualPreferred, focusPreferred, taskPlan.Crops,
                    useDirect ? directPreferred : null,
                    useDrop ? dropPreferred : null);
                eligibleCrop |= catRecipes.Count > 0;

                foreach (var plot in fCat.Plots)
                {
                    if (!plot.IsPurchased)
                    {
                        bool starterPlot = !hasStarterPlot;
                        using var upgrade = starterPlot
                            ? AutomationBudget.EnterStarter(entity.Id)
                            : AutomationBudget.Enter(entity.Id, ctx.ReservedUpgradeGold, skillUpgrade: true);
                        bool elig = ctx.AutoPrepare && allowExpansion && controls.BuyPlots && !boughtPlot && (focusReq == null || catRecipes.Count > 0) &&
                            AutoContext.AreMet(plot.Plot.Requirements) &&
                            AutoContext.AreMet(plot.Plot.DisplayRequirements) &&
                            plot.Plot.Costs != null;
                        eligiblePlot |= elig;
                        if (elig)
                        {
                            if (ctx.CanPayTransaction(farming.GetCostsTransaction(plot.Plot.Costs!)))
                            {
                                plot.Purchase();
                                boughtPlot = plot.IsPurchased;
                                if (boughtPlot)
                                {
                                    hasStarterPlot = true;
                                    ctx.Cache.ClearFarmingCycleCache();
                                    ctx.Cache.LastFocusPlanKey = int.MinValue;
                                }
                            }
                            else if (!starterPlot && ctx.ReservedUpgradeGold > 0 && heldPlotGpCost == 0)
                            {
                                long gpCost = AutomationBudget.GoldCost(plot.Plot.Costs?.Currencies);
                                if (gpCost > 0 && gpCost <= AutomationBudget.Available(entity.Id, walletGp, 0, skillUpgrade: true)
                                    && gpCost > ctx.GetSpendableGold())
                                    heldPlotGpCost = gpCost;
                            }
                        }
                        if (!plot.IsPurchased) continue;
                    }

                    harvestReady |= plot.CanHarvest;
                    if (controls.Harvest && plot.CanHarvest)
                    {
                        var prod = plot.ReadyToHarvestProduct;
                        if (!CanFitHarvest(ctx, prod))
                        {
                            if (prod?.Item is { } fullItem)
                                bankFullItems.Add(fullItem.DisplayName?.Singular ?? fullItem.LocalId);
                        }
                        else
                        {
                            plot.Harvest();
                            if (!plot.CanHarvest)
                            {
                                harvestedCount++;
                                spendableTotalCompost = farming.CompostItems.Where(ci => !ctx.IsBankItemLocked(ci))
                                    .Sum(ci => Math.Max(0, ctx.GetSpendableItemCount(ci) - compostReserve));
                                spendableHighCompost = farming.CompostItems.Where(ci => !ctx.IsBankItemLocked(ci)
                                        && ci.LocalId is "Coalmpost" or "UltraCompost" or "SuperCompost" or "Compost")
                                    .Sum(ci => Math.Max(0, ctx.GetSpendableItemCount(ci) - compostReserve));
                            }
                            else if (prod?.Item is { } fullItem)
                            {
                                bankFullItems.Add(fullItem.DisplayName?.Singular ?? fullItem.LocalId);
                            }
                        }
                    }

                    FarmingRecipe? chosenPlant = null;
                    if (plot.State.CanPlant && controls.Plant)
                    {
                        if (ctx.AutoPrepare && catRecipes.Count > 0 && fCat.Data.LocalId is not ("CompostBins" or "MillFarm")
                            && !catRecipes.Any(r => CanPlantWithReserve(ctx, r.Ingredients, seedReserve)))
                        {
                            var seedCandidate = catRecipes.FirstOrDefault(r => r.Ingredients?.Items.All(c => !ctx.IsBankItemLocked(c.Item)) == true);
                            if (seedCandidate?.Ingredients is { } seedCosts)
                                foreach (var group in seedCosts.Items.GroupBy(c => c.Item))
                                {
                                    int target = (int)Math.Min(int.MaxValue, group.Sum(c => (long)c.Quantity) + seedReserve);
                                    if (ctx.GetSpendableItemCount(group.Key) >= target) continue;
                                    if (controls.SourceSeeds) ctx.TryOpenContainersFor(group.Key, includeTarget: false);
                                    if (controls.BuySeeds && ctx.GetSpendableItemCount(group.Key) < target)
                                        ctx.TryAcquireMissingIngredient(group.Key, target);
                                }
                        }
                        foreach (var r in catRecipes)
                        {
                            if (fCat.Data.LocalId == "CompostBins")
                            {
                                bool explicitPin = manualPreferred.Contains(r) || focusPreferred.Contains(r)
                                    || taskPlan.Crops.Contains(r) || controls.CropId == r.Id;
                                if (!IsCompostInputSafe(ctx, r, explicitPin)) continue;
                            }
                            int reserveRequired = fCat.Data.LocalId == "CompostBins" ? 0 : seedReserve;
                            if (!CanPlantWithReserve(ctx, r.Ingredients, reserveRequired)) continue;
                            if (plot.SelectedRecipe?.Recipe != r) plot.SelectRecipe(r);
                            if (plot.CanAffordSelectedRecipe() && plot.CanPlantSelectedRecipe())
                            {
                                chosenPlant = r;
                                break;
                            }
                        }
                    }

                    // Apply best owned compost in Bank (keeping at least reserve in Bank) BEFORE planting
                    if (controls.Compost && chosenPlant != null && fCat.Data.CanCompost && !plot.CurrentCompost.HasValue)
                    {
                        var bestCompost = PickBestOwnedCompost(chosenPlant, fCat);
                        if (bestCompost != null)
                        {
                            if (plot.SelectedCompost != bestCompost)
                                plot.SelectCompost(bestCompost);
                            if (plot.CanCompost)
                            {
                                plot.Compost();
                                compostedCount++;
                            }
                        }
                    }

                    if (plot.State.CanPlant && chosenPlant != null)
                    {
                        int reserveRequired = fCat.Data.LocalId == "CompostBins" ? 0 : seedReserve;
                        if (plot.SelectedRecipe?.Recipe != chosenPlant)
                            plot.SelectRecipe(chosenPlant);
                        if (CanPlantWithReserve(ctx, chosenPlant.Ingredients, reserveRequired) && plot.CanAffordSelectedRecipe() && plot.CanPlantSelectedRecipe())
                        {
                            plot.Plant();
                            if (plot.PlantedRecipe?.Recipe == chosenPlant)
                            {
                                plantedCount++;
                                ctx.Cache.LastFarmingCropByCategory[fCat.Data.Id] = chosenPlant.Id;
                            }
                        }
                    }

                    if (plot.PlantedRecipe is { } planted)
                    {
                        if (controls.Water && fCat.Data.CanWater && plot.CanWater) plot.Water();
                        if (plot.State.ProvidedBonuses != null && plot.State.ProvidedBonusesMultiplier > 0)
                        {
                            bonusActiveCount++;
                            activeFlowerBonuses.Add((planted.Recipe.DisplayName?.Text ?? planted.Recipe.LocalId) + " (" + FormatFlowerBonus(planted.Recipe) + ")");
                        }
                        else if (!plot.CanHarvest)
                        {
                            activeGrowing++;
                            if (fCat.Data.CanWater && plot.IsWatered) wateredGrowing++;
                            string crop = planted.Recipe.DisplayName?.Text ?? planted.Recipe.LocalId;
                            growingCrops[crop] = growingCrops.GetValueOrDefault(crop) + 1;
                        }
                    }
                    else if (controls.Plant && plot.State.CanPlant)
                    {
                        waitingPlots++;
                        var firstCandidate = fCat.Data.LocalId == "CompostBins"
                            ? catRecipes.FirstOrDefault(r => IsCompostInputSafe(ctx, r, explicitlyWanted: false)) ?? catRecipes.FirstOrDefault()
                            : catRecipes.FirstOrDefault();
                        if (firstCandidate?.Ingredients is { } costs)
                        {
                            int reserveRequired = fCat.Data.LocalId == "CompostBins" ? 0 : seedReserve;
                            var missing = ctx.DescribeMissing(costs.Items.GroupBy(cost => cost.Item)
                                .Select(group => (group.Key, group.Sum(cost => cost.Quantity) + reserveRequired)), costs.Currencies);
                            if (missing.Length > 0) seedBlockers.Add(missing);
                        }
                    }
                }
            }

            var blockers = new List<string>();
            if (bankFullItems.Count > 0)
                blockers.Add("Bank full (cannot harvest " + string.Join(", ", bankFullItems.Take(2)) + ")");
            if (seedBlockers.Count > 0)
                blockers.Add("Need " + string.Join(", ", seedBlockers.Take(3)));
            if (heldPlotGpCost > 0)
                blockers.Add($"Held for focus upgrade ({heldPlotGpCost:N0} GP needed)");
            if (millBlocker.Length > 0)
                blockers.Add(millBlocker);
            ctx.Cache.FarmingBlockerSummary = string.Join(" · ", blockers);

            string idleReason = "";
            if (activeGrowing == 0 && bonusActiveCount == 0 && plantedCount == 0 && harvestedCount == 0)
            {
                if (!hasStarterPlot)
                    idleReason = !controls.BuyPlots || !ctx.AutoPrepare ? "No plot purchased. Plot buying is turned off."
                        : eligiblePlot ? "No affordable plot. Check plot costs and spending limits."
                        : "No plot purchased. Available plots are locked.";
                else if (bankFullItems.Count > 0) idleReason = "Bank full; free a slot to harvest.";
                else if (harvestReady && !controls.Harvest) idleReason = "Crops are ready. Auto harvest is turned off.";
                else if (!controls.Plant) idleReason = "Auto plant is turned off.";
                else if (!eligibleCrop) idleReason = "The selected crop is locked or no crop is unlocked for these plots.";
                else if (seedBlockers.Count > 0) idleReason = "Waiting for seeds or planting supplies.";
                else if (waitingPlots > 0) idleReason = "Empty plots are waiting for an eligible crop.";
            }
            string waiting = waitingPlots > 0 ? $" · {waitingPlots} empty" : "";
            if (bankFullItems.Count > 0) waiting += " · Bank full for " + string.Join(", ", bankFullItems.Take(2));
            if (seedBlockers.Count > 0) waiting += " · Need " + string.Join(", ", seedBlockers.Take(3));
            if (heldPlotGpCost > 0) waiting += $" · Held for focus upgrade ({heldPlotGpCost:N0} GP needed)";
            if (millStatus.Length > 0) waiting += $" · Mill: {millStatus}";
            else if (millBlocker.Length > 0) waiting += " · " + millBlocker;
            string cropNames = string.Join(", ", growingCrops.Take(3).Select(crop => $"{crop.Value} {crop.Key}"));
            string growing = growingCrops.Count > 0
                ? $"{activeGrowing} growing ({cropNames}{(growingCrops.Count > 3 ? ", …" : "")}), {wateredGrowing} watered"
                : bonusActiveCount > 0 ? $"{bonusActiveCount} {(bonusActiveCount == 1 ? "flower bonus" : "flower bonuses")} active"
                : "0 growing";
            if (growingCrops.Count > 0 && bonusActiveCount > 0)
                growing += $" · {bonusActiveCount} {(bonusActiveCount == 1 ? "flower" : "flowers")} active";
            if (idleReason.Length > 0) waiting += " · " + idleReason;
            return $"{summaryTier}: {growing} · {plantedCount} newly planted · {compostedCount} composted · {harvestedCount} harvested{waiting}";
        }

        internal static List<FarmingRecipe> RankCategoryRecipes(
            AutoContext ctx,
            FarmingEntity entity,
            ActiveFarmingCategory fCat,
            FarmingControls controls,
            FocusSupplyRequest? focusReq,
            bool globalMoney,
            ICollection<FarmingRecipe>? manualPreferred = null,
            ICollection<FarmingRecipe>? focusPreferred = null,
            ICollection<FarmingRecipe>? taskCrops = null,
            ICollection<FarmingRecipe>? directPreferred = null,
            ICollection<FarmingRecipe>? dropPreferred = null)
        {
            string strategy = globalMoney ? "BEST_GP" : controls.GetCategoryStrategy(fCat.Data.Id, fCat.Data.LocalId);
            string? lastCropId = ctx.Cache.LastFarmingCropByCategory.GetValueOrDefault(fCat.Data.Id);
            string catLocal = fCat.Data.LocalId;
            bool isFlowers = catLocal == "Flowers";
            bool isCompostBins = catLocal == "CompostBins";

            var statsByRecipe = new Dictionary<FarmingRecipe, FarmingCycleStats>();
            FarmingCycleStats GetStats(FarmingRecipe r) =>
                statsByRecipe.TryGetValue(r, out var cached) ? cached : statsByRecipe[r] = EstimateCropCycle(ctx, fCat, r);

            double avgDiseaseDeficit = 0.0;
            double avgPestDeficit = 0.0;
            bool nativeAutoEnabled = false;
            if (isFlowers)
            {
                int vulnDis = 0, vulnPest = 0;
                foreach (var cat in entity.Passive.ActiveCategories.Values)
                {
                    foreach (var p in cat.Plots)
                    {
                        if (!p.IsPurchased) continue;
                        if (p.AutoPlant || p.AutoHarvest || p.AutoWater || p.AutoCompost) nativeAutoEnabled = true;
                        if (p.PlantedRecipe?.Stats is { } st)
                        {
                            if (cat.Data.AttractsDisease) { avgDiseaseDeficit += Math.Max(0, st.DiseaseValue.Value - st.DiseaseProtection.Value); vulnDis++; }
                            if (cat.Data.AttractsPests) { avgPestDeficit += Math.Max(0, st.PestValue.Value - st.PestProtection.Value); vulnPest++; }
                        }
                    }
                }
                if (vulnDis > 0) avgDiseaseDeficit /= vulnDis;
                if (vulnPest > 0) avgPestDeficit /= vulnPest;
            }

            double ScoreFlowerBonus(FarmingRecipe r)
            {
                double score = 0;
                if (r.BonusesWhenGrown?.Component is { Count: > 0 } mods)
                {
                    foreach (var m in mods)
                    {
                        string stat = m.Stat?.Name ?? "";
                        if (stat.Contains("PercentXPGained", StringComparison.OrdinalIgnoreCase))
                            score += strategy == "BEST_XP" ? m.Value * 1000.0 : m.Value * 450.0;
                        else if (stat.Contains("ProductQuantity", StringComparison.OrdinalIgnoreCase))
                            score += (strategy is "BEST_GP" or "SUPPLY_NEEDED" ? 900.0 : 650.0) * m.Value;
                        else if (stat.Contains("PestProtection", StringComparison.OrdinalIgnoreCase))
                            score += Math.Max(0.15 * m.Value, Math.Min(m.Value, Math.Max(8.0, avgPestDeficit)) * (strategy == "BEST_XP" ? 1.5 : 4.2));
                        else if (stat.Contains("DiseaseProtection", StringComparison.OrdinalIgnoreCase))
                            score += Math.Max(0.15 * m.Value, Math.Min(m.Value, Math.Max(8.0, avgDiseaseDeficit)) * (strategy == "BEST_XP" ? 1.5 : 4.0));
                        else if (stat.Contains("CompostPreservation", StringComparison.OrdinalIgnoreCase))
                            score += controls.Compost ? m.Value * 220.0 : m.Value * 40.0;
                        else if (stat.Contains("AutomationCost", StringComparison.OrdinalIgnoreCase))
                            score += nativeAutoEnabled ? Math.Abs(m.Value) * 400.0 : Math.Abs(m.Value) * 30.0;
                    }
                }
                return score + GetStats(r).XpPerHour * 0.05;
            }

            int spendableCompostCount = isCompostBins || catLocal == "Allotments"
                ? entity.Passive.CompostItems.Where(ci => !ctx.IsBankItemLocked(ci)).Sum(ci => ctx.GetSpendableItemCount(ci))
                : 0;

            double ProfitRate(FarmingRecipe r)
            {
                if (isFlowers) return ScoreFlowerBonus(r);
                return GetStats(r).ProfitPerHour;
            }
            double XpRate(FarmingRecipe r)
            {
                if (isFlowers && strategy == "BEST_XP") return ScoreFlowerBonus(r);
                return GetStats(r).XpPerHour;
            }
            long SupplyDeficit(FarmingRecipe r)
            {
                if (r.Product.Quantity <= 0 || r.Product.Item is not { } prod) return 0;
                long need = (long)ctx.ReservedItemCount(prod)
                    + ctx.ReservedRecipeItemCount(prod)
                    + ctx.QuestReservedItemCount(prod)
                    + ctx.ReservedGearInputCount(prod)
                    + ctx.Cache.PlannedSupplyTargets.GetValueOrDefault(prod);
                if (need <= 0 && catLocal == "MillFarm" && entity.GrainMill != null && controls.GrainMill)
                {
                    foreach (var mr in entity.GrainMill.ActiveRecipes.Values)
                        if (mr.Recipe.Ingredients?.Items.Any(i => i.Item == prod) == true
                            && mr.Recipe.Product.Item is { } millOut
                            && (ctx.ReservedItemCount(millOut) + ctx.Cache.PlannedSupplyTargets.GetValueOrDefault(millOut) > ctx.GetUsableItemCount(millOut)))
                            need = Math.Max(need, 200);
                }
                if (need <= 0 && catLocal == "Allotments" && controls.Compost && spendableCompostCount < 20)
                {
                    if (prod.LocalId == "Cabbage" && (ctx.Cache.ItemByLocalId.GetValueOrDefault("Duskleaf") is { } dl && ctx.GetSpendableItemCount(dl) >= 100)
                        && (ctx.Cache.ItemByLocalId.GetValueOrDefault("Charcoal") is { } ch && ctx.GetSpendableItemCount(ch) >= 50))
                        return 500;
                    if (prod.LocalId == "Corn" && ctx.Cache.ItemByLocalId.GetValueOrDefault("Charcoal") is { } ch2 && ctx.GetSpendableItemCount(ch2) >= 20)
                        return 400;
                    if (prod.LocalId == "Onion")
                        return 300;
                }
                if (need <= 0) return 0;
                long shortfall = need - ctx.GetUsableItemCount(prod);
                return shortfall > 0 ? shortfall + 1_000_000L : 1L;
            }
            double CompostRank(FarmingRecipe r)
            {
                if (!isCompostBins) return 0;
                bool explicitPin = (manualPreferred?.Contains(r) == true) || (focusPreferred?.Contains(r) == true)
                    || (taskCrops?.Contains(r) == true) || controls.CropId == r.Id;
                bool safe = IsCompostInputSafe(ctx, r, explicitPin);
                bool affordable = safe && CanPlantWithReserve(ctx, r.Ingredients, 0);
                double tier = r.Product.Item?.LocalId switch
                {
                    "UltraCompost" => 400,
                    "SuperCompost" => 300,
                    "Coalmpost" => safe ? 350 : -500,
                    "Compost" => 200,
                    _ => 100
                };
                return (affordable ? 10000 : safe ? 1000 : -1000) + tier;
            }
            int ActiveCount(FarmingRecipe r) => fCat.Plots.Count(p => p.IsPurchased && !p.CanHarvest && p.PlantedRecipe?.Recipe == r);

            return GetPlantableCrops(fCat, controls, focusReq, allowOtherCategories: AutomationConfigStore.IsSkillEnabled(entity.Id))
                .OrderByDescending(r =>
                    (manualPreferred != null && manualPreferred.Contains(r) ? 100 : 0) +
                    (focusPreferred != null && focusPreferred.Contains(r) ? 50 : 0) +
                    (strategy == "AUTO"
                        ? (taskCrops != null && taskCrops.Contains(r) ? 30 : 0)
                            + (directPreferred != null && directPreferred.Contains(r) ? 10 : 0)
                            + (dropPreferred != null && dropPreferred.Contains(r) ? 10 : 0)
                            + (SupplyDeficit(r) > 0 && (catLocal != "Allotments" || SupplyDeficit(r) >= 300) ? 5 : 0)
                        : 0))
                .ThenByDescending(CompostRank)
                .ThenByDescending(r => strategy switch
                {
                    "SUPPLY_NEEDED" => (double)SupplyDeficit(r),
                    "ROTATION" => -ActiveCount(r) * 1000.0 + (string.Equals(r.Id, lastCropId, StringComparison.OrdinalIgnoreCase) ? -100.0 : 0.0),
                    _ => 0.0
                })
                .ThenByDescending(r => strategy == "BEST_GP" || isFlowers ? ProfitRate(r) : XpRate(r))
                .ToList();
        }

        // ---------------- 10. RANCHING ----------------
        internal static IReadOnlyList<ItemQuantity> RanchFeedDemand(RanchingEntity entity, int cycles)
        {
            return entity.Passive.ActiveLand.Values
                .Where(land => land.IsPurchased && land.ActiveEnclosure != null)
                .SelectMany(land => land.ActiveEnclosure!.ActiveAnimals)
                .SelectMany(animal => animal.Stats.Eats.Values.Select(node => node.Value))
                .GroupBy(cost => cost.Item)
                .Select(group => new ItemQuantity(group.Key, (int)Math.Clamp(
                    group.Sum(cost => (long)Math.Max(0, cost.Quantity)) * Math.Clamp(cycles, 1, 100), 0, int.MaxValue)))
                .ToArray();
        }

        internal static double RanchUpgradeValue(ActiveRanchingEnclosure pen, RanchingEnclosureUpgrade upgrade)
        {
            var modifiers = upgrade.Bonuses.CreateModifiers(pen.Stats.RuntimeObject.Value);
            double points = 0;
            foreach (var mod in modifiers.Component)
            {
                if (mod.Condition != null && !mod.Condition.IsMet) continue;
                string stat = mod.Stat?.Name ?? "";
                bool lowerIsBetter = stat.Contains("Food", StringComparison.OrdinalIgnoreCase)
                    || stat.Contains("Maintenance", StringComparison.OrdinalIgnoreCase)
                    || stat.Contains("Eats", StringComparison.OrdinalIgnoreCase)
                    || stat.Contains("Interval", StringComparison.OrdinalIgnoreCase)
                    || stat.Contains("Cost", StringComparison.OrdinalIgnoreCase);
                double weight = stat.Contains("Product", StringComparison.OrdinalIgnoreCase) ? 4
                    : stat.Contains("Food", StringComparison.OrdinalIgnoreCase) || stat.Contains("Maintenance", StringComparison.OrdinalIgnoreCase) ? 3
                    : stat.Contains("Happiness", StringComparison.OrdinalIgnoreCase) || stat.Contains("Eats", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
                double delta = mod.Kind == ModifierKind.Negative ? -Math.Abs(mod.Value) : Math.Abs(mod.Value);
                points += weight * (lowerIsBetter ? -delta : delta);
            }
            double investment = AutomationBudget.GoldCost(upgrade.Costs.Currencies)
                + upgrade.Costs.Items.Sum(cost => (double)cost.Quantity * Math.Max(1, cost.Item.SellsFor.Quantity));
            return points / Math.Max(1, Math.Log2(2 + investment));
        }

        internal static int RanchStarterAnimalTarget(RanchingEntity entity, RanchingControls controls)
        {
            var pen = entity.Passive.ActiveLand.Values.OrderBy(land => land.Land.Id, StringComparer.Ordinal)
                .Select(land => land.ActiveEnclosure).FirstOrDefault(enc => enc?.CurrentEnclosure != null);
            if (pen?.CurrentEnclosure == null) return 0;
            var first = entity.Passive.FirstEnclosureCache.GetValueOrDefault(pen.CurrentEnclosure) ?? pen.CurrentEnclosure;
            return (int)Math.Ceiling(first.AnimalLimit * Math.Clamp(controls.FillPercent, 0, 100) / 100.0);
        }

        internal static bool RanchHasPurchasedAnyAnimal(RanchingEntity entity) =>
            entity.Statistics.AnimalPurchased.Values.Values.Sum() > 0
            || entity.Passive.ActiveLand.Values.Any(land => land.ActiveEnclosure?.ActiveAnimals.Count > 0);

        internal static bool RanchStarterAnimalsComplete(RanchingEntity entity, RanchingControls controls)
        {
            // The native cumulative purchase statistic distinguishes replacement animals from the initial herd.
            // For the initial enclosure the live game reports a capacity of two; read the capacity instead of hard-coding it.
            int target = RanchStarterAnimalTarget(entity, controls);
            double purchased = entity.Statistics.AnimalPurchased.Values.Values.Sum();
            int present = entity.Passive.ActiveLand.Values.Sum(land => land.ActiveEnclosure?.ActiveAnimals.Count ?? 0);
            return Math.Max(purchased, present) >= target;
        }

        public static string HandleRanching(AutoContext ctx, RanchingEntity entity, bool guildAutoEnabled, RanchingControls controls,
            FocusSupplyRequest? request = null)
        {
            var ranch = entity.Passive;
            bool allowExpansion = entity.Id != AutomationConfigStore.Settings.FocusSkillId
                || ctx.Cache.CurrentFocusWork == FocusWork.Upgrades;
            var sites = ranch.ActiveLand.Values.OrderBy(land => land.Land.Id, StringComparer.Ordinal).ToArray();
            var herdFeed = RanchFeedDemand(entity, 1);
            var desiredFeed = RanchFeedDemand(entity, controls.FeedCycles);
            bool FeedAvailable(IEnumerable<ItemQuantity> costs) => costs.GroupBy(cost => cost.Item)
                .All(group => !ctx.IsBankItemLocked(group.Key) && ctx.GetUsableItemCount(group.Key) >= group.Sum(cost => (long)cost.Quantity));

            var desiredTreats = sites.Where(land => land.IsPurchased && land.ActiveEnclosure != null)
                .SelectMany(land => land.ActiveEnclosure!.ActiveAnimals)
                .SelectMany(animal => animal.Recipe.Treats.Where(treat => !animal.TreatTracker.GetValueOrDefault(treat.Item)
                    && !ranch.BlacklistedTreats.Contains(treat.Item)))
                .GroupBy(treat => treat.Item)
                .Select(group => new ItemQuantity(group.Key, (int)Math.Clamp(group.Sum(cost => (long)Math.Max(1, cost.Quantity)), 1, 25)))
                .ToArray();

            if (controls.RestockFeed)
            {
                foreach (var cost in desiredFeed)
                {
                    if (ctx.IsBankItemLocked(cost.Item) || ctx.GetUsableItemCount(cost.Item) >= cost.Quantity) continue;
                    ctx.TryOpenContainersFor(cost.Item);
                    if (controls.BuyFeed && ctx.AutoPrepare && ctx.GetUsableItemCount(cost.Item) < cost.Quantity)
                        ctx.TryBuyShopItemIfCheap(cost.Item, Math.Max(1, cost.Quantity - ctx.GetUsableItemCount(cost.Item)), 2000);
                }
                foreach (var treat in desiredTreats)
                {
                    if (ctx.IsBankItemLocked(treat.Item) || ctx.GetUsableItemCount(treat.Item) >= treat.Quantity) continue;
                    ctx.TryOpenContainersFor(treat.Item);
                    if (controls.BuyFeed && ctx.AutoPrepare && ctx.GetUsableItemCount(treat.Item) < treat.Quantity)
                        ctx.TryBuyShopItemIfCheap(treat.Item, Math.Min(10, Math.Max(1, treat.Quantity - ctx.GetUsableItemCount(treat.Item))), 2000);
                }
            }

            if (controls.Pet && ranch.GetAnimalsRequiringPets() > 0)
                foreach (var land in sites)
                    if (land.ActiveEnclosure is { } enclosure)
                        foreach (var animal in enclosure.ActiveAnimals)
                            if (animal.WantsPets) animal.Pet();

            var desiredAnimals = new HashSet<RanchingAnimal>();
            int taskSameAnimalMin = 0;
            string targetInvestment = ctx.Cache.RanchInvestmentId ?? "";
            bool MatchesInvestment(string id) => targetInvestment.Length == 0 || targetInvestment == id;
            void CompleteInvestment(string id)
            {
                if (targetInvestment != id) return;
                ctx.Cache.RanchInvestmentId = "";
                ctx.Cache.RanchInvestmentReady = false;
                ctx.Cache.RanchInvestmentName = "";
                ctx.Cache.LastFocusPlanUtc = DateTime.MinValue;
            }
            var satisfaction = new List<string>();
            ctx.Cache.RanchTaskStatus = "";
            if (guildAutoEnabled && ctx.GetManualTarget(entity.Id) == null && request == null)
            {
                var ranchTask = RanchTaskPlan(ctx, entity, controls);
                if (ranchTask.Task != null)
                {
                    foreach (var animal in ranchTask.Animals) desiredAnimals.Add(animal);
                    taskSameAnimalMin = ranchTask.SameAnimalMinimum;
                    ctx.Cache.RanchTaskStatus = PassiveTaskStatus(ranchTask.Task);
                }
            }

            int healthWork = 0;
            int repairs = 0;
            var repairBlockers = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            bool expansionDone = false;
            string progress = "";
            bool hasStarterLand = sites.Any(site => site.IsPurchased);
            bool hasStarterEnclosure = sites.Any(site => site.ActiveEnclosure?.CurrentEnclosure != null);
            bool hasStarterAnimal = RanchStarterAnimalsComplete(entity, controls);
            long gpHeldCost = 0;
            string encBlocker = "";
            long walletGp = ctx.Cache.GoldCurrency != null ? ctx.GetCurrencyCount(ctx.Cache.GoldCurrency) : 0;

            bool HeldByFocusReserve(IEnumerable<CurrencyQuantity>? currencies, out long gpCost)
            {
                gpCost = AutomationBudget.GoldCost(currencies);
                return ctx.ReservedUpgradeGold > 0 && gpCost > 0
                    && gpCost <= AutomationBudget.Available(entity.Id, walletGp, 0, skillUpgrade: true)
                    && gpCost > ctx.GetSpendableGold();
            }

            foreach (var land in sites)
            {
                if (!land.IsPurchased)
                {
                    bool starterLand = !hasStarterLand;
                    using var upgradeScope = starterLand
                        ? AutomationBudget.EnterStarter(entity.Id)
                        : AutomationBudget.Enter(entity.Id, ctx.ReservedUpgradeGold, skillUpgrade: true);
                    if (!ctx.AutoPrepare || (!allowExpansion && !starterLand) || expansionDone
                        || !AutoContext.AreMet(land.Land.Requirements) || !AutoContext.AreMet(land.Land.DisplayRequirements)
                        || land.Land.Costs == null)
                        continue;
                    if (!controls.BuyLand)
                    {
                        if (starterLand && encBlocker.Length == 0)
                            encBlocker = "Enable 'Buy unlocked land' to start Ranching";
                        continue;
                    }
                    if (!MatchesInvestment(land.Land.Id)) continue;
                    var landTx = ranch.GetBuildCostsTransaction(land.Land.Costs);
                    if (!ctx.CanPayTransaction(landTx))
                    {
                        if (!starterLand && gpHeldCost == 0 && HeldByFocusReserve(land.Land.Costs.Currencies, out long landGp))
                            gpHeldCost = landGp;
                        else if (starterLand && encBlocker.Length == 0)
                        {
                            string missing = ctx.DescribeMissing(landTx.Items.Removals.Select(c => (c.Item, c.Quantity)),
                                land.Land.Costs.Currencies);
                            encBlocker = missing.Length > 0
                                ? $"Need {missing} for {land.Land.DisplayName?.Text ?? land.Land.LocalId}"
                                : $"Cannot purchase {land.Land.DisplayName?.Text ?? land.Land.LocalId}";
                        }
                        continue;
                    }
                    land.PurchaseLand();
                    if (!land.IsPurchased) continue;
                    hasStarterLand = true;
                    CompleteInvestment(land.Land.Id);
                    expansionDone = true;
                    progress = "Purchased " + (land.Land.DisplayName?.Text ?? land.Land.Id);
                    continue;
                }

                if (land.ActiveEnclosure?.CurrentEnclosure == null)
                {
                    bool starterEnc = !hasStarterEnclosure;
                    using var upgradeScope = starterEnc
                        ? AutomationBudget.EnterStarter(entity.Id)
                        : AutomationBudget.Enter(entity.Id, ctx.ReservedUpgradeGold, skillUpgrade: true);
                    if (!ctx.AutoPrepare || (!allowExpansion && !starterEnc) || expansionDone) continue;
                    if (!controls.UpgradeEnclosures)
                    {
                        if (starterEnc && encBlocker.Length == 0)
                            encBlocker = "Enable 'Build and upgrade enclosures' to build first enclosure";
                        continue;
                    }
                    var unlockedInitial = land.DummyActiveEnclosures.Keys
                        .Where(type => AutoContext.AreMet(type.Requirements) && AutoContext.AreMet(type.DisplayRequirements)
                            && AutoContext.AreMet(type.Category.Requirements) && AutoContext.AreMet(type.Category.DisplayRequirements)
                            && (!ranch.FirstEnclosureCache.TryGetValue(type, out var initial) || initial == type)
                            && type.Costs != null)
                        .OrderBy(type => AutomationBudget.GoldCost(type.Costs?.Currencies)).ThenBy(type => type.Id, StringComparer.Ordinal)
                        .ToList();
                    var first = unlockedInitial.FirstOrDefault(type => MatchesInvestment(type.Id) && ctx.CanPayTransaction(ranch.GetBuildCostsTransaction(type.Costs!)));
                    if (first == null)
                    {
                        var sample = unlockedInitial.FirstOrDefault();
                        if (sample != null)
                        {
                            if (!starterEnc && gpHeldCost == 0 && HeldByFocusReserve(sample.Costs?.Currencies, out long encGp))
                                gpHeldCost = encGp;
                            else if (encBlocker.Length == 0 && sample.Costs != null)
                            {
                                var tx = ranch.GetBuildCostsTransaction(sample.Costs);
                                string missing = ctx.DescribeMissing(tx.Items.Removals.Select(c => (c.Item, c.Quantity)),
                                    sample.Costs?.Currencies);
                                if (missing.Length > 0)
                                    encBlocker = $"Need {missing} for {sample.DisplayName?.Text ?? sample.LocalId}";
                            }
                        }
                        continue;
                    }
                    land.BuildEnclosure(first);
                    if (land.ActiveEnclosure?.CurrentEnclosure == first)
                    {
                        hasStarterEnclosure = true;
                        CompleteInvestment(first.Id);
                        expansionDone = true;
                        progress = "Built " + first.DisplayName?.Text;
                    }
                    continue;
                }

                var pen = land.ActiveEnclosure;
                if (controls.TreatIllness)
                {
                    foreach (var animal in pen.ActiveAnimals)
                    {
                        if (!animal.IsSick) continue;
                        animal.CureIllness();
                        if (!animal.IsSick) healthWork++;
                    }
                }
                if (controls.NeedsRepair(pen.Maintenance))
                {
                    var transaction = ranch.GetRepairCostsTransaction(pen.CurrentEnclosure.Costs, pen.Maintenance);
                    if (ctx.CanPayTransaction(transaction))
                    {
                        double before = pen.Maintenance;
                        pen.Repair();
                        if (pen.Maintenance > before) repairs++;
                    }
                    if (controls.NeedsRepair(pen.Maintenance))
                    {
                        string missing = ctx.DescribeMissing(transaction.Items.Removals.Select(cost => (cost.Item, cost.Quantity)),
                            transaction.Currencies.TotalCurrency.Where(cost => cost.Value < 0)
                                .Select(cost => new CurrencyQuantity(cost.Key, -cost.Value)));
                        repairBlockers.Add(missing.Length > 0 ? "Waiting for " + missing : "Repair unavailable");
                    }
                }

                long replacementReserveGp = 0;
                if (pen.ActiveAnimals.Count > 0)
                {
                    int hungry = pen.ActiveAnimals.Count(animal => animal.Hunger < 0.5);
                    int sick = pen.ActiveAnimals.Count(animal => animal.IsSick);
                    var missingTreats = pen.ActiveAnimals.SelectMany(animal => animal.Recipe.Treats
                        .Where(treat => !animal.TreatTracker.GetValueOrDefault(treat.Item)
                            && !ranch.BlacklistedTreats.Contains(treat.Item)))
                        .Select(treat => treat.Item.DisplayName?.Singular ?? treat.Item.LocalId).Distinct().Take(3).ToArray();
                    var soonest = pen.ActiveAnimals.MinBy(a => a.LifespanTicks);
                    if (soonest != null && controls.BuyAnimals && soonest.LifespanTicks > 0
                        && soonest.LifespanTicks <= 3600.0 * GamesByMalcs.Melvor2.Core.Constants.TicksPerSecond)
                    {
                        replacementReserveGp = AutomationBudget.GoldCost(pen.GetAnimalCosts(soonest.Recipe).Currencies.TotalCurrency
                            .Where(c => c.Value < 0).Select(c => new CurrencyQuantity(c.Key, -c.Value)));
                    }
                    string lifetime = soonest == null ? "" : " · Next replacement in " + OfflineSummary.Duration(
                        Math.Max(0, soonest.LifespanTicks / GamesByMalcs.Melvor2.Core.Constants.TicksPerSecond));
                    var nextStage = pen.ActiveAnimals.Where(a => a.VariantTicks > 0).MinBy(a => a.VariantTicks);
                    if (nextStage != null) lifetime += " · Next stage " + OfflineSummary.Duration(
                        nextStage.VariantTicks / GamesByMalcs.Melvor2.Core.Constants.TicksPerSecond);
                    int groupBonuses = pen.ActiveAnimals.GroupBy(a => a.Recipe)
                        .Sum(group => group.Key.PackSatisfactionBonuses.Count(bonus => group.Count() >= bonus.AnimalCount));
                    satisfaction.Add($"{pen.CurrentEnclosure.DisplayName?.Text ?? pen.CurrentEnclosure.LocalId}: satisfaction {pen.AvgSatisfaction:P0} (lowest {pen.ActiveAnimals.Min(a => a.Satisfaction):P0}), hungry {hungry}, sick {sick}"
                        + $" · comfort {pen.ActiveAnimals.Min(a => a.Safety):P0}, happiness {pen.ActiveAnimals.Min(a => a.Happiness):P0}, groups {groupBonuses}"
                        + (missingTreats.Length == 0 ? "" : " · Needs " + string.Join(", ", missingTreats)) + lifetime);
                }
                bool starterAnimal = !hasStarterAnimal;
                if (!ctx.AutoPrepare || expansionDone) continue;
                int capacity = pen.CurrentEnclosure.AnimalLimit;
                int target = (int)Math.Ceiling(capacity * Math.Clamp(controls.FillPercent, 0, 100) / 100.0);
                using (AutomationBudget.Enter(entity.Id, ctx.ReservedUpgradeGold, skillUpgrade: true))
                {
                    if ((allowExpansion || controls.HoldUpgradeMaterials) && controls.UpgradeEnclosures
                        && pen.NextEnclosure is { } next && pen.IsUpgradeOfCurrent(next)
                        && (pen.ActiveAnimals.Count >= Math.Max(1, target) || targetInvestment == next.Id)
                        && MatchesInvestment(next.Id)
                        && AutoContext.AreMet(next.Requirements) && AutoContext.AreMet(next.DisplayRequirements)
                        && AutoContext.AreMet(next.Category.Requirements) && AutoContext.AreMet(next.Category.DisplayRequirements)
                        && ctx.CanPayTransaction(ranch.GetBuildCostsTransaction(next.Costs)))
                    {
                        pen.UpgradeTo(next);
                        if (pen.CurrentEnclosure == next)
                        {
                            expansionDone = true;
                            CompleteInvestment(next.Id);
                            progress = "Upgraded " + next.DisplayName?.Text;
                            continue;
                        }
                    }
                    if (allowExpansion && controls.UpgradeEnclosures && pen.ActiveAnimals.Count > 0)
                    {
                        long spendableBeforeAddon = ctx.GetSpendableGold();
                        var upgrade = ranch.AvailableUpgrades.OrderByDescending(candidate => RanchUpgradeValue(pen, candidate))
                            .ThenBy(candidate => AutomationBudget.GoldCost(candidate.Costs?.Currencies))
                            .FirstOrDefault(candidate => candidate.Costs != null && MatchesInvestment(candidate.Id)
                            && !pen.ActiveUpgrades.Contains(candidate)
                            && AutoContext.AreMet(candidate.Requirements) && AutoContext.AreMet(candidate.DisplayRequirements)
                            && (replacementReserveGp <= 0 || spendableBeforeAddon - AutomationBudget.GoldCost(candidate.Costs.Currencies) >= replacementReserveGp)
                            && ctx.CanPayTransaction(ranch.GetBuildCostsTransaction(candidate.Costs)));
                        if (upgrade != null)
                        {
                            pen.PurchaseEnclosureUpgrade(upgrade);
                            if (pen.ActiveUpgrades.Contains(upgrade))
                            {
                                expansionDone = true;
                                CompleteInvestment(upgrade.Id);
                                progress = "Bought " + upgrade.DisplayName?.Text;
                                continue;
                            }
                        }
                    }
                }
                if (!controls.BuyAnimals)
                {
                    if (starterAnimal && pen.ActiveAnimals.Count == 0 && encBlocker.Length == 0)
                        encBlocker = "Enable 'Buy or replace animals' to stock first animal";
                    continue;
                }
                if (pen.ActiveAnimals.Count >= target) continue;
                var candidates = pen.CurrentEnclosure.Animals
                    .Where(animal => AutoContext.AreMet(animal.Requirements) && AutoContext.AreMet(animal.DisplayRequirements)
                        && animal.ShowInMilestones && (string.IsNullOrEmpty(controls.AnimalId) || controls.AnimalId == animal.Id)
                        && (request?.TargetItem == null || animal.Products.Any(product => product.Item == request.TargetItem)))
                    .OrderByDescending(animal => desiredAnimals.Contains(animal) && (taskSameAnimalMin <= 0 || pen.ActiveAnimals.Count(a => a.Recipe == animal) < taskSameAnimalMin))
                    .ThenByDescending(animal => desiredAnimals.Contains(animal))
                    .ThenByDescending(animal => pen.ActiveAnimals.Count(a => a.Recipe == animal))
                    .ThenByDescending(animal => animal.PackSatisfactionBonuses.Any(bonus => bonus.AnimalCount <= target
                        && bonus.AnimalCount == pen.ActiveAnimals.Count(a => a.Recipe == animal) + 1))
                    .ThenByDescending(animal => !starterAnimal || !pen.DummyActiveAnimals.TryGetValue(animal, out var m)
                        || FeedAvailable(m.Stats.Eats.Values.Select(node => node.Value)))
                    .ThenByDescending(animal =>
                    {
                        if (!pen.DummyActiveAnimals.TryGetValue(animal, out var model)) return 0;
                        if (ctx.GetManualTarget(entity.Id) != "BEST_GP")
                            return PerHour(model.Stats.Experience.XpToAdd.Value, model.Stats.Interval.Value);
                        double output = model.Stats.Products.Values.Sum(product => ItemValue(product.Value.Item, product.Value.Quantity));
                        double feed = model.Stats.Eats.Values.Sum(cost => ItemValue(cost.Value.Item, cost.Value.Quantity));
                        return PerHour(output, model.Stats.ProductInterval.Value) - PerHour(feed, model.Stats.Interval.Value);
                    })
                    .ThenBy(animal => animal.Id, StringComparer.Ordinal);
                using var animalBudget = starterAnimal && !RanchHasPurchasedAnyAnimal(entity)
                    ? AutomationBudget.EnterStarter(entity.Id)
                    : AutomationBudget.Enter(entity.Id, ctx.ReservedUpgradeGold);
                foreach (var animal in candidates)
                {
                    // A ready land/build/upgrade must get its own expansion pass. An
                    // unfunded project may still defer to affordable animal replacement.
                    if ((starterAnimal || (allowExpansion && ctx.Cache.RanchInvestmentReady)) && !MatchesInvestment(animal.Id)) continue;
                    // A subsequent planned animal uses its own GP hold, but never bypasses the
                    // Focus reserve or the ordinary animal spending floor.
                    using var ownInvestmentBudget = !AutomationBudget.BypassingFocusReserve && targetInvestment == animal.Id
                        ? AutomationBudget.EnterRanchAnimal(entity.Id, ctx.ReservedUpgradeGold) : null;
                    if (!pen.CanAddNewAnimal(animal) || !pen.DummyActiveAnimals.TryGetValue(animal, out var model)) continue;
                    // For non-starter herds require feed first; for the very first animal allow startup without pre-existing feed.
                    if (!starterAnimal && !FeedAvailable(herdFeed.Concat(model.Stats.Eats.Values.Select(node => node.Value))))
                    {
                        if (encBlocker.Length == 0) encBlocker = "Waiting for feed before adding animals";
                        continue;
                    }
                    var animalTx = pen.GetAnimalCosts(animal);
                    if (!ctx.CanPayTransaction(animalTx))
                    {
                        if (!starterAnimal && gpHeldCost == 0)
                        {
                            var neg = animalTx.Currencies.TotalCurrency.Where(c => c.Value < 0)
                                .Select(c => new CurrencyQuantity(c.Key, -c.Value));
                            if (HeldByFocusReserve(neg, out long animalGp)) gpHeldCost = animalGp;
                        }
                        else if (starterAnimal && encBlocker.Length == 0)
                        {
                            var neg = animalTx.Currencies.TotalCurrency.Where(c => c.Value < 0)
                                .Select(c => new CurrencyQuantity(c.Key, -c.Value));
                            string missing = ctx.DescribeMissing(animalTx.Items.Removals.Select(c => (c.Item, c.Quantity)), neg);
                            if (missing.Length > 0)
                                encBlocker = $"Need {missing} for {animal.DisplayName?.GetPluralText(1) ?? animal.LocalId}";
                        }
                        continue;
                    }
                    if (!pen.AddNewAnimal(animal, false)) continue;
                    hasStarterAnimal = RanchStarterAnimalsComplete(entity, controls);
                    CompleteInvestment(animal.Id);
                    expansionDone = true;
                    progress = "Added " + animal.DisplayName?.GetPluralText(1);
                    break;
                }
            }

            var pens = sites.Select(site => site.ActiveEnclosure).Where(pen => pen?.CurrentEnclosure != null).ToArray();
            int full = pens.Count(pen => pen!.Maintenance >= 1);
            if (repairs > 0) ctx.Cache.LastRanchAutoRepair = ModClock.UtcNow;
            string maintenance = pens.Length == 0 ? "No built enclosures" : $"{full}/{pens.Length} enclosures at full maintenance";
            if (!controls.Repair) maintenance += " · Auto-repair off";
            else if (repairBlockers.Count > 0) maintenance += "\n" + string.Join("\n", repairBlockers.Take(3));
            else if (full < pens.Length && !controls.RepairAnyWear)
                maintenance += $" · Repairs begin at {controls.RepairBelowPercent}%";
            if (encBlocker.Length > 0 && progress.Length == 0)
                maintenance += "\n" + encBlocker;
            if (ctx.Cache.LastRanchAutoRepair != default)
                maintenance += $"\nLast auto-repair {ctx.Cache.LastRanchAutoRepair:HH:mm:ss}";
            ctx.Cache.RanchMaintenanceSummary = maintenance;
            ctx.Cache.RanchSatisfactionSummary = string.Join("\n", satisfaction);
            if (expansionDone) ctx.Cache.LastFocusPlanUtc = DateTime.MinValue;

            int animals = sites.Sum(site => site.ActiveEnclosure?.ActiveAnimals.Count ?? 0);
            var shortage = desiredFeed.Where(cost => !ctx.IsBankItemLocked(cost.Item) && ctx.GetUsableItemCount(cost.Item) < cost.Quantity)
                .Select(cost => (cost.Item.DisplayName?.Singular ?? cost.Item.Id) + " ×" + (cost.Quantity - ctx.GetUsableItemCount(cost.Item)))
                .Take(2).ToArray();
            string feed = shortage.Length == 0 ? "" : " · Feed needed " + string.Join(", ", shortage);
            string blocker = gpHeldCost > 0
                ? $" · Held for focus upgrade ({gpHeldCost:N0} GP needed)"
                : (encBlocker.Length > 0 && progress.Length == 0 ? " · " + encBlocker : "");
            return $"{animals} animals · {repairs} repaired · {healthWork} treated{feed}" +
                (progress.Length == 0 ? "" : " · " + progress) + blocker;
        }

        // ---------------- 11. COMBAT COORDINATOR (8 SKILLS, OVERHAULED SAFETY & GEAR) ----------------
    }
}
