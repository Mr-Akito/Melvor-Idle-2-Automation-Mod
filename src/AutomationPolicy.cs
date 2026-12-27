#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.CurrencyWallets;
using GamesByMalcs.Melvor2.Components.Inventories;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Data.Recipes;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Ranching;
using HarmonyLib;

namespace Melvor2MultiSkillMod.Automation
{
    internal enum FocusOrder
    {
        PreferUpgrades, PreferTasks, AllUpgradesThenTasks, AllTasksThenUpgrades
    }

    internal enum FocusWork { Tasks, Upgrades }

    internal static class FocusPolicy
    {
        public static string Label(FocusOrder order) => order switch
        {
            FocusOrder.PreferUpgrades => "Prefer upgrades",
            FocusOrder.PreferTasks => "Prefer tasks, goals, and mastery",
            FocusOrder.AllUpgradesThenTasks => "All upgrades, then tasks",
            FocusOrder.AllTasksThenUpgrades => "All tasks, then upgrades",
            _ => throw new ArgumentOutOfRangeException(nameof(order))
        };

        public static FocusWork Choose(FocusOrder order, bool pendingUpgrades, bool runnableUpgrades,
            bool pendingTasks, bool runnableTasks) => order switch
        {
            FocusOrder.PreferUpgrades => runnableUpgrades || (pendingUpgrades && !runnableTasks) ? FocusWork.Upgrades : FocusWork.Tasks,
            FocusOrder.PreferTasks => runnableTasks || !pendingUpgrades ? FocusWork.Tasks : FocusWork.Upgrades,
            FocusOrder.AllUpgradesThenTasks => pendingUpgrades ? FocusWork.Upgrades : FocusWork.Tasks,
            FocusOrder.AllTasksThenUpgrades => pendingTasks || !pendingUpgrades ? FocusWork.Tasks : FocusWork.Upgrades,
            _ => FocusWork.Tasks
        };
    }

    internal sealed class SkillControls
    {
        // Optional for new-character defaults: the preferred role can be shown while the skill is disabled.
        public int? PreferredRole { get; set; }
        public bool AllowHelper { get; set; } = true;
        public bool HelperOnly { get; set; }
        /// <summary>Helper mode (non-combat skills only): with Auto off, the skill runs only while another skill,
        /// a quest or a gear project needs its output, then stops. It never trains on its own, so it uses no inputs
        /// unless something asked for them.</summary>
        public bool HelperMode { get; set; }
        /// <summary>Shows the compact Helper mode button next to Details on the skill card. Set when Helper mode is chosen
        /// as the automation role; cleared when the role is set to Disabled (Manual).</summary>
        public bool ShowHelperButton { get; set; }
        public bool AutoLoadout { get; set; } = true;
        public bool UsePotions { get; set; } = true;
        /// <summary>non-combat skills may also use up non-potion toolbelt consumables (utility, tool and catalyst items
        /// that get used up). On by default but low priority: only once the skill's upgrades and Mastery tasks are
        /// finished (the Completionist endgame gate). Task-required items keep following UsePotions; Sightings Logs have their
        /// own switches.</summary>
        public bool UseOtherConsumables { get; set; } = true;
        public bool BrewFocusPotions { get; set; }
        public int FocusPotionStock { get; set; } = 24;
        public bool AutoSightingsLogs { get; set; }
        public bool MineFallenStars { get; set; }
        public bool MineGoldenStars { get; set; }
        public bool MineMeteorites { get; set; }
        public int StarfallLogReserve { get; set; } = 1;
        public int GoldenLogReserve { get; set; } = 1;
        public int MeteoriteLogReserve { get; set; } = 1;
        public bool AutoEat { get; set; } = true;
        public int EatBelowPercent { get; set; } = 72;
    }

    internal sealed class FarmingControls
    {
        public bool Harvest { get; set; } = true;
        public bool Plant { get; set; } = true;
        public bool Water { get; set; } = true;
        public bool Compost { get; set; } = true;
        public bool GrainMill { get; set; } = true;
        public bool BuyPlots { get; set; }
        public bool BuyUpgrades { get; set; } = true;
        public bool BuySeeds { get; set; }
        public bool SourceSeeds { get; set; } = true;
        public int SeedReserve { get; set; }
        public int CompostReserve { get; set; } = 5;
        public int MinPlantingsReserve { get; set; }
        public string CropId { get; set; } = "";
        public string CompostId { get; set; } = "";
        public Dictionary<string, string> CategoryStrategies { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        internal string GetCategoryStrategy(string? categoryId, string? localId = null)
        {
            string? raw = null;
            if (!string.IsNullOrEmpty(categoryId)) CategoryStrategies?.TryGetValue(categoryId, out raw);
            if (string.IsNullOrEmpty(raw) && !string.IsNullOrEmpty(localId)) CategoryStrategies?.TryGetValue(localId, out raw);
            if (string.IsNullOrWhiteSpace(raw)) return "AUTO";
            return raw.Trim().ToUpperInvariant() switch
            {
                "BEST_XP" or "BEST_GP" or "SUPPLY_NEEDED" or "ROTATION" => raw.Trim().ToUpperInvariant(),
                _ => "AUTO"
            };
        }
    }

    internal sealed class RanchingControls
    {
        public bool Pet { get; set; } = true;
        public bool RestockFeed { get; set; } = true;
        public bool BuyFeed { get; set; }
        public bool TreatIllness { get; set; } = true;
        public bool Repair { get; set; } = true;
        public bool SourceRepairMaterials { get; set; } = true;
        public bool AllowGold { get; set; } = true;
        public bool BuyLand { get; set; }
        public bool UpgradeEnclosures { get; set; }
        public bool BuyAnimals { get; set; }
        public bool RepairAnyWear { get; set; } = true;
        public int RepairBelowPercent { get; set; } = 75;

        public bool NeedsRepair(double maintenance) => Repair && maintenance < 1
            && (RepairAnyWear || maintenance <= Math.Clamp(RepairBelowPercent, 1, 100) / 100.0);
        public int FeedCycles { get; set; } = 12;
        public int FillPercent { get; set; } = 100;
        public bool HoldUpgradeMaterials { get; set; }

        public string AnimalId { get; set; } = "";
    }

    internal static class AutomationBudget
    {
        private sealed record ActionOwner(string SkillId, long UpgradeReserve, bool AllowRecipeSpend = false, Item? GearProject = null, object? AuthorizedRecipe = null);
        private static readonly ConditionalWeakTable<ActionComponent, ActionOwner> Owners = new();
        private static readonly Dictionary<string, string> BlockReasons = new(StringComparer.OrdinalIgnoreCase);
        private static readonly object ReasonLock = new();
        private static readonly ConditionalWeakTable<IInventory, IReadOnlyDictionary<Item, int>> BankReserves = new();
        private static readonly ConditionalWeakTable<IInventory, IReadOnlyDictionary<Item, int>> RanchReserves = new();
        private static readonly ConditionalWeakTable<IInventory, IReadOnlyDictionary<Item, int>> QuestReserves = new();
        private static readonly ConditionalWeakTable<IInventory, IReadOnlyDictionary<Item, int>> UpcomingReserves = new();
        private static readonly ConditionalWeakTable<IInventory, Func<string, Item, Item?, int>> AdditionalReserves = new();
        private static long _questGold;
        private static long _queuedGold;

        internal static void ProtectAdditionalItems(IInventory inventory, Func<string, Item, Item?, int> quantity)
            => AdditionalReserves.AddOrUpdate(inventory, quantity);

        internal static void SetQueuedGold(long amount) => _queuedGold = Math.Max(0, amount);
        private static long _ranchGold;
        private static bool _ranchStarter;

        internal static void SetPriorityReserves(IInventory inventory, IReadOnlyDictionary<Item, int> ranch,
            IReadOnlyDictionary<Item, int> quest, long questGold, long ranchGold, bool ranchStarter = false)
        {
            RanchReserves.AddOrUpdate(inventory, ranch);
            QuestReserves.AddOrUpdate(inventory, quest);
            _questGold = Math.Max(0, questGold);
            _ranchGold = Math.Max(0, ranchGold);
            _ranchStarter = ranchStarter;
        }

        internal static long AddReserve(long a, long b) =>
            (long)Math.Min(long.MaxValue, (decimal)Math.Max(0, a) + Math.Max(0, b));
        private static readonly ConditionalWeakTable<ICurrencyWallet, Dictionary<string, long>> SessionSpending = new();
        [ThreadStatic] private static Scope? _scope;

        internal sealed class Scope : IDisposable
        {
            private readonly Scope? _previous;
            public string SkillId { get; }
            public long UpgradeReserve { get; }
            public bool ProgressionPurchase { get; }
            public bool SkillUpgrade { get; }
            public bool BypassFocusReserve { get; }
            public bool SpendOwnRanchHold { get; }
            public bool AllowUpcomingSpend { get; }
            public bool AllowRecipeSpend { get; }
            public bool BypassGoldReservesForNeededItems { get; }
            public Item? GearProject { get; set; }
            public object? AuthorizedRecipe { get; set; }
            public long OwnGearGold { get; set; }

            public Scope(string skillId, long reserve, bool progression, bool skillUpgrade, bool bypassFocusReserve = false, bool spendOwnRanchHold = false, bool allowUpcomingSpend = false, bool allowRecipeSpend = false, bool bypassGoldReservesForNeededItems = false)
            {
                _previous = _scope;
                SkillId = skillId;
                UpgradeReserve = reserve;
                ProgressionPurchase = progression;
                SkillUpgrade = skillUpgrade || progression;
                BypassFocusReserve = bypassFocusReserve;
                SpendOwnRanchHold = spendOwnRanchHold;
                AllowUpcomingSpend = allowUpcomingSpend;
                AllowRecipeSpend = allowRecipeSpend;
                BypassGoldReservesForNeededItems = bypassGoldReservesForNeededItems;
                _scope = this;
            }

            public void Dispose() => _scope = _previous;
        }

        public static Scope Enter(string skillId, long reserve = 0, bool progression = false, bool skillUpgrade = false) =>
            new(skillId, Math.Max(reserve, _scope?.UpgradeReserve ?? 0), progression, skillUpgrade);
        internal static Scope EnterAllowingUpcoming(string skillId, long reserve = 0, bool progression = false, bool skillUpgrade = false, bool allowUpcomingSpend = false) =>
            new(skillId, Math.Max(reserve, _scope?.UpgradeReserve ?? 0), progression, skillUpgrade, allowUpcomingSpend: allowUpcomingSpend);
        internal static Scope EnterRecipe(string skillId, long reserve = 0, bool allowRecipeSpend = false) =>
            new(skillId, Math.Max(reserve, _scope?.UpgradeReserve ?? 0), progression: false, skillUpgrade: false, allowRecipeSpend: allowRecipeSpend);
        public static Scope EnterStarter(string skillId) =>
            new(skillId, 0, progression: false, skillUpgrade: true, bypassFocusReserve: true);
        internal static Scope EnterRanchAnimal(string skillId, long reserve) =>
            new(skillId, Math.Max(reserve, _scope?.UpgradeReserve ?? 0), progression: false, skillUpgrade: false, spendOwnRanchHold: true);
        internal static Scope EnterGearUpgrade(string skillId, long reserve = 0, Item? project = null, long ownGold = 0) =>
            new Scope(skillId, Math.Max(reserve, _scope?.UpgradeReserve ?? 0), progression: false, skillUpgrade: false)
            { GearProject = project, OwnGearGold = Math.Max(0, ownGold) };
        internal static Scope EnterGearUpgradeRecipe(string skillId, long reserve = 0, Item? project = null, long ownGold = 0, bool allowRecipeSpend = false, object? authorizedRecipe = null) =>
            new Scope(skillId, Math.Max(reserve, _scope?.UpgradeReserve ?? 0), progression: false, skillUpgrade: false, allowUpcomingSpend: false, allowRecipeSpend: allowRecipeSpend)
            { GearProject = project, OwnGearGold = Math.Max(0, ownGold), AuthorizedRecipe = authorizedRecipe };
        internal static Scope EnterNeededItemPurchase(string skillId, long reserve = 0) =>
            new(skillId, Math.Max(reserve, _scope?.UpgradeReserve ?? 0), progression: false, skillUpgrade: false,
                bypassGoldReservesForNeededItems: AutomationConfigStore.Settings.AllowReservedGoldForNeededItems);

        // what kind of GP debit is being made. Shop purchases are kept by the game (UpgradesPurchased) and are counted
        // from it; "untracked" spends (item upgrading, Agility laps and shortcuts) are kept nowhere by the game, so the mod
        // keeps them per character in GoldSpentLedger.
        [ThreadStatic] private static int _untrackedDepth;
        [ThreadStatic] private static int _shopDepth;

        internal readonly struct UntrackedSpendScope : IDisposable
        {
            public void Dispose() { if (_untrackedDepth > 0) _untrackedDepth--; }
        }

        /// <summary>Marks the GP debits made inside the using block as ones the game does not record.</summary>
        internal static UntrackedSpendScope UntrackedSpend()
        {
            _untrackedDepth++;
            return default;
        }

        /// <summary>Set when GoldSpentLedger changed; the engine saves the settings soon after.</summary>
        internal static volatile bool LedgerDirty;

        /// <summary>Guards GoldSpentLedger (written when GP is debited, read by the panel and the settings save).</summary>
        internal static readonly object LedgerLock = new();

        /// <summary>GP the mod recorded for one ledger key (0 when none).</summary>
        internal static long GetLedgerGold(string key)
        {
            lock (LedgerLock)
                return Math.Max(0, AutomationConfigStore.Settings.GoldSpentLedger?.GetValueOrDefault(key) ?? 0);
        }

        /// <summary>The ledger's GP for keys that are not in <paramref name="skillIds"/> (spending outside any skill).</summary>
        internal static long GetLedgerGoldOutside(HashSet<string> skillIds)
        {
            long total = 0;
            lock (LedgerLock)
            {
                if (AutomationConfigStore.Settings.GoldSpentLedger is not { } ledger) return 0;
                foreach (var (key, amount) in ledger)
                    if (amount > 0 && !skillIds.Contains(key))
                        total = total >= long.MaxValue - amount ? long.MaxValue : total + amount;
            }
            return total;
        }

        private static void ShopPurchasePrefix() => _shopDepth++;

        private static Exception? ShopPurchaseFinalizer(Exception? __exception)
        {
            if (_shopDepth > 0) _shopDepth--;
            return __exception;
        }

        private static void AgilityLapFinalizer(bool __state)
        {
            if (__state && _untrackedDepth > 0) _untrackedDepth--;
        }

        internal static long AvailableNeededItemPurchase(string skillId, long balance)
        {
            if (ModVersion.ReducedSafeMode) return 0;
            var settings = AutomationConfigStore.Settings;
            if (!settings.AllowReservedGoldForNeededItems) return 0;
            if (skillId == "MelvorBase:Ranching" && settings.Ranching?.AllowGold == false) return 0;
            return AvailableAfterReserve(balance, settings.ProtectedGold);
        }
        public static bool SpendingReservedInputs => _scope?.ProgressionPurchase == true;
        public static bool AllowRecipeSpendNow => _scope?.AllowRecipeSpend == true;
        public static bool IsSkillUpgrade => _scope?.SkillUpgrade == true;
        public static bool BypassingFocusReserve => _scope?.BypassFocusReserve == true;

        public static void ProtectItems(IInventory inventory, IReadOnlyDictionary<Item, int> items)
        {
            if (!BankReserves.TryGetValue(inventory, out var current) || !ReferenceEquals(current, items))
            {
                BankReserves.Remove(inventory);
                BankReserves.Add(inventory, items);
            }
        }

        public static void ProtectUpcomingItems(IInventory inventory, IReadOnlyDictionary<Item, int>? upcomingItems)
        {
            if (upcomingItems == null)
            {
                UpcomingReserves.Remove(inventory);
                return;
            }
            if (!UpcomingReserves.TryGetValue(inventory, out var curUp) || !ReferenceEquals(curUp, upcomingItems))
            {
                UpcomingReserves.Remove(inventory);
                UpcomingReserves.Add(inventory, upcomingItems);
            }
        }
        public static string? CurrentSkill => _scope?.SkillId;
        public static long CurrentReserve => _scope?.UpgradeReserve ?? 0;

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_Wallet")]
        private static extern ICurrencyWallet GetWallet(WalletTransaction transaction);

        public static bool IsTracked(ActionComponent action) => Owners.TryGetValue(action, out _);

        public static void UntrackAction(ActionComponent? action)
        {
            if (action != null) Owners.Remove(action);
        }

        public static void TrackAction(ActionComponent action, string skillId, long reserve, bool allowRecipeSpend = false, Item? gearProject = null, object? authorizedRecipe = null)
        {
            if (Owners.TryGetValue(action, out var owner)
                && owner.SkillId == skillId && owner.UpgradeReserve == reserve
                && owner.AllowRecipeSpend == allowRecipeSpend
                && owner.GearProject == gearProject
                && ReferenceEquals(owner.AuthorizedRecipe, authorizedRecipe)) return;
            Owners.Remove(action);
            Owners.Add(action, new ActionOwner(skillId, reserve, allowRecipeSpend, gearProject, authorizedRecipe));
        }

        internal static IReadOnlyDictionary<string, long> GetAllSessionSpending(ICurrencyWallet? wallet)
        {
            var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (wallet == null || !SessionSpending.TryGetValue(CanonicalWallet(wallet), out var spent)) return result;
            lock (spent)
                foreach (var (key, amount) in spent)
                    if (key.IndexOf('|') < 0) result[key] = amount; // skip the "skill|shop" / "skill|ledger" parts
            return result;
        }

        public static long GoldCost(IEnumerable<CurrencyQuantity>? currencies)
        {
            if (currencies == null) return 0;
            long cost = 0;
            foreach (var q in currencies)
                if (q.Currency?.LocalId == "GoldPieces" && q.Quantity > 0)
                    cost += Math.Min(q.Quantity, long.MaxValue - cost);
            return cost;
        }

        public static long Available(string skillId, long balance, long reserve = 0, bool progression = false, bool skillUpgrade = false)
        {
            if (ModVersion.ReducedSafeMode) return 0;
            var settings = AutomationConfigStore.Settings;
            if (skillId == "MelvorBase:Ranching" && settings.Ranching?.AllowGold == false) return 0;
            long floor = (progression || skillUpgrade) && !settings.ApplyGoldFloorToUpgrades && skillId != "MelvorBase:Quests" ? 0 : settings.ProtectedGold;
            long protectedGoal = skillId == "MelvorBase:Quests" ? 0 : _questGold;
            long goalHold = progression ? protectedGoal : Math.Max(protectedGoal, reserve);
            long ranchHold = skillId == "MelvorBase:Ranching" && (skillUpgrade || (_scope?.SkillId == skillId && _scope.SpendOwnRanchHold)) ? 0
                : (progression || skillUpgrade) ? RanchGoldHoldForProgression(skillId) : _ranchGold;
            bool spareOnly = !skillUpgrade && !progression
                && skillId is "MelvorBase:Ranching" or "MelvorBase:CompletionLog";
            long kept = progression || (spareOnly && (!settings.ApplyGoldFloorToUpgrades || reserve <= protectedGoal))
                ? AddReserve(floor, goalHold) : Math.Max(floor, goalHold);
            // Ranch expansion precedes optional combat and secondary shop projects.
            long queuedHold = progression || skillId == "MelvorBase:Ranching" || skillId == "MelvorBase:Bank"
                ? 0 : Math.Max(0, _queuedGold - (_scope?.OwnGearGold ?? 0));
            return AvailableAfterReserve(balance, AddReserve(AddReserve(kept, ranchHold), queuedHold));
        }

        internal static bool CanUseRanchReserveForProgression(string? skillId) =>
            skillId == "MelvorBase:Quests" || skillId == "MelvorBase:Ranching"
            || (skillId != null && skillId == AutomationConfigStore.Settings.FocusSkillId);

        // Mandatory startup may use its own money before ordinary Focus upgrades.
        // Optional expansion retains the existing Focus-first priority. Quest turn-ins remain first.
        internal static long RanchGoldHoldForProgression(string? skillId) =>
            skillId is "MelvorBase:Quests" or "MelvorBase:Ranching" ? 0
                : _ranchStarter || !CanUseRanchReserveForProgression(skillId) ? _ranchGold : 0;

        internal static long PrioritizedGoldHold(string? focusSkillId, long bankSpaceGoldNeeded)
        {
            long questHold = focusSkillId == "MelvorBase:Quests" ? 0 : _questGold;
            long ranchHold = RanchGoldHoldForProgression(focusSkillId);
            return AddReserve(AddReserve(questHold, ranchHold), bankSpaceGoldNeeded);
        }

        // skills pay through their own TrackableWallet, a thin wrapper around the bank wallet (its _baseWallet).
        // Spending was filed under the wrapper while the Wallet and bank panel looked it up under the bank wallet, so
        // automatic spends paid that way (Ranching land, bonfires, ...) never showed in "<skill> · spent".
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, FieldInfo?> BaseWalletFields = new();

        internal static ICurrencyWallet CanonicalWallet(ICurrencyWallet wallet)
        {
            for (int depth = 0; depth < 4; depth++)
            {
                var field = BaseWalletFields.GetOrAdd(wallet.GetType(),
                    type => type.GetField("_baseWallet", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
                if (field?.GetValue(wallet) is ICurrencyWallet inner && !ReferenceEquals(inner, wallet)) wallet = inner;
                else break;
            }
            return wallet;
        }

        internal const string ShopPart = "|shop";
        internal const string LedgerPart = "|ledger";

        /// <summary>This session's automatic GP debits of one kind (ShopPart or LedgerPart) for a skill.</summary>
        internal static long GetSessionSpendingPart(ICurrencyWallet? wallet, string skillId, string part) =>
            GetSessionSpending(wallet, PartKey(skillId, part));

        // The "skill|part" keys are made once per skill (the panel reads them every frame; no string is built per read).
        private static readonly Dictionary<(string SkillId, string Part), string> PartKeys = new();

        private static string PartKey(string skillId, string part)
        {
            lock (PartKeys)
            {
                if (!PartKeys.TryGetValue((skillId, part), out var key))
                {
                    key = skillId + part;
                    if (PartKeys.Count < 512) PartKeys[(skillId, part)] = key;
                }
                return key;
            }
        }

        internal static long GetSessionSpending(ICurrencyWallet? wallet, string skillId)
        {
            if (wallet == null || !SessionSpending.TryGetValue(CanonicalWallet(wallet), out var spent)) return 0;
            lock (spent) return spent.GetValueOrDefault(skillId);
        }

        private static void RecordSpending(WalletTransaction __instance, TransactionResult __result)
        {
            if (_scope is not { } scope || __result != TransactionResult.Success) return;
            long total = 0;
            foreach (var (currency, delta) in __instance.TotalCurrency)
            {
                if (currency.LocalId != "GoldPieces" || delta >= 0) continue;
                long debit = delta == long.MinValue ? long.MaxValue : -delta;
                total += Math.Min(debit, long.MaxValue - total);
            }
            if (total == 0) return;

            var wallet = CanonicalWallet(GetWallet(__instance));
            var spending = SessionSpending.GetValue(wallet, _ => new(StringComparer.OrdinalIgnoreCase));
            string? part = _untrackedDepth > 0 ? LedgerPart : _shopDepth > 0 ? ShopPart : null;
            lock (spending)
            {
                void Add(string key)
                {
                    long previous = spending.GetValueOrDefault(key);
                    spending[key] = previous + Math.Min(total, long.MaxValue - previous);
                }
                Add(scope.SkillId);
                if (part != null) Add(PartKey(scope.SkillId, part));
            }
            if (part == LedgerPart)
            {
                lock (LedgerLock)
                {
                    var ledger = AutomationConfigStore.Settings.GoldSpentLedger ??= new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                    long kept = Math.Max(0, ledger.GetValueOrDefault(scope.SkillId));
                    ledger[scope.SkillId] = kept + Math.Min(total, long.MaxValue - kept);
                }
                LedgerDirty = true;
            }
            // every sizeable automatic GP debit is written to mod.log with the skill that paid it.
            if (total >= LoggedSpendThreshold)
            {
                long after = 0;
                foreach (var (currency, _) in __instance.TotalCurrency)
                    if (currency.LocalId == "GoldPieces") { after = wallet.GetQuantity(currency); break; }
                string skill = scope.SkillId.StartsWith("MelvorBase:", StringComparison.Ordinal) ? scope.SkillId["MelvorBase:".Length..] : scope.SkillId;
                Melvor2MultiSkill.ModLogger.Info($"GP spent by automation: {skill} paid {total:N0} GP (GP left {after:N0})");
            }
        }

        /// <summary>Automatic GP debits at or above this are logged one by one.</summary>
        internal const long LoggedSpendThreshold = 10_000;

        internal static long UpgradeReserve(long price)
        {
            long floor = AutomationConfigStore.Settings.ApplyGoldFloorToUpgrades
                ? AutomationConfigStore.Settings.ProtectedGold : 0;
            return price + Math.Min(long.MaxValue - price, floor);
        }

        internal static long AvailableAfterReserve(long balance, long reserve) =>
            Math.Max(0, Math.Max(0, balance) - Math.Max(0, reserve));

        public static string? GetBlockReason(string skillId)
        {
            lock (ReasonLock) return BlockReasons.GetValueOrDefault(skillId);
        }

        internal static void SetBlockReason(string skillId, string? reason)
        {
            lock (ReasonLock)
            {
                if (reason == null) BlockReasons.Remove(skillId);
                else BlockReasons[skillId] = reason;
            }
        }

        internal static void ClearSessionState()
        {
            lock (ReasonLock) BlockReasons.Clear();
            _questGold = _ranchGold = _queuedGold = 0;
            _ranchStarter = false;
        }

        internal static void Install(Harmony harmony)
        {
            ModHealth.TryPatch(harmony, "Per-skill GP budgets",
                AccessTools.Method(typeof(WalletTransaction), nameof(WalletTransaction.Validate)),
                prefix: typeof(AutomationBudget).GetMethod(nameof(ValidateBudget), BindingFlags.NonPublic | BindingFlags.Static),
                targetName: "WalletTransaction.Validate");
            ModHealth.TryPatch(harmony, "Per-skill GP budgets",
                AccessTools.Method(typeof(WalletTransaction), nameof(WalletTransaction.Execute)),
                prefix: typeof(AutomationBudget).GetMethod(nameof(ValidateBudget), BindingFlags.NonPublic | BindingFlags.Static),
                postfix: typeof(AutomationBudget).GetMethod(nameof(RecordSpending), BindingFlags.NonPublic | BindingFlags.Static),
                targetName: "WalletTransaction.Execute");
            var reserveCheck = typeof(AutomationBudget).GetMethod(nameof(ValidateItemReserve), BindingFlags.NonPublic | BindingFlags.Static);
            ModHealth.TryPatch(harmony, "Per-skill GP budgets",
                AccessTools.Method(typeof(InventoryTransaction), nameof(InventoryTransaction.Validate)),
                prefix: reserveCheck, targetName: "InventoryTransaction.Validate");
            ModHealth.TryPatch(harmony, "Per-skill GP budgets",
                AccessTools.Method(typeof(InventoryTransaction), nameof(InventoryTransaction.Execute)),
                prefix: reserveCheck, targetName: "InventoryTransaction.Execute");
            ModHealth.TryPatch(harmony, "Per-skill GP budgets",
                AccessTools.Method(typeof(ActionComponent), nameof(ActionComponent.Tick)),
                prefix: typeof(AutomationBudget).GetMethod(nameof(EnterAction), BindingFlags.NonPublic | BindingFlags.Static),
                finalizer: typeof(AutomationBudget).GetMethod(nameof(LeaveAction), BindingFlags.NonPublic | BindingFlags.Static),
                targetName: "ActionComponent.Tick");
            var keepBait = typeof(SkillAutomationHandlers).GetMethod(nameof(SkillAutomationHandlers.EnsureFishingBaitOnCast), BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            ModHealth.TryPatch(harmony, "Per-skill GP budgets",
                AccessTools.Method(typeof(FishingBaitComponent), "ConsumeSelectedBait"),
                prefix: keepBait, postfix: keepBait, targetName: "FishingBaitComponent.ConsumeSelectedBait");
            ModHealth.TryPatch(harmony, "Per-skill GP budgets",
                AccessTools.Method(typeof(ActiveAgilityCoursePath), nameof(ActiveAgilityCoursePath.Start)),
                prefix: typeof(AutomationBudget).GetMethod(nameof(AllowAgilityLap), BindingFlags.NonPublic | BindingFlags.Static),
                finalizer: typeof(AutomationBudget).GetMethod(nameof(AgilityLapFinalizer), BindingFlags.NonPublic | BindingFlags.Static),
                targetName: "ActiveAgilityCoursePath.Start");
            ModHealth.TryPatch(harmony, "GP spent tracking",
                AccessTools.Method(typeof(GamesByMalcs.Melvor2.Components.Shop.ShopComponent), "ProcessPurchase",
                    new[] { typeof(GamesByMalcs.Melvor2.Entities.Shop.ShopPurchase), typeof(int) }),
                prefix: typeof(AutomationBudget).GetMethod(nameof(ShopPurchasePrefix), BindingFlags.NonPublic | BindingFlags.Static),
                finalizer: typeof(AutomationBudget).GetMethod(nameof(ShopPurchaseFinalizer), BindingFlags.NonPublic | BindingFlags.Static),
                targetName: "ShopComponent.ProcessPurchase");
            ModHealth.TryPatch(harmony, "Per-skill GP budgets",
                AccessTools.Method(typeof(ActiveRanchingEnclosure), "AutoRebuyAnimal"),
                prefix: typeof(AutomationBudget).GetMethod(nameof(AllowNativeRebuy), BindingFlags.NonPublic | BindingFlags.Static),
                targetName: "ActiveRanchingEnclosure.AutoRebuyAnimal");
        }

        private static bool AllowAgilityLap(ActiveAgilityCoursePath __instance, out bool __state)
        {
            __state = false;
            if (_scope?.SkillId == "MelvorBase:Agility" && !AutomationConfigStore.Settings.RunPaidAgilityCourses)
            {
                var fee = __instance.Course.Course.EntryCost;
                if (fee != null && (fee.Items.Count != 0 || fee.Currencies.Count != 0))
                {
                    SetBlockReason(_scope.SkillId, "Paid Agility laps are off");
                    __instance.Component.QueueOrTryStop();
                    return false;
                }
            }
            // a lap's entry fee is not recorded by the game; count it in the mod's ledger.
            _untrackedDepth++;
            __state = true;
            return true;
        }

        private static bool AllowNativeRebuy() =>
            !AutomationConfigStore.AutomationRunning || !AutomationConfigStore.CanAutomate("MelvorBase:Ranching");

        private static bool ValidateBudget(WalletTransaction __instance, ref TransactionResult __result)
        {
            if (_scope is not { } scope) return true;
            foreach (var (currency, delta) in __instance.TotalCurrency)
            {
                if (currency.LocalId != "GoldPieces" || delta >= 0) continue;
                long remaining = scope.BypassGoldReservesForNeededItems
                    ? AvailableNeededItemPurchase(scope.SkillId, GetWallet(__instance).GetQuantity(currency))
                    : Available(scope.SkillId, GetWallet(__instance).GetQuantity(currency),
                        scope.BypassFocusReserve ? 0 : scope.UpgradeReserve, scope.ProgressionPurchase, scope.SkillUpgrade);
                if (delta >= -remaining)
                {
                    SetBlockReason(scope.SkillId, null);
                    continue;
                }
                SetBlockReason(scope.SkillId, ModVersion.ReducedSafeMode
                    ? "Safe mode (new game build): GP spending disabled"
                    : scope.SkillId == "MelvorBase:Ranching" && AutomationConfigStore.Settings.Ranching?.AllowGold == false
                    ? "Ranching GP spending is off" : $"Only {remaining:N0} GP is unreserved");
                __result = TransactionResult.CantAfford;
                return false;
            }
            return true;
        }

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_Inventory")]
        private static extern IInventory GetInventory(InventoryTransaction transaction);

        private static bool ValidateItemReserve(InventoryTransaction __instance, ref TransactionResult __result)
        {
            if (_scope is not { } scope || __instance.Removals.Count == 0 || scope.SkillId == "MelvorBase:Quests" && scope.ProgressionPurchase) return true;
            var inventory = GetInventory(__instance);
            var table = scope.ProgressionPurchase ? QuestReserves : BankReserves;
            table.TryGetValue(inventory, out var reserved);
            bool protectRanch = scope.ProgressionPurchase && !CanUseRanchReserveForProgression(scope.SkillId);
            RanchReserves.TryGetValue(inventory, out var ranchPriority);
            IReadOnlyDictionary<Item, int>? upcoming = null;
            if (!scope.AllowUpcomingSpend && !scope.ProgressionPurchase)
                UpcomingReserves.TryGetValue(inventory, out upcoming);
            AdditionalReserves.TryGetValue(inventory, out var additional);
            if ((reserved == null || reserved.Count == 0)
                && (additional == null || scope.ProgressionPurchase)
                && (upcoming == null || upcoming.Count == 0)
                && (!protectRanch || ranchPriority == null || ranchPriority.Count == 0)) return true;
            int keep = AutomationConfigStore.Settings.KeepOneInBank ? 1 : 0;
            foreach (var sameItem in __instance.Removals.GroupBy(cost => cost.Item))
            {
                long quantity = reserved?.GetValueOrDefault(sameItem.Key) ?? 0;
                if (upcoming != null) quantity += upcoming.GetValueOrDefault(sameItem.Key);
                if (protectRanch) quantity += ranchPriority?.GetValueOrDefault(sameItem.Key) ?? 0;
                if (!scope.ProgressionPurchase && additional != null)
                    quantity += additional(scope.SkillId, sameItem.Key, scope.GearProject);
                if (scope.SkillId == "MelvorBase:Ranching" && !scope.ProgressionPurchase
                    && RanchReserves.TryGetValue(inventory, out var ranch))
                    quantity = Math.Max(0, quantity - ranch.GetValueOrDefault(sameItem.Key));
                if (quantity == 0) continue;
                if ((long)inventory.GetQuantity(sameItem.Key) - sameItem.Sum(cost => (long)cost.Quantity) >= (long)quantity + keep) continue;
                string owner = RanchReserves.TryGetValue(inventory, out var ranchHold) && ranchHold.ContainsKey(sameItem.Key)
                    ? "Ranching" : "focus or quest";
                SetBlockReason(scope.SkillId, $"Reserved for {owner}: {sameItem.Key.DisplayName?.Singular ?? sameItem.Key.LocalId}");
                __result = TransactionResult.CantAfford;
                return false;
            }
            return true;
        }

        // these hooks share ActionComponent.Tick with "Measured action GP". Harmony's __state on two patch classes of
        // one method was rejected on some launches (type mismatch), turning a feature off, so each hook keeps its own
        // per-thread stack instead. The finalizer always runs (even if the action or a prefix throws), so pushes and pops
        // stay balanced, including nested ticks.
        [ThreadStatic] private static List<Scope?>? _actionScopes;

        private static void EnterAction(ActionComponent __instance)
        {
            var scopes = _actionScopes ??= new List<Scope?>();
            scopes.Add(null);
            int slot = scopes.Count - 1;
            if (!__instance.IsStarted || _scope != null || !AutomationConfigStore.AutomationRunning) return;
            Owners.TryGetValue(__instance, out var owner);
            string? id = owner?.SkillId ?? __instance.Entity?.Id;
            if (id == null || (!AutomationConfigStore.CanAutomate(id) && !(owner != null && AutomationConfigStore.CanHelp(id)))) return;
            bool allowRecipe = owner?.AllowRecipeSpend == true;
            Item? gearProject = owner?.GearProject;
            if (owner?.AuthorizedRecipe != null)
            {
                object? activeRecipe = __instance.GetType().GetProperty("CreatingRecipe")?.GetValue(__instance);
                if (activeRecipe != null && !ReferenceEquals(activeRecipe, owner.AuthorizedRecipe))
                {
                    allowRecipe = false;
                    gearProject = null;
                }
            }
            scopes[slot] = new Scope(id, owner?.UpgradeReserve ?? 0, progression: false, skillUpgrade: false, allowRecipeSpend: allowRecipe)
            {
                GearProject = gearProject,
                AuthorizedRecipe = owner?.AuthorizedRecipe
            };
        }

        private static Exception? LeaveAction(Exception? __exception)
        {
            if (_actionScopes is { Count: > 0 } scopes)
            {
                var scope = scopes[scopes.Count - 1];
                scopes.RemoveAt(scopes.Count - 1);
                scope?.Dispose();
            }
            return __exception;
        }
    }
}
