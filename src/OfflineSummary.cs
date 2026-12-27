#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Quests;

namespace Melvor2MultiSkillMod.Automation
{
    internal static class OfflineSummary
    {
        private static readonly ConditionalWeakTable<Game, Session> Sessions = new();
        private sealed class Session
        {
            internal Snapshot? Before;
            internal double RequestedSeconds;
            internal volatile bool Interrupted;
            internal string? Pending;
        }

        private sealed record Snapshot(Dictionary<string, (string Name, double Xp, bool Capped)> Skills,
            Dictionary<string, (string Name, long Count)> Items, int MasteryDone, int QuestsDone, bool BankFull);

        internal static void Begin(Game game, double seconds)
        {
            if (!(seconds > 0) || !double.IsFinite(seconds)) return;
            var session = Sessions.GetValue(game, _ => new());
            session.RequestedSeconds = seconds;
            session.Interrupted = false;
            session.Before = Capture(game);
        }

        internal static bool Running(Game game) =>
            Sessions.TryGetValue(game, out var session) && session.Before != null;

        internal static void Interrupt(Game game)
        {
            if (Sessions.TryGetValue(game, out var session)) session.Interrupted = true;
        }

        internal static void End(Game game, double seconds)
        {
            if (!Sessions.TryGetValue(game, out var session) || session.Before is not { } before) return;
            Snapshot after;
            try { after = Capture(game); }
            finally { session.Before = null; }
            string gainedXp = string.Join(", ", after.Skills.Where(p => before.Skills.TryGetValue(p.Key, out var old)
                && p.Value.Xp - old.Xp >= 0.5).Select(p => $"{p.Value.Xp - before.Skills[p.Key].Xp:N0} {p.Value.Name} XP"));
            var gains = after.Items.Select(p => (p.Value.Name, Count: p.Value.Count - before.Items.GetValueOrDefault(p.Key).Count))
                .Where(p => p.Count > 0).OrderByDescending(p => p.Count).ToArray();
            string gainedItems = string.Join(", ", gains.Take(8).Select(p => $"{p.Count:N0} {p.Name}"));
            if (gains.Length > 8) gainedItems += $" and {gains.Length - 8} more item types";
            string capped = string.Join(", ", after.Skills.Where(p => p.Value.Capped
                && before.Skills.TryGetValue(p.Key, out var old) && !old.Capped).Select(p => p.Value.Name));
            var lines = new List<string> { session.Interrupted ? $"Offline catch-up stopped after {Duration(seconds)}"
                : $"Offline catch-up · {Duration(seconds)}" };
            if (seconds + 1 < session.RequestedSeconds && !session.Interrupted)
                lines.Add($"Catch-up capped from {Duration(session.RequestedSeconds)} away");
            if (gainedXp.Length > 0) lines.Add(gainedXp);
            if (gainedItems.Length > 0) lines.Add(gainedItems);
            if (after.MasteryDone > before.MasteryDone) lines.Add($"{after.MasteryDone - before.MasteryDone} Mastery tasks completed");
            if (after.QuestsDone > before.QuestsDone) lines.Add($"{after.QuestsDone - before.QuestsDone} quests completed");
            if (capped.Length > 0) lines.Add($"Level cap reached · {capped}");
            if (after.BankFull) lines.Add("Bank full at return");
            if (lines.Count == 1) lines.Add("No XP, item gains, or completions recorded");
            session.Pending = string.Join("\n", lines);
        }

        internal static string Duration(double seconds)
        {
            var duration = TimeSpan.FromSeconds(Math.Clamp(double.IsFinite(seconds) ? seconds : 0, 0, 100 * 86400));
            return duration.TotalHours >= 1 ? $"{(int)duration.TotalHours}h {duration.Minutes:D2}m"
                : duration.TotalMinutes >= 1 ? $"{duration.Minutes}m {duration.Seconds:D2}s" : $"{duration.Seconds}s";
        }

        internal static bool ApplyPending(Game game, StaticGameCache cache)
        {
            if (!Sessions.TryGetValue(game, out var session) || session.Pending is not { } summary) return false;
            session.Pending = null;
            cache.OfflineReturnSummary = summary;
            cache.Metrics.BreakSamples();
            cache.LastMetricsUtc = DateTime.MinValue;
            cache.LastFocusPlanUtc = DateTime.MinValue;
            cache.LastCombatDecisionUtc = DateTime.MinValue;
            cache.RecoveringUntil = ModClock.UtcNow.AddSeconds(2);
            StaticGameCache.InvalidatePreview(game);
            ModNotifications.Post(session.Interrupted ? NoticeLevel.Warning : NoticeLevel.Info, summary);
            return true;
        }

        private static Snapshot Capture(Game game)
        {
            var skills = new Dictionary<string, (string, double, bool)>(StringComparer.Ordinal);
            var items = new Dictionary<string, (string, long)>(StringComparer.Ordinal);
            int mastery = 0, quests = 0;
            bool bankFull = false;
            foreach (var entity in game.Entities.GetAllObjects())
            {
                if (entity is ILeveledEntity<ExperienceComponent> { Experience: { } xp })
                    skills[entity.Id] = (entity.DisplayName?.Text ?? entity.LocalId, xp.Xp, xp.IsAtLevelCap);
                if (entity is IMasteryGuildEntity { MasteryGuild: { } guild })
                    foreach (var category in guild.Categories.Values) mastery += category.CompletedTasks;
                if (entity is QuestsEntity journal)
                    quests = journal.Quests.ActiveQuests.Values.Count(q => q.State is QuestState.Completed or QuestState.Claimed);
                if (entity is not BankEntity { Inventory: { } inventory }) continue;
                bankFull = inventory.StackCount >= inventory.MaxStacks;
                foreach (var stack in inventory.Stacks)
                    if (stack.Item is { } item)
                        items[item.Id] = (item.DisplayName?.Plural ?? item.LocalId, items.GetValueOrDefault(item.Id).Item2 + stack.Quantity);
            }
            return new(skills, items, mastery, quests, bankFull);
        }
    }
}
