#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.Shop;
using GamesByMalcs.Melvor2.Core.InventoryWalletTransactions;
using GamesByMalcs.Melvor2.Entities.Shop;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// Auto buy bank storage: when 25 or fewer bank slots are free, buy the cheapest eligible bank upgrade
    /// as soon as the wallet covers it. It ignores the GP balance to keep and runs before focus
    /// planning; while a slot is needed, focus upgrades leave its price untouched, so bank space comes first.
    /// </summary>
    internal static class BankSpaceAutomation
    {
        internal const int FreeSlotsTrigger = 25;
        private const double CheckSeconds = 2.0;

        internal static void Run(AutoContext ctx, bool execute)
        {
            var cache = ctx.Cache;
            if (ModVersion.ReducedSafeMode)
            {
                cache.BankSpaceGoldNeeded = 0;
                cache.BankSpaceStatus = "Safe mode (new game build): disabled";
                return;
            }
            if (!AutomationConfigStore.Settings.AutoBuyBankSpace)
            {
                cache.BankSpaceGoldNeeded = 0;
                cache.BankSpaceStatus = "Off";
                return;
            }

            var inventory = cache.Bank?.Inventory;
            var shop = cache.Shop?.Shop;
            if (inventory == null || shop == null) return;
            int free = inventory.MaxStacks - inventory.StackCount;
            if (free > FreeSlotsTrigger)
            {
                cache.BankSpaceGoldNeeded = 0;
                cache.BankSpaceStatus = $"{free:N0} slots free";
                return;
            }

            var now = ModClock.UtcNow;
            if ((now - cache.LastBankSpaceCheckUtc).TotalSeconds < CheckSeconds) return;
            cache.LastBankSpaceCheckUtc = now;

            var next = NextPurchase(ctx, shop);
            if (next == null)
            {
                cache.BankSpaceGoldNeeded = 0;
                cache.BankSpaceStatus = $"{free:N0} slots free · no bank space available to buy";
                return;
            }

            string name = next.DisplayName?.Text ?? next.LocalId;
            long cost = AutomationBudget.GoldCost(next.Costs.Currencies);
            long gold = ctx.GetCurrencyCount(cache.GoldCurrency);
            if (execute && gold >= cost)
            {
                if (cost >= Melvor2MultiSkill.SaveBackup.LargePurchaseGoldThreshold)
                    Melvor2MultiSkill.SaveBackup.RequestPreActionBackup(ctx.Game, $"Bank storage purchase ({cost:N0} GP)");
                int before = inventory.MaxStacks;
                if (shop.ProcessPurchase(next, 1) == InventoryWalletTransactionResult.Success)
                {
                    cache.BankSpaceGoldNeeded = 0;
                    cache.BankSpaceStatus = $"Bought {name} · {inventory.MaxStacks - inventory.StackCount:N0} slots free";
                    cache.LastBankSpaceCheckUtc = DateTime.MinValue;
                    ModNotifications.Post(NoticeLevel.Info, $"Purchased {name}.");
                    Melvor2MultiSkill.ModLogger.Info($"Bank storage: bought {name} for {cost:N0} GP ({before} -> {inventory.MaxStacks} slots)");
                    return;
                }
            }

            cache.BankSpaceGoldNeeded = cost;
            cache.BankSpaceStatus = $"{free:N0} slots free · {name} needs {Math.Max(0, cost - gold):N0} more GP";
        }

        /// <summary>The lowest GP price among available purchases whose non-GP costs are covered.</summary>
        private static ShopPurchase? NextPurchase(AutoContext ctx, ShopComponent shop)
        {
            ShopPurchase? best = null;
            long bestCost = long.MaxValue;
            foreach (var purchase in ctx.Cache.BankSpacePurchases)
            {
                if (shop.CapPurchaseQuantity(purchase, 1) <= 0) continue;
                if (!AutoContext.AreMet(purchase.Requirements) || !AutoContext.AreMet(purchase.DisplayRequirements)) continue;
                var category = purchase.Subcategory?.Category ?? purchase.Category;
                if (category != null && (!AutoContext.AreMet(category.Requirements) || !AutoContext.AreMet(category.DisplayRequirements)))
                    continue;
                if (purchase.Costs.Items.Any(c => ctx.IsBankItemLocked(c.Item)
                    || ctx.GetSpendableItemCount(c.Item) < c.Quantity)) continue;
                if (purchase.Costs.Currencies.Any(c => c.Currency.LocalId != "GoldPieces"
                    && ctx.GetCurrencyCount(c.Currency) < c.Quantity)) continue;
                long cost = AutomationBudget.GoldCost(purchase.Costs.Currencies);
                if (cost < bestCost || (cost == bestCost && string.CompareOrdinal(purchase.Id, best!.Id) < 0))
                {
                    best = purchase;
                    bestCost = cost;
                }
            }
            return best;
        }
    }
}
