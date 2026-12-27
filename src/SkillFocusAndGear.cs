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
    internal enum SupplySourceKind
    {
        Woodcutting = 0,
        Mining = 1,
        Fishing = 2,
        Hunting = 3,
        Thieving = 4,
        Farming = 5,
        GrainMill = 6,
        Cooking = 7,
        Firemaking = 8,
        Smithing = 9,
        Fletching = 10,
        Crafting = 11,
        Runecrafting = 12,
        Herblore = 13,
        Beastcrafting = 14,
        CombatEnemy = 15,
        CombatDungeon = 16,
        Agility = 17
    }

    /// <summary>The recipe a Best XP / Most profit skill and its helpers both work toward.</summary>
    internal sealed record HelperJob(string Key, Item Item, long Start, int Batch, DateTime StartedUtc, FocusSupplyRequest Request);

    internal sealed record BestRecipeGoal(IActiveCraftingRecipe Recipe, bool Profit, double Rate, string Name);

    /// <summary>a focused skill's upgrade that cannot be worked on yet; Blocker says why for each material.</summary>
    internal sealed record BlockedFocusUpgrade(string Id, string Name, string SkillName, long Gold,
        IReadOnlyList<(Item Item, int Quantity, string Blocker)> Items);

    internal sealed class SupplySourceEntry
    {
        public string SkillEntityId { get; init; } = string.Empty;
        public SupplySourceKind Kind { get; init; }
        public object Payload { get; init; } = null!;
        public double Weight { get; init; }
        /// <summary>The item this entry was indexed for.</summary>
        public Item? Output { get; init; }
        /// <summary>Expected units per action: for crafts the live product quantity (bonuses included), otherwise <see cref="Weight"/>.</summary>
        internal double LiveWeight
        {
            get
            {
                if (Output == null || Payload is not IActiveCraftingRecipe recipe) return Weight;
                double units = SkillAutomationHandlers.CraftUnits(recipe, Output);
                return units > 0 ? units : Weight;
            }
        }
        public double Chance { get; init; } = 1.0;
        public RecipeIngredients? Ingredients { get; init; }
    }

    internal sealed record FocusSupplyRequest
    {
        public string ForSkillName { get; init; } = string.Empty;
        public string? ForSkillId { get; init; }
        public Item? TargetItem { get; init; }
        public Currency? TargetCurrency { get; init; }
        public int TargetQuantity { get; init; }
        public string? PreferredRecipeId { get; init; }
        public bool IsDirectIngredient { get; init; }
        public int TrainBestXpForLevel { get; init; }
        public HuntingAnimal? TargetHuntingAnimal { get; init; }
        public Enemy? TargetEnemy { get; init; }
        public CombatStyle? RequiredCombatStyle { get; init; }
        public AttackStance? RequiredAttackStance { get; init; }
        internal CombatGoalSpec? QuestCombatGoal { get; init; }
        public string Objective { get; init; } = "";
        public string ActionName { get; init; } = "";
        public string NextHelperJob { get; init; } = "";
        /// <summary>The batch this job must produce, and how much the helper has produced for it (-1 = not tracked).</summary>
        public int Batch { get; init; }
        public long Delivered { get; init; } = -1;
        /// <summary>Per-craft input multiplier used by queue batching (e.g. Coal x2 for Steel/Mithril Bars).</summary>
        public int BatchMultiplier { get; init; } = 1;
        public SupplySourceEntry? Source { get; init; }
        public bool Ready { get; init; } = true;
        // A blocked craft is demand, not an executable worker assignment. Quests keep their explicit workflow.
        internal bool IsBlockedCraft => !Ready && !IsQuestWork && Source?.Payload is IActiveCraftingRecipe;
        public Item? ContainerOutput { get; init; }
        public int ContainerOutputQuantity { get; init; }
        public bool OpenAsBatch { get; init; }
        public SupplySourceEntry? BufferFor { get; init; }

        public string Requirements => TargetItem != null
            ? $"{TargetQuantity:N0} {TargetItem.DisplayName?.Singular ?? TargetItem.LocalId}"
            : TargetCurrency != null ? $"{TargetQuantity:N0} {TargetCurrency.LocalId}"
            : TargetEnemy != null ? "defeat " + (TargetEnemy.DisplayName?.Text ?? TargetEnemy.LocalId)
            : TargetHuntingAnimal != null ? "hunt " + (TargetHuntingAnimal.DisplayName?.Text ?? TargetHuntingAnimal.LocalId)
            : TrainBestXpForLevel > 0 ? $"level {TrainBestXpForLevel}" : "the assigned objective";

        /// <summary>A gear upgrade for the combat skill with Gear selected; it takes its helper ahead of focus work.</summary>
        public bool GearPriority { get; init; }
        /// <summary>The final gear upgrade this job supplies, distinct from a consumed intermediate.</summary>
        public Item? GearProjectItem { get; init; }
        /// <summary>Priority class the helper pulled this request at (0 gear, 1 focus, 2 upkeep, 3 practice; 9 = not pulled).</summary>
        public int PullClass { get; init; } = 9;
        public bool IsQuestWork => Objective is "Quest step" or "Quest turn-in" or "Quest gear";
        public bool IsUpkeep => Objective is "Enclosure startup" or "Enclosure repairs" or "Starter feed" or "Feed buffer" or "Ranch upgrade" or "Ranch treats" or "Farming Mastery task"
            || Objective.StartsWith("Seeds for ", StringComparison.Ordinal);

        public string Describe(AutoContext ctx)
        {
            string detail = string.Join(" · ", new[] { Objective, ActionName }.Where(text => text.Length > 0));
            if (Objective == "Completion Log" && Source is { } source)
                detail += " · ~" + FocusProgress.Estimate(FocusSupplyPlanner.SourceUnitMs(source)) + " expected";
            string progress = TargetItem != null
                ? Batch > 0 && Delivered >= 0
                    ? $"produced {Delivered:N0}/{Batch:N0}"
                    : $"{Math.Min(TargetQuantity, ctx.GetUsableItemCount(TargetItem)):N0}/{TargetQuantity:N0} ready" : "";
            string work = Requirements;
            if (ContainerOutput is { } output)
            {
                work = $"{ContainerOutputQuantity:N0} {output.DisplayName?.Singular ?? output.LocalId} from {TargetItem?.DisplayName?.GetPluralText(2) ?? TargetItem?.LocalId}";
                progress = $"{Math.Min(ContainerOutputQuantity, ctx.GetUsableItemCount(output)):N0}/{ContainerOutputQuantity:N0} ready";
            }
            if (OpenAsBatch) work = $"Open {Requirements} together";
            else if (BufferFor != null) work = $"Gather up to {Requirements}";
            string text = string.Join(" · ", new[] { detail, work, progress }.Where(part => part.Length > 0));

            return NextHelperJob.Length > 0 ? $"{text} · Queued: {NextHelperJob}" : text;
        }

        public string DescribeBlocker(AutoContext ctx)
        {
            if (Ready) return "";
            if (Source?.Payload is GamesByMalcs.Melvor2.Entities.Hunting.ActiveHuntingAnimal animal
                && animal.CompatibleTraps.Count > 0)
            {
                string traps = string.Join(" or ", animal.CompatibleTraps
                    .Select(t => t.DisplayName?.Singular ?? t.LocalId).Distinct().Take(3));
                if (traps.Length > 0) return traps;
            }
            if (Source?.Ingredients == null) return "";
            var costs = Source.Payload is IActiveCraftingRecipe recipe
                ? SkillAutomationHandlers.GetCraftingItemCosts(recipe)
                : Source.Ingredients.Items.GroupBy(cost => cost.Item)
                    .Select(group => (Item: group.Key, Quantity: group.Sum(cost => cost.Quantity)));
            return ctx.DescribeMissing(costs, Source.Ingredients.Currencies);
        }
    }




}
