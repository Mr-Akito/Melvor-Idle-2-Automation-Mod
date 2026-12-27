#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Data.Items;

namespace Melvor2MultiSkillMod.Automation
{
    internal static class ReservationPlan
    {
        internal sealed record Entry(
            Item Item,
            int Quantity,
            int ExplicitHold,
            int PlannedTarget,
            string Key,
            bool AllowLastCopy,
            int SortGroup = 3,
            int PriorityClass = 4,
            string StatusTag = "",
            string ReadyTag = "",
            string Tooltip = "");

        private static int KeyTier(string prefixedKey) => prefixedKey switch
        {
            var s when s.StartsWith("I:", StringComparison.Ordinal) => 0,
            var s when s.StartsWith("R:", StringComparison.Ordinal) => 1,
            var s when s.StartsWith("QUEST:", StringComparison.Ordinal) => 2,
            var s when s.StartsWith("GEAR:", StringComparison.Ordinal) => 3,
            var s when s.StartsWith("RANCH:", StringComparison.Ordinal) => 4,
            var s when s.StartsWith("UPCOMING:", StringComparison.Ordinal) => 5,
            _ => 6
        };

        private static string TierOwnerLabel(string prefixedKey) => prefixedKey switch
        {
            var s when s.StartsWith("I:", StringComparison.Ordinal) => "Focus",
            var s when s.StartsWith("R:", StringComparison.Ordinal) => "Recipe",
            var s when s.StartsWith("QUEST:", StringComparison.Ordinal) => "Quest",
            var s when s.StartsWith("GEAR:", StringComparison.Ordinal) => "Gear",
            var s when s.StartsWith("RANCH:", StringComparison.Ordinal) => "Ranch",
            var s when s.StartsWith("UPCOMING:", StringComparison.Ordinal) => "Upcoming",
            _ => "Supply"
        };

        private static BlockedFocusUpgrade? BlockedUpgradeFor(StaticGameCache cache, Item item)
        {
            foreach (var blocked in cache.BlockedFocusUpgrades)
                foreach (var entry in blocked.Items)
                    if (entry.Item == item) return blocked;
            return null;
        }

        internal static IReadOnlyList<Entry> Items(StaticGameCache cache, bool showGear)
        {
            var explicitHolds = new Dictionary<Item, int>();
            var planned = new Dictionary<Item, int>();
            var keys = new Dictionary<Item, string>();
            var ordinary = new HashSet<Item>();
            void Hold(Item item, int qty, string key, bool allowLastCopy = false)
            {
                if (qty <= 0) return;
                explicitHolds[item] = (int)Math.Min(int.MaxValue, (long)explicitHolds.GetValueOrDefault(item) + qty);
                keys.TryAdd(item, key + item.Id);
                if (!allowLastCopy) ordinary.Add(item);
            }
            void Target(Item? item, int qty, string key)
            {
                if (item == null || qty <= 0) return;
                planned[item] = Math.Max(planned.GetValueOrDefault(item), qty);
                keys.TryAdd(item, key + item.Id);
            }
            if (cache.ReservedFocusItems != null)
                foreach (var (item, qty) in cache.ReservedFocusItems) Hold(item, qty, "I:");
            if (cache.ReservedRecipeItems != null)
                foreach (var (item, qty) in cache.ReservedRecipeItems)
                    if (cache.ReservedFocusItems?.ContainsKey(item) != true) Hold(item, qty, "R:");
                    else Target(item, qty, "R:"); // same recipe/goal input; not another owner
            if (cache.RanchHeldItems != null)
                foreach (var (item, qty) in cache.RanchHeldItems) Hold(item, qty, "RANCH:");
            if (showGear && cache.ReservedGearInputs != null)
                foreach (var (item, qty) in cache.ReservedGearInputs) Hold(item, qty, "GEAR:", AutoContext.IsEquipmentUpgradeIngredient(item));
            if (cache.ReservedUpcomingItems != null)
                foreach (var (item, qty) in cache.ReservedUpcomingItems) Hold(item, qty, "UPCOMING:");
            if (cache.ActiveQuestItems != null)
                foreach (var (item, qty) in cache.ActiveQuestItems) Hold(item, qty, "QUEST:");
            if (cache.QuestReservedItems != null)
                foreach (var (item, qty) in cache.QuestReservedItems) Hold(item, qty, "QUEST:");
            if (cache.PlannedSupplyTargets != null)
                foreach (var (item, qty) in cache.PlannedSupplyTargets) Target(item, qty, "SUPPLY:");
            if (cache.FocusOwnTargets != null)
                foreach (var (item, qty) in cache.FocusOwnTargets) Target(item, qty, "SUPPLY:");
            if (cache.OpenableStockToHold != null)
                foreach (var (item, qty) in cache.OpenableStockToHold) Target(item, qty, "SUPPLY:");
            if (cache.CachedFocusOverrides != null)
                foreach (var job in cache.CachedFocusOverrides.Values)
                {
                    if (job.GearPriority && !showGear) continue;
                    if (!job.IsQuestWork || job.Source != null || job.ContainerOutput != null || job.GearProjectItem != null)
                        Target(job.TargetItem, job.TargetQuantity, "SUPPLY:");
                    Target(job.ContainerOutput, job.ContainerOutputQuantity, "SUPPLY:");
                    // Direct jobs that do not traverse the general resolver still have at least
                    // one native recipe's cost committed. Full recursive totals take precedence.
                    if (job.Source?.Ingredients is { } ingredients)
                        foreach (var group in ingredients.Items.GroupBy(cost => cost.Item))
                            Target(group.Key, (int)Math.Min(int.MaxValue, group.Sum(cost => (long)cost.Quantity)), "SUPPLY:");
                }
            if (showGear)
            {
                if (cache.PlannedGearTargets != null)
                    foreach (var (item, qty) in cache.PlannedGearTargets) Target(item, qty, "GEAR:");
                if (cache.ActiveGearProjects != null)
                    foreach (var (item, qty) in cache.ActiveGearProjects) Target(item, qty, "GEAR:");
                if (cache.GearProjectOrder != null)
                    foreach (var item in cache.GearProjectOrder) Target(item, 1, "GEAR:");
            }

            var inv = cache.Bank?.Inventory;
            bool keepOne = AutomationConfigStore.Settings?.KeepOneInBank ?? true;
            string ShortSkill(string? skillId)
            {
                if (string.IsNullOrWhiteSpace(skillId)) return "";
                if (cache.SkillById != null && cache.SkillById.TryGetValue(skillId, out var ent) && !string.IsNullOrWhiteSpace(ent.DisplayName?.Text))
                    return ent.DisplayName!.Text;
                const string ns = "MelvorBase:";
                return skillId.StartsWith(ns, StringComparison.OrdinalIgnoreCase) ? skillId[ns.Length..] : skillId;
            }

            var activeWorkerByItem = new Dictionary<Item, (string WorkerId, FocusSupplyRequest Req)>();
            if (cache.CachedFocusOverrides != null)
                foreach (var (workerId, req) in cache.CachedFocusOverrides)
                {
                    if (req.GearPriority && !showGear) continue;
                    if (req.ContainerOutput is { } outItem) activeWorkerByItem.TryAdd(outItem, (workerId, req));
                    if (req.TargetItem is { } tgtItem) activeWorkerByItem.TryAdd(tgtItem, (workerId, req));
                }

            var queueByItem = new Dictionary<Item, (int Index, SupplyQueueEntry Entry)>();
            var queueList = cache.DependencyQueue;
            if (queueList != null)
                for (int i = 0; i < queueList.Count; i++)
                    queueByItem.TryAdd(queueList[i].OutputItem, (i, queueList[i]));

            var entries = new List<(Entry Row, int Tier, int QueueOrder)>();
            foreach (var pair in keys)
            {
                Item item = pair.Key;
                int explicitQty = explicitHolds.GetValueOrDefault(item);
                int plannedQty = planned.GetValueOrDefault(item);
                int totalQty = Math.Max(explicitQty, plannedQty);
                if (totalQty <= 0) continue;

                bool allowLastCopy = !ordinary.Contains(item) && AutoContext.IsEquipmentUpgradeIngredient(item);
                int tier = KeyTier(pair.Value);
                string ownerLabel = TierOwnerLabel(pair.Value);
                bool locked = inv != null && cache.IsBankItemLocked(inv, item);
                int raw = inv?.GetQuantity(item) ?? 0;
                int avail = locked ? 0 : (allowLastCopy ? raw : (keepOne ? Math.Max(0, raw - 1) : raw));
                bool complete = avail >= totalQty;

                bool hasWorker = activeWorkerByItem.TryGetValue(item, out var activeWorker);
                bool hasQueue = queueByItem.TryGetValue(item, out var qInfo);
                int queueOrder = hasQueue ? qInfo.Index : int.MaxValue;
                bool ownTarget = cache.FocusOwnTargets != null && cache.FocusOwnTargets.ContainsKey(item);
                string ownSkillName = ownTarget ? ShortSkill(cache.FocusOwnSkillId) : "";

                int priorityClass = hasWorker ? activeWorker.Req.PullClass
                    : hasQueue ? qInfo.Entry.PriorityClass
                    : tier switch { <= 4 => 1, 5 => 3, _ => 2 };

                int sortGroup;
                string statusTag;
                string readyTag = tier <= 5 ? $"{ownerLabel} · Ready" : "Ready";
                string stateDesc;

                if (complete)
                {
                    sortGroup = 3;
                    statusTag = readyTag;
                    stateDesc = "Target satisfied";
                }
                else if (locked)
                {
                    sortGroup = 2;
                    statusTag = "Locked";
                    stateDesc = "Bank item is locked (not spendable)";
                }
                else if (cache.ShopBlockedItems.TryGetValue(item, out var shopBlocker))
                {
                    sortGroup = 2;
                    statusTag = shopBlocker.StatusTag;
                    stateDesc = shopBlocker.Reason;
                }
                else if (hasWorker && activeWorker.Req.Ready)
                {
                    sortGroup = 0;
                    string workerName = ShortSkill(activeWorker.WorkerId);
                    statusTag = workerName;
                    stateDesc = $"Active: {workerName} ({activeWorker.Req.ForSkillName}: {activeWorker.Req.Objective})";
                }
                else if (ownTarget && ownSkillName.Length > 0 && (!hasQueue || qInfo.Entry.State != SupplyQueueState.Blocked))
                {
                    sortGroup = 0;
                    statusTag = ownSkillName;
                    stateDesc = $"Active focus craft: {ownSkillName}";
                }
                else if ((hasWorker && !activeWorker.Req.Ready) || (hasQueue && qInfo.Entry.State == SupplyQueueState.Blocked))
                {
                    sortGroup = 2;
                    string? missingDep = hasQueue
                        ? qInfo.Entry.Dependencies.FirstOrDefault(d => d.HaveQuantity < d.RequiredQuantity)?.Item?.DisplayName?.Singular
                        : null;
                    statusTag = !string.IsNullOrWhiteSpace(missingDep) ? $"Need {missingDep}" : "Blocked";
                    stateDesc = hasQueue && !string.IsNullOrWhiteSpace(qInfo.Entry.BlockerReason)
                        ? qInfo.Entry.BlockerReason
                        : activeWorker.Req?.Requirements ?? "Waiting on ingredients";
                }
                else if (hasQueue)
                {
                    sortGroup = 1;
                    string prodName = ShortSkill(qInfo.Entry.ProducerSkillId);
                    statusTag = prodName.Length > 0 ? $"Queue: {prodName}" : "Queued";
                    stateDesc = !string.IsNullOrWhiteSpace(qInfo.Entry.BlockerReason)
                        ? qInfo.Entry.BlockerReason
                        : $"Queued on {prodName}";
                }
                else if (tier == 5 && BlockedUpgradeFor(cache, item) is { } blocked)
                {
                    // the focused skill's upgrade that no skill can make the materials for yet.
                    sortGroup = 2;
                    statusTag = "Not makeable yet";
                    string why = blocked.Items.FirstOrDefault(entry => entry.Item == item).Blocker;
                    stateDesc = $"Held for {blocked.Name} ({blocked.SkillName} upgrade). Not makeable yet"
                        + (string.IsNullOrEmpty(why) ? "" : ": " + why) + ". Worked on automatically once it can be made.";
                }
                else if (tier == 5)
                {
                    sortGroup = 2;
                    statusTag = "Upcoming";
                    stateDesc = "Held for upcoming upgrade";
                }
                else
                {
                    sortGroup = 1;
                    statusTag = ownerLabel;
                    stateDesc = explicitQty > 0 ? $"Held for {ownerLabel}" : "Waiting for available helper";
                }

                string itemName = item.DisplayName?.Singular ?? item.LocalId;
                string tooltip = $"{itemName} ({avail:N0}/{totalQty:N0} usable, {raw:N0} in bank)\nOwner: {ownerLabel}\nStatus: {stateDesc}";
                entries.Add((new Entry(item, totalQty, explicitQty, plannedQty, pair.Value, allowLastCopy,
                    sortGroup, priorityClass, statusTag, readyTag, tooltip), tier, queueOrder));
            }

            return entries
                .OrderBy(e => e.Row.SortGroup)
                .ThenBy(e => e.Row.SortGroup == 3 ? e.Tier : e.Row.PriorityClass)
                .ThenBy(e => e.QueueOrder)
                .ThenBy(e => e.Tier)
                .ThenBy(e => e.Row.Item.DisplayName?.Singular ?? e.Row.Item.LocalId, StringComparer.OrdinalIgnoreCase)
                .Select(e => e.Row)
                .ToArray();
        }
    }
}
