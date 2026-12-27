#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.Characters;
using GamesByMalcs.Melvor2.Components.Characters.Conditions;
using GamesByMalcs.Melvor2.Components.CombatAreas;
using GamesByMalcs.Melvor2.Components.CombatAreas.Conditions;
using GamesByMalcs.Melvor2.Components.CombatAreas.Goals;
using GamesByMalcs.Melvor2.Components.CombatEffects;
using GamesByMalcs.Melvor2.Components.CombatEffects.Goals;
using GamesByMalcs.Melvor2.Components.CombatFood;
using GamesByMalcs.Melvor2.Components.CombatFood.Goals;
using GamesByMalcs.Melvor2.Components.CombatPassives;
using GamesByMalcs.Melvor2.Components.CombatStats;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Components.Equipment.Conditions;
using GamesByMalcs.Melvor2.Components.Equipment.Goals;
using GamesByMalcs.Melvor2.Components.Equipment.Triggers;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.ItemBurying;
using GamesByMalcs.Melvor2.Components.ItemOpening.Triggers;
using GamesByMalcs.Melvor2.Components.ItemUpgrading;
using GamesByMalcs.Melvor2.Components.MagicSpells;
using GamesByMalcs.Melvor2.Components.MagicSpells.Conditions;
using GamesByMalcs.Melvor2.Components.MagicSpells.Goals;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Components.Prayers;
using GamesByMalcs.Melvor2.Components.Prayers.Conditions;
using GamesByMalcs.Melvor2.Components.Prayers.Goals;
using GamesByMalcs.Melvor2.Components.SlayerTasks;
using GamesByMalcs.Melvor2.Components.SlayerTasks.Conditions;
using GamesByMalcs.Melvor2.Components.SlayerTasks.Goals;
using GamesByMalcs.Melvor2.Components.Statistics;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Components.Toolbelt.Conditions;
using GamesByMalcs.Melvor2.Components.Toolbelt.Goals;
using GamesByMalcs.Melvor2.Components.Toolbelt.Triggers;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Core.InventoryWalletTransactions;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Combat.Goals;
using GamesByMalcs.Melvor2.Entities.Combat.Statistics;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Quests;
using GamesByMalcs.Melvor2.Entities.Shop;
using GamesByMalcs.Melvor2.Entities.Slayer;
using GamesByMalcs.Melvor2.Goals;
using GamesByMalcs.Melvor2.Modifiers;

namespace Melvor2MultiSkillMod.Automation
{
    internal sealed class CombatGoalSpec
    {
        public Enemy? SpecificEnemy { get; set; }
        public Item? RequiredItem { get; set; }
        public Item? RequiredEquippedItem { get; set; }
        public Item? RequiredToolbeltItem { get; set; }
        public bool NoWeaponRequired { get; set; }

        public CombatStyle? PlayerStyle { get; set; }
        public CombatStyle? EnemyStyle { get; set; }
        public AttackStance? PlayerStance { get; set; }
        public int? MinEnemyCombatLevel { get; set; }
        public int? MaxEnemyCombatLevel { get; set; }
        public bool RequireEnemyArmour { get; set; }
        public bool RequireEnemyWard { get; set; }

        public SpellBook? RequiredSpellBook { get; set; }
        public MagicSpell? RequiredSpell { get; set; }
        public Imbuement? RequiredImbuement { get; set; }
        public Prayer? RequiredPrayer { get; set; }
        public Currency? PrayerCurrency { get; set; }
        public int MinTotalPrayerCost { get; set; }

        public bool NeedSlayerTask { get; set; }
        public SlayerMaster? RequiredSlayerMaster { get; set; }
        public bool NeedLifesteal { get; set; }
        public bool NeedAutoEatHeal { get; set; }
        public bool NeedArmourNegation { get; set; }
        public bool NeedWardNegation { get; set; }
        public bool NeedEvade { get; set; }
        public bool NeedTimeSpeed { get; set; }
        public double KillTimeLimitSeconds { get; set; }
        public int MinSingleHitDamage { get; set; }
        public CombatEffect? DesiredEffect { get; set; }
        public BaseCombatArea? RequiredArea { get; set; }
        public CombatAreaCategory? RequiredAreaCategory { get; set; }
        public bool NeedGpFarm { get; set; }
        public bool NeedPrayerSpend { get; set; }
    }

    internal sealed class CombatTargetProfile
    {
        public string FocusLocalId { get; init; } = "Attack";
        public string StyleKind { get; init; } = "Melee";
        public ExperienceComponent? DesiredExpComp { get; init; }
        public AttackStance? DesiredStance { get; init; }
        public CombatStyle? DesiredStyle { get; init; }
        /// <summary>the style the caller asked for, before BuildProfile fills one in from the preferred stance. Goal
        /// comparisons use this; comparing the filled-in style with the request never matched, so every re-check equipped
        /// gear for a target-less profile and then for the real target (ring/amulet flip-flop).</summary>
        public CombatStyle? RequestedStyle { get; init; }
        public Enemy? TargetEnemy { get; init; }
        public BaseCombatArea? TargetArea { get; init; }
        public CombatGoalSpec? GoalSpec { get; init; }
        public ActiveMasteryGuildTask? Task { get; init; }
        public bool DarknessActive { get; init; }
        public bool HazardActive { get; init; }
        public bool PrayerActiveOrFocused { get; init; }
        public bool SlayerActiveOrFocused { get; init; }
        public DamageType? EnemyDamageType => TargetEnemy?.DamageType;
        public Element? EnemyElement => TargetEnemy?.Element;
        public bool EnemyHasWard => TargetMaxWard > 0 || (TargetEnemy?.BaseWard ?? 0) > 0 || (GoalSpec?.RequireEnemyWard ?? false);

        public IReadOnlyList<Enemy> TargetEnemies { get; init; } = Array.Empty<Enemy>();
        public HashSet<string> EnemyAttackStyleKinds { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<Element> TargetElements { get; init; } = new();
        public int TargetMaxArmour { get; init; }
        public int TargetMaxWard { get; init; }
        public double TargetMaxEvasion { get; init; }
        public double TargetThreatRatio { get; init; } = 0.10;
        public double EstimatedKillSeconds { get; init; } = 8.0;
        public HashSet<CombatEffect> EnemyInflictedEffects { get; init; } = new();
        public HashSet<CombatEffect> EnemyImmuneEffects { get; init; } = new();
        public HashSet<string> ImmunePlayerStyleIds { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        public double LightDeficit { get; init; }
        public Element? PreferredSpellElement { get; init; }
        public bool PreferOverrideSpell { get; init; }
        public Dictionary<Element, double> BestSpellScoreByElement { get; init; } = new();

        public double WAttackAccuracy { get; init; } = 1.0;
        public double WStrengthMaxHit { get; init; } = 1.0;
        public double WDefenceSurvivability { get; init; } = 1.0;
        public double WRangedBonus { get; init; } = 1.0;
        public double WMagicBonus { get; init; } = 1.0;
        public double WPrayerBonus { get; init; } = 1.0;
        public double WSlayerLoot { get; init; } = 1.0;
        public double WLifesteal { get; init; } = 1.0;
    }

    internal static class CombatFocusAutomation
    {
        private static readonly ConditionalWeakTable<ActivePrayerSlot, ActivePrayer> ManagedPrayers = new();
        private static readonly ConditionalWeakTable<MagicSpellsComponent, ActiveImbuement> ManagedImbuements = new();

        /// <summary>Magic: a wand or staff (gives an element or a spell stance); Ranged: a ranged stance; Melee: a melee stance.</summary>
        internal static bool WeaponFitsStyle(WeaponCapability weapon, string styleKind)
        {
            var stances = weapon.Type?.Stances;
            return styleKind switch
            {
                "Magic" => weapon.Elements?.Count > 0 || stances?.Any(stance => stance.CombatStyle?.UsesSpells == true) == true,
                "Ranged" => stances?.Any(stance => stance.CombatStyle?.LocalId == "Ranged") == true,
                _ => stances == null || stances.Any(stance => stance.CombatStyle is { UsesSpells: false } style && style.LocalId != "Ranged"),
            };
        }

        internal static readonly string[] PrimaryCombatIds =
            { "MelvorBase:Attack", "MelvorBase:Strength", "MelvorBase:Defence", "MelvorBase:Ranged", "MelvorBase:Magic" };

        internal static bool IsPrimaryCombatSkill(string? id) =>
            id is "MelvorBase:Attack" or "MelvorBase:Strength" or "MelvorBase:Defence" or "MelvorBase:Ranged" or "MelvorBase:Magic";

        internal static string? SelectTrainingSkill(string? chosen, string? focus, IEnumerable<string> enabled)
        {
            if (chosen != null && IsPrimaryCombatSkill(chosen)) return chosen;
            if (IsPrimaryCombatSkill(focus)) return focus;
            return enabled.FirstOrDefault(IsPrimaryCombatSkill);
        }
        /// <summary>Helpers make gear upgrades for the combat skill being trained when "Best gear" is on (Combat menu).</summary>
        internal static bool WantsGearProjects(string? trainingSkill, bool bestGear, bool autoPrepare) =>
            autoPrepare && bestGear && IsPrimaryCombatSkill(trainingSkill);

        public static CombatGoalSpec ExtractCombatGoalSpec(CombatEntity combat, ActiveMasteryGuildTask? task)
        {
            var spec = new CombatGoalSpec();
            if (task?.Task == null) return spec;
            ApplyGoalAndConditions(combat, spec, task.Task.Goal, task.Task.Goal?.Conditions, task.Task.ConditionGoal);
            if (task.Task.TriggerGoal is ItemEquippedTrigger iet && iet.Item != null)
                spec.RequiredEquippedItem ??= iet.Item;
            else if (task.Task.TriggerGoal is ToolbeltItemEquippedTrigger tbt && tbt.Item != null)
                spec.RequiredToolbeltItem ??= tbt.Item;
            else if (task.Task.TriggerGoal is ItemsOpenedTrigger iot && iot.Item != null)
                spec.RequiredItem ??= iot.Item;
            return spec;
        }

        /// <summary>Extracts combat requirements (style, stance, enemy, dungeon, equipped gear) from a Quest task.</summary>
        public static CombatGoalSpec ExtractCombatGoalSpec(CombatEntity combat, ActiveQuestTask? task)
        {
            var spec = new CombatGoalSpec();
            if (task == null) return spec;
            foreach (var activeGoal in task.ActiveGoals)
            {
                if (activeGoal == null || activeGoal.IsComplete) continue;
                object? def = activeGoal switch
                {
                    ActiveKillEnemyGoal kill => kill.Goal,
                    ActiveKillEnemyTimeGoal timed => timed.Goal,
                    ActiveDamageEnemyGoal dmg => dmg.Goal,
                    ActiveKillArmouredEnemyGoal arm => arm.Goal,
                    ActiveEvadeAttacksGoal evade => evade.Goal,
                    ActiveDamageNegatedByArmourGoal armour => armour.Goal,
                    ActiveDamageNegatedByWardGoal ward => ward.Goal,
                    ActiveStealHitpointsGoal life => life.Goal,
                    ActiveCompleteDungeonGoal dung => dung.Goal,
                    _ => activeGoal.GetType().GetProperty("Goal")?.GetValue(activeGoal)
                };
                ApplyGoalAndConditions(combat, spec, def, activeGoal.Conditions, null);
            }
            if (task.ConditionGoals?.Conditions != null)
            {
                foreach (var cond in task.ConditionGoals.Conditions)
                    InspectCombatCondition(combat, spec, cond);
            }
            return spec;
        }

        private static void InspectCombatCondition(CombatEntity combat, CombatGoalSpec spec, Condition? cond)
        {
            if (cond == null) return;
            switch (cond)
            {
                case EnemyCombatLevelCondition ecl:
                    if (ecl.MinCombatLevel.HasValue)
                        spec.MinEnemyCombatLevel = Math.Max(spec.MinEnemyCombatLevel ?? 0, ecl.MinCombatLevel.Value);
                    if (ecl.MaxCombatLevel.HasValue)
                        spec.MaxEnemyCombatLevel = Math.Min(spec.MaxEnemyCombatLevel ?? int.MaxValue, ecl.MaxCombatLevel.Value);
                    break;
                case UsingCombatStyleCondition ucs:
                    bool isEnemyStyle = ucs.Component != null && (ucs.Component.IsEnemy || ReferenceEquals(ucs.Component, combat.Enemy));
                    if (isEnemyStyle) spec.EnemyStyle = ucs.Style;
                    else spec.PlayerStyle ??= ucs.Style;
                    break;
                case UsingAttackStanceCondition uas:
                    bool isEnemyStance = uas.Component != null && (uas.Component.IsEnemy || ReferenceEquals(uas.Component, combat.Enemy));
                    if (!isEnemyStance) spec.PlayerStance ??= uas.Stance;
                    break;
                case HasArmourCondition:
                    spec.RequireEnemyArmour = true;
                    break;
                case HasWardCondition:
                    spec.RequireEnemyWard = true;
                    break;
                case FightingSlayerTaskCondition:
                    spec.NeedSlayerTask = true;
                    break;
                case TotalPrayerCostActiveCondition tpc:
                    spec.PrayerCurrency = tpc.PrayerCurrency;
                    spec.MinTotalPrayerCost = Math.Max(spec.MinTotalPrayerCost, tpc.MinBaseTotalCost);
                    spec.NeedPrayerSpend = true;
                    break;
                case PrayerActiveCondition pac:
                    spec.RequiredPrayer = pac.Prayer;
                    spec.NeedPrayerSpend = true;
                    break;
                case UsingSpellBookCondition usb:
                    spec.RequiredSpellBook = usb.SpellBook;
                    break;
                case UsingSpellCondition usc:
                    spec.RequiredSpell = usc.Spell;
                    break;
                case UsingImbuementCondition uic:
                    spec.RequiredImbuement = uic.Imbuement;
                    break;
                case ItemEquippedCondition iec:
                    spec.RequiredEquippedItem ??= iec.Item;
                    break;
                case NoWeaponEquippedCondition:
                    spec.NoWeaponRequired = true;
                    break;
                case ToolbeltItemEquippedCondition tie:
                    spec.RequiredToolbeltItem ??= tie.Item;
                    break;
                case InAreaCondition iac:
                    spec.RequiredArea ??= iac.Area;
                    spec.RequiredAreaCategory ??= iac.Category;
                    break;
                case EnemyStatisticCondition esc:
                    spec.SpecificEnemy ??= esc.Enemy;
                    break;
                case ItemStatisticCondition isc:
                    spec.RequiredItem ??= isc.Item;
                    break;
            }
        }

        private static void ApplyGoalAndConditions(CombatEntity combat, CombatGoalSpec spec,
            object? goalDef, ConditionGroup? goalConditions, Condition? extraCondition)
        {
            switch (goalDef)
            {
                case KillEnemyGoal keg:
                    spec.SpecificEnemy ??= keg.Enemy;
                    spec.PlayerStyle ??= keg.PlayerCombatStyle;
                    spec.PlayerStance ??= keg.PlayerStance;
                    break;
                case KillEnemyTimeGoal ktg:
                    spec.SpecificEnemy ??= ktg.Enemy;
                    spec.NeedTimeSpeed = true;
                    spec.KillTimeLimitSeconds = ktg.TimeMS / 1000.0;
                    break;
                case DamageEnemyGoal deg:
                    spec.SpecificEnemy ??= deg.Enemy;
                    break;
                case SingleHitDamageGoal shg:
                    spec.SpecificEnemy ??= shg.Enemy;
                    spec.MinSingleHitDamage = Math.Max(spec.MinSingleHitDamage, shg.MinDamage);
                    break;
                case KillArmouredEnemyGoal kag:
                    spec.RequireEnemyArmour = true;
                    spec.PlayerStance ??= kag.PlayerStance;
                    break;
                case EvadeAttacksGoal eag:
                    spec.SpecificEnemy ??= eag.Enemy;
                    spec.NeedEvade = true;
                    break;
                case DamageNegatedByWardGoal dwg:
                    spec.SpecificEnemy ??= dwg.Enemy;
                    spec.NeedWardNegation = true;
                    break;
                case DamageNegatedByArmourGoal dag:
                    spec.SpecificEnemy ??= dag.Enemy;
                    spec.NeedArmourNegation = true;
                    break;
                case StealHitpointsGoal shg:
                    spec.SpecificEnemy ??= shg.Enemy;
                    spec.NeedLifesteal = true;
                    break;
                case CompleteDungeonGoal cdg:
                    spec.RequiredArea ??= cdg.Dungeon;
                    break;
                case DamageDealtByEffectGoal dde:
                    spec.DesiredEffect = dde.CombatEffect;
                    break;
                case ApplyEffectGoal aeg:
                    spec.DesiredEffect = aeg.Effect;
                    break;
                case HealFromAutoEatGoal:
                    spec.NeedAutoEatHeal = true;
                    break;
                case SpendPrayerCurrencyGoal spg:
                    spec.PrayerCurrency = spg.Currency;
                    spec.NeedPrayerSpend = true;
                    break;
                case CompleteTasksGoal ctg:
                    spec.NeedSlayerTask = true;
                    spec.RequiredSlayerMaster = ctg.Master;
                    spec.SpecificEnemy ??= ctg.Enemy;
                    break;
                case EarnTaskCurrencyGoal etc:
                    spec.NeedSlayerTask = true;
                    spec.SpecificEnemy ??= etc.Enemy;
                    break;
                case GainItemGoal gig:
                    spec.RequiredItem ??= gig.Item;
                    break;
                case GainItemValueGoal:
                    spec.NeedGpFarm = true;
                    break;
                case ConsumeAmmoGoal cag:
                    spec.RequiredEquippedItem ??= cag.Item;
                    break;
                case RunesUsedGoal rug:
                    spec.RequiredItem ??= rug.Item;
                    break;
                case ConsumeToolbeltItemGoal ctb:
                    spec.RequiredToolbeltItem ??= ctb.Item;
                    break;
                case EatFoodGoal efg:
                    spec.RequiredItem ??= efg.Item;
                    break;
                case HealFromFoodGoal hfg:
                    spec.RequiredItem ??= hfg.Item;
                    break;
            }

            if (goalConditions?.Conditions != null)
            {
                foreach (var c in goalConditions.Conditions)
                    InspectCombatCondition(combat, spec, c);
            }
            InspectCombatCondition(combat, spec, extraCondition);
        }

        public static CombatTargetProfile BuildProfile(
            AutoContext ctx,
            CombatEntity combat,
            string focusOrActiveSkillLocalId,
            ExperienceComponent? desiredExpComp,
            AttackStance? desiredStance,
            CombatStyle? desiredStyle,
            CombatGoalSpec? goalSpec,
            Enemy? targetEnemy,
            BaseCombatArea? targetArea,
            ActiveMasteryGuildTask? task = null)
        {
            string lid = focusOrActiveSkillLocalId;
            var requestedStyle = desiredStyle;
            // Stance allowlist does not imply enabling another combat skill. For Defence it may
            // choose a Ranged/Magic style; a task's explicit style or stance remains authoritative.
            if (desiredStance == null && desiredStyle == null && goalSpec?.RequiredSpell == null
                && goalSpec?.RequiredSpellBook == null && goalSpec?.RequiredImbuement == null && AllowedStanceIds(lid).Count > 0)
            {
                var allowed = AllowedStanceIds(lid);
                var selected = TrainingStances(ctx.Cache, lid).Where(s => allowed.Contains(s.Id, StringComparer.Ordinal)).ToArray();
                // Multiple choices across styles should keep training if an allowed owned weapon is usable.
                var ownedStances = ctx.Cache.AllEquipmentItems?.Where(w => w.WepCap?.Type?.Stances != null
                    && AutoContext.AreMet(w.EqCap.Requirements)
                    && (combat.Equipment.IsItemEquipped(w.Item) || ctx.AvailableEquipmentCount(w.Item) > 0))
                    .SelectMany(w => w.WepCap!.Type.Stances).ToHashSet() ?? new HashSet<AttackStance>();
                var preferred = selected.Where(ownedStances.Contains).OrderByDescending(s => StanceXp(s, lid)).FirstOrDefault()
                    ?? selected.OrderByDescending(s => StanceXp(s, lid)).FirstOrDefault();
                if (preferred?.CombatStyle != null) desiredStyle = preferred.CombatStyle;
            }
            string styleKind = "Melee";
            if (desiredStyle == null && desiredStance == null
                && (goalSpec?.RequiredSpell != null || goalSpec?.RequiredSpellBook != null || goalSpec?.RequiredImbuement != null))
                styleKind = "Magic";
            else if (desiredStyle != null)
            {
                styleKind = desiredStyle.UsesSpells
                    ? "Magic"
                    : (desiredStyle.LocalId.Equals("Ranged", StringComparison.OrdinalIgnoreCase) ? "Ranged" : "Melee");
            }
            else if (desiredStance?.CombatStyle != null)
            {
                styleKind = desiredStance.CombatStyle.UsesSpells
                    ? "Magic"
                    : (desiredStance.CombatStyle.LocalId.Equals("Ranged", StringComparison.OrdinalIgnoreCase) ? "Ranged" : "Melee");
            }
            else if (lid.Equals("Ranged", StringComparison.OrdinalIgnoreCase))
            {
                styleKind = "Ranged";
            }
            else if (lid.Equals("Magic", StringComparison.OrdinalIgnoreCase))
            {
                styleKind = "Magic";
            }
            else if (lid.Equals("Hitpoints", StringComparison.OrdinalIgnoreCase)
                || lid.Equals("Slayer", StringComparison.OrdinalIgnoreCase)
                || lid.Equals("Prayer", StringComparison.OrdinalIgnoreCase))
            {
                // Hybrid skills can pick currently equipped/best style or counter target enemy style!
                string cur = combat.Player.Stats.CombatStyle.Value?.LocalId ?? string.Empty;
                if (cur.Equals("Ranged", StringComparison.OrdinalIgnoreCase)) styleKind = "Ranged";
                else if (cur.Equals("Magic", StringComparison.OrdinalIgnoreCase)) styleKind = "Magic";
                else styleKind = "Melee";
            }

            bool dark = targetArea != null && targetArea.Darkness > 0;
            bool hazard = targetArea?.Effect != null && !IsAreaEffectDisabled(combat, targetArea);
            bool prayOn = lid.Equals("Prayer", StringComparison.OrdinalIgnoreCase)
                || (goalSpec?.NeedPrayerSpend ?? false)
                || (combat.Prayer?.IsAnyPrayerActive() == true);
            bool slayerOn = lid.Equals("Slayer", StringComparison.OrdinalIgnoreCase)
                || (goalSpec?.NeedSlayerTask ?? false);

            var targetEnemies = CollectTargetEnemies(targetEnemy, targetArea);
            var enemyAttackStyles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var targetElements = new HashSet<Element>();
            var enemyInflictedEffects = new HashSet<CombatEffect>();
            HashSet<CombatEffect>? sharedImmuneEffects = null;
            var immunePlayerStyleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            int targetMaxArmour = 0;
            int targetMaxWard = 0;
            double targetMaxEvasion = 0;
            int maxEnemyHp = 0;
            int maxEnemyLevel = 0;

            void InspectAreaOrPassiveModifiers(ModifierValues? mods)
            {
                if (mods == null) return;
                if (mods.CombatEffect != null)
                {
                    foreach (var em in mods.CombatEffect)
                    {
                        var eff = em?.Modifier?.Effect?.Data;
                        if (eff != null && em!.Modifier.AppliesTo == RelativeCharacter.Target && !eff.IsPositive)
                            enemyInflictedEffects.Add(eff);
                    }
                }
                if (mods.Component != null)
                {
                    foreach (var c in mods.Component)
                    {
                        string sn = c.Stat?.Name ?? string.Empty;
                        double signed = c.Value;
                        bool blocksDamage = (sn.Equals("ImmunityFrom", StringComparison.OrdinalIgnoreCase) && c.Value > 0)
                            || (sn.Contains("DamageTaken", StringComparison.OrdinalIgnoreCase) && signed <= -0.99)
                            || (sn.Contains("DamageNegation", StringComparison.OrdinalIgnoreCase) && signed >= 0.99);
                        if (blocksDamage && c.LocalContext?.Objects != null)
                        {
                            foreach (var obj in c.LocalContext.Objects)
                            {
                                if (obj is CombatStyle cs && !string.IsNullOrWhiteSpace(cs.LocalId))
                                    immunePlayerStyleIds.Add(cs.LocalId);
                            }
                        }
                    }
                }
            }

            if (targetArea != null)
            {
                if (targetArea.Passives != null)
                {
                    foreach (var passive in targetArea.Passives)
                        InspectAreaOrPassiveModifiers(passive?.Modifiers);
                }
                if (hazard && targetArea.Effect != null)
                    InspectAreaOrPassiveModifiers(targetArea.Effect.Modifiers);
            }

            foreach (var e in targetEnemies)
            {
                maxEnemyHp = Math.Max(maxEnemyHp, e.BaseMaxHitpoints);
                maxEnemyLevel = Math.Max(maxEnemyLevel, e.CombatLevel);
                if (e.Element != null) targetElements.Add(e.Element);

                bool addedStyle = false;
                if (e.AvailableStyles != null)
                {
                    foreach (var st in e.AvailableStyles)
                    {
                        if (st == null) continue;
                        enemyAttackStyles.Add(StyleKindFromCombatStyle(st));
                        addedStyle = true;
                    }
                }
                if (!addedStyle && e.Stances?.Items != null)
                {
                    foreach (var ws in e.Stances.Items)
                    {
                        if (ws?.Stance?.CombatStyle != null)
                            enemyAttackStyles.Add(StyleKindFromCombatStyle(ws.Stance.CombatStyle));
                    }
                }

                int eArmour = (int)Math.Ceiling(e.BaseArmour);
                int eWard = (int)Math.Ceiling(e.BaseWard);
                double eEvasion = Math.Max(0, e.CombatLevel * 12.0);
                if (e.Stats?.Stats != null)
                {
                    foreach (var sv in e.Stats.Stats)
                    {
                        string sid = sv.Stat?.LocalId ?? string.Empty;
                        if (sid.Equals("Armour", StringComparison.OrdinalIgnoreCase))
                            eArmour = Math.Max(eArmour, (int)Math.Ceiling(sv.Value));
                        else if (sid.Equals("MaximumWard", StringComparison.OrdinalIgnoreCase) || sid.Equals("MaxWard", StringComparison.OrdinalIgnoreCase))
                            eWard = Math.Max(eWard, (int)Math.Ceiling(sv.Value));
                        else if (sid.Contains("Evasion", StringComparison.OrdinalIgnoreCase))
                            eEvasion = Math.Max(eEvasion, sv.Value);
                    }
                }

                if (e.Attacks != null)
                {
                    foreach (var ac in e.Attacks)
                    {
                        if (ac?.Attack == null) continue;
                        foreach (var ec in AllAttackEffects(ac.Attack))
                        {
                            var eff = ec?.Effect?.Data;
                            if (eff != null && ec!.AppliesTo == RelativeCharacter.Target && !eff.IsPositive)
                                enemyInflictedEffects.Add(eff);
                        }
                    }
                }

                var thisEnemyImmune = new HashSet<CombatEffect>();
                if (e.Passives != null)
                {
                    foreach (var p in e.Passives)
                    {
                        var mods = p?.Modifiers;
                        if (mods == null) continue;
                        if (mods.CombatEffect != null)
                        {
                            foreach (var em in mods.CombatEffect)
                            {
                                var eff = em?.Modifier?.Effect?.Data;
                                if (eff != null && em!.Modifier.AppliesTo == RelativeCharacter.Target && !eff.IsPositive)
                                    enemyInflictedEffects.Add(eff);
                            }
                        }
                        if (mods.Component != null)
                        {
                            foreach (var c in mods.Component)
                            {
                                string sn = c.Stat?.Name ?? string.Empty;
                                double signed = c.Value;
                                if (sn.Contains("AvoidanceChance", StringComparison.OrdinalIgnoreCase) && signed >= 0.99 && c.LocalContext?.Objects != null)
                                {
                                    foreach (var obj in c.LocalContext.Objects)
                                    {
                                        if (obj is CombatEffect ce)
                                            thisEnemyImmune.Add(ce);
                                    }
                                }
                                else if (sn.Equals("FlatCombatStatValue", StringComparison.OrdinalIgnoreCase) && signed > 0 && c.LocalContext?.Objects != null)
                                {
                                    foreach (var cs in c.LocalContext.Objects.OfType<CombatStat>())
                                    {
                                        if (cs.LocalId.Equals("Armour", StringComparison.OrdinalIgnoreCase))
                                            eArmour += (int)Math.Ceiling(signed);
                                        else if (cs.LocalId.Equals("MaximumWard", StringComparison.OrdinalIgnoreCase) || cs.LocalId.Equals("MaxWard", StringComparison.OrdinalIgnoreCase))
                                            eWard += (int)Math.Ceiling(signed);
                                    }
                                }
                                else if (sn.Equals("Armour", StringComparison.OrdinalIgnoreCase) && signed > 0)
                                    eArmour += (int)Math.Ceiling(signed);
                                else if ((sn.Equals("MaximumWard", StringComparison.OrdinalIgnoreCase) || sn.Equals("MaxWard", StringComparison.OrdinalIgnoreCase)) && signed > 0)
                                    eWard += (int)Math.Ceiling(signed);
                            }
                        }
                    }
                }

                targetMaxArmour = Math.Max(targetMaxArmour, eArmour);
                targetMaxWard = Math.Max(targetMaxWard, eWard);
                targetMaxEvasion = Math.Max(targetMaxEvasion, eEvasion);

                if (sharedImmuneEffects == null)
                    sharedImmuneEffects = thisEnemyImmune;
                else
                    sharedImmuneEffects.IntersectWith(thisEnemyImmune);
            }

            if (goalSpec?.RequireEnemyArmour == true && targetMaxArmour <= 0) targetMaxArmour = 1;
            if (goalSpec?.RequireEnemyWard == true && targetMaxWard <= 0) targetMaxWard = 1;

            int playerMaxHp = Math.Max(10, combat.Player.Stats.MaxHitpoints.Value);
            double approxThreatRatio = targetEnemies.Count > 0
                ? Math.Clamp((maxEnemyHp * 0.12 + maxEnemyLevel * 0.95) / playerMaxHp, 0.04, 1.6)
                : 0.20;
            double avgPlayerHit = 0.5 * (combat.Player.Stats.MinHit.Value + Math.Max(1, combat.Player.Stats.MaxHit.Value));
            double playerApproxDps = Math.Max(4.0, (avgPlayerHit * 0.72)
                / Math.Max(0.75, combat.Player.Stats.AttackInterval.Value / 1000.0));
            double estKillSecs = targetEnemies.Count > 0
                ? Math.Clamp((maxEnemyHp + targetMaxWard) / playerApproxDps, 0.5, 600.0)
                : 8.0;
            double lightDeficit = dark && targetArea != null ? Math.Max(0, targetArea.Darkness) : 0.0;

            double wAcc = 1.0, wStr = 1.0, wDef = 1.0, wRng = 1.0, wMag = 1.0, wPray = 0.8, wSlay = 0.8, wLife = 1.0;

            switch (lid)
            {
                case "Attack":
                    wAcc = 2.6; wStr = 1.4; wDef = 0.8; wLife = 0.9;
                    break;
                case "Strength":
                    wStr = 2.7; wAcc = 1.4; wDef = 0.7; wLife = 0.9;
                    break;
                case "Defence":
                    wDef = 2.0; wLife = 1.5; wAcc = 1.5; wStr = 1.6;
                    break;
                case "Hitpoints":
                    wDef = 1.6; wLife = 2.2; wStr = 1.8; wAcc = 1.5;
                    break;
                case "Ranged":
                    wRng = 2.8; wStr = 1.6; wAcc = 1.7; wDef = 1.0;
                    break;
                case "Magic":
                    wMag = 2.8; wStr = 1.6; wAcc = 1.7; wDef = 1.0;
                    break;
                case "Prayer":
                    wPray = 3.5; wStr = 1.6; wAcc = 1.4; wDef = 1.3;
                    break;
                case "Slayer":
                    wSlay = 3.2; wStr = 1.8; wAcc = 1.6; wDef = 1.3;
                    break;
            }

            if (targetEnemies.Count > 0)
            {
                if (approxThreatRatio >= 0.45)
                {
                    double threatBoost = Math.Min(1.8, 1.0 + (approxThreatRatio - 0.35) * 0.95);
                    wDef *= threatBoost;
                    wLife *= 1.0 + (threatBoost - 1.0) * 0.8;
                }
                else if (approxThreatRatio <= 0.14)
                {
                    wDef *= 0.45;
                    wStr *= 1.2;
                    wAcc *= 1.15;
                }
            }

            if (goalSpec != null)
            {
                if (goalSpec.MinSingleHitDamage > 0) wStr *= 1.8;
                if (goalSpec.NeedEvade || goalSpec.NeedArmourNegation || goalSpec.NeedWardNegation) wDef *= 1.8;
                if (goalSpec.NeedLifesteal) wLife *= 4.0;
                if (goalSpec.NeedTimeSpeed) { wStr *= 1.5; wAcc *= 1.3; }
                if (goalSpec.NeedPrayerSpend || goalSpec.MinTotalPrayerCost > 0) wPray *= 1.8;
            }

            var bestSpellByElement = new Dictionary<Element, double>();
            Element? preferredSpellElement = null;
            bool preferOverrideSpell = false;
            var spellProbeProfile = new CombatTargetProfile
            {
                FocusLocalId = lid,
                StyleKind = styleKind,
                DesiredExpComp = desiredExpComp,
                DesiredStance = desiredStance,
                DesiredStyle = desiredStyle,
                RequestedStyle = requestedStyle,
                TargetEnemy = targetEnemy,
                TargetArea = targetArea,
                GoalSpec = goalSpec,
                Task = task,
                DarknessActive = dark,
                HazardActive = hazard,
                PrayerActiveOrFocused = prayOn,
                SlayerActiveOrFocused = slayerOn,
                TargetEnemies = targetEnemies,
                EnemyAttackStyleKinds = enemyAttackStyles,
                TargetElements = targetElements,
                TargetMaxArmour = targetMaxArmour,
                TargetMaxWard = targetMaxWard,
                TargetMaxEvasion = targetMaxEvasion,
                TargetThreatRatio = approxThreatRatio,
                EstimatedKillSeconds = estKillSecs,
                EnemyInflictedEffects = enemyInflictedEffects,
                EnemyImmuneEffects = sharedImmuneEffects ?? new HashSet<CombatEffect>(),
                ImmunePlayerStyleIds = immunePlayerStyleIds,
                LightDeficit = lightDeficit,
                WAttackAccuracy = wAcc,
                WStrengthMaxHit = wStr,
                WDefenceSurvivability = wDef,
                WRangedBonus = wRng,
                WMagicBonus = wMag,
                WPrayerBonus = wPray,
                WSlayerLoot = wSlay,
                WLifesteal = wLife
            };

            if (styleKind == "Magic" && combat.MagicSpells != null)
            {
                double topScore = double.NegativeInfinity;
                foreach (var sp in combat.MagicSpells.ActiveSpells.Values)
                {
                    if (sp?.Data == null) continue;
                    if (goalSpec?.RequiredSpell != null && sp.Data != goalSpec.RequiredSpell) continue;
                    if (goalSpec?.RequiredSpellBook != null && sp.Book != goalSpec.RequiredSpellBook) continue;
                    if (!AutoContext.AreMet(sp.UnlockRequirements)) continue;
                    if (!IsSpellBookUnlocked(combat.MagicSpells, sp.Book)) continue;
                    if (!HasSpellRunes(ctx, sp, 1)) continue;

                    double spScore = ScoreSpellForProfile(ctx, combat, sp, spellProbeProfile);
                    if (sp.Element != null && (!bestSpellByElement.TryGetValue(sp.Element, out double curEl) || spScore > curEl))
                        bestSpellByElement[sp.Element] = spScore;
                    if (spScore > topScore)
                    {
                        topScore = spScore;
                        preferredSpellElement = sp.Element;
                        preferOverrideSpell = sp.AttackOverride != null;
                    }
                }
            }

            return new CombatTargetProfile
            {
                FocusLocalId = lid,
                StyleKind = styleKind,
                DesiredExpComp = desiredExpComp,
                DesiredStance = desiredStance,
                DesiredStyle = desiredStyle,
                RequestedStyle = requestedStyle,
                TargetEnemy = targetEnemy,
                TargetArea = targetArea,
                GoalSpec = goalSpec,
                Task = task,
                DarknessActive = dark,
                HazardActive = hazard,
                PrayerActiveOrFocused = prayOn,
                SlayerActiveOrFocused = slayerOn,
                TargetEnemies = targetEnemies,
                EnemyAttackStyleKinds = enemyAttackStyles,
                TargetElements = targetElements,
                TargetMaxArmour = targetMaxArmour,
                TargetMaxWard = targetMaxWard,
                TargetMaxEvasion = targetMaxEvasion,
                TargetThreatRatio = approxThreatRatio,
                EstimatedKillSeconds = estKillSecs,
                EnemyInflictedEffects = enemyInflictedEffects,
                EnemyImmuneEffects = sharedImmuneEffects ?? new HashSet<CombatEffect>(),
                ImmunePlayerStyleIds = immunePlayerStyleIds,
                LightDeficit = lightDeficit,
                PreferredSpellElement = preferredSpellElement,
                PreferOverrideSpell = preferOverrideSpell,
                BestSpellScoreByElement = bestSpellByElement,
                WAttackAccuracy = wAcc,
                WStrengthMaxHit = wStr,
                WDefenceSurvivability = wDef,
                WRangedBonus = wRng,
                WMagicBonus = wMag,
                WPrayerBonus = wPray,
                WSlayerLoot = wSlay,
                WLifesteal = wLife
            };
        }

        private static string StyleKindFromCombatStyle(CombatStyle style) =>
            style.UsesSpells ? "Magic" : (style.LocalId.Equals("Ranged", StringComparison.OrdinalIgnoreCase) ? "Ranged" : "Melee");

        private static List<Enemy> CollectTargetEnemies(Enemy? targetEnemy, BaseCombatArea? targetArea)
        {
            var list = new List<Enemy>();
            var seen = new HashSet<Enemy>();
            if (targetArea is Dungeon dungeon && dungeon.Enemies != null)
            {
                foreach (var wave in dungeon.Enemies)
                {
                    if (wave?.Enemies?.Items == null) continue;
                    foreach (var we in wave.Enemies.Items)
                    {
                        if (we?.Enemy != null && seen.Add(we.Enemy))
                            list.Add(we.Enemy);
                    }
                }
            }
            if (targetEnemy != null && seen.Add(targetEnemy))
                list.Add(targetEnemy);
            return list;
        }

        internal static IEnumerable<(Item Item, int Quantity)> EffectiveSpellRunes(ActiveMagicSpell? activeSpell)
        {
            if (activeSpell == null) return Enumerable.Empty<(Item, int)>();
            var statValues = activeSpell.RuneStats?.RuneCosts?.Values;
            if (statValues != null && statValues.Any())
                return statValues
                    .Select(stat => (stat.Value.Item, stat.Value.Quantity))
                    .Where(cost => cost.Item != null && cost.Quantity > 0);
            return activeSpell.Data?.RuneCosts?
                .Select(cost => (cost.Item, cost.Quantity))
                .Where(cost => cost.Item != null && cost.Quantity > 0)
                ?? Enumerable.Empty<(Item, int)>();
        }

        internal static IEnumerable<(Item Item, int Quantity)> EffectiveImbuementRunes(ActiveImbuement? activeImb)
        {
            if (activeImb == null) return Enumerable.Empty<(Item, int)>();
            var statValues = activeImb.RuneStats?.RuneCosts?.Values;
            if (statValues != null && statValues.Any())
                return statValues
                    .Select(stat => (stat.Value.Item, stat.Value.Quantity))
                    .Where(cost => cost.Item != null && cost.Quantity > 0);
            return activeImb.Data?.RuneCosts?
                .Select(cost => (cost.Item, cost.Quantity))
                .Where(cost => cost.Item != null && cost.Quantity > 0)
                ?? Enumerable.Empty<(Item, int)>();
        }

        internal static bool IsSpellBookUnlocked(MagicSpellsComponent? ms, SpellBook? book) =>
            ms != null && book != null && ms.ActiveSpellBooks.TryGetValue(book, out var activeBook) && AutoContext.AreMet(activeBook.Data.Requirements);

        internal static bool HasSpellRunes(AutoContext ctx, ActiveMagicSpell? spell, int minCasts = 1)
        {
            if (spell == null) return false;
            int casts = Math.Max(1, minCasts);
            foreach (var (item, qty) in EffectiveSpellRunes(spell))
            {
                if (item == null || ctx.IsBankItemLocked(item)) return false;
                if (ctx.GetUsableItemCount(item) < (long)qty * casts) return false;
            }
            return true;
        }

        internal static bool HasSpellRunesInInventory(MagicSpellsComponent? ms, ActiveMagicSpell? spell)
        {
            if (ms?.Inventory == null || spell == null) return false;
            foreach (var (item, qty) in EffectiveSpellRunes(spell))
            {
                if (item == null || ms.Inventory.GetQuantity(item) < qty) return false;
            }
            return true;
        }

        internal static bool HasImbuementRunes(AutoContext ctx, ActiveImbuement? imb, int minCasts = 1)
        {
            if (imb == null) return false;
            int casts = Math.Max(1, minCasts);
            foreach (var (item, qty) in EffectiveImbuementRunes(imb))
            {
                if (item == null || ctx.IsBankItemLocked(item)) return false;
                if (ctx.GetUsableItemCount(item) < (long)qty * casts) return false;
            }
            return true;
        }

        internal static bool HasImbuementRunesInInventory(MagicSpellsComponent? ms, ActiveImbuement? imb)
        {
            if (ms?.Inventory == null || imb == null) return false;
            foreach (var (item, qty) in EffectiveImbuementRunes(imb))
            {
                if (item == null || ms.Inventory.GetQuantity(item) < qty) return false;
            }
            return true;
        }

        internal static bool IsSpellCastableNow(AutoContext ctx, MagicSpellsComponent? ms, ActiveMagicSpell? spell, int minCasts = 1) =>
            ms != null && spell != null && spell.IsAvailable
            && AutoContext.AreMet(spell.UnlockRequirements)
            && IsSpellBookUnlocked(ms, spell.Book)
            && HasSpellRunes(ctx, spell, minCasts);

        internal static bool IsSpellUsable(AutoContext ctx, MagicSpellsComponent? ms, ActiveMagicSpell? spell)
        {
            if (ms == null || spell == null) return false;
            if (!AutoContext.AreMet(spell.UnlockRequirements) || !IsSpellBookUnlocked(ms, spell.Book) || !HasSpellRunes(ctx, spell, 1))
                return false;
            if (spell.IsAvailable) return true;
            if (spell.Element == null) return true;
            if (ms.AvailableElements != null && ms.AvailableElements.Contains(spell.Element)) return true;
            if (ctx.Bank?.Inventory?.Stacks == null) return false;
            foreach (var st in ctx.Bank.Inventory.Stacks)
            {
                if (st.Quantity <= 0 || st.IsLocked) continue;
                if (!st.Item.Capabilities.TryGet<WeaponCapability>(out var wc) || wc?.Elements == null || !wc.Elements.Contains(spell.Element)) continue;
                if (st.Item.Capabilities.TryGet<EquipmentCapability>(out var ec) && ec != null && !AutoContext.AreMet(ec.Requirements)) continue;
                return true;
            }
            return false;
        }

        private static IEnumerable<AttackEffectChance> AllAttackEffects(Attack? attack)
        {
            if (attack == null) yield break;
            if (attack.PreHitEffects != null)
            {
                foreach (var ec in attack.PreHitEffects) yield return ec;
            }
            if (attack.OnHitEffects != null)
            {
                foreach (var ec in attack.OnHitEffects) yield return ec;
            }
        }

        internal static double ScoreCombatAttack(Attack? attack, CombatTargetProfile profile, double triggerChance, bool discountForMagicOverride)
        {
            if (attack == null) return 0;
            var (dmgMult, hitCount, extraIntervalMs, directFlat) = CombatPerformance.SummarizeAttack(attack);
            double net = (dmgMult - 1.0) * 900.0 * profile.WStrengthMaxHit;
            net += directFlat * 4.5 * profile.WStrengthMaxHit;

            if (!attack.IsAvoidable)
                net += 420.0 * profile.WAttackAccuracy * (1.0 + Math.Min(1.5, profile.TargetMaxEvasion / 2500.0));

            int extraHits = Math.Max(0, hitCount - 1);
            if (extraHits > 0)
            {
                double perHitWeight = profile.EnemyHasWard ? 420.0 : (profile.TargetMaxArmour > 0 ? -45.0 : 45.0);
                net += extraHits * perHitWeight;
            }

            if (extraIntervalMs > 0)
                net -= extraIntervalMs * 0.08 * (0.5 * profile.WStrengthMaxHit + 0.5 * profile.WAttackAccuracy);

            foreach (var ec in AllAttackEffects(attack))
            {
                var eff = ec?.Effect?.Data;
                if (eff == null) continue;
                double ch = Math.Max(0.1, ec!.Chance);
                if (ec.AppliesTo == RelativeCharacter.Target)
                {
                    if (profile.EnemyImmuneEffects.Contains(eff)) continue;
                    double effScore = 460.0 * ch * profile.WStrengthMaxHit;
                    if (profile.GoalSpec?.DesiredEffect == eff) effScore += 1600.0 * ch;
                    if (profile.TargetEnemies.Count > 0 && profile.EstimatedKillSeconds < 4.5 && profile.GoalSpec?.DesiredEffect != eff)
                        effScore *= 0.45;
                    net += effScore;
                }
                else if (eff.IsPositive)
                {
                    net += 420.0 * ch * profile.WDefenceSurvivability;
                }
            }

            double factor = Math.Clamp(triggerChance, 0.0, 1.0) * (discountForMagicOverride ? 0.35 : 1.0);
            return net * factor;
        }

        internal static double ScoreSpellForProfile(AutoContext ctx, CombatEntity combat, ActiveMagicSpell sp, CombatTargetProfile profile)
        {
            if (profile.GoalSpec?.RequiredSpell == sp.Data) return 100_000.0;
            double sc = 0;

            if (sp.Stats?.Stats != null)
            {
                foreach (var sv in sp.Stats.Stats)
                {
                    string sid = sv.Stat?.LocalId ?? string.Empty;
                    if (sid.Equals("SpellMaxHit", StringComparison.OrdinalIgnoreCase))
                        sc += sv.Value * 18.0 * profile.WMagicBonus;
                    else if (sid.Equals("MagicDamageBonus", StringComparison.OrdinalIgnoreCase))
                        sc += sv.Value * 2200.0 * profile.WMagicBonus;
                    else
                        sc += sv.Value * 8.0;
                }
            }

            if (sp.AttackOverride != null)
            {
                var (dmgMult, hitCount, extraDelay, directFlat) = CombatPerformance.SummarizeAttack(sp.AttackOverride);
                sc += (dmgMult - 1.0) * 1100.0 * profile.WMagicBonus + dmgMult * 260.0 * profile.WMagicBonus;
                sc += directFlat * 5.0 * profile.WMagicBonus;
                if (!sp.AttackOverride.IsAvoidable)
                    sc += 450.0 * profile.WAttackAccuracy;
                int extraHits = Math.Max(0, hitCount - 1);
                if (extraHits > 0)
                    sc += extraHits * (profile.EnemyHasWard ? 520.0 : (profile.TargetMaxArmour > 0 ? -60.0 : 50.0));
                if (extraDelay > 0)
                    sc -= extraDelay * 0.08;

                foreach (var ec in AllAttackEffects(sp.AttackOverride))
                {
                    var eff = ec?.Effect?.Data;
                    if (eff == null) continue;
                    double ch = Math.Max(0.1, ec!.Chance);
                    if (ec.AppliesTo == RelativeCharacter.Target)
                    {
                        if (profile.EnemyImmuneEffects.Contains(eff)) continue;
                        double effW = 480.0 * ch * profile.WMagicBonus;
                        if (profile.GoalSpec?.DesiredEffect == eff) effW += 1600.0 * ch;
                        if (profile.TargetEnemies.Count > 0 && profile.EstimatedKillSeconds < 4.5 && profile.GoalSpec?.DesiredEffect != eff)
                            effW *= 0.45;
                        sc += effW;
                    }
                    else if (eff.IsPositive)
                    {
                        sc += 420.0 * ch * profile.WDefenceSurvivability;
                    }
                }
            }

            if (sp.Element != null)
            {
                var targets = profile.TargetEnemies.Where(e => e.Element != null).ToList();
                if (targets.Count > 0)
                {
                    double elemDelta = 0;
                    foreach (var te in targets)
                    {
                        var eb = ctx.Cache.ElementalBonuses.FirstOrDefault(x => x.PlayerElement == sp.Element && x.EnemyElement == te.Element);
                        if (eb != null) elemDelta += eb.IsPositiveForPlayer ? 200.0 : -90.0;
                    }
                    sc += elemDelta / targets.Count;
                }
                else if (profile.EnemyElement != null)
                {
                    var eb = ctx.Cache.ElementalBonuses.FirstOrDefault(x => x.PlayerElement == sp.Element && x.EnemyElement == profile.EnemyElement);
                    if (eb != null) sc += eb.IsPositiveForPlayer ? 200.0 : -90.0;
                }
            }

            if (!HasSpellRunes(ctx, sp, 10))
                sc *= 0.85;

            return sc;
        }

        private static bool IsAreaEffectDisabled(CombatEntity combat, BaseCombatArea? area)
        {
            if (area?.Effect == null) return true;
            if (combat.Areas.ActiveAreas.TryGetValue(area, out var act))
            {
                // ActiveCombatAreasStats tracks DisableAreaEffect modifier on area/category/global; if shop removal purchased, area effect is 0
                try
                {
                    if (act.Stats?.DisableAreaEffect?.Total.Value > 0)
                        return true;
                }
                catch { }
            }
            return false;
        }

        public static double ScoreCombatModifiers(ModifierValues? bonuses, CombatTargetProfile profile)
        {
            if (bonuses == null) return 0;
            double score = 0;

            foreach (var g in bonuses.Global)
            {
                if (g.Condition != null && !g.Condition.IsMet) continue;
                string grp = g.StatGroup ?? string.Empty;
                if (grp.Contains("Death", StringComparison.OrdinalIgnoreCase)) continue;
                double signed = g.Kind == ModifierKind.Negative ? -g.Value : g.Value;
                score += signed * 120.0;
            }

            foreach (var c in bonuses.Component)
            {
                if (c.Condition != null && !c.Condition.IsMet)
                {
                    // Allow Slayer conditional bonuses full weight when on Slayer profile
                    if (!profile.SlayerActiveOrFocused)
                        continue;
                }

                string statName = c.Stat?.Name ?? string.Empty;
                string statsType = c.Stat?.StatsClassId ?? string.Empty;
                double v = c.Value;

                // Context style / target check
                bool matchesStyle = true;
                bool isEnemyCtx = c.IsEnemy || (c.LocalContext is ComponentModifierContext cmc && cmc.IsEnemy);
                double ctxMultiplier = 1.0;
                List<CombatEffect>? ctxEffects = null;
                List<CombatStat>? ctxCombatStats = null;
                List<CombatStyle>? ctxCombatStyles = null;
                List<AttackStance>? ctxStances = null;

                if (c.LocalContext?.Objects != null && c.LocalContext.Objects.Count > 0)
                {
                    foreach (var obj in c.LocalContext.Objects)
                    {
                        if (obj is CombatStyle cs)
                        {
                            (ctxCombatStyles ??= new()).Add(cs);
                            if (!statName.Contains("Evasion", StringComparison.OrdinalIgnoreCase)
                                && !statName.Contains("DamageTaken", StringComparison.OrdinalIgnoreCase))
                            {
                                string csKind = StyleKindFromCombatStyle(cs);
                                if (!string.Equals(csKind, profile.StyleKind, StringComparison.OrdinalIgnoreCase))
                                    matchesStyle = false;
                            }
                        }
                        else if (obj is AttackStance ast)
                        {
                            (ctxStances ??= new()).Add(ast);
                        }
                        else if (obj is CombatEffect ce)
                        {
                            (ctxEffects ??= new()).Add(ce);
                        }
                        else if (obj is CombatStat cStat)
                        {
                            (ctxCombatStats ??= new()).Add(cStat);
                        }
                        else if (obj is DamageType dt && profile.TargetEnemies.Count > 0)
                        {
                            if (!profile.TargetEnemies.Any(e => e.DamageType == dt))
                                ctxMultiplier *= 0.15;
                        }
                        else if (obj is Element el)
                        {
                            if (isEnemyCtx || statsType.Contains("Enemy", StringComparison.OrdinalIgnoreCase))
                            {
                                if (profile.TargetElements.Count > 0 && !profile.TargetElements.Contains(el))
                                    matchesStyle = false;
                            }
                            else if (profile.StyleKind == "Magic" && profile.BestSpellScoreByElement.Count > 0)
                            {
                                if (profile.PreferredSpellElement == el)
                                    ctxMultiplier *= 1.25;
                                else if (!profile.BestSpellScoreByElement.ContainsKey(el))
                                    ctxMultiplier *= 0.05;
                            }
                            else if (!profile.StyleKind.Equals("Magic", StringComparison.OrdinalIgnoreCase))
                            {
                                ctxMultiplier *= 0.25;
                            }
                        }
                        else if (obj is GameEntity ge)
                        {
                            string lid = ge.LocalId;
                            bool isCombatRel = lid.Equals("Combat", StringComparison.OrdinalIgnoreCase)
                                || lid.Equals("Prayer", StringComparison.OrdinalIgnoreCase)
                                || lid.Equals("Slayer", StringComparison.OrdinalIgnoreCase)
                                || lid.Equals(profile.FocusLocalId, StringComparison.OrdinalIgnoreCase);
                            if (!isCombatRel)
                            {
                                // Non-combat modifier (e.g. Hunting/Mining/Thieving) does NOT boost Combat performance!
                                matchesStyle = false;
                            }
                        }
                        else if (obj is GameComponent gc && gc.Entity != null)
                        {
                            string lid = gc.Entity.LocalId;
                            bool isCombatRel = gc.Entity is CombatEntity
                                || lid.Equals("Prayer", StringComparison.OrdinalIgnoreCase)
                                || lid.Equals("Slayer", StringComparison.OrdinalIgnoreCase)
                                || lid.Equals(profile.FocusLocalId, StringComparison.OrdinalIgnoreCase);
                            if (!isCombatRel)
                                matchesStyle = false;
                            if (gc == gc.Entity.GetType().GetProperty("Enemy")?.GetValue(gc.Entity))
                                isEnemyCtx = true;
                        }
                    }
                }
                if (!matchesStyle) continue;

                // If targeting enemy stats (e.g. -Enemy MaximumWard / +Enemy DamageTaken), sign matters per stat!
                if (isEnemyCtx || statsType.Contains("Enemy", StringComparison.OrdinalIgnoreCase))
                {
                    if (statName.Contains("DamageTaken", StringComparison.OrdinalIgnoreCase))
                    {
                        score += v * 1800.0 * profile.WStrengthMaxHit * ctxMultiplier;
                    }
                    else if (statName.Contains("FlatCombatStatValue", StringComparison.OrdinalIgnoreCase) && ctxCombatStats != null && ctxCombatStats.Count > 0)
                    {
                        double total = 0;
                        foreach (var cs in ctxCombatStats)
                        {
                            string cid = cs.LocalId ?? string.Empty;
                            if (cid.Contains("Ward", StringComparison.OrdinalIgnoreCase))
                                total += (-v) * (profile.EnemyHasWard ? 650.0 : 0.0);
                            else if (cid.Equals("Armour", StringComparison.OrdinalIgnoreCase))
                                total += (-v) * (profile.TargetMaxArmour > 0 ? 55.0 * Math.Min(4.0, 1.0 + profile.TargetMaxArmour / 25.0) : 0.0) * profile.WStrengthMaxHit;
                            else if (cid.Contains("Defence", StringComparison.OrdinalIgnoreCase) || cid.Contains("Evasion", StringComparison.OrdinalIgnoreCase))
                                total += (-v) * (profile.TargetMaxEvasion > 0 ? 180.0 : 60.0) * profile.WAttackAccuracy;
                            else
                                total += (-v) * 90.0;
                        }
                        score += (total / ctxCombatStats.Count) * ctxMultiplier;
                    }
                    else if (statName.Contains("Ward", StringComparison.OrdinalIgnoreCase))
                    {
                        score += (-v) * (profile.EnemyHasWard ? 650.0 : 0.0) * ctxMultiplier;
                    }
                    else if (statName.Contains("Armour", StringComparison.OrdinalIgnoreCase))
                    {
                        double mult = profile.TargetMaxArmour > 0 ? 55.0 * Math.Min(4.0, 1.0 + profile.TargetMaxArmour / 25.0) : 0.0;
                        score += (-v) * mult * profile.WStrengthMaxHit * ctxMultiplier;
                    }
                    else if (statName.Contains("Evasion", StringComparison.OrdinalIgnoreCase))
                    {
                        score += (-v) * (profile.TargetMaxEvasion > 0 ? 180.0 : 60.0) * profile.WAttackAccuracy * ctxMultiplier;
                    }
                    else
                    {
                        score += (-v) * 90.0 * ctxMultiplier;
                    }
                    continue;
                }

                // Weight exact combat mechanics
                if (statName.Contains("Light", StringComparison.OrdinalIgnoreCase))
                {
                    double useful = profile.LightDeficit > 0 ? Math.Min(Math.Max(0, v), profile.LightDeficit) : 0;
                    score += useful * 320.0 * ctxMultiplier;
                }
                else if (statName.Contains("DisableAreaEffect", StringComparison.OrdinalIgnoreCase))
                {
                    score += v * (profile.HazardActive ? 1500.0 : 0.0) * ctxMultiplier;
                }
                else if (statName.Contains("AvoidanceChance", StringComparison.OrdinalIgnoreCase))
                {
                    double effMult;
                    if (ctxEffects != null && ctxEffects.Count > 0)
                    {
                        bool countersEnemy = ctxEffects.Any(ce => profile.EnemyInflictedEffects.Contains(ce));
                        effMult = profile.TargetEnemies.Count > 0
                            ? (countersEnemy ? 1800.0 : 15.0)
                            : 320.0;
                    }
                    else
                    {
                        effMult = (profile.HazardActive || profile.EnemyInflictedEffects.Count > 0) ? 1000.0 : 120.0;
                    }
                    score += v * effMult * profile.WDefenceSurvivability * ctxMultiplier;
                }
                else if (statName.Contains("DamageTaken", StringComparison.OrdinalIgnoreCase))
                {
                    double styleMult = 1.0;
                    if (ctxCombatStyles != null && ctxCombatStyles.Count > 0 && profile.EnemyAttackStyleKinds.Count > 0)
                        styleMult = ctxCombatStyles.Any(cs => profile.EnemyAttackStyleKinds.Contains(StyleKindFromCombatStyle(cs))) ? 1.5 : 0.1;
                    // Negative DamageTaken = damage reduction!
                    score += (-v) * 2200.0 * styleMult * profile.WDefenceSurvivability * ctxMultiplier;
                }
                else if (statName.Contains("DamageNegation", StringComparison.OrdinalIgnoreCase)
                      || statName.Contains("ProtectionRating", StringComparison.OrdinalIgnoreCase))
                {
                    double scale = statName.Contains("Chance") ? 1800.0 : 3.2;
                    score += v * scale * profile.WDefenceSurvivability * ctxMultiplier;
                }
                else if (statName.Contains("Evasion", StringComparison.OrdinalIgnoreCase))
                {
                    double enemyStyleMult = 1.0;
                    if (profile.EnemyAttackStyleKinds.Count > 0)
                    {
                        if (ctxCombatStyles != null && ctxCombatStyles.Count > 0)
                            enemyStyleMult = ctxCombatStyles.Any(cs => profile.EnemyAttackStyleKinds.Contains(StyleKindFromCombatStyle(cs))) ? 1.45 : 0.10;
                        else if (ctxStances != null && ctxStances.Count > 0)
                            enemyStyleMult = ctxStances.Any(st => st.CombatStyle != null && profile.EnemyAttackStyleKinds.Contains(StyleKindFromCombatStyle(st.CombatStyle))) ? 1.45 : 0.10;
                    }
                    double scale = statName.Contains("Percent") ? 1400.0 : 2.5;
                    score += v * scale * enemyStyleMult * profile.WDefenceSurvivability * ctxMultiplier;
                }
                else if (statName.Contains("Accuracy", StringComparison.OrdinalIgnoreCase))
                {
                    double scale = statName.Contains("Percent") ? 1500.0 : 2.5;
                    score += v * scale * profile.WAttackAccuracy * ctxMultiplier;
                }
                else if (statName.Contains("MaxHit", StringComparison.OrdinalIgnoreCase)
                      || statName.Contains("MinHit", StringComparison.OrdinalIgnoreCase)
                      || statName.Contains("DamageDealt", StringComparison.OrdinalIgnoreCase))
                {
                    double scale = (statName.Contains("Percent") || statName.Contains("BasedOnMaxHit")) ? 2100.0 : 14.0;
                    score += v * scale * profile.WStrengthMaxHit * ctxMultiplier;
                }
                else if (statName.Contains("HitChance", StringComparison.OrdinalIgnoreCase))
                {
                    score += v * 2200.0 * profile.WAttackAccuracy * ctxMultiplier;
                }
                else if (statName.Contains("Critical", StringComparison.OrdinalIgnoreCase))
                {
                    double scale = statName.Contains("Multiplier", StringComparison.OrdinalIgnoreCase) ? 550.0 : 1200.0;
                    score += v * scale * profile.WStrengthMaxHit * ctxMultiplier;
                }
                else if (statName.Contains("AttackInterval", StringComparison.OrdinalIgnoreCase))
                {
                    double red = -v; // faster attack = negative interval
                    double scale = statName.Contains("Percent") ? 2000.0 : 0.25;
                    score += red * scale * (0.5 * profile.WStrengthMaxHit + 0.5 * profile.WAttackAccuracy) * ctxMultiplier;
                }
                else if (statName.Contains("PowerRating", StringComparison.OrdinalIgnoreCase))
                {
                    score += v * 1.4 * (0.5 * profile.WStrengthMaxHit + 0.5 * profile.WAttackAccuracy) * ctxMultiplier;
                }
                else if (statName.Contains("Lifesteal", StringComparison.OrdinalIgnoreCase))
                {
                    score += v * 2800.0 * profile.WLifesteal * ctxMultiplier;
                }
                else if (statName.Contains("AmmoPreservation", StringComparison.OrdinalIgnoreCase))
                {
                    score += v * (profile.StyleKind == "Ranged" ? 1600.0 * profile.WRangedBonus : 10.0) * ctxMultiplier;
                }
                else if (statName.Contains("RunePreservation", StringComparison.OrdinalIgnoreCase))
                {
                    score += v * (profile.StyleKind == "Magic" ? 1600.0 * profile.WMagicBonus : 10.0) * ctxMultiplier;
                }
                else if (statName.Contains("PrayerCost", StringComparison.OrdinalIgnoreCase)
                      || statName.Contains("CostPreservation", StringComparison.OrdinalIgnoreCase))
                {
                    double gain = statName.Contains("Preservation") ? v * 1500.0 : (-v) * 450.0;
                    score += gain * (profile.PrayerActiveOrFocused ? profile.WPrayerBonus : 0.25) * ctxMultiplier;
                }
                else if (statName.Contains("RewardCurrency", StringComparison.OrdinalIgnoreCase) && statsType.Contains("Slayer"))
                {
                    score += v * (profile.SlayerActiveOrFocused ? 2200.0 : 250.0) * ctxMultiplier;
                }
                else if (statName.Contains("SpawnInterval", StringComparison.OrdinalIgnoreCase))
                {
                    score += (-v) * (profile.SlayerActiveOrFocused ? 1800.0 : 1000.0) * ctxMultiplier;
                }
                else if (statName.Contains("DoublingChance", StringComparison.OrdinalIgnoreCase) && statsType.Contains("Loot"))
                {
                    score += v * (profile.SlayerActiveOrFocused ? 1800.0 : 900.0) * ctxMultiplier;
                }
                else if (statName.Contains("AutoEat", StringComparison.OrdinalIgnoreCase))
                {
                    score += v * (profile.GoalSpec?.NeedAutoEatHeal == true ? 1800.0 : 500.0) * ctxMultiplier;
                }
                else if (statName.Contains("Food", StringComparison.OrdinalIgnoreCase) || statsType.Contains("Food"))
                {
                    score += v * (profile.WDefenceSurvivability * 650.0) * ctxMultiplier;
                }
                else if (statName.Contains("DoubleWardDamage", StringComparison.OrdinalIgnoreCase))
                {
                    score += v * (profile.EnemyHasWard ? 1600.0 : 0.0) * ctxMultiplier;
                }
                else if (statName.Contains("MaxHitpoints", StringComparison.OrdinalIgnoreCase))
                {
                    double scale = statName.Contains("Percent") ? 1200.0 : 6.0;
                    score += v * scale * (profile.FocusLocalId == "Hitpoints" ? 1.8 : 1.0) * ctxMultiplier;
                }
                else if (statName.Contains("AttackReflect", StringComparison.OrdinalIgnoreCase))
                {
                    score += v * 900.0 * profile.WDefenceSurvivability * ctxMultiplier;
                }
                else if (statName.Contains("FlatCombatStatValue", StringComparison.OrdinalIgnoreCase))
                {
                    score += ScoreContextCombatStatValue(v, ctxCombatStats, profile) * ctxMultiplier;
                }
                else if (statName.Contains("PercentXPGained", StringComparison.OrdinalIgnoreCase))
                {
                    score += v * 1600.0 * ctxMultiplier;
                }
                else if (statName.Contains("Death", StringComparison.OrdinalIgnoreCase)
                      || statName.Contains("Protect", StringComparison.OrdinalIgnoreCase)
                      || statName.Contains("ItemsKept", StringComparison.OrdinalIgnoreCase))
                {
                    // Protecting items on death does not improve DPS or combat survival against active monsters
                }
                else
                {
                    score += v * 40.0 * ctxMultiplier;
                }
            }

            if (bonuses.CombatEffect != null)
            {
                foreach (var em in bonuses.CombatEffect)
                {
                    if (em.Condition != null && !em.Condition.IsMet) continue;
                    var eff = em.Modifier?.Effect?.Data;
                    if (eff == null) continue;
                    double chance = Math.Max(0.1, em.Chance);
                    bool appliesToEnemy = em.Modifier?.AppliesTo == RelativeCharacter.Target;
                    if (appliesToEnemy && profile.EnemyImmuneEffects.Contains(eff)) continue;

                    if (profile.GoalSpec?.DesiredEffect != null && eff == profile.GoalSpec.DesiredEffect)
                    {
                        score += 1800.0 * chance;
                    }
                    else if (!appliesToEnemy && eff.IsPositive)
                    {
                        score += 400.0 * chance * profile.WDefenceSurvivability;
                    }
                    else if (appliesToEnemy && !eff.IsPositive)
                    {
                        double killFactor = (profile.TargetEnemies.Count > 0 && profile.EstimatedKillSeconds < 4.5) ? 0.35 : 1.0;
                        score += 360.0 * chance * profile.WStrengthMaxHit * killFactor;
                    }
                }
            }

            return score;
        }

        private static double EnemyStyleDefenceMultiplier(string statId, CombatTargetProfile profile)
        {
            if (profile.EnemyAttackStyleKinds.Count == 0) return 1.0;
            if (statId.Contains("Magic", StringComparison.OrdinalIgnoreCase))
                return profile.EnemyAttackStyleKinds.Contains("Magic") ? 1.6 : 0.15;
            if (statId.Contains("Ranged", StringComparison.OrdinalIgnoreCase))
                return profile.EnemyAttackStyleKinds.Contains("Ranged") ? 1.6 : 0.15;
            if (statId.Contains("Stab", StringComparison.OrdinalIgnoreCase)
                || statId.Contains("Slash", StringComparison.OrdinalIgnoreCase)
                || statId.Contains("Crush", StringComparison.OrdinalIgnoreCase)
                || statId.Contains("Melee", StringComparison.OrdinalIgnoreCase))
                return profile.EnemyAttackStyleKinds.Contains("Melee") ? 1.6 : 0.15;
            return 1.0;
        }

        private static double ScoreCombatStatValue(string id, double v, CombatTargetProfile profile)
        {
            if (id.Equals("AttackInterval", StringComparison.OrdinalIgnoreCase))
            {
                if (v > 0)
                    return (3400.0 - v) * 0.14 * (0.5 * profile.WAttackAccuracy + 0.5 * profile.WStrengthMaxHit);
                return (-v) * 0.14 * (0.5 * profile.WAttackAccuracy + 0.5 * profile.WStrengthMaxHit);
            }
            if (id.Equals("Armour", StringComparison.OrdinalIgnoreCase))
            {
                double mult = (profile.GoalSpec?.NeedArmourNegation == true) ? 3.5 : 2.3;
                return v * mult * profile.WDefenceSurvivability;
            }
            if (id.Equals("MaximumWard", StringComparison.OrdinalIgnoreCase) || id.Equals("MaxWard", StringComparison.OrdinalIgnoreCase))
            {
                bool magicThreat = profile.EnemyAttackStyleKinds.Contains("Magic");
                double mult = (profile.GoalSpec?.NeedWardNegation == true || magicThreat) ? 3.8 : 2.4;
                return v * mult * profile.WDefenceSurvivability;
            }
            if (id.Contains("Defence", StringComparison.OrdinalIgnoreCase))
            {
                double styleDefMult = EnemyStyleDefenceMultiplier(id, profile);
                return v * 2.2 * styleDefMult * profile.WDefenceSurvivability;
            }
            if (id.Equals("MeleeStrengthBonus", StringComparison.OrdinalIgnoreCase))
                return profile.StyleKind == "Melee" ? v * 3.8 * profile.WStrengthMaxHit : 0 /* other styles' bonuses don't affect this style */;
            if (id.Equals("StabAttackBonus", StringComparison.OrdinalIgnoreCase)
                || id.Equals("SlashAttackBonus", StringComparison.OrdinalIgnoreCase)
                || id.Equals("CrushAttackBonus", StringComparison.OrdinalIgnoreCase)
                || id.Equals("BlockAttackBonus", StringComparison.OrdinalIgnoreCase))
            {
                double stanceBoost = (profile.DesiredStance != null && id.StartsWith(profile.DesiredStance.LocalId, StringComparison.OrdinalIgnoreCase)) ? 1.8 : 1.0;
                return profile.StyleKind == "Melee" ? v * 3.2 * stanceBoost * profile.WAttackAccuracy : 0 /* other styles' bonuses don't affect this style */;
            }
            if (id.Equals("RangedStrengthBonus", StringComparison.OrdinalIgnoreCase))
                return profile.StyleKind == "Ranged" ? v * 3.8 * profile.WRangedBonus : 0 /* other styles' bonuses don't affect this style */;
            if (id.Equals("AccurateAttackBonus", StringComparison.OrdinalIgnoreCase)
                || id.Equals("PowerfulAttackBonus", StringComparison.OrdinalIgnoreCase)
                || id.Equals("LongRangeAttackBonus", StringComparison.OrdinalIgnoreCase))
            {
                double stanceBoost = (profile.DesiredStance != null && id.StartsWith(profile.DesiredStance.LocalId, StringComparison.OrdinalIgnoreCase)) ? 1.8 : 1.0;
                return profile.StyleKind == "Ranged" ? v * 3.2 * stanceBoost * profile.WRangedBonus : 0 /* other styles' bonuses don't affect this style */;
            }
            if (id.Equals("SpellMaxHit", StringComparison.OrdinalIgnoreCase))
                return profile.StyleKind == "Magic" ? v * 8.0 * profile.WMagicBonus : 0 /* other styles' bonuses don't affect this style */;
            if (id.Equals("MagicDamageBonus", StringComparison.OrdinalIgnoreCase))
                return profile.StyleKind == "Magic" ? v * 2200.0 * profile.WMagicBonus : 0 /* Magic percent damage bonus affects Magic spells only */;
            if (id.Equals("OffensiveAttackBonus", StringComparison.OrdinalIgnoreCase)
                || id.Equals("DefensiveAttackBonus", StringComparison.OrdinalIgnoreCase))
            {
                double stanceBoost = (profile.DesiredStance != null && id.StartsWith(profile.DesiredStance.LocalId, StringComparison.OrdinalIgnoreCase)) ? 1.8 : 1.0;
                return profile.StyleKind == "Magic" ? v * 3.2 * stanceBoost * profile.WMagicBonus : 0 /* other styles' bonuses don't affect this style */;
            }
            if (id.Equals("Lifesteal", StringComparison.OrdinalIgnoreCase))
                return v * 2500.0 * profile.WLifesteal;
            return v * 0.8;
        }

        private static double ScoreContextCombatStatValue(double v, List<CombatStat>? stats, CombatTargetProfile profile)
        {
            if (stats == null || stats.Count == 0) return v * 2.5;
            double total = 0;
            foreach (var cs in stats)
            {
                string id = cs.LocalId ?? string.Empty;
                total += ScoreCombatStatValue(id, v, profile);
            }
            return total / stats.Count;
        }

        public static double ScoreEquipmentItemForProfile(
            StaticGameCache cache,
            CombatEntity combat,
            Item item,
            EquipmentCapability eqCap,
            CombatTargetProfile profile)
        {
            double score = ScoreCombatModifiers(eqCap.Bonuses, profile);

            // Check CombatTriangle, Weapon properties, Spell compatibility, & Area immunity
            WeaponCapability? wCap = null;
            if (item.Capabilities.TryGet<WeaponCapability>(out var wc) && wc != null)
            {
                wCap = wc;
                // A weapon that can't fight in the training skill's style (a sword for Magic, a wand for Ranged) is
                // never better than one that can; it stays only when nothing in the bank fits the style.
                if (!WeaponFitsStyle(wc, profile.StyleKind)) score -= 100_000;

                if (profile.ImmunePlayerStyleIds.Count > 0 && wc.Type?.Stances != null)
                {
                    bool anyUnblocked = wc.Type.Stances.Any(s => s.CombatStyle != null && !profile.ImmunePlayerStyleIds.Contains(s.CombatStyle.LocalId));
                    if (!anyUnblocked)
                        score -= 80_000;
                }

                if (profile.StyleKind == "Magic" && profile.BestSpellScoreByElement.Count > 0)
                {
                    double bestSpellMatch = double.NegativeInfinity;
                    if (wc.Elements != null)
                    {
                        foreach (var el in wc.Elements)
                        {
                            if (profile.BestSpellScoreByElement.TryGetValue(el, out double spScore) && spScore > bestSpellMatch)
                                bestSpellMatch = spScore;
                        }
                    }
                    if (!double.IsNegativeInfinity(bestSpellMatch))
                        score += 500.0 + bestSpellMatch * 10.0;
                    else
                        score -= 45_000.0;
                }

                if (profile.TargetEnemies.Count > 0)
                {
                    double triTotal = 0;
                    double elemTotal = 0;
                    int elemCount = 0;
                    foreach (var enemy in profile.TargetEnemies)
                    {
                        if (enemy.AvailableStyles != null && wc.Type?.Stances != null)
                        {
                            foreach (var enemyStyle in enemy.AvailableStyles)
                            {
                                var tri = cache.CombatTriangles.FirstOrDefault(t =>
                                    t.EnemyStyle == enemyStyle &&
                                    wc.Type.Stances.Any(s => s.CombatStyle == t.PlayerStyle));
                                if (tri != null)
                                    triTotal += tri.IsPositiveForPlayer ? 180.0 : -120.0;
                            }
                        }
                        if (enemy.Element != null && wc.Elements != null)
                        {
                            elemCount++;
                            foreach (var el in wc.Elements)
                            {
                                var eb = cache.ElementalBonuses.FirstOrDefault(x => x.PlayerElement == el && x.EnemyElement == enemy.Element);
                                if (eb != null)
                                    elemTotal += eb.IsPositiveForPlayer ? 140.0 : -90.0;
                            }
                        }
                    }
                    score += triTotal / profile.TargetEnemies.Count;
                    if (elemCount > 0) score += elemTotal / elemCount;
                }
            }

            if (eqCap.Attacks != null && eqCap.Attacks.Count > 0)
            {
                bool discountMagicOverride = wCap != null && profile.StyleKind == "Magic" && profile.PreferOverrideSpell;
                foreach (var ac in eqCap.Attacks)
                {
                    if (ac?.Attack == null) continue;
                    score += ScoreCombatAttack(ac.Attack, profile, ac.Chance, discountMagicOverride);
                }
            }

            if (eqCap.Stats?.PowerRatings != null)
            {
                double mult = 0.55 * (0.5 * profile.WAttackAccuracy + 0.5 * profile.WStrengthMaxHit);
                foreach (var pr in eqCap.Stats.PowerRatings)
                {
                    if (pr.DamageType == null) continue;
                    string dtId = pr.DamageType.LocalId;
                    bool styleMatch = profile.StyleKind switch
                    {
                        "Ranged" => dtId.Contains("Ranged", StringComparison.OrdinalIgnoreCase),
                        "Magic" => dtId.Contains("Magic", StringComparison.OrdinalIgnoreCase),
                        _ => !dtId.Contains("Ranged", StringComparison.OrdinalIgnoreCase) && !dtId.Contains("Magic", StringComparison.OrdinalIgnoreCase)
                    };
                    score += pr.Value * mult * (styleMatch ? 1.25 : 0.45);
                }
            }

            if (eqCap.Stats?.ProtectionRatings != null)
            {
                foreach (var pr in eqCap.Stats.ProtectionRatings)
                {
                    double typeMult = (profile.EnemyDamageType != null && pr.DamageType == profile.EnemyDamageType) ? 3.2 : 1.1;
                    score += pr.Value * 2.2 * typeMult * profile.WDefenceSurvivability;
                }
            }

            if (eqCap.Stats?.Stats != null)
            {
                foreach (var sv in eqCap.Stats.Stats)
                {
                    string id = sv.Stat?.LocalId ?? string.Empty;
                    score += ScoreCombatStatValue(id, sv.Value, profile);
                }
            }

            // Reward items that belong to EquipmentSetBonuses if player also wears/owns other set pieces!
            if (combat.Equipment.TryGetSetBonusesForItem(item, out var setList) && setList != null && setList.Count > 0)
            {
                foreach (var set in setList)
                {
                    if (set?.Bonuses == null || !set.AppliesToComponent(combat.Equipment)) continue;
                    int piecesOwnedOrEquipped = 0;
                    foreach (var si in set.Items)
                    {
                        if (si == item || combat.Equipment.IsItemEquipped(si) || (cache.Bank?.Inventory?.GetQuantity(si) ?? 0) > 0)
                            piecesOwnedOrEquipped++;
                    }
                    foreach (var tier in set.Bonuses)
                    {
                        if (piecesOwnedOrEquipped >= tier.ItemCount)
                            score += Math.Max(40.0, ScoreCombatModifiers(tier.Modifiers, profile) * 0.65);
                        else if (piecesOwnedOrEquipped >= Math.Max(2, tier.ItemCount - 1))
                            score += Math.Max(15.0, ScoreCombatModifiers(tier.Modifiers, profile) * 0.25);
                    }
                }
            }

            // Huge bonus if current focused task specifically needs this exact item equipped!
            if (profile.GoalSpec?.RequiredEquippedItem == item)
                score += 8000.0;

            if (score <= 0) score += Math.Max(0.1, item.SellsFor.Quantity * 0.002);
            return score;
        }

        public static double ScoreCombatFood(
            StaticGameCache cache,
            FoodComponent food,
            Item item,
            FoodCapability fc,
            CombatTargetProfile? profile,
            int targetHealNeeded)
        {
            int heal = cache.GetFoodHealing(food, item, fc);
            double score = 0;

            // Penalize Agility / Thieving specialty foods unless emergency (no plain food)
            if (fc.Bonuses?.Component != null)
            {
                var compEnt = fc.Bonuses.Component.Entity;
                if (compEnt == cache.Combat || fc.Bonuses.Component == food)
                {
                    if (profile != null)
                        score += 220.0 + ScoreCombatModifiers(fc.Bonuses.Modifiers, profile) * 1.4;
                    else
                        score += 180.0;
                }
                else
                {
                    // Non-combat specialty food (Agility/Thieving) should be preserved for Agility/Thieving!
                    score -= 400.0;
                }
            }

            // Heal efficiency curve: prefer foods close to missing/expected hit rather than wasting massive overheal or starving
            if (heal <= targetHealNeeded)
                score += heal * 0.85;
            else
                score += targetHealNeeded * 0.85 - (heal - targetHealNeeded) * 0.12;

            return score;
        }

        public static bool TryBuyShopCombatGear(AutoContext ctx, CombatEntity combat, Item target, int quantity = 1, bool maintainStock = false)
        {
            if (ctx.ReadOnly || !ctx.AutoPrepare || ctx.Shop?.Shop == null || quantity <= 0 || ctx.IsBankItemLocked(target))
                return false;
            if (!maintainStock && (ctx.GetItemCount(target) > 0 || combat.Equipment.IsItemEquipped(target)
                || combat.Toolbelt?.IsItemEquipped(target) == true))
                return false;
            if (!ctx.Shop.Shop.PurchaseableItems.TryGetValue(target, out var shopPurchases))
                return false;
            bool anyUnlocked = shopPurchases.Any(p =>
            {
                if (!AutoContext.AreMet(p.Requirements) || !AutoContext.AreMet(p.DisplayRequirements)) return false;
                var category = p.Subcategory?.Category ?? p.Category;
                return category == null || (AutoContext.AreMet(category.Requirements) && AutoContext.AreMet(category.DisplayRequirements));
            });
            if (!anyUnlocked) return false;
            int missing = maintainStock ? quantity - ctx.GetUsableItemCount(target) : 1;
            if (missing <= 0) return false;

            // Durable finished equipment on a gear project can use full spendable GP and project currencies (still honoring ProtectedGold and focus reserve).
            bool bought = maintainStock
                ? (ctx.TryBuyNeededShopItem(target, Math.Min(missing, 50))
                    || ctx.TryBuyShopItem(target, Math.Min(missing, 50), maxGoldFraction: 0.50, maxGoldAbsolute: 250_000, maxNonGoldFraction: 0.50))
                : ctx.TryBuyShopItem(target, 1, maxGoldFraction: 1.0, maxGoldAbsolute: long.MaxValue, maxNonGoldFraction: 1.0);
            if (!bought) return false;
            FocusSupplyPlanner.ReleaseGearProject(ctx, target);
            ctx.Cache.LastCombatEquipSignature = int.MinValue;
            ctx.Cache.LastGearEvalUtc = DateTime.MinValue;
            return true;
        }

        public static bool TryCraftCombatUpgrade(AutoContext ctx, CombatEntity combat, Item target, bool maintainStock = false)
        {
            if (!ctx.AutoPrepare || (AutomationConfigStore.Settings.CombatBaseGearOnly && AutoContext.IsEquipmentUpgradeTarget(target))
                || ctx.Bank?.ItemUpgrading == null || ctx.Bank.Inventory == null
                || (!maintainStock && (ctx.GetItemCount(target) > 0 || combat.Equipment.IsItemEquipped(target)
                    || combat.Toolbelt?.IsItemEquipped(target) == true))
                || !ctx.Cache.ItemUpgradeByOutput.TryGetValue(target, out var upgrade)
                || !AutoContext.AreMet(upgrade.Requirements) || !AutoContext.AreMet(upgrade.DisplayRequirements))
                return false;

            using var gearScope = AutomationBudget.EnterGearUpgrade(
                AutomationBudget.CurrentSkill ?? AutomationConfigStore.Settings.CombatTrainingSkillId ?? "MelvorBase:Defence",
                AutomationBudget.CurrentReserve, target, ctx.Cache.GearProjectOrder.SkipWhile(item => item != target)
                    .Aggregate(0L, (sum, item) => AutomationBudget.AddReserve(sum, ctx.Cache.GearProjectGold.GetValueOrDefault(item))));
            if (!ctx.Bank.ItemUpgrading.CanAfford(upgrade, 1))
                return false;

            bool equipmentUpgrade = !maintainStock && AutoContext.IsEquipmentUpgradeTarget(upgrade.UpgradedItem ?? target);
            if (upgrade.RootItems?.Any(ctx.IsBankItemLocked) == true)
                return false;
            if (upgrade.Costs?.Items != null)
            {
                foreach (var cost in upgrade.Costs.Items)
                {
                    if (ctx.IsBankItemLocked(cost.Item)) return false;
                    int available = equipmentUpgrade && AutoContext.IsEquipmentUpgradeIngredient(cost.Item)
                        ? ctx.GetUpgradeEquipmentCount(cost.Item, target)
                        : ctx.GetSpendableGearUpgradeMaterialCount(cost.Item, target);
                    if (available < cost.Quantity) return false;
                }
            }
            if (!ctx.HasSpendableGoldFor(upgrade.Costs?.Currencies))
                return false;

            bool upgraded;
            using (AutomationBudget.UntrackedSpend()) // the game keeps no record of GP spent on item upgrades
                upgraded = ctx.Bank.ItemUpgrading.ExecuteUpgrade(upgrade, 1);
            if (!upgraded) return false;
            FocusSupplyPlanner.ReleaseGearProject(ctx, target);
            ctx.Cache.LastCombatEquipSignature = int.MinValue;
            ctx.Cache.LastGearEvalUtc = DateTime.MinValue;
            return true;
        }

        public static void ManageCombatToolbelt(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile, HashSet<Item>? protectedGearItems)
        {
            if (!ctx.AutoPrepare || combat.Toolbelt == null || combat.ToolbeltEquipping == null || ctx.Bank?.Inventory == null)
                return;

            var controls = AutomationConfigStore.Controls($"MelvorBase:{profile.FocusLocalId}");
            var taskRequired = new HashSet<Item>();
            if (profile.GoalSpec?.RequiredToolbeltItem != null)
                taskRequired.Add(profile.GoalSpec.RequiredToolbeltItem);

            foreach (var slotDef in combat.Toolbelt.Config.ToolbeltSlots)
            {
                if (!AutoContext.AreMet(slotDef.UnlockRequirements)) continue;
                if (!combat.Toolbelt.TryGetActiveSlot(slotDef, out var activeSlot) || activeSlot == null) continue;
                if (slotDef.FitsType == null) continue;

                if (!controls.UsePotions && activeSlot.Equipped is { } potion && SkillGearManager.IsConsumable(potion.Toolbelt))
                {
                    combat.ToolbeltEquipping.UnequipSlot(slotDef);
                    continue;
                }
                if (!controls.AutoLoadout) continue;

                if (activeSlot.Equipped != null && taskRequired.Contains(activeSlot.Equipped.Item))
                {
                    var held = activeSlot.Equipped;
                    if (held.Toolbelt.CanEquipQuantity && !ctx.IsBankItemLocked(held.Item))
                    {
                        int extra = ctx.GetUsableItemCount(held.Item);
                        if (extra > 0) combat.ToolbeltEquipping.EquipItem(held.Item, extra, slotDef);
                    }
                    protectedGearItems?.Add(held.Item);
                    continue;
                }

                Item? requiredNow = taskRequired.FirstOrDefault(req =>
                    req.Capabilities.TryGet<ToolbeltCapability>(out var rtc)
                    && rtc.FitsInSlot == slotDef.FitsType
                    && (controls.UsePotions || !SkillGearManager.IsConsumable(rtc))
                    && AutoContext.AreMet(rtc.Requirements)
                    && ((rtc.CanEquipQuantity ? ctx.GetUsableItemCount(req) : ctx.GetItemCount(req)) > 0)
                    && !combat.Toolbelt.IsItemEquipped(req) && !ctx.IsBankItemLocked(req));

                if (requiredNow != null)
                {
                    bool reqConsumable = requiredNow.Capabilities.TryGet<ToolbeltCapability>(out var rtb) && rtb.CanEquipQuantity;
                    int eqQty = reqConsumable ? Math.Max(1, ctx.GetUsableItemCount(requiredNow)) : 1;
                    combat.ToolbeltEquipping.EquipItem(requiredNow, eqQty, slotDef);
                    protectedGearItems?.Add(requiredNow);
                    continue;
                }

                double curScore = activeSlot.Equipped != null
                    ? ScoreCombatModifiers(activeSlot.Equipped.Toolbelt.Bonuses, profile) + 0.5
                    : -10.0;

                Item? bestItem = null;
                int bestQty = 1;
                double bestScore = curScore;

                if (ctx.Cache.ToolbeltItemsBySlotType.TryGetValue(slotDef.FitsType, out var candidates))
                {
                    foreach (var (candItem, tbCap) in candidates)
                    {
                        if (!AutoContext.AreMet(tbCap.Requirements) || ctx.IsBankItemLocked(candItem)
                            || (!controls.UsePotions && SkillGearManager.IsConsumable(tbCap))) continue;
                        // Never duplicate same utility across CombatUtility1 & CombatUtility2
                        if (activeSlot.Equipped?.Item != candItem && combat.Toolbelt.IsItemEquipped(candItem))
                            continue;

                        bool isConsumable = tbCap.CanEquipQuantity || (tbCap.ConsumesOn != null && tbCap.ConsumesOn.Count > 0);
                        int avail = isConsumable ? ctx.GetUsableItemCount(candItem) : ctx.GetItemCount(candItem);
                        if (avail <= 0) continue;

                        double sc = ScoreCombatModifiers(tbCap.Bonuses, profile);
                        if (candItem.LocalId == "DesertHat" && profile.HazardActive) sc += 1400.0;
                        if (candItem.LocalId == "SlayerChallengeContract" && profile.SlayerActiveOrFocused) sc += 900.0;
                        if (candItem.LocalId == "MonsterLure" && (profile.SlayerActiveOrFocused || profile.FocusLocalId is "Attack" or "Strength" or "Defence" or "Ranged" or "Magic" or "Hitpoints")) sc += 450.0;

                        if (sc > 0 && sc > bestScore + 0.5)
                        {
                            bestScore = sc;
                            bestItem = candItem;
                            bestQty = tbCap.CanEquipQuantity ? avail : 1;
                        }
                    }
                }

                if (bestItem != null && activeSlot.Equipped?.Item != bestItem)
                {
                    combat.ToolbeltEquipping.EquipItem(bestItem, Math.Min(bestQty, ctx.GetItemCount(bestItem)), slotDef);
                    protectedGearItems?.Add(bestItem);
                }
                else if (activeSlot.Equipped != null)
                {
                    // Top up consumable toolbelt stack (potions, casings, jars, charms) cleanly
                    if (activeSlot.Equipped.Toolbelt.CanEquipQuantity && !ctx.IsBankItemLocked(activeSlot.Equipped.Item))
                    {
                        int extra = ctx.GetUsableItemCount(activeSlot.Equipped.Item);
                        if (extra > 0)
                            combat.ToolbeltEquipping.EquipItem(activeSlot.Equipped.Item, extra, slotDef);
                    }
                    protectedGearItems?.Add(activeSlot.Equipped.Item);
                }
            }
        }

        public static bool NeedsPrayer(CombatGoalSpec? goal) =>
            goal?.RequiredPrayer != null || goal?.MinTotalPrayerCost > 0 || goal?.NeedPrayerSpend == true;

        public static Currency? GetPrayerCurrency(CombatEntity combat, CombatGoalSpec? goal) =>
            goal?.RequiredPrayer?.Cost.Currency ?? goal?.PrayerCurrency
                ?? combat.Prayer?.CostCurrencies?.FirstOrDefault(currency => currency.LocalId == "PrayerPoints")
                ?? combat.Prayer?.CostCurrencies?.FirstOrDefault();

        public static int PrayerBuffer(CombatGoalSpec? goal)
        {
            long cost = Math.Max(goal?.MinTotalPrayerCost ?? 0, goal?.RequiredPrayer?.Cost.Quantity ?? 0);
            return Math.Max(AutomationConfigStore.Settings.PrayerPointTarget, (int)Math.Clamp(cost, 0, 30) * 24);
        }

        private static void BuryForPrayerBuffer(AutoContext ctx, Currency currency, int buffer, Item? reservedItem)
        {
            var bank = ctx.Bank;
            if (ctx.ReadOnly || !AutomationConfigStore.Settings.BuryBonesForPrayer || bank?.ItemBurying == null || bank.Inventory == null) return;
            long points = ctx.GetCurrencyCount(currency);
            // stocked blessed fuel fills the upper half, so bones are kept as the quick reserve instead of shadowing it.
            if (ctx.Cache.StockedPrayerFuel == currency) buffer = Math.Max(1, buffer / 2);
            if (points >= buffer) return;

            var items = bank.Inventory.Stacks.Where(stack => !stack.IsLocked
                && stack.Item.Capabilities.TryGet<BuryCapability>(out var bury) && bury.CurrencyGain.Currency == currency)
                .Select(stack => stack.Item).Distinct().ToArray();
            int allowance = 200;
            foreach (var item in items)
            {
                if (ctx.IsBankItemLocked(item) || ctx.Cache.ProtectedGearItems.Contains(item)
                    || item == reservedItem || !AutomationConfigStore.AutoBuryAllowed(item))
                    continue;

                int available = ctx.GetSpendableItemCount(item);
                if (available <= 0) continue;
                var stats = bank.ItemBurying.GetItemStats(item);
                if (stats == null) continue;
                try
                {
                    long reward = stats.RewardPerBury.Value;
                    if (reward <= 0) continue;
                    int needed = (int)Math.Min(allowance, Math.Ceiling((buffer - points) / (double)reward));
                    int quantity = Math.Min(available, needed);
                    if (quantity <= 0) break;
                    bank.ItemBurying.BuryItem(item, stats, quantity);
                    allowance -= quantity;
                    points = ctx.GetCurrencyCount(currency);
                }
                finally
                {
                    // GetItemStats registers fresh native stat nodes for every request.
                    stats.Destroy();
                }
                if (points >= buffer || allowance <= 0) break;
            }
        }

        internal static void RefillStandardPrayer(AutoContext ctx, CombatEntity combat, CombatGoalSpec? goal)
        {
            var currency = GetPrayerCurrency(combat, null);
            if (currency != null)
                BuryForPrayerBuffer(ctx, currency, PrayerBuffer(goal), goal?.RequiredItem);
        }

        internal static void ClearManagedPrayers(CombatEntity combat)
        {
            if (combat.Prayer == null) return;
            foreach (var slot in combat.Prayer.ActiveSlots.Values)
            {
                if (ManagedPrayers.TryGetValue(slot, out var automated) && slot.Selected == automated)
                    slot.DeselectPrayer();
                ManagedPrayers.Remove(slot);
            }
        }

        public static void ManageCombatPrayersAndBones(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile, bool prayerEnabled)
        {
            if (combat.Prayer == null) return;
            var prayers = combat.Prayer;
            var goal = profile.GoalSpec;
            bool required = NeedsPrayer(goal);
            if ((!prayerEnabled || !AutomationConfigStore.Settings.MaintainCombatPrayers) && !required)
            {
                ClearManagedPrayers(combat);
                return;
            }

            var currency = GetPrayerCurrency(combat, goal);
            if (currency != null) BuryForPrayerBuffer(ctx, currency, PrayerBuffer(goal), goal?.RequiredItem);
            if (goal?.PrayerCurrency is { } goalCurrency && goalCurrency != currency)
                BuryForPrayerBuffer(ctx, goalCurrency, PrayerBuffer(goal), goal.RequiredItem);

            var slots = prayers.ActiveSlots.Values.Where(slot => AutoContext.AreMet(slot.UnlockRequirements))
                .OrderBy(slot => slot.Data.LocalId, StringComparer.Ordinal).ToList();
            var available = prayers.ActivePrayers.Values.Where(p => AutoContext.AreMet(p.UnlockRequirements)).ToList();
            var wallets = new Dictionary<Currency, long>();
            var picks = new Dictionary<ActivePrayerSlot, ActivePrayer>();
            var used = new HashSet<Prayer>();
            int costGoal = goal?.MinTotalPrayerCost ?? 0;

            long GetFunds(Currency currency) =>
                wallets.TryGetValue(currency, out long remaining) ? remaining : ctx.GetCurrencyCount(currency);
            bool CanSelect(ActivePrayer p)
            {
                var cost = p.Stats.Cost.Value;
                return GetFunds(cost.Currency) >= cost.Quantity;
            }

            void Pick(ActivePrayerSlot slot, ActivePrayer p)
            {
                picks.Add(slot, p);
                used.Add(p.Data);
                var cost = p.Stats.Cost.Value;
                wallets[cost.Currency] = GetFunds(cost.Currency) - Math.Max(0, cost.Quantity);
            }

            if (goal?.RequiredPrayer != null)
            {
                var exact = available.FirstOrDefault(prayer => prayer.Data == goal.RequiredPrayer && CanSelect(prayer));
                if (exact == null) return;
                var slot = slots.FirstOrDefault(candidate => candidate.Selected == exact)
                    ?? slots.FirstOrDefault(candidate => candidate.FitsType == exact.FitsInSlot);
                if (slot == null) return;
                Pick(slot, exact);
            }

            bool shortOnPoints = currency != null && GetFunds(currency) < PrayerBuffer(goal) / 2;
            double Score(ActivePrayer prayer)
            {
                double benefit = ScoreCombatModifiers(prayer.Bonuses, profile);
                if (costGoal > 0 || profile.FocusLocalId == "Prayer" || goal?.NeedPrayerSpend == true)
                    return benefit + prayer.Data.Cost.Quantity * 120.0;
                double cost = Math.Max(1, prayer.Stats.Cost.Value.Quantity);
                if (shortOnPoints) return benefit / cost;
                return benefit / (1.0 + Math.Max(0, cost - 1.0) * 0.04);
            }

            foreach (var slot in slots)
            {
                if (picks.ContainsKey(slot)) continue;
                if (!required && slot.Selected is { } selected && !used.Contains(selected.Data) && !CanSelect(selected))
                {
                    if (!ManagedPrayers.TryGetValue(slot, out var automatic) || automatic != selected)
                    {
                        // Native Prayer keeps a selected preference and reactivates it when points return.
                        used.Add(selected.Data);
                        continue;
                    }
                }
                var best = available
                    .Where(p => p.FitsInSlot == slot.FitsType && !used.Contains(p.Data)
                        && !slots.Any(other => other != slot && other.Selected == p)
                        && (goal?.PrayerCurrency == null || p.Data.Cost.Currency == goal.PrayerCurrency)
                        && CanSelect(p))
                    .Select(p =>
                    {
                        double raw = Score(p);
                        double adj = (p == slot.Selected && raw > 0) ? raw * 1.02 : raw;
                        return (Prayer: p, Score: adj, RawScore: raw);
                    })
                    .OrderByDescending(candidate => costGoal > 0 ? candidate.Prayer.Data.Cost.Quantity : 0)
                    .ThenBy(candidate => !required && shortOnPoints ? candidate.Prayer.Stats.Cost.Value.Quantity : 0)
                    .ThenByDescending(candidate => candidate.Score)
                    .ThenBy(candidate => candidate.Prayer.Data.LocalId, StringComparer.Ordinal)
                    .Select(candidate => candidate.Prayer).FirstOrDefault();
                if (best != null) Pick(slot, best);
            }

            long total = picks.Values.Where(p => goal?.PrayerCurrency == null || p.Data.Cost.Currency == goal.PrayerCurrency)
                .Sum(p => p.Data.Cost.Quantity);
            if (total < costGoal) return;
            foreach (var slot in slots)
            {
                if (picks.TryGetValue(slot, out var selected))
                {
                    if (slot.Selected != selected)
                    {
                        prayers.SelectPrayerInSlot(selected.Data, slot.Data);
                        ManagedPrayers.Remove(slot);
                        if (slot.Selected == selected) ManagedPrayers.Add(slot, selected);
                    }
                }
                else if (required && ManagedPrayers.TryGetValue(slot, out var previous) && slot.Selected == previous)
                {
                    slot.DeselectPrayer();
                    ManagedPrayers.Remove(slot);
                }
            }
        }

        public static void ManageMagicSpellsAndImbuements(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile)
        {
            if (combat.MagicSpells == null) return;
            var ms = combat.MagicSpells;
            var goalSpec = profile.GoalSpec;

            if (profile.StyleKind == "Magic")
            {
                if (!ms.CanUseSpells) ms.ToggleSpellUse(true);

                // Select SpellBook if task requires specific one or to reach best affordable spell
                if (goalSpec?.RequiredSpellBook != null && ms.SelectedSpellBook?.Data != goalSpec.RequiredSpellBook)
                {
                    if (ms.ActiveSpellBooks.TryGetValue(goalSpec.RequiredSpellBook, out var reqBook)
                        && AutoContext.AreMet(reqBook.Data.Requirements))
                    {
                        reqBook.Select();
                    }
                }

                if (goalSpec?.RequiredSpell != null
                    && ms.ActiveSpells.TryGetValue(goalSpec.RequiredSpell, out var forcedSpell)
                    && IsSpellCastableNow(ctx, ms, forcedSpell, 1))
                {
                    if (ms.ActiveSpellBooks.TryGetValue(forcedSpell.Book, out var fBook) && ms.SelectedSpellBook != fBook)
                        fBook.Select();
                    if (ms.SelectedSpell != forcedSpell)
                        forcedSpell.Select();
                }
                else
                {
                    var bestSpell = ms.ActiveSpells.Values
                        .Where(s => IsSpellCastableNow(ctx, ms, s, 1) && (goalSpec?.RequiredSpellBook == null || s.Book == goalSpec.RequiredSpellBook))
                        .OrderByDescending(s =>
                        {
                            double raw = ScoreSpellForProfile(ctx, combat, s, profile);
                            return (s == ms.SelectedSpell && raw > 0) ? raw * 1.02 : raw;
                        })
                        .ThenBy(s => s.Data.LocalId, StringComparer.Ordinal)
                        .FirstOrDefault();
                    if (bestSpell != null)
                    {
                        if (ms.SelectedSpellBook?.Data != bestSpell.Book && ms.ActiveSpellBooks.TryGetValue(bestSpell.Book, out var bBook))
                            bBook.Select();
                        if (ms.SelectedSpell != bestSpell)
                            bestSpell.Select();
                    }
                }
            }

            // Manage Imbuement across Magic, Melee, or Ranged whenever the equipped weapon unlocks elements
            if (ms.ActiveImbuements != null && ms.ActiveImbuements.Count > 0)
            {
                bool isExplicitTaskNeed = goalSpec?.RequiredImbuement != null || goalSpec?.DesiredEffect != null;
                bool worthRuneSpend = isExplicitTaskNeed
                    || profile.TargetEnemies.Count == 0
                    || profile.EstimatedKillSeconds >= 4.5
                    || profile.TargetThreatRatio >= 0.25
                    || profile.EnemyHasWard
                    || profile.TargetMaxArmour >= 10
                    || profile.FocusLocalId.Equals("Slayer", StringComparison.OrdinalIgnoreCase)
                    || (profile.StyleKind == "Magic" && profile.EstimatedKillSeconds >= 2.5);

                ActiveImbuement? bestImb = null;
                if (goalSpec?.RequiredImbuement != null
                    && ms.ActiveImbuements.TryGetValue(goalSpec.RequiredImbuement, out var forcedImb)
                    && forcedImb.IsAvailable
                    && AutoContext.AreMet(forcedImb.UnlockRequirements)
                    && HasImbuementRunes(ctx, forcedImb, 1))
                {
                    bestImb = forcedImb;
                }
                else if (worthRuneSpend)
                {
                    int minBufferCasts = isExplicitTaskNeed ? 1 : 25;
                    bestImb = ms.ActiveImbuements.Values
                        .Where(imb => imb.IsAvailable
                            && AutoContext.AreMet(imb.UnlockRequirements)
                            && HasImbuementRunes(ctx, imb, minBufferCasts))
                        .Select(imb =>
                        {
                            double raw = ScoreCombatModifiers(imb.Bonuses, profile);
                            double adj = (imb == ms.SelectedImbuement && raw > 0) ? raw * 1.02 : raw;
                            return (Imbuement: imb, Score: adj, Raw: raw);
                        })
                        .Where(c => c.Raw > 0 || (goalSpec?.DesiredEffect != null && c.Raw >= 0))
                        .OrderByDescending(c => c.Score)
                        .ThenBy(c => c.Imbuement.Data.LocalId, StringComparer.Ordinal)
                        .Select(c => c.Imbuement)
                        .FirstOrDefault();
                }

                if (bestImb != null)
                {
                    if (ms.SelectedImbuement != bestImb)
                        ms.SelectImbuement(bestImb.Data);
                    ManagedImbuements.Remove(ms);
                    if (ms.SelectedImbuement == bestImb)
                        ManagedImbuements.Add(ms, bestImb);
                }
                else if (ms.SelectedImbuement != null)
                {
                    bool managedAuto = ManagedImbuements.TryGetValue(ms, out var managed) && managed == ms.SelectedImbuement;
                    bool invalid = !ms.SelectedImbuement.IsAvailable
                        || !AutoContext.AreMet(ms.SelectedImbuement.UnlockRequirements)
                        || !HasImbuementRunesInInventory(ms, ms.SelectedImbuement);
                    if (invalid || managedAuto)
                    {
                        ms.DeselectImbuement();
                        ManagedImbuements.Remove(ms);
                    }
                }
            }
        }

        internal static IReadOnlyList<string> AllowedStanceIds(string skill) =>
            AutomationConfigStore.Settings.CombatAllowedStances?.GetValueOrDefault("MelvorBase:" + skill) is { Count: > 0 } ids
                ? ids : Array.Empty<string>();

        internal static int StancePolicyKey(string? skillId)
        {
            if (skillId == null) return 0;
            string local = skillId.StartsWith("MelvorBase:", StringComparison.Ordinal) ? skillId[11..] : skillId;
            return AllowedStanceIds(local).Aggregate(17, (hash, id) => unchecked(hash * 31 + id.GetHashCode(StringComparison.Ordinal)));
        }

        internal static double StanceXp(AttackStance stance, string skill) =>
            stance.ExperienceGain.Where(g => g.Component?.Entity?.LocalId == skill).Sum(g => Math.Max(0, g.ExperiencePerDamage));

        internal static string DescribeStance(AttackStance stance)
        {
            var gains = stance.ExperienceGain.Where(g => g.Component?.Entity != null && g.ExperiencePerDamage > 0).ToArray();
            double total = gains.Sum(g => g.ExperiencePerDamage);
            string split = total > 0 ? string.Join(", ", gains.GroupBy(g => g.Component.Entity.LocalId)
                .Select(g => $"{g.Key} {100 * g.Sum(x => x.ExperiencePerDamage) / total:0.#}%")) : "No training XP";
            return $"{stance.DisplayName?.Text ?? stance.LocalId} — {split}";
        }

        internal static AttackStance[] TrainingStances(StaticGameCache cache, string skill)
        {
            return cache.Game.Data.GetDataRegistryOutput<WeaponType>().GetAllObjects()
                .Where(type => type.Stances != null).SelectMany(type => type.Stances).DistinctBy(s => s.Id)
                .Where(s => StanceXp(s, skill) > 0)
                .OrderByDescending(s => StanceXp(s, skill)).ThenBy(s => s.Id, StringComparer.Ordinal).ToArray();
        }

        internal sealed record StanceAvailability(string Badge, string Reason);
        internal static StanceAvailability Availability(AutoContext ctx, AttackStance stance)
        {
            if (ctx.Combat is not { } combat || combat.Equipment == null)
                return new("?", "Combat loadout unavailable");
            bool Fits(WeaponCapability? weapon) => weapon?.Type?.Stances?.Contains(stance) == true;
            bool AmmoReady(WeaponCapability weapon) => weapon.RequiredAmmoType == null
                || combat.Equipment.IsAmmoEquipped(weapon.RequiredAmmoType)
                || (ctx.Cache.AllEquipmentItems?.Any(entry => entry.EqCap.AmmoType == weapon.RequiredAmmoType
                    && AutoContext.AreMet(entry.EqCap.Requirements)
                    && ctx.AvailableEquipmentCount(entry.Item, consumable: true) > 0) ?? false);
            var current = combat.Equipment.CurrentWeapon;
            var owned = new List<(WeaponCapability Weapon, string Name, bool Equipped)>();
            if (Fits(current.Weapon)) owned.Add((current.Weapon!, current.Item?.DisplayName?.Singular ?? "Default weapon", true));
            foreach (var entry in ctx.Cache.AllEquipmentItems ?? new())
                if (Fits(entry.WepCap) && AutoContext.AreMet(entry.EqCap.Requirements) && ctx.AvailableEquipmentCount(entry.Item) > 0)
                    owned.Add((entry.WepCap!, entry.Item.DisplayName?.Singular ?? entry.Item.LocalId, false));
            if (owned.Count == 0)
                return new("Weapon", "No compatible unlocked, unreserved weapon available in equipped slots or bank");
            var usable = owned.FirstOrDefault(entry => AmmoReady(entry.Weapon));
            if (usable.Weapon == null)
                return new("Ammo", "Compatible weapon owned, but required ammunition is missing or protected: " + owned[0].Name);
            if (stance.CombatStyle?.UsesSpells == true && combat.MagicSpells?.ActiveSpells.Values.Any(spell => spell.IsAvailable) != true)
                return new("Runes", "Compatible weapon owned, but no currently available spell/runes");
            return new("Ready", (usable.Equipped ? "Equipped: " : "Owned: ") + usable.Name + "; essential ammo/spell available");
        }

        internal static bool TrainsSelectedSkill(AttackStance? stance, string skill, ExperienceComponent? desired)
        {
            var allowed = AllowedStanceIds(skill);
            if (allowed.Count == 0) return TrainsOnlySelectedSkill(stance, skill, desired);
            return stance != null && StanceXp(stance, skill) > 0 && allowed.Contains(stance.Id, StringComparer.Ordinal);
        }

        private static AttackStance? ChooseStance(IEnumerable<AttackStance>? stances, CombatTargetProfile profile)
        {
            var allowed = stances?.Where(s => MatchesCombatStance(s, profile));
            return AllowedStanceIds(profile.FocusLocalId).Count == 0 ? allowed?.FirstOrDefault()
                : allowed?.OrderByDescending(s => StanceXp(s, profile.FocusLocalId)).ThenBy(s => s.Id, StringComparer.Ordinal).FirstOrDefault();
        }

        public static bool MatchesCombatStance(AttackStance stance, CombatTargetProfile profile)
        {
            if (profile.DesiredStance != null && stance != profile.DesiredStance) return false;
            if (profile.DesiredStyle != null && stance.CombatStyle != profile.DesiredStyle) return false;
            if (profile.GoalSpec?.RequiredSpell != null || profile.GoalSpec?.RequiredSpellBook != null
                || profile.GoalSpec?.RequiredImbuement != null)
            {
                if (!stance.CombatStyle.UsesSpells) return false;
            }
            return TrainsSelectedSkill(stance, profile.FocusLocalId, profile.DesiredExpComp);
        }

        internal static bool TrainsOnlySelectedSkill(AttackStance? stance, string skill, ExperienceComponent? desired)
        {
            if (desired == null || skill is "Hitpoints" or "Slayer" or "Prayer") return true;
            // Native shared-XP stances also award Attack/Defence even when only Strength is enabled.
            // Hitpoints and passive support XP are native side effects, not competing training stances.
            return stance != null && stance.ExperienceGain.Any(gain => gain.Component == desired)
                && !stance.ExperienceGain.Any(gain => gain.Component != desired
                    && gain.Component?.Entity?.LocalId is "Attack" or "Strength" or "Defence" or "Ranged" or "Magic");
        }

        public static string? GetGoalLoadoutIssue(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile)
        {
            var spec = profile.GoalSpec;
            if (spec?.RequiredEquippedItem is { } equipment && !combat.Equipment.IsItemEquipped(equipment))
                return $"Need equipped {equipment.DisplayName?.Singular ?? equipment.LocalId}";
            if (spec?.RequiredToolbeltItem is { } tool && combat.Toolbelt?.IsItemEquipped(tool) != true)
                return $"Need toolbelt {tool.DisplayName?.Singular ?? tool.LocalId}";
            if (spec?.NoWeaponRequired == true && combat.Equipment.CurrentWeapon.Item != null)
                return "Need unequipped weapon for task";
            var stance = combat.Player.Stats.AttackStance.Value;
            if (stance == null || !MatchesCombatStance(stance, profile))
                return "Need a stance that matches the combat goal";

            if (spec?.RequiredSpell is { } spell && (combat.MagicSpells?.SelectedSpell?.Data != spell
                || combat.MagicSpells.SelectedSpell.IsAvailable != true
                || !HasSpellRunesInInventory(combat.MagicSpells, combat.MagicSpells.SelectedSpell)))
                return "Need task spell and runes";
            if (spec?.RequiredSpellBook is { } book && combat.MagicSpells?.SelectedSpellBook?.Data != book)
                return "Need task spellbook";
            if (spec?.RequiredImbuement is { } imbuement && (combat.MagicSpells?.SelectedImbuement?.Data != imbuement
                || combat.MagicSpells.SelectedImbuement.IsAvailable != true
                || !HasImbuementRunesInInventory(combat.MagicSpells, combat.MagicSpells.SelectedImbuement)))
                return "Need task imbuement and runes";

            if (NeedsPrayer(spec))
            {
                var selected = combat.Prayer?.ActiveSlots.Values.Where(slot => slot.Selected != null)
                    .Select(slot => slot.Selected!).ToList();
                if (selected == null || selected.Count == 0) return "Need task prayer or prayer points";
                if (spec?.RequiredPrayer != null && !selected.Any(prayer => prayer.Data == spec.RequiredPrayer))
                    return "Need the required task prayer";
                if (spec?.PrayerCurrency != null && !selected.Any(prayer => prayer.Data.Cost.Currency == spec.PrayerCurrency))
                    return "Need a prayer that uses the task currency";
                long total = 0;
                foreach (var costs in selected.GroupBy(p => p.Data.Cost.Currency))
                {
                    long cost = costs.Sum(p => (long)p.Data.Cost.Quantity);
                    if (ctx.GetCurrencyCount(costs.Key) < cost) return "Need prayer points";
                    if (spec?.PrayerCurrency == null || spec.PrayerCurrency == costs.Key)
                        total += cost;
                }
                if (total < (spec?.MinTotalPrayerCost ?? 0)) return "Need higher-cost task prayers";
            }
            return null;
        }

        /// <summary>A gear swap needs a clear gain (2%, at least 0.01) over what is worn, so near-ties never flip.</summary>
        internal static bool ClearlyBetter(double candidate, double incumbent) =>
            double.IsNegativeInfinity(incumbent) ? candidate > incumbent : candidate > incumbent + Math.Max(0.01, Math.Abs(incumbent) * 0.02);

        public static void AutoEquipBestPerSlot(
            AutoContext ctx,
            CombatEntity combat,
            CombatTargetProfile profile,
            HashSet<EquipmentSlot>? protectedEquipSlots)
        {
            if (combat.ItemEquipping == null || ctx.Bank?.Inventory == null) return;

            double lightNeed = CombatLighting.OffhandNeed(ctx, combat, profile);
            bool permanentReady = CombatLighting.HasAdequatePermanent(ctx, combat, lightNeed);
            double GearScore(Item item, EquipmentCapability eq) => eq.Type?.LocalId == "Offhand"
                ? CombatLighting.OffhandScore(ctx, combat, profile, item, eq, lightNeed, permanentReady)
                : ScoreEquipmentItemForProfile(ctx.Cache, combat, item, eq, profile);

            var ownedEquipment = new List<(Item Item, EquipmentCapability EqCap, WeaponCapability? WepCap)>();
            foreach (var st in ctx.Bank.Inventory.Stacks)
            {
                if (st.Quantity <= 0 || st.IsLocked) continue;
                if (!st.Item.Capabilities.TryGet<EquipmentCapability>(out var eqCap) || !AutoContext.AreMet(eqCap.Requirements)) continue;
                if (CombatLighting.IsLantern(eqCap) && (!CombatLighting.LanternEligible(ctx, profile, lightNeed, permanentReady)
                    || CombatLighting.Spendable(ctx, st.Item) <= 0)) continue;
                if (ctx.AvailableEquipmentCount(st.Item) <= 0) continue;
                st.Item.Capabilities.TryGet<WeaponCapability>(out var wepCap);
                ownedEquipment.Add((st.Item, eqCap, wepCap));
            }

            bool HasAmmoInBankOrEquipped(AmmoType ammoType)
            {
                if (combat.Equipment.IsAmmoEquipped(ammoType)) return true;
                foreach (var (item, ac, _) in ownedEquipment)
                {
                    if (ac.AmmoType == ammoType && ctx.AvailableEquipmentCount(item, consumable: true) > 0)
                        return true;
                }
                return false;
            }

            var weaponSlotDef = ctx.Cache.WeaponSlotDef;
            var requiredItem = profile.GoalSpec?.RequiredEquippedItem;
            bool IsProtected(EquipmentSlot slot) => protectedEquipSlots?.Contains(slot) == true
                || (requiredItem != null && combat.Equipment.TryGetActiveSlot(slot, out var active)
                    && active?.Equipped?.Item == requiredItem);

            if (requiredItem != null && !combat.Equipment.IsItemEquipped(requiredItem)
                && ctx.AvailableEquipmentCount(requiredItem) > 0
                && requiredItem.Capabilities.TryGet<EquipmentCapability>(out var requiredEquipment)
                && AutoContext.AreMet(requiredEquipment.Requirements))
            {
                var slot = combat.Equipment.GetAvailableSlotsForItem(requiredItem)
                    .Select(candidate => candidate.Slot.Slot)
                    .FirstOrDefault(candidate => AutoContext.AreMet(candidate.UnlockRequirements) && !IsProtected(candidate)
                        && !combat.Equipment.GetSlotsBlockingEquip(requiredItem, candidate).Any(blocked => IsProtected(blocked.Slot)));
                if (slot != null) combat.ItemEquipping.EquipItem(requiredItem, 1, slot);
            }
            bool weaponProtected = weaponSlotDef != null && IsProtected(weaponSlotDef);

            // 0. If task demands NoWeaponEquippedCondition, honor it when safe
            if (profile.GoalSpec?.NoWeaponRequired == true && !weaponProtected && weaponSlotDef != null)
            {
                if (combat.Equipment.TryGetActiveSlot(weaponSlotDef, out var curWep) && curWep?.Equipped != null)
                    combat.ItemEquipping.UnequipSlot(weaponSlotDef);
            }
            else if (!weaponProtected)
            {
                var currentWeapon = combat.Equipment.CurrentWeapon;
                var currentType = currentWeapon.Weapon?.Type;
                bool currentHasAmmo = currentWeapon.Weapon?.RequiredAmmoType == null || HasAmmoInBankOrEquipped(currentWeapon.Weapon.RequiredAmmoType);
                var currentStance = currentHasAmmo
                    ? ChooseStance(currentType?.Stances, profile)
                    : null;

                // Compute best usable Offhand score so 1H Weapon + Offhand compares fairly against 2H Weapons!
                double bestUsableOffhandScore = 0;
                var offSlotDef = ctx.Cache.OffhandSlotDef;
                if (offSlotDef != null && AutoContext.AreMet(offSlotDef.UnlockRequirements)
                    && (protectedEquipSlots == null || !protectedEquipSlots.Contains(offSlotDef)))
                {
                    if (combat.Equipment.TryGetActiveSlot(offSlotDef, out var curOff) && curOff?.Equipped != null && curOff.Quantity > 0 && curOff.Equipped.Equipment.Type == offSlotDef.FitsType)
                        bestUsableOffhandScore = Math.Max(0, GearScore(curOff.Equipped.Item, curOff.Equipped.Equipment));
                    foreach (var (offItem, offEq, _) in ownedEquipment)
                    {
                        if (offEq.Type != offSlotDef.FitsType) continue;
                        if (offEq.OccupiesSlots?.Any(os => os.LocalId == "Weapon" || IsProtected(os)) == true) continue;
                        double offSc = GearScore(offItem, offEq);
                        if (offSc > bestUsableOffhandScore) bestUsableOffhandScore = offSc;
                    }
                }

                double EffectiveWeaponScore(Item wItem, EquipmentCapability wEq)
                {
                    double baseSc = ScoreEquipmentItemForProfile(ctx.Cache, combat, wItem, wEq, profile);
                    bool occupiesOffhand = wEq.OccupiesSlots != null
                        && wEq.OccupiesSlots.Any(os => os.LocalId.Equals("Offhand", StringComparison.OrdinalIgnoreCase));
                    return occupiesOffhand ? baseSc : baseSc + bestUsableOffhandScore;
                }

                double currentWepScore = double.NegativeInfinity;
                if (currentStance != null && weaponSlotDef != null && combat.Equipment.TryGetActiveSlot(weaponSlotDef, out var curWepSlot) && curWepSlot?.Equipped != null)
                    currentWepScore = EffectiveWeaponScore(curWepSlot.Equipped.Item, curWepSlot.Equipped.Equipment);

                Item? bestWeapon = null;
                AttackStance? bestStance = null;
                WeaponType? bestWepType = null;
                double bestWepScore = currentWepScore;

                foreach (var (item, eqCap, wCap) in ownedEquipment)
                {
                    if (wCap == null || wCap.Type == null) continue;
                    if (wCap.RequiredAmmoType != null && !HasAmmoInBankOrEquipped(wCap.RequiredAmmoType)) continue;
                    var st = ChooseStance(wCap.Type.Stances, profile);
                    if (st == null || !combat.Equipment.GetAvailableSlotsForItem(item).Any(candidate =>
                        AutoContext.AreMet(candidate.Slot.Slot.UnlockRequirements) && !IsProtected(candidate.Slot.Slot)
                        && !combat.Equipment.GetSlotsBlockingEquip(item, candidate.Slot.Slot).Any(blocked => IsProtected(blocked.Slot))))
                        continue;

                    double sc = EffectiveWeaponScore(item, eqCap);
                    if (ClearlyBetter(sc, bestWepScore))
                    {
                        bestWepScore = sc;
                        bestWeapon = item;
                        bestStance = st;
                        bestWepType = wCap.Type;
                    }
                }

                if (bestWeapon != null && bestStance != null && bestWepType != null)
                {
                    var slots = combat.Equipment.GetAvailableSlotsForItem(bestWeapon);
                    var avail = slots.FirstOrDefault(s => AutoContext.AreMet(s.Slot.Slot.UnlockRequirements)
                        && !IsProtected(s.Slot.Slot)
                        && !combat.Equipment.GetSlotsBlockingEquip(bestWeapon, s.Slot.Slot).Any(blocked => IsProtected(blocked.Slot)));
                    if (avail != null)
                    {
                        int quantity = bestWeapon.Capabilities.TryGet<EquipmentCapability>(out var bwEq) && bwEq.CanEquipQuantity
                            ? ctx.AvailableEquipmentCount(bestWeapon, consumable: true)
                            : 1;
                        if (quantity > 0)
                        {
                            combat.ItemEquipping.EquipItem(bestWeapon, quantity, avail.Slot.Slot);
                            if (combat.Equipment.CurrentWeapon.Item == bestWeapon)
                                combat.Player.SetSelectedStance(bestWepType, bestStance);
                        }
                    }
                }
                else
                {
                    if (weaponSlotDef != null
                        && combat.Equipment.TryGetActiveSlot(weaponSlotDef, out var heldWepSlot)
                        && heldWepSlot?.Equipped != null
                        && heldWepSlot.Equipped.Equipment.CanEquipQuantity && !ctx.IsBankItemLocked(heldWepSlot.Equipped.Item))
                    {
                        int topUp = ctx.AvailableEquipmentCount(heldWepSlot.Equipped.Item, consumable: true);
                        if (topUp > 0)
                            combat.ItemEquipping.EquipItem(heldWepSlot.Equipped.Item, topUp, weaponSlotDef);
                    }
                    if (currentStance != null && currentType != null && combat.Player.GetSelectedStance(currentType) != currentStance)
                        combat.Player.SetSelectedStance(currentType, currentStance);
                }
            }
            else
            {
                var currentWeapon = combat.Equipment.CurrentWeapon;
                var currentType = currentWeapon.Weapon?.Type;
                var st = ChooseStance(currentType?.Stances, profile);
                if (st != null && currentType != null && combat.Player.GetSelectedStance(currentType) != st)
                    combat.Player.SetSelectedStance(currentType, st);
            }

            // Equip matching Ammo for active weapon
            var eqWep = combat.Equipment.CurrentWeapon;
            AmmoType? reqAmmo = eqWep.Weapon?.RequiredAmmoType;
            var ammoSlotDef = ctx.Cache.AmmoSlotDef;
            if (reqAmmo != null && ammoSlotDef != null
                && !IsProtected(ammoSlotDef)
                && combat.Equipment.TryGetActiveSlot(ammoSlotDef, out var activeAmmoSlot))
            {
                Item? bestAmmo = activeAmmoSlot?.Equipped?.Item;
                double bestAmmoScore = (activeAmmoSlot?.Equipped != null && activeAmmoSlot.Equipped.Equipment.AmmoType == reqAmmo)
                    ? ScoreEquipmentItemForProfile(ctx.Cache, combat, activeAmmoSlot.Equipped.Item, activeAmmoSlot.Equipped.Equipment, profile)
                    : double.NegativeInfinity;

                foreach (var st in ctx.Bank.Inventory.Stacks)
                {
                    if (ctx.AvailableEquipmentCount(st.Item, consumable: true) <= 0) continue;
                    if (!st.Item.Capabilities.TryGet<EquipmentCapability>(out var ac) || !AutoContext.AreMet(ac.Requirements)) continue;
                    if (ac.AmmoType != reqAmmo) continue;
                    double sc = ScoreEquipmentItemForProfile(ctx.Cache, combat, st.Item, ac, profile);
                    if (ClearlyBetter(sc, bestAmmoScore))
                    {
                        bestAmmoScore = sc;
                        bestAmmo = st.Item;
                    }
                }
                if (bestAmmo != null)
                {
                    int qtyToEquip = ctx.AvailableEquipmentCount(bestAmmo, consumable: true);
                    if (qtyToEquip > 0) combat.ItemEquipping.EquipItem(bestAmmo, qtyToEquip, ammoSlotDef);
                }
            }

            // Equip best Armour, Offhand, Cape, Amulet, RingSlot1, RingSlot2 (respecting protected non-combat slots)
            bool offhandBlockedBy2H = false;
            if (weaponSlotDef != null && combat.Equipment.TryGetActiveSlot(weaponSlotDef, out var wepSlot) && wepSlot?.Equipped != null)
            {
                if (wepSlot.Equipped.Equipment.OccupiesSlots != null
                    && wepSlot.Equipped.Equipment.OccupiesSlots.Any(os => os.LocalId.Equals("Offhand", StringComparison.OrdinalIgnoreCase)))
                    offhandBlockedBy2H = true;
            }

            foreach (var slotDef in ctx.Cache.AllEquipmentSlots)
            {
                if (slotDef.LocalId == "Weapon" || slotDef.LocalId == "Ammo") continue;
                if (slotDef.LocalId == "Offhand" && offhandBlockedBy2H) continue;
                if (IsProtected(slotDef)) continue;
                if (!AutoContext.AreMet(slotDef.UnlockRequirements)) continue;
                if (!combat.Equipment.TryGetActiveSlot(slotDef, out var activeSlot) || activeSlot == null) continue;

                double currentScore = activeSlot.Equipped != null
                    ? GearScore(activeSlot.Equipped.Item, activeSlot.Equipped.Equipment)
                    : -0.01;

                Item? bestPiece = null;
                double bestScore = currentScore;

                foreach (var (item, eqCap, _) in ownedEquipment)
                {
                    if (eqCap.Type != slotDef.FitsType) continue;
                    if (ctx.AvailableEquipmentCount(item) <= 0) continue;
                    if (!combat.Equipment.GetAvailableSlotsForItem(item).Any(candidate => candidate.Slot.Slot == slotDef)) continue;
                    if (combat.Equipment.IsItemEquipped(item)
                        && !slotDef.LocalId.StartsWith("Ring", StringComparison.OrdinalIgnoreCase)) continue;

                    if (combat.Equipment.GetSlotsBlockingEquip(item, slotDef).Any(b => b.Slot != slotDef
                        && (b.Slot.LocalId == "Weapon" || IsProtected(b.Slot)))) continue;

                    double sc = GearScore(item, eqCap);
                    if (ClearlyBetter(sc, bestScore))
                    {
                        bestScore = sc;
                        bestPiece = item;
                    }
                }

                if (bestPiece != null)
                {
                    int quantity = bestPiece.Capabilities.TryGet<EquipmentCapability>(out var cap) && CombatLighting.IsLantern(cap)
                        ? CombatLighting.TransferQuantity(AutomationConfigStore.Settings.LanternStockTarget, 0, CombatLighting.Spendable(ctx, bestPiece))
                        : 1;
                    if (quantity > 0) combat.ItemEquipping.EquipItem(bestPiece, quantity, slotDef);
                }
            }
        }

        public static void CollectCombatFocusDemands(
            AutoContext ctx,
            GameEntity focusEntity,
            bool prayerEnabled,
            Action<Item, int> resolveSupply,
            Action<ActiveFiremakingRecipe, Currency, int> requestPrayerRecipe,
            bool includeSupport = true,
            bool includeUpgrades = true,
            bool applyUpgrades = true,
            bool includePrayerSupply = true)
        {
            var combat = ctx.Combat;
            if (!ctx.AutoPrepare || combat == null || ctx.Bank?.Inventory == null) return;

            var cached = ctx.Cache.CombatPreparationProfile;
            if (ctx.Cache.DeferredCombatPreparation is { } deferred && ModClock.UtcNow < deferred.Until
                && deferred.Profile.FocusLocalId == focusEntity.LocalId)
                cached = deferred.Profile;

            if (cached == null || cached.FocusLocalId != focusEntity.LocalId || cached.Task?.IsComplete == true)
            {
                var firstTask = AutoContext.GetOrderedCategories((focusEntity as IMasteryGuildEntity)?.MasteryGuild)
                    .Where(category => category.CompletedTasks < category.TotalTasks && AutoContext.AreMet(category.Category.Requirements))
                    .SelectMany(category => SkillAutomationHandlers.GetOrderedTasksForSkill(ctx, focusEntity, category)
                        .OrderBy(task => SkillAutomationHandlers.TaskKindTierOrder(AutoContext.ClassifyTaskForSkill(focusEntity, task))))
                    .FirstOrDefault(task => !task.IsComplete);
                var spec = ExtractCombatGoalSpec(combat, firstTask);
                var xp = (focusEntity as ILeveledEntity<ExperienceComponent>)?.Experience;
                if (spec.PlayerStance != null && !TrainsSelectedSkill(spec.PlayerStance, focusEntity.LocalId, xp))
                {
                    firstTask = null;
                    spec = new CombatGoalSpec();
                }
                cached = BuildProfile(ctx, combat, focusEntity.LocalId,
                    (focusEntity as ILeveledEntity<ExperienceComponent>)?.Experience,
                    spec.PlayerStance, spec.PlayerStyle, spec, spec.SpecificEnemy, spec.RequiredArea, firstTask);
            }
            var profile = cached;
            var goal = profile.GoalSpec;

            var reachable = new Dictionary<Item, bool>();
            bool CanProduce(Item item)
            {
                if (AutomationConfigStore.Settings.CombatBaseGearOnly && ctx.Cache.ItemUpgradeByOutput.ContainsKey(item)
                    && AutoContext.IsEquipmentUpgradeTarget(item)) return false;
                if (!reachable.TryGetValue(item, out bool canProduce))
                {
                    canProduce = !ctx.IsBankItemLocked(item)
                        && (includeUpgrades ? FocusSupplyPlanner.CanSupplyCombatGearProject(ctx, focusEntity.Id, item)
                            : FocusSupplyPlanner.CanSupplyCombatItem(ctx, focusEntity.Id, item));
                    reachable.Add(item, canProduce);
                }
                return canProduce;
            }

            var queued = new HashSet<Item>();
            void Queue(Item? item, int quantity, bool durable = false)
            {
                if (item == null || quantity <= 0 || ctx.IsBankItemLocked(item)
                    || (durable ? ctx.GetItemCount(item) > 0 : ctx.GetUsableItemCount(item) >= quantity)
                    || !CanProduce(item) || !queued.Add(item))
                    return;
                if (applyUpgrades && (TryCraftCombatUpgrade(ctx, combat, item, maintainStock: !durable)
                    || TryBuyShopCombatGear(ctx, combat, item, quantity, maintainStock: !durable)))
                    return;
                resolveSupply(item, quantity);
            }

            var potionControls = AutomationConfigStore.Controls(focusEntity.Id);
            bool routineConsumables = potionControls.UsePotions && potionControls.AutoLoadout
                && AutomationConfigStore.Settings.FocusSkillId == focusEntity.Id;
            // Required task equipment is assigned ahead of optional improvements.
            if (includeSupport && goal?.RequiredEquippedItem is { } equipment && !combat.Equipment.IsItemEquipped(equipment)
                && equipment.Capabilities.TryGet<EquipmentCapability>(out var reqEq) && AutoContext.AreMet(reqEq.Requirements))
                Queue(equipment, 1, durable: true);

            // Combat toolbelt and potions are equipped from owned stock only.

            bool spellStyle = profile.StyleKind == "Magic" || goal?.RequiredSpell != null
                || goal?.RequiredSpellBook != null || goal?.RequiredImbuement != null;
            double offhandScore = 0;
            if (ctx.Cache.OffhandSlotDef is { } offhand && AutoContext.AreMet(offhand.UnlockRequirements))
                offhandScore = ctx.Cache.AllEquipmentItems
                    .Where(item => item.EqCap.Type == offhand.FitsType && AutoContext.AreMet(item.EqCap.Requirements)
                        && item.EqCap.OccupiesSlots?.Any(slot => slot.LocalId == "Weapon") != true
                        && (combat.Equipment.IsItemEquipped(item.Item) || ctx.AvailableEquipmentCount(item.Item) > 0))
                    .Select(item => Math.Max(0, ScoreEquipmentItemForProfile(ctx.Cache, combat, item.Item, item.EqCap, profile)))
                    .DefaultIfEmpty(0).Max();
            bool HasAmmo(AmmoType? ammo) => ammo == null || combat.Equipment.IsAmmoEquipped(ammo)
                || ctx.Cache.AllEquipmentItems.Any(candidate => candidate.EqCap.AmmoType == ammo
                    && AutoContext.AreMet(candidate.EqCap.Requirements) && ctx.AvailableEquipmentCount(candidate.Item, consumable: true) > 0);
            bool CanPrepareAmmo(AmmoType? ammo) => HasAmmo(ammo) || (ammo != null && ctx.Cache.AllEquipmentItems.Any(candidate =>
                candidate.EqCap.AmmoType == ammo && AutoContext.AreMet(candidate.EqCap.Requirements) && CanProduce(candidate.Item)));

            var weapons = ctx.Cache.AllEquipmentItems
                .Where(item => item.WepCap?.Type?.Stances.Any(stance => MatchesCombatStance(stance, profile)) == true
                    && AutoContext.AreMet(item.EqCap.Requirements))
                .Select(item => (item.Item, item.EqCap, item.WepCap,
                    Score: ScoreEquipmentItemForProfile(ctx.Cache, combat, item.Item, item.EqCap, profile)
                        + (item.EqCap.OccupiesSlots?.Any(slot => slot.LocalId == "Offhand") == true ? 0 : offhandScore)))
                .OrderByDescending(item => item.Score).ThenBy(item => item.Item.Id, StringComparer.Ordinal).ToList();
            bool IsOwned(Item item) => combat.Equipment.IsItemEquipped(item) || ctx.AvailableEquipmentCount(item) > 0;
            var heldWeapon = weapons.FirstOrDefault(item => IsOwned(item.Item) && HasAmmo(item.WepCap?.RequiredAmmoType));
            var ammoFallback = weapons.FirstOrDefault(item => IsOwned(item.Item) && CanPrepareAmmo(item.WepCap?.RequiredAmmoType));
            var plannedWeapon = !includeUpgrades || goal?.NoWeaponRequired == true || goal?.RequiredEquippedItem?.Capabilities.TryGet<WeaponCapability>(out _) == true
                ? default
                : weapons.FirstOrDefault(item => item.Score > (heldWeapon.Item == null ? double.NegativeInfinity : heldWeapon.Score + 5)
                    && !IsOwned(item.Item) && CanPrepareAmmo(item.WepCap?.RequiredAmmoType) && CanProduce(item.Item));
            var plannedAmmo = (plannedWeapon.WepCap ?? heldWeapon.WepCap ?? ammoFallback.WepCap)?.RequiredAmmoType;
            if (goal?.RequiredEquippedItem?.Capabilities.TryGet<WeaponCapability>(out var exactWeapon) == true)
                plannedAmmo = exactWeapon.RequiredAmmoType;

            // Replenish launch blockers ahead of additional equipment.
            if (includeSupport && plannedAmmo != null && !spellStyle)
            {
                var ammoType = plannedAmmo;
                int equippedAmmo = 0;
                if (ctx.Cache.AmmoSlotDef is { } ammoSlot && combat.Equipment.TryGetActiveSlot(ammoSlot, out var active)
                    && active?.Equipped?.Equipment.AmmoType == ammoType)
                    equippedAmmo = active.Quantity;

                int reserveAmmo = equippedAmmo + ctx.Cache.AllEquipmentItems
                    .Where(item => item.EqCap.AmmoType == ammoType && AutoContext.AreMet(item.EqCap.Requirements)
                        && !ctx.IsBankItemLocked(item.Item))
                    .Sum(item => ctx.AvailableEquipmentCount(item.Item, consumable: true));
                if (reserveAmmo < 60)
                {
                    var ammo = ctx.Cache.AllEquipmentItems.Where(item => item.EqCap.AmmoType == ammoType
                        && AutoContext.AreMet(item.EqCap.Requirements))
                        .OrderByDescending(item => ScoreEquipmentItemForProfile(ctx.Cache, combat, item.Item, item.EqCap, profile))
                        .Select(item => item.Item).FirstOrDefault(CanProduce);
                    Queue(ammo, Math.Max(0, 240 - equippedAmmo));
                }
            }

            if (includeSupport && spellStyle && combat.MagicSpells != null)
            {
                var spell = combat.MagicSpells.ActiveSpells.Values.Where(candidate => AutoContext.AreMet(candidate.UnlockRequirements)
                    && IsSpellBookUnlocked(combat.MagicSpells, candidate.Book)
                    && (goal?.RequiredSpell == null || candidate.Data == goal.RequiredSpell)
                    && (goal?.RequiredSpellBook == null || candidate.Book == goal.RequiredSpellBook)
                    && EffectiveSpellRunes(candidate).All(cost =>
                        ctx.GetUsableItemCount(cost.Item) >= cost.Quantity || CanProduce(cost.Item)))
                    .OrderByDescending(candidate => candidate == combat.MagicSpells.SelectedSpell)
                    .ThenByDescending(candidate => ScoreSpellForProfile(ctx, combat, candidate, profile))
                    .FirstOrDefault();

                IEnumerable<(Item Item, int Quantity)> runeCosts = spell != null
                    ? EffectiveSpellRunes(spell)
                    : Enumerable.Empty<(Item, int)>();
                if (goal?.RequiredImbuement is { } reqImb
                    && combat.MagicSpells.ActiveImbuements != null
                    && combat.MagicSpells.ActiveImbuements.TryGetValue(reqImb, out var activeImb))
                {
                    runeCosts = runeCosts.Concat(EffectiveImbuementRunes(activeImb));
                }
                else if (goal?.RequiredImbuement is { } rawImb && rawImb.RuneCosts != null)
                {
                    runeCosts = runeCosts.Concat(rawImb.RuneCosts.Select(cost => (cost.Item, cost.Quantity)).Where(cost => cost.Item != null && cost.Quantity > 0));
                }

                foreach (var group in runeCosts.GroupBy(cost => cost.Item))
                {
                    long perCast = group.Sum(cost => (long)cost.Quantity);
                    if (perCast <= 0) continue;
                    long minBuffer = Math.Min(int.MaxValue, perCast * 24);
                    int targetRunes = (int)Math.Min(int.MaxValue, perCast * 80);
                    if (ctx.GetUsableItemCount(group.Key) < minBuffer)
                        Queue(group.Key, targetRunes);
                }
            }

            if (includeSupport && includePrayerSupply && (prayerEnabled || NeedsPrayer(goal)))
                PlanPrayerSupplies(ctx, combat, focusEntity, goal, requestPrayerRecipe,
                    (item, quantity) => Queue(item, quantity));

            // Routine lantern production belongs only to the focused combat support path.
            if (includeSupport && includePrayerSupply)
                CombatLighting.PlanReserve(ctx, combat, profile, CanProduce, (item, quantity) => Queue(item, quantity));

            if (!includeUpgrades) return;
            Queue(plannedWeapon.Item, 1, durable: true);

            // Buy or craft one meaningful upgrade per slot, with the weapon chosen first.
            var upgrades = new List<(Item Item, double Gain)>();
            var blockedSlots = new List<string>();
            var rareSkips = new List<string>();
            foreach (var slot in ctx.Cache.AllEquipmentSlots)
            {
                if (slot.LocalId is "Weapon" or "Ammo" || !AutoContext.AreMet(slot.UnlockRequirements)) continue;
                var candidates = ctx.Cache.AllEquipmentItems.Where(item => item.EqCap.Type == slot.FitsType
                    && item.WepCap == null && item.EqCap.AmmoType == null && !item.EqCap.CanEquipQuantity
                    && AutoContext.AreMet(item.EqCap.Requirements)
                    && (!item.EqCap.OccupiesSlots?.Any(blocked => blocked.LocalId == "Weapon") ?? true))
                    .Select(item => (item.Item,
                        Score: ScoreEquipmentItemForProfile(ctx.Cache, combat, item.Item, item.EqCap, profile))).ToList();
                double baseline = candidates.Where(item => combat.Equipment.IsItemEquipped(item.Item)
                        || ctx.AvailableEquipmentCount(item.Item) > 0)
                    .Select(item => item.Score).DefaultIfEmpty(0).Max();
                var better = candidates.Where(item => item.Score > baseline + 5).OrderByDescending(item => item.Score).ToList();
                var best = better.FirstOrDefault(item => CanProduce(item.Item));
                if (best.Item != null) upgrades.Add((best.Item, best.Score - baseline));
                else if (better.Count > 0)
                {
                    blockedSlots.Add(slot.LocalId);
                    var topRare = better.Select(item => (item.Item, Source: FocusSupplyPlanner.FindRareBlockedSource(
                        ctx, focusEntity.Id, item.Item, nonCombatOnly: true)))
                        .FirstOrDefault(pair => pair.Source != null);
                    if (topRare.Item != null)
                    {
                        string note = FocusSupplyPlanner.FormatTooRareNote(topRare.Item, topRare.Source);
                        rareSkips.Add(note);
                        ctx.Cache.AddRareNote(topRare.Item, note);
                    }
                }
            }
            // Logged only when the plan changes. Blocked slots are named without their item, since the best
            // item there can change with the enemy while still being something no helper can make.
            string gearPlan = focusEntity.LocalId + ": "
                + (upgrades.Count == 0 ? "nothing better to make" : string.Join(", ", upgrades.OrderByDescending(item => item.Gain).Select(item => item.Item.LocalId)))
                + (blockedSlots.Count > 0 ? " | better gear no helper can make yet: " + string.Join(", ", blockedSlots) : "")
                + (rareSkips.Count > 0 ? " | " + string.Join(", ", rareSkips) : "");
            if (gearPlan != ctx.Cache.LastGearPlanLog)
            {
                ctx.Cache.LastGearPlanLog = gearPlan;
                Melvor2MultiSkill.ModLogger.Info("Gear plan for " + gearPlan);
            }
            foreach (var upgrade in upgrades.OrderByDescending(item => item.Gain)
                .Take(AutomationConfigStore.Settings.FocusSkillId == focusEntity.Id ? int.MaxValue : 3))
                Queue(upgrade.Item, 1, durable: true);

            // ManageCombatToolbelt equips and replenishes existing bank stock; never queue manufacture here.
        }

        private static void PlanPrayerSupplies(
            AutoContext ctx, CombatEntity combat, GameEntity focusEntity, CombatGoalSpec? goal,
            Action<ActiveFiremakingRecipe, Currency, int> requestPrayerRecipe, Action<Item, int> requestBones)
        {
            var currency = GetPrayerCurrency(combat, goal);
            if (currency == null) return;
            int buffer = PrayerBuffer(goal);
            BuryForPrayerBuffer(ctx, currency, buffer, goal?.RequiredItem);
            if (ctx.GetCurrencyCount(currency) >= buffer / 2) return;

            var firemaking = ctx.Cache.Firemaking;
            var settings = AutomationConfigStore.Settings;
            var recipe = !settings.AutoBurnBlessedFuel || firemaking == null || !FocusSupplyPlanner.CanAssignCombatHelper(ctx, firemaking.Id)
                ? null : firemaking.Action.ActiveRecipes.Values
                .Where(candidate => candidate.Recipe.CurrencyReward?.Currency == currency
                    && candidate.Recipe.CurrencyReward.Quantity > 0
                    && PrayerFuelAllowed(candidate, settings)
                    && SkillAutomationHandlers.CheckRecipeUnlocked(candidate.Recipe.Requirements,
                        candidate.Recipe.DisplayRequirements, candidate.Recipe.ShowInMilestones,
                        candidate.Category?.Requirements, candidate.Category?.DisplayRequirements)
                    && FocusSupplyPlanner.HasReachableNonCombatSupply(ctx, focusEntity.Id, SkillAutomationHandlers.GetCraftingItemCosts(candidate)))
                .OrderByDescending(candidate => SkillAutomationHandlers.GetCraftingItemCosts(candidate)
                    .All(cost => ctx.GetSpendableItemCount(cost.Item) >= cost.Quantity))
                .ThenByDescending(candidate => candidate.Recipe.CurrencyReward!.Quantity / Math.Max(0.2, candidate.Stats.Interval.Value))
                .FirstOrDefault();
            if (recipe != null)
            {
                requestPrayerRecipe(recipe, currency, buffer);
                return;
            }

            if (!AutomationConfigStore.Settings.BuryBonesForPrayer) return;
            var bones = ctx.Cache.ItemByLocalId.Values
                .Where(item => !ctx.IsBankItemLocked(item) && item != goal?.RequiredItem && AutomationConfigStore.AutoBuryAllowed(item)
                    && item.Capabilities.TryGet<BuryCapability>(out var bury) && bury.CurrencyGain.Currency == currency
                    && bury.CurrencyGain.Quantity > 0)
                .Select(item => (Item: item, Value: item.Capabilities.Get<BuryCapability>()!.CurrencyGain.Quantity))
                .OrderByDescending(item => item.Value)
                .FirstOrDefault(item => FocusSupplyPlanner.CanSupplyCombatItem(ctx, focusEntity.Id, item.Item));
            if (bones.Item != null)
            {
                int reserve = ctx.Cache.StaticUpgradeMaxQty.TryGetValue(bones.Item, out int required) ? required : 0;
                if (ctx.Cache.StaticRecipeInputItems.Contains(bones.Item) || ctx.Cache.StaticShopInputItems.Contains(bones.Item))
                    reserve = Math.Max(reserve, 10);
                int count = (int)Math.Clamp(Math.Ceiling((buffer - ctx.GetCurrencyCount(currency)) / (double)bones.Value), 1, 200);
                requestBones(bones.Item, count + reserve);
            }
        }

        internal static bool PrayerFuelAllowed(ActiveFiremakingRecipe recipe, AutomationSettings settings) =>
            settings.AutoBurnBlessedFuel && SkillAutomationHandlers.GetCraftingItemCosts(recipe)
                .All(cost => settings.AutoBurnExcludedFuel?.Contains(cost.Item.Id) != true);

        public static readonly HashSet<string> CombatIdsSet = new(StringComparer.OrdinalIgnoreCase)
        {
            "Attack", "Strength", "Defence", "Hitpoints", "Ranged", "Magic", "Prayer", "Slayer",
            "MelvorBase:Attack", "MelvorBase:Strength", "MelvorBase:Defence", "MelvorBase:Hitpoints",
            "MelvorBase:Ranged", "MelvorBase:Magic", "MelvorBase:Prayer", "MelvorBase:Slayer"
        };
    }
}
