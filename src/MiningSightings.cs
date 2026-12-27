#nullable enable
using System;
using System.Linq;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Components.Toolbelt.Conditions;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Mining;

namespace Melvor2MultiSkillMod.Automation
{
    internal static class MiningSightings
    {
        internal const int RefillTarget = 24;
        internal const int RefillBelow = 8;

        internal static bool Enabled(MiningEntity mining)
        {
            var c = AutomationConfigStore.Controls(mining.Id);
            // Sightings Logs are non-potion consumables with their own switches, no longer tied to "Use potions".
            return c.AutoSightingsLogs && c.AutoLoadout;
        }

        internal static ToolbeltItemEquippedCondition? LogCondition(MiningRock rock) =>
            rock.Recipe.Requirements?.Conditions.OfType<ToolbeltItemEquippedCondition>()
                .FirstOrDefault(c => c.Item?.Capabilities.TryGet<ToolbeltCapability>(out var tb) == true
                    && tb.FitsInSlot?.LocalId == "MiningSightingsLog");

        internal static bool RoutineAllowed(MiningEntity mining, MiningRock rock, AutoContext? independentCtx = null)
        {
            if (!Enabled(mining) || LogCondition(rock) is not { } req) return true;
            var c = AutomationConfigStore.Controls(mining.Id);
            // mining a log rock on its own (independentCtx given) is low priority - only once Mining's upgrades and
            // Mastery tasks are finished. Task, Focus, quest and Completionist work is not gated here.
            if (independentCtx != null && !SkillGearManager.OtherConsumablesGateOpen(independentCtx, mining)) return false;
            return req.Item.LocalId switch
            {
                "StarfallSightingsLog" => c.MineFallenStars,
                "GoldenStarfallSightingsLog" => c.MineGoldenStars,
                "MeteoriteSightingsLog" => c.MineMeteorites,
                _ => false
            };
        }

        internal static int BankReserve(SkillControls c, Item item) => Math.Clamp(item.LocalId switch
        {
            "StarfallSightingsLog" => c.StarfallLogReserve,
            "GoldenStarfallSightingsLog" => c.GoldenLogReserve,
            "MeteoriteSightingsLog" => c.MeteoriteLogReserve,
            _ => 1
        }, 0, 1000000);

        private static int Spendable(AutoContext ctx, MiningEntity mining, Item item) =>
            Math.Max(0, ctx.GetSpendableItemCount(item) -
                Math.Max(0, BankReserve(AutomationConfigStore.Controls(mining.Id), item) - (ctx.KeepOneInBank ? 1 : 0)));

        // Relax only the one native toolbelt condition which we can actually satisfy. Conservative for OR groups.
        internal static bool CanSelect(AutoContext ctx, MiningEntity mining, MiningRock rock, out string reason, bool allowQuestHidden = false)
        {
            reason = "";
            var recipe = rock.Recipe;
            if (!Enabled(mining) || LogCondition(rock) is not { } req)
                return allowQuestHidden
                    ? SkillAutomationHandlers.CheckQuestRecipeUnlocked(recipe.Requirements, recipe.DisplayRequirements,
                        rock.Category.Requirements, rock.Category.DisplayRequirements)
                    : SkillAutomationHandlers.CheckRecipeUnlocked(recipe.Requirements, recipe.DisplayRequirements,
                        recipe.ShowInMilestones, rock.Category.Requirements, rock.Category.DisplayRequirements);

            if (!recipe.ShowInMilestones || !AutoContext.AreMet(recipe.DisplayRequirements)
                || !AutoContext.AreMet(rock.Category.Requirements) || !AutoContext.AreMet(rock.Category.DisplayRequirements)
                || recipe.Requirements.Conditions.Any(c => c != req && !c.IsMet))
            {
                reason = "Sightings rock requirements not met";
                return false;
            }
            if (mining.Toolbelt == null || mining.ToolbeltEquipping == null
                || !req.Item.Capabilities.TryGet<ToolbeltCapability>(out var cap)
                || !AutoContext.AreMet(cap.Requirements))
            {
                reason = "Sightings log requirements not met";
                return false;
            }
            var slot = mining.Toolbelt.Config.ToolbeltSlots.FirstOrDefault(s => s.FitsType == cap.FitsInSlot
                && AutoContext.AreMet(s.UnlockRequirements));
            if (slot == null || !mining.Toolbelt.TryGetActiveSlot(slot, out var active) || active == null)
            {
                reason = "Mining Sightings Log slot locked";
                return false;
            }
            int held = active.Equipped?.Item == req.Item ? Math.Max(0, active.Quantity) : 0;
            if (held >= Math.Max(1, req.Quantity)) return true;
            if ((long)held + Spendable(ctx, mining, req.Item) >= Math.Max(1, req.Quantity)
                && mining.Toolbelt.GetAvailableSlotsForItem(req.Item).Any(s => s.Slot == slot)) return true;
            reason = $"Need {req.Item.DisplayName?.Singular ?? req.Item.LocalId} (stock/reserve/lock)";
            return false;
        }

        // Called only after the committed previous action finishes, or while maintaining the exact same rock.
        internal static bool Prepare(AutoContext ctx, MiningEntity mining, MiningRock rock, bool allowQuestHidden = false)
        {
            if (!Enabled(mining)) return true;
            var belt = mining.Toolbelt;
            var equip = mining.ToolbeltEquipping;
            if (belt == null || equip == null) return false;
            var slot = belt.Config.ToolbeltSlots.FirstOrDefault(s => s.FitsType?.LocalId == "MiningSightingsLog");
            var req = LogCondition(rock);
            if (slot == null || !belt.TryGetActiveSlot(slot, out var active) || active == null)
                return req == null;
            if (req == null)
            {
                // Logs consume on mining triggers; do not carry them into ordinary helper work.
                if (active.Equipped != null && !ctx.ReadOnly) equip.UnequipSlot(slot);
                return active.Equipped == null;
            }
            if (!CanSelect(ctx, mining, rock, out _, allowQuestHidden) || ctx.ReadOnly) return false;
            int held = active.Equipped?.Item == req.Item ? Math.Max(0, active.Quantity) : 0;
            if (held < RefillBelow || held < req.Quantity)
            {
                int amount = Math.Min(Spendable(ctx, mining, req.Item), Math.Max(0, Math.Max(RefillTarget, req.Quantity) - held));
                if (amount > 0) equip.EquipItem(req.Item, amount, slot);
            }
            return active.Equipped?.Item == req.Item && active.Quantity >= Math.Max(1, req.Quantity)
                && AutoContext.AreMet(rock.Recipe.Requirements);
        }

        internal static string Describe(AutoContext ctx, MiningEntity mining, MiningRock rock, string label)
        {
            if (!Enabled(mining) || LogCondition(rock) is not { } req) return label;
            var slot = mining.Toolbelt.Config.ToolbeltSlots.FirstOrDefault(s => s.FitsType?.LocalId == "MiningSightingsLog");
            int held = slot != null && mining.Toolbelt.TryGetActiveSlot(slot, out var active)
                && active?.Equipped?.Item == req.Item ? Math.Max(0, active.Quantity) : 0;
            return $"{label} · log {held} (+{Spendable(ctx, mining, req.Item)} bank)";
        }
    }
}