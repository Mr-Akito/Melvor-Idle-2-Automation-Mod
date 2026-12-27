#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.CombatAreas;
using GamesByMalcs.Melvor2.Entities.Combat;

namespace Melvor2MultiSkillMod.Automation
{
    internal readonly record struct CombatEstimate(double Seconds, double DamagePerSecond, double MaxDamage)
    {
        public double Rate(double reward) => reward > 0 && double.IsFinite(Seconds) ? reward / Math.Max(1, Seconds) : 0;
    }

    internal static class CombatTiming
    {
        public const double TrainingLimitSeconds = 90;
        public const double ObjectiveLimitSeconds = 180;
        public const double SlowFightSeconds = 240;

        public static double HitChance(double accuracy, double evasion)
        {
            if (accuracy <= 0) return 0;
            if (evasion <= 0) return 1;
            return accuracy < evasion ? accuracy / (2 * evasion) : 1 - evasion / (2 * accuracy);
        }

        /// <summary>Mean of max(1, x - armour) for x uniform in [low, high]: a landed hit always deals at least 1.</summary>
        internal static double MeanHit(double low, double high, double armour)
        {
            low -= armour;
            high -= armour;
            if (high <= 1) return 1;
            if (low >= 1) return (low + high) / 2;
            return 1 + (high - 1) * (high - 1) / (2 * (high - low));
        }

        /// <summary>
        /// Expected landed hits until <paramref name="health"/> is used up by uniform hits in [low, high]: H / mean plus the
        /// average overkill of the last hit (renewal theory: E[X^2] / (2 mean^2)). Dividing HP by the mean hit alone, as
        /// previously, promised a 60 HP enemy in 1.3 hits of 1-90 when it takes 2.0.
        /// </summary>
        internal static double ExpectedHits(double health, double low, double high, double healPerHit = 0)
        {
            double mean = MeanHit(low, high, 0);
            double net = mean - Math.Max(0, healPerHit);
            if (net <= 0) return double.PositiveInfinity;
            if (health <= low) return 1;
            if (high - low < 1e-6) return Math.Ceiling(health / net);
            double square = (low * low + low * high + high * high) / 3;
            double survivesFirst = Math.Clamp((health - low) / (high - low), 0, 1);
            return Math.Max(1 + survivesFirst, health / net + square / (2 * mean * mean));
        }

        /// <summary>
        /// expected fight length from the game's own damage rules (CharacterComponent.PerformAttack and
        /// ModifyAttackDamage), checked against real fights by the native "fight-audit" mode:
        /// damage x (1 - <paramref name="resistance"/>) x (1 - ward left / full ward) - armour, at least 1. Ward is a hit
        /// counter: each landed hit removes 1 (2 with double ward damage). Armour stops counting for the rest of the fight
        /// once one hit still deals at least the armour value after it.
        /// </summary>
        public static CombatEstimate Estimate(
            double minHit, double maxHit, double hitChance, double attackSeconds,
            double health, double ward, double armour, double spawnSeconds,
            double damageMultiplier = 1, double healingPerSecond = 0,
            double resistance = 0, double fullWard = 0, double doubleWardChance = 0)
        {
            if (hitChance <= 0 || attackSeconds <= 0 || maxHit <= 0)
                return new CombatEstimate(double.PositiveInfinity, 0, 0);

            double chance = Math.Clamp(hitChance, 0, 1);
            double factor = Math.Max(0, damageMultiplier) * (1 - Math.Clamp(resistance, 0, 0.99));
            double low = Math.Clamp(minHit, 0, maxHit) * factor;
            double high = maxHit * factor;
            armour = Math.Max(0, armour);
            ward = Math.Max(0, ward);
            fullWard = Math.Max(ward, fullWard);
            double healPerHit = Math.Max(0, healingPerSecond) * attackSeconds / chance;
            double startHealth = Math.Max(1, health), left = startHealth;
            double intactShare = armour > 0 ? 1 : 0;
            double hits = 0;
            // Step through the hits while ward or intact armour still changes the damage; then the rest in one go.
            const int MaxSteps = 600;
            while (left > 0 && hits < MaxSteps && (ward > 0 || intactShare > 0.01))
            {
                double share = ward > 0 ? 1 - ward / fullWard : 1;
                double lo = low * share, hi = high * share;
                double damage = intactShare > 0
                    ? intactShare * MeanHit(lo, hi, armour) + (1 - intactShare) * MeanHit(lo, hi, 0) : MeanHit(lo, hi, 0);
                double breaks = intactShare <= 0 || hi < 2 * armour ? 0
                    : hi - lo < 1e-9 ? 1 : Math.Clamp((hi - 2 * armour) / (hi - lo), 0, 1);
                if (ward <= 0 && breaks <= 0) break; // armour never breaks: constant damage from here on
                left = Math.Min(startHealth, left - damage + healPerHit);
                intactShare *= 1 - breaks;
                ward = Math.Max(0, ward - 1 - Math.Clamp(doubleWardChance, 0, 1));
                hits++;
            }
            if (left > 0)
            {
                bool stuckArmour = intactShare > 0.01;
                double finish = stuckArmour
                    ? ExpectedHits(left, Math.Max(1, low - armour), Math.Max(1, high - armour), healPerHit)
                    : ExpectedHits(left, Math.Max(1, low), Math.Max(1, high), healPerHit);
                hits += finish;
            }
            double maxDamage = Math.Max(1, high >= 2 * armour ? high : high - armour);
            if (!double.IsFinite(hits)) return new CombatEstimate(double.PositiveInfinity, 0, maxDamage);
            double fighting = Math.Max(1, hits) / chance * attackSeconds;
            return new CombatEstimate(Math.Max(0, spawnSeconds) + fighting, startHealth / fighting, maxDamage);
        }

        public static bool IsWorthStarting(double seconds, bool objective, double timeLimitSeconds = 0)
        {
            double limit = objective ? ObjectiveLimitSeconds : TrainingLimitSeconds;
            if (timeLimitSeconds > 0) limit = Math.Min(limit, timeLimitSeconds);
            return double.IsFinite(seconds) && seconds <= limit;
        }

        public static bool ShouldRecover(double elapsed, int startHealthAndWard, int remaining, double forecast,
            double acceptedSeconds = 0)
        {
            // A fight accepted as slow on purpose (nothing faster is available yet) may run up to twice its estimate
            // and may go five minutes between hits before it counts as stuck.
            double slowLimit = Math.Max(SlowFightSeconds, 2 * Math.Max(0, acceptedSeconds));
            double noDamageLimit = acceptedSeconds > 0 ? Math.Max(60, Math.Min(acceptedSeconds, 300)) : 60;
            if (elapsed < 40 || remaining <= 0 || forecast <= slowLimit)
                return false;

            int progress = startHealthAndWard - remaining;
            return progress <= 0 ? elapsed >= noDamageLimit : elapsed * remaining / progress > slowLimit;
        }

        /// <summary>
        /// When no target is fast enough, a plain training fight that can still land the hits a goal needs is better
        /// than idling: combat XP follows damage dealt, so a slow fight still trains. Explicit kill-time limits from a
        /// goal, and fights with no effective damage, are never relaxed.
        /// </summary>
        public static bool CanTrainSlowly(double seconds, double maxDamage, double minSingleHit, double timeLimitSeconds) =>
            double.IsFinite(seconds) && seconds > 0 && timeLimitSeconds <= 0 && maxDamage >= minSingleHit;

        public static string FormatSeconds(double seconds)
        {
            if (!double.IsFinite(seconds)) return "no effective damage";
            if (seconds < 60) return $"~{Math.Ceiling(seconds):0}s";
            return $"~{seconds / 60:0.#}m";
        }
    }

    internal readonly record struct CombatProgressSample(DateTime Started, int HealthAndWard);

    /// <summary>
    /// how long finished fights really took compared with the model, per enemy. Enemy passives (damage negation,
    /// healing, stuns, slows) are not in the model, so an enemy that keeps taking longer is ranked by its real pace. A
    /// result counts like <see cref="PriorFights"/> extra fights that matched the model, and older fights fade. Bounded by the
    /// number of enemies in the game; kept for the session only.
    /// </summary>
    internal sealed class KillTimeMemory
    {
        internal const double PriorFights = 4;
        private const double Keep = 0.96;
        private sealed class Tally { public double Measured, Predicted, Fights; }
        private readonly Dictionary<Enemy, Tally> _tallies = new();
        private Enemy? _enemy;
        private DateTime _started;
        private bool _interrupted;

        internal int Count => _tallies.Count;

        internal void Begin(Enemy? enemy, DateTime now)
        {
            _enemy = enemy;
            _started = now;
            _interrupted = false;
        }

        /// <summary>Paused or left mid-fight: its time says nothing about the enemy.</summary>
        internal void Interrupt() => _interrupted = true;

        internal void Finish(Enemy? enemy, DateTime now, double spawnSeconds, Func<double> predictedSeconds)
        {
            if (enemy == null || !ReferenceEquals(enemy, _enemy) || _interrupted) { _enemy = null; return; }
            _enemy = null;
            double measured = (now - _started).TotalSeconds;
            // Quicker than the spawn delay means the game was catching up faster than real time.
            if (measured <= spawnSeconds || measured > 1800) return;
            double predicted = predictedSeconds();
            if (!double.IsFinite(predicted) || predicted <= 0) return;
            Record(enemy, measured, predicted);
        }

        internal void Record(Enemy enemy, double measured, double predicted)
        {
            if (!_tallies.TryGetValue(enemy, out var tally)) _tallies[enemy] = tally = new Tally();
            tally.Measured = tally.Measured * Keep + measured;
            tally.Predicted = tally.Predicted * Keep + predicted;
            tally.Fights = tally.Fights * Keep + 1;
        }

        internal double Correction(Enemy enemy)
        {
            if (!_tallies.TryGetValue(enemy, out var tally) || tally.Fights < 2) return 1;
            return Blend(tally.Measured, tally.Predicted, tally.Fights);
        }

        internal static double Blend(double measured, double predicted, double fights)
        {
            if (fights <= 0 || predicted <= 0 || !double.IsFinite(measured)) return 1;
            double prior = PriorFights * predicted / fights;
            return Math.Clamp((measured + prior) / (predicted + prior), 0.4, 5);
        }
    }

    internal sealed class CombatPerformance
    {
        private readonly CombatEntity _combat;
        private readonly AttackStance? _stance;
        private readonly double _minHit;
        private readonly double _maxHit;
        private readonly double _attackSeconds;
        private readonly double _accuracy;
        private readonly double _spawnSeconds;
        private readonly double _damageMultiplier;
        private readonly double _power;
        private readonly double _doubleWard;
        private readonly double _targetElement;

        private readonly KillTimeMemory? _killTimes;

        public CombatPerformance(CombatEntity combat) : this(combat, null) { }

        public CombatPerformance(CombatEntity combat, KillTimeMemory? killTimes)
        {
            _combat = combat;
            _killTimes = killTimes;
            var stats = combat.Player.Stats;
            _stance = stats.AttackStance.Value;
            double baseMin = stats.MinHit.Value;
            double baseMax = stats.MaxHit.Value;
            double attackMs = Math.Max(50.0, stats.AttackInterval.Value);

            var attackResult = ComputeExpectedAttackProfile(combat);
            // A multi-hit attack is several smaller hits in the time of one attack (each lands, and wears ward, separately).
            double hitsPerAttack = Math.Max(1, attackResult.HitsPerAttack);
            _minHit = baseMin * attackResult.DamageScale / hitsPerAttack;
            _maxHit = baseMax * attackResult.DamageScale / hitsPerAttack;
            _attackSeconds = Math.Max(0.05, (attackMs + attackResult.ExtraIntervalMs) / 1000.0 / hitsPerAttack);
            _accuracy = stats.AccuracyRating.Value;
            _spawnSeconds = Math.Max(0, combat.Action.Stats.SpawnInterval.Value) / 1000.0;
            _damageMultiplier = Math.Max(0, 1 + stats.PercentDamageDealt.Total.Value)
                * (1 + stats.CriticalHitChance.Value * Math.Max(0, stats.CriticalHitMultiplier.Value - 1));
            _power = combat.Player.DamageType is { } damageType && stats.PowerRatings.Dict.TryGetValue(damageType, out var power) ? power.Value : 0;
            _doubleWard = Math.Clamp(stats.DoubleWardDamageChance.Total.Value, 0, 1);
            // During a fight the player's max hit already holds the bonus against the current enemy's element.
            _targetElement = combat.Player.HasTarget && combat.Enemy.Enemy is { } fighting
                ? CombatThreat.ElementFactor(stats.Element.Value, fighting.Element) : 1;
        }

        /// <summary>The enemy's share of damage resisted: its Protection against the player's Power (at most 70%).</summary>
        private double EnemyResistance(Enemy enemy)
        {
            if (_combat.Player.DamageType is not { } damageType || enemy.Stats == null) return 0;
            int triangle = 0;
            if (enemy.Stances?.Items is { } stances)
                foreach (var weighted in stances)
                    if (weighted?.Stance?.CombatStyle is { } style)
                    {
                        triangle = CombatThreat.Triangle(style, _combat.Player.Stats.CombatStyle.Value);
                        break;
                    }
            return CombatThreat.Resistance(enemy.Stats.GetProtectionRatingTotal(damageType), _power, triangle);
        }

        private static (double DamageScale, double ExtraIntervalMs, double HitsPerAttack) ComputeExpectedAttackProfile(CombatEntity combat)
        {
            if (combat.MagicSpells?.CanUseSpells == true && combat.MagicSpells.SelectedSpell?.AttackOverride is { } spellAttack)
            {
                var (atkMult, spellHits, extraDelay, _) = SummarizeAttack(spellAttack);
                return (atkMult > 0 ? atkMult : 1.0, extraDelay, spellHits);
            }

            var attacks = combat.Equipment?.GetAllAttacks();
            if (attacks == null || attacks.Count == 0) return (1.0, 0.0, 1.0);

            double totalChance = 0;
            foreach (var ac in attacks)
            {
                if (ac?.Attack != null && ac.Chance > 0)
                    totalChance += ac.Chance;
            }
            if (totalChance <= 0) return (1.0, 0.0, 1.0);

            double norm = totalChance > 1.0 ? 1.0 / totalChance : 1.0;
            double defaultChance = totalChance < 1.0 ? 1.0 - totalChance : 0.0;
            double dmgScale = defaultChance;
            double extraMs = 0.0;
            double hits = defaultChance;

            foreach (var ac in attacks)
            {
                if (ac?.Attack == null || ac.Chance <= 0) continue;
                double w = ac.Chance * norm;
                var (atkMult, hitCount, extraDelay, _) = SummarizeAttack(ac.Attack);
                dmgScale += w * (atkMult > 0 ? atkMult : 1.0);
                extraMs += w * extraDelay;
                hits += w * hitCount;
            }
            return (Math.Max(0.1, dmgScale), Math.Max(0.0, extraMs), Math.Max(1.0, hits));
        }

        internal static (double DamageMultiplier, int HitCount, double ExtraIntervalMs, double DirectFlatDamage) SummarizeAttack(Attack attack)
        {
            double mult = 0;
            double flat = 0;
            int hitCount = 0;
            double delayMs = 0;
            if (attack.Hits == null || attack.Hits.Count == 0)
                return (1.0, 1, 0, 0);

            foreach (var hit in attack.Hits)
            {
                int count = Math.Max(1, hit.Count);
                if (hit.Interval > 0)
                    delayMs += hit.Interval * (hitCount == 0 && count == 1 ? 0 : Math.Max(1, count));
                hitCount += count;
                if (hit.Damage == null) continue;
                foreach (var dmg in hit.Damage)
                {
                    if (dmg.Character != AttackCharacter.Attacker || dmg.Formula == null) continue;
                    if (dmg.Formula is NormalDamageFormula ndf)
                        mult += count * ndf.Percent;
                    else if (dmg.Formula is FixedDamageFormula fdf)
                        flat += count * fdf.Damage;
                }
            }
            return (mult > 0 ? mult : 1.0, Math.Max(1, hitCount), delayMs, flat);
        }

        public CombatEstimate Estimate(Enemy enemy, BaseCombatArea? area = null)
        {
            // an enemy passive or area effect granting ImmunityFrom makes the current style useless there.
            if (IsImmuneToStyle(_combat, enemy, area, _stance?.CombatStyle))
                return new CombatEstimate(double.PositiveInfinity, 0, 0);
            var model = Model(enemy);
            double learned = _killTimes?.Correction(enemy) ?? 1;
            return learned == 1 || !double.IsFinite(model.Seconds) ? model : model with
            {
                Seconds = _spawnSeconds + (model.Seconds - _spawnSeconds) * learned,
                DamagePerSecond = model.DamagePerSecond / learned
            };
        }

        /// <summary>The estimate from the game's formulas alone, before the correction learned from finished fights.</summary>
        internal CombatEstimate Model(Enemy enemy)
        {
            double chance = CombatTiming.HitChance(_accuracy, EstimateEvasion(enemy));
            double element = CombatThreat.ElementFactor(_combat.Player.Stats.Element.Value, enemy.Element) / _targetElement;
            return CombatTiming.Estimate(
                _minHit, _maxHit * element, chance, _attackSeconds,
                enemy.BaseMaxHitpoints, enemy.BaseWard, enemy.BaseArmour, _spawnSeconds,
                _damageMultiplier, EstimateRecovery(enemy),
                EnemyResistance(enemy), enemy.BaseWard, _doubleWard);
        }

        internal double SpawnSeconds => _spawnSeconds;

        // Bounded by enemies × combat styles (static game data).
        private static readonly Dictionary<(Enemy, CombatStyle), bool> ImmunityCache = new();

        internal static bool IsAreaEffectDisabled(CombatEntity combat, BaseCombatArea? area)
        {
            if (area?.Effect == null) return true;
            if (combat.Areas.ActiveAreas.TryGetValue(area, out var act))
            {
                try
                {
                    if (act.Stats?.DisableAreaEffect?.Total.Value > 0)
                        return true;
                }
                catch { }
            }
            return false;
        }

        internal static bool IsImmuneToStyle(CombatEntity combat, Enemy? enemy, BaseCombatArea? area, CombatStyle? style)
        {
            if (style == null) return false;
            if (enemy != null && IsImmuneToStyle(enemy, style)) return true;
            if (area?.Passives != null)
            {
                foreach (var passive in area.Passives)
                {
                    if (passive?.Modifiers?.Component == null) continue;
                    foreach (var modifier in passive.Modifiers.Component)
                    {
                        if (modifier.Stat?.Name != "ImmunityFrom" || modifier.Value <= 0 || modifier.LocalContext?.Objects == null) continue;
                        if (modifier.LocalContext.Objects.Any(obj => obj is CombatStyle immuneTo
                            && (ReferenceEquals(immuneTo, style) || immuneTo.LocalId == style.LocalId)))
                        {
                            return true;
                        }
                    }
                }
            }
            if (area?.Effect?.Modifiers?.Component != null && !IsAreaEffectDisabled(combat, area))
            {
                foreach (var modifier in area.Effect.Modifiers.Component)
                {
                    if (modifier.Stat?.Name != "ImmunityFrom" || modifier.Value <= 0 || modifier.LocalContext?.Objects == null) continue;
                    if (modifier.LocalContext.Objects.Any(obj => obj is CombatStyle immuneTo
                        && (ReferenceEquals(immuneTo, style) || immuneTo.LocalId == style.LocalId)))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// whether one of the enemy's passives gives it immunity (the <c>ImmunityFrom</c> target stat) to attacks
        /// of <paramref name="style"/>. This build has no player cures or immunity gear (immunities are 1-turn effects after
        /// a status ends), so avoiding style-immune enemies is the counter the game offers.
        /// </summary>
        internal static bool IsImmuneToStyle(Enemy enemy, CombatStyle? style)
        {
            if (style == null || enemy?.Passives == null || enemy.Passives.Count == 0) return false;
            if (ImmunityCache.TryGetValue((enemy, style), out bool cached)) return cached;
            bool immune = false;
            try
            {
                foreach (var passive in enemy.Passives)
                {
                    if (passive?.Modifiers?.Component == null) continue;
                    foreach (var modifier in passive.Modifiers.Component)
                    {
                        if (modifier.Stat?.Name != "ImmunityFrom" || modifier.Value <= 0 || modifier.LocalContext?.Objects == null) continue;
                        if (modifier.LocalContext.Objects.Any(obj => obj is CombatStyle immuneTo
                            && (ReferenceEquals(immuneTo, style) || immuneTo.LocalId == style.LocalId)))
                        {
                            immune = true;
                            break;
                        }
                    }
                    if (immune) break;
                }
            }
            catch
            {
                immune = false;
            }
            ImmunityCache[(enemy, style)] = immune;
            return immune;
        }

        private double EstimateEvasion(Enemy enemy)
        {
            if (_stance == null) return Math.Max(1, enemy.CombatLevel) * 100;
            double level = 0;
            foreach (var ratio in _stance.CombatStyle.EvasionLevels)
                level += (enemy.Levels.TryGetValue(ratio.Level, out int value) ? value : 1) * ratio.Ratio;
            double bonus = enemy.Stats?.Stats?.Where(s => s.Stat == _stance.EvasionStat).Sum(s => s.Value) ?? 0;
            return Math.Max(1, Math.Floor((level + 9) * (bonus + 64)));
        }

        /// <summary>Lifesteal heals the enemy by a share of the damage it deals to the player (after the player's resistance).</summary>
        private double EstimateRecovery(Enemy enemy)
        {
            if (enemy.BaseLifesteal <= 0) return 0;
            int rawMax = 0;
            if (enemy.Stances?.Items is { } stances)
                foreach (var weighted in stances)
                    if (weighted?.Stance is { } stance)
                        rawMax = Math.Max(rawMax, CombatThreat.EnemyStanceMaxHit(enemy, stance));
            return rawMax <= 0 ? 0 : enemy.BaseLifesteal * CombatThreat.Incoming(_combat, enemy, rawMax, 0).DamagePerSecond;
        }

        private static double SecondsFromGameInterval(double value) => Math.Max(0.05, value / 1000.0);

        public static CombatEstimate EstimateCurrentEnemy(CombatEntity combat)
        {
            var stats = combat.Player.Stats;
            var enemyStats = combat.Enemy.Stats;
            double chance = combat.Player.TargetStats?.HitChance.Value ?? 0;
            double resistance = 0;
            if (combat.Player.DamageType is { } damageType && combat.Player.TargetStats is { } target
                && target.DefenderResistances.Dict.TryGetValue(damageType, out var resisted))
                resistance = resisted.Value;
            double multiplier = Math.Max(0, 1 + stats.PercentDamageDealt.Total.Value) * Math.Max(0, 1 + enemyStats.PercentDamageTaken.Total.Value)
                * (1 + stats.CriticalHitChance.Value * Math.Max(0, stats.CriticalHitMultiplier.Value - 1));
            return CombatTiming.Estimate(
                stats.MinHit.Value, stats.MaxHit.Value, chance, SecondsFromGameInterval(stats.AttackInterval.Value),
                combat.Enemy.Health.Current, combat.Enemy.Ward.Current, combat.Enemy.ArmourBroken ? 0 : enemyStats.Armour.Value, 0,
                multiplier, healingPerSecond:
                    Math.Max(0, enemyStats.Lifesteal.Value) * Math.Max(1, enemyStats.MaxHit.Value) * 0.5
                        * Math.Clamp(combat.Enemy.TargetStats?.HitChance.Value ?? 0.5, 0, 1)
                        / SecondsFromGameInterval(enemyStats.AttackInterval.Value),
                resistance, combat.Enemy.Ward.Max, stats.DoubleWardDamageChance.Total.Value);
        }
    }
}
