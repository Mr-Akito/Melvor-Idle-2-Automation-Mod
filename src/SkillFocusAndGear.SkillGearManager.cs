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
    internal static class SkillGearManager
    {
        private static readonly HashSet<string> CombatIds = new(StringComparer.OrdinalIgnoreCase)
        {
            "Attack", "Strength", "Defence", "Hitpoints", "Ranged", "Magic", "Prayer", "Slayer"
        };

        private static bool IsBeneficialWhenNegative(string statName)
        {
            return statName.Contains("Interval", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("PrayerCost", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("IngredientCost", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("DamageTaken", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("EatsQuantity", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("AutomationCost", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("Difficulty", StringComparison.OrdinalIgnoreCase);
        }

        private static double GetStatWeight(string statName, double signedValue)
        {
            if (statName.Contains("PercentXPGained", StringComparison.OrdinalIgnoreCase))
                return signedValue * 1400.0;
            if (statName.Contains("Doubling", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("AdditionalProduct", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("ProductQuantity", StringComparison.OrdinalIgnoreCase))
                return signedValue * 1150.0;
            if (statName.Contains("Preservation", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("SkipStep", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("SkipTracking", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("MaintenanceSkip", StringComparison.OrdinalIgnoreCase))
                return signedValue * 1050.0;
            if (statName.Contains("Percent", StringComparison.OrdinalIgnoreCase) && statName.Contains("Interval", StringComparison.OrdinalIgnoreCase))
                return signedValue * 1100.0;
            if (statName.Contains("Flat", StringComparison.OrdinalIgnoreCase) && statName.Contains("Interval", StringComparison.OrdinalIgnoreCase))
                return signedValue * 0.08;
            if (statName.Contains("Rare", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("SpecialProduct", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("OnCutItem", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("OnHitItem", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("BarItem", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("EssenceItem", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("StoneItem", StringComparison.OrdinalIgnoreCase))
                return signedValue * 950.0;
            if (statName.Contains("Stealth", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("Fortune", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("Perception", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("Proficiency", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("Protection", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("Happiness", StringComparison.OrdinalIgnoreCase))
                return signedValue * 10.0;
            if (statName.Contains("Chance", StringComparison.OrdinalIgnoreCase))
                return signedValue * 850.0;
            if (statName.Contains("Currency", StringComparison.OrdinalIgnoreCase)
                || statName.Contains("Knowledge", StringComparison.OrdinalIgnoreCase))
                return signedValue * 650.0;
            return signedValue * 25.0;
        }

        private static bool ContextMatchesSkill(ComponentModifierContext? ctxObj, GameEntity targetSkill, bool targetIsCombat, string statsType, out double multiplier)
        {
            multiplier = 1.0;
            if (ctxObj?.Objects != null && ctxObj.Objects.Count > 0)
            {
                foreach (var obj in ctxObj.Objects)
                {
                    if (ReferenceEquals(obj, targetSkill))
                    {
                        multiplier = 2.0;
                        return true;
                    }
                    if (obj is GameComponent gc && gc.Entity != null)
                    {
                        if (ReferenceEquals(gc.Entity, targetSkill))
                        {
                            multiplier = 2.0;
                            return true;
                        }
                        if (targetIsCombat && (gc.Entity is CombatEntity
                            || gc.Entity.LocalId.Equals("Slayer", StringComparison.OrdinalIgnoreCase)
                            || gc.Entity.LocalId.Equals("Prayer", StringComparison.OrdinalIgnoreCase)))
                        {
                            multiplier = ReferenceEquals(gc.Entity, targetSkill) ? 2.2 : 1.0;
                            return true;
                        }
                    }
                }
                return false;
            }

            if (statsType.Contains("Prayer", StringComparison.OrdinalIgnoreCase)
                || statsType.Contains("Combat", StringComparison.OrdinalIgnoreCase))
            {
                return targetIsCombat;
            }
            if (targetIsCombat || string.IsNullOrEmpty(statsType)) return true;
            string id = statsType.Split(':')[^1];
            string[] skilling = { "Woodcutting", "Mining", "Fishing", "Firemaking", "Cooking", "Herblore", "Smithing",
                "Crafting", "Fletching", "Runecrafting", "Beastcrafting", "Hunting", "Agility", "Thieving", "Farming", "Ranching", "Astrology" };
            return !skilling.Any(prefix => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                || id.StartsWith(targetSkill.LocalId, StringComparison.OrdinalIgnoreCase);
        }

        public static double ScoreModifierValues(ModifierValues? bonuses, GameEntity targetSkill, bool targetIsCombat, string? mode = null)
        {
            if (bonuses == null) return 0;
            double score = 0;

            foreach (var g in bonuses.Global)
            {
                if (g.Condition != null && !g.Condition.IsMet)
                    continue;
                double signed = g.Kind == ModifierKind.Negative ? -g.Value : g.Value;
                score += Math.Abs(signed) * 400.0 * Math.Sign(signed);
            }

            foreach (var c in bonuses.Component)
            {
                string statName = c.Stat?.Name ?? string.Empty;
                string statsType = c.Stat?.StatsClassId ?? string.Empty;
                if (!ContextMatchesSkill(c.LocalContext, targetSkill, targetIsCombat, statsType, out double ctxMult))
                    continue;

                double condFactor = 1.0;
                if (c.Condition != null && !c.Condition.IsMet)
                {
                    condFactor = targetIsCombat && targetSkill.LocalId.Equals("Slayer", StringComparison.OrdinalIgnoreCase)
                        ? 0.9
                        : 0.25;
                }

                double signed = IsBeneficialWhenNegative(statName) ? -c.Value : c.Value;
                double priority = 1.0;
                if (!targetIsCombat && mode == "BEST_XP" && statName.Contains("XP", StringComparison.OrdinalIgnoreCase))
                    priority = 2.0;
                if (!targetIsCombat && mode == "BEST_GP" && (statName.Contains("Currency", StringComparison.OrdinalIgnoreCase)
                    || statName.Contains("Product", StringComparison.OrdinalIgnoreCase)
                    || statName.Contains("Preservation", StringComparison.OrdinalIgnoreCase)))
                    priority = 1.65;
                score += GetStatWeight(statName, signed) * ctxMult * condFactor * priority;
            }

            return score;
        }

        public static bool IsConsumable(ToolbeltCapability tool) => tool.CanEquipQuantity || tool.ConsumesOn?.Count > 0;

        /// <summary>the skill has finished its reachable upgrades and Mastery tasks (Completionist endgame gate).</summary>
        internal static bool OtherConsumablesGateOpen(AutoContext ctx, GameEntity skill)
        {
            var now = ModClock.UtcNow;
            var gates = ctx.Cache.OtherConsumablesGate;
            // The answer only changes when the skill finishes its upgrades/tasks, so a 5-minute re-check is plenty and keeps
            // the (expensive) endgame check off the hot path now that the switch is on by default.
            if (gates.TryGetValue(skill.Id, out var cached) && (now - cached.CheckedUtc).TotalSeconds < 300) return cached.Open;
            bool open = FocusSupplyPlanner.CompletionSkillFinished(ctx, skill);
            gates[skill.Id] = (now, open);
            return open;
        }

        /// <summary>the skill's potion slot (e.g. WoodcuttingPotion, MiningPotion), as opposed to utility/tool slots.</summary>
        internal static bool IsPotionSlot(ToolbeltSlotType? slotType) =>
            slotType?.Category?.LocalId == "Potion";

        /// <summary>
        /// Scores a toolbelt item for <paramref name="skill"/>, combining its direct modifiers with any
        /// applicable <see cref="EquipmentSetBonus"/> unlocked by equipped or bank-available set pieces.
        /// </summary>
        public static double ScoreToolbeltItem(
            StaticGameCache? cache,
            ToolbeltComponent? belt,
            GameEntity skill,
            Item item,
            ToolbeltCapability tool,
            string? mode = null,
            AutoContext? ctx = null)
        {
            double score = ScoreModifierValues(tool.Bonuses, skill, false, mode);
            if (belt == null || item == null) return score;

            IReadOnlyList<GamesByMalcs.Melvor2.Components.Equipment.EquipmentSetBonus>? sets = null;
            try { sets = belt.GetSetBonusesForItem(item); } catch { sets = null; }
            if (sets == null || sets.Count == 0) return score;

            foreach (var set in sets)
            {
                if (set?.Bonuses == null || !set.AppliesToComponent(belt)) continue;
                int equippedOther = 0;
                int ownedOther = 0;
                if (set.Items != null)
                {
                    foreach (var piece in set.Items)
                    {
                        if (piece == null || piece == item) continue;
                        if (belt.IsItemEquipped(piece))
                        {
                            equippedOther++;
                        }
                        else if (cache?.Bank?.Inventory is { } inv
                            && !cache.IsBankItemLocked(inv, piece)
                            && inv.GetQuantity(piece) > (ctx?.ReservedItemCount(piece) ?? 0)
                            && piece.Capabilities.TryGet<ToolbeltCapability>(out var ptb)
                            && AutoContext.AreMet(ptb.Requirements)
                            && belt.GetAvailableSlotsForItem(piece).Any(slot => slot.Slot != null && AutoContext.AreMet(slot.Slot.UnlockRequirements)))
                        {
                            ownedOther++;
                        }
                    }
                }

                int withEquipped = 1 + equippedOther;
                int withAvailable = withEquipped + ownedOther;
                foreach (var tier in set.Bonuses)
                {
                    double bonus = ScoreModifierValues(tier.Modifiers, skill, false, mode);
                    if (bonus <= 0) continue;
                    if (withEquipped >= tier.ItemCount)
                        score += bonus;
                    else if (withEquipped >= Math.Max(2, tier.ItemCount - 1))
                        score += bonus * 0.45;
                    else if (withAvailable >= tier.ItemCount)
                        score += bonus * 0.35;
                }
            }

            return score;
        }

        private const double GearUpgradeMargin = 0.05;

        private sealed record SetGearSlot(ToolbeltSlot Definition, IActiveToolbeltSlot Active, Item? Held,
            List<(Item? Item, double Score)> Options);

        private static int OptimizeEquipmentSets(AutoContext ctx, GameEntity skill, IToolbeltEntity owner,
            HashSet<Item> taskItems, string? mode, HashSet<ToolbeltSlot> managedSlots)
        {
            var belt = owner.Toolbelt;
            var equipped = new HashSet<Item>();
            var sets = new HashSet<EquipmentSetBonus>();
            var slots = new List<SetGearSlot>();

            bool AddSets(Item item)
            {
                if (!belt.TryGetSetBonusesForItem(item, out var itemSets) || itemSets == null) return false;
                bool found = false;
                foreach (var set in itemSets)
                {
                    if (!set.AppliesToComponent(belt) || set.Items == null || set.Bonuses == null) continue;
                    sets.Add(set);
                    found = true;
                }
                return found;
            }

            foreach (var slot in belt.Config.ToolbeltSlots)
            {
                if (!belt.TryGetActiveSlot(slot, out var active) || active == null) continue;
                var held = active.Equipped;
                if (held != null) equipped.Add(held.Item);
                if (slot.FitsType == null || slot.FitsType.LocalId == "MiningSightingsLog"
                    || !AutoContext.AreMet(slot.UnlockRequirements) || (held != null && taskItems.Contains(held.Item))
                    || !ctx.Cache.ToolbeltItemsBySlotType.TryGetValue(slot.FitsType, out var choices)
                    || choices.Any(choice => IsConsumable(choice.TbCap))) continue;

                var options = new List<(Item? Item, double Score)>
                {
                    (held?.Item, ScoreModifierValues(held?.Toolbelt.Bonuses, skill, false, mode))
                };
                bool hasSet = held != null && AddSets(held.Item);
                foreach (var (item, capability) in choices)
                {
                    if (belt.IsItemEquipped(item) || !AutoContext.AreMet(capability.Requirements)
                        || ctx.AvailableEquipmentCount(item) <= 0
                        || !belt.GetAvailableSlotsForItem(item).Any(target => target.Slot == slot)) continue;

                    bool setPiece = AddSets(item);
                    hasSet |= setPiece;
                    double score = ScoreModifierValues(capability.Bonuses, skill, false, mode);
                    if (setPiece || score > 0) options.Add((item, score));
                }
                if (!hasSet) continue;
                managedSlots.Add(slot);
                if (options.Count > 1) slots.Add(new SetGearSlot(slot, active, held?.Item, options));
            }

            if (slots.Count == 0) return 0;

            // Each tier belongs to the complete loadout. Counting it on individual pieces can trap
            // the player in the current set even when several available swaps form a better set.
            var tiers = sets.Select(set => (set.Items, Bonuses: set.Bonuses.Select(tier =>
                (tier.ItemCount, Score: ScoreModifierValues(tier.Modifiers, skill, false, mode))).ToArray())).ToArray();
            double SetScore()
            {
                double score = 0;
                foreach (var (pieces, bonuses) in tiers)
                {
                    int count = pieces.Count(equipped.Contains);
                    foreach (var (needed, bonus) in bonuses)
                        if (count >= needed) score += bonus;
                }
                return score;
            }

            double baselineScore = slots.Sum(slot => slot.Options[0].Score) + SetScore();
            double bestScore = baselineScore;
            int bestChanges = 0;
            var best = new Item?[slots.Count];
            var selected = new Item?[slots.Count];
            foreach (var slot in slots)
                if (slot.Held != null) equipped.Remove(slot.Held);

            void Search(int index, double directScore, int changes)
            {
                if (index == slots.Count)
                {
                    double score = directScore + SetScore();
                    if (score <= baselineScore + GearUpgradeMargin || score < bestScore
                        || (score == bestScore && changes >= bestChanges)) return;
                    bestScore = score;
                    bestChanges = changes;
                    selected.CopyTo(best, 0);
                    return;
                }

                var slot = slots[index];
                foreach (var (item, score) in slot.Options)
                {
                    if (item != null && !equipped.Add(item)) continue;
                    selected[index] = item;
                    Search(index + 1, directScore + score, changes + (item == slot.Held ? 0 : 1));
                    if (item != null) equipped.Remove(item);
                }
            }

            Search(0, 0, 0);
            if (bestChanges == 0) return 0;

            for (int index = 0; index < slots.Count; index++)
            {
                var slot = slots[index];
                if (best[index] is not { } item || item == slot.Held) continue;
                owner.ToolbeltEquipping.EquipItem(item, 1, slot.Definition);
                if (slot.Active.Equipped?.Item == item) continue;

                // Undo earlier swaps if the game rejects the batch partway through.
                for (int restore = index; restore >= 0; restore--)
                {
                    var original = slots[restore];
                    if (original.Active.Equipped?.Item == original.Held) continue;
                    if (original.Held != null) owner.ToolbeltEquipping.EquipItem(original.Held, 1, original.Definition);
                    else owner.ToolbeltEquipping.UnequipSlot(original.Definition);
                }
                return slots.Count(planned => planned.Active.Equipped?.Item != planned.Held);
            }

            return bestChanges;
        }

        public static int OptimizeSkillToolbelt(AutoContext ctx, GameEntity skill)
        {
            if (skill is not IToolbeltEntity owner || owner.Toolbelt == null || owner.ToolbeltEquipping == null
                || ctx.Bank?.Inventory == null || CombatIds.Contains(skill.LocalId)) return 0;
            var controls = AutomationConfigStore.Controls(skill.Id);
            if (!controls.AutoLoadout && controls.UsePotions) return 0;
            var cache = ctx.Cache;
            var now = ModClock.UtcNow;
            if (cache.LastToolbeltCheck.TryGetValue(skill.Id, out var last) && (now - last).TotalSeconds < 2.5) return 0;
            cache.LastToolbeltCheck[skill.Id] = now;

            string? mode = ctx.GetManualTarget(skill.Id);
            var required = CollectActiveTaskToolbeltItems(skill);
            double actionValue = SkillAutomationHandlers.ActionOutputValue(SkillAutomationEngine.ActionFor(skill));
            var managedSlots = new HashSet<ToolbeltSlot>();
            int changes = controls.AutoLoadout ? OptimizeEquipmentSets(ctx, skill, owner, required, mode, managedSlots) : 0;
            var belt = owner.Toolbelt;
            bool? otherConsumablesOpen = null;
            // non-potion consumables are low priority - only once this skill's upgrades and Mastery tasks are
            // finished (re-checked at most every 5 minutes per skill).
            bool OtherConsumablesAllowed() => otherConsumablesOpen ??= controls.UseOtherConsumables && OtherConsumablesGateOpen(ctx, skill);
            foreach (var slot in belt.Config.ToolbeltSlots)
            {
                if (managedSlots.Contains(slot) || slot.FitsType == null || !AutoContext.AreMet(slot.UnlockRequirements)
                    || !belt.TryGetActiveSlot(slot, out var active) || active == null) continue;
                // MiningSightings manages the Sightings Log slot (its own switches and bank reserves).
                if (slot.FitsType.LocalId == "MiningSightingsLog") continue;
                bool potionSlot = IsPotionSlot(slot.FitsType);

                var held = active.Equipped;
                if (held != null && IsConsumable(held.Toolbelt) && !required.Contains(held.Item)
                    && (potionSlot ? !controls.UsePotions : !OtherConsumablesAllowed()))
                {
                    owner.ToolbeltEquipping.UnequipSlot(slot);
                    if (active.Equipped == null) changes++;
                    continue;
                }
                if (!controls.AutoLoadout || (held != null && required.Contains(held.Item))) continue;
                if (!cache.ToolbeltItemsBySlotType.TryGetValue(slot.FitsType, out var choices)) continue;
                double currentScore = held == null ? 0 : ScoreToolbeltItem(cache, belt, skill, held.Item, held.Toolbelt, mode, ctx);
                var ordered = choices.Select(candidate => (candidate.Item, candidate.TbCap,
                        Score: ScoreToolbeltItem(cache, belt, skill, candidate.Item, candidate.TbCap, mode, ctx)))
                    .Where(candidate => candidate.Score > 0 && (candidate.Item == held?.Item || candidate.Score > currentScore + GearUpgradeMargin))
                    .OrderByDescending(candidate => candidate.Score).ThenBy(candidate => candidate.Item.Id, StringComparer.Ordinal);
                foreach (var candidate in ordered)
                {
                    if (!AutoContext.AreMet(candidate.TbCap.Requirements) || ctx.IsBankItemLocked(candidate.Item)) continue;
                    bool consumable = IsConsumable(candidate.TbCap);
                    if (consumable && (potionSlot ? !controls.UsePotions
                        : !required.Contains(candidate.Item) && !OtherConsumablesAllowed())) continue;
                    // a potion that costs more than its share of what the action makes isn't worth using up.
                    if (consumable && !required.Contains(candidate.Item)
                        && !SkillAutomationHandlers.ConsumableCostAcceptable(SkillAutomationHandlers.UnitValue(candidate.Item), actionValue, mode))
                        continue;
                    bool same = held?.Item == candidate.Item;
                    // The game adds quantity to the existing slot when the item is already equipped.
                    if (!same && (belt.IsItemEquipped(candidate.Item)
                        || !belt.GetAvailableSlotsForItem(candidate.Item).Any(target => target.Slot == slot))) continue;
                    int available = consumable ? ctx.GetSpendableItemCount(candidate.Item)
                        : ctx.AvailableEquipmentCount(candidate.Item);
                    // potions exist to be used, so Keep One doesn't hold back the last copy for an open potion slot.
                    // Quest, Focus, gear and recipe holds and bank locks still apply (AvailableEquipmentCount excludes them).
                    if (consumable && ctx.KeepOneInBank && IsPotionSlot(slot.FitsType))
                        available = Math.Max(available, Math.Min(available + 1, ctx.AvailableEquipmentCount(candidate.Item)));
                    if (available <= 0) continue;
                    if (same && (!candidate.TbCap.CanEquipQuantity || active.Quantity >= 8)) continue;
                    owner.ToolbeltEquipping.EquipItem(candidate.Item,
                        candidate.TbCap.CanEquipQuantity ? Math.Min(available, Math.Max(1, 24 - (same ? active.Quantity : 0))) : 1, slot);
                    if (active.Equipped?.Item != candidate.Item) continue;
                    changes++;
                    break;
                }
            }
            return changes;
        }

        public static void EnsureBestGear(
            AutoContext ctx,
            string? gearSkillId,
            out string gearSummary,
            out HashSet<EquipmentSlot> protectedEquipSlots,
            out HashSet<Item> protectedGearItems)
        {
            var cache = ctx.Cache;
            protectedEquipSlots = cache.ProtectedEquipSlots;
            protectedGearItems = cache.ProtectedGearItems;

            var now = ModClock.UtcNow;
            bool needRefresh = !string.Equals(cache.LastGearSkillId, gearSkillId, StringComparison.OrdinalIgnoreCase)
                || (now - cache.LastGearEvalUtc).TotalSeconds >= 2.0;

            if (!needRefresh)
            {
                gearSummary = cache.CachedGearSummary;
                return;
            }

            cache.LastGearSkillId = gearSkillId;
            cache.LastGearEvalUtc = now;
            protectedEquipSlots.Clear();
            protectedGearItems.Clear();

            if (string.IsNullOrWhiteSpace(gearSkillId) || !cache.SkillById.TryGetValue(gearSkillId, out var targetSkill))
            {
                gearSummary = "Auto Combat";
                cache.CachedGearSummary = gearSummary;
                return;
            }

            if (!ctx.IsEntityUnlocked(targetSkill))
            {
                gearSummary = $"{targetSkill.DisplayName?.Text ?? targetSkill.LocalId} (Locked)";
                cache.CachedGearSummary = gearSummary;
                return;
            }

            bool targetIsCombat = CombatIds.Contains(targetSkill.LocalId);
            string skillDisplay = targetSkill.DisplayName?.Text ?? targetSkill.LocalId;
            int equippedChanges = 0;

            // 1. Optimize Target Skill Toolbelt Slots (and record task-required items we must preserve)
            var taskRequiredItems = CollectActiveTaskToolbeltItems(targetSkill);
            if (targetIsCombat && cache.Combat != null)
            {
                var cProfile = cache.ActiveCombatProfile ?? CombatFocusAutomation.BuildProfile(
                    ctx,
                    cache.Combat,
                    targetSkill.LocalId,
                    (targetSkill as ILeveledEntity<ExperienceComponent>)?.Experience,
                    null,
                    null,
                    null,
                    cache.Combat.Areas?.SelectedEnemy,
                    cache.Combat.Areas?.CurrentArea?.Area);
                if (!cache.Combat.Action.IsStarted)
                    CombatFocusAutomation.ManageCombatToolbelt(ctx, cache.Combat, cProfile, protectedGearItems);
                foreach (var reqItem in taskRequiredItems)
                    protectedGearItems.Add(reqItem);
            }
            else
            {
                equippedChanges += OptimizeSkillToolbelt(ctx, targetSkill);
                if (targetSkill is IToolbeltEntity toolbeltSkill && toolbeltSkill.Toolbelt != null)
                    foreach (var slotDef in toolbeltSkill.Toolbelt.Config.ToolbeltSlots)
                        if (toolbeltSkill.Toolbelt.TryGetActiveSlot(slotDef, out var slot) && slot?.Equipped is { } held)
                            protectedGearItems.Add(held.Item);
            }

            // Non-combat skills wear their gear in their own toolbelt loadout (cape, helmet, tool, torso, legs, gloves,
            // boots, potion, utility), handled per skill by OptimizeSkillToolbelt. The shared combat equipment is
            // never claimed for them: doing so made combat re-equip its gear after every switch.

            gearSummary = targetIsCombat
                ? $"{skillDisplay} (Combat Loadout)"
                : (equippedChanges > 0
                    ? $"{skillDisplay} (Updated {equippedChanges})"
                    : $"{skillDisplay} ({protectedGearItems.Count} geared)");
            cache.CachedGearSummary = gearSummary;
        }

        private static HashSet<Item> CollectActiveTaskToolbeltItems(GameEntity skill)
        {
            var set = new HashSet<Item>();
            if (skill is not IMasteryGuildEntity mge || mge.MasteryGuild == null) return set;
            foreach (var cat in AutoContext.GetOrderedCategories(mge.MasteryGuild))
            {
                if (cat.CompletedTasks >= cat.TotalTasks) continue;
                foreach (var task in cat.Tasks)
                {
                    if (task.IsComplete) continue;
                    if (task.Task.TriggerGoal is ToolbeltItemEquippedTrigger tr && tr.Item != null)
                        set.Add(tr.Item);
                    else if (task.Task.ConditionGoal is ToolbeltItemEquippedCondition cond && cond.Item != null)
                        set.Add(cond.Item);
                }
                break;
            }
            return set;
        }
    }
}
