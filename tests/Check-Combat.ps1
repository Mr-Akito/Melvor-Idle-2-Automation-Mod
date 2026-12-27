param([Parameter(Mandatory)][string]$ProjectRoot)
. (Join-Path $PSScriptRoot 'SourceText.ps1')
$ErrorActionPreference = 'Stop'

$handlers = Get-SourceText $ProjectRoot 'SkillAutomationHandlers'
$cacheSource = Get-SourceText $ProjectRoot 'SkillFocusAndGear'
$start = $handlers.IndexOf('        private static string? GetCombatSupplyIssue(')
if ($start -lt 0) {
    $start = $handlers.IndexOf('        public static string HandleCombat(')
}
$end = $handlers.IndexOf('            // Inspect player capabilities BEFORE', $start)
if ($start -lt 0 -or $end -lt 0) {
    throw 'Could not locate the combat dispatch and sustain path.'
}
$dispatch = $handlers.Substring($start, $end - $start)
$eventStart = $cacheSource.IndexOf('            if (Combat is not { } combat) return;')
$bindings = '        }'
if ($eventStart -ge 0) {
    $eventEnd = $cacheSource.IndexOf('        public static StaticGameCache Get(Game game)', $eventStart)
    if ($eventEnd -lt 0) {
        throw 'Could not locate the end of the encounter tracking methods.'
    }
    $bindings = $cacheSource.Substring($eventStart, $eventEnd - $eventStart)
}

$fixture = @'
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

internal enum CombatActionState { Idle, Spawning, Fighting }
internal class BaseCombatArea
{
    public string LocalId = "TrainingField";
    public Display? DisplayName = null;
}
internal sealed class CombatArea : BaseCombatArea { }
internal sealed class Dungeon : BaseCombatArea { }
internal sealed class ActiveCombatArea(BaseCombatArea area)
{
    public BaseCombatArea Area = area;
}
internal sealed class Display { public string Text = "Test"; }
internal sealed class Enemy
{
    public string LocalId = "Golbin";
    public Display? DisplayName = null;
}
internal sealed class CombatAreas
{
    public ActiveCombatArea? CurrentArea = new(new CombatArea());
    public Enemy? SelectedEnemy = new();
    public int CurrentProgress;
    public event EventHandler? AreaSelected;
    public event EventHandler? DungeonCompleted;
    public void Select() => AreaSelected?.Invoke(this, EventArgs.Empty);
    public void CompleteDungeon() => DungeonCompleted?.Invoke(this, EventArgs.Empty);
}
internal sealed class CombatAction
{
    public bool IsStarted = true;
    public bool IsPaused { get; private set; }
    public CombatActionState State = CombatActionState.Fighting;
    public (Stat<double> SpawnInterval, int Other) Stats = (new(3000), 0);
    public event EventHandler? Stopped;
    public event EventHandler? IsPausedChanged;
    public event EventHandler? EnemySpawnStarted;
    public void Spawn() => EnemySpawnStarted?.Invoke(this, EventArgs.Empty);
    public void Pause()
    {
        IsPaused = true;
        IsPausedChanged?.Invoke(this, EventArgs.Empty);
    }
    public void Unpause()
    {
        IsPaused = false;
        IsPausedChanged?.Invoke(this, EventArgs.Empty);
    }
    public void Stop()
    {
        IsStarted = false;
        Stopped?.Invoke(this, EventArgs.Empty);
    }
}
internal sealed class CombatEnemy
{
    public Enemy? Enemy = new();
    public EnemyStats Stats = new();
    public event EventHandler? Killed;
    public void Kill() => Killed?.Invoke(this, EventArgs.Empty);
}
internal sealed class EnemyStats { public Stat<int> MaxHit = new(12); }
internal sealed class Player
{
    public PlayerStats Stats = new();
    public Health Health = new();
    public Stance? GetSelectedStance(object weapon) => null;
}
internal sealed class Health { public int Max = 100; }
internal sealed class PlayerStats { public Stat<Style?> CombatStyle = new(null); public Stat<Stance?> AttackStance = new(null); }
internal sealed class Stat<T>(T value) { public T Value = value; }
internal sealed class Stance { public Style? CombatStyle; }
internal sealed class Style { public bool UsesSpells; }
internal sealed class Spell { public bool IsAvailable; }
internal sealed class Spells { public Spell? SelectedSpell; }
internal sealed class Weapon
{
    public object? Type;
    public object? RequiredAmmoType;
}
internal sealed class CurrentWeapon { public Weapon? Weapon = new(); }
internal sealed class Equipment
{
    public CurrentWeapon CurrentWeapon = new();
    public bool HasAmmo = true;
    public bool IsAmmoEquipped(object ammo) => HasAmmo;
}
internal sealed class CombatEntity
{
    public CombatAction Action = new();
    public CombatAreas Areas = new();
    public CombatEnemy Enemy = new();
    public Player Player = new();
    public Equipment Equipment = new();
    public Spells? MagicSpells;
    public object? Food = null;
}
internal sealed class CombatTargetProfile
{
    public BaseCombatArea? TargetArea;
    public Enemy? TargetEnemy;
    public object? GoalSpec;
    public object? Task;
}
internal sealed class EquipmentSlot { }
internal readonly record struct CombatProgressSample(DateTime Started, int HealthAndWard);
internal sealed class FocusSupplyRequest
{
    public bool IsQuestWork;
    public object? TargetItem = null;
    public Enemy? TargetEnemy = null;
    public int TrainBestXpForLevel = 0;
    public string Objective = "";
}
internal sealed class ExperienceComponent { }
internal interface ILeveledEntity<T> { T Experience { get; } }
internal class GameEntity
{
    public string Id = "MelvorBase:Defence";
    public string LocalId = "Defence";
}
internal interface IMasteryGuildEntity
{
    Mastery? MasteryGuild { get; }
}
internal sealed class Mastery { public Dictionary<string, Category> Categories = new(); }
internal sealed class Category { public int CompletedTasks = 0; }

internal sealed class KillTimeMemory
{
    public void Begin(Enemy? enemy, DateTime now) { }
    public void Interrupt() { }
    public void Finish(Enemy? enemy, DateTime now, double spawnSeconds, Func<double> predictedSeconds) { }
}
internal sealed class CombatPerformance(CombatEntity combat)
{
    public (double Seconds, int Hits) Model(Enemy enemy) => (combat == null ? 0 : 5, 1);
}
internal static class OfflineSummary { public static bool Running(object? game) => false; }

internal sealed class StaticGameCache
{
    private readonly object game = new();
    public CombatEntity? Combat;
    public CombatProgressSample? CombatProgress;
    public double CombatSlowAllowanceSeconds { get; set; }
    public HashSet<object> ProtectedGearItems = new();
    public bool CombatEncounterCompleted { get; set; }
    public bool CombatBlockedOnSupplies { get; set; }
    public DateTime LastEssentialEquipUtc { get; set; }
    public string? CombatSkillInUse { get; set; }
    public string? CombatSwitchTo { get; set; }
    public DateTime CombatSwitchRequestedUtc { get; set; }
    public (string? Skill, string Status)? CombatSwitchStatus { get; set; }
    public bool CombatPausedForSafety { get; set; }
    public CombatTargetProfile? ActiveCombatProfile { get; set; }
    public Dictionary<string, GameEntity> SkillById = new();
    public DateTime LastPrayerSupportUtc;
    public DateTime LastCombatEquipUtc = DateTime.MinValue;
    public string? LastResupplyIssue;
    public string? LastPauseReason;
    public DateTime LastCombatDecisionUtc = DateTime.UtcNow.AddMinutes(-1);
    public int LastCombatDecisionKey = int.MinValue;
    public int LastCombatExpectedHit = 10;
    public Dictionary<string, string> CachedCombatPerSkill = new();
    public string CombatLightingStatus = "";
    public string CachedCombatStatus = "Idle";

    public StaticGameCache(CombatEntity instance)
    {
        Combat = instance;
        // TRACK_ENCOUNTER
}

internal sealed class AutoContext
{
    public CombatEntity Combat = new();
    public StaticGameCache Cache;
    public bool AutoPrepare = true;
    public bool AutoEatEnabled = true;
    public bool KeepOneInBank = true;
    public bool HpSafe = true;
    public bool CanRestockAmmo;
    public int LastThreat;
    public AutoContext() => Cache = new(Combat);
    public bool IsEntityUnlocked(GameEntity e) => true;
    public bool EnsureFoodSafe(object? food, Health hp, int damage, out string note)
    {
        LastThreat = damage;
        note = "Low HP";
        return HpSafe;
    }
}
internal static class PerfMonitor { public static void Mark(string stage) { } }
internal static class ModClock { public static DateTime UtcNow => DateTime.UtcNow; }
internal static class AutomationConfigStore
{
    internal sealed class Config
    {
        public string? CombatTrainingSkillId;
        public bool CombatBestGear = true;
        public bool MaintainCombatPrayers = true;
        public bool ManageCombatDarkness = true;
        public bool PreferPermanentLight = true;
        public int LanternStockTarget = 48;
        public bool UseSlayerContracts;
    }
    public static Config Settings = new();
    public static void Save() { }
}
internal static class CombatFocusAutomation
{
    public static bool TrainsOnlySelectedSkill(Stance? stance, string skill, object? xp) => true;
    public static bool TrainsSelectedSkill(Stance? stance, string skill, object? xp) => TrainsOnlySelectedSkill(stance, skill, xp);
    public static int StancePolicyKey(string? id) => 0;
    public static void ClearManagedPrayers(CombatEntity combat) { }
    public static bool IsPrimaryCombatSkill(string? id) => id is "MelvorBase:Attack" or "MelvorBase:Strength" or "MelvorBase:Defence" or "MelvorBase:Ranged" or "MelvorBase:Magic";
    public static string? SelectTrainingSkill(string? chosen, string? focus, IEnumerable<string> enabled) => chosen ?? focus ?? enabled.FirstOrDefault();
    public static CombatTargetProfile BuildProfile(AutoContext ctx, CombatEntity combat, string name, object? xp,
        object? stance, object? style, object? goal, Enemy? enemy, BaseCombatArea? area, object? task = null)
        => new CombatTargetProfile { TargetEnemy = enemy, TargetArea = area, GoalSpec = goal, Task = task };
    public static void AutoEquipBestPerSlot(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile,
        HashSet<EquipmentSlot>? protectedSlots)
    {
        if (ctx.CanRestockAmmo) combat.Equipment.HasAmmo = true;
    }
    public static void ManageMagicSpellsAndImbuements(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile) { }
    public static bool HasSpellRunesInInventory(Spells? ms, Spell? spell) => spell?.IsAvailable == true;
    public static void ManageCombatToolbelt(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile, HashSet<object> items) { }
    public static void ManageCombatPrayersAndBones(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile, bool enabled) { }
    public static string? GetGoalLoadoutIssue(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile) => null;
}
internal static class CombatLighting
{
    public static void Maintain(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile,
        HashSet<EquipmentSlot>? protectedSlots, bool allowSwap) { }
}
internal static class DispatchFixture
{
    private static int EstimateEnemyMaxHit(StaticGameCache cache, Enemy enemy, CombatEntity combat) => 9;
    private static string? TryRecoverSlowCombat(AutoContext ctx, CombatEntity combat, DateTime now) => null;
    // DISPATCH
        return "Planner";
    }
}
public static class CombatChecks
{
    private static int _count;
    private static int _failures;

    private static void Check(string name, bool pass)
    {
        _count++;
        if (!pass) _failures++;
        Console.WriteLine((pass ? "PASS " : "FAIL ") + name);
    }

    private static string RunCombat(AutoContext ctx, bool enabled = true, string? focus = null)
        => DispatchFixture.HandleCombat(ctx, new[] { new GameEntity() }, _ => enabled, out _, focusSkillId: focus);

    public static int Run()
    {
        var ctx = new AutoContext();
        ctx.Combat.Action.State = CombatActionState.Spawning;
        Check("First spawn survives an expired planning interval", RunCombat(ctx) == "Finishing Golbin");
        ctx.Combat.Action.State = CombatActionState.Fighting;
        Check("An in-progress fight survives an expired planning interval", RunCombat(ctx) == "Finishing Golbin");
        Check("A focus change waits until the current fight ends", RunCombat(ctx, focus: "Attack") == "Finishing Golbin");
        Check("Safety inspects the live enemy's maximum hit", ctx.LastThreat == 12);
        ctx.Combat.Enemy.Kill();
        Check("A confirmed kill cannot break into the next active fight", RunCombat(ctx) == "Finishing Golbin");
        ctx.Combat.Action.State = CombatActionState.Spawning;
        Check("Confirmed kill opens the next spawn for a new plan", ctx.Cache.CombatEncounterCompleted && RunCombat(ctx) == "Planner");

        ctx.Combat.Areas.CurrentArea = new(new Dungeon());
        ctx.Combat.Areas.SelectedEnemy = null;
        ctx.Combat.Areas.Select();
        ctx.Combat.Areas.CurrentProgress = 2;
        ctx.Combat.Enemy.Kill();
        Check("A dungeon wave kill retains the dungeon", !ctx.Cache.CombatEncounterCompleted && RunCombat(ctx).StartsWith("Finishing"));
        ctx.Combat.Areas.CompleteDungeon();
        Check("A missed dungeon boundary does not discard progress", RunCombat(ctx).StartsWith("Finishing"));
        ctx.Combat.Areas.CurrentProgress = 1;
        Check("Dungeon clear permits planning at the next run's first spawn", ctx.Cache.CombatEncounterCompleted && RunCombat(ctx) == "Planner");

        ctx = new AutoContext();
        ctx.Combat.Action.Pause();
        Check("A manual pause blocks automation", RunCombat(ctx) == "Paused" && ctx.Combat.Action.IsPaused);
        ctx.Combat.Action.Unpause();
        ctx.HpSafe = false;
        Check("Unsafe HP pauses without replanning", RunCombat(ctx) == "Low HP" && ctx.Combat.Action.IsPaused);
        ctx.HpSafe = true;
        Check("Health recovery resumes the same encounter", RunCombat(ctx) == "Finishing Golbin" && !ctx.Combat.Action.IsPaused);

        ctx.Combat.Equipment.CurrentWeapon.Weapon!.RequiredAmmoType = new object();
        ctx.Combat.Equipment.HasAmmo = false;
        Check("No ammo pauses the current encounter", RunCombat(ctx) == "Need ammo" && ctx.Combat.Action.IsPaused);
        ctx.Cache.ActiveCombatProfile = new() { TargetArea = ctx.Combat.Areas.CurrentArea!.Area, TargetEnemy = ctx.Combat.Areas.SelectedEnemy };
        ctx.CanRestockAmmo = true;
        Check("Restocking ammo can resume the same encounter", RunCombat(ctx) == "Finishing Golbin" && !ctx.Combat.Action.IsPaused);
        ctx.Combat.Player.Stats.CombatStyle.Value = new() { UsesSpells = true };
        ctx.Combat.MagicSpells = new() { SelectedSpell = new() { IsAvailable = false } };
        Check("An unavailable spell pauses the current encounter", RunCombat(ctx) == "Need runes or a usable spell" && ctx.Combat.Action.IsPaused);

        ctx.Combat.Areas.Select();
        Check("New selection clears the previous loadout and pause ownership", ctx.Cache.ActiveCombatProfile == null && !ctx.Cache.CombatPausedForSafety);
        ctx.Combat.Enemy.Kill();
        ctx.Combat.Action.Stop();
        Check("Stopping clears completion and allows a later plan", !ctx.Cache.CombatEncounterCompleted && RunCombat(ctx) == "Planner");
        Check("All combat switches off bypass execution", RunCombat(ctx, enabled: false) == "All off");
        Console.WriteLine($"TOTAL {_count - _failures}/{_count} passed");
        return _failures;
    }
}
'@
$source = $fixture.Replace('        // TRACK_ENCOUNTER', $bindings).Replace('    // DISPATCH', $dispatch)
Add-Type -TypeDefinition $source -IgnoreWarnings
exit [CombatChecks]::Run()
