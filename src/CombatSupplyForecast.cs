#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.Characters.Triggers;
using GamesByMalcs.Melvor2.Components.CombatFood;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Combat;

namespace Melvor2MultiSkillMod.Automation
{
    internal readonly record struct CombatForecast(string Summary, string Supplies, bool ShortOnSupplies);

    internal static class CombatSupplyForecast
    {
        internal static double SecondsOfSupply(double quantity, double usePerSecond) =>
            double.IsFinite(usePerSecond) && usePerSecond > 0
                ? Math.Max(0, quantity) / usePerSecond : double.PositiveInfinity;

        internal static bool RunsOut(double supplySeconds, double fightSeconds) =>
            double.IsFinite(supplySeconds) && supplySeconds < fightSeconds;

        internal static CombatForecast Read(StaticGameCache cache)
        {
            if (cache.Combat is not { } combat || !combat.Action.IsStarted)
                return new("No active fight", "", false);
            if (combat.Action.State != CombatActionState.Fighting || !combat.Player.HasTarget || combat.Enemy.Enemy is not { } enemy)
                return new(combat.Action.IsPaused ? "Combat paused" : "Waiting for the next enemy", "", false);

            var settings = AutomationConfigStore.Settings;
            var ctx = new AutoContext(cache, settings.AutoPrepare, keepOneInBank: settings.KeepOneInBank, readOnly: true);
            var player = combat.Player;
            var foe = combat.Enemy;
            double playerTurns = 1000.0 / Math.Max(50, player.Stats.AttackInterval.Value);
            double foeTurns = 1000.0 / Math.Max(50, foe.Stats.AttackInterval.Value);
            double fight = CombatPerformance.EstimateCurrentEnemy(combat).Seconds;
            var lines = new List<string>();
            var shortages = new List<string>();

            void Add(string name, string amount, double seconds)
            {
                var duration = double.IsPositiveInfinity(seconds) ? "rate unavailable"
                    : seconds <= 0 ? "empty" : CombatTiming.FormatSeconds(seconds);
                lines.Add($"{name} · {amount} · {duration}");
                if (RunsOut(seconds, fight)) shortages.Add(name);
            }

            var ammoType = combat.Equipment.CurrentWeapon.Weapon?.RequiredAmmoType;
            if (ammoType != null)
            {
                int equipped = cache.AmmoSlotDef != null && combat.Equipment.TryGetActiveSlot(cache.AmmoSlotDef, out var slot)
                    && slot?.Equipped?.Equipment.AmmoType == ammoType ? slot.Quantity : 0;
                long spares = cache.AllEquipmentItems.Where(item => item.EqCap.AmmoType == ammoType
                    && AutoContext.AreMet(item.EqCap.Requirements)).Sum(item => (long)ctx.GetSpendableItemCount(item.Item));
                Add("Ammo", $"{equipped:N0} equipped" + (spares > 0 ? $", {spares:N0} in reserve" : ""),
                    SecondsOfSupply(equipped, playerTurns));
            }

            if (player.Stats.CombatStyle.Value?.UsesSpells == true)
            {
                if (combat.MagicSpells?.SelectedSpell is not { } spell)
                    Add("Runes", "select a spell", 0);
                else
                {
                    var spells = combat.MagicSpells;
                    var costs = spell.RuneStats.RuneCosts.Values.Select(cost => cost.Value);
                    if (spells.SelectedImbuement is { } imbue)
                        costs = costs.Concat(imbue.RuneStats.RuneCosts.Values.Select(cost => cost.Value));
                    var limiting = costs.GroupBy(cost => cost.Item).Select(group =>
                    {
                        long cost = group.Sum(entry => (long)entry.Quantity);
                        int usable = spells.Inventory.GetQuantity(group.Key);
                        return (Item: group.Key, Usable: usable, Casts: cost > 0 ? usable / cost : long.MaxValue);
                    }).Where(cost => cost.Casts < long.MaxValue).OrderBy(cost => cost.Casts).FirstOrDefault();
                    if (limiting.Item != null)
                        Add("Runes", $"{limiting.Usable:N0} {limiting.Item.DisplayName?.Singular ?? limiting.Item.LocalId}",
                            SecondsOfSupply(limiting.Casts, playerTurns));
                }
            }

            if (combat.Prayer is { } prayer)
            {
                var rates = new Dictionary<Currency, double>();
                foreach (var slot in prayer.ActiveSlots.Values)
                {
                    var active = slot.Active ?? slot.Selected;
                    if (active == null) continue;
                    var cost = active.Stats.Cost.Value;
                    if (cost.Quantity <= 0) continue;
                    double frequency = active.ConsumesOn is AttackTurnBufferedTrigger attack
                        ? ReferenceEquals(attack.Character, foe) ? foeTurns : playerTurns
                        : playerTurns + foeTurns;
                    rates[cost.Currency] = rates.GetValueOrDefault(cost.Currency) + cost.Quantity * frequency;
                }
                foreach (var (currency, rate) in rates)
                {
                    long points = ctx.GetCurrencyCount(currency);
                    Add(currency.LocalId == "PrayerPoints" ? "Prayer" : currency.DisplayName?.Text ?? currency.LocalId,
                        $"{points:N0} points", SecondsOfSupply(points, rate));
                }
            }

            if (combat.Food is { } food && cache.Bank is { } bank)
            {
                double healing = bank.Inventory.Stacks.Select(stack => stack.Item).Distinct()
                    .Where(item => item.Capabilities.TryGet<FoodCapability>(out _))
                    .Sum(item => (double)ctx.GetSpendableItemCount(item) * cache.GetFoodHealing(food, item, item.Capabilities.Get<FoodCapability>()!));
                int low = foe.ModifyAttackDamage((int)foe.Stats.MinHit.Value, foe.DamageType).Modified;
                int high = foe.ModifyAttackDamage((int)foe.Stats.MaxHit.Value, foe.DamageType).Modified;
                double chance = Math.Clamp(foe.TargetStats?.HitChance.Value ?? 0, 0, 1);
                double damage = Math.Max(0, (low + (double)high) / 2) * chance * foeTurns;
                Add("Food", $"{healing:N0} healing in bank", SecondsOfSupply(healing, damage));
            }

            string name = enemy.DisplayName?.Text ?? enemy.LocalId;
            string summary = $"{name} · {(double.IsFinite(fight) ? CombatTiming.FormatSeconds(fight) + " remaining" : "No effective damage estimated")}";
            if (combat.Action.IsPaused) summary = $"Paused · {summary}";
            if (shortages.Count > 0)
                lines.Add($"May run out before the fight ends · {string.Join(", ", shortages)}");
            return new(summary, string.Join("\n", lines), shortages.Count > 0);
        }
    }
}
