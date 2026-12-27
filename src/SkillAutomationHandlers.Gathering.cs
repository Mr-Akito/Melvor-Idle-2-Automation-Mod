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
        public static string HandleWoodcutting(AutoContext ctx, WoodcuttingEntity entity, FocusSupplyRequest? focusReq = null)
        {
            var action = entity.Action;
            var unlocked = action.Trees.Values
                .Where(t => IsRecipeUnlocked(t.Recipe.Requirements, t.Recipe.DisplayRequirements, t.Recipe.ShowInMilestones, t.Category.Requirements, t.Category.DisplayRequirements))
                .ToList();
            if (unlocked.Count == 0 && focusReq?.IsQuestWork != true) return "No unlocked trees";

            double ScoreXp(WoodcuttingTree t) => t.Stats.Experience.XpToAdd.Value > 0 ? t.Stats.Experience.XpToAdd.Value : t.Recipe.BaseExperience;
            double ProfitRate(WoodcuttingTree t)
            {
                double value = ItemValue(t.Recipe.Product.Item, t.Stats.ProductQuantity.Value)
                    + DropValue(t.Stats.OnCutItemChances.Values.Select(drop => drop.Value));
                double hits = DropValue(t.Stats.OnHitItemChances.Values.Select(drop => drop.Value));
                return (PerHour(value, FullCutTime(t)) + PerHour(hits, t.Stats.Interval.Value))
                    * (1 + Math.Clamp(t.Stats.DoublingChance.Total.Value, 0, 1));
            }

            double FullCutTime(WoodcuttingTree tree) => TreeCutMs(tree);

            WoodcuttingTree BestXpTree() => unlocked.MaxBy(tree => ctx.Cache.Metrics.AdjustXp(entity.Id, tree.Recipe, PerHour(ScoreXp(tree), FullCutTime(tree)), ModClock.UtcNow))!;
            WoodcuttingTree BestMoneyTree() => unlocked.OrderByDescending(ProfitRate).ThenByDescending(ScoreXp).First();
            WoodcuttingTree FastestTree() => unlocked.OrderBy(t => Math.Max(0.1, t.Stats.Interval.Value * Math.Max(1, t.Recipe.BaseMaxHealth))).First();

            string StartTree(WoodcuttingTree tree, string label, bool forceSwitch = false)
            {
                var current = action.CuttingTree;
                bool same = ReferenceEquals(current, tree);
                if (!action.IsStarted || same)
                    ctx.Cache.PendingTreeFinish?.Cancel();
                else if (current != null && IsTreeMidCut(action, current))
                {
                    FinishWoodcuttingTree(ctx.Cache, action, current, entity.Id, requireSkillOptIn: true);
                    return $"Finish: {current.Recipe.DisplayName?.Text}";
                }

                double lockSec = Math.Max(10.0, tree.Stats.Interval.Value / 1000.0 * Math.Max(1, tree.Recipe.BaseMaxHealth) * 2.0);
                if (!EnsureSelectedWithCommitLock(ctx, action, current, tree, entity.Id, lockSec,
                    () => action.SelectTree(tree), forceSwitch || focusReq != null))
                {
                    return $"Finish: {current?.Recipe.DisplayName?.Text ?? tree.Recipe.DisplayName?.Text}";
                }
                return label;
            }

            double TreeDropScore(WoodcuttingTree t, Item item)
            {
                double s = 0;
                if (t.Recipe.Product.Item == item) s += 1.0;
                foreach (var p in t.Recipe.RandomProductsPerCut) if (p.Item == item) s += Math.Max(0.01, p.Chance);
                foreach (var p in t.Recipe.RandomProductsPerHit) if (p.Item == item) s += Math.Max(0.01, p.Chance);
                return s;
            }

            string? manualKey = focusReq != null ? null : ctx.GetManualTarget(entity.Id);
            if (!string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                if (manualKey.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase))
                {
                    var bx = BestXpTree();
                    return StartTree(bx, $"ModeXP: {bx.Recipe.DisplayName?.Text}", forceSwitch: true);
                }
                if (manualKey.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase))
                {
                    var bg = BestMoneyTree();
                    return StartTree(bg, $"ModeGP: {bg.Recipe.DisplayName?.Text}", forceSwitch: true);
                }
                var pin = unlocked.FirstOrDefault(t => t.Recipe.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase));
                if (pin != null) return StartTree(pin, $"Pin: {pin.Recipe.DisplayName?.Text}", forceSwitch: true);
                return $"Pin Locked: {manualKey}";
            }

            if (focusReq != null)
            {
                var questTrees = focusReq.IsQuestWork
                    ? action.Trees.Values.Where(t => IsQuestRecipeUnlocked(t.Recipe.Requirements, t.Recipe.DisplayRequirements, t.Category.Requirements, t.Category.DisplayRequirements)).ToList()
                    : unlocked;
                if (!string.IsNullOrEmpty(focusReq.PreferredRecipeId)
                    && questTrees.FirstOrDefault(t => t.Recipe.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase)) is { } recipeTree)
                    return StartTree(recipeTree, $"Focus->{focusReq.ForSkillName}: {recipeTree.Recipe.DisplayName?.Text}");
                if (focusReq.TargetItem != null)
                {
                    ctx.TryOpenContainersFor(focusReq.ContainerOutput ?? focusReq.TargetItem, includeTarget: false);
                    var focusTree = questTrees
                        .Select(t => (t, s: MatchItemSourceScore(ctx, focusReq.TargetItem, it => TreeDropScore(t, it))))
                        .Where(x => x.s > 0)
                        .OrderByDescending(x => ReferenceEquals(x.t, focusReq.Source?.Payload)).ThenByDescending(x => x.s / Math.Max(0.2, x.t.Stats.Interval.Value))
                        .ThenByDescending(x => ScoreXp(x.t))
                        .Select(x => x.t)
                        .FirstOrDefault();
                    if (focusTree != null)
                        return StartTree(focusTree, $"Focus->{focusReq.ForSkillName}: {focusTree.Recipe.DisplayName?.Text}");
                }
                else if (focusReq.TrainBestXpForLevel > 0 && unlocked.Count > 0)
                {
                    var bx = BestXpTree();
                    return StartTree(bx, $"{focusReq.ForSkillName}: {bx.Recipe.DisplayName?.Text}");
                }
            }

            if (focusReq != null)
            {
                FinishHelperAction(ctx, action, action.Entity?.Id ?? "", requireSkillOptIn: true);
                return "Waiting for " + focusReq.Requirements;
            }

            string pickedStatus = string.Empty;
            bool ok = TryRunAcrossCategories(ctx, entity.MasteryGuild, entity, entity.Toolbelt, entity.ToolbeltEquipping,
                tryDirect: (task, tier) =>
                {
                    WoodcuttingTree? match = task.Task.Goal switch
                    {
                        CutTreeGoal cut => unlocked.FirstOrDefault(t => t.Recipe == cut.Recipe),
                        DamageTreeGoal dmg when dmg.Recipe != null => unlocked.FirstOrDefault(t => t.Recipe == dmg.Recipe),
                        InstantCutGoal inst when inst.Recipe != null => unlocked.FirstOrDefault(t => t.Recipe == inst.Recipe),
                        _ => null
                    };
                    if (match == null) return false;
                    pickedStatus = StartTree(match, $"{tier}: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryDrop: (task, tier) =>
                {
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    ctx.TryOpenContainersFor(targetItem);
                    if (targetItem == null) return false;
                    var match = unlocked
                        .Select(t => (t, s: MatchItemSourceScore(ctx, targetItem, it => TreeDropScore(t, it))))
                        .Where(x => x.s > 0)
                        .OrderByDescending(x => x.s / Math.Max(0.2, x.t.Stats.Interval.Value))
                        .Select(x => x.t)
                        .FirstOrDefault();
                    if (match == null) return false;
                    pickedStatus = StartTree(match, $"{tier} Drop: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryMoney: (_, tier) =>
                {
                    var match = BestMoneyTree();
                    pickedStatus = StartTree(match, $"{tier} GP: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryPassive: (_, tier) =>
                {
                    var match = FastestTree();
                    pickedStatus = StartTree(match, $"{tier} Pass: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryPet: (_, tier) =>
                {
                    var match = FastestTree();
                    pickedStatus = StartTree(match, $"{tier} Pet: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryXp: (_, tier) =>
                {
                    var match = BestXpTree();
                    pickedStatus = StartTree(match, $"{tier} XP: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                preferXpWhenConcreteBlocked: true,
                // seeds, nests and other rare drops first, then "gain" log tasks, then sticks.
                specificDropRank: task =>
                {
                    var item = AutoContext.ExtractTargetItem(task);
                    if (item == null) return 0;
                    if (item.LocalId.Equals("Stick", StringComparison.OrdinalIgnoreCase)) return 2;
                    return action.Trees.Values.Any(t => t.Recipe.Product.Item == item) ? 1 : 0;
                });

            if (ok) return pickedStatus;

            var maxTree = BestXpTree();
            return StartTree(maxTree, $"MaxXP: {maxTree.Recipe.DisplayName?.Text}");
        }

        // ---------------- 2. MINING ----------------
        public static string HandleMining(AutoContext ctx, MiningEntity entity, FocusSupplyRequest? focusReq = null)
        {
            var action = entity.Action;
            var unlocked = action.Rocks.Values
                .Where(r => MiningSightings.CanSelect(ctx, entity, r, out _))
                .ToList();
            if (unlocked.Count == 0 && focusReq?.IsQuestWork != true) return "No unlocked rocks or usable Sightings Logs";
            var routineRocks = MiningSightings.Enabled(entity) ? unlocked.Where(r => MiningSightings.RoutineAllowed(entity, r, ctx)).ToList() : unlocked;
            if (routineRocks.Count == 0) return "No permitted routine mining rocks";

            // XP and ore come when the rock breaks (ActionModels.MiningSwingsPerBreak); on-hit finds come every swing.
            double ScoreXp(MiningRock r) => MiningXpPerBreak(r);
            double ProfitRate(MiningRock r) =>
                PerHour(ItemValue(r.Recipe.Product.Item, MiningOrePerBreak(r)), MiningBreakMs(r))
                + PerHour(DropValue(r.Stats.OnHitItemChances.Values.Select(drop => drop.Value)), r.Stats.Interval.Value);

            MiningRock BestXpRock() => routineRocks.MaxBy(rock => ctx.Cache.Metrics.AdjustXp(entity.Id, rock.Recipe, PerHour(ScoreXp(rock), MiningBreakMs(rock)), ModClock.UtcNow))!;
            MiningRock BestMoneyRock() => routineRocks.OrderByDescending(ProfitRate).ThenByDescending(ScoreXp).First();
            MiningRock BestEarlyBreakRock() => routineRocks
                .OrderByDescending(r => (Math.Max(0.01, r.Stats.RockBreakChance.Value) + Math.Max(0.0, r.Stats.ShatterChance.Total.Value)) / Math.Max(0.2, r.Stats.Interval.Value))
                .ThenByDescending(ScoreXp)
                .First();

            string StartRock(MiningRock rock, string label, bool forceSwitch = false)
            {
                bool prepared = true;
                if (action.IsStarted && ReferenceEquals(action.CurrentRock, rock))
                    prepared = MiningSightings.Prepare(ctx, entity, rock);
                if (!prepared) return "Waiting: " + (MiningSightings.CanSelect(ctx, entity, rock, out var blocker) ? "Sightings log" : blocker);
                if (!EnsureSelectedWithCommitLock(ctx, action, action.CurrentRock, rock, entity.Id, 10.0,
                    () => { prepared = MiningSightings.Prepare(ctx, entity, rock); if (prepared) action.SelectRock(rock); }, forceSwitch))
                {
                    return $"Finish: {action.CurrentRock?.Recipe.DisplayName?.Text ?? rock.Recipe.DisplayName?.Text}";
                }
                return prepared ? MiningSightings.Describe(ctx, entity, rock, label) : "Waiting: Sightings log";
            }

            double RockDropScore(MiningRock r, Item item)
            {
                double s = 0;
                if (r.Recipe.Product.Item == item) s += 1.0;
                if (r.Recipe.BarItem == item || r.Recipe.StoneItem == item || r.Recipe.EssenceItem == item) s += 0.25;
                foreach (var p in r.Recipe.RandomProductsPerHit) if (p.Item == item) s += Math.Max(0.01, p.Chance);
                return s;
            }

            string? manualKey = focusReq != null ? null : ctx.GetManualTarget(entity.Id);
            if (!string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                if (manualKey.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase))
                {
                    var bx = BestXpRock();
                    return StartRock(bx, $"ModeXP: {bx.Recipe.DisplayName?.Text}", forceSwitch: true);
                }
                if (manualKey.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase))
                {
                    var bg = BestMoneyRock();
                    return StartRock(bg, $"ModeGP: {bg.Recipe.DisplayName?.Text}", forceSwitch: true);
                }
                var pin = unlocked.FirstOrDefault(r => r.Recipe.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase));
                if (pin != null) return StartRock(pin, $"Pin: {pin.Recipe.DisplayName?.Text}", forceSwitch: true);
                var pinnedRock = action.Rocks.Values.FirstOrDefault(r => r.Recipe.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase));
                if (pinnedRock != null && !MiningSightings.CanSelect(ctx, entity, pinnedRock, out var reason) && reason.Length > 0)
                    return $"Pin: {reason}";
                return $"Pin Locked: {manualKey}";
            }

            if (focusReq != null)
            {
                var questRocks = focusReq.IsQuestWork
                    ? action.Rocks.Values.Where(r => MiningSightings.CanSelect(ctx, entity, r, out _, allowQuestHidden: true)).ToList()
                    : unlocked;
                if (!string.IsNullOrEmpty(focusReq.PreferredRecipeId)
                    && questRocks.FirstOrDefault(r => r.Recipe.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase)) is { } recipeRock)
                    return StartRock(recipeRock, $"Focus->{focusReq.ForSkillName}: {recipeRock.Recipe.DisplayName?.Text}");
                if (focusReq.TargetItem != null)
                {
                    ctx.TryOpenContainersFor(focusReq.ContainerOutput ?? focusReq.TargetItem, includeTarget: false);
                    var focusRock = questRocks
                        .Select(r => (r, s: MatchItemSourceScore(ctx, focusReq.TargetItem, it => RockDropScore(r, it))))
                        .Where(x => x.s > 0)
                        .OrderByDescending(x => ReferenceEquals(x.r, focusReq.Source?.Payload)).ThenByDescending(x => x.s / Math.Max(0.2, x.r.Stats.Interval.Value))
                        .ThenByDescending(x => ScoreXp(x.r))
                        .Select(x => x.r)
                        .FirstOrDefault();
                    if (focusRock != null)
                        return StartRock(focusRock, $"Focus->{focusReq.ForSkillName}: {focusRock.Recipe.DisplayName?.Text}");
                }
                else if (focusReq.TrainBestXpForLevel > 0 && unlocked.Count > 0)
                {
                    var bx = BestXpRock();
                    return StartRock(bx, $"{focusReq.ForSkillName}: {bx.Recipe.DisplayName?.Text}");
                }
            }

            if (focusReq != null)
            {
                FinishHelperAction(ctx, action, action.Entity?.Id ?? "", requireSkillOptIn: true);
                return "Waiting for " + focusReq.Requirements;
            }

            string pickedStatus = string.Empty;
            bool ok = TryRunAcrossCategories(ctx, entity.MasteryGuild, entity, entity.Toolbelt, entity.ToolbeltEquipping,
                tryDirect: (task, tier) =>
                {
                    MiningRock? match = task.Task.Goal switch
                    {
                        MineRockGoal mrg => unlocked.FirstOrDefault(r => mrg.Recipe != null ? r.Recipe == mrg.Recipe : r.Category == mrg.Category && MiningSightings.RoutineAllowed(entity, r)),
                        EarlyBreakGoal ebg when ebg.Recipe != null => unlocked.FirstOrDefault(r => r.Recipe == ebg.Recipe),
                        _ => null
                    };
                    if (match == null) return false;
                    pickedStatus = StartRock(match, $"{tier}: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryDrop: (task, tier) =>
                {
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    ctx.TryOpenContainersFor(targetItem);
                    if (targetItem == null) return false;
                    var match = unlocked
                        .Select(r => (r, s: MatchItemSourceScore(ctx, targetItem, it => RockDropScore(r, it))))
                        .Where(x => x.s > 0)
                        .OrderByDescending(x => x.s / Math.Max(0.2, x.r.Stats.Interval.Value))
                        .ThenByDescending(x => ScoreXp(x.r))
                        .Select(x => x.r)
                        .FirstOrDefault();
                    if (match == null) return false;
                    pickedStatus = StartRock(match, $"{tier} Drop: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryMoney: (_, tier) =>
                {
                    var match = BestMoneyRock();
                    pickedStatus = StartRock(match, $"{tier} GP: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryPassive: (task, tier) =>
                {
                    MiningRock match = task.Task.Goal is EarlyBreakGoal ebg && ebg.Recipe != null
                        ? (unlocked.FirstOrDefault(r => r.Recipe == ebg.Recipe) ?? BestEarlyBreakRock())
                        : BestEarlyBreakRock();
                    pickedStatus = StartRock(match, $"{tier} Pass: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryPet: (_, tier) =>
                {
                    var match = routineRocks.OrderBy(r => Math.Max(0.1, r.Stats.Interval.Value)).First();
                    pickedStatus = StartRock(match, $"{tier} Pet: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryXp: (_, tier) =>
                {
                    var match = BestXpRock();
                    pickedStatus = StartRock(match, $"{tier} XP: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                preferXpWhenConcreteBlocked: true);

            if (ok) return pickedStatus;

            var maxRock = BestXpRock();
            return StartRock(maxRock, $"MaxXP: {maxRock.Recipe.DisplayName?.Text}");
        }

        // ---------------- 3. FISHING ----------------
        private sealed class FishingBaitScope(AutoContext context)
        {
            internal AutoContext Context = context;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FishingBaitComponent, FishingBaitScope>
            FishingBaitContexts = new();

        internal static void SelectFishingBait(AutoContext ctx, FishingEntity entity)
        {
            if (ctx.ReadOnly || entity.BaitComponent is not { } bait) return;
            var scope = FishingBaitContexts.GetValue(bait, _ => new FishingBaitScope(ctx));
            scope.Context = ctx;
            ApplyFishingBait(ctx, bait);
        }

        internal static void EnsureFishingBaitOnCast(FishingBaitComponent __instance)
        {
            if (AutomationBudget.CurrentSkill != "MelvorBase:Fishing"
                || !AutomationConfigStore.AutomationRunning || !AutomationConfigStore.CanAutomate("MelvorBase:Fishing")
                || !FishingBaitContexts.TryGetValue(__instance, out var scope)) return;
            if (__instance.SelectedBait is not { } current || scope.Context.GetSpendableItemCount(current) <= 0)
                ApplyFishingBait(scope.Context, __instance);
        }

        private static void ApplyFishingBait(AutoContext ctx, FishingBaitComponent bait)
        {
            var best = bait.BaitItems.Where(item => ctx.GetSpendableItemCount(item) > 0)
                .MaxBy(item => item.LocalId switch
                {
                    "GiantFishBait" => 4,
                    "GlowfinBait" => 3,
                    "MackerelBait" => 2,
                    "BasicBait" => 1,
                    _ => 0
                });
            if (bait.SelectedBait != best) bait.SelectBait(best);
        }

        public static string HandleFishing(AutoContext ctx, FishingEntity entity, FocusSupplyRequest? focusReq = null)
        {
            var action = entity.Action;
            var unlocked = action.Recipes.Values
                .Where(r => IsRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Location.Requirements, r.Location.DisplayRequirements))
                .ToList();
            if (unlocked.Count == 0 && focusReq?.IsQuestWork != true) return "No unlocked spots";
            SelectFishingBait(ctx, entity);

            double ScoreXp(ActiveFishingRecipe r) => r.Stats.Experience.XpToAdd.Value > 0 ? r.Stats.Experience.XpToAdd.Value : r.Recipe.BaseExperience;
            double AvgInterval(ActiveFishingRecipe r) => Math.Max(0.2, (r.Stats.Interval.Value.Item1 + r.Stats.Interval.Value.Item2) * 0.5);
            double ProfitRate(ActiveFishingRecipe r)
            {
                double totalW = Math.Max(1, r.Recipe.RandomProducts.TotalWeight);
                double avgFishVal = r.Recipe.RandomProducts.Items.Sum(p => ((p.Item?.SellsFor.Quantity ?? 0) * 0.5 * (p.MinQuantity + p.MaxQuantity)) * (p.Weight / totalW));
                double fish = FishShare(r);
                double junkValue = (r.Recipe.JunkItem?.SellsFor.Quantity ?? 0) * (r.Stats.JunkToGP.Total.Value > 0 ? r.Stats.JunkToGP.Total.Value : 1);
                return PerHour((avgFishVal * fish + junkValue * (1 - fish) + SpecialCatches(r).Sum(drop => ItemValue(drop.Item, drop.Units)))
                    * (1 + Math.Clamp(r.Stats.DoublingChance.Total.Value, 0, 1)), AvgInterval(r));
            }

            ActiveFishingRecipe BestXpSpot() => unlocked.MaxBy(recipe => ctx.Cache.Metrics.AdjustXp(entity.Id, recipe.Recipe, PerHour(ScoreXp(recipe), AvgInterval(recipe)), ModClock.UtcNow))!;
            ActiveFishingRecipe BestMoneySpot() => unlocked.OrderByDescending(ProfitRate).ThenByDescending(ScoreXp).First();

            double FishDropScore(ActiveFishingRecipe r, Item item)
            {
                double s = 0;
                double totalW = Math.Max(1, r.Recipe.RandomProducts.TotalWeight);
                foreach (var p in r.Recipe.RandomProducts.Items)
                    if (p.Item == item) s += Math.Max(0.01, p.Weight / totalW);
                foreach (var sp in r.Recipe.SpecialProducts)
                    if (sp.Item == item) s += Math.Max(0.005, sp.Chance);
                if (r.Recipe.JunkItem == item) s += 0.05;
                return s;
            }

            // Sets the native priority fish when a specific fish matters. Spots with a single fish have nothing to choose,
            // and the priority stays locked until the location's requirement (e.g. the Skilled Angler achievement) is met.
            static string MaybeSetPriority(ActiveFishingRecipe spot, Item? targetItem)
            {
                if (targetItem == null || spot.Recipe.RandomProducts.Items.Count(p => p.Item != null) < 2
                    || !spot.Recipe.RandomProducts.Items.Any(p => p.Item == targetItem))
                    return "";
                if (spot.Location.PriorityRequirements != null && !spot.Location.PriorityRequirements.AreMet)
                {
                    var needs = new List<string>();
                    AutoContext.DescribeUnmetConditions(spot.Location.PriorityRequirements as ConditionGroup, needs);
                    return needs.Count > 0 ? $" · priority fish locked (needs {string.Join(", ", needs.Take(2))})" : " · priority fish locked";
                }
                if (spot.PriorityProduct != targetItem) spot.SetPriorityProduct(targetItem);
                return "";
            }

            string StartSpot(ActiveFishingRecipe match, string label, Item? priorityItem = null, bool forceSwitch = false)
            {
                label += MaybeSetPriority(match, priorityItem);
                if (!EnsureSelectedWithCommitLock(ctx, action, action.CurrentRecipe, match, entity.Id, 10.0, () =>
                {
                    if (action.CurrentLocation != match.ActiveLocation)
                        action.SetCurrentLocation(match.ActiveLocation);
                    action.SelectRecipe(match);
                }, forceSwitch))
                {
                    return $"Finish: {action.CurrentRecipe?.Recipe.DisplayName?.Text ?? match.Recipe.DisplayName?.Text}";
                }
                return label;
            }

            string? manualKey = focusReq != null ? null : ctx.GetManualTarget(entity.Id);
            if (!string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                if (manualKey.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase))
                {
                    var bx = BestXpSpot();
                    return StartSpot(bx, $"ModeXP: {bx.Recipe.DisplayName?.Text}", forceSwitch: true);
                }
                if (manualKey.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase))
                {
                    var bg = BestMoneySpot();
                    // XP is per catch at a spot, so the priority fish only matters for profit: favor the most valuable one.
                    var valuable = bg.Recipe.RandomProducts.Items.OrderByDescending(p => p.Item?.SellsFor.Quantity ?? 0)
                        .Select(p => p.Item).FirstOrDefault();
                    return StartSpot(bg, $"ModeGP: {bg.Recipe.DisplayName?.Text}", valuable, forceSwitch: true);
                }
                var pin = unlocked.FirstOrDefault(r => r.Recipe.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase));
                if (pin != null) return StartSpot(pin, $"Pin: {pin.Recipe.DisplayName?.Text}", forceSwitch: true);
                return $"Pin Locked: {manualKey}";
            }

            if (focusReq != null)
            {
                var questSpots = focusReq.IsQuestWork
                    ? action.Recipes.Values.Where(r => IsQuestRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Location.Requirements, r.Location.DisplayRequirements)).ToList()
                    : unlocked;
                if (!string.IsNullOrEmpty(focusReq.PreferredRecipeId)
                    && questSpots.FirstOrDefault(r => r.Recipe.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase)) is { } recipeSpot)
                    return StartSpot(recipeSpot, $"Focus->{focusReq.ForSkillName}: {recipeSpot.Recipe.DisplayName?.Text}", focusReq.TargetItem);
                if (focusReq.TargetItem != null)
                {
                    ctx.TryOpenContainersFor(focusReq.ContainerOutput ?? focusReq.TargetItem, includeTarget: false);
                    var focusSpot = questSpots
                        .Select(r => (r, s: MatchItemSourceScore(ctx, focusReq.TargetItem, it => FishDropScore(r, it))))
                        .Where(x => x.s > 0)
                        .OrderByDescending(x => ReferenceEquals(x.r, focusReq.Source?.Payload)).ThenByDescending(x => x.s / AvgInterval(x.r))
                        .ThenByDescending(x => ScoreXp(x.r))
                        .Select(x => x.r)
                        .FirstOrDefault();
                    if (focusSpot != null)
                        return StartSpot(focusSpot, $"Focus->{focusReq.ForSkillName}: {focusSpot.Recipe.DisplayName?.Text}", focusReq.TargetItem);
                }
                else if (focusReq.TrainBestXpForLevel > 0 && unlocked.Count > 0)
                {
                    var bx = BestXpSpot();
                    return StartSpot(bx, $"{focusReq.ForSkillName}: {bx.Recipe.DisplayName?.Text}");
                }
            }

            if (focusReq != null)
            {
                FinishHelperAction(ctx, action, action.Entity?.Id ?? "", requireSkillOptIn: true);
                return "Waiting for " + focusReq.Requirements;
            }

            string pickedStatus = string.Empty;
            bool ok = TryRunAcrossCategories(ctx, entity.MasteryGuild, entity, entity.Toolbelt, entity.ToolbeltEquipping,
                tryDirect: (task, tier) =>
                {
                    ActiveFishingRecipe? match = task.Task.Goal switch
                    {
                        FishRecipeGoal frg => unlocked.FirstOrDefault(r => r.Recipe == frg.Recipe),
                        _ => null
                    };
                    if (match == null) return false;
                    pickedStatus = StartSpot(match, $"{tier}: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryDrop: (task, tier) =>
                {
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    ctx.TryOpenContainersFor(targetItem);
                    if (targetItem == null) return false;
                    var match = unlocked
                        .Select(r => (r, s: MatchItemSourceScore(ctx, targetItem, it => FishDropScore(r, it))))
                        .Where(x => x.s > 0)
                        .OrderByDescending(x => x.s / AvgInterval(x.r))
                        .Select(x => x.r)
                        .FirstOrDefault();
                    if (match == null) return false;
                    pickedStatus = StartSpot(match, $"{tier} Drop: {match.Recipe.DisplayName?.Text}", targetItem);
                    return true;
                },
                tryMoney: (_, tier) =>
                {
                    var match = BestMoneySpot();
                    var pricyFish = match.Recipe.RandomProducts.Items
                        .OrderByDescending(p => p.Item?.SellsFor.Quantity ?? 0)
                        .Select(p => p.Item)
                        .FirstOrDefault();
                    pickedStatus = StartSpot(match, $"{tier} GP: {match.Recipe.DisplayName?.Text}", pricyFish);
                    return true;
                },
                tryPet: (_, tier) =>
                {
                    var match = unlocked.OrderBy(AvgInterval).First();
                    pickedStatus = StartSpot(match, $"{tier} Pet: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                tryXp: (_, tier) =>
                {
                    var match = BestXpSpot();
                    pickedStatus = StartSpot(match, $"{tier} XP: {match.Recipe.DisplayName?.Text}");
                    return true;
                },
                preferXpWhenConcreteBlocked: true);

            if (ok) return pickedStatus;

            var maxSpot = BestXpSpot();
            return StartSpot(maxSpot, $"MaxXP: {maxSpot.Recipe.DisplayName?.Text}");
        }

        // ---------------- 4. SHARED CATEGORIZED CRAFTING ENGINE ----------------
        internal static IEnumerable<(Item Item, int Quantity)> GetCraftingItemCosts(IActiveCraftingRecipe recipe)
        {
            return recipe.Stats.ItemCost.Values
                .Select(node => node.Value)
                .Where(cost => cost.Quantity > 0)
                .GroupBy(cost => cost.Item)
                .Select(costs => (costs.Key, costs.Sum(cost => cost.Quantity)));
        }

        private static bool CanCraftWithReserve<TRecipe, TActive>(
            AutoContext ctx, CraftingActionComponent<TRecipe, TActive> action, TActive recipe)
            where TRecipe : class, ICraftingRecipe, INamespacedDataClass<TRecipe>
            where TActive : class, IActiveCraftingRecipe =>
            CanCraftWithReserveCore(ctx, action, recipe, allowEquipmentLastCopy: false);

        private static bool CanCraftWithReserveCore<TRecipe, TActive>(
            AutoContext ctx, CraftingActionComponent<TRecipe, TActive> action, TActive recipe,
            bool allowEquipmentLastCopy)
            where TRecipe : class, ICraftingRecipe, INamespacedDataClass<TRecipe>
            where TActive : class, IActiveCraftingRecipe
        {
            string? skillId = action.Entity?.Id;
            bool current = action.IsStarted ? ReferenceEquals(action.CreatingRecipe, recipe) : ReferenceEquals(action.SelectedRecipe, recipe);
            bool useEquipmentLastCopy = allowEquipmentLastCopy
                || (ctx.AllowGearInputSpend && AutoContext.IsEquipmentUpgradeTarget(ctx.AuthorizedTargetItem));
            foreach (var cost in GetCraftingItemCosts(recipe))
            {
                if (ctx.IsBankItemLocked(cost.Item)) return false;
                int spendable = useEquipmentLastCopy && AutoContext.IsEquipmentUpgradeIngredient(cost.Item)
                    ? ctx.GetUpgradeEquipmentCount(cost.Item, ctx.ActiveGearProjectItem)
                    : ctx.AllowGearInputSpend
                        ? ctx.GetSpendableGearUpgradeMaterialCount(cost.Item, ctx.ActiveGearProjectItem)
                        : ctx.GetSpendableItemCount(cost.Item);
                // The recipe runs on whatever has arrived; an input another skill is delivering a few at a time is only
                // noted, so the status line can stay the same while the skill alternates between crafting and waiting.
                if (current && skillId != null && spendable < (long)cost.Quantity * TrickleCrafts
                    && ctx.Cache.IsArrivingFromOtherSkill(cost.Item, skillId))
                    ctx.Cache.TrickleInputBySkill[skillId] = cost.Item;
                if (spendable < cost.Quantity) return false;
            }
            return action.CanCreateRecipe(recipe);
        }

        /// <summary>Below this many crafts' worth, an arriving input counts as a trickle for the status line.</summary>
        internal const int TrickleCrafts = 5;

        private static void CancelCraftingStop(StaticGameCache cache, ActionComponent action)
        {
            if (cache.PendingCraftStops.Remove(action, out var detach))
                detach();
        }

        private static void StopCraftingAfterRecipe<TRecipe, TActive>(
            StaticGameCache cache, CraftingActionComponent<TRecipe, TActive> action, TActive running,
            bool requireSkillOptIn = true)
            where TRecipe : class, ICraftingRecipe, INamespacedDataClass<TRecipe>
            where TActive : class, IActiveCraftingRecipe
        {
            if (action.QueueStop || cache.PendingCraftStops.ContainsKey(action))
                return;

            void OnRecipeChanged(object? sender, EventArgs e) => CancelCraftingStop(cache, action);

            void OnRecipeCreated(object? sender, CraftingRecipeCreatedEventArgs<TActive> e)
            {
                CancelCraftingStop(cache, action);
                if (action.IsStarted && ReferenceEquals(e.Recipe, running) && ReferenceEquals(action.CreatingRecipe, running)
                    && AutomationConfigStore.AutomationRunning
                    && (action.Entity?.Id is not { } skillId || !AutomationConfigStore.IsNonCombatManual(skillId))
                    && (!requireSkillOptIn || (action.Entity?.Id is { } reqId && AutomationConfigStore.CanAutomate(reqId))))
                {
                    // The callback runs after the entire recipe, while the game can still honor a queued stop.
                    action.QueueOrTryStop();
                }
            }

            cache.PendingCraftStops.Add(action, () =>
            {
                action.RecipeCreated -= OnRecipeCreated;
                action.CreatingRecipeChanged -= OnRecipeChanged;
            });
            action.RecipeCreated += OnRecipeCreated;
            action.CreatingRecipeChanged += OnRecipeChanged;
        }

        private static bool IsTreeMidCut(WoodcuttingActionComponent action, WoodcuttingTree tree) =>
            !tree.Health.IsDead && (tree.Health.Current < tree.Health.Maximum.Value
                || action.ActionTimer is { IsRunning: true, Progress: > 0.05 });

        private static void FinishWoodcuttingTree(StaticGameCache cache, WoodcuttingActionComponent action,
            WoodcuttingTree running, string skillId, bool requireSkillOptIn)
        {
            if (action.QueueStop || cache.PendingTreeFinish?.Tree == running) return;
            cache.PendingTreeFinish?.Cancel();

            void Cancel()
            {
                action.TreeCut -= OnCut;
                action.Stopped -= OnStopped;
                action.CuttingTreeChanged -= OnTreeChanged;
                cache.PendingTreeFinish = null;
            }

            void OnCut(object? sender, TreeCutEventArgs args)
            {
                if (!ReferenceEquals(args.Tree, running)) return;
                Cancel();
                if (action.IsStarted && ReferenceEquals(action.CuttingTree, running)
                    && AutomationConfigStore.AutomationRunning
                    && !AutomationConfigStore.IsNonCombatManual(skillId)
                    && (!requireSkillOptIn || AutomationConfigStore.CanAutomate(skillId)))
                    action.QueueOrTryStop();
            }

            void OnStopped(object? sender, ActionEventArgs args) => Cancel();
            void OnTreeChanged(object? sender, EventArgs args) => Cancel();

            cache.PendingTreeFinish = (running, Cancel);
            action.TreeCut += OnCut;
            action.Stopped += OnStopped;
            action.CuttingTreeChanged += OnTreeChanged;
        }

        private static bool IsHuntMidCycle(HuntingActionComponent action, ActiveHuntingAnimal animal) =>
            action.IsStarted && ReferenceEquals(action.CurrentAnimal, animal)
            && (animal.State is HuntState.Tracking or HuntState.Trapping || animal.CurrentStep > 0);

        private static void FinishHuntingAnimal(
            StaticGameCache cache,
            HuntingActionComponent action,
            ActiveHuntingAnimal running,
            string skillId,
            bool requireSkillOptIn)
        {
            if (action.QueueStop || cache.PendingHuntFinish?.Animal == running) return;
            cache.PendingHuntFinish?.Cancel();

            void Cancel()
            {
                action.AnimalTrapped -= OnHuntFinished;
                action.AnimalEscaped -= OnHuntFinished;
                action.Stopped -= OnStopped;
                action.CurrentAnimalChanged -= OnAnimalChanged;
                cache.PendingHuntFinish = null;
            }

            void OnHuntFinished(object? sender, GamesByMalcs.Melvor2.Entities.Hunting.HuntingAnimalEventArgs args)
            {
                if (!ReferenceEquals(action.CurrentAnimal, running) && !ReferenceEquals(args.ActiveAnimal, running)) return;
                Cancel();
                if (action.IsStarted && ReferenceEquals(action.CurrentAnimal, running)
                    && AutomationConfigStore.AutomationRunning
                    && !AutomationConfigStore.IsNonCombatManual(skillId)
                    && (!requireSkillOptIn || AutomationConfigStore.CanAutomate(skillId)))
                    action.QueueOrTryStop();
            }

            void OnStopped(object? sender, ActionEventArgs args) => Cancel();
            void OnAnimalChanged(object? sender, GamesByMalcs.Melvor2.Core.ValueChangedEventArgs<ActiveHuntingAnimal?> args) => Cancel();

            cache.PendingHuntFinish = (running, Cancel);
            action.AnimalTrapped += OnHuntFinished;
            action.AnimalEscaped += OnHuntFinished;
            action.Stopped += OnStopped;
            action.CurrentAnimalChanged += OnAnimalChanged;
        }

        internal static void FinishHelperAction(AutoContext ctx, ActionComponent? action, string skillId,
            bool requireSkillOptIn = false, Func<bool>? stopStillWanted = null)
        {
            if (action?.IsStarted != true) return;
            switch (action)
            {
                case WoodcuttingActionComponent woodcutting when woodcutting.CuttingTree is { } tree
                    && IsTreeMidCut(woodcutting, tree):
                    FinishWoodcuttingTree(ctx.Cache, woodcutting, tree, skillId, requireSkillOptIn);
                    return;
                case HuntingActionComponent hunting when hunting.CurrentAnimal is { } hunt
                    && IsHuntMidCycle(hunting, hunt):
                    FinishHuntingAnimal(ctx.Cache, hunting, hunt, skillId, requireSkillOptIn);
                    return;
                case ArtisanActionComponent artisan when artisan.CreatingRecipe is { } recipe:
                    StopCraftingAfterRecipe(ctx.Cache, artisan, recipe, requireSkillOptIn);
                    return;
                case CookingActionComponent cooking when cooking.CreatingRecipe is { } recipe:
                    StopCraftingAfterRecipe(ctx.Cache, cooking, recipe, requireSkillOptIn);
                    return;
                case FiremakingActionComponent fire when fire.CreatingRecipe is { } recipe:
                    StopCraftingAfterRecipe(ctx.Cache, fire, recipe, requireSkillOptIn);
                    return;
                case HerbloreActionComponent herbs when herbs.CreatingRecipe is { } recipe:
                    StopCraftingAfterRecipe(ctx.Cache, herbs, recipe, requireSkillOptIn);
                    return;
            }

            var timer = action.ActionTimer;
            if (timer == null || !timer.IsRunning)
            {
                action.QueueOrTryStop();
                return;
            }
            var pending = ctx.Cache.PendingForegroundStops;
            if (pending.TryGetValue(action, out var waiting))
            {
                // Still waiting on the same timer for less than a minute: keep waiting. A boundary that never comes
                // (the game replaced the action's timer, e.g. on a new rock or tree) used to leave the skill showing
                // "Finish: …" forever; drop it and listen to the current timer instead.
                if (ReferenceEquals(waiting.Timer, timer) && ModClock.UtcNow - waiting.Since < TimeSpan.FromSeconds(60)) return;
                waiting.Cancel();
                if (!ReferenceEquals(waiting.Timer, timer)) { action.QueueOrTryStop(); return; }
            }

            void Remove()
            {
                timer.Fired -= OnBoundary;
                action.Stopped -= OnStopped;
                ctx.Cache.PendingForegroundStops.Remove(action);
            }
            void OnBoundary(object? sender, EventArgs args)
            {
                Remove();
                if (AutomationConfigStore.AutomationRunning
                    && !AutomationConfigStore.IsNonCombatManual(skillId)
                    && (!requireSkillOptIn || AutomationConfigStore.CanAutomate(skillId))
                    && action.IsStarted && (stopStillWanted?.Invoke() ?? true))
                    action.QueueOrTryStop();
            }
            void OnStopped(object? sender, ActionEventArgs args) => Remove();
            timer.Fired += OnBoundary;
            action.Stopped += OnStopped;
            pending[action] = (timer, ModClock.UtcNow, Remove);
        }

        private static void StopUnaffordableCraft<TRecipe, TActive>(
            AutoContext ctx, CraftingActionComponent<TRecipe, TActive> action)
            where TRecipe : class, ICraftingRecipe, INamespacedDataClass<TRecipe>
            where TActive : class, IActiveCraftingRecipe
        {
            CancelCraftingStop(ctx.Cache, action);
            if (action.IsStarted && !action.QueueStop && action.CreatingRecipe is TActive running
                && !CanCraftWithReserve(ctx, action, running))
            {
                action.QueueOrTryStop();
            }
        }

        private static void StartCraftingTarget<TCat, TActiveCat, TRecipe, TActive>(
            AutoContext ctx,
            CategorizedCraftingActionComponent<TCat, TActiveCat, TRecipe, TActive> action,
            TActive target,
            TCat category,
            Action? beforeSelect = null,
            bool forceSwitch = false)
            where TCat : RecipeCategory, INamespacedDataClass<TCat>
            where TActiveCat : class, IActiveCraftingRecipeCategory
            where TRecipe : class, ICategorizedRecipe<TCat>, INamespacedDataClass<TRecipe>
            where TActive : class, IActiveCategorizedRecipe
        {
            string lockKey = action.Entity?.Id ?? typeof(TActive).Name;
            var now = ModClock.UtcNow;
            double desiredLockSec = target is ActiveArtisanRecipe artTarget
                ? Math.Max(15.0, artTarget.Stats.Interval.Value / 1000.0 * Math.Max(1, artTarget.Stats.Steps.Value) * 4.0)
                : 15.0;

            if (action.IsStarted && action.CreatingRecipe is TActive running)
            {
                if (!CanCraftWithReserve(ctx, action, running))
                {
                    StopUnaffordableCraft(ctx, action);
                    ctx.Cache.CraftCommitLocks.Remove(lockKey);
                }
                else
                {
                    bool hasLock = ctx.Cache.CraftCommitLocks.TryGetValue(lockKey, out var lockInfo)
                        && ReferenceEquals(lockInfo.Recipe, running);

                    if (ReferenceEquals(running, target))
                    {
                        CancelCraftingStop(ctx.Cache, action);
                        AutomationBudget.TrackAction(action, action.Entity?.Id ?? lockKey, ctx.ReservedUpgradeGold,
                            allowRecipeSpend: ctx.AllowRecipeInputSpend,
                            gearProject: ctx.AllowGearInputSpend ? ctx.ActiveGearProjectItem : null,
                            authorizedRecipe: target);
                        if (!hasLock)
                            ctx.Cache.CraftCommitLocks[lockKey] = (target, now.AddSeconds(desiredLockSec));
                    }
                    else if ((forceSwitch || !hasLock || now >= lockInfo.LockUntil) && CanCraftWithReserve(ctx, action, target))
                    {
                        StopCraftingAfterRecipe(ctx.Cache, action, running);
                    }
                    else
                    {
                        CancelCraftingStop(ctx.Cache, action);
                    }

                    return;
                }
            }

            if (action.IsStarted || !CanCraftWithReserve(ctx, action, target))
                return;

            beforeSelect?.Invoke();
            if (action.SelectedCategory == null && action.ActiveCategories.TryGetValue(category, out var activeCat))
                action.SelectCategory(activeCat);
            if (!ReferenceEquals(action.SelectedRecipe, target))
                action.SelectRecipe(target);
            AutomationBudget.TrackAction(action, action.Entity?.Id ?? lockKey, ctx.ReservedUpgradeGold,
                allowRecipeSpend: ctx.AllowRecipeInputSpend,
                gearProject: ctx.AllowGearInputSpend ? ctx.ActiveGearProjectItem : null,
                authorizedRecipe: target);
            action.StartCreating();
            if (action.IsStarted && ReferenceEquals(action.CreatingRecipe, target))
                ctx.Cache.CraftCommitLocks[lockKey] = (target, now.AddSeconds(desiredLockSec));
        }

        private static TActive? ResolveCraftingPrerequisite<TCat, TActiveCat, TRecipe, TActive>(
            AutoContext ctx,
            CategorizedCraftingActionComponent<TCat, TActiveCat, TRecipe, TActive> action,
            IReadOnlyList<TActive> unlocked,
            TActive desired,
            Func<TActive, IEnumerable<Item>> getProducts,
            HashSet<TActive> visiting,
            int depth = 0,
            bool allowEquipmentLastCopy = false)
            where TCat : RecipeCategory, INamespacedDataClass<TCat>
            where TActiveCat : class, IActiveCraftingRecipeCategory
            where TRecipe : class, ICategorizedRecipe<TCat>, INamespacedDataClass<TRecipe>
            where TActive : class, IActiveCategorizedRecipe
        {
            static int BatchTargetFor(Item item, int perCraftQty)
            {
                string lid = item.LocalId;
                if (lid.EndsWith("Rune", StringComparison.OrdinalIgnoreCase) ||
                    lid.Contains("Shaft", StringComparison.OrdinalIgnoreCase) ||
                    lid.Contains("Headless", StringComparison.OrdinalIgnoreCase))
                {
                    return Math.Max(150, perCraftQty * 5);
                }
                return Math.Max(50, perCraftQty * 15);
            }

            int CostAvailable(Item costItem, bool allowLast) =>
                allowLast && AutoContext.IsEquipmentUpgradeIngredient(costItem)
                    ? ctx.GetUpgradeEquipmentCount(costItem, ctx.ActiveGearProjectItem)
                    : ctx.AllowGearInputSpend
                        ? ctx.GetSpendableGearUpgradeMaterialCount(costItem, ctx.ActiveGearProjectItem)
                        : ctx.GetSpendableItemCount(costItem);

            // Batch hysteresis: if currently crafting a direct prerequisite ingredient, finish a healthy batch before switching back,
            // unless another sibling ingredient also needs crafting or a self-crafted rune already meets the recipe's requirement.
            if (depth == 0 && action.IsStarted && action.CreatingRecipe != null && !EqualityComparer<TActive>.Default.Equals(action.CreatingRecipe, desired))
            {
                var running = action.CreatingRecipe;
                if (CanCraftWithReserve(ctx, action, running))
                {
                    var runningProds = getProducts(running).ToHashSet();
                    var desiredCosts = GetCraftingItemCosts(desired).ToList();
                    bool canCraftDesiredNow = CanCraftWithReserveCore(ctx, action, desired, allowEquipmentLastCopy);
                    bool anyOtherMissing = desiredCosts.Any(other =>
                        !runningProds.Contains(other.Item) && CostAvailable(other.Item, allowEquipmentLastCopy) < other.Quantity);
                    foreach (var iq in desiredCosts)
                    {
                        if (!runningProds.Contains(iq.Item)) continue;
                        bool runeReady = iq.Item.LocalId.EndsWith("Rune", StringComparison.OrdinalIgnoreCase)
                            && ctx.GetSpendableItemCount(iq.Item) >= iq.Quantity;
                        if (CostAvailable(iq.Item, allowEquipmentLastCopy) < iq.Quantity)
                            return running;
                        if (!runeReady && !anyOtherMissing && !canCraftDesiredNow
                            && ctx.GetUsableItemCount(iq.Item) < BatchTargetFor(iq.Item, iq.Quantity))
                            return running;
                    }
                }
            }

            if (CanCraftWithReserveCore(ctx, action, desired, allowEquipmentLastCopy)) return desired;
            if (depth >= 4 || !visiting.Add(desired)) return null;

            // Do not waste crafts building prerequisites (e.g. Bread) if another sibling ingredient (e.g. Raw Chicken)
            // is locked or reserved away and has no in-skill recipe to produce it.
            foreach (var sib in GetCraftingItemCosts(desired))
            {
                if (CostAvailable(sib.Item, allowEquipmentLastCopy) >= sib.Quantity) continue;
                bool hardBlocked = ctx.IsBankItemLocked(sib.Item)
                    || (ctx.GetUsableItemCount(sib.Item) >= sib.Quantity
                        && !unlocked.Any(p => !ReferenceEquals(p, desired) && getProducts(p).Contains(sib.Item)));
                if (hardBlocked)
                {
                    visiting.Remove(desired);
                    return null;
                }
            }

            foreach (var iq in GetCraftingItemCosts(desired))
            {
                int reqQty = iq.Quantity;
                if (CostAvailable(iq.Item, allowEquipmentLastCopy) >= reqQty || ctx.IsBankItemLocked(iq.Item)) continue;

                if (ctx.TryAcquireMissingIngredient(iq.Item, reqQty)) continue;

                bool nestedEquipLastCopy = allowEquipmentLastCopy && AutoContext.IsEquipmentUpgradeTarget(iq.Item);
                var producers = unlocked.Where(p => getProducts(p).Contains(iq.Item)).ToList();
                foreach (var prod in producers)
                {
                    var resolved = ResolveCraftingPrerequisite(ctx, action, unlocked, prod, getProducts, visiting, depth + 1, nestedEquipLastCopy);
                    if (resolved != null) return resolved;
                }
            }

            visiting.Remove(desired);
            return CanCraftWithReserveCore(ctx, action, desired, allowEquipmentLastCopy) ? desired : null;
        }

        private static string MissingForRecipe(AutoContext ctx, IActiveCraftingRecipe recipe, RecipeIngredients? ingredients, string? name)
        {
            string missing = ctx.DescribeMissing(GetCraftingItemCosts(recipe), ingredients?.Currencies);
            return missing.Length > 0 ? $"Need {missing} for {name ?? "this recipe"}"
                : RecipeUnavailable(ctx, recipe, name);
        }

        private static string MissingForRecipeUnwound<TActive>(
            AutoContext ctx,
            IReadOnlyList<TActive> unlocked,
            TActive desired,
            Func<TActive, IEnumerable<Item>> getProducts,
            RecipeIngredients? ingredients,
            string? name) where TActive : class, IActiveCraftingRecipe
        {
            var leafTotals = new Dictionary<Item, long>();
            Item? ownInput = null;
            var visited = new HashSet<TActive>();
            void Collect(TActive target, int qtyNeeded, int depth)
            {
                if (!visited.Add(target) || depth > 3) return;
                int prodYield = 1;
                if (target is ActiveArtisanRecipe art && depth > 0)
                    prodYield = Math.Max(1, art.Recipe.Products.FirstOrDefault()?.Quantity ?? 1);
                long crafts = Math.Max(1L, (long)Math.Ceiling(qtyNeeded / (double)prodYield));
                foreach (var iq in GetCraftingItemCosts(target))
                {
                    if (iq.Quantity <= 0) continue;
                    long totalReq = (long)iq.Quantity * crafts;
                    long spendable = ctx.IsBankItemLocked(iq.Item) ? 0 : ctx.GetSpendableItemCount(iq.Item);
                    long missingQty = totalReq - spendable;
                    if (missingQty <= 0) continue;
                    var selfProducer = unlocked.FirstOrDefault(r => !visited.Contains(r) && getProducts(r).Contains(iq.Item));
                    if (selfProducer != null && depth < 3)
                    {
                        ownInput ??= iq.Item;
                        Collect(selfProducer, (int)Math.Min(int.MaxValue, missingQty), depth + 1);
                    }
                    else
                        leafTotals[iq.Item] = Math.Min(int.MaxValue, leafTotals.GetValueOrDefault(iq.Item) + missingQty);
                }
                visited.Remove(target);
            }

            Collect(desired, 1, 0);
            string missing = leafTotals.Count > 0
                ? ctx.DescribeMissing(leafTotals.Select(kv => (kv.Key, (int)Math.Min(int.MaxValue, kv.Value + ctx.GetSpendableItemCount(kv.Key)))), ingredients?.Currencies)
                : ctx.DescribeMissing(GetCraftingItemCosts(desired), ingredients?.Currencies);
            string result = missing.Length > 0 ? $"Need {missing} for {name ?? "this recipe"}"
                : RecipeUnavailable(ctx, desired, name, getProducts(desired));
            return ownInput == null ? result : $"{result} · This skill can make {ownInput.DisplayName?.Singular ?? ownInput.LocalId}";
        }

        private static string RecipeUnavailable(AutoContext ctx, IActiveCraftingRecipe recipe, string? name, IEnumerable<Item>? products = null)
        {
            products ??= recipe switch
            {
                ActiveArtisanRecipe artisan => artisan.Recipe.Products.Select(p => p.Item),
                ActiveCookingRecipe cooking => cooking.Recipe.Products.Select(p => p.Item),
                ActiveHerbloreRecipe herblore => herblore.Recipe.Products.Select(p => p.Item),
                ActiveFiremakingRecipe firemaking => firemaking.Recipe.Products.Select(p => p.Item),
                _ => null
            };
            return ctx.BankBlocksOutput(products) ? $"Bank full · {name ?? "Free space for the output"}"
                : $"Recipe unavailable · {name ?? "Check recipe requirements"}";
        }
    }
}
