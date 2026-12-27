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
    internal enum TaskKind
    {
        SpecificDirect = 0, // Specific concrete targets: CutTree(Recipe!=null), MineRock, FishRecipe, CraftRecipe, Course, NPC, Animal, Constellation, ActionGainItem
        ConcreteDrop = 1,   // Specific drop/event/species/opened targets: GainItem, ItemStatistic, ItemsOpened, AstrologyEvent, HuntingSpecies
        NaturalPassive = 2, // Passively progressing goals: InstantCut, DamageTree, EarlyBreak(null), SkipStep(null), Preserve*, RanchingPetAnimal(null)
        PetOrRare = 3,      // RNG Pet & unique collection milestones: PetUnlocked, RareSpecies, UniqueCollectables
        Money = 4,          // Gold value tasks: ActionGainItemValue ("Create X GP worth of products")
        LevelOrXp = 5       // Skill Level / XP milestones leading to 99: ExperienceGoal, LevelCondition
    }


    /// <summary>
    /// The one Best XP / Most profit rule for crafting skills. Prefers recipes that can be made now; Most profit only
    /// counts recipes that make money and otherwise trains XP, so a skill never idles for lack of profit.
    /// </summary>
    internal static class RecipePicker
    {
        internal static T? Pick<T>(string? mode, IReadOnlyList<T> affordable, IReadOnlyList<T> unlocked,
            Func<T, double> xpRate, Func<T, double> profitRate) where T : class
        {
            if (string.Equals(mode, "BEST_XP", StringComparison.OrdinalIgnoreCase))
                return affordable.MaxBy(xpRate) ?? unlocked.MaxBy(xpRate);
            if (!string.Equals(mode, "BEST_GP", StringComparison.OrdinalIgnoreCase)) return null;
            return BestForMode(mode, affordable, xpRate, profitRate) ?? BestForMode(mode, unlocked, xpRate, profitRate);
        }

        // A temporary craft must still obey the selected mode; XP is only a fallback when no ready recipe profits.
        internal static T? BestForMode<T>(string? mode, IReadOnlyList<T> pool, Func<T, double> xpRate,
            Func<T, double> profitRate) where T : class =>
            string.Equals(mode, "BEST_GP", StringComparison.OrdinalIgnoreCase)
                ? BestProfit(pool, profitRate, xpRate) : BestXp(pool, xpRate);

        /// <summary>Best XP among <paramref name="pool"/>.</summary>
        internal static T? BestXp<T>(IReadOnlyList<T> pool, Func<T, double> xpRate) where T : class => pool.MaxBy(xpRate);

        /// <summary>Most profitable recipe in <paramref name="pool"/> that makes money; otherwise the best XP one.</summary>
        internal static T? BestProfit<T>(IReadOnlyList<T> pool, Func<T, double> profitRate, Func<T, double> xpRate) where T : class =>
            pool.Where(r => profitRate(r) > 0).OrderByDescending(profitRate).ThenByDescending(xpRate).FirstOrDefault() ?? pool.MaxBy(xpRate);
    }

    internal static partial class SkillAutomationHandlers
    {
        internal static void ClearSessionCaches()
        {
            OpenableValues.Clear();
        }

        public static void RunFastAutoEat(Game game, bool autoEatEnabled, bool keepOneInBank)
        {
            if (!autoEatEnabled) return;
            var cache = StaticGameCache.Get(game);
            var bank = cache.Bank;
            if (bank?.Inventory == null) return;

            void Heal(string skillId, ActionComponent action, FoodComponent food, ICharacterHealth health, int threat)
            {
                if (!action.IsStarted || !AutomationConfigStore.CanAutomate(skillId)) return;
                var controls = AutomationConfigStore.Controls(skillId);
                if (!controls.AutoEat || health.Current >= health.Max) return;
                bool combatFood = cache.Combat?.Action == action;
                int threshold = combatFood ? AutomationConfigStore.Settings.CombatEatBelowPercent ?? controls.EatBelowPercent : controls.EatBelowPercent;
                if (!AutoContext.EnsureFoodSafeCore(cache, bank, food, health, threat, true,
                    AutomationConfigStore.Settings.AutoPrepare, keepOneInBank, out string safetyNote, threshold))
                {
                    if (combatFood && action is CombatActionComponent combatAction)
                    {
                        if (!combatAction.IsPaused)
                        {
                            cache.LastPauseReason = safetyNote;
                            cache.CombatPausedForSafety = true;
                            combatAction.Pause();
                            cache.CombatPausedForSafety = combatAction.IsPaused;
                        }
                    }
                    else
                    {
                        action.TryStop(true);
                    }
                }
            }

            if (cache.Combat is { } combat && combat.Action.IsStarted)
            {
                string? skillId = cache.ActiveCombatProfile?.FocusLocalId is { } focus
                    ? $"MelvorBase:{focus}" : AutomationConfigStore.Settings.CombatTrainingSkillId;
                if (skillId == null || !CombatFocusAutomation.CombatIdsSet.Contains(skillId) || !AutomationConfigStore.CanAutomate(skillId))
                    skillId = cache.SkillEntities.FirstOrDefault(e => CombatFocusAutomation.CombatIdsSet.Contains(e.Id) && AutomationConfigStore.CanAutomate(e.Id))?.Id;
                if (skillId != null)
                {
                    int threat = combat.Areas.SelectedEnemy is { } enemy
                        ? EstimateEnemyMaxHit(cache, enemy, combat)
                        : Math.Max(5, combat.Player.Health.Max / 6);
                    if (combat.Enemy.Enemy != null)
                        threat = Math.Max(threat, (int)Math.Ceiling((double)combat.Enemy.Stats.MaxHit.Value));
                    Heal(skillId, combat.Action, combat.Food, combat.Player.Health, threat);
                }
            }
            if (cache.Thieving is { } thieving)
                Heal(thieving.Id, thieving.Action, thieving.Food, thieving.Health, thieving.Action.CurrentRecipe?.Recipe.Damage ?? 0);
            if (cache.Agility is { } agility)
                Heal(agility.Id, agility.Action, agility.Food, agility.Health, agility.Action.CurrentPath?.GetMaxDamageOnFail() ?? 0);
        }

        private static bool EnsureSelectedWithCommitLock<T>(
            AutoContext ctx,
            ActionComponent action,
            T? currentTarget,
            T desiredTarget,
            string lockKey,
            double lockSec,
            Action selectAndStart,
            bool forceSwitch = false,
            Func<bool>? isMidCycleProtected = null) where T : class
        {
            var now = ModClock.UtcNow;
            // Remember the latest wish so a pending boundary stop is dropped if the target swings back.
            ctx.Cache.PendingSwitchTargets[lockKey] = desiredTarget;
            if (action.IsStarted && ReferenceEquals(currentTarget, desiredTarget))
            {
                if (!ctx.Cache.ActionCommitLocks.ContainsKey(lockKey))
                    ctx.Cache.ActionCommitLocks[lockKey] = (desiredTarget, now.AddSeconds(lockSec));
                return true;
            }
            if (action.IsStarted && currentTarget != null)
            {
                if (isMidCycleProtected != null && isMidCycleProtected())
                    return false;
                if (!forceSwitch
                    && ctx.Cache.ActionCommitLocks.TryGetValue(lockKey, out var lockInfo)
                    && ReferenceEquals(lockInfo.Target, currentTarget)
                    && now < lockInfo.LockUntil)
                {
                    return false;
                }
                if (action.ActionTimer?.IsRunning == true && action.ActionTimer.Progress > 0.05)
                {
                    // The native QueueOrTryStop only queues inside the skill's own timer callback; from this
                    // tick it stops at once and the partial cycle is lost. Stop right after the cycle completes.
                    var running = currentTarget;
                    var cache = ctx.Cache;
                    FinishHelperAction(ctx, action, action.Entity?.Id ?? lockKey, stopStillWanted: () =>
                        cache.PendingSwitchTargets.TryGetValue(lockKey, out var wanted) && !ReferenceEquals(wanted, running));
                    return false;
                }
                if (!action.QueueStop) action.QueueOrTryStop();
                if (action.IsStarted) return false;
            }
            selectAndStart();
            ctx.Cache.ActionCommitLocks[lockKey] = (desiredTarget, now.AddSeconds(lockSec));
            ctx.Cache.SwitchCount++;
            return true;
        }

        public static bool CheckRecipeUnlocked(ConditionGroup? req, ConditionGroup? dispReq, bool showInMilestones, ConditionGroup? catReq, ConditionGroup? catDisp)
            => IsRecipeUnlocked(req, dispReq, showInMilestones, catReq, catDisp);

        public static bool CheckQuestRecipeUnlocked(ConditionGroup? req, ConditionGroup? dispReq, ConditionGroup? catReq, ConditionGroup? catDisp)
            => IsQuestRecipeUnlocked(req, dispReq, catReq, catDisp);

        private static bool IsRecipeUnlocked(ConditionGroup? req, ConditionGroup? dispReq, bool showInMilestones, ConditionGroup? catReq, ConditionGroup? catDisp)
            => showInMilestones && IsQuestRecipeUnlocked(req, dispReq, catReq, catDisp);

        private static bool IsQuestRecipeUnlocked(ConditionGroup? req, ConditionGroup? dispReq, ConditionGroup? catReq, ConditionGroup? catDisp)
        {
            return AutoContext.AreMet(req)
                && AutoContext.AreMet(dispReq)
                && AutoContext.AreMet(catReq)
                && AutoContext.AreMet(catDisp);
        }

        public static List<ActiveMasteryGuildTask> GetOrderedTasksForSkill(AutoContext ctx, GameEntity? skillEntity, ActiveMasteryGuildCategory cat)
        {
            var incomplete = cat.Tasks.Where(t => !t.IsComplete).ToList();
            if (skillEntity != null && incomplete.Count > 1 && ctx.Cache.TaskCanonicalIndexBySkill.TryGetValue(skillEntity.Id, out var orderMap) && orderMap.Count > 0)
            {
                incomplete.Sort((a, b) =>
                {
                    int ia = orderMap.TryGetValue(a.Task.Id, out int va) ? va : int.MaxValue;
                    int ib = orderMap.TryGetValue(b.Task.Id, out int vb) ? vb : int.MaxValue;
                    return ia.CompareTo(ib);
                });
            }
            return incomplete;
        }

        internal static int TaskKindTierOrder(TaskKind kind) => kind switch
        {
            TaskKind.SpecificDirect => 0,
            TaskKind.NaturalPassive => 1,
            TaskKind.ConcreteDrop => 2,
            TaskKind.PetOrRare => 3,
            TaskKind.Money => 4,
            TaskKind.LevelOrXp => 5,
            _ => 6
        };

        // Strict tier-by-tier Mastery Task Runner (completes Novice in order before Easy, then Adept,
        // Intermediate, Hard, Expert; within each tier runs Direct -> Passive -> Drops/Gains -> Pet/Rare -> Gold -> XP):
        private static bool TryRunAcrossCategories(
            AutoContext ctx,
            MasteryGuildComponent? mg,
            GameEntity? skillEntity,
            ToolbeltComponent? toolbelt,
            ToolbeltEquippingComponent? toolbeltEquipping,
            Func<ActiveMasteryGuildTask, string, bool> tryDirect,
            Func<ActiveMasteryGuildTask, string, bool> tryDrop,
            Func<ActiveMasteryGuildTask, string, bool> tryMoney,
            Func<ActiveMasteryGuildTask, string, bool>? tryPassive = null,
            Func<ActiveMasteryGuildTask, string, bool>? tryPet = null,
            Func<ActiveMasteryGuildTask, string, bool>? tryXp = null,
            Func<ActiveMasteryGuildTask, bool>? isDirectCraftOverride = null,
            bool preferXpWhenConcreteBlocked = false,
            Func<ActiveMasteryGuildTask, int>? specificDropRank = null)
        {
            if (mg == null) return false;
            _ = preferXpWhenConcreteBlocked;

            var orderedCats = new List<(ActiveMasteryGuildCategory Cat, string Tier, List<ActiveMasteryGuildTask> Tasks)>();
            foreach (var cat in AutoContext.GetOrderedCategories(mg))
            {
                if (cat.CompletedTasks >= cat.TotalTasks) continue;
                if (!AutoContext.AreMet(cat.Category.Requirements)) continue;
                var incomplete = GetOrderedTasksForSkill(ctx, skillEntity, cat);
                if (incomplete.Count == 0) continue;
                if (skillEntity?.Id == AutomationConfigStore.Settings.FocusSkillId && ctx.Cache.SelectedFocusTask is { } selected)
                    incomplete = incomplete.Where(task => task == selected).ToList();
                if (incomplete.Count == 0) continue;
                orderedCats.Add((cat, AutoContext.ShortTier(cat.Category.DisplayName?.Text), incomplete));
            }
            if (orderedCats.Count == 0) return false;

            bool RunSelected(Func<ActiveMasteryGuildTask, string, bool> run, ActiveMasteryGuildTask task, string tier)
            {
                if (!task.TriggerGoalMet && task.Task.TriggerGoal is ItemsOpenedTrigger opening)
                {
                    if (ctx.TryOpenMasteryBatch(opening))
                        ctx.Cache.LastFocusPlanUtc = DateTime.MinValue;
                    return false;
                }
                if (!run(task, tier)) return false;
                ctx.PrepareToolbeltForTask(task, toolbelt, toolbeltEquipping);
                return true;
            }

            // with specificDropRank (Woodcutting), specific work across every unlocked tier comes first, in the
            // user-confirmed order: specific direct tasks -> targeted passives -> drops ranked by specificDropRank (seeds/
            // nests/rare, then "gain" items, then sticks) - each in tier order. Broad tasks (pet, untargeted passives such as
            // Instant Cut / Total Damage, Gold and XP) run last, tier by tier, because the specific work advances them too.
            // A broad task in an early tier can no longer hold back doable specific tasks in later tiers.
            if (specificDropRank != null)
            {
                bool IsTargetedPassive(ActiveMasteryGuildTask t) => (t.Task.Goal is PreserveItemGoal pig && pig.Item != null)
                    || (t.Task.Goal is PreserveHerbloreItemGoal phg && phg.Item != null)
                    || (t.Task.Goal is PreserveCookingItemGoal pcg && pcg.Item != null)
                    || (t.Task.Goal is PreserveFiremakingItemGoal pfg && pfg.Item != null);
                var specific = new List<(int Bucket, int Rank, int Tier, int Index, ActiveMasteryGuildTask Task, string TierName, Func<ActiveMasteryGuildTask, string, bool> Run)>();
                for (int tierIndex = 0; tierIndex < orderedCats.Count; tierIndex++)
                {
                    var entry = orderedCats[tierIndex];
                    for (int i = 0; i < entry.Tasks.Count; i++)
                    {
                        var t = entry.Tasks[i];
                        var kind = AutoContext.ClassifyTaskForSkill(skillEntity, t);
                        bool craftOverride = kind == TaskKind.ConcreteDrop && isDirectCraftOverride != null && isDirectCraftOverride(t);
                        if (kind == TaskKind.SpecificDirect)
                            specific.Add((0, 0, tierIndex, i, t, entry.Tier, tryDirect));
                        else if (craftOverride)
                            specific.Add((0, 0, tierIndex, i, t, entry.Tier, tryDrop));
                        else if (kind == TaskKind.NaturalPassive && tryPassive != null && IsTargetedPassive(t))
                            specific.Add((1, 0, tierIndex, i, t, entry.Tier, tryPassive));
                        else if (kind == TaskKind.ConcreteDrop)
                            specific.Add((2, specificDropRank(t), tierIndex, i, t, entry.Tier, tryDrop));
                    }
                }
                foreach (var job in specific.OrderBy(j => j.Bucket).ThenBy(j => j.Rank).ThenBy(j => j.Tier).ThenBy(j => j.Index))
                    if (RunSelected(job.Run, job.Task, job.TierName)) return true;

                foreach (var entry in orderedCats)
                {
                    if (tryPet != null)
                        foreach (var t in entry.Tasks)
                            if (AutoContext.ClassifyTaskForSkill(skillEntity, t) == TaskKind.PetOrRare && RunSelected(tryPet, t, entry.Tier))
                                return true;
                    if (tryPassive != null)
                        foreach (var t in entry.Tasks)
                            if (AutoContext.ClassifyTaskForSkill(skillEntity, t) == TaskKind.NaturalPassive && !IsTargetedPassive(t)
                                && RunSelected(tryPassive, t, entry.Tier))
                                return true;
                    foreach (var t in entry.Tasks)
                        if (AutoContext.ClassifyTaskForSkill(skillEntity, t) == TaskKind.Money && RunSelected(tryMoney, t, entry.Tier))
                            return true;
                    if (tryXp != null)
                        foreach (var t in entry.Tasks)
                            if (AutoContext.ClassifyTaskForSkill(skillEntity, t) == TaskKind.LevelOrXp && RunSelected(tryXp, t, entry.Tier))
                                return true;
                }
                return false;
            }

            foreach (var entry in orderedCats)
            {
                // 1. SpecificDirect (+ deterministic craft ItemStatistic overrides) in canonical order
                foreach (var t in entry.Tasks)
                {
                    var kind = AutoContext.ClassifyTaskForSkill(skillEntity, t);
                    if (kind == TaskKind.SpecificDirect)
                    {
                        if (RunSelected(tryDirect, t, entry.Tier)) return true;
                    }
                    else if (kind == TaskKind.ConcreteDrop && isDirectCraftOverride != null && isDirectCraftOverride(t))
                    {
                        if (RunSelected(tryDrop, t, entry.Tier)) return true;
                    }
                }

                // 2. NaturalPassive in this tier (targeted Preserve* items first, then untargeted passives)
                if (tryPassive != null)
                {
                    foreach (int targetedPass in new[] { 1, 0 })
                    {
                        foreach (var t in entry.Tasks)
                        {
                            if (AutoContext.ClassifyTaskForSkill(skillEntity, t) != TaskKind.NaturalPassive) continue;
                            bool hasTarget = (t.Task.Goal is PreserveItemGoal pig && pig.Item != null)
                                || (t.Task.Goal is PreserveHerbloreItemGoal phg && phg.Item != null)
                                || (t.Task.Goal is PreserveCookingItemGoal pcg && pcg.Item != null)
                                || (t.Task.Goal is PreserveFiremakingItemGoal pfg && pfg.Item != null);
                            if ((targetedPass == 1) == hasTarget && RunSelected(tryPassive, t, entry.Tier))
                                return true;
                        }
                    }
                }

                // 3. Drops/Gains (ConcreteDrop, excluding recipes already promoted to direct craft)
                foreach (var t in entry.Tasks)
                {
                    if (AutoContext.ClassifyTaskForSkill(skillEntity, t) == TaskKind.ConcreteDrop
                        && (isDirectCraftOverride == null || !isDirectCraftOverride(t)))
                    {
                        if (RunSelected(tryDrop, t, entry.Tier)) return true;
                    }
                }

                // 4. Pet / Unique Rare / Collectables in this tier
                if (tryPet != null)
                {
                    foreach (var t in entry.Tasks)
                    {
                        if (AutoContext.ClassifyTaskForSkill(skillEntity, t) == TaskKind.PetOrRare && RunSelected(tryPet, t, entry.Tier))
                            return true;
                    }
                }

                // 5. Gold / Money tasks in this tier (always after direct, passives, drops/gains, and pets/rare in this tier)
                foreach (var t in entry.Tasks)
                {
                    if (AutoContext.ClassifyTaskForSkill(skillEntity, t) == TaskKind.Money && RunSelected(tryMoney, t, entry.Tier))
                        return true;
                }

                // 6. Tier Level / XP gate (only if this tier has an unmet LevelCondition / ExperienceGoal)
                if (tryXp != null)
                {
                    foreach (var t in entry.Tasks)
                    {
                        if (AutoContext.ClassifyTaskForSkill(skillEntity, t) == TaskKind.LevelOrXp && RunSelected(tryXp, t, entry.Tier))
                            return true;
                    }
                }
            }

            return false;
        }

        // Helper: find matching item including indirect items inside Openable containers
        private static double MatchItemSourceScore(AutoContext ctx, Item? wanted, Func<Item, double> getDirectChance)
        {
            if (wanted == null) return 0;
            double direct = getDirectChance(wanted);
            if (direct > 0) return direct;

            double bestContainer = 0;
            foreach (var container in ctx.GetOpenableContainersFor(wanted))
            {
                double containerChance = getDirectChance(container);
                if (containerChance > bestContainer)
                    bestContainer = containerChance * 0.5;
            }
            return bestContainer;
        }

        // ---------------- 1. WOODCUTTING ----------------
        /// <summary>one Agility path's expected time (ms) and damage per completed lap, and its success chance. Obstacle k
        /// is reached only if every earlier one succeeded; a failure costs that obstacle's time and 1..its damage and restarts
        /// the path. Time per completion = sum_k t_k * P(reach k) / P(all succeed).</summary>
        internal static (double MsPerCompletion, double DamagePerCompletion, double Success) AgilityLap(
            GamesByMalcs.Melvor2.Entities.Agility.ActiveAgilityCoursePath path)
        {
            double reach = 1, attemptMs = 0, attemptDamage = 0;
            var obstacles = path.Obstacles;
            if (obstacles == null || obstacles.Count == 0)
            {
                double p = Math.Clamp(path.GetTotalSuccessChance(), 0, 1);
                return (p > 0 ? path.GetTotalInterval() / p : double.PositiveInfinity, 0, p);
            }
            double totalMs = path.GetTotalInterval();
            // Obstacle times in the game's own proportions, scaled so they add up to the path's total time.
            double sumMs = 0;
            foreach (var obstacle in obstacles)
                sumMs += obstacle.Stats?.Interval.Value is double own && own > 0 ? own : 0;
            double scale = sumMs > 0 && totalMs > 0 ? totalMs / sumMs : 1;
            foreach (var obstacle in obstacles)
            {
                double chance = Math.Clamp(obstacle.GetSuccessChance(), 0, 1);
                double ms = obstacle.Stats?.Interval.Value is double interval && interval > 0 && sumMs > 0
                    ? interval * scale : totalMs / obstacles.Count;
                double damage = Math.Max(0, obstacle.Stats?.Damage.Value ?? 0);
                attemptMs += reach * ms;
                attemptDamage += reach * (1 - chance) * (damage > 0 ? (1 + damage) / 2 : 0);
                reach *= chance;
            }
            return reach > 0 ? (attemptMs / reach, attemptDamage / reach, reach) : (double.PositiveInfinity, double.PositiveInfinity, 0);
        }

        internal static double PerHour(double value, double milliseconds) =>
            double.IsFinite(milliseconds) && milliseconds > 0 ? value * 3_600_000.0 / milliseconds : 0;

        private static double ItemValue(Item? item, double quantity) => item == null ? 0 : UnitValue(item) * quantity;

        // Bounded by the number of item definitions; values are static game data.
        private static readonly Dictionary<Item, double> OpenableValues = new();

        /// <summary>
        /// Sale price; for a container (e.g. Bait Box from Fishing) the higher of its price and the expected sale value of
        /// one opening: guaranteed drops plus the weighted average of its drop table (containers inside count at their price).
        /// </summary>
        internal static double UnitValue(Item item)
        {
            double sells = Math.Max(0, item.SellsFor.Quantity);
            if (!item.Capabilities.TryGet<OpenableCapability>(out var open)) return sells;
            if (OpenableValues.TryGetValue(item, out double cached)) return cached;
            double value = open.AlwaysDrops.Sum(drop => (drop.Item?.SellsFor.Quantity ?? 0) * (double)drop.Quantity);
            if (open.DropTable is { } table)
            {
                double total = Math.Max(1, table.TotalWeight);
                value += table.Items.Sum(entry => (entry.Item?.SellsFor.Quantity ?? 0) * 0.5 * (entry.MinQuantity + entry.MaxQuantity) * (entry.Weight / total));
            }
            // Worth whichever is more: selling it unopened or opening it (auto-open is on by default).
            value = Math.Max(sells, value);
            OpenableValues[item] = value;
            return value;
        }

        /// <summary>Native XP per hour of a crafting recipe, using its live (modified) stats.</summary>
        internal static double CraftXpRate(IActiveCraftingRecipe recipe) =>
            PerHour(recipe.Stats.Experience.XpToAdd.Value * CraftSuccess(recipe), CraftDurationMs(recipe));

        /// <summary>Share of crafts that succeed: Cooking can burn food (XP and the dish only on success); others always succeed.</summary>
        internal static double CraftSuccess(IActiveCraftingRecipe recipe) =>
            recipe is GamesByMalcs.Melvor2.Entities.Cooking.ActiveCookingRecipe cooking
                ? Math.Max(0.01, ActionModels.Share(cooking.Stats.SuccessChance.Value)) : 1.0;

        /// <summary>Milliseconds per rock break: expected swings (early breaks + prospecting guarantee) × swing time.</summary>
        internal static double MiningBreakMs(GamesByMalcs.Melvor2.Entities.Mining.MiningRock rock) =>
            ActionModels.MiningSwingsPerBreak(rock.Stats.RockBreakChance.Value, rock.Stats.MinimumProspecting.Value)
            * Math.Max(1, rock.Stats.Interval.Value);

        /// <summary>Ore per break, including extra quantity, doubling and shatter (which also doubles the XP).</summary>
        internal static double MiningOrePerBreak(GamesByMalcs.Melvor2.Entities.Mining.MiningRock rock) =>
            ActionModels.MiningOrePerBreak(rock.Stats.ProductQuantity.Value, rock.Stats.AdditionalProductQuantityChance.Total.Value,
                rock.Stats.DoublingChance.Total.Value, rock.Stats.ShatterChance.Total.Value);

        internal static double MiningXpPerBreak(GamesByMalcs.Melvor2.Entities.Mining.MiningRock rock) =>
            (rock.Stats.Experience.XpToAdd.Value > 0 ? rock.Stats.Experience.XpToAdd.Value : rock.Recipe.BaseExperience)
            * (1 + Math.Clamp(rock.Stats.ShatterChance.Total.Value, 0, 1));

        /// <summary>Milliseconds to fell a tree: expected swings for its health (instant cut, double damage, weak spot) × swing time.</summary>
        internal static double TreeCutMs(GamesByMalcs.Melvor2.Entities.Woodcutting.WoodcuttingTree tree) =>
            ActionModels.WoodcuttingSwingsPerTree(Math.Max(1, (int)tree.Health.Maximum.Value),
                tree.Stats.InstantCutChance.Total.Value, tree.Stats.DoubleDamageChance.Total.Value, tree.Stats.WeakSpotChance.Total.Value)
            * Math.Max(1, tree.Stats.Interval.Value);

        /// <summary>Milliseconds per completed theft, counting failed attempts and their stuns.</summary>
        internal static double TheftMs(GamesByMalcs.Melvor2.Entities.Thieving.ActiveThievingRecipe recipe) =>
            ActionModels.ThievingMsPerTheft(recipe.Stats.Interval.Value, ActionModels.Share(recipe.Stats.SuccessChance.Value),
                ActionModels.StepsWithSkip((int)Math.Max(1, recipe.Stats.MaxStages.Value), recipe.Stats.SkipStageChance.Total.Value),
                recipe.Stats.StunInterval.Value, recipe.Stats.StunAvoidanceChance.Total.Value);

        /// <summary>milliseconds per successful pickpocket. Common, rare and GP loot is rolled on each one; XP and the
        /// completion reward only come once all stages are done (<see cref="TheftMs"/>).</summary>
        internal static double PickpocketMs(GamesByMalcs.Melvor2.Entities.Thieving.ActiveThievingRecipe recipe) =>
            ActionModels.ThievingMsPerTheft(recipe.Stats.Interval.Value, ActionModels.Share(recipe.Stats.SuccessChance.Value), 1,
                recipe.Stats.StunInterval.Value, recipe.Stats.StunAvoidanceChance.Total.Value);

        /// <summary>Quantity multiplier on Thieving item drops: Fortune (percent) and doubling.</summary>
        internal static double TheftQuantity(GamesByMalcs.Melvor2.Entities.Thieving.ActiveThievingRecipe recipe) =>
            (1 + Math.Max(0, recipe.Stats.Fortune.Value) / 100.0) * (1 + Math.Clamp(recipe.Stats.DoublingChance.Total.Value, 0, 1));

        /// <summary>milliseconds per unit of <paramref name="item"/> from a Thieving target, from its live loot chances.</summary>
        internal static double TheftUnitMs(GamesByMalcs.Melvor2.Entities.Thieving.ActiveThievingRecipe recipe, Item item)
        {
            static double Units(GamesByMalcs.Melvor2.Random.IReadOnlyWeightedTable<GamesByMalcs.Melvor2.Data.DropTables.WeightedItemDrop>? table, Item wanted)
            {
                if (table == null || table.TotalWeight <= 0) return 0;
                double units = 0;
                foreach (var drop in table.Items)
                    if (drop.Item == wanted) units += drop.Weight * 0.5 * (drop.MinQuantity + (double)drop.MaxQuantity);
                return units / table.TotalWeight;
            }
            double perPick = Units(recipe.Recipe.CommonDropTable, item) * Math.Clamp(recipe.Stats.CommonLootChance.Value, 0, 1)
                + Units(recipe.Recipe.RareDropTable, item) * Math.Clamp(recipe.Stats.RareLootChance.Value, 0, 1);
            double rate = perPick / PickpocketMs(recipe) + Units(recipe.Recipe.CompletionDropTable, item) / TheftMs(recipe);
            rate *= TheftQuantity(recipe);
            return rate > 0 && double.IsFinite(rate) ? 1 / rate : double.PositiveInfinity;
        }

        /// <summary>expected special items per catch. The game rolls them from rarest to most common, stops at the first
        /// hit, and a hit may grant one more pass.</summary>
        internal static IEnumerable<(Item Item, double Units)> SpecialCatches(ActiveFishingRecipe spot)
        {
            var rolls = spot.Stats.SpecialProductChances.Values.Select(node => node.Value).OrderBy(special => special.Chance).ToArray();
            double none = 1;
            foreach (var special in rolls) none *= 1 - Math.Clamp(special.Chance, 0, 1);
            double passes = 1 + (1 - none) * Math.Clamp(spot.Stats.SecondSpecialItemChance.Total.Value, 0, 1), missed = 1;
            foreach (var special in rolls)
            {
                double chance = Math.Clamp(special.Chance, 0, 1);
                yield return (special.Item, passes * missed * chance * Math.Max(0, special.Quantity));
                missed *= 1 - chance;
            }
        }

        /// <summary>chance that a catch is a fish rather than junk (a junk roll may be rerolled into a fish).</summary>
        internal static double FishShare(ActiveFishingRecipe spot) =>
            1 - (1 - Math.Clamp(spot.Stats.FishChance.Value, 0, 1)) * (1 - Math.Clamp(spot.Stats.JunkRerollChance.Total.Value, 0, 1));

        /// <summary>expected units of <paramref name="item"/> per catch at a fishing spot when that item is what is
        /// being fished for: automation then sets it as the location's priority fish, which gives it one extra roll.</summary>
        internal static double CatchUnits(ActiveFishingRecipe spot, Item item)
        {
            double units = 0;
            double fish = FishShare(spot);
            var table = spot.Recipe.RandomProducts;
            if (table.TotalWeight > 0)
                foreach (var product in table.Items)
                    if (product.Item == item)
                    {
                        double size = 0.5 * (product.MinQuantity + (double)product.MaxQuantity), weight = (double)product.Weight / table.TotalWeight;
                        double priority = table.Items.Count > 1 && spot.Location.PriorityRequirements?.AreMet != false
                            ? Math.Clamp(spot.Stats.FishChance.Value, 0, 1) * weight : 0;
                        units += size * (priority + (1 - priority) * fish * weight);
                    }
            foreach (var (special, expected) in SpecialCatches(spot))
                if (special == item) units += expected;
            if (spot.Recipe.JunkItem == item && spot.Stats.JunkToGP.Total.Value <= 0) units += 1 - fish;
            return units * (1 + Math.Clamp(spot.Stats.DoublingChance.Total.Value, 0, 1));
        }

        /// <summary>One full craft: multi-step (artisan) recipes take interval × expected steps. a step can skip the
        /// next one (Smithing 31% on the audited save), so N steps take fewer than N intervals.</summary>
        internal static double CraftDurationMs(IActiveCraftingRecipe recipe) => recipe is ActiveArtisanRecipe artisan
            ? artisan.Stats.Interval.Value * CraftSteps(Math.Max(1, (int)artisan.Stats.Steps.Value), artisan.Stats.SkipStepChance.Total.Value)
            : recipe is ActiveHerbloreRecipe brew ? brew.Stats.Interval.Value / BottlesPerBrew(brew)
            : recipe.Stats.Interval.Value;

        /// <summary>Herblore's interval covers a whole brew: prepare, heat and stir once, then several bottlings, and every
        /// bottling uses the ingredients and pays the potions and XP. Counting the brew as one craft made Herblore look ten
        /// times slower and poorer than it is.</summary>
        internal static double BottlesPerBrew(ActiveHerbloreRecipe recipe)
        {
            double once = recipe.Stats.PreparingInterval.Value + recipe.Stats.HeatingInterval.Value + recipe.Stats.StirringInterval.Value;
            double bottling = recipe.Stats.BottlingInterval.Value;
            return bottling > 0 ? Math.Clamp(Math.Round((recipe.Stats.Interval.Value - once) / bottling), 1, 100) : 10;
        }

        /// <summary>expected units of <paramref name="item"/> per successful craft from the live stats, so flat and percent
        /// quantity bonuses count (e.g. 4 javelins instead of the recipe's 3). 0 when the item is not a listed product.</summary>
        internal static double CraftUnits(IActiveCraftingRecipe recipe, Item item)
        {
            double units = 0;
            if (recipe is ActiveFiremakingRecipe fire)
            {
                foreach (var node in fire.Stats.ProductChances.Values)
                    if (node.Value.Item == item) units += Math.Clamp(node.Value.Chance, 0, 1) * Math.Max(0, node.Value.Quantity);
                return units;
            }
            if (recipe.Stats.Products is { } products)
                foreach (var node in products.Values)
                    if (node.Value.Item == item) units += Math.Clamp(node.Value.Chance, 0, 1) * Math.Max(0, node.Value.Quantity);
            if (units <= 0 && recipe.Stats.Product is { } single && single.Value.Item == item) units = Math.Max(0, single.Value.Quantity);
            return units;
        }

        private static double CraftSteps(int steps, double skip) =>
            steps <= 1 || skip <= 0 ? steps : ActionModels.StepsWithSkip(steps, skip);

        /// <summary>average output of one craft relative to its listed quantity: 1 + the chance to double it.</summary>
        internal static double CraftYield(IActiveCraftingRecipe recipe) => 1 + Math.Clamp(recipe switch
        {
            ActiveArtisanRecipe artisan => artisan.Stats.DoublingChance.Total.Value,
            ActiveCookingRecipe cooking => cooking.Stats.DoublingChance.Total.Value,
            ActiveFiremakingRecipe fire => fire.Stats.DoublingChance.Total.Value,
            ActiveHerbloreRecipe herbs => herbs.Stats.DoublingChance.Total.Value,
            _ => 0
        }, 0, 1);

        /// <summary>average share of the listed inputs one craft uses up: 1 - the chance to preserve them. Cooking also
        /// has a second chance to keep them when the food burns.</summary>
        internal static double CraftInputShare(IActiveCraftingRecipe recipe)
        {
            double preserved = Math.Clamp(recipe switch
            {
                ActiveArtisanRecipe artisan => artisan.Stats.PreservationChance.Total.Value,
                ActiveCookingRecipe cooking => cooking.Stats.PreservationChance.Total.Value,
                ActiveFiremakingRecipe fire => fire.Stats.PreservationChance.Total.Value,
                ActiveHerbloreRecipe herbs => herbs.Stats.PreservationChance.Total.Value,
                _ => 0
            }, 0, 0.99);
            double used = 1 - preserved;
            if (recipe is ActiveCookingRecipe burnable)
                used *= 1 - (1 - CraftSuccess(recipe)) * Math.Clamp(burnable.Stats.PreservationChanceOnFail.Total.Value, 0, 1);
            return used;
        }

        /// <summary>
        /// In Best XP or Most profit, run the planner's goal recipe as soon as it can be crafted, so the skill and its
        /// helpers work toward the same recipe; until then the handler's best affordable choice keeps the skill busy.
        /// </summary>
        private static T? PreferPlannedGoal<T>(AutoContext ctx, string? skillId, string? mode, T? pin, List<T> unlocked, Func<T, bool> canRun)
            where T : class
        {
            if (skillId == null || mode is not ("BEST_XP" or "BEST_GP"))
                return pin;
            // Most profit may hold an XP goal when nothing is profitable; Best XP never takes a profit goal.
            bool hasPlan = ctx.Cache.BestRecipeGoals.TryGetValue(skillId, out var goal)
                && !(goal.Profit && mode == "BEST_XP");
            T? planned = hasPlan && goal!.Recipe is T target && unlocked.Contains(target) ? target : null;
            // An XP-only plan can become stale when a profitable recipe's materials arrive before the next rebuild.
            bool profitableReady = mode == "BEST_GP" && hasPlan && !goal!.Profit
                && pin is IActiveCraftingRecipe craft && canRun(pin) && CraftProfitRate(craft) > 0;
            if (ctx.Cache.FocusOwnTargets.Count > 0
                && string.Equals(ctx.Cache.FocusOwnSkillId, skillId, StringComparison.OrdinalIgnoreCase))
            {
                T? blockedBuffer = null;
                bool canRunPlan = planned != null && canRun(planned);
                foreach (var (targetItem, targetQty) in ctx.Cache.FocusOwnTargets)
                {
                    int usable = ctx.GetUsableItemCount(targetItem);
                    if (usable >= targetQty) continue;
                    var focusRecipe = unlocked.FirstOrDefault(r => r is IActiveCraftingRecipe cr
                        && ((cr.Stats.Products?.Values.Any(p => p.Value.Item == targetItem && p.Value.Quantity > 0) == true)
                            || cr.Stats.Product?.Value.Item == targetItem));
                    if (focusRecipe == null) continue;
                    // Mandatory upgrade/task/gear supplies outrank training even when blocked. A practice
                    // buffer alone must not divert a runnable planned recipe to an impossible prerequisite.
                    bool required = ctx.Cache.FocusOwnPriorityTargets.TryGetValue(targetItem, out int priorityQty)
                        && usable < priorityQty;
                    if (required) return focusRecipe;
                    if (!profitableReady && blockedBuffer == null && (!canRunPlan || canRun(focusRecipe)))
                        blockedBuffer = focusRecipe;
                }
                if (blockedBuffer != null) return blockedBuffer;
            }
            if (planned == null || profitableReady) return pin;
            // When the mode's own pick can't run either, aim at the goal the helpers are stocking (its own
            // intermediates, e.g. smelting the bars, can then run) instead of a recipe nobody is supplying.
            return canRun(planned) || pin == null || !canRun(pin) ? planned : pin;
        }

        private static string GoalSuffix(AutoContext ctx, string? skillId, object? running)
        {
            if (skillId == null || !ctx.Cache.BestRecipeGoals.TryGetValue(skillId, out var goal) || ReferenceEquals(goal.Recipe, running))
                return "";
            // The temporarily superseded XP plan is not the profit recipe's stocking target.
            if (!goal.Profit && ctx.GetManualTarget(skillId) == "BEST_GP"
                && running is IActiveCraftingRecipe craft && CraftProfitRate(craft) > 0)
                return "";
            return " · stocking " + goal.Name;
        }

        /// <summary>a consumable may cost up to this share of one action's output: 10 % when the skill earns GP
        /// (a typical potion adds about that much output, so it has to pay for itself), half when XP is the goal.</summary>
        internal const double ProfitConsumableCostShare = 0.10;
        internal const double XpConsumableCostShare = 0.50;

        /// <summary>
        /// whether a consumable (potion) costing <paramref name="perUseCost"/> GP per use is worth using on an action
        /// whose output sells for <paramref name="actionValue"/> GP. Unknown output value (0) keeps the old behaviour.
        /// </summary>
        internal static bool ConsumableCostAcceptable(double perUseCost, double actionValue, string? mode)
        {
            if (!(perUseCost > 0) || !double.IsFinite(actionValue) || actionValue <= 0) return true;
            return perUseCost <= actionValue * (mode == "BEST_GP" ? ProfitConsumableCostShare : XpConsumableCostShare);
        }

        /// <summary>Sale value of one action's output for the running action (0 when it can't be valued).</summary>
        internal static double ActionOutputValue(ActionComponent? action)
        {
            try
            {
                switch (action)
                {
                    case WoodcuttingActionComponent wc when wc.CuttingTree?.Recipe.Product is { } log:
                        return ItemValue(log.Item, log.Quantity);
                    case MiningActionComponent mn when mn.CurrentRock?.Recipe.Product is { } ore:
                        return ItemValue(ore.Item, ore.Quantity);
                }
                IActiveCraftingRecipe? recipe = action switch
                {
                    ArtisanActionComponent artisan => artisan.CreatingRecipe as IActiveCraftingRecipe,
                    CookingActionComponent cooking => cooking.CreatingRecipe as IActiveCraftingRecipe,
                    FiremakingActionComponent fire => fire.CreatingRecipe as IActiveCraftingRecipe,
                    HerbloreActionComponent herbs => herbs.CreatingRecipe as IActiveCraftingRecipe,
                    _ => null
                };
                if (recipe?.Stats.Products is not { } products) return 0;
                return products.Values.Sum(product => ItemValue(product.Value.Item, product.Value.Quantity * Math.Clamp(product.Value.Chance, 0, 1)))
                    * CraftSuccess(recipe) * CraftYield(recipe);
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>Sell value of the products minus the sell value of the inputs, per hour, with the average doubling,
        /// preservation and burn chances.</summary>
        internal static double CraftProfitRate(IActiveCraftingRecipe recipe)
        {
            double output = recipe.Stats.Products is { } products && products.Values.Any()
                ? products.Values.Sum(product => ItemValue(product.Value.Item, product.Value.Quantity * Math.Clamp(product.Value.Chance, 0, 1)))
                : recipe.Stats.Product is { } product ? ItemValue(product.Value.Item, product.Value.Quantity) : 0;
            output *= CraftSuccess(recipe) * CraftYield(recipe);
            if (recipe is ActiveFiremakingRecipe fire && fire.Recipe.CurrencyReward is { Currency.LocalId: "GoldPieces" } reward)
                output += reward.Quantity;
            RecipeIngredients? ingredients = recipe switch
            {
                ActiveArtisanRecipe artisan => artisan.Recipe.Ingredients,
                ActiveCookingRecipe cooking => cooking.Recipe.Ingredients,
                ActiveFiremakingRecipe firemaking => firemaking.Recipe.Ingredients,
                ActiveHerbloreRecipe herbs => herbs.Recipe.Ingredients,
                _ => null
            };
            return PerHour(output - InputValue(GetCraftingItemCosts(recipe), ingredients) * CraftInputShare(recipe), CraftDurationMs(recipe));
        }

        private static double InputValue(IEnumerable<(Item Item, int Quantity)> items, RecipeIngredients? ingredients) =>
            items.Sum(cost => ItemValue(cost.Item, cost.Quantity)) + AutomationBudget.GoldCost(ingredients?.Currencies);

        // Where one eighth of all catches each fall between the smallest (0) and largest (1) size: the average of two even rolls.
        private static readonly double[] CatchSizes = { 0.1768, 0.3062, 0.3953, 0.4677, 0.5323, 0.6047, 0.6938, 0.8232 };

        /// <summary>average size of a catch. Items and XP are multiplied by it, and it grows with the animal's journal
        /// level (HuntingAnimalJournalEntry.GenerateStatEntry): 0.5 to 1.3, plus 0.01 per level.</summary>
        internal static double HuntCatchSize(ActiveHuntingAnimal a) => 0.9 + Math.Max(0, a.JournalEntry?.Experience?.Level ?? 0) / 100.0;

        /// <summary>average number of items when a drop of <paramref name="quantity"/> is won: sized, doubled, doubled again
        /// for a rare species, rounded down and at least 1.</summary>
        internal static double HuntDropUnits(ActiveHuntingAnimal a, double quantity, JournalGrowth growth = default)
        {
            double smallest = HuntCatchSize(a) + growth.Levels / 100.0 - 0.4, doubling = Math.Clamp(a.Stats.DoublingChance.Total.Value + growth.Doubling, 0, 1);
            double rare = a.Animal.RareSpecies.Any() ? Math.Clamp(a.Stats.RareSpeciesChance.Value + growth.Rare, 0, 1) : 0, units = 0;
            foreach (double size in CatchSizes)
            {
                double one = Math.Max(1, quantity * (smallest + 0.8 * size));
                units += (1 - doubling) * (1 - rare) * Math.Floor(one) + (doubling * (1 - rare) + (1 - doubling) * rare) * Math.Floor(one * 2)
                    + doubling * rare * Math.Floor(one * 4);
            }
            return units / CatchSizes.Length;
        }

        /// <summary>what an animal's stats gain when its journal levels up.</summary>
        internal readonly record struct JournalGrowth(int Levels, double Track, double Trap, double Steps, double TrackMaxMs,
            double TrapPercent, double Doubling, double Rare, double Preservation);

        private const double HuntLookAheadHours = 4;

        /// <summary>
        /// the journal level an animal reaches after a few hours of being hunted, and what that adds. A new animal
        /// improves for hours (bigger catches, better trap chance), so comparing only today's rates kept hunting whichever animal
        /// was already levelled: Wild Caribou at 180k GP/h over a Griffin that passes 235k GP/h within five hours.
        /// </summary>
        internal static JournalGrowth HuntGrowth(ActiveHuntingAnimal a)
        {
            var entry = a.JournalEntry;
            if (entry?.Experience is not { } journal || !a.Animal.LogToJournal || journal.IsAtLevelCap) return default;
            var steps = a.Stats.TrackingSteps.Value;
            double catchHours = FocusSupplyPlanner.HuntingCatchMs(a) / 3_600_000;
            if (!(catchHours > 0)) return default;
            double perCatch = a.Animal.BaseJournalTrappingExperience
                + Math.Max(1, (steps.Item1 + steps.Item2) * 0.5) * a.Animal.BaseJournalTrackingExperience;
            int now = journal.Level;
            int later = Math.Clamp(journal.Table.GetLevelFromXp(journal.Xp + perCatch * HuntLookAheadHours / catchHours), now, journal.LevelCap);
            if (later == now) return default;
            double track = 0, trap = 0, fewerSteps = 0, trackMax = 0, trapPercent = 0, doubling = 0, rare = 0, preservation = 0;
            for (int level = now + 1; level <= later; level++)
            {
                if (!JournalBonuses(entry.JournalComponent).TryGetValue(level, out var bonuses)) continue;
                foreach (var (stat, value) in bonuses)
                    switch (stat)
                    {
                        case "FlatTrackingSuccessChance": track += value; break;
                        case "IncreasedTrackingSuccessChance": track += value * a.Animal.BaseTrackSuccessChance; break;
                        case "FlatTrappingSuccessChance": trap += value; break;
                        case "IncreasedTrappingSuccessChance": trap += value * a.Animal.BaseTrapSuccessChance; break;
                        case "FlatTrackingSteps": fewerSteps += value; break;
                        case "FlatMaxTrackingInterval": trackMax += value; break;
                        case "PercentTrappingInterval": trapPercent += value; break;
                        case "DoublingChance": doubling += value; break;
                        case "FlatRareSpeciesChance": rare += value; break;
                        case "IncreasedRareSpeciesChance": rare += value * a.Animal.BaseRareSpeciesChance; break;
                        case "PreservationChance": preservation += value; break;
                    }
            }
            return new(later - now, track, trap, fewerSteps, trackMax, trapPercent, doubling, rare, preservation);
        }

        // Game data that never changes while the game runs: journal level -> (stat, amount).
        private static Dictionary<int, List<(string Stat, double Value)>>? _journalBonuses;
        private static Dictionary<int, List<(string Stat, double Value)>> JournalBonuses(HuntingJournalComponent journal)
        {
            if (_journalBonuses != null) return _journalBonuses;
            var table = new Dictionary<int, List<(string, double)>>();
            foreach (var (level, templates) in journal.LevelBonuses)
                foreach (var template in templates)
                    foreach (var bonus in template.CreateModifiers(null).Component)
                        if (bonus.Stat?.Name is { } name)
                        {
                            if (!table.TryGetValue(level, out var list)) table[level] = list = new();
                            list.Add((name, bonus.Value));
                        }
            return _journalBonuses = table;
        }

        /// <summary>XP per hour from hunting an animal at the journal level it soon reaches. The catch time already pays for failed traps.</summary>
        internal static double HuntXpRate(ActiveHuntingAnimal a)
        {
            var growth = HuntGrowth(a);
            double xp = a.Stats.Experience.XpToAdd.Value > 0 ? a.Stats.Experience.XpToAdd.Value : a.Animal.BaseExperience;
            return PerHour(xp * (HuntCatchSize(a) + growth.Levels / 100.0), FocusSupplyPlanner.HuntingCatchMsAt(a, growth));
        }

        /// <summary>GP per hour from hunting an animal: what a catch sells for, less the traps used up to make it.</summary>
        internal static double HuntProfitRate(AutoContext ctx, ActiveHuntingAnimal a, bool lookAhead = false)
        {
            var growth = lookAhead ? HuntGrowth(a) : default;
            double value = 0;
            foreach (var node in a.Stats.Products.Values)
                value += ItemValue(node.Value.Item, HuntDropUnits(a, node.Value.Quantity, growth)) * Math.Clamp(node.Value.Chance, 0, 1);
            double doubled = 1 + Math.Clamp(a.Stats.DoublingChance.Total.Value + growth.Doubling, 0, 1);
            // Finds while looking for tracks: rolled on every survey until something is found, once per catch.
            double miss = 1 - Math.Clamp(a.Stats.TrackingSuccessChance.Value + growth.Track, 0, 1), surveys = 1 + miss + miss * miss;
            foreach (var node in a.Stats.SurveyingProducts.Values)
                value += ItemValue(node.Value.Item, node.Value.Quantity) * doubled * (1 - Math.Pow(1 - Math.Clamp(node.Value.Chance, 0, 1), surveys));
            // A rare species also drops its own extra items.
            if (a.Animal.RareSpecies is { TotalWeight: > 0 } species)
            {
                double extras = 0;
                foreach (var entry in species.Items)
                    foreach (var drop in entry.Species.ExtraProducts)
                        extras += (double)entry.Weight / species.TotalWeight * ItemValue(drop.Item, drop.Quantity) * Math.Clamp(drop.Chance, 0, 1);
                value += extras * doubled * Math.Clamp(a.Stats.RareSpeciesChance.Value + growth.Rare, 0, 1);
            }
            if (!a.TraplessEnabled)
                value -= a.CompatibleTraps.Where(trap => ctx.GetSpendableItemCount(trap) > 0)
                    .Select(trap => (double)trap.SellsFor.Quantity).DefaultIfEmpty(0).Min()
                    * (1 - Math.Clamp(a.Stats.PreservationChance.Total.Value + growth.Preservation, 0, 1))
                    / Math.Clamp(a.Stats.TrappingSuccessChance.Value + growth.Trap, 0.01, 1); // one trap per attempt unless preserved
            return PerHour(value, FocusSupplyPlanner.HuntingCatchMsAt(a, growth));
        }

        private static double DropValue(IEnumerable<ItemQuantityChance> drops) =>
            drops.Sum(drop => ItemValue(drop.Item, drop.Quantity) * Math.Clamp(drop.Chance, 0, 1));

    }
}
