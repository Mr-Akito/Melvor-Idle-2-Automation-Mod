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
    internal sealed class AutoContext
    {
        private static readonly string[] CategoryTierOrder =
        {
            "Novice", "Easy", "Adept", "Intermediate", "Hard", "Expert"
        };

        public Game Game { get; }
        public StaticGameCache Cache { get; }
        public BankEntity? Bank => Cache.Bank;
        public CombatEntity? Combat => Cache.Combat;
        public ShopEntity? Shop => Cache.Shop;
        public FarmingEntity? Farming => Cache.Farming;
        public ThievingEntity? Thieving => Cache.Thieving;
        public AgilityEntity? Agility => Cache.Agility;
        public bool AutoPrepare { get; }
        public bool AutoEatEnabled { get; }
        public bool KeepOneInBank { get; }
        public bool AutoOpenOpenables { get; }
        public bool ReadOnly { get; }
        public long ReservedUpgradeGold { get; }
        public Func<string, string?>? ManualTargetLookup { get; }

        public bool AllowGearInputSpend { get; }
        public Item? ActiveGearProjectItem { get; }
        public bool AllowRecipeInputSpend { get; }
        public Item? AuthorizedTargetItem { get; }

        public AutoContext(
            StaticGameCache cache,
            bool autoPrepare,
            bool autoEatEnabled = true,
            bool keepOneInBank = true,
            bool autoOpenOpenables = true,
            long reservedUpgradeGold = 0,
            Func<string, string?>? manualTargetLookup = null,
            bool readOnly = false)
            : this(cache, autoPrepare, autoEatEnabled, keepOneInBank, autoOpenOpenables, reservedUpgradeGold, manualTargetLookup, readOnly, allowGearInputSpend: false, activeGearProjectItem: null)
        {
        }

        public AutoContext(
            StaticGameCache cache,
            bool autoPrepare,
            bool autoEatEnabled,
            bool keepOneInBank,
            bool autoOpenOpenables,
            long reservedUpgradeGold,
            Func<string, string?>? manualTargetLookup,
            bool readOnly,
            bool allowGearInputSpend)
            : this(cache, autoPrepare, autoEatEnabled, keepOneInBank, autoOpenOpenables, reservedUpgradeGold, manualTargetLookup, readOnly, allowGearInputSpend, activeGearProjectItem: null)
        {
        }

        public AutoContext(
            StaticGameCache cache,
            bool autoPrepare,
            bool autoEatEnabled,
            bool keepOneInBank,
            bool autoOpenOpenables,
            long reservedUpgradeGold,
            Func<string, string?>? manualTargetLookup,
            bool readOnly,
            bool allowGearInputSpend,
            Item? activeGearProjectItem,
            bool allowRecipeInputSpend = false,
            Item? authorizedTargetItem = null)
        {
            Cache = cache;
            ReadOnly = readOnly;
            Game = cache.Game;
            AutoPrepare = autoPrepare;
            AutoEatEnabled = autoEatEnabled;
            KeepOneInBank = keepOneInBank;
            AutoOpenOpenables = autoOpenOpenables;
            ReservedUpgradeGold = Math.Max(0, reservedUpgradeGold);
            ManualTargetLookup = manualTargetLookup;
            AllowGearInputSpend = allowGearInputSpend;
            ActiveGearProjectItem = activeGearProjectItem;
            AllowRecipeInputSpend = allowRecipeInputSpend;
            AuthorizedTargetItem = authorizedTargetItem;
        }

        internal AutoContext WithAuthorization(
            bool allowRecipeInputSpend,
            Item? authorizedTargetItem = null,
            bool allowGearInputSpend = false,
            Item? activeGearProjectItem = null,
            Func<string, string?>? manualTargetLookup = null) =>
            new(Cache, AutoPrepare, AutoEatEnabled, KeepOneInBank, AutoOpenOpenables, ReservedUpgradeGold,
                manualTargetLookup ?? ManualTargetLookup, ReadOnly, allowGearInputSpend, activeGearProjectItem,
                allowRecipeInputSpend, authorizedTargetItem);

        public string? GetManualTarget(string skillId)
        {
            if (!AutomationConfigStore.IsAssignedHelper(skillId)) return ManualTargetLookup?.Invoke(skillId);
            var supply = Cache.CachedFocusOverrides.GetValueOrDefault(skillId);
            if (supply?.Ready != true) return ManualTargetLookup?.Invoke(skillId);
            return supply?.TargetCurrency?.LocalId == "GoldPieces" ? "BEST_GP" : null;
        }

        public long GetSpendableGold()
        {
            long gp = Cache.GoldCurrency != null ? GetCurrencyCount(Cache.GoldCurrency) : 0;
            bool bypass = AutomationBudget.BypassingFocusReserve;
            return AutomationBudget.CurrentSkill is { } skill
                ? AutomationBudget.Available(skill, gp, bypass ? 0 : Math.Max(ReservedUpgradeGold, AutomationBudget.CurrentReserve),
                    AutomationBudget.SpendingReservedInputs, AutomationBudget.IsSkillUpgrade)
                : AutomationBudget.Available("MelvorBase:Bank", gp, bypass ? 0 : ReservedUpgradeGold);
        }

        public bool HasSpendableGoldFor(IEnumerable<CurrencyQuantity>? currencies) =>
            AutomationBudget.GoldCost(currencies) <= GetSpendableGold();

        public bool CanPayTransaction(InventoryWalletTransaction transaction) =>
            transaction.Items.Removals.GroupBy(cost => cost.Item)
                .All(group => !IsBankItemLocked(group.Key) && GetSpendableItemCount(group.Key) >= group.Sum(cost => (long)cost.Quantity))
            && transaction.Currencies.TotalCurrency.All(kv => kv.Value >= 0 || kv.Key.LocalId != "GoldPieces"
                || (kv.Value != long.MinValue && -kv.Value <= GetSpendableGold()))
            && transaction.Validate() == InventoryWalletTransactionResult.Success;

        public static bool AreMet(ConditionGroup? cg) => cg == null || cg.AreMet;

        public bool IsEntityUnlocked(GameEntity entity)
        {
            // The game's own rule: a save started with "Skip onboarding" opens every skill page regardless of its
            // unlock requirements (PageNavigationButton.UpdateForRequirements checks Game.OnboardingSkipped first).
            if (Cache.Game.OnboardingSkipped) return true;
            if (Cache.NavOptions.TryGetValue(entity.Id, out var opt))
                return AreMet(opt.Requirements) && AreMet(opt.DisplayRequirements);
            return true;
        }

        public static string DescribeUnlockRequirements(AutoContext ctx, GameEntity entity)
        {
            if (!ctx.Cache.NavOptions.TryGetValue(entity.Id, out var opt))
                return "Locked";

            var parts = new List<string>();
            DescribeUnmetConditions(opt.Requirements, parts);
            DescribeUnmetConditions(opt.DisplayRequirements, parts);
            return parts.Count > 0 ? $"Req: {string.Join(", ", parts.Take(3))}" : "Locked";
        }

        /// <summary>Adds a short description of each unmet condition (level, item count, harvest, hunt, kill, currency).</summary>
        internal static void DescribeUnmetConditions(ConditionGroup? cg, List<string> parts)
        {
                if (cg?.Conditions == null) return;
                foreach (var c in cg.Conditions)
                {
                    if (c == null || c.IsMet) continue;
                    switch (c)
                    {
                        case LevelCondition lc when lc.Component?.Entity != null:
                            parts.Add($"{lc.Component.Entity.LocalId} Lv{lc.Level}");
                            break;
                        case ItemStatisticCondition isc when isc.Item != null:
                            parts.Add($"{Math.Max(1, (int)Math.Ceiling(isc.Value))}x {isc.Item.DisplayName?.Singular ?? isc.Item.LocalId}");
                            break;
                        case FarmingRecipeHarvestedStatisticCondition frc when frc.Recipe != null:
                            parts.Add($"Harvest {frc.Recipe.DisplayName?.Text ?? frc.Recipe.LocalId}");
                            break;
                        case HuntingAnimalStatisticCondition hac when hac.Animal != null:
                            parts.Add($"Hunt {hac.Animal.DisplayName?.Text ?? hac.Animal.LocalId}");
                            break;
                        case EnemyStatisticCondition esc when esc.Enemy != null:
                            parts.Add($"Defeat {esc.Enemy.DisplayName?.Text ?? esc.Enemy.LocalId}");
                            break;
                        case CurrencyStatisticCondition csc when csc.Currency != null:
                            parts.Add($"{csc.Value:N0} {csc.Currency.DisplayName?.Text ?? csc.Currency.LocalId}");
                            break;
                        case GamesByMalcs.Melvor2.Components.MasteryGuild.MasteryGuildRankCondition mgc when mgc.Rank != null:
                            parts.Add($"Mastery Guild rank {mgc.Rank.DisplayName?.Text ?? mgc.Rank.LocalId}");
                            break;
                        default:
                            string kind = c.GetType().Name;
                            parts.Add(kind.EndsWith("Condition", StringComparison.Ordinal) ? kind[..^"Condition".Length] : kind);
                            break;
                    }
                }
        }

        public int ComputeBankSignature()
        {
            var inv = Bank?.Inventory;
            if (inv == null) return 0;
            unchecked
            {
                int sig = inv.StackCount * 397;
                var stacks = inv.Stacks;
                for (int i = 0; i < stacks.Count; i++)
                {
                    var stack = stacks[i];
                    sig = sig * 31 + stack.Quantity + stack.Item.GetHashCode();
                    sig = sig * 31 + (stack.IsLocked ? 1 : 0);
                }
                return sig;
            }
        }

        public int GetItemCount(Item? item)
        {
            if (item == null || Bank?.Inventory == null) return 0;
            return Bank.Inventory.GetQuantity(item);
        }

        /// <summary>
        /// Crafting handlers ask this thousands of times per pass; a full bank scan per question was the main cost
        /// of each automation pass. The cache keeps a locked-item set that the game's own lock and stack events
        /// invalidate, so answers stay exact.
        /// </summary>
        public bool IsBankItemLocked(Item item)
        {
            var inventory = Bank?.Inventory;
            if (inventory == null) return false;
            return Cache.IsBankItemLocked(inventory, item);
        }

        public int GetUsableItemCount(Item? item)
        {
            int raw = GetItemCount(item);
            return KeepOneInBank ? Math.Max(0, raw - 1) : raw;
        }

        public int AvailableEquipmentCount(Item item, bool consumable = false)
        {
            int unreserved = (int)Math.Max(0L, (long)GetItemCount(item) - ReservedItemCount(item) - QuestReservedItemCount(item)
                - ReservedGearInputCount(item) - ExternalRecipeReserve(item));
            if (unreserved == 0 || IsBankItemLocked(item)) return 0;
            return consumable && KeepOneInBank ? unreserved - 1 : unreserved;
        }

        public int ReservedActiveGoalCount(Item item)
        {
            long total = (Cache.ReservedFocusItems?.GetValueOrDefault(item) ?? 0) + (long)Cache.ActiveQuestItems.GetValueOrDefault(item);
            if (AutomationBudget.CurrentSkill != "MelvorBase:Ranching") total += Cache.RanchHeldItems.GetValueOrDefault(item);
            return (int)Math.Min(int.MaxValue, total);
        }

        public int ReservedItemCount(Item item)
        {
            long total = ReservedActiveGoalCount(item);
            int upcoming = Cache.ReservedUpcomingItems?.GetValueOrDefault(item) ?? 0;
            if (upcoming > 0) total += upcoming;
            return (int)Math.Min(int.MaxValue, total);
        }

        public int QuestReservedItemCount(Item item) =>
            Cache.QuestReservedItems is { Count: > 0 } q && q.TryGetValue(item, out int qty) ? qty : 0;

        public int ReservedRecipeItemCount(Item item) => Cache.ReservedRecipeItems?.GetValueOrDefault(item) ?? 0;

        public static bool IsEquipmentUpgradeIngredient(Item? item)
        {
            if (item?.Capabilities == null) return false;
            return item.Capabilities.TryGet<EquipmentCapability>(out var eq)
                && !eq.CanEquipQuantity
                && eq.AmmoType == null
                && (eq.ConsumesOn == null || eq.ConsumesOn.Count == 0);
        }

        public static bool IsEquipmentUpgradeTarget(Item? item) => IsEquipmentUpgradeIngredient(item);

        public int ReservedGearInputCount(Item item) => Cache.ReservedGearInputs?.GetValueOrDefault(item) ?? 0;

        public int ReservedOtherGearProjectCount(Item item, Item? activeProject)
        {
            if (activeProject == null) return ReservedGearInputCount(item);
            var order = Cache.GearProjectOrder;
            int idx = order.IndexOf(activeProject);
            if (idx < 0) return ReservedGearInputCount(item);
            long total = 0;
            for (int i = 0; i < idx; i++)
            {
                if (Cache.ReservedGearInputsByProject.TryGetValue(order[i], out var map))
                    total += map.GetValueOrDefault(item);
            }
            return (int)Math.Min(int.MaxValue, total);
        }

        private int ExternalRecipeReserve(Item item)
        {
            int recipeReserve = ReservedRecipeItemCount(item);
            if (recipeReserve <= 0) return 0;

            // Unrelated fallback/XP/GP/training crafts cannot burn recipe reserves even inside the owning skill.
            if (!AllowRecipeInputSpend)
            {
                if (AllowGearInputSpend && ActiveGearProjectItem != null)
                {
                    // Active Class 0 gear projects are already excluded when deferred by Focus, and outrank routine Class 1 buffers.
                    if (Cache.ReservedFocusItems?.ContainsKey(item) != true && Cache.ActiveQuestItems?.ContainsKey(item) != true)
                        return 0;
                }
                return recipeReserve;
            }

            if (Cache.ActiveRecipeOwnerId is { } recipeOwner
                && AutomationBudget.CurrentSkill is { } caller)
            {
                bool sameOwner = string.Equals(caller, recipeOwner, StringComparison.OrdinalIgnoreCase);
                bool readyHelper = Cache.CachedFocusOverrides?.TryGetValue(caller, out var helperReq) == true
                    && helperReq.Ready
                    && (helperReq.IsQuestWork || string.Equals(helperReq.ForSkillId, recipeOwner, StringComparison.OrdinalIgnoreCase));
                if (!sameOwner && !readyHelper)
                    return recipeReserve;

                if (sameOwner && AuthorizedTargetItem != null
                    && !Cache.IsRecipeInputAuthorizedFor(item, AuthorizedTargetItem))
                    return recipeReserve;
            }
            return 0;
        }

        /// <summary>
        /// Valid equipment upgrades may consume the last retained bank copy of an equipment ingredient
        /// instead of forcing a duplicate Keep One craft. Locks, equipped state, and higher-priority
        /// holds remain enforced.
        /// </summary>
        public int GetUpgradeEquipmentCount(Item? item, Item? activeProject = null)
        {
            if (item == null || IsBankItemLocked(item)) return 0;
            if (!IsEquipmentUpgradeIngredient(item))
                return GetSpendableGearUpgradeMaterialCount(item, activeProject);
            Item? scopedProject = activeProject ?? ActiveGearProjectItem;
            long nonProjectReserved = (long)ReservedActiveGoalCount(item) + QuestReservedItemCount(item)
                + ExternalRecipeReserve(item) + ReservedOtherGearProjectCount(item, scopedProject);
            return (int)Math.Max(0, (long)GetItemCount(item) - nonProjectReserved);
        }

        /// <summary>
        /// Materials and consumables used by a gear project retain normal Keep One protection while allowing
        /// that project to consume its own reserved materials.
        /// </summary>
        public int GetSpendableGearUpgradeMaterialCount(Item? item, Item? activeProject = null)
        {
            if (item == null || IsBankItemLocked(item)) return 0;
            int available = GetUsableItemCount(item);
            Item? scopedProject = activeProject ?? ActiveGearProjectItem;
            long reserved = (long)ReservedActiveGoalCount(item) + QuestReservedItemCount(item)
                + ExternalRecipeReserve(item) + ReservedOtherGearProjectCount(item, scopedProject);
            return (int)Math.Max(0, available - reserved);
        }

        public int GetSpendableItemCount(Item? item)
        {
            if (item == null || IsBankItemLocked(item)) return 0;
            int available = GetUsableItemCount(item);
            int questReserve = QuestReservedItemCount(item);
            if (AutomationBudget.SpendingReservedInputs)
                return (int)Math.Max(0, (long)available - questReserve - Cache.ActiveQuestItems.GetValueOrDefault(item)
                    - (AutomationBudget.CanUseRanchReserveForProgression(AutomationBudget.CurrentSkill) ? 0 : Cache.RanchHeldItems.GetValueOrDefault(item)));
            long reserved = (long)ReservedItemCount(item) + questReserve;
            if (!AllowGearInputSpend && !(AutomationBudget.CurrentSkill == "MelvorBase:Ranching" && AutomationBudget.IsSkillUpgrade))
                reserved = Math.Min(int.MaxValue, reserved + ReservedGearInputCount(item));
            else if (ActiveGearProjectItem != null)
                reserved = Math.Min(int.MaxValue, reserved + ReservedOtherGearProjectCount(item, ActiveGearProjectItem));
            int recipeReserve = ExternalRecipeReserve(item);
            if (recipeReserve > 0)
            {
                reserved = Math.Min(int.MaxValue, reserved + recipeReserve);
            }
            return (int)Math.Max(0, available - reserved);
        }

        public string DescribeMissing(IEnumerable<(Item Item, int Quantity)>? items, IEnumerable<CurrencyQuantity>? currencies = null)
        {
            var needs = new List<string>();
            if (items != null)
            {
                foreach (var group in items.GroupBy(cost => cost.Item))
                {
                    long required = group.Sum(cost => (long)cost.Quantity);
                    if (required <= 0) continue;
                    var item = group.Key;
                    string name = item.DisplayName?.Singular ?? item.LocalId;
                    int spendable = GetSpendableItemCount(item);
                    long lacking = required - spendable;
                    if (lacking <= 0) continue;
                    string note = IsBankItemLocked(item) ? " (bank locked)"
                        : GetItemCount(item) >= required ? " (" + ReserveOwner(item) + ")" : "";
                    needs.Add($"{lacking:N0} {name}{note}");
                }
            }
            if (currencies != null)
            {
                foreach (var group in currencies.GroupBy(cost => cost.Currency))
                {
                    bool isGold = group.Key.LocalId == "GoldPieces";
                    long lacking = group.Sum(cost => cost.Quantity) - (isGold ? GetSpendableGold() : GetCurrencyCount(group.Key));
                    if (lacking <= 0) continue;
                    string name = isGold ? "GP available to spend" : group.Key.DisplayName?.Text ?? group.Key.LocalId;
                    needs.Add($"{lacking:N0} {name}");
                }
            }
            return string.Join(", ", needs);
        }

        private string ReserveOwner(Item item)
        {
            if (Cache.RanchHeldItems.GetValueOrDefault(item) > 0)
                return "reserved for Ranching (" + Cache.RanchHeldReasons.GetValueOrDefault(item, "enclosure") + ")";
            if (QuestReservedItemCount(item) > 0) return "reserved for quests";
            if (ReservedItemCount(item) > 0)
                return Cache.CachedFocusShopTargetName.Length > 0
                    ? $"reserved for {Cache.CachedFocusShopTargetName}" : "reserved for the Focus goal";
            if (ReservedRecipeItemCount(item) > 0 && Cache.ActiveRecipeOwnerId is { } id)
                return $"reserved for {Cache.SkillById.GetValueOrDefault(id)?.DisplayName?.Text ?? id.Split(':')[^1]}";
            if ((!AllowGearInputSpend && ReservedGearInputCount(item) > 0)
                || (ActiveGearProjectItem != null && ReservedOtherGearProjectCount(item, ActiveGearProjectItem) > 0))
                return "reserved for combat gear";
            return "kept by Keep at least one item";
        }

        internal bool BankBlocksOutput(IEnumerable<Item>? products) =>
            products != null && Bank?.Inventory is { } inventory && inventory.StackCount >= inventory.MaxStacks
                && products.Any(item => GetItemCount(item) == 0);

        public long GetCurrencyCount(Currency? currency)
        {
            if (currency == null || Bank?.Wallet == null) return 0;
            return Bank.Wallet.GetQuantity(currency);
        }

        public bool CanAfford(RecipeIngredients? ingredients)
        {
            if (ingredients == null) return true;
            foreach (var group in ingredients.Items.GroupBy(cost => cost.Item))
            {
                if (GetSpendableItemCount(group.Key) < group.Sum(cost => (long)cost.Quantity)) return false;
            }
            foreach (var cq in ingredients.Currencies)
            {
                if (cq.Currency.LocalId == "GoldPieces" && GetSpendableGold() < cq.Quantity) return false;
                if (GetCurrencyCount(cq.Currency) < cq.Quantity) return false;
            }
            return true;
        }

        public IReadOnlyList<Item> GetOpenableContainersFor(Item? targetItem)
        {
            if (targetItem == null) return Array.Empty<Item>();
            return Cache.OpenablesByOutput.TryGetValue(targetItem, out var list) ? list : Array.Empty<Item>();
        }

        public bool TryOpenContainersFor(Item? targetItem, bool includeTarget = true)
        {
            if (ReadOnly || !AutoOpenOpenables || targetItem == null) return false;
            bool openedAny = includeTarget && TryOpenBankContainer(targetItem);
            if (Cache.OpenablesByOutput.TryGetValue(targetItem, out var containers))
            {
                foreach (var container in containers)
                    openedAny |= TryOpenBankContainer(container);
            }
            return openedAny;
        }

        private bool TryOpenBankContainer(Item item)
        {
            var bank = Bank;
            if (bank?.Inventory == null || bank.ItemOpening == null ||
                !item.Capabilities.TryGet<OpenableCapability>(out var cap) || !AreMet(cap.Requirements))
                return false;
            int hold = Cache.OpenableStockToHold.GetValueOrDefault(item);
            int usable = Math.Min(GetSpendableItemCount(item), Math.Max(0, GetUsableItemCount(item) - hold));
            // OpenItem takes an item, so a locked stack of that item cannot be excluded from the debit.
            if (usable <= 0 || bank.Inventory.Stacks.Any(stack => stack.Item == item && stack.IsLocked))
                return false;
            return OpenAndRecord(item, Math.Min(usable, 250)) > 0;
        }

        public bool TryOpenMasteryBatch(ItemsOpenedTrigger trigger)
        {
            if (ReadOnly || !AutoOpenOpenables || trigger.Item is not { } item || Bank?.ItemOpening == null
                || !item.Capabilities.TryGet<OpenableCapability>(out var cap) || !AreMet(cap.Requirements))
                return false;
            int count = Math.Max(1, trigger.MinCount ?? 1);
            if (count > (trigger.MaxCount ?? int.MaxValue) || GetSpendableItemCount(item) < count) return false;
            return OpenAndRecord(item, count) >= count;
        }

        private int OpenAndRecord(Item item, int count)
        {
            int opened = Bank!.ItemOpening!.OpenItem(item, count).Count;
            if (opened > 0) Cache.LastContainerOpened = (DateTime.Now, item.DisplayName?.Singular ?? item.LocalId, opened);
            return opened;
        }

        public void OpenAllOpenablesKeepOne()
        {
            if (ReadOnly || !AutoOpenOpenables || Bank?.Inventory == null || Bank?.ItemOpening == null) return;
            int sig = ComputeBankSignature();
            if (sig == Cache.LastOpenableBankSig && KeepOneInBank == Cache.LastOpenableKeepOne)
                return;
            Cache.LastOpenableBankSig = sig;
            Cache.LastOpenableKeepOne = KeepOneInBank;

            var list = Cache.ReusableItemList;
            list.Clear();
            var stacks = Bank.Inventory.Stacks;
            int minKeep = KeepOneInBank ? 1 : 0;
            for (int i = 0; i < stacks.Count; i++)
            {
                var stack = stacks[i];
                if (stack.IsLocked || stack.Quantity <= minKeep || stack.Item == null) continue;
                if (!stack.Item.Capabilities.TryGet<OpenableCapability>(out var cap) || !AreMet(cap.Requirements))
                    continue;
                if ((cap.DropTable?.Items.Count ?? 0) == 0 && cap.AlwaysDrops.Count == 0)
                    continue;
                list.Add(stack.Item);
            }

            // Keep the pre-open signature so the next pass sees remaining batches and new containers.
            foreach (var item in list)
                TryOpenBankContainer(item);
        }

        public void OpenBirdNestsKeepOne() => OpenAllOpenablesKeepOne();

        public void OpenThievingChestsKeepOne() => OpenAllOpenablesKeepOne();

        public void DisableRanchingNativeAutoBuy()
        {
            var ranch = Cache.Ranching?.Passive;
            if (ranch == null) return;
            foreach (var land in ranch.ActiveLand.Values)
            {
                var enc = land.ActiveEnclosure;
                if (enc == null || enc.AutoBuyAnimals.Count == 0) continue;
                foreach (var animal in enc.AutoBuyAnimals.ToList())
                    enc.ToggleAutoBuyForAnimal(animal, false);
            }
        }

        public bool TryBuyShopItem(Item item, int desiredGrantQty, double maxGoldFraction = 0.25, long maxGoldAbsolute = 250000, double maxNonGoldFraction = 0.20)
        {
            if (ReadOnly || Shop?.Shop == null || desiredGrantQty <= 0 || IsBankItemLocked(item)) return false;
            if (!Shop.Shop.PurchaseableItems.TryGetValue(item, out var purchases)) return false;

            using var budget = AutomationBudget.Enter(AutomationBudget.CurrentSkill ?? "MelvorBase:Shop", ReservedUpgradeGold);
            Currency? gpCurr = Cache.GoldCurrency;
            long currentGold = GetSpendableGold();
            long maxGpAllowed = Math.Min(maxGoldAbsolute, (long)(currentGold * maxGoldFraction));

            foreach (var p in purchases)
            {
                if (!AreMet(p.Requirements) || !AreMet(p.DisplayRequirements)) continue;
                if (p.DefaultBuyLimit > 0 && Shop.Shop.IsPurchased(p)) continue;

                int grantPerBuy = 1;
                if (p.Provides?.Items != null)
                {
                    foreach (var gi in p.Provides.Items)
                    {
                        if (gi.Item == item)
                        {
                            grantPerBuy = Math.Max(1, gi.Quantity);
                            break;
                        }
                    }
                }

                int batches = p.AllowBulkPurchase
                    ? Math.Clamp((int)Math.Ceiling((double)desiredGrantQty / grantPerBuy), 1, 50)
                    : 1;

                foreach (var costs in p.Costs.Items.GroupBy(cost => cost.Item))
                {
                    long quantity = costs.Sum(cost => (long)cost.Quantity);
                    if (quantity > 0) batches = (int)Math.Min(batches, GetSpendableItemCount(costs.Key) / quantity);
                }
                if (batches <= 0) continue;

                foreach (var costs in p.Costs.Currencies.GroupBy(cost => cost.Currency))
                {
                    long quantity = costs.Sum(cost => cost.Quantity);
                    if (quantity <= 0) continue;
                    long cap = costs.Key == gpCurr || costs.Key.LocalId == "GoldPieces" ? maxGpAllowed
                        : (long)(GetCurrencyCount(costs.Key) * maxNonGoldFraction);
                    batches = (int)Math.Min(batches, cap / quantity);
                }
                if (batches <= 0) continue;

                batches = Shop.Shop.CapPurchaseQuantity(p, batches);
                if (batches <= 0) continue;

                if (Shop.Shop.ProcessPurchase(p, batches) == InventoryWalletTransactionResult.Success)
                    return true;
            }
            return false;
        }

        public bool TryBuyShopItemIfCheap(Item item, int quantity, long maxGoldSpend)
        {
            return AutomationConfigStore.Settings.AllowReservedGoldForNeededItems
                ? TryBuyNeededShopItem(item, quantity, maxGoldAbsolute: maxGoldSpend)
                : TryBuyShopItem(item, quantity, 0.50, maxGoldSpend);
        }

        internal long GetSpendableGoldForNeededItems()
        {
            if (ModVersion.ReducedSafeMode) return 0;
            if (!AutomationConfigStore.Settings.AllowReservedGoldForNeededItems) return GetSpendableGold();
            long gp = Cache.GoldCurrency != null ? GetCurrencyCount(Cache.GoldCurrency) : 0;
            return AutomationBudget.AvailableAfterReserve(gp, AutomationConfigStore.Settings.ProtectedGold);
        }

        internal long GetSpendableShopCurrency(Currency currency, bool allowFullNeeded = true)
        {
            if (currency.LocalId == "GoldPieces")
                return allowFullNeeded ? GetSpendableGoldForNeededItems() : GetSpendableGold();
            long held = Cache.PlannedUpgradeNonGoldCurrency.GetValueOrDefault(currency);
            long avail = Math.Max(0, GetCurrencyCount(currency) - held);
            return allowFullNeeded ? avail : (long)(avail * 0.25);
        }

        internal int GetSpendableShopInputCount(Item costItem, Item? targetOutput = null)
        {
            if (costItem == null || costItem == targetOutput) return 0;
            if (targetOutput != null && Cache.FocusOwnTargets.ContainsKey(costItem)) return 0;
            int spendable = GetSpendableItemCount(costItem);
            if (spendable <= 0) return 0;

            var settings = AutomationConfigStore.Settings;
            // Never barter away healing food below the configured combat reserve.
            if (settings.AutoEatEnabled && settings.RestockHealingFood && settings.FoodStockTarget > 0
                && costItem.Capabilities.TryGet<FoodCapability>(out var fc) && fc != null
                && (Cache.Combat == null ? fc.BaseHealing > 0 : Cache.GetFoodHealing(Cache.Combat.Food, costItem, fc) > 0))
            {
                int raw = GetItemCount(costItem);
                int maxAllowed = Math.Max(0, raw - settings.FoodStockTarget);
                spendable = Math.Min(spendable, maxAllowed);
                if (spendable <= 0) return 0;
            }

            // Protect Farming planting seeds (SeedReserve + MinPlantingsReserve buffer) from bundle barters.
            if (Cache.Farming is { } farm && settings.Farming is { } fcCfg && Cache.StaticProtectedItems.Contains(costItem))
            {
                int seedReserve = Math.Clamp(fcCfg.SeedReserve, 0, 100_000);
                int plantingsBuffer = Math.Clamp(fcCfg.MinPlantingsReserve, 0, 100);
                int extraHold = seedReserve;
                if (plantingsBuffer > 0 && farm.Passive?.ActiveCategories != null)
                {
                    foreach (var cat in farm.Passive.ActiveCategories.Values)
                    {
                        int perPlanting = 0;
                        foreach (var r in cat.Recipes)
                        {
                            if (r.Ingredients?.Items == null) continue;
                            int need = 0;
                            foreach (var iq in r.Ingredients.Items)
                                if (iq.Item == costItem) need += Math.Max(1, iq.Quantity);
                            if (need > perPlanting) perPlanting = need;
                        }
                        if (perPlanting > 0)
                        {
                            int purchasedPlots = Math.Max(1, cat.Plots.Count(p => p.IsPurchased));
                            extraHold = Math.Max(extraHold, (int)Math.Min(100_000L, (long)perPlanting * purchasedPlots * plantingsBuffer + seedReserve));
                        }
                    }
                }
                if (extraHold > 0)
                {
                    int avail = Math.Max(0, GetUsableItemCount(costItem) - extraHold);
                    spendable = Math.Min(spendable, avail);
                }
            }
            return spendable;
        }

        internal static bool IsShopPurchaseAllowed(ShopComponent shop, ShopPurchase p) =>
            AreMet(p.Requirements) && AreMet(p.DisplayRequirements)
            && (p.DefaultBuyLimit <= 0 || !shop.IsPurchased(p))
            && ((p.Subcategory?.Category ?? p.Category) is not { } cat
                || AreMet(cat.Requirements) && AreMet(cat.DisplayRequirements));

        internal bool TryBuyNeededShopItem(Item item, int desiredGrantQty, long maxGoldAbsolute = long.MaxValue, bool allowOneHopInputBuy = true)
        {
            if (ReadOnly || Shop?.Shop is not { } shop || desiredGrantQty <= 0 || IsBankItemLocked(item)) return false;
            if (!shop.PurchaseableItems.TryGetValue(item, out var rawPurchases) || rawPurchases.Count == 0) return false;

            string payer = AutomationBudget.CurrentSkill ?? "MelvorBase:Shop";
            bool allowReserved = AutomationConfigStore.Settings.AllowReservedGoldForNeededItems;
            using var budget = allowReserved
                ? AutomationBudget.EnterNeededItemPurchase(payer, ReservedUpgradeGold)
                : AutomationBudget.Enter(payer, ReservedUpgradeGold);

            // Order repeatable/bulk material & barter listings ahead of single-time entries, lower GP cost first.
            var candidates = rawPurchases
                .Where(p => p.DefaultBuyLimit != 1 && IsShopPurchaseAllowed(shop, p))
                .OrderBy(p => p.Costs.Items.Count)
                .ThenBy(p => AutomationBudget.GoldCost(p.Costs.Currencies))
                .ToArray();

            foreach (var p in candidates)
            {
                int grantPerBuy = 1;
                if (p.Provides?.Items != null)
                {
                    foreach (var gi in p.Provides.Items)
                    {
                        if (gi.Item == item)
                        {
                            grantPerBuy = Math.Max(1, gi.Quantity);
                            break;
                        }
                    }
                }

                int desiredBatches = p.AllowBulkPurchase
                    ? Math.Clamp((int)Math.Ceiling((double)desiredGrantQty / grantPerBuy), 1, 50)
                    : 1;

                // If a conversion/tanning entry (e.g., TanGreenDragonhide) lacks a shop-sold sub-input (e.g., Cowhide)
                // while all other inputs and currencies are covered, buy the needed sub-input cleanly in one hop.
                if (allowOneHopInputBuy && p.Costs.Items.Count > 0)
                {
                    var groupedInputs = p.Costs.Items.GroupBy(c => c.Item)
                        .Select(g => (Item: g.Key, PerBatch: g.Sum(c => (long)Math.Max(1, c.Quantity))))
                        .ToArray();
                    foreach (var inp in groupedInputs)
                    {
                        long needTotal = inp.PerBatch * desiredBatches;
                        int haveNow = GetSpendableShopInputCount(inp.Item, item);
                        if (haveNow < needTotal && shop.PurchaseableItems.ContainsKey(inp.Item))
                        {
                            int keepMargin = KeepOneInBank && GetItemCount(inp.Item) == 0 ? 1 : 0;
                            int buyQty = (int)Math.Min(50L, (needTotal - haveNow) + keepMargin);
                            TryBuyNeededShopItem(inp.Item, buyQty, maxGoldAbsolute, allowOneHopInputBuy: false);
                        }
                    }
                }

                int batches = desiredBatches;
                foreach (var costs in p.Costs.Items.GroupBy(cost => cost.Item))
                {
                    long quantity = costs.Sum(cost => (long)cost.Quantity);
                    if (quantity > 0) batches = (int)Math.Min(batches, GetSpendableShopInputCount(costs.Key, item) / quantity);
                }
                if (batches <= 0) continue;

                foreach (var costs in p.Costs.Currencies.GroupBy(cost => cost.Currency))
                {
                    long quantity = costs.Sum(cost => cost.Quantity);
                    if (quantity <= 0) continue;
                    long spendableCurr = GetSpendableShopCurrency(costs.Key, allowFullNeeded: true);
                    if (costs.Key.LocalId == "GoldPieces")
                        spendableCurr = Math.Min(spendableCurr, maxGoldAbsolute);
                    batches = (int)Math.Min(batches, spendableCurr / quantity);
                }
                if (batches <= 0) continue;

                batches = shop.CapPurchaseQuantity(p, batches);
                if (batches <= 0) continue;

                if (shop.ProcessPurchase(p, batches) == InventoryWalletTransactionResult.Success)
                    return true;
            }
            return false;
        }

        public bool TryAcquireMissingIngredient(Item? missingItem, int desiredQty)
        {
            if (ReadOnly || missingItem == null || IsBankItemLocked(missingItem)) return false;
            int needed = Math.Max(1, desiredQty);
            if (GetSpendableItemCount(missingItem) >= needed) return true;
            TryOpenContainersFor(missingItem, includeTarget: false);
            int shortfall = needed - GetSpendableItemCount(missingItem);
            if (shortfall <= 0) return true;
            if (!AutoPrepare) return false;

            if ((TryBuyNeededShopItem(missingItem, shortfall) || TryBuyShopItem(missingItem, shortfall))
                && GetSpendableItemCount(missingItem) >= needed)
                return true;

            // If GrainMill can produce missingItem (Flour, Sugar, Grain), start it
            var mill = Farming?.GrainMill;
            if (mill != null && AutomationConfigStore.Settings.Farming?.GrainMill == true
                && Farming != null && AutomationConfigStore.CanAutomate(Farming.Id))
            {
                if (mill.ReadyToCollect != null && mill.ReadyToCollect.Quantity > 0)
                    mill.CollectReadyItems();

                bool currentMillingOtherNeeded = mill.IsActive && mill.SelectedRecipe?.Recipe.Product.Item is { } activeMillItem
                    && activeMillItem != missingItem
                    && (ReservedItemCount(activeMillItem) + ReservedRecipeItemCount(activeMillItem)
                        + QuestReservedItemCount(activeMillItem) + ReservedGearInputCount(activeMillItem)
                        + Cache.PlannedSupplyTargets.GetValueOrDefault(activeMillItem)) > GetUsableItemCount(activeMillItem);
                if (!mill.IsActive || (mill.SelectedRecipe?.Recipe.Product.Item != missingItem && !currentMillingOtherNeeded))
                {
                    foreach (var mr in mill.ActiveRecipes.Values
                        .Where(r => r.Recipe.Product.Item == missingItem
                            && SkillAutomationHandlers.CheckRecipeUnlocked(r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones, r.Recipe.Category?.Requirements, r.Recipe.Category?.DisplayRequirements))
                        .OrderByDescending(SkillAutomationHandlers.GrainMillYieldPerInput))
                    {
                        if (SkillAutomationHandlers.EnsureGrainMillStockedAndStarted(this, mill, mr, start: true))
                            break;
                    }
                }
            }

            return GetSpendableItemCount(missingItem) >= needed;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MasteryGuildComponent, List<ActiveMasteryGuildCategory>> OrderedCategoryCache = new();

        public static List<ActiveMasteryGuildCategory> GetOrderedCategories(MasteryGuildComponent? mg)
        {
            if (mg == null) return new List<ActiveMasteryGuildCategory>();
            if (OrderedCategoryCache.TryGetValue(mg, out var cached) && cached.Count == mg.Categories.Count)
                return cached;

            var sorted = mg.Categories.Values
                .OrderBy(c =>
                {
                    string name = c.Category.DisplayName?.Text ?? c.Category.LocalId;
                    int idx = Array.FindIndex(CategoryTierOrder, t => t.Equals(name, StringComparison.OrdinalIgnoreCase));
                    return idx >= 0 ? idx : 100 + c.Category.BasePoints;
                })
                .ThenBy(c => c.Category.BasePoints)
                .ToList();
            OrderedCategoryCache.AddOrUpdate(mg, sorted);
            return sorted;
        }

        public static TaskKind ClassifyTask(ActiveMasteryGuildTask task) => ClassifyTaskForSkill(null, task);

        public static TaskKind ClassifyTaskForSkill(GameEntity? skillEntity, ActiveMasteryGuildTask task)
        {
            var g = task.Task.Goal;
            var c = task.Task.ConditionGoal;
            var tr = task.Task.TriggerGoal;

            if (g is GainItemValueGoal || (g is GainCurrencyGoal gcg && gcg.Currency?.LocalId == "GoldPieces"))
                return TaskKind.Money;

            if (g is ExperienceGoal || c is LevelCondition)
                return TaskKind.LevelOrXp;

            if ((g is InstantCutGoal icg && icg.Recipe == null)
                || (g is DamageTreeGoal dtg && dtg.Recipe == null)
                || (g is DealDoubleDamageGoal ddg && ddg.Recipe == null)
                || (g is EarlyBreakGoal ebg && ebg.Recipe == null)
                || (g is SkipStepGoal ssg && ssg.Recipe == null)
                || g is PreserveItemGoal
                || g is PreserveCookingItemGoal
                || g is PreserveFiremakingItemGoal
                || g is PreserveHerbloreItemGoal
                || (g is PetAnimalGoal pag && pag.Animal == null))
            {
                return TaskKind.NaturalPassive;
            }

            if (c is PetUnlockedCondition
                || c is HuntingUniqueRareSpeciesFoundCondition
                || c is HuntingUniqueCollectablesFoundCondition)
            {
                return TaskKind.PetOrRare;
            }

            if (g is GainItemGoal
                || g is GainCurrencyGoal
                || c is ItemStatisticCondition
                || tr is ItemsOpenedTrigger
                || c is HuntingAnimalSpeciesStatisticCondition
                || c is AstrologyEventStatisticCondition)
            {
                return TaskKind.ConcreteDrop;
            }

            return TaskKind.SpecificDirect;
        }

        public static Item? ExtractTargetItem(ActiveMasteryGuildTask task)
        {
            return task.Task.Goal switch
            {
                GainItemGoal gi => gi.Item,
                _ => task.Task.ConditionGoal switch
                {
                    ItemStatisticCondition isc => isc.Item,
                    _ => (task.Task.TriggerGoal as ItemsOpenedTrigger)?.Item
                }
            };
        }

        public static (int Done, int Total, string? CurrentTierName) GetMasterySummary(MasteryGuildComponent? mg)
        {
            if (mg == null) return (0, 0, null);
            int done = 0;
            int total = 0;
            string? tier = null;
            foreach (var cat in GetOrderedCategories(mg))
            {
                done += cat.CompletedTasks;
                total += cat.TotalTasks;
                if (tier == null && cat.CompletedTasks < cat.TotalTasks)
                    tier = ShortTier(cat.Category.DisplayName?.Text ?? cat.Category.LocalId);
            }
            return (done, total, tier);
        }

        public static string ShortTier(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Task";
            return raw.Trim() switch
            {
                "Intermediate" => "Interm",
                _ => raw.Trim()
            };
        }

        public void PrepareToolbeltForTask(ActiveMasteryGuildTask task, ToolbeltComponent? toolbelt, ToolbeltEquippingComponent? equipping)
        {
            if (!AutoPrepare || toolbelt == null || equipping == null || Bank?.Inventory == null) return;
            var controls = AutomationConfigStore.Controls(AutomationBudget.CurrentSkill ?? toolbelt.Entity?.Id ?? "");
            if (!controls.AutoLoadout) return;
            Item? itemNeeded = task.Task.TriggerGoal switch
            {
                ToolbeltItemEquippedTrigger trig => trig.Item,
                _ => task.Task.ConditionGoal switch
                {
                    ToolbeltItemEquippedCondition cond => cond.Item,
                    _ => null
                }
            };
            if (itemNeeded == null || toolbelt.IsItemEquipped(itemNeeded) || IsBankItemLocked(itemNeeded)) return;
            if (itemNeeded.Capabilities.TryGet<ToolbeltCapability>(out var capability)
                && (!AreMet(capability.Requirements) || (SkillGearManager.IsConsumable(capability)
                    && (!controls.UsePotions || GetUsableItemCount(itemNeeded) == 0)))) return;
            if (GetItemCount(itemNeeded) <= 0)
            {
                // Try opening containers that yield it if owned
                TryOpenContainersFor(itemNeeded);
                if (GetItemCount(itemNeeded) <= 0) return;
            }
            var slots = toolbelt.GetAvailableSlotsForItem(itemNeeded);
            IActiveToolbeltSlot? emptySlot = null;
            foreach (var activeSlot in slots)
            {
                if (activeSlot.Slot != null && AreMet(activeSlot.Slot.UnlockRequirements) && activeSlot.Quantity == 0)
                {
                    emptySlot = activeSlot;
                    break;
                }
            }
            var chosenSlot = emptySlot ?? slots.FirstOrDefault(s => s.Slot != null && AreMet(s.Slot.UnlockRequirements));
            if (chosenSlot?.Slot != null)
                equipping.EquipItem(itemNeeded, 1, chosenSlot.Slot);
        }

        public bool EnsureFoodSafe(FoodComponent? food, ICharacterHealth? health, int incomingMaxDamage, out string note)
        {
            string skill = AutomationBudget.CurrentSkill ?? food?.Entity?.Id ?? "";
            var controls = AutomationConfigStore.Controls(skill);
            bool combat = food?.Entity is CombatEntity || CombatFocusAutomation.IsPrimaryCombatSkill(skill);
            int threshold = combat ? AutomationConfigStore.Settings.CombatEatBelowPercent ?? controls.EatBelowPercent : controls.EatBelowPercent;
            return EnsureFoodSafeCore(Cache, Bank, food, health, incomingMaxDamage,
                AutoEatEnabled && controls.AutoEat, AutoPrepare, KeepOneInBank, out note, threshold);
        }

        /// <summary>true while the plan has helpers making the healing food reserve.</summary>
        internal static bool HealingReserveHelpersActive(StaticGameCache cache)
        {
            foreach (var request in cache.CachedFocusOverrides.Values)
                if (request.Objective == "Healing food reserve") return true;
            return false;
        }

        public static bool EnsureFoodSafeCore(
            StaticGameCache cache,
            BankEntity? bank,
            FoodComponent? food,
            ICharacterHealth? health,
            int incomingMaxDamage,
            bool autoEatEnabled,
            bool autoPrepare,
            bool keepOneInBank,
            out string note,
            int eatBelowPercent = 72)
        {
            note = string.Empty;
            if (health == null) return true;
            if (food == null || bank?.Inventory == null)
            {
                if (incomingMaxDamage > 0 && health.Current <= incomingMaxDamage)
                {
                    note = $"Low HP ({health.Current}/{health.Max})";
                    return false;
                }
                return true;
            }

            bool combatPausedNow = cache.CombatPausedForSafety && cache.Combat?.Food == food;
            int healBelow = Math.Max(incomingMaxDamage + 1,
                (int)Math.Ceiling(health.Max * Math.Clamp(eatBelowPercent, 1, 100) / 100.0));
            if (!combatPausedNow && health.Current >= healBelow && food.SelectedFood != null
                && bank.Inventory.GetQuantity(food.SelectedFood.Item) > (keepOneInBank ? 1 : 0))
                return true;

            bool isCombatFood = cache.Combat != null && food == cache.Combat.Food;
            Item? SelectBestFoodForMissing(int targetHealNeeded)
            {
                if (isCombatFood)
                {
                    Item? bestCombatFood = null;
                    double bestScore = double.NegativeInfinity;
                    var cStacks = bank.Inventory.Stacks;
                    for (int i = 0; i < cStacks.Count; i++)
                    {
                        var stack = cStacks[i];
                        long usable = (long)stack.Quantity - (keepOneInBank ? 1 : 0) - cache.ReservedFocusItems.GetValueOrDefault(stack.Item);
                        if (stack.IsLocked || usable <= 0)
                            continue;
                        if (!stack.Item.Capabilities.TryGet<FoodCapability>(out var fc) || fc.BaseHealing <= 0)
                            continue;

                        double sc = CombatFocusAutomation.ScoreCombatFood(cache, food, stack.Item, fc, cache.ActiveCombatProfile, targetHealNeeded);
                        if (sc > bestScore)
                        {
                            bestScore = sc;
                            bestCombatFood = stack.Item;
                        }
                    }
                    if (bestCombatFood != null) return bestCombatFood;
                }

                Item? bestUnder = null;
                int bestUnderHeal = -1;
                Item? bestOver = null;
                int bestOverHeal = int.MaxValue;

                var stacks = bank.Inventory.Stacks;
                for (int i = 0; i < stacks.Count; i++)
                {
                    var stack = stacks[i];
                    int usable = keepOneInBank ? (stack.Quantity - 1) : stack.Quantity;
                    if (stack.IsLocked || usable <= 0)
                        continue;
                    if (!stack.Item.Capabilities.TryGet<FoodCapability>(out var fc) || fc.BaseHealing <= 0)
                        continue;

                    int heal = cache.GetFoodHealing(food, stack.Item, fc);

                    if (heal <= targetHealNeeded)
                    {
                        if (heal > bestUnderHeal || (heal == bestUnderHeal && stack.Quantity > bank.Inventory.GetQuantity(bestUnder!)))
                        {
                            bestUnderHeal = heal;
                            bestUnder = stack.Item;
                        }
                    }
                    else
                    {
                        if (heal < bestOverHeal)
                        {
                            bestOverHeal = heal;
                            bestOver = stack.Item;
                        }
                    }
                }

                return bestUnder ?? bestOver;
            }

            int missingHp = Math.Max(0, health.Max - health.Current);

            if (autoEatEnabled || autoPrepare)
            {
                int slotTargetHeal = missingHp > 0 ? missingHp : Math.Max(incomingMaxDamage, Math.Max(20, health.Max / 4));
                var preferred = SelectBestFoodForMissing(slotTargetHeal);
                if (preferred != null && food.SelectedFood?.Item != preferred)
                {
                    food.SelectFood(preferred);
                }
            }

            if (autoEatEnabled)
            {
                for (int bite = 0; bite < 10; bite++)
                {
                    missingHp = Math.Max(0, health.Max - health.Current);
                    if (missingHp <= 0) break;

                    if (health.Current >= healBelow) break;
                    Item? best = SelectBestFoodForMissing(missingHp);
                    if (best == null) break;

                    if (food.SelectedFood?.Item != best)
                        food.SelectFood(best);

                    int before = health.Current;
                    food.ManualEat();
                    if (health.Current <= before) break;
                }
            }

            if (incomingMaxDamage > 0)
            {
                bool anyFood = false;
                int usableFoodCount = 0;
                long usableFoodHeal = 0;
                int minQuantity = keepOneInBank ? 1 : 0;
                foreach (var stack in bank.Inventory.Stacks)
                {
                    if (stack.IsLocked || stack.Quantity <= minQuantity) continue;
                    if (!stack.Item.Capabilities.TryGet<FoodCapability>(out var edible) || edible.BaseHealing <= 0) continue;
                    anyFood = true;
                    int usable = Math.Max(0, stack.Quantity - minQuantity);
                    usableFoodCount = (int)Math.Min(int.MaxValue, (long)usableFoodCount + usable);
                    usableFoodHeal += (long)usable * Math.Max(1, cache.GetFoodHealing(food, stack.Item, edible));
                }
                int resumeCountTarget = Math.Min(8, Math.Max(1, AutomationConfigStore.Settings.FoodStockTarget));
                long resumeHealTarget = Math.Max(health.Max * 2L, Math.Max(1L, incomingMaxDamage) * 6L);
                // Hold resume while paused out-of-food if helpers are actively restocking until a small multi-bite buffer is ready,
                // so passive HP regeneration or 1 Tuna cannot unpause and re-pause Combat every few seconds.
                bool reservePending = combatPausedNow && HealingReserveHelpersActive(cache)
                    && usableFoodCount < resumeCountTarget && usableFoodHeal < resumeHealTarget;
                if (reservePending)
                    anyFood = false;
                int rawThreshold = anyFood
                    ? Math.Max(incomingMaxDamage, (int)Math.Ceiling(incomingMaxDamage * 1.25) + 1)
                    : Math.Max(incomingMaxDamage * 2 + 2, (int)Math.Ceiling(health.Max * 0.25));
                if (!anyFood && combatPausedNow)
                    rawThreshold = Math.Max(incomingMaxDamage * 3 + 4, (int)Math.Ceiling(health.Max * 0.60));
                int safeThreshold = Math.Min(rawThreshold, Math.Max(1, health.Max - 1));
                if (health.Current <= safeThreshold || reservePending)
                {
                    note = $"Low HP ({health.Current}/{health.Max})";
                    // Say why it can't continue when nothing in the bank heals (HP doesn't come back while waiting).
                    if (!anyFood)
                        note += !AutomationConfigStore.Settings.RestockHealingFood
                            ? " · out of food · turn on Combat › Ask helpers to restock healing food"
                            : HealingReserveHelpersActive(cache) ? " · out of food, helpers are cooking more"
                            : " · out of food, and no helper can make healing food now (see Copy diagnostics)";
                    return false;
                }
            }
            return true;
        }

    }
}
