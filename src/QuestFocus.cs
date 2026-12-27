#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions.Conditions;
using GamesByMalcs.Melvor2.Components.Equipment.Conditions;
using GamesByMalcs.Melvor2.Components.Toolbelt.Conditions;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Quests;

namespace Melvor2MultiSkillMod.Automation
{
    internal sealed record QuestPreview(string Heading, string Objective, string Requirements, string Preparation, string Journal);

    internal static class QuestFocus
    {
        internal static IReadOnlyList<ActiveQuest> Available(Game? game)
        {
            if (game == null || !game.IsSaveLoaded || game.Entities == null) return Array.Empty<ActiveQuest>();
            var quests = game.Entities.GetAllObjects().OfType<QuestsEntity>().FirstOrDefault()?.Quests;
            if (quests == null) return Array.Empty<ActiveQuest>();
            return quests.ActiveQuests.Values.Where(quest => quest.State != QuestState.Claimed
                    && (quest.State != QuestState.Unstarted || quest.IsUnlocked))
                .OrderBy(quest => quest.State == QuestState.InProgress ? 0 : 1)
                .ThenBy(quest => quest.DisplayName?.Text ?? quest.Data.Id, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }

        internal const string AutoId = "__AUTO_QUEST__";
        internal static ActiveQuest? Selected(Game game, string? id)
        {
            if (id == null) return null;
            var available = Available(game);
            if (id != AutoId) return available.FirstOrDefault(quest => quest.Data.Id == id);
            // Claim completed rewards first; otherwise finish an in-progress quest before
            // starting another unlocked one. Dialogue and permission to submit remain unchanged.
            return available.OrderBy(q => q.State == QuestState.Completed ? 0 : q.State == QuestState.InProgress ? 1 : 2)
                .ThenBy(q => q.Data.Id.Length).ThenBy(q => q.Data.Id, StringComparer.Ordinal).FirstOrDefault();
        }

        internal static ActiveQuestStep? CurrentStep(ActiveQuest quest) =>
            quest.ActiveSteps.FirstOrDefault(step => step.StepVisible && step.State == QuestStepState.Active);

        internal static ActiveQuestTask? CurrentTask(ActiveQuestStep? step) =>
            step?.ActiveTasks.FirstOrDefault(task => task.TaskVisible && task.State == QuestStepState.Active);

        /// <summary>
        /// Collects required item quantities from every active or unlocked incomplete quest.
        /// When <paramref name="excludeFocusQuestId"/> is set, skips its currently active task's turn-in costs because
        /// <see cref="FocusSupplyPlanner"/> reserves that task directly in <see cref="StaticGameCache.ReservedFocusItems"/>.
        /// </summary>
        internal static Dictionary<Item, int> CollectRequiredItems(Game game, string? excludeFocusQuestId = null)
            => CollectRequiredItemsWithOwners(game, excludeFocusQuestId, null);

        internal static Dictionary<Item, int> CollectRequiredItemsWithOwners(Game game, string? excludeFocusQuestId,
            Action<ActiveQuest, Item, int>? reportOwner)
        {
            if (excludeFocusQuestId == AutoId) excludeFocusQuestId = Selected(game, AutoId)?.Data.Id;
            var result = new Dictionary<Item, int>();
            foreach (var quest in Available(game))
            {
                if (quest.State == QuestState.Completed || quest.State == QuestState.Claimed) continue;
                bool isFocused = !string.IsNullOrEmpty(excludeFocusQuestId)
                    && string.Equals(quest.Data.Id, excludeFocusQuestId, StringComparison.OrdinalIgnoreCase);
                var focusedTask = isFocused ? CurrentTask(CurrentStep(quest)) : null;

                foreach (var step in quest.ActiveSteps)
                {
                    if (step.State == QuestStepState.Complete) continue;
                    foreach (var task in step.ActiveTasks)
                    {
                        if (task.State == QuestStepState.Complete) continue;
                        if (!ReferenceEquals(task, focusedTask) && !task.CostsMet && task.Costs is { } costs && costs.Items != null)
                        {
                            foreach (var group in costs.Items.GroupBy(cost => cost.Item))
                            {
                                if (group.Key == null) continue;
                                long qty = group.Sum(cost => (long)Math.Max(0, cost.Quantity));
                                if (qty <= 0) continue;
                                result[group.Key] = (int)Math.Min(int.MaxValue, (long)result.GetValueOrDefault(group.Key) + qty);
                                reportOwner?.Invoke(quest, group.Key, (int)Math.Min(int.MaxValue, qty));
                            }
                        }

                        if (!task.ConditionGoalsConfirmed && task.ConditionGoals is { } conditions && conditions.Conditions != null)
                        {
                            foreach (var cond in conditions.Conditions)
                            {
                                if (cond == null) continue;
                                (Item? item, int qty) req = cond switch
                                {
                                    ItemOwnedCondition owned when owned.Item != null => (owned.Item, Math.Max(1, owned.Quantity)),
                                    ItemEquippedCondition eq when eq.Item != null => (eq.Item, 1),
                                    ToolbeltItemEquippedCondition tb when tb.Item != null => (tb.Item, 1),
                                    _ => (null, 0)
                                };
                                if (req.item != null && req.qty > 0)
                                {
                                    result[req.item] = (int)Math.Min(int.MaxValue, (long)result.GetValueOrDefault(req.item) + req.qty);
                                    reportOwner?.Invoke(quest, req.item, req.qty);
                                }
                            }
                        }
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// moves the Journal quest on by one native step when the game allows it: claims finished rewards,
        /// starts an unlocked quest, confirms met condition goals, or submits the turn-in once every item and currency is
        /// spendable (never a locked stack, nothing below the kept GP balance). Dialogue is left to the player.
        /// Returns a log line for what was done, or null.
        /// </summary>
        internal static string? TryAdvance(AutoContext ctx, ActiveQuest quest)
        {
            var journal = ctx.Game.Entities.GetAllObjects().OfType<QuestsEntity>().FirstOrDefault()?.Quests;
            if (journal == null) return null;
            string name = quest.DisplayName?.Text ?? quest.Data.Id;
            switch (quest.State)
            {
                case QuestState.Completed:
                    return journal.ClaimRewards(quest) ? $"Quest rewards claimed: {name}" : null;
                case QuestState.Unstarted when quest.IsUnlocked:
                    quest.Start();
                    return quest.State != QuestState.Unstarted ? $"Quest started: {name}" : null;
                case QuestState.InProgress:
                    break;
                default:
                    return null;
            }
            var task = CurrentTask(CurrentStep(quest));
            if (task == null) return null;
            if (task.ConditionGoals is { } conditions && conditions.AreMet && !task.ConditionGoalsConfirmed)
            {
                task.ConfirmConditionGoals();
                return $"Quest objective confirmed: {name}";
            }
            if (task.Costs is not { } costs || task.CostsMet || !TurnInReady(ctx, costs)) return null;
            using var turnInBudget = AutomationBudget.Enter("MelvorBase:Quests", progression: true);
            return journal.ExecuteTaskCosts(task) ? $"Quest turn-in submitted: {name}" : null;
        }

        /// <summary>Every cost of a turn-in can be paid from spendable stock (unlocked stacks, GP above the kept balance).</summary>
        internal static bool TurnInReady(AutoContext ctx, GamesByMalcs.Melvor2.Data.Recipes.RecipeIngredients costs)
        {
            foreach (var group in costs.Items.GroupBy(cost => cost.Item))
            {
                long required = group.Sum(entry => (long)entry.Quantity);
                if (ctx.IsBankItemLocked(group.Key) || ctx.GetUsableItemCount(group.Key) < required) return false;
            }
            foreach (var group in costs.Currencies.GroupBy(cost => cost.Currency))
            {
                long required = group.Sum(entry => entry.Quantity);
                long available = group.Key.LocalId == "GoldPieces"
                    ? AutomationBudget.AvailableAfterReserve(ctx.GetCurrencyCount(group.Key), AutomationConfigStore.Settings.ProtectedGold)
                    : ctx.GetCurrencyCount(group.Key);
                if (available < required) return false;
            }
            return true;
        }

        internal static QuestPreview Preview(AutoContext ctx, ActiveQuest quest)
        {
            string name = quest.DisplayName?.Text ?? quest.Data.Id;
            if (quest.State == QuestState.Unstarted) return new(name, "", "", "", "Start the quest in the Journal.");
            if (quest.State == QuestState.Completed) return new(name, "", "", "", "Claim the rewards in the Journal.");
            var step = CurrentStep(quest);
            if (step == null) return new(name, "", "", "", "Check the Journal for the current step.");

            var heading = $"{name} · Step {quest.CompletedSteps + 1}/{quest.ActiveSteps.Count}";
            string objective = Plain(step.Description?.Text);
            var task = CurrentTask(step);
            if (task == null)
                return new(heading, objective, "", "", step.Dialogue.Count > 0
                    ? "Continue the dialogue in the Journal." : "Check the Journal for the next objective.");

            var requirements = task.ActiveGoals.Where(goal => !goal.IsComplete)
                .Select(DescribeGoal).Where(text => text.Length > 0).ToList();
            if (task.ConditionGoals is { } conditions && !conditions.AreMet)
                requirements.AddRange(conditions.Conditions.Where(condition => !condition.IsMet)
                    .Select(condition => Plain(condition.GetGoalDescription(centered: false, coloured: false))).Where(text => text.Length > 0));

            var suppliers = new List<string>();
            bool otherRequirements = requirements.Count > 0;
            string journal = requirements.Count == 0 ? "Check the Journal to continue." : "Complete the current objective.";
            var settings = AutomationConfigStore.Settings;
            var activeHelpers = settings.PrepareQuestTurnIns && (AutomationConfigStore.AutomationRunning || settings.PreviewOnly)
                ? ctx.Cache.CachedFocusOverrides
                    .Where(pair => string.Equals(pair.Value.ForSkillName, name, StringComparison.Ordinal))
                    .Select(pair => (SkillId: pair.Key, Request: pair.Value))
                    .ToArray()
                : Array.Empty<(string SkillId, FocusSupplyRequest Request)>();

            if (task.Costs is { } costs && !task.CostsMet)
            {
                bool ready = true;
                foreach (var group in costs.Items.GroupBy(cost => cost.Item))
                {
                    long required = group.Sum(entry => (long)entry.Quantity);
                    int banked = ctx.GetItemCount(group.Key);
                    string item = group.Key.DisplayName?.Singular ?? group.Key.LocalId;
                    bool locked = ctx.IsBankItemLocked(group.Key);
                    requirements.Add($"{item} · {Math.Min(banked, required):N0}/{required:N0}" + (locked ? " · Bank lock" : ""));
                    ready &= banked >= required && !locked;
                    if (ctx.GetUsableItemCount(group.Key) >= required && !locked) continue;

                    if (locked)
                    {
                        suppliers.Add($"{item} · Unlock its bank stack to automate preparation");
                        continue;
                    }
                    var candidates = SupplierNames(ctx, group.Key);
                    suppliers.Add($"{item} · {(candidates.Length > 0 ? string.Join(", ", candidates) : "No enabled supplier found")}");
                }
                foreach (var group in costs.Currencies.GroupBy(cost => cost.Currency))
                {
                    long required = group.Sum(entry => entry.Quantity);
                    long balance = ctx.GetCurrencyCount(group.Key);
                    requirements.Add($"{group.Key.DisplayName?.Text ?? group.Key.LocalId} · {Math.Min(balance, required):N0}/{required:N0}");
                    ready &= balance >= required;
                }

                journal = !ready ? "Submit the listed items and currency in the Journal when ready."
                    : otherRequirements ? "Turn-in supplies are ready. Check the other requirements in the Journal."
                    : settings.SubmitQuestTurnIns ? "Items and currency are ready. Submitting them automatically."
                    : "Items and currency are ready. Submit them in the Journal.";
            }

            if (activeHelpers.Length > 0)
            {
                var label = settings.PreviewOnly ? "Planned" : "Active";
                var helperNames = activeHelpers
                    .OrderByDescending(h => h.Request.Ready)
                    .Select(h => SupplierName(ctx, h.SkillId) + (h.Request.Ready ? "" : " (waiting)"))
                    .Distinct(StringComparer.CurrentCultureIgnoreCase);
                suppliers.Insert(0, $"{label} · {string.Join(", ", helperNames)}");
            }
            return new(heading, objective, string.Join("\n", requirements), string.Join("\n", suppliers), journal);
        }

        private static string[] SupplierNames(AutoContext ctx, Item item)
        {
            var candidates = new[] { item }.Concat(ctx.AutoOpenOpenables
                ? ctx.GetOpenableContainersFor(item) : Array.Empty<Item>());
            return candidates.SelectMany(candidate => ctx.Cache.ProducersByItem.TryGetValue(candidate, out var sources)
                    ? sources : Enumerable.Empty<SupplySourceEntry>())
                .Where(source => !CombatFocusAutomation.CombatIdsSet.Contains(source.SkillEntityId)
                    && AutomationConfigStore.CanHelpQuest(source.SkillEntityId)
                    && (AutomationConfigStore.CanHelp(source.SkillEntityId) || AutomationConfigStore.Settings.PrepareQuestTurnIns)
                    && ctx.Cache.SkillById.TryGetValue(source.SkillEntityId, out var entity)
                    && ctx.IsEntityUnlocked(entity) && FocusSupplyPlanner.IsSourceUnlockedAndSafe(ctx, source))
                .OrderByDescending(source => source.Weight)
                .Select(source => SupplierName(ctx, source.SkillEntityId))
                .Distinct(StringComparer.CurrentCultureIgnoreCase).Take(3).ToArray();
        }

        private static string SupplierName(AutoContext ctx, string id) =>
            ctx.Cache.SkillById.GetValueOrDefault(id)?.DisplayName?.Text ?? id.Split(':')[^1];

        private static string DescribeGoal(GamesByMalcs.Melvor2.Goals.IActiveGoal goal)
        {
            string text = Plain(goal.GetLocalDescription());
            if (text.Length > 0 && Regex.IsMatch(text, @"^[A-Za-z]+\s+\d[\d,]*\s*/\s*\d[\d,]*$"))
            {
                if (goal.GetType().GetProperty("DescriptionArgs")?.GetValue(goal) is System.Collections.IDictionary args)
                {
                    string? target = null;
                    foreach (string key in new[] { "ItemName", "RecipeName", "TreeName", "CategoryName", "SubcategoryName", "MonsterName", "EntityName" })
                    {
                        if (args.Contains(key) && args[key] != null)
                        {
                            string cleaned = Plain(args[key]?.ToString());
                            if (cleaned.Length > 0)
                            {
                                target = target == null ? cleaned : $"{target} {cleaned}";
                                if (key != "CategoryName") break;
                            }
                        }
                    }
                    if (!string.IsNullOrEmpty(target)) text = $"{text} {target}";
                }
            }
            return text;
        }

        private static string Plain(string? description)
        {
            if (string.IsNullOrWhiteSpace(description)) return "";
            string stripped = Regex.Replace(description, @"\[img(?:\s[^\]]*)?\].*?\[/img\]", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            stripped = Regex.Replace(stripped, @"res://\S+", " ", RegexOptions.IgnoreCase);
            stripped = Regex.Replace(stripped, @"\[/?[A-Za-z][^\]]*\]", "");
            stripped = Regex.Replace(stripped, @"[ \t]{2,}", " ");
            return string.Join("\n", stripped.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0));
        }
    }
}
