param([string]$ProjectRoot = '.')
. (Join-Path $PSScriptRoot 'SourceText.ps1')
$ErrorActionPreference = 'Stop'
function Read-Section($source, $start, $end) {
    $a = $source.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing test source $start" }
    $b = $source.IndexOf($end, $a + $start.Length, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing test boundary $end" }
    $source.Substring($a, $b - $a)
}
$performance = Get-Content -Raw -LiteralPath (Join-Path $ProjectRoot 'src/CombatPerformance.cs')
$combat = Get-Content -Raw -LiteralPath (Join-Path $ProjectRoot 'src/CombatFocusAutomation.cs')
$focus = Get-SourceText $ProjectRoot 'SkillFocusAndGear'
$timing = Read-Section $performance '    internal readonly record struct CombatEstimate' '    internal readonly record struct CombatProgressSample'
$bones = Read-Section $combat '        private static void BuryForPrayerBuffer(' '        public static void ManageCombatPrayersAndBones('
$selectedStance = Read-Section $combat '        internal static bool TrainsSelectedSkill(' '        private static AttackStance? ChooseStance('
$stance = ($selectedStance + (Read-Section $combat '        public static bool MatchesCombatStance(' '        public static string? GetGoalLoadoutIssue(')).Replace('ExperienceComponent?', 'SkillExperience?')
$prayers = Read-Section $combat '        public static void ManageCombatPrayersAndBones(' '        public static void ManageMagicSpellsAndImbuements('
$roles = Read-Section $focus '        public static bool CanAssignCombatHelper(' '        public static bool HasReachableNonCombatSupply('
$priority = (Read-Section $focus '        private static void BuildPlanCore(' '        private static (bool Pending, bool Runnable) InspectPassiveExpansion(').Replace('GameEntity?', 'Entity?')
$policy = Get-Content -Raw -LiteralPath (Join-Path $ProjectRoot 'src/AutomationPolicy.cs')
$orders = Read-Section $policy '    internal enum FocusOrder' '    internal sealed class SkillControls'
$fixture = @'
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

{TIMING}
{ORDERS}

internal record Currency(string LocalId);
internal sealed record CurrencyAmount(Currency Currency, long Quantity);
internal sealed class BuryCapability(Currency currency)
{
    public CurrencyAmount CurrencyGain = new(currency, 4);
}
internal sealed class Capabilities(BuryCapability? bury)
{
    public bool TryGet<T>(out T value) where T : class
    {
        value = (bury as T)!;
        return value != null;
    }
}
internal sealed class Item(Currency? currency = null)
{
    public Capabilities Capabilities = new(currency != null ? new BuryCapability(currency) : null);
    public Display? DisplayName = null;
    public string LocalId = "Item";
}
internal sealed class Stack(Item item, int qty, bool locked = false)
{
    public Item Item = item;
    public int Quantity = qty;
    public bool IsLocked = locked;
}
internal sealed class Inventory { public List<Stack> Stacks = new(); }
internal sealed class Stat { public int Value = 4; }
internal sealed class BuryStats
{
    public static int Released;
    public Stat RewardPerBury = new();
    public void Destroy() => Released++;
}
internal sealed class Burying(AutoContext ctx)
{
    public static int Created;
    public BuryStats? GetItemStats(Item item)
    {
        Created++;
        return new();
    }
    public void BuryItem(Item item, BuryStats stats, int qty)
    {
        if (!item.Capabilities.TryGet<BuryCapability>(out var capability)) throw new InvalidOperationException();
        var stack = ctx.Bank.Inventory.Stacks.First(s => s.Item == item);
        if (qty > stack.Quantity) throw new InvalidOperationException();
        stack.Quantity -= qty;
        ctx.Amounts[capability.CurrencyGain.Currency] = ctx.GetCurrencyCount(capability.CurrencyGain.Currency) + qty * stats.RewardPerBury.Value;
        ctx.Buried += qty;
    }
}
internal sealed class Bank(AutoContext ctx)
{
    public Inventory Inventory = new();
    public Burying ItemBurying = new(ctx);
}
internal sealed class AutoContext
{
    public Bank Bank;
    public Cache Cache = new();
    public bool KeepOneInBank = true;
    public bool AutoPrepare = true;
    public bool ReadOnly;
    public int Buried;
    public ShopFixture Shop = new();
    public Dictionary<Currency, long> Amounts = new();
    public AutoContext() => Bank = new(this);
    public long GetCurrencyCount(Currency currency) => Amounts.GetValueOrDefault(currency);
    public bool IsBankItemLocked(Item item) => Bank.Inventory.Stacks.Any(s => s.Item == item && s.IsLocked);
    public int GetItemCount(Item item) => Bank.Inventory.Stacks.Where(stack => stack.Item == item).Sum(stack => stack.Quantity);
    public int GetSpendableItemCount(Item item) => Math.Max(0, GetUsableItemCount(item) - Cache.ReservedFocusItems.GetValueOrDefault(item));
    public int GetUsableItemCount(Item item) => Math.Max(0, GetItemCount(item) - (KeepOneInBank ? 1 : 0));
    public bool CanAfford(Ingredients? costs) => costs == null;
    public bool TryOpenMasteryBatch(ItemsOpenedTrigger trigger) => false;
    public bool IsEntityUnlocked(Entity entity) => entity.Unlocked;
    public static bool AreMet(bool available) => available;

}
internal sealed class Cache
{
    public Currency? StockedPrayerFuel;
    public HashSet<Item> ProtectedGearItems = new();
    public Dictionary<Item, int> StaticUpgradeMaxQty = new();
    public Dictionary<Item,int> ReservedFocusItems = new();
    public Dictionary<Item,int> OpenableStockToHold = new();
    public Dictionary<Item,int> FocusOwnTargets = new();
    public Dictionary<Item,int> FocusOwnPriorityTargets = new();
    public Dictionary<Item,int> FocusOwnUpcomingTargets = new();
    public string? FocusOwnSkillId;
    public int LastOpenableBankSig;
    public HashSet<Item> StaticRecipeInputItems = new();
    public HashSet<Item> StaticShopInputItems = new();
    public Dictionary<string, Entity> SkillById = new();
    public Entity? Firemaking = null;
    public ActiveMasteryGuildTask? SelectedFocusTask;
    public string? FocusWaitingSkillId;
    public FocusWork? CurrentFocusWork;
    public long PlannedUpgradeGold;
    public List<object> BlockedFocusUpgrades = new();
}
internal sealed class Display
{
    public string Text = "Item";
    public string Singular = "Item";
}
internal sealed class Entity(string id)
{
    public string Id = id;
    public string LocalId = id;
    public Display? DisplayName = null;
    public bool Unlocked = true;
}
internal sealed class ShopFixture { public object? Shop = new(); }
internal sealed class SkillExperience { public Entity Entity = new("Defence"); }
internal sealed class CombatStyle(bool spells) { public bool UsesSpells = spells; }
internal sealed record Gain(SkillExperience Component);
internal sealed class AttackStance(CombatStyle style, params Gain[] gains)
{
    public CombatStyle CombatStyle = style;
    public Gain[] ExperienceGain = gains;
    public string Id = Guid.NewGuid().ToString();
}
internal sealed class CombatTargetProfile
{
    public AttackStance? DesiredStance;
    public CombatStyle? DesiredStyle;
    public SkillExperience? DesiredExpComp;
    public string FocusLocalId = "Defence";
    public CombatGoalSpec? GoalSpec;
}
internal sealed class CombatGoalSpec
{
    public object? RequiredSpell;
    public object? RequiredSpellBook;
    public object? RequiredImbuement;
    public Prayer? RequiredPrayer;
    public int MinTotalPrayerCost;
    public Currency? PrayerCurrency;
    public bool NeedPrayerSpend;
    public Item? RequiredItem;
}
internal sealed record Prayer(string LocalId, CurrencyAmount Cost);
internal sealed record PrayerSlot(string LocalId);
internal sealed class ActivePrayer(Prayer data, string slotType, int benefit)
{
    public Prayer Data = data;
    public bool UnlockRequirements = true;
    public string FitsInSlot = slotType;
    public int Bonuses = benefit;
    public PrayerStats Stats = new(data.Cost);
}
internal sealed record PrayerCost(CurrencyAmount Value);
internal sealed class PrayerStats(CurrencyAmount cost) { public PrayerCost Cost = new(cost); }
internal sealed record ItemsOpenedTrigger(Item Item, int? MinCount = null, int? MaxCount = null);
internal sealed class ActivePrayerSlot(PrayerSlot data, string type)
{
    public PrayerSlot Data = data;
    public string FitsType = type;
    public bool UnlockRequirements = true;
    public ActivePrayer? Selected;
    public void DeselectPrayer() => Selected = null;
}
internal sealed class PrayerComponent(Currency currency)
{
    public List<Currency>? CostCurrencies = new() { currency };
    public Dictionary<string, ActivePrayer> ActivePrayers = new();
    public Dictionary<string, ActivePrayerSlot> ActiveSlots = new();
    public void SelectPrayerInSlot(Prayer p, PrayerSlot s)
        => ActiveSlots[s.LocalId].Selected = ActivePrayers[p.LocalId];
}
internal sealed class CombatEntity { public PrayerComponent? Prayer; }
internal static class CombatFocusAutomation
{
    private static readonly ConditionalWeakTable<ActivePrayerSlot, ActivePrayer> ManagedPrayers = new();
    public static HashSet<string> CombatIdsSet = new(StringComparer.OrdinalIgnoreCase) { "Defence", "Prayer" };
    public static List<string> Order = new();
    public static bool HasPrep = true;
    public static void CollectCombatFocusDemands(AutoContext ctx, Entity entity, bool prayerEnabled,
        Action<Item, int> request, Action<FireRecipe, Currency, int> prayerRecipe,
        bool includeSupport = true, bool includeUpgrades = true, bool applyUpgrades = true)
    {
        if (includeSupport) Order.Add("prepare");
        if (HasPrep && includeUpgrades) request(new Item(), 1);
    }

    public static bool NeedsPrayer(CombatGoalSpec? goal)
        => goal?.RequiredPrayer != null || goal?.MinTotalPrayerCost > 0 || goal?.NeedPrayerSpend == true;
    public static Currency? GetPrayerCurrency(CombatEntity combat, CombatGoalSpec? goal)
        => goal?.RequiredPrayer?.Cost.Currency ?? goal?.PrayerCurrency
            ?? combat.Prayer?.CostCurrencies?.FirstOrDefault(currency => currency.LocalId == "PrayerPoints")
            ?? combat.Prayer?.CostCurrencies?.FirstOrDefault();
    public static int PrayerBuffer(CombatGoalSpec? goal) => 120;
    private static int ScoreCombatModifiers(int bonus, CombatTargetProfile profile) => bonus;
    public static void Bury(AutoContext ctx, Currency currency, int target, Item? reserved = null)
        => BuryForPrayerBuffer(ctx, currency, target, reserved);

    {BONES}
    internal static List<string> TestAllowedStances = new();
    internal static IReadOnlyList<string> AllowedStanceIds(string skill) => TestAllowedStances;
    internal static double StanceXp(AttackStance stance, string skill) => stance.ExperienceGain.Count(g => g.Component.Entity.LocalId == skill);
    {STANCE}
    {PRAYERS}
}
internal sealed class Ingredients { public List<(Item Item, int Quantity)> Items = new(); }
internal sealed class FireData { public string Id = "Blessed"; public Display? DisplayName; public Ingredients? Ingredients; public CurrencyAmount? CurrencyReward; }
internal sealed class FireRecipe { public FireData Recipe = new(); }
internal sealed record FocusSupplyRequest
{
    public string ForSkillName = "";
    public Item? TargetItem;
    public Currency? TargetCurrency;
    public int TargetQuantity;
    public string? PreferredRecipeId;
    public string Objective = "";
    public string ActionName = "";
    public bool Ready = true;
}
internal sealed class FixtureSettings { public FocusOrder FocusOrder = FocusOrder.PreferUpgrades; public bool BuryBonesForPrayer = true; public bool MaintainCombatPrayers = true; }
internal static class AutomationConfigStore
{
    public static FixtureSettings Settings = new();
    public static bool HasManualTarget(string _) => false;
    public static bool AutoBuryAllowed(Item _) => true;
}
internal static class AutomationBudget
{
    private sealed class Scope : IDisposable { public void Dispose() {} }
    public static IDisposable Enter(string _, long limit) => new Scope();
}
internal sealed class ActiveMasteryGuildTask { public bool TriggerGoalMet; public FixtureTask Task = new(); }
internal sealed class FixtureTask { public ItemsOpenedTrigger? TriggerGoal; }
internal sealed record ShopFocusPlan(long GoldCost, bool CanProgress);
internal sealed class ShopPurchase { }
internal static class FocusSupplyPlanner
{
    public static HashSet<string> CombatIds = CombatFocusAutomation.CombatIdsSet;
    public static Func<string,bool>? _currentCanAssignSkill;
    {ROLES}
    {PRIORITY}
    public static void Plan(AutoContext ctx, string? focus, bool shop, bool enabled, bool gear = true)
        => BuildPlanCore(ctx, focus, shop, _ => enabled, enabled ? ctx.Cache.SkillById.GetValueOrDefault(focus ?? "") : null,
            enabled && gear && ctx.AutoPrepare, out _, new(), out _, out _);
    private static void PlanCombatSupplies(AutoContext ctx, Entity skill, bool prayer,
        Dictionary<string, FocusSupplyRequest> overrides, bool includeSupport, bool includeGear)
        => CombatFocusAutomation.CollectCombatFocusDemands(ctx, skill, prayer,
            (item, qty) => overrides.TryAdd("Smithing", new FocusSupplyRequest { TargetItem = item }),
            (_, _, _) => {}, includeSupport, includeGear);
    private static ShopFocusPlan FindShopUpgrade(AutoContext c, Entity? e, Func<string,bool> enabled) => new(120, true);
    private static List<ShopFocusPlan> FindShopUpgradeCandidates(AutoContext c, Entity? e, Func<string,bool> enabled, List<ShopPurchase>? unreachable = null)
        => new() { FindShopUpgrade(c, e, enabled) };
    private static void RecordBlockedFocusUpgrades(AutoContext c, Entity skill, List<ShopPurchase> purchases) { }
    private static string PlanShopUpgrade(AutoContext ctx, ShopFocusPlan plan, Dictionary<string,FocusSupplyRequest> overrides,
        out long gp, out string target, bool allowHelpers = true)
    {
        CombatFocusAutomation.Order.Add("shop");
        gp = 0;
        target = "";
        return "";
    }
    private static void ResolveLockedSkillFocus(AutoContext ctx, Entity e, Dictionary<string, FocusSupplyRequest> overrides,
        HashSet<string> visited, out List<string> requirements) => requirements = new();
    private static void ResolveMasteryCategoryUnlocks(AutoContext ctx, Entity e, Dictionary<string, FocusSupplyRequest> overrides) { }
    private static void ResolveItemSupply(AutoContext ctx, string id, string name, Item item, int qty, HashSet<Item> visited,
        Dictionary<string,FocusSupplyRequest> overrides, int depth, bool skipCombatSources = false, string objective = "", bool openAsBatch = false)
        => overrides.TryAdd("Smithing", new FocusSupplyRequest { TargetItem = item });
    private static bool ResolveItemSupplyCore(AutoContext ctx, string id, string name, Item item, int qty, HashSet<Item> visited,
        Dictionary<string,FocusSupplyRequest> overrides, int depth, bool skipCombatSources = false, string objective = "", bool openAsBatch = false,
        HashSet<string>? reservedSkills = null, IReadOnlyCollection<Item>? consumerItems = null)
    {
        ResolveItemSupply(ctx, id, name, item, qty, visited, overrides, depth, skipCombatSources, objective, openAsBatch);
        return true;
    }
    private static List<(Item Item,int TargetQty)> CollectFocusDemands(AutoContext ctx, Entity entity,
        out ActiveMasteryGuildTask? chosen, out bool pending) { chosen = null; pending = false; return new(); }
    private static List<(Item Item,int TargetQty)> CollectFocusDemands(AutoContext ctx, Entity entity,
        out ActiveMasteryGuildTask? chosen, out bool pending, out Dictionary<Item, List<Item>>? consumers) { chosen = null; pending = false; consumers = null; return new(); }
    private static (bool,bool) InspectPassiveExpansion(AutoContext ctx, Entity skill) => (false,false);
    private static string TaskObjective(ActiveMasteryGuildTask task) => "Goal";
    private static bool HasProducer(AutoContext ctx, string id, Item item, bool nonCombatOnly) => true;

}
public static class CombatPlanningChecks
{
    private static int Count, Failures;
    private static void Check(string name, bool result)
    {
        Count++;
        if (!result) Failures++;
        Console.WriteLine((result ? "PASS " : "FAIL ") + name);
    }
    public static int Run()
    {
        var treant = CombatTiming.Estimate(1, 9, 0.58, 2.7, 250, 0, 55, 2);
        var easier = CombatTiming.Estimate(1, 9, 0.8, 2.7, 24, 0, 0, 2);
        var betterWeapon = CombatTiming.Estimate(20, 115, 0.76, 2.3, 250, 0, 55, 2);
        Check("Treant's armour explains a forecast exceeding 15 minutes", treant.Seconds > 900 && treant.MaxDamage == 1);
        Check("Small enemy earns more damage-based XP per minute", easier.Rate(24) > treant.Rate(250));
        Check("Slow target is excluded from routine training", !CombatTiming.IsWorthStarting(treant.Seconds, false));
        Check("Objective also defers an hour-long fight", !CombatTiming.IsWorthStarting(3600, true));
        Check("Actual damage upgrade can make an armoured target viable", CombatTiming.IsWorthStarting(betterWeapon.Seconds, false));
        Check("Explicit time limit is enforced for timed mastery", !CombatTiming.IsWorthStarting(25, true, 20));
        Check("Sufficient time is allowed for a deliberate objective", CombatTiming.IsWorthStarting(120, true) && !CombatTiming.IsWorthStarting(120,false));
        Check("Ward increases expected time", CombatTiming.Estimate(1,9,.8,2.7,24,30,0,2).Seconds > easier.Seconds);
        Check("Target that out-heals damage cannot start", !double.IsFinite(CombatTiming.Estimate(1,9,.2,2.7,24,0,0,2,1,1).Seconds));
        Check("Accuracy uses the correct formula above and below evasion", CombatTiming.HitChance(50,100) == .25 && CombatTiming.HitChance(100,50) == .75);
        Check("Missing all attacks cannot produce a positive rate", CombatTiming.Estimate(1,9,0,2.7,24,0,0,2).Rate(20) == 0);
        Check("A few unfortunate attack rolls cannot interrupt the fight", !CombatTiming.ShouldRecover(10,250,250,1200));
        Check("Observed progress and a slow forecast trigger recovery", CombatTiming.ShouldRecover(45,250,242,1200));
        Check("A small amount of missing HP is allowed to finish", !CombatTiming.ShouldRecover(80,250,6,15));
        Check("A full minute without damage triggers recovery", CombatTiming.ShouldRecover(60,250,250,double.PositiveInfinity));
        Check("Good outlook prevents abort on a temporary poor sample", !CombatTiming.ShouldRecover(60,250,246,100));
        Check("An accepted slow fight is not abandoned while it keeps its pace", !CombatTiming.ShouldRecover(120,600,590,4900,4920));
        Check("An accepted slow fight is abandoned when it runs far beyond its estimate", CombatTiming.ShouldRecover(120,600,599,72000,4920));
        Check("An accepted slow fight tolerates a minute without a hit", !CombatTiming.ShouldRecover(90,600,600,double.PositiveInfinity,4920));
        Check("An accepted slow fight still stops after five minutes without damage", CombatTiming.ShouldRecover(300,600,600,double.PositiveInfinity,4920));
        Check("A slow target with effective damage trains instead of idling", CombatTiming.CanTrainSlowly(4920,3,0,0));
        Check("A target with no effective damage is never accepted", !CombatTiming.CanTrainSlowly(double.PositiveInfinity,0,0,0));
        Check("A goal's own kill-time limit is never relaxed", !CombatTiming.CanTrainSlowly(400,3,0,120));
        Check("A goal's minimum hit is never relaxed", !CombatTiming.CanTrainSlowly(400,3,10,0));

        var exp = new SkillExperience();
        var melee = new CombatStyle(false);
        var spell = new CombatStyle(true);
        var block = new AttackStance(melee, new Gain(exp));
        var away = new AttackStance(melee);
        var shared = new AttackStance(melee, new Gain(exp), new Gain(new SkillExperience { Entity = new Entity("Attack") }));
        var magic = new AttackStance(spell, new Gain(exp));
        var profile = new CombatTargetProfile { DesiredExpComp = exp };
        Check("Training uses an experience-awarding stance", CombatFocusAutomation.MatchesCombatStance(block,profile)
            && !CombatFocusAutomation.MatchesCombatStance(away,profile));
        Check("Shared Attack XP is rejected for a different primary skill", !CombatFocusAutomation.MatchesCombatStance(shared,profile));
        CombatFocusAutomation.TestAllowedStances.Add(shared.Id);
        Check("Allowlisted shared stance may train the single primary skill", CombatFocusAutomation.MatchesCombatStance(shared,profile));
        Check("Explicit stance choice never accepts another unselected stance", !CombatFocusAutomation.MatchesCombatStance(block,profile));
        CombatFocusAutomation.TestAllowedStances.Add(away.Id);
        Check("Selected stance must still award primary XP", !CombatFocusAutomation.MatchesCombatStance(away,profile));
        CombatFocusAutomation.TestAllowedStances.Clear();
        profile.DesiredStyle = melee;
        Check("A style-matching stance still has to train the chosen skill",
            !CombatFocusAutomation.MatchesCombatStance(away,profile) && CombatFocusAutomation.MatchesCombatStance(block,profile));
        profile.DesiredStance = block;
        Check("An exact compatible mastery stance takes precedence", CombatFocusAutomation.MatchesCombatStance(block,profile)
            && !CombatFocusAutomation.MatchesCombatStance(away,profile));
        profile.DesiredStance = null;
        profile.DesiredStyle = null;
        profile.GoalSpec = new() { RequiredSpell = new object() };
        Check("A spell objective cannot use a melee stance", !CombatFocusAutomation.MatchesCombatStance(block,profile)
            && CombatFocusAutomation.MatchesCombatStance(magic,profile));

        var ctx = new AutoContext();
        var points = new Currency("PrayerPoints");
        var other = new Currency("Marks");
        var locked = new Item(points);
        var taskBones = new Item(points);
        var recipeBones = new Item(points);
        var goodBones = new Item(points);
        var wrong = new Item(other);
        var equipped = new Item(points);
        ctx.Bank.Inventory.Stacks.AddRange(new[] {
            new Stack(locked, 100, true), new Stack(taskBones, 10), new Stack(recipeBones, 12),
            new Stack(wrong, 100), new Stack(equipped, 100), new Stack(goodBones, 100)
        });
        ctx.Cache.ProtectedGearItems.Add(equipped);
        ctx.Cache.ReservedFocusItems.Add(recipeBones,9);
        CombatFocusAutomation.Bury(ctx, points, 120, taskBones);
        Check("Prayer conversion stops when buffer is filled", ctx.GetCurrencyCount(points) == 120 && ctx.Buried == 30);
        Check("Bank locks and other currencies are honored", ctx.GetItemCount(locked) == 100 && ctx.GetItemCount(wrong) == 100);
        Check("Required and protected gear survive prayer conversion", ctx.GetItemCount(taskBones) == 10 && ctx.GetItemCount(equipped) == 100);
        Check("Selected recipe inputs keep their reserve plus Keep 1", ctx.GetItemCount(recipeBones) == 10);
        ctx = new AutoContext();
        ctx.Bank.Inventory.Stacks.Add(new Stack(goodBones, 1));
        int requests = Burying.Created;
        CombatFocusAutomation.Bury(ctx, points, 120);
        Check("Keep 1 preserves the final bone", ctx.Buried == 0);
        Check("Kept-only stock creates no native burial stats", Burying.Created == requests);
        ctx.Bank.Inventory.Stacks[0].Quantity = 1000;
        CombatFocusAutomation.Bury(ctx,points,5000);
        Check("Large prayer buffers cannot cause an unbounded burial batch", ctx.Buried == 200);
        Check("Each temporary native burial stats object is released", Burying.Created == BuryStats.Released);
        ctx.ReadOnly = true;
        CombatFocusAutomation.Bury(ctx, points, 5000);
        Check("A read-only prayer plan spends no bones", ctx.Buried == 200 && Burying.Created == BuryStats.Released);

        ctx = new AutoContext();
        var combat = new CombatEntity { Prayer = new(points) };
        var prayers = combat.Prayer;
        var a = new ActivePrayerSlot(new("A"),"Basic");
        var b = new ActivePrayerSlot(new("B"),"Basic");
        prayers.ActiveSlots.Add(a.Data.LocalId,a);
        prayers.ActiveSlots.Add(b.Data.LocalId,b);
        var exact = new ActivePrayer(new("Exact",new(points,4)),"Basic",20);
        var strong = new ActivePrayer(new("Strong",new(points,12)),"Basic",200);
        prayers.ActivePrayers.Add(exact.Data.LocalId,exact);
        prayers.ActivePrayers.Add(strong.Data.LocalId,strong);
        ctx.Amounts[points] = 100;
        CombatFocusAutomation.ManageCombatPrayersAndBones(ctx,combat,new CombatTargetProfile(),true);
        Check("Optional prayers share the available next-turn points", a.Selected == strong && b.Selected == exact);
        profile = new() { GoalSpec = new() { RequiredPrayer = exact.Data, MinTotalPrayerCost = 16, PrayerCurrency = points } };
        ctx.Amounts[points] = 16;
        CombatFocusAutomation.ManageCombatPrayersAndBones(ctx,combat,profile,false);
        Check("Required prayer stays in its selected slot and meets the minimum combined cost", a.Selected == strong && b.Selected == exact);
        CombatFocusAutomation.ManageCombatPrayersAndBones(ctx,combat,new CombatTargetProfile(),false);
        Check("Turning off prayer automation releases optional prayers", a.Selected == null && b.Selected == null);
        prayers.CostCurrencies!.Insert(0, other);
        ctx.Bank.Inventory.Stacks.Add(new Stack(goodBones, 500));
        ctx.Amounts[points] = 0;
        CombatFocusAutomation.RefillStandardPrayer(ctx, combat, null);
        Check("idle refill prioritizes the Prayer Points currency", ctx.GetCurrencyCount(points) == 120 && ctx.GetCurrencyCount(other) == 0);
        ctx.Amounts[points] = 1;
        AutomationConfigStore.Settings.BuryBonesForPrayer = false;
        CombatFocusAutomation.RefillStandardPrayer(ctx, combat, null);
        Check("the independent burial toggle prevents refill", ctx.GetCurrencyCount(points) == 1);
        a.Selected = exact;
        CombatFocusAutomation.ManageCombatPrayersAndBones(ctx, combat, new CombatTargetProfile(), false);
        Check("a manual prayer remains selected below its cost", a.Selected == exact);
        a.Selected = null;
        exact.Stats.Cost = new(new(points, 1));
        CombatFocusAutomation.ManageCombatPrayersAndBones(ctx, combat, new CombatTargetProfile(), true);
        Check("low points can fund a prayer after its effective cost drops", a.Selected == exact && b.Selected == null);
        AutomationConfigStore.Settings.BuryBonesForPrayer = true;


        ctx.Cache.SkillById["Defence"] = new("Defence");
        ctx.Cache.SkillById["Smithing"] = new("Smithing");
        ctx.Cache.SkillById["Herblore"] = new("Herblore") { Unlocked = false };
        ctx.Cache.SkillById["Fletching"] = new("Fletching");
        FocusSupplyPlanner._currentCanAssignSkill = id => id != "Fletching";
        Check("Only enabled unlocked non-combat helpers are eligible", FocusSupplyPlanner.CanAssignCombatHelper(ctx,"Smithing")
            && !FocusSupplyPlanner.CanAssignCombatHelper(ctx,"Defence")
            && !FocusSupplyPlanner.CanAssignCombatHelper(ctx,"Herblore")
            && !FocusSupplyPlanner.CanAssignCombatHelper(ctx,"Fletching"));
        CombatFocusAutomation.Order.Clear();
        FocusSupplyPlanner.Plan(ctx,"Defence",true,true);
        Check("Combat preparation takes the helper before optional shop upgrades",
            CombatFocusAutomation.Order.SequenceEqual(new[] {"prepare"}));
        CombatFocusAutomation.Order.Clear();
        FocusSupplyPlanner.Plan(ctx,"Defence",true,true,gear:false);
        Check("Gear off allows essential combat support while leaving optional upgrades to the Focus order",
            CombatFocusAutomation.Order.SequenceEqual(new[] {"prepare","shop"}));
        CombatFocusAutomation.Order.Clear();
        CombatFocusAutomation.HasPrep = false;
        FocusSupplyPlanner.Plan(ctx,"Defence",true,true);
        Check("Optional shop work resumes when no prep helper is needed",
            CombatFocusAutomation.Order.SequenceEqual(new[] {"prepare","shop"}));
        CombatFocusAutomation.Order.Clear();
        FocusSupplyPlanner.Plan(ctx,"Defence",true,false);
        Check("Disabled combat focus does not take helper slots", CombatFocusAutomation.Order.SequenceEqual(new[] {"shop"}));
        CombatFocusAutomation.Order.Clear();
        ctx.AutoPrepare = false;
        FocusSupplyPlanner.Plan(ctx,"Defence",true,true);
        Check("AutoPrepare off disables supply preparation and gear projects", CombatFocusAutomation.Order.SequenceEqual(new[] {"shop"}));
        Console.WriteLine($"TOTAL {Count-Failures}/{Count} passed");
        return Failures;
    }
}
'@
$fixture = $fixture.Replace('{TIMING}', $timing).Replace('{BONES}', $bones).Replace('{STANCE}', $stance).Replace('{PRAYERS}', $prayers).Replace('{ROLES}', $roles).Replace('{PRIORITY}', $priority).Replace('{ORDERS}', $orders)
Add-Type -TypeDefinition $fixture -IgnoreWarnings
exit [CombatPlanningChecks]::Run()
