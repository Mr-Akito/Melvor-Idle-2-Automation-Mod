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
        public static string HandleThieving(AutoContext ctx, ThievingEntity entity, FocusSupplyRequest? focusReq = null)
        {
            var action = entity.Action;
            ctx.OpenAllOpenablesKeepOne();

            // Optional distractions are purchased for the running location only.
            if (ctx.AutoPrepare && AutomationConfigStore.Settings.BuyThievingDistractions && action.CurrentRecipe is { } current
                && action.IsStarted && ctx.Shop?.Shop is { } shop)
            {
                var loc = action.ActiveLocations.Values.FirstOrDefault(l => l.Data == current.Recipe.Category);
                var purchase = loc?.AvailableDistractions.Select(distraction => distraction.LinkedShopPurchase)
                    .Where(p => p != null && !shop.IsPurchased(p) && AutoContext.AreMet(p.Requirements)
                        && AutoContext.AreMet(p.DisplayRequirements) && ctx.CanAfford(p.Costs)
                        && p.Costs.Items.All(cost => !ctx.IsBankItemLocked(cost.Item)))
                    .OrderBy(p => AutomationBudget.GoldCost(p!.Costs.Currencies)).FirstOrDefault();
                if (purchase != null)
                    shop.ProcessPurchase(purchase, 1);
            }

            if (action.StunState == ThievingStunState.Stunned)
            {
                ctx.EnsureFoodSafe(entity.Food, entity.Health, action.CurrentRecipe?.Recipe.Damage ?? 20, out _);
                // A stun is part of pickpocketing: keep showing the target instead of flipping on every failed theft.
                return ctx.Cache.LastRunningStatus.TryGetValue(entity.Id, out var running)
                    && !running.StartsWith("Stunned", StringComparison.Ordinal) ? running : "Stunned (waiting)";
            }

            var unlocked = action.ActiveRecipes.Values
                .Where(r => IsRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Recipe.Category?.Requirements, r.Recipe.Category?.DisplayRequirements)
                    && action.CanThieveRecipe(r)
                    && action.GetSuccessChance(r) > 0)
                .ToList();
            if (unlocked.Count == 0 && focusReq?.IsQuestWork != true) return "No targets unlocked";

            bool IsSurvivable(ActiveThievingRecipe r) => entity.Health == null || entity.Health.Max > r.Recipe.Damage;
            double ScoreXp(ActiveThievingRecipe r)
            {
                double xp = r.Stats.Experience.XpToAdd.Value > 0 ? r.Stats.Experience.XpToAdd.Value : r.Recipe.BaseExperience;
                return PerHour(xp, TheftMs(r)); // failed attempts and stuns included
            }
            double ProfitRate(ActiveThievingRecipe r)
            {
                static double Value(GamesByMalcs.Melvor2.Random.IReadOnlyWeightedTable<GamesByMalcs.Melvor2.Data.DropTables.WeightedItemDrop>? table)
                    => table?.Items.Sum(drop => drop.Weight * ItemValue(drop.Item, (drop.MinQuantity + (double)drop.MaxQuantity) / 2))
                        / Math.Max(1, table?.TotalWeight ?? 0) ?? 0;
                // Loot is rolled on every successful pickpocket; the completion table once per finished theft.
                double gp = r.Stats.CurrencyReward.Value is { Currency.LocalId: "GoldPieces" } reward
                    ? (reward.MinQuantity + (double)reward.MaxQuantity) / 2 * Math.Clamp(r.Stats.CurrencyLootChance.Value, 0, 1) : 0;
                double items = (Value(r.Recipe.CommonDropTable) * Math.Clamp(r.Stats.CommonLootChance.Value, 0, 1)
                    + Value(r.Recipe.RareDropTable) * Math.Clamp(r.Stats.RareLootChance.Value, 0, 1)) * TheftQuantity(r);
                return PerHour(gp + items, PickpocketMs(r)) + PerHour(Value(r.Recipe.CompletionDropTable) * TheftQuantity(r), TheftMs(r));
            }

            double DropsItemScore(ActiveThievingRecipe r, Item item)
            {
                double s = 0;
                if (r.Recipe.CommonDropTable != null)
                {
                    double tw = Math.Max(1, r.Recipe.CommonDropTable.TotalWeight);
                    foreach (var d in r.Recipe.CommonDropTable.Items) if (d.Item == item) s += r.Recipe.BaseCommonLootChance * (d.Weight / tw);
                }
                if (r.Recipe.RareDropTable != null)
                {
                    double tw = Math.Max(1, r.Recipe.RareDropTable.TotalWeight);
                    foreach (var d in r.Recipe.RareDropTable.Items) if (d.Item == item) s += r.Recipe.BaseRareLootChance * (d.Weight / tw);
                }
                if (r.Recipe.CompletionDropTable != null)
                {
                    double tw = Math.Max(1, r.Recipe.CompletionDropTable.TotalWeight);
                    foreach (var d in r.Recipe.CompletionDropTable.Items) if (d.Item == item) s += d.Weight / tw;
                }
                return s;
            }

            bool TryStartSafe(ActiveThievingRecipe target, out string status, string prefix, out bool pausedForHp, bool forceSwitch = false)
            {
                pausedForHp = false;
                if (!IsSurvivable(target))
                {
                    status = $"Unsafe (>MaxHP): {target.Recipe.DisplayName?.Text}";
                    return false;
                }
                if (!ctx.EnsureFoodSafe(entity.Food, entity.Health, target.Recipe.Damage, out string hpNote))
                {
                    if (action.IsStarted && entity.Health.Current <= target.Recipe.Damage) action.TryStop(true);
                    pausedForHp = true;
                    status = $"WaitHP ({target.Recipe.DisplayName?.Text}): {hpNote}";
                    return false;
                }
                if (!EnsureSelectedWithCommitLock(ctx, action, action.CurrentRecipe, target, entity.Id, 10.0, () =>
                {
                    if (target.Recipe.Category != null && action.SelectedCategory?.Data != target.Recipe.Category)
                    {
                        var loc = action.ActiveLocations.Values.FirstOrDefault(l => l.Data == target.Recipe.Category);
                        if (loc != null) action.SelectCategory(loc);
                    }
                    action.TryStartActiveRecipe(target);
                }, forceSwitch))
                {
                    status = $"Finish: {action.CurrentRecipe?.Recipe.DisplayName?.Text ?? target.Recipe.DisplayName?.Text}";
                    return true;
                }
                status = $"{prefix}: {target.Recipe.DisplayName?.Text}";
                return true;
            }

            ActiveThievingRecipe? BestSafeXp()
            {
                var surv = unlocked.Where(IsSurvivable).ToList();
                var pool = surv.Count > 0 ? surv : unlocked;
                return pool.Where(r => entity.Health.Current > r.Recipe.Damage || ctx.AutoPrepare).OrderByDescending(ScoreXp).FirstOrDefault()
                    ?? pool.OrderByDescending(ScoreXp).FirstOrDefault();
            }

            ActiveThievingRecipe? BestSafeGp()
            {
                var surv = unlocked.Where(IsSurvivable).ToList();
                var pool = surv.Count > 0 ? surv : unlocked;
                return pool.Where(r => entity.Health.Current > r.Recipe.Damage || ctx.AutoPrepare).OrderByDescending(ProfitRate).ThenByDescending(ScoreXp).FirstOrDefault()
                    ?? pool.OrderByDescending(ProfitRate).ThenByDescending(ScoreXp).FirstOrDefault();
            }

            string? manualKey = ctx.GetManualTarget(entity.Id);
            if (!string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThievingRecipe? pin = manualKey.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase) ? BestSafeXp()
                    : (manualKey.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase) ? BestSafeGp()
                    : unlocked.FirstOrDefault(r => r.Recipe.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase)));
                if (pin != null)
                {
                    string lbl = manualKey.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase) ? "ModeGP" : (manualKey.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase) ? "ModeXP" : "Pin");
                    TryStartSafe(pin, out var pinSt, lbl, out _, forceSwitch: true);
                    return pinSt;
                }
                return $"Pin Locked: {manualKey}";
            }

            if (focusReq != null)
            {
                var questPool = focusReq.IsQuestWork
                    ? action.ActiveRecipes.Values
                        .Where(r => IsQuestRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.Category?.Requirements, r.Recipe.Category?.DisplayRequirements)
                            && action.CanThieveRecipe(r)
                            && action.GetSuccessChance(r) > 0)
                        .ToList()
                    : unlocked;
                if (focusReq.PreferredRecipeId is { } targetId
                    && questPool.FirstOrDefault(r => r.Recipe.Id == targetId && IsSurvivable(r)) is { } targetRecipe)
                {
                    if (TryStartSafe(targetRecipe, out var targetStatus, $"Quest: {focusReq.ForSkillName}", out bool waiting) || waiting)
                        return targetStatus;
                }
                if (focusReq.TargetItem != null)
                {
                    ctx.TryOpenContainersFor(focusReq.ContainerOutput ?? focusReq.TargetItem, includeTarget: false);
                    var focusTarget = questPool
                        .Where(IsSurvivable)
                        .Select(r => (r, s: MatchItemSourceScore(ctx, focusReq.TargetItem, it => DropsItemScore(r, it))))
                        .Where(x => x.s > 0)
                        .OrderByDescending(x => ReferenceEquals(x.r, focusReq.Source?.Payload)).ThenByDescending(x => x.s * action.GetSuccessChance(x.r) / Math.Max(0.2, x.r.Stats.Interval.Value))
                        .Select(x => x.r)
                        .FirstOrDefault();
                    if (focusTarget != null)
                    {
                        if (TryStartSafe(focusTarget, out var fSt, $"Focus->{focusReq.ForSkillName}", out bool waitHp) || waitHp)
                            return fSt;
                    }
                }
                else if (focusReq.TrainBestXpForLevel > 0)
                {
                    var bx = BestSafeXp();
                    if (bx != null && (TryStartSafe(bx, out var fSt, focusReq.ForSkillName, out bool waitHp) || waitHp))
                        return fSt;
                }
            }

            if (focusReq != null)
            {
                FinishHelperAction(ctx, action, action.Entity?.Id ?? "", requireSkillOptIn: true);
                return "Waiting for " + focusReq.Requirements;
            }

            string pickedStatus = string.Empty;
            bool waitHold = false;
            bool ok = TryRunAcrossCategories(ctx, entity.MasteryGuild, entity, entity.Toolbelt, entity.ToolbeltEquipping,
                tryDirect: (task, tier) =>
                {
                    ActiveThievingRecipe? match = task.Task.Goal switch
                    {
                        PickpocketTargetGoal ptg => unlocked.FirstOrDefault(r => r.Recipe == ptg.Target),
                        PickpocketTargetTypeGoal ptt => unlocked
                            .Where(r => r.Recipe.RecipeType == ptt.TargetType && (ptt.Location == null || r.Recipe.Category == ptt.Location) && IsSurvivable(r))
                            .OrderByDescending(ScoreXp)
                            .FirstOrDefault(),
                        _ => null
                    };
                    if (match == null) return false;
                    if (TryStartSafe(match, out pickedStatus, tier, out bool whp)) return true;
                    if (whp) { waitHold = true; return true; }
                    return false;
                },
                tryDrop: (task, tier) =>
                {
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    ctx.TryOpenContainersFor(targetItem);
                    if (targetItem == null) return false;
                    var match = unlocked
                        .Where(IsSurvivable)
                        .Select(r => (r, s: MatchItemSourceScore(ctx, targetItem, it => DropsItemScore(r, it))))
                        .Where(x => x.s > 0)
                        .OrderByDescending(x => x.s * action.GetSuccessChance(x.r) / Math.Max(0.2, x.r.Stats.Interval.Value))
                        .Select(x => x.r)
                        .FirstOrDefault();
                    if (match == null) return false;
                    if (TryStartSafe(match, out pickedStatus, tier + " Drop", out bool whp)) return true;
                    if (whp) { waitHold = true; return true; }
                    return false;
                },
                tryMoney: (_, tier) =>
                {
                    var gpTarget = BestSafeGp();
                    if (gpTarget == null) return false;
                    if (TryStartSafe(gpTarget, out pickedStatus, tier + " GP", out bool whp)) return true;
                    if (whp) { waitHold = true; return true; }
                    return false;
                },
                tryPet: (_, tier) =>
                {
                    var pTarget = unlocked.Where(IsSurvivable).OrderBy(r => Math.Max(0.2, r.Stats.Interval.Value)).FirstOrDefault();
                    if (pTarget == null) return false;
                    if (TryStartSafe(pTarget, out pickedStatus, tier + " Pet", out bool whp)) return true;
                    if (whp) { waitHold = true; return true; }
                    return false;
                },
                tryXp: (_, tier) =>
                {
                    var xTarget = BestSafeXp();
                    if (xTarget == null) return false;
                    if (TryStartSafe(xTarget, out pickedStatus, tier + " XP", out bool whp)) return true;
                    if (whp) { waitHold = true; return true; }
                    return false;
                },
                preferXpWhenConcreteBlocked: true);

            if (ok || waitHold) return pickedStatus;

            var max = BestSafeXp();
            if (max == null) return "Need MaxHP/Food";
            TryStartSafe(max, out var maxSt, "MaxXP", out _);
            return maxSt;
        }

        // ---------------- 6. HUNTING ----------------
        public static string HandleHunting(AutoContext ctx, HuntingEntity entity, FocusSupplyRequest? focusReq = null)
        {
            var action = entity.Action;
            ctx.OpenAllOpenablesKeepOne();
            if (!action.AutoSwapToNextTrap)
            {
                var prop = typeof(HuntingActionComponent).GetProperty(nameof(HuntingActionComponent.AutoSwapToNextTrap), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                prop?.SetValue(action, true);
            }

            var unlocked = action.Animals.Values
                .Where(a => IsRecipeUnlocked(a.Animal.Requirements, a.Animal.DisplayRequirements, a.Animal.ShowInMilestones, a.Location?.Location.Requirements, a.Location?.Location.DisplayRequirements))
                .ToList();
            if (unlocked.Count == 0 && focusReq?.IsQuestWork != true) return "No animals unlocked";

            bool HuntInProgress(ActiveHuntingAnimal a) =>
                action.IsStarted && action.CurrentAnimal == a && (a.State != HuntState.Idle || a.CurrentStep > 0);

            bool ConfigureAnimal(ActiveHuntingAnimal a, bool forceBait, bool requireBait = false)
            {
                int bait = a.Animal.PreferredBait != null ? ctx.GetSpendableItemCount(a.Animal.PreferredBait) : 0;
                if (requireBait && bait <= 0 && ctx.AutoPrepare && a.Animal.PreferredBait != null)
                {
                    ctx.TryAcquireMissingIngredient(a.Animal.PreferredBait, 15);
                    bait = ctx.GetSpendableItemCount(a.Animal.PreferredBait);
                }
                if (requireBait && !a.UseBait && bait <= 0 && !a.BaitConsumed)
                    return false;

                // Changing trap, trapless or bait on a running hunt resets its fail bonuses and modifiers.
                if (HuntInProgress(a))
                {
                    if (requireBait && !a.UseBait)
                    {
                        if (bait <= 0) return false;
                        a.ToggleBaitUsage(true);
                    }
                    return action.CanTrackAnimal(a);
                }

                // Keep the selected trap while it is still stocked; switching clears the native fail bonuses.
                Item? ownedTrap = a.SelectedTrap != null && a.CompatibleTraps.Contains(a.SelectedTrap)
                    && ctx.GetSpendableItemCount(a.SelectedTrap) > 0 ? a.SelectedTrap : null;
                if (ownedTrap == null)
                {
                    foreach (var trap in a.CompatibleTraps)
                    {
                        if (ctx.GetSpendableItemCount(trap) > 0) { ownedTrap = trap; break; }
                    }
                }

                if (ownedTrap == null && ctx.AutoPrepare && !a.Animal.EnableTrapless && a.CompatibleTraps.Count > 0)
                {
                    foreach (var trap in a.CompatibleTraps)
                    {
                        if ((ctx.TryBuyNeededShopItem(trap, 1) || ctx.TryBuyShopItem(trap, 1)) && ctx.GetSpendableItemCount(trap) > 0)
                        {
                            ownedTrap = trap;
                            break;
                        }
                    }
                }

                if (ownedTrap != null)
                {
                    if (a.TraplessEnabled) a.DisableTrapless();
                    if (a.SelectedTrap != ownedTrap) a.SelectTrap(ownedTrap);
                }
                else if (a.Animal.EnableTrapless && AutoContext.AreMet(a.Animal.TraplessRequirements))
                {
                    if (!a.TraplessEnabled) a.EnableTrapless();
                }

                // One rule for every path: start using bait at 15+ (or when a task needs it) and keep it on until
                // the stock runs out, so the helper and task paths no longer flip it on and off.
                bool wantBait = bait > 0 && (forceBait || a.UseBait || bait >= 15);
                if (a.UseBait != wantBait) a.ToggleBaitUsage(wantBait);
                if (requireBait && (!a.UseBait || bait <= 0)) return false;
                return action.CanTrackAnimal(a);
            }

            double HuntDuration(ActiveHuntingAnimal a) => FocusSupplyPlanner.HuntingCatchMs(a);
            double ScoreXp(ActiveHuntingAnimal a) => HuntXpRate(a);
            double ProfitRate(ActiveHuntingAnimal a) => HuntProfitRate(ctx, a, lookAhead: true);

            bool StartAnimalOrSurvey(ActiveHuntingAnimal a, bool forceSwitch = false)
            {
                var current = action.CurrentAnimal;
                bool same = ReferenceEquals(current, a);
                if (!action.IsStarted || same)
                    ctx.Cache.PendingHuntFinish?.Cancel();
                else if (current != null && IsHuntMidCycle(action, current))
                {
                    FinishHuntingAnimal(ctx.Cache, action, current, entity.Id, requireSkillOptIn: true);
                    return false;
                }

                bool switched = EnsureSelectedWithCommitLock(ctx, action, current, a, entity.Id, 12.0, () =>
                {
                    if (a.Location != null && action.SelectedLocation != a.Location) action.SelectLocation(a.Location);
                    action.SelectAnimal(a);
                    action.StartTracking();
                }, forceSwitch || focusReq != null);
                return switched && action.IsStarted && ReferenceEquals(action.CurrentAnimal, a);
            }

            string SwitchResult(ActiveHuntingAnimal desired, string activeLabel, bool forceSwitch = false) =>
                StartAnimalOrSurvey(desired, forceSwitch)
                    ? activeLabel
                    : action.IsStarted && action.CurrentAnimal is { } cur && !ReferenceEquals(cur, desired)
                        ? $"Finish: {cur.Animal.DisplayName?.Text} -> {desired.Animal.DisplayName?.Text}"
                        : $"Waiting: {desired.Animal.DisplayName?.Text}";

            ActiveHuntingAnimal? BestTrackable(Func<ActiveHuntingAnimal, double> rankBy)
            {
                foreach (var a in unlocked.OrderByDescending(rankBy))
                    if (ConfigureAnimal(a, false)) return a;
                return null;
            }

            string TrapBlocker(ActiveHuntingAnimal candidate)
            {
                var traps = candidate.CompatibleTraps;
                string names = string.Join(" or ", traps.Select(item => item.DisplayName?.Singular ?? item.LocalId).Distinct().Take(3));
                string name = candidate.Animal.DisplayName?.Text ?? candidate.Animal.LocalId;
                return names.Length > 0 ? $"Need {names} for {name}" : $"Hunt unavailable · {name}";
            }

            string? manualKey = focusReq != null ? null : ctx.GetManualTarget(entity.Id);
            if (!string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                ActiveHuntingAnimal? pin = manualKey.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase) ? BestTrackable(ScoreXp)
                    : (manualKey.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase) ? BestTrackable(ProfitRate)
                    : unlocked.FirstOrDefault(a => a.Animal.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase)));
                if (pin != null)
                {
                    if (ConfigureAnimal(pin, false))
                    {
                        string lbl = manualKey.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase) ? "ModeGP" : (manualKey.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase) ? "ModeXP" : "Pin");
                        return SwitchResult(pin, $"{lbl}: {pin.Animal.DisplayName?.Text}", forceSwitch: true);
                    }
                    return TrapBlocker(pin);
                }
                return manualKey is "BEST_XP" or "BEST_GP"
                    ? TrapBlocker(unlocked.OrderByDescending(animal => manualKey == "BEST_GP" ? ProfitRate(animal) : ScoreXp(animal)).First())
                    : $"Pin Locked: {manualKey}";
            }

            double AnimalDropScore(ActiveHuntingAnimal a, Item item)
            {
                double s = 0;
                foreach (var p in a.Animal.Products) if (p.Item == item) s += Math.Max(0.01, p.Chance);
                foreach (var p in a.Animal.SurveyingProducts) if (p.Item == item) s += Math.Max(0.01, p.Chance);
                return s;
            }

            if (focusReq != null)
            {
                var questPool = focusReq.IsQuestWork
                    ? action.Animals.Values
                        .Where(a => IsQuestRecipeUnlocked(a.Animal.Requirements, a.Animal.DisplayRequirements, a.Location?.Location.Requirements, a.Location?.Location.DisplayRequirements))
                        .ToList()
                    : unlocked;
                ActiveHuntingAnimal? unreadyAnimal = null;
                if (focusReq.TargetHuntingAnimal != null)
                {
                    var cand = questPool.FirstOrDefault(a => a.Animal == focusReq.TargetHuntingAnimal);
                    if (cand != null && ConfigureAnimal(cand, false))
                        return SwitchResult(cand, $"{focusReq.ForSkillName}: {cand.Animal.DisplayName?.Text}");
                    unreadyAnimal = cand;
                }
                else if (!string.IsNullOrEmpty(focusReq.PreferredRecipeId)
                    && questPool.FirstOrDefault(a => a.Animal.Id.Equals(focusReq.PreferredRecipeId, StringComparison.OrdinalIgnoreCase)) is { } prefAnimal)
                {
                    if (ConfigureAnimal(prefAnimal, false))
                        return SwitchResult(prefAnimal, $"{focusReq.ForSkillName}: {prefAnimal.Animal.DisplayName?.Text}");
                    unreadyAnimal = prefAnimal;
                }
                else if (focusReq.TargetItem != null)
                {
                    ctx.TryOpenContainersFor(focusReq.ContainerOutput ?? focusReq.TargetItem, includeTarget: false);
                    var fMatches = questPool
                        .Select(a => (a, s: MatchItemSourceScore(ctx, focusReq.TargetItem, it => AnimalDropScore(a, it))))
                        .Where(x => x.s > 0)
                        .OrderByDescending(x => ReferenceEquals(x.a, focusReq.Source?.Payload)).ThenByDescending(x => x.s)
                        .Select(x => x.a);
                    foreach (var cand in fMatches)
                    {
                        if (ConfigureAnimal(cand, false))
                            return SwitchResult(cand, $"Focus->{focusReq.ForSkillName}: {cand.Animal.DisplayName?.Text}");
                        unreadyAnimal ??= cand;
                    }
                }
                else if (focusReq.TrainBestXpForLevel > 0)
                {
                    var bx = BestTrackable(ScoreXp);
                    if (bx != null)
                        return SwitchResult(bx, $"{focusReq.ForSkillName}: {bx.Animal.DisplayName?.Text}");
                }
                if (unreadyAnimal != null)
                {
                    FinishHelperAction(ctx, action, action.Entity?.Id ?? "", requireSkillOptIn: true);
                    return TrapBlocker(unreadyAnimal);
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
                    bool RunCandidate(ActiveHuntingAnimal cand, bool forceBait, bool requireBait)
                    {
                        if (!ConfigureAnimal(cand, forceBait, requireBait)) return false;
                        pickedStatus = SwitchResult(cand, $"{tier}: {cand.Animal.DisplayName?.Text} ({cand.State})");
                        return true;
                    }

                    switch (task.Task.Goal)
                    {
                        case TrapAnimalGoal tag:
                        {
                            bool reqBait = tag.UsingBait;
                            bool useBait = tag.UsingBait || tag.Species != null;
                            var candidates = tag.Animal != null
                                ? unlocked.Where(a => a.Animal == tag.Animal)
                                : unlocked.Where(a => a.Animal.RareSpecies?.Items.Any(s => s.Species == tag.Species) == true)
                                    .OrderByDescending(ScoreXp);
                            foreach (var cand in candidates)
                                if (RunCandidate(cand, useBait, reqBait)) return true;
                            return false;
                        }
                        case TrapAnimalLocationGoal tlg:
                            foreach (var cand in unlocked.Where(a => a.Location?.Location == tlg.Location).OrderByDescending(ScoreXp))
                                if (RunCandidate(cand, false, false)) return true;
                            return false;
                        default:
                            if (task.Task.ConditionGoal is HuntingAnimalLevelCondition hal)
                            {
                                var cand = unlocked.FirstOrDefault(a => a.Animal == hal.Animal);
                                return cand != null && RunCandidate(cand, false, false);
                            }
                            if (task.Task.ConditionGoal is HuntingMaxLevelAnimalsCondition hml)
                            {
                                foreach (var cand in unlocked.Where(a => (a.JournalEntry?.Experience.Level ?? 0) < hml.Level)
                                    .OrderByDescending(a => a.JournalEntry?.Experience.Level ?? 0).ThenByDescending(ScoreXp))
                                {
                                    if (RunCandidate(cand, false, false)) return true;
                                }
                                return false;
                            }
                            return false;
                    }
                },
                tryDrop: (task, tier) =>
                {
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    ctx.TryOpenContainersFor(targetItem);

                    if (targetItem != null)
                    {
                        foreach (var cand in unlocked
                            .Select(a => (a, s: MatchItemSourceScore(ctx, targetItem, it => AnimalDropScore(a, it))))
                            .Where(x => x.s > 0)
                            .OrderByDescending(x => x.s)
                            .Select(x => x.a))
                        {
                            if (ConfigureAnimal(cand, false))
                            {
                                pickedStatus = SwitchResult(cand, $"{tier} Drop: {cand.Animal.DisplayName?.Text}");
                                return true;
                            }
                        }
                    }
                    else if (task.Task.ConditionGoal is HuntingAnimalSpeciesStatisticCondition hss)
                    {
                        foreach (var cand in unlocked
                            .Where(a => a.Animal.RareSpecies != null && a.Animal.RareSpecies.Items.Any(s => s.Species == hss.Species))
                            .OrderByDescending(ScoreXp))
                        {
                            if (ConfigureAnimal(cand, true))
                            {
                                pickedStatus = SwitchResult(cand, $"{tier} Drop: {cand.Animal.DisplayName?.Text}");
                                return true;
                            }
                        }
                    }

                    return false;
                },
                tryMoney: (_, tier) =>
                {
                    var bestGp = BestTrackable(ProfitRate);
                    if (bestGp == null) return false;
                    pickedStatus = SwitchResult(bestGp, $"{tier} GP: {bestGp.Animal.DisplayName?.Text}");
                    return true;
                },
                tryPet: (task, tier) =>
                {
                    IEnumerable<ActiveHuntingAnimal> candidates;
                    bool forceBait = false;
                    if (task.Task.ConditionGoal is HuntingUniqueRareSpeciesFoundCondition)
                    {
                        candidates = unlocked
                            .OrderByDescending(a => a.Animal.RareSpecies?.Items != null && a.Animal.RareSpecies.Items.Count > 0)
                            .ThenByDescending(ScoreXp);
                        forceBait = true;
                    }
                    else if (task.Task.ConditionGoal is HuntingUniqueCollectablesFoundCondition)
                    {
                        candidates = unlocked.OrderByDescending(ScoreXp);
                        forceBait = true;
                    }
                    else
                    {
                        candidates = unlocked.OrderBy(HuntDuration).ThenBy(a => a.Animal.Id, StringComparer.Ordinal); // GetNextInterval rolls RNG
                    }
                    foreach (var cand in candidates)
                    {
                        if (!ConfigureAnimal(cand, forceBait)) continue;
                        pickedStatus = SwitchResult(cand, $"{tier} Pet: {cand.Animal.DisplayName?.Text}");
                        return true;
                    }
                    return false;
                },
                tryXp: (_, tier) =>
                {
                    var fb = BestTrackable(ScoreXp);
                    if (fb == null) return false;
                    pickedStatus = SwitchResult(fb, $"{tier} XP: {fb.Animal.DisplayName?.Text}");
                    return true;
                },
                preferXpWhenConcreteBlocked: true);

            if (ok) return pickedStatus;

            var max = BestTrackable(ScoreXp);
            if (max == null) return TrapBlocker(unlocked.OrderByDescending(ScoreXp).First());
            return SwitchResult(max, $"MaxXP: {max.Animal.DisplayName?.Text}");
        }

        // ---------------- 7. AGILITY ----------------
        public static string HandleAgility(AutoContext ctx, AgilityEntity entity, FocusSupplyRequest? focusReq = null)
        {
            var action = entity.Action;
            var unlockedCourses = action.Courses.Values
                .Where(c => IsRecipeUnlocked(c.Course.Requirements, c.Course.DisplayRequirements, c.Course.ShowInMilestones, c.Course.Location?.Requirements, c.Course.Location?.DisplayRequirements))
                .ToList();
            if (unlockedCourses.Count == 0 && focusReq?.IsQuestWork != true) return "No courses unlocked";

            var spending = AutomationConfigStore.Settings;
            bool FreeCourse(ActiveAgilityCourse c) => c.Course.EntryCost == null
                || (c.Course.EntryCost.Items.Count == 0 && c.Course.EntryCost.Currencies.Count == 0);

            if (ctx.AutoPrepare && spending.BuildAgilityShortcuts && action.CurrentPath is { } currentPath)
            {
                var obstacle = currentPath.Obstacles.FirstOrDefault(obs => !obs.ShortcutCreated && !obs.Obstacle.IsTrap
                    && obs.Obstacle.ShortcutCosts != null && AutoContext.AreMet(obs.Obstacle.ShortcutRequirements)
                    && ctx.CanPayTransaction(action.GetRecipeIngrendientsTransaction(obs.Obstacle.ShortcutCosts)));
                if (obstacle != null)
                    using (AutomationBudget.UntrackedSpend()) // the game keeps no record of GP spent on shortcuts
                        obstacle.CreateShortcut();
            }

            bool CanAffordCourse(ActiveAgilityCourse c) => FreeCourse(c)
                || spending.RunPaidAgilityCourses && ctx.CanPayTransaction(action.GetRecipeIngrendientsTransaction(c.Course.EntryCost));

            void TryPrepareEntryCost(ActiveAgilityCourse c)
            {
                if (!ctx.AutoPrepare || !spending.RunPaidAgilityCourses || c.Course.EntryCost == null) return;
                foreach (var iq in c.Course.EntryCost.Items)
                {
                    if (ctx.GetSpendableItemCount(iq.Item) < iq.Quantity)
                        ctx.TryAcquireMissingIngredient(iq.Item, iq.Quantity);
                }
            }

            List<ActiveAgilityCourse> GetAffordableCourses() => unlockedCourses.Where(CanAffordCourse).ToList();
            var affordableCourses = GetAffordableCourses();

            // a failed obstacle sends the player back to the start of the path and the entry fee is paid again, so a
            // lap's real cost is the expected time (and fees) per completed lap, not the lap time times its success chance.
            double PathXpScore(ActiveAgilityCoursePath p)
            {
                var lap = AgilityLap(p);
                return lap.Success <= 0 ? 0 : PerHour(p.Path.BaseExperience, lap.MsPerCompletion);
            }
            double PathGpScore(ActiveAgilityCoursePath p)
            {
                double itemGp = p.Stats.ItemRewards.Values.Sum(iq => (iq.Value.Item?.SellsFor.Quantity ?? 0) * iq.Value.Quantity);
                double currGp = p.Stats.CurrencyRewards.Values.Where(cq => cq.Value.Currency.LocalId == "GoldPieces")
                    .Sum(cq => (double)cq.Value.Quantity);
                var fee = p.Course.Course.EntryCost;
                double entryCost = AutomationBudget.GoldCost(fee?.Currencies)
                    + (fee?.Items.Sum(cost => (double)cost.Quantity * cost.Item.SellsFor.Quantity) ?? 0);
                var lap = AgilityLap(p);
                return lap.Success <= 0 ? 0 : PerHour(itemGp + currGp - entryCost / lap.Success, lap.MsPerCompletion);
            }

            // a path is used only if its worst failure can't take the player to 0 HP (no fallback to an unsafe path).
            bool IsPathSurvivable(ActiveAgilityCoursePath p) => entity.Health == null || entity.Health.Max > p.GetMaxDamageOnFail();

            ActiveAgilityCoursePath? PickBestPath(ActiveAgilityCourse c, AgilityTechnique? desiredTech = null, bool byMoney = false)
            {
                var paths = c.ActivePaths.Values.Where(IsPathSurvivable).ToList();
                if (paths.Count == 0) return null;
                if (desiredTech != null)
                {
                    var techPaths = paths.Where(p => p.GetTechniqueExperience().Keys.Any(at => at.Technique == desiredTech) || p.Obstacles.Any(o => o.Obstacle.Technique == desiredTech)).ToList();
                    if (techPaths.Count > 0) paths = techPaths;
                }
                return (byMoney ? paths.OrderByDescending(PathGpScore) : paths.OrderByDescending(PathXpScore))
                    .ThenByDescending(p => p.GetTotalSuccessChance())
                    .FirstOrDefault();
            }

            bool StartCoursePath(ActiveAgilityCourse course, ActiveAgilityCoursePath path, out string note, string prefix, out bool pausedForHp, bool forceSwitch = false)
            {
                pausedForHp = false;
                int dmg = path.GetMaxDamageOnFail();
                if (!IsPathSurvivable(path))
                {
                    note = $"Unsafe (>MaxHP): {course.Course.DisplayName?.Text}";
                    return false;
                }
                if (!ctx.EnsureFoodSafe(entity.Food, entity.Health, dmg, out string hpNote))
                {
                    if (action.IsStarted && entity.Health.Current <= dmg) action.TryStop(true);
                    pausedForHp = true;
                    note = $"WaitHP ({course.Course.DisplayName?.Text}): {hpNote}";
                    return false;
                }
                if (action.IsStarted && action.CurrentCourse == course && course.SelectedPath == path)
                {
                    note = $"{prefix}: {course.Course.DisplayName?.Text}";
                    return true;
                }
                bool midCourseLap = action.IsStarted
                    && action.CurrentCourse?.SelectedPath is ActiveAgilityCoursePath curPath
                    && curPath.CurrentObstacleIndex > 0;
                if (midCourseLap)
                {
                    note = $"Finish Lap: {action.CurrentCourse?.Course.DisplayName?.Text ?? course.Course.DisplayName?.Text}";
                    return true;
                }
                if (!EnsureSelectedWithCommitLock(ctx, action, action.CurrentCourse?.SelectedPath, path, entity.Id, 12.0, () =>
                {
                    if (course.SelectedPath != path) course.SelectPath(path);
                    action.SelectCourse(course);
                }, forceSwitch))
                {
                    note = $"Finish: {action.CurrentCourse?.Course.DisplayName?.Text ?? course.Course.DisplayName?.Text}";
                    return true;
                }
                note = $"{prefix}: {course.Course.DisplayName?.Text}";
                return true;
            }

            (ActiveAgilityCourse? course, ActiveAgilityCoursePath? path) BestPair(AgilityTechnique? tech = null, bool byMoney = false, bool avoidPaidEntry = true)
            {
                var list = avoidPaidEntry
                    ? affordableCourses.Where(FreeCourse).ToList()
                    : affordableCourses;
                if (list.Count == 0) list = affordableCourses;

                ActiveAgilityCourse? bc = null;
                ActiveAgilityCoursePath? bp = null;
                double best = double.NegativeInfinity;
                foreach (var c in list)
                {
                    var p = PickBestPath(c, tech, byMoney);
                    if (p == null || !IsPathSurvivable(p)) continue;
                    if (tech != null && !p.GetTechniqueExperience().Keys.Any(at => at.Technique == tech) && !p.Obstacles.Any(o => o.Obstacle.Technique == tech))
                        continue;
                    double s = byMoney ? PathGpScore(p) : PathXpScore(p);
                    if (s > best) { best = s; bc = c; bp = p; }
                }
                return (bc, bp);
            }

            ActiveAgilityCourse? CourseToStock(bool byMoney) => unlockedCourses
                .Select(course => (Course: course, Path: PickBestPath(course, byMoney: byMoney)))
                .Where(candidate => candidate.Path != null && IsPathSurvivable(candidate.Path))
                .OrderByDescending(candidate => byMoney ? PathGpScore(candidate.Path!) : PathXpScore(candidate.Path!))
                .FirstOrDefault().Course;

            string CourseBlocker(ActiveAgilityCourse? course)
            {
                if (course == null) return "No route safe at current max HP";
                if (FreeCourse(course) || course.Course.EntryCost is not { } entry) return "Waiting for a safe route";
                if (!spending.RunPaidAgilityCourses) return "Paid Agility laps are off";
                string missing = ctx.DescribeMissing(entry.Items.Select(cost => (cost.Item, cost.Quantity)), entry.Currencies);
                return missing.Length > 0 ? $"Need {missing} for {course.Course.DisplayName?.Text ?? course.Course.LocalId}"
                    : "Agility entry unavailable";
            }

            string? manualKey = ctx.GetManualTarget(entity.Id);
            if (!string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                if (manualKey.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase) || manualKey.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase))
                {
                    bool byM = manualKey.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase);
                    var (pc, pp) = BestPair(byMoney: byM, avoidPaidEntry: false);
                    var candidate = pc == null ? CourseToStock(byM) : null;
                    if (candidate != null)
                    {
                        TryPrepareEntryCost(candidate);
                        affordableCourses = GetAffordableCourses();
                        (pc, pp) = BestPair(byMoney: byM, avoidPaidEntry: false);
                    }
                    if (pc != null && pp != null)
                    {
                        StartCoursePath(pc, pp, out var pSt, byM ? "ModeGP" : "ModeXP", out _, forceSwitch: true);
                        return pSt;
                    }
                    return CourseBlocker(candidate);
                }
                var pinCourse = unlockedCourses.FirstOrDefault(c => c.Course.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase));
                if (pinCourse != null)
                {
                    if (!CanAffordCourse(pinCourse)) { TryPrepareEntryCost(pinCourse); affordableCourses = GetAffordableCourses(); }
                    if (!CanAffordCourse(pinCourse)) return CourseBlocker(pinCourse);
                    var pinPath = PickBestPath(pinCourse);
                    if (pinPath != null)
                    {
                        StartCoursePath(pinCourse, pinPath, out var pSt, "Pin", out _, forceSwitch: true);
                        return pSt;
                    }
                    return "No route safe at current max HP";
                }
                return $"Pin Locked: {manualKey}";
            }

            if (focusReq != null)
            {
                if (focusReq.TargetItem != null)
                {
                    double FocusDropRate(ActiveAgilityCoursePath px, Item item)
                    {
                        double rate = 0;
                        foreach (var iq in px.Stats.ItemRewards.Values)
                            if (iq.Value.Item == item) rate += Math.Max(0.1, iq.Value.Quantity);
                        foreach (var rop in px.Path.RandomObstacleProducts)
                            if (rop.Item == item) rate += Math.Max(0.01, rop.Chance);
                        return rate / Math.Max(0.2, px.GetTotalInterval());
                    }

                    var questCourses = focusReq.IsQuestWork
                        ? action.Courses.Values
                            .Where(c => IsQuestRecipeUnlocked(c.Course.Requirements, c.Course.DisplayRequirements, c.Course.Location?.Requirements, c.Course.Location?.DisplayRequirements))
                            .ToList()
                        : unlockedCourses;
                    ActiveAgilityCourse? bestFc = null;
                    ActiveAgilityCoursePath? bestFp = null;
                    double bestRate = 0;
                    foreach (var c in questCourses)
                    {
                        foreach (var px in c.ActivePaths.Values)
                        {
                            if (!IsPathSurvivable(px)) continue;
                            double r = MatchItemSourceScore(ctx, focusReq.TargetItem, it => FocusDropRate(px, it));
                            if (r > bestRate)
                            {
                                bestRate = r;
                                bestFc = c;
                                bestFp = px;
                            }
                        }
                    }
                    if (bestFc != null && bestFp != null)
                    {
                        if (!CanAffordCourse(bestFc)) { TryPrepareEntryCost(bestFc); affordableCourses = GetAffordableCourses(); }
                        if (CanAffordCourse(bestFc) && (StartCoursePath(bestFc, bestFp, out var fSt, $"Focus->{focusReq.ForSkillName}", out bool waitHp) || waitHp))
                            return fSt;
                    }
                }
                else if (focusReq.TrainBestXpForLevel > 0)
                {
                    var (xc, xp) = BestPair(byMoney: false);
                    if (xc != null && xp != null && (StartCoursePath(xc, xp, out var fSt, focusReq.ForSkillName, out bool waitHp) || waitHp))
                        return fSt;
                }
            }

            if (focusReq != null)
            {
                FinishHelperAction(ctx, action, action.Entity?.Id ?? "", requireSkillOptIn: true);
                return "Waiting for " + focusReq.Requirements;
            }

            string pickedStatus = string.Empty;
            bool waitHold = false;
            bool ok = TryRunAcrossCategories(ctx, entity.MasteryGuild, entity, entity.Toolbelt, entity.ToolbeltEquipping,
                tryDirect: (task, tier) =>
                {
                    if (task.Task.ConditionGoal is AgilityCourseStatisticCondition acs)
                    {
                        var c = unlockedCourses.FirstOrDefault(x => x.Course == acs.Course);
                        if (c != null && !CanAffordCourse(c))
                        {
                            TryPrepareEntryCost(c);
                            affordableCourses = GetAffordableCourses();
                        }
                        if (c == null || !CanAffordCourse(c)) return false;
                        var p = PickBestPath(c);
                        if (p == null) return false;
                        if (StartCoursePath(c, p, out pickedStatus, tier, out bool whp)) return true;
                        if (whp) { waitHold = true; return true; }
                        return false;
                    }
                    if (task.Task.ConditionGoal is AgilityShortcutsCreatedCondition)
                    {
                        var (sc, sp) = BestPair();
                        if (sc == null || sp == null) return false;
                        if (StartCoursePath(sc, sp, out pickedStatus, tier, out bool whp)) return true;
                        if (whp) { waitHold = true; return true; }
                        return false;
                    }
                    if (task.Task.ConditionGoal is AgilityTechniqueLevelCondition atl)
                    {
                        var (c, p) = BestPair(atl.Technique, avoidPaidEntry: true);
                        if (c == null) (c, p) = BestPair(atl.Technique, avoidPaidEntry: false);
                        if (c == null || p == null) return false;
                        if (StartCoursePath(c, p, out pickedStatus, tier, out bool whp)) return true;
                        if (whp) { waitHold = true; return true; }
                        return false;
                    }
                    if (task.Task.ConditionGoal is AgilityNumTechniquesLevelCondition)
                    {
                        var (c, p) = BestPair();
                        if (c == null || p == null) return false;
                        if (StartCoursePath(c, p, out pickedStatus, tier, out bool whp)) return true;
                        if (whp) { waitHold = true; return true; }
                        return false;
                    }
                    return false;
                },
                tryDrop: (task, tier) =>
                {
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    ctx.TryOpenContainersFor(targetItem);
                    if (targetItem != null)
                    {
                        foreach (var c in unlockedCourses)
                        {
                            var p = c.ActivePaths.Values.FirstOrDefault(px =>
                                IsPathSurvivable(px) &&
                                (px.Stats.ItemRewards.Values.Any(iq => iq.Value.Item == targetItem || ctx.GetOpenableContainersFor(targetItem).Contains(iq.Value.Item)) ||
                                 px.Path.RandomObstacleProducts.Any(rop => rop.Item == targetItem || ctx.GetOpenableContainersFor(targetItem).Contains(rop.Item))));
                            if (p != null)
                            {
                                if (!CanAffordCourse(c)) { TryPrepareEntryCost(c); affordableCourses = GetAffordableCourses(); }
                                if (CanAffordCourse(c))
                                {
                                    if (StartCoursePath(c, p, out pickedStatus, tier + " Drop", out bool whp)) return true;
                                    if (whp) { waitHold = true; return true; }
                                }
                            }
                        }
                    }
                    return false;
                },
                tryMoney: (_, tier) =>
                {
                    var (mc, mp) = BestPair(byMoney: true, avoidPaidEntry: false);
                    if (mc == null || mp == null) return false;
                    if (StartCoursePath(mc, mp, out pickedStatus, tier + " GP", out bool whp)) return true;
                    if (whp) { waitHold = true; return true; }
                    return false;
                },
                tryPet: (_, tier) =>
                {
                    var (pc, pp) = BestPair();
                    if (pc == null || pp == null) return false;
                    if (StartCoursePath(pc, pp, out pickedStatus, tier + " Pet", out bool whp)) return true;
                    if (whp) { waitHold = true; return true; }
                    return false;
                },
                tryXp: (_, tier) =>
                {
                    var (xc, xp) = BestPair();
                    if (xc == null || xp == null) return false;
                    if (StartCoursePath(xc, xp, out pickedStatus, tier + " XP", out bool whp)) return true;
                    if (whp) { waitHold = true; return true; }
                    return false;
                },
                preferXpWhenConcreteBlocked: true);

            if (ok || waitHold) return pickedStatus;

            var (fc, fp) = BestPair();
            if (fc == null || fp == null)
            {
                var candidate = CourseToStock(byMoney: false);
                if (candidate == null) return CourseBlocker(null);
                TryPrepareEntryCost(candidate);
                affordableCourses = GetAffordableCourses();
                (fc, fp) = BestPair();
                if (fc == null || fp == null) return CourseBlocker(candidate);
            }
            StartCoursePath(fc, fp, out var mst, "MaxXP", out _);
            return mst;
        }

        // ---------------- 8. ASTROLOGY ----------------
        /// <summary>unlocks every Minor and Major node that is available (knowledge / Minor count) and whose own
        /// requirements (e.g. a skill level) are met. Tries each eligible node instead of stopping at the first refusal, and
        /// does Minor nodes first because they make more Major nodes available. Returns how many nodes were unlocked.</summary>
        internal static int UnlockAvailableAstrologyNodes(AstrologyActionComponent action)
        {
            int unlocked = 0;
            foreach (var c in action.ActiveConstellations.Values)
            {
                if (c.MinorNodeUnlockCount < c.AvailableMinorNodeCount)
                    foreach (var node in c.Constellation.MinorNodes)
                    {
                        if (c.MinorNodeUnlockCount >= c.AvailableMinorNodeCount) break;
                        if (c.IsMinorNodeUnlocked(node) || !AutoContext.AreMet(node.UnlockRequirements) || !c.UnlockMinorNode(node)) continue;
                        unlocked++;
                        Melvor2MultiSkill.ModLogger.Info($"Astrology: unlocked a Minor node in {c.Constellation.DisplayName?.Text ?? c.Constellation.LocalId} ({c.MinorNodeUnlockCount}/{c.Constellation.MinorNodes.Count})");
                    }
                if (c.MajorNodeUnlockCount < c.AvailableMajorNodeCount)
                    foreach (var node in c.Constellation.MajorNodes)
                    {
                        if (c.MajorNodeUnlockCount >= c.AvailableMajorNodeCount) break;
                        if (c.IsMajorNodeUnlocked(node) || !AutoContext.AreMet(node.UnlockRequirements) || !c.UnlockMajorNode(node)) continue;
                        unlocked++;
                        Melvor2MultiSkill.ModLogger.Info($"Astrology: unlocked a Major node in {c.Constellation.DisplayName?.Text ?? c.Constellation.LocalId} ({c.MajorNodeUnlockCount}/{c.Constellation.MajorNodes.Count})");
                    }
            }
            return unlocked;
        }

        public static string HandleAstrology(AutoContext ctx, AstrologyEntity entity, FocusSupplyRequest? focusReq = null)
        {
            var action = entity.Action;
            var unlocked = action.ActiveConstellations.Values
                .Where(c => IsRecipeUnlocked(c.Constellation.Requirements, c.Constellation.DisplayRequirements, c.Constellation.ShowInMilestones, c.Constellation.Category?.Requirements, c.Constellation.Category?.DisplayRequirements)
                    && AutoContext.AreMet(c.Constellation.SecondaryRequirements))
                .ToList();
            if (unlocked.Count == 0) return "No constellations";

            if (ctx.AutoPrepare && !ctx.ReadOnly) UnlockAvailableAstrologyNodes(action);

            double ScoreXp(ActiveAstrologyConstellation c) => PerHour(
                c.Stats.Experience.XpToAdd.Value > 0 ? c.Stats.Experience.XpToAdd.Value : c.Constellation.BaseExperience,
                c.Stats.Interval.Value);
            double EventValue(AstrologyEvent evt, int depth = 0)
            {
                if (depth >= 4 || !AutoContext.AreMet(evt.Requirements)) return 0;
                double reward = evt switch
                {
                    AstrologyItemEvent item => ItemValue(item.Item, item.BaseQuantity),
                    AstrologyTableEvent table => table.Events.Items.Sum(entry =>
                        entry.Weight * EventValue(entry.Event, depth + 1)) / Math.Max(1, table.Events.TotalWeight),
                    _ => 0
                };
                return reward * Math.Clamp(evt.Chance, 0, 1);
            }
            double ProfitRate(ActiveAstrologyConstellation c) => PerHour(
                c.Constellation.Events.Sum(evt => EventValue(evt)), c.Stats.Interval.Value);
            // Current Knowledge is useful only up to the knowledge goal (setting, default 70,000; both linked skills
            // of a constellation share it). Automatic choices never study a constellation at the goal while any unlocked one
            // is still below it; once every one is there, tasks may use any and the rest of the time goes to best XP/hour.
            double knowledgeGoal = AutomationConfigStore.Settings.AstrologyKnowledgeGoal;
            bool AtKnowledgeGoal(ActiveAstrologyConstellation c) => knowledgeGoal > 0 && c.Knowledge >= knowledgeGoal;
            var belowGoal = unlocked.Where(c => !AtKnowledgeGoal(c)).ToList();
            bool allAtGoal = belowGoal.Count == 0;
            // Constellations a task may use right now: those below the goal, or all of them once every one has reached it.
            var taskPool = allAtGoal ? unlocked : belowGoal;
            ActiveAstrologyConstellation BestXp() => unlocked.MaxBy(ScoreXp)!;
            ActiveAstrologyConstellation BestXpPreferBelowGoal() => (allAtGoal ? unlocked : belowGoal).MaxBy(ScoreXp)!;
            string? focusSkillId = AutomationConfigStore.Settings.FocusSkillId;
            bool LinkedToFocus(ActiveAstrologyConstellation c) => !string.IsNullOrEmpty(focusSkillId)
                && c.Constellation.Entities?.Any(e => e != null && e.Id == focusSkillId) == true;
            // The focused skill's constellation below the goal, best XP/hour first (null when none or all are at the goal).
            ActiveAstrologyConstellation? FocusedBelowGoal() => belowGoal.Where(LinkedToFocus).MaxBy(ScoreXp);
            ActiveAstrologyConstellation KnowledgeThenXp() => FocusedBelowGoal() ?? BestXpPreferBelowGoal();
            string KnowledgeLabel(ActiveAstrologyConstellation c) => allAtGoal
                ? $"All at {knowledgeGoal:N0} · Best XP: {c.Constellation.DisplayName?.Text}"
                : $"{c.Constellation.DisplayName?.Text} · {c.Knowledge:N0} knowledge";

            string StartConstellation(ActiveAstrologyConstellation c, string label, bool forceSwitch = false)
            {
                if (!EnsureSelectedWithCommitLock(ctx, action, action.StudiedConstellation, c, entity.Id, 10.0,
                    () => action.StudyConstellation(c), forceSwitch))
                {
                    return $"Finish: {action.StudiedConstellation?.Constellation.DisplayName?.Text ?? c.Constellation.DisplayName?.Text}";
                }
                return label;
            }

            string? manualKey = ctx.GetManualTarget(entity.Id);
            if (!string.IsNullOrWhiteSpace(manualKey) && !manualKey.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                if (manualKey.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase) || manualKey.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase))
                {
                    bool profit = manualKey == "BEST_GP";
                    var choice = profit ? unlocked.OrderByDescending(ProfitRate).ThenByDescending(ScoreXp).First() : BestXp();
                    return StartConstellation(choice, $"{(profit ? "ModeGP" : "ModeXP")}: {choice.Constellation.DisplayName?.Text}", forceSwitch: true);
                }
                var pin = unlocked.FirstOrDefault(c => c.Constellation.LocalId.Equals(manualKey, StringComparison.OrdinalIgnoreCase));
                if (pin != null) return StartConstellation(pin, $"Pin: {pin.Constellation.DisplayName?.Text}", forceSwitch: true);
                return $"Pin Locked: {manualKey}";
            }

            if (focusReq != null)
            {
                if (focusReq.TargetItem != null)
                {
                    var fc = unlocked.FirstOrDefault(c =>
                        c.Constellation.Events != null &&
                        c.Constellation.Events.Any(ev => ev?.ToString()?.Contains(focusReq.TargetItem.LocalId, StringComparison.OrdinalIgnoreCase) == true));
                    if (fc != null)
                        return StartConstellation(fc, $"Focus->{focusReq.ForSkillName}: {fc.Constellation.DisplayName?.Text}");
                }
                else if (focusReq.TrainBestXpForLevel > 0)
                {
                    var bx = BestXpPreferBelowGoal();
                    return StartConstellation(bx, $"{focusReq.ForSkillName}: {bx.Constellation.DisplayName?.Text}");
                }
            }

            if (focusReq != null)
            {
                FinishHelperAction(ctx, action, action.Entity?.Id ?? "", requireSkillOptIn: true);
                return "Waiting for " + focusReq.Requirements;
            }

            // the focused skill's constellation comes first while it is below the knowledge goal.
            if (FocusedBelowGoal() is { } focused)
                return StartConstellation(focused, $"Focus skill: {KnowledgeLabel(focused)}");

            string pickedStatus = string.Empty;
            bool ok = TryRunAcrossCategories(ctx, entity.MasteryGuild, entity, entity.Toolbelt, entity.ToolbeltEquipping,
                tryDirect: (task, tier) =>
                {
                    // Node unlocks come from knowledge: a constellation at the goal can't unlock more in this game version.
                    ActiveAstrologyConstellation? match = task.Task.ConditionGoal switch
                    {
                        MinorNodeUnlockCountCondition mnuc => belowGoal.FirstOrDefault(c => c.Constellation == mnuc.Constellation),
                        MajorNodeUnlockCountCondition mjuc => belowGoal.FirstOrDefault(c => c.Constellation == mjuc.Constellation),
                        MinorNodeUnlockedCondition mn when mn.MinorNode != null && action.TryGetMinorNodeConstellation(mn.MinorNode, out var mc) => belowGoal.FirstOrDefault(c => c.Constellation == mc),
                        MajorNodeUnlockedCondition mj when mj.MajorNode != null && action.TryGetMajorNodeConstellation(mj.MajorNode, out var mjc) => belowGoal.FirstOrDefault(c => c.Constellation == mjc),
                        ValueStatisticCondition => belowGoal
                            .Where(c => c.MinorNodeUnlockCount < c.Constellation.MinorNodes.Count || c.MajorNodeUnlockCount < c.Constellation.MajorNodes.Count)
                            .OrderByDescending(c => c.Constellation.MinorNodes.Count - c.MinorNodeUnlockCount + c.Constellation.MajorNodes.Count - c.MajorNodeUnlockCount)
                            .ThenByDescending(ScoreXp)
                            .FirstOrDefault(),
                        _ => null
                    };
                    if (match == null) return false;
                    pickedStatus = StartConstellation(match, $"{tier}: {match.Constellation.DisplayName?.Text}");
                    return true;
                },
                tryDrop: (task, tier) =>
                {
                    var targetItem = AutoContext.ExtractTargetItem(task);
                    ctx.TryOpenContainersFor(targetItem);
                    ActiveAstrologyConstellation? match = null;
                    if (task.Task.ConditionGoal is AstrologyEventStatisticCondition aec)
                        match = taskPool.FirstOrDefault(c => c.Constellation.Events.Contains(aec.Event));
                    if (match == null) return false;
                    pickedStatus = StartConstellation(match, $"{tier} Event: {match.Constellation.DisplayName?.Text}");
                    return true;
                },
                tryMoney: (_, tier) =>
                {
                    var match = taskPool.OrderByDescending(ProfitRate).ThenByDescending(ScoreXp).First();
                    pickedStatus = StartConstellation(match, $"{tier} GP: {match.Constellation.DisplayName?.Text}");
                    return true;
                },
                tryPet: (_, tier) =>
                {
                    var match = taskPool.OrderBy(c => Math.Max(0.1, c.Stats.Interval.Value)).First();
                    pickedStatus = StartConstellation(match, $"{tier} Pet: {match.Constellation.DisplayName?.Text}");
                    return true;
                },
                tryXp: (_, tier) =>
                {
                    var match = KnowledgeThenXp();
                    pickedStatus = StartConstellation(match, $"{tier} XP: {KnowledgeLabel(match)}");
                    return true;
                },
                preferXpWhenConcreteBlocked: true);

            if (ok) return pickedStatus;

            var max = KnowledgeThenXp();
            return StartConstellation(max, $"Knowledge: {KnowledgeLabel(max)}");
        }

        // ---------------- 9. FARMING (PASSIVE + BEST COMPOST & PLANT + BIRD NESTS KEEP 1) ----------------
        internal static bool CanPlantWithReserve(AutoContext ctx, RecipeIngredients? ingredients, int reserve) =>
            ctx.CanAfford(ingredients) && (ingredients?.Items.GroupBy(cost => cost.Item)
                .All(cost => ctx.GetSpendableItemCount(cost.Key) >= cost.Sum(item => (long)item.Quantity) + reserve) ?? true);

        internal static IEnumerable<FarmingRecipe> GetPlantableCrops(ActiveFarmingCategory category,
            FarmingControls controls, FocusSupplyRequest? request, bool allowOtherCategories = false)
        {
            bool helperCrop = request?.TargetItem != null || !string.IsNullOrEmpty(request?.PreferredRecipeId);
            bool MatchesHelper(FarmingRecipe recipe) => request!.PreferredRecipeId == recipe.Id
                || (request.TargetItem != null && recipe.Product.Quantity > 0 && request.TargetItem == recipe.Product.Item);
            bool restrictToHelper = helperCrop && (!allowOtherCategories || category.Recipes.Any(MatchesHelper));
            bool hasPreferred = !restrictToHelper && !string.IsNullOrEmpty(controls.CropId)
                && category.Recipes.Any(recipe => recipe.Id == controls.CropId);
            return category.Recipes
                .Where(recipe => IsRecipeUnlocked(recipe.Requirements, recipe.DisplayRequirements, recipe.ShowInMilestones,
                    category.Data.Requirements, category.Data.DisplayRequirements))
                .Where(recipe => restrictToHelper ? MatchesHelper(recipe)
                    : !hasPreferred || recipe.Id == controls.CropId);
        }
    }
}
