#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Data.Recipes;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Entities.Quests;
using GamesByMalcs.Melvor2.Goals;
using GamesByMalcs.Melvor2.Components.Actions;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>Detailed, read-only report built only when the player copies diagnostics.</summary>
    internal static class AutomationDiagnostics
    {
        internal static string DescribeReservations(StaticGameCache cache)
        {
            var s = AutomationConfigStore.Settings;
            var ctx = new AutoContext(cache, s.AutoPrepare, s.AutoEatEnabled, s.KeepOneInBank, s.AutoOpenOpenables,
                cache.CachedFocusUpgradeReserve, readOnly: true);
            using var diagnosticScope = AutomationBudget.Enter("MelvorBase:Diagnostics", cache.CachedFocusUpgradeReserve);
            var lines = new List<string> { "RESERVATION INSPECTOR (current plan; locked stock is not spendable)" };
            string ItemName(Item? item) => item?.DisplayName?.Singular ?? item?.LocalId ?? item?.Id ?? "(unknown)";
            var items = new Dictionary<Item, List<(string Owner, int Quantity, string Release)>>();
            void Add(Item item, int quantity, string owner, string release)
            {
                if (quantity <= 0) return;
                if (!items.TryGetValue(item, out var owners)) items[item] = owners = new();
                owners.Add((owner, quantity, release));
            }
            string SkillName(string? id) => id == null ? "none" : cache.SkillById?.GetValueOrDefault(id)?.DisplayName?.Text ?? id;
            foreach (var (item, qty) in cache.ReservedFocusItems)
                Add(item, qty, "Focus: " + (cache.CachedFocusShopTargetName is { Length: > 0 } name ? name : SkillName(s.FocusSkillId)), "goal completed or changed");
            foreach (var (item, qty) in cache.ReservedRecipeItems ?? new())
                Add(item, qty, "Recipe: " + SkillName(cache.ActiveRecipeOwnerId), "recipe/goal changed; owning action may spend");
            foreach (var (item, qty) in cache.RanchHeldItems)
                Add(item, qty, "Ranching: " + cache.RanchHeldReasons.GetValueOrDefault(item, cache.RanchInvestmentName), "investment completed or hold disabled");
            foreach (var (item, qty) in cache.ActiveQuestItems)
                Add(item, qty, "Selected quest: " + (QuestFocus.Selected(cache.Game, s.FocusQuestId)?.DisplayName?.Text ?? s.FocusQuestId), "turn-in completed or quest changed");
            var questOwners = new Dictionary<Item, long>();
            QuestFocus.CollectRequiredItemsWithOwners(cache.Game, s.FocusQuestId, (quest, item, qty) =>
            {
                int heldHere = (int)Math.Min(qty, Math.Max(0L, cache.QuestReservedItems.GetValueOrDefault(item) - questOwners.GetValueOrDefault(item)));
                Add(item, heldHere, "Quest: " + (quest.DisplayName?.Text ?? quest.Data.Id), "turn-in submitted or condition confirmed");
                questOwners[item] = questOwners.GetValueOrDefault(item) + heldHere;
            });
            foreach (var (item, qty) in cache.QuestReservedItems)
                if (qty > questOwners.GetValueOrDefault(item))
                    Add(item, (int)(qty - questOwners.GetValueOrDefault(item)), "Unlocked quest pool", "quest progress");
            var upcomingOwners = cache.UpcomingItemOwners;
            foreach (var (item, qty) in cache.ReservedUpcomingItems ?? new())
            {
                long explained = 0;
                if (upcomingOwners.TryGetValue(item, out var owners))
                    foreach (var (owner, count) in owners) { Add(item, count, "Upcoming: " + owner, "project becomes active or is completed"); explained += count; }
                if (qty > explained) Add(item, (int)(qty - explained), "Upcoming upgrade pool", "when promoted/completed");
            }
            var gearExplained = new Dictionary<Item, long>();
            foreach (var project in cache.GearProjectOrder)
                if (cache.ReservedGearInputsByProject.TryGetValue(project, out var reserved))
                    foreach (var (item, qty) in reserved)
                    {
                        Add(item, qty, "Combat gear: " + ItemName(project), "gear owned/equipped or gear planning stopped");
                        gearExplained[item] = gearExplained.GetValueOrDefault(item) + qty;
                    }
            foreach (var (item, qty) in cache.ReservedGearInputs)
                if (qty > gearExplained.GetValueOrDefault(item))
                    Add(item, (int)(qty - gearExplained.GetValueOrDefault(item)), "Combat gear (additional input)", "request fulfilled");
            var displayed = ReservationPlan.Items(cache, s.CombatBestGear).ToDictionary(row => row.Item);
            foreach (var entry in displayed.Values)
                if (!items.ContainsKey(entry.Item)) items[entry.Item] = new();
            foreach (var (item, owners) in items.OrderBy(p => displayed.GetValueOrDefault(p.Key)?.SortGroup ?? 9).ThenBy(p => ItemName(p.Key)))
            {
                int bank = ctx.GetItemCount(item);
                bool locked = ctx.IsBankItemLocked(item);
                bool allowLastCopy = displayed.GetValueOrDefault(item)?.AllowLastCopy == true;
                long usable = locked ? 0 : (allowLastCopy ? bank : (s.KeepOneInBank ? Math.Max(0, bank - 1) : bank));
                long held = owners.Sum(o => (long)o.Quantity);
                int displayedTarget = displayed.GetValueOrDefault(item)?.Quantity ?? (int)Math.Min(int.MaxValue, held);
                int planTarget = displayed.GetValueOrDefault(item)?.PlannedTarget ?? 0;
                var workers = cache.CachedFocusOverrides?.Where(p => p.Value.TargetItem == item || p.Value.ContainerOutput == item)
                    .Select(p => SkillName(p.Key) + (p.Value.Ready ? " (ready)" : " (waiting)")).Distinct().ToList() ?? new List<string>();
                if (cache.FocusOwnTargets.ContainsKey(item) && !string.IsNullOrEmpty(cache.FocusOwnSkillId)
                    && usable < displayedTarget)
                    workers.Add($"{SkillName(cache.FocusOwnSkillId)} (focus craft)");
                lines.Add($"{ItemName(item)}: bank={bank:N0}; usable={usable:N0}; {(locked ? "LOCKED; " : "")}keep-one={(s.KeepOneInBank ? 1 : 0)}; owner holds={held:N0}; planned stock target={planTarget:N0}; displayed need={displayedTarget:N0}; ordinary spendable={ctx.GetSpendableItemCount(item):N0}");
                foreach (var owner in owners) lines.Add($"  {owner.Owner}: {owner.Quantity:N0} — releases when {owner.Release}");
                if (usable < displayedTarget || locked)
                    lines.Add("  Supply: " + (workers.Count > 0 ? string.Join(", ", workers)
                        : cache.ShopBlockedItems.TryGetValue(item, out var shopBlk) ? shopBlk.Reason
                        : "No worker assigned; see helper/goal blockers."));
            }
            long wallet = cache.GoldCurrency == null ? 0 : ctx.GetCurrencyCount(cache.GoldCurrency);
            lines.Add($"GP: wallet={wallet:N0}, protected floor={s.ProtectedGold:N0}, allow needed shop GP={s.AllowReservedGoldForNeededItems}, bank storage={cache.BankSpaceGoldNeeded:N0}, quest={cache.ActiveQuestGold:N0}, Ranch={cache.RanchHeldGold:N0}, Focus={Math.Max(0, cache.CachedFocusUpgradeReserve-cache.ActiveQuestGold):N0}");
            long priorGold = AutomationBudget.AddReserve(AutomationBudget.AddReserve(cache.BankSpaceGoldNeeded, cache.ActiveQuestGold),
                AutomationBudget.AddReserve(cache.RanchHeldGold, Math.Max(0, cache.CachedFocusUpgradeReserve-cache.ActiveQuestGold)));
            lines.Add("  GP prioritization: Bank, Quest, mandatory Ranch/Focus, optional upgrades; ordinary spending observes the configured floor.");
            foreach (var (name, qty) in cache.UpcomingUpgradeGold)
            {
                lines.Add($"  Upcoming upgrade {name}: {qty:N0} GP; earlier holds {priorGold:N0}; allocated {Math.Min(qty, AutomationBudget.AvailableAfterReserve(wallet, priorGold)):N0} GP; releases when purchased/cancelled");
                priorGold = AutomationBudget.AddReserve(priorGold, qty);
            }
            foreach (var project in cache.GearProjectOrder)
            {
                long qty = cache.GearProjectGold.GetValueOrDefault(project);
                lines.Add($"  Gear {ItemName(project)}: {qty:N0} GP; earlier holds {priorGold:N0}; allocated {Math.Min(qty, AutomationBudget.AvailableAfterReserve(wallet, priorGold)):N0} GP; releases when completed/cancelled");
                priorGold = AutomationBudget.AddReserve(priorGold, qty);
            }
            if (s.CombatBestGear && cache.GearProjectGold.Count == 0)
                lines.Add("  No pending GP-cost gear projects in current plan. " + (cache.LastGearPlanLog ?? ""));
            foreach (var blocked in cache.BlockedFocusUpgrades)
            {
                lines.Add($"NOT MAKEABLE YET (bank stock held, gold not held): {blocked.Name} ({blocked.SkillName} upgrade), {blocked.Gold:N0} GP");
                foreach (var (item, quantity, blocker) in blocked.Items)
                    lines.Add($"  {ItemName(item)}: {ctx.GetUsableItemCount(item):N0}/{quantity:N0}{(blocker.Length > 0 ? " — " + blocker : "")}");
            }
            if (cache.DependencyQueue.Count > 0)
            {
                lines.Add("DEPENDENCY QUEUE (traceable consumer -> producer lifecycle)");
                foreach (var entry in cache.DependencyQueue)
                {
                    string deps = entry.Dependencies.Count == 0
                        ? "none"
                        : string.Join(", ", entry.Dependencies.Select(d => $"{ItemName(d.Item)} {d.HaveQuantity:N0}/{d.RequiredQuantity:N0}"));
                    string blocker = string.IsNullOrEmpty(entry.BlockerReason) ? "" : $"; blocker={entry.BlockerReason}";
                    lines.Add($"  [{entry.State}] C{entry.PriorityClass} {ItemName(entry.OutputItem)} ({entry.HaveQuantity:N0}/{entry.TargetQuantity:N0}) -> {entry.ProducerSkillId.Replace("MelvorBase:", "")} ({entry.ProducerActionName}) | consumer={entry.ConsumerName} ({entry.Objective}); deps=[{deps}]{blocker}");
                }
            }
            return string.Join("\n", lines);
        }

        private static AutoContext DiagnosticContext(StaticGameCache cache)
        {
            var s = AutomationConfigStore.Settings;
            return new AutoContext(cache, s.AutoPrepare, s.AutoEatEnabled, s.KeepOneInBank,
                s.AutoOpenOpenables, cache.CachedFocusUpgradeReserve, readOnly: true);
        }

        internal static string DescribeQuest(StaticGameCache cache)
        {
            var s = AutomationConfigStore.Settings;
            var ctx = DiagnosticContext(cache);
            var lines = new List<string> { "QUEST PROGRESS VS STOCK" };
            var quest = QuestFocus.Selected(cache.Game, s.FocusQuestId);
            lines.Add($"Journal focus: {(s.FocusQuestId == QuestFocus.AutoId ? "Auto" : s.FocusQuestId ?? "None")}; current={quest?.DisplayName?.Text ?? "none"}; prepare={s.PrepareQuestTurnIns}; submit/claim={s.SubmitQuestTurnIns}");
            if (quest == null) return string.Join("\n", lines);
            var task = QuestFocus.CurrentTask(QuestFocus.CurrentStep(quest));
            lines.Add($"State: {quest.State}; completed steps={quest.CompletedSteps}/{quest.ActiveSteps.Count}; task={task?.Id ?? "none (dialogue or rewards)"}");
            if (task == null) return string.Join("\n", lines);
            foreach (var goal in task.ActiveGoals)
            {
                if (goal is ActiveGainItemGoal gain && gain.Goal?.Item is { } item)
                {
                    int remaining = (int)Math.Clamp(Math.Ceiling(gain.MaxProgress - gain.CurrentProgress), 0, int.MaxValue);
                    int usable = ctx.GetUsableItemCount(item);
                    int target = FocusSupplyPlanner.QuestGainStockTarget(usable, remaining);
                    lines.Add($"{item.DisplayName?.Singular ?? item.LocalId}: acquisitions={gain.CurrentProgress:N0}/{gain.MaxProgress:N0}; remaining new={remaining:N0}; bank={ctx.GetItemCount(item):N0}; usable={usable:N0}; acquisition stock target={target:N0}; selected quest hold={cache.ActiveQuestItems.GetValueOrDefault(item):N0}; other quest hold={cache.QuestReservedItems.GetValueOrDefault(item):N0}; locked={ctx.IsBankItemLocked(item)}");
                    foreach (var (worker, req) in cache.CachedFocusOverrides.Where(pair => pair.Value.TargetItem == item || pair.Value.ContainerOutput == item))
                        lines.Add($"  {worker}: target={req.TargetQuantity:N0}; {req.Objective}; ready={req.Ready}");
                }
                else lines.Add($"Objective {goal.GetType().Name}: native progress={goal.CurrentProgress:N0}/{goal.MaxProgress:N0}; complete={goal.IsComplete}");
            }
            if (task.Costs is { } costs)
            {
                lines.Add("Turn-in: " + (task.CostsMet ? "already paid" : QuestFocus.TurnInReady(ctx, costs) ? "ready" : "waiting"));
                foreach (var group in costs.Items.GroupBy(cost => cost.Item))
                    lines.Add($"  {group.Key.DisplayName?.Singular ?? group.Key.LocalId}: actual cost={group.Sum(cost => (long)cost.Quantity):N0}; bank={ctx.GetItemCount(group.Key):N0}; usable={ctx.GetUsableItemCount(group.Key):N0}; locked={ctx.IsBankItemLocked(group.Key)}");
                foreach (var group in costs.Currencies.GroupBy(cost => cost.Currency))
                    lines.Add($"  {group.Key.LocalId}: actual cost={group.Sum(cost => cost.Quantity):N0}; balance={ctx.GetCurrencyCount(group.Key):N0}");
            }
            return string.Join("\n", lines);
        }

        internal static string DescribeStances(StaticGameCache cache)
        {
            var s = AutomationConfigStore.Settings;
            var ctx = DiagnosticContext(cache);
            string local = s.CombatTrainingSkillId?.Split(':')[^1] ?? "";
            var lines = new List<string> { "COMBAT STANCE AVAILABILITY", "Primary: " + (local.Length == 0 ? "none" : local) };
            var allowed = CombatFocusAutomation.AllowedStanceIds(local);
            foreach (var stance in CombatFocusAutomation.TrainingStances(cache, local))
            {
                var availability = CombatFocusAutomation.Availability(ctx, stance);
                lines.Add($"{CombatFocusAutomation.DescribeStance(stance)}; {(allowed.Contains(stance.Id) ? "selected" : allowed.Count == 0 ? "auto policy" : "not selected")}; {availability.Badge}: {availability.Reason}");
            }
            // why the training skill's Mastery tasks were skipped at the last combat decision.
            if (cache.CombatTaskBlockers.Count > 0)
            {
                lines.Add($"COMBAT TASKS SKIPPED AT LAST DECISION ({cache.CombatTaskBlockers.Count}, first 80)");
                foreach (var (_, text) in cache.CombatTaskBlockers.Take(80)) lines.Add("  " + text);
            }
            if (cache.Combat is { } combat && combat.Areas.SelectedEnemy is { } enemy)
            {
                var threat = SkillAutomationHandlers.IncomingThreat(cache, combat, enemy);
                lines.Add($"Current enemy {enemy.LocalId}: hits you {threat.HitChance:P0} of the time, up to {threat.MaxHit} (raw {threat.RawMaxHit}, "
                    + $"your resistance {threat.Resistance:P0}), ~{threat.DamagePerSecond:0.#} HP/s every {threat.AttackSeconds:0.##}s");
            }
            return string.Join("\n", lines);
        }

        /// <summary>damage taken outside combat - Thieving's current target and Agility's current path.</summary>
        internal static string DescribeDamageSkills(StaticGameCache cache)
        {
            var lines = new List<string> { "THIEVING AND AGILITY DAMAGE" };
            if (cache.Thieving is { } thieving && thieving.Action.CurrentRecipe is { } theft)
            {
                double success = ActionModels.Share(theft.Stats.SuccessChance.Value);
                double msPerTheft = SkillAutomationHandlers.TheftMs(theft);
                int damage = theft.Recipe.Damage;
                double perHour = msPerTheft > 0 ? (1 - success) * (1 + damage) / 2.0 * 3_600_000.0 / msPerTheft : 0;
                lines.Add($"Thieving {theft.Recipe.LocalId}: success {success:P0}, failure hits 1-{damage} + 2s stun, ~{perHour:N0} HP/hour lost; "
                    + $"HP {thieving.Health?.Current ?? 0}/{thieving.Health?.Max ?? 0}; stops before a failure could reach 0 HP (toolbelt items are at risk at 0 HP)");
            }
            else lines.Add("Thieving: idle");
            if (cache.Agility is { } agility && agility.Action.CurrentPath is { } path)
            {
                var lap = SkillAutomationHandlers.AgilityLap(path);
                lines.Add($"Agility {path.Course.Course.LocalId} path: lap success {lap.Success:P1}, ~{lap.MsPerCompletion / 1000:N1}s per completed lap "
                    + $"(base {path.GetTotalInterval() / 1000:N1}s), ~{lap.DamagePerCompletion:N0} HP lost per lap; worst failure {path.GetMaxDamageOnFail()}; "
                    + $"HP {agility.Health?.Current ?? 0}/{agility.Health?.Max ?? 0}");
            }
            else lines.Add("Agility: idle");
            // Combat, Thieving and Agility share one HP bar and eat the same food; say what the food plan is doing.
            lines.Add("Healing food plan: " + (cache.FoodPlanNote.Length > 0 ? cache.FoodPlanNote : "not built yet")
                + " (Combat, Thieving and Agility share HP and food)");
            var helperMode = cache.SkillEntities.Where(skill => AutomationConfigStore.HelperModeSwitch(skill.Id))
                .Select(skill => (skill.DisplayName?.Text ?? skill.LocalId) + " ("
                    + (AutomationConfigStore.IsSkillEnabled(skill.Id) ? "Auto also on"
                        : AutomationConfigStore.IsAssignedHelper(skill.Id) ? "helping"
                        : cache.LastSkillResults.GetValueOrDefault(skill.Id, "standby")) + ")")
                .ToList();
            lines.Add("Helper mode: " + (helperMode.Count > 0 ? string.Join(", ", helperMode) : "none"));
            return string.Join("\n", lines);
        }

        internal static string DescribePassives(StaticGameCache cache)
        {
            var s = AutomationConfigStore.Settings;
            var ctx = DiagnosticContext(cache);
            var lines = new List<string> { "PASSIVE EXPANSION AND SEED SUPPLY" };
            string Name(Item item) => item.DisplayName?.Singular ?? item.LocalId;
            if (cache.Ranching is { } ranch && s.Ranching is { } policy)
            {
                using var scope = AutomationBudget.Enter(ranch.Id, cache.CachedFocusUpgradeReserve, skillUpgrade: true);
                long wallet = cache.GoldCurrency == null ? 0 : ctx.GetCurrencyCount(cache.GoldCurrency);
                lines.Add($"Ranching: enabled={AutomationConfigStore.IsSkillEnabled(ranch.Id)}; buy land={policy.BuyLand}; build/upgrade={policy.UpgradeEnclosures}; animals={policy.BuyAnimals}; allow GP={policy.AllowGold}; hold materials={policy.HoldUpgradeMaterials}");
                lines.Add($"  Planned investment: {cache.RanchInvestmentName}; ready={cache.RanchInvestmentReady}; held GP={cache.RanchHeldGold:N0}; wallet={wallet:N0}; spendable upgrade GP={ctx.GetSpendableGold():N0}; focus/quest hold={cache.CachedFocusUpgradeReserve:N0}; bank hold={cache.BankSpaceGoldNeeded:N0}; configured floor={s.ProtectedGold:N0}");
                var passive = ranch.Passive;
                void Investment(string label, string id, RecipeIngredients? price, bool enabled, bool unlocked)
                {
                    if (price == null) return;
                    var tx = passive.GetBuildCostsTransaction(price);
                    long gp = AutomationBudget.GoldCost(price.Currencies);
                    string missing = ctx.DescribeMissing(tx.Items.Removals.Select(c => (c.Item, c.Quantity)), price.Currencies);
                    string decision = !enabled ? "toggle off" : !unlocked ? "native requirements locked"
                        : ctx.CanPayTransaction(tx) ? "affordable" : "deferred: " + (missing.Length > 0 ? missing : "native transaction not affordable");
                    lines.Add($"  {label} ({gp:N0} GP): {decision}" + (cache.RanchInvestmentId == id ? " [selected]" : ""));
                }
                foreach (var land in passive.ActiveLand.Values.OrderBy(land => land.Land.Id))
                {
                    string label = land.Land.DisplayName?.Text ?? land.Land.LocalId;
                    if (!land.IsPurchased)
                    {
                        bool unlocked = AutoContext.AreMet(land.Land.Requirements) && AutoContext.AreMet(land.Land.DisplayRequirements);
                        // Include locked land as a compact note rather than expanding its costs.
                        Investment(label, land.Land.Id, land.Land.Costs, policy.BuyLand, unlocked);
                        continue;
                    }
                    if (land.ActiveEnclosure?.CurrentEnclosure == null)
                    {
                        foreach (var type in land.DummyActiveEnclosures.Keys.Where(t => !passive.FirstEnclosureCache.TryGetValue(t, out var first) || first == t))
                            Investment(label + " / " + (type.DisplayName?.Text ?? type.LocalId), type.Id, type.Costs,
                                policy.UpgradeEnclosures, AutoContext.AreMet(type.Requirements) && AutoContext.AreMet(type.DisplayRequirements)
                                && AutoContext.AreMet(type.Category.Requirements) && AutoContext.AreMet(type.Category.DisplayRequirements));
                        continue;
                    }
                    var pen = land.ActiveEnclosure;
                    lines.Add($"  {label}: {pen.CurrentEnclosure.DisplayName?.Text}; animals={pen.ActiveAnimals.Count}/{pen.CurrentEnclosure.AnimalLimit}; fill target={policy.FillPercent}%");
                    if (pen.NextEnclosure is { } up && pen.IsUpgradeOfCurrent(up))
                        Investment(label + " / " + (up.DisplayName?.Text ?? up.LocalId), up.Id, up.Costs, policy.UpgradeEnclosures,
                            AutoContext.AreMet(up.Requirements) && AutoContext.AreMet(up.DisplayRequirements)
                            && AutoContext.AreMet(up.Category.Requirements) && AutoContext.AreMet(up.Category.DisplayRequirements));
                    foreach (var addon in passive.AvailableUpgrades.Where(u => !pen.ActiveUpgrades.Contains(u)))
                        Investment(label + " / " + (addon.DisplayName?.Text ?? addon.LocalId), addon.Id, addon.Costs,
                            policy.UpgradeEnclosures, AutoContext.AreMet(addon.Requirements) && AutoContext.AreMet(addon.DisplayRequirements));
                }
                foreach (var cost in SkillAutomationHandlers.RanchFeedDemand(ranch, 1))
                    lines.Add($"  Feed {Name(cost.Item)}: one-cycle herd demand={cost.Quantity:N0}; bank={ctx.GetItemCount(cost.Item):N0}; usable={ctx.GetUsableItemCount(cost.Item):N0}; locked={ctx.IsBankItemLocked(cost.Item)}");
                lines.Add("  Land/build/upgrade uses spare GP and materials; adding non-starter animals also needs feed.");
            }
            if (cache.Farming is { } farm && farm.Passive?.ActiveCategories != null && s.Farming is { } controls)
            {
                using var scope = AutomationBudget.Enter(farm.Id, cache.CachedFocusUpgradeReserve);
                lines.Add($"Farming: enabled={AutomationConfigStore.IsSkillEnabled(farm.Id)}; plant={controls.Plant}; buy seeds={controls.BuySeeds}; source seeds={controls.SourceSeeds}; seed reserve={controls.SeedReserve}; min plantings buffer={controls.MinPlantingsReserve}");
                cache.CachedFocusOverrides.TryGetValue(farm.Id, out var assignment);
                var forecast = FarmingPlannerForecast.Analyze(ctx, farm, controls, assignment);
                if (forecast.SummaryLine.Length > 0)
                    lines.Add("  Forecast: " + forecast.SummaryLine);
                foreach (var row in forecast.Categories)
                    lines.Add($"    [{row.Strategy}] {row.CategoryName}: crop={row.CropName ?? "none"}; plots={row.GrowingPlots}/{row.PurchasedPlots}; interval={row.IntervalSec:N0}s; preservation={row.PreservationChance:P0}; seeds={row.SpendableSeeds:N0} (~{row.PlantingsLeft} plantings{(row.LowStock ? " LOW STOCK" : "")}); cycle GP={row.SeedGpPerCycle + row.CompostGpPerCycle:N0}; unlock GP={row.UnlockPlotGp:N0}");
                foreach (var category in farm.Passive.ActiveCategories.Values.Where(c => c.Plots.Any(p => p.IsPurchased)))
                {
                    int empty = category.Plots.Count(p => p.IsPurchased && p.State.CanPlant);
                    lines.Add($"  {category.Data.LocalId}: {empty} empty of {category.Plots.Count(p => p.IsPurchased)} purchased plots");
                    if (empty == 0) continue;
                    foreach (var crop in SkillAutomationHandlers.GetPlantableCrops(category, controls, assignment, AutomationConfigStore.IsSkillEnabled(farm.Id)))
                    {
                        foreach (var cost in crop.Ingredients?.Items.AsEnumerable() ?? Enumerable.Empty<ItemQuantity>())
                        {
                            if (ctx.GetSpendableItemCount(cost.Item) >= (long)cost.Quantity + controls.SeedReserve) continue;
                            string supplier = string.Join(", ", cache.CachedFocusOverrides.Where(p => p.Value.TargetItem == cost.Item || p.Value.ContainerOutput == cost.Item).Select(p => p.Key));
                            lines.Add($"    {Name(cost.Item)}: need {cost.Quantity:N0} per plot + reserve {controls.SeedReserve:N0}; spendable {ctx.GetSpendableItemCount(cost.Item):N0}; current supplier {(supplier.Length > 0 ? supplier : "none")}");
                            if (cache.ProducersByItem.TryGetValue(cost.Item, out var sources))
                                foreach (var source in sources.Where(src => FocusSupplyPlanner.IsSourceUnlockedAndSafe(ctx, src) && !CombatFocusAutomation.CombatIdsSet.Contains(src.SkillEntityId)).OrderBy(FocusSupplyPlanner.SourceUnitMs).Take(2))
                                {
                                    double mean = FocusSupplyPlanner.SourceUnitMs(source);
                                    string range = source.Chance < 0.5 && double.IsFinite(mean)
                                        ? $"; approx 50%-90% one-drop time {FocusProgress.Estimate(mean * 0.693)} to {FocusProgress.Estimate(mean * 2.303)} (not guaranteed)" : "";
                                    lines.Add($"      {source.SkillEntityId}: {source.Chance:P2} native chance; expected {FocusProgress.Estimate(mean)} per unit{range}");
                                }
                        }
                    }
                }
            }
            return string.Join("\n", lines);
        }

        internal static string DescribeSales(StaticGameCache cache)
        {
            var lines = new List<string> { "AUTO-SELL HISTORY (latest 50 in this session)" };
            foreach (var entry in cache.SaleHistory)
                lines.Add($"{entry.At:HH:mm:ss} UTC: {entry.Item.DisplayName?.Singular ?? entry.Item.LocalId} x{entry.Count:N0}; {entry.Gold:N0} GP; {entry.Reason}");
            if (cache.SaleHistory.Count == 0) lines.Add("No sales recorded this session.");
            return string.Join("\n", lines);
        }

        internal static string DescribeHelpers(StaticGameCache cache)
        {
            var lines = new List<string> { "HELPER WATCHDOG (assignment vs native action)" };
            var s = AutomationConfigStore.Settings;
            var ctx = new AutoContext(cache, s.AutoPrepare, s.AutoEatEnabled, s.KeepOneInBank, s.AutoOpenOpenables,
                cache.CachedFocusUpgradeReserve, readOnly: true);
            var now = ModClock.UtcNow;
            foreach (var (worker, req) in cache.CachedFocusOverrides.OrderBy(p => p.Key))
            {
                var ent = cache.SkillById.GetValueOrDefault(worker);
                var action = ent == null ? null : SkillAutomationEngine.ActionFor(ent);
                string actual = Melvor2MultiSkill.SkillActivity.NativeTarget(action) ?? "Idle";
                string reason = req.Ready ? (action?.IsStarted == true ? "Running/finishing" : "Ready, waiting for worker") : "Blocked: " + req.DescribeBlocker(ctx);
                lines.Add($"{ent?.DisplayName?.Text ?? worker} -> {req.ForSkillName}: {req.Objective}; planned {req.ActionName}; actual {actual}; {reason}; {req.Describe(ctx)}");
            }
            foreach (var o in cache.HelperWatchdog.Observations)
            {
                double ago = Math.Max(0, (now - o.LastProgress).TotalSeconds);
                string retry = o.RetryAfter > now ? $"; retry in {(o.RetryAfter - now).TotalSeconds:F0}s" : "";
                string phase = string.IsNullOrEmpty(o.Phase) ? "" : $"; step {o.Phase}";
                lines.Add($"  {o.Worker}: {o.Objective}; {o.State}; actual {o.Actual}{phase}; last progress {ago:F0}s ago; recoveries {o.Recoveries}{retry}");
            }
            if (lines.Count == 1) lines.Add("No active helper assignments.");
            return string.Join("\n", lines);
        }
    }
}
