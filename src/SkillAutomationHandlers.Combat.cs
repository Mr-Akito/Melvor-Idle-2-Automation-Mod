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
    internal static partial class SkillAutomationHandlers
    {
        private static int GetPlayerCombatLevel(Game game, CombatEntity combat)
        {
            int best = 1;
            var activeStyle = combat.Player.Stats.CombatStyle.Value;
            if (activeStyle != null)
            {
                try { best = Math.Max(best, activeStyle.ComputeCombatLevel(combat.PlayerCombatLevels)); } catch { }
            }
            foreach (var style in StaticGameCache.Get(game).CombatStyles)
            {
                try { best = Math.Max(best, style.ComputeCombatLevel(combat.PlayerCombatLevels)); } catch { }
            }
            return best;
        }

        private static double GetEnemyStat(Enemy enemy, string statLocalId)
        {
            if (enemy.Stats?.Stats == null) return 0;
            foreach (var sv in enemy.Stats.Stats)
            {
                if (sv.Stat != null && sv.Stat.LocalId.Equals(statLocalId, StringComparison.OrdinalIgnoreCase))
                    return sv.Value;
            }
            return 0;
        }

        private static int EstimateEnemyPower(Enemy enemy)
        {
            int sum = 0;
            if (enemy.Stats?.PowerRatings != null)
            {
                foreach (var pr in enemy.Stats.PowerRatings)
                    sum += Math.Max(0, pr.Value);
            }
            return sum;
        }

        private static (int Power, int BaseRawMaxHit, double GpScore) GetCachedEnemyMeta(StaticGameCache cache, Enemy enemy)
        {
            if (cache.EnemyMetaCache.TryGetValue(enemy, out var cached))
                return cached;

            int power = EstimateEnemyPower(enemy);
            int spellMax = (int)Math.Ceiling(GetEnemyStat(enemy, "SpellMaxHit"));
            double meleeStr = GetEnemyStat(enemy, "MeleeStrengthBonus");
            double rangedStr = GetEnemyStat(enemy, "RangedStrengthBonus");

            int maxStatLv = 1;
            foreach (var kv in enemy.Levels)
            {
                if (kv.Key.LocalId.Equals("Strength", StringComparison.OrdinalIgnoreCase) ||
                    kv.Key.LocalId.Equals("Ranged", StringComparison.OrdinalIgnoreCase) ||
                    kv.Key.LocalId.Equals("Magic", StringComparison.OrdinalIgnoreCase) ||
                    kv.Key.LocalId.Equals("Attack", StringComparison.OrdinalIgnoreCase))
                {
                    if (kv.Value > maxStatLv) maxStatLv = kv.Value;
                }
            }

            int meleeEst = (int)Math.Ceiling(Math.Max(1.0, maxStatLv * 0.5 + (meleeStr + 64.0) / 32.0));
            int rangedEst = (int)Math.Ceiling(Math.Max(1.0, maxStatLv * 0.5 + (rangedStr + 64.0) / 32.0));
            int powerEst = (int)Math.Ceiling(Math.Max(1.0, power / 14.0));

            // The game's formula when the enemy's style has one; the older estimate only as a fallback.
            int formulaMax = FormulaEnemyMaxHit(enemy);
            int rawMax = formulaMax > 0 ? formulaMax : Math.Max(spellMax, Math.Max(Math.Max(meleeEst, rangedEst), powerEst));
            if (enemy.Attacks != null && enemy.Attacks.Count > 0)
            {
                int multMax = 0;
                foreach (var atk in enemy.Attacks)
                {
                    int hits = atk.Attack?.Hits?.Count ?? 1;
                    if (hits > 1)
                        multMax = Math.Max(multMax, rawMax * Math.Min(hits, 3) / 2);
                }
                if (multMax > rawMax) rawMax = multMax;
            }

            double gpScore = EnemyGpScore(enemy);
            cached = (power, rawMax, gpScore);
            cache.EnemyMetaCache[enemy] = cached;
            return cached;
        }

        /// <summary>
        /// Replaces the estimated max hit of the enemy being fought with the game's live value, so safety checks and
        /// risk ranking use the real number from then on (cached per enemy for this game session).
        /// </summary>
        /// <summary>
        /// The enemy's max hit from the game's own formulas (mi2.ziboune.com, Combat calculations), before modifiers:
        /// strength styles floor(22 + L + (L + 17) × bonus / 64); spell styles floor(spell max hit × (1 + damage bonus)
        /// × (1 + (L + 1) / 200)), L being the style's weighted levels. The highest of the enemy's stances. 0 if unknown.
        /// </summary>
        internal static int FormulaEnemyMaxHit(Enemy enemy)
        {
            int best = 0;
            var stances = enemy.Stances?.Items;
            if (stances == null) return 0;
            foreach (var weighted in stances)
            {
                var formula = weighted?.Stance?.CombatStyle?.MaxHitFormula;
                double StatValue(GamesByMalcs.Melvor2.Components.CombatStats.CombatStat? stat) => stat == null ? 0
                    : enemy.Stats?.Stats?.Where(s => s.Stat == stat).Sum(s => s.Value) ?? 0;
                double Level(IEnumerable<GamesByMalcs.Melvor2.Components.CombatLevels.CombatLevelRatio> ratios) =>
                    ratios.Sum(r => (enemy.Levels.TryGetValue(r.Level, out int value) ? value : 1) * r.Ratio);
                int hit = formula switch
                {
                    StrengthBonusMaxHitFormula sb => (int)Math.Floor(22 + Level(sb.Levels) + (Level(sb.Levels) + 17) * StatValue(sb.StrengthBonusStat) / 64.0),
                    DamageBonusMaxHitFormula db => (int)Math.Floor(StatValue(db.MaxHitStat) * (1 + StatValue(db.DamageBonusStat))
                        * (1 + (Level(db.Levels) + 1) / 200.0)),
                    _ => 0
                };
                best = Math.Max(best, hit);
            }
            return best;
        }

        internal static void ObserveEnemyMaxHit(StaticGameCache cache, CombatEntity combat)
        {
            if (combat.Action.State != CombatActionState.Fighting || combat.Enemy.Enemy is not { } enemy) return;
            int live = (int)Math.Ceiling((double)combat.Enemy.Stats.MaxHit.Value);
            if (live <= 0) return;
            if (enemy.Attacks is { Count: > 0 } attacks)
                foreach (var atk in attacks)
                    if ((atk.Attack?.Hits?.Count ?? 1) is int hits and > 1) live = Math.Max(live, live * Math.Min(hits, 3) / 2);
            var meta = GetCachedEnemyMeta(cache, enemy);
            // First sighting replaces the estimate; later ones only raise it (buffs), so the log stays bounded.
            bool first = cache.ObservedEnemyMaxHit.Add(enemy);
            if (first ? meta.BaseRawMaxHit == live : live <= meta.BaseRawMaxHit) return;
            cache.EnemyMetaCache[enemy] = (meta.Power, live, meta.GpScore);
            Melvor2MultiSkill.ModLogger.Info($"Combat: {enemy.LocalId} max hit {live} (estimate was {meta.BaseRawMaxHit})");
        }

        private static int GetPlayerPower(CombatEntity combat)
        {
            int sum = 0;
            if (combat.PlayerCombatStats?.PowerRatings != null)
            {
                foreach (var kv in combat.PlayerCombatStats.PowerRatings)
                    sum += Math.Max(0, kv.Value?.TotalValue ?? 0);
            }
            return sum;
        }

        /// <summary>
        /// 1 for a harmless target, lower as one enemy hit takes a bigger share of max HP and as a kill costs more healing.
        /// Never below 0.4, so it only breaks near-ties between safe targets (unsafe ones are already filtered out).
        /// </summary>
        internal static double DeathRiskWeight(StaticGameCache cache, CombatEntity combat, Enemy enemy, double killSeconds, int playerMaxHp, int bestFoodHeal)
        {
            if (!double.IsFinite(killSeconds) || killSeconds <= 0) return 1;
            // the enemy's real hit chance against the player's evasion and its hits after resistance, instead of a
            // fixed 60% chance and the raw max hit.
            var threat = IncomingThreat(cache, combat, enemy);
            double burst = threat.MaxHit / (double)Math.Max(10, playerMaxHp);
            double damagePerKill = threat.DamagePerSecond * killSeconds;
            return RiskWeight(burst, damagePerKill / Math.Max(10, playerMaxHp), damagePerKill / Math.Max(1, bestFoodHeal));
        }

        internal static double RiskWeight(double burstShare, double hpPerKill, double foodPerKill)
        {
            double penalty = 4 * burstShare * burstShare + 0.1 * Math.Min(10, Math.Max(0, hpPerKill)) + 0.02 * Math.Min(20, Math.Max(0, foodPerKill));
            return Math.Max(0.4, 1 / (1 + penalty));
        }

        public static int EstimateEnemyMaxHit(StaticGameCache cache, Enemy enemy, CombatEntity combat)
        {
            var meta = GetCachedEnemyMeta(cache, enemy);
            int armour = Math.Max(0, combat.Player.Stats.Armour.Value);
            return Math.Max(1, meta.BaseRawMaxHit - (int)(armour * 0.10));
        }

        private static (int UsableStacks, int BestHeal, int TotalUsableHeal) GetUsableFoodSummary(AutoContext ctx, CombatEntity combat)
        {
            if (ctx.Bank?.Inventory == null) return (0, 0, 0);
            int bankSig = ctx.ComputeBankSignature();
            if (bankSig == ctx.Cache.LastFoodSummarySig && ctx.KeepOneInBank == ctx.Cache.LastFoodSummaryKeepOne)
                return ctx.Cache.CachedFoodSummary;

            int stacks = 0;
            int bestHeal = 0;
            int totalHeal = 0;
            var invStacks = ctx.Bank.Inventory.Stacks;
            for (int i = 0; i < invStacks.Count; i++)
            {
                var st = invStacks[i];
                int usable = ctx.GetUsableItemCount(st.Item);
                if (usable <= 0) continue;
                if (!st.Item.Capabilities.TryGet<FoodCapability>(out var fc) || fc.BaseHealing <= 0) continue;
                int heal = ctx.Cache.GetFoodHealing(combat.Food, st.Item, fc);
                stacks++;
                if (heal > bestHeal) bestHeal = heal;
                long add = (long)usable * heal;
                totalHeal = add + totalHeal > int.MaxValue ? int.MaxValue : totalHeal + (int)add;
            }
            var res = (stacks, bestHeal, totalHeal);
            ctx.Cache.LastFoodSummarySig = bankSig;
            ctx.Cache.LastFoodSummaryKeepOne = ctx.KeepOneInBank;
            ctx.Cache.CachedFoodSummary = res;
            return res;
        }

        public static bool IsEnemySafeForFocus(AutoContext ctx, CombatEntity combat, Enemy enemy)
        {
            int playerCombatLv = GetPlayerCombatLevel(ctx.Game, combat);
            int playerMaxHp = Math.Max(10, combat.Player.Health.Max);
            int playerPower = GetPlayerPower(combat);
            var (usableFoodStacks, bestFoodHeal, _) = GetUsableFoodSummary(ctx, combat);
            return IsEnemySafe(ctx, combat, enemy, playerCombatLv, playerMaxHp, playerPower, usableFoodStacks, bestFoodHeal);
        }

        public static bool IsDungeonSafeForFocus(AutoContext ctx, CombatEntity combat, Dungeon dungeon)
        {
            int playerCombatLv = GetPlayerCombatLevel(ctx.Game, combat);
            int playerMaxHp = Math.Max(10, combat.Player.Health.Max);
            int playerPower = GetPlayerPower(combat);
            var (usableFoodStacks, bestFoodHeal, _) = GetUsableFoodSummary(ctx, combat);
            return IsDungeonSafe(ctx, combat, dungeon, playerCombatLv, playerMaxHp, playerPower, usableFoodStacks, bestFoodHeal);
        }

        private static bool IsEnemySafe(
            AutoContext ctx,
            CombatEntity combat,
            Enemy enemy,
            int playerCombatLv,
            int playerMaxHp,
            int playerPower,
            int usableFoodStacks,
            int bestFoodHeal) =>
            EnemySafetyBlocker(ctx, combat, enemy, playerCombatLv, playerMaxHp, playerPower, usableFoodStacks, bestFoodHeal) == null;

        /// <summary>the enemy's threat to the player as equipped now (hit chance, triangle, element, Protection-based
        /// resistance). Cheap: a few dictionary lookups per enemy stance.</summary>
        internal static ThreatEstimate IncomingThreat(StaticGameCache cache, CombatEntity combat, Enemy enemy)
        {
            var meta = GetCachedEnemyMeta(cache, enemy);
            double intervalMs = GetEnemyStat(enemy, "AttackInterval");
            return CombatThreat.Incoming(combat, enemy, meta.BaseRawMaxHit, intervalMs > 0 ? intervalMs / 1000.0 : 2.4);
        }

        /// <summary>Why <paramref name="enemy"/> is not safe to fight now (null when it is). the hit used for the limits is
        /// the enemy's max hit after the player's resistance (Protection vs the enemy's Power) and the combat triangle, not the
        /// raw max hit minus 10% of flat Armour. The limits themselves are unchanged.</summary>
        internal static string? EnemySafetyBlocker(
            AutoContext ctx,
            CombatEntity combat,
            Enemy enemy,
            int playerCombatLv,
            int playerMaxHp,
            int playerPower,
            int usableFoodStacks,
            int bestFoodHeal)
        {
            // an enemy that killed the player recently is skipped, and afterwards needs a bigger margin.
            var death = ctx.Cache.DeathRecordFor(enemy, ModClock.UtcNow);
            if (CombatDeathPolicy.OnCooldown(death, ModClock.UtcNow)) return "killed you recently";
            double deathScale = CombatDeathPolicy.SafetyScale(death?.Deaths ?? 0);
            var meta = GetCachedEnemyMeta(ctx.Cache, enemy);
            int playerArmour = Math.Max(0, combat.Player.Stats.Armour.Value);
            int enemyMaxHit = Math.Max(1, IncomingThreat(ctx.Cache, combat, enemy).MaxHit);
            int enemyLv = Math.Max(1, enemy.CombatLevel);
            int enemyHp = Math.Max(10, enemy.BaseMaxHitpoints);
            int enemyPower = meta.Power;

            if (usableFoodStacks == 0)
            {
                // Naked / foodless protection: fight only very weak monsters we can easily out-regen
                int maxFoodlessLv = Math.Max(3, playerCombatLv + (int)(playerArmour * 0.2));
                int maxFoodlessHit = Math.Max(2, (int)(playerMaxHp / 8 * deathScale));
                int maxFoodlessHp = Math.Max(30, playerCombatLv * 12 + playerArmour * 2);
                int maxFoodlessPower = Math.Max(110, Math.Max(playerPower, 65) * 2);

                if (enemyLv > maxFoodlessLv) return $"level {enemyLv} > {maxFoodlessLv} without food";
                if (enemyMaxHit > maxFoodlessHit) return $"hits up to {enemyMaxHit} > {maxFoodlessHit} without food";
                if (enemyHp > maxFoodlessHp) return $"{enemyHp} HP > {maxFoodlessHp} without food";
                if (enemyPower > maxFoodlessPower) return $"power {enemyPower} > {maxFoodlessPower} without food";
                return combat.Player.Health.Current > Math.Max(2, enemyMaxHit * 2) ? null : "HP too low without food";
            }

            // With usable food in Bank: still enforce strict max-hit safety & DPS-gear gating
            bool hasFastAutoEat = ctx.AutoEatEnabled || combat.Food.BaseAutoEatThreshold > 0;
            double maxHitRatio = (hasFastAutoEat ? 0.30 : 0.22) * deathScale;
            int maxSafeHit = Math.Max(3, (int)(playerMaxHp * maxHitRatio));
            if (enemyMaxHit > maxSafeHit) return $"hits up to {enemyMaxHit} > safe {maxSafeHit}";
            if (hasFastAutoEat && bestFoodHeal < enemyMaxHit && enemyMaxHit > Math.Max(3, playerMaxHp / 5))
                return $"hits up to {enemyMaxHit} > best food heal {bestFoodHeal}";

            int maxSafeLv = Math.Max(5, playerCombatLv + Math.Max(4, playerCombatLv / 3) + (int)(playerArmour * 0.25));
            int maxSafeHp = Math.Max(45, playerCombatLv * 22 + playerArmour * 4);
            int maxSafePower = Math.Max(160, Math.Max(playerPower, 80) * 3);

            if (enemyLv > maxSafeLv) return $"level {enemyLv} > safe {maxSafeLv}";
            if (enemyHp > maxSafeHp) return $"{enemyHp} HP > safe {maxSafeHp}";
            if (enemyPower > maxSafePower) return $"power {enemyPower} > safe {maxSafePower}";
            return null;
        }

        private static bool IsDungeonSafe(
            AutoContext ctx,
            CombatEntity combat,
            Dungeon dungeon,
            int playerCombatLv,
            int playerMaxHp,
            int playerPower,
            int usableFoodStacks,
            int bestFoodHeal)
        {
            if (usableFoodStacks == 0) return false;
            var enemyWaves = dungeon.Enemies;
            if (enemyWaves == null || enemyWaves.Count == 0) return false;
            bool checkedAny = false;
            foreach (var wave in enemyWaves)
            {
                if (wave.Enemies?.Items == null) continue;
                foreach (var we in wave.Enemies.Items)
                {
                    if (we.Enemy == null) continue;
                    checkedAny = true;
                    if (!IsEnemySafe(ctx, combat, we.Enemy, playerCombatLv, playerMaxHp, playerPower, usableFoodStacks, bestFoodHeal))
                        return false;
                }
            }
            return checkedAny;
        }

        private static string? GetCombatSupplyIssue(CombatEntity combat)
        {
            if (combat.Equipment.CurrentWeapon.Weapon?.RequiredAmmoType is { } ammo
                && !combat.Equipment.IsAmmoEquipped(ammo))
                return "Need ammo";
            if (combat.Player.Stats.CombatStyle.Value?.UsesSpells == true
                && (combat.MagicSpells?.SelectedSpell?.IsAvailable != true
                    || !CombatFocusAutomation.HasSpellRunesInInventory(combat.MagicSpells, combat.MagicSpells.SelectedSpell)))
                return "Need runes or a usable spell";
            return null;
        }

        private static bool CanReplanCombat(
            bool started, bool encounterCompleted, CombatActionState state,
            bool atDungeonStart, bool decisionStillFresh, bool slowFightReview = false)
        {
            if (!started) return true;
            // A fight accepted as slow can last many minutes; look again every minute so better gear or a faster
            // target is used without waiting for the kill. Staying on the same enemy keeps the fight going.
            if (slowFightReview && state == CombatActionState.Fighting) return true;
            // A spawning enemy alone is not a completion boundary. Selecting targets restarts spawning.
            return encounterCompleted && state == CombatActionState.Spawning
                && atDungeonStart && !decisionStillFresh;
        }
        /// <summary>how much better another target must be before the last fight's target (same goal) is dropped.</summary>
        internal const double StickyTargetAdvantage = 1.15;

        public static string HandleCombat(
            AutoContext ctx,
            IReadOnlyList<GameEntity> combatSkillEntities,
            Func<string, bool> isEnabled,
            out Dictionary<string, string> perSkillStatus,
            HashSet<EquipmentSlot>? protectedEquipSlots = null,
            string? gearSkillId = null,
            string? focusSkillId = null,
            FocusSupplyRequest? focusSupplyReq = null,
            string? helperCombatSkillId = null)
        {
            perSkillStatus = new Dictionary<string, string>(StringComparer.Ordinal);
            var combat = ctx.Combat;
            if (combat == null) return "Combat unavailable";

            var enabledEntities = combatSkillEntities.Where(e => e.LocalId != "Hitpoints" && ctx.IsEntityUnlocked(e) && isEnabled(e.Id)).ToList();
            if (enabledEntities.Count == 0 && focusSupplyReq?.IsQuestWork != true)
            {
                ctx.Cache.CombatProgress = null;
                foreach (var entity in combatSkillEntities) perSkillStatus[entity.Id] = "Off";
                CombatFocusAutomation.ClearManagedPrayers(combat);
                return "All off";
            }
            var settings = AutomationConfigStore.Settings;
            var cache = ctx.Cache;
            bool questCombatOverride = focusSupplyReq != null
                && focusSupplyReq.IsQuestWork
                && !string.IsNullOrEmpty(helperCombatSkillId)
                && CombatFocusAutomation.IsPrimaryCombatSkill(helperCombatSkillId);
            var questOverrideEntity = questCombatOverride
                ? combatSkillEntities.FirstOrDefault(entity =>
                    entity.Id.Equals(helperCombatSkillId, StringComparison.OrdinalIgnoreCase) && ctx.IsEntityUnlocked(entity))
                : null;
            string? trainingId = questOverrideEntity?.Id
                ?? CombatFocusAutomation.SelectTrainingSkill(settings.CombatTrainingSkillId, focusSkillId,
                    enabledEntities.Select(entity => entity.Id));
            var trainingSkill = questOverrideEntity ?? enabledEntities.FirstOrDefault(entity => entity.Id == trainingId);
            if (!questCombatOverride && settings.CombatTrainingSkillId == null && trainingSkill != null)
            {
                settings.CombatTrainingSkillId = trainingSkill.Id;
                AutomationConfigStore.Save();
            }

            // Switching combat skills: the enemy being fought is finished with the skill (stance and gear) it was
            // fought with; the new skill takes over when the next enemy spawns (or after 5 minutes at most).
            var cacheForSwitch = ctx.Cache;
            var switchNow = ModClock.UtcNow;
            if (trainingSkill != null && cacheForSwitch.CombatSkillInUse is { } inUse && inUse != trainingSkill.Id
                && combat.Action.IsStarted && combat.Action.State == CombatActionState.Fighting
                && combatSkillEntities.FirstOrDefault(entity => entity.Id == inUse) is { } finishingSkill)
            {
                if (cacheForSwitch.CombatSwitchTo != trainingSkill.Id)
                {
                    cacheForSwitch.CombatSwitchTo = trainingSkill.Id;
                    cacheForSwitch.CombatSwitchRequestedUtc = switchNow;
                }
                if ((switchNow - cacheForSwitch.CombatSwitchRequestedUtc).TotalMinutes < 5)
                {
                    string waiting = $"Starts after this fight ({finishingSkill.LocalId} is finishing it)";
                    trainingSkill = finishingSkill;
                    cacheForSwitch.CombatSwitchStatus = (cacheForSwitch.CombatSwitchTo, waiting);
                }
                else cacheForSwitch.CombatSkillInUse = cacheForSwitch.CombatSwitchTo;
            }
            else
            {
                cacheForSwitch.CombatSkillInUse = trainingSkill?.Id;
                cacheForSwitch.CombatSwitchTo = null;
                cacheForSwitch.CombatSwitchStatus = null;
            }

            bool prayerEnabled = enabledEntities.Any(e => e.LocalId.Equals("Prayer", StringComparison.OrdinalIgnoreCase));
            if (trainingSkill == null)
            {
                cache.CombatProgress = null;
                cache.CombatLightingStatus = "No enabled combat training skill selected";
                var weapon = combat.Equipment.CurrentWeapon.Weapon?.Type;
                var stance = weapon == null ? null : combat.Player.GetSelectedStance(weapon);
                var prayerProfile = CombatFocusAutomation.BuildProfile(ctx, combat, "Prayer", null, stance, stance?.CombatStyle,
                    null, combat.Enemy.Enemy, combat.Areas.CurrentArea?.Area);
                if (combat.Action.IsStarted || !prayerEnabled)
                    CombatFocusAutomation.ManageCombatPrayersAndBones(ctx, combat, prayerProfile, combat.Action.IsStarted && prayerEnabled);
                foreach (var entity in combatSkillEntities)
                    perSkillStatus[entity.Id] = !isEnabled(entity.Id) ? "Off" : entity.LocalId is "Prayer" or "Hitpoints"
                        ? "Combat support" : "Select this skill in Combat";
                return "No enabled combat training skill selected";
            }

            if (helperCombatSkillId != trainingSkill.Id)
                focusSupplyReq = null;

            string WaitForCombat(string reason, Dictionary<string, string> statuses, bool pause = true)
            {
                // Only real safety or supply problems pause a running fight. Waiting for a better target or
                // gear keeps the current fight going instead of stopping after every kill.
                if (pause && combat.Action.IsStarted && !combat.Action.IsPaused)
                {
                    cache.LastPauseReason = reason;
                    PerfMonitor.Mark("combat:decide");
                    cache.CombatPausedForSafety = true; // set first so the pause event is attributed to automation
                    combat.Action.Pause();
                    PerfMonitor.Mark("combat:pause");
                    cache.CombatPausedForSafety = combat.Action.IsPaused;
                }
                foreach (var skill in combatSkillEntities)
                    statuses[skill.Id] = !ctx.IsEntityUnlocked(skill) ? "Locked" : !isEnabled(skill.Id) ? "Off" : reason;
                return reason;
            }

            int enabledMask = 0;
            int combatMasteryDone = 0;
            for (int ci = 0; ci < combatSkillEntities.Count; ci++)
            {
                var ce = combatSkillEntities[ci];
                if (isEnabled(ce.Id)) enabledMask |= (1 << ci);
                if (ce is IMasteryGuildEntity cmge && cmge.MasteryGuild != null)
                {
                    foreach (var cat in cmge.MasteryGuild.Categories.Values)
                        combatMasteryDone += cat.CompletedTasks;
                }
            }
            int decisionKey = unchecked((enabledMask * 397)
                ^ ((focusSkillId ?? string.Empty).GetHashCode(StringComparison.OrdinalIgnoreCase) * 31)
                ^ (trainingSkill.Id.GetHashCode(StringComparison.OrdinalIgnoreCase) * 131)
                ^ CombatFocusAutomation.StancePolicyKey(trainingSkill.Id)
                ^ (settings.MaintainCombatPrayers ? 149 : 0)
                ^ (settings.ManageCombatDarkness ? 401 : 0)
                ^ (settings.PreferPermanentLight ? 409 : 0)
                ^ (settings.LanternStockTarget * 419)
                ^ (settings.UseSlayerContracts ? 151 : 0)
                ^ ((gearSkillId ?? string.Empty).GetHashCode(StringComparison.OrdinalIgnoreCase) * 17)
                ^ ((focusSupplyReq?.TargetItem?.GetHashCode() ?? 0) * 53)
                ^ ((focusSupplyReq?.TargetEnemy?.GetHashCode() ?? 0) * 67)
                ^ ((focusSupplyReq?.TrainBestXpForLevel ?? 0) * 73)
                ^ ((helperCombatSkillId ?? string.Empty).GetHashCode(StringComparison.OrdinalIgnoreCase) * 79)
                ^ (combatMasteryDone * 97)
                ^ (ctx.AutoPrepare ? 13 : 3)
                ^ (ctx.AutoEatEnabled ? 19 : 5)
                ^ (ctx.KeepOneInBank ? 23 : 7));

            var nowUtc = ModClock.UtcNow;
            var currentArea = combat.Areas.CurrentArea?.Area;
            var currentEnemy = combat.Areas.SelectedEnemy;
            bool sameDecision = cache.CachedCombatPerSkill.Count > 0 && decisionKey == cache.LastCombatDecisionKey;
            bool decisionStillFresh = sameDecision && (nowUtc - cache.LastCombatDecisionUtc).TotalSeconds < 2.50;

            if (combat.Action.IsStarted && combat.Action.IsPaused && !cache.CombatPausedForSafety)
                return WaitForCombat("Paused", perSkillStatus);

            bool slowFightReview = cache.CombatSlowAllowanceSeconds > 0 && currentArea is not Dungeon
                && (nowUtc - cache.LastCombatDecisionUtc).TotalSeconds >= 60;
            bool correctTrainingStance = CombatFocusAutomation.TrainsSelectedSkill(combat.Player.Stats.AttackStance.Value,
                trainingSkill.LocalId, (trainingSkill as ILeveledEntity<ExperienceComponent>)?.Experience);
            if (correctTrainingStance && !CanReplanCombat(combat.Action.IsStarted, cache.CombatEncounterCompleted, combat.Action.State,
                currentArea is not Dungeon || combat.Areas.CurrentProgress == 1, decisionStillFresh, slowFightReview))
            {
                var liveWaveEnemy = combat.Enemy.Enemy ?? combat.Areas.SelectedEnemy;
                var activeProfile = cache.ActiveCombatProfile;
                if (activeProfile != null && (activeProfile.TargetArea != currentArea
                    || (currentArea is not Dungeon && activeProfile.TargetEnemy != combat.Areas.SelectedEnemy)))
                    activeProfile = null;
                if ((nowUtc - cache.LastPrayerSupportUtc).TotalSeconds >= 1.0)
                {
                    cache.LastPrayerSupportUtc = nowUtc;
                    var weapon = combat.Equipment.CurrentWeapon.Weapon?.Type;
                    var stance = weapon == null ? null : combat.Player.GetSelectedStance(weapon);
                    var currentPrayerProfile = activeProfile != null && activeProfile.TargetEnemy == liveWaveEnemy
                        ? activeProfile
                        : CombatFocusAutomation.BuildProfile(ctx, combat, trainingSkill.LocalId, null,
                            stance, stance?.CombatStyle, activeProfile?.GoalSpec, liveWaveEnemy, currentArea, activeProfile?.Task);
                    CombatFocusAutomation.ManageCombatPrayersAndBones(ctx, combat, currentPrayerProfile, prayerEnabled);
                    CombatFocusAutomation.ManageMagicSpellsAndImbuements(ctx, combat, currentPrayerProfile);
                    CombatLighting.Maintain(ctx, combat, currentPrayerProfile, protectedEquipSlots, allowSwap: false);
                }
                string? supplyIssue = GetCombatSupplyIssue(combat);
                if (activeProfile != null)
                    supplyIssue ??= CombatFocusAutomation.GetGoalLoadoutIssue(ctx, combat, activeProfile);
                // Re-equip for a supply problem when the problem changes or every 30 s, not every 2 s: the repeated
                // re-equip swapped gear back and forth while the same problem persisted.
                if (supplyIssue != null && activeProfile != null
                    && (supplyIssue != cache.LastResupplyIssue || (nowUtc - cache.LastCombatEquipUtc).TotalSeconds >= 30.0))
                {
                    cache.LastResupplyIssue = supplyIssue;
                    // Replenish the current setup when it can no longer make progress on its goal.
                    cache.LastCombatEquipUtc = nowUtc;
                    if (settings.CombatBestGear) CombatFocusAutomation.AutoEquipBestPerSlot(ctx, combat, activeProfile, protectedEquipSlots);
                    CombatFocusAutomation.ManageCombatToolbelt(ctx, combat, activeProfile, cache.ProtectedGearItems);
                    CombatFocusAutomation.ManageCombatPrayersAndBones(ctx, combat, activeProfile,
                        enabledEntities.Any(skill => skill.LocalId == "Prayer"));
                    CombatFocusAutomation.ManageMagicSpellsAndImbuements(ctx, combat, activeProfile);
                    supplyIssue = GetCombatSupplyIssue(combat) ?? CombatFocusAutomation.GetGoalLoadoutIssue(ctx, combat, activeProfile);
                    PerfMonitor.Mark("combat:resupply");
                }
                if (supplyIssue != null)
                    return WaitForCombat(supplyIssue, perSkillStatus);

                var liveEnemy = combat.Enemy.Enemy;
                int currentThreat = liveEnemy != null
                    ? Math.Max(EstimateEnemyMaxHit(cache, liveEnemy, combat), (int)Math.Ceiling((double)combat.Enemy.Stats.MaxHit.Value))
                    : Math.Max(5, combat.Player.Health.Max / 5);
                if (!ctx.EnsureFoodSafe(combat.Food, combat.Player.Health, currentThreat, out var currentHpStatus))
                    return WaitForCombat(currentHpStatus, perSkillStatus);
                if (cache.CombatPausedForSafety)
                    combat.Action.Unpause();

                PerfMonitor.Mark("combat:checks");
                string? recovery = TryRecoverSlowCombat(ctx, combat, nowUtc);
                PerfMonitor.Mark("combat:recovery");
                if (recovery != null)
                    return WaitForCombat(recovery, perSkillStatus);

                if (sameDecision)
                {
                    foreach (var kv in cache.CachedCombatPerSkill)
                        perSkillStatus[kv.Key] = kv.Value;
                    return cache.CachedCombatStatus;
                }

                string target = currentEnemy?.DisplayName?.Text ?? currentEnemy?.LocalId
                    ?? currentArea?.DisplayName?.Text ?? currentArea?.LocalId ?? "current fight";
                string finishing = $"Finishing {target}";
                foreach (var skill in combatSkillEntities)
                    perSkillStatus[skill.Id] = !ctx.IsEntityUnlocked(skill) ? "Locked" : !isEnabled(skill.Id) ? "Off" : finishing;
                return finishing;
            }

            // Inspect player capabilities BEFORE picking skill/task (so Ranged/Magic without gear/ammo/runes don't brick lv1 Melee!)
            bool hasRangedGear = HasAnyUsableRangedWeaponAndAmmo(ctx, combat);
            bool hasMagicSpell = HasAnyAvailableMagicSpell(ctx, combat);

            bool IsSkillRunnable(GameEntity ent, ActiveMasteryGuildTask? task)
            {
                string lid = ent.LocalId;
                if (lid.Equals("Ranged", StringComparison.OrdinalIgnoreCase))
                    return hasRangedGear;
                if (lid.Equals("Magic", StringComparison.OrdinalIgnoreCase))
                    return hasMagicSpell;
                if (task != null)
                {
                    var tSpec = CombatFocusAutomation.ExtractCombatGoalSpec(combat, task);
                    if (tSpec.PlayerStyle != null)
                    {
                        if (tSpec.PlayerStyle.UsesSpells && !hasMagicSpell) return false;
                        if (tSpec.PlayerStyle.LocalId.Equals("Ranged", StringComparison.OrdinalIgnoreCase) && !hasRangedGear) return false;
                    }
                    if (tSpec.PlayerStance?.CombatStyle != null)
                    {
                        if (tSpec.PlayerStance.CombatStyle.UsesSpells && !hasMagicSpell) return false;
                        if (tSpec.PlayerStance.CombatStyle.LocalId.Equals("Ranged", StringComparison.OrdinalIgnoreCase) && !hasRangedGear) return false;
                    }
                    if (tSpec.RequiredSpell != null && (combat.MagicSpells?.ActiveSpells.TryGetValue(tSpec.RequiredSpell, out var sp) != true || sp == null || !sp.IsAvailable))
                        return false;
                }
                return true;
            }

            // Pick highest-priority enabled Combat skill + task respecting Focus priority + strict tier & 4-bucket order!
            GameEntity? activeSkill = null;
            ActiveMasteryGuildCategory? activeTier = null;
            ActiveMasteryGuildTask? activeTask = null;
            int bestTierRank = int.MaxValue;
            int bestKindRank = int.MaxValue;

            int playerCombatLv = GetPlayerCombatLevel(ctx.Game, combat);
            int playerMaxHp = Math.Max(10, combat.Player.Health.Max);
            int playerPower = GetPlayerPower(combat);
            var (usableFoodStacks, bestFoodHeal, totalUsableHeal) = GetUsableFoodSummary(ctx, combat);

            bool MatchesGoalFilters((CombatArea area, Enemy enemy) pair, CombatGoalSpec gs)
            {
                var (area, enemy) = pair;
                if (gs.RequiredArea != null && area != gs.RequiredArea) return false;
                if (gs.RequiredAreaCategory != null && area.Category != gs.RequiredAreaCategory) return false;
                if (gs.MinEnemyCombatLevel.HasValue && enemy.CombatLevel < gs.MinEnemyCombatLevel.Value) return false;
                if (gs.MaxEnemyCombatLevel.HasValue && enemy.CombatLevel > gs.MaxEnemyCombatLevel.Value) return false;
                if (gs.EnemyStyle != null && !enemy.AvailableStyles.Contains(gs.EnemyStyle)) return false;
                if (gs.RequireEnemyArmour && enemy.BaseArmour <= 0) return false;
                if (gs.RequireEnemyWard && enemy.BaseWard <= 0) return false;
                return true;
            }

            // a fight must also be affordable in HP. The game has no passive HP regeneration: without food HP only
            // comes back from rare effects, and Thieving and Agility need the same HP, so without food a kill may cost at most
            // a tenth of max HP; with food, what the food in the bank can heal plus most of the HP bar.
            string? SustainLimit(Enemy enemy, double killSeconds)
            {
                if (!double.IsFinite(killSeconds) || killSeconds <= 0) return null;
                double perKill = IncomingThreat(cache, combat, enemy).DamagePerSecond * killSeconds;
                double allowed = usableFoodStacks == 0 ? playerMaxHp * 0.10 : playerMaxHp * 0.70 + Math.Max(0, totalUsableHeal);
                if (perKill > allowed)
                    return $"loses ~{perKill:0} HP per kill (limit {allowed:0}{(usableFoodStacks == 0 ? " without food" : "")})";
                if (settings.RestockHealingFood && usableFoodStacks > 0 && currentEnemy != null && enemy != currentEnemy
                    && bestFoodHeal > 0 && perKill > playerMaxHp * 0.70)
                {
                    double cushion = Math.Min(bestFoodHeal * (settings.FoodStockTarget >= 4 ? 2.0 : 1.0), Math.Max(bestFoodHeal, perKill * 0.30));
                    if (perKill > allowed - cushion)
                        return $"needs more healing food buffer (~{perKill:0} HP per kill)";
                }
                return null;
            }

            // Task choice uses the same HP limit as the target search (with the gear worn now), so a task is not picked only
            // to find no affordable target, be put off for 10 minutes and have its gear prepared anyway.
            CombatPerformance? taskPerformance = null;
            Dictionary<(CombatArea, Enemy), double>? taskKillSeconds = null;
            string? PairBlocker((CombatArea area, Enemy enemy) pair)
            {
                var why = EnemySafetyBlocker(ctx, combat, pair.enemy, playerCombatLv, playerMaxHp, playerPower, usableFoodStacks, bestFoodHeal);
                if (why != null) return why;
                taskKillSeconds ??= new Dictionary<(CombatArea, Enemy), double>();
                if (!taskKillSeconds.TryGetValue(pair, out double seconds))
                {
                    taskPerformance ??= new CombatPerformance(combat, cache.KillTimes);
                    seconds = taskPerformance.Estimate(pair.enemy, pair.area).Seconds;
                    taskKillSeconds[pair] = seconds;
                }
                return SustainLimit(pair.enemy, seconds);
            }

            // why each skipped task can't be done now, shown in the status and in Copy diagnostics.
            string? SafetyOfPairs(IEnumerable<(CombatArea area, Enemy enemy)> pairs, string none)
            {
                string? first = null;
                int firstLevel = int.MaxValue;
                foreach (var pair in pairs)
                {
                    var why = PairBlocker(pair);
                    if (why == null) return null;
                    if (pair.enemy.CombatLevel < firstLevel)
                    {
                        firstLevel = pair.enemy.CombatLevel;
                        first = $"{pair.enemy.DisplayName?.Text ?? pair.enemy.LocalId} {why}";
                    }
                }
                return first ?? none;
            }

            bool slayerContractsOn = settings.UseSlayerContracts && enabledEntities.Any(entity => entity is SlayerEntity);

            string? TaskBlocker(ActiveMasteryGuildTask task, GameEntity taskEntity)
            {
                if (cache.DeferredCombatTasks.TryGetValue(task, out var retryAfter) && nowUtc < retryAfter)
                    return $"retrying in {Math.Max(1, (int)Math.Ceiling((retryAfter - nowUtc).TotalMinutes))}m";
                var gs = CombatFocusAutomation.ExtractCombatGoalSpec(combat, task);
                return TaskGoalBlocker(task, gs) ?? SlayerContractBlocker(task, gs, taskEntity);
            }

            // while targets must be the Slayer contract (Use Slayer contracts, a Slayer task, or Slayer itself), a task
            // whose enemies can't be the current contract was picked, found no target, was put off for 10 minutes and its gear
            // prepared anyway, again and again. Such tasks are now skipped with the reason; the target search is unchanged.
            string? SlayerContractBlocker(ActiveMasteryGuildTask task, CombatGoalSpec gs, GameEntity taskEntity)
            {
                bool slayerGoal = taskEntity is SlayerEntity || gs.NeedSlayerTask;
                if (!slayerGoal && !slayerContractsOn) return null;
                string why = slayerGoal ? "" : " (Use Slayer contracts is on)";
                var master = SelectCombatSlayerMaster(ctx, combat, gs);
                if (master == null) return "no unlocked Slayer master" + why;
                var contract = master.CurrentTask;
                if (contract == null) return null; // a contract is taken when combat starts
                string contractName = contract.DisplayName?.Text ?? contract.LocalId;
                if (gs.SpecificEnemy != null && gs.SpecificEnemy != contract)
                    return $"Slayer contract is {contractName}{why}";
                (CombatArea area, Enemy enemy)? contractPair = null;
                foreach (var pair in GetUnlockedCombatPairs(combat))
                {
                    if (pair.enemy == contract && master.GetCurrentTaskArea(pair.enemy) == pair.area && MatchesGoalFilters(pair, gs))
                    {
                        contractPair = pair;
                        break;
                    }
                }
                if (contractPair == null) return $"Slayer contract is {contractName}{why}";
                var wantedItem = gs.RequiredItem ?? AutoContext.ExtractTargetItem(task);
                if (wantedItem != null && MatchItemSourceScore(ctx, wantedItem, it => EnemyDropScore(contract, it)) <= 0)
                    return $"Slayer contract {contractName} doesn't drop {wantedItem.DisplayName?.Singular ?? wantedItem.LocalId}{why}";
                if (cache.SlowCombatTargets.TryGetValue(contract, out var slowUntil) && nowUtc < slowUntil)
                    return $"Slayer contract {contractName} is too slow for now{why}";
                var contractSafety = PairBlocker(contractPair.Value);
                return contractSafety == null ? null : $"Slayer contract {contractName} {contractSafety}{why}";
            }

            string? TaskGoalBlocker(ActiveMasteryGuildTask task, CombatGoalSpec gs)
            {
                var selectedXp = (trainingSkill as ILeveledEntity<ExperienceComponent>)?.Experience;
                if (gs.PlayerStance != null && !CombatFocusAutomation.TrainsSelectedSkill(gs.PlayerStance, trainingSkill.LocalId, selectedXp))
                    return $"needs {gs.PlayerStance.DisplayName?.Text ?? gs.PlayerStance.LocalId} stance (not the allowed {trainingSkill.LocalId} stance)";
                if (gs.PlayerStyle != null)
                {
                    string style = gs.PlayerStyle.UsesSpells ? "Magic" : gs.PlayerStyle.LocalId == "Ranged" ? "Ranged" : "Melee";
                    string trainingStyle = trainingSkill.LocalId is "Ranged" or "Magic" ? trainingSkill.LocalId : "Melee";
                    if (style != trainingStyle) return $"needs {style} (training {trainingSkill.LocalId})";
                }
                if (gs.RequiredEquippedItem != null
                    && !combat.Equipment.IsItemEquipped(gs.RequiredEquippedItem)
                    && ctx.GetItemCount(gs.RequiredEquippedItem) <= 0)
                {
                    return $"needs {gs.RequiredEquippedItem.DisplayName?.Singular ?? gs.RequiredEquippedItem.LocalId} equipped";
                }
                if (gs.RequiredToolbeltItem != null
                    && combat.Toolbelt?.IsItemEquipped(gs.RequiredToolbeltItem) != true
                    && ctx.GetUsableItemCount(gs.RequiredToolbeltItem) <= 0)
                {
                    return $"needs {gs.RequiredToolbeltItem.DisplayName?.Singular ?? gs.RequiredToolbeltItem.LocalId}";
                }

                if (gs.SpecificEnemy != null)
                {
                    string enemyName = gs.SpecificEnemy.DisplayName?.Text ?? gs.SpecificEnemy.LocalId;
                    if (!AutoContext.AreMet(gs.SpecificEnemy.Requirements) || !AutoContext.AreMet(gs.SpecificEnemy.DisplayRequirements))
                        return $"{enemyName} is locked";
                    if (gs.RequiredArea is Dungeon dungeon)
                        return combat.Areas.ActiveAreas.TryGetValue(dungeon, out var activeDungeon)
                            && AutoContext.AreMet(activeDungeon.UnlockRequirements) && AutoContext.AreMet(activeDungeon.DisplayRequirements)
                            ? null : $"{dungeon.DisplayName?.Text ?? dungeon.LocalId} is locked";
                    return SafetyOfPairs(GetUnlockedCombatPairs(combat).Where(pair => pair.enemy == gs.SpecificEnemy && MatchesGoalFilters(pair, gs)),
                        $"{enemyName} is not in an unlocked area");
                }

                if (gs.RequiredArea is Dungeon requiredDungeon)
                    return combat.Areas.ActiveAreas.TryGetValue(requiredDungeon, out var activeArea)
                        && AutoContext.AreMet(activeArea.UnlockRequirements) && AutoContext.AreMet(activeArea.DisplayRequirements)
                        ? null : $"{requiredDungeon.DisplayName?.Text ?? requiredDungeon.LocalId} is locked";

                var wantedItem = gs.RequiredItem ?? AutoContext.ExtractTargetItem(task);
                if (wantedItem != null)
                {
                    var droppers = GetUnlockedCombatPairs(combat)
                        .Where(p => MatchesGoalFilters(p, gs) && MatchItemSourceScore(ctx, wantedItem, it => EnemyDropScore(p.enemy, it)) > 0).ToList();
                    var dropWhy = SafetyOfPairs(droppers, $"no unlocked enemy drops {wantedItem.DisplayName?.Singular ?? wantedItem.LocalId}");
                    if (dropWhy == null) return null;
                    return FindSafeDungeonForItem(ctx, combat, wantedItem, playerCombatLv, playerMaxHp, playerPower, usableFoodStacks, bestFoodHeal) != null
                        ? null : dropWhy;
                }

                if (gs.MinEnemyCombatLevel.HasValue || gs.MaxEnemyCombatLevel.HasValue
                    || gs.EnemyStyle != null || gs.RequireEnemyArmour || gs.RequireEnemyWard
                    || gs.RequiredArea != null || gs.RequiredAreaCategory != null)
                {
                    string range = gs.MinEnemyCombatLevel.HasValue || gs.MaxEnemyCombatLevel.HasValue
                        ? $" level {gs.MinEnemyCombatLevel ?? 1}-{gs.MaxEnemyCombatLevel?.ToString() ?? "+"}" : "";
                    return SafetyOfPairs(GetUnlockedCombatPairs(combat).Where(p => MatchesGoalFilters(p, gs)),
                        $"no unlocked{(gs.EnemyStyle != null ? " " + gs.EnemyStyle.LocalId : "")} enemy{range}");
                }

                if (gs.NeedAutoEatHeal && usableFoodStacks == 0)
                    return "needs food";

                return null;
            }

            string TaskLabel(ActiveMasteryGuildTask task)
            {
                var gs = CombatFocusAutomation.ExtractCombatGoalSpec(combat, task);
                string kind = task.Task.Goal?.GetType().Name is { } goal ? (goal.EndsWith("Goal", StringComparison.Ordinal) ? goal[..^4] : goal)
                    : task.Task.ConditionGoal != null ? "Condition" : "Task";
                kind = kind switch { "KillEnemy" => "Kill", "EvadeAttacks" => "Evade", _ => kind };
                string count = task.ActiveGoal is { } active ? $" {active.CurrentProgress:0}/{active.MaxProgress:0}" : "";
                string range = gs.MinEnemyCombatLevel.HasValue || gs.MaxEnemyCombatLevel.HasValue
                    ? $" lv {gs.MinEnemyCombatLevel ?? 1}-{gs.MaxEnemyCombatLevel?.ToString() ?? "+"}" : "";
                string how = gs.PlayerStance?.DisplayName?.Text ?? gs.PlayerStyle?.DisplayName?.Text ?? "";
                return $"{kind}{count}{range}{(how.Length > 0 ? " · " + how : "")}";
            }

            var taskBlockers = cache.CombatTaskBlockers;
            taskBlockers.Clear();
            var taskSkill = enabledEntities.FirstOrDefault(e => e.Id == focusSkillId
                && (e == trainingSkill || e.LocalId is "Prayer" or "Hitpoints" or "Slayer")) ?? trainingSkill;
            if (focusSupplyReq == null)
            {
                foreach (var ent in new[] { taskSkill })
                {
                    if (ent is not IMasteryGuildEntity mge) continue;
                    if (ctx.GetManualTarget(ent.Id) is "BEST_GP" or "BEST_XP") continue;
                    var cats = AutoContext.GetOrderedCategories(mge.MasteryGuild);
                    for (int ti = 0; ti < cats.Count; ti++)
                    {
                        var cat = cats[ti];
                        if (cat.CompletedTasks >= cat.TotalTasks || !AutoContext.AreMet(cat.Category.Requirements)) continue;
                        bool foundInTier = false;
                        foreach (var task in GetOrderedTasksForSkill(ctx, ent, cat))
                        {
                            if (task.IsComplete) continue;
                            string? skipped = !IsSkillRunnable(ent, task)
                                ? (ent.LocalId is "Ranged" or "Magic" ? $"needs usable {ent.LocalId} gear" : "needs a usable weapon or spell")
                                : TaskBlocker(task, ent);
                            if (skipped != null)
                            {
                                if (taskBlockers.Count < 400)
                                    taskBlockers.Add((ti, $"{AutoContext.ShortTier(cat.Category.DisplayName?.Text)} {TaskLabel(task)}: {skipped}"));
                                continue;
                            }

                            foundInTier = true;
                            int kindRank = TaskKindTierOrder(AutoContext.ClassifyTaskForSkill(ent, task));
                            if (ti < bestTierRank || (ti == bestTierRank && kindRank < bestKindRank))
                            {
                                bestTierRank = ti;
                                bestKindRank = kindRank;
                                activeSkill = ent;
                                activeTier = cat;
                                activeTask = task;
                            }
                        }
                        if (foundInTier) break;
                    }
                }
            }

            activeSkill ??= trainingSkill;

            PerfMonitor.Mark("combat:checks");
            bool essentialEquipped = false;
            if (!IsSkillRunnable(trainingSkill, activeTask) && (nowUtc - cache.LastEssentialEquipUtc).TotalSeconds >= 10)
            {
                // Spells need spell use switched on and a wand or staff that gives their element (runes are only the
                // cost per cast); a bow needs its ammo. Gear is otherwise equipped after this check, so a skill missing
                // its weapon never got it: equip for the training skill here, then check again.
                cache.LastEssentialEquipUtc = nowUtc;
                if (trainingSkill.LocalId == "Magic" && combat.MagicSpells is { CanUseSpells: false } spellsOff)
                    spellsOff.ToggleSpellUse(true);
                if (settings.CombatBestGear)
                {
                    var skillProfile = CombatFocusAutomation.BuildProfile(ctx, combat, trainingSkill.LocalId,
                        (trainingSkill as ILeveledEntity<ExperienceComponent>)?.Experience, null, null, null,
                        combat.Enemy.Enemy, combat.Areas.CurrentArea?.Area);
                    CombatFocusAutomation.AutoEquipBestPerSlot(ctx, combat, skillProfile, protectedEquipSlots);
                    essentialEquipped = true;
                    CombatFocusAutomation.ManageMagicSpellsAndImbuements(ctx, combat, skillProfile);
                }
                hasRangedGear = HasAnyUsableRangedWeaponAndAmmo(ctx, combat);
                hasMagicSpell = HasAnyAvailableMagicSpell(ctx, combat);
            }
            bool blocked = !IsSkillRunnable(trainingSkill, activeTask);
            cache.CombatBlockedOnSupplies = blocked;
            if (blocked)
            {
                // Focused combat can plan its supplies; opted-in background Ranged/Magic may recover essential ammo/runes.
                // Dedicated best-gear preparation remains separate.
                string reason = trainingSkill.LocalId.Equals("Ranged", StringComparison.OrdinalIgnoreCase)
                    ? "Preparing a ranged weapon and ammo"
                    : "Preparing usable runes and a spell";
                return WaitForCombat(reason, perSkillStatus);
            }

            PerfMonitor.Mark("combat:task");
            var activeGoalSpec = focusSupplyReq?.QuestCombatGoal ?? CombatFocusAutomation.ExtractCombatGoalSpec(combat, activeTask);
            if (activeTask?.Task.TriggerGoal is ItemsOpenedTrigger && activeGoalSpec.RequiredItem != null)
            {
                ctx.TryOpenContainersFor(activeGoalSpec.RequiredItem);
                if (activeTask.IsComplete)
                    return WaitForCombat("Task completed from bank", perSkillStatus, pause: false);
            }
            var targetExpComp = (trainingSkill as ILeveledEntity<ExperienceComponent>)?.Experience;
            var desiredStance = focusSupplyReq?.RequiredAttackStance ?? activeGoalSpec.PlayerStance;
            var desiredStyle = focusSupplyReq?.RequiredCombatStyle ?? activeGoalSpec.PlayerStyle;

            var requiredEnemy = focusSupplyReq?.TargetEnemy ?? activeGoalSpec.SpecificEnemy;
            var dropItem = focusSupplyReq?.TargetItem ?? activeGoalSpec.RequiredItem ?? (activeTask != null ? AutoContext.ExtractTargetItem(activeTask) : null);
            bool requiredSlayerTarget = activeSkill is SlayerEntity || activeGoalSpec.NeedSlayerTask || slayerContractsOn;
            bool hasObjective = activeTask != null || requiredEnemy != null || dropItem != null || requiredSlayerTarget;
            var hintArea = activeGoalSpec.RequiredArea ?? (requiredEnemy != null ? FindUnlockedAreaForEnemy(combat, requiredEnemy) : null);
            bool SameGoal(CombatTargetProfile? p) => p != null && p.FocusLocalId == trainingSkill.LocalId
                && p.Task == activeTask && p.DesiredExpComp == targetExpComp
                && p.DesiredStance == desiredStance && p.RequestedStyle == desiredStyle
                && p.GoalSpec?.RequiredEquippedItem == activeGoalSpec.RequiredEquippedItem
                && p.GoalSpec?.RequiredToolbeltItem == activeGoalSpec.RequiredToolbeltItem
                && p.GoalSpec?.RequiredItem == activeGoalSpec.RequiredItem
                && p.GoalSpec?.RequiredSpell == activeGoalSpec.RequiredSpell
                && p.GoalSpec?.SpecificEnemy == activeGoalSpec.SpecificEnemy;
            // the active fight's profile goes stale when a pass ends early (e.g. waiting for food), while the last
            // equipped profile already matches the current goal; use whichever matches so gear is re-checked for the target
            // actually chosen, not for a target-less profile.
            var priorProfile = SameGoal(cache.ActiveCombatProfile) ? cache.ActiveCombatProfile
                : SameGoal(cache.LastEquippedCombatProfile) ? cache.LastEquippedCombatProfile
                : cache.ActiveCombatProfile ?? cache.LastEquippedCombatProfile;
            bool sameGoal = SameGoal(priorProfile);
            // The target hint belongs only to this exact task; never reuse another task's profile.
            var prepProfile = CombatFocusAutomation.BuildProfile(ctx, combat, trainingSkill.LocalId, targetExpComp,
                desiredStance, desiredStyle, activeGoalSpec, requiredEnemy ?? (sameGoal ? priorProfile!.TargetEnemy : null),
                hintArea ?? (sameGoal ? priorProfile!.TargetArea : null), activeTask);
            cache.CombatPreparationProfile = prepProfile;

            string DeferTask(string reason)
            {
                if (activeTask == null || focusSupplyReq != null) return reason;
                cache.DeferredCombatTasks[activeTask] = nowUtc.AddMinutes(10);
                cache.DeferredCombatPreparation = (prepProfile, nowUtc.AddMinutes(5));
                return reason;
            }

            // Equip the stance, weapon and supplies for the goal before estimating any candidate fight.
            int equipBankSig = ctx.ComputeBankSignature();
            string equipKey = $"{CombatFocusAutomation.StancePolicyKey(trainingSkill.Id)}|{activeSkill.Id}|{activeTask?.Task.Id}|{desiredStance?.Id}|{desiredStyle?.Id}|{activeGoalSpec.RequiredEquippedItem?.Id}|{activeGoalSpec.RequiredToolbeltItem?.Id}|{activeGoalSpec.RequiredSpell?.Id}|{requiredEnemy?.Id}|{hintArea?.Id}|{prayerEnabled}";
            // Gear changes with the goal (target, stance, skill). Otherwise it is re-checked between fights; during a fight
            // only once a minute, so loot arriving mid-fight can't swap gear back and forth (each change must be clearly better).
            bool midFight = combat.Action.State == CombatActionState.Fighting;
            double sinceEquip = (nowUtc - cache.LastCombatEquipUtc).TotalSeconds;
            // With the goal unchanged, re-check gear for the target actually chosen last time. The generic preparation
            // profile can prefer a different weapon (e.g. javelins), which then swapped back to the target's weapon in the
            // same pass: two gear changes within milliseconds on every re-check.
            var equipProfile = prepProfile;
            bool equipTargetKnown = equipProfile.TargetEnemy != null || equipProfile.TargetArea != null;
            double idleRecheckSec = equipTargetKnown ? 15.0 : 2.0;
            bool preparedGearThisPass = false;
            if (!correctTrainingStance || equipKey != cache.LastCombatStyleKey
                || (!midFight && (equipBankSig != cache.LastCombatEquipSignature || sinceEquip >= idleRecheckSec))
                || (midFight && sinceEquip >= 60.0))
            {
                if (equipBankSig != cache.LastCombatEquipSignature)
                    cache.DeferredCombatEnemies.Clear();
                cache.LastCombatEquipSignature = equipBankSig;
                cache.LastCombatStyleKey = equipKey;
                cache.LastCombatEquipUtc = nowUtc;
                bool equipBestNow = settings.CombatBestGear && !essentialEquipped;
                bool equipBeforeSearch = equipTargetKnown || !correctTrainingStance;
                if (equipBestNow)
                    preparedGearThisPass = equipBeforeSearch;
                PrepareCombatLoadout(ctx, combat, equipProfile, protectedEquipSlots, prayerEnabled, equipBestNow && equipBeforeSearch);
            }
            else if (equipTargetKnown && !essentialEquipped)
            {
                preparedGearThisPass = true;
            }

            PerfMonitor.Mark("combat:prepare");
            string? loadoutIssue = CombatFocusAutomation.GetGoalLoadoutIssue(ctx, combat, prepProfile)
                ?? GetCombatSupplyIssue(combat);
            if (loadoutIssue != null)
            {
                bool wrongStance = !CombatFocusAutomation.TrainsSelectedSkill(combat.Player.Stats.AttackStance.Value,
                    trainingSkill.LocalId, targetExpComp);
                return WaitForCombat(DeferTask(loadoutIssue), perSkillStatus, pause: wrongStance);
            }

            playerCombatLv = GetPlayerCombatLevel(ctx.Game, combat);
            playerMaxHp = Math.Max(10, combat.Player.Health.Max);
            playerPower = GetPlayerPower(combat);
            (usableFoodStacks, bestFoodHeal, totalUsableHeal) = GetUsableFoodSummary(ctx, combat);
            var performance = new CombatPerformance(combat, cache.KillTimes);
            bool SafeEnemy(Enemy enemy) =>
                (!cache.SlowCombatTargets.TryGetValue(enemy, out var until) || nowUtc >= until)
                && IsEnemySafe(ctx, combat, enemy, playerCombatLv, playerMaxHp, playerPower, usableFoodStacks, bestFoodHeal);

            (CombatArea? Area, Enemy? Enemy, Dungeon? Dungeon, double Seconds, double Rate) best = default;
            (CombatArea? Area, Enemy? Enemy, Dungeon? Dungeon, double Seconds, double Rate) slowBest = default;
            string preparationNeeded = string.Empty;
            double shortestBlocked = double.PositiveInfinity;

            // the target's rate is estimated with the gear worn now, and gear is then chosen for the target, so two
            // targets with similar rates took turns winning (each preferring a different ring/amulet) and the gear flipped
            // after every kill. The last fight's target for the same goal keeps its place unless another is clearly better.
            string? stickyTarget = sameGoal ? (priorProfile!.TargetEnemy?.LocalId ?? (priorProfile.TargetArea as Dungeon)?.LocalId) : null;
            double Score(string label, double rate) => label == stickyTarget ? rate * StickyTargetAdvantage : rate;
            bool Consider(string label, CombatEstimate estimate, double reward, bool objective)
            {
                if (reward <= 0) return false;
                bool viable = CombatTiming.IsWorthStarting(estimate.Seconds, objective, activeGoalSpec.KillTimeLimitSeconds)
                    && estimate.MaxDamage >= activeGoalSpec.MinSingleHitDamage;
                if (!viable)
                {
                    if (preparationNeeded.Length == 0 || estimate.Seconds < shortestBlocked)
                    {
                        shortestBlocked = estimate.Seconds;
                        preparationNeeded = $"{label} ({CombatTiming.FormatSeconds(estimate.Seconds)}/fight)";
                    }
                    return false;
                }
                double rate = Score(label, estimate.Rate(reward));
                return rate > best.Rate || (rate > 0 && rate == best.Rate && estimate.Seconds < best.Seconds);
            }

            double EnemyReward(Enemy enemy)
            {
                if (dropItem != null) return MatchItemSourceScore(ctx, dropItem, item => EnemyDropScore(enemy, item));
                if (activeGoalSpec.NeedGpFarm || ctx.GetManualTarget(activeSkill.Id) == "BEST_GP") return EnemyGpScore(enemy);
                if (requiredEnemy != null || requiredSlayerTarget) return 1;
                // Combat XP per kill = XP per damage × (HP + kill bonus 4 × armour + 50 × ward); overkill earns nothing.
                return Math.Max(1, enemy.BaseMaxHitpoints + 4.0 * Math.Max(0, enemy.BaseArmour) + 50.0 * Math.Max(0, enemy.BaseWard));
            }

            ActiveSlayerMaster? master = requiredSlayerTarget ? SelectCombatSlayerMaster(ctx, combat, activeGoalSpec) : null;
            if (master != null)
            {
                if (master.CurrentTask == null) master.StartInitialTask();
                if (master.CurrentTask != null && (!SafeEnemy(master.CurrentTask)
                    || !CombatTiming.IsWorthStarting(performance.Estimate(master.CurrentTask).Seconds, true))
                    && ctx.AutoPrepare && (nowUtc - cache.LastSlayerRerollUtc).TotalSeconds >= 60
                    && ctx.GetCurrencyCount(master.Data.RerollCost.Currency) / 10 >= master.Data.RerollCost.Quantity)
                {
                    cache.LastSlayerRerollUtc = nowUtc;
                    master.RerollTask();
                }
            }

            void FindEnemyTargets(bool contractOnly, bool objective)
            {
                var contract = contractOnly ? master?.CurrentTask : null;
                if (contractOnly && contract == null) return;
                var contractArea = contract == null ? null : master!.GetCurrentTaskArea(contract);
                foreach (var pair in GetUnlockedCombatPairs(combat))
                {
                    if (requiredEnemy != null && pair.enemy != requiredEnemy) continue;
                    if (contractOnly && (contract != pair.enemy || contractArea != pair.area)) continue;
                    if (!MatchesGoalFilters(pair, activeGoalSpec) || !SafeEnemy(pair.enemy)) continue;
                    if (requiredEnemy == null && cache.DeferredCombatEnemies.TryGetValue(pair.enemy, out var deferEnemyUntil)
                        && nowUtc < deferEnemyUntil)
                        continue;
                    var estimate = performance.Estimate(pair.enemy, pair.area);
                    if (SustainLimit(pair.enemy, estimate.Seconds) != null) continue;
                    // Weight XP, GP or drops per second by death risk so a slower but safer target can win.
                    double reward = EnemyReward(pair.enemy) * DeathRiskWeight(cache, combat, pair.enemy, estimate.Seconds, playerMaxHp, bestFoodHeal);
                    if (Consider(pair.enemy.LocalId, estimate, reward, objective))
                        best = (pair.area, pair.enemy, null, estimate.Seconds, Score(pair.enemy.LocalId, estimate.Rate(reward)));
                    else if (reward > 0
                        && !CombatTiming.IsWorthStarting(estimate.Seconds, objective, activeGoalSpec.KillTimeLimitSeconds)
                        && CombatTiming.CanTrainSlowly(estimate.Seconds, estimate.MaxDamage, activeGoalSpec.MinSingleHitDamage,
                            activeGoalSpec.KillTimeLimitSeconds))
                    {
                        double slowRate = estimate.Rate(reward);
                        if (slowRate > slowBest.Rate || (slowRate > 0 && slowRate == slowBest.Rate && estimate.Seconds < slowBest.Seconds))
                            slowBest = (pair.area, pair.enemy, null, estimate.Seconds, slowRate);
                    }
                }
            }

            FindEnemyTargets(requiredSlayerTarget, hasObjective);
            // keep training safely while a background Slayer contract is blocked. A Slayer focus or
            // an explicit task keeps its target requirements.
            bool trainingWithoutContract = slayerContractsOn && taskSkill is not SlayerEntity && activeTask == null
                && focusSupplyReq == null && best.Enemy == null && slowBest.Enemy == null;
            if (trainingWithoutContract)
                FindEnemyTargets(contractOnly: false, objective: false);

            if (!requiredSlayerTarget && (dropItem != null || activeGoalSpec.RequiredArea is Dungeon))
            {
                foreach (var area in combat.Areas.ActiveAreas.Values)
                {
                    if (area.Area is not Dungeon dungeon
                        || (activeGoalSpec.RequiredArea != null && activeGoalSpec.RequiredArea != dungeon)
                        || (activeGoalSpec.RequiredAreaCategory != null && dungeon.Category != activeGoalSpec.RequiredAreaCategory)
                        || !AutoContext.AreMet(area.UnlockRequirements) || !AutoContext.AreMet(area.DisplayRequirements)
                        || !IsDungeonSafe(ctx, combat, dungeon, playerCombatLv, playerMaxHp, playerPower, usableFoodStacks, bestFoodHeal))
                        continue;

                    double reward = dropItem != null ? MatchItemSourceScore(ctx, dropItem, item => DropsScore(dungeon.Rewards, item)) : 1;
                    if (reward <= 0) continue;
                    var estimate = EstimateDungeon(performance, dungeon, activeGoalSpec, requiredEnemy);
                    if (Consider(dungeon.LocalId, estimate, reward, hasObjective))
                        best = (null, null, dungeon, estimate.Seconds, Score(dungeon.LocalId, estimate.Rate(reward)));
                }
            }

            // with no task or goal driving combat, clear each unlocked dungeon once while it's safe
            // (first-clear rewards and unlocks), quickest first; normal training resumes once all are cleared.
            if (settings.ClearDungeonsOnce && !hasObjective && !requiredSlayerTarget && combat.Statistics?.DungeonCompleted is { } cleared)
            {
                (Dungeon? Dungeon, double Seconds) firstClear = (null, double.PositiveInfinity);
                foreach (var area in combat.Areas.ActiveAreas.Values)
                {
                    if (area.Area is not Dungeon dungeon || cleared.GetValue(dungeon) > 0
                        || !AutoContext.AreMet(area.UnlockRequirements) || !AutoContext.AreMet(area.DisplayRequirements)
                        || !IsDungeonSafe(ctx, combat, dungeon, playerCombatLv, playerMaxHp, playerPower, usableFoodStacks, bestFoodHeal))
                        continue;
                    var estimate = EstimateDungeon(performance, dungeon, activeGoalSpec, null);
                    if (double.IsFinite(estimate.Seconds) && estimate.Seconds < firstClear.Seconds
                        && CombatTiming.IsWorthStarting(estimate.Seconds, true, activeGoalSpec.KillTimeLimitSeconds))
                        firstClear = (dungeon, estimate.Seconds);
                }
                if (firstClear.Dungeon != null)
                    best = (null, null, firstClear.Dungeon, firstClear.Seconds, best.Rate);
            }

            // Nothing is fast enough: fight the best slow target instead of idling while better gear is prepared.
            bool slowFight = best.Enemy == null && best.Dungeon == null && slowBest.Enemy != null;
            if (slowFight) best = slowBest;
            var targetArea = best.Area;
            var targetEnemy = best.Enemy;
            var targetDungeon = best.Dungeon;
            if (targetEnemy == null && targetDungeon == null)
            {
                if (!preparedGearThisPass && settings.CombatBestGear
                    && (!combat.Action.IsStarted || combat.Action.State != CombatActionState.Fighting))
                {
                    PrepareCombatLoadout(ctx, combat, equipProfile, protectedEquipSlots, prayerEnabled, true);
                    cache.LastCombatEquipSignature = equipBankSig;
                    cache.LastCombatStyleKey = equipKey;
                    cache.LastCombatEquipUtc = nowUtc;
                }
                string reason = preparationNeeded.Length > 0 ? $"Preparing gear for {preparationNeeded}"
                    : requiredSlayerTarget && !trainingWithoutContract ? "Waiting for a safe Slayer contract"
                    : usableFoodStacks == 0 ? "Waiting for food or a safe target" : "Waiting for a safe goal target";
                return WaitForCombat(DeferTask(reason), perSkillStatus, pause: false);
            }

            BaseCombatArea? resolvedArea = (BaseCombatArea?)targetArea ?? targetDungeon;
            PerfMonitor.Mark("combat:target search");
            var profile = CombatFocusAutomation.BuildProfile(ctx, combat, trainingSkill.LocalId, targetExpComp, desiredStance,
                desiredStyle, activeGoalSpec, targetEnemy, resolvedArea, activeTask);
            PerfMonitor.Mark("combat:profile");
            cache.CombatPreparationProfile = profile;
            bool targetChanged = !Equals(equipProfile.TargetEnemy, profile.TargetEnemy)
                || !Equals(equipProfile.TargetArea, profile.TargetArea);
            if ((!preparedGearThisPass || targetChanged) && (!combat.Action.IsStarted || combat.Action.State != CombatActionState.Fighting))
            {
                PrepareCombatLoadout(ctx, combat, profile, protectedEquipSlots, prayerEnabled, settings.CombatBestGear);
                preparedGearThisPass = true;
                cache.LastCombatEquipUtc = nowUtc;
                cache.LastCombatEquipSignature = equipBankSig;
                cache.LastCombatStyleKey = equipKey;
                playerPower = GetPlayerPower(combat);
            }
            CombatLighting.Maintain(ctx, combat, profile, protectedEquipSlots,
                allowSwap: (!combat.Action.IsStarted || combat.Action.State != CombatActionState.Fighting)
                    && (!preparedGearThisPass || (!essentialEquipped && equipProfile.TargetArea == profile.TargetArea)));
            if (targetEnemy != null && !SafeEnemy(targetEnemy))
            {
                if (requiredEnemy == null)
                    cache.DeferredCombatEnemies[targetEnemy] = nowUtc.AddMinutes(2);
                return WaitForCombat(DeferTask($"Preparing safer gear for {targetEnemy.LocalId}"), perSkillStatus);
            }
            cache.LastEquippedCombatProfile = profile;

            int expectedIncomingHit = targetEnemy != null
                ? EstimateEnemyMaxHit(ctx.Cache, targetEnemy, combat)
                : Math.Max(5, playerMaxHp / 5);
            if (!ctx.EnsureFoodSafe(combat.Food, combat.Player.Health, expectedIncomingHit, out var hpStatus))
                return WaitForCombat(hpStatus, perSkillStatus);
            if (cache.CombatPausedForSafety)
                combat.Action.Unpause();

            string targetName = "Idle";
            bool continuingFight = false;
            if (targetDungeon != null)
            {
                if (!(combat.Action.IsStarted && combat.Areas.CurrentArea?.Area == targetDungeon))
                {
                    combat.Areas.SelectDungeon(targetDungeon);
                    Melvor2MultiSkill.ModLogger.Info($"Combat selected dungeon [{activeSkill.LocalId}]: {targetDungeon.LocalId}, ETA {CombatTiming.FormatSeconds(best.Seconds)}");
                }
                targetName = targetDungeon.DisplayName?.Text ?? targetDungeon.LocalId;
            }
            else if (targetArea != null && targetEnemy != null)
            {
                bool alreadyFighting = combat.Action.IsStarted
                    && combat.Areas.CurrentArea?.Area == targetArea
                    && combat.Areas.SelectedEnemy == targetEnemy;
                continuingFight = alreadyFighting && combat.Action.State == CombatActionState.Fighting;
                if (!alreadyFighting)
                {
                    combat.Areas.SelectEnemy(targetArea, targetEnemy);
                    string contractNote = trainingWithoutContract ? " (training while Slayer contract is unavailable)" : "";
                    Melvor2MultiSkill.ModLogger.Info($"Combat selected enemy [{activeSkill.LocalId}]: {targetEnemy.LocalId} in {targetArea.LocalId}, ETA {CombatTiming.FormatSeconds(best.Seconds)}{contractNote}");
                }
                targetName = targetEnemy.DisplayName?.Text ?? targetEnemy.LocalId;
            }
            PerfMonitor.Mark("combat:select");

            string tierLabel = focusSupplyReq != null && (targetEnemy != null || targetDungeon != null)
                ? $"Focus->{focusSupplyReq.ForSkillName}"
                : (activeTier != null ? AutoContext.ShortTier(activeTier.Category.DisplayName?.Text) : "MaxXP");
            string mainStatus = $"{tierLabel} ({activeSkill.DisplayName?.Text}): {targetName}";
            targetName = slowFight
                ? $"{targetName} {CombatTiming.FormatSeconds(best.Seconds)} · slow until gear improves"
                : $"{targetName} {CombatTiming.FormatSeconds(best.Seconds)}";

            // say when easier Mastery tasks were skipped and why, the reasons the player can act on first (every task and
            // its reason is in Copy diagnostics).
            int chosenTier = activeTier != null ? bestTierRank : int.MaxValue;
            int easierBlocked = 0;
            int reasonMask = 0;
            foreach (var (tier, text) in taskBlockers)
            {
                if (tier >= chosenTier) continue;
                easierBlocked++;
                reasonMask |= 1 << (text.Contains("without food", StringComparison.Ordinal) || text.EndsWith("needs food", StringComparison.Ordinal) ? 0
                    : text.Contains("hits up to", StringComparison.Ordinal) || text.Contains("HP per kill", StringComparison.Ordinal) ? 1
                    : text.Contains("Slayer contract", StringComparison.Ordinal) || text.Contains("Slayer master", StringComparison.Ordinal) ? 2
                    : text.Contains(" stance (not the allowed", StringComparison.Ordinal) ? 3
                    : text.Contains("needs a usable", StringComparison.Ordinal) || text.Contains("needs usable", StringComparison.Ordinal)
                        || text.Contains(" (training ", StringComparison.Ordinal) || text.EndsWith(" equipped", StringComparison.Ordinal) ? 4
                    : text.Contains("no unlocked", StringComparison.Ordinal) || text.Contains("not in an unlocked area", StringComparison.Ordinal)
                        || text.EndsWith(" is locked", StringComparison.Ordinal) ? 5
                    : 6);
            }
            string reasonText = string.Join(", ", Enumerable.Range(0, TaskBlockReasonNames.Length).Where(r => (reasonMask & (1 << r)) != 0)
                .Take(2).Select(r => TaskBlockReasonNames[r]));
            string blockedHint = easierBlocked == 0 ? ""
                : $" · {easierBlocked} easier task{(easierBlocked == 1 ? "" : "s")} blocked ({(reasonText.Length > 0 ? reasonText : "see Copy diagnostics")})";
            foreach (var e in combatSkillEntities)
            {
                if (!ctx.IsEntityUnlocked(e)) perSkillStatus[e.Id] = "Locked";
                else if (focusSupplyReq != null && e == activeSkill && (targetEnemy != null || targetDungeon != null)) perSkillStatus[e.Id] = $"{tierLabel}: {targetName}";
                else if (!isEnabled(e.Id)) perSkillStatus[e.Id] = "Off";
                else if (e == trainingSkill || e == activeSkill) perSkillStatus[e.Id] = $"{tierLabel}: {targetName}{blockedHint}";
                else if (e.LocalId == "Hitpoints") perSkillStatus[e.Id] = "Support: current fight";
                else if (e is SlayerEntity && trainingWithoutContract) perSkillStatus[e.Id] = "Waiting for a safe Slayer contract";
                else if (e.LocalId == "Prayer") perSkillStatus[e.Id] = combat.Prayer?.IsAnyPrayerActive() == true
                    ? "Support: prayer active"
                    : cache.PrayerReserveStatus.Length > 0 ? "Support: " + cache.PrayerReserveStatus : "Support: waiting for prayer";
                else perSkillStatus[e.Id] = $"Selected: {trainingSkill.DisplayName?.Text ?? trainingSkill.LocalId}";
            }

            // Keep the selected profile for the next recheck.
            cache.ActiveCombatProfile = profile;
            cache.CombatSlowAllowanceSeconds = slowFight ? best.Seconds : 0;
            // Keep the progress sample of a fight that simply continues, so a stuck fight is still noticed.
            if (!continuingFight) cache.CombatProgress = null;
            cache.CombatEncounterCompleted = false;
            cache.LastCombatDecisionKey = decisionKey;
            cache.LastCombatDecisionUtc = nowUtc;
            cache.CachedCombatStatus = mainStatus;
            cache.CachedCombatPerSkill.Clear();
            foreach (var kv in perSkillStatus)
                cache.CachedCombatPerSkill[kv.Key] = kv.Value;

            return mainStatus;
        }

        private static string? TryRecoverSlowCombat(AutoContext ctx, CombatEntity combat, DateTime now)
        {
            var cache = ctx.Cache;
            var enemy = combat.Enemy.Enemy;
            ObserveEnemyMaxHit(cache, combat);
            var goal = cache.ActiveCombatProfile?.GoalSpec;
            if (combat.Action.State != CombatActionState.Fighting || enemy == null || !combat.Player.HasTarget
                || combat.Areas.CurrentArea?.Area is Dungeon
                || goal?.NeedEvade == true || goal?.NeedArmourNegation == true || goal?.NeedWardNegation == true)
            {
                cache.CombatProgress = null;
                return null;
            }

            int remaining = combat.Enemy.Health.Current + combat.Enemy.Ward.Current;
            if (cache.CombatProgress is not { } sample)
            {
                cache.CombatProgress = new CombatProgressSample(now, remaining);
                return null;
            }

            double elapsed = (now - sample.Started).TotalSeconds;
            if (elapsed < 40) return null;
            double forecast = CombatPerformance.EstimateCurrentEnemy(combat).Seconds;
            if (!CombatTiming.ShouldRecover(elapsed, sample.HealthAndWard, remaining, forecast, cache.CombatSlowAllowanceSeconds))
                return null;

            combat.Action.TryStop(true);
            if (combat.Action.IsStarted) return null;

            cache.SlowCombatTargets[enemy] = now.AddMinutes(2);
            cache.RecoveringUntil = now.AddSeconds(2);
            cache.CombatProgress = null;
            cache.LastCombatDecisionUtc = DateTime.MinValue;
            string reason = $"Replanning {enemy.LocalId} ({CombatTiming.FormatSeconds(forecast)} remaining)";
            Melvor2MultiSkill.ModLogger.Info(reason);
            return reason;
        }

        /// <summary>names of the task-skip reasons in the combat status, in the order they are shown.</summary>
        private static readonly string[] TaskBlockReasonNames = { "no food", "enemies hit too hard", "not the Slayer contract",
            "stance not allowed", "other gear or style needed", "enemies not unlocked yet" };

        private static ActiveSlayerMaster? SelectCombatSlayerMaster(AutoContext ctx, CombatEntity combat, CombatGoalSpec spec)
        {
            var slayer = combat.SlayerTasks;
            if (slayer == null) return null;
            if (spec.RequiredSlayerMaster != null)
                return slayer.ActiveMasters.TryGetValue(spec.RequiredSlayerMaster, out var required)
                    && AutoContext.AreMet(required.Data.UnlockRequirements) ? required : null;
            if (slayer.SelectedMaster is { } selected && AutoContext.AreMet(selected.Data.UnlockRequirements))
                return selected;
            return slayer.ActiveMasters.Values.LastOrDefault(master => AutoContext.AreMet(master.Data.UnlockRequirements));
        }

        private static CombatEstimate EstimateDungeon(
            CombatPerformance performance, Dungeon dungeon, CombatGoalSpec goal, Enemy? requiredEnemy)
        {
            double seconds = 0;
            double maxDamage = 0;
            bool hasRequiredEnemy = requiredEnemy == null;
            for (int index = 0; index < dungeon.EnemyCount; index++)
            {
                double waveSeconds = 0;
                foreach (var choice in dungeon.GetEnemies(index).Items)
                {
                    if (choice.Enemy == null) continue;
                    var estimate = performance.Estimate(choice.Enemy, dungeon);
                    waveSeconds = Math.Max(waveSeconds, estimate.Seconds);
                    if (requiredEnemy == null || choice.Enemy == requiredEnemy)
                    {
                        hasRequiredEnemy = true;
                        maxDamage = Math.Max(maxDamage, estimate.MaxDamage);
                    }
                }
                seconds += waveSeconds;
            }
            return new CombatEstimate(hasRequiredEnemy && seconds > 0 ? seconds : double.PositiveInfinity, 0, maxDamage);
        }

        private static bool HasAnyUsableRangedWeaponAndAmmo(AutoContext ctx, CombatEntity combat)
        {
            static bool IsRangedWeapon(WeaponCapability wCap) =>
                wCap.Type?.Stances.Any(s => s.CombatStyle?.LocalId.Equals("Ranged", StringComparison.OrdinalIgnoreCase) == true) == true;

            bool WeaponHasAmmo(WeaponCapability wCap)
            {
                if (wCap.RequiredAmmoType == null) return true;
                if (combat.Equipment.IsAmmoEquipped(wCap.RequiredAmmoType)) return true;
                if (ctx.Bank?.Inventory == null) return false;
                return ctx.Bank.Inventory.Stacks.Any(st => ctx.AvailableEquipmentCount(st.Item, consumable: true) > 0
                    && st.Item.Capabilities.TryGet<EquipmentCapability>(out var ec)
                    && ec.AmmoType == wCap.RequiredAmmoType
                    && AutoContext.AreMet(ec.Requirements));
            }

            if (combat.Equipment.CurrentWeapon.Weapon != null
                && IsRangedWeapon(combat.Equipment.CurrentWeapon.Weapon)
                && WeaponHasAmmo(combat.Equipment.CurrentWeapon.Weapon))
                return true;

            if (ctx.Bank?.Inventory == null) return false;
            foreach (var st in ctx.Bank.Inventory.Stacks)
            {
                if (ctx.AvailableEquipmentCount(st.Item) <= 0) continue;
                if (!st.Item.Capabilities.TryGet<EquipmentCapability>(out var eqCap) || !AutoContext.AreMet(eqCap.Requirements)) continue;
                if (st.Item.Capabilities.TryGet<WeaponCapability>(out var wCap) && IsRangedWeapon(wCap) && WeaponHasAmmo(wCap))
                    return true;
            }
            return false;
        }

        private static void PrepareCombatLoadout(
            AutoContext ctx,
            CombatEntity combat,
            CombatTargetProfile profile,
            HashSet<EquipmentSlot>? protectedEquipSlots,
            bool prayerEnabled,
            bool equipBestGear)
        {
            if (equipBestGear)
                CombatFocusAutomation.AutoEquipBestPerSlot(ctx, combat, profile, protectedEquipSlots);
            CombatFocusAutomation.ManageCombatToolbelt(ctx, combat, profile, ctx.Cache.ProtectedGearItems);
            CombatFocusAutomation.ManageCombatPrayersAndBones(ctx, combat, profile, prayerEnabled);
            CombatFocusAutomation.ManageMagicSpellsAndImbuements(ctx, combat, profile);
        }

        private static bool HasAnyAvailableMagicSpell(AutoContext ctx, CombatEntity combat)
        {
            if (combat.MagicSpells?.ActiveSpells == null) return false;
            return combat.MagicSpells.ActiveSpells.Values.Any(s =>
                CombatFocusAutomation.IsSpellUsable(ctx, combat.MagicSpells, s));
        }

        private static double DropsScore(CombatDrops? drops, Item item)
        {
            if (drops == null) return 0;
            double s = 0;
            foreach (var fi in drops.FixedItems) if (fi.Item == item) s += 0.5 * (fi.MinQuantity + fi.MaxQuantity);
            foreach (var tbl in drops.ItemTables)
            {
                if (tbl.Table == null) continue;
                double tw = Math.Max(1, tbl.Table.TotalWeight);
                foreach (var w in tbl.Table.Items)
                    if (w.Item == item) s += tbl.Chance * (w.Weight / tw) * 0.5 * (w.MinQuantity + w.MaxQuantity);
            }
            return s;
        }

        private static double EnemyDropScore(Enemy enemy, Item item) => DropsScore(enemy.Drops, item);

        private static double EnemyGpScore(Enemy enemy)
        {
            if (enemy.Drops == null) return 0;
            double v = 0;
            foreach (var fc in enemy.Drops.FixedCurrencies)
                if (fc.Currency?.LocalId == "GoldPieces") v += 0.5 * (fc.MinQuantity + fc.MaxQuantity);
            foreach (var fi in enemy.Drops.FixedItems)
                v += (fi.Item?.SellsFor.Quantity ?? 0) * 0.5 * (fi.MinQuantity + fi.MaxQuantity);
            foreach (var tbl in enemy.Drops.ItemTables)
            {
                if (tbl.Table == null) continue;
                double tw = Math.Max(1, tbl.Table.TotalWeight);
                foreach (var w in tbl.Table.Items)
                    v += tbl.Chance * (w.Weight / tw) * (w.Item?.SellsFor.Quantity ?? 0) * 0.5 * (w.MinQuantity + w.MaxQuantity);
            }
            return v;
        }

        private static Dungeon? FindSafeDungeonForItem(
            AutoContext ctx,
            CombatEntity combat,
            Item wanted,
            int playerCombatLv,
            int playerMaxHp,
            int playerPower,
            int usableFoodStacks,
            int bestFoodHeal)
        {
            foreach (var activeArea in combat.Areas.ActiveAreas.Values)
            {
                if (activeArea.Area is not Dungeon dungeon) continue;
                if (!AutoContext.AreMet(activeArea.UnlockRequirements) || !AutoContext.AreMet(activeArea.DisplayRequirements))
                    continue;
                if (!IsDungeonSafe(ctx, combat, dungeon, playerCombatLv, playerMaxHp, playerPower, usableFoodStacks, bestFoodHeal))
                    continue;
                double score = MatchItemSourceScore(ctx, wanted, it => DropsScore(dungeon.Rewards, it));
                if (score > 0) return dungeon;
            }
            return null;
        }

        private static IEnumerable<(CombatArea area, Enemy enemy)> GetUnlockedCombatPairs(CombatEntity combat)
        {
            foreach (var activeArea in combat.Areas.ActiveAreas.Values)
            {
                if (activeArea.Area is not CombatArea area) continue;
                if (!AutoContext.AreMet(activeArea.UnlockRequirements) || !AutoContext.AreMet(activeArea.DisplayRequirements))
                    continue;
                foreach (var enemy in area.Enemies)
                {
                    if (AutoContext.AreMet(enemy.Requirements) && AutoContext.AreMet(enemy.DisplayRequirements))
                        yield return (area, enemy);
                }
            }
        }

        private static CombatArea? FindUnlockedAreaForEnemy(CombatEntity combat, Enemy target)
        {
            foreach (var (area, enemy) in GetUnlockedCombatPairs(combat))
            {
                if (enemy == target) return area;
            }
            return null;
        }

        public static List<(string Key, string Label)> GetSkillTargetOptions(Game game, GameEntity entity)
        {
            return new List<(string Key, string Label)>
            {
                ("AUTO", "Auto (Tasks, Goals, Mastery)"),
                ("BEST_XP", "Best XP"),
                ("BEST_GP", "Best Profit")
            };
        }
    }
}
