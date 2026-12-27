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
using GamesByMalcs.Melvor2.Entities.Ranching;
using GamesByMalcs.Melvor2.Entities.Runecrafting;
using GamesByMalcs.Melvor2.Entities.Shop;
using GamesByMalcs.Melvor2.Entities.Slayer;
using GamesByMalcs.Melvor2.Entities.Smithing;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using GamesByMalcs.Melvor2.Entities.Woodcutting.Goals;
using GamesByMalcs.Melvor2.GameMenus.Pages;
using GamesByMalcs.Melvor2.Modifiers;

namespace Melvor2MultiSkillMod.Automation
{
    internal sealed class StaticGameCache
    {
        private static readonly ConditionalWeakTable<Game, StaticGameCache> CacheByGame = new();
        private static readonly ConditionalWeakTable<Game, StaticGameCache> PreviewCacheByGame = new();

        private static readonly string[] CanonicalSkillOrder =
        {
            "Attack", "Strength", "Defence", "Hitpoints", "Ranged", "Magic", "Prayer", "Slayer",
            "Farming", "Ranching",
            "Woodcutting", "Firemaking", "Fishing", "Cooking", "Mining", "Smithing",
            "Fletching", "Crafting", "Runecrafting", "Hunting", "Beastcrafting",
            "Astrology", "Herblore", "Thieving", "Agility"
        };

        private static readonly Dictionary<string, int> SkillOrderMap = CanonicalSkillOrder
            .Select((n, i) => (n, i))
            .ToDictionary(x => x.n, x => x.i, StringComparer.OrdinalIgnoreCase);

        public Game Game { get; }
        public BankEntity? Bank { get; private set; }
        public CombatEntity? Combat { get; private set; }
        public ShopEntity? Shop { get; private set; }
        public FarmingEntity? Farming { get; private set; }
        public ThievingEntity? Thieving { get; private set; }
        public AgilityEntity? Agility { get; private set; }
        public WoodcuttingEntity? Woodcutting { get; private set; }
        public MiningEntity? Mining { get; private set; }
        public FishingEntity? Fishing { get; private set; }
        public FiremakingEntity? Firemaking { get; private set; }
        public CookingEntity? Cooking { get; private set; }
        public SmithingEntity? Smithing { get; private set; }
        public FletchingEntity? Fletching { get; private set; }
        public CraftingEntity? Crafting { get; private set; }
        public RunecraftingEntity? Runecrafting { get; private set; }
        public HerbloreEntity? Herblore { get; private set; }
        public HuntingEntity? Hunting { get; private set; }
        public AstrologyEntity? Astrology { get; private set; }
        public BeastcraftingEntity? Beastcrafting { get; private set; }
        public RanchingEntity? Ranching { get; private set; }
        /// <summary>the Journal (quests); its statistics keep the GP handed in for quest turn-ins.</summary>
        public GamesByMalcs.Melvor2.Entities.Quests.QuestsEntity? QuestJournal { get; private set; }

        public Currency? GoldCurrency { get; private set; }
        public Currency? SlayerCurrency { get; private set; }
        public Item? EmptyVialItem { get; private set; }
        public Item? GeodeDustItem { get; private set; }
        public Item? GrainItem { get; private set; }
        public Item? CookableFoodSample { get; private set; }

        public List<GameEntity> SkillEntities { get; } = new();
        public Dictionary<string, GameEntity> SkillById { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, PageNavigationOption> NavOptions { get; } = new(StringComparer.Ordinal);
        public Dictionary<Item, List<Item>> OpenablesByOutput { get; } = new();

        public List<EquipmentSlot> AllEquipmentSlots { get; } = new();
        public EquipmentSlot? WeaponSlotDef { get; private set; }
        public EquipmentSlot? AmmoSlotDef { get; private set; }
        public EquipmentSlot? OffhandSlotDef { get; private set; }

        public List<(Item Item, EquipmentCapability EqCap, WeaponCapability? WepCap)> AllEquipmentItems { get; } = new();
        public List<(Item Item, EquipmentCapability EqCap)> LightEquipmentItems { get; } = new();
        public string CombatLightingStatus { get; set; } = "No active combat area";
        public string? FocusPotionOwner { get; set; }
        public Item? FocusPotionRefill { get; set; }
        public string FocusPotionStatus { get; set; } = "";
        public Dictionary<ToolbeltSlotType, List<(Item Item, ToolbeltCapability TbCap)>> ToolbeltItemsBySlotType { get; } = new();
        private Dictionary<string, (DateTime CheckedUtc, bool Open)>? _otherConsumablesGate;
        /// <summary>per skill, whether its upgrades and Mastery tasks are finished (low-priority consumables allowed).</summary>
        public Dictionary<string, (DateTime CheckedUtc, bool Open)> OtherConsumablesGate => _otherConsumablesGate ??= new();

        public Dictionary<(FoodComponent Food, Item Item), int> FoodHealCache { get; } = new();
        public Dictionary<(ItemSaleComponent Sales, Item Item), ItemSaleComponentStats> ItemSaleStatsCache { get; } = new();
        public List<CombatStyle> CombatStyles { get; } = new();
        public Dictionary<string, Item> ItemByLocalId { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<CombatTriangleBonus> CombatTriangles { get; } = new();
        public List<ElementalBonus> ElementalBonuses { get; } = new();
        public List<ItemUpgrade> CombatItemUpgrades { get; } = new();
        public Dictionary<Item, ItemUpgrade> ItemUpgradeByOutput { get; } = new();
        public List<Item> CookableFoodItems { get; } = new();
        public bool OwnsThievingAction { get; set; }
        public CombatTargetProfile? ActiveCombatProfile { get; set; }

        /// <summary>deaths per enemy this session (bounded by the number of enemies).</summary>
        private Dictionary<Enemy, CombatDeathRecord>? _combatDeaths;
        public Dictionary<Enemy, CombatDeathRecord> CombatDeaths => _combatDeaths ??= new();

        public CombatDeathRecord? DeathRecordFor(Enemy? enemy, DateTime nowUtc)
        {
            if (enemy == null || !CombatDeaths.TryGetValue(enemy, out var record)) return null;
            if (CombatDeathPolicy.Remembered(record, nowUtc)) return record;
            CombatDeaths.Remove(enemy);
            return null;
        }
        public Dictionary<Item, List<SupplySourceEntry>> ProducersByItem { get; } = new();
        public Dictionary<string, Dictionary<IActiveCraftingRecipe, SupplySourceEntry>> CraftRecipesBySkill { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> MiningTaskCanonicalIndex { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Dictionary<string, int>> TaskCanonicalIndexBySkill { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HashSet<Item> StaticProtectedItems { get; } = new();
        public HashSet<Item> StaticRecipeInputItems { get; } = new();
        public HashSet<Item> StaticShopInputItems { get; } = new();
        public HashSet<Item> StaticOpenableItems { get; } = new();
        public Dictionary<Item, int> StaticUpgradeMaxQty { get; } = new();
        public Dictionary<Item, List<(ShopPurchase Purchase, int Qty)>> ShopItemCostPurchases { get; } = new();
        public List<(ShopPurchase Purchase, string? SkillLocalId, bool IsCombat, bool IsGeneral)> SkillShopUpgrades { get; } = new();
        /// <summary>Every shop purchase in the Bank Slots category.</summary>
        public List<ShopPurchase> BankSpacePurchases => _bankSpacePurchases ??= new();
        private List<ShopPurchase>? _bankSpacePurchases;
        /// <summary>Price of the bank space Auto buy bank storage is waiting to afford; 0 when none is needed.</summary>
        public long BankSpaceGoldNeeded { get; set; }
        public string BankSpaceStatus { get; set; } = "Off";
        public DateTime LastBankSpaceCheckUtc { get; set; }

        public DateTime LastAutoSellUtc { get; set; } = DateTime.MinValue;
        public string CachedAutoSellSummary { get; set; } = "Off";
        public long SessionAutoSoldGold { get; set; }
        public int LastAutoSellBankSig { get; set; } = int.MinValue;
        public int LastAutoSellMode { get; set; } = -1;
        public bool LastAutoSellKeepOne { get; set; }
        public int LastAutoSellFocusHash { get; set; }
        public int LastAutoSellMasteryDone { get; set; } = -1;
        public int LastAutoSellFlagsHash { get; set; }
        public long LastAutoSellMaxUnitValue { get; set; }
        public DateTime LastSpendableGoldReserveLogUtc { get; set; } = DateTime.MinValue;
        public Dictionary<string, (object Recipe, DateTime LockUntil)> CraftCommitLocks { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<ActionComponent, Action> PendingCraftStops { get; } = new();
        /// <summary>Boundary stops waiting for a cycle to end: the timer they listen to, when they started, and how to cancel.</summary>
        public Dictionary<ActionComponent, (object Timer, DateTime Since, Action Cancel)> PendingForegroundStops { get; } = new();
        public HashSet<string> OwnedHelpers { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, DateTime> LastToolbeltCheck { get; } = new(StringComparer.OrdinalIgnoreCase);
        public FocusWork? CurrentFocusWork { get; set; }
        private HelperSupplyQueue? _helperQueue;
        internal HelperSupplyQueue HelperQueue => _helperQueue ??= new HelperSupplyQueue();
        public ActiveMasteryGuildTask? SelectedFocusTask { get; set; }
        public long PlannedUpgradeGold { get; set; }
        public long CachedFocusUpgradeReserve { get; set; }
        public DateTime LastPrayerSupportUtc { get; set; }
        public DateTime LastPrayerRefillUtc { get; set; }
        public DateTime LastPrayerRefillErrorUtc { get; set; }
        public DateTime LastPrayerReserveLogUtc { get; set; } = DateTime.MinValue;
        public string PrayerReserveStatus { get; set; } = "";
        /// <summary>set while the bank holds blessed fuel Firemaking may burn for these points; bones then only hold half.</summary>
        public Currency? StockedPrayerFuel { get; set; }
        public (WoodcuttingTree Tree, Action Cancel)? PendingTreeFinish { get; set; }
        public (ActiveHuntingAnimal Animal, Action Cancel)? PendingHuntFinish { get; set; }
        public string? CachedFocusShopTargetId { get; set; }
        internal FocusPlanData? PlanView { get; set; }
        public Dictionary<Item, int> ReservedFocusItems { get; } = new();
        private Dictionary<Item, int>? _plannedSupplyTargets;
        internal Dictionary<Item, int> PlannedSupplyTargets => _plannedSupplyTargets ??= new();
        private Dictionary<Item, int>? _plannedGearTargets;
        internal Dictionary<Item, int> PlannedGearTargets => _plannedGearTargets ??= new();
        private Dictionary<Item, (string StatusTag, string Reason)>? _shopBlockedItems;
        internal Dictionary<Item, (string StatusTag, string Reason)> ShopBlockedItems => _shopBlockedItems ??= new();
        private Dictionary<Currency, long>? _plannedUpgradeNonGoldCurrency;
        internal Dictionary<Currency, long> PlannedUpgradeNonGoldCurrency => _plannedUpgradeNonGoldCurrency ??= new();
        internal void RecordPlannedSupply(Item item, int quantity, bool gear)
        {
            var targets = gear ? PlannedGearTargets : PlannedSupplyTargets;
            if (quantity > 0) targets[item] = Math.Max(targets.GetValueOrDefault(item), quantity);
        }
        private List<(Item Item, int Count, long Gold, string Reason, DateTime At)>? _saleHistory;
        internal List<(Item Item, int Count, long Gold, string Reason, DateTime At)> SaleHistory => _saleHistory ??= new();
        public Dictionary<Item, int> ReservedRecipeItems { get; } = new();
        private Dictionary<Item, HashSet<Item>>? _reservedRecipeConsumers;
        public Dictionary<Item, HashSet<Item>> ReservedRecipeConsumers => _reservedRecipeConsumers ??= new();
        private HashSet<Item>? _authorizedFocusTargetItems;
        public HashSet<Item> AuthorizedFocusTargetItems => _authorizedFocusTargetItems ??= new();
        private HashSet<object>? _authorizedFocusRecipes;
        public HashSet<object> AuthorizedFocusRecipes => _authorizedFocusRecipes ??= new();
        private List<SupplyQueueEntry>? _dependencyQueue;
        internal List<SupplyQueueEntry> DependencyQueue => _dependencyQueue ??= new();
        private List<(Item Item, string Reason)>? _deferredGearProjects;
        internal List<(Item Item, string Reason)> DeferredGearProjects => _deferredGearProjects ??= new();
        private Dictionary<Item, int>? _reservedGearInputs;
        public Dictionary<Item, int> ReservedGearInputs => _reservedGearInputs ??= new();
        private List<(Item Item, int Quantity)>? _activeGearProjects;
        internal List<(Item Item, int Quantity)> ActiveGearProjects => _activeGearProjects ??= new();
        private Dictionary<Item, Dictionary<Item, int>>? _reservedGearInputsByProject;
        internal Dictionary<Item, Dictionary<Item, int>> ReservedGearInputsByProject => _reservedGearInputsByProject ??= new();
        private Dictionary<Item, long>? _gearProjectGold;
        internal Dictionary<Item, long> GearProjectGold => _gearProjectGold ??= new();
        private HelperWatchdog? _helperWatchdog;
        internal HelperWatchdog HelperWatchdog => _helperWatchdog ??= new();
        private Dictionary<Item, Dictionary<string, int>>? _upcomingItemOwners;
        internal Dictionary<Item, Dictionary<string, int>> UpcomingItemOwners => _upcomingItemOwners ??= new();
        internal void RecordUpcomingOwner(Item item, string owner, int quantity)
        {
            if (!UpcomingItemOwners.TryGetValue(item, out var map)) UpcomingItemOwners[item] = map = new(StringComparer.Ordinal);
            map[owner] = (int)Math.Min(int.MaxValue, (long)map.GetValueOrDefault(owner) + Math.Max(0, quantity));
        }
        private Dictionary<string, long>? _upcomingUpgradeGold;
        internal Dictionary<string, long> UpcomingUpgradeGold => _upcomingUpgradeGold ??= new(StringComparer.Ordinal);
        private Dictionary<Item, int>? _allQuestHolds;
        internal Dictionary<Item, int> AllQuestHolds => _allQuestHolds ??= new();
        internal void RefreshAllQuestHolds()
        {
            AllQuestHolds.Clear();
            foreach (var kv in ActiveQuestItems) AllQuestHolds[kv.Key] = kv.Value;
            foreach (var kv in QuestReservedItems)
                AllQuestHolds[kv.Key] = (int)Math.Min(int.MaxValue, (long)AllQuestHolds.GetValueOrDefault(kv.Key) + kv.Value);
        }
        private List<Item>? _gearProjectOrder;
        internal List<Item> GearProjectOrder => _gearProjectOrder ??= new();

        internal void ClearGearProjectReserves()
        {
            _reservedGearInputs?.Clear();
            _reservedGearInputsByProject?.Clear();
            _gearProjectGold?.Clear();
            _gearProjectOrder?.Clear();
        }
        private Dictionary<Item, int>? _activeQuestItems;
        internal Dictionary<Item, int> ActiveQuestItems => _activeQuestItems ??= new();
        internal long ActiveQuestGold { get; set; }
        private Dictionary<Item, int>? _ranchHeldItems;
        internal Dictionary<Item, int> RanchHeldItems => _ranchHeldItems ??= new();
        private Dictionary<Item, string>? _ranchHeldReasons;
        internal Dictionary<Item, string> RanchHeldReasons => _ranchHeldReasons ??= new();
        internal long RanchHeldGold { get; set; }
        internal bool RanchInvestmentIsStarter { get; set; }
        internal bool RanchInvestmentReady { get; set; }
        internal string RanchInvestmentId { get; set; } = "";
        internal string RanchInvestmentName { get; set; } = "";
        internal string RanchSatisfactionSummary { get; set; } = "";
        internal string FarmingTaskStatus { get; set; } = "";
        internal string RanchTaskStatus { get; set; } = "";
        internal string FarmingBlockerSummary { get; set; } = "";
        internal string GrainMillSummary { get; set; } = "";
        public Dictionary<Item, int> ReservedUpcomingItems { get; } = new();
        /// <summary>the focused skill's shop upgrades whose requirements are met but whose materials no unlocked skill can
        /// make yet (e.g. Smithing 85 -> Dragon Anvil needs Dragonite Bars). Shown in Reserved resources as "Not makeable yet";
        /// stock already in the bank is held (ReservedUpcomingItems), gold is not, and no worker is asked for it.</summary>
        private List<BlockedFocusUpgrade>? _blockedFocusUpgrades;
        public List<BlockedFocusUpgrade> BlockedFocusUpgrades => _blockedFocusUpgrades ??= new();
        private Dictionary<Item, int>? _questReservedItems;
        public Dictionary<Item, int> QuestReservedItems => _questReservedItems ??= new();
        public DateTime LastQuestReserveUtc { get; set; } = DateTime.MinValue;
        public string? LastQuestReserveFocusId { get; set; }
        public int LastQuestReserveHash { get; set; }
        internal bool IsRecipeInputAuthorizedFor(Item ingredient, Item? consumerTarget)
        {
            if (consumerTarget == null) return false;
            if (AuthorizedFocusTargetItems.Contains(consumerTarget)) return true;
            if (ReservedRecipeConsumers.TryGetValue(ingredient, out var owners))
                return owners.Contains(consumerTarget);
            return false;
        }

        public Dictionary<Item, int> CombinedProtectedItems { get; } = new();
        public Dictionary<Item, int> OpenableStockToHold { get; } = new();
        public string? ActiveRecipeOwnerId { get; set; }

        public HashSet<Item> DynamicNeededScratch { get; } = new();
        public int LastDynamicNeededKey { get; set; } = int.MinValue;
        public DateTime LastDynamicNeededUtc { get; set; } = DateTime.MinValue;

        public int LastOpenableBankSig { get; set; } = int.MinValue;
        public bool LastOpenableKeepOne { get; set; }
        public int LastThievingChestBankSig { get; set; } = int.MinValue;
        public bool LastThievingKeepOne { get; set; }
        public List<Item> ReusableItemList { get; } = new();

        public int LastFocusPlanKey { get; set; } = int.MinValue;
        public DateTime LastFocusPlanUtc { get; set; } = DateTime.MinValue;
        public DateTime LastFocusPlanLogUtc { get; set; } = DateTime.MinValue;
        private string? _lastFocusLoggedSummary;
        public string LastFocusLoggedSummary { get => _lastFocusLoggedSummary ?? string.Empty; set => _lastFocusLoggedSummary = value; }
        public string CachedFocusSummary { get; set; } = "None";
        public Dictionary<string, FocusSupplyRequest> CachedFocusOverrides { get; } = new(StringComparer.OrdinalIgnoreCase);
        public long CachedFocusShopGoldNeeded { get; set; }
        public string CachedFocusShopTargetName { get; set; } = string.Empty;

        public DateTime LastFarmingRunUtc { get; set; } = DateTime.MinValue;
        private Dictionary<string, string>? _lastFarmingCropByCategory;
        internal Dictionary<string, string> LastFarmingCropByCategory => _lastFarmingCropByCategory ??= new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<(string CategoryId, string RecipeId), (DateTime ComputedAt, SkillAutomationHandlers.FarmingCycleStats Stats)>? _farmingCycleEstimates;
        internal Dictionary<(string CategoryId, string RecipeId), (DateTime ComputedAt, SkillAutomationHandlers.FarmingCycleStats Stats)> FarmingCycleEstimates => _farmingCycleEstimates ??= new();
        internal void ClearFarmingCycleCache() => _farmingCycleEstimates?.Clear();
        public DateTime LastQuestAdvanceUtc { get; set; } = DateTime.MinValue;
        /// <summary>skills with an active rare-event boost (bounded by the number of skills).</summary>
        private HashSet<string>? _rareBoostedSkills;
        public HashSet<string> RareBoostedSkills => _rareBoostedSkills ??= new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Completion Log percentage (-1 unknown) and items not found yet (bounded by item definitions).</summary>
        public double CompletionPercent { get; set; } = -1;
        private List<Item>? _completionMissingItems;
        public List<Item> CompletionMissingItems => _completionMissingItems ??= new();
        public DateTime LastCompletionScanUtc { get; set; } = DateTime.MinValue;
        private List<CompletionTracker.Category>? _completionCategories;
        internal List<CompletionTracker.Category> CompletionCategories => _completionCategories ??= new();
        private List<(Item Item, int Count, long Gold)>? _lastSales;
        internal List<(Item Item, int Count, long Gold)> LastSales => _lastSales ??= new();
        internal int LastSalesSequence { get; set; }
        internal void RecordAutoSale(Item item, int count, long gold)
            => RecordAutoSaleReason(item, count, gold, "Auto-sell");
        internal void RecordAutoSaleReason(Item item, int count, long gold, string reason)
        {
            if (count <= 0) return;
            SaleHistory.Insert(0, (item, count, gold, reason, ModClock.UtcNow));
            if (SaleHistory.Count > 50) SaleHistory.RemoveAt(50);
            LastSales.Insert(0, (item, count, gold));
            if (LastSales.Count > 4) LastSales.RemoveAt(4);
            LastSalesSequence++;
        }
        public long? CachedTotalGoldProduced { get; set; }
        private List<CurrencyStatistic>? _goldProducedStats;
        private List<CurrencyStatistic>? _goldSpentStats;
        private DateTime _lastGoldStatsScanUtc = DateTime.MinValue;
        private Dictionary<string, long>? _baselineNativeSkillSpent;
        private Dictionary<string, long>? _cachedNativeSkillSpent;
        private Dictionary<string, long>? _cachedNativeShopSpent; // the shop part of _cachedNativeSkillSpent
        private Dictionary<string, long>? _baselineNativeShopSpent;
        private DateTime _lastNativeSkillSpentUtc = DateTime.MinValue;
        private HashSet<string>? _completionFinished;
        internal HashSet<string> CompletionFinished => _completionFinished ??= new(StringComparer.OrdinalIgnoreCase);
        private List<Item>? _completionPicks;
        public List<Item> CompletionPicks => _completionPicks ??= new();
        public DateTime LastCompletionPickUtc { get; set; } = DateTime.MinValue;
        /// <summary>the item- or quest-gated unlock the focus skill is working toward ("" when none).</summary>
        private string? _gatedUnlockNote;
        public string GatedUnlockNote { get => _gatedUnlockNote ?? string.Empty; set => _gatedUnlockNote = value; }
        /// <summary>what the last plan decided about the Combat healing food reserve (shown in Copy diagnostics).</summary>
        public string FoodPlanNote { get; set; } = string.Empty;
        private HashSet<string>? _rareBlockedNotes;
        public HashSet<string> RareBlockedNotes => _rareBlockedNotes ??= new(StringComparer.Ordinal);
        private Dictionary<Item, string>? _rareNoteItems;
        internal Dictionary<Item, string> RareNoteItems => _rareNoteItems ??= new();
        internal void AddRareNote(Item item, string note)
        {
            RareBlockedNotes.Add(note);
            RareNoteItems[item] = note;
        }
        public (string Name, List<(Item Item, int Quantity)> Items, List<string> Quests)? GatedUnlock { get; set; }
        public string? GatedUnlockFor { get; set; }
        public DateTime LastGatedUnlockScanUtc { get; set; } = DateTime.MinValue;
        public DateTime LastRanchingRunUtc { get; set; } = DateTime.MinValue;
        public DateTime LastRanchAutoRepair { get; set; }
        public string RanchMaintenanceSummary { get; set; } = "";
        public int NonCombatSliceCursor { get; set; }
        public int CombatSliceDivider { get; set; }
        public Dictionary<string, string> LastSkillResults { get; } = new(StringComparer.Ordinal);
        public bool LoggedAutoSellDiag { get; set; }

        public int LastFocusSettingsKey { get; set; } = int.MinValue;
        public int LastFocusIdleKey { get; set; } = int.MinValue;
        public int LastFoodSummarySig { get; set; } = int.MinValue;
        public bool LastFoodSummaryKeepOne { get; set; }
        public (int UsableStacks, int BestHeal, int TotalUsableHeal) CachedFoodSummary { get; set; }

        public int LastCombatDecisionKey { get; set; } = int.MinValue;
        public DateTime LastCombatDecisionUtc { get; set; } = DateTime.MinValue;
        public DateTime LastCombatErrorUtc { get; set; } = DateTime.MinValue;
        public Dictionary<string, string> CachedCombatPerSkill { get; } = new(StringComparer.Ordinal);
        public string CachedCombatStatus { get; set; } = "Idle";
        public CombatProgressSample? CombatProgress { get; set; }
        public CombatTargetProfile? CombatPreparationProfile { get; set; }
        public CombatTargetProfile? LastEquippedCombatProfile { get; set; }
        public (CombatTargetProfile Profile, DateTime Until)? DeferredCombatPreparation { get; set; }
        public Dictionary<ActiveMasteryGuildTask, DateTime> DeferredCombatTasks { get; } = new();
        public Dictionary<Enemy, DateTime> DeferredCombatEnemies { get; } = new();
        public Dictionary<Enemy, DateTime> SlowCombatTargets { get; } = new();
        /// <summary>Estimated seconds per fight of a target accepted although it is slower than the usual limit; 0 otherwise.</summary>
        public double CombatSlowAllowanceSeconds { get; set; }
        public DateTime LastSlayerRerollUtc { get; set; }
        public bool CombatEncounterCompleted { get; set; }
        /// <summary>Mastery tasks of the training skill skipped at the last combat decision, with the reason (tier index,
        /// "Tier label: reason"); bounded to 400 entries and rebuilt at each decision.</summary>
        private List<(int Tier, string Text)>? _combatTaskBlockers;
        public List<(int Tier, string Text)> CombatTaskBlockers => _combatTaskBlockers ??= new();
        public bool CombatPausedForSafety { get; set; }
        public bool StartupChecked { get; set; }
        /// <summary>non-combat skills whose action was already running when this save loaded. Tracking of the mod's
        /// own actions is not saved, so a Helper-mode skill still burning from before a restart is adopted and finished
        /// instead of running on as if the player had started it. An entry is dropped as soon as that action stops.</summary>
        public HashSet<string> RunningAtLoad { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, HelperJob> HelperJobs { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, DateTime> CompletedJobs { get; } = new(StringComparer.Ordinal);
        public DateTime LastHelperPersistUtc { get; set; } = DateTime.MinValue;
        public string LastHelperPersistSig { get; set; } = string.Empty;
        private Dictionary<string, SkillStallDetector.Tracker>? _stallTrackers;
        internal Dictionary<string, SkillStallDetector.Tracker> StallTrackers => _stallTrackers ??= new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(string Skill, Item Item), long> _produced = new();
        private readonly Dictionary<string, long> _itemTotals = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> _goldTotals = new(StringComparer.OrdinalIgnoreCase);
        private ProductionMetrics? _productionMetrics;
        internal ProductionMetrics Metrics => _productionMetrics ??= new();
        internal DateTime LastMetricsUtc { get; set; }
        internal bool HasPlanned { get; set; }
        internal string? OfflineReturnSummary { get; set; }
        internal (DateTime At, string Name, int Count) LastContainerOpened { get; set; }
        internal DateTime RecoveringUntil { get; set; }
        private Dictionary<string, DateTime>? _skillRecoveryUntil;
        internal Dictionary<string, DateTime> SkillRecoveryUntil => _skillRecoveryUntil ??= new(StringComparer.OrdinalIgnoreCase);
        private List<(GameEntity Ent, bool Enabled, FocusSupplyRequest? FocusReq)>? _nonCombatActiveScratch;
        internal List<(GameEntity Ent, bool Enabled, FocusSupplyRequest? FocusReq)> NonCombatActiveScratch => _nonCombatActiveScratch ??= new(24);
        private List<GameEntity>? _combatEntitiesScratch;
        internal List<GameEntity> CombatEntitiesScratch => _combatEntitiesScratch ??= new(8);
        private List<string>? _helperNamesScratch;
        internal List<string> HelperNamesScratch => _helperNamesScratch ??= new(3);

        internal long ItemTotal(string id) => _itemTotals.GetValueOrDefault(id);
        internal long GoldTotal(string id) => _goldTotals.GetValueOrDefault(id);
        private readonly Dictionary<ActionComponent, EventHandler<GamesByMalcs.Melvor2.Components.Inventories.ItemAddedEventArgs>> _productionWatched = new();
        private sealed class ProductionWatcher(StaticGameCache cache, string skillId)
        {
            public readonly StaticGameCache Cache = cache;
            public readonly string SkillId = skillId;
        }
        private static readonly ConditionalWeakTable<ActionComponent, ProductionWatcher> WatchedActionLookup = new();
        public Dictionary<Item, int> FocusOwnTargets { get; } = new();
        private Dictionary<Item, int>? _focusOwnPriorityTargets;
        // Same bounded lifetime as FocusOwnTargets; distinguishes required work from practice stock buffers.
        public Dictionary<Item, int> FocusOwnPriorityTargets => _focusOwnPriorityTargets ??= new();
        private Dictionary<Item, int>? _focusOwnUpcomingTargets;
        // Lower-priority upcoming upgrade materials the focused skill can self-gather/craft while #1 awaits helpers.
        public Dictionary<Item, int> FocusOwnUpcomingTargets => _focusOwnUpcomingTargets ??= new();
        public string? FocusOwnSkillId { get; set; }
        public FocusSupplyRequest? FocusOwnDispatchRequest { get; set; }
        public List<Func<bool>> PausedActionRestorers { get; } = new();

        /// <summary>Counts every item a skill's own action produces, for helper batch progress.</summary>
        internal void WatchProduction(string skillId, ActionComponent? action)
        {
            if (action == null || _productionWatched.ContainsKey(action)) return;
            EventHandler<GamesByMalcs.Melvor2.Components.Inventories.ItemAddedEventArgs> handler =
                (_, added) => RecordProduction(skillId, added.Item, added.Quantity);
            _productionWatched.Add(action, handler);
            WatchedActionLookup.AddOrUpdate(action, new ProductionWatcher(this, skillId));
            action.ItemAdded += handler;
        }

        internal void RecordProduction(string skillId, Item? item, int quantity)
        {
            if (item == null || quantity <= 0) return;
            var key = (skillId, item);
            _produced.TryGetValue(key, out long total);
            _produced[key] = total + quantity;
            _itemTotals[skillId] = _itemTotals.GetValueOrDefault(skillId) + quantity;
            LastProduced[item] = (skillId, ModClock.UtcNow);
        }

        // Last producer of each item (one entry per producible item, so the table stays small).
        private Dictionary<Item, (string Skill, DateTime At)>? _lastProduced;
        private Dictionary<Item, (string Skill, DateTime At)> LastProduced => _lastProduced ??= new();

        /// <summary>
        /// True while another skill is delivering this item a few at a time (produced within the last 10 s), so a
        /// consumer that crafts it as it arrives keeps one status line instead of flipping on every unit.
        /// </summary>
        internal bool IsArrivingFromOtherSkill(Item item, string? consumerSkillId) =>
            LastProduced.TryGetValue(item, out var last)
            && !string.Equals(last.Skill, consumerSkillId, StringComparison.OrdinalIgnoreCase)
            && (ModClock.UtcNow - last.At).TotalSeconds <= 10;

        /// <summary>An input of the skill's current recipe that arrives a few at a time, noted this pass, by skill id.</summary>
        public Dictionary<string, Item> TrickleInputBySkill => _trickleInputBySkill ??= new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, Item>? _trickleInputBySkill;
        /// <summary>
        /// Trickling inputs shown on a skill's status line for the task it runs (Base), kept for a short time after
        /// they were last noted so the line stays put. One entry per skill.
        /// </summary>
        public Dictionary<string, TrickleLine> TrickleShownBySkill => _trickleShownBySkill ??= new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, TrickleLine>? _trickleShownBySkill;

        /// <summary>The status line shown for a running skill and when it was first shown, by skill id.</summary>
        public Dictionary<string, (string Status, DateTime Since)> RunningLineBySkill => _runningLineBySkill ??= new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, (string Status, DateTime Since)>? _runningLineBySkill;

        internal sealed class TrickleLine(string baseStatus)
        {
            public readonly string Base = baseStatus;
            public readonly List<Item> Items = new(2);
            public DateTime Until;
        }
        /// <summary>The last status shown while the skill's action ran, by skill id.</summary>
        public Dictionary<string, string> LastRunningStatus => _lastRunningStatus ??= new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, string>? _lastRunningStatus;

        internal static void OnActionItemProduced(ActionComponent? action, Item? item, int quantity)
        {
            if (action == null || item == null || quantity <= 0) return;
            if (WatchedActionLookup.TryGetValue(action, out var watcher))
                watcher.Cache.RecordProduction(watcher.SkillId, item, quantity);
        }

        internal static (long Before, string? Skill) BeginGoldSample(ActionComponent action)
        {
            if (WatchedActionLookup.TryGetValue(action, out var watcher)
                && watcher.Cache.GoldCurrency is { } gold && watcher.Cache.Bank?.Wallet is { } wallet)
                return (wallet.GetQuantity(gold), watcher.SkillId);
            return default;
        }

        internal static void EndGoldSample(ActionComponent action, (long Before, string? Skill) sample)
        {
            if (sample.Skill is { } id && WatchedActionLookup.TryGetValue(action, out var watcher)
                && watcher.Cache.GoldCurrency is { } gold && watcher.Cache.Bank?.Wallet is { } wallet)
            {
                long change = wallet.GetQuantity(gold) - sample.Before;
                if (change != 0) watcher.Cache._goldTotals[id] = watcher.Cache.GoldTotal(id) + change;
            }
        }

        internal long ProducedBy(string skillId, Item item) => _produced.TryGetValue((skillId, item), out long total) ? total : 0;
        public Dictionary<string, BestRecipeGoal> BestRecipeGoals { get; } = new(StringComparer.OrdinalIgnoreCase);
        public string? LastResupplyIssue { get; set; }
        public string? LastPauseReason { get; set; }
        public Dictionary<Enemy, (int Power, int BaseRawMaxHit, double GpScore)> EnemyMetaCache { get; } = new();
        public HashSet<Enemy> ObservedEnemyMaxHit { get; } = new();
        public string LastGearPlanLog { get; set; } = "";
        /// <summary>The combat skill the current fight uses, and a pending switch to another (applied when the enemy dies).</summary>
        public string? CombatSkillInUse { get; set; }
        /// <summary>The training combat skill can't fight at all for lack of a ranged weapon/ammo or runes for a spell.</summary>
        public bool CombatBlockedOnSupplies { get; set; }
        public DateTime LastEssentialEquipUtc { get; set; }
        public string? CombatSwitchTo { get; set; }
        public DateTime CombatSwitchRequestedUtc { get; set; }
        public (string? Skill, string Status)? CombatSwitchStatus { get; set; }
        /// <summary>Skills that are idle on a blocker (missing supplies), with the bank and request they were checked against.</summary>
        public Dictionary<string, (DateTime At, int Bank, string Status, FocusSupplyRequest? Request)> BlockedSkills { get; } = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _lastEquippedBySlot = new(StringComparer.Ordinal);

        // Stateful throttle caches (avoids re-running heavy gear scans when inventory unchanged)
        public string? LastGearSkillId { get; set; }
        public HashSet<Item> LockedBankItems { get; } = new();
        private IInventory? _lockInventory;
        private bool _locksDirty = true;
        private long _locksBuiltAt;
        private readonly HashSet<IReadonlyItemStack> _watchedStacks = new();
        private readonly HashSet<IReadonlyItemStack> _currentStacks = new();
        private readonly List<IReadonlyItemStack> _staleStacks = new();

        internal bool IsBankItemLocked(IInventory inventory, Item item)
        {
            if (!ReferenceEquals(_lockInventory, inventory))
            {
                if (_lockInventory != null) _lockInventory.StacksChanged -= OnBankStacksChanged;
                _lockInventory = inventory;
                inventory.StacksChanged += OnBankStacksChanged;
                _locksDirty = true;
            }
            long now = Environment.TickCount64;
            if (_locksDirty || now - _locksBuiltAt > 5000)
            {
                _locksDirty = false;
                _locksBuiltAt = now;
                LockedBankItems.Clear();
                var stacks = inventory.Stacks;
                _currentStacks.Clear();
                for (int i = 0; i < stacks.Count; i++)
                {
                    var stack = stacks[i];
                    _currentStacks.Add(stack);
                    if (_watchedStacks.Add(stack)) stack.IsLockedChanged += OnBankLockChanged;
                    if (stack.IsLocked) LockedBankItems.Add(stack.Item);
                }
                _staleStacks.Clear();
                foreach (var watched in _watchedStacks)
                    if (!_currentStacks.Contains(watched)) _staleStacks.Add(watched);
                _currentStacks.Clear();
                foreach (var gone in _staleStacks)
                {
                    gone.IsLockedChanged -= OnBankLockChanged;
                    _watchedStacks.Remove(gone);
                }
                _staleStacks.Clear();
            }
            return LockedBankItems.Contains(item);
        }

        private void OnBankStacksChanged(object? sender, EventArgs args) => _locksDirty = true;
        private void OnBankLockChanged(object? sender, EventArgs args) => _locksDirty = true;
        public Dictionary<(ShopPurchase Purchase, string SkillId, string? Mode), double> UpgradeBenefits { get; } = new();
        public DateTime UpgradeBenefitSince { get; set; } = DateTime.MinValue;
        public string CachedGearSummary { get; set; } = "Auto Combat";
        public HashSet<EquipmentSlot> ProtectedEquipSlots { get; } = new();
        public HashSet<Item> ProtectedGearItems { get; } = new();
        public DateTime LastGearEvalUtc { get; set; } = DateTime.MinValue;

        public int LastCombatEquipSignature { get; set; } = int.MinValue;
        public string LastCombatStyleKey { get; set; } = string.Empty;
        public DateTime LastCombatEquipUtc { get; set; } = DateTime.MinValue;
        public Dictionary<string, (object Target, DateTime LockUntil)> ActionCommitLocks { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, object> PendingSwitchTargets { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, DateTime> HelperHoldUntil { get; } = new(StringComparer.OrdinalIgnoreCase);
        public long SwitchCount { get; set; }

        private StaticGameCache(Game game, bool observeCombat = true)
        {
            Game = game;
            Build();

            if (!observeCombat) return;
            AttachCombatDiagnostics();
            if (Combat is not { } combat) return;
            combat.Areas.AreaSelected += (_, _) => ResetCombatEncounter();
            combat.Action.Stopped += (_, _) => ResetCombatEncounter();
            combat.Action.IsPausedChanged += (_, _) =>
            {
                CombatProgress = null;
                KillTimes.Interrupt();
                if (!combat.Action.IsPaused) CombatPausedForSafety = false;
            };
            combat.Action.EnemySpawnStarted += (_, _) =>
            {
                CombatProgress = null;
                KillTimes.Begin(combat.Enemy.Enemy, ModClock.UtcNow);
            };
            combat.Enemy.Killed += (_, _) =>
            {
                // Offline catch-up runs hours of fights in seconds of real time: nothing to learn from its clock.
                if (OfflineSummary.Running(game)) KillTimes.Interrupt();
                KillTimes.Finish(combat.Enemy.Enemy, ModClock.UtcNow, combat.Action.Stats.SpawnInterval.Value / 1000.0, () =>
                    combat.Enemy.Enemy is { } killed ? new CombatPerformance(combat).Model(killed).Seconds : 0);
                if (combat.Areas.CurrentArea?.Area is CombatArea) CombatEncounterCompleted = true;
            };
            combat.Areas.DungeonCompleted += (_, _) => CombatEncounterCompleted = true;
        }

        /// <summary>measured fight lengths per enemy, used to correct the kill-time model.</summary>
        public KillTimeMemory KillTimes { get; } = new();

        private void ResetCombatEncounter()
        {
            KillTimes.Begin(null, default);
            CombatProgress = null;
            CombatEncounterCompleted = false;
            CombatPausedForSafety = false;
            ActiveCombatProfile = null;
            CachedCombatPerSkill.Clear();
            CachedCombatStatus = "Idle";
        }

        public static StaticGameCache Get(Game game)
        {
            return CacheByGame.GetValue(game, g => new StaticGameCache(g));
        }

        /// <summary>The cache for <paramref name="game"/> if the engine has already built it (never builds one).</summary>
        public static bool TryGetExisting(Game game, out StaticGameCache cache) => CacheByGame.TryGetValue(game, out cache!);

        private bool _detaching;

        private static void ReleaseCombatHold(StaticGameCache? owner = null)
        {
            if (owner?._detaching == true) return;
            var settings = AutomationConfigStore.Settings;
            if (!settings.CombatHeldByMod) return;
            settings.CombatHeldByMod = false;
            AutomationConfigStore.Save();
        }

        private static void RecordCombatHold(StaticGameCache? owner = null)
        {
            if (owner?._detaching == true) return;
            var settings = AutomationConfigStore.Settings;
            if (settings.CombatHeldByMod) return;
            settings.CombatHeldByMod = true;
            AutomationConfigStore.Save();
        }

        /// <summary>Logs combat start, stop, pause and resume, and clears the saved hold when combat leaves the mod's pause.</summary>
        private void OnPlayerDied(CombatEntity combat, PlayerDiedEventArgs args)
        {
            if (_detaching) return;
            try
            {
                var enemy = combat.Enemy?.Enemy;
                var now = ModClock.UtcNow;
                string where = combat.Areas.CurrentArea?.Area?.LocalId ?? "unknown area";
                string lost = args?.LostItem is { } lostItem && lostItem.Item != null
                    ? $"{lostItem.Item.DisplayName?.Singular ?? lostItem.Item.LocalId} ×{lostItem.Quantity}" : "nothing";
                if (enemy == null)
                {
                    Melvor2MultiSkill.ModLogger.Info($"Combat death in {where}; lost {lost}");
                    return;
                }
                var record = CombatDeathPolicy.Record(DeathRecordFor(enemy, now), now);
                CombatDeaths[enemy] = record;
                ActiveCombatProfile = null;
                CachedCombatPerSkill.Clear();
                Melvor2MultiSkill.ModLogger.Info($"Combat death: killed by {enemy.DisplayName?.Text ?? enemy.LocalId} in {where}; lost {lost}. "
                    + $"Death {record.Deaths}: avoiding it for {CombatDeathPolicy.Cooldown(record.Deaths).TotalMinutes:F0} min, "
                    + $"then a {CombatDeathPolicy.SafetyScale(record.Deaths):P0} max-hit margin");
            }
            catch (Exception ex)
            {
                Melvor2MultiSkill.ModLogger.Info($"Combat death bookkeeping failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private void AttachCombatDiagnostics()
        {
            if (Combat is not { } combat) return;
            combat.Action.PlayerDied += (_, e) => OnPlayerDied(combat, e);
            if (combat.Equipment != null)
            {
                combat.Equipment.ItemEquipped += (_, e) =>
                {
                    if (_detaching) return;
                    string slot = e.Slot?.Slot?.LocalId ?? "slot";
                    string to = e.Item?.LocalId ?? "nothing";
                    // Bounded by the number of equipment slots.
                    _lastEquippedBySlot.TryGetValue(slot, out var from);
                    _lastEquippedBySlot[slot] = to;
                    PerfMonitor.CountEquipChange(CachedCombatStatus, $"{slot} {from ?? "?"} → {to} ×{e.Quantity}");
                };
                combat.Equipment.ItemUnequipped += (_, _) =>
                {
                    if (!_detaching) PerfMonitor.CountEquipChange(CachedCombatStatus);
                };
            }
            combat.Action.Started += (_, _) =>
            {
                if (!_detaching) Melvor2MultiSkill.ModLogger.Info($"Combat started (mod status: {CachedCombatStatus})");
            };
            combat.Action.Stopped += (_, _) =>
            {
                if (_detaching) return;
                Melvor2MultiSkill.ModLogger.Info($"Combat stopped (mod status: {CachedCombatStatus})");
                ReleaseCombatHold(this);
            };
            combat.Action.IsPausedChanged += (_, _) =>
            {
                if (_detaching) return;
                bool paused = combat.Action.IsPaused;
                Melvor2MultiSkill.ModLogger.Info($"Combat {(paused ? "paused" : "resumed")}"
                    + (paused && CombatPausedForSafety ? $" by automation: {LastPauseReason ?? "unknown"}" : "")
                    + $" (mod status: {CachedCombatStatus})");
                if (!paused) ReleaseCombatHold(this);
                else if (CombatPausedForSafety) RecordCombatHold(this);
            };
        }

        public static StaticGameCache GetPreview(Game game) =>
            PreviewCacheByGame.GetValue(game, g => new StaticGameCache(g, observeCombat: false));

        public static void InvalidatePreview(Game game)
        {
            if (PreviewCacheByGame.TryGetValue(game, out var preview))
                preview.LastFocusPlanUtc = DateTime.MinValue;
        }

        public static void Detach(Game? game)
        {
            if (game == null) return;
            PreviewCacheByGame.Remove(game);
            if (!CacheByGame.TryGetValue(game, out var cache)) return;
            cache._detaching = true;
            CacheByGame.Remove(game);
            try
            {
                cache.PendingTreeFinish?.Cancel();
                cache.PendingTreeFinish = null;
                cache.PendingHuntFinish?.Cancel();
                cache.PendingHuntFinish = null;
                cache.PausedActionRestorers?.Clear();
                if (cache._lockInventory != null)
                {
                    cache._lockInventory.StacksChanged -= cache.OnBankStacksChanged;
                    cache._lockInventory = null;
                }
                foreach (var watched in cache._watchedStacks)
                    watched.IsLockedChanged -= cache.OnBankLockChanged;
                cache._watchedStacks.Clear();
                cache._currentStacks.Clear();
                cache._staleStacks.Clear();
                foreach (var (action, handler) in cache._productionWatched)
                {
                    action.ItemAdded -= handler;
                    WatchedActionLookup.Remove(action);
                }
                cache._productionWatched.Clear();
                cache.BlockedSkills.Clear();
                cache.CachedFocusOverrides.Clear();
                cache.ReservedFocusItems.Clear();
                cache.ReservedRecipeItems.Clear();
                cache.ReservedRecipeConsumers.Clear();
                cache.AuthorizedFocusTargetItems.Clear();
                cache._authorizedFocusRecipes?.Clear();
                cache.DependencyQueue.Clear();
                cache.DeferredGearProjects.Clear();
                cache._activeGearProjects?.Clear();
                cache.ClearGearProjectReserves();
                cache.ReservedUpcomingItems.Clear();
                cache.PlannedSupplyTargets.Clear();
                cache.PlannedGearTargets.Clear();
                cache.SaleHistory.Clear();
                cache.QuestReservedItems.Clear();
                cache.FocusOwnTargets.Clear();
                cache._focusOwnPriorityTargets?.Clear();
                cache._focusOwnUpcomingTargets?.Clear();
                cache.CraftCommitLocks.Clear();
                cache.ActionCommitLocks.Clear();
                cache.PendingSwitchTargets.Clear();
                cache.HelperHoldUntil.Clear();
                cache.StallTrackers.Clear();
            cache.HelperWatchdog.Clear();
                cache.CombatDeaths.Clear();
                cache.RareBoostedSkills.Clear();
                cache.CompletionMissingItems.Clear();
                cache.CompletionPicks.Clear();
                cache.CompletionFinished.Clear();
                cache.CompletionCategories.Clear();
                cache.LastSales.Clear();
                cache.LastSalesSequence = 0;
                cache.CachedTotalGoldProduced = null;
                cache._goldProducedStats?.Clear();
                cache._goldSpentStats?.Clear();
                cache._lastGoldStatsScanUtc = DateTime.MinValue;
                cache._baselineNativeSkillSpent = null;
                cache._baselineNativeShopSpent = null;
                cache._cachedNativeShopSpent?.Clear();
                cache._cachedNativeSkillSpent?.Clear();
                cache._lastNativeSkillSpentUtc = DateTime.MinValue;
                cache.ActiveQuestItems.Clear();
                cache.RanchHeldItems.Clear();
                cache.RanchHeldReasons.Clear();
                cache.RareNoteItems.Clear();
                cache.PlanView = null;
                cache.GatedUnlock = null;
                cache._nonCombatActiveScratch?.Clear();
                cache._combatEntitiesScratch?.Clear();
                cache._helperNamesScratch?.Clear();
            }
            catch
            {
            }
        }

        private void Build()
        {
            foreach (var ent in Game.Entities.GetAllObjects())
            {
                if (Bank == null && ent is BankEntity b) Bank = b;
                else if (Combat == null && ent is CombatEntity c) Combat = c;
                else if (Shop == null && ent is ShopEntity s) Shop = s;
                else if (Farming == null && ent is FarmingEntity f) Farming = f;
                else if (Thieving == null && ent is ThievingEntity th) Thieving = th;
                else if (Agility == null && ent is AgilityEntity ag) Agility = ag;
                else if (Woodcutting == null && ent is WoodcuttingEntity wc) Woodcutting = wc;
                else if (Mining == null && ent is MiningEntity mn) Mining = mn;
                else if (Fishing == null && ent is FishingEntity fs) Fishing = fs;
                else if (Firemaking == null && ent is FiremakingEntity fm) Firemaking = fm;
                else if (Cooking == null && ent is CookingEntity ck) Cooking = ck;
                else if (Smithing == null && ent is SmithingEntity sm) Smithing = sm;
                else if (Fletching == null && ent is FletchingEntity fl) Fletching = fl;
                else if (Crafting == null && ent is CraftingEntity cr) Crafting = cr;
                else if (Runecrafting == null && ent is RunecraftingEntity rc) Runecrafting = rc;
                else if (Herblore == null && ent is HerbloreEntity hb) Herblore = hb;
                else if (Hunting == null && ent is HuntingEntity hu) Hunting = hu;
                else if (Astrology == null && ent is AstrologyEntity ast) Astrology = ast;
                else if (Beastcrafting == null && ent is BeastcraftingEntity bc) Beastcrafting = bc;
                else if (Ranching == null && ent is RanchingEntity rn) Ranching = rn;
                else if (QuestJournal == null && ent is GamesByMalcs.Melvor2.Entities.Quests.QuestsEntity qj) QuestJournal = qj;
            }

            foreach (var ge in Game.MasteryGuildEntities.OfType<GameEntity>().Distinct()
                .OrderBy(e => SkillOrderMap.TryGetValue(e.LocalId, out int idx) ? idx : 999)
                .ThenBy(e => e.DisplayName?.Text ?? e.LocalId, StringComparer.OrdinalIgnoreCase))
            {
                SkillEntities.Add(ge);
                SkillById[ge.Id] = ge;
                SkillById[ge.LocalId] = ge;
            }

            foreach (var curr in Game.Data.GetDataRegistryOutput<Currency>().GetAllObjects())
            {
                if (curr.LocalId == "GoldPieces") GoldCurrency = curr;
                else if (curr.LocalId == "SlayerCoins") SlayerCurrency = curr;
            }

            foreach (var cs in Game.Data.GetDataRegistryOutput<CombatStyle>().GetAllObjects())
                CombatStyles.Add(cs);
            foreach (var tri in Game.Data.GetDataRegistryOutput<CombatTriangleBonus>().GetAllObjects())
                CombatTriangles.Add(tri);
            foreach (var eb in Game.Data.GetDataRegistryOutput<ElementalBonus>().GetAllObjects())
                ElementalBonuses.Add(eb);

            IndexNavOptions(Game.Data.GetDataRegistryOutput<SkillNavigationOption>().GetAllObjects());
            IndexNavOptions(Game.Data.GetDataRegistryOutput<LegacySkillNavigationOption>().GetAllObjects());
            IndexNavOptions(Game.Data.GetDataRegistryOutput<CombatNavigationOption>().GetAllObjects());

            foreach (var slot in Game.Data.GetDataRegistryOutput<EquipmentSlot>().GetAllObjects())
            {
                AllEquipmentSlots.Add(slot);
                if (slot.LocalId == "Weapon") WeaponSlotDef = slot;
                else if (slot.LocalId == "Ammo") AmmoSlotDef = slot;
                else if (slot.LocalId == "Offhand") OffhandSlotDef = slot;
            }

            foreach (var item in Game.Data.GetDataRegistryOutput<Item>().GetAllObjects())
            {
                if (!string.IsNullOrEmpty(item.LocalId) && !ItemByLocalId.ContainsKey(item.LocalId))
                    ItemByLocalId[item.LocalId] = item;
                if (EmptyVialItem == null && item.LocalId == "EmptyVial") EmptyVialItem = item;
                else if (GeodeDustItem == null && item.LocalId == "GeodeDust") GeodeDustItem = item;
                else if (GrainItem == null && item.LocalId == "Grain") GrainItem = item;

                if (item.Capabilities.TryGet<OpenableCapability>(out var openCap))
                {
                    foreach (var ad in openCap.AlwaysDrops)
                        AddOpenableMapping(ad.Item, item);
                    if (openCap.DropTable != null)
                    {
                        foreach (var wi in openCap.DropTable.Items)
                            AddOpenableMapping(wi.Item, item);
                    }
                }

                if (item.Capabilities.TryGet<EquipmentCapability>(out var eqCap))
                {
                    item.Capabilities.TryGet<WeaponCapability>(out var wepCap);
                    AllEquipmentItems.Add((item, eqCap, wepCap));
                        if (eqCap.Type?.LocalId == "Offhand" && CombatLighting.Light(eqCap, requireMet: false) > 0)
                            LightEquipmentItems.Add((item, eqCap));
                }

                if (item.Capabilities.TryGet<ToolbeltCapability>(out var tbCap) && tbCap.FitsInSlot != null)
                {
                    if (!ToolbeltItemsBySlotType.TryGetValue(tbCap.FitsInSlot, out var tbList))
                    {
                        tbList = new List<(Item, ToolbeltCapability)>();
                        ToolbeltItemsBySlotType[tbCap.FitsInSlot] = tbList;
                    }
                    tbList.Add((item, tbCap));
                }

                bool hasBury = item.Capabilities.TryGet<BuryCapability>(out _);
                bool isConsumableEquip = item.Capabilities.TryGet<EquipmentCapability>(out var eqCheck)
                    && (eqCheck.CanEquipQuantity || eqCheck.AmmoType != null || (eqCheck.ConsumesOn != null && eqCheck.ConsumesOn.Count > 0));
                bool isConsumableToolbelt = item.Capabilities.TryGet<ToolbeltCapability>(out var tbCheck)
                    && (tbCheck.CanEquipQuantity || (tbCheck.ConsumesOn != null && tbCheck.ConsumesOn.Count > 0));
                if (item.Capabilities.TryGet<OpenableCapability>(out _))
                    StaticOpenableItems.Add(item);

                if (item.Capabilities.TryGet<OpenableCapability>(out _)
                    || (item.Capabilities.TryGet<FoodCapability>(out var foodCapProt) && foodCapProt.BaseHealing > 0)
                    || item.Capabilities.TryGet<CompostCapability>(out _)
                    || item.Capabilities.TryGet<FishingBaitCapability>(out _)
                    || item.Capabilities.TryGet<HuntingTrapCapability>(out _)
                    || isConsumableToolbelt
                    || hasBury
                    || isConsumableEquip)
                {
                    StaticProtectedItems.Add(item);
                }
            }

            foreach (var iu in Game.Data.GetDataRegistryOutput<ItemUpgrade>().GetAllObjects())
            {
                if (iu.UpgradedItem != null)
                {
                    ItemUpgradeByOutput[iu.UpgradedItem] = iu;
                    bool isCombatOut = iu.UpgradedItem.Capabilities.TryGet<EquipmentCapability>(out _)
                        || (iu.UpgradedItem.Capabilities.TryGet<ToolbeltCapability>(out var utc)
                            && utc.FitsInSlot != null
                            && utc.FitsInSlot.LocalId.Contains("Combat", StringComparison.OrdinalIgnoreCase));
                    if (isCombatOut)
                        CombatItemUpgrades.Add(iu);
                }
                if (iu.RootItems != null)
                {
                    foreach (var ri in iu.RootItems)
                    {
                        if (!StaticUpgradeMaxQty.ContainsKey(ri))
                            StaticUpgradeMaxQty[ri] = 1;
                    }
                }
                if (iu.Costs?.Items != null)
                {
                    foreach (var iq in iu.Costs.Items)
                    {
                        int prev = StaticUpgradeMaxQty.TryGetValue(iq.Item, out int cur) ? cur : 0;
                        if (iq.Quantity > prev)
                            StaticUpgradeMaxQty[iq.Item] = Math.Max(1, iq.Quantity);
                    }
                }
            }

            if (Combat?.MagicSpells?.ActiveSpells != null)
            {
                foreach (var sp in Combat.MagicSpells.ActiveSpells.Values)
                {
                    if (sp.RuneCosts == null) continue;
                    foreach (var rc in sp.RuneCosts)
                        StaticProtectedItems.Add(rc.Item);
                }
            }

            if (Hunting != null)
            {
                foreach (var a in Hunting.Action.Animals.Values)
                {
                    if (a.Animal.PreferredBait != null) StaticProtectedItems.Add(a.Animal.PreferredBait);
                }
            }

            // Ranching can use these items even while its automation is disabled.
            foreach (var animal in Game.Data.GetDataRegistryOutput<RanchingAnimal>().GetAllObjects())
            {
                foreach (var food in animal.Eats) StaticProtectedItems.Add(food.Item);
                foreach (var treat in animal.Treats) StaticProtectedItems.Add(treat.Item);
            }

            BuildShopUpgradeIndex();
            BuildMiningCanonicalOrder();
            BuildTaskCanonicalOrders();
            BuildSupplyProducers();
        }

        private static readonly System.Reflection.PropertyInfo? MgConfigProp = typeof(MasteryGuildComponent).GetProperty(
            "Config", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);

        private void BuildTaskCanonicalOrders()
        {
            TaskCanonicalIndexBySkill.Clear();
            foreach (var ent in SkillEntities)
            {
                if (ent is not IMasteryGuildEntity mge || mge.MasteryGuild == null) continue;
                var mgCfg = MgConfigProp?.GetValue(mge.MasteryGuild) as IMasteryGuildConfig;
                if (mgCfg?.MasteryGuildTasks == null) continue;
                var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                int idx = 0;
                foreach (var t in mgCfg.MasteryGuildTasks)
                {
                    map[t.Id] = idx * 10;
                    idx++;
                }
                if (ent is MiningEntity && MiningTaskCanonicalIndex.Count > 0)
                {
                    foreach (var kv in MiningTaskCanonicalIndex)
                        map[kv.Key] = kv.Value;
                }
                TaskCanonicalIndexBySkill[ent.Id] = map;
            }
        }

        private void BuildShopUpgradeIndex()
        {
            if (Shop?.Shop?.Purchases == null) return;
            foreach (var sp in Shop.Shop.Purchases)
            {
                if (sp.Costs?.Items != null)
                {
                    foreach (var iq in sp.Costs.Items)
                    {
                        StaticShopInputItems.Add(iq.Item);
                        if (!ShopItemCostPurchases.TryGetValue(iq.Item, out var plist))
                        {
                            plist = new List<(ShopPurchase, int)>();
                            ShopItemCostPurchases[iq.Item] = plist;
                        }
                        plist.Add((sp, Math.Max(1, iq.Quantity)));
                    }
                }

                string catId = sp.Subcategory?.Category?.LocalId ?? sp.Category?.LocalId ?? string.Empty;
                if (catId.Equals("BankSlots", StringComparison.OrdinalIgnoreCase)) BankSpacePurchases.Add(sp);
                if (sp.DefaultBuyLimit != 1) continue;
                if (string.IsNullOrEmpty(catId)
                    || catId.Equals("BankSlots", StringComparison.OrdinalIgnoreCase)
                    || catId.Equals("Materials", StringComparison.OrdinalIgnoreCase)
                    || catId.Equals("Quests", StringComparison.OrdinalIgnoreCase))
                    continue;

                string? skillLocal = catId switch
                {
                    "WoodcuttingUpgrades" => "Woodcutting",
                    "FishingUpgrades" => "Fishing",
                    "MiningUpgrades" => "Mining",
                    "CookingUpgrades" => "Cooking",
                    "SmithingUpgrades" => "Smithing",
                    "FiremakingUpgrades" => "Firemaking",
                    "FletchingUpgrades" => "Fletching",
                    "CraftingUpgrades" => "Crafting",
                    "RunecraftingUpgrades" => "Runecrafting",
                    "FarmingUpgrades" => "Farming",
                    "RanchingUpgrades" => "Ranching",
                    "HuntingUpgrades" => "Hunting",
                    "AgilityUpgrades" => "Agility",
                    "ThievingUpgrades" => "Thieving",
                    "HerbloreUpgrades" => "Herblore",
                    "BeastcraftingUpgrades" => "Beastcrafting",
                    "AstrologyUpgrades" => "Astrology",
                    "Slayer" => "Slayer",
                    _ => null
                };
                bool isCombat = catId.Equals("Combat", StringComparison.OrdinalIgnoreCase)
                    || catId.Equals("Slayer", StringComparison.OrdinalIgnoreCase);
                bool isGeneral = catId.Equals("GeneralUpgrades", StringComparison.OrdinalIgnoreCase);

                if (skillLocal != null || isCombat || isGeneral)
                    SkillShopUpgrades.Add((sp, skillLocal, isCombat, isGeneral));
            }
        }

        private void IndexNavOptions<T>(IEnumerable<T> options) where T : PageNavigationOption
        {
            foreach (var opt in options)
            {
                if (opt.Entity != null && !string.IsNullOrEmpty(opt.Entity.Id) && !NavOptions.ContainsKey(opt.Entity.Id))
                    NavOptions[opt.Entity.Id] = opt;
            }
        }

        private void AddOpenableMapping(Item? reward, Item container)
        {
            if (reward == null) return;
            if (!OpenablesByOutput.TryGetValue(reward, out var list))
            {
                list = new List<Item>();
                OpenablesByOutput[reward] = list;
            }
            if (!list.Contains(container))
                list.Add(container);
        }

        private void BuildMiningCanonicalOrder()
        {
            // Canonical Mining Mastery Task order fixes the Melvor2 Priority typo where MiningTask77 (IronOre Novice)
            // has Priority=8,300,000 instead of 1,850,000 (so it incorrectly jumped after Diamond/Geode).
            if (Mining?.Config?.MasteryGuildTasks == null) return;
            int idx = 0;
            int runeEssenceIdx = -1;
            foreach (var task in Mining.Config.MasteryGuildTasks)
            {
                if (task.LocalId == "MiningTask16")
                    runeEssenceIdx = idx;
                MiningTaskCanonicalIndex[task.Id] = idx * 10;
                idx++;
            }
            if (runeEssenceIdx >= 0 && MiningTaskCanonicalIndex.ContainsKey("MelvorBase:MiningTask77"))
            {
                MiningTaskCanonicalIndex["MelvorBase:MiningTask77"] = runeEssenceIdx * 10 + 5;
            }
            else if (MiningTaskCanonicalIndex.TryGetValue("MelvorBase:MiningTask19", out int t19))
            {
                MiningTaskCanonicalIndex["MelvorBase:MiningTask77"] = t19 + 5;
            }
        }

        private void AddProducer(Item? item, string skillId, SupplySourceKind kind, object payload, double weight, RecipeIngredients? ingredients = null, double? chance = null)
        {
            if (item == null || weight <= 0 || string.IsNullOrEmpty(skillId)) return;
            if (!ProducersByItem.TryGetValue(item, out var list))
            {
                list = new List<SupplySourceEntry>();
                ProducersByItem[item] = list;
            }
            var source = new SupplySourceEntry
            {
                SkillEntityId = skillId,
                Kind = kind,
                Payload = payload,
                Weight = weight,
                Output = item,
                Chance = Math.Clamp(chance ?? weight, 0.0, 1.0),
                Ingredients = ingredients
            };
            list.Add(source);
            if (payload is IActiveCraftingRecipe recipe)
            {
                if (!CraftRecipesBySkill.TryGetValue(skillId, out var byRecipe))
                    CraftRecipesBySkill[skillId] = byRecipe = new();
                byRecipe.TryAdd(recipe, source);
            }
        }

        private void BuildSupplyProducers()
        {
            if (Woodcutting != null)
            {
                string id = Woodcutting.Id;
                foreach (var t in Woodcutting.Action.Trees.Values)
                {
                    AddProducer(t.Recipe.Product.Item, id, SupplySourceKind.Woodcutting, t, 1.0, chance: 1.0);
                    foreach (var p in t.Recipe.RandomProductsPerCut) AddProducer(p.Item, id, SupplySourceKind.Woodcutting, t, p.Chance * Math.Max(1, p.Quantity), chance: p.Chance);
                    foreach (var p in t.Recipe.RandomProductsPerHit) AddProducer(p.Item, id, SupplySourceKind.Woodcutting, t, p.Chance * Math.Max(1, p.Quantity), chance: p.Chance);
                }
            }

            if (Mining != null)
            {
                string id = Mining.Id;
                foreach (var r in Mining.Action.Rocks.Values)
                {
                    AddProducer(r.Recipe.Product.Item, id, SupplySourceKind.Mining, r, 1.0, chance: 1.0);
                    if (r.Recipe.BarItem != null) AddProducer(r.Recipe.BarItem, id, SupplySourceKind.Mining, r, 0.04, chance: 0.04);
                    if (r.Recipe.StoneItem != null) AddProducer(r.Recipe.StoneItem, id, SupplySourceKind.Mining, r, 0.04, chance: 0.04);
                    if (r.Recipe.EssenceItem != null) AddProducer(r.Recipe.EssenceItem, id, SupplySourceKind.Mining, r, 0.04, chance: 0.04);
                    foreach (var p in r.Recipe.RandomProductsPerHit) AddProducer(p.Item, id, SupplySourceKind.Mining, r, p.Chance * Math.Max(1, p.Quantity), chance: p.Chance);
                }
            }

            if (Fishing != null)
            {
                string id = Fishing.Id;
                foreach (var r in Fishing.Action.Recipes.Values)
                {
                    double tw = Math.Max(1.0, r.Recipe.RandomProducts.TotalWeight);
                    double fishChance = r.Recipe.FishChance > 0 ? Math.Clamp(r.Recipe.FishChance, 0.05, 1.0) : 1.0;
                    foreach (var p in r.Recipe.RandomProducts.Items)
                    {
                        double w = p.Weight / tw;
                        AddProducer(p.Item, id, SupplySourceKind.Fishing, r, w, chance: fishChance * w);
                    }
                    foreach (var sp in r.Recipe.SpecialProducts)
                        AddProducer(sp.Item, id, SupplySourceKind.Fishing, r, sp.Chance * Math.Max(1, sp.Quantity), chance: sp.Chance);
                    AddProducer(r.Recipe.JunkItem, id, SupplySourceKind.Fishing, r, 0.05, chance: 0.05);
                }
            }

            if (Hunting != null)
            {
                string id = Hunting.Id;
                foreach (var a in Hunting.Action.Animals.Values)
                {
                    foreach (var p in a.Animal.Products)
                        AddProducer(p.Item, id, SupplySourceKind.Hunting, a, p.Chance * Math.Max(1, p.Quantity), chance: p.Chance);
                    foreach (var p in a.Animal.SurveyingProducts)
                        AddProducer(p.Item, id, SupplySourceKind.Hunting, a, p.Chance * Math.Max(1, p.Quantity), chance: p.Chance);
                }
            }

            if (Thieving != null)
            {
                string id = Thieving.Id;
                foreach (var r in Thieving.Action.ActiveRecipes.Values)
                {
                    if (r.Recipe.CommonDropTable != null)
                    {
                        double tw = Math.Max(1.0, r.Recipe.CommonDropTable.TotalWeight);
                        foreach (var d in r.Recipe.CommonDropTable.Items)
                        {
                            double c = r.Recipe.BaseCommonLootChance * (d.Weight / tw);
                            AddProducer(d.Item, id, SupplySourceKind.Thieving, r, c, chance: c);
                        }
                    }
                    if (r.Recipe.RareDropTable != null)
                    {
                        double tw = Math.Max(1.0, r.Recipe.RareDropTable.TotalWeight);
                        foreach (var d in r.Recipe.RareDropTable.Items)
                        {
                            double c = r.Recipe.BaseRareLootChance * (d.Weight / tw);
                            AddProducer(d.Item, id, SupplySourceKind.Thieving, r, c, chance: c);
                        }
                    }
                    if (r.Recipe.CompletionDropTable != null)
                    {
                        double tw = Math.Max(1.0, r.Recipe.CompletionDropTable.TotalWeight);
                        foreach (var d in r.Recipe.CompletionDropTable.Items)
                        {
                            double c = d.Weight / tw;
                            AddProducer(d.Item, id, SupplySourceKind.Thieving, r, c, chance: c);
                        }
                    }
                }
            }

            void TrackIngredients(RecipeIngredients? ings)
            {
                if (ings?.Items == null) return;
                foreach (var iq in ings.Items) StaticRecipeInputItems.Add(iq.Item);
            }

            if (Farming != null)
            {
                string fId = Farming.Id;
                foreach (var cat in Farming.Passive.ActiveCategories.Values)
                {
                    foreach (var rec in cat.Recipes)
                    {
                        AddProducer(rec.Product.Item, fId, SupplySourceKind.Farming, rec, Math.Max(1, rec.Product.Quantity), rec.Ingredients);
                        if (rec.Ingredients?.Items != null)
                            foreach (var iq in rec.Ingredients.Items) StaticProtectedItems.Add(iq.Item);
                    }
                }
                if (Farming.GrainMill != null)
                {
                    foreach (var mr in Farming.GrainMill.ActiveRecipes.Values)
                    {
                        AddProducer(mr.Recipe.Product.Item, fId, SupplySourceKind.GrainMill, mr, Math.Max(1, mr.Recipe.Product.Quantity), mr.Recipe.Ingredients);
                        TrackIngredients(mr.Recipe.Ingredients);
                    }
                }
            }

            if (Cooking != null)
            {
                string id = Cooking.Id;
                foreach (var r in Cooking.Action.ActiveRecipes.Values)
                {
                    TrackIngredients(r.Recipe.Ingredients);
                    foreach (var p in r.Recipe.Products)
                    {
                        AddProducer(p.Item, id, SupplySourceKind.Cooking, r, p.Chance * Math.Max(1, p.Quantity), r.Recipe.Ingredients, chance: p.Chance);
                        if (p.Item.Capabilities.TryGet<FoodCapability>(out var fc) && fc.BaseHealing > 0)
                        {
                            if (CookableFoodSample == null) CookableFoodSample = p.Item;
                            if (!CookableFoodItems.Contains(p.Item)) CookableFoodItems.Add(p.Item);
                        }
                    }
                }
            }

            if (Firemaking != null)
            {
                string id = Firemaking.Id;
                foreach (var r in Firemaking.Action.ActiveRecipes.Values)
                {
                    TrackIngredients(r.Recipe.Ingredients);
                    foreach (var p in r.Recipe.Products)
                        AddProducer(p.Item, id, SupplySourceKind.Firemaking, r, p.Chance * Math.Max(1, p.Quantity), r.Recipe.Ingredients, chance: p.Chance);
                }
            }

            if (Herblore != null)
            {
                string id = Herblore.Id;
                foreach (var r in Herblore.Action.ActiveRecipes.Values)
                {
                    TrackIngredients(r.Recipe.Ingredients);
                    foreach (var p in r.Recipe.Products)
                        AddProducer(p.Item, id, SupplySourceKind.Herblore, r, p.Chance * Math.Max(1, p.Quantity), r.Recipe.Ingredients, chance: p.Chance);
                }
            }

            void IndexArtisan(string skillId, SupplySourceKind kind, ArtisanActionComponent action)
            {
                foreach (var r in action.ActiveRecipes.Values)
                {
                    TrackIngredients(r.Recipe.Ingredients);
                    foreach (var p in r.Recipe.Products)
                        AddProducer(p.Item, skillId, kind, r, p.Chance * Math.Max(1, p.Quantity), r.Recipe.Ingredients, chance: p.Chance);
                }
            }

            if (Smithing != null) IndexArtisan(Smithing.Id, SupplySourceKind.Smithing, Smithing.Action);
            if (Fletching != null) IndexArtisan(Fletching.Id, SupplySourceKind.Fletching, Fletching.Action);
            if (Crafting != null) IndexArtisan(Crafting.Id, SupplySourceKind.Crafting, Crafting.Action);
            if (Runecrafting != null) IndexArtisan(Runecrafting.Id, SupplySourceKind.Runecrafting, Runecrafting.Action);
            if (Beastcrafting != null) IndexArtisan(Beastcrafting.Id, SupplySourceKind.Beastcrafting, Beastcrafting.Action);

            if (Combat != null)
            {
                string combatSkillId = "MelvorBase:Attack";
                foreach (var activeArea in Combat.Areas.ActiveAreas.Values)
                {
                    if (activeArea.Area is CombatArea area)
                    {
                        foreach (var enemy in area.Enemies)
                        {
                            if (enemy.Drops == null) continue;
                            foreach (var fi in enemy.Drops.FixedItems)
                                AddProducer(fi.Item, combatSkillId, SupplySourceKind.CombatEnemy, (area, enemy), 1.0, chance: 1.0);
                            foreach (var tbl in enemy.Drops.ItemTables)
                            {
                                if (tbl.Table == null) continue;
                                double tw = Math.Max(1.0, tbl.Table.TotalWeight);
                                foreach (var w in tbl.Table.Items)
                                {
                                    double c = tbl.Chance * (w.Weight / tw);
                                    AddProducer(w.Item, combatSkillId, SupplySourceKind.CombatEnemy, (area, enemy), c, chance: c);
                                }
                            }
                        }
                    }
                    else if (activeArea.Area is Dungeon dungeon && dungeon.Rewards != null)
                    {
                        foreach (var fi in dungeon.Rewards.FixedItems)
                            AddProducer(fi.Item, combatSkillId, SupplySourceKind.CombatDungeon, dungeon, 0.4, chance: 1.0);
                        foreach (var tbl in dungeon.Rewards.ItemTables)
                        {
                            if (tbl.Table == null) continue;
                            double tw = Math.Max(1.0, tbl.Table.TotalWeight);
                            foreach (var w in tbl.Table.Items)
                            {
                                double c = tbl.Chance * (w.Weight / tw);
                                AddProducer(w.Item, combatSkillId, SupplySourceKind.CombatDungeon, dungeon, c * 0.4, chance: c);
                            }
                        }
                    }
                }
            }

            if (Agility != null)
            {
                string id = Agility.Id;
                foreach (var c in Agility.Action.Courses.Values)
                {
                    foreach (var p in c.ActivePaths.Values)
                    {
                        foreach (var iq in p.Stats.ItemRewards.Values)
                        {
                            if (iq.Value.Item != null)
                                AddProducer(iq.Value.Item, id, SupplySourceKind.Agility, (c, p), Math.Max(0.25, iq.Value.Quantity), chance: 1.0);
                        }
                        foreach (var rop in p.Path.RandomObstacleProducts)
                        {
                            if (rop.Item != null)
                                AddProducer(rop.Item, id, SupplySourceKind.Agility, (c, p), rop.Chance * Math.Max(1, rop.Quantity), chance: rop.Chance);
                        }
                    }
                }
            }
        }

        public int GetFoodHealing(FoodComponent food, Item item, FoodCapability fc)
        {
            if (FoodHealCache.TryGetValue((food, item), out int cached))
                return cached;

            int heal = fc.BaseHealing;
            try
            {
                var stats = food.CreateStats(new FoodItem(item, fc));
                if (stats != null)
                {
                    try
                    {
                        if (stats.Healing.Value > 0) heal = stats.Healing.Value;
                    }
                    finally
                    {
                        SkillAutomationHandlers.DestroyActionStats(stats);
                    }
                }
            }
            catch
            {
                // Fallback safely
            }
            FoodHealCache[(food, item)] = heal;
            return heal;
        }

        public ItemSaleComponentStats? GetItemSaleStats(ItemSaleComponent? sales, Item? item)
        {
            if (sales == null || item == null) return null;
            var key = (sales, item);
            if (ItemSaleStatsCache.TryGetValue(key, out var cached))
                return cached;
            try
            {
                cached = sales.GetItemStats(item);
                if (cached != null)
                    ItemSaleStatsCache[key] = cached;
                return cached;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Computes lifetime GP produced from native currency inflow statistics (actions, sales, burying, quest rewards),
        /// bounded below by current wallet GP plus tracked lifetime GP outflows so untracked early-access inflows (e.g. Thieving/openables) still count once held or spent.
        /// </summary>
        internal long GetTotalGoldProduced(long currentBalance = 0)
        {
            if (CachedTotalGoldProduced is { } preset) return Math.Max(0, preset);
            var gold = GoldCurrency;
            long safeBalance = Math.Max(0, currentBalance);
            if (gold == null) return safeBalance;
            var now = ModClock.UtcNow;
            if (_goldProducedStats == null || _goldSpentStats == null || now - _lastGoldStatsScanUtc >= TimeSpan.FromSeconds(10))
            {
                _lastGoldStatsScanUtc = now;
                _goldProducedStats ??= new();
                _goldSpentStats ??= new();
                _goldProducedStats.Clear();
                _goldSpentStats.Clear();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                void Collect(IStatisticsConfig? config)
                {
                    if (config?.CurrencyStatistics == null) return;
                    foreach (var stat in config.CurrencyStatistics)
                    {
                        if (stat == null || !seen.Add(stat.Id)) continue;
                        if (stat is CurrencyGainedStatistic
                            or GamesByMalcs.Melvor2.Entities.Bank.Statistics.CurrencyFromSaleStatistic
                            or GamesByMalcs.Melvor2.Components.ItemBurying.Statistics.CurrencyFromBuryingStatistic
                            or GamesByMalcs.Melvor2.Entities.Quests.Statistics.QuestCurrencyRewardedStatistic)
                        {
                            _goldProducedStats.Add(stat);
                        }
                        else if (stat is GamesByMalcs.Melvor2.Entities.Shop.Statistics.CurrencySpentStatistic
                            or GamesByMalcs.Melvor2.Entities.Ranching.Statistics.CurrencySpentOnAnimalsStatistic
                            or GamesByMalcs.Melvor2.Entities.Quests.Statistics.QuestCurrencyGivenStatistic
                            or GamesByMalcs.Melvor2.Entities.Farming.Statistics.FarmingCurrencySpentAutomatingStatistic
                            or GamesByMalcs.Melvor2.Components.Actions.CurrencySpentStatistic
                            or GamesByMalcs.Melvor2.Components.Prayers.Statistics.PrayerTotalCurrencyConsumedStatistic)
                        {
                            _goldSpentStats.Add(stat);
                        }
                    }
                }
                try
                {
                    Collect(Game.CharacterStatistics?.Config);
                    if (Game.Entities != null)
                    {
                        foreach (var ent in Game.Entities.GetAllObjects())
                        {
                            if (ent?.Components == null) continue;
                            foreach (var comp in ent.Components.Values)
                                if (comp is StatisticsComponent sc)
                                    Collect(sc.Config);
                        }
                    }
                }
                catch { }
            }
            double gained = 0;
            for (int i = 0; i < _goldProducedStats.Count; i++)
            {
                if (_goldProducedStats[i].Values?.TryGetValue(gold, out double amount) == true
                    && double.IsFinite(amount) && amount > 0)
                {
                    gained += amount;
                }
            }
            double spent = 0;
            for (int i = 0; i < _goldSpentStats.Count; i++)
            {
                if (_goldSpentStats[i].Values?.TryGetValue(gold, out double amount) == true
                    && double.IsFinite(amount) && amount > 0)
                {
                    spent += amount;
                }
            }
            long gainedSum = gained >= long.MaxValue ? long.MaxValue : (long)Math.Round(gained);
            double reconstructed = safeBalance + spent;
            long spentPlusBalance = reconstructed >= long.MaxValue ? long.MaxValue : (long)Math.Round(reconstructed);
            return Math.Max(gainedSum, spentPlusBalance);
        }

        internal static string? ShopCategorySkillLocalId(string? catId)
        {
            if (string.IsNullOrEmpty(catId)) return null;
            if (catId.EndsWith("GeneralUpgrades", StringComparison.OrdinalIgnoreCase))
            {
                string trim = catId[..^"GeneralUpgrades".Length];
                return trim.Equals("General", StringComparison.OrdinalIgnoreCase)
                    || trim.Equals("GeneralCombat", StringComparison.OrdinalIgnoreCase) ? null : trim;
            }
            if (catId.EndsWith("Upgrades", StringComparison.OrdinalIgnoreCase))
            {
                string trim = catId[..^"Upgrades".Length];
                return trim.Equals("General", StringComparison.OrdinalIgnoreCase)
                    || trim.Equals("Shop", StringComparison.OrdinalIgnoreCase) ? null : trim;
            }
            if (catId.Equals("Slayer", StringComparison.OrdinalIgnoreCase)) return "Slayer";
            return null;
        }

        /// <summary>Wallet and bank lines for shop spending that is not a skill's own (key, label).</summary>
        internal static readonly (string Key, string Label)[] SpendingLines =
        {
            ("#BankSlots", "Bank slots"),
            ("#ItemsMaterials", "Items & Materials"),
            ("#CombatUpgrades", "Combat upgrades"),
            ("#QuestRewards", "Quest rewards"),
            ("#QuestTurnIns", "Quest turn-ins"),
            ("#OtherShop", "Other shop purchases"),
        };

        /// <summary>the line a non-skill shop category's purchases are counted on.</summary>
        internal static string ShopSpendingLineKey(string? catId) => catId switch
        {
            "BankSlots" => "#BankSlots",
            "Materials" => "#ItemsMaterials",
            "Combat" => "#CombatUpgrades",
            "Quests" => "#QuestRewards",
            _ => "#OtherShop",
        };

        /// <summary>true when the Wallet and bank panel has a row for this skill (the skills it lists).</summary>
        private bool IsSkillRow(string localId)
        {
            if (SkillById?.ContainsKey(localId) == true) return true;
            if (SkillEntities == null) return false;
            foreach (var skill in SkillEntities)
                if (string.Equals(skill?.LocalId, localId, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>GP spent on one of the SpendingLines (from the game's own shop record, kept in the save).</summary>
        internal long GetSpendingLineGold(string lineKey)
        {
            var now = ModClock.UtcNow;
            if (_cachedNativeSkillSpent == null || now - _lastNativeSkillSpentUtc >= TimeSpan.FromSeconds(1))
            {
                _lastNativeSkillSpentUtc = now;
                RefreshNativeSkillSpent();
            }
            return _cachedNativeSkillSpent!.GetValueOrDefault(lineKey);
        }

        private void RefreshNativeSkillSpent()
        {
            _cachedNativeSkillSpent ??= new(StringComparer.OrdinalIgnoreCase);
            _cachedNativeSkillSpent.Clear();
            _cachedNativeShopSpent ??= new(StringComparer.OrdinalIgnoreCase);
            _cachedNativeShopSpent.Clear();
            var gold = GoldCurrency;
            if (gold == null) return;
            try
            {
                if (Shop?.Shop?.UpgradesPurchased is { } purchased)
                {
                    foreach (var kv in purchased)
                    {
                        if (kv.Key == null || kv.Value <= 0) continue;
                        string catId = kv.Key.Subcategory?.Category?.LocalId ?? kv.Key.Category?.LocalId ?? "";
                        // shop purchases outside a skill's own categories get their own Wallet and bank lines.
                        // (a category named after something that is not a skill goes to a line too, so no purchase is left out)
                        string? skillLocalId = ShopCategorySkillLocalId(catId);
                        string localId = skillLocalId != null && IsSkillRow(skillLocalId) ? skillLocalId : ShopSpendingLineKey(catId);
                        long unitCost = AutomationBudget.GoldCost(kv.Key.Costs?.Currencies);
                        if (unitCost <= 0) continue;
                        long add = unitCost >= long.MaxValue / Math.Max(1, kv.Value) ? long.MaxValue : unitCost * kv.Value;
                        long prev = _cachedNativeSkillSpent.GetValueOrDefault(localId);
                        _cachedNativeSkillSpent[localId] = prev >= long.MaxValue - add ? long.MaxValue : prev + add;
                        long prevShop = _cachedNativeShopSpent.GetValueOrDefault(localId);
                        _cachedNativeShopSpent[localId] = prevShop >= long.MaxValue - add ? long.MaxValue : prevShop + add;
                    }
                }
                // the game also keeps the total GP ever spent in the shop. If that is more than the purchases above add up
                // to (for example a price the game changed after the purchase), the rest goes on "Other shop purchases", so the
                // Wallet and bank total never shows less than the game recorded.
                if (Shop?.Components != null)
                {
                    double shopRecorded = 0;
                    foreach (var comp in Shop.Components.Values)
                    {
                        if (comp is not StatisticsComponent sc || sc.Config?.CurrencyStatistics == null) continue;
                        foreach (var stat in sc.Config.CurrencyStatistics)
                            if (stat is GamesByMalcs.Melvor2.Entities.Shop.Statistics.CurrencySpentStatistic
                                && stat.Values?.TryGetValue(gold, out double amt) == true && double.IsFinite(amt) && amt > shopRecorded)
                                shopRecorded = amt;
                    }
                    long shopComputed = 0;
                    foreach (var part in _cachedNativeShopSpent.Values)
                        shopComputed = shopComputed >= long.MaxValue - part ? long.MaxValue : shopComputed + part;
                    long recordedGold = shopRecorded >= long.MaxValue ? long.MaxValue : (long)Math.Round(shopRecorded);
                    if (recordedGold > shopComputed)
                    {
                        long rest = recordedGold - shopComputed;
                        long prev = _cachedNativeSkillSpent.GetValueOrDefault("#OtherShop");
                        _cachedNativeSkillSpent["#OtherShop"] = prev >= long.MaxValue - rest ? long.MaxValue : prev + rest;
                        long prevShop = _cachedNativeShopSpent.GetValueOrDefault("#OtherShop");
                        _cachedNativeShopSpent["#OtherShop"] = prevShop >= long.MaxValue - rest ? long.MaxValue : prevShop + rest;
                    }
                }
                // GP handed in for quest turn-ins (the game keeps this in the Journal's statistics).
                if (QuestJournal?.Components != null)
                {
                    double given = 0;
                    foreach (var comp in QuestJournal.Components.Values)
                    {
                        if (comp is not StatisticsComponent sc || sc.Config?.CurrencyStatistics == null) continue;
                        foreach (var stat in sc.Config.CurrencyStatistics)
                            if (stat is GamesByMalcs.Melvor2.Entities.Quests.Statistics.QuestCurrencyGivenStatistic
                                && stat.Values?.TryGetValue(gold, out double amt) == true && double.IsFinite(amt) && amt > given)
                                given = amt;
                    }
                    if (given > 0) _cachedNativeSkillSpent["#QuestTurnIns"] = given >= long.MaxValue ? long.MaxValue : (long)Math.Round(given);
                }
                if (SkillEntities != null)
                {
                    foreach (var skill in SkillEntities)
                    {
                        if (skill?.Components == null || string.IsNullOrEmpty(skill.LocalId)) continue;
                        double skillStat = 0;
                        foreach (var comp in skill.Components.Values)
                        {
                            if (comp is not StatisticsComponent sc || sc.Config?.CurrencyStatistics == null) continue;
                            foreach (var stat in sc.Config.CurrencyStatistics)
                            {
                                if (stat is GamesByMalcs.Melvor2.Entities.Shop.Statistics.CurrencySpentStatistic
                                    or GamesByMalcs.Melvor2.Entities.Ranching.Statistics.CurrencySpentOnAnimalsStatistic
                                    or GamesByMalcs.Melvor2.Entities.Farming.Statistics.FarmingCurrencySpentAutomatingStatistic
                                    or GamesByMalcs.Melvor2.Components.Actions.CurrencySpentStatistic)
                                {
                                    if (stat.Values?.TryGetValue(gold, out double amt) == true && double.IsFinite(amt) && amt > 0)
                                        skillStat += amt;
                                }
                            }
                        }
                        if (skillStat > 0)
                        {
                            long statGold = skillStat >= long.MaxValue ? long.MaxValue : (long)Math.Round(skillStat);
                            long prev = _cachedNativeSkillSpent.GetValueOrDefault(skill.LocalId);
                            _cachedNativeSkillSpent[skill.LocalId] = prev >= long.MaxValue - statGold ? long.MaxValue : prev + statGold;
                        }
                    }
                }
                // bonfires are bought with GP but the game keeps no spend statistic for them, so after a restart the
                // Firemaking "spent" row lost them (a 4,000,000 GP bonfire showed as 0). Count every bonfire owned (the current
                // one and those before it) from its listed cost.
                if (Firemaking?.Bonfire?.CurrentBonfire is { } ownedBonfire && !string.IsNullOrEmpty(Firemaking.LocalId))
                {
                    long bonfireGold = 0;
                    int steps = 0; // the game has 8 bonfires; the cap only guards against a looped chain
                    for (var bonfire = ownedBonfire; bonfire != null && steps++ < 64; bonfire = bonfire.PreviousBonfire)
                    {
                        long cost = AutomationBudget.GoldCost(bonfire.Costs?.Currencies);
                        if (cost > 0) bonfireGold = cost >= long.MaxValue - bonfireGold ? long.MaxValue : bonfireGold + cost;
                    }
                    if (bonfireGold > 0)
                    {
                        long prev = _cachedNativeSkillSpent.GetValueOrDefault(Firemaking.LocalId);
                        _cachedNativeSkillSpent[Firemaking.LocalId] = prev >= long.MaxValue - bonfireGold ? long.MaxValue : prev + bonfireGold;
                    }
                }
                // the same for Ranching land, enclosures (each tier built) and enclosure add-ons, and Farming plots:
                // bought with GP, kept by the game, but with no spend statistic.
                void AddOwned(string? localId, long gold)
                {
                    if (string.IsNullOrEmpty(localId) || gold <= 0) return;
                    long prev = _cachedNativeSkillSpent.GetValueOrDefault(localId);
                    _cachedNativeSkillSpent[localId] = prev >= long.MaxValue - gold ? long.MaxValue : prev + gold;
                }
                static long Sum(long total, long add) => add <= 0 ? total : total >= long.MaxValue - add ? long.MaxValue : total + add;
                if (Ranching?.Passive?.ActiveLand is { } lands)
                {
                    long ranchGold = 0;
                    foreach (var land in lands.Values)
                    {
                        if (land == null || !land.IsPurchased) continue;
                        ranchGold = Sum(ranchGold, AutomationBudget.GoldCost(land.Land?.Costs?.Currencies));
                        if (land.ActiveEnclosure is not { } pen || pen.CurrentEnclosure is not { } currentEnclosure) continue;
                        long chain = 0;
                        bool reached = false;
                        int steps = 0;
                        for (var enclosure = pen.FirstEnclosure; enclosure != null && steps++ < 64; enclosure = enclosure.UpgradesTo)
                        {
                            chain = Sum(chain, AutomationBudget.GoldCost(enclosure.Costs?.Currencies));
                            if (enclosure == currentEnclosure) { reached = true; break; }
                        }
                        ranchGold = Sum(ranchGold, reached ? chain : AutomationBudget.GoldCost(currentEnclosure.Costs?.Currencies));
                        if (pen.ActiveUpgrades != null)
                            foreach (var addOn in pen.ActiveUpgrades)
                                ranchGold = Sum(ranchGold, AutomationBudget.GoldCost(addOn?.Costs?.Currencies));
                    }
                    AddOwned(Ranching.LocalId, ranchGold);
                }
                if (Farming?.Passive?.ActiveCategories is { } farmCategories)
                {
                    long plotGold = 0;
                    foreach (var category in farmCategories.Values)
                    {
                        if (category?.Plots == null) continue;
                        foreach (var plot in category.Plots)
                            if (plot != null && plot.IsPurchased)
                                plotGold = Sum(plotGold, AutomationBudget.GoldCost(plot.Plot?.Costs?.Currencies));
                    }
                    AddOwned(Farming.LocalId, plotGold);
                }
            }
            catch { }
        }

        /// <summary>the game-tracked spend of every skill at session start (call before automation spends anything).</summary>
        internal void CaptureSpentBaseline()
        {
            if (_baselineNativeSkillSpent != null || GoldCurrency == null) return;
            RefreshNativeSkillSpent();
            _lastNativeSkillSpentUtc = ModClock.UtcNow;
            _baselineNativeSkillSpent = new Dictionary<string, long>(_cachedNativeSkillSpent!, StringComparer.OrdinalIgnoreCase);
            _baselineNativeShopSpent = new Dictionary<string, long>(_cachedNativeShopSpent!, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Combines native historical/live skill GP spend (purchased upgrades + skill CurrencyStatistics) with
        /// current-session automation debits without double-counting upgrades recorded on both sides.
        /// </summary>
        internal long GetSkillGoldSpent(GameEntity? skill, GamesByMalcs.Melvor2.Components.CurrencyWallets.ICurrencyWallet? wallet)
        {
            if (skill == null) return 0;
            var now = ModClock.UtcNow;
            if (_cachedNativeSkillSpent == null || now - _lastNativeSkillSpentUtc >= TimeSpan.FromSeconds(1))
            {
                _lastNativeSkillSpentUtc = now;
                RefreshNativeSkillSpent();
            }
            long nativeNow = _cachedNativeSkillSpent!.GetValueOrDefault(skill.LocalId);
            long ledger = AutomationBudget.GetLedgerGold(skill.Id);
            long recorded = nativeNow >= long.MaxValue - ledger ? long.MaxValue : nativeNow + ledger;
            if (_baselineNativeSkillSpent == null) CaptureSpentBaseline();
            if (_baselineNativeSkillSpent == null || _baselineNativeShopSpent == null) return recorded;
            // one baseline for the whole session, taken at startup (a purchase made before the panel was opened was
            // counted twice when each row took its own baseline).
            // the row is what the game records for the skill (its shop categories, what it owns, its spend statistics)
            // + the mod's ledger of GP the game does not record (kept across restarts) + this session's other automatic
            // spending not yet seen in the game's non-shop records (owned purchases and statistics cover it first).
            long shopNow = _cachedNativeShopSpent!.GetValueOrDefault(skill.LocalId);
            long otherNow = Math.Max(0, nativeNow - shopNow);
            long otherBaseline = Math.Max(0, _baselineNativeSkillSpent.GetValueOrDefault(skill.LocalId)
                - _baselineNativeShopSpent.GetValueOrDefault(skill.LocalId));
            long otherDelta = Math.Max(0, otherNow - otherBaseline);
            long sessionAll = AutomationBudget.GetSessionSpending(wallet, skill.Id);
            long sessionShop = AutomationBudget.GetSessionSpendingPart(wallet, skill.Id, AutomationBudget.ShopPart);
            long sessionLedger = AutomationBudget.GetSessionSpendingPart(wallet, skill.Id, AutomationBudget.LedgerPart);
            long sessionOther = Math.Max(0, sessionAll - sessionShop - sessionLedger);
            long extra = Math.Max(0, sessionOther - otherDelta);
            return recorded >= long.MaxValue - extra ? long.MaxValue : recorded + extra;
        }
    }
}
