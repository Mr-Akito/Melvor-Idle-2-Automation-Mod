#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Shop;
using GamesByMalcs.Melvor2.Entities.Quests;

namespace Melvor2MultiSkillMod.Automation
{
    internal sealed record FocusNote(Item? Item, GameEntity? Skill, string Text)
    {
        internal Texture2D? Icon => Item?.Icon ?? Skill?.Icon as Texture2D;
    }

    // Retain native data references rather than loading textures in the automation pass.
    // Icon getters run only when the HUD presents the current plan.
    internal sealed record FocusPlanData(string Focus, string Mode, GameEntity? FocusEntity,
        string Target, ShopPurchase? Purchase, ActiveMasteryGuildTask? Task, GameEntity? TargetEntity,
        IReadOnlyDictionary<Item, int> Needs, long Gold,
        string Next, GameEntity? NextEntity, IReadOnlyList<FocusNote> Notes)
    {
        internal bool HasTarget => Target.Length > 0;
        internal Texture2D? FocusIcon => FocusEntity?.Icon as Texture2D;
        internal Texture2D? TargetIcon => Purchase?.Icon ?? Task?.Task.Media ?? TargetEntity?.Icon as Texture2D;
        internal Texture2D? NextIcon => NextEntity?.Icon as Texture2D;
        internal static FocusPlanData Create(AutoContext ctx, ActiveQuest? quest, string? focusId, string shopName,
            Dictionary<string, FocusSupplyRequest> assignments, string? next)
        {
            var c = ctx.Cache;
            var skill = focusId == null ? null : c.SkillById.GetValueOrDefault(focusId);
            var purchase = shopName.Length == 0 || c.CachedFocusShopTargetId == null ? null
                : c.SkillShopUpgrades.FirstOrDefault(p => p.Purchase.Id == c.CachedFocusShopTargetId).Purchase;
            var focus = quest?.DisplayName?.Text ?? skill?.DisplayName?.Text ?? skill?.LocalId
                ?? (shopName.Length > 0 ? "No skill focused · planning shop upgrades" : "No skill focused");
            var mode = quest != null ? "Quest" : c.CurrentFocusWork?.ToString() ?? (purchase != null ? "Upgrades" : "Independent");
            var task = c.SelectedFocusTask;
            var target = quest != null ? QuestFocus.CurrentTask(QuestFocus.CurrentStep(quest))?.Id ?? quest.Data.Id
                : purchase != null ? shopName : task != null ? FocusSupplyPlanner.TaskObjective(task)
                : skill == null ? shopName : mode == "Upgrades" ? "Skill upgrades" : "Train " + (skill.DisplayName?.Text ?? skill.LocalId);
            if (quest != null)
                target = quest.DisplayName?.Text ?? quest.Data.Id;
            var needs = new Dictionary<Item, int>();
            foreach (var pair in quest != null ? c.ActiveQuestItems : c.ReservedFocusItems) needs[pair.Key] = pair.Value;
            foreach (var pair in assignments)
            {
                var work = pair.Value;
                if (work.IsUpkeep || work.Objective == "Completion Log" || work.IsQuestWork != (quest != null)
                    || work.TargetItem == null || work.TargetQuantity <= 0) continue;
                needs[work.TargetItem] = Math.Max(needs.GetValueOrDefault(work.TargetItem), work.TargetQuantity);
            }
            if (quest == null)
                foreach (var pair in c.FocusOwnTargets) needs[pair.Key] = Math.Max(needs.GetValueOrDefault(pair.Key), pair.Value);
            var notes = c.RareNoteItems.Take(2).Select(pair => new FocusNote(pair.Key, null, pair.Value)).ToList();
            if (c.GatedUnlock is { } gate && !string.IsNullOrEmpty(c.GatedUnlockNote))
            {
                foreach (var (item, amount) in gate.Items.Take(2))
                    notes.Add(new FocusNote(item, null, $"Unlock {gate.Name}: {Math.Min(ctx.GetUsableItemCount(item), amount):N0}/{amount:N0} {item.DisplayName?.Singular ?? item.LocalId}"));
                foreach (var name in gate.Quests.Take(2))
                    notes.Add(new FocusNote(null, c.SkillById.GetValueOrDefault("MelvorBase:Quests"), $"Unlock {gate.Name}: quest {name}"));
            }
            var focusEntity = quest != null ? c.SkillById.GetValueOrDefault("MelvorBase:Quests") : skill;
            return new(focus, mode, focusEntity,
                target, purchase, task, focusEntity, needs,
                quest != null ? c.ActiveQuestGold : purchase == null ? 0 : AutomationBudget.GoldCost(purchase.Costs.Currencies),
                next ?? "", skill, notes);
        }
    }
}
