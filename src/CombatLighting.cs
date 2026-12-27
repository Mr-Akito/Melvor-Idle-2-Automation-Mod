
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Modifiers;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>Native offhand light and bounded consumable stock; never changes a combat stance or weapon.</summary>
    internal static class CombatLighting
    {
        internal static int ClampTarget(int target) => Math.Clamp(target, 1, 500);
        internal static int TransferQuantity(int target, int equipped, int spendable) =>
            Math.Min(Math.Max(0, ClampTarget(target) - Math.Max(0, equipped)), Math.Max(0, spendable));
        internal static int BankTarget(int target, int equipped, int reserved) =>
            (int)Math.Min(int.MaxValue, (long)Math.Max(0, ClampTarget(target) - Math.Max(0, equipped)) + Math.Max(0, reserved));
        internal static double UsefulLight(double need, double light) => Math.Min(Math.Max(0, need), Math.Max(0, light));

        internal static double Light(EquipmentCapability equipment, bool requireMet = true)
        {
            if (equipment.Bonuses == null) return 0;
            return Math.Max(0, equipment.Bonuses.Component
                .Where(m => m.Stat?.Name == "FlatLight" && (!requireMet || m.Condition == null || m.Condition.IsMet))
                .Sum(m => m.Kind == ModifierKind.Negative ? -m.Value : m.Value));
        }

        // Classify from the native capability, not the item name or toolbelt (lit lanterns are offhand stacks).
        internal static bool IsLantern(EquipmentCapability eq) =>
            eq.CanEquipQuantity && eq.Type?.LocalId == "Offhand" && Light(eq, requireMet: false) > 0;

        internal static bool ManageEnabled(AutoContext ctx, CombatTargetProfile profile) =>
            ctx.AutoPrepare && AutomationConfigStore.Settings.CombatBestGear
            && AutomationConfigStore.Settings.ManageCombatDarkness
            && AutomationConfigStore.Controls("MelvorBase:" + profile.FocusLocalId).AutoLoadout;

        internal static double AreaDarkness(CombatEntity combat, CombatTargetProfile profile) =>
            Math.Max(0, profile.TargetArea?.Darkness ?? combat.Areas.CurrentArea?.Area.Darkness ?? 0);

        internal static double CurrentLight(CombatEntity combat) =>
            Math.Max(0, combat.Player.Stats.FlatLight.Total.Value);

        internal static double OffhandNeed(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile)
        {
            double heldLight = 0;
            if (ctx.Cache.OffhandSlotDef is { } off
                && combat.Equipment.TryGetActiveSlot(off, out var equipped)
                && equipped?.Equipped is { } item && equipped.Quantity > 0 && item.Equipment.Type == off.FitsType)
                heldLight = Light(item.Equipment);
            return Math.Max(0, AreaDarkness(combat, profile) - Math.Max(0, CurrentLight(combat) - heldLight));
        }

        internal static int Spendable(AutoContext ctx, Item item) => Math.Max(0, ctx.GetSpendableItemCount(item));

        internal static bool HasAdequatePermanent(AutoContext ctx, CombatEntity combat, double need)
        {
            if (need <= 0 || !AutomationConfigStore.Settings.PreferPermanentLight) return false;
            return ctx.Cache.LightEquipmentItems.Any(pair => !pair.EqCap.CanEquipQuantity
                && Light(pair.EqCap) >= need && AutoContext.AreMet(pair.EqCap.Requirements)
                && (combat.Equipment.IsItemEquipped(pair.Item) || ctx.AvailableEquipmentCount(pair.Item) > 0));
        }

        internal static bool LanternEligible(AutoContext ctx, CombatTargetProfile profile, double need, bool permanentReady) =>
            ManageEnabled(ctx, profile) && need > 0 && !permanentReady;

        // Keep other stats in the ordinary equipment score; count only useful (not excess) light.
        internal static double OffhandScore(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile,
            Item item, EquipmentCapability eq, double need, bool permanentReady)
        {
            double score = CombatFocusAutomation.ScoreEquipmentItemForProfile(ctx.Cache, combat, item, eq, profile);
            double light = Light(eq);
            if (light <= 0 || !ManageEnabled(ctx, profile)) return score;
            if (IsLantern(eq) && (need <= 0 || permanentReady)) return -100_000;
            return score - light * (profile.DarknessActive ? 320.0 : 12.0) + UsefulLight(need, light) * 320.0;
        }

        internal static bool OffhandAvailable(AutoContext ctx, CombatEntity combat, HashSet<EquipmentSlot>? protectedSlots,
            CombatTargetProfile profile)
        {
            if (ctx.Cache.OffhandSlotDef is not { } off || !AutoContext.AreMet(off.UnlockRequirements)
                || protectedSlots?.Contains(off) == true || !combat.Equipment.TryGetActiveSlot(off, out var active) || active == null)
                return false;
            if (profile.GoalSpec?.RequiredEquippedItem is { } required && (active.Equipped?.Item == required || required.Capabilities.TryGet<EquipmentCapability>(out var req) && req.Type == off.FitsType)) return false;
            if (ctx.Cache.WeaponSlotDef is { } weapon && combat.Equipment.TryGetActiveSlot(weapon, out var held)
                && held?.Equipped?.Equipment.OccupiesSlots?.Any(s => s == off) == true)
                return false;
            return active.Equipped == null || active.Equipped.Equipment.Type == off.FitsType;
        }

        private static bool CompatibleWeaponAvailable(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile)
        {
            if (profile.GoalSpec?.NoWeaponRequired == true) return true;
            if (ctx.Cache.OffhandSlotDef is not { } off || !AutoContext.AreMet(off.UnlockRequirements)) return false;
            if (profile.GoalSpec?.RequiredEquippedItem is { } required && required.Capabilities.TryGet<EquipmentCapability>(out var exact)
                && (exact.Type == off.FitsType || exact.OccupiesSlots?.Any(s => s == off) == true)) return false;
            bool AmmoReady(WeaponCapability? weapon) => weapon?.RequiredAmmoType == null
                || combat.Equipment.IsAmmoEquipped(weapon.RequiredAmmoType)
                || ctx.Cache.AllEquipmentItems.Any(candidate => candidate.EqCap.AmmoType == weapon.RequiredAmmoType
                    && AutoContext.AreMet(candidate.EqCap.Requirements) && ctx.AvailableEquipmentCount(candidate.Item, consumable: true) > 0);
            return ctx.Cache.AllEquipmentItems.Any(candidate => candidate.Item.LocalId != "DefaultWeapon" && candidate.WepCap?.Type?.Stances.Any(s => CombatFocusAutomation.MatchesCombatStance(s, profile)) == true
                && candidate.EqCap.OccupiesSlots?.Any(s => s == off) != true
                && AutoContext.AreMet(candidate.EqCap.Requirements) && AmmoReady(candidate.WepCap)
                && (combat.Equipment.IsItemEquipped(candidate.Item) || ctx.AvailableEquipmentCount(candidate.Item) > 0));
        }

        private static bool FocusedTraining(CombatTargetProfile profile) =>
            CombatFocusAutomation.IsPrimaryCombatSkill(AutomationConfigStore.Settings.FocusSkillId)
            && string.Equals(AutomationConfigStore.Settings.FocusSkillId, "MelvorBase:" + profile.FocusLocalId, StringComparison.OrdinalIgnoreCase);

        // Stock planning runs only from focused support, not background gear or emergency ranged/magic supply requests.
        internal static void PlanReserve(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile,
            Func<Item, bool> canProduce, Action<Item, int> queue)
        {
            var settings = AutomationConfigStore.Settings;
            if (!ManageEnabled(ctx, profile) || !settings.CraftCombatLanterns
                || !FocusedTraining(profile)
                || AreaDarkness(combat, profile) <= 0) return;
            double need = OffhandNeed(ctx, combat, profile);
            if (need <= 0 || HasAdequatePermanent(ctx, combat, need) || !CompatibleWeaponAvailable(ctx, combat, profile)) return;
            if (ctx.Cache.OffhandSlotDef is not { } off || !combat.Equipment.TryGetActiveSlot(off, out var slot) || slot == null) return;
            if (profile.GoalSpec?.RequiredEquippedItem is { } required && (slot.Equipped?.Item == required || required.Capabilities.TryGet<EquipmentCapability>(out var req) && req.Type == off.FitsType)) return;

            int target = ClampTarget(settings.LanternStockTarget);
            int Equipped(Item item) => slot.Equipped?.Item == item ? Math.Max(0, slot.Quantity) : 0;
            var candidates = ctx.Cache.LightEquipmentItems.Where(pair => IsLantern(pair.EqCap) && Light(pair.EqCap) > 0
                && AutoContext.AreMet(pair.EqCap.Requirements) && !ctx.IsBankItemLocked(pair.Item)).ToArray();
            // Already adequate, stocked light needn't be manufactured again.
            if (candidates.Any(pair => Light(pair.EqCap) >= need && (long)Equipped(pair.Item) + Spendable(ctx, pair.Item) >= target))
                return;
            var best = candidates.Where(pair => canProduce(pair.Item))
                .OrderByDescending(pair => Light(pair.EqCap) >= need)
                .ThenByDescending(pair => Light(pair.EqCap) >= need ? 0 : Light(pair.EqCap))
                .ThenByDescending(pair => Equipped(pair.Item) > 0 && Light(pair.EqCap) >= need)
                .ThenBy(pair => Light(pair.EqCap)).ThenBy(pair => pair.Item.Id, StringComparer.Ordinal)
                .FirstOrDefault();
            if (best.Item == null) return;
            int bankNeed = Math.Max(0, target - Equipped(best.Item));
            if (bankNeed <= Spendable(ctx, best.Item)) return;
            // Queue counts bank stock; include reservations so a held input cannot falsely satisfy the request.
            int reserved = Math.Max(0, ctx.GetUsableItemCount(best.Item) - Spendable(ctx, best.Item));
            queue(best.Item, BankTarget(target, Equipped(best.Item), reserved));
        }

        /// <summary>Only the offhand. At a fight boundary may switch light; during a fight only top up or replace an empty offhand.</summary>
        internal static void Maintain(AutoContext ctx, CombatEntity combat, CombatTargetProfile profile,
            HashSet<EquipmentSlot>? protectedSlots, bool allowSwap)
        {
            double darkness = AreaDarkness(combat, profile);
            double need = OffhandNeed(ctx, combat, profile);
            var settings = AutomationConfigStore.Settings;
            void Report(string detail) => ctx.Cache.CombatLightingStatus = darkness <= 0
                ? "No darkness in the current area"
                : $"Darkness {darkness:0} · Light {CurrentLight(combat):0} · {detail}";
            if (!ManageEnabled(ctx, profile)) { Report("Automatic lantern management off"); return; }
            if (ctx.ReadOnly || combat.ItemEquipping == null || ctx.Bank?.Inventory == null) return;
            if (!OffhandAvailable(ctx, combat, protectedSlots, profile))
            { Report("Offhand occupied, locked or task-protected"); return; }
            var off = ctx.Cache.OffhandSlotDef!;
            if (!combat.Equipment.TryGetActiveSlot(off, out var slot) || slot == null) return;
            var equipped = slot.Equipped;
            bool heldLantern = equipped != null && IsLantern(equipped.Equipment);
            if (darkness <= 0 || need <= 0)
            {
                if (heldLantern && allowSwap) combat.ItemEquipping.UnequipSlot(off);
                Report("No additional light needed"); return;
            }
            bool permanentReady = HasAdequatePermanent(ctx, combat, need);
            if (heldLantern && (!allowSwap || (!permanentReady && Light(equipped!.Equipment) >= need)))
            {
                int extra = TransferQuantity(settings.LanternStockTarget, slot.Quantity, Spendable(ctx, equipped!.Item));
                if (extra > 0) combat.ItemEquipping.EquipItem(equipped.Item, extra, off);
                // Re-read actual native quantity after the attempted equip.
                Report($"{equipped.Item.DisplayName?.Singular ?? equipped.Item.LocalId}: {Math.Max(0, slot.Quantity)}/{ClampTarget(settings.LanternStockTarget)} equipped");
                return;
            }
            if (!allowSwap && equipped != null) { Report("Waiting for next fight to adjust light"); return; }
            double baseline = equipped != null ? OffhandScore(ctx, combat, profile, equipped.Item, equipped.Equipment, need, permanentReady) : -1;
            var pick = ctx.Cache.LightEquipmentItems
                .Where(pair => Light(pair.EqCap) > 0 && AutoContext.AreMet(pair.EqCap.Requirements)
                    && (!IsLantern(pair.EqCap) || LanternEligible(ctx, profile, need, permanentReady))
                    && (IsLantern(pair.EqCap) ? Spendable(ctx, pair.Item) : ctx.AvailableEquipmentCount(pair.Item)) > 0
                    && combat.Equipment.GetAvailableSlotsForItem(pair.Item).Any(candidate => candidate.Slot.Slot == off)
                    && !combat.Equipment.IsItemEquipped(pair.Item)
                    && !combat.Equipment.GetSlotsBlockingEquip(pair.Item, off).Any(b => b.Slot != off))
                .Select(pair => (pair.Item, pair.EqCap, Score: OffhandScore(ctx, combat, profile, pair.Item, pair.EqCap, need, permanentReady)))
                .OrderByDescending(pair => pair.Score).ThenBy(pair => Light(pair.EqCap)).ThenBy(pair => pair.Item.Id, StringComparer.Ordinal)
                .FirstOrDefault();
            if (pick.Item != null && pick.Score > baseline + 0.5)
            {
                int quantity = IsLantern(pick.EqCap) ? TransferQuantity(settings.LanternStockTarget, 0, Spendable(ctx, pick.Item)) : 1;
                if (quantity > 0) combat.ItemEquipping.EquipItem(pick.Item, quantity, off);
            }
            // If an insufficient existing lantern remains the best option, top it up too.
            if (slot.Equipped is { } retained && IsLantern(retained.Equipment))
            {
                int extra = TransferQuantity(settings.LanternStockTarget, slot.Quantity, Spendable(ctx, retained.Item));
                if (extra > 0) combat.ItemEquipping.EquipItem(retained.Item, extra, off);
            }
            if (slot.Equipped is { } after && Light(after.Equipment) > 0)
                Report($"{after.Item.DisplayName?.Singular ?? after.Item.LocalId}{(IsLantern(after.Equipment) ? $" · {Math.Max(0, slot.Quantity)}/{ClampTarget(settings.LanternStockTarget)} equipped" : " · permanent light")}");
            else Report(FocusedTraining(profile) && settings.CraftCombatLanterns
                ? "Waiting for compatible light supplies" : "Need spare light; focus combat for helpers");
        }
    }
}
