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
    internal static class AutoSellPlanner
    {
        internal static int MaterialSaleQuantity(int stock, int minKeep, long protectedCount, int configuredFloor)
        {
            if (configuredFloor < 0 || stock <= 0) return 0;
            long retained = Math.Min(int.MaxValue, Math.Max(0L, protectedCount) + Math.Max(minKeep, configuredFloor));
            return (int)Math.Max(0, stock - retained);
        }

        // These base-game items have no consumable or progression use in the supported build.
        internal static bool IsKnownJunk(Item item) => (item.Id is "MelvorBase:Junk"
            or "MelvorBase:EmptyBirdNest" or "MelvorBase:EmptyEagleNest")
            && !item.BankTags.Any(tag => tag.IsIngredient);

        internal sealed record SaleLine(Item Item, int Quantity, long Gold, string Reason);
        internal sealed record SalePreview(string Summary, IReadOnlyList<SaleLine> Lines)
        {
            internal long Gold => Lines.Sum(line => line.Gold);
            internal bool SameAs(SalePreview other) => Lines.SequenceEqual(other.Lines);
            internal string Describe() => Summary + "\n" + string.Join("\n", Lines.Select(line =>
                $"{line.Item.DisplayName?.Singular ?? line.Item.LocalId} x{line.Quantity:N0}: {line.Gold:N0} GP ({line.Reason})"));
        }

        private static string? SaleProtection(AutoContext ctx, Item item, bool locked, bool explicitRule)
        {
            if (locked) return "Locked in bank";
            if (ctx.Bank?.Inventory?.IsItemTabIcon(item) == true) return "Used as a bank tab icon";
            if (item.SellsFor == null || item.SellsFor.Quantity <= 0) return "No sale price";
            if (item.SellsFor.Currency != ctx.Cache.GoldCurrency && item.SellsFor.Currency?.LocalId != "GoldPieces")
                return "Sells for a currency other than GP";
            if (explicitRule) return null;
            if (ctx.Cache.StaticOpenableItems.Contains(item)) return "Openable item protected";
            if (item.Capabilities.TryGet<EquipmentCapability>(out var gear)
                && (gear.CanEquipQuantity || gear.AmmoType != null || (gear.ConsumesOn != null && gear.ConsumesOn.Count > 0)))
                return "Consumable equipment protected";
            if (item.Capabilities.TryGet<ToolbeltCapability>(out var toolbelt)
                && (toolbelt.CanEquipQuantity || (toolbelt.ConsumesOn != null && toolbelt.ConsumesOn.Count > 0)))
                return "Consumable toolbelt protected";
            return null;
        }

        private static bool IsMaterialInput(StaticGameCache cache, Item item) =>
            cache.StaticShopInputItems.Contains(item) || cache.StaticRecipeInputItems.Contains(item)
            || item.BankTags.Any(tag => tag.IsIngredient);

        internal static bool SupportsMaterialRule(Item item) =>
            item.SellsFor is { Quantity: > 0, Currency.LocalId: "GoldPieces" };

        internal static string DescribeMaterialRule(AutoContext ctx, Item item, AutomationSettings settings)
        {
            if (SaleProtection(ctx, item, ctx.IsBankItemLocked(item), explicitRule: true) is { } protection) return protection;
            if (!settings.AutoSellExcessMats) return "Material sale rules are off";
            if (ctx.GetItemCount(item) == 0) return "No stock in bank";
            if (settings.AutoSellMode == 0) return "Auto-Sell is off";

            var lines = new List<SaleLine>(1);
            RunAutoSellCore(ctx, 2, 0, string.Empty, ctx.Cache.CachedFocusOverrides, false,
                settings.AutoSellExtraGear, true, true, AutomationConfigStore.IsSkillEnabled, 0, lines, null, item);
            int sellable = lines.Sum(line => line.Quantity);
            return sellable == 0 ? "0 eligible to sell" : $"{sellable:N0} eligible to sell";
        }

        public static string RunAutoSell(
            AutoContext ctx,
            int autoSellMode,
            long focusedShopGoldNeeded,
            string focusedShopName,
            IReadOnlyDictionary<string, FocusSupplyRequest> focusOverrides,
            bool sellJunk = true,
            bool sellExtraGear = true,
            bool sellExcessMats = false,
            bool forceSellOnce = false,
            Func<string, bool>? isSkillEnabled = null,
            long maxDropUnitValue = 0)
            => RunAutoSellCore(ctx, autoSellMode, focusedShopGoldNeeded, focusedShopName, focusOverrides, sellJunk, sellExtraGear, sellExcessMats, forceSellOnce, isSkillEnabled, maxDropUnitValue, null, null);

        internal static SalePreview Preview(AutoContext ctx, int autoSellMode, long focusedShopGoldNeeded,
            string focusedShopName, IReadOnlyDictionary<string, FocusSupplyRequest> focusOverrides,
            bool sellJunk, bool sellExtraGear, bool sellExcessMats, Func<string, bool>? isSkillEnabled, long maxDropUnitValue)
        {
            var lines = new List<SaleLine>();
            string summary = RunAutoSellCore(ctx, autoSellMode, focusedShopGoldNeeded, focusedShopName,
                focusOverrides, sellJunk, sellExtraGear, sellExcessMats, true, isSkillEnabled, maxDropUnitValue, lines, null);
            return new(summary, lines);
        }

        internal static string ExecuteApproved(AutoContext ctx, int mode, long goal, string name,
            IReadOnlyDictionary<string, FocusSupplyRequest> overrides, bool junk, bool gear, bool materials,
            Func<string, bool>? enabled, long dropLimit, SalePreview approved)
            => RunAutoSellCore(ctx, mode, goal, name, overrides, junk, gear, materials,
                true, enabled, dropLimit, null, approved.Lines.ToDictionary(line => line.Item));

        private static string RunAutoSellCore(
            AutoContext ctx,
            int autoSellMode,
            long focusedShopGoldNeeded,
            string focusedShopName,
            IReadOnlyDictionary<string, FocusSupplyRequest> focusOverrides,
            bool sellJunk,
            bool sellExtraGear,
            bool sellExcessMats,
            bool forceSellOnce,
            Func<string, bool>? isSkillEnabled,
            long maxDropUnitValue, List<SaleLine>? preview, IReadOnlyDictionary<Item, SaleLine>? approved, Item? onlyItem = null)
        {
            bool previewOnly = preview != null;
            if (ctx.ReadOnly && !previewOnly) return "Read-only";
            long thresholdValue = Math.Max(0, maxDropUnitValue);
            if (ModVersion.ReducedSafeMode)
            {
                if (previewOnly) return "Safe mode (new game build)";
                ctx.Cache.LastAutoSellMode = 0;
                ctx.Cache.CachedAutoSellSummary = "Safe mode (new game build)";
                return ctx.Cache.CachedAutoSellSummary;
            }
            bool hasAnyFilter = sellJunk || sellExtraGear || sellExcessMats || thresholdValue > 0;
            int matRulesHash = 0;
            if (sellExcessMats && AutomationConfigStore.Settings.AutoSellMaterialReserves is { Count: > 0 } configuredRules)
            {
                foreach (var kv in configuredRules.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    matRulesHash = HashCode.Combine(matRulesHash, kv.Key, kv.Value);
            }
            int flagsHash = hasAnyFilter
                ? ((sellJunk ? 1 : 0) | (sellExtraGear ? 2 : 0) | (sellExcessMats ? 4 : 0) | (thresholdValue > 0 ? 8 : 0) | (matRulesHash << 4))
                : 0;
            if (autoSellMode <= 0 && !forceSellOnce)
            {
                ctx.Cache.LastAutoSellMode = 0;
                ctx.Cache.LastAutoSellFlagsHash = flagsHash;
                ctx.Cache.LastAutoSellMaxUnitValue = thresholdValue;
                if (previewOnly) return "Off";
                ctx.Cache.CachedAutoSellSummary = "Off";
                return "Off";
            }

            if (flagsHash == 0)
            {
                if (previewOnly) return "No Sell Filters";
                ctx.Cache.LastAutoSellMode = autoSellMode;
                ctx.Cache.LastAutoSellFlagsHash = 0;
                ctx.Cache.LastAutoSellMaxUnitValue = thresholdValue;
                ctx.Cache.CachedAutoSellSummary = "No Sell Filters";
                return ctx.Cache.CachedAutoSellSummary;
            }

            int effectiveMode = autoSellMode > 0 ? autoSellMode : 2;
            var bank = ctx.Bank;
            if (bank?.Inventory == null || bank.ItemSales == null)
                return "Unavailable";

            var now = ModClock.UtcNow;
            double elapsed = (now - ctx.Cache.LastAutoSellUtc).TotalSeconds;
            if (!forceSellOnce && autoSellMode == ctx.Cache.LastAutoSellMode && flagsHash == ctx.Cache.LastAutoSellFlagsHash && elapsed < 4.50)
                return ctx.Cache.CachedAutoSellSummary;

            int bankSig = ctx.ComputeBankSignature();
            int focusHash = 17;
            foreach (var kv in focusOverrides)
            {
                unchecked
                {
                    focusHash = focusHash * 31 + (kv.Value.TargetItem?.GetHashCode() ?? 0);
                }
            }
            int masteryDone = 0;
            for (int i = 0; i < ctx.Cache.SkillEntities.Count; i++)
            {
                if (ctx.Cache.SkillEntities[i] is IMasteryGuildEntity mge && mge.MasteryGuild != null)
                {
                    foreach (var c in mge.MasteryGuild.Categories.Values)
                        masteryDone += c.CompletedTasks;
                }
            }

            if (!forceSellOnce
                && effectiveMode == 2
                && ctx.Cache.LastAutoSellMode == 2
                && flagsHash == ctx.Cache.LastAutoSellFlagsHash
                && thresholdValue == ctx.Cache.LastAutoSellMaxUnitValue
                && bankSig == ctx.Cache.LastAutoSellBankSig
                && ctx.KeepOneInBank == ctx.Cache.LastAutoSellKeepOne
                && focusHash == ctx.Cache.LastAutoSellFocusHash
                && masteryDone == ctx.Cache.LastAutoSellMasteryDone
                && elapsed < 12.0)
            {
                return ctx.Cache.CachedAutoSellSummary;
            }

            if (!previewOnly)
            {
                ctx.Cache.LastAutoSellUtc = now;
                ctx.Cache.LastAutoSellMode = autoSellMode;
                ctx.Cache.LastAutoSellFlagsHash = flagsHash;
                ctx.Cache.LastAutoSellMaxUnitValue = thresholdValue;
                ctx.Cache.LastAutoSellBankSig = bankSig;
                ctx.Cache.LastAutoSellKeepOne = ctx.KeepOneInBank;
                ctx.Cache.LastAutoSellFocusHash = focusHash;
                ctx.Cache.LastAutoSellMasteryDone = masteryDone;
            }

            long goldDeficit = 0;
            string goalReason = string.Empty;
            if (effectiveMode == 1)
            {
                ComputeGoldGoal(ctx, focusedShopGoldNeeded, focusedShopName, out goldDeficit, out goalReason);
                if (goldDeficit <= 0)
                {
                    string funded = string.IsNullOrEmpty(goalReason) ? "Need GP: OK" : $"{goalReason} (Funded)";
                    if (previewOnly)
                    {
                        bool hasRules = AutomationConfigStore.Settings.AutoSellMaterialReserves is { Count: > 0 };
                        return hasRules ? "Nothing to sell (GP goal met in Need GP mode)" : funded;
                    }
                    ctx.Cache.CachedAutoSellSummary = funded;
                    return funded;
                }
            }

            bool IsItemEquippedAnywhere(Item item)
            {
                if (ctx.Combat?.Equipment?.IsItemEquipped(item) == true) return true;
                if (ctx.Combat?.Toolbelt?.IsItemEquipped(item) == true) return true;
                for (int s = 0; s < ctx.Cache.SkillEntities.Count; s++)
                {
                    if (ctx.Cache.SkillEntities[s] is IToolbeltEntity tbe && tbe.Toolbelt?.IsItemEquipped(item) == true)
                        return true;
                }
                return false;
            }

            var dynamicProtected = CollectDynamicNeededItems(ctx, focusOverrides, focusHash, masteryDone, now, isSkillEnabled,
                forceSellOnce, previewOnly);
            var stacks = bank.Inventory.Stacks;
            var pass1Junk = new List<(Item Item, int SellQty, long TotalValue, ItemSaleComponentStats? Stats, int Reserve)>();
            var pass2EquipDuplicates = new List<(Item Item, int SellQty, long TotalValue, ItemSaleComponentStats? Stats, int Reserve)>();
            var pass3ExcessMats = new List<(Item Item, int SellQty, long TotalValue, ItemSaleComponentStats? Stats, int Reserve)>();
            var pass4LowValueDrops = new List<(Item Item, int SellQty, long TotalValue, ItemSaleComponentStats? Stats, int Reserve)>();
            List<string>? diagNotes = !previewOnly && !ctx.Cache.LoggedAutoSellDiag ? new List<string>() : null;
            var matRuleNotes = new List<string>();
            var configuredMatReserves = AutomationConfigStore.Settings.AutoSellMaterialReserves;

            for (int i = 0; i < stacks.Count; i++)
            {
                var st = stacks[i];
                if (st.Item == null || st.Quantity <= 0 || (onlyItem != null && st.Item != onlyItem)) continue;
                var item = st.Item;
                int configuredMaterialFloor = 0;
                bool hasExplicitMatRule = configuredMatReserves != null
                    && configuredMatReserves.TryGetValue(item.Id, out configuredMaterialFloor)
                    && configuredMaterialFloor >= 0;
                string itemLabel = item.DisplayName?.Singular ?? item.LocalId;
                if (SaleProtection(ctx, item, st.IsLocked, hasExplicitMatRule) is { } protection)
                {
                    if (hasExplicitMatRule && matRuleNotes.Count < 4)
                        matRuleNotes.Add($"{itemLabel}: {protection}");
                    continue;
                }
                bool isEquip = item.Capabilities.TryGet<EquipmentCapability>(out _);
                bool isToolbelt = item.Capabilities.TryGet<ToolbeltCapability>(out _);
                if (!hasExplicitMatRule && (ctx.Cache.StaticProtectedItems.Contains(item) || dynamicProtected.Contains(item)))
                {
                    if (diagNotes != null && st.Quantity > 1 && (isEquip || isToolbelt) && diagNotes.Count < 8)
                        diagNotes.Add($"{item.LocalId}x{st.Quantity}:{(ctx.Cache.StaticProtectedItems.Contains(item) ? "StaticProt" : "DynProt")}");
                    continue;
                }

                // Explicit rules use the material-sale path for every bank item, regardless of its equipment category.
                if (!hasExplicitMatRule && (isEquip || isToolbelt))
                {
                    if (!sellExtraGear) continue;
                    // A bank copy is only extra when another copy is owned or equipped.
                    int reserve = ctx.KeepOneInBank || ctx.Cache.ProtectedGearItems.Contains(item)
                        || !IsItemEquippedAnywhere(item) ? 1 : 0;

                    foreach (var iu in ctx.Cache.ItemUpgradeByOutput.Values)
                    {
                        if (iu.UpgradedItem != null && (ctx.GetItemCount(iu.UpgradedItem) > 0
                            || ctx.Combat?.Equipment.IsItemEquipped(iu.UpgradedItem) == true)) continue;
                        if (iu.RootItems != null && iu.RootItems.Contains(item) && reserve < 1)
                            reserve = 1;
                        if (iu.Costs?.Items != null)
                        {
                            foreach (var iq in iu.Costs.Items)
                            {
                                if (iq.Item == item && iq.Quantity > reserve)
                                    reserve = Math.Max(1, iq.Quantity);
                            }
                        }
                    }

                    if (ctx.Shop?.Shop != null && ctx.Cache.ShopItemCostPurchases.TryGetValue(item, out var shopReqs))
                    {
                        foreach (var (sp, reqQty) in shopReqs)
                        {
                            if (sp.DefaultBuyLimit > 0 && ctx.Shop.Shop.IsPurchased(sp)) continue;
                            if (reqQty > reserve) reserve = reqQty;
                        }
                    }

                    long gearOrFocusReserve = (long)ctx.ReservedItemCount(item) + ctx.QuestReservedItemCount(item)
                        + ctx.ReservedGearInputCount(item) + (ctx.Cache.OpenableStockToHold?.GetValueOrDefault(item) ?? 0);
                    gearOrFocusReserve = Math.Max(gearOrFocusReserve, Math.Max(ctx.Cache.PlannedSupplyTargets.GetValueOrDefault(item), AutomationConfigStore.Settings.CombatBestGear ? ctx.Cache.PlannedGearTargets.GetValueOrDefault(item) : 0));
                    int questOrFocusGearReserve = gearOrFocusReserve > 0
                        ? (int)Math.Min(int.MaxValue, gearOrFocusReserve + (ctx.KeepOneInBank ? 1 : 0))
                        : 0;
                    if (questOrFocusGearReserve > reserve)
                        reserve = questOrFocusGearReserve;
                    int qty = st.Quantity - reserve;
                    if (qty > 0)
                    {
                        var stats = ctx.Cache.GetItemSaleStats(bank.ItemSales, item);
                        long unitPrice = stats?.PricePerItem?.Value > 0 ? stats.PricePerItem.Value : item.SellsFor.Quantity;
                        if (unitPrice > 0 && stats != null)
                            pass2EquipDuplicates.Add((item, qty, unitPrice * qty, stats, reserve));
                        else
                        {
                            if (diagNotes != null && diagNotes.Count < 8)
                                diagNotes.Add($"{item.LocalId}x{st.Quantity}:NoPriceOrStats(p={unitPrice},st={stats != null})");
                        }
                    }
                    else
                    {
                        if (diagNotes != null && st.Quantity > 1 && diagNotes.Count < 8)
                            diagNotes.Add($"{item.LocalId}x{st.Quantity}:Reserve={reserve}");
                    }
                    continue;
                }

                int minKeep = ctx.KeepOneInBank ? 1 : 0;
                long matProtected = (long)ctx.ReservedItemCount(item) + ctx.ReservedRecipeItemCount(item)
                    + ctx.QuestReservedItemCount(item) + ctx.ReservedGearInputCount(item)
                    + (ctx.Cache.OpenableStockToHold?.GetValueOrDefault(item) ?? 0);
                matProtected = Math.Max(matProtected, Math.Max(ctx.Cache.PlannedSupplyTargets.GetValueOrDefault(item), AutomationConfigStore.Settings.CombatBestGear ? ctx.Cache.PlannedGearTargets.GetValueOrDefault(item) : 0));
                int effectiveMinKeep = matProtected > 0
                    ? (int)Math.Min(int.MaxValue, matProtected + minKeep)
                    : minKeep;
                int sellQty = st.Quantity - effectiveMinKeep;
                if (sellQty <= 0 && !hasExplicitMatRule) continue;

                if (IsMaterialInput(ctx.Cache, item) || hasExplicitMatRule)
                {
                    if (!hasExplicitMatRule) continue;
                    if (!sellExcessMats)
                    {
                        if (matRuleNotes.Count < 4)
                            matRuleNotes.Add($"{itemLabel}: 'Sell excess materials' is Off");
                        continue;
                    }
                    sellQty = MaterialSaleQuantity(st.Quantity, minKeep, matProtected, configuredMaterialFloor);
                    if (sellQty <= 0)
                    {
                        long retainTotal = Math.Min(int.MaxValue, matProtected + Math.Max(minKeep, configuredMaterialFloor));
                        string msg = $"{itemLabel}: stock {st.Quantity:N0} <= keep {Math.Max(minKeep, configuredMaterialFloor):N0}" +
                            (matProtected > 0 ? $" + held {matProtected:N0}" : "");
                        if (matRuleNotes.Count < 4) matRuleNotes.Add(msg);
                        if (diagNotes != null && diagNotes.Count < 8) diagNotes.Add($"{item.LocalId}x{st.Quantity}:Retain={retainTotal}");
                        continue;
                    }
                    effectiveMinKeep = st.Quantity - sellQty;
                    var matStats = ctx.Cache.GetItemSaleStats(bank.ItemSales, item);
                    long matPrice = matStats?.PricePerItem?.Value > 0 ? matStats.PricePerItem.Value : item.SellsFor.Quantity;
                    if (matPrice > 0 && matStats != null)
                        pass3ExcessMats.Add((item, sellQty, matPrice * sellQty, matStats, effectiveMinKeep));
                    else if (matRuleNotes.Count < 4)
                        matRuleNotes.Add($"{itemLabel}: no sale price/stats");
                    continue;
                }

                if (IsKnownJunk(item))
                {
                    if (!sellJunk) continue;
                    var itemStats = ctx.Cache.GetItemSaleStats(bank.ItemSales, item);
                    long price = itemStats?.PricePerItem?.Value > 0 ? itemStats.PricePerItem.Value : item.SellsFor.Quantity;
                    if (price > 0 && itemStats != null)
                        pass1Junk.Add((item, sellQty, price * sellQty, itemStats, minKeep));
                    continue;
                }

                if (thresholdValue > 0)
                {
                    var dropStats = ctx.Cache.GetItemSaleStats(bank.ItemSales, item);
                    long unitPrice = dropStats?.PricePerItem?.Value > 0 ? dropStats.PricePerItem.Value : item.SellsFor.Quantity;
                    if (unitPrice > 0 && unitPrice <= thresholdValue && dropStats != null)
                        pass4LowValueDrops.Add((item, sellQty, unitPrice * sellQty, dropStats, minKeep));
                }
            }

            long soldNow = 0;
            var junkSales = new List<string>();

            int stacksTouched = 0;
            long remainingDeficit = effectiveMode == 1 ? goldDeficit : long.MaxValue;

            void ExecuteSaleBatch(List<(Item Item, int SellQty, long TotalValue, ItemSaleComponentStats? Stats, int Reserve)> batch,
                string reason)
            {
                if (remainingDeficit <= 0 || batch.Count == 0) return;
                // Sell highest-total junk first cleanly using already-cached stats (zero ModifierSystem leak)
                foreach (var (item, maxQty, _, stats, reserve) in batch.OrderByDescending(x => x.TotalValue))
                {
                    if (remainingDeficit <= 0) break;
                    if (stats == null) continue;
                    long unitPrice = Math.Max(1, stats.PricePerItem?.Value > 0 ? stats.PricePerItem.Value : item.SellsFor.Quantity);
                    int qtyToSell = effectiveMode == 1
                        ? (int)Math.Min(maxQty, (long)Math.Ceiling((double)remainingDeficit / unitPrice))
                        : maxQty;
                    if (qtyToSell <= 0) continue;

                    int actualInBank = bank.Inventory.GetQuantity(item);
                    long focusReserve = (long)ctx.ReservedItemCount(item) + ctx.ReservedRecipeItemCount(item)
                        + ctx.QuestReservedItemCount(item) + ctx.ReservedGearInputCount(item)
                        + (ctx.Cache.OpenableStockToHold?.GetValueOrDefault(item) ?? 0);
                    focusReserve = Math.Max(focusReserve, Math.Max(ctx.Cache.PlannedSupplyTargets.GetValueOrDefault(item), AutomationConfigStore.Settings.CombatBestGear ? ctx.Cache.PlannedGearTargets.GetValueOrDefault(item) : 0));
                    int minKeep = ctx.KeepOneInBank ? 1 : 0;
                    if (reason == "Explicit material rule")
                    {
                        if (configuredMatReserves?.TryGetValue(item.Id, out int floor) != true || floor < 0) continue;
                        minKeep = Math.Max(minKeep, floor);
                    }
                    int protectedCount = Math.Max(reserve, (int)Math.Min(int.MaxValue, focusReserve + minKeep));
                    qtyToSell = Math.Min(qtyToSell, Math.Max(0, actualInBank - protectedCount));
                    if (qtyToSell <= 0) continue;

                    // Even if a game-side callback changes inventory after approval, never
                    // sell an unapproved item or more units than the approved snapshot.
                    if (approved != null)
                    {
                        if (!approved.TryGetValue(item, out var line) || line.Reason != reason
                            || line.Gold != unitPrice * line.Quantity) continue;
                        qtyToSell = Math.Min(qtyToSell, line.Quantity);
                    }
                    if (preview != null)
                    {
                        long estimated = unitPrice * qtyToSell;
                        preview.Add(new SaleLine(item, qtyToSell, estimated, reason));
                        soldNow += estimated;
                        remainingDeficit = remainingDeficit == long.MaxValue ? long.MaxValue : Math.Max(0, remainingDeficit - estimated);
                        stacksTouched++;
                        continue;
                    }
                    if (ctx.IsBankItemLocked(item)) continue;
                    bank.ItemSales.SellItem(item, stats, qtyToSell);
                    int sold = Math.Clamp(actualInBank - bank.Inventory.GetQuantity(item), 0, qtyToSell);
                    if (sold == 0) continue;
                    if (reason == "Known junk") junkSales.Add($"{item.LocalId} x{sold}");
                    long gained = unitPrice * sold;
                    soldNow += gained;
                    ctx.Cache.RecordAutoSaleReason(item, sold, gained, reason + $"; retained at least {protectedCount:N0}");
                    remainingDeficit = remainingDeficit == long.MaxValue ? long.MaxValue : Math.Max(0, remainingDeficit - gained);
                    stacksTouched++;
                }
            }

            long plannedVal = 0;
            int plannedItems = 0;
            int plannedStacks = 0;
            void CountPlanned(List<(Item Item, int SellQty, long TotalValue, ItemSaleComponentStats? Stats, int Reserve)> batch)
            {
                for (int b = 0; b < batch.Count; b++)
                {
                    plannedVal += batch[b].TotalValue;
                    plannedItems += batch[b].SellQty;
                    plannedStacks++;
                }
            }
            if (sellJunk) CountPlanned(pass1Junk);
            if (thresholdValue > 0) CountPlanned(pass4LowValueDrops);
            if (sellExtraGear) CountPlanned(pass2EquipDuplicates);
            if (sellExcessMats) CountPlanned(pass3ExcessMats);
            if (!previewOnly && (plannedVal >= Melvor2MultiSkill.SaveBackup.BulkSellValueThreshold
                || plannedItems >= Melvor2MultiSkill.SaveBackup.BulkSellCountThreshold
                || plannedStacks >= Melvor2MultiSkill.SaveBackup.BulkSellStacksThreshold))
            {
                Melvor2MultiSkill.SaveBackup.RequestPreActionBackup(ctx.Game,
                    $"Bulk auto-sell (~{plannedVal:N0} GP, {plannedItems} items)");
            }

            if (sellJunk) ExecuteSaleBatch(pass1Junk, "Known junk");
            if (junkSales.Count > 0)
                Melvor2MultiSkill.ModLogger.Info($"AutoSell junk: {string.Join(", ", junkSales)}");
            if (thresholdValue > 0 && remainingDeficit > 0) ExecuteSaleBatch(pass4LowValueDrops, "Low-value unused drop");
            if (sellExtraGear && remainingDeficit > 0) ExecuteSaleBatch(pass2EquipDuplicates, "Spare equipment");
            if (sellExcessMats && remainingDeficit > 0) ExecuteSaleBatch(pass3ExcessMats, "Explicit material rule");

            if (previewOnly)
            {
                if (soldNow > 0) return $"{stacksTouched} stacks / {soldNow:N0} GP";
                return matRuleNotes.Count > 0
                    ? $"Nothing to sell · {string.Join("; ", matRuleNotes)}"
                    : "Nothing to sell";
            }
            if (diagNotes != null)
            {
                ctx.Cache.LoggedAutoSellDiag = true;
                var allNotes = diagNotes.Concat(matRuleNotes).Take(10);
                Melvor2MultiSkill.ModLogger.Info($"AutoSell diag: stacks={stacks.Count}, junk={pass1Junk.Count}, lowDrops={pass4LowValueDrops.Count}, gear={pass2EquipDuplicates.Count}, mats={pass3ExcessMats.Count}, sold={soldNow}, notes=[{string.Join(", ", allNotes)}]");
            }

            if (soldNow > 0)
            {
                ctx.Cache.SessionAutoSoldGold += soldNow;

                ctx.Cache.LastAutoSellBankSig = ctx.ComputeBankSignature();
            }

            if (forceSellOnce)
            {
                return soldNow > 0
                    ? $"Swept +{FormatCompactGold(soldNow)} GP ({stacksTouched} items)"
                    : "Sweep: Nothing to sell";
            }

            if (autoSellMode == 1)
            {
                ctx.Cache.CachedAutoSellSummary = soldNow > 0
                    ? $"Sold +{FormatCompactGold(soldNow)} GP -> {goalReason}"
                    : $"Need {FormatCompactGold(goldDeficit)} GP ({goalReason})";
            }
            else
            {
                ctx.Cache.CachedAutoSellSummary = soldNow > 0
                    ? $"Sold +{FormatCompactGold(soldNow)} GP ({stacksTouched} items)"
                    : $"Surplus Clean ({FormatCompactGold(ctx.Cache.SessionAutoSoldGold)} GP total)";
            }

            return ctx.Cache.CachedAutoSellSummary;
        }

        private static string FormatCompactGold(long val)
        {
            if (val >= 1_000_000) return $"{val / 1_000_000.0:F2}M";
            if (val >= 1_000) return $"{val / 1_000.0:F1}K";
            return val.ToString("N0");
        }

        private static void ComputeGoldGoal(
            AutoContext ctx,
            long focusedShopGoldNeeded,
            string focusedShopName,
            out long deficit,
            out string reason)
        {
            deficit = 0;
            reason = string.Empty;
            long haveGp = ctx.Cache.GoldCurrency != null ? ctx.GetCurrencyCount(ctx.Cache.GoldCurrency) : 0;

            long bestTargetCost = long.MaxValue;
            string bestTargetName = string.Empty;

            void Consider(long totalCost, string label)
            {
                if (totalCost > haveGp && totalCost < bestTargetCost)
                {
                    bestTargetCost = totalCost;
                    bestTargetName = label;
                }
            }

            if (focusedShopGoldNeeded > 0)
            {
                Consider(haveGp + focusedShopGoldNeeded, string.IsNullOrEmpty(focusedShopName) ? "Shop Upgrade" : focusedShopName);
            }
            long questGoldNeeded = ctx.Cache.ActiveQuestGold;
            if (questGoldNeeded > haveGp)
            {
                string questLabel = QuestFocus.Selected(ctx.Game, AutomationConfigStore.Settings.FocusQuestId)?.DisplayName?.Text ?? "Quest";
                Consider(questGoldNeeded, questLabel + " (Quest)");
            }

            // 1. Cheapest unlocked unpurchased Shop skill upgrade
            if (ctx.Shop?.Shop != null)
            {
                foreach (var entry in ctx.Cache.SkillShopUpgrades)
                {
                    var sp = entry.Purchase;
                    if (ctx.Shop.Shop.IsPurchased(sp)) continue;
                    if (!AutoContext.AreMet(sp.Requirements) || !AutoContext.AreMet(sp.DisplayRequirements)) continue;
                    long gp = 0;
                    foreach (var cq in sp.Costs.Currencies)
                        if (cq.Currency == ctx.Cache.GoldCurrency || cq.Currency.LocalId == "GoldPieces") gp += cq.Quantity;
                    if (gp > haveGp) Consider(gp, sp.DisplayName?.Text ?? sp.LocalId);
                }
            }

            // 2. Cheapest unlocked unpurchased Farming Plot
            if (ctx.Farming != null)
            {
                foreach (var fCat in ctx.Farming.Passive.ActiveCategories.Values)
                {
                    if (!AutoContext.AreMet(fCat.Data.Requirements) || !AutoContext.AreMet(fCat.Data.DisplayRequirements)) continue;
                    foreach (var plot in fCat.Plots)
                    {
                        if (plot.IsPurchased) continue;
                        if (!AutoContext.AreMet(plot.Plot.Requirements) || !AutoContext.AreMet(plot.Plot.DisplayRequirements)) continue;
                        long gp = 0;
                        foreach (var cq in plot.Plot.Costs.Currencies)
                            if (cq.Currency == ctx.Cache.GoldCurrency || cq.Currency.LocalId == "GoldPieces") gp += cq.Quantity;
                        if (gp > haveGp) Consider(gp, plot.Plot.DisplayName?.Text ?? plot.Plot.LocalId);
                    }
                }
            }

            // 3. Cheapest unlocked unpurchased Ranching Land or Animal
            if (ctx.Cache.Ranching != null)
            {
                foreach (var land in ctx.Cache.Ranching.Passive.ActiveLand.Values)
                {
                    if (!land.IsPurchased)
                    {
                        if (!AutoContext.AreMet(land.Land.Requirements) || !AutoContext.AreMet(land.Land.DisplayRequirements)) continue;
                        long gp = 0;
                        foreach (var cq in land.Land.Costs.Currencies)
                            if (cq.Currency == ctx.Cache.GoldCurrency || cq.Currency.LocalId == "GoldPieces") gp += cq.Quantity;
                        if (gp > haveGp) Consider(gp, land.Land.DisplayName?.Text ?? land.Land.LocalId);
                        continue;
                    }

                    var enc = land.ActiveEnclosure;
                    if (enc != null && enc.ActiveAnimals.Count < enc.CurrentEnclosure.AnimalLimit)
                    {
                        foreach (var animal in enc.CurrentEnclosure.Animals)
                        {
                            if (!AutoContext.AreMet(animal.Requirements) || !AutoContext.AreMet(animal.DisplayRequirements)) continue;
                            long gp = 0;
                            if (animal.PurchaseCosts?.Currencies != null)
                            {
                                foreach (var cq in animal.PurchaseCosts.Currencies)
                                    if (cq.Currency == ctx.Cache.GoldCurrency || cq.Currency.LocalId == "GoldPieces") gp += cq.Quantity;
                            }
                            if (gp > haveGp) Consider(gp, animal.DisplayName?.Plural ?? animal.LocalId);
                        }
                    }
                }
            }

            if (bestTargetCost < long.MaxValue && bestTargetCost > haveGp)
            {
                deficit = bestTargetCost - haveGp;
                reason = bestTargetName;
            }
        }

        private static HashSet<Item> CollectDynamicNeededItems(
            AutoContext ctx,
            IReadOnlyDictionary<string, FocusSupplyRequest> focusOverrides,
            int focusHash,
            int masteryDone,
            DateTime now,
            Func<string, bool>? isSkillEnabled = null, bool fresh = false, bool readOnly = false)
        {
            int shopCount = 0;
            if (ctx.Shop?.Shop != null)
            {
                for (int i = 0; i < ctx.Cache.SkillShopUpgrades.Count; i++)
                {
                    if (ctx.Shop.Shop.IsPurchased(ctx.Cache.SkillShopUpgrades[i].Purchase))
                        shopCount++;
                }
            }
            int key = unchecked((focusHash * 397) ^ (masteryDone * 97) ^ (shopCount * 31) ^ ctx.Cache.LastQuestReserveHash);
            if (!fresh && key == ctx.Cache.LastDynamicNeededKey && (now - ctx.Cache.LastDynamicNeededUtc).TotalSeconds < 8.0)
                return ctx.Cache.DynamicNeededScratch;

            if (!readOnly)
            {
                ctx.Cache.LastDynamicNeededKey = key;
                ctx.Cache.LastDynamicNeededUtc = now;
            }
            var needed = readOnly ? new HashSet<Item>() : ctx.Cache.DynamicNeededScratch;
            needed.Clear();

            foreach (var req in focusOverrides.Values)
            {
                if (req.TargetItem != null) needed.Add(req.TargetItem);
            }
            if (ctx.Cache.ReservedFocusItems != null)
                foreach (var item in ctx.Cache.ReservedFocusItems.Keys) needed.Add(item);
            foreach (var item in ctx.Cache.ActiveQuestItems.Keys) needed.Add(item);
            if (ctx.Cache.ReservedRecipeItems != null)
                foreach (var item in ctx.Cache.ReservedRecipeItems.Keys) needed.Add(item);
            if (ctx.Cache.ReservedUpcomingItems != null)
                foreach (var item in ctx.Cache.ReservedUpcomingItems.Keys) needed.Add(item);
            if (ctx.Cache.QuestReservedItems != null)
                foreach (var item in ctx.Cache.QuestReservedItems.Keys) needed.Add(item);

            // Protect every item needed by ANY still-unpurchased Shop Purchase
            if (ctx.Shop?.Shop?.Purchases != null)
            {
                foreach (var sp in ctx.Shop.Shop.Purchases)
                {
                    if (sp.DefaultBuyLimit > 0 && ctx.Shop.Shop.IsPurchased(sp)) continue;
                    if (sp.Costs?.Items != null)
                    {
                        foreach (var iq in sp.Costs.Items) needed.Add(iq.Item);
                    }
                }
            }

            // Protect ItemUpgrade materials ONLY while the upgraded output isn't already owned
            foreach (var iu in ctx.Cache.ItemUpgradeByOutput.Values)
            {
                if (iu.UpgradedItem != null && ctx.GetItemCount(iu.UpgradedItem) > 0) continue;
                if (iu.Costs?.Items != null)
                {
                    foreach (var iq in iu.Costs.Items)
                    {
                        if (!iq.Item.Capabilities.TryGet<EquipmentCapability>(out _) && !iq.Item.Capabilities.TryGet<ToolbeltCapability>(out _))
                            needed.Add(iq.Item);
                    }
                }
            }

            // Protect active Agility / Ranching feeds when those skills are unlocked/active
            if (ctx.Agility != null && (isSkillEnabled == null || isSkillEnabled(ctx.Agility.Id)))
            {
                foreach (var c in ctx.Agility.Action.Courses.Values)
                {
                    if (c.Course.EntryCost?.Items != null)
                        foreach (var iq in c.Course.EntryCost.Items) needed.Add(iq.Item);
                    foreach (var p in c.ActivePaths.Values)
                        foreach (var obs in p.Obstacles)
                            if (obs.Obstacle.ShortcutCosts?.Items != null)
                                foreach (var sq in obs.Obstacle.ShortcutCosts.Items) needed.Add(sq.Item);
                }
            }
            if (ctx.Cache.Ranching != null && (isSkillEnabled == null || isSkillEnabled(ctx.Cache.Ranching.Id)))
            {
                foreach (var land in ctx.Cache.Ranching.Passive.ActiveLand.Values)
                {
                    foreach (var a in land.Animals)
                    {
                        foreach (var eat in a.Eats) needed.Add(eat.Item);
                        foreach (var tr in a.Treats) needed.Add(tr.Item);
                    }
                }
            }

            // Protect targets & toolbelt items for incomplete Mastery Guild tasks across all unlocked tiers
            foreach (var ent in ctx.Cache.SkillEntities)
            {
                if (!ctx.IsEntityUnlocked(ent) || ent is not IMasteryGuildEntity mge || mge.MasteryGuild == null) continue;
                foreach (var cat in AutoContext.GetOrderedCategories(mge.MasteryGuild))
                {
                    if (cat.CompletedTasks >= cat.TotalTasks) continue;
                    foreach (var task in cat.Tasks)
                    {
                        if (task.IsComplete) continue;
                        var ti = AutoContext.ExtractTargetItem(task);
                        if (ti != null)
                        {
                            bool isPermanentEquipOrTb =
                                (ti.Capabilities.TryGet<EquipmentCapability>(out var eqT) && !eqT.CanEquipQuantity && eqT.AmmoType == null && (eqT.ConsumesOn == null || eqT.ConsumesOn.Count == 0)) ||
                                (ti.Capabilities.TryGet<ToolbeltCapability>(out var tbT) && !tbT.CanEquipQuantity && (tbT.ConsumesOn == null || tbT.ConsumesOn.Count == 0));
                            if (!isPermanentEquipOrTb)
                                needed.Add(ti);
                        }

                        Item? tb = (task.Task.TriggerGoal as ToolbeltItemEquippedTrigger)?.Item
                            ?? (task.Task.ConditionGoal as ToolbeltItemEquippedCondition)?.Item;
                        if (tb != null) needed.Add(tb);

                        Item? eqReq = (task.Task.TriggerGoal as ItemEquippedTrigger)?.Item
                            ?? (task.Task.ConditionGoal as ItemEquippedCondition)?.Item;
                        if (eqReq != null) needed.Add(eqReq);

                        if (task.Task.Goal?.Conditions?.Conditions != null)
                        {
                            foreach (var gc in task.Task.Goal.Conditions.Conditions)
                            {
                                if (gc is ToolbeltItemEquippedCondition gtb && gtb.Item != null) needed.Add(gtb.Item);
                                else if (gc is ItemEquippedCondition geq && geq.Item != null) needed.Add(geq.Item);
                            }
                        }

                        if (task.Task.Goal is PreserveItemGoal pig && pig.Item != null) needed.Add(pig.Item);
                        else if (task.Task.Goal is PreserveCookingItemGoal pcg && pcg.Item != null) needed.Add(pcg.Item);
                        else if (task.Task.Goal is PreserveHerbloreItemGoal phg && phg.Item != null) needed.Add(phg.Item);
                    }
                }
            }

            return needed;
        }
    }
}
