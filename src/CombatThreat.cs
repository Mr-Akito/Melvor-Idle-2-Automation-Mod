#nullable enable
using System;
using System.Collections.Generic;
using GamesByMalcs.Melvor2.Components.CombatLevels;
using GamesByMalcs.Melvor2.Components.CombatStats;
using GamesByMalcs.Melvor2.Entities.Combat;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// what an enemy does to the player, from the game's own combat formulas (wikily.gg "Combat", each checked against
    /// the in-game Your Stats / monster screens): the enemy's accuracy against the player's evasion for the enemy's stance,
    /// the combat triangle and elements, and the player's Protection-based resistance against the enemy's Power. Before this
    /// the safety checks used the raw max hit minus 10% of flat Armour (0 for most gear), so ordinary armour never counted.
    /// </summary>
    internal readonly record struct ThreatEstimate(
        int MaxHit, int RawMaxHit, double HitChance, double Resistance, double DamagePerSecond, double AttackSeconds);

    internal static class CombatThreat
    {
        internal const double ResistanceCap = 0.70;

        internal static string StyleKind(CombatStyle? style) => style == null ? ""
            : style.UsesSpells ? "Magic" : style.LocalId is "Melee" or "Ranged" or "Magic" ? style.LocalId : style.LocalId;

        /// <summary>+1 when the attacker's style beats the defender's (Melee > Ranged > Magic > Melee), -1 when it loses.</summary>
        internal static int Triangle(CombatStyle? attacker, CombatStyle? defender)
        {
            string a = StyleKind(attacker), d = StyleKind(defender);
            if (a.Length == 0 || d.Length == 0 || a == d) return 0;
            bool wins = (a, d) is ("Melee", "Ranged") or ("Ranged", "Magic") or ("Magic", "Melee");
            bool loses = (a, d) is ("Ranged", "Melee") or ("Magic", "Ranged") or ("Melee", "Magic");
            return wins ? 1 : loses ? -1 : 0;
        }

        /// <summary>Max hit factor from elements: Air > Earth > Water > Fire > Air, +15% / -15%; Neutral or unknown 1.</summary>
        internal static double ElementFactor(Element? attacker, Element? defender)
        {
            string a = attacker?.LocalId ?? "", d = defender?.LocalId ?? "";
            if ((a, d) is ("Air", "Earth") or ("Earth", "Water") or ("Water", "Fire") or ("Fire", "Air")) return 1.15;
            if ((a, d) is ("Earth", "Air") or ("Water", "Earth") or ("Fire", "Water") or ("Air", "Fire")) return 0.85;
            return 1.0;
        }

        /// <summary>Damage reduction: Protection / (attacker Power + Protection), at most 70%, then x1.15 with the triangle
        /// on the defender's side or x0.85 against it.</summary>
        internal static double Resistance(double protection, double attackerPower, int defenderTriangle)
        {
            if (protection <= 0) return 0;
            double res = Math.Min(ResistanceCap, protection / Math.Max(1.0, attackerPower + protection));
            if (defenderTriangle > 0) res *= 1.15;
            else if (defenderTriangle < 0) res *= 0.85;
            return Math.Clamp(res, 0, 0.95);
        }

        private static double Level(IReadOnlyDictionary<CombatLevel, int> levels, IEnumerable<CombatLevelRatio>? ratios)
        {
            double level = 0;
            if (ratios != null)
                foreach (var ratio in ratios)
                    level += (levels.TryGetValue(ratio.Level, out int value) ? value : 1) * ratio.Ratio;
            return level;
        }

        private static double StatTotal(Enemy enemy, CombatStat? stat)
        {
            if (stat == null || enemy.Stats?.Stats == null) return 0;
            double total = 0;
            foreach (var value in enemy.Stats.Stats)
                if (value.Stat == stat) total += value.Value;
            return total;
        }

        /// <summary>An enemy's accuracy rating for one of its stances: (weighted level + 9) x (stance accuracy bonus + 64).</summary>
        internal static double EnemyAccuracy(Enemy enemy, AttackStance stance) =>
            Math.Max(1, Math.Floor((Level(enemy.Levels, stance.CombatStyle?.AccuracyRatingLevels) + 9)
                * (StatTotal(enemy, stance.AccuracyStat) + 64)));

        /// <summary>The enemy's max hit for one stance from the game's formula, before modifiers (0 if unknown).</summary>
        internal static int EnemyStanceMaxHit(Enemy enemy, AttackStance stance)
        {
            var formula = stance.CombatStyle?.MaxHitFormula;
            double level;
            switch (formula)
            {
                case StrengthBonusMaxHitFormula strength:
                    level = Level(enemy.Levels, strength.Levels);
                    return (int)Math.Floor(22 + level + (level + 17) * StatTotal(enemy, strength.StrengthBonusStat) / 64.0);
                case DamageBonusMaxHitFormula damage:
                    level = Level(enemy.Levels, damage.Levels);
                    return (int)Math.Floor(StatTotal(enemy, damage.MaxHitStat) * (1 + StatTotal(enemy, damage.DamageBonusStat))
                        * (1 + (level + 1) / 200.0));
                default:
                    return 0;
            }
        }

        /// <summary>
        /// The enemy against the player as equipped now. <paramref name="rawMaxHit"/> is the mod's cached worst single attack
        /// (formula or the live value seen in a fight, multi-hit included); an element advantage raises it (never lowered, to
        /// stay conservative), then the player's resistance (with the triangle) reduces it, rounded up.
        /// </summary>
        internal static ThreatEstimate Incoming(CombatEntity combat, Enemy enemy, int rawMaxHit, double attackSeconds)
        {
            var stats = combat.Player.Stats;
            var playerStyle = stats.CombatStyle.Value;
            var playerElement = stats.Element.Value;
            var evasions = stats.EvasionRatings.Dict;
            double totalWeight = 0, hitWeighted = 0;
            int bestTriangle = int.MinValue;
            CombatStyle? enemyStyle = null;
            var stances = enemy.Stances?.Items;
            if (stances != null)
                foreach (var weighted in stances)
                {
                    var stance = weighted?.Stance;
                    if (stance == null || weighted!.Weight <= 0) continue;
                    double evasion = evasions.TryGetValue(stance, out var node) ? node.Value : 0;
                    hitWeighted += weighted.Weight * CombatTiming.HitChance(EnemyAccuracy(enemy, stance), evasion);
                    totalWeight += weighted.Weight;
                    int triangle = Triangle(stance.CombatStyle, playerStyle);
                    if (triangle > bestTriangle) { bestTriangle = triangle; enemyStyle = stance.CombatStyle; }
                }
            double hitChance = totalWeight > 0 ? hitWeighted / totalWeight : 1.0;
            int enemyTriangle = bestTriangle == int.MinValue ? 0 : bestTriangle;
            // The triangle only changes the player's own numbers (resistance x0.85 when the enemy's style beats the player's);
            // checked against the monster screen: Will o Wisp 133 raw -> "Max Hit 77" = 133 x (1 - 0.415). Elements can raise it.
            double boost = Math.Max(1.0, ElementFactor(enemy.Element, playerElement));
            int boosted = Math.Max(1, (int)Math.Ceiling(Math.Max(1, rawMaxHit) * boost));

            var damageType = enemy.DamageType;
            double protection = damageType != null && stats.ProtectionRatings.Dict.TryGetValue(damageType, out var prot) ? prot.Value : 0;
            double power = damageType != null ? enemy.Stats?.GetPowerRatingTotal(damageType) ?? 0 : 0;
            double resistance = Resistance(protection, power, -enemyTriangle);
            int maxHit = Math.Max(1, (int)Math.Ceiling(boosted * (1 - resistance)));
            double seconds = attackSeconds > 0 ? attackSeconds : 2.4;
            double averageHit = Math.Max(1, (1 + boosted) / 2.0 * (1 - resistance));
            return new ThreatEstimate(maxHit, rawMaxHit, hitChance, resistance, hitChance * averageHit / seconds, seconds);
        }
    }
}
