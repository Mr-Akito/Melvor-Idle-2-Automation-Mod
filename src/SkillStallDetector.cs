#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// Detects enabled skills that go N minutes without gaining XP: attempts an affordable
    /// non-priority fallback when eligible, or surfaces a human-readable dependency blocking chain
    /// (e.g. "Hunting needs Basic Snare <- Crafting needs Feathers") while keeping non-focus skills waiting without pulling Focus helpers.
    /// </summary>
    internal static class SkillStallDetector
    {
        internal sealed class Tracker
        {
            public double LastXp { get; set; }
            public DateTime LastXpUtc { get; set; }
            public bool Initialized { get; set; }
            public bool IsStalled { get; set; }
            public string BlockingChain { get; set; } = string.Empty;
            public DateTime LastFallbackUtc { get; set; } = DateTime.MinValue;
            public string LastChainStatus { get; set; } = string.Empty;
            public FocusSupplyRequest? LastChainReq { get; set; }
        }

        internal static bool ShouldMonitor(GameEntity ent, bool unlocked, bool enabled)
        {
            if (!unlocked || !enabled) return false;
            if (ent.LocalId is "Hitpoints" or "Farming" or "Ranching") return false;
            if (ent is ILeveledEntity<ExperienceComponent> { Experience: { } exp } && exp.IsAtLevelCap) return false;
            return ent is ILeveledEntity<ExperienceComponent>;
        }

        internal static bool EvaluateSkill(
            AutoContext ctx,
            StaticGameCache cache,
            GameEntity ent,
            bool enabled,
            string status,
            FocusSupplyRequest? focusReq,
            int thresholdMinutes,
            DateTime now,
            Func<AutoContext, GameEntity, string>? runNonPriorityFallback,
            out string updatedStatus)
        {
            updatedStatus = status;
            bool unlocked = ctx.IsEntityUnlocked(ent);
            if (!ShouldMonitor(ent, unlocked, enabled)
                || ent is not ILeveledEntity<ExperienceComponent> { Experience: { } exp })
            {
                cache.StallTrackers.Remove(ent.Id);
                return false;
            }

            double xp = exp.Xp;
            if (!cache.StallTrackers.TryGetValue(ent.Id, out var tracker))
            {
                cache.StallTrackers[ent.Id] = new Tracker
                {
                    LastXp = xp,
                    LastXpUtc = now,
                    Initialized = true
                };
                return false;
            }

            if (xp > tracker.LastXp + 1e-6)
            {
                tracker.LastXp = xp;
                tracker.LastXpUtc = now;
                tracker.IsStalled = false;
                tracker.BlockingChain = string.Empty;
                tracker.LastChainStatus = string.Empty;
                tracker.LastChainReq = null;
                return false;
            }

            int clampedMin = Math.Clamp(thresholdMinutes, 1, 120);
            bool pastThreshold = (now - tracker.LastXpUtc).TotalMinutes >= clampedMin;
            // an idle skill with an active rare-event boost tries its non-priority fallback right away,
            // so the boost's charges are used instead of waiting out the stall threshold.
            bool boosted = cache.RareBoostedSkills.Contains(ent.Id);
            if (!pastThreshold && !boosted)
                return false;

            bool isFocus = string.Equals(ent.Id, AutomationConfigStore.Settings.FocusSkillId, StringComparison.OrdinalIgnoreCase);
            var liveAction = SkillAutomationEngine.ActionFor(ent);

            // Non-priority alternative fallback for stalled non-focus skills (never pulls Focus helpers).
            if (!isFocus && focusReq == null && liveAction?.IsStarted == false
                && runNonPriorityFallback != null
                && (now - tracker.LastFallbackUtc).TotalSeconds >= 10.0)
            {
                tracker.LastFallbackUtc = now;
                string fb = runNonPriorityFallback(ctx, ent);
                if (liveAction.IsStarted)
                {
                    updatedStatus = fb;
                    tracker.IsStalled = false;
                    tracker.BlockingChain = string.Empty;
                    tracker.LastChainStatus = string.Empty;
                    tracker.LastChainReq = null;
                    return false;
                }
            }

            if (!pastThreshold)
                return false;

            if (!tracker.IsStalled
                || !string.Equals(tracker.LastChainStatus, status, StringComparison.Ordinal)
                || !ReferenceEquals(tracker.LastChainReq, focusReq))
            {
                tracker.BlockingChain = BuildBlockingChain(ctx, cache, ent, status, focusReq);
                tracker.LastChainStatus = status;
                tracker.LastChainReq = focusReq;
            }
            tracker.IsStalled = true;
            return true;
        }

        internal static string BuildBlockingChain(
            AutoContext ctx,
            StaticGameCache cache,
            GameEntity ent,
            string status,
            FocusSupplyRequest? focusReq)
        {
            string skillName = ent.DisplayName?.Text ?? ent.LocalId;
            if (focusReq is { Ready: false })
            {
                var firstFocusMiss = FindFirstMissingFromSource(ctx, focusReq.Source, focusReq.TargetItem);
                if (firstFocusMiss != null)
                    return TraceItemChain(ctx, cache, ent.Id, skillName, firstFocusMiss, maxDepth: 4);
                string blocker = focusReq.DescribeBlocker(ctx);
                if (!string.IsNullOrWhiteSpace(blocker))
                    return $"{skillName} needs {blocker}";
            }

            Item? firstMissing = FindMissingItemFromStatus(cache, status);
            if (firstMissing != null)
                return TraceItemChain(ctx, cache, ent.Id, skillName, firstMissing, maxDepth: 4);

            string summary = TrimBlockerStatus(status);
            return summary.Length > 0 ? $"{skillName} stalled ({summary})" : $"{skillName} stalled (no XP)";
        }

        internal static string FormatBlockingChain(IReadOnlyList<(string SkillName, string NeedName)> links)
        {
            if (links == null || links.Count == 0) return string.Empty;
            return string.Join(" <- ", links.Select(link => $"{link.SkillName} needs {link.NeedName}"));
        }

        private static string TraceItemChain(
            AutoContext ctx,
            StaticGameCache cache,
            string startSkillId,
            string startSkillName,
            Item firstMissing,
            int maxDepth)
        {
            var links = new List<(string SkillName, string NeedName)>
            {
                (startSkillName, ItemLabel(firstMissing))
            };
            var visitedSkills = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { startSkillId };
            var visitedItems = new HashSet<Item> { firstMissing };
            Item currentItem = firstMissing;

            for (int depth = 1; depth < maxDepth; depth++)
            {
                var source = PickLikelySource(ctx, cache, currentItem, visitedSkills);
                if (source == null) break;

                string prodName = cache.SkillById.GetValueOrDefault(source.SkillEntityId)?.DisplayName?.Text
                    ?? source.SkillEntityId.Split(':')[^1];
                var nextMissing = FindFirstMissingFromSource(ctx, source, null);
                if (nextMissing == null || !visitedItems.Add(nextMissing))
                    break;

                links.Add((prodName, ItemLabel(nextMissing)));
                if (!visitedSkills.Add(source.SkillEntityId))
                    break;
                currentItem = nextMissing;
            }

            return FormatBlockingChain(links);
        }

        private static SupplySourceEntry? PickLikelySource(
            AutoContext ctx,
            StaticGameCache cache,
            Item item,
            HashSet<string> visitedSkills)
        {
            if (!cache.ProducersByItem.TryGetValue(item, out var sources) || sources.Count == 0)
                return null;
            return sources
                .Where(s => !visitedSkills.Contains(s.SkillEntityId)
                    && !CombatFocusAutomation.CombatIdsSet.Contains(s.SkillEntityId)
                    && FocusSupplyPlanner.IsSourceUnlockedAndSafe(ctx, s))
                .OrderByDescending(s => s.Weight)
                .FirstOrDefault()
                ?? sources
                    .Where(s => !visitedSkills.Contains(s.SkillEntityId)
                        && !CombatFocusAutomation.CombatIdsSet.Contains(s.SkillEntityId))
                    .OrderByDescending(s => s.Weight)
                    .FirstOrDefault();
        }

        private static Item? FindFirstMissingFromSource(AutoContext ctx, SupplySourceEntry? source, Item? fallbackItem)
        {
            if (source == null) return fallbackItem;
            if (source.Payload is GamesByMalcs.Melvor2.Entities.Hunting.ActiveHuntingAnimal animal
                && !animal.Animal.EnableTrapless && animal.CompatibleTraps.Count > 0)
            {
                var trap = animal.CompatibleTraps.FirstOrDefault(t => ctx.GetUsableItemCount(t) <= 0);
                if (trap != null) return trap;
            }
            if (source.Ingredients?.Items != null)
            {
                foreach (var cost in source.Ingredients.Items.GroupBy(c => c.Item))
                {
                    if (cost.Key == null) continue;
                    long needed = cost.Sum(c => (long)c.Quantity);
                    if (ctx.IsBankItemLocked(cost.Key) || ctx.GetSpendableItemCount(cost.Key) < needed)
                        return cost.Key;
                }
            }
            return fallbackItem;
        }

        internal static Item? FindMissingItemFromStatus(StaticGameCache cache, string status)
        {
            if (string.IsNullOrWhiteSpace(status)) return null;
            string body = status;
            if (body.StartsWith("Meanwhile:", StringComparison.OrdinalIgnoreCase))
            {
                int dot = body.IndexOf(" · ", StringComparison.Ordinal);
                if (dot >= 0) body = body[(dot + 3)..];
            }
            if (!body.StartsWith("Need ", StringComparison.OrdinalIgnoreCase))
                return null;

            string clause = body[5..];
            int forIdx = clause.IndexOf(" for ", StringComparison.OrdinalIgnoreCase);
            if (forIdx > 0) clause = clause[..forIdx];
            int dotIdx = clause.IndexOf(" · ", StringComparison.Ordinal);
            if (dotIdx > 0) clause = clause[..dotIdx];
            int orIdx = clause.IndexOf(" or ", StringComparison.OrdinalIgnoreCase);
            if (orIdx > 0) clause = clause[..orIdx];
            int commaIdx = clause.IndexOf(',', StringComparison.Ordinal);
            if (commaIdx > 0) clause = clause[..commaIdx];
            int parenIdx = clause.IndexOf(" (", StringComparison.Ordinal);
            if (parenIdx > 0) clause = clause[..parenIdx];
            clause = clause.Trim();

            // Strip optional leading count like "1 " or "10 "
            int sp = clause.IndexOf(' ');
            if (sp > 0 && long.TryParse(clause[..sp].Replace(",", ""), out _))
                clause = clause[(sp + 1)..].Trim();
            if (clause.Length == 0) return null;

            foreach (var item in cache.ItemByLocalId.Values)
            {
                if (string.Equals(item.DisplayName?.Singular, clause, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.DisplayName?.GetPluralText(2), clause, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.LocalId, clause, StringComparison.OrdinalIgnoreCase))
                    return item;
            }
            return null;
        }

        private static string ItemLabel(Item item) => item.DisplayName?.Singular ?? item.LocalId;

        private static string TrimBlockerStatus(string status)
        {
            if (string.IsNullOrWhiteSpace(status)) return "";
            int dot = status.IndexOf(" · ", StringComparison.Ordinal);
            string head = dot > 0 ? status[..dot] : status;
            return head.Length > 48 ? head[..45] + "..." : head;
        }
    }
}
