#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Completion;
using GamesByMalcs.Melvor2.Entities.CompletionLog;
using GamesByMalcs.Melvor2.Data.Items;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// reads the game's Completion Log. The overall percentage and the items not found yet (in the log's own order)
    /// are refreshed at most once a minute, so the scan over every item costs nothing per pass.
    /// </summary>
    internal static class CompletionTracker
    {
        internal sealed record Category(string Name, double Current, double Maximum);
        internal static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(60);

        internal static void Refresh(Game game, StaticGameCache cache, DateTime now, bool force = false)
        {
            if (!force && now - cache.LastCompletionScanUtc < RefreshInterval) return;
            cache.LastCompletionScanUtc = now;
            cache.CompletionMissingItems.Clear();
            cache.CompletionCategories.Clear();
            cache.CompletionPercent = -1;
            try
            {
                var log = game.Entities.GetAllObjects().SelectMany(entity => entity.Components.Values)
                    .OfType<CompletionComponent>().FirstOrDefault();
                if (log == null) return;
                cache.CompletionPercent = NormalizePercent(log.TotalProgressTrue);
                void Add(string name, CompletionProgress? progress)
                {
                    cache.CompletionCategories.Add(new Category(name,
                        progress?.CurrentCount.GetCompletionValue("MelvorBase") ?? 0,
                        progress?.MaximumCount.GetCompletionValue("MelvorBase") ?? 0));
                }
                Add("Skill Levels", log.SkillCompletion?.Progress);
                Add("Mastery Guilds", log.MasteryGuildCompletion?.Progress);
                Add("Items", log.ItemCompletion?.Progress);
                Add("Monsters", log.EnemyCompletion?.Progress);
                Add("Quests", log.QuestsCompletion?.Progress);
                Add("Pets", log.PetsCompletion?.Progress);
                Add("Achievements", null);
                var items = log.ItemCompletion;
                if (items?.Config?.ItemCompletionOrder == null) return;
                foreach (var item in items.Config.ItemCompletionOrder)
                {
                    if (item != null && !items.IsItemFound(item))
                        cache.CompletionMissingItems.Add(item);
                }
            }
            catch (Exception ex)
            {
                Melvor2MultiSkill.ModLogger.Info($"Completion Log read failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        /// <summary>The game reports progress either as a fraction or as a percentage; show it as a percentage.</summary>
        internal static double NormalizePercent(double value) =>
            !double.IsFinite(value) || value < 0 ? -1 : value <= 1.0 ? value * 100.0 : Math.Min(100.0, value);

        internal static string Describe(StaticGameCache cache) => cache.CompletionPercent < 0
            ? "Completion Log not available"
            : $"Completion Log {cache.CompletionPercent:F1}% · {cache.CompletionMissingItems.Count:N0} items not found yet";
    }
}
