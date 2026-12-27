#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GamesByMalcs.Melvor2.Components.Inventories;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.CategorizedCraftingAction;
using GamesByMalcs.Melvor2.Components.CombatAreas;
using GamesByMalcs.Melvor2.Components.CombatAreas.Goals;
using GamesByMalcs.Melvor2.Components.CombatFood;
using GamesByMalcs.Melvor2.Components.CombatLevels;
using GamesByMalcs.Melvor2.Components.CombatLoot;
using GamesByMalcs.Melvor2.Components.CraftingAction;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Components.Equipment.Conditions;
using GamesByMalcs.Melvor2.Components.Equipment.Triggers;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.ItemBurying;
using GamesByMalcs.Melvor2.Components.ItemOpening.Triggers;
using GamesByMalcs.Melvor2.Components.ItemSales;
using GamesByMalcs.Melvor2.Components.ItemUpgrading;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Components.Shop;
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
using GamesByMalcs.Melvor2.Entities.Astrology;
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
using GamesByMalcs.Melvor2.Entities.Quests;
using GamesByMalcs.Melvor2.Entities.Ranching;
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

namespace Melvor2MultiSkillMod.Automation
{
    internal static class FocusSupplyPlanner
    {
        private static readonly HashSet<string> CombatIds = new(StringComparer.OrdinalIgnoreCase)
        {
            "Attack", "Strength", "Defence", "Hitpoints", "Ranged", "Magic", "Prayer", "Slayer"
        };

        private static Func<string, bool>? _currentCanAssignSkill;
        private static Func<string, bool>? _upgradeCanAssignSkill;
        private static Item? _currentGearProjectItem;
        /// <summary>Requests posted during the current plan; helpers pull from it at the end (see SupplyLedger).</summary>
        private static readonly SupplyLedger _ledger = new();
        internal static SupplyLedger Ledger => _ledger;

        internal static GameEntity? SelectedCombatTraining(AutoContext ctx, string? focusId, Func<string, bool> enabled)
        {
            string? id = CombatFocusAutomation.SelectTrainingSkill(AutomationConfigStore.Settings.CombatTrainingSkillId, focusId,
                ctx.Cache.SkillEntities.Where(skill => enabled(skill.Id) && ctx.IsEntityUnlocked(skill)).Select(skill => skill.Id));
            return id != null && enabled(id) && ctx.Cache.SkillById.GetValueOrDefault(id) is { } skill
                && ctx.IsEntityUnlocked(skill) ? skill : null;
        }

        internal static string? HealingSkill(AutoContext ctx, string? focusSkillId, GameEntity? training)
        {
            var settings = AutomationConfigStore.Settings;
            if (!settings.AutoEatEnabled || !settings.RestockHealingFood) return null;
            bool UsesFood(string? id) =>
                id != null && (id is "MelvorBase:Agility" or "MelvorBase:Thieving" || CombatFocusAutomation.IsPrimaryCombatSkill(id))
                && AutomationConfigStore.CanRunIndependently(id) && AutomationConfigStore.Controls(id).AutoEat;
            if (UsesFood(focusSkillId) && (!CombatFocusAutomation.IsPrimaryCombatSkill(focusSkillId) || training?.Id == focusSkillId))
                return focusSkillId;
            if (UsesFood(training?.Id)) return training!.Id;
            if (ctx.Cache.Thieving is { } theft && theft.Action.IsStarted && UsesFood(theft.Id)) return theft.Id;
            if (ctx.Cache.Agility is { } agility && agility.Action.IsStarted && UsesFood(agility.Id)) return agility.Id;
            return null;
        }

        // normal prayer helpers are a combat-focus goal, not a side effect of enabling Prayer support.
        internal static bool CanRecruitPrayerHelpers(string? focusSkillId) =>
            CombatFocusAutomation.IsPrimaryCombatSkill(focusSkillId)
                || focusSkillId is "MelvorBase:Prayer" or "MelvorBase:Slayer";

        // The explicit background supply option is only for a selected ranged/magic skill unable to fight.
        internal static bool CanBorrowBlockedCombatSupplies(string? focusSkillId, string? trainingSkillId,
            bool optedIn, bool blocked) =>
            optedIn && blocked && !CanRecruitPrayerHelpers(focusSkillId)
                && trainingSkillId is "MelvorBase:Ranged" or "MelvorBase:Magic";

        public static void BuildPlan(
            AutoContext ctx,
            string? focusSkillId,
            bool focusShopUpgrades,
            Func<string, bool> isSkillEnabled,
            out string focusSummary,
            out Dictionary<string, FocusSupplyRequest> overrides,
            out long shopGoldNeeded,
            out string shopTargetName,
            Func<string, bool>? canAssignSkill = null)
        {
            overrides = new Dictionary<string, FocusSupplyRequest>(StringComparer.OrdinalIgnoreCase);
            shopGoldNeeded = 0;
            shopTargetName = string.Empty;
            var cache = ctx.Cache;
            bool combatAllowed = cache.SkillEntities.Any(entity =>
                entity.LocalId != "Hitpoints" && CombatIds.Contains(entity.LocalId)
                && isSkillEnabled(entity.Id) && ctx.IsEntityUnlocked(entity));
            _currentCanAssignSkill = id => (canAssignSkill?.Invoke(id) ?? true)
                && (combatAllowed || !CombatFocusAutomation.CombatIdsSet.Contains(id));
            int bankSig = ctx.ComputeBankSignature();
            long gp = cache.GoldCurrency != null ? ctx.GetCurrencyCount(cache.GoldCurrency) : 0;
            int masteryDone = 0;
            for (int i = 0; i < cache.SkillEntities.Count; i++)
            {
                if (cache.SkillEntities[i] is IMasteryGuildEntity mge && mge.MasteryGuild != null)
                {
                    foreach (var c in mge.MasteryGuild.Categories.Values)
                        masteryDone += c.CompletedTasks;
                }
            }
            int shopCount = 0;
            if (focusShopUpgrades && ctx.Shop?.Shop != null)
            {
                for (int i = 0; i < cache.SkillShopUpgrades.Count; i++)
                {
                    if (ctx.Shop.Shop.IsPurchased(cache.SkillShopUpgrades[i].Purchase))
                        shopCount++;
                }
            }
            var training = SelectedCombatTraining(ctx, focusSkillId, isSkillEnabled);
            var settings = AutomationConfigStore.Settings;
            bool gearProjects = CombatFocusAutomation.WantsGearProjects(training?.Id, settings.CombatBestGear, ctx.AutoPrepare);
            string? foodSkill = HealingSkill(ctx, focusSkillId, training);
            bool borrowBlockedSupplies = CanBorrowBlockedCombatSupplies(focusSkillId, training?.Id,
                settings.CombatSupplyHelpers, cache.CombatBlockedOnSupplies);
            int settingsKey = unchecked(((focusSkillId ?? string.Empty).GetHashCode(StringComparison.OrdinalIgnoreCase) * 397)
                ^ ((training?.Id.GetHashCode(StringComparison.Ordinal) ?? 0) * 47)
                ^ ((foodSkill?.GetHashCode(StringComparison.Ordinal) ?? 0) * 73)
                ^ (foodSkill == null ? 0 : settings.FoodStockTarget * 109)
                ^ (gearProjects ? 277 : 0)
                ^ (settings.CombatBaseGearOnly ? 281 : 0)
                ^ CombatFocusAutomation.StancePolicyKey(training?.Id)
                ^ (isSkillEnabled("MelvorBase:Prayer") ? 317 : 0)
                ^ (isSkillEnabled(GameIds.Slayer) ? 389 : 0)
                ^ (settings.UseSlayerContracts ? 397 : 0)
                ^ (settings.CombatSupplyHelpers ? 349 : 0)
                ^ (borrowBlockedSupplies ? 353 : 0)
                ^ (settings.BuryBonesForPrayer ? 359 : 0)
                ^ (settings.AutoBurnBlessedFuel ? 361 : 0)
                ^ (settings.PrayerRefillEnabled ? 357 : 0)
                ^ (settings.ManageCombatDarkness ? 367 : 0)
                ^ (settings.CraftCombatLanterns ? 373 : 0)
                ^ (settings.PreferPermanentLight ? 379 : 0)
                ^ (settings.LanternStockTarget * 383)
                ^ (focusShopUpgrades ? 17 : 3)
                ^ (ctx.KeepOneInBank ? 31 : 7)
                ^ (ctx.AutoPrepare ? 53 : 11)
                ^ (masteryDone * 193)
                ^ (shopCount * 97)
                ^ (combatAllowed ? 101 : 0)
                ^ ((int)AutomationConfigStore.Settings.FocusOrder * 977)
                ^ (settings.CompletionistMode ? 3011 : 0));
            for (int i = 0; i < cache.SkillEntities.Count; i++)
            {
                string sid = cache.SkillEntities[i].Id;
                int bits = (isSkillEnabled(sid) ? 1 : 0) | (AutomationConfigStore.CanHelp(sid) ? 2 : 0) | (AutomationConfigStore.CanHelpQuest(sid) ? 4 : 0);
                settingsKey = unchecked(settingsKey * 31 ^ (sid.GetHashCode(StringComparison.OrdinalIgnoreCase) ^ bits));
            }
            var quest = QuestFocus.Selected(ctx.Game, AutomationConfigStore.Settings.FocusQuestId);
            var questTask = QuestFocus.CurrentTask(quest == null ? null : QuestFocus.CurrentStep(quest));
            bool prepareQuest = AutomationConfigStore.Settings.PrepareQuestTurnIns && quest != null;
            settingsKey = unchecked(settingsKey ^ (quest?.Data.Id.GetHashCode(StringComparison.Ordinal) ?? 0)
                ^ (questTask?.Id.GetHashCode(StringComparison.Ordinal) ?? 0) ^ (prepareQuest ? 863 : 0));
            int planKey = unchecked(settingsKey ^ (bankSig * 13) ^ (int)(gp & 0x7FFFFFFF));
            int idleKey = unchecked((planKey * 397) ^ ComputeIdleStateSignature(cache, questTask));

            var now = ModClock.UtcNow;
            if (!ctx.ReadOnly)
                cache.HelperWatchdog.Observe(ctx, cache.CachedFocusOverrides,
                    HashCode.Combine(focusSkillId, training?.Id, settings.FocusQuestId, gearProjects,
                        settings.CombatBaseGearOnly, CombatFocusAutomation.StancePolicyKey(training?.Id)), now);
            double focusAge = (now - cache.LastFocusPlanUtc).TotalSeconds;
            bool idleUnchanged = settingsKey == cache.LastFocusSettingsKey
                && planKey == cache.LastFocusPlanKey
                && idleKey == cache.LastFocusIdleKey;
            // Bank and GP change almost every tick while many skills run. Rebuilding on each change made the
            // planner run ~1.5x per second and flip helpers; settle for at most one rebuild per PlanMinAge.
            // When everything (bank, GP, skill levels, quests, passives, settings) is completely unchanged, extend
            // the cache window to PlanIdleMaxAgeSeconds so idle loops skip redundant full rebuilds.
            if (settingsKey == cache.LastFocusSettingsKey
                && (focusAge < PlanMinAgeSeconds
                    || (idleUnchanged && focusAge < PlanIdleMaxAgeSeconds)
                    || (planKey == cache.LastFocusPlanKey && focusAge < PlanMaxAgeSeconds)))
            {
                focusSummary = cache.CachedFocusSummary;
                shopGoldNeeded = cache.CachedFocusShopGoldNeeded;
                shopTargetName = cache.CachedFocusShopTargetName;
                RefreshLiveHelperProgress(cache, cache.CachedFocusOverrides);
                foreach (var kv in cache.CachedFocusOverrides)
                    if (!IsGearProjectSatisfied(ctx, kv.Value) && (ctx.ReadOnly || cache.HelperWatchdog.Allows(kv.Key, kv.Value, now))) overrides[kv.Key] = kv.Value;
                RemoveSelfHelpingOverrides(overrides, focusSkillId);
                if (!ctx.ReadOnly) RefreshGearInputReserves(ctx, overrides);
                return;
            }

            PerfMonitor.CountPlanRebuild();
            _ledger.Reset();
            cache.PlannedSupplyTargets.Clear();
            cache.PlannedGearTargets.Clear();
            cache.ShopBlockedItems.Clear();
            cache.PlannedUpgradeNonGoldCurrency.Clear();
            cache.ReservedRecipeItems.Clear();
            cache.ReservedRecipeConsumers.Clear();
            cache.AuthorizedFocusTargetItems.Clear();
            cache.AuthorizedFocusRecipes.Clear();
            cache.DeferredGearProjects.Clear();
            cache.DependencyQueue.Clear();
            cache.ActiveGearProjects.Clear();
            cache.ClearGearProjectReserves();
            cache.ReservedUpcomingItems.Clear();
            cache.UpcomingUpgradeGold.Clear();
            cache.UpcomingItemOwners.Clear();
            // Rebuild is synchronous; previous project wallet holds must not block the very
            // transaction that fulfils them. New per-project holds are published before any native ticks.
            if (!ctx.ReadOnly) AutomationBudget.SetQueuedGold(0);
            cache.RareBlockedNotes.Clear();
            cache.RareNoteItems.Clear();
            cache.ActiveRecipeOwnerId = focusSkillId;
            var normalEligibility = _currentCanAssignSkill;
            var prevUpgradeEligibility = _upgradeCanAssignSkill;
            _upgradeCanAssignSkill = normalEligibility;
            string? questSummary = null;
            var questAssignments = new Dictionary<string, FocusSupplyRequest>(StringComparer.OrdinalIgnoreCase);
            var questItems = cache.ActiveQuestItems;
            questItems.Clear();
            cache.ActiveQuestGold = 0;
            cache.RanchHeldItems.Clear();
            cache.RanchHeldReasons.Clear();
            cache.RanchHeldGold = 0;
            cache.RanchInvestmentIsStarter = false;
            cache.RanchInvestmentReady = false;
            if (quest != null)
            {
                // Allocate the quest first, including temporarily available Manual skills. The ordinary
                // planner sees those workers as occupied and cannot steal their assignments.
                cache.PlannedUpgradeGold = 0;
                cache.ReservedFocusItems.Clear();
                cache.OpenableStockToHold.Clear();
                cache.FocusOwnTargets.Clear();
                cache.FocusOwnPriorityTargets.Clear();
                cache.FocusOwnUpcomingTargets.Clear();
                cache.FocusOwnSkillId = null;
                _currentCanAssignSkill = AutomationConfigStore.CanHelpQuest;
                try
                {
                    _ledger.Class = 1;
                    questSummary = PlanQuestItems(ctx, quest, questTask, questAssignments, prepareQuest);
                    PullHelpers(ctx, "", questAssignments);
                    foreach (var (id, request) in questAssignments.ToArray())
                        questAssignments[id] = request with { Objective = request.IsQuestWork ? request.Objective : "Quest gear", PullClass = -1 };
                    foreach (var pair in cache.ReservedFocusItems) questItems[pair.Key] = pair.Value;
                    cache.ActiveQuestGold = cache.PlannedUpgradeGold;
                }
                finally
                {
                    _ledger.Reset();
                    _currentCanAssignSkill = normalEligibility;
                }
            }
            var starterInvestment = FindRanchStarterInvestment(ctx);
            if (starterInvestment is { Mandatory: true })
            {
                cache.RanchInvestmentIsStarter = true;
                cache.RanchHeldGold = settings.Ranching?.AllowGold == true ? RanchInvestmentGold(starterInvestment.Transaction) : 0;
            }
            if (!ctx.ReadOnly && cache.Bank?.Inventory is { } questInventory)
            {
                cache.RefreshAllQuestHolds();
                AutomationBudget.SetPriorityReserves(questInventory, cache.RanchHeldItems, cache.AllQuestHolds,
                    cache.ActiveQuestGold, cache.RanchHeldGold, cache.RanchInvestmentIsStarter);
            }
            cache.HelperQueue.Begin(true);
            HashSet<string>? focusUpgradeWorkers = null;
            foreach (var pair in questAssignments) overrides[pair.Key] = pair.Value;
            _currentCanAssignSkill = id => !questAssignments.ContainsKey(id) && (normalEligibility?.Invoke(id) ?? true);
            try
            {
                BuildPlanCore(ctx, focusSkillId, focusShopUpgrades, isSkillEnabled, training, gearProjects,
                    out focusSummary, overrides, out shopGoldNeeded, out shopTargetName);
                bool plannedFocusedRanch = focusSkillId == cache.Ranching?.Id && focusSkillId != null
                    && cache.CurrentFocusWork == FocusWork.Upgrades;
                if (plannedFocusedRanch)
                {
                    _ledger.Class = 1;
                    PlanRanchingStartup(ctx, overrides, new HashSet<Item>());
                    if (!ctx.ReadOnly && cache.Bank?.Inventory is { } focusedRanchInventory)
                        AutomationBudget.SetPriorityReserves(focusedRanchInventory, cache.RanchHeldItems, cache.ActiveQuestItems,
                            cache.ActiveQuestGold, cache.RanchHeldGold, cache.RanchInvestmentIsStarter);
                }
                if (training != null && ctx.AutoPrepare)
                {
                    bool focused = training.Id == focusSkillId;
                    // Hold the active focused upgrade's actual producers ahead of unrelated
                    // background gear. Other skills can still make combat gear concurrently,
                    // and the protection vanishes as soon as this upgrade's materials are ready.
                    if (!focused && focusSkillId != null && isSkillEnabled(focusSkillId)
                        && !CombatIds.Contains(cache.SkillById.GetValueOrDefault(focusSkillId)?.LocalId ?? "")
                        && cache.CurrentFocusWork == FocusWork.Upgrades
                        && (cache.ReservedFocusItems.Any(pair => ctx.GetUsableItemCount(pair.Key) < pair.Value)
                            || plannedFocusedRanch && cache.RanchHeldItems.Any(pair => ctx.GetUsableItemCount(pair.Key) < pair.Value)))
                    {
                        focusUpgradeWorkers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var (worker, request) in overrides)
                            if (request.ForSkillId == focusSkillId && (request.Objective.StartsWith("Upgrade", StringComparison.Ordinal)
                                || plannedFocusedRanch && request.Objective is "Ranch upgrade" or "Enclosure startup"))
                                focusUpgradeWorkers.Add(worker);
                        bool automatic = ctx.GetManualTarget(focusSkillId) is null or "" or "AUTO" or "BEST_XP" or "BEST_GP";
                        if (automatic && (cache.FocusOwnPriorityTargets.Count > 0 || cache.ReservedRecipeItems.Keys.Any(item =>
                            cache.ProducersByItem.TryGetValue(item, out var producers) && producers.Any(source =>
                                source.SkillEntityId == focusSkillId && source.Weight >= 0.90
                                && !IsMiningSideDropUnavailable(source, item) && IsSourceUnlockedAndSafe(ctx, source)))))
                            focusUpgradeWorkers.Add(focusSkillId);
                        if (focusUpgradeWorkers.Count == 0) focusUpgradeWorkers = null;
                    }
                    // Dedicated gear planning is unchanged. Background combat cannot request routine upkeep;
                    // only opted-in, blocked Ranged/Magic may recover essential ammo/runes, never prayer fuel/bones.
                    bool needsGearPlan = gearProjects && (!focused || cache.CurrentFocusWork != FocusWork.Upgrades);
                    _ledger.Class = borrowBlockedSupplies ? 1 : 2;
                    if (borrowBlockedSupplies || needsGearPlan)
                        PlanCombatSupplies(ctx, training, isSkillEnabled("MelvorBase:Prayer"), overrides,
                            includeSupport: borrowBlockedSupplies, includeGear: needsGearPlan, includePrayerSupply: false, deferGearWorkers: focusUpgradeWorkers);
                    if (cache.CombatBlockedOnSupplies && settings.CombatBestGear)
                        PlanEssentialWeapon(ctx, training, overrides);
                }
                bool focusHasOwnWork = cache.FocusOwnTargets.Count > 0;
                bool focusLocked = focusSkillId != null && cache.SkillById.TryGetValue(focusSkillId, out var focusEnt) && !ctx.IsEntityUnlocked(focusEnt);
                bool focusBusyOnGoal = focusHasOwnWork
                    || focusLocked
                    || cache.CurrentFocusWork == FocusWork.Upgrades
                    || (cache.CurrentFocusWork == FocusWork.Tasks && (overrides.Count > 0 || _ledger.Requests.Any(req => req.Class <= 1)));
                if (focusHasOwnWork)
                {
                    if (focusSkillId != null) cache.BestRecipeGoals.Remove(focusSkillId);
                }
                else
                {
                    _ledger.Class = focusBusyOnGoal ? 3 : 1;
                    PlanPracticeSupplies(ctx, focusSkillId, isSkillEnabled, overrides);
                }
                _ledger.Class = 1;
                if (!plannedFocusedRanch) PlanRanchingStartup(ctx, overrides, new HashSet<Item>());
                if (!ctx.ReadOnly && cache.Bank?.Inventory is { } ranchInventory)
                    AutomationBudget.SetPriorityReserves(ranchInventory, cache.RanchHeldItems, cache.AllQuestHolds, cache.ActiveQuestGold, cache.RanchHeldGold, cache.RanchInvestmentIsStarter);
                _ledger.Class = 2;
                // upkeep's reachability must use the same available workers as the pull ledger.
                // The focused skill cannot be drafted for unrelated class-2 upkeep (e.g. Ranching repair coal).
                var upkeepEligibility = _currentCanAssignSkill;
                _currentCanAssignSkill = id => !string.Equals(id, focusSkillId, StringComparison.OrdinalIgnoreCase)
                    && (upkeepEligibility?.Invoke(id) ?? true);
                try { AddSustenanceHelpers(ctx, focusSkillId, foodSkill, overrides); }
                finally { _currentCanAssignSkill = upkeepEligibility; }
                _ledger.Class = 3;
                if (focusSkillId != null && ctx.AutoPrepare && cache.SkillById.TryGetValue(focusSkillId, out var focusEntity)
                    && ctx.IsEntityUnlocked(focusEntity))
                    ReserveRemainingUpgrades(ctx, focusEntity, isSkillEnabled, overrides);
                if (focusSkillId != null && ctx.AutoPrepare && cache.SkillById.TryGetValue(focusSkillId, out var gatedEntity)
                    && ctx.IsEntityUnlocked(gatedEntity))
                {
                    cache.GatedUnlockNote = PlanGatedUnlocks(ctx, gatedEntity, training, overrides);
                    if (cache.GatedUnlockNote.Length > 0) focusSummary += "  ·  " + cache.GatedUnlockNote;
                }
                // Optional consumables are the lowest priority: do not displace upgrades, tasks, or practice.
                _ledger.Class = 4;
                string potionNote = PlanFocusedPotions(ctx, focusSkillId, isSkillEnabled, overrides);
                cache.FocusPotionStatus = potionNote;
                if (potionNote.Length > 0) focusSummary += "  ·  " + potionNote;
                _ledger.Class = 3;
                if (AutomationConfigStore.Settings.CompletionistMode && ctx.AutoPrepare)
                    PlanCompletionItems(ctx, focusSkillId, overrides);
                if (cache.RareBlockedNotes.Count > 0)
                {
                    string summarySnapshot = focusSummary;
                    var unseen = cache.RareBlockedNotes
                        .Where(note => !summarySnapshot.Contains(note, StringComparison.Ordinal))
                        .Take(2)
                        .ToArray();
                    if (unseen.Length > 0) focusSummary += "  ·  " + string.Join("  ·  ", unseen);
                }
                foreach (string rested in cache.CompletedJobs.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray())
                    cache.CompletedJobs.Remove(rested);
                if (!ctx.ReadOnly)
                    _ledger.CandidateFilter = (helperId, req) => cache.HelperWatchdog.Allows(helperId, req, now)
                        && !cache.CompletedJobs.ContainsKey(JobKey(helperId, req))
                        && (req.Objective == "Completion Log" ? cache.CompletionFinished.Contains(helperId)
                            : ((_currentCanAssignSkill?.Invoke(helperId) ?? true) || req.GearPriority && req.GearProjectItem != null && AutomationConfigStore.CanHelpGear(helperId)));
                PullHelpers(ctx, focusSkillId, overrides);
                cache.HelperQueue.Apply(overrides, item => ctx.GetUsableItemCount(item), now);
                if (!ctx.ReadOnly)
                {
                    bool released = false;
                    foreach (var (worker, req) in overrides.ToArray())
                        if (!cache.HelperWatchdog.Allows(worker, req, now)) { overrides.Remove(worker); released = true; }
                    if (released) PullHelpers(ctx, focusSkillId, overrides);
                    if (ReconcileHelperJobs(ctx, focusSkillId, overrides, settingsKey, now))
                    {
                        PullHelpers(ctx, focusSkillId, overrides);
                        cache.HelperQueue.Apply(overrides, item => ctx.GetUsableItemCount(item), now);
                        TrackHelperJobs(ctx, overrides, settingsKey, now);
                    }
                    HoldRecentAssignments(cache, overrides, settingsKey, now);
                    PruneFulfilledHolds(ctx, cache, overrides);
                    ReleaseBlockedCraftHolds(ctx, cache, overrides, now);
                }
                _ledger.Class = 1;
            }
            finally
            {
                _currentCanAssignSkill = normalEligibility;
                _upgradeCanAssignSkill = prevUpgradeEligibility;
            }
            foreach (var pair in questAssignments) overrides[pair.Key] = pair.Value;
            if (focusUpgradeWorkers != null)
            {
                // Recent-assignment holds may otherwise reinsert the old background gear job
                // after the planner has correctly stopped offering it.
                foreach (string worker in focusUpgradeWorkers)
                    if (overrides.TryGetValue(worker, out var held) && held.GearPriority
                        && held.Objective == "Gear upgrades" && held.ForSkillId != focusSkillId)
                    {
                        overrides.Remove(worker);
                        cache.HelperHoldUntil.Remove(worker);
                    }
            }
            if (questSummary != null) focusSummary = questSummary + "  ·  " + focusSummary;
            cache.PlannedUpgradeGold = (long)Math.Min(long.MaxValue, (decimal)cache.PlannedUpgradeGold + cache.ActiveQuestGold);
            RemoveSelfHelpingOverrides(overrides, focusSkillId);
            if (!ctx.ReadOnly) RefreshGearInputReserves(ctx, overrides);
            foreach (var ownTarget in cache.FocusOwnTargets.Keys) cache.AuthorizedFocusTargetItems.Add(ownTarget);
            foreach (var upcomingTarget in cache.FocusOwnUpcomingTargets.Keys) cache.AuthorizedFocusTargetItems.Add(upcomingTarget);
            foreach (var req in overrides.Values)
            {
                if (req.Ready && req.TargetItem is { } assignedItem)
                    cache.AuthorizedFocusTargetItems.Add(assignedItem);
            }
            BuildDependencyQueue(ctx, focusSkillId, focusSummary, overrides);

            bool assignmentsChanged = overrides.Count != cache.CachedFocusOverrides.Count
                || overrides.Any(pair => !cache.CachedFocusOverrides.TryGetValue(pair.Key, out var previous)
                    || previous.TargetItem != pair.Value.TargetItem || previous.Source != pair.Value.Source
                    || previous.Objective != pair.Value.Objective || previous.ContainerOutput != pair.Value.ContainerOutput);
            static string PlanHeadline(string summary) => ExtractPlanHeadline(summary);
            bool headlineChanged = !string.Equals(PlanHeadline(cache.LastFocusLoggedSummary), PlanHeadline(focusSummary), StringComparison.Ordinal);
            bool structureChanged = headlineChanged
                || settingsKey != cache.LastFocusSettingsKey
                || !string.Equals(cache.CachedFocusShopTargetName, shopTargetName, StringComparison.Ordinal);
            bool summaryChanged = !string.Equals(cache.LastFocusLoggedSummary, focusSummary, StringComparison.Ordinal);
            if (!ctx.ReadOnly && (structureChanged || ((assignmentsChanged || summaryChanged) && (now - cache.LastFocusPlanLogUtc).TotalSeconds >= 30.0)))
            {
                cache.LastFocusLoggedSummary = focusSummary;
                cache.LastFocusPlanLogUtc = now;
                var sb = new System.Text.StringBuilder();
                foreach (var kv in overrides)
                {
                    if (sb.Length > 0) sb.Append(", ");
                    string shortSkill = kv.Key.StartsWith("MelvorBase:", StringComparison.Ordinal) ? kv.Key["MelvorBase:".Length..] : kv.Key;
                    sb.Append(shortSkill).Append("->").Append(FormatOverrideTargetName(kv.Value));
                }
                Melvor2MultiSkill.ModLogger.Info($"FocusPlan -> '{focusSummary}' | overrides=[{sb}]");
            }

            cache.LastOpenableBankSig = int.MinValue;
            int postBankSig = ctx.ComputeBankSignature();
            long postGp = cache.GoldCurrency != null ? ctx.GetCurrencyCount(cache.GoldCurrency) : 0;
            int postPlanKey = unchecked(settingsKey ^ (postBankSig * 13) ^ (int)(postGp & 0x7FFFFFFF));
            cache.LastFocusSettingsKey = settingsKey;
            cache.LastFocusPlanKey = postPlanKey;
            cache.LastFocusIdleKey = unchecked((postPlanKey * 397) ^ ComputeIdleStateSignature(cache, questTask));
            cache.LastFocusPlanUtc = now;
            cache.CachedFocusSummary = focusSummary;
            cache.CachedFocusShopGoldNeeded = shopGoldNeeded;
            cache.CachedFocusUpgradeReserve = cache.PlannedUpgradeGold;
            cache.CachedFocusShopTargetName = shopTargetName;
            cache.PlanView = FocusPlanData.Create(ctx, quest, focusSkillId, shopTargetName, overrides,
                quest != null && focusSkillId != null ? cache.SkillById.GetValueOrDefault(focusSkillId)?.DisplayName?.Text
                    : cache.GatedUnlock?.Name);
            cache.CachedFocusOverrides.Clear();
            foreach (var kv in overrides)
                cache.CachedFocusOverrides[kv.Key] = kv.Value;
        }

        internal static string ExtractPlanHeadline(string summary)
        {
            if (string.IsNullOrEmpty(summary)) return string.Empty;
            int doubleDot = summary.IndexOf("  ·  ", StringComparison.Ordinal);
            if (doubleDot >= 0) summary = summary[..doubleDot];
            int needsDot = summary.IndexOf(" · Needs ", StringComparison.Ordinal);
            return needsDot >= 0 ? summary[..needsDot] : summary;
        }

        /// <summary>
        /// Magic needs a wand or staff (it gives the spell's element; runes are only the cost per cast) and Ranged a bow
        /// or crossbow. With none in the bank the training skill can't fight at all, so a helper makes the quickest one.
        /// </summary>
        private static void PlanEssentialWeapon(AutoContext ctx, GameEntity training, Dictionary<string, FocusSupplyRequest> overrides, string? objective = null)
        {
            bool magic = training.LocalId == "Magic", ranged = training.LocalId == "Ranged";
            if (!magic && !ranged) return;
            bool Fits(WeaponCapability weapon) => CombatFocusAutomation.WeaponFitsStyle(weapon, magic ? "Magic" : "Ranged");
            var usable = ctx.Cache.AllEquipmentItems
                .Where(entry => entry.WepCap != null && Fits(entry.WepCap) && AutoContext.AreMet(entry.EqCap.Requirements)).ToList();
            if (usable.Any(entry => ctx.GetUsableItemCount(entry.Item) > 0)) return; // equipping handles it
            var pick = usable
                .Select(entry => (entry.Item, Ms: ctx.Cache.ProducersByItem.TryGetValue(entry.Item, out var sources)
                    ? sources.Where(source => !CombatFocusAutomation.CombatIdsSet.Contains(source.SkillEntityId)
                        && IsSourceUnlockedAndSafe(ctx, source) && !IsUnrealisticDrop(source))
                        .Select(SourceUnitMs).DefaultIfEmpty(double.PositiveInfinity).Min()
                    : double.PositiveInfinity))
                .Where(option => double.IsFinite(option.Ms)).OrderBy(option => option.Ms).FirstOrDefault();
            if (pick.Item == null) return;
            int previous = _ledger.Class;
            _ledger.Class = 1;
            string name = training.DisplayName?.Text ?? training.LocalId;
            ResolveItemSupply(ctx, training.Id, name, pick.Item, 1 + ctx.ReservedItemCount(pick.Item), new HashSet<Item>(), overrides, 0,
                skipCombatSources: true, objective: objective ?? (magic ? "A wand or staff to cast spells" : "A ranged weapon"), allowPurchases: true);
            _ledger.Class = previous;
        }

        /// <summary>Free helpers pull the open requests of this plan (highest class, then urgency × efficiency).</summary>
        private static void PullHelpers(AutoContext ctx, string? focusSkillId, Dictionary<string, FocusSupplyRequest> overrides)
        {
            if (ctx.ReadOnly) return;
            _ledger.Allocate(overrides, item => ctx.GetUsableItemCount(item), focusSkillId, ctx.Cache.CachedFocusOverrides,
                id => (_currentCanAssignSkill?.Invoke(id) ?? true) || AutomationConfigStore.CanHelpGear(id)
                    || AutomationConfigStore.Settings.CompletionistMode && AutomationConfigStore.IsSkillEnabled(id) && ctx.Cache.CompletionFinished.Contains(id));
        }

        internal const double PlanMinAgeSeconds = 2.0;
        internal const double PlanMaxAgeSeconds = 5.0;
        internal const double PlanIdleMaxAgeSeconds = 60.0;

        private static int ComputeIdleStateSignature(StaticGameCache cache, ActiveQuestTask? questTask)
        {
            unchecked
            {
                int hash = cache.HelperJobs.Count * 19 ^ (cache.CompletedJobs.Count * 37)
                    ^ (cache.CombatBlockedOnSupplies ? 101 : 0)
                    ^ (cache.HelperWatchdog.ActiveRecoveryCount * 151);
                for (int i = 0; i < cache.SkillEntities.Count; i++)
                {
                    var skill = cache.SkillEntities[i];
                    int lv = (skill as ILeveledEntity<ExperienceComponent>)?.Experience?.Level ?? 0;
                    hash = hash * 31 ^ lv;
                }
                if (questTask != null)
                {
                    hash = hash * 31 ^ (questTask.CostsMet ? 7 : 3);
                    foreach (var g in questTask.ActiveGoals)
                        if (g != null)
                            hash = hash * 31 ^ ((g.IsComplete ? 1 : 0) ^ (int)Math.Round(g.CurrentProgress * 100.0));
                }
                if (cache.Farming?.Passive?.ActiveCategories != null)
                {
                    foreach (var cat in cache.Farming.Passive.ActiveCategories.Values)
                        foreach (var plot in cat.Plots)
                            if (plot.IsPurchased)
                                hash = hash * 31 ^ ((plot.CanHarvest ? 1 : 0) | (plot.PlantedRecipe != null ? 2 : 0) | (plot.IsWatered ? 4 : 0));
                }
                if (cache.Ranching?.Passive?.ActiveLand != null)
                {
                    foreach (var land in cache.Ranching.Passive.ActiveLand.Values)
                        if (land.IsPurchased)
                            hash = hash * 31 ^ ((land.ActiveEnclosure?.CurrentEnclosure != null ? 1 : 0) | ((land.ActiveEnclosure?.ActiveAnimals.Count ?? 0) << 2));
                }
                return hash;
            }
        }
        internal static readonly TimeSpan HelperHold = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Keeps a helper on its assignment for a short hold after it starts, so supplies that hover around their
        /// stock target (ammo, bars, food) don't add and drop helpers every few seconds. A changed focus or
        /// settings key, a helper that may no longer help, or a helper now wanted for something else ends the hold.
        /// </summary>
        internal static void HoldRecentAssignments(StaticGameCache cache, Dictionary<string, FocusSupplyRequest> overrides,
            int settingsKey, DateTime now)
        {
            if (settingsKey != cache.LastFocusSettingsKey)
            {
                cache.HelperHoldUntil.Clear();
            }
            else
            {
                foreach (var (helperId, previous) in cache.CachedFocusOverrides)
                {
                    if (!cache.HelperWatchdog.Allows(helperId, previous, now) || !previous.Ready || (AutomationConfigStore.Settings.CombatBaseGearOnly
                            && previous.GearProjectItem is { } project && cache.ItemUpgradeByOutput.ContainsKey(project)
                            && AutoContext.IsEquipmentUpgradeTarget(project)) || previous.IsQuestWork || previous.Objective == "Completion Log" || overrides.ContainsKey(helperId)
                        || !cache.HelperHoldUntil.TryGetValue(helperId, out var until) || now >= until
                        || cache.CompletedJobs?.ContainsKey(JobKey(helperId, previous)) == true
                        || !(_currentCanAssignSkill?.Invoke(helperId) ?? true))
                        continue;
                    overrides[helperId] = previous;
                }
            }
            foreach (var (helperId, request) in overrides)
            {
                if (!cache.CachedFocusOverrides.TryGetValue(helperId, out var previous)
                    || previous.TargetItem != request.TargetItem || previous.Source != request.Source
                    || previous.Objective != request.Objective || previous.ContainerOutput != request.ContainerOutput)
                    cache.HelperHoldUntil[helperId] = now + HelperHold;
            }
            foreach (string stale in cache.HelperHoldUntil.Keys.Where(id => !overrides.ContainsKey(id)).ToArray())
                cache.HelperHoldUntil.Remove(stale);
        }

        internal static bool IsGearProjectSatisfied(AutoContext ctx, FocusSupplyRequest request)
        {
            if (request.GearProjectItem is not { } goal) return false;
            // Durable gear is owned even if the only copy is equipped or is the kept bank copy.
            // Never apply this check to an intermediate consumed by a different upgraded item.
            bool durable = goal.Capabilities.TryGet<EquipmentCapability>(out var eq) && !eq.CanEquipQuantity
                || goal.Capabilities.TryGet<ToolbeltCapability>(out var tb) && !tb.CanEquipQuantity;
            return durable && (ctx.GetItemCount(goal) > 0 || ctx.Combat?.Equipment.IsItemEquipped(goal) == true
                || ctx.Combat?.Toolbelt?.IsItemEquipped(goal) == true);
        }

        private static bool IsRequestSatisfied(AutoContext ctx, FocusSupplyRequest request)
        {
            if (IsGearProjectSatisfied(ctx, request)) return true;
            if (request.GearProjectItem is { } gearProj && request.TargetItem is { } gearTarget
                && request.TargetQuantity > 0 && gearTarget != gearProj
                && AutoContext.IsEquipmentUpgradeTarget(gearProj)
                && AutoContext.IsEquipmentUpgradeIngredient(gearTarget))
                return ctx.GetUpgradeEquipmentCount(gearTarget, gearProj) >= request.TargetQuantity;
            if (request.ContainerOutput is { } outItem)
                return ctx.GetUsableItemCount(outItem) >= Math.Max(1, request.ContainerOutputQuantity);
            if (request.TargetItem is { } item && request.TargetQuantity > 0)
                return ctx.GetUsableItemCount(item) >= request.TargetQuantity;
            return false;
        }

        private static bool HasOpenLedgerRequest(Item? item) =>
            item != null && _ledger.Requests.Any(req => req.Output == item);

        private static bool ReconcileHelperJobs(AutoContext ctx, string? focusSkillId,
            Dictionary<string, FocusSupplyRequest> overrides, int settingsKey, DateTime now)
        {
            var cache = ctx.Cache;
            int beforeCompleted = cache.CompletedJobs.Count;
            var hadJob = cache.HelperJobs.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            TrackHelperJobs(ctx, overrides, settingsKey, now);
            bool unassignedAfterDrop = false;
            foreach (var (helperId, job) in cache.HelperJobs.ToArray())
            {
                Item goalItem = job.Request.ContainerOutput ?? job.Item;
                if (IsRequestSatisfied(ctx, job.Request) || !HasOpenLedgerRequest(goalItem))
                {
                    cache.HelperJobs.Remove(helperId);
                    if (overrides.TryGetValue(helperId, out var cur) && JobKey(helperId, cur) == job.Key)
                    {
                        overrides.Remove(helperId);
                        unassignedAfterDrop = true;
                    }
                }
            }
            if (cache.CompletedJobs.Count > beforeCompleted)
                unassignedAfterDrop = true;
            foreach (string id in hadJob)
                if (!cache.HelperJobs.ContainsKey(id) && !overrides.ContainsKey(id))
                    unassignedAfterDrop = true;
            return unassignedAfterDrop && _ledger.Requests.Count > 0;
        }

        private static void PruneFulfilledHolds(AutoContext ctx, StaticGameCache cache,
            Dictionary<string, FocusSupplyRequest> overrides)
        {
            foreach (var (helperId, req) in overrides.ToArray())
            {
                bool keepUnreadyHunt = !req.Ready && req.Source?.Payload is ActiveHuntingAnimal;
                if (!cache.HelperWatchdog.Allows(helperId, req, ModClock.UtcNow) || IsRequestSatisfied(ctx, req)
                    || (req.TargetItem != null && cache.CompletedJobs.ContainsKey(JobKey(helperId, req)))
                    || (!keepUnreadyHunt && req.TargetItem != null && req.BufferFor == null && !HasOpenLedgerRequest(req.ContainerOutput ?? req.TargetItem)))
                {
                    overrides.Remove(helperId);
                    cache.HelperHoldUntil.Remove(helperId);
                }
            }
        }

        // A previous ready job can be revived by the batch/hold logic after its current recipe became blocked.
        // Release only non-quest crafting assignments with explicit current evidence of missing materials.
        // The ledger still carries their requests and the dependency queue can report the blocker.
        private static void ReleaseBlockedCraftHolds(AutoContext ctx, StaticGameCache cache,
            Dictionary<string, FocusSupplyRequest> overrides, DateTime now)
        {
            bool changed = false;
            foreach (var (worker, req) in overrides.ToArray())
            {
                if (req.IsQuestWork || req.Source?.Payload is not IActiveCraftingRecipe) continue;
                bool blockedNow = req.IsBlockedCraft || _ledger.Requests.Any(pull =>
                    pull.Output == (req.ContainerOutput ?? req.TargetItem) && pull.Candidates.Any(c =>
                        c.Entry.SkillEntityId == worker && c.Request.Source == req.Source &&
                        c.Request.ForSkillId == req.ForSkillId && c.Request.Objective == req.Objective
                        && c.Request.IsBlockedCraft)
                    && !pull.Candidates.Any(c => c.Entry.SkillEntityId == worker &&
                        c.Request.Source == req.Source && c.Request.ForSkillId == req.ForSkillId &&
                        c.Request.Objective == req.Objective && c.Request.Ready));
                if (!blockedNow) continue;
                overrides.Remove(worker);
                cache.HelperJobs.Remove(worker);
                cache.HelperHoldUntil.Remove(worker);
                changed = true;
            }
            if (changed && !ctx.ReadOnly) SyncPersistedHelperJobs(cache, now, forceSave: false);
        }

        internal static readonly TimeSpan JobHoldLimit = TimeSpan.FromMinutes(3);
        internal static readonly TimeSpan CompletedJobRest = TimeSpan.FromMinutes(1);

        private static string JobKey(string helperId, FocusSupplyRequest request) =>
            $"{helperId}|{request.ForSkillId}|{request.Objective}|{request.TargetItem?.Id}|{request.GearProjectItem?.Id}";

        /// <summary>
        /// Helper jobs are batches to produce, not bank levels to reach. A job starts with the shortfall at that moment,
        /// counts what the helper actually produces for it (native item-added events), and finishes at the batch size or
        /// as soon as usable bank stock satisfies the target. A finished job rests a minute so the helper can move on.
        /// </summary>
        internal static void TrackHelperJobs(AutoContext ctx, Dictionary<string, FocusSupplyRequest> overrides, int settingsKey, DateTime now)
        {
            var cache = ctx.Cache;
            var settings = AutomationConfigStore.Settings;
            bool initialLoad = cache.LastFocusSettingsKey == int.MinValue;
            if (!initialLoad && settingsKey != cache.LastFocusSettingsKey)
            {
                cache.HelperJobs.Clear();
                cache.CompletedJobs.Clear();
                settings.ActiveHelperJobs.Clear();
            }
            foreach (string rested in cache.CompletedJobs.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray())
                cache.CompletedJobs.Remove(rested);

            foreach (var (helperId, job) in cache.HelperJobs.ToArray())
            {
                bool unreadyTrapHunt = job.Request.Source?.Payload is ActiveHuntingAnimal heldAnimal
                    && !CanTrackOrBuyTrap(ctx, heldAnimal);
                if (job.Request.IsBlockedCraft || !cache.HelperWatchdog.Allows(helperId, job.Request, now) || IsRequestSatisfied(ctx, job.Request) || unreadyTrapHunt)
                {
                    cache.HelperJobs.Remove(helperId);
                    cache.HelperHoldUntil.Remove(helperId);
                    if (overrides.TryGetValue(helperId, out var satisfied) && JobKey(helperId, satisfied) == job.Key)
                        overrides.Remove(helperId);
                    continue;
                }
                long delivered = cache.ProducedBy(helperId, job.Item) - job.Start;
                if (delivered >= job.Batch)
                {
                    // Skip the 1-minute cooldown on finite/feeder jobs that still have an active shortfall
                    // when no other eligible request wants this helper, avoiding idle gaps in multi-step chains.
                    bool keepFeederWarm = (job.Request.PullClass <= 1 || job.Request.BufferFor != null
                            || job.Request.Objective.StartsWith("Upgrade", StringComparison.Ordinal)
                            || job.Request.Objective.StartsWith("Upcoming", StringComparison.Ordinal))
                        && !HasCompetingHelperRequest(ctx, cache, helperId, job.Key, job.Request.ContainerOutput ?? job.Item, now);
                    if (!keepFeederWarm)
                        cache.CompletedJobs[job.Key] = now + CompletedJobRest;
                    cache.HelperJobs.Remove(helperId);
                    cache.HelperHoldUntil.Remove(helperId);
                    if (overrides.TryGetValue(helperId, out var current) && JobKey(helperId, current) == job.Key)
                        overrides.Remove(helperId);
                    continue;
                }
                TimeSpan holdLimit = JobHoldLimitFor(job);
                if (now - job.StartedUtc > holdLimit || !(_currentCanAssignSkill?.Invoke(helperId) ?? true))
                {
                    cache.HelperJobs.Remove(helperId);
                    continue;
                }
                if (overrides.TryGetValue(helperId, out var planned) && JobKey(helperId, planned) != job.Key
                    && ((planned.GearPriority || planned.PullClass < job.Request.PullClass) || !string.IsNullOrEmpty(planned.NextHelperJob)))
                {
                    // A higher-priority request or a queued sibling rotation (HelperSupplyQueue) switched this helper.
                    cache.HelperJobs.Remove(helperId);
                    continue;
                }
                if (planned == null || JobKey(helperId, planned) != job.Key)
                    overrides[helperId] = job.Request;
                else
                    cache.HelperJobs[helperId] = job with { Request = planned };
            }

            foreach (var (helperId, request) in overrides.ToArray())
            {
                if (!cache.HelperWatchdog.Allows(helperId, request, now))
                {
                    overrides.Remove(helperId);
                    cache.HelperHoldUntil.Remove(helperId);
                    continue;
                }
                if (request.IsBlockedCraft || request.IsQuestWork || request.TargetItem is not { } item || request.TargetQuantity <= 0) continue;
                if (IsRequestSatisfied(ctx, request))
                {
                    overrides.Remove(helperId);
                    cache.HelperHoldUntil.Remove(helperId);
                    continue;
                }
                string key = JobKey(helperId, request);
                if (!cache.HelperJobs.TryGetValue(helperId, out var job))
                {
                    if (cache.CompletedJobs.ContainsKey(key))
                    {
                        overrides.Remove(helperId);
                        continue;
                    }
                    // Restore in-flight helper job progress across restarts cleanly instead of resetting to 0.
                    if (settings.ActiveHelperJobs.TryGetValue(helperId, out var saved)
                        && saved != null
                        && string.Equals(saved.Key, key, StringComparison.Ordinal)
                        && string.Equals(saved.ItemId, item.Id, StringComparison.Ordinal)
                        && saved.Batch > 0)
                    {
                        if (saved.Delivered >= saved.Batch)
                        {
                            cache.CompletedJobs[key] = now + CompletedJobRest;
                            settings.ActiveHelperJobs.Remove(helperId);
                            overrides.Remove(helperId);
                            continue;
                        }
                        long resumed = Math.Clamp(saved.Delivered, 0, saved.Batch);
                        job = new HelperJob(key, item, cache.ProducedBy(helperId, item) - resumed, saved.Batch, now, request);
                        cache.HelperJobs[helperId] = job;
                    }
                    else
                    {
                        int currentStock = request.GearProjectItem is { } gp && gp != item
                            && AutoContext.IsEquipmentUpgradeTarget(gp)
                            && AutoContext.IsEquipmentUpgradeIngredient(item)
                            ? ctx.GetUpgradeEquipmentCount(item, gp)
                            : ctx.GetUsableItemCount(item);
                        int batch = Math.Max(1, request.TargetQuantity - currentStock);
                        job = new HelperJob(key, item, cache.ProducedBy(helperId, item), batch, now, request);
                        cache.HelperJobs[helperId] = job;
                    }
                }
                long done = Math.Clamp(cache.ProducedBy(helperId, item) - job.Start, 0, job.Batch);
                overrides[helperId] = request with { Batch = job.Batch, Delivered = done };
            }

            if (!ctx.ReadOnly)
                SyncPersistedHelperJobs(cache, now, forceSave: false);
        }

        internal static void FlushHelperJobs(StaticGameCache? cache)
        {
            if (cache == null) return;
            if (!AutomationConfigStore.AutomationRunning) return;
            SyncPersistedHelperJobs(cache, ModClock.UtcNow, forceSave: true);
        }

        internal static void SyncPersistedHelperJobs(StaticGameCache cache, DateTime now, bool forceSave)
        {
            var settings = AutomationConfigStore.Settings;
            var persisted = settings.ActiveHelperJobs;
            bool membershipChanged = persisted.Count != cache.HelperJobs.Count;
            if (!membershipChanged)
            {
                foreach (var kv in cache.HelperJobs)
                {
                    if (!persisted.TryGetValue(kv.Key, out var ex) || ex.Key != kv.Value.Key)
                    {
                        membershipChanged = true;
                        break;
                    }
                }
            }
            if (!forceSave && !membershipChanged && (now - cache.LastHelperPersistUtc).TotalSeconds < 60.0)
                return;

            persisted.Clear();
            foreach (var (helperId, job) in cache.HelperJobs.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                long done = Math.Clamp(cache.ProducedBy(helperId, job.Item) - job.Start, 0, job.Batch);
                persisted[helperId] = new PersistedHelperJob
                {
                    HelperId = helperId,
                    Key = job.Key,
                    ItemId = job.Item.Id,
                    Batch = job.Batch,
                    Delivered = done
                };
            }

            string sig = string.Join(";", persisted.Values.Select(p => $"{p.HelperId}:{p.Key}:{p.Delivered}/{p.Batch}"));
            if (!forceSave && !membershipChanged && sig == cache.LastHelperPersistSig)
                return;

            cache.LastHelperPersistUtc = now;
            cache.LastHelperPersistSig = sig;
            if (AutomationConfigStore.AutomationRunning && !AutomationConfigStore.DeferAutoOverwrite)
                AutomationConfigStore.Save();
        }

        private static string PlanQuestItems(AutoContext ctx,
            ActiveQuest quest,
            ActiveQuestTask? task,
            Dictionary<string, FocusSupplyRequest> overrides,
            bool prepareQuest = true)
        {
            string name = quest.DisplayName?.Text ?? quest.Data.Id;
            if (task?.Costs is { } reserveCosts)
            {
                foreach (var group in reserveCosts.Items.GroupBy(cost => cost.Item))
                    ctx.Cache.ReservedFocusItems[group.Key] = (int)Math.Min(int.MaxValue, group.Sum(cost => (long)cost.Quantity));
                ctx.Cache.PlannedUpgradeGold = AutomationBudget.GoldCost(reserveCosts.Currencies);
            }
            // Gain goals track acquisitions, not a total bank balance. Keep the whole
            // quest quantity protected until the task changes, even after partial progress.
            if (task != null)
                foreach (var gain in task.ActiveGoals.OfType<ActiveGainItemGoal>())
                    if (gain.Goal?.Item is { } item)
                        ctx.Cache.ReservedFocusItems[item] = Math.Max(ctx.Cache.ReservedFocusItems.GetValueOrDefault(item),
                            (int)Math.Clamp(Math.Ceiling(gain.MaxProgress), 0, int.MaxValue));
            if (!prepareQuest || task == null) return name;

            if (PlanQuestCombat(ctx, name, task, overrides) is { } combatSummary) return combatSummary;
            if (PlanQuestSkillGoal(ctx, name, task, overrides) is { } skillSummary) return skillSummary;
            if (task.Costs is not { } costs || task.CostsMet) return name;

            using var budget = AutomationBudget.Enter("MelvorBase:Quests", ctx.Cache.PlannedUpgradeGold);
            foreach (var cost in costs.Items.GroupBy(c => c.Item))
            {
                int quantity = (int)Math.Min(int.MaxValue, cost.Sum(c => (long)c.Quantity));
                if (ctx.GetUsableItemCount(cost.Key) >= quantity && !ctx.IsBankItemLocked(cost.Key)) continue;
                ResolveItemSupply(ctx, "", name, cost.Key, quantity, new HashSet<Item>(), overrides, 0,
                    skipCombatSources: true, objective: "Quest turn-in", allowPurchases: false, allowGrainMill: false);
            }
            return $"{name}  ·  Review turn-in in Journal";
        }

        private static string? ResolveQuestCombatSkill(CombatGoalSpec spec, IReadOnlyList<string> enabledCombatIds,
            string? chosenTrainingId, string? focusSkillId)
        {
            if (spec.PlayerStyle is { } style)
            {
                if (style.UsesSpells) return "MelvorBase:Magic";
                if (style.LocalId.Equals("Ranged", StringComparison.OrdinalIgnoreCase)) return "MelvorBase:Ranged";
                return ResolveMeleeSkillForStance(spec.PlayerStance)
                    ?? (chosenTrainingId is "MelvorBase:Attack" or "MelvorBase:Strength" or "MelvorBase:Defence"
                        ? chosenTrainingId : "MelvorBase:Attack");
            }
            if (spec.PlayerStance is { } stance)
            {
                if (stance.CombatStyle?.UsesSpells == true) return "MelvorBase:Magic";
                if (stance.CombatStyle?.LocalId.Equals("Ranged", StringComparison.OrdinalIgnoreCase) == true) return "MelvorBase:Ranged";
                if (ResolveMeleeSkillForStance(stance) is { } meleeSkill) return meleeSkill;
            }
            if (spec.RequiredSpell != null || spec.RequiredSpellBook != null || spec.RequiredImbuement != null)
                return "MelvorBase:Magic";
            return CombatFocusAutomation.SelectTrainingSkill(chosenTrainingId, focusSkillId, enabledCombatIds);
        }

        private static string? ResolveMeleeSkillForStance(AttackStance? stance)
        {
            if (stance == null) return null;
            foreach (var gain in stance.ExperienceGain)
            {
                string? lid = gain.Component?.Entity?.LocalId;
                if (lid is "Attack" or "Strength" or "Defence") return "MelvorBase:" + lid;
            }
            return null;
        }

        private static bool HasQuestCombatLoadoutReady(AutoContext ctx, CombatEntity combat, string skillLocalId)
        {
            if (skillLocalId.Equals("Ranged", StringComparison.OrdinalIgnoreCase))
            {
                bool HasWeaponAndAmmo(WeaponCapability wCap)
                {
                    if (!CombatFocusAutomation.WeaponFitsStyle(wCap, "Ranged")) return false;
                    if (wCap.RequiredAmmoType == null) return true;
                    if (combat.Equipment.IsAmmoEquipped(wCap.RequiredAmmoType)) return true;
                    return ctx.Cache.AllEquipmentItems.Any(item => item.EqCap.AmmoType == wCap.RequiredAmmoType
                        && AutoContext.AreMet(item.EqCap.Requirements)
                        && ctx.AvailableEquipmentCount(item.Item, consumable: true) > 0);
                }
                if (combat.Equipment.CurrentWeapon.Weapon is { } cur && HasWeaponAndAmmo(cur)) return true;
                return ctx.Cache.AllEquipmentItems.Any(entry => entry.WepCap != null
                    && AutoContext.AreMet(entry.EqCap.Requirements)
                    && ctx.AvailableEquipmentCount(entry.Item) > 0
                    && HasWeaponAndAmmo(entry.WepCap));
            }
            if (skillLocalId.Equals("Magic", StringComparison.OrdinalIgnoreCase))
            {
                bool hasSpell = combat.MagicSpells?.ActiveSpells.Values.Any(s => s.IsAvailable) == true;
                return hasSpell;
            }
            return true;
        }

        /// <summary>The enemy and count still to defeat for one of a quest task's combat goals ("defeat N of X").</summary>
        internal static (Enemy? Enemy, int Remaining) QuestCombatTarget(IActiveGoal goal)
        {
            if (goal == null || goal.IsComplete) return (null, 0);
            Enemy? enemy = goal switch
            {
                ActiveKillEnemyGoal kill => kill.Goal?.Enemy,
                ActiveKillEnemyTimeGoal timed => timed.Goal?.Enemy,
                ActiveDamageEnemyGoal damage => damage.Goal?.Enemy,
                _ => null
            };
            int remaining = (int)Math.Clamp(Math.Ceiling(goal.MaxProgress - goal.CurrentProgress), 1, int.MaxValue);
            return (enemy, enemy == null ? 0 : remaining);
        }

        /// <summary>
        /// quest combat objectives inspect required combat style/stance (e.g. Pointy Preparation -> Ranged),
        /// prepare missing essential weapons/ammo via helpers first, then temporarily switch combat to that unlocked skill.
        /// </summary>
        private static string? PlanQuestCombat(AutoContext ctx, string questName,
            ActiveQuestTask task, Dictionary<string, FocusSupplyRequest> overrides)
        {
            if (ctx.Combat is not { } combat) return null;
            var spec = CombatFocusAutomation.ExtractCombatGoalSpec(combat, task);
            foreach (var goal in task.ActiveGoals)
            {
                var (enemy, remaining) = QuestCombatTarget(goal);
                if (enemy == null) continue;
                string enemyName = enemy.DisplayName?.Text ?? enemy.LocalId;
                var settings = AutomationConfigStore.Settings;
                var enabledCombatIds = ctx.Cache.SkillEntities
                    .Where(entity => CombatIds.Contains(entity.LocalId) && entity.LocalId != "Hitpoints"
                        && AutomationConfigStore.IsSkillEnabled(entity.Id) && ctx.IsEntityUnlocked(entity))
                    .Select(entity => entity.Id)
                    .ToArray();
                string? combatId = ResolveQuestCombatSkill(spec, enabledCombatIds, settings.CombatTrainingSkillId, settings.FocusSkillId);
                combatId ??= ctx.Cache.SkillEntities.FirstOrDefault(entity =>
                    CombatFocusAutomation.IsPrimaryCombatSkill(entity.Id) && ctx.IsEntityUnlocked(entity))?.Id;
                if (combatId == null)
                    return $"{questName}  ·  Defeat {enemyName} · unlock a combat skill";
                if (!ctx.Cache.SkillById.TryGetValue(combatId, out var combatEnt) || !ctx.IsEntityUnlocked(combatEnt))
                    return $"{questName}  ·  Unlock {combatEnt?.DisplayName?.Text ?? combatId.Split(':')[^1]} for quest step";
                bool loadoutReady = HasQuestCombatLoadoutReady(ctx, combat, combatEnt.LocalId);
                if (!loadoutReady)
                {
                    PlanEssentialWeapon(ctx, combatEnt, overrides, "Quest gear");
                    var ammoProfile = CombatFocusAutomation.BuildProfile(ctx, combat, combatEnt.LocalId,
                        (combatEnt as ILeveledEntity<ExperienceComponent>)?.Experience,
                        spec.PlayerStance, spec.PlayerStyle, spec, enemy, null);
                    ctx.Cache.CombatPreparationProfile = ammoProfile;
                    CombatFocusAutomation.CollectCombatFocusDemands(ctx, combatEnt, prayerEnabled: false,
                        (item, qty) => ResolveItemSupply(ctx, combatEnt.Id, questName, item, qty + ctx.ReservedItemCount(item),
                            new HashSet<Item>(), overrides, 0, skipCombatSources: true, objective: "Quest step", allowPurchases: true),
                        (_, _, _) => { }, includeSupport: true, includeUpgrades: false, applyUpgrades: !ctx.ReadOnly);
                    overrides[combatId] = new FocusSupplyRequest
                    {
                        ForSkillName = questName,
                        Objective = "Quest step",
                        TargetEnemy = enemy,
                        TargetQuantity = remaining,
                        RequiredCombatStyle = spec.PlayerStyle,
                        RequiredAttackStance = spec.PlayerStance,
                        QuestCombatGoal = spec,
                        Ready = false
                    };
                    return $"{questName}  ·  Preparing {combatEnt.LocalId} gear for {enemyName}";
                }

                if (!SkillAutomationHandlers.IsEnemySafeForFocus(ctx, combat, enemy))
                    return $"{questName}  ·  Defeat {enemyName} · not safe to fight yet";
                overrides[combatId] = new FocusSupplyRequest
                {
                    ForSkillName = questName,
                    Objective = "Quest step",
                    TargetEnemy = enemy,
                    TargetQuantity = remaining,
                    RequiredCombatStyle = spec.PlayerStyle,
                    RequiredAttackStance = spec.PlayerStance,
                    QuestCombatGoal = spec,
                    Ready = true
                };
                string styleNote = spec.PlayerStyle != null ? $" ({combatEnt.LocalId})" : "";
                return $"{questName}  ·  Defeat {enemyName} ×{remaining:N0}{styleNote}";
            }
            return null;
        }

        internal static int QuestGainStockTarget(int ownedUsable, int remaining) =>
            (int)Math.Min(int.MaxValue, (long)Math.Max(0, ownedUsable) + Math.Max(0, remaining));

        private static string? PlanQuestSkillGoal(AutoContext ctx, string questName,
            ActiveQuestTask task, Dictionary<string, FocusSupplyRequest> overrides)
        {
            string? firstSummary = null;
            var questAuthCtx = ctx.WithAuthorization(allowRecipeInputSpend: true);
            foreach (var goal in task.ActiveGoals)
            {
                if (goal == null || goal.IsComplete) continue;
                int remaining = (int)Math.Clamp(Math.Ceiling(goal.MaxProgress - goal.CurrentProgress), 1, int.MaxValue);
                void RecordSummary(string text) => firstSummary ??= text;
                void Post(string skillId, string actionName, Item? targetItem = null, string? recipeId = null,
                    SupplySourceEntry? src = null, RecipeIngredients? ingredients = null)
                {
                    bool eligible = _currentCanAssignSkill?.Invoke(skillId) ?? false;
                    if (!ctx.Cache.SkillById.TryGetValue(skillId, out var entity) || !ctx.IsEntityUnlocked(entity) || !eligible)
                        return;
                    bool ready = ingredients == null || questAuthCtx.CanAfford(ingredients);
                    if (ingredients != null)
                    {
                        foreach (var cost in ingredients.Items.GroupBy(c => c.Item))
                        {
                            int need = (int)Math.Min(int.MaxValue, cost.Sum(c => (long)c.Quantity) * remaining);
                            RecordRecipeReserve(ctx, skillId, cost.Key, need, additive: true, consumerItem: targetItem, allowQuestOverride: true);
                            if (questAuthCtx.GetSpendableItemCount(cost.Key) < need)
                            {
                                // Resolve missing inputs BEFORE posting an unready craft onto skillId so self-produced
                                // prerequisites (e.g. Smithing -> IronBar -> Mining -> IronOre) are not blocked.
                                ResolveItemSupply(ctx, ready ? skillId : "", questName, cost.Key,
                                    (int)Math.Min(int.MaxValue, (long)need + ctx.ReservedItemCount(cost.Key)),
                                    new HashSet<Item>(), overrides, 0, skipCombatSources: true, objective: "Quest step",
                                    allowPurchases: false, allowGrainMill: false);
                            }
                        }
                        ready = questAuthCtx.CanAfford(ingredients);
                    }
                    if (overrides.TryGetValue(skillId, out var existing) && (existing.Ready || !ready))
                        return;
                    overrides[skillId] = new FocusSupplyRequest
                    {
                        ForSkillName = questName,
                        Objective = "Quest step",
                        ActionName = actionName,
                        TargetItem = targetItem,
                        PreferredRecipeId = recipeId,
                        TargetQuantity = remaining,
                        Source = src,
                        Ready = ready
                    };
                }

                switch (goal)
                {
                    case ActiveCutTreeGoal cut when cut.Goal?.Recipe is { } cutRec && ctx.Cache.Woodcutting != null:
                        Post(ctx.Cache.Woodcutting.Id, cutRec.DisplayName?.Text ?? cutRec.LocalId, cutRec.Product?.Item, cutRec.Id);
                        RecordSummary($"{questName}  ·  {cutRec.DisplayName?.Text ?? cutRec.LocalId}");
                        break;
                    case ActiveMineRockGoal mine when mine.Goal?.Recipe is { } mineRec && ctx.Cache.Mining != null:
                        Post(ctx.Cache.Mining.Id, mineRec.DisplayName?.Text ?? mineRec.LocalId, mineRec.Product?.Item, mineRec.Id);
                        RecordSummary($"{questName}  ·  {mineRec.DisplayName?.Text ?? mineRec.LocalId}");
                        break;
                    case ActiveFishRecipeGoal fish when fish.Goal?.Recipe is { } fishRec && ctx.Cache.Fishing != null:
                        Post(ctx.Cache.Fishing.Id, fishRec.DisplayName?.Text ?? fishRec.LocalId,
                            fishRec.RandomProducts?.Items.FirstOrDefault()?.Item, fishRec.Id);
                        RecordSummary($"{questName}  ·  {fishRec.DisplayName?.Text ?? fishRec.LocalId}");
                        break;
                    case { } maybeBurn when maybeBurn.GetType().GetProperty("Goal")?.GetValue(maybeBurn) is BurnRecipeGoal { Recipe: { } burnRec } && ctx.Cache.Firemaking != null:
                        Post(ctx.Cache.Firemaking.Id, burnRec.DisplayName?.Text ?? burnRec.LocalId,
                            burnRec.Products?.FirstOrDefault()?.Item, burnRec.Id, ingredients: burnRec.Ingredients);
                        RecordSummary($"{questName}  ·  {burnRec.DisplayName?.Text ?? burnRec.LocalId}");
                        break;
                    case ActiveCookRecipeGoal cook when cook.Goal?.Recipe is { } cookRec && ctx.Cache.Cooking != null:
                        Post(ctx.Cache.Cooking.Id, cookRec.DisplayName?.Text ?? cookRec.LocalId,
                            cookRec.Products?.FirstOrDefault()?.Item, cookRec.Id, ingredients: cookRec.Ingredients);
                        RecordSummary($"{questName}  ·  {cookRec.DisplayName?.Text ?? cookRec.LocalId}");
                        break;
                    case ActivePickpocketTargetGoal thiev when thiev.Goal?.Target is { } thRec && ctx.Cache.Thieving != null:
                        Post(ctx.Cache.Thieving.Id, thRec.DisplayName?.Text ?? thRec.LocalId, recipeId: thRec.Id);
                        RecordSummary($"{questName}  ·  {thRec.DisplayName?.Text ?? thRec.LocalId}");
                        break;
                    case ActiveTrapAnimalGoal hunt when hunt.Goal?.Animal is { } huntAnimal && ctx.Cache.Hunting != null:
                        if (ctx.IsEntityUnlocked(ctx.Cache.Hunting) && (_currentCanAssignSkill?.Invoke(ctx.Cache.Hunting.Id) ?? false)
                            && (!overrides.TryGetValue(ctx.Cache.Hunting.Id, out var prevHunt) || !prevHunt.Ready))
                        {
                            overrides[ctx.Cache.Hunting.Id] = new FocusSupplyRequest
                            {
                                ForSkillName = questName,
                                Objective = "Quest step",
                                TargetHuntingAnimal = huntAnimal,
                                PreferredRecipeId = huntAnimal.Id,
                                TargetQuantity = remaining,
                                Ready = true
                            };
                        }
                        RecordSummary($"{questName}  ·  {huntAnimal.DisplayName?.Text ?? huntAnimal.LocalId}");
                        break;
                    case ActiveCreateRecipeGoal craft when craft.Goal?.Recipe is { } artRec:
                        foreach (var (skillId, recipes) in ctx.Cache.CraftRecipesBySkill)
                        {
                            var match = recipes.Values.FirstOrDefault(src => src.Payload is ActiveArtisanRecipe ar && ar.Recipe == artRec);
                            if (match == null) continue;
                            Post(skillId, artRec.DisplayName?.Text ?? artRec.LocalId,
                                artRec.Products?.FirstOrDefault()?.Item, artRec.Id, match, artRec.Ingredients);
                            RecordSummary($"{questName}  ·  {artRec.DisplayName?.Text ?? artRec.LocalId}");
                            break;
                        }
                        break;
                    case ActiveGainItemGoal gain when gain.Goal?.Item is { } gainItem:
                        int needQty = QuestGainStockTarget(ctx.GetUsableItemCount(gainItem), remaining);
                        ResolveItemSupply(ctx, "", questName, gainItem, needQty, new HashSet<Item>(), overrides, 0,
                            skipCombatSources: true, objective: "Quest step", allowPurchases: false, allowGrainMill: false);
                        RecordSummary($"{questName}  ·  {gainItem.DisplayName?.Singular ?? gainItem.LocalId} ×{remaining:N0}");
                        break;
                }
            }
            return firstSummary;
        }

        private static string FormatOverrideTargetName(FocusSupplyRequest req)
        {
            if (req.TargetCurrency != null)
                return req.TargetCurrency.LocalId;
            if (req.TargetItem != null)
            {
                string name = req.TargetItem.DisplayName?.Singular ?? req.TargetItem.LocalId;
                return req.GearProjectItem is { } final && final != req.TargetItem
                    ? name + " (for " + (final.DisplayName?.Singular ?? final.LocalId) + ")" : name;
            }
            if (req.TargetHuntingAnimal != null)
                return $"Hunt {req.TargetHuntingAnimal.DisplayName?.Text ?? req.TargetHuntingAnimal.LocalId}";
            if (req.TargetEnemy != null)
                return $"Defeat {req.TargetEnemy.DisplayName?.Text ?? req.TargetEnemy.LocalId}";
            if (req.TrainBestXpForLevel > 0)
                return $"Lv {req.TrainBestXpForLevel}";
            return "Assist";
        }

        private static void BuildPlanCore(
            AutoContext ctx,
            string? focusSkillId,
            bool focusShopUpgrades,
            Func<string, bool> isSkillEnabled,
            GameEntity? training,
            bool gearProjects,
            out string focusSummary,
            Dictionary<string, FocusSupplyRequest> overrides,
            out long shopGoldNeeded,
            out string shopTargetName)
        {
            shopGoldNeeded = 0;
            shopTargetName = "";
            var cache = ctx.Cache;
            var settings = AutomationConfigStore.Settings;
            cache.CurrentFocusWork = null;
            cache.SelectedFocusTask = null;
            cache.PlannedUpgradeGold = 0;
            cache.ReservedFocusItems.Clear();
            cache.OpenableStockToHold.Clear();
            cache.FocusOwnTargets.Clear();
            cache.FocusOwnPriorityTargets.Clear();
            cache.FocusOwnUpcomingTargets.Clear();
            cache.FocusOwnSkillId = null;
            cache.BlockedFocusUpgrades.Clear();
            GameEntity? skill = focusSkillId != null ? cache.SkillById.GetValueOrDefault(focusSkillId) : null;

            if (skill != null && !ctx.IsEntityUnlocked(skill))
            {
                var unlock = new Dictionary<string, FocusSupplyRequest>(StringComparer.OrdinalIgnoreCase);
                ResolveLockedSkillFocus(ctx, skill, unlock, new HashSet<string>(StringComparer.OrdinalIgnoreCase), out var requirements);
                foreach (var (id, request) in unlock)
                    overrides.TryAdd(id, request with { ForSkillName = skill.DisplayName?.Text ?? skill.LocalId, Objective = "Skill unlock" });
                focusSummary = "Unlock " + (skill.DisplayName?.Text ?? skill.LocalId) +
                    (requirements.Count == 0 ? "" : " · " + string.Join(", ", requirements.Take(4)));
                return;
            }

            string skillName = skill?.DisplayName?.Text ?? skill?.LocalId ?? "Shop";
            bool combat = skill != null && CombatIds.Contains(skill.LocalId) && isSkillEnabled(skill.Id);
            List<ShopPurchase>? unreachableUpgrades = skill != null ? new List<ShopPurchase>() : null;
            ShopFocusPlan? upgrade = focusShopUpgrades || (skill != null && ctx.AutoPrepare)
                ? FindShopUpgradeCandidates(ctx, skill, isSkillEnabled, unreachableUpgrades).FirstOrDefault() : null;
            if (skill != null && unreachableUpgrades is { Count: > 0 })
                RecordBlockedFocusUpgrades(ctx, skill, unreachableUpgrades);

            if (skill == null)
            {
                focusSummary = upgrade == null ? "No skill focused" : PlanShopUpgrade(ctx, upgrade, overrides, out shopGoldNeeded, out shopTargetName, allowHelpers: false);
                return;
            }

            List<(Item Item, int TargetQty)> taskDemands = new();
            Dictionary<Item, List<Item>>? taskConsumers = null;
            ActiveMasteryGuildTask? task = null;
            bool hasTask = false;
            if (!AutomationConfigStore.HasManualTarget(skill.Id))
            {
                taskDemands = CollectFocusDemands(ctx, skill, out task, out hasTask, out taskConsumers);
                // No open mastery task: send helpers after the requirements of the next locked mastery category.
                if (!hasTask) ResolveMasteryCategoryUnlocks(ctx, skill, overrides);
            }

            string taskName = task == null ? "Tasks, goals, and mastery"
                : "Mastery · " + TaskObjective(task);
            bool availableTask = hasTask && (taskDemands.Count == 0
                || taskDemands.Any(demand => ctx.GetUsableItemCount(demand.Item) >= demand.TargetQty
                    || HasProducer(ctx, skill.Id, demand.Item, nonCombatOnly: false)));
            // Combat tasks use the existing combat profile selector and its danger checks.
            if (combat && hasTask) availableTask = true;

            var gearDemands = new List<(Item Item, int Qty)>();
            if (gearProjects && training == skill)
            {
                using var combatScope = AutomationBudget.Enter(skill.Id, cache.PlannedUpgradeGold);
                CombatFocusAutomation.CollectCombatFocusDemands(ctx, skill, isSkillEnabled("MelvorBase:Prayer"),
                    (item, quantity) => gearDemands.Add((item, quantity)), (_, _, _) => { },
                    includeSupport: false, includeUpgrades: true, applyUpgrades: false);
            }

            // A meaningful equipment improvement is an upgrade even when it has no shop entry.
            var expansion = ctx.AutoPrepare ? InspectPassiveExpansion(ctx, skill) : (false, false);
            bool hasUpgrade = upgrade != null || gearDemands.Count > 0 || expansion.Item1;
            bool runnableUpgrade = upgrade?.CanProgress == true || gearDemands.Count > 0 || expansion.Item2;
            FocusWork work = FocusPolicy.Choose(settings.FocusOrder, hasUpgrade, runnableUpgrade, hasTask, availableTask);
            cache.CurrentFocusWork = work;
            bool waitingOnPreferredUpgrade = settings.FocusOrder == FocusOrder.PreferUpgrades && work == FocusWork.Tasks && upgrade != null;
            string? heldSummary = waitingOnPreferredUpgrade
                ? PlanShopUpgrade(ctx, upgrade!, overrides, out shopGoldNeeded, out shopTargetName)
                : null;

            if (combat && ctx.AutoPrepare && (training == skill || skill.LocalId is "Prayer" or "Slayer"))
                PlanCombatSupplies(ctx, skill, isSkillEnabled("MelvorBase:Prayer"), overrides,
                    includeSupport: true, includeGear: gearProjects && training == skill && work == FocusWork.Upgrades);

            if (work == FocusWork.Upgrades && hasUpgrade)
            {
                if (gearDemands.Count > 0)
                {
                    focusSummary = $"{skillName} · Gear upgrades";
                    return;
                }
                if (upgrade == null)
                {
                    focusSummary = $"{skillName} · {(expansion.Item2 ? "Passive expansion" : "Expansion waiting for supplies or GP")}";
                    return;
                }
                focusSummary = PlanShopUpgrade(ctx, upgrade, overrides, out shopGoldNeeded, out shopTargetName);
                return;
            }

            if (!combat)
            {
                cache.SelectedFocusTask = task;
                var visited = new HashSet<Item>();
                using var taskBudget = AutomationBudget.Enter(skill.Id, cache.PlannedUpgradeGold);
                foreach (var (item, quantity) in taskDemands)
                {
                    bool opening = task is { TriggerGoalMet: false } && task.Task.TriggerGoal is ItemsOpenedTrigger trigger
                        && trigger.Item == item;
                    if (opening && task!.Task.TriggerGoal is ItemsOpenedTrigger batch && ctx.TryOpenMasteryBatch(batch))
                    {
                        cache.LastOpenableBankSig = int.MinValue;
                        continue;
                    }
                    List<Item>? consumers = null;
                    taskConsumers?.TryGetValue(item, out consumers);
                    ResolveItemSupplyCore(ctx, skill.Id, skillName, item, quantity, visited, overrides, 0,
                        objective: opening ? "Mastery opening" : taskName, openAsBatch: opening, reservedSkills: null,
                        consumerItems: consumers);
                }
            }
            focusSummary = $"{skillName} · {(task != null ? taskName : taskDemands.Count > 0 ? "Training supplies" : "Training")}";
            if (heldSummary != null) focusSummary = $"{heldSummary}\n{focusSummary}";
        }

        private static (bool Pending, bool Runnable) InspectPassiveExpansion(AutoContext ctx, GameEntity skill)
        {
            var settings = AutomationConfigStore.Settings;
            long reserve = AutomationBudget.AddReserve(ctx.ReservedUpgradeGold,
                AutomationBudget.AddReserve(Math.Max(ctx.Cache.PlannedUpgradeGold, ctx.Cache.ActiveQuestGold), ctx.Cache.BankSpaceGoldNeeded));
            using var budget = AutomationBudget.Enter(skill.Id, reserve, skillUpgrade: true);
            bool pending = false;
            bool runnable = false;
            void Offer(RecipeIngredients? price, Func<RecipeIngredients, InventoryWalletTransaction> transaction)
            {
                if (price == null) return;
                pending = true;
                runnable |= ctx.ReadOnly ? ctx.CanAfford(price) : ctx.CanPayTransaction(transaction(price));
            }
            if (skill is FarmingEntity farm && settings.Farming?.BuyPlots == true)
            {
                foreach (var category in farm.Passive.ActiveCategories.Values)
                {
                    if (!AutoContext.AreMet(category.Data.Requirements) || !AutoContext.AreMet(category.Data.DisplayRequirements)) continue;
                    foreach (var plot in category.Plots)
                        if (!plot.IsPurchased && AutoContext.AreMet(plot.Plot.Requirements) && AutoContext.AreMet(plot.Plot.DisplayRequirements))
                            Offer(plot.Plot.Costs, farm.Passive.GetCostsTransaction);
                }
            }
            if (skill is RanchingEntity ranch && settings.Ranching is { } controls)
            {
                var passive = ranch.Passive;
                var sites = passive.ActiveLand.Values;
                bool hasStarterLand = sites.Any(site => site.IsPurchased);
                bool hasStarterEnclosure = sites.Any(site => site.ActiveEnclosure?.CurrentEnclosure != null);
                var requiredFeed = SkillAutomationHandlers.RanchFeedDemand(ranch, 1);
                bool stocked = requiredFeed.All(cost => !ctx.IsBankItemLocked(cost.Item) && ctx.GetUsableItemCount(cost.Item) >= cost.Quantity);
                foreach (var land in sites)
                {
                    if (!land.IsPurchased && controls.BuyLand && AutoContext.AreMet(land.Land.Requirements) && AutoContext.AreMet(land.Land.DisplayRequirements))
                    {
                        if (!hasStarterLand)
                        {
                            using var starterScope = AutomationBudget.EnterStarter(ranch.Id);
                            Offer(land.Land.Costs, passive.GetBuildCostsTransaction);
                        }
                        else if (CanPlanRanchOptionalInvestment(ctx, ranch, land.Land.Costs, controls)) Offer(land.Land.Costs, passive.GetBuildCostsTransaction);
                    }
                    if (!land.IsPurchased || !controls.UpgradeEnclosures) continue;
                    if (land.ActiveEnclosure?.CurrentEnclosure == null)
                    {
                        foreach (var type in land.DummyActiveEnclosures.Keys)
                            if (AutoContext.AreMet(type.Requirements) && AutoContext.AreMet(type.DisplayRequirements)
                                && AutoContext.AreMet(type.Category.Requirements) && AutoContext.AreMet(type.Category.DisplayRequirements)
                                && (!passive.FirstEnclosureCache.TryGetValue(type, out var first) || first == type))
                            {
                                if (!hasStarterEnclosure)
                                {
                                    using var starterScope = AutomationBudget.EnterStarter(ranch.Id);
                                    Offer(type.Costs, passive.GetBuildCostsTransaction);
                                }
                                else if (CanPlanRanchOptionalInvestment(ctx, ranch, type.Costs, controls)) Offer(type.Costs, passive.GetBuildCostsTransaction);
                            }
                        continue;
                    }
                    var pen = land.ActiveEnclosure;
                    var target = (int)Math.Ceiling(pen.CurrentEnclosure.AnimalLimit * Math.Clamp(controls.FillPercent, 0, 100) / 100.0);
                    if (pen.ActiveAnimals.Count >= Math.Max(1, target) && pen.NextEnclosure is { } next
                        && pen.IsUpgradeOfCurrent(next) && AutoContext.AreMet(next.Requirements) && AutoContext.AreMet(next.DisplayRequirements)
                        && AutoContext.AreMet(next.Category.Requirements) && AutoContext.AreMet(next.Category.DisplayRequirements)
                        && CanPlanRanchOptionalInvestment(ctx, ranch, next.Costs, controls))
                        Offer(next.Costs, passive.GetBuildCostsTransaction);
                    if (pen.ActiveAnimals.Count > 0)
                        foreach (var upgrade in passive.AvailableUpgrades)
                            if (!pen.ActiveUpgrades.Contains(upgrade) && AutoContext.AreMet(upgrade.Requirements) && AutoContext.AreMet(upgrade.DisplayRequirements)
                                && CanPlanRanchOptionalInvestment(ctx, ranch, upgrade.Costs, controls))
                                Offer(upgrade.Costs, passive.GetBuildCostsTransaction);
                }
                if (hasStarterEnclosure) runnable &= stocked;
            }
            return (pending, runnable);
        }

        private static bool CanPlanRanchOptionalInvestment(AutoContext ctx, RanchingEntity ranch, RecipeIngredients? price, RanchingControls policy) =>
            price != null && (policy.AllowGold || AutomationBudget.GoldCost(price.Currencies) == 0)
                && HasReachableSupply(ctx, ranch.Id, price, nonCombatOnly: true);

        internal static string TaskObjective(ActiveMasteryGuildTask task)
        {
            var target = AutoContext.ExtractTargetItem(task);
            if (task.Task.TriggerGoal is ItemsOpenedTrigger opening && opening.Item is { } item)
                return $"Open {Math.Max(1, opening.MinCount ?? 1):N0} {item.DisplayName?.GetPluralText(2) ?? item.LocalId}";
            if (target != null) return target.DisplayName?.Singular ?? target.LocalId;
            string name = task.Task.Goal?.GetType().Name ?? task.Task.ConditionGoal?.GetType().Name
                ?? task.Task.TriggerGoal?.GetType().Name ?? "Skill progress";
            return System.Text.RegularExpressions.Regex.Replace(name.Replace("Goal", ""), "(?<=[a-z])(?=[A-Z])", " ");
        }

        private static bool CanBuyShopPurchase(AutoContext ctx, ShopPurchase p) =>
            ctx.Shop?.Shop != null
            && AutoContext.AreMet(p.Requirements)
            && AutoContext.AreMet(p.DisplayRequirements)
            && (p.DefaultBuyLimit <= 0 || !ctx.Shop.Shop.IsPurchased(p))
            && ((p.Subcategory?.Category ?? p.Category) is not { } category
                || AutoContext.AreMet(category.Requirements) && AutoContext.AreMet(category.DisplayRequirements));

        private static bool IsGearDeferredByWorkers(AutoContext ctx, Item target, HashSet<string>? deferGearWorkers)
        {
            if (target == null || deferGearWorkers == null || deferGearWorkers.Count == 0) return false;
            if (ctx.Shop?.Shop?.PurchaseableItems.TryGetValue(target, out var purchases) == true
                && purchases.Any(p => CanBuyShopPurchase(ctx, p)))
                return false;
            if (ctx.Cache.ItemUpgradeByOutput.TryGetValue(target, out var upg)
                && AutoContext.AreMet(upg.Requirements) && AutoContext.AreMet(upg.DisplayRequirements))
                return false;
            if (!ctx.Cache.ProducersByItem.TryGetValue(target, out var sources) || sources.Count == 0)
                return false;
            var unlocked = sources.Where(src => !CombatFocusAutomation.CombatIdsSet.Contains(src.SkillEntityId)
                && !IsMiningSideDropUnavailable(src, target)
                && ctx.Cache.SkillById.TryGetValue(src.SkillEntityId, out var he) && ctx.IsEntityUnlocked(he)
                && IsSourceUnlockedAndSafe(ctx, src)).ToList();
            if (unlocked.Count == 0) return false;
            return unlocked.All(src => deferGearWorkers.Contains(src.SkillEntityId));
        }

        private static void PlanCombatSupplies(AutoContext ctx, GameEntity skill, bool prayerEnabled,
            Dictionary<string, FocusSupplyRequest> overrides, bool includeSupport, bool includeGear,
            bool includePrayerSupply = true, HashSet<string>? deferGearWorkers = null)
        {
            string skillName = skill.DisplayName?.Text ?? skill.LocalId;
            using var budget = AutomationBudget.Enter(skill.Id, ctx.Cache.PlannedUpgradeGold);
            var visited = new HashSet<Item>();
            void Plan(bool supplies, bool gear, string objective)
            {
                CombatFocusAutomation.CollectCombatFocusDemands(ctx, skill, prayerEnabled,
                    (item, quantity) =>
                    {
                        if (gear && IsGearDeferredByWorkers(ctx, item, deferGearWorkers))
                        {
                            if (!ctx.Cache.DeferredGearProjects.Any(d => d.Item == item))
                                ctx.Cache.DeferredGearProjects.Add((item, "Waiting for Focus worker to finish current upgrade"));
                            return;
                        }
                        if (gear && !ctx.Cache.ActiveGearProjects.Any(existing => existing.Item == item))
                            ctx.Cache.ActiveGearProjects.Add((item, quantity));
                        var previousGoal = _currentGearProjectItem;
                        _currentGearProjectItem = gear ? item : null;
                        try
                        {
                            ResolveItemSupply(ctx, skill.Id, skillName, item, quantity,
                                visited, overrides, 0, skipCombatSources: true, objective: objective);
                        }
                        finally { _currentGearProjectItem = previousGoal; }
                    },
                    (recipe, currency, buffer) =>
                    {
                        var fire = ctx.Cache.Firemaking;
                        if (fire == null || overrides.ContainsKey(fire.Id)) return;
                        var fmCosts = SkillAutomationHandlers.GetCraftingItemCosts(recipe).ToList();
                        bool fmReady = fmCosts.All(cost => !ctx.IsBankItemLocked(cost.Item) && ctx.GetSpendableItemCount(cost.Item) >= cost.Quantity)
                            && (recipe.Recipe.Ingredients?.Currencies.All(cost => cost.Currency.LocalId == "GoldPieces"
                                ? ctx.GetSpendableGold() >= cost.Quantity : ctx.GetCurrencyCount(cost.Currency) >= cost.Quantity) ?? true);
                        overrides[fire.Id] = new FocusSupplyRequest
                        {
                            ForSkillId = skill.Id, ForSkillName = skillName, Objective = "Prayer supply",
                            ActionName = recipe.Recipe.DisplayName?.Text ?? "", TargetCurrency = currency,
                            TargetQuantity = buffer, PreferredRecipeId = recipe.Recipe.Id, Ready = fmReady
                        };
                        long perBurn = Math.Max(1L, recipe.Recipe.CurrencyReward?.Quantity ?? 1L);
                        long missingCurrency = Math.Max(1L, (long)buffer - ctx.GetCurrencyCount(currency));
                        int burnCrafts = (int)Math.Clamp((missingCurrency + perBurn - 1) / perBurn, 1L, 24L);
                        foreach (var (ingredientItem, ingredientQty) in fmCosts)
                        {
                            int target = (int)Math.Min(int.MaxValue, (long)ingredientQty * burnCrafts + ctx.ReservedItemCount(ingredientItem));
                            ResolveItemSupply(ctx, fire.Id, skillName, ingredientItem, target,
                                visited, overrides, 0, skipCombatSources: true, objective: "Prayer fuel");
                        }
                    }, includeSupport: supplies, includeUpgrades: gear, applyUpgrades: !ctx.ReadOnly,
                        includePrayerSupply: includePrayerSupply);
            }
            if (includeSupport) Plan(true, false, "Combat supplies");
            if (includeGear)
            {
                // Gear was chosen on this combat skill: its one-off upgrades (one piece at a time) take the helpers
                // they need ahead of the focus, then those helpers go back to focus work. Without this, a focus that
                // needs the same skill (Smithing making 100 Steel Bars for an anvil) kept the gear from ever being made.
                var focusWork = overrides;
                overrides = new Dictionary<string, FocusSupplyRequest>(StringComparer.OrdinalIgnoreCase);
                visited.Clear();
                int previousClass = _ledger.Class;
                var eligibility = _currentCanAssignSkill;
                _ledger.Class = 0;
                _currentCanAssignSkill = id => (deferGearWorkers == null || !deferGearWorkers.Contains(id))
                    && ((eligibility?.Invoke(id) ?? true) || AutomationConfigStore.CanHelpGear(id));
                try { Plan(false, true, "Gear upgrades"); }
                finally
                {
                    _currentCanAssignSkill = eligibility;
                    _ledger.Class = previousClass;
                }
                foreach (var (helperId, request) in overrides)
                    focusWork[helperId] = request with { GearPriority = true };
                overrides = focusWork;
            }
        }

        /// <summary>Optional demand for the focused skill's actual potion slot, from native brew recipes.
        /// Uses the existing supply ledger so ingredient work cannot steal higher-priority focus assignments.</summary>
        private static string PlanFocusedPotions(AutoContext ctx, string? focusId, Func<string, bool> enabled,
            Dictionary<string, FocusSupplyRequest> overrides)
        {
            var cache = ctx.Cache;
            if (cache.FocusPotionOwner != focusId)
            {
                cache.FocusPotionOwner = focusId;
                cache.FocusPotionRefill = null;
            }
            if (focusId == null || !ctx.AutoPrepare || !enabled(focusId)
                || !cache.SkillById.TryGetValue(focusId, out var skill) || !ctx.IsEntityUnlocked(skill)
                || CombatIds.Contains(skill.LocalId) || skill.LocalId == "Herblore"
                || skill is not IToolbeltEntity owner || owner.Toolbelt == null)
            {
                cache.FocusPotionRefill = null;
                return "";
            }

            var controls = AutomationConfigStore.Controls(focusId);
            if (!controls.BrewFocusPotions || !controls.UsePotions || !controls.AutoLoadout)
            {
                cache.FocusPotionRefill = null;
                return "";
            }
            const string herbId = "MelvorBase:Herblore";
            if (!CanAssignCombatHelper(ctx, herbId) || !string.IsNullOrWhiteSpace(ctx.GetManualTarget(herbId))
                && !string.Equals(ctx.GetManualTarget(herbId), "AUTO", StringComparison.OrdinalIgnoreCase))
            {
                cache.FocusPotionRefill = null;
                return "Potions: Herblore unavailable or pinned";
            }

            var belt = owner.Toolbelt;
            string? mode = ctx.GetManualTarget(focusId);
            double actionValue = SkillAutomationHandlers.ActionOutputValue(SkillAutomationEngine.ActionFor(skill));
            var candidates = new List<(Item Item, double Score, int Held, int Bank)>();
            foreach (var slot in belt.Config.ToolbeltSlots)
            {
                if (slot.FitsType?.LocalId.EndsWith("Potion", StringComparison.OrdinalIgnoreCase) != true
                    || !AutoContext.AreMet(slot.UnlockRequirements)
                    || !belt.TryGetActiveSlot(slot, out var active) || active == null
                    || !cache.ToolbeltItemsBySlotType.TryGetValue(slot.FitsType, out var items)) continue;
                foreach (var (item, cap) in items)
                {
                    if (!SkillGearManager.IsConsumable(cap) || ctx.IsBankItemLocked(item)
                        || !AutoContext.AreMet(cap.Requirements)
                        || !cache.ProducersByItem.TryGetValue(item, out var sources)
                        || !SkillAutomationHandlers.ConsumableCostAcceptable(SkillAutomationHandlers.UnitValue(item), actionValue, mode))
                        continue;
                    double benefit = SkillGearManager.ScoreToolbeltItem(cache, belt, skill, item, cap, mode, ctx);
                    if (!(benefit > 0) || !double.IsFinite(benefit)) continue;
                    var recipes = sources.Where(src => src.SkillEntityId == herbId && src.Kind == SupplySourceKind.Herblore
                        && IsSourceUnlockedAndSafe(ctx, src) && src.Payload is IActiveCraftingRecipe cr
                        && HasReachableNonCombatSupply(ctx, focusId, SkillAutomationHandlers.GetCraftingItemCosts(cr))
                        && (src.Ingredients?.Currencies.All(cost => cost.Quantity <= (cost.Currency.LocalId == "GoldPieces"
                            ? ctx.GetSpendableGold() : ctx.GetCurrencyCount(cost.Currency))) ?? true)).ToArray();
                    if (recipes.Length == 0) continue;
                    double cost = recipes.Min(src => SkillAutomationHandlers.GetCraftingItemCosts((IActiveCraftingRecipe)src.Payload)
                        .Sum(x => SkillAutomationHandlers.UnitValue(x.Item) * x.Quantity) / Math.Max(1, src.Weight));
                    int held = active.Equipped?.Item == item ? Math.Max(0, active.Quantity) : 0;
                    int bank = ctx.GetSpendableItemCount(item);
                    // Prefer actual modifier benefit; cost is a bounded tie/efficiency penalty.
                    double score = benefit / (1 + Math.Log10(1 + Math.Max(0, cost)) * 0.10);
                    candidates.Add((item, score, held, bank));
                }
            }
            var best = candidates.OrderByDescending(c => c.Score).ThenBy(c => c.Item.Id, StringComparer.Ordinal).FirstOrDefault();
            if (best.Item == null)
            {
                cache.FocusPotionRefill = null;
                return "Potions: no affordable reachable brew";
            }

            int stockTarget = Math.Clamp(controls.FocusPotionStock, 8, 96);
            int stock = (int)Math.Min(int.MaxValue, (long)best.Held + best.Bank);
            int low = Math.Max(1, stockTarget / 3);
            if (cache.FocusPotionRefill != best.Item) cache.FocusPotionRefill = null;
            if (stock <= low) cache.FocusPotionRefill = best.Item;
            if (stock >= stockTarget) cache.FocusPotionRefill = null;
            string name = best.Item.DisplayName?.Singular ?? best.Item.LocalId;
            if (cache.FocusPotionRefill == null) return $"Potions: {name} {stock}/{stockTarget}";

            int need = Math.Max(0, stockTarget - stock);
            if (need > 0)
            {
                // Resolve absolute usable bank stock, including amounts held by other reservations; never request equipped units twice.
                int target = (int)Math.Min(int.MaxValue, (long)ctx.GetUsableItemCount(best.Item) + need);
                ResolveItemSupply(ctx, focusId, skill.DisplayName?.Text ?? skill.LocalId, best.Item, target,
                    new HashSet<Item>(), overrides, 0, skipCombatSources: true, objective: "Focused potions", allowPurchases: false);
            }
            return $"Potions: {name} {stock}/{stockTarget} · refill requested";
        }

        private static void PlanPracticeSupplies(AutoContext ctx, string? skillId, Func<string, bool> enabled,
            Dictionary<string, FocusSupplyRequest> overrides)
        {
            if (skillId == null) ctx.Cache.BestRecipeGoals.Clear();
            if (skillId == null || !enabled(skillId) || overrides.ContainsKey(skillId)
                || !ctx.Cache.CraftRecipesBySkill.TryGetValue(skillId, out var recipes)
                || !ctx.Cache.SkillById.TryGetValue(skillId, out var skill) || !ctx.IsEntityUnlocked(skill))
                return;

            // With Best XP or Best profit selected, helpers stock the recipe the focused skill actually wants, even
            // while it is running something cheaper because the best recipe's inputs are short.
            string? mode = ctx.GetManualTarget(skillId);
            // Only the focused skill has a planned goal; drop goals left from an earlier focus or mode.
            foreach (string stale in ctx.Cache.BestRecipeGoals.Keys.Where(id => id != skillId || mode is not ("BEST_XP" or "BEST_GP")).ToArray())
                ctx.Cache.BestRecipeGoals.Remove(stale);
            if (mode is "BEST_XP" or "BEST_GP")
            {
                PlanBestRecipeSupplies(ctx, skillId, skill, recipes, mode == "BEST_GP", overrides);
                return;
            }
            if (SkillAutomationEngine.ActionFor(skill)?.IsStarted == true) return;

            _ledger.Class = 3;
            using var scope = AutomationBudget.Enter(skillId, ctx.Cache.PlannedUpgradeGold);
            var options = new List<(List<(Item Item, int Quantity)> Inputs, long Missing)>();
            foreach (var (recipe, source) in recipes)
            {
                if (!IsSourceUnlockedAndSafe(ctx, source)) continue;
                if (source.Ingredients?.Currencies.Any(cost => cost.Quantity > (cost.Currency.LocalId == "GoldPieces"
                    ? ctx.GetSpendableGold() : ctx.GetCurrencyCount(cost.Currency))) == true)
                    continue;
                var missing = new List<(Item Item, int Quantity)>();
                long shortage = 0;
                foreach (var (item, quantity) in SkillAutomationHandlers.GetCraftingItemCosts(recipe))
                {
                    int available = ctx.GetSpendableItemCount(item);
                    if (available >= quantity) continue;
                    missing.Add((item, quantity));
                    shortage += quantity - available;
                }
                if (missing.Count == 0) return;
                options.Add((missing, shortage));
            }

            bool CanSupply(Item item) => !ctx.IsBankItemLocked(item)
                && ctx.Cache.ProducersByItem.TryGetValue(item, out var sources)
                && sources.Any(source => source.SkillEntityId != skillId && CanAssignCombatHelper(ctx, source.SkillEntityId)
                    && (!overrides.TryGetValue(source.SkillEntityId, out var assigned) || assigned.TargetItem == item)
                    && IsSourceUnlockedAndSafe(ctx, source)
                    && (source.Payload is IActiveCraftingRecipe cr
                        ? HasReachableNonCombatSupply(ctx, skillId, SkillAutomationHandlers.GetCraftingItemCosts(cr))
                        : HasReachableNonCombatSupply(ctx, skillId, source.Ingredients)));

            var choice = options.OrderBy(option => option.Inputs.Count).ThenBy(option => option.Missing)
                .FirstOrDefault(option => option.Inputs.All(cost => CanSupply(cost.Item)));
            if (choice.Inputs == null) return;
            var visited = new HashSet<Item>();
            string skillName = skill.DisplayName?.Text ?? skill.LocalId;
            foreach (var (item, quantity) in choice.Inputs)
            {
                int target = (int)Math.Min(int.MaxValue, 5L * quantity + ctx.ReservedItemCount(item));
                ResolveItemSupply(ctx, skillId, skillName, item, target, visited, overrides, 0,
                    skipCombatSources: true, objective: "Training while the focus waits", allowPurchases: false);
            }
        }

        internal static void PlanBestRecipeSupplies(AutoContext ctx, string skillId, GameEntity skill,
            Dictionary<IActiveCraftingRecipe, SupplySourceEntry> recipes, bool profit, Dictionary<string, FocusSupplyRequest> overrides)
        {
            // Candidates: unlocked, safe recipes whose inputs are in stock for one craft or can be made by a helper.
            // One-off inputs nothing can produce (e.g. a damaged tool to restore) never become the goal.
            IActiveCraftingRecipe? best = null;
            double bestRate = double.NegativeInfinity;
            var cache = ctx.Cache;
            var routes = new Dictionary<Item, SupplySourceEntry?>();
            var committed = _ledger.CommittedMs(item => ctx.GetUsableItemCount(item));
            double RateOf(IActiveCraftingRecipe recipe)
            {
                try { return SupplyAwareRate(ctx, recipe, profit, skillId, routes, committed); }
                catch { return double.NegativeInfinity; }
            }
            bool RepeatingReachable(IActiveCraftingRecipe recipe, SupplySourceEntry source) =>
                HasRepeatableNonCombatSupply(ctx, skillId, SkillAutomationHandlers.GetCraftingItemCosts(recipe),
                    SkillAutomationHandlers.CraftDurationMs(recipe));
            bool Reachable(IActiveCraftingRecipe recipe, SupplySourceEntry source) =>
                SkillAutomationHandlers.GetCraftingItemCosts(recipe).All(cost => ctx.GetSpendableItemCount(cost.Item) >= cost.Quantity)
                || HasReachableNonCombatSupply(ctx, skillId, source.Ingredients);
            static bool IsPrayerFmRecipe(IActiveCraftingRecipe r) => r is ActiveFiremakingRecipe fm
                && (fm.Category?.LocalId == "Prayer" || fm.Recipe.CurrencyReward != null);
            bool anyRegularRecipe = recipes.Any(pair => !IsPrayerFmRecipe(pair.Key)
                && IsSourceUnlockedAndSafe(ctx, pair.Value) && Reachable(pair.Key, pair.Value));
            bool anyRepeatableRecipe = recipes.Any(pair => (!anyRegularRecipe || !IsPrayerFmRecipe(pair.Key))
                && IsSourceUnlockedAndSafe(ctx, pair.Value) && RepeatingReachable(pair.Key, pair.Value));
            bool RecipeEligible(IActiveCraftingRecipe recipe, SupplySourceEntry source) =>
                anyRepeatableRecipe ? RepeatingReachable(recipe, source) : Reachable(recipe, source);
            foreach (var (recipe, source) in recipes)
            {
                if (anyRegularRecipe && IsPrayerFmRecipe(recipe)) continue;
                if (!IsSourceUnlockedAndSafe(ctx, source)) continue;
                double rate = RateOf(recipe);
                if (!double.IsFinite(rate) || rate <= bestRate || !RecipeEligible(recipe, source)) continue;
                bestRate = rate;
                best = recipe;
            }
            if (profit && (best == null || bestRate <= 0))
            {
                // Nothing makes money: Most profit falls through to Best XP instead of idling.
                PlanBestRecipeSupplies(ctx, skillId, skill, recipes, false, overrides);
                return;
            }
            if (best == null)
            {
                cache.BestRecipeGoals.Remove(skillId);
                return;
            }
            // Keep the current goal unless another recipe is clearly (5%+) better or the goal is no longer reachable.
            if (cache.BestRecipeGoals.TryGetValue(skillId, out var held) && held.Profit == profit && !ReferenceEquals(held.Recipe, best)
                && recipes.TryGetValue(held.Recipe, out var heldSource) && IsSourceUnlockedAndSafe(ctx, heldSource)
                && RecipeEligible(held.Recipe, heldSource))
            {
                double heldRate = RateOf(held.Recipe);
                if (double.IsFinite(heldRate) && heldRate * 1.05 >= bestRate)
                {
                    best = held.Recipe;
                    bestRate = heldRate;
                }
            }
            // Name the product; recipes without one (Firemaking) are named by their main input instead.
            var named = best.Stats.Product?.Value.Item
                ?? best.Stats.Products?.Values.FirstOrDefault(product => product.Value.Quantity > 0)?.Value.Item
                ?? SkillAutomationHandlers.GetCraftingItemCosts(best).Select(cost => cost.Item).FirstOrDefault();
            string name = named?.DisplayName?.Singular ?? named?.LocalId ?? "recipe";
            bool ownClass = _ledger.Class <= 1;
            if (ownClass || string.Equals(skillId, AutomationConfigStore.Settings.FocusSkillId, StringComparison.OrdinalIgnoreCase))
                cache.BestRecipeGoals[skillId] = new BestRecipeGoal(best, profit, bestRate, name);

            using var scope = AutomationBudget.Enter(skillId, cache.PlannedUpgradeGold);
            var visited = new HashSet<Item>();
            string skillName = skill.DisplayName?.Text ?? skill.LocalId;
            string objective = profit ? "Best profit recipe" : "Best XP recipe";
            // Each input is a standing request: keep two minutes of the focus's crafting in stock (PullMath.StockTarget).
            double craftMs = SkillAutomationHandlers.CraftDurationMs(best);
            bool multiInputCraft = SkillAutomationHandlers.GetCraftingItemCosts(best).Count() > 1;
            if (ownClass && named != null)
                ctx.Cache.AuthorizedFocusTargetItems.Add(named);
            foreach (var (item, quantity) in SkillAutomationHandlers.GetCraftingItemCosts(best))
            {
                int target = PullMath.StockTarget(quantity, craftMs, ctx.ReservedItemCount(item));
                if (ownClass)
                    RecordRecipeReserve(ctx, skillId, item, PullMath.StockTarget(quantity, craftMs, 0), consumerItem: named);
                if (ctx.GetUsableItemCount(item) >= target || ctx.IsBankItemLocked(item)) continue;
                if (anyRepeatableRecipe && !HasRepeatableNonCombatSupply(ctx, skillId, new[] { (item, quantity) }, craftMs))
                    continue;
                int batchMult = multiInputCraft ? Math.Clamp(quantity * 2, 1, 4) : Math.Clamp(quantity, 1, 4);
                ResolveItemSupplyCore(ctx, skillId, skillName, item, target, visited, overrides, 0,
                    skipCombatSources: true, objective: objective, allowPurchases: false, batchMultiplier: batchMult);
            }
        }

        /// <summary>
        /// XP (or profit) per hour the focused skill can sustain with its helpers working in parallel. Each craft needs
        /// some work from every skill on its supply chain: the focus's own craft (plus any inputs it makes itself, like
        /// smelting its bars), Mining's digging, and so on, each input by its quickest source. The busiest skill sets the
        /// pace (PullMath.BottleneckRate). Inputs with an hour of crafting already in the bank cost nothing.
        /// </summary>
        internal static double SupplyAwareRate(AutoContext ctx, IActiveCraftingRecipe recipe, bool profit, string focusSkillId,
            Dictionary<Item, SupplySourceEntry?> routes, IReadOnlyDictionary<string, double>? committed = null) =>
            SupplyLoads(ctx, recipe, profit, focusSkillId, routes, committed, out _).Rate;

        /// <summary>
        /// Work per craft for each skill on the recipe's supply chain. A helper already asked for other work (an anvil's
        /// bars, gear) only has its spare share left, so its load counts as load ÷ spare share (PullMath.SpareShare).
        /// </summary>
        internal static (double Rate, double FocusLoadMs, Dictionary<string, double> Loads) SupplyLoads(AutoContext ctx,
            IActiveCraftingRecipe recipe, bool profit, string focusSkillId, Dictionary<Item, SupplySourceEntry?> routes,
            IReadOnlyDictionary<string, double>? committed, out double craftMs)
        {
            craftMs = Math.Max(1, SkillAutomationHandlers.CraftDurationMs(recipe));
            double perCraft = profit
                ? SkillAutomationHandlers.CraftProfitRate(recipe) * craftMs / 3_600_000.0
                : recipe.Stats.Experience.XpToAdd.Value * SkillAutomationHandlers.CraftSuccess(recipe); // burnt food gives no XP
            var loads = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { [focusSkillId] = craftMs };
            double craftsPerHour = 3_600_000.0 / craftMs;
            double used = SkillAutomationHandlers.CraftInputShare(recipe);
            foreach (var (item, quantity) in SkillAutomationHandlers.GetCraftingItemCosts(recipe))
                if (ctx.GetSpendableItemCount(item) < quantity * used * craftsPerHour)
                    AddSupplyLoad(ctx, item, quantity * used, 0, loads, routes);
            if (committed != null)
                foreach (string skill in loads.Keys.ToArray())
                    if (!skill.Equals(focusSkillId, StringComparison.OrdinalIgnoreCase) && committed.TryGetValue(skill, out double busy))
                        loads[skill] /= PullMath.SpareShare(busy);
            double rate = PullMath.BottleneckRate(perCraft, loads.Values);
            if (!profit) rate = ctx.Cache.Metrics.AdjustXp(focusSkillId, recipe.Recipe, rate, ModClock.UtcNow);
            return (rate, loads[focusSkillId], loads);
        }

        /// <summary>Adds the work to make <paramref name="units"/> of an item to its quickest source's skill, then its inputs.</summary>
        private static void AddSupplyLoad(AutoContext ctx, Item item, double units, int depth,
            Dictionary<string, double> loads, Dictionary<Item, SupplySourceEntry?> routes)
        {
            if (depth >= 5 || units <= 0) return;
            if (!routes.TryGetValue(item, out var route))
            {
                route = null;
                double best = double.PositiveInfinity;
                if (ctx.Cache.ProducersByItem.TryGetValue(item, out var sources))
                    foreach (var source in sources)
                    {
                        if (source.Kind is SupplySourceKind.CombatEnemy or SupplySourceKind.CombatDungeon
                            || CombatFocusAutomation.CombatIdsSet.Contains(source.SkillEntityId)
                            || !IsSourceUnlockedAndSafe(ctx, source))
                            continue;
                        double unit = MeasuredUnitMs(ctx, source, item);
                        if (unit < best) { best = unit; route = source; }
                    }
                routes[item] = route;
            }
            if (route == null) return;
            // Work per unit comes from the action models (per break, per felled tree, per theft with stuns, ...).
            loads[route.SkillEntityId] = loads.GetValueOrDefault(route.SkillEntityId) + units * MeasuredUnitMs(ctx, route, item);
            double yield = Math.Max(1e-9, route.LiveWeight)
                * (route.Payload is IActiveCraftingRecipe attempt
                    ? SkillAutomationHandlers.CraftSuccess(attempt) * SkillAutomationHandlers.CraftYield(attempt)
                        / SkillAutomationHandlers.CraftInputShare(attempt) : 1);
            var inputs = route.Payload is IActiveCraftingRecipe crafted
                ? SkillAutomationHandlers.GetCraftingItemCosts(crafted)
                : route.Ingredients?.Items.Select(cost => (cost.Item, cost.Quantity)) ?? Enumerable.Empty<(Item, int)>();
            foreach (var (input, quantity) in inputs)
                AddSupplyLoad(ctx, input, units * quantity / yield, depth + 1, loads, routes);
        }

        internal const double MinObtainChance = 0.002;
        internal static readonly TimeSpan MaxOptionalDropTime = TimeSpan.FromHours(1);

        /// <summary>Milliseconds of a source's work per unit of its item: one action / expected units per action.</summary>
        internal static double SourceUnitMs(SupplySourceEntry source)
        {
            double weight = Math.Max(1e-9, source.LiveWeight);
            try { return ModelUnitMs(source, weight); }
            catch (Exception) { return 3000 / weight; } // a source without stats (never in play) gets a neutral estimate
        }

        /// <summary>True expected time to obtain <paramref name="quantity"/> units from <paramref name="source"/>.</summary>
        internal static double ExpectedObtainMs(SupplySourceEntry source, int quantity = 1) =>
            SourceUnitMs(source) * Math.Max(1, quantity);

        /// <summary>
        /// Rejects ultra-rare drops (&lt; 0.2% chance or expected single-drop time over 1 hour) so helpers never
        /// camp hours for items like 0.02% Fishing specials.
        /// </summary>
        internal static bool IsUnrealisticDrop(SupplySourceEntry source, int quantity = 1, TimeSpan? maxTime = null)
        {
            double chance = Math.Clamp(source.Chance, 0.0, 1.0);
            if (chance < MinObtainChance) return true;
            if (chance >= 0.99) return false;
            double limitMs = (maxTime ?? MaxOptionalDropTime).TotalMilliseconds;
            double oneMs = SourceUnitMs(source);
            if (!double.IsFinite(oneMs) || oneMs > limitMs) return true;
            return quantity > 1 && chance < 0.50 && oneMs * Math.Clamp(quantity, 1, 100) > limitMs;
        }

        internal static string FormatTooRareNote(Item item, SupplySourceEntry? source)
        {
            string name = item.DisplayName?.Singular ?? item.LocalId;
            if (source == null) return $"{name} · too rare to farm";
            double pct = Math.Clamp(source.Chance, 0.0, 1.0) * 100.0;
            string pctText = pct < 0.1 ? $"{pct:0.##}%" : $"{pct:0.#}%";
            return $"{name} · too rare to farm ({pctText})";
        }

        internal static SupplySourceEntry? FindRareBlockedSource(AutoContext ctx, string focusSkillId, Item item, bool nonCombatOnly)
        {
            if (!ctx.Cache.ProducersByItem.TryGetValue(item, out var sources)) return null;
            return sources
                .Where(source => !source.SkillEntityId.Equals(focusSkillId, StringComparison.OrdinalIgnoreCase)
                    && (!nonCombatOnly || !CombatFocusAutomation.CombatIdsSet.Contains(source.SkillEntityId))
                    && !IsMiningSideDropUnavailable(source, item)
                    && ctx.Cache.SkillById.TryGetValue(source.SkillEntityId, out var he) && ctx.IsEntityUnlocked(he)
                    && IsSourceUnlockedAndSafe(ctx, source)
                    && IsUnrealisticDrop(source))
                .OrderByDescending(source => source.Chance)
                .ThenBy(SourceUnitMs)
                .FirstOrDefault();
        }

        internal static double OpenableItemChance(OpenableCapability open, Item output)
        {
            if (open.AlwaysDrops.Any(drop => drop.Item == output)) return 1.0;
            if (open.DropTable == null || open.DropTable.TotalWeight <= 0)
                return open.AlwaysDrops.Count == 0 && open.DropTable == null ? 1.0 : 0;
            double matching = open.DropTable.Items.Where(w => w.Item == output).Sum(w => Math.Max(0.0, w.Weight));
            return matching / open.DropTable.TotalWeight;
        }

        internal static bool CanObtainOpenableSource(
            AutoContext ctx,
            string focusSkillId,
            Item container,
            OpenableCapability open,
            Item item,
            int missing,
            bool skipCombatSources,
            bool allowRareDrop,
            out int openings)
        {
            openings = 0;
            double openChance = OpenableItemChance(open, item);
            if (openChance <= 0 || openChance < MinObtainChance) return false;
            int guaranteed = open.AlwaysDrops.Where(drop => drop.Item == item).Sum(drop => drop.Quantity);
            int countNeeded = Math.Max(1, missing);
            openings = guaranteed > 0
                ? RequiredOpenings(countNeeded, guaranteed)
                : (int)Math.Min(1000L, (long)Math.Ceiling(countNeeded / openChance));
            if (!ctx.Cache.ProducersByItem.TryGetValue(container, out var containerSources)) return false;
            foreach (var src in containerSources)
            {
                if (src.SkillEntityId.Equals(focusSkillId, StringComparison.OrdinalIgnoreCase)) continue;
                if (_currentCanAssignSkill != null && !_currentCanAssignSkill(src.SkillEntityId)) continue;
                if (!PullMath.PassiveHelperAllowed(src.SkillEntityId, _ledger.Class)) continue;
                if (skipCombatSources && CombatFocusAutomation.CombatIdsSet.Contains(src.SkillEntityId)) continue;
                if (IsMiningSideDropUnavailable(src, container)) continue;
                if (!ctx.Cache.SkillById.TryGetValue(src.SkillEntityId, out var he) || !ctx.IsEntityUnlocked(he)) continue;
                if (!IsSourceUnlockedAndSafe(ctx, src)) continue;
                if (allowRareDrop) return true;
                if (IsUnrealisticDrop(src, openings)) continue;
                double combinedChance = Math.Clamp(src.Chance, 0.0, 1.0) * openChance;
                if (guaranteed == 0 && combinedChance < MinObtainChance) continue;
                double combinedUnitMs = SourceUnitMs(src) / openChance;
                if (!double.IsFinite(combinedUnitMs) || combinedUnitMs > MaxOptionalDropTime.TotalMilliseconds) continue;
                if (countNeeded > 1 && combinedChance < 0.50
                    && combinedUnitMs * Math.Clamp(countNeeded, 1, 100) > MaxOptionalDropTime.TotalMilliseconds)
                    continue;
                return true;
            }
            return false;
        }

        private static double MeasuredUnitMs(AutoContext ctx, SupplySourceEntry source, Item? output) =>
            ctx.Cache.Metrics.AdjustUnitMs(source.SkillEntityId, source.Payload, output, SourceUnitMs(source), ModClock.UtcNow);

        private static TimeSpan JobHoldLimitFor(HelperJob job)
        {
            if (job.Request.Source?.Payload is ActiveHuntingAnimal animal)
            {
                double catchMs = HuntingCatchMs(animal);
                if (double.IsFinite(catchMs) && catchMs > 0)
                    return TimeSpan.FromMilliseconds(Math.Clamp(catchMs * 3.0, JobHoldLimit.TotalMilliseconds, 720_000));
            }
            return JobHoldLimit;
        }

        private static double ModelUnitMs(SupplySourceEntry source, double weight)
        {
            switch (source.Payload)
            {
                // Primary ore and logs come per break / felled tree; side finds come per swing.
                case MiningRock rock:
                    return weight >= 0.999
                        ? SkillAutomationHandlers.MiningBreakMs(rock) / Math.Max(0.01, SkillAutomationHandlers.MiningOrePerBreak(rock))
                        : Math.Max(1, rock.Stats.Interval.Value) / (weight * Doubled(rock.Stats.DoublingChance.Total.Value));
                case WoodcuttingTree tree:
                    return weight >= 0.999
                        ? SkillAutomationHandlers.TreeCutMs(tree) / (Math.Max(1, tree.Stats.ProductQuantity.Value) * Doubled(tree.Stats.DoublingChance.Total.Value))
                        : Math.Max(1, tree.Stats.Interval.Value) / (weight * Doubled(tree.Stats.DoublingChance.Total.Value));
                case ActiveThievingRecipe theft:
                    return source.Output is { } loot && SkillAutomationHandlers.TheftUnitMs(theft, loot) is var perUnit && double.IsFinite(perUnit)
                        ? perUnit : SkillAutomationHandlers.TheftMs(theft) / weight;
                case ActiveFishingRecipe fish:
                {
                    // A known item that cannot be caught any more (junk at 100% fish chance) ranks last instead of using its base weight.
                    double units = source.Output is { } caught ? Math.Max(1e-9, SkillAutomationHandlers.CatchUnits(fish, caught)) : weight;
                    return Math.Max(250, (fish.Stats.Interval.Value.Item1 + fish.Stats.Interval.Value.Item2) * 0.5) / units;
                }
                case ActiveHuntingAnimal animal:
                {
                    double perCatch = 0;
                    if (source.Output is { } prey)
                        foreach (var node in animal.Stats.Products.Values)
                            if (node.Value.Item == prey) perCatch += Math.Clamp(node.Value.Chance, 0, 1) * SkillAutomationHandlers.HuntDropUnits(animal, node.Value.Quantity);
                    return HuntingCatchMs(animal) / (perCatch > 0 ? perCatch : weight * Doubled(animal.Stats.DoublingChance.Total.Value));
                }
                case IActiveCraftingRecipe craft:
                    return SkillAutomationHandlers.CraftDurationMs(craft)
                        / (SkillAutomationHandlers.CraftSuccess(craft) * SkillAutomationHandlers.CraftYield(craft) * weight);
                default:
                    return SourceIntervalMs(source.Payload) / weight;
            }
        }

        /// <summary>every gathering roll can double its items, so a unit takes 1 / (1 + chance) of the time.</summary>
        private static double Doubled(double chance) => 1 + Math.Clamp(chance, 0, 1);

        internal static double HuntingCatchMs(ActiveHuntingAnimal active) => HuntingCatchMsAt(active, default);

        internal static double HuntingCatchMsAt(ActiveHuntingAnimal active, SkillAutomationHandlers.JournalGrowth growth)
        {
            try
            {
                var st = active.Stats;
                // the third survey always finds tracks, so a hard animal takes at most 1 + miss + miss^2 surveys on average.
                double miss = 1 - Math.Clamp(st.TrackingSuccessChance.Value + growth.Track, 0, 1.0);
                double surveyMs = Math.Max(250, st.SurveyInterval.Value) * (1 + miss + miss * miss);
                var steps = st.TrackingSteps.Value;
                double firstSteps = Math.Max(1.0, (steps.Item1 + (double)steps.Item2) * 0.5 + growth.Steps);
                double retrackSteps = Math.Max(1.0, steps.Item1 + growth.Steps);
                double skipChance = Math.Clamp(st.SkipTrackingStepChance.Total.Value, 0.0, 0.99);
                double stepFactor = 1.0 / (1.0 + skipChance);
                double trackStepMs = Math.Max(250, Math.Max(st.TrackingInterval.Value.Item1,
                    (st.TrackingInterval.Value.Item1 + (double)st.TrackingInterval.Value.Item2) * 0.5 + growth.TrackMaxMs * 0.5));
                double firstTrackMs = trackStepMs * firstSteps * stepFactor;
                double retrackMs = trackStepMs * retrackSteps * stepFactor;
                double trapStepMs = Math.Max(250, (st.TrappingInterval.Value.Item1 + (double)st.TrappingInterval.Value.Item2) * 0.5 * (1 + growth.TrapPercent));
                double trapSuccess = Math.Clamp(st.TrappingSuccessChance.Value + growth.Trap, 0.01, 1.0);
                double reattempt = Math.Clamp(st.TrappingReattemptChance.Total.Value, 0.0, 0.99);
                double fails = (1.0 / trapSuccess) - 1.0;
                double total = surveyMs + firstTrackMs + trapStepMs + fails * (trapStepMs + (1.0 - reattempt) * retrackMs);
                return total > 0 && double.IsFinite(total) ? total : HuntingBaseCatchMs(active.Animal);
            }
            catch
            {
                return HuntingBaseCatchMs(active.Animal);
            }
        }

        internal static double HuntingMaxStepMs(ActiveHuntingAnimal active)
        {
            try
            {
                var st = active.Stats;
                double maxMs = Math.Max(st.SurveyInterval.Value,
                    Math.Max(st.TrackingInterval.Value.Item2, st.TrappingInterval.Value.Item2));
                return maxMs > 0 && double.IsFinite(maxMs) ? maxMs : 15_000;
            }
            catch
            {
                var a = active.Animal;
                return a == null ? 15_000 : Math.Max(4000, Math.Max(a.BaseMaxTrackInterval, a.BaseMaxTrapInterval));
            }
        }

        private static double HuntingBaseCatchMs(HuntingAnimal? a)
        {
            if (a == null) return 60_000;
            double surveyMs = 4000.0 / Math.Clamp(a.BaseTrackSuccessChance, 0.01, 1.0);
            double firstSteps = Math.Max(1.0, (a.BaseMinTrackingSteps + (double)a.BaseMaxTrackingSteps) * 0.5);
            double retrackSteps = Math.Max(1.0, a.BaseMinTrackingSteps);
            double trackStepMs = Math.Max(250, (a.BaseMinTrackInterval + (double)a.BaseMaxTrackInterval) * 0.5);
            double trapStepMs = Math.Max(250, (a.BaseMinTrapInterval + (double)a.BaseMaxTrapInterval) * 0.5);
            double fails = (1.0 / Math.Clamp(a.BaseTrapSuccessChance, 0.01, 1.0)) - 1.0;
            return surveyMs + trackStepMs * firstSteps + trapStepMs + fails * (trapStepMs + trackStepMs * retrackSteps);
        }

        private static readonly Dictionary<Type, Func<object, double>?> IntervalReaders = new();

        /// <summary>One action of a source in milliseconds (crafts, rocks, trees, fishing areas, animals, ...).</summary>
        private static double SourceIntervalMs(object payload)
        {
            if (payload is IActiveCraftingRecipe recipe) return Math.Max(1, SkillAutomationHandlers.CraftDurationMs(recipe));
            var type = payload.GetType();
            if (!IntervalReaders.TryGetValue(type, out var read))
            {
                var stats = type.GetProperty("Stats");
                var interval = stats?.PropertyType.GetProperty("Interval");
                var value = interval?.PropertyType.GetProperty("Value");
                read = stats == null || interval == null || value == null ? null : target =>
                {
                    var s = stats.GetValue(target);
                    var i = s == null ? null : interval.GetValue(s);
                    return i == null ? 0 : Convert.ToDouble(value.GetValue(i));
                };
                IntervalReaders[type] = read;
            }
            double ms = 0;
            try { ms = read?.Invoke(payload) ?? 0; } catch { ms = 0; }
            return ms > 0 && double.IsFinite(ms) ? ms : 3000;
        }

        private static bool IsActivelySuppliedByHelper(AutoContext context, Item item)
        {
            if (context.Cache.Cooking?.Action is { IsStarted: true, CreatingRecipe.Recipe.Products: { } cookProducts }
                && cookProducts.Any(p => p.Item == item))
                return true;
            if (context.Cache.Farming is { } farm)
            {
                foreach (var cat in farm.Passive.ActiveCategories.Values)
                    foreach (var plot in cat.Plots)
                        if (plot.IsPurchased && plot.PlantedRecipe?.Recipe.Product.Item == item)
                            return true;
            }
            return false;
        }

        /// <summary>
        /// expected HP per second the helpers can supply of a healing food through its best Cooking recipe: limited by
        /// the cooking time and by how fast Fishing catches each raw input at its best unlocked spot (that spot's catch time,
        /// catch chance and share of catches). Inputs the bank already holds for <paramref name="count"/> items don't limit it.
        /// 0 when it can't be cooked or an input is neither in stock nor fished (unknown rate: such foods rank after the
        /// known ones, by HP as before).
        /// </summary>
        internal static double HealingSupplyRate(AutoContext ctx, string foodSkill, Item food, int count)
        {
            var cache = ctx.Cache;
            int heal = food.Capabilities.Get<FoodCapability>()?.BaseHealing ?? 0;
            if (heal <= 0 || !cache.ProducersByItem.TryGetValue(food, out var sources)) return 0;
            double best = 0;
            foreach (var src in sources)
            {
                if (src.SkillEntityId == foodSkill || src.Kind != SupplySourceKind.Cooking || src.Payload is not ActiveCookingRecipe recipe
                    || !IsSourceUnlockedAndSafe(ctx, src)) continue;
                double cookSeconds = Math.Max(0.5, recipe.Stats.Interval.Value / 1000.0);
                double perCook = Math.Max(1, recipe.Recipe.Products.Where(p => p.Item == food).Select(p => p.Quantity).DefaultIfEmpty(1).Max())
                    * SkillAutomationHandlers.CraftYield(recipe) * Math.Max(0.01, SkillAutomationHandlers.CraftSuccess(recipe));
                double cooksPerSecond = 1.0 / cookSeconds;
                double used = SkillAutomationHandlers.CraftInputShare(recipe);
                long cooksNeeded = (long)Math.Ceiling(Math.Max(1, count) / perCook);
                foreach (var (input, quantity) in SkillAutomationHandlers.GetCraftingItemCosts(recipe))
                {
                    if (ctx.IsBankItemLocked(input)) { cooksPerSecond = 0; break; }
                    if (ctx.GetSpendableItemCount(input) >= cooksNeeded * Math.Max(1, quantity)) continue;
                    double inputPerSecond = 0; // not in stock and not fished: its supply rate is unknown (ranks last, by HP)
                    if (cache.ProducersByItem.TryGetValue(input, out var inputSources))
                    {
                        double fished = 0;
                        foreach (var fish in inputSources)
                        {
                            if (fish.Kind != SupplySourceKind.Fishing || fish.Payload is not ActiveFishingRecipe spot
                                || !(_currentCanAssignSkill?.Invoke(fish.SkillEntityId) ?? true) || !IsSourceUnlockedAndSafe(ctx, fish)) continue;
                            var (minMs, maxMs) = spot.Stats.Interval.Value;
                            double seconds = Math.Max(0.5, (minMs + maxMs) / 2000.0);
                            fished = Math.Max(fished, SkillAutomationHandlers.CatchUnits(spot, input) / seconds);
                        }
                        if (fished > 0) inputPerSecond = fished;
                    }
                    cooksPerSecond = Math.Min(cooksPerSecond, inputPerSecond / (Math.Max(1, quantity) * used));
                }
                best = Math.Max(best, cooksPerSecond * perCook * heal);
            }
            return best;
        }

        private static void AddSustenanceHelpers(AutoContext ctx, string? focusSkillId, string? foodSkill,
            Dictionary<string, FocusSupplyRequest> overrides)
        {
            var settings = AutomationConfigStore.Settings;
            var cache = ctx.Cache;
            var visited = new HashSet<Item>();
            cache.FoodPlanNote = foodSkill == null ? "not requested (no fighter with auto-eat, or restocking is off)" : "";
            if (foodSkill != null && ctx.Bank?.Inventory != null)
            {
                int target = Math.Clamp(settings.FoodStockTarget, 1, 1000);
                long available = ctx.Bank.Inventory.Stacks.Where(stack => !stack.IsLocked &&
                    stack.Item.Capabilities.TryGet<FoodCapability>(out var food) && food.BaseHealing > 0)
                    .Sum(stack => (long)ctx.GetSpendableItemCount(stack.Item));
                const string objective = "Healing food reserve";
                var previous = cache.CachedFocusOverrides.Values.FirstOrDefault(request =>
                    request.ForSkillId == foodSkill && request.Objective == objective && request.TargetItem != null);
                int refillBelow = previous != null ? target : Math.Max(1, (target + 1) / 2);
                if (available < refillBelow)
                {
                    // a Cooking source (not one of the fighter's own; these compared "==" before, so neither check
                    // ever matched and the choice was by HP alone).
                    bool CanCookFoodNow(Item item) =>
                        cache.ProducersByItem.TryGetValue(item, out var srcs) && srcs.Any(src =>
                            src.SkillEntityId != foodSkill && src.Kind == SupplySourceKind.Cooking
                            && IsSourceUnlockedAndSafe(ctx, src)
                            && src.Payload is ActiveCookingRecipe cr
                            && SkillAutomationHandlers.GetCraftingItemCosts(cr).All(c =>
                                !ctx.IsBankItemLocked(c.Item) && ctx.GetSpendableItemCount(c.Item) >= c.Quantity));
                    bool HasUnblockedInputs(Item item) =>
                        cache.ProducersByItem.TryGetValue(item, out var srcs) && srcs.Any(src =>
                            src.SkillEntityId != foodSkill && src.Kind == SupplySourceKind.Cooking
                            && IsSourceUnlockedAndSafe(ctx, src)
                            && src.Payload is ActiveCookingRecipe cr
                            && SkillAutomationHandlers.GetCraftingItemCosts(cr).All(c =>
                                !ctx.IsBankItemLocked(c.Item) && ctx.ReservedItemCount(c.Item) + ctx.QuestReservedItemCount(c.Item) == 0));

                    // rank by the HP per second the helpers can actually supply, not by the HP of one item. Sea Bass
                    // (414 HP) comes from Gusty Cliffside, a 9.6-17.3 s spot where only 4 catches in 9 are Sea Bass (~12 HP/s),
                    // while Lionfish (367 HP) is every catch at Vibrant Shallows (~25 HP/s). Inputs already in the bank for the
                    // whole refill don't limit the rate (only the cooking time does); the current target is kept unless another
                    // food supplies at least 20% more.
                    int refillCount = (int)Math.Max(1, target - available);
                    var candidates = cache.CookableFoodItems
                        .Where(item => !ctx.IsBankItemLocked(item)
                            && (CanCookFoodNow(item) || HasProducer(ctx, foodSkill, item, nonCombatOnly: true)))
                        .Select(item => (Item: item, Unblocked: HasUnblockedInputs(item), Rate: HealingSupplyRate(ctx, foodSkill, item, refillCount)))
                        .OrderByDescending(c => c.Unblocked)
                        .ThenByDescending(c => c.Rate)
                        .ThenByDescending(c => c.Item.Capabilities.Get<FoodCapability>()?.BaseHealing ?? 0)
                        .ThenBy(c => c.Item.Id, StringComparer.Ordinal).ToList();
                    var food = candidates.Count == 0 ? null : candidates[0].Item;
                    if (previous?.TargetItem is { } kept && food != null && kept != food
                        && candidates.FirstOrDefault(c => c.Item == kept) is { Item: not null } keptCandidate
                        && keptCandidate.Unblocked == candidates[0].Unblocked
                        && keptCandidate.Rate * 1.2 >= candidates[0].Rate)
                        food = kept;
                    if (food == null) cache.FoodPlanNote = $"{available} usable of {target}; no cookable food can be supplied";
                    if (food != null)
                    {
                        int before = overrides.Count;
                        using var budget = AutomationBudget.Enter(foodSkill, cache.PlannedUpgradeGold);
                        // With no food left the fight can't continue (HP doesn't come back while waiting): food then
                        // ranks with the focus instead of after it.
                        int upkeepClass = _ledger.Class;
                        if (available == 0) _ledger.Class = Math.Min(_ledger.Class, 1);
                        string name = cache.SkillById.GetValueOrDefault(foodSkill)?.DisplayName?.Text ?? foodSkill.Split(':')[^1];
                        int needed = (int)Math.Min(int.MaxValue, ctx.GetUsableItemCount(food) + (long)target - available);
                        // Reduce Cooking/Fishing 1-fish ping-pong when combat still has >= 2 food buffered and Cooking
                        // is not already actively cooking this food: gather a small raw burst before switching Cooking in.
                        bool heldForBatch = false;
                        if (available >= 2 && previous?.TargetItem != food && refillCount >= 2
                            && cache.ProducersByItem.TryGetValue(food, out var foodSrcs))
                        {
                            var bestCook = foodSrcs.FirstOrDefault(src => src.SkillEntityId != foodSkill
                                && src.Kind == SupplySourceKind.Cooking && IsSourceUnlockedAndSafe(ctx, src));
                            if (bestCook?.Payload is ActiveCookingRecipe cr)
                            {
                                var rawCosts = SkillAutomationHandlers.GetCraftingItemCosts(cr).ToArray();
                                int burst = Math.Min(refillCount, 4);
                                bool readyNow = rawCosts.All(c => !ctx.IsBankItemLocked(c.Item) && ctx.GetSpendableItemCount(c.Item) >= c.Quantity * burst);
                                if (!readyNow && rawCosts.Length == 1)
                                {
                                    var raw = rawCosts[0];
                                    if (!ctx.IsBankItemLocked(raw.Item) && HasProducer(ctx, foodSkill, raw.Item, nonCombatOnly: true))
                                    {
                                        ResolveItemSupply(ctx, foodSkill, name, raw.Item,
                                            raw.Quantity * burst + ctx.ReservedItemCount(raw.Item),
                                            visited, overrides, 0, skipCombatSources: true, objective: objective, allowPurchases: false);
                                        heldForBatch = overrides.Values.Any(v => v.Objective == objective);
                                    }
                                }
                            }
                        }
                        if (!heldForBatch)
                            ResolveItemSupply(ctx, foodSkill, name, food, needed, visited, overrides, 0,
                                skipCombatSources: true, objective: objective, allowPurchases: false);
                        _ledger.Class = upkeepClass;
                        cache.FoodPlanNote = $"{available} usable of {target}; {food.DisplayName?.Singular ?? food.LocalId} x{needed}; "
                            + string.Join(", ", overrides.Where(pair => pair.Value.Objective == objective).Select(pair => pair.Key.Split(':')[^1] + " -> " + pair.Value.ActionName))
                            + (overrides.Count == before ? "no helper assigned" : "")
                            + (heldForBatch ? " (gathering raw burst)" : "")
                            + "; best supply " + string.Join(", ", candidates.Take(3).Select(c =>
                                $"{c.Item.DisplayName?.Singular ?? c.Item.LocalId} {c.Rate:0.#} HP/s{(c.Unblocked ? "" : " (inputs held)")}"));
                    }
                }
                else cache.FoodPlanNote = $"{available} usable of {target} (refill below {refillBelow})";
            }
            // blessed fuel already in the bank refills Prayer Points under any Focus, like Auto-Bury does.
            PlanStockedPrayerFuel(ctx, focusSkillId, overrides);
            // Auto-bury and prayer selection continue using spare stock on every combat pass. Only a
            // combat/Prayer/Slayer focus may pull other skills into replenishing that reserve.
            if (CanRecruitPrayerHelpers(focusSkillId) && settings.BuryBonesForPrayer
                && AutomationConfigStore.IsSkillEnabled("MelvorBase:Prayer"))
                PlanPrayerReserve(ctx, overrides, visited);

            if (cache.Farming is { } farm && settings.Farming is { Plant: true, SourceSeeds: true } crops
                && ctx.IsEntityUnlocked(farm) && AutomationConfigStore.IsSkillEnabled(farm.Id))
                PlanFarmingSeeds(ctx, farm, crops, overrides, visited);

            if (cache.Ranching is { } ranch && AutomationConfigStore.IsSkillEnabled(ranch.Id)
                && ctx.IsEntityUnlocked(ranch) && settings.Ranching is { } policy)
            {
                using var budget = AutomationBudget.Enter(ranch.Id, cache.PlannedUpgradeGold);
                if (policy.Repair && policy.SourceRepairMaterials)
                {
                    var repairNeeds = ranch.Passive.ActiveLand.Values
                        .Select(land => land.ActiveEnclosure)
                        .Where(pen => pen?.CurrentEnclosure != null && (policy.NeedsRepair(pen.Maintenance) || pen.Maintenance <= 0.60))
                        .SelectMany(pen => ranch.Passive.GetRepairCostsTransaction(pen!.CurrentEnclosure.Costs, pen.Maintenance).Items.Removals)
                        .GroupBy(cost => cost.Item);
                    foreach (var group in repairNeeds)
                        ResolveItemSupply(ctx, ranch.Id, "Ranching", group.Key, (int)Math.Min(int.MaxValue,
                            group.Sum(cost => (long)cost.Quantity) + ctx.ReservedItemCount(group.Key)),
                            visited, overrides, 0, skipCombatSources: true, objective: "Enclosure repairs",
                            allowPurchases: policy.AllowGold);
                }
                if (policy.RestockFeed && settings.FocusSkillId != ranch.Id)
                {
                    foreach (var cost in SkillAutomationHandlers.RanchFeedDemand(ranch, policy.FeedCycles)
                        .OrderByDescending(cost => IsActivelySuppliedByHelper(ctx, cost.Item)))
                    {
                        if (!ctx.IsBankItemLocked(cost.Item) && ctx.GetSpendableItemCount(cost.Item) < cost.Quantity)
                            ResolveItemSupply(ctx, ranch.Id, "Ranching", cost.Item, cost.Quantity + ctx.ReservedItemCount(cost.Item), visited,
                                overrides, 0, skipCombatSources: true, objective: "Feed buffer", allowPurchases: policy.BuyFeed && policy.AllowGold);
                    }
                    var treats = ranch.Passive.ActiveLand.Values
                        .Where(land => land.IsPurchased && land.ActiveEnclosure != null)
                        .SelectMany(land => land.ActiveEnclosure!.ActiveAnimals)
                        .SelectMany(animal => animal.Recipe.Treats.Where(treat => !animal.TreatTracker.GetValueOrDefault(treat.Item)
                            && !ranch.Passive.BlacklistedTreats.Contains(treat.Item)))
                        .GroupBy(cost => cost.Item)
                        .OrderByDescending(group => IsActivelySuppliedByHelper(ctx, group.Key));
                    foreach (var group in treats)
                    {
                        int need = (int)Math.Min(int.MaxValue, group.Sum(cost => (long)Math.Max(1, cost.Quantity)));
                        if (!ctx.IsBankItemLocked(group.Key) && ctx.GetSpendableItemCount(group.Key) < need)
                            ResolveItemSupply(ctx, ranch.Id, "Ranching", group.Key, need + ctx.ReservedItemCount(group.Key), visited,
                                overrides, 0, skipCombatSources: true, objective: "Ranch treats", allowPurchases: policy.BuyFeed && policy.AllowGold);
                    }
                }
            }
        }

        /// <summary>
        /// posts class 1 helper requests for Ranching's first land plot, starter enclosure materials,
        /// and starter animal purchase/feed items before any animals exist in the enclosure.
        /// </summary>
        private static void PlanRanchingStartup(AutoContext ctx, Dictionary<string, FocusSupplyRequest> overrides, HashSet<Item> visited)
        {
            var settings = AutomationConfigStore.Settings;
            var cache = ctx.Cache;
            cache.RanchHeldItems.Clear();
            cache.RanchHeldReasons.Clear();
            cache.RanchHeldGold = 0;
            cache.RanchInvestmentIsStarter = false;
            cache.RanchInvestmentReady = false;
            cache.RanchInvestmentId = "";
            cache.RanchInvestmentName = "";
            if (cache.Ranching is not { } ranch || !ctx.IsEntityUnlocked(ranch) || !ctx.AutoPrepare
                || !AutomationConfigStore.IsSkillEnabled(ranch.Id) || settings.Ranching is not { } policy)
                return;

            var sites = ranch.Passive.ActiveLand.Values.OrderBy(site => site.Land.Id, StringComparer.Ordinal).ToArray();
            bool hasStarterLand = sites.Any(site => site.IsPurchased);
            bool hasStarterEnclosure = sites.Any(site => site.ActiveEnclosure?.CurrentEnclosure != null);
            bool hasStarterAnimal = SkillAutomationHandlers.RanchStarterAnimalsComplete(ranch, policy);

            using var starterBudget = hasStarterLand && hasStarterEnclosure && SkillAutomationHandlers.RanchHasPurchasedAnyAnimal(ranch)
                ? AutomationBudget.Enter(ranch.Id, cache.PlannedUpgradeGold, skillUpgrade: true)
                : AutomationBudget.EnterStarter(ranch.Id);
            void RequestItems(IEnumerable<(Item Item, int Quantity)> items, string objective, bool allowPurchases)
            {
                foreach (var group in items.GroupBy(cost => cost.Item))
                {
                    int need = (int)Math.Min(int.MaxValue, group.Sum(cost => (long)cost.Quantity));
                    if (need <= 0) continue;
                    int other = ctx.ReservedItemCount(group.Key);
                    int previous = cache.RanchHeldItems.GetValueOrDefault(group.Key);
                    cache.RanchHeldItems[group.Key] = (int)Math.Min(int.MaxValue, (long)previous + need);
                    string purpose = objective is "Enclosure startup" or "Ranch upgrade"
                        ? objective + " · " + cache.RanchInvestmentName : objective;
                    if (cache.RanchHeldReasons.TryGetValue(group.Key, out var oldPurpose) && oldPurpose != purpose)
                        purpose = oldPurpose + " / " + purpose;
                    cache.RanchHeldReasons[group.Key] = purpose;
                    int target = (int)Math.Min(int.MaxValue, (long)need + other + previous);
                    if (ctx.IsBankItemLocked(group.Key) || ctx.GetUsableItemCount(group.Key) >= target) continue;
                    ResolveItemSupply(ctx, ranch.Id, "Ranching", group.Key, target,
                        new HashSet<Item>(), overrides, 0, skipCombatSources: true, objective: objective, allowPurchases: allowPurchases);
                }
            }

            void HoldInvestment(string id, string name, InventoryWalletTransaction tx, string purpose, bool mandatory = false)
            {
                cache.RanchInvestmentId = id;
                cache.RanchInvestmentName = name;
                cache.RanchInvestmentIsStarter = mandatory;
                cache.RanchInvestmentReady = ctx.CanPayTransaction(tx);
                cache.RanchHeldGold = policy.AllowGold ? RanchInvestmentGold(tx) : 0;
                // Preserve the explicit background "Hold upgrade materials" policy,
                // but optional ranch projects cannot steal an active focus's suppliers.
                int priorClass = _ledger.Class;
                if (!mandatory && purpose == "Ranch upgrade" && settings.FocusSkillId != null
                    && settings.FocusSkillId != ranch.Id) _ledger.Class = Math.Max(_ledger.Class, 3);
                try { RequestItems(tx.Items.Removals.Select(c => (c.Item, c.Quantity)), purpose, false); }
                finally { _ledger.Class = priorClass; }
                if (!mandatory && settings.FocusSkillId == ranch.Id && policy.HoldUpgradeMaterials)
                    QueueSecondaryRanchInvestments(id);
            }

            // Optional independent suppliers can work towards other unlocked native Ranch improvements,
            // but the single active investment retains ownership of shared materials and the wallet.
            void QueueSecondaryRanchInvestments(string activeId)
            {
                int priorClass = _ledger.Class;
                _ledger.Class = 3;
                var primaryInputs = new HashSet<Item>(cache.RanchHeldItems.Keys);
                void Add(string id, string name, RecipeIngredients? price)
                {
                    if (id == activeId || price == null
                        || !CanPlanRanchOptionalInvestment(ctx, ranch, price, policy)) return;
                    long gp = AutomationBudget.GoldCost(price.Currencies);
                    if (gp > 0 && !cache.UpcomingUpgradeGold.ContainsKey(name))
                        cache.UpcomingUpgradeGold[name] = gp;
                    foreach (var cost in price.Items.GroupBy(c => c.Item))
                    {
                        if (primaryInputs.Contains(cost.Key) || cache.ReservedFocusItems.ContainsKey(cost.Key)
                            || cache.ReservedRecipeItems.ContainsKey(cost.Key)) continue;
                        int count = (int)Math.Min(int.MaxValue, cost.Sum(c => (long)c.Quantity));
                        cache.ReservedUpcomingItems[cost.Key] = (int)Math.Min(int.MaxValue,
                            (long)cache.ReservedUpcomingItems.GetValueOrDefault(cost.Key) + count);
                        cache.RecordUpcomingOwner(cost.Key, name, count);
                        int target = (int)Math.Min(int.MaxValue, (long)ctx.ReservedItemCount(cost.Key) + ctx.QuestReservedItemCount(cost.Key));
                        if (ctx.GetUsableItemCount(cost.Key) < target)
                            ResolveItemSupply(ctx, ranch.Id, "Ranching", cost.Key, target, new HashSet<Item>(), overrides, 0,
                                skipCombatSources: true, objective: $"Upcoming ranch upgrade: {name}", allowPurchases: false, allowGrainMill: false);
                    }
                }
                try
                {
                    foreach (var site in sites)
                    {
                        if (!site.IsPurchased && policy.BuyLand && AutoContext.AreMet(site.Land.Requirements)
                            && AutoContext.AreMet(site.Land.DisplayRequirements))
                            Add(site.Land.Id, site.Land.DisplayName?.Text ?? site.Land.LocalId, site.Land.Costs);
                        if (!site.IsPurchased || !policy.UpgradeEnclosures) continue;
                        if (site.ActiveEnclosure is { CurrentEnclosure: not null } enclosure)
                        {
                            if (enclosure.NextEnclosure is { } next && enclosure.IsUpgradeOfCurrent(next)
                                && AutoContext.AreMet(next.Requirements) && AutoContext.AreMet(next.DisplayRequirements)
                                && AutoContext.AreMet(next.Category.Requirements) && AutoContext.AreMet(next.Category.DisplayRequirements))
                                Add(next.Id, next.DisplayName?.Text ?? next.LocalId, next.Costs);
                            foreach (var upgrade in ranch.Passive.AvailableUpgrades.Where(u => !enclosure.ActiveUpgrades.Contains(u)
                                && AutoContext.AreMet(u.Requirements) && AutoContext.AreMet(u.DisplayRequirements)))
                                Add(upgrade.Id, (upgrade.DisplayName?.Text ?? upgrade.LocalId) + " — " + site.Land.LocalId, upgrade.Costs);
                        }
                    }
                }
                finally { _ledger.Class = priorClass; }
            }

            if (hasStarterLand && hasStarterEnclosure && hasStarterAnimal)
            {
                bool focused = settings.FocusSkillId == ranch.Id;
                if (policy.RestockFeed && focused)
                {
                    RequestItems(SkillAutomationHandlers.RanchFeedDemand(ranch, policy.FeedCycles)
                        .OrderByDescending(cost => IsActivelySuppliedByHelper(ctx, cost.Item))
                        .Select(cost => (cost.Item, cost.Quantity)), "Feed buffer", policy.BuyFeed && policy.AllowGold);
                    var treats = sites.Where(land => land.ActiveEnclosure != null)
                        .SelectMany(land => land.ActiveEnclosure!.ActiveAnimals)
                        .SelectMany(animal => animal.Recipe.Treats.Where(treat => !animal.TreatTracker.GetValueOrDefault(treat.Item)
                            && !ranch.Passive.BlacklistedTreats.Contains(treat.Item)))
                        .OrderByDescending(cost => IsActivelySuppliedByHelper(ctx, cost.Item));
                    RequestItems(treats.Select(cost => (cost.Item, cost.Quantity)), "Ranch treats", policy.BuyFeed && policy.AllowGold);
                }
                if (!focused && settings.WorkTowardGuildRanks && ctx.GetManualTarget(ranch.Id) == null)
                {
                    var ranchTask = SkillAutomationHandlers.RanchTaskPlan(ctx, ranch, policy);
                    if (ranchTask.Task != null)
                    {
                        var eligibility = _currentCanAssignSkill;
                        string? focusId = settings.FocusSkillId;
                        int prevClass = _ledger.Class;
                        _ledger.Class = 1;
                        _currentCanAssignSkill = id => id != focusId && (eligibility?.Invoke(id) ?? true);
                        try
                        {
                            var taskSet = ranchTask.Animals.ToHashSet();
                            if (policy.RestockFeed)
                            {
                                var feedItems = sites.Where(land => land.IsPurchased && land.ActiveEnclosure != null)
                                    .SelectMany(land => land.ActiveEnclosure!.ActiveAnimals.Where(a => taskSet.Contains(a.Recipe)))
                                    .SelectMany(a => a.Stats.Eats.Values.Select(node => node.Value))
                                    .Concat(sites.Where(land => land.ActiveEnclosure != null)
                                        .SelectMany(land => taskSet.Where(a => land.ActiveEnclosure!.DummyActiveAnimals.ContainsKey(a))
                                            .SelectMany(a => land.ActiveEnclosure!.DummyActiveAnimals[a].Stats.Eats.Values.Select(node => node.Value))))
                                    .OrderByDescending(cost => IsActivelySuppliedByHelper(ctx, cost.Item));
                                foreach (var cost in feedItems.GroupBy(c => c.Item))
                                {
                                    int need = (int)Math.Min(int.MaxValue, cost.Sum(c => (long)Math.Max(1, c.Quantity)) * Math.Clamp(policy.FeedCycles, 1, 12));
                                    if (!ctx.IsBankItemLocked(cost.Key) && ctx.GetSpendableItemCount(cost.Key) < need)
                                        ResolveItemSupply(ctx, ranch.Id, "Ranching", cost.Key, need + ctx.ReservedItemCount(cost.Key),
                                            new HashSet<Item>(), overrides, 0, skipCombatSources: true,
                                            objective: "Ranching Mastery task", allowPurchases: policy.BuyFeed && policy.AllowGold);
                                }
                                var treatItems = taskSet.SelectMany(a => a.Treats.Where(t => !ranch.Passive.BlacklistedTreats.Contains(t.Item)))
                                    .Where(t => sites.Any(land => land.ActiveEnclosure != null && land.ActiveEnclosure.ActiveAnimals.Any(a => taskSet.Contains(a.Recipe) && !a.TreatTracker.GetValueOrDefault(t.Item))))
                                    .OrderByDescending(t => IsActivelySuppliedByHelper(ctx, t.Item));
                                foreach (var cost in treatItems.GroupBy(c => c.Item))
                                {
                                    int need = (int)Math.Min(int.MaxValue, cost.Sum(c => (long)Math.Max(1, c.Quantity)));
                                    if (!ctx.IsBankItemLocked(cost.Key) && ctx.GetSpendableItemCount(cost.Key) < need)
                                        ResolveItemSupply(ctx, ranch.Id, "Ranching", cost.Key, need + ctx.ReservedItemCount(cost.Key),
                                            new HashSet<Item>(), overrides, 0, skipCombatSources: true,
                                            objective: "Ranching Mastery task", allowPurchases: policy.BuyFeed && policy.AllowGold);
                                }
                            }
                            if (policy.BuyAnimals)
                            {
                                foreach (var penWithSpace in sites.Where(l => l.IsPurchased && l.ActiveEnclosure?.CurrentEnclosure != null)
                                    .Select(l => l.ActiveEnclosure!))
                                {
                                    var missingTaskAnimal = penWithSpace.CurrentEnclosure.Animals
                                        .FirstOrDefault(a => taskSet.Contains(a) && penWithSpace.CanAddNewAnimal(a)
                                            && (ranchTask.SameAnimalMinimum > 0
                                                ? penWithSpace.ActiveAnimals.Count(cur => cur.Recipe == a) < ranchTask.SameAnimalMinimum
                                                : penWithSpace.ActiveAnimals.All(cur => cur.Recipe != a)));
                                    if (missingTaskAnimal == null) continue;
                                    var animalCostTx = penWithSpace.GetAnimalCosts(missingTaskAnimal);
                                    foreach (var rem in animalCostTx.Items.Removals.GroupBy(r => r.Item))
                                    {
                                        int need = (int)Math.Min(int.MaxValue, rem.Sum(r => (long)r.Quantity));
                                        if (!ctx.IsBankItemLocked(rem.Key) && ctx.GetSpendableItemCount(rem.Key) < need)
                                            ResolveItemSupply(ctx, ranch.Id, "Ranching", rem.Key, need + ctx.ReservedItemCount(rem.Key),
                                                new HashSet<Item>(), overrides, 0, skipCombatSources: true,
                                                objective: "Ranching Mastery task", allowPurchases: false);
                                    }
                                }
                            }
                        }
                        finally { _currentCanAssignSkill = eligibility; _ledger.Class = prevClass; }
                    }
                }
                if (!policy.HoldUpgradeMaterials) return;
                RecipeIngredients? futurePrice = null;
                // Explicit hold can retain stock for a future inaccessible project, but it must
                // never become the active investment or reserve GP when other work can proceed.
                bool rememberFuture = settings.FocusSkillId != ranch.Id;
                if (rememberFuture)
                    foreach (var site in sites.Where(site => site.IsPurchased && site.ActiveEnclosure?.CurrentEnclosure != null))
                    {
                        var pen = site.ActiveEnclosure!;
                        futurePrice ??= ranch.Passive.AvailableUpgrades.Where(u => !pen.ActiveUpgrades.Contains(u)
                            && AutoContext.AreMet(u.Requirements) && AutoContext.AreMet(u.DisplayRequirements)
                            && u.Costs?.Items.Count > 0)
                            .OrderByDescending(u => SkillAutomationHandlers.RanchUpgradeValue(pen, u))
                            .ThenBy(u => AutomationBudget.GoldCost(u.Costs.Currencies)).FirstOrDefault()?.Costs;
                    }
                // Build a single list of reachable projects. A missing ingredient in
                // the first project must not starve an already affordable enclosure/land.
                var investments = new List<(string Id, string Name, InventoryWalletTransaction Tx, int Priority)>();
                void AddInvestment(string id, string name, RecipeIngredients? costs, int priority)
                {
                    if (costs == null || !CanPlanRanchOptionalInvestment(ctx, ranch, costs, policy)) return;
                    investments.Add((id, name, ranch.Passive.GetBuildCostsTransaction(costs), priority));
                }
                foreach (var land in sites)
                {
                    if (!land.IsPurchased)
                    {
                        if (policy.BuyLand && AutoContext.AreMet(land.Land.Requirements) && AutoContext.AreMet(land.Land.DisplayRequirements))
                            AddInvestment(land.Land.Id, land.Land.DisplayName?.Text ?? land.Land.LocalId, land.Land.Costs, 2);
                        continue;
                    }
                    if (!policy.UpgradeEnclosures) continue;
                    if (land.ActiveEnclosure is { CurrentEnclosure: not null } enc)
                    {
                        if (enc.NextEnclosure is { } up && enc.IsUpgradeOfCurrent(up) && AutoContext.AreMet(up.Requirements)
                            && AutoContext.AreMet(up.DisplayRequirements) && AutoContext.AreMet(up.Category.Requirements)
                            && AutoContext.AreMet(up.Category.DisplayRequirements))
                            AddInvestment(up.Id, up.DisplayName?.Text ?? up.LocalId, up.Costs, 1);
                        if (enc.ActiveAnimals.Count > 0)
                            foreach (var addon in ranch.Passive.AvailableUpgrades.Where(upgrade => !enc.ActiveUpgrades.Contains(upgrade)
                                && AutoContext.AreMet(upgrade.Requirements) && AutoContext.AreMet(upgrade.DisplayRequirements))
                                .OrderByDescending(upgrade => SkillAutomationHandlers.RanchUpgradeValue(enc, upgrade)))
                                AddInvestment(addon.Id, addon.DisplayName?.Text ?? addon.LocalId, addon.Costs, 3);
                    }
                    else
                    {
                        foreach (var type in land.DummyActiveEnclosures.Keys.Where(t => t.Costs != null
                            && AutoContext.AreMet(t.Requirements) && AutoContext.AreMet(t.DisplayRequirements)
                            && AutoContext.AreMet(t.Category.Requirements) && AutoContext.AreMet(t.Category.DisplayRequirements)
                            && (!ranch.Passive.FirstEnclosureCache.TryGetValue(t, out var first) || first == t)))
                            AddInvestment(type.Id, type.DisplayName?.Text ?? type.LocalId, type.Costs, 0);
                    }
                }
                if (investments.Count > 0)
                {
                    var next = investments.OrderByDescending(project => ctx.CanPayTransaction(project.Tx))
                        .ThenBy(project => project.Priority).ThenBy(project => RanchInvestmentGold(project.Tx)).First();
                    HoldInvestment(next.Id, next.Name, next.Tx, "Ranch upgrade");
                    return;
                }
                if (futurePrice?.Items != null)
                {
                    foreach (var cost in futurePrice.Items.GroupBy(entry => entry.Item))
                    {
                        int quantity = (int)Math.Min(int.MaxValue, cost.Sum(entry => (long)entry.Quantity));
                        if (quantity <= 0) continue;
                        // Retain materials only. No helper assignment, active investment, or queued GP.
                        cache.RanchHeldItems[cost.Key] = Math.Max(cache.RanchHeldItems.GetValueOrDefault(cost.Key), quantity);
                        cache.RanchHeldReasons[cost.Key] = "Future ranch upgrade (not currently reachable)";
                    }
                }
                return;
            }
            var starter = FindRanchStarterInvestment(ctx);
            if (starter == null) return;
            HoldInvestment(starter.Id, starter.Name, starter.Transaction, "Enclosure startup", starter.Mandatory);
            if (starter.Feed.Count > 0)
            {
                // Startup purchase money is for the enclosure or animal, not optional feed stock.
                // Feed follows the normal reserve policy while helpers gather its inputs.
                using var feedBudget = AutomationBudget.Enter(ranch.Id, cache.PlannedUpgradeGold);
                RequestItems(starter.Feed, "Starter feed", policy.BuyFeed && policy.AllowGold);
            }
        }

        private sealed record RanchStarterInvestment(string Id, string Name, InventoryWalletTransaction Transaction,
            IReadOnlyList<(Item Item, int Quantity)> Feed, bool Mandatory = true);

        private static RanchStarterInvestment? FindRanchStarterInvestment(AutoContext ctx)
        {
            var settings = AutomationConfigStore.Settings;
            if (ctx.Cache.Ranching is not { } ranch || !ctx.IsEntityUnlocked(ranch) || !ctx.AutoPrepare
                || !AutomationConfigStore.IsSkillEnabled(ranch.Id) || settings.Ranching is not { } policy)
                return null;
            var sites = ranch.Passive.ActiveLand.Values.OrderBy(site => site.Land.Id, StringComparer.Ordinal).ToArray();
            bool hasStarterLand = sites.Any(site => site.IsPurchased);
            bool hasStarterEnclosure = sites.Any(site => site.ActiveEnclosure?.CurrentEnclosure != null);
            bool hasStarterAnimal = SkillAutomationHandlers.RanchStarterAnimalsComplete(ranch, policy);
            if (hasStarterLand && hasStarterEnclosure && hasStarterAnimal) return null;
            var noFeed = Array.Empty<(Item Item, int Quantity)>();
            if (!hasStarterLand)
            {
                if (!policy.BuyLand) return null;
                var land = sites.FirstOrDefault(site => !site.IsPurchased && site.Land.Costs != null
                    && AutoContext.AreMet(site.Land.Requirements) && AutoContext.AreMet(site.Land.DisplayRequirements));
                return land?.Land.Costs == null ? null : new(land.Land.Id, land.Land.DisplayName?.Text ?? land.Land.LocalId,
                    ranch.Passive.GetBuildCostsTransaction(land.Land.Costs), noFeed);
            }
            if (!hasStarterEnclosure)
            {
                if (!policy.UpgradeEnclosures) return null;
                var starterSite = sites.FirstOrDefault(land => land.IsPurchased && land.ActiveEnclosure?.CurrentEnclosure == null);
                var firstEnc = starterSite?.DummyActiveEnclosures.Keys
                    .Where(type => AutoContext.AreMet(type.Requirements) && AutoContext.AreMet(type.DisplayRequirements)
                        && AutoContext.AreMet(type.Category.Requirements) && AutoContext.AreMet(type.Category.DisplayRequirements)
                        && (!ranch.Passive.FirstEnclosureCache.TryGetValue(type, out var first) || first == type)
                        && type.Costs != null)
                    .OrderBy(type => AutomationBudget.GoldCost(type.Costs?.Currencies))
                    .ThenBy(type => type.Id, StringComparer.Ordinal).FirstOrDefault();
                return firstEnc?.Costs == null ? null : new(firstEnc.Id, firstEnc.DisplayName?.Text ?? firstEnc.LocalId,
                    ranch.Passive.GetBuildCostsTransaction(firstEnc.Costs), noFeed);
            }
            if (!policy.BuyAnimals) return null;
            var pen = sites.Select(land => land.ActiveEnclosure).FirstOrDefault(enc => enc?.CurrentEnclosure != null
                && enc.ActiveAnimals.Count < Math.Ceiling(enc.CurrentEnclosure.AnimalLimit * policy.FillPercent / 100.0));
            if (pen?.CurrentEnclosure == null) return null;
            var animal = pen.CurrentEnclosure.Animals
                .Where(a => AutoContext.AreMet(a.Requirements) && AutoContext.AreMet(a.DisplayRequirements)
                    && a.ShowInMilestones && (string.IsNullOrEmpty(policy.AnimalId) || policy.AnimalId == a.Id)
                    && pen.CanAddNewAnimal(a) && pen.DummyActiveAnimals.ContainsKey(a))
                .OrderBy(a => AutomationBudget.GoldCost(a.PurchaseCosts?.Currencies))
                .ThenBy(a => a.Id, StringComparer.Ordinal).FirstOrDefault();
            if (animal == null) return null;
            var feed = policy.RestockFeed && pen.DummyActiveAnimals.TryGetValue(animal, out var dummy)
                ? dummy.Stats.Eats.Values.Select(node => (node.Value.Item, node.Value.Quantity * Math.Clamp(policy.FeedCycles, 1, 12))).ToArray()
                : noFeed;
            return new(animal.Id, animal.DisplayName?.Singular ?? animal.LocalId, pen.GetAnimalCosts(animal), feed, !SkillAutomationHandlers.RanchHasPurchasedAnyAnimal(ranch));
        }

        private static long RanchInvestmentGold(InventoryWalletTransaction tx) =>
            tx.Currencies.TotalCurrency.Where(pair => pair.Key.LocalId == "GoldPieces" && pair.Value < 0).Sum(pair => -pair.Value);

        /// <summary>
        /// burns spare blessed fuel that is already in the bank whenever Prayer and Auto-Refill Prayer are on and
        /// the points run low, whatever the Focus is. Nothing is gathered or bought for it (only a combat, Prayer or
        /// Slayer Focus may do that), and it starts at three quarters of the target so Firemaking is not switched back and
        /// forth for single points. While it can run, Auto-Bury only holds the lower half of the target.
        /// </summary>
        internal static void PlanStockedPrayerFuel(AutoContext ctx, string? focusSkillId, Dictionary<string, FocusSupplyRequest> overrides)
        {
            const string prayerId = "MelvorBase:Prayer";
            var cache = ctx.Cache;
            var settings = AutomationConfigStore.Settings;
            cache.StockedPrayerFuel = null;
            if (!settings.AutoBurnBlessedFuel || !AutomationConfigStore.IsSkillEnabled(prayerId) || cache.Firemaking is not { } fire
                || fire.Id == focusSkillId || ctx.Combat == null
                || CombatFocusAutomation.GetPrayerCurrency(ctx.Combat, null) is not { } currency) return;
            bool assigned = overrides.TryGetValue(fire.Id, out var current);
            if (assigned && !(current!.Objective == "Prayer supply" && current.Ready)) return;
            if (!assigned && !CanAssignCombatHelper(ctx, fire.Id)) return;
            var recipe = fire.Action.ActiveRecipes.Values
                .Where(candidate => candidate.Recipe.CurrencyReward is { Quantity: > 0 } reward && reward.Currency == currency
                    && CombatFocusAutomation.PrayerFuelAllowed(candidate, settings)
                    && SkillAutomationHandlers.CheckRecipeUnlocked(candidate.Recipe.Requirements, candidate.Recipe.DisplayRequirements,
                        candidate.Recipe.ShowInMilestones, candidate.Category?.Requirements, candidate.Category?.DisplayRequirements)
                    && candidate.Recipe.Ingredients?.Currencies.Any() != true
                    && SkillAutomationHandlers.GetCraftingItemCosts(candidate).All(cost => !ctx.IsBankItemLocked(cost.Item)
                        && ctx.GetSpendableItemCount(cost.Item) >= cost.Quantity))
                // The most plentiful fuel goes first, so a small top-up never spends the scarce cores.
                .OrderByDescending(candidate => SkillAutomationHandlers.GetCraftingItemCosts(candidate)
                    .Min(cost => ctx.GetSpendableItemCount(cost.Item) / Math.Max(1, cost.Quantity)))
                .ThenBy(candidate => candidate.Recipe.Id, StringComparer.Ordinal)
                .FirstOrDefault();
            if (recipe == null) return;
            cache.StockedPrayerFuel = currency;
            if (assigned) return;
            long points = ctx.GetCurrencyCount(currency);
            int target = settings.PrayerPointTarget;
            bool burning = fire.Action.IsStarted && fire.Action.CreatingRecipe?.Recipe.CurrencyReward?.Currency == currency;
            if (points >= target || (!burning && points > target * 3L / 4)) return;
            overrides[fire.Id] = new FocusSupplyRequest
            {
                ForSkillId = prayerId, ForSkillName = "Prayer", Objective = "Prayer supply",
                ActionName = recipe.Recipe.DisplayName?.Text ?? "", TargetCurrency = currency,
                TargetQuantity = target, PreferredRecipeId = recipe.Recipe.Id, Ready = true
            };
        }

        private static void PlanPrayerReserve(AutoContext ctx, Dictionary<string, FocusSupplyRequest> overrides,
            HashSet<Item> visited)
        {
            const string prayerId = "MelvorBase:Prayer";
            if (ctx.Combat == null || CombatFocusAutomation.GetPrayerCurrency(ctx.Combat, null) is not { } currency)
                return;
            int target = AutomationConfigStore.Settings.PrayerPointTarget;
            long remaining = target - ctx.GetCurrencyCount(currency);
            if (remaining <= target / 2 || overrides.Values.Any(request => request.ForSkillId == prayerId
                || request.TargetCurrency == currency || (request.TargetItem is { } item
                    && item.Capabilities.TryGet<BuryCapability>(out var bury) && bury.CurrencyGain.Currency == currency)))
                return;

            var bones = ctx.Cache.ItemByLocalId.Values
                .Where(item => item.Capabilities.TryGet<BuryCapability>(out var bury) && bury.CurrencyGain.Currency == currency
                    && bury.CurrencyGain.Quantity > 0 && !ctx.IsBankItemLocked(item) && AutomationConfigStore.AutoBuryAllowed(item))
                .Where(item => HasProducer(ctx, prayerId, item, nonCombatOnly: true)
                    && ctx.Cache.ProducersByItem[item].Any(source => !overrides.ContainsKey(source.SkillEntityId)
                        && CanAssignCombatHelper(ctx, source.SkillEntityId) && IsSourceUnlockedAndSafe(ctx, source)))
                .OrderByDescending(item => ctx.Cache.ProducersByItem[item].Any(source => !overrides.ContainsKey(source.SkillEntityId)
                    && CanAssignCombatHelper(ctx, source.SkillEntityId) && IsSourceUnlockedAndSafe(ctx, source)
                    && (source.Payload is not ActiveHuntingAnimal animal || CanTrackOrBuyTrap(ctx, animal))))
                .ThenByDescending(item => item.Capabilities.Get<BuryCapability>()!.CurrencyGain.Quantity)
                .FirstOrDefault();
            if (bones == null) return;
            long reward = bones.Capabilities.Get<BuryCapability>()!.CurrencyGain.Quantity;
            int count = (int)Math.Clamp(Math.Ceiling(remaining / (double)reward), 1, 200);
            ResolveItemSupply(ctx, prayerId, "Prayer", bones, count + ctx.ReservedItemCount(bones),
                visited, overrides, 0, skipCombatSources: true, objective: "Prayer Point reserve", allowPurchases: false);
        }

        private static void PlanFarmingSeeds(AutoContext ctx, FarmingEntity farm, FarmingControls controls,
            Dictionary<string, FocusSupplyRequest> overrides, HashSet<Item> visited)
        {
            overrides.TryGetValue(farm.Id, out var assignment);
            using var budget = AutomationBudget.Enter(farm.Id, ctx.Cache.PlannedUpgradeGold);
            var tasks = assignment == null && AutomationConfigStore.Settings.WorkTowardGuildRanks
                ? SkillAutomationHandlers.FarmingTaskPlan(ctx, farm, controls)
                : (Task: (ActiveMasteryGuildTask?)null, Crops: Array.Empty<FarmingRecipe>(), Compost: (Item?)null);
            var eligibility = _currentCanAssignSkill;
            var focus = AutomationConfigStore.Settings.FocusSkillId;
            int previousClass = _ledger.Class;
            if (tasks.Task != null)
            {
                _ledger.Class = 1;
                _currentCanAssignSkill = id => id != focus && (eligibility?.Invoke(id) ?? true);
            }
            try
            {
            if (tasks.Compost is { } compost && controls.Compost && !ctx.IsBankItemLocked(compost)
                && ctx.GetUsableItemCount(compost) <= controls.CompostReserve)
                ResolveItemSupply(ctx, farm.Id, "Farming", compost, controls.CompostReserve + 1, visited,
                    overrides, 0, skipCombatSources: true, objective: "Farming Mastery task", allowPurchases: false);
            if (tasks.Task?.Task.TriggerGoal is GamesByMalcs.Melvor2.Entities.Farming.Triggers.AutomationCostsConsumedTrigger farmCost
                && farmCost.Item is { } extraItem && extraItem != tasks.Compost && !ctx.IsBankItemLocked(extraItem)
                && ctx.GetUsableItemCount(extraItem) <= controls.SeedReserve)
                ResolveItemSupply(ctx, farm.Id, "Farming", extraItem, controls.SeedReserve + 1, visited,
                    overrides, 0, skipCombatSources: true, objective: "Farming Mastery task", allowPurchases: controls.BuySeeds);
            int plantingBuffer = Math.Clamp(controls.MinPlantingsReserve, 0, 100);
            foreach (var category in farm.Passive.ActiveCategories.Values)
            {
                int empty = category.Plots.Count(plot => plot.IsPurchased && plot.State.CanPlant && !plot.CanHarvest);
                var ranked = SkillAutomationHandlers.RankCategoryRecipes(ctx, farm, category, controls, assignment, false).ToArray();
                var taskCrops = ranked.Where(tasks.Crops.Contains).ToArray();
                var crops = taskCrops.Length > 0 ? taskCrops : ranked;
                if (crops.Length == 0) continue;

                // Protect and source at least MinPlantingsReserve plantings for Focus-requested or Farming-focused crops.
                var focusCrop = assignment != null || string.Equals(focus, farm.Id, StringComparison.OrdinalIgnoreCase)
                    ? crops[0]
                    : crops.FirstOrDefault(crop => ctx.ReservedItemCount(crop.Product.Item) + ctx.ReservedRecipeItemCount(crop.Product.Item) > 0);
                if (plantingBuffer > 0 && focusCrop?.Ingredients != null)
                {
                    foreach (var cost in focusCrop.Ingredients.Items.GroupBy(c => c.Item))
                    {
                        if (ctx.IsBankItemLocked(cost.Key)) continue;
                        int bufQty = (int)Math.Min(int.MaxValue, cost.Sum(c => (long)c.Quantity) * plantingBuffer);
                        if (bufQty > 0 && ctx.Cache.ReservedFocusItems.GetValueOrDefault(cost.Key) < bufQty)
                            ctx.Cache.ReservedFocusItems[cost.Key] = bufQty;
                    }
                }

                // CompostBins use bulky mining/farming batches (e.g. Coal x420) rather than seed buffers;
                // only source for CompostBins when explicitly targeted by an active Mastery Guild task.
                if (category.Data.LocalId == "CompostBins" && taskCrops.Length == 0) continue;
                if (empty == 0 && plantingBuffer == 0) continue;
                bool hasReadyCrop = empty > 0 && crops.Any(crop =>
                {
                    if (category.Data.LocalId == "CompostBins"
                        && !SkillAutomationHandlers.IsCompostInputSafe(ctx, crop, tasks.Crops.Contains(crop)))
                        return false;
                    return SkillAutomationHandlers.CanPlantWithReserve(ctx, crop.Ingredients,
                        category.Data.LocalId == "CompostBins" ? 0 : controls.SeedReserve);
                });
                if (hasReadyCrop && plantingBuffer == 0 && focusCrop == null && tasks.Task == null) continue;
                focusCrop = assignment != null || string.Equals(focus, farm.Id, StringComparison.OrdinalIgnoreCase)
                    ? crops[0]
                    : crops.FirstOrDefault(crop => crop.Product.Quantity > 0
                        && ctx.ReservedItemCount(crop.Product.Item) + ctx.ReservedRecipeItemCount(crop.Product.Item) > 0);
                var candidate = hasReadyCrop
                    ? (focusCrop ?? crops[0])
                    : (crops.FirstOrDefault(crop => crop.Ingredients?.Items.Any(cost =>
                        HasProducer(ctx, farm.Id, cost.Item, nonCombatOnly: true)
                        || (ctx.AutoOpenOpenables && ctx.GetOpenableContainersFor(cost.Item).Any(container =>
                            HasProducer(ctx, farm.Id, container, nonCombatOnly: true)))) == true) ?? crops[0]);
                if (candidate.Ingredients == null) continue;
                int plotsToCover = Math.Max(plantingBuffer, Math.Min(category.Data.LocalId is "Trees" or "Orchard" ? 1 : 3, empty));
                if (hasReadyCrop && plotsToCover <= 0) continue;
                foreach (var cost in candidate.Ingredients.Items.GroupBy(cost => cost.Item))
                {
                    if (ctx.IsBankItemLocked(cost.Key)) continue;
                    int reserveBase = category.Data.LocalId == "CompostBins" ? 0 : controls.SeedReserve;
                    int target = (int)Math.Min(int.MaxValue,
                        cost.Sum(item => (long)item.Quantity) * plotsToCover + reserveBase + ctx.ReservedItemCount(cost.Key));
                    if (ctx.GetUsableItemCount(cost.Key) >= target) continue;
                    if (hasReadyCrop && target <= reserveBase + ctx.ReservedItemCount(cost.Key)) continue;
                    // Tree and Orchard seeds are rare Woodcutting side drops; request only the next usable unit.
                    if (category.Data.LocalId is "Trees" or "Orchard")
                        target = Math.Min(target, QuestGainStockTarget(ctx.GetUsableItemCount(cost.Key), 1));
                    ResolveItemSupply(ctx, farm.Id, "Farming", cost.Key, target, visited, overrides,
                        0, skipCombatSources: true, objective: "Seeds for " + (candidate.DisplayName?.Text ?? candidate.LocalId),
                        allowPurchases: controls.BuySeeds, allowGrainMill: false);
                }
            }
            }
            finally { _currentCanAssignSkill = eligibility; _ledger.Class = previousClass; }
        }

        private static bool HasProducer(AutoContext ctx, string focusId, Item item, bool nonCombatOnly)
        {
            if (!ctx.Cache.ProducersByItem.TryGetValue(item, out var sources)) return false;
            return sources.Any(source => source.SkillEntityId != focusId && (_currentCanAssignSkill?.Invoke(source.SkillEntityId) ?? true)
                && PullMath.PassiveHelperAllowed(source.SkillEntityId, _ledger.Class)
                && (!nonCombatOnly || !CombatFocusAutomation.CombatIdsSet.Contains(source.SkillEntityId))
                && !IsMiningSideDropUnavailable(source, item)
                && IsSourceUnlockedAndSafe(ctx, source)
                && !IsUnrealisticDrop(source)
                && HasReachableSupply(ctx, focusId, source.Ingredients, nonCombatOnly: nonCombatOnly));
        }

        private static void ResolveLockedSkillFocus(
            AutoContext ctx,
            GameEntity targetSkill,
            Dictionary<string, FocusSupplyRequest> overrides,
            HashSet<string> visitedSkills,
            out List<string> reqLabels)
        {
            reqLabels = new List<string>();
            if (!visitedSkills.Add(targetSkill.Id)) return;
            if (!ctx.Cache.NavOptions.TryGetValue(targetSkill.Id, out var navOpt)) return;

            string targetName = targetSkill.DisplayName?.Text ?? targetSkill.LocalId;
            var unmet = new List<Condition>();
            CollectUnmetConditions(navOpt.Requirements, unmet);
            CollectUnmetConditions(navOpt.DisplayRequirements, unmet);

            foreach (var cond in unmet)
            {
                switch (cond)
                {
                    case LevelCondition lc when lc.Component?.Entity != null:
                    {
                        var helperEnt = lc.Component.Entity;
                        if (helperEnt.Id.Equals(targetSkill.Id, StringComparison.OrdinalIgnoreCase)) break;
                        reqLabels.Add($"{helperEnt.LocalId} Lv{lc.Level}");
                        if (!ctx.IsEntityUnlocked(helperEnt))
                        {
                            ResolveLockedSkillFocus(ctx, helperEnt, overrides, visitedSkills, out var nestedReqs);
                            foreach (var nr in nestedReqs) reqLabels.Add(nr);
                            break;
                        }
                        string ovKey = CombatIds.Contains(helperEnt.LocalId) ? "MelvorBase:Attack" : helperEnt.Id;
                        if ((_currentCanAssignSkill?.Invoke(ovKey) ?? true) && !overrides.ContainsKey(ovKey))
                        {
                            overrides[ovKey] = new FocusSupplyRequest
                            {
                                ForSkillName = $"Unlock:{targetName}",
                                TrainBestXpForLevel = lc.Level
                            };
                        }
                        break;
                    }
                    case ItemStatisticCondition isc when isc.Item != null:
                    {
                        int needQty = Math.Max(1, (int)Math.Ceiling(isc.Value));
                        reqLabels.Add($"{needQty}x {isc.Item.DisplayName?.Singular ?? isc.Item.LocalId}");
                        ResolveItemSupply(ctx, targetSkill.Id, $"Unlock:{targetName}", isc.Item, needQty, new HashSet<Item>(), overrides, depth: 0);
                        break;
                    }
                    case FarmingRecipeHarvestedStatisticCondition frc when frc.Recipe != null:
                    {
                        string recName = frc.Recipe.DisplayName?.Text ?? frc.Recipe.LocalId;
                        reqLabels.Add($"Harvest {recName}");
                        if (ctx.Cache.SkillById.TryGetValue("MelvorBase:Farming", out var farmEnt)
                            && ctx.IsEntityUnlocked(farmEnt)
                            && (_currentCanAssignSkill?.Invoke(farmEnt.Id) ?? true)
                            && !overrides.ContainsKey(farmEnt.Id))
                        {
                            overrides[farmEnt.Id] = new FocusSupplyRequest
                            {
                                ForSkillName = $"Unlock:{targetName}",
                                TargetItem = frc.Recipe.Product?.Item,
                                TargetQuantity = Math.Max(1, (int)Math.Ceiling(frc.Value)),
                                PreferredRecipeId = frc.Recipe.Id
                            };
                        }
                        break;
                    }
                    case HuntingAnimalStatisticCondition hac when hac.Animal != null:
                    {
                        string anName = hac.Animal.DisplayName?.Text ?? hac.Animal.LocalId;
                        reqLabels.Add($"Hunt {anName}");
                        if (ctx.Cache.SkillById.TryGetValue("MelvorBase:Hunting", out var huntEnt)
                            && ctx.IsEntityUnlocked(huntEnt)
                            && (_currentCanAssignSkill?.Invoke(huntEnt.Id) ?? true)
                            && !overrides.ContainsKey(huntEnt.Id))
                        {
                            overrides[huntEnt.Id] = new FocusSupplyRequest
                            {
                                ForSkillName = $"Unlock:{targetName}",
                                TargetHuntingAnimal = hac.Animal,
                                TargetQuantity = Math.Max(1, (int)Math.Ceiling(hac.Value))
                            };
                        }
                        break;
                    }
                    case EnemyStatisticCondition esc when esc.Enemy != null:
                    {
                        string enName = esc.Enemy.DisplayName?.Text ?? esc.Enemy.LocalId;
                        reqLabels.Add($"Defeat {enName}");
                        const string atkId = "MelvorBase:Attack";
                        if ((_currentCanAssignSkill?.Invoke(atkId) ?? true) && !overrides.ContainsKey(atkId))
                        {
                            overrides[atkId] = new FocusSupplyRequest
                            {
                                ForSkillName = $"Unlock:{targetName}",
                                TargetEnemy = esc.Enemy,
                                TargetQuantity = Math.Max(1, (int)Math.Ceiling(esc.Value))
                            };
                        }
                        break;
                    }
                    case CurrencyStatisticCondition csc when csc.Currency != null:
                    {
                        reqLabels.Add($"{csc.Value:N0} {csc.Currency.DisplayName?.Text ?? csc.Currency.LocalId}");
                        break;
                    }
                }
            }
        }

        /// <summary>The requirement groups that gate a gathering source: the action's own and its category or location's.</summary>
        private static (ConditionGroup? Requirements, ConditionGroup? Display, ConditionGroup? GateRequirements, ConditionGroup? GateDisplay)
            SourceGates(SupplySourceEntry src) => src.Payload switch
        {
            WoodcuttingTree t => (t.Recipe.Requirements, t.Recipe.DisplayRequirements, t.Category.Requirements, t.Category.DisplayRequirements),
            MiningRock r => (r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Category.Requirements, r.Category.DisplayRequirements),
            ActiveFishingRecipe f => (f.Recipe.Requirements, f.Recipe.DisplayRequirements, f.Location.Requirements, f.Location.DisplayRequirements),
            ActiveHuntingAnimal a => (a.Animal.Requirements, a.Animal.DisplayRequirements, a.Location?.Location.Requirements, a.Location?.Location.DisplayRequirements),
            ActiveThievingRecipe th => (th.Recipe.Requirements, th.Recipe.DisplayRequirements, th.Recipe.Category?.Requirements, th.Recipe.Category?.DisplayRequirements),
            _ => (null, null, null, null)
        };

        /// <summary>
        /// what an item- or quest-gated unlock still needs, or null when it isn't one. A gate with an unmet level
        /// is left to training (levels come first); items to own or gather are returned for helpers, and quests by name.
        /// </summary>
        internal static (List<(Item Item, int Quantity)> Items, List<string> Quests)? GatedUnlockNeeds(params ConditionGroup?[] groups)
        {
            var unmet = new List<Condition>();
            foreach (var group in groups) CollectUnmetConditions(group, unmet);
            if (unmet.Count == 0 || unmet.Any(condition => condition is LevelCondition)) return null;
            var items = new List<(Item, int)>();
            var quests = new List<string>();
            foreach (var condition in unmet)
            {
                switch (condition)
                {
                    case GamesByMalcs.Melvor2.Components.Actions.Conditions.ItemOwnedCondition owned when owned.Item != null:
                        items.Add((owned.Item, Math.Max(1, owned.Quantity)));
                        break;
                    case ItemStatisticCondition found when found.Item != null:
                        items.Add((found.Item, Math.Max(1, (int)Math.Ceiling(found.Value))));
                        break;
                    case GamesByMalcs.Melvor2.Entities.Quests.QuestCompleteCondition quest when quest.Quest != null:
                        quests.Add(quest.Quest.DisplayName?.Text ?? quest.Quest.Id);
                        break;
                    default:
                        return null; // something the mod can't pursue (e.g. a statistic or a purchase)
                }
            }
            return items.Count + quests.Count > 0 ? (items, quests) : null;
        }

        /// <summary>
        /// the focus skill's next visible activity, location or combat area that is locked only by items or quests.
        /// Its items are requested from helpers (opportunistic class 3, after the focus goal and practice), and a quest
        /// gate is named in the Focus plan so the player can pick it in the Quest panel. Returns the note shown, or "".
        /// </summary>
        private static string PlanGatedUnlocks(AutoContext ctx, GameEntity focusEntity, GameEntity? training,
            Dictionary<string, FocusSupplyRequest> overrides)
        {
            var cache = ctx.Cache;
            var now = ModClock.UtcNow;
            // The scan walks every producer of the focus skill; the answer only changes with unlocks, so reuse it for 10 s.
            if (cache.GatedUnlockFor == focusEntity.Id && now - cache.LastGatedUnlockScanUtc < TimeSpan.FromSeconds(10))
                return PostGatedUnlock(ctx, focusEntity, cache.GatedUnlock, overrides);
            (string Name, List<(Item Item, int Quantity)> Items, List<string> Quests)? gate = null;
            bool combatFocus = CombatIds.Contains(focusEntity.LocalId) || training?.Id == focusEntity.Id;
            if (combatFocus && ctx.Combat is { } combat)
            {
                foreach (var area in combat.Areas.ActiveAreas.Keys)
                {
                    if (area == null || AutoContext.AreMet(area.UnlockRequirements) || !AutoContext.AreMet(area.DisplayRequirements)) continue;
                    if (GatedUnlockNeeds(area.UnlockRequirements) is not { } needs) continue;
                    gate = (area.DisplayName?.Text ?? area.LocalId, needs.Items, needs.Quests);
                    break;
                }
            }
            else
            {
                foreach (var sources in cache.ProducersByItem.Values)
                {
                    foreach (var src in sources)
                    {
                        if (!src.SkillEntityId.Equals(focusEntity.Id, StringComparison.OrdinalIgnoreCase)) continue;
                        var (req, display, gateReq, gateDisplay) = SourceGates(src);
                        if (req == null && gateReq == null) continue;
                        if (!AutoContext.AreMet(display) || !AutoContext.AreMet(gateDisplay)) continue;
                        if (AutoContext.AreMet(req) && AutoContext.AreMet(gateReq)) continue;
                        if (GatedUnlockNeeds(req, gateReq) is not { } needs) continue;
                        gate = (DescribeSourceName(src), needs.Items, needs.Quests);
                        break;
                    }
                    if (gate != null) break;
                }
            }
            cache.GatedUnlockFor = focusEntity.Id;
            cache.LastGatedUnlockScanUtc = now;
            cache.GatedUnlock = gate;
            return PostGatedUnlock(ctx, focusEntity, gate, overrides);
        }

        private static string PostGatedUnlock(AutoContext ctx, GameEntity focusEntity,
            (string Name, List<(Item Item, int Quantity)> Items, List<string> Quests)? gate, Dictionary<string, FocusSupplyRequest> overrides)
        {
            if (gate is not { } found) return string.Empty;
            int previous = _ledger.Class;
            _ledger.Class = 3;
            try
            {
                foreach (var (item, quantity) in found.Items)
                {
                    if (ctx.GetItemCount(item) >= quantity) continue;
                    ResolveItemSupply(ctx, focusEntity.Id, $"Unlock:{found.Name}", item, quantity + ctx.ReservedItemCount(item),
                        new HashSet<Item>(), overrides, depth: 0, objective: "Area unlock", allowPurchases: false);
                }
            }
            finally
            {
                _ledger.Class = previous;
            }
            var parts = new List<string>();
            foreach (var need in found.Items)
            {
                if (ctx.GetItemCount(need.Item) < need.Quantity
                    && !HasProducer(ctx, focusEntity.Id, need.Item, nonCombatOnly: false)
                    && FindRareBlockedSource(ctx, focusEntity.Id, need.Item, nonCombatOnly: false) is { } rare)
                    parts.Add(FormatTooRareNote(need.Item, rare));
                else
                    parts.Add($"{need.Quantity:N0} {need.Item.DisplayName?.Singular ?? need.Item.LocalId}");
            }
            foreach (string quest in found.Quests) parts.Add($"quest {quest}");
            return $"Unlock {found.Name} · needs {string.Join(", ", parts)}";
        }

        /// <summary>Completion Log requests per plan: a few at a time keeps helpers on their own work most of the time.</summary>
        internal const int CompletionRequestsPerPlan = 3;

        /// <summary>Only completed, reachable work gates endgame collection. The skill level cap is irrelevant.</summary>
        internal static bool CompletionSkillFinished(AutoContext ctx, GameEntity skill)
        {
            if (!ctx.IsEntityUnlocked(skill) || skill.LocalId == "Hitpoints") return false;
            if (AutomationConfigStore.GetManualTarget(skill.Id) is { } pin && pin is not ("BEST_XP" or "BEST_GP"))
                return false;
            if (skill is IMasteryGuildEntity { MasteryGuild: { } guild })
            {
                foreach (var category in AutoContext.GetOrderedCategories(guild))
                {
                    if (!AutoContext.AreMet(category.Category.Requirements)) continue;
                    foreach (var task in SkillAutomationHandlers.GetOrderedTasksForSkill(ctx, skill, category))
                    {
                        var item = AutoContext.ExtractTargetItem(task);
                        if (item != null && AutoContext.ClassifyTaskForSkill(skill, task) == TaskKind.ConcreteDrop)
                        {
                            if (ctx.GetUsableItemCount(item) > 0) return false;
                            if (ctx.Cache.ProducersByItem.TryGetValue(item, out var sources))
                            {
                                bool reachable = sources.Any(source =>
                                    (source.SkillEntityId == skill.Id || CombatFocusAutomation.CombatIdsSet.Contains(skill.Id)
                                        && CombatFocusAutomation.CombatIdsSet.Contains(source.SkillEntityId))
                                    && IsSourceUnlockedAndSafe(ctx, source) && !IsUnrealisticDrop(source)
                                    && HasReachableSupply(ctx, skill.Id, source.Ingredients));
                                if (!reachable) continue;
                            }
                            else continue;
                        }
                        // Unrecognized or non-item objectives must remain the skill's own work, never assume finished.
                        return false;
                    }
                }
                if (MasteryGuildGoals.Goals.ContainsKey(skill.Id)) return false;
            }
            if (FindShopUpgradeCandidates(ctx, skill, AutomationConfigStore.IsSkillEnabled).Count > 0) return false;
            if (InspectPassiveExpansion(ctx, skill).Pending) return false;
            if (CombatFocusAutomation.CombatIdsSet.Contains(skill.Id))
            {
                bool gearPending = false;
                CombatFocusAutomation.CollectCombatFocusDemands(ctx, skill, AutomationConfigStore.IsSkillEnabled("MelvorBase:Prayer"),
                    (_, _) => gearPending = true, (_, _, _) => { }, includeSupport: false, includeUpgrades: true, applyUpgrades: false);
                if (gearPending) return false;
            }
            return true;
        }

        /// <summary>Class 3 completion jobs never preempt tasks, quest, focus or upkeep. Rare drops are
        /// allowed here only after the source skill passes the endgame gate.</summary>
        private static void PlanCompletionItems(AutoContext ctx, string? focusSkillId, Dictionary<string, FocusSupplyRequest> overrides)
        {
            var cache = ctx.Cache;
            var now = ModClock.UtcNow;
            CompletionTracker.Refresh(ctx.Game, cache, now);
            if (cache.CompletionMissingItems.Count == 0) return;
            var training = SelectedCombatTraining(ctx, focusSkillId, AutomationConfigStore.IsSkillEnabled);
            bool combatFree = training != null && !CombatFocusAutomation.CombatIdsSet.Contains(focusSkillId ?? "")
                && !overrides.Values.Any(work => work.IsQuestWork && work.QuestCombatGoal != null)
                && !overrides.ContainsKey(training.Id);
            int previous = _ledger.Class;
            var normalEligibility = _currentCanAssignSkill;
            _ledger.Class = 3;
            try
            {
                if (now - cache.LastCompletionPickUtc >= CompletionTracker.RefreshInterval)
                {
                    cache.LastCompletionPickUtc = now;
                    cache.CompletionPicks.Clear();
                    cache.CompletionFinished.Clear();
                    foreach (var skill in cache.SkillEntities)
                        if (skill.Id != focusSkillId && !overrides.ContainsKey(skill.Id)
                            && (AutomationConfigStore.IsSkillEnabled(skill.Id)
                                || (normalEligibility?.Invoke(skill.Id) ?? true) && AutomationConfigStore.CanHelp(skill.Id))
                            && CompletionSkillFinished(ctx, skill))
                            cache.CompletionFinished.Add(skill.Id);
                    if (combatFree && training != null && cache.CompletionFinished.Contains(training.Id))
                        cache.CompletionFinished.Add("MelvorBase:CombatCollection");
                    cache.CompletionPicks.AddRange(cache.CompletionMissingItems
                        .Where(item => !ctx.IsBankItemLocked(item) && ctx.GetItemCount(item) == 0
                            && cache.ProducersByItem.ContainsKey(item))
                        .Select(item => (Item: item, Ms: cache.ProducersByItem[item]
                            .Where(source => Eligible(source) && IsSourceUnlockedAndSafe(ctx, source))
                            .Select(SourceUnitMs).DefaultIfEmpty(double.PositiveInfinity).Min()))
                        .Where(pick => double.IsFinite(pick.Ms)).OrderBy(pick => pick.Ms)
                        .Take(CompletionRequestsPerPlan).Select(pick => pick.Item));
                    if (!ctx.ReadOnly) TryBuyCompletionItem(ctx, cache);
                }

                bool Eligible(SupplySourceEntry source) => source.Kind == SupplySourceKind.CombatEnemy
                    ? combatFree && cache.CompletionFinished.Contains("MelvorBase:CombatCollection")
                    : !CombatFocusAutomation.CombatIdsSet.Contains(source.SkillEntityId)
                        && cache.CompletionFinished.Contains(source.SkillEntityId)
                        && PullMath.PassiveHelperAllowed(source.SkillEntityId, _ledger.Class)
                        && (PullMath.PassiveHelperSkills.Contains(source.SkillEntityId)
                            ? (AutomationConfigStore.IsSkillEnabled(source.SkillEntityId) || (normalEligibility?.Invoke(source.SkillEntityId) ?? true))
                            : AutomationConfigStore.IsSkillEnabled(source.SkillEntityId));

                _currentCanAssignSkill = id => id != focusSkillId && cache.CompletionFinished.Contains(id)
                    && (AutomationConfigStore.IsSkillEnabled(id) || (normalEligibility?.Invoke(id) ?? true));
                foreach (var item in cache.CompletionPicks)
                {
                    if (ctx.GetItemCount(item) > 0 || ctx.IsBankItemLocked(item)) continue;
                    var source = cache.ProducersByItem[item].Where(source => Eligible(source)
                        && IsSourceUnlockedAndSafe(ctx, source)).OrderBy(SourceUnitMs).FirstOrDefault();
                    if (source == null) continue;
                    if (source.Kind == SupplySourceKind.CombatEnemy && training != null
                        && training.Id != focusSkillId && !overrides.ContainsKey(training.Id) && !overrides.ContainsKey(source.SkillEntityId))
                    {
                        var (_, enemy) = ((CombatArea, Enemy))source.Payload;
                        overrides[training.Id] = new FocusSupplyRequest
                        {
                            ForSkillName = "Completion Log", TargetItem = item, TargetQuantity = 1,
                            TargetEnemy = enemy, Source = source, Ready = true, Objective = "Completion Log",
                            ActionName = (item.DisplayName?.Singular ?? item.LocalId) + " · ~" + FocusProgress.Estimate(SourceUnitMs(source))
                        };
                        combatFree = false;
                    }
                    else
                        ResolveItemSupply(ctx, focusSkillId ?? string.Empty, "Completion Log", item, 1,
                            new HashSet<Item>(), overrides, depth: 0, skipCombatSources: true,
                            objective: "Completion Log", allowPurchases: false);
                }
            }
            finally
            {
                _currentCanAssignSkill = normalEligibility;
                _ledger.Class = previous;
            }
        }

        private static void TryBuyCompletionItem(AutoContext ctx, StaticGameCache cache)
        {
            if (ctx.Shop?.Shop is not { } shop || ctx.Bank?.Inventory is not { } inventory
                || inventory.MaxStacks <= inventory.StackCount || cache.BankSpaceGoldNeeded > 0) return;
            long hold = AutomationBudget.AddReserve(
                AutomationBudget.AddReserve(Math.Max(ctx.ReservedUpgradeGold, Math.Max(cache.CachedFocusUpgradeReserve, cache.PlannedUpgradeGold)), cache.ActiveQuestGold),
                cache.RanchHeldGold);
            using var budget = AutomationBudget.Enter("MelvorBase:CompletionLog", hold);
            long spare = ctx.GetSpendableGold();
            if (spare <= 0) return;
            var candidate = cache.CompletionMissingItems.Where(item => !ctx.IsBankItemLocked(item)
                && ctx.GetItemCount(item) == 0 && shop.PurchaseableItems.ContainsKey(item))
                .SelectMany(item => shop.PurchaseableItems[item].Select(p => (Item: item, Purchase: p,
                    Gold: AutomationBudget.GoldCost(p.Costs.Currencies))))
                .Where(p => !p.Purchase.IsUpgrade && p.Gold > 0 && p.Gold <= spare
                    && p.Purchase.Costs.Items.Count == 0
                    && p.Purchase.Costs.Currencies.All(cost => cost.Currency.LocalId == "GoldPieces")
                    && AutoContext.AreMet(p.Purchase.Requirements) && AutoContext.AreMet(p.Purchase.DisplayRequirements)
                    && AutoContext.AreMet(p.Purchase.Category?.Requirements) && AutoContext.AreMet(p.Purchase.Category?.DisplayRequirements)
                    && shop.CapPurchaseQuantity(p.Purchase, 1) > 0)
                .OrderBy(p => p.Gold).FirstOrDefault();
            if (candidate.Purchase == null) return;
            if (shop.ProcessPurchase(candidate.Purchase, 1) == InventoryWalletTransactionResult.Success)
                Melvor2MultiSkill.ModLogger.Info($"Completion Log: bought {candidate.Item.LocalId} x{ctx.GetItemCount(candidate.Item)} for {candidate.Gold:N0} GP");
        }

        private static string DescribeSourceName(SupplySourceEntry src) => src.Payload switch
        {
            ActiveFishingRecipe f => f.Location.DisplayName?.Text ?? f.Recipe.DisplayName?.Text ?? "a fishing spot",
            ActiveHuntingAnimal a => a.Location?.Location.DisplayName?.Text ?? a.Animal.DisplayName?.Text ?? "a hunting area",
            WoodcuttingTree t => t.Recipe.DisplayName?.Text ?? "a tree",
            MiningRock r => r.Recipe.DisplayName?.Text ?? "a rock",
            ActiveThievingRecipe th => th.Recipe.DisplayName?.Text ?? "a target",
            _ => "an activity"
        };

        private static void CollectUnmetConditions(ConditionGroup? group, List<Condition> output)
        {
            if (group?.Conditions == null) return;
            foreach (var cond in group.Conditions)
            {
                if (cond != null && !cond.IsMet)
                    output.Add(cond);
            }
        }

        private sealed record ShopFocusPlan(ShopPurchase Purchase, string PayerId, string Owner,
            long GoldCost, bool MaterialsReady, bool CanProgress, bool HasReachableMaterials, double Benefit = 0);

        /// <summary>
        /// How much a purchase helps the skill it belongs to, from its native bonuses and the bonuses of any
        /// tool or equipment it provides, scored the same way as gear. Zero means no measurable automation benefit.
        /// </summary>
        private static double UpgradeBenefit(AutoContext ctx, ShopPurchase purchase, GameEntity? skill)
        {
            if (skill == null || purchase.Provides is not { } provides) return 0;
            string? mode = ctx.GetManualTarget(skill.Id);
            var cache = ctx.Cache;
            var now = ModClock.UtcNow;
            if (now - cache.UpgradeBenefitSince > TimeSpan.FromMinutes(1))
            {
                cache.UpgradeBenefits.Clear();
                cache.UpgradeBenefitSince = now;
            }
            var key = (purchase, skill.Id, mode);
            if (cache.UpgradeBenefits.TryGetValue(key, out double known)) return known;
            double result = ScoreUpgrade(ctx, provides, skill, mode);
            if (result <= 0 && skill.LocalId.Equals("Farming", StringComparison.OrdinalIgnoreCase))
            {
                string lid = purchase.LocalId ?? "";
                if (lid.Equals("GrainMill", StringComparison.OrdinalIgnoreCase)) result = 650;
                else if (lid.Contains("Hopper", StringComparison.OrdinalIgnoreCase)) result = 550;
                else if (lid.StartsWith("Sprinklers", StringComparison.OrdinalIgnoreCase)) result = 450;
                else if (lid.StartsWith("Farmhand", StringComparison.OrdinalIgnoreCase)) result = 90;
            }
            cache.UpgradeBenefits[key] = result;
            return result;
        }

        private static double ScoreUpgrade(AutoContext ctx, ShopPurchaseProvides provides, GameEntity skill, string? mode)
        {
            bool combat = CombatIds.Contains(skill.LocalId);
            double score = 0;
            try
            {
                score += SkillGearManager.ScoreModifierValues(provides.Bonuses, skill, combat, mode);
                if (provides.Items != null)
                {
                    foreach (var provided in provides.Items)
                    {
                        foreach (var tools in ctx.Cache.ToolbeltItemsBySlotType.Values)
                            foreach (var (item, tool) in tools)
                                if (item == provided.Item) score += SkillGearManager.ScoreModifierValues(tool.Bonuses, skill, combat, mode);
                        foreach (var (item, equipment, _) in ctx.Cache.AllEquipmentItems)
                            if (item == provided.Item) score += SkillGearManager.ScoreModifierValues(equipment.Bonuses, skill, combat, mode);
                    }
                }
            }
            catch
            {
                return 0;
            }
            return double.IsFinite(score) ? score : 0;
        }

        private static ShopFocusPlan? FindShopUpgrade(AutoContext ctx, GameEntity? focus, Func<string, bool> enabled) =>
            FindShopUpgradeCandidates(ctx, focus, enabled).FirstOrDefault();

        internal static double ScoreSkillShopUpgrade(AutoContext ctx, ShopPurchase purchase, GameEntity? skill) =>
            UpgradeBenefit(ctx, purchase, skill);

        internal static bool TryPurchaseShopUpgrade(
            AutoContext ctx,
            ShopComponent shop,
            ShopPurchase purchase,
            string payerId,
            long goldCost,
            string label,
            long reserveGold = 0,
            bool progression = true,
            bool skillUpgrade = false,
            bool allowUpcomingSpend = false)
        {
            if (ctx.ReadOnly || ModVersion.ReducedSafeMode) return false;
            if (goldCost >= Melvor2MultiSkill.SaveBackup.LargePurchaseGoldThreshold)
                Melvor2MultiSkill.SaveBackup.RequestPreActionBackup(ctx.Game, $"Shop upgrade ({label}, {goldCost:N0} GP)");
            using var budget = allowUpcomingSpend
                ? AutomationBudget.EnterAllowingUpcoming(payerId, reserveGold, progression: progression, skillUpgrade: skillUpgrade, allowUpcomingSpend: true)
                : AutomationBudget.Enter(payerId, reserveGold, progression: progression, skillUpgrade: skillUpgrade);
            if (shop.CapPurchaseQuantity(purchase, 1) > 0
                && shop.ProcessPurchase(purchase, 1) == InventoryWalletTransactionResult.Success)
            {
                ctx.Cache.LastGearEvalUtc = DateTime.MinValue;
                ctx.Cache.ClearFarmingCycleCache();
                ctx.Cache.LastFocusPlanKey = int.MinValue;
                ModNotifications.Post(NoticeLevel.Info, $"Purchased {label}.");
                return true;
            }
            return false;
        }

        private static List<ShopFocusPlan> FindShopUpgradeCandidates(AutoContext ctx, GameEntity? focus, Func<string, bool> enabled,
            List<ShopPurchase>? unreachable = null)
        {
            var shop = ctx.Shop?.Shop;
            if (shop == null) return new List<ShopFocusPlan>();
            string? focusName = focus?.DisplayName?.Text ?? focus?.LocalId;
            long gp = ctx.GetCurrencyCount(ctx.Cache.GoldCurrency);
            var candidates = new List<ShopFocusPlan>();
            foreach (var entry in ctx.Cache.SkillShopUpgrades)
            {
                var purchase = entry.Purchase;
                if (entry.IsGeneral || shop.IsPurchased(purchase)) continue;
                if (focus != null && !(focus.LocalId.Equals(entry.SkillLocalId, StringComparison.OrdinalIgnoreCase)
                    || (entry.IsCombat && CombatIds.Contains(focus.LocalId)))) continue;
                if (focus == null && (entry.SkillLocalId == null || !ctx.Cache.SkillById.TryGetValue(entry.SkillLocalId, out var entity)
                    || !enabled(entity.Id) || !ctx.IsEntityUnlocked(entity))) continue;
                if (!AutoContext.AreMet(purchase.Requirements) || !AutoContext.AreMet(purchase.DisplayRequirements)) continue;
                var category = purchase.Subcategory?.Category ?? purchase.Category;
                if (category != null && (!AutoContext.AreMet(category.Requirements) || !AutoContext.AreMet(category.DisplayRequirements))) continue;
                if (purchase.Costs.Items.Any(cost => ctx.IsBankItemLocked(cost.Item))) continue;

                string payer = focus?.Id ?? ctx.Cache.SkillById.GetValueOrDefault(entry.SkillLocalId ?? "")?.Id ?? "MelvorBase:Shop";
                long costGp = AutomationBudget.GoldCost(purchase.Costs.Currencies);
                if (costGp > 0 && payer == "MelvorBase:Ranching" && AutomationConfigStore.Settings.Ranching?.AllowGold == false)
                    continue;
                bool itemsReady = purchase.Costs.Items.GroupBy(cost => cost.Item)
                    .All(group => ctx.GetUsableItemCount(group.Key) >= group.Sum(cost => (long)cost.Quantity));
                bool otherReady = purchase.Costs.Currencies.All(cost =>
                    cost.Currency.LocalId == "GoldPieces" || ctx.GetCurrencyCount(cost.Currency) >= cost.Quantity);
                // Temporary quest assignments must not drop focused shop upgrade reserves or let
                // background gear upgrades hijack the focused upgrade worker while Mining runs a brief quest step.
                var prevAssign = _currentCanAssignSkill;
                bool immediateReachable = itemsReady || HasReachableSupply(ctx, focus?.Id ?? string.Empty, purchase.Costs);
                bool reachable = immediateReachable;
                if (!reachable && _upgradeCanAssignSkill != null && !ReferenceEquals(_upgradeCanAssignSkill, prevAssign))
                {
                    _currentCanAssignSkill = _upgradeCanAssignSkill;
                    try { reachable = HasReachableSupply(ctx, focus?.Id ?? string.Empty, purchase.Costs); }
                    finally { _currentCanAssignSkill = prevAssign; }
                }
                // An upgrade counts only when its materials are in the bank or can be made now. One whose items no
                // unlocked skill can produce yet is neither worked on nor reserved, so its costs don't lock the bank.
                if (!reachable)
                {
                    unreachable?.Add(purchase);
                    continue;
                }
                bool canPay = AutomationBudget.Available(payer, gp, progression: true) >= costGp;
                if (focus == null && !(itemsReady && otherReady && canPay)) continue;
                var owner = focus ?? (entry.SkillLocalId != null ? ctx.Cache.SkillEntities.FirstOrDefault(skill => skill.LocalId == entry.SkillLocalId) : null);
                candidates.Add(new ShopFocusPlan(purchase, payer, focusName ?? entry.SkillLocalId ?? "Shop",
                    costGp, itemsReady && otherReady, otherReady && ((itemsReady && canPay) || (!itemsReady && reachable)), reachable,
                    UpgradeBenefit(ctx, purchase, owner)));
            }

            // Keep the current upgrade until it is bought or ceases to be eligible.
            // Upgrades with a measurable benefit to the skill come before ones with none; within each group the
            // existing readiness and cheapest-first order applies.
            return candidates.OrderByDescending(p => p.Purchase.Id == ctx.Cache.CachedFocusShopTargetId)
                .ThenByDescending(p => p.CanProgress)
                .ThenByDescending(p => p.Benefit > 0.01)
                .ThenByDescending(p => p.HasReachableMaterials)
                .ThenByDescending(p => p.MaterialsReady)
                .ThenBy(p => p.GoldCost)
                .ThenBy(p => p.Purchase.Id, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// Reserves the item costs of every other eligible upgrade for the focused skill (only upgrades whose
        /// materials are in the bank or can be made now), so other automation
        /// doesn't sell or consume them while helpers work on the first upgrade. Items feeding the current
        /// assignments stay spendable, so a later upgrade can never block the one being worked on.
        /// </summary>
        internal static void ReserveRemainingUpgrades(AutoContext ctx, GameEntity skill, Func<string, bool> enabled,
            Dictionary<string, FocusSupplyRequest> overrides)
        {
            var inputs = new HashSet<Item>();
            foreach (var request in overrides.Values)
            {
                if (request.TargetItem != null) inputs.Add(request.TargetItem);
                if (request.Source?.Ingredients?.Items is { } items)
                    foreach (var cost in items) inputs.Add(cost.Item);
            }
            if (ctx.Cache.ReservedFocusItems != null)
                foreach (var item in ctx.Cache.ReservedFocusItems.Keys) inputs.Add(item);
            if (ctx.Cache.FocusOwnTargets != null)
                foreach (var item in ctx.Cache.FocusOwnTargets.Keys) inputs.Add(item);
            if (ctx.Cache.ReservedRecipeItems != null)
                foreach (var item in ctx.Cache.ReservedRecipeItems.Keys) inputs.Add(item);
            string? active = ctx.Cache.CachedFocusShopTargetId;
            var upcoming = ctx.Cache.ReservedUpcomingItems;
            if (upcoming == null) return;
            foreach (var plan in FindShopUpgradeCandidates(ctx, skill, enabled))
            {
                if (plan.Purchase.Id == active) continue;
                if (plan.GoldCost > 0)
                    ctx.Cache.UpcomingUpgradeGold[plan.Purchase.DisplayName?.Text ?? plan.Purchase.Id] = plan.GoldCost;
                foreach (var cost in plan.Purchase.Costs.Items)
                {
                    if (inputs.Contains(cost.Item)) continue;
                    int previous = upcoming.GetValueOrDefault(cost.Item);
                    upcoming[cost.Item] = (int)Math.Min(int.MaxValue, (long)previous + cost.Quantity);
                    ctx.Cache.RecordUpcomingOwner(cost.Item, plan.Purchase.DisplayName?.Text ?? plan.Purchase.LocalId, cost.Quantity);
                    int target = (int)Math.Min(int.MaxValue, (long)ctx.ReservedItemCount(cost.Item) + ctx.QuestReservedItemCount(cost.Item));
                    // Secondary requests do not buy inputs or occupy #1 focus work; when Upgrade focus waits on
                    // helpers, allow the focused skill itself to prepare its own upcoming upgrade materials.
                    if (ctx.GetUsableItemCount(cost.Item) < target
                        && ctx.Cache.ProducersByItem.TryGetValue(cost.Item, out var sources))
                    {
                        bool hasHelper = sources.Any(source => !string.Equals(source.SkillEntityId, skill.Id, StringComparison.OrdinalIgnoreCase)
                            && (_currentCanAssignSkill?.Invoke(source.SkillEntityId) ?? true));
                        bool hasOwn = ctx.Cache.CurrentFocusWork == FocusWork.Upgrades
                            && sources.Any(source => string.Equals(source.SkillEntityId, skill.Id, StringComparison.OrdinalIgnoreCase)
                                && !IsMiningSideDropUnavailable(source, cost.Item)
                                && IsSourceUnlockedAndSafe(ctx, source));
                        if (hasHelper || hasOwn)
                            ResolveItemSupply(ctx, skill.Id, plan.Owner, cost.Item, target, new HashSet<Item>(),
                                overrides, 0, objective: $"Upcoming upgrade: {plan.Purchase.DisplayName?.Text ?? plan.Purchase.LocalId}",
                                allowPurchases: false, allowGrainMill: false);
                    }
                }
            }
        }

        private static string PlanShopUpgrade(AutoContext ctx, ShopFocusPlan plan, Dictionary<string, FocusSupplyRequest> overrides,
            out long gpNeeded, out string name, bool allowHelpers = true)
        {
            name = plan.Purchase.DisplayName?.Text ?? plan.Purchase.LocalId;
            long gp = ctx.GetCurrencyCount(ctx.Cache.GoldCurrency);
            // Bank storage that is needed now comes first: its price is not available to the upgrade.
            long availableBalance = Math.Max(0, AutomationBudget.Available(plan.PayerId, gp, progression: true) - ctx.Cache.BankSpaceGoldNeeded);
            gpNeeded = Math.Max(0, plan.GoldCost - availableBalance);
            ctx.Cache.PlannedUpgradeGold = AutomationBudget.UpgradeReserve(plan.GoldCost);
            ctx.Cache.CachedFocusShopTargetId = plan.Purchase.Id;
            if (plan.Purchase.Costs?.Currencies != null)
            {
                foreach (var cost in plan.Purchase.Costs.Currencies)
                    if (cost.Currency != null && cost.Currency.LocalId != "GoldPieces" && cost.Quantity > 0)
                        ctx.Cache.PlannedUpgradeNonGoldCurrency[cost.Currency] =
                            ctx.Cache.PlannedUpgradeNonGoldCurrency.GetValueOrDefault(cost.Currency) + cost.Quantity;
            }
            if (plan.Purchase.Costs?.Items != null)
            foreach (var cost in plan.Purchase.Costs.Items)
            {
                int previous = ctx.Cache.ReservedFocusItems.GetValueOrDefault(cost.Item);
                ctx.Cache.ReservedFocusItems[cost.Item] = (int)Math.Min(int.MaxValue, (long)previous + cost.Quantity);
            }
            if (plan.MaterialsReady && availableBalance >= plan.GoldCost
                && ctx.Shop?.Shop is { } shop)
            {
                if (ctx.ReadOnly)
                    return $"Upgrade · {name} · Ready to buy";
                if (ModVersion.ReducedSafeMode)
                    return $"Safe mode · {name} paused";
                if (TryPurchaseShopUpgrade(ctx, shop, plan.Purchase, plan.PayerId, plan.GoldCost, name,
                    reserveGold: 0, progression: true, skillUpgrade: false))
                {
                    ctx.Cache.PlannedUpgradeGold = 0;
                    ctx.Cache.CachedFocusShopTargetId = null;
                    ctx.Cache.ReservedFocusItems.Clear();
                    gpNeeded = 0;
                    return $"Purchased {name}";
                }
            }

            if (!allowHelpers)
            {
                ctx.Cache.PlannedUpgradeGold = 0;
                ctx.Cache.CachedFocusShopTargetId = null;
                ctx.Cache.ReservedFocusItems.Clear();
                gpNeeded = 0;
                name = "";
                return "No funded shop upgrade";
            }

            if (gpNeeded > 0 && plan.MaterialsReady && ctx.Cache.GoldCurrency is { } gold)
            {
                var funder = new[] { ctx.Cache.Thieving?.Id, ctx.Cache.Agility?.Id }
                    .FirstOrDefault(id => id != null && (_currentCanAssignSkill?.Invoke(id) ?? false)
                        && !overrides.ContainsKey(id) && ctx.Cache.SkillById.TryGetValue(id, out var helper) && ctx.IsEntityUnlocked(helper));
                if (funder != null)
                    overrides.Add(funder, new FocusSupplyRequest
                    {
                        ForSkillName = plan.Owner, Objective = $"Fund {name}", ActionName = "Best Profit",
                        TargetCurrency = gold, TargetQuantity = (int)Math.Min(int.MaxValue, gp + Math.Min(gpNeeded, long.MaxValue - gp))
                    });
            }
            using var supplyBudget = AutomationBudget.Enter(plan.PayerId, ctx.Cache.PlannedUpgradeGold);
            string selfSkillId = !string.Equals(plan.PayerId, "MelvorBase:Shop", StringComparison.OrdinalIgnoreCase)
                ? plan.PayerId : string.Empty;
            if (!string.IsNullOrEmpty(selfSkillId))
            {
                if (string.IsNullOrEmpty(ctx.Cache.FocusOwnSkillId))
                    ctx.Cache.FocusOwnSkillId = selfSkillId;
                ctx.Cache.ActiveRecipeOwnerId ??= selfSkillId;
            }
            var visited = new HashSet<Item>();
            foreach (var cost in ctx.Cache.ReservedFocusItems)
                ResolveItemSupply(ctx, selfSkillId, plan.Owner, cost.Key, cost.Value, visited, overrides, 0,
                    objective: $"Upgrade · {name}", allowPurchases: false);
            var requirements = (plan.Purchase.Costs?.Items ?? Enumerable.Empty<ItemQuantity>())
                .Where(cost => ctx.GetUsableItemCount(cost.Item) < cost.Quantity)
                .Select(cost => $"{cost.Quantity - ctx.GetUsableItemCount(cost.Item):N0} {cost.Item.DisplayName?.Singular ?? cost.Item.LocalId}")
                .Take(3).ToList();
            if (gpNeeded > 0) requirements.Add($"{gpNeeded:N0} GP");
            return $"Upgrade · {name}" + (requirements.Count > 0 ? " · Needs " + string.Join(", ", requirements) : "");
        }

        /// <summary>
        /// When every open mastery category of the focused skill is locked, assign helpers to the first locked
        /// category's requirements: levels in other skills (best XP for that level) and required items.
        /// The focused skill's own level is left to its normal training.
        /// </summary>
        internal static void ResolveMasteryCategoryUnlocks(AutoContext ctx, GameEntity focusEntity,
            Dictionary<string, FocusSupplyRequest> overrides)
        {
            if (focusEntity is not IMasteryGuildEntity mge || mge.MasteryGuild == null) return;
            var locked = AutoContext.GetOrderedCategories(mge.MasteryGuild)
                .FirstOrDefault(c => c.CompletedTasks < c.TotalTasks && !AutoContext.AreMet(c.Category.Requirements));
            if (locked == null) return;
            string categoryName = locked.Category.DisplayName?.Text ?? locked.Category.LocalId;
            var unmet = new List<Condition>();
            CollectUnmetConditions(locked.Category.Requirements, unmet);
            foreach (var condition in unmet)
            {
                switch (condition)
                {
                    case LevelCondition level when level.Component?.Entity is { } owner && owner.Id != focusEntity.Id:
                    {
                        string key = CombatIds.Contains(owner.LocalId) ? "MelvorBase:Attack" : owner.Id;
                        if (!ctx.IsEntityUnlocked(owner) || overrides.ContainsKey(key) || !(_currentCanAssignSkill?.Invoke(key) ?? true)) break;
                        overrides[key] = new FocusSupplyRequest
                        {
                            ForSkillId = focusEntity.Id,
                            ForSkillName = $"Unlock:{categoryName}",
                            Objective = "Mastery unlock",
                            TrainBestXpForLevel = level.Level
                        };
                        break;
                    }
                    case ItemStatisticCondition need when need.Item != null:
                        ResolveItemSupply(ctx, focusEntity.Id, $"Unlock:{categoryName}", need.Item,
                            Math.Max(1, (int)Math.Ceiling(need.Value)), new HashSet<Item>(), overrides, depth: 0, objective: "Mastery unlock");
                        break;
                }
            }
        }

        private static List<(Item Item, int TargetQty)> CollectFocusDemands(AutoContext ctx, GameEntity focusEntity,
            out ActiveMasteryGuildTask? selectedTask, out bool pendingTask) =>
            CollectFocusDemands(ctx, focusEntity, out selectedTask, out pendingTask, out _);

        private static List<(Item Item, int TargetQty)> CollectFocusDemands(AutoContext ctx, GameEntity focusEntity,
            out ActiveMasteryGuildTask? selectedTask, out bool pendingTask, out Dictionary<Item, List<Item>>? consumerMap)
        {
            selectedTask = null;
            pendingTask = false;
            consumerMap = null;
            var demands = new List<(Item, int)>();
            if (focusEntity is IMasteryGuildEntity mge && mge.MasteryGuild != null)
            {
                var cats = AutoContext.GetOrderedCategories(mge.MasteryGuild)
                    .Where(c => c.CompletedTasks < c.TotalTasks && AutoContext.AreMet(c.Category.Requirements))
                    .ToList();

                pendingTask = cats.Any(cat => SkillAutomationHandlers.GetOrderedTasksForSkill(ctx, focusEntity, cat).Count > 0);
                // A single task owns the supply request for this focus, strictly tier-by-tier before advancing.
                var consumers = new Dictionary<Item, List<Item>>();
                bool addedTaskDemand = false;
                foreach (var cat in cats)
                {
                    var ordered = SkillAutomationHandlers.GetOrderedTasksForSkill(ctx, focusEntity, cat);
                    foreach (int passKind in new[] { (int)TaskKind.SpecificDirect, (int)TaskKind.NaturalPassive, (int)TaskKind.ConcreteDrop })
                    {
                        foreach (var task in ordered)
                        {
                            if ((int)AutoContext.ClassifyTaskForSkill(focusEntity, task) != passKind) continue;
                            if (ExtractTaskItemDemands(ctx, focusEntity, task, demands, consumers))
                            {
                                selectedTask = task;
                                addedTaskDemand = true;
                                break;
                            }
                        }
                        if (addedTaskDemand) break;
                    }
                    if (addedTaskDemand) break;
                }
                if (consumers.Count > 0) consumerMap = consumers;

                if (!addedTaskDemand)
                    AddBestXpDemandsForSkill(ctx, focusEntity, demands);
                return demands;
            }

            AddBestXpDemandsForSkill(ctx, focusEntity, demands);
            return demands;
        }

        private static int EstimateRemainingActions(ActiveMasteryGuildTask task, int perCraft = 1, int capActions = 40)
        {
            double rem = 15;
            if (task.ActiveGoal != null && task.ActiveGoal.MaxProgress > 0)
                rem = Math.Max(1.0, task.ActiveGoal.MaxProgress - task.ActiveGoal.CurrentProgress);
            int actions = (int)Math.Clamp(Math.Ceiling(rem), 1, capActions);
            return Math.Max(1, actions * Math.Max(1, perCraft));
        }

        private static int EstimateTaskCrafts(ActiveMasteryGuildTask task, double outputPerCraft = 1, int capActions = 40)
        {
            double rem = 15;
            if (task.ActiveGoal != null && task.ActiveGoal.MaxProgress > 0)
                rem = Math.Max(1.0, task.ActiveGoal.MaxProgress - task.ActiveGoal.CurrentProgress);
            else if (task.Task.Goal == null && task.Task.ConditionGoal is ItemStatisticCondition isc && isc.Value > 0)
                rem = Math.Max(1.0, isc.Value);

            bool countsItems = task.Task.Goal is GainItemGoal
                || (task.Task.Goal is CookRecipeGoal crgCount && crgCount.UseOutputQuantity)
                || (task.Task.Goal == null && task.Task.ConditionGoal is ItemStatisticCondition);
            if (countsItems)
                rem /= Math.Max(0.05, outputPerCraft);
            return (int)Math.Clamp(Math.Ceiling(rem), 1, capActions);
        }

        private static IReadOnlyCollection<ItemQuantityChance>? CraftingProducts(IActiveCraftingRecipe recipe) => recipe switch
        {
            ActiveArtisanRecipe artisan => artisan.Recipe.Products,
            ActiveCookingRecipe cooking => cooking.Recipe.Products,
            ActiveFiremakingRecipe fire => fire.Recipe.Products,
            ActiveHerbloreRecipe herbs => herbs.Recipe.Products,
            _ => null
        };

        private static RecipeIngredients? CraftingIngredients(IActiveCraftingRecipe recipe) => recipe switch
        {
            ActiveArtisanRecipe artisan => artisan.Recipe.Ingredients,
            ActiveCookingRecipe cooking => cooking.Recipe.Ingredients,
            ActiveFiremakingRecipe fire => fire.Recipe.Ingredients,
            ActiveHerbloreRecipe herbs => herbs.Recipe.Ingredients,
            _ => null
        };

        private static double CraftingBaseXp(IActiveCraftingRecipe recipe) => recipe switch
        {
            ActiveArtisanRecipe artisan => artisan.Recipe.BaseExperience,
            ActiveCookingRecipe cooking => cooking.Recipe.BaseExperience,
            ActiveFiremakingRecipe fire => fire.Recipe.BaseExperience,
            ActiveHerbloreRecipe herbs => herbs.Recipe.BaseExperience,
            _ => 0
        };

        private static double RecipeTargetYield(IReadOnlyCollection<ItemQuantityChance>? products, Item? targetItem)
        {
            if (targetItem == null || products == null) return 1.0;
            double total = 0;
            foreach (var p in products)
                if (p.Item == targetItem)
                    total += Math.Max(0.05, p.Chance) * Math.Max(1, p.Quantity);
            return total > 0 ? total : 1.0;
        }

        private static bool CanAffordRecipe(AutoContext ctx, IActiveCraftingRecipe recipe) =>
            SkillAutomationHandlers.GetCraftingItemCosts(recipe)
                .All(cost => !ctx.IsBankItemLocked(cost.Item) && ctx.GetSpendableItemCount(cost.Item) >= cost.Quantity)
            && (CraftingIngredients(recipe)?.Currencies.All(cost => cost.Currency.LocalId == "GoldPieces"
                ? ctx.GetSpendableGold() >= cost.Quantity : ctx.GetCurrencyCount(cost.Currency) >= cost.Quantity) ?? true);

        private static double RecipeXpPerHour(IActiveCraftingRecipe recipe)
        {
            double xp = recipe.Stats.Experience.XpToAdd.Value > 0 ? recipe.Stats.Experience.XpToAdd.Value : CraftingBaseXp(recipe);
            double ms = Math.Max(100, SkillAutomationHandlers.CraftDurationMs(recipe));
            return xp * SkillAutomationHandlers.CraftSuccess(recipe) * 3_600_000.0 / ms;
        }

        private static bool ExtractTaskItemDemands(AutoContext ctx, GameEntity focusEntity, ActiveMasteryGuildTask task, List<(Item, int)> demands,
            Dictionary<Item, List<Item>>? consumerMap = null)
        {
            if (!task.TriggerGoalMet && task.Task.TriggerGoal is ItemsOpenedTrigger opening && opening.Item is { } container
                && ctx.AutoOpenOpenables && !ctx.IsBankItemLocked(container)
                && container.Capabilities.TryGet<OpenableCapability>(out var cap) && AutoContext.AreMet(cap.Requirements))
            {
                int count = Math.Max(1, opening.MinCount ?? 1);
                if (count <= (opening.MaxCount ?? int.MaxValue)
                    && (ctx.GetSpendableItemCount(container) >= count || HasProducer(ctx, focusEntity.Id, container, nonCombatOnly: false)))
                {
                    demands.Add((container, count));
                    return true;
                }
            }

            // Check required Toolbelt item
            Item? tbItem = (task.Task.TriggerGoal as ToolbeltItemEquippedTrigger)?.Item
                ?? (task.Task.ConditionGoal as ToolbeltItemEquippedCondition)?.Item;
            if (tbItem != null && focusEntity is IToolbeltEntity tbe && tbe.Toolbelt != null && !tbe.Toolbelt.IsItemEquipped(tbItem))
            {
                bool tbConsumable = tbItem.Capabilities.TryGet<ToolbeltCapability>(out var tbc)
                    && (tbc.CanEquipQuantity || (tbc.ConsumesOn != null && tbc.ConsumesOn.Count > 0));
                int ownedCount = tbConsumable ? ctx.GetUsableItemCount(tbItem) : ctx.GetItemCount(tbItem);
                if (ownedCount <= 0)
                {
                    demands.Add((tbItem, 1));
                    return true;
                }
            }

            // Check goal-specific ingredients or target drops
            var g = task.Task.Goal;

            switch (focusEntity)
            {
                case FiremakingEntity fm:
                {
                    Item? targetItem = AutoContext.ExtractTargetItem(task);
                    ActiveFiremakingRecipe? target = g is BurnRecipeGoal brg
                        ? fm.Action.ActiveRecipes.Values.FirstOrDefault(r => r.Recipe == brg.Recipe && SkillAutomationHandlers.CheckRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements))
                        : FindProductMatch(fm.Action.ActiveRecipes.Values, r => r.Recipe.Products.Select(p => p.Item), r => SkillAutomationHandlers.CheckRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements), targetItem);
                    if (target != null)
                    {
                        double yieldPerCraft = g is BurnRecipeGoal ? 1.0 : RecipeTargetYield(target.Recipe.Products, targetItem);
                        if (AddTaskRecipeDemands(ctx, target, EstimateTaskCrafts(task, yieldPerCraft), demands, consumerMap))
                            return true;
                    }
                    break;
                }
                case CookingEntity ck:
                {
                    Item? targetItem = AutoContext.ExtractTargetItem(task);
                    IEnumerable<ActiveCookingRecipe> cands = g switch
                    {
                        CookRecipeGoal crg => ck.Action.ActiveRecipes.Values.Where(r =>
                            (crg.Recipe != null && r.Recipe == crg.Recipe) ||
                            (crg.Recipe == null && crg.Subcategory != null && r.Subcategory == crg.Subcategory && (crg.Category == null || r.Category == crg.Category)) ||
                            (crg.Recipe == null && crg.Subcategory == null && crg.Category != null && r.Category == crg.Category)),
                        PreserveCookingItemGoal pg => ck.Action.ActiveRecipes.Values.Where(r => r.Recipe.Ingredients?.Items.Any(i => i.Item == pg.Item) == true),
                        _ => targetItem is Item ti
                            ? ck.Action.ActiveRecipes.Values.Where(r => r.Recipe.Products.Any(p => p.Item == ti))
                            : Enumerable.Empty<ActiveCookingRecipe>()
                    };
                    var chosen = cands.Where(r => SkillAutomationHandlers.CheckRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements))
                        .OrderByDescending(r => CanAffordRecipe(ctx, r))
                        .ThenByDescending(r => HasReachableRecipeSupply(ctx, focusEntity.Id, r))
                        .ThenByDescending(r => RecipeXpPerHour(r))
                        .FirstOrDefault();
                    if (chosen != null)
                    {
                        double yieldPerCraft = g is PreserveCookingItemGoal || (g is CookRecipeGoal cookGoal && !cookGoal.UseOutputQuantity)
                            ? 1.0 : RecipeTargetYield(chosen.Recipe.Products, targetItem ?? chosen.Recipe.Products.FirstOrDefault()?.Item);
                        if (AddTaskRecipeDemands(ctx, chosen, EstimateTaskCrafts(task, yieldPerCraft), demands, consumerMap))
                            return true;
                    }
                    break;
                }
                case HerbloreEntity hb:
                {
                    Item? targetItem = AutoContext.ExtractTargetItem(task);
                    IEnumerable<ActiveHerbloreRecipe> cands = g switch
                    {
                        BrewPotionGroupGoal bpg => hb.Action.ActiveRecipes.Values.Where(r => r.Recipe.PotionGroup == bpg.PotionGroup && (bpg.Potency == null || r.Recipe.Potency == bpg.Potency)),
                        BrewPotionCategoryGoal bpc => hb.Action.ActiveRecipes.Values.Where(r => (bpc.Category == null || r.Category == bpc.Category) && (bpc.Potency == null || r.Recipe.Potency == bpc.Potency)),
                        PreserveHerbloreItemGoal phg => hb.Action.ActiveRecipes.Values.Where(r => r.Recipe.Ingredients?.Items.Any(i => i.Item == phg.Item) == true),
                        _ => targetItem is Item ti
                            ? hb.Action.ActiveRecipes.Values.Where(r => r.Recipe.Products.Any(p => p.Item == ti))
                            : Enumerable.Empty<ActiveHerbloreRecipe>()
                    };
                    var chosen = cands.Where(r => SkillAutomationHandlers.CheckRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements))
                        .OrderByDescending(r => CanAffordRecipe(ctx, r))
                        .ThenByDescending(r => HasReachableRecipeSupply(ctx, focusEntity.Id, r))
                        .ThenByDescending(r => RecipeXpPerHour(r))
                        .FirstOrDefault();
                    if (chosen != null)
                    {
                        double yieldPerCraft = g is BrewPotionGroupGoal or BrewPotionCategoryGoal or PreserveHerbloreItemGoal
                            ? 1.0 : RecipeTargetYield(chosen.Recipe.Products, targetItem);
                        if (AddTaskRecipeDemands(ctx, chosen, EstimateTaskCrafts(task, yieldPerCraft), demands, consumerMap))
                            return true;
                    }
                    break;
                }
                case SmithingEntity sm: return ExtractArtisanTaskDemands(ctx, sm.Id, sm.Action, task, demands, consumerMap);
                case FletchingEntity fl: return ExtractArtisanTaskDemands(ctx, fl.Id, fl.Action, task, demands, consumerMap);
                case CraftingEntity cr: return ExtractArtisanTaskDemands(ctx, cr.Id, cr.Action, task, demands, consumerMap);
                case RunecraftingEntity rc: return ExtractArtisanTaskDemands(ctx, rc.Id, rc.Action, task, demands, consumerMap);
                case BeastcraftingEntity bc: return ExtractArtisanTaskDemands(ctx, bc.Id, bc.Action, task, demands, consumerMap);
                case HuntingEntity hu:
                {
                    if (g is TrapAnimalGoal tag)
                    {
                        var animal = hu.Action.Animals.Values.FirstOrDefault(a => a.Animal == tag.Animal && SkillAutomationHandlers.CheckRecipeUnlocked(a.Animal.Requirements, a.Animal.DisplayRequirements, a.Animal.ShowInMilestones, a.Location?.Location.Requirements, a.Location?.Location.DisplayRequirements));
                        if (animal != null)
                        {
                            bool hasTrap = animal.CompatibleTraps.Any(t => ctx.GetUsableItemCount(t) > 0);
                            if (!hasTrap && !animal.Animal.EnableTrapless && animal.CompatibleTraps.Count > 0)
                            {
                                demands.Add((animal.CompatibleTraps[0], 10));
                                return true;
                            }
                            if ((tag.UsingBait || tag.Species != null) && animal.Animal.PreferredBait != null && ctx.GetUsableItemCount(animal.Animal.PreferredBait) < 10)
                            {
                                demands.Add((animal.Animal.PreferredBait, 30));
                                return true;
                            }
                        }
                    }
                    break;
                }
                case FarmingEntity frm:
                {
                    FarmingRecipe? crop = g is HarvestRecipeGoal hrg ? hrg.Recipe : (g as PlantRecipeGoal)?.Recipe;
                    if (crop != null && SkillAutomationHandlers.CheckRecipeUnlocked(crop.Requirements, crop.DisplayRequirements, crop.ShowInMilestones, crop.Category?.Requirements, crop.Category?.DisplayRequirements))
                    {
                        if (AddIngredientDemands(ctx, crop.Ingredients, EstimateTaskCrafts(task, 1, 20), demands))
                            return true;
                    }
                    break;
                }
            }

            if (CombatIds.Contains(focusEntity.LocalId) && ctx.Combat != null)
            {
                // If combat is focused & out of usable food, farm Raw fish / Cook food!
                if (!HasAnyUsableFood(ctx, ctx.Combat) && ctx.Cache.CookableFoodSample is Item rawFood)
                {
                    demands.Add((rawFood, 40));
                    return true;
                }
            }

            return false;
        }

        private static bool HasAnyUsableFood(AutoContext ctx, CombatEntity combat)
        {
            if (combat.Food?.SelectedFood?.Item != null && ctx.GetUsableItemCount(combat.Food.SelectedFood.Item) > 0)
                return true;
            if (ctx.Bank?.Inventory == null) return false;
            foreach (var st in ctx.Bank.Inventory.Stacks)
            {
                if (ctx.IsBankItemLocked(st.Item)) continue;
                int usable = ctx.KeepOneInBank ? st.Quantity - 1 : st.Quantity;
                if (usable > 0 && st.Item.Capabilities.TryGet<FoodCapability>(out var fc) && fc.BaseHealing > 0)
                    return true;
            }
            return false;
        }

        private static T? FindProductMatch<T>(IEnumerable<T> items, Func<T, IEnumerable<Item>> getProds, Func<T, bool> unlocked, Item? target) where T : class
        {
            if (target == null) return null;
            foreach (var item in items)
            {
                if (unlocked(item) && getProds(item).Contains(target))
                    return item;
            }
            return null;
        }

        private static bool HasReachableRecipeSupply(AutoContext ctx, string focusSkillId, IActiveCraftingRecipe recipe,
            bool nonCombatOnly = false, bool allowEquipmentLastCopy = false, Item? gearProjectItem = null) =>
            HasReachableSupplyCore(ctx, focusSkillId, SkillAutomationHandlers.GetCraftingItemCosts(recipe), 0, null,
                nonCombatOnly, allowEquipmentLastCopy, gearProjectItem);

        private static bool HasRepeatableNonCombatSupply(AutoContext ctx, string focusSkillId,
            IEnumerable<(Item Item, int Quantity)>? costs, double repeatingCraftMs) =>
            HasReachableSupplyCore(ctx, focusSkillId, costs, 0, null, nonCombatOnly: true,
                allowEquipmentLastCopy: false, gearProjectItem: null, repeatingCraftMs: Math.Max(1, repeatingCraftMs));

        private static bool HasReachableSupply(AutoContext ctx, string focusSkillId, RecipeIngredients? ingredients,
            int depth = 0, HashSet<Item>? visited = null, bool nonCombatOnly = false) =>
            HasReachableSupplyCore(ctx, focusSkillId, ingredients, depth, visited, nonCombatOnly, false, null);

        private static bool HasReachableSupplyCore(AutoContext ctx, string focusSkillId, RecipeIngredients? ingredients,
            int depth = 0, HashSet<Item>? visited = null, bool nonCombatOnly = false,
            bool allowEquipmentLastCopy = false, Item? gearProjectItem = null)
            => ingredients == null || ingredients.Items.Count == 0
                || HasReachableSupplyCore(ctx, focusSkillId,
                    ingredients.Items.GroupBy(cost => cost.Item).Select(group => (group.Key, group.Sum(cost => cost.Quantity))),
                    depth, visited, nonCombatOnly, allowEquipmentLastCopy, gearProjectItem);

        private static bool HasReachableSupply(AutoContext ctx, string focusSkillId, IEnumerable<(Item Item, int Quantity)>? costs,
            int depth = 0, HashSet<Item>? visited = null, bool nonCombatOnly = false) =>
            HasReachableSupplyCore(ctx, focusSkillId, costs, depth, visited, nonCombatOnly, false, null);

        private static bool HasReachableSupplyCore(AutoContext ctx, string focusSkillId, IEnumerable<(Item Item, int Quantity)>? costs,
            int depth = 0, HashSet<Item>? visited = null, bool nonCombatOnly = false,
            bool allowEquipmentLastCopy = false, Item? gearProjectItem = null, double repeatingCraftMs = 0)
        {
            if (costs == null) return true;
            var items = costs as IList<(Item Item, int Quantity)> ?? costs.ToList();
            if (items.Count == 0) return true;
            if (depth >= 4) return false;
            visited ??= new HashSet<Item>();
            foreach (var iq in items)
            {
                if (iq.Quantity <= 0) continue;
                if (ctx.IsBankItemLocked(iq.Item)) return false;
                int available = allowEquipmentLastCopy && AutoContext.IsEquipmentUpgradeIngredient(iq.Item)
                    ? ctx.GetUpgradeEquipmentCount(iq.Item, gearProjectItem)
                    : ctx.GetSpendableItemCount(iq.Item);
                int enoughQty = repeatingCraftMs > 0 && depth == 0
                    ? PullMath.StockTarget(iq.Quantity, repeatingCraftMs, 0)
                    : iq.Quantity;
                if (available >= enoughQty) continue;
                if (ctx.Cache.Shop?.Shop != null && ctx.Cache.Shop.Shop.PurchaseableItems.TryGetValue(iq.Item, out var purchases))
                {
                    if (purchases.Any(p => p.DefaultBuyLimit != 1 && AutoContext.IsShopPurchaseAllowed(ctx.Cache.Shop.Shop, p)
                        && (p.Costs.Items.Count == 0
                            || (visited.Add(iq.Item) && HasAndPop(p.Costs.Items)))))
                        continue;
                    bool HasAndPop(IEnumerable<ItemQuantity> subCosts)
                    {
                        bool ok = HasReachableSupplyCore(ctx, focusSkillId,
                            subCosts.GroupBy(c => c.Item).Select(g => (g.Key, g.Sum(c => c.Quantity))),
                            depth + 1, visited, nonCombatOnly, false, gearProjectItem);
                        visited.Remove(iq.Item);
                        return ok;
                    }
                }
                if (!ctx.Cache.ProducersByItem.TryGetValue(iq.Item, out var srcs)) return false;
                if (!visited.Add(iq.Item))
                {
                    return false;
                }
                bool anyReachable = false;
                foreach (var s in srcs)
                {
                    // "Train only" and restricted helper roles are not a ban on producing
                    // inputs for the skill's own selected focus. Never exempt a different
                    // skill (including Thieving) or a disabled skill from helper eligibility.
                    bool ownFocusProducer = !string.IsNullOrEmpty(focusSkillId)
                        && string.Equals(focusSkillId, s.SkillEntityId, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(focusSkillId, AutomationConfigStore.Settings.FocusSkillId, StringComparison.OrdinalIgnoreCase)
                        && !CombatFocusAutomation.CombatIdsSet.Contains(s.SkillEntityId)
                        && AutomationConfigStore.CanRunIndependently(s.SkillEntityId);
                    if (!ownFocusProducer && !(_currentCanAssignSkill?.Invoke(s.SkillEntityId) ?? false)) continue;
                    if (!ownFocusProducer && !PullMath.PassiveHelperAllowed(s.SkillEntityId, _ledger.Class)) continue;
                    if (nonCombatOnly && !ownFocusProducer && !CanAssignCombatHelper(ctx, s.SkillEntityId)) continue;
                    if (IsMiningSideDropUnavailable(s, iq.Item)) continue;
                    if (!ctx.Cache.SkillById.TryGetValue(s.SkillEntityId, out var he) || !ctx.IsEntityUnlocked(he)) continue;
                    if (!IsSourceUnlockedAndSafe(ctx, s)) continue;
                    if (IsUnrealisticDrop(s)) continue;
                    bool nestedAllowLastEquip = allowEquipmentLastCopy && AutoContext.IsEquipmentUpgradeTarget(iq.Item);
                    bool nestedOk = s.Payload is IActiveCraftingRecipe subCraft
                        ? HasReachableSupplyCore(ctx, focusSkillId, SkillAutomationHandlers.GetCraftingItemCosts(subCraft),
                            depth + 1, visited, nonCombatOnly, nestedAllowLastEquip, gearProjectItem)
                        : (s.Ingredients == null || HasReachableSupplyCore(ctx, focusSkillId, s.Ingredients,
                            depth + 1, visited, nonCombatOnly, nestedAllowLastEquip, gearProjectItem));
                    if (nestedOk)
                    {
                        anyReachable = true;
                        break;
                    }
                }
                visited.Remove(iq.Item);
                if (!anyReachable) return false;
            }
            return true;
        }

        private static bool ExtractArtisanTaskDemands(AutoContext ctx, string focusSkillId, ArtisanActionComponent action, ActiveMasteryGuildTask task, List<(Item, int)> demands,
            Dictionary<Item, List<Item>>? consumerMap = null)
        {
            var unlocked = action.ActiveRecipes.Values
                .Where(r => SkillAutomationHandlers.CheckRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements))
                .ToList();
            var g = task.Task.Goal;
            Item? targetItem = AutoContext.ExtractTargetItem(task);
            IEnumerable<ActiveArtisanRecipe> matches = g switch
            {
                CreateRecipeGoal crg => unlocked.Where(r =>
                    (crg.Recipe != null && r.Recipe == crg.Recipe) ||
                    (crg.Recipe == null && crg.Subcategory != null && r.Subcategory == crg.Subcategory && (crg.Category == null || r.Category == crg.Category)) ||
                    (crg.Recipe == null && crg.Subcategory == null && crg.Category != null && r.Category == crg.Category)),
                CompleteStepGoal csg => unlocked.Where(r =>
                    (csg.Recipe != null && r.Recipe == csg.Recipe) ||
                    (csg.Recipe == null && csg.Subcategory != null && r.Subcategory == csg.Subcategory && (csg.Category == null || r.Category == csg.Category)) ||
                    (csg.Recipe == null && csg.Subcategory == null && csg.Category != null && r.Category == csg.Category)),
                SkipStepGoal ssg => unlocked.Where(r => r.Recipe == ssg.Recipe),
                CreateRecipeGoalCategoryGoal gcg => unlocked.Where(r => r.Recipe.GoalCategories.Contains(gcg.GoalCategory)),
                PreserveItemGoal pig => unlocked.Where(r => r.Recipe.Ingredients?.Items.Any(i => i.Item == pig.Item) == true),
                _ => targetItem is Item ti
                    ? unlocked.Where(r => r.Recipe.Products.Any(p => p.Item == ti))
                    : Enumerable.Empty<ActiveArtisanRecipe>()
            };

            var chosen = matches
                .OrderByDescending(r => action.CanCreateRecipe(r) && CanAffordRecipe(ctx, r))
                .ThenByDescending(r => HasReachableRecipeSupply(ctx, focusSkillId, r))
                .ThenByDescending(r => RecipeXpPerHour(r))
                .FirstOrDefault();

            if (chosen == null) return false;
            double yieldPerCraft = g is CreateRecipeGoal or CompleteStepGoal or SkipStepGoal or CreateRecipeGoalCategoryGoal or PreserveItemGoal
                ? 1.0 : RecipeTargetYield(chosen.Recipe.Products, targetItem);
            return AddTaskRecipeDemands(ctx, chosen, EstimateTaskCrafts(task, yieldPerCraft), demands, consumerMap);
        }

        private static void AddBestXpDemandsForSkill(AutoContext ctx, GameEntity focusEntity, List<(Item, int)> demands)
        {
            switch (focusEntity)
            {
                case FiremakingEntity fm:
                {
                    var unlockedFm = fm.Action.ActiveRecipes.Values.Where(r =>
                        SkillAutomationHandlers.CheckRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements)).ToList();
                    var regFm = unlockedFm.Where(r => r.Category?.LocalId != "Prayer" && r.Recipe.CurrencyReward == null).ToList();
                    AddBestCraftingXpDemands(ctx, fm.Id, regFm.Count > 0 ? regFm : unlockedFm, 25, demands);
                    break;
                }
                case CookingEntity ck:
                    AddBestCraftingXpDemands(ctx, ck.Id, ck.Action.ActiveRecipes.Values.Where(r =>
                        SkillAutomationHandlers.CheckRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements)), 25, demands);
                    break;
                case HerbloreEntity hb:
                    AddBestCraftingXpDemands(ctx, hb.Id, hb.Action.ActiveRecipes.Values.Where(r =>
                        SkillAutomationHandlers.CheckRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements)), 20, demands);
                    break;
                case SmithingEntity sm: AddBestArtisanXpDemands(ctx, sm.Action, demands); break;
                case FletchingEntity fl: AddBestArtisanXpDemands(ctx, fl.Action, demands); break;
                case CraftingEntity cr: AddBestArtisanXpDemands(ctx, cr.Action, demands); break;
                case RunecraftingEntity rc: AddBestArtisanXpDemands(ctx, rc.Action, demands); break;
                case BeastcraftingEntity bc: AddBestArtisanXpDemands(ctx, bc.Action, demands); break;
            }
        }

        private static void AddBestArtisanXpDemands(AutoContext ctx, ArtisanActionComponent action, List<(Item, int)> demands)
        {
            string skillId = action.Entity?.Id ?? string.Empty;
            AddBestCraftingXpDemands(ctx, skillId, action.ActiveRecipes.Values.Where(r =>
                SkillAutomationHandlers.CheckRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category?.Requirements, r.Category?.DisplayRequirements)), 25, demands);
        }

        private static void AddBestCraftingXpDemands(AutoContext ctx, string focusSkillId,
            IEnumerable<IActiveCraftingRecipe> unlocked, int actionCount, List<(Item, int)> demands)
        {
            var best = unlocked
                .OrderByDescending(r => string.IsNullOrEmpty(focusSkillId) || HasReachableRecipeSupply(ctx, focusSkillId, r))
                .ThenByDescending(RecipeXpPerHour)
                .FirstOrDefault();
            if (best != null) AddRecipeIngredientDemands(ctx, best, actionCount, demands);
        }

        private static bool AddTaskRecipeDemands(AutoContext ctx, IActiveCraftingRecipe recipe, int actionCount, List<(Item, int)> demands,
            Dictionary<Item, List<Item>>? consumerMap)
        {
            var products = CraftingProducts(recipe)?
                .Select(p => p.Item)
                .Where(it => it != null)
                .Distinct()
                .ToList();
            ctx.Cache.AuthorizedFocusRecipes.Add(recipe);
            if (products != null)
                foreach (var product in products)
                    ctx.Cache.AuthorizedFocusTargetItems.Add(product);

            var grouped = SkillAutomationHandlers.GetCraftingItemCosts(recipe)
                .Where(cost => cost.Quantity > 0)
                .GroupBy(cost => cost.Item)
                .Select(group => (Item: group.Key, NeedQty: (int)Math.Min(int.MaxValue,
                    Math.Max(1L, group.Sum(cost => (long)cost.Quantity) * actionCount) + ctx.ReservedItemCount(group.Key))))
                .ToList();
            if (grouped.Count == 0) return false;

            if (consumerMap != null && products is { Count: > 0 })
                foreach (var entry in grouped)
                    consumerMap[entry.Item] = products;

            bool missingAny = grouped.Any(entry => ctx.GetUsableItemCount(entry.Item) < entry.NeedQty);
            bool currenciesOk = CraftingIngredients(recipe)?.Currencies.All(cost =>
                cost.Currency.LocalId == "GoldPieces"
                    ? ctx.GetSpendableGold() >= cost.Quantity
                    : ctx.GetCurrencyCount(cost.Currency) >= cost.Quantity) ?? true;
            if (!missingAny && !currenciesOk) return false;

            foreach (var entry in grouped)
                demands.Add(entry);
            return true;
        }

        private static bool AddRecipeIngredientDemands(AutoContext ctx, IActiveCraftingRecipe recipe, int actionCount, List<(Item, int)> demands) =>
            AddGroupedIngredientDemands(ctx, SkillAutomationHandlers.GetCraftingItemCosts(recipe), actionCount, demands);

        private static bool AddIngredientDemands(AutoContext ctx, RecipeIngredients? ingredients, int actionCount, List<(Item, int)> demands) =>
            ingredients != null && ingredients.Items.Count > 0 && AddGroupedIngredientDemands(
                ctx,
                ingredients.Items.GroupBy(cost => cost.Item).Select(group => (group.Key, group.Sum(cost => cost.Quantity))),
                actionCount,
                demands);

        private static bool AddGroupedIngredientDemands(AutoContext ctx, IEnumerable<(Item Item, int Quantity)> costs, int actionCount, List<(Item, int)> demands)
        {
            var grouped = costs.Where(cost => cost.Quantity > 0)
                .GroupBy(cost => cost.Item)
                .Select(group => (Item: group.Key, NeedQty: (int)Math.Min(int.MaxValue,
                    Math.Max(1L, group.Sum(cost => (long)cost.Quantity) * actionCount) + ctx.ReservedItemCount(group.Key))))
                .ToList();
            if (grouped.Count == 0) return false;
            bool missingAny = grouped.Any(entry => ctx.GetUsableItemCount(entry.Item) < entry.NeedQty);
            if (missingAny)
            {
                foreach (var entry in grouped)
                    demands.Add(entry);
            }
            return missingAny;
        }

        private static bool IsMiningSideDropUnavailable(SupplySourceEntry src, Item item)
        {
            if (src.Payload is not MiningRock rock || rock.Recipe.Product.Item == item) return false;
            var stats = rock.Stats;
            if (stats == null) return false;
            if (item == rock.Recipe.BarItem && (stats.BarItemChance?.Total?.Value ?? 0) <= 0) return true;
            if (item == rock.Recipe.StoneItem && (stats.StoneItemChance?.Total?.Value ?? 0) <= 0) return true;
            if (item == rock.Recipe.EssenceItem && (stats.EssenceItemChance?.Total?.Value ?? 0) <= 0) return true;
            return false;
        }

        private static int RecordRecipeReserve(AutoContext ctx, string? ownerSkillId, Item item, int quantity, bool additive = false, Item? consumerItem = null, bool allowQuestOverride = false)
        {
            if (item == null || quantity <= 0 || ctx.IsBankItemLocked(item)
                || ctx.Cache.ReservedRecipeItems == null
                || string.IsNullOrEmpty(ownerSkillId)
                || string.Equals(ownerSkillId, "MelvorBase:Ranching", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ownerSkillId, "MelvorBase:Farming", StringComparison.OrdinalIgnoreCase)
                || (!allowQuestOverride && !string.IsNullOrEmpty(ctx.Cache.ActiveRecipeOwnerId)
                    && !string.Equals(ownerSkillId, ctx.Cache.ActiveRecipeOwnerId, StringComparison.OrdinalIgnoreCase))
                || ctx.Cache.ReservedFocusItems?.ContainsKey(item) == true)
                return quantity;
            if (!allowQuestOverride) ctx.Cache.ActiveRecipeOwnerId ??= ownerSkillId;
            if (consumerItem != null)
            {
                if (!ctx.Cache.ReservedRecipeConsumers.TryGetValue(item, out var consumers))
                    ctx.Cache.ReservedRecipeConsumers[item] = consumers = new HashSet<Item>();
                consumers.Add(consumerItem);
                ctx.Cache.AuthorizedFocusTargetItems.Add(consumerItem);
            }
            int prev = ctx.Cache.ReservedRecipeItems.GetValueOrDefault(item);
            int next = additive
                ? (int)Math.Min(int.MaxValue, (long)prev + quantity)
                : Math.Max(prev, quantity);
            ctx.Cache.ReservedRecipeItems[item] = next;
            return next;
        }

        private static void ResolveItemSupply(
            AutoContext ctx,
            string focusSkillId,
            string focusSkillName,
            Item item,
            int targetQty,
            HashSet<Item> visiting,
            Dictionary<string, FocusSupplyRequest> overrides,
            int depth,
            bool skipCombatSources = false,
            string objective = "",
            bool allowPurchases = true, bool allowGrainMill = true,
            Item? containerOutput = null, int containerOutputQuantity = 0, bool openAsBatch = false,
            SupplySourceEntry? bufferFor = null) =>
            ResolveItemSupplyCore(ctx, focusSkillId, focusSkillName, item, targetQty, visiting, overrides, depth,
                skipCombatSources, objective, allowPurchases, allowGrainMill, containerOutput, containerOutputQuantity,
                openAsBatch, bufferFor, reservedSkills: null, batchMultiplier: 1);

        private static bool ResolveItemSupplyCore(
            AutoContext ctx,
            string focusSkillId,
            string focusSkillName,
            Item item,
            int targetQty,
            HashSet<Item> visiting,
            Dictionary<string, FocusSupplyRequest> overrides,
            int depth,
            bool skipCombatSources = false,
            string objective = "",
            bool allowPurchases = true, bool allowGrainMill = true,
            Item? containerOutput = null, int containerOutputQuantity = 0, bool openAsBatch = false,
            SupplySourceEntry? bufferFor = null,
            HashSet<string>? reservedSkills = null,
            int batchMultiplier = 1,
            bool allowLastEquipmentCopy = false,
            IReadOnlyCollection<Item>? consumerItems = null)
        {
            if (item == null || depth >= 8 || !visiting.Add(item)) return false;
            if (ctx.IsBankItemLocked(item))
            {
                if (depth == 0 || _ledger.Class <= 1)
                    ctx.Cache.RecordPlannedSupply(item, targetQty, _ledger.Class == 0);
                visiting.Remove(item);
                return false;
            }
            reservedSkills ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            int usableItem = allowLastEquipmentCopy && AutoContext.IsEquipmentUpgradeIngredient(item)
                ? ctx.GetUpgradeEquipmentCount(item, _currentGearProjectItem)
                : _currentGearProjectItem != null && item != _currentGearProjectItem
                    ? ctx.GetSpendableGearUpgradeMaterialCount(item, _currentGearProjectItem)
                    : ctx.GetUsableItemCount(item);
            void ReserveForConsumers(int qty)
            {
                if (qty <= 0) return;
                if (consumerItems is { Count: > 0 })
                {
                    foreach (var consumer in consumerItems)
                        RecordRecipeReserve(ctx, focusSkillId, item, qty, consumerItem: consumer);
                }
                else
                {
                    RecordRecipeReserve(ctx, focusSkillId, item, qty, consumerItem: item);
                }
            }
            int incrementalUncovered;
            if (depth == 0)
            {
                incrementalUncovered = Math.Max(0, targetQty - usableItem);
                if (_ledger.Class <= 1 && containerOutput == null && !string.IsNullOrEmpty(focusSkillId))
                {
                    int recipeQty = Math.Max(0, targetQty - ctx.ReservedItemCount(item));
                    ReserveForConsumers(recipeQty);
                }
            }
            else
            {
                int reservedItem = ctx.ReservedItemCount(item);
                int rawRequested = Math.Max(0, targetQty - reservedItem);
                var (prevDemand, cumDemand) = _ledger.AccumulateDepthNeed(item, rawRequested, accumulate: bufferFor == null);
                targetQty = (int)Math.Min(int.MaxValue, (long)cumDemand + reservedItem);
                if (_ledger.Class <= 1 && containerOutput == null && !string.IsNullOrEmpty(focusSkillId)
                    && cumDemand > 0 && bufferFor == null)
                    RecordRecipeReserve(ctx, focusSkillId, item, cumDemand, consumerItem: item);
                int totalUncovered = Math.Max(0, targetQty - usableItem);
                int prevUncovered = bufferFor == null
                    ? Math.Max(0, (int)Math.Min(int.MaxValue, (long)prevDemand + reservedItem) - usableItem)
                    : 0;
                incrementalUncovered = bufferFor == null ? Math.Max(0, totalUncovered - prevUncovered) : totalUncovered;
            }

            void RecordResolvedSupply()
            {
                ctx.Cache.RecordPlannedSupply(item, targetQty, _ledger.Class == 0);
                if (containerOutput != null) ctx.Cache.RecordPlannedSupply(containerOutput, containerOutputQuantity, _ledger.Class == 0);
                if (containerOutput == null && item.Capabilities.TryGet<OpenableCapability>(out _))
                    ctx.Cache.OpenableStockToHold[item] = Math.Max(targetQty, ctx.Cache.OpenableStockToHold.GetValueOrDefault(item));
            }
            ctx.TryOpenContainersFor(item, includeTarget: false);
            int CurrentAvailableCount() => allowLastEquipmentCopy && AutoContext.IsEquipmentUpgradeIngredient(item)
                ? ctx.GetUpgradeEquipmentCount(item, _currentGearProjectItem)
                : _currentGearProjectItem != null && item != _currentGearProjectItem
                    ? ctx.GetSpendableGearUpgradeMaterialCount(item, _currentGearProjectItem)
                    : ctx.GetUsableItemCount(item);

            if (CurrentAvailableCount() >= targetQty)
            {
                ctx.Cache.ShopBlockedItems.Remove(item);
                RecordResolvedSupply();
                visiting.Remove(item);
                return true;
            }

            if (allowPurchases && ctx.AutoPrepare)
            {
                int shopNeed = Math.Clamp(targetQty - CurrentAvailableCount(), 1, 50);
                if ((ctx.TryBuyNeededShopItem(item, shopNeed) || ctx.TryBuyShopItem(item, shopNeed))
                    && CurrentAvailableCount() >= targetQty)
                {
                    ctx.Cache.ShopBlockedItems.Remove(item);
                    RecordResolvedSupply();
                    visiting.Remove(item);
                    return true;
                }
            }

            // Check GrainMill directly without stealing a skill queue
            bool millSupplied = false;
            if (allowGrainMill && ctx.Farming?.GrainMill != null && AutomationConfigStore.Settings.Farming?.GrainMill == true
                && (AutomationConfigStore.IsSkillEnabled(ctx.Farming.Id) || (_currentCanAssignSkill?.Invoke(ctx.Farming.Id) ?? false)))
            {
                foreach (var mr in ctx.Farming.GrainMill.ActiveRecipes.Values
                    .Where(r => r.Recipe.Product.Item == item
                        && SkillAutomationHandlers.CheckRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Recipe.Category?.Requirements, r.Recipe.Category?.DisplayRequirements))
                    .OrderByDescending(SkillAutomationHandlers.GrainMillYieldPerInput))
                {
                    if (SkillAutomationHandlers.EnsureGrainMillStockedAndStarted(ctx, ctx.Farming.GrainMill, mr, start: !ctx.ReadOnly))
                    {
                        millSupplied = true;
                        break;
                    }
                    else if (mr.Recipe.Ingredients != null)
                    {
                        foreach (var gi in mr.Recipe.Ingredients.Items)
                            if (ResolveItemSupplyCore(ctx, focusSkillId, focusSkillName, gi.Item, gi.Quantity * 25, visiting, overrides, depth + 1, skipCombatSources, objective, allowPurchases, allowGrainMill, reservedSkills: reservedSkills))
                                millSupplied = true;
                    }
                }
            }

            bool ResolveOpenableSupply()
            {
                if (!ctx.AutoOpenOpenables || bufferFor != null) return false;

                bool resolvedOpenable = false;
                foreach (var container in ctx.GetOpenableContainersFor(item))
                {
                    if (!container.Capabilities.TryGet<OpenableCapability>(out var open)
                        || !AutoContext.AreMet(open.Requirements)) continue;
                    int missing = Math.Max(1, targetQty - ctx.GetUsableItemCount(item));
                    if (!CanObtainOpenableSource(ctx, focusSkillId, container, open, item, missing,
                        skipCombatSources, objective == "Completion Log", out int openings))
                        continue;
                    bool assigned = overrides.Values.Any(request => request.ContainerOutput == item);
                    if (!assigned)
                        resolvedOpenable |= ResolveItemSupplyCore(ctx, focusSkillId, focusSkillName, container, openings, visiting, overrides,
                            depth + 1, skipCombatSources, objective, allowPurchases, allowGrainMill,
                            containerOutput: item, containerOutputQuantity: targetQty, reservedSkills: reservedSkills);
                    else
                        resolvedOpenable = true;
                    if (resolvedOpenable || overrides.Values.Any(request => request.ContainerOutput == item)) break;
                }
                return resolvedOpenable;
            }

            if (!ctx.Cache.ProducersByItem.TryGetValue(item, out var rawSources) || rawSources.Count == 0)
            {
                // Check ItemUpgrade output mapping if item is an upgraded gear piece with non-combat materials
                if (ctx.Cache.ItemUpgradeByOutput.TryGetValue(item, out var upg)
                    && AutoContext.AreMet(upg.Requirements)
                    && AutoContext.AreMet(upg.DisplayRequirements)
                    && upg.Costs?.Items != null)
                {
                    bool equipmentUpgrade = AutoContext.IsEquipmentUpgradeTarget(item);
                    bool anyUpgradeInput = false;
                    foreach (var uiq in upg.Costs.Items)
                    {
                        int uNeed = uiq.Quantity;
                        if (ResolveItemSupplyCore(ctx, focusSkillId, focusSkillName, uiq.Item, uNeed, visiting, overrides, depth + 1, skipCombatSources, objective, allowPurchases, allowGrainMill, reservedSkills: reservedSkills, allowLastEquipmentCopy: equipmentUpgrade))
                            anyUpgradeInput = true;
                    }
                    if (anyUpgradeInput || millSupplied) RecordResolvedSupply();
                    visiting.Remove(item);
                    return anyUpgradeInput || millSupplied;
                }

                bool opened = ResolveOpenableSupply();
                bool shopBacked = !opened && !millSupplied && allowPurchases && ResolveShopSupply(
                    ctx, focusSkillId, focusSkillName, item, targetQty, visiting, overrides, depth, skipCombatSources, objective, allowGrainMill, reservedSkills);
                if (opened || millSupplied || shopBacked) RecordResolvedSupply();
                visiting.Remove(item);
                return opened || millSupplied || shopBacked;
            }

            // Rank candidate producers: deterministic unlocked recipes/gatherers ahead of rare drops;
            // still treat byproduct-only craft sources (e.g. Cinder from Firemaking Yew/Magic) as reliable!
            bool CanAssignSource(SupplySourceEntry source) =>
                !source.SkillEntityId.Equals(focusSkillId, StringComparison.OrdinalIgnoreCase)
                && (_currentCanAssignSkill?.Invoke(source.SkillEntityId) ?? true)
                && PullMath.PassiveHelperAllowed(source.SkillEntityId, _ledger.Class)
                && (!skipCombatSources || !CombatFocusAutomation.CombatIdsSet.Contains(source.SkillEntityId))
                && (bufferFor == null || IsDirectGatherer(source, item));
            bool SlotFree(SupplySourceEntry source) =>
                !reservedSkills.Contains(source.SkillEntityId)
                && (!overrides.TryGetValue(source.SkillEntityId, out var assigned) || assigned.TargetItem == item);
            static bool IsPrayerFiremakingSource(SupplySourceEntry src) =>
                src.Payload is ActiveFiremakingRecipe fm && (fm.Category?.LocalId == "Prayer" || fm.Recipe.CurrencyReward != null);
            bool allowQuestHidden = objective is "Quest step" or "Quest gear";
            bool anyHighWeight = rawSources.Any(s => s.Weight >= 0.90 && !IsPrayerFiremakingSource(s) && !IsUnrealisticDrop(s) && SlotFree(s) && CanAssignSource(s) && IsQuestSourceUnlockedAndSafe(ctx, s, allowQuestHidden));
            bool anyNonPrayerSource = rawSources.Any(s => !IsPrayerFiremakingSource(s) && !IsUnrealisticDrop(s) && CanAssignSource(s)
                && !IsMiningSideDropUnavailable(s, item)
                && ctx.Cache.SkillById.TryGetValue(s.SkillEntityId, out var he) && ctx.IsEntityUnlocked(he)
                && IsQuestSourceUnlockedAndSafe(ctx, s, allowQuestHidden));
            var candidates = new List<(SupplySourceEntry Entry, double Score, bool HasIngredients, bool Reliable)>();
            SupplySourceEntry? rareSkipped = null;
            int requestedAmount = Math.Max(1, targetQty - usableItem);
            foreach (var src in rawSources)
            {
                if (!CanAssignSource(src)) continue;
                if (IsMiningSideDropUnavailable(src, item)) continue;
                if (!ctx.Cache.SkillById.TryGetValue(src.SkillEntityId, out var helperEnt) || !ctx.IsEntityUnlocked(helperEnt)) continue;
                if (!IsQuestSourceUnlockedAndSafe(ctx, src, allowQuestHidden)) continue;
                // Explicit Farming seed sourcing may use an unlocked Woodcutting seed drop
                // at its native 0.1% chance. Keep this exception scoped to requested planting
                // seeds, a single next unit, and an estimated four-hour ceiling; all other
                // rare-drop policies and worker priority remain unchanged.
                bool allowTreeSeed = depth == 0 && focusSkillId == "MelvorBase:Farming"
                    && objective.StartsWith("Seeds for ", StringComparison.Ordinal)
                    && src.Kind == SupplySourceKind.Woodcutting && src.Chance >= 0.001
                    && requestedAmount == 1 && SourceUnitMs(src) <= TimeSpan.FromHours(4).TotalMilliseconds;
                if (objective != "Completion Log" && !allowTreeSeed && IsUnrealisticDrop(src, requestedAmount))
                {
                    if (rareSkipped == null || src.Chance > rareSkipped.Chance)
                        rareSkipped = src;
                    continue;
                }

                bool prayerFallback = IsPrayerFiremakingSource(src) && anyNonPrayerSource;
                bool isHunt = src.Payload is ActiveHuntingAnimal;
                bool equipRecipeTarget = AutoContext.IsEquipmentUpgradeTarget(item);
                bool hasIngs = src.Payload is IActiveCraftingRecipe recipe
                    ? SkillAutomationHandlers.GetCraftingItemCosts(recipe).All(cost =>
                        (equipRecipeTarget && AutoContext.IsEquipmentUpgradeIngredient(cost.Item)
                            ? ctx.GetUpgradeEquipmentCount(cost.Item, _currentGearProjectItem)
                            : _currentGearProjectItem != null
                                ? ctx.GetSpendableGearUpgradeMaterialCount(cost.Item, _currentGearProjectItem)
                                : ctx.GetSpendableItemCount(cost.Item)) >= cost.Quantity)
                        && (src.Ingredients?.Currencies.All(cost => cost.Currency.LocalId == "GoldPieces"
                            ? ctx.GetSpendableGold() >= cost.Quantity : ctx.GetCurrencyCount(cost.Currency) >= cost.Quantity) ?? true)
                    : src.Payload is ActiveHuntingAnimal animal
                        ? ctx.CanAfford(src.Ingredients) && CanTrackOrBuyTrap(ctx, animal)
                        : ctx.CanAfford(src.Ingredients);
                Item? craftableTrap = !hasIngs && isHunt && src.Payload is ActiveHuntingAnimal needTrapAnimal && ctx.CanAfford(src.Ingredients)
                    ? SelectCraftableHuntingTrap(ctx, focusSkillId, needTrapAnimal, visiting, nonCombatOnly: skipCombatSources)
                    : null;
                bool reachableIngs = hasIngs || (isHunt
                    ? craftableTrap != null
                    : (src.Payload is IActiveCraftingRecipe craftSrc
                        ? HasReachableSupplyCore(ctx, focusSkillId, SkillAutomationHandlers.GetCraftingItemCosts(craftSrc),
                            nonCombatOnly: skipCombatSources, allowEquipmentLastCopy: equipRecipeTarget, gearProjectItem: _currentGearProjectItem)
                        : HasReachableSupplyCore(ctx, focusSkillId, src.Ingredients,
                            nonCombatOnly: skipCombatSources, allowEquipmentLastCopy: equipRecipeTarget, gearProjectItem: _currentGearProjectItem)));
                bool isCraft = src.Kind is SupplySourceKind.Smithing or SupplySourceKind.Fletching or SupplySourceKind.Crafting
                    or SupplySourceKind.Runecrafting or SupplySourceKind.Beastcrafting or SupplySourceKind.Cooking
                    or SupplySourceKind.Herblore or SupplySourceKind.Firemaking or SupplySourceKind.Farming or SupplySourceKind.GrainMill;
                bool reliable = !prayerFallback && (isHunt
                    ? hasIngs || (reachableIngs && src.Weight >= 0.25)
                    : ((src.Weight >= 0.25 && reachableIngs)
                        || (isCraft && (!anyHighWeight || src.Weight >= 0.75) && reachableIngs)));
                double kindBonus = prayerFallback ? 0.1 : src.Kind switch
                {
                    SupplySourceKind.Woodcutting or SupplySourceKind.Mining or SupplySourceKind.Fishing or SupplySourceKind.Hunting or SupplySourceKind.Thieving => 3.0,
                    SupplySourceKind.Agility => 2.5,
                    SupplySourceKind.Farming or SupplySourceKind.GrainMill => 2.2,
                    SupplySourceKind.CombatEnemy => 0.9,
                    SupplySourceKind.CombatDungeon => 0.4,
                    _ => hasIngs ? 3.2 : (reachableIngs ? 2.6 : 0.4)
                };
                candidates.Add((src, src.Weight * kindBonus, !prayerFallback && hasIngs, reliable));
            }

            var ranked = candidates
                .OrderByDescending(c => c.Reliable)
                .ThenByDescending(c => c.HasIngredients)
                .ThenByDescending(c => ctx.Cache.CachedFocusOverrides.TryGetValue(c.Entry.SkillEntityId, out var prior)
                    && prior.TargetItem == item && prior.Source == c.Entry)
                .ThenByDescending(c => c.Score)
                .ThenBy(c => c.Entry.SkillEntityId, StringComparer.Ordinal)
                .ToArray();
            // The route is the best source whether or not its skill is busy: its inputs are requested along it, and the
            // pull at the end decides which helper serves what. `best` is the provisional assignment (first free source).
            var route = ranked.FirstOrDefault();
            var best = ranked.FirstOrDefault(candidate => SlotFree(candidate.Entry));
            var own = !string.IsNullOrEmpty(focusSkillId) ? rawSources
                .Where(source => source.SkillEntityId.Equals(focusSkillId, StringComparison.OrdinalIgnoreCase)
                    && !IsMiningSideDropUnavailable(source, item)
                    && IsQuestSourceUnlockedAndSafe(ctx, source, allowQuestHidden))
                .OrderByDescending(source => source.Weight).FirstOrDefault() : null;
            bool ownDeterministic = own != null && own.Weight >= 0.90
                && (own.Payload is not IActiveCraftingRecipe ownCraft
                    || HasReachableRecipeSupply(ctx, focusSkillId, ownCraft, nonCombatOnly: skipCombatSources));
            bool preferOwnOverUnreliable = own != null && own.Weight >= 0.75
                && (route.Entry == null || !route.Reliable || (ownDeterministic && route.Entry.Weight < 0.75)
                    || (ownDeterministic && objective.StartsWith("Upgrade", StringComparison.Ordinal)));

            if (route.Entry == null || preferOwnOverUnreliable)
            {
                // Only the focused skill makes this reliably (e.g. Smithing smelts its own Mithril Bars instead of
                // relying on a low-chance Mining side-drop): helpers supply the recipe's inputs (Mithril Ore, Coal)
                // and the focused skill prioritizes crafting/gathering it itself.
                if (own != null)
                {
                    RecordResolvedSupply();
                    if (string.IsNullOrEmpty(ctx.Cache.FocusOwnSkillId))
                        ctx.Cache.FocusOwnSkillId = focusSkillId;
                    if (objective.StartsWith("Upcoming upgrade", StringComparison.Ordinal))
                    {
                        ctx.Cache.FocusOwnUpcomingTargets[item] = Math.Max(ctx.Cache.FocusOwnUpcomingTargets.GetValueOrDefault(item), targetQty);
                    }
                    else
                    {
                        int prevOwn = ctx.Cache.FocusOwnTargets.GetValueOrDefault(item);
                        ctx.Cache.FocusOwnTargets[item] = Math.Max(prevOwn, targetQty);
                        if (objective is not ("Best profit recipe" or "Best XP recipe"))
                            ctx.Cache.FocusOwnPriorityTargets[item] = Math.Max(ctx.Cache.FocusOwnPriorityTargets.GetValueOrDefault(item), targetQty);
                    }
                    if (own.Payload is IActiveCraftingRecipe ownRecipe && incrementalUncovered > 0)
                    {
                        long crafts = (long)Math.Ceiling(incrementalUncovered / Math.Max(0.05, own.Weight));
                        var ownCosts = SkillAutomationHandlers.GetCraftingItemCosts(ownRecipe).ToList();
                        bool multiInputOwn = ownCosts.Count > 1;
                        foreach (var (material, quantity) in ownCosts)
                        {
                            if (quantity <= 0) continue;
                            int needMat = (int)Math.Min(int.MaxValue, (long)quantity * crafts);
                            int target = (int)Math.Min(int.MaxValue, (long)needMat + ctx.ReservedItemCount(material));
                            int childMult = multiInputOwn ? Math.Clamp(quantity * 2, 1, 4) : Math.Clamp(quantity, 1, 4);
                            ResolveItemSupplyCore(ctx, focusSkillId, focusSkillName, material, target, visiting, overrides, depth + 1,
                                skipCombatSources, objective, allowPurchases, allowGrainMill, reservedSkills: reservedSkills, batchMultiplier: childMult,
                                allowLastEquipmentCopy: AutoContext.IsEquipmentUpgradeTarget(item));
                        }
                    }
                    else if (own.Payload is ActiveHuntingAnimal ownAnimal && !CanTrackOrBuyTrap(ctx, ownAnimal)
                        && SelectCraftableHuntingTrap(ctx, focusSkillId, ownAnimal, visiting, skipCombatSources) is { } ownTrap)
                    {
                        int trapNeed = EstimateHuntingTrapBatch(own.Weight, ownAnimal, Math.Max(1, incrementalUncovered));
                        if (_ledger.Class <= 1)
                            RecordRecipeReserve(ctx, focusSkillId, ownTrap, trapNeed, additive: true, consumerItem: item);
                        int trapTarget = (int)Math.Min(int.MaxValue, (long)trapNeed + ctx.ReservedItemCount(ownTrap));
                        if (ResolveItemSupplyCore(ctx, focusSkillId, focusSkillName, ownTrap, trapTarget, visiting, overrides, depth + 1,
                            skipCombatSources, objective, allowPurchases, allowGrainMill, reservedSkills: reservedSkills,
                            batchMultiplier: Math.Clamp(trapNeed, 1, 4)) || ctx.GetSpendableItemCount(ownTrap) >= trapNeed)
                            ctx.Cache.RecordPlannedSupply(ownTrap, trapTarget, _ledger.Class == 0);
                    }
                    visiting.Remove(item);
                    return true;
                }
                bool openedFallback = ResolveOpenableSupply();
                bool shopFallback = !openedFallback && !millSupplied && allowPurchases && ResolveShopSupply(
                    ctx, focusSkillId, focusSkillName, item, targetQty, visiting, overrides, depth, skipCombatSources, objective, allowGrainMill, reservedSkills);
                if (openedFallback || millSupplied || shopFallback) RecordResolvedSupply();
                if (!openedFallback && !shopFallback && rareSkipped != null && !overrides.Values.Any(request => request.TargetItem == item || request.ContainerOutput == item))
                    ctx.Cache.AddRareNote(item, FormatTooRareNote(item, rareSkipped));
                visiting.Remove(item);
                return openedFallback || millSupplied || shopFallback;
            }

            if (ctx.Cache.HelperQueue.Collecting)
            {
                foreach (var candidate in ranked.Where(candidate => (candidate.HasIngredients || candidate.Reliable)
                    && !reservedSkills.Contains(candidate.Entry.SkillEntityId)
                    && !CombatFocusAutomation.CombatIdsSet.Contains(candidate.Entry.SkillEntityId)))
                    ctx.Cache.HelperQueue.Offer(candidate.Entry.SkillEntityId, MakeRequest(candidate.Entry, candidate.HasIngredients));
            }

            // Reserve the worker slot while resolving sub-dependencies ONLY if this step can already run or is a direct
            // gatherer. Unready multi-step crafts (e.g. Ironsteel Spike Shield waiting on Ironsteel Bar) must not lock
            // the same worker slot away from their own ready prerequisites.
            bool isDirectProducer = best.Entry != null && best.Entry.Payload is WoodcuttingTree or MiningRock
                or ActiveFishingRecipe or ActiveThievingRecipe or FarmingRecipe;
            string? reservedSkillId = null;
            if (best.Entry != null && (best.HasIngredients || isDirectProducer)
                && reservedSkills.Add(best.Entry.SkillEntityId))
                reservedSkillId = best.Entry.SkillEntityId;
            try
            {
                bool routeCanRun = route.HasIngredients || route.Reliable;
                if (routeCanRun && route.Entry.Ingredients is { } inputs)
                {
                    var materials = route.Entry.Payload is IActiveCraftingRecipe recipe
                        ? SkillAutomationHandlers.GetCraftingItemCosts(recipe)
                        : inputs.Items.GroupBy(cost => cost.Item).Select(group => (Item: group.Key, Quantity: group.Sum(cost => cost.Quantity)));
                    int guaranteedYield = route.Entry.Payload is IActiveCraftingRecipe crafting
                        ? (CraftingProducts(crafting)?.Where(product => product.Item == item && product.Chance >= 1).Sum(product => product.Quantity) ?? 0)
                        : 0;
                    double yieldPerCraft = guaranteedYield > 0 ? guaranteedYield : Math.Max(0.05, route.Entry.Weight);
                    long craftsNeeded = (long)Math.Ceiling(Math.Max(1, incrementalUncovered) / yieldPerCraft);
                    int remainingOutput = Math.Max(1, targetQty - usableItem);
                    var materialList = materials.ToList();
                    bool multiMaterial = materialList.Count > 1;
                    foreach (var (material, quantity) in materialList)
                    {
                        if (quantity <= 0) continue;
                        int fullNeed = (int)Math.Min(int.MaxValue, (long)quantity * craftsNeeded);
                        int spendable = _currentGearProjectItem != null
                            ? (AutoContext.IsEquipmentUpgradeIngredient(material) && AutoContext.IsEquipmentUpgradeTarget(item)
                                ? ctx.GetUpgradeEquipmentCount(material, _currentGearProjectItem)
                                : ctx.GetSpendableGearUpgradeMaterialCount(material, _currentGearProjectItem))
                            : ctx.GetSpendableItemCount(material);
                        int matMult = multiMaterial ? Math.Clamp(quantity * 2, 1, 4) : Math.Clamp(quantity, 1, 4);
                        bool directGatherer = guaranteedYield > 0 && ctx.Cache.ProducersByItem.TryGetValue(material, out var sources)
                            && sources.Any(source => IsDirectGatherer(source, material)
                                && (_currentCanAssignSkill?.Invoke(source.SkillEntityId) ?? true)
                                && !reservedSkills.Contains(source.SkillEntityId)
                                && (!overrides.TryGetValue(source.SkillEntityId, out var assigned) || assigned.TargetItem == material)
                                && IsSourceUnlockedAndSafe(ctx, source));
                        if (directGatherer)
                        {
                            // The focused gatherer has no external request/hold to keep its own
                            // buffer alive. Gather the actual missing upgrade input, not a tiny
                            // low-water buffer which can report "enough" while the helper is busy.
                            bool ownUpgradeInput = (_ledger.Class <= 1 && objective.StartsWith("Upgrade", StringComparison.Ordinal)
                                && ctx.Cache.ProducersByItem[material].Any(source => source.SkillEntityId == focusSkillId
                                    && IsDirectGatherer(source, material) && IsSourceUnlockedAndSafe(ctx, source)))
                                || _currentGearProjectItem != null;
                            int buffer = ownUpgradeInput ? fullNeed : CraftingInputBuffer(spendable, quantity, remainingOutput, guaranteedYield,
                                ctx.Cache.CachedFocusOverrides.Values.Any(prior => prior.BufferFor == route.Entry
                                    && prior.TargetItem == material && prior.ForSkillId == focusSkillId
                                    && prior.ForSkillName == focusSkillName && prior.Objective == objective));
                            // When focused multi-input crafting (e.g. Smithing bars needing Ore + Coal, including Class 2 repairs) draws from a direct
                            // gatherer like Mining, give Mining a balanced multi-craft batch so Smithing doesn't starve on rock switches.
                            if (_ledger.Class <= 2 && multiMaterial && fullNeed > buffer
                                && route.Entry.Payload is IActiveCraftingRecipe bufferRecipe)
                            {
                                double routeMs = SkillAutomationHandlers.CraftDurationMs(bufferRecipe);
                                int stockCap = PullMath.StockTarget(quantity, routeMs, 0);
                                int desiredBuf = Math.Min(fullNeed, Math.Max(buffer, Math.Min(stockCap, quantity * 15)));
                                int lowMark = Math.Min(desiredBuf, Math.Max(quantity * 2, quantity * 6));
                                bool priorActive = ctx.Cache.CachedFocusOverrides.Values.Any(prior => prior.BufferFor == route.Entry
                                    && prior.TargetItem == material && prior.ForSkillId == focusSkillId
                                    && prior.ForSkillName == focusSkillName && prior.Objective == objective);
                                if (spendable < (priorActive ? desiredBuf : lowMark))
                                    buffer = desiredBuf;
                            }
                            if (_ledger.Class <= 1 && (buffer > 0 || spendable > 0))
                                RecordRecipeReserve(ctx, focusSkillId, material, fullNeed, additive: true, consumerItem: item);
                            bool matOk = spendable >= buffer;
                            if (buffer > 0 && spendable < buffer)
                            {
                                int missingMat = buffer - spendable;
                                int bufferTarget = _currentGearProjectItem != null
                                    ? (int)Math.Min(int.MaxValue, (long)ctx.ReservedGearInputCount(material) + missingMat)
                                    : (int)Math.Min(int.MaxValue, (long)buffer + ctx.ReservedItemCount(material));
                                matOk = ResolveItemSupplyCore(ctx, focusSkillId, focusSkillName, material, bufferTarget, visiting, overrides, depth + 1,
                                    skipCombatSources, objective, false, allowGrainMill,
                                    bufferFor: route.Entry, reservedSkills: reservedSkills, batchMultiplier: matMult);
                            }
                            if (matOk || spendable >= fullNeed)
                                ctx.Cache.RecordPlannedSupply(material, (int)Math.Min(int.MaxValue,
                                    (long)fullNeed + ctx.ReservedItemCount(material)), _ledger.Class == 0);
                            continue;
                        }
                        if (_ledger.Class <= 1)
                            RecordRecipeReserve(ctx, focusSkillId, material, fullNeed, additive: true, consumerItem: item);
                        int target = (int)Math.Min(int.MaxValue, (long)fullNeed + ctx.ReservedItemCount(material));
                        bool childOk = ResolveItemSupplyCore(ctx, focusSkillId, focusSkillName, material, target, visiting, overrides, depth + 1,
                            skipCombatSources, objective, allowPurchases, allowGrainMill, reservedSkills: reservedSkills, batchMultiplier: matMult,
                            allowLastEquipmentCopy: AutoContext.IsEquipmentUpgradeTarget(item));
                        if (childOk || spendable >= fullNeed)
                            ctx.Cache.RecordPlannedSupply(material, (int)Math.Min(int.MaxValue,
                                (long)fullNeed + ctx.ReservedItemCount(material)), _ledger.Class == 0);
                    }
                }
                if (routeCanRun && route.Entry.Payload is ActiveHuntingAnimal huntAnimal && !CanTrackOrBuyTrap(ctx, huntAnimal)
                    && SelectCraftableHuntingTrap(ctx, focusSkillId, huntAnimal, visiting, skipCombatSources) is { } neededTrap)
                {
                    int trapNeed = EstimateHuntingTrapBatch(route.Entry.Weight, huntAnimal, Math.Max(1, incrementalUncovered));
                    if (_ledger.Class <= 1)
                        RecordRecipeReserve(ctx, focusSkillId, neededTrap, trapNeed, additive: true, consumerItem: item);
                    int trapTarget = (int)Math.Min(int.MaxValue, (long)trapNeed + ctx.ReservedItemCount(neededTrap));
                    bool trapOk = ResolveItemSupplyCore(ctx, focusSkillId, focusSkillName, neededTrap, trapTarget, visiting, overrides, depth + 1,
                        skipCombatSources, objective, allowPurchases, allowGrainMill, reservedSkills: reservedSkills,
                        batchMultiplier: Math.Clamp(trapNeed, 1, 4));
                    if (trapOk || ctx.GetSpendableItemCount(neededTrap) >= trapNeed)
                        ctx.Cache.RecordPlannedSupply(neededTrap, trapTarget, _ledger.Class == 0);
                }
            }
            finally
            {
                if (reservedSkillId != null) reservedSkills.Remove(reservedSkillId);
            }

            var pullable = ranked.Where(candidate => candidate.HasIngredients || candidate.Reliable)
                .Select(candidate => new PullCandidate(candidate.Entry, MakeRequest(candidate.Entry, candidate.HasIngredients),
                    MeasuredUnitMs(ctx, candidate.Entry, item)))
                .ToList();
            if (pullable.Count > 0 || millSupplied)
                RecordResolvedSupply();
            _ledger.Post(containerOutput ?? item, containerOutput != null ? containerOutputQuantity : targetQty, pullable);
            if (best.Entry != null && !overrides.ContainsKey(best.Entry.SkillEntityId)
                && (best.HasIngredients || isDirectProducer || best.Entry.Payload is ActiveHuntingAnimal))
            {
                overrides[best.Entry.SkillEntityId] = MakeRequest(best.Entry, best.HasIngredients);
                _ledger.NotePlanned(best.Entry.SkillEntityId);
            }

            visiting.Remove(item);
            return pullable.Count > 0 || millSupplied;

            FocusSupplyRequest MakeRequest(SupplySourceEntry source, bool ready) => new()
            {
                ForSkillName = focusSkillName,
                ForSkillId = focusSkillId,
                PullClass = _ledger.Class,
                GearPriority = _ledger.Class == 0,
                TargetItem = item,
                TargetQuantity = targetQty,
                BatchMultiplier = Math.Clamp(batchMultiplier, 1, 6),
                IsDirectIngredient = depth == 0,
                Source = source,
                Ready = ready,
                Objective = objective,
                ContainerOutput = containerOutput,
                ContainerOutputQuantity = containerOutputQuantity,
                OpenAsBatch = openAsBatch,
                BufferFor = bufferFor,
                GearProjectItem = _currentGearProjectItem,
                ActionName = SourceName(source)
            };
        }

        private static bool IsDirectGatherer(SupplySourceEntry source, Item item) => source.Payload switch
        {
            WoodcuttingTree tree => tree.Recipe.Product.Item == item,
            MiningRock rock => rock.Recipe.Product.Item == item,
            _ => false
        };

        internal static int CraftingInputBuffer(int spendable, int costPerCraft, int missingOutput, int guaranteedYield, bool continuing)
        {
            if (costPerCraft <= 0 || missingOutput <= 0 || guaranteedYield <= 0) return 0;
            long runs = (missingOutput + (long)guaranteedYield - 1) / guaranteedYield;
            long high = Math.Min(5L, runs) * costPerCraft;
            long low = Math.Min(2L, runs) * costPerCraft;
            return spendable >= Math.Min(int.MaxValue, continuing ? high : low) ? 0 : (int)Math.Min(int.MaxValue, high);
        }

        internal static int RequiredOpenings(int missing, int guaranteedYield) =>
            guaranteedYield > 0 ? (int)Math.Max(1L, (Math.Max(1, missing) + (long)guaranteedYield - 1) / guaranteedYield) : 1;

        private static string SourceName(SupplySourceEntry source) => source.Payload switch
        {
            WoodcuttingTree tree => tree.Recipe.DisplayName?.Text ?? "Woodcutting",
            MiningRock rock => rock.Recipe.DisplayName?.Text ?? "Mining",
            ActiveFishingRecipe recipe => recipe.Recipe.DisplayName?.Text ?? "Fishing",
            ActiveHuntingAnimal animal => animal.Animal.DisplayName?.Text ?? "Hunting",
            ActiveThievingRecipe recipe => recipe.Recipe.DisplayName?.Text ?? "Thieving",
            ActiveArtisanRecipe recipe => recipe.Recipe.DisplayName?.Text ?? "Crafting",
            ActiveCookingRecipe recipe => recipe.Recipe.DisplayName?.Text ?? "Cooking",
            ActiveFiremakingRecipe recipe => recipe.Recipe.DisplayName?.Text ?? "Firemaking",
            ActiveHerbloreRecipe recipe => recipe.Recipe.DisplayName?.Text ?? "Herblore",
            FarmingRecipe recipe => recipe.DisplayName?.Text ?? "Farming",
            _ => source.Kind.ToString()
        };

        public static bool CanAssignCombatHelper(AutoContext ctx, string skillId) =>
            !CombatFocusAutomation.CombatIdsSet.Contains(skillId)
            && (_currentCanAssignSkill?.Invoke(skillId) ?? true)
            && ctx.Cache.SkillById.TryGetValue(skillId, out var entity) && ctx.IsEntityUnlocked(entity);

        public static bool HasReachableNonCombatSupply(AutoContext ctx, string focusSkillId, RecipeIngredients? ingredients,
            bool allowEquipmentLastCopy = false, Item? gearProjectItem = null) =>
            HasReachableSupplyCore(ctx, focusSkillId, ingredients, nonCombatOnly: true,
                allowEquipmentLastCopy: allowEquipmentLastCopy, gearProjectItem: gearProjectItem);

        public static bool HasReachableNonCombatSupply(AutoContext ctx, string focusSkillId, IEnumerable<(Item Item, int Quantity)>? costs,
            bool allowEquipmentLastCopy = false, Item? gearProjectItem = null) =>
            HasReachableSupplyCore(ctx, focusSkillId, costs, nonCombatOnly: true,
                allowEquipmentLastCopy: allowEquipmentLastCopy, gearProjectItem: gearProjectItem);

        internal static bool CanSupplyCombatGearProject(AutoContext ctx, string focusSkillId, Item item)
        {
            var previous = _currentCanAssignSkill;
            // A worker already occupied by the primary Focus still makes this gear reachable;
            // only dispatch is deferred, not the queued project or its GP reservation.
            _currentCanAssignSkill = id => (previous?.Invoke(id) ?? false) || AutomationConfigStore.CanHelpGear(id);
            try { return CanSupplyCombatItem(ctx, focusSkillId, item); }
            finally { _currentCanAssignSkill = previous; }
        }

        public static bool CanSupplyCombatItem(AutoContext ctx, string focusSkillId, Item item)
        {
            bool equipmentTarget = AutoContext.IsEquipmentUpgradeTarget(item);
            if (ctx.Cache.ProducersByItem.TryGetValue(item, out var sources)
                && sources.Any(source => CanAssignCombatHelper(ctx, source.SkillEntityId)
                    && IsSourceUnlockedAndSafe(ctx, source)
                    && !IsUnrealisticDrop(source)
                    && (source.Payload is IActiveCraftingRecipe cr
                        ? HasReachableNonCombatSupply(ctx, focusSkillId, SkillAutomationHandlers.GetCraftingItemCosts(cr), equipmentTarget, item)
                        : HasReachableNonCombatSupply(ctx, focusSkillId, source.Ingredients, equipmentTarget, item))))
                return true;
            if (ctx.Cache.ItemUpgradeByOutput.TryGetValue(item, out var upgrade)
                && AutoContext.AreMet(upgrade.Requirements) && AutoContext.AreMet(upgrade.DisplayRequirements)
                && HasReachableNonCombatSupply(ctx, focusSkillId, upgrade.Costs, equipmentTarget, item))
                return true;
            return ctx.Shop?.Shop?.PurchaseableItems.TryGetValue(item, out var purchases) == true
                && purchases.Any(p => CanBuyShopPurchase(ctx, p));
        }

        /// <summary>records the focused skill's upgrades that can't be made yet, with the reason for each material, and
        /// holds the stock already in the bank for them (no gold, no workers). Bounded: a few upgrades, recursion depth 3.</summary>
        private static void RecordBlockedFocusUpgrades(AutoContext ctx, GameEntity skill, List<ShopPurchase> purchases)
        {
            string skillName = skill.DisplayName?.Text ?? skill.LocalId;
            foreach (var purchase in purchases.Take(3))
            {
                var items = new List<(Item Item, int Quantity, string Blocker)>();
                foreach (var group in purchase.Costs.Items.GroupBy(cost => cost.Item))
                {
                    int quantity = (int)Math.Min(int.MaxValue, group.Sum(cost => (long)cost.Quantity));
                    string blocker = ctx.GetUsableItemCount(group.Key) >= quantity ? ""
                        : DescribeSupplyBlocker(ctx, skill.Id, group.Key, quantity) ?? "";
                    items.Add((group.Key, quantity, blocker));
                    // Keep what is already in the bank for it (e.g. Dragonite Bars from drops) so nothing else spends it.
                    // It can't be produced yet, so this only protects stock; no worker is asked for it.
                    if (ctx.Cache.ReservedFocusItems.ContainsKey(group.Key) || ctx.Cache.ReservedRecipeItems.ContainsKey(group.Key)) continue;
                    string owner = $"{purchase.DisplayName?.Text ?? purchase.LocalId} ({skillName} upgrade, not makeable yet)";
                    ctx.Cache.ReservedUpcomingItems[group.Key] = (int)Math.Min(int.MaxValue,
                        (long)ctx.Cache.ReservedUpcomingItems.GetValueOrDefault(group.Key) + quantity);
                    ctx.Cache.RecordUpcomingOwner(group.Key, owner, quantity);
                }
                ctx.Cache.BlockedFocusUpgrades.Add(new BlockedFocusUpgrade(purchase.Id,
                    purchase.DisplayName?.Text ?? purchase.LocalId, skillName, AutomationBudget.GoldCost(purchase.Costs.Currencies), items));
            }
        }

        /// <summary>why an item can't be supplied now, e.g. "Dragonite Bar <- Dragonite Ore needs Mining Lv85".
        /// Null when it can be supplied. Prefers a level requirement (the most actionable reason).</summary>
        internal static string? DescribeSupplyBlocker(AutoContext ctx, string focusSkillId, Item item, int quantity,
            int depth = 0, HashSet<Item>? visited = null)
        {
            string name = item.DisplayName?.Singular ?? item.LocalId;
            if (HasReachableSupply(ctx, focusSkillId, new[] { (item, Math.Max(1, quantity)) })) return null;
            visited ??= new HashSet<Item>();
            if (depth >= 3 || !visited.Add(item)) return name + " can't be made yet";
            try
            {
                if (!ctx.Cache.ProducersByItem.TryGetValue(item, out var sources) || sources.Count == 0)
                    return name + " has no known source";
                string? best = null;
                foreach (var source in sources)
                {
                    if (IsUnrealisticDrop(source) || IsMiningSideDropUnavailable(source, item)) continue;
                    var producer = ctx.Cache.SkillById.GetValueOrDefault(source.SkillEntityId);
                    string producerName = producer?.DisplayName?.Text ?? source.SkillEntityId.Split(':')[^1];
                    string reason;
                    if (producer != null && !ctx.IsEntityUnlocked(producer))
                        reason = $"{name} needs {producerName} unlocked";
                    else if (!IsSourceUnlockedAndSafe(ctx, source))
                    {
                        var parts = new List<string>();
                        foreach (var group in SourceRequirementGroups(source)) AutoContext.DescribeUnmetConditions(group, parts);
                        reason = parts.Count > 0 ? $"{name} needs {string.Join(", ", parts.Distinct().Take(2))}"
                            : $"{name}: {producerName} can't do it safely yet";
                    }
                    else if (!AutomationConfigStore.IsSkillEnabled(source.SkillEntityId) && source.SkillEntityId != focusSkillId
                        && !AutomationConfigStore.IsHelperMode(source.SkillEntityId))
                        reason = $"{name}: {producerName} is off";
                    else
                    {
                        var inputs = source.Payload is IActiveCraftingRecipe craft
                            ? SkillAutomationHandlers.GetCraftingItemCosts(craft).ToList()
                            : source.Ingredients?.Items.GroupBy(cost => cost.Item).Select(g => (g.Key, g.Sum(cost => cost.Quantity))).ToList()
                                ?? new List<(Item, int)>();
                        string? inner = null;
                        foreach (var (input, inputQty) in inputs)
                            if ((inner = DescribeSupplyBlocker(ctx, focusSkillId, input, inputQty, depth + 1, visited)) != null) break;
                        reason = inner != null ? $"{name} <- {inner}" : $"{name}: {producerName} can't make it now";
                    }
                    if (best == null || (reason.Contains(" Lv", StringComparison.Ordinal) && !best.Contains(" Lv", StringComparison.Ordinal)))
                        best = reason;
                }
                return best ?? name + " has no usable source";
            }
            finally { visited.Remove(item); }
        }

        /// <summary>The requirement groups that decide whether a supply source is unlocked (for describing what is missing).</summary>
        private static IEnumerable<ConditionGroup?> SourceRequirementGroups(SupplySourceEntry src)
        {
            switch (src.Payload)
            {
                case WoodcuttingTree t: return new[] { t.Recipe.Requirements, t.Recipe.DisplayRequirements, t.Category.Requirements, t.Category.DisplayRequirements };
                case MiningRock r: return new[] { r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Category.Requirements, r.Category.DisplayRequirements };
                case ActiveFishingRecipe f: return new[] { f.Recipe.Requirements, f.Recipe.DisplayRequirements, f.Location.Requirements, f.Location.DisplayRequirements };
                case ActiveHuntingAnimal a: return new[] { a.Animal.Requirements, a.Animal.DisplayRequirements, a.Location?.Location.Requirements, a.Location?.Location.DisplayRequirements };
                case ActiveThievingRecipe th: return new[] { th.Recipe.Requirements, th.Recipe.DisplayRequirements, th.Recipe.Category?.Requirements, th.Recipe.Category?.DisplayRequirements };
                case FarmingRecipe fr: return new[] { fr.Requirements, fr.DisplayRequirements, fr.Category?.Requirements, fr.Category?.DisplayRequirements };
                case ActiveCookingRecipe cr: return new[] { cr.Recipe.Requirements, cr.Recipe.DisplayRequirements, cr.Category?.Requirements, cr.Category?.DisplayRequirements };
                case ActiveFiremakingRecipe fm: return new[] { fm.Recipe.Requirements, fm.Recipe.DisplayRequirements, fm.Category?.Requirements, fm.Category?.DisplayRequirements };
                case ActiveHerbloreRecipe hb: return new[] { hb.Recipe.Requirements, hb.Recipe.DisplayRequirements, hb.Category?.Requirements, hb.Category?.DisplayRequirements };
                case ActiveArtisanRecipe ar: return new[] { ar.Recipe.Requirements, ar.Recipe.DisplayRequirements, ar.Category?.Requirements, ar.Category?.DisplayRequirements };
                case Dungeon dungeon: return new[] { dungeon.UnlockRequirements, dungeon.DisplayRequirements };
                case ValueTuple<CombatArea, Enemy> pair: return new[] { pair.Item1.UnlockRequirements, pair.Item1.DisplayRequirements, pair.Item2.Requirements, pair.Item2.DisplayRequirements };
                case ValueTuple<ActiveAgilityCourse, ActiveAgilityCoursePath> course: return new[] { course.Item1.Course.Requirements, course.Item1.Course.DisplayRequirements, course.Item1.Course.Location?.Requirements, course.Item1.Course.Location?.DisplayRequirements };
                default: return Array.Empty<ConditionGroup?>();
            }
        }

        internal static bool IsSourceUnlockedAndSafe(AutoContext ctx, SupplySourceEntry src) =>
            IsQuestSourceUnlockedAndSafe(ctx, src, allowQuestHidden: false);

        internal static bool IsQuestSourceUnlockedAndSafe(AutoContext ctx, SupplySourceEntry src, bool allowQuestHidden)
        {
            static bool CheckUnlock(ConditionGroup? req, ConditionGroup? disp, bool show, ConditionGroup? catReq, ConditionGroup? catDisp, bool questHidden) =>
                questHidden
                    ? SkillAutomationHandlers.CheckQuestRecipeUnlocked(req, disp, catReq, catDisp)
                    : SkillAutomationHandlers.CheckRecipeUnlocked(req, disp, show, catReq, catDisp);

            switch (src.Kind)
            {
                case SupplySourceKind.Woodcutting:
                {
                    var t = (WoodcuttingTree)src.Payload;
                    return CheckUnlock(t.Recipe.Requirements, t.Recipe.DisplayRequirements, t.Recipe.ShowInMilestones, t.Category.Requirements, t.Category.DisplayRequirements, allowQuestHidden);
                }
                case SupplySourceKind.Mining:
                {
                    var r = (MiningRock)src.Payload;
                    if (ctx.Cache.SkillById.GetValueOrDefault("MelvorBase:Mining") is MiningEntity mining)
                        return MiningSightings.CanSelect(ctx, mining, r, out _, allowQuestHidden);
                    return CheckUnlock(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Category.Requirements, r.Category.DisplayRequirements, allowQuestHidden);
                }
                case SupplySourceKind.Fishing:
                {
                    var f = (ActiveFishingRecipe)src.Payload;
                    return CheckUnlock(f.Recipe.Requirements, f.Recipe.DisplayRequirements, f.Recipe.ShowInMilestones, f.Location.Requirements, f.Location.DisplayRequirements, allowQuestHidden);
                }
                case SupplySourceKind.Hunting:
                {
                    var a = (ActiveHuntingAnimal)src.Payload;
                    return CheckUnlock(a.Animal.Requirements, a.Animal.DisplayRequirements, a.Animal.ShowInMilestones, a.Location?.Location.Requirements, a.Location?.Location.DisplayRequirements, allowQuestHidden);
                }
                case SupplySourceKind.Thieving:
                {
                    var th = (ActiveThievingRecipe)src.Payload;
                    return ctx.Thieving != null
                        && CheckUnlock(th.Recipe.Requirements, th.Recipe.DisplayRequirements, th.Recipe.ShowInMilestones, th.Recipe.Category?.Requirements, th.Recipe.Category?.DisplayRequirements, allowQuestHidden)
                        && ctx.Thieving.Action.CanThieveRecipe(th)
                        && ctx.Thieving.Action.GetSuccessChance(th) > 0;
                }
                case SupplySourceKind.Farming:
                {
                    var fr = (FarmingRecipe)src.Payload;
                    return CheckUnlock(fr.Requirements, fr.DisplayRequirements, fr.ShowInMilestones, fr.Category?.Requirements, fr.Category?.DisplayRequirements, allowQuestHidden);
                }
                case SupplySourceKind.Cooking:
                {
                    var cr = (ActiveCookingRecipe)src.Payload;
                    return CheckUnlock(cr.Recipe.Requirements, cr.Recipe.DisplayRequirements, cr.Recipe.ShowInMilestones, cr.Category?.Requirements, cr.Category?.DisplayRequirements, allowQuestHidden);
                }
                case SupplySourceKind.Firemaking:
                {
                    var fm = (ActiveFiremakingRecipe)src.Payload;
                    return CheckUnlock(fm.Recipe.Requirements, fm.Recipe.DisplayRequirements, fm.Recipe.ShowInMilestones, fm.Category?.Requirements, fm.Category?.DisplayRequirements, allowQuestHidden);
                }
                case SupplySourceKind.Herblore:
                {
                    var hb = (ActiveHerbloreRecipe)src.Payload;
                    return CheckUnlock(hb.Recipe.Requirements, hb.Recipe.DisplayRequirements, hb.Recipe.ShowInMilestones, hb.Category?.Requirements, hb.Category?.DisplayRequirements, allowQuestHidden);
                }
                case SupplySourceKind.Smithing:
                case SupplySourceKind.Fletching:
                case SupplySourceKind.Crafting:
                case SupplySourceKind.Runecrafting:
                case SupplySourceKind.Beastcrafting:
                {
                    var ar = (ActiveArtisanRecipe)src.Payload;
                    return CheckUnlock(ar.Recipe.Requirements, ar.Recipe.DisplayRequirements, ar.Recipe.ShowInMilestones, ar.Category?.Requirements, ar.Category?.DisplayRequirements, allowQuestHidden);
                }
                case SupplySourceKind.CombatEnemy:
                {
                    if (ctx.Combat == null) return false;
                    var (area, enemy) = ((CombatArea, Enemy))src.Payload;
                    return AutoContext.AreMet(area.UnlockRequirements) && AutoContext.AreMet(area.DisplayRequirements)
                        && AutoContext.AreMet(enemy.Requirements) && AutoContext.AreMet(enemy.DisplayRequirements)
                        && SkillAutomationHandlers.IsEnemySafeForFocus(ctx, ctx.Combat, enemy);
                }
                case SupplySourceKind.CombatDungeon:
                {
                    if (ctx.Combat == null) return false;
                    var dungeon = (Dungeon)src.Payload;
                    return AutoContext.AreMet(dungeon.UnlockRequirements) && AutoContext.AreMet(dungeon.DisplayRequirements)
                        && SkillAutomationHandlers.IsDungeonSafeForFocus(ctx, ctx.Combat, dungeon);
                }
                case SupplySourceKind.Agility:
                {
                    if (ctx.Agility == null) return false;
                    var (c, _) = ((ActiveAgilityCourse, ActiveAgilityCoursePath))src.Payload;
                    return CheckUnlock(c.Course.Requirements, c.Course.DisplayRequirements, c.Course.ShowInMilestones, c.Course.Location?.Requirements, c.Course.Location?.DisplayRequirements, allowQuestHidden)
                        && (c.Course.EntryCost == null || ctx.CanAfford(c.Course.EntryCost));
                }
                default:
                    return false;
            }
        }

        private static bool CanTrackOrBuyTrap(AutoContext ctx, ActiveHuntingAnimal animal)
        {
            if (animal.SelectedTrap != null && ctx.GetUsableItemCount(animal.SelectedTrap) > 0) return true;
            foreach (var trap in animal.CompatibleTraps)
                if (ctx.GetUsableItemCount(trap) > 0) return true;
            if (animal.Animal.EnableTrapless && AutoContext.AreMet(animal.Animal.TraplessRequirements)) return true;
            if (!ctx.AutoPrepare || ctx.Shop?.Shop is not { } shop) return false;
            long gold = ctx.GetSpendableGoldForNeededItems();
            foreach (var trap in animal.CompatibleTraps)
            {
                if (!shop.PurchaseableItems.TryGetValue(trap, out var purchases)) continue;
                foreach (var p in purchases)
                {
                    if (shop.IsPurchased(p) || !AutoContext.AreMet(p.Requirements) || !AutoContext.AreMet(p.DisplayRequirements)) continue;
                    var cat = p.Subcategory?.Category ?? p.Category;
                    if (cat != null && (!AutoContext.AreMet(cat.Requirements) || !AutoContext.AreMet(cat.DisplayRequirements))) continue;
                    if (AutomationBudget.GoldCost(p.Costs.Currencies) <= gold
                        && p.Costs.Items.All(c => ctx.GetUsableItemCount(c.Item) >= c.Quantity))
                        return true;
                }
            }
            return false;
        }

        private static bool HasCompetingHelperRequest(AutoContext ctx, StaticGameCache cache, string helperId, string currentJobKey, Item currentOutput, DateTime now)
        {
            foreach (var req in _ledger.Requests)
            {
                if (req.Output == currentOutput || ctx.GetUsableItemCount(req.Output) >= req.Need) continue;
                foreach (var candidate in req.Candidates)
                {
                    if (!string.Equals(candidate.Entry.SkillEntityId, helperId, StringComparison.OrdinalIgnoreCase)) continue;
                    var candReq = candidate.Request;
                    if (!candReq.Ready) continue;
                    string candKey = JobKey(helperId, candReq);
                    if (candKey == currentJobKey || cache.CompletedJobs.ContainsKey(candKey) || !cache.HelperWatchdog.Allows(helperId, candReq, now))
                        continue;
                    if (_ledger.CandidateFilter != null && !_ledger.CandidateFilter(helperId, candReq))
                        continue;
                    return true;
                }
            }
            return false;
        }

        private static int EstimateHuntingTrapBatch(double yieldPerCatch, ActiveHuntingAnimal animal, int uncoveredOutput)
        {
            double yield = Math.Max(0.05, yieldPerCatch);
            double trapSuccess = Math.Max(0.25, animal.Animal.BaseTrapSuccessChance);
            long catches = (long)Math.Ceiling(Math.Max(1, uncoveredOutput) / yield);
            return (int)Math.Clamp((long)Math.Ceiling(catches / trapSuccess), 1, 20);
        }

        private static Item? SelectCraftableHuntingTrap(
            AutoContext ctx, string focusSkillId, ActiveHuntingAnimal animal,
            HashSet<Item>? visiting, bool nonCombatOnly)
        {
            if (!ctx.AutoPrepare || (animal.Animal.EnableTrapless && AutoContext.AreMet(animal.Animal.TraplessRequirements)))
                return null;
            if (animal.CompatibleTraps.Count == 0) return null;

            var visited = visiting != null ? new HashSet<Item>(visiting) : new HashSet<Item>();
            Item? bestTrap = null;
            double bestTime = double.PositiveInfinity;
            bool bestIsCraft = false;

            foreach (var trap in animal.CompatibleTraps)
            {
                if (trap == null || ctx.IsBankItemLocked(trap) || !visited.Add(trap)) continue;
                try
                {
                    if (!ctx.Cache.ProducersByItem.TryGetValue(trap, out var sources)) continue;
                    foreach (var src in sources)
                    {
                        bool ownFocus = !string.IsNullOrEmpty(focusSkillId)
                            && string.Equals(focusSkillId, src.SkillEntityId, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(focusSkillId, AutomationConfigStore.Settings.FocusSkillId, StringComparison.OrdinalIgnoreCase)
                            && !CombatFocusAutomation.CombatIdsSet.Contains(src.SkillEntityId)
                            && AutomationConfigStore.CanRunIndependently(src.SkillEntityId);
                        if (!ownFocus && !(_currentCanAssignSkill?.Invoke(src.SkillEntityId) ?? true)) continue;
                        if (!ownFocus && !PullMath.PassiveHelperAllowed(src.SkillEntityId, _ledger.Class)) continue;
                        if (nonCombatOnly && !ownFocus && !CanAssignCombatHelper(ctx, src.SkillEntityId)) continue;
                        if (IsMiningSideDropUnavailable(src, trap)) continue;
                        if (!ctx.Cache.SkillById.TryGetValue(src.SkillEntityId, out var he) || !ctx.IsEntityUnlocked(he)) continue;
                        if (!IsSourceUnlockedAndSafe(ctx, src) || IsUnrealisticDrop(src)) continue;
                        if (src.Payload is not IActiveCraftingRecipe && src.Weight < 0.25) continue;

                        bool ok = src.Payload is IActiveCraftingRecipe craft
                            ? HasReachableSupplyCore(ctx, focusSkillId, SkillAutomationHandlers.GetCraftingItemCosts(craft),
                                depth: 1, visited: visited, nonCombatOnly: nonCombatOnly, allowEquipmentLastCopy: false, gearProjectItem: _currentGearProjectItem)
                            : HasReachableSupplyCore(ctx, focusSkillId, src.Ingredients,
                                depth: 1, visited: visited, nonCombatOnly: nonCombatOnly, allowEquipmentLastCopy: false, gearProjectItem: _currentGearProjectItem);
                        if (!ok) continue;

                        bool isCraft = src.Payload is IActiveCraftingRecipe;
                        double unitMs = SourceUnitMs(src);
                        if (bestTrap == null || (isCraft && !bestIsCraft) || (isCraft == bestIsCraft && unitMs < bestTime))
                        {
                            bestTrap = trap;
                            bestTime = unitMs;
                            bestIsCraft = isCraft;
                        }
                    }
                }
                finally
                {
                    visited.Remove(trap);
                }
            }
            return bestTrap;
        }

        private static void RefreshLiveHelperProgress(StaticGameCache cache, Dictionary<string, FocusSupplyRequest> overrides)
        {
            foreach (var (helperId, req) in overrides.ToArray())
            {
                if (req.TargetItem is not { } item || !cache.HelperJobs.TryGetValue(helperId, out var job) || job.Item != item)
                    continue;
                long done = Math.Clamp(cache.ProducedBy(helperId, item) - job.Start, 0, job.Batch);
                if (req.Batch != job.Batch || req.Delivered != done)
                    overrides[helperId] = req with { Batch = job.Batch, Delivered = done };
            }
        }

        internal static bool IsActivelyConsumingInput(AutoContext ctx, string? skillId, Item inputItem)
        {
            if (string.IsNullOrEmpty(skillId) || !ctx.Cache.SkillById.TryGetValue(skillId, out var skill))
                return false;
            return IsActivelyConsumingInput(ctx, skill, inputItem);
        }

        private static bool IsActivelyConsumingInput(AutoContext ctx, GameEntity skill, Item inputItem)
        {
            if (!ctx.Cache.ReservedRecipeConsumers.TryGetValue(inputItem, out var consumers) || consumers.Count == 0)
                return false;
            var action = SkillAutomationEngine.ActionFor(skill);
            object? activePayload = Melvor2MultiSkill.SkillActivity.NativePayload(action);
            if (activePayload is not IActiveCraftingRecipe craft) return false;
            var products = CraftingProducts(craft);
            var matched = products?.FirstOrDefault(p => consumers.Contains(p.Item))?.Item;
            if (matched == null) return false;
            var spendCtx = ctx.WithAuthorization(allowRecipeInputSpend: true, authorizedTargetItem: matched);
            return SkillAutomationHandlers.GetCraftingItemCosts(craft)
                .All(cost => !spendCtx.IsBankItemLocked(cost.Item) && spendCtx.GetSpendableItemCount(cost.Item) >= cost.Quantity)
                && (CraftingIngredients(craft)?.Currencies.All(cost => cost.Currency.LocalId == "GoldPieces"
                    ? spendCtx.GetSpendableGold() >= cost.Quantity : spendCtx.GetCurrencyCount(cost.Currency) >= cost.Quantity) ?? true);
        }

        /// <summary>Required own work is selected independently of the helper ledger. The same
        /// native item-target handlers can gather or craft it without giving the focus a helper role.
        /// Explicit recipe pins remain authoritative; automatic XP/GP modes resume once supplied.</summary>
        internal static FocusSupplyRequest? SelectOwnFocusRequest(AutoContext ctx, GameEntity skill)
        {
            var cache = ctx.Cache;
            if (!string.Equals(cache.FocusOwnSkillId, skill.Id, StringComparison.OrdinalIgnoreCase)
                || (cache.FocusOwnPriorityTargets.Count == 0 && cache.FocusOwnUpcomingTargets.Count == 0)
                || CombatIds.Contains(skill.LocalId))
                return null;
            string? manual = ctx.GetManualTarget(skill.Id);
            if (!string.IsNullOrWhiteSpace(manual) && manual is not ("AUTO" or "BEST_XP" or "BEST_GP"))
                return null;

            FocusSupplyRequest? TryPickOwnTarget(Dictionary<Item, int> targets, string objective, bool skipActivelyConsumed)
            {
                foreach (var (item, target) in targets)
                {
                    if (ctx.IsBankItemLocked(item) || ctx.GetUsableItemCount(item) >= target
                        || (skipActivelyConsumed && IsActivelyConsumingInput(ctx, skill, item))
                        || !cache.ProducersByItem.TryGetValue(item, out var sources)) continue;
                    var source = sources.Where(s => s.SkillEntityId == skill.Id
                        && !IsMiningSideDropUnavailable(s, item)
                        && IsSourceUnlockedAndSafe(ctx, s)
                        && !IsUnrealisticDrop(s, Math.Max(1, target - ctx.GetUsableItemCount(item)))
                        && (s.Payload is IActiveCraftingRecipe craft
                            ? SkillAutomationHandlers.GetCraftingItemCosts(craft).All(cost =>
                                !ctx.IsBankItemLocked(cost.Item) && ctx.GetSpendableItemCount(cost.Item) >= cost.Quantity)
                                && (s.Ingredients?.Currencies.All(cost => cost.Quantity <= (cost.Currency.LocalId == "GoldPieces"
                                    ? ctx.GetSpendableGold() : ctx.GetCurrencyCount(cost.Currency))) ?? true)
                            : s.Payload is ActiveHuntingAnimal animal
                                ? ctx.CanAfford(s.Ingredients) && CanTrackOrBuyTrap(ctx, animal)
                                : ctx.CanAfford(s.Ingredients)))
                        .OrderByDescending(s => s.Weight).ThenBy(s => ExpectedObtainMs(s)).FirstOrDefault();
                    if (source == null) continue;
                    var previous = cache.FocusOwnDispatchRequest;
                    if (previous?.ForSkillId == skill.Id && previous.TargetItem == item
                        && previous.TargetQuantity == target && ReferenceEquals(previous.Source, source)
                        && string.Equals(previous.Objective, objective, StringComparison.Ordinal))
                        return previous;
                    return cache.FocusOwnDispatchRequest = new FocusSupplyRequest
                    {
                        ForSkillId = skill.Id, ForSkillName = skill.DisplayName?.Text ?? skill.LocalId,
                        TargetItem = item, TargetQuantity = target, Source = source, Objective = objective,
                        ActionName = SourceName(source), IsDirectIngredient = true, Ready = true
                    };
                }
                return null;
            }

            if (cache.FocusOwnPriorityTargets.Count > 0
                && TryPickOwnTarget(cache.FocusOwnPriorityTargets, "Own focus supplies", skipActivelyConsumed: true) is { } priorityReq)
                return priorityReq;
            if (cache.CurrentFocusWork == FocusWork.Upgrades && cache.FocusOwnUpcomingTargets.Count > 0
                && TryPickOwnTarget(cache.FocusOwnUpcomingTargets, "Upcoming upgrade supplies", skipActivelyConsumed: false) is { } upcomingReq)
                return upcomingReq;
            cache.FocusOwnDispatchRequest = null;
            return null;
        }

        private static void RemoveSelfHelpingOverrides(Dictionary<string, FocusSupplyRequest> overrides, string? focusSkillId)
        {
            foreach (string key in overrides.Keys.ToArray())
            {
                var req = overrides[key];
                if (req.IsQuestWork || (req.GearPriority && !string.Equals(key, req.ForSkillId, StringComparison.OrdinalIgnoreCase))) continue;
                if ((!string.IsNullOrEmpty(focusSkillId) && string.Equals(key, focusSkillId, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrEmpty(req.ForSkillId) && string.Equals(key, req.ForSkillId, StringComparison.OrdinalIgnoreCase)))
                    overrides.Remove(key);
            }
        }

        internal static void ReleaseGearProject(AutoContext ctx, Item projectItem)
        {
            if (projectItem == null) return;
            var cache = ctx.Cache;
            cache.ActiveGearProjects.RemoveAll(pair => pair.Item == projectItem);
            cache.ReservedGearInputsByProject.Remove(projectItem);
            cache.GearProjectGold.Remove(projectItem);
            cache.GearProjectOrder.RemoveAll(item => item == projectItem);
            cache.LastFocusPlanUtc = DateTime.MinValue;
            RecomputeGearReserveTotals(cache, overrides: null);
        }

        internal static void RecomputeGearReserveTotals(StaticGameCache cache, IReadOnlyDictionary<string, FocusSupplyRequest>? overrides)
        {
            cache.ReservedGearInputs.Clear();
            foreach (var projItem in cache.GearProjectOrder)
            {
                if (!cache.ReservedGearInputsByProject.TryGetValue(projItem, out var map)) continue;
                foreach (var (mat, qty) in map)
                {
                    if (qty <= 0) continue;
                    int prev = cache.ReservedGearInputs.GetValueOrDefault(mat);
                    cache.ReservedGearInputs[mat] = (int)Math.Min(int.MaxValue, (long)prev + qty);
                }
            }
            if (overrides == null) return;
            foreach (var (_, req) in overrides)
            {
                if (!req.GearPriority || req.TargetItem is not { } item) continue;
                if (req.Source?.Payload is IActiveCraftingRecipe cr)
                {
                    int rawCount = AutoContext.IsEquipmentUpgradeIngredient(item)
                        ? cache.Game != null && cache.Bank?.Inventory != null && !cache.IsBankItemLocked(cache.Bank.Inventory, item)
                            ? cache.Bank.Inventory.GetQuantity(item) : 0
                        : 0;
                    int avail = req.GearProjectItem != null && req.GearProjectItem != item && AutoContext.IsEquipmentUpgradeIngredient(item)
                        ? rawCount
                        : Math.Max(0, (cache.Bank?.Inventory?.GetQuantity(item) ?? 0) - (AutomationConfigStore.Settings.KeepOneInBank ? 1 : 0));
                    int missing = Math.Max(0, req.TargetQuantity - avail);
                    if (missing == 0) continue;
                    double perCraft = Math.Max(1.0, req.Source.Weight);
                    int crafts = Math.Max(1, (int)Math.Ceiling(missing / perCraft));
                    foreach (var (costItem, costQty) in SkillAutomationHandlers.GetCraftingItemCosts(cr))
                    {
                        if (costItem == null || costQty <= 0) continue;
                        int need = (int)Math.Min(int.MaxValue, (long)costQty * crafts);
                        int prev = cache.ReservedGearInputs.GetValueOrDefault(costItem);
                        if (need > prev) cache.ReservedGearInputs[costItem] = need;
                    }
                }
                else if (!item.Capabilities.TryGet<EquipmentCapability>(out _))
                {
                    int prev = cache.ReservedGearInputs.GetValueOrDefault(item);
                    if (req.TargetQuantity > prev) cache.ReservedGearInputs[item] = req.TargetQuantity;
                }
            }
        }

        private static bool IsGearProjectRootSatisfied(AutoContext ctx, Item item, int qty)
        {
            bool durable = item.Capabilities.TryGet<EquipmentCapability>(out var eq) && !eq.CanEquipQuantity
                || item.Capabilities.TryGet<ToolbeltCapability>(out var tb) && !tb.CanEquipQuantity;
            return durable
                ? (ctx.GetItemCount(item) > 0 || ctx.Combat?.Equipment.IsItemEquipped(item) == true
                    || ctx.Combat?.Toolbelt?.IsItemEquipped(item) == true)
                : ctx.GetUsableItemCount(item) >= qty;
        }

        private static void AccumulateGearProjectReserves(
            AutoContext ctx,
            IReadOnlyDictionary<string, FocusSupplyRequest> overrides,
            Item item,
            int needQty,
            Dictionary<Item, int> projReserve,
            Dictionary<Item, int> claimedBank,
            HashSet<Item> visiting,
            int depth,
            bool allowLastEquipCopy,
            ref long goldHold)
        {
            if (item == null || needQty <= 0 || depth >= 6 || !visiting.Add(item)) return;
            try
            {
                if (ctx.Cache.ItemUpgradeByOutput.TryGetValue(item, out var upg)
                    && AutoContext.AreMet(upg.Requirements)
                    && AutoContext.AreMet(upg.DisplayRequirements)
                    && upg.Costs?.Items != null)
                {
                    long costGold = AutomationBudget.GoldCost(upg.Costs.Currencies);
                    goldHold = AutomationBudget.AddReserve(goldHold,
                        (long)Math.Min(long.MaxValue, (decimal)costGold * needQty));
                    bool equipUpg = AutoContext.IsEquipmentUpgradeTarget(item);
                    foreach (var uiq in upg.Costs.Items)
                    {
                        if (uiq.Item == null || uiq.Quantity <= 0) continue;
                        int costNeed = (int)Math.Min(int.MaxValue, (long)uiq.Quantity * needQty);
                        projReserve[uiq.Item] = (int)Math.Min(int.MaxValue, (long)projReserve.GetValueOrDefault(uiq.Item) + costNeed);

                        bool allowLast = equipUpg && AutoContext.IsEquipmentUpgradeIngredient(uiq.Item);
                        int availRaw = ctx.IsBankItemLocked(uiq.Item) ? 0
                            : (allowLast ? ctx.GetItemCount(uiq.Item) : ctx.GetUsableItemCount(uiq.Item));
                        long heldBefore = (long)claimedBank.GetValueOrDefault(uiq.Item)
                            + ctx.ReservedActiveGoalCount(uiq.Item) + ctx.QuestReservedItemCount(uiq.Item);
                        int freeForThis = (int)Math.Max(0, availRaw - heldBefore);
                        int usedHere = Math.Min(freeForThis, costNeed);
                        claimedBank[uiq.Item] = (int)Math.Min(int.MaxValue, (long)claimedBank.GetValueOrDefault(uiq.Item) + usedHere);
                        int missing = costNeed - usedHere;
                        if (missing > 0)
                            AccumulateGearProjectReserves(ctx, overrides, uiq.Item, missing, projReserve, claimedBank, visiting, depth + 1, allowLast, ref goldHold);
                    }
                    return;
                }

                SupplySourceEntry? craftSource = overrides.Values
                    .FirstOrDefault(req => req.GearPriority && req.TargetItem == item && req.Source?.Payload is IActiveCraftingRecipe)?.Source;
                if (craftSource == null && ctx.Cache.ProducersByItem.TryGetValue(item, out var sources))
                {
                    craftSource = sources
                        .Where(src => src.Payload is IActiveCraftingRecipe && src.Weight >= 0.75
                            && !CombatFocusAutomation.CombatIdsSet.Contains(src.SkillEntityId)
                            && !IsMiningSideDropUnavailable(src, item)
                            && ctx.Cache.SkillById.TryGetValue(src.SkillEntityId, out var he) && ctx.IsEntityUnlocked(he)
                            && IsSourceUnlockedAndSafe(ctx, src))
                        .OrderByDescending(src => src.Weight)
                        .FirstOrDefault();
                }

                if (craftSource?.Payload is IActiveCraftingRecipe cr)
                {
                    bool equipTarget = AutoContext.IsEquipmentUpgradeTarget(item);
                    double perCraft = Math.Max(1.0, craftSource.Weight);
                    int crafts = Math.Max(1, (int)Math.Ceiling(needQty / perCraft));
                    long recipeGold = AutomationBudget.GoldCost(craftSource.Ingredients?.Currencies);
                    goldHold = AutomationBudget.AddReserve(goldHold, (long)Math.Min(long.MaxValue, (decimal)recipeGold * crafts));
                    foreach (var (costItem, costQty) in SkillAutomationHandlers.GetCraftingItemCosts(cr))
                    {
                        if (costItem == null || costQty <= 0) continue;
                        int costNeed = (int)Math.Min(int.MaxValue, (long)costQty * crafts);
                        projReserve[costItem] = (int)Math.Min(int.MaxValue, (long)projReserve.GetValueOrDefault(costItem) + costNeed);

                        bool allowLast = equipTarget && AutoContext.IsEquipmentUpgradeIngredient(costItem);
                        int availRaw = ctx.IsBankItemLocked(costItem) ? 0
                            : (allowLast ? ctx.GetItemCount(costItem) : ctx.GetUsableItemCount(costItem));
                        long heldBefore = (long)claimedBank.GetValueOrDefault(costItem)
                            + ctx.ReservedActiveGoalCount(costItem) + ctx.QuestReservedItemCount(costItem);
                        int freeForThis = (int)Math.Max(0, availRaw - heldBefore);
                        int usedHere = Math.Min(freeForThis, costNeed);
                        claimedBank[costItem] = (int)Math.Min(int.MaxValue, (long)claimedBank.GetValueOrDefault(costItem) + usedHere);
                        int missing = costNeed - usedHere;
                        if (missing > 0)
                            AccumulateGearProjectReserves(ctx, overrides, costItem, missing, projReserve, claimedBank, visiting, depth + 1, allowLast, ref goldHold);
                    }
                }
                else if (ctx.Shop?.Shop?.PurchaseableItems.TryGetValue(item, out var purchases) == true)
                {
                    // Native direct shop grants; choose the cheapest unlocked listing that can grant the item.
                    long shopGold = purchases.Where(p => CanBuyShopPurchase(ctx, p))
                        .Select(p => AutomationBudget.GoldCost(p.Costs.Currencies))
                        .DefaultIfEmpty(0).Min();
                    goldHold = AutomationBudget.AddReserve(goldHold,
                        (long)Math.Min(long.MaxValue, (decimal)shopGold * needQty));
                }
                else if (allowLastEquipCopy && AutoContext.IsEquipmentUpgradeIngredient(item))
                {
                    // Equipment base/root itself is already tracked in parent projReserve when an ItemUpgrade or recipe asks for it.
                }
            }
            finally
            {
                visiting.Remove(item);
            }
        }

        private static void RefreshGearInputReserves(AutoContext ctx, IReadOnlyDictionary<string, FocusSupplyRequest> overrides)
        {
            var cache = ctx.Cache;
            cache.ClearGearProjectReserves();

            var claimedBank = new Dictionary<Item, int>();
            var visitedProjects = new HashSet<Item>();
            foreach (var (projItem, projQty) in cache.ActiveGearProjects)
            {
                if (projItem == null || projQty <= 0 || !visitedProjects.Add(projItem)) continue;
                if (IsGearProjectRootSatisfied(ctx, projItem, projQty)) continue;
                cache.GearProjectOrder.Add(projItem);
                var projReserve = new Dictionary<Item, int>();
                var visiting = new HashSet<Item>();
                long goldHold = 0;
                AccumulateGearProjectReserves(ctx, overrides, projItem, projQty, projReserve, claimedBank, visiting, 0,
                    AutoContext.IsEquipmentUpgradeTarget(projItem), ref goldHold);
                if (goldHold > 0) cache.GearProjectGold[projItem] = goldHold;
                if (projReserve.Count > 0)
                    cache.ReservedGearInputsByProject[projItem] = projReserve;
            }

            RecomputeGearReserveTotals(cache, overrides);
        }

        private static void BuildDependencyQueue(
            AutoContext ctx,
            string? focusSkillId,
            string focusSummary,
            IReadOnlyDictionary<string, FocusSupplyRequest> overrides)
        {
            var cache = ctx.Cache;
            cache.DependencyQueue.Clear();
            var covered = new HashSet<(Item, string)>();

            SupplyQueueDependency[] BuildDeps(FocusSupplyRequest? req)
            {
                var deps = new List<SupplyQueueDependency>();
                if (req?.Source?.Ingredients?.Items is { } items)
                {
                    foreach (var group in items.GroupBy(c => c.Item))
                    {
                        int reqQty = group.Sum(c => c.Quantity);
                        int have = Math.Max(0, ctx.GetSpendableItemCount(group.Key));
                        deps.Add(new SupplyQueueDependency(group.Key, reqQty, have));
                    }
                }
                if (req?.Source?.Payload is ActiveHuntingAnimal depAnimal && !CanTrackOrBuyTrap(ctx, depAnimal))
                {
                    Item? trap = SelectCraftableHuntingTrap(ctx, focusSkillId ?? "", depAnimal, null, !AutomationConfigStore.Settings.CombatSupplyHelpers)
                        ?? depAnimal.CompatibleTraps.FirstOrDefault();
                    if (trap != null && deps.All(d => d.Item != trap))
                        deps.Add(new SupplyQueueDependency(trap, 1, Math.Max(0, ctx.GetSpendableItemCount(trap))));
                }
                return deps.ToArray();
            }

            foreach (var (producerId, req) in overrides.OrderBy(kv => kv.Value.PullClass).ThenBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (req.TargetItem is not { } outItem) continue;
                Item displayItem = req.ContainerOutput ?? outItem;
                int have = req.ContainerOutput == null && req.GearProjectItem is { } gp && outItem != gp
                    && AutoContext.IsEquipmentUpgradeTarget(gp) && AutoContext.IsEquipmentUpgradeIngredient(outItem)
                    ? ctx.GetUpgradeEquipmentCount(outItem, gp)
                    : ctx.GetUsableItemCount(displayItem);
                int need = Math.Max(1, req.ContainerOutput != null ? req.ContainerOutputQuantity : req.TargetQuantity);
                int missing = Math.Max(0, need - have);
                var state = missing == 0
                    ? SupplyQueueState.Completed
                    : !req.Ready
                        ? SupplyQueueState.Blocked
                        : cache.HelperJobs.TryGetValue(producerId, out var job) && job.Item == outItem
                            ? SupplyQueueState.InProgress
                            : SupplyQueueState.Claimed;
                string blocker = state == SupplyQueueState.Blocked
                    ? (!string.IsNullOrEmpty(req.Requirements) ? req.Requirements : "Waiting for dependencies")
                    : "";
                cache.DependencyQueue.Add(new SupplyQueueEntry(
                    req.ForSkillId ?? "",
                    req.ForSkillName,
                    req.Objective,
                    displayItem,
                    need,
                    have,
                    missing,
                    BuildDeps(req),
                    producerId,
                    req.ActionName,
                    req.PullClass,
                    state,
                    blocker));
                covered.Add((displayItem, req.Objective));
            }

            foreach (var req in _ledger.Requests)
            {
                if (req.Candidates.Count == 0) continue;
                var top = req.Candidates[0];
                string obj = top.Request.Objective;
                if (covered.Contains((req.Output, obj))) continue;
                int have = Math.Max(0, ctx.GetUsableItemCount(req.Output));
                int missing = Math.Max(0, req.Need - have);
                var state = missing == 0
                    ? SupplyQueueState.Completed
                    : !top.Request.Ready
                        ? SupplyQueueState.Blocked
                        : SupplyQueueState.Outstanding;
                string producerId = top.Entry.SkillEntityId;
                string reason = state == SupplyQueueState.Blocked
                    ? "Waiting on missing ingredients"
                    : overrides.TryGetValue(producerId, out var busy)
                        ? $"Queued behind {busy.TargetItem?.DisplayName?.Singular ?? busy.ActionName} on {producerId.Replace("MelvorBase:", "")}"
                        : "Queued for available worker";
                cache.DependencyQueue.Add(new SupplyQueueEntry(
                    top.Request.ForSkillId ?? "",
                    top.Request.ForSkillName,
                    obj,
                    req.Output,
                    req.Need,
                    have,
                    missing,
                    BuildDeps(top.Request),
                    producerId,
                    top.Request.ActionName,
                    req.Class,
                    state,
                    reason));
                covered.Add((req.Output, obj));
            }

            foreach (var (projItem, reason) in cache.DeferredGearProjects)
            {
                cache.DependencyQueue.Add(new SupplyQueueEntry(
                    "MelvorBase:Combat",
                    AutomationConfigStore.Settings.CombatTrainingSkillId?.Replace("MelvorBase:", "") ?? "Combat",
                    "Gear upgrades",
                    projItem,
                    1,
                    ctx.GetItemCount(projItem),
                    1,
                    Array.Empty<SupplyQueueDependency>(),
                    "MelvorBase:Smithing",
                    projItem.DisplayName?.Singular ?? projItem.LocalId,
                    0,
                    SupplyQueueState.Blocked,
                    reason));
            }

            foreach (var (shopItem, blocker) in cache.ShopBlockedItems)
            {
                if (covered.Any(c => c.Item1 == shopItem)) continue;
                int have = Math.Max(0, ctx.GetUsableItemCount(shopItem));
                int need = Math.Max(1, cache.PlannedSupplyTargets.GetValueOrDefault(shopItem));
                cache.DependencyQueue.Add(new SupplyQueueEntry(
                    focusSkillId ?? "",
                    focusSummary,
                    "Shop purchase",
                    shopItem,
                    need,
                    have,
                    Math.Max(1, need - have),
                    Array.Empty<SupplyQueueDependency>(),
                    "MelvorBase:Shop",
                    blocker.StatusTag,
                    0,
                    SupplyQueueState.Blocked,
                    blocker.Reason));
            }
        }

        private static bool ResolveShopSupply(
            AutoContext ctx,
            string focusSkillId,
            string focusSkillName,
            Item item,
            int targetQty,
            HashSet<Item> visiting,
            Dictionary<string, FocusSupplyRequest> overrides,
            int depth,
            bool skipCombatSources,
            string objective,
            bool allowGrainMill,
            HashSet<string> reservedSkills)
        {
            if (ctx.Shop?.Shop is not { } shop || ctx.IsBankItemLocked(item)) return false;
            if (!shop.PurchaseableItems.TryGetValue(item, out var rawPurchases) || rawPurchases.Count == 0) return false;

            var eligible = rawPurchases
                .Where(p => p.DefaultBuyLimit != 1 && AutoContext.IsShopPurchaseAllowed(shop, p))
                .OrderBy(p => p.Costs.Items.Count)
                .ThenBy(p => AutomationBudget.GoldCost(p.Costs.Currencies))
                .ToArray();
            if (eligible.Length == 0) return false;

            int missingOut = Math.Max(1, targetQty - ctx.GetUsableItemCount(item));
            ShopPurchase? chosen = null;
            int chosenBatches = 1;
            foreach (var p in eligible)
            {
                if (p.Costs.Items.Any(c => visiting.Contains(c.Item))) continue;
                if (p.Costs.Items.Any(c => ctx.Cache.StaticProtectedItems.Contains(c.Item)
                    && ctx.GetSpendableShopInputCount(c.Item, item) <= 0
                    && !ctx.Cache.ProducersByItem.ContainsKey(c.Item)))
                    continue;
                int grant = 1;
                if (p.Provides?.Items != null)
                {
                    foreach (var gi in p.Provides.Items)
                        if (gi.Item == item) { grant = Math.Max(1, gi.Quantity); break; }
                }
                chosen = p;
                chosenBatches = p.AllowBulkPurchase ? Math.Clamp((int)Math.Ceiling((double)missingOut / grant), 1, 50) : 1;
                break;
            }
            if (chosen == null) return false;

            bool missingInputs = false;
            string firstMissingInput = "";
            if (chosen.Costs.Items.Count > 0)
            {
                foreach (var group in chosen.Costs.Items.GroupBy(c => c.Item))
                {
                    int perBuy = group.Sum(c => Math.Max(1, c.Quantity));
                    long needInpLong = (long)perBuy * chosenBatches;
                    int needInp = (int)Math.Min(int.MaxValue, needInpLong);
                    int haveInp = ctx.GetSpendableShopInputCount(group.Key, item);
                    if (haveInp < perBuy)
                    {
                        missingInputs = true;
                        if (firstMissingInput.Length == 0)
                            firstMissingInput = group.Key.DisplayName?.Singular ?? group.Key.LocalId;
                    }
                    if (haveInp < needInp)
                    {
                        if (_ledger.Class <= 1 && !string.IsNullOrEmpty(focusSkillId))
                            RecordRecipeReserve(ctx, focusSkillId, group.Key, needInp, additive: true, consumerItem: item);
                        int inputTarget = (int)Math.Min(int.MaxValue, (long)needInp + ctx.ReservedItemCount(group.Key));
                        ResolveItemSupplyCore(ctx, focusSkillId, focusSkillName, group.Key, inputTarget, visiting, overrides, depth + 1,
                            skipCombatSources, objective, allowPurchases: true, allowGrainMill: allowGrainMill, reservedSkills: reservedSkills);
                    }
                }
            }

            string itemName = item.DisplayName?.Singular ?? item.LocalId;
            if (chosen.Costs.Currencies.Count > 0)
            {
                foreach (var group in chosen.Costs.Currencies.GroupBy(c => c.Currency))
                {
                    long perBuy = group.Sum(c => Math.Max(0, c.Quantity));
                    if (perBuy <= 0) continue;
                    bool isGold = group.Key.LocalId == "GoldPieces";
                    long avail = isGold ? ctx.GetSpendableGoldForNeededItems() : ctx.GetSpendableShopCurrency(group.Key, allowFullNeeded: true);
                    if (avail < perBuy)
                    {
                        if (isGold)
                        {
                            long wallet = ctx.GetCurrencyCount(group.Key);
                            bool reservedOnly = wallet >= perBuy && !AutomationConfigStore.Settings.AllowReservedGoldForNeededItems;
                            string hint = reservedOnly
                                ? $"Shop needs {perBuy:N0} GP (wallet {wallet:N0} GP is reserved; enable 'Allow GP for needed shop items' in Settings)"
                                : $"Shop needs {perBuy:N0} GP (spendable {avail:N0} GP)";
                            ctx.Cache.ShopBlockedItems[item] = ("Need GP", hint);
                        }
                        else
                        {
                            string currName = group.Key.DisplayName?.Text ?? group.Key.LocalId;
                            ctx.Cache.ShopBlockedItems[item] = ($"Need {currName}", $"Shop needs {perBuy:N0} {currName} (available {avail:N0})");
                        }
                        return true;
                    }
                }
            }

            if (missingInputs && firstMissingInput.Length > 0)
            {
                ctx.Cache.ShopBlockedItems[item] = ($"Need {firstMissingInput}",
                    $"Waiting for {firstMissingInput} to barter for {itemName} in Shop");
            }
            return true;
        }
    }
}
