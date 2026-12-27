#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Entities;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// Unlocks that wait on a Mastery Guild rank (e.g. Fishing's priority fish needs the Skilled Angler rank). With
    /// "Work toward Mastery Guild unlocks" on, a skill on Best XP or Most profit runs its Mastery Guild tasks (the Auto
    /// cycle) until it reaches the rank, then returns to its own cycle. The card says which rank and what it unlocks.
    /// </summary>
    internal static class MasteryGuildGoals
    {
        internal sealed record Goal(string SkillId, string Rank, string Unlocks, double Progress);

        // Built once per game data; the condition objects belong to the game data and live as long as it.
        private static List<(MasteryGuildRankCondition Condition, string SkillId, string Unlocks)>? _conditions;
        private static object? _builtFor;
        private static readonly Dictionary<string, Goal> Active = new(StringComparer.OrdinalIgnoreCase);
        private static DateTime _nextScan = DateTime.MinValue;

        internal static IReadOnlyDictionary<string, Goal> Goals => Active;

        private static void Collect(ConditionGroup? group, string ownerSkill, string unlocks,
            List<(MasteryGuildRankCondition, string, string)> into, HashSet<MasteryGuildRankCondition> seen)
        {
            if (group?.Conditions == null) return;
            foreach (var condition in group.Conditions)
                if (condition is MasteryGuildRankCondition rank && seen.Add(rank))
                    into.Add((rank, rank.Component?.Entity?.Id ?? ownerSkill, unlocks));
        }

        private static void Build(StaticGameCache cache)
        {
            var list = new List<(MasteryGuildRankCondition, string, string)>();
            var seen = new HashSet<MasteryGuildRankCondition>();
            if (cache.Fishing is { } fishing)
                foreach (var spot in fishing.Action.Recipes.Values)
                    Collect(spot.Location.PriorityRequirements as ConditionGroup, fishing.Id,
                        $"priority fish at {spot.Location.DisplayName?.Text ?? spot.Location.LocalId}", list, seen);
            foreach (var (skillId, recipes) in cache.CraftRecipesBySkill)
                foreach (var recipe in recipes.Keys)
                {
                    var item = recipe.Stats.Product?.Value.Item
                        ?? SkillAutomationHandlers.GetCraftingItemCosts(recipe).Select(cost => cost.Item).FirstOrDefault();
                    string name = item?.DisplayName?.Singular is { } n ? $"{n} recipe" : "a recipe";
                    Collect(recipe.Recipe.Requirements, skillId, name, list, seen);
                    Collect(recipe.Recipe.DisplayRequirements, skillId, name, list, seen);
                }
            if (cache.Farming is { } farming)
                foreach (var category in farming.Passive.ActiveCategories.Values)
                {
                    Collect(category.Data.Requirements, farming.Id, category.Data.DisplayName?.Text ?? "crop category", list, seen);
                    foreach (var recipe in category.Recipes)
                    {
                        Collect(recipe.Requirements, farming.Id, recipe.DisplayName?.Text ?? "crop", list, seen);
                        Collect(recipe.DisplayRequirements, farming.Id, recipe.DisplayName?.Text ?? "crop", list, seen);
                    }
                    foreach (var plot in category.Plots)
                        Collect(plot.Plot.Requirements, farming.Id, "farming plot", list, seen);
                }
            if (cache.Ranching is { } ranch)
                foreach (var land in ranch.Passive.ActiveLand.Values)
                {
                    Collect(land.Land.Requirements, ranch.Id, "ranch land", list, seen);
                    foreach (var pen in land.DummyActiveEnclosures.Keys)
                        Collect(pen.Requirements, ranch.Id, pen.DisplayName?.Text ?? "enclosure", list, seen);
                    foreach (var animal in land.Animals)
                    {
                        Collect(animal.Requirements, ranch.Id, animal.DisplayName?.Singular ?? "animal", list, seen);
                        Collect(animal.DisplayRequirements, ranch.Id, animal.DisplayName?.Singular ?? "animal", list, seen);
                        foreach (var variant in animal.Variants.Items)
                            Collect(variant.Variant.Requirements, ranch.Id, variant.Variant.DisplayName?.Text ?? "animal variant", list, seen);
                    }
                }
            if (!cache.Game.OnboardingSkipped) // skill pages are already open in a Skip-onboarding save
                foreach (var (skillId, option) in cache.NavOptions)
                    Collect(option.Requirements, skillId, "the skill", list, seen);
            foreach (var skill in cache.SkillEntities)
                if (skill is IMasteryGuildEntity { MasteryGuild: { } guild })
                    foreach (var category in guild.Categories.Values)
                        Collect(category.Category.Requirements, skill.Id,
                            $"{category.Category.DisplayName?.Text ?? "next"} tasks", list, seen);
            _conditions = list;
            _builtFor = cache;
        }

        /// <summary>Re-checks rank goals at most every 30 seconds (cheap: a few conditions).</summary>
        internal static void Update(StaticGameCache cache, DateTime now)
        {
            if (now < _nextScan && ReferenceEquals(_builtFor, cache)) return;
            _nextScan = now.AddSeconds(30);
            if (!ReferenceEquals(_builtFor, cache) || _conditions == null) Build(cache);
            Active.Clear();
            foreach (var (condition, skillId, unlocks) in _conditions!)
            {
                if (condition.IsMet || condition.Rank == null) continue;
                // Points so far against the rank's share of all task points (e.g. 53 of 20% × 361 = 73%).
                var guild = condition.Component;
                double needed = condition.Rank.PointPercentRequired * (guild?.TotalTaskPoints ?? 0);
                double progress = needed > 0 ? Math.Clamp(100.0 * (guild?.CurrentPoints ?? 0) / needed, 0, 100) : 0;
                if (Active.TryGetValue(skillId, out var existing)
                    && existing.Progress >= progress) continue; // keep the closest rank
                Active[skillId] = new Goal(skillId, condition.Rank.DisplayName?.Text ?? condition.Rank.LocalId, unlocks, progress);
            }
        }

        internal static void Reset()
        {
            _conditions = null;
            _builtFor = null;
            Active.Clear();
            _nextScan = DateTime.MinValue;
        }

        internal static string Suffix(string skillId) =>
            AutomationConfigStore.Settings.WorkTowardGuildRanks && Active.TryGetValue(skillId, out var goal)
                ? $" · guild goal: {goal.Rank} {goal.Progress:0}% (unlocks {goal.Unlocks})" : "";
    }
}
