#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Melvor2MultiSkillMod.Automation;

namespace Melvor2MultiSkill
{
    internal sealed partial class SkillAutomationHost
    {
        private VBoxContainer? _walletBox, _salesBox, _completionBox, _completionCardBody;
        private readonly Dictionary<string, ReservedResourceRow> _walletRows = new(StringComparer.Ordinal);
        // Reused every refresh of the Wallet and bank panel (it refreshes every frame while open).
        private readonly HashSet<string> _walletActiveKeys = new(StringComparer.Ordinal);
        private readonly HashSet<string> _walletSkillIds = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _walletTailKeys = new();
        private readonly Dictionary<string, ReservedResourceRow> _saleRows = new(StringComparer.Ordinal);
        private readonly Dictionary<string, CompletionRow> _completionRows = new(StringComparer.Ordinal);
        private readonly Dictionary<string, PassiveMeterRow> _farmingRows = new(StringComparer.Ordinal);
        private readonly Dictionary<string, PassiveMeterRow> _ranchRows = new(StringComparer.Ordinal);
        private VBoxContainer? _farmingRowsBox, _ranchRowsBox;
        private int _renderedSalesSequence = -1;

        private sealed class PassiveMeterRow
        {
            internal VBoxContainer Row = null!;
            internal TextureRect Icon = null!;
            internal Label Title = null!;
            internal Label Value = null!;
            internal Label Detail = null!;
            internal ProgressBar Bar = null!;
            internal bool? LastGood;
            internal double Target = -1;
            internal Tween? Animation;
        }

        private static readonly StyleBoxFlat MeterBarTealFill = ModMenuSkin.Box(ModMenuSkin.Teal, ModMenuSkin.Teal, 1, 0, 0);
        private static readonly StyleBoxFlat MeterBarAmberFill = ModMenuSkin.Box(ModMenuSkin.Amber, ModMenuSkin.Amber, 1, 0, 0);

        private void UpdateMeterRow(Dictionary<string, PassiveMeterRow> pool, VBoxContainer? box, string key,
            Texture2D? icon, string title, string valueText, string detail, double percent, bool good, string? tooltip = null)
        {
            if (box == null) return;
            if (!pool.TryGetValue(key, out var row))
            {
                var container = ModMenuSkin.Column(3);
                var header = ModMenuSkin.Row(6);
                var tex = ModMenuSkin.Icon(icon ?? HudIcons.Get(HudIcon.Spark, ModMenuSkin.Teal), 20);
                header.AddChild(tex);
                var titleLabel = ModMenuSkin.CompactLabel(title, 13, ModMenuSkin.Text, strong: true);
                titleLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                header.AddChild(titleLabel);
                var valLabel = ModMenuSkin.Label(valueText, 12, ModMenuSkin.Teal, strong: true);
                valLabel.HorizontalAlignment = HorizontalAlignment.Right;
                valLabel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
                header.AddChild(valLabel);
                container.AddChild(header);

                var detailLabel = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
                detailLabel.Visible = false;
                container.AddChild(detailLabel);

                var bar = new ProgressBar
                {
                    ShowPercentage = false,
                    CustomMinimumSize = new Vector2(0, 6),
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    MaxValue = 100,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                bar.AddThemeStyleboxOverride("background", AssignmentBarTrack);
                container.AddChild(bar);
                box.AddChild(container);
                row = new PassiveMeterRow { Row = container, Icon = tex, Title = titleLabel, Value = valLabel, Detail = detailLabel, Bar = bar };
                pool[key] = row;
            }
            row.Row.Visible = true;
            if (icon != null && icon != row.Icon.Texture) row.Icon.Texture = icon;
            ModMenuSkin.SetText(row.Title, title);
            ModMenuSkin.SetText(row.Value, valueText);
            WinterPalette.SetColor(row.Value, "font_color", good ? ModMenuSkin.Teal : ModMenuSkin.Amber);
            ModMenuSkin.SetText(row.Detail, detail);
            row.Detail.Visible = detail.Length > 0;
            HudTooltip.Set(row.Row, tooltip ?? "");
            if (row.LastGood != good)
            {
                row.LastGood = good;
                row.Bar.AddThemeStyleboxOverride("fill", good ? MeterBarTealFill : MeterBarAmberFill);
            }
            double clamped = Math.Clamp(percent, 0, 100);
            if (AutomationConfigStore.Settings.ReducedMotion || !row.Bar.IsVisibleInTree())
            {
                if (row.Animation != null && GodotObject.IsInstanceValid(row.Animation)) row.Animation.Kill();
                row.Bar.Value = row.Target = clamped;
                return;
            }
            if (Math.Abs(row.Target - clamped) < 0.05) return;
            row.Target = clamped;
            if (row.Animation != null && GodotObject.IsInstanceValid(row.Animation)) row.Animation.Kill();
            row.Animation = row.Bar.CreateTween();
            row.Animation.TweenProperty(row.Bar, "value", clamped, 0.35).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }

        private static string FormatCompactDuration(double seconds)
        {
            if (seconds <= 0) return "0s";
            var left = TimeSpan.FromSeconds(Math.Ceiling(seconds));
            return left.TotalHours >= 1
                ? $"{(int)left.TotalHours}h {left.Minutes:D2}m {left.Seconds:D2}s"
                : left.Minutes > 0 ? $"{left.Minutes}m {left.Seconds:D2}s" : $"{left.Seconds}s";
        }

        private void RefreshFarmingLiveTimers()
        {
            if (!_game.IsSaveLoaded || OfflineSummary.Running(_game) || _root.GetTree()?.Paused == true
                || MultiSkillHudInstance.IsWindowMinimized() || !_pages[3].IsVisibleInTree())
                return;
            RefreshFarmingCountdown();
            var farm = StaticGameCache.Get(_game).Farming;
            if (farm == null || _farmingRows.Count == 0) return;
            foreach (var cat in farm.Passive.ActiveCategories.Values)
            {
                foreach (var plot in cat.Plots)
                {
                    if (!plot.IsPurchased || plot.CanHarvest || plot.PlantedRecipe == null) continue;
                    if (!_farmingRows.TryGetValue("plot:" + plot.Plot.Id, out var row) || !row.Row.Visible) continue;
                    var timer = plot.State.Timer;
                    bool paused = timer?.IsPaused == true;
                    double sec = timer != null ? timer.TicksLeft * GamesByMalcs.Melvor2.Core.Constants.TickInterval / 1000.0 : 0;
                    double pct = timer is { WaitTicks: > 0 } ? Math.Clamp(100.0 * timer.Progress, 0, 100) : 0;
                    ModMenuSkin.SetText(row.Value, paused ? "Paused" : FormatCompactDuration(sec));
                    if (row.Animation == null || !GodotObject.IsInstanceValid(row.Animation) || !row.Animation.IsRunning())
                        row.Bar.Value = row.Target = pct;
                }
            }
            if (farm.GrainMill is { IsActive: true, GrainTimer: { } mTimer }
                && _farmingRows.TryGetValue("mill:GrainMill", out var mRow) && mRow.Row.Visible)
            {
                bool paused = mTimer.IsPaused;
                double sec = mTimer.TicksLeft * GamesByMalcs.Melvor2.Core.Constants.TickInterval / 1000.0;
                double pct = mTimer.WaitTicks > 0 ? Math.Clamp(100.0 * mTimer.Progress, 0, 100) : 0;
                ModMenuSkin.SetText(mRow.Value, paused ? "Paused" : FormatCompactDuration(sec));
                if (mRow.Animation == null || !GodotObject.IsInstanceValid(mRow.Animation) || !mRow.Animation.IsRunning())
                    mRow.Bar.Value = mRow.Target = pct;
            }
        }

        private void RefreshFarmingStructuredRows(StaticGameCache cache, bool unlocked)
        {
            if (_farmingRowsBox == null) return;
            var activeKeys = new HashSet<string>(StringComparer.Ordinal);
            if (unlocked && cache.Farming is { } farm && farm.Passive?.ActiveCategories != null)
            {
                var controls = AutomationConfigStore.Settings.Farming!;
                var taskCtx = new AutoContext(cache, AutomationConfigStore.Settings.AutoPrepare,
                    AutomationConfigStore.Settings.AutoEatEnabled, AutomationConfigStore.Settings.KeepOneInBank,
                    AutomationConfigStore.Settings.AutoOpenOpenables, cache.CachedFocusUpgradeReserve, readOnly: true);
                var taskPlan = AutomationConfigStore.Settings.WorkTowardGuildRanks
                    ? SkillAutomationHandlers.FarmingTaskPlan(taskCtx, farm, controls)
                    : (Task: (GamesByMalcs.Melvor2.Components.MasteryGuild.ActiveMasteryGuildTask?)null, Crops: Array.Empty<GamesByMalcs.Melvor2.Entities.Farming.FarmingRecipe>(), Compost: (GamesByMalcs.Melvor2.Data.Items.Item?)null);

                int seedReserve = Math.Max(controls.SeedReserve, AutomationConfigStore.Settings.KeepOneInBank ? 1 : 0);
                var orderedCats = farm.Passive.ActiveCategories.Values
                    .OrderBy(c => c.Data.LocalId switch
                    {
                        "Allotments" => 0, "Herbs" => 1, "Orchard" => 2, "Trees" => 3, "Flowers" => 4, "MillFarm" => 5, "CompostBins" => 6, _ => 9
                    });
                foreach (var cat in orderedCats)
                {
                    bool isBins = cat.Data.LocalId == "CompostBins";
                    int catReserve = isBins ? (AutomationConfigStore.Settings.KeepOneInBank ? 1 : 0) : seedReserve;
                    string catLabel = cat.Data.DisplayName?.Text ?? cat.Data.LocalId;
                    foreach (var plot in cat.Plots)
                    {
                        if (!plot.IsPurchased) continue;
                        string key = "plot:" + plot.Plot.Id;
                        activeKeys.Add(key);
                        string plotName = plot.Plot.DisplayName?.Text ?? catLabel;
                        if (plot.CanHarvest && plot.PlantedRecipe is { } ripe)
                        {
                            bool canFit = SkillAutomationHandlers.CanFitHarvest(taskCtx, plot.ReadyToHarvestProduct);
                            string prodName = plot.ReadyToHarvestProduct?.Item?.DisplayName?.Singular ?? ripe.Recipe.Product.Item?.DisplayName?.Singular ?? ripe.Recipe.LocalId;
                            string val = !controls.Harvest ? "Ready" : canFit ? "Ready" : "Bank full";
                            string detail = !controls.Harvest
                                ? $"{catLabel} · Auto harvest off"
                                : canFit
                                    ? $"{catLabel} · Harvesting {prodName} on next pass"
                                    : $"{catLabel} · Free 1 bank slot for {prodName}";
                            UpdateMeterRow(_farmingRows, _farmingRowsBox, key,
                                ripe.Recipe.Product.Quantity > 0 ? (ripe.Recipe.Product.Item?.Icon ?? plot.GrowthTexture ?? farm.Icon) : (plot.GrowthTexture ?? farm.Icon),
                                $"{plotName} · {ripe.Recipe.DisplayName?.Text ?? ripe.Recipe.LocalId}",
                                val, detail, 100, good: controls.Harvest && canFit,
                                tooltip: canFit ? "Crop is mature and ready to harvest." : $"Bank is full. Cannot deposit {prodName} until 1 bank slot is free.");
                        }
                        else if (plot.PlantedRecipe is { } growing)
                        {
                            var timer = plot.State.Timer;
                            bool paused = timer?.IsPaused == true;
                            double sec = timer != null ? timer.TicksLeft * GamesByMalcs.Melvor2.Core.Constants.TickInterval / 1000.0 : 0;
                            double pct = timer is { WaitTicks: > 0 } ? 100.0 * timer.Progress : 0;
                            bool isBonus = plot.State.ProvidedBonuses != null && plot.State.ProvidedBonusesMultiplier > 0;
                            string detail;
                            string tip;
                            if (isBonus)
                            {
                                string bonus = SkillAutomationHandlers.FormatFlowerBonus(growing.Recipe);
                                detail = $"{catLabel} · {bonus} active";
                                tip = $"{growing.Recipe.DisplayName?.Text ?? growing.Recipe.LocalId} provides {bonus} across all plots until this 48h timer finishes.";
                            }
                            else
                            {
                                string regrowTag = plot.State.RegrowsRemaining >= 0
                                    ? $"Regrow ({plot.State.RegrowsRemaining} left) · " : "";
                                string waterTag = cat.Data.CanWater ? (plot.IsWatered ? " · Watered" : " · Dry") : "";
                                string compTag = plot.CurrentCompost is { } comp ? " · " + comp.Item.DisplayName?.Singular : "";
                                detail = $"{catLabel} · {regrowTag}{(paused ? "Paused" : "Growing")}{waterTag}{compTag}";
                                tip = $"Category: {catLabel}" + (growing.Stats.Regrows.Value > 0 ? $"\nRegrows total: {growing.Stats.Regrows.Value:N0}" : "")
                                    + (cat.Data.AttractsDisease || cat.Data.AttractsPests
                                        ? $"\nProtection: Disease {growing.Stats.DiseaseProtection.Value:N0}/{growing.Stats.DiseaseValue.Value:N0}, Pest {growing.Stats.PestProtection.Value:N0}/{growing.Stats.PestValue.Value:N0} (Yield {growing.Stats.ProductQuantityAdjustment:P0})"
                                        : "");
                            }
                            var cropIcon = (growing.Recipe.Product.Quantity > 0 ? growing.Recipe.Product.Item.Icon : null) ?? plot.GrowthTexture ?? farm.Icon;
                            UpdateMeterRow(_farmingRows, _farmingRowsBox, key, cropIcon,
                                $"{plotName} · {growing.Recipe.DisplayName?.Text ?? growing.Recipe.LocalId}",
                                paused ? "Paused" : FormatCompactDuration(sec),
                                detail, pct, good: !paused, tooltip: tip);
                        }
                        else
                        {
                            cache.CachedFocusOverrides.TryGetValue(farm.Id, out var farmReq);
                            var ranked = SkillAutomationHandlers.RankCategoryRecipes(taskCtx, farm, cat, controls, farmReq, false);
                            var cand = taskPlan.Crops.FirstOrDefault(c => c.Category == cat.Data) ?? ranked.FirstOrDefault();
                            var missingGroup = cand?.Ingredients?.Items.GroupBy(i => i.Item)
                                .FirstOrDefault(g => taskCtx.GetUsableItemCount(g.Key) < g.Sum(x => x.Quantity) + catReserve);
                            var missingItem = missingGroup?.Key;
                            int needQty = missingGroup != null ? missingGroup.Sum(x => x.Quantity) + catReserve : 0;
                            string needNote = !controls.Plant ? $"{catLabel} · Auto plant off"
                                : cand == null ? $"{catLabel} · No unlocked recipe"
                                : isBins && !SkillAutomationHandlers.IsCompostInputSafe(taskCtx, cand, false)
                                    ? $"{catLabel} · Saving Coal for crafts; waiting for compostable crops"
                                : missingItem != null
                                    ? $"{catLabel} · Needs {missingItem.DisplayName?.Singular ?? missingItem.LocalId} for {cand.DisplayName?.Text ?? cand.LocalId}"
                                : $"{catLabel} · Planting {cand.DisplayName?.Text ?? cand.LocalId} next pass";
                            UpdateMeterRow(_farmingRows, _farmingRowsBox, key,
                                missingItem?.Icon ?? (cand != null && cand.Product.Quantity > 0 ? cand.Product.Item?.Icon : null) ?? farm.Icon,
                                $"{plotName} · Empty",
                                missingItem != null ? $"{taskCtx.GetUsableItemCount(missingItem)}/{needQty}" : (controls.Plant ? "Queued" : "Paused"),
                                needNote, 0, good: controls.Plant && missingItem == null && cand != null,
                                tooltip: needNote);
                        }
                    }
                }
                if (farm.GrainMill is { } mill && mill.ActiveRecipes.Values.Any(r => SkillAutomationHandlers.CheckRecipeUnlocked(
                    r.Recipe.Requirements, r.Recipe.DisplayRequirements, r.Recipe.ShowInMilestones,
                    r.Recipe.Category?.Requirements, r.Recipe.Category?.DisplayRequirements)))
                {
                    activeKeys.Add("mill:GrainMill");
                    if (mill.IsActive && mill.SelectedRecipe is { } mRec)
                    {
                        var timer = mill.GrainTimer;
                        bool paused = timer.IsPaused;
                        double sec = timer.TicksLeft * GamesByMalcs.Melvor2.Core.Constants.TickInterval / 1000.0;
                        double pct = timer.WaitTicks > 0 ? 100.0 * timer.Progress : 0;
                        int inMill = mRec.Recipe.Ingredients?.Items.Sum(i => mill.GrainMillInventory?.GetQuantity(i.Item) ?? 0) ?? 0;
                        string mName = mRec.Recipe.DisplayName?.Text ?? mRec.Recipe.LocalId;
                        UpdateMeterRow(_farmingRows, _farmingRowsBox, "mill:GrainMill",
                            mRec.Recipe.Product.Item?.Icon ?? farm.Icon,
                            $"Grain Mill · {mName}",
                            paused ? "Paused" : FormatCompactDuration(sec),
                            $"Grain Mill · {inMill:N0} in hopper", pct, good: !paused,
                            tooltip: $"Milling {mName} ({mRec.Recipe.Product.Quantity:N0} output per cycle). Deposits spendable bank crops automatically.");
                    }
                    else
                    {
                        string reason = !controls.GrainMill ? "Grain mill automation is off"
                            : !taskCtx.AutoPrepare ? "Requires Auto prepare supplies & upgrades"
                            : cache.GrainMillSummary.Length > 0 ? cache.GrainMillSummary
                            : "Waiting for eligible Wheat, Sugarcane, or Corn in bank";
                        UpdateMeterRow(_farmingRows, _farmingRowsBox, "mill:GrainMill",
                            farm.Icon, "Grain Mill · Idle", controls.GrainMill ? "Idle" : "Off",
                            reason, 0, good: false, tooltip: reason);
                    }
                }
                if (_farmingForecast != null)
                {
                    cache.CachedFocusOverrides.TryGetValue(farm.Id, out var farmReq);
                    var forecast = FarmingPlannerForecast.Analyze(taskCtx, farm, controls, farmReq);
                    ShowLine(_farmingForecast, forecast.SummaryLine);
                    _farmingForecast.AddThemeColorOverride("font_color", forecast.LowStockCount > 0 ? ModMenuSkin.Amber : ModMenuSkin.Muted);
                }
            }
            else if (_farmingForecast != null)
            {
                ShowLine(_farmingForecast, "");
            }
            foreach (var (key, row) in _farmingRows)
                if (!activeKeys.Contains(key)) row.Row.Visible = false;
            _farmingRowsBox.Visible = activeKeys.Count > 0;
        }

        private void RefreshRanchingStructuredRows(StaticGameCache cache)
        {
            if (_ranchRowsBox == null) return;
            var activeKeys = new HashSet<string>(StringComparer.Ordinal);
            if (cache.Ranching is { } ranch)
            {
                var controls = AutomationConfigStore.Settings.Ranching!;
                var taskCtx = new AutoContext(cache, AutomationConfigStore.Settings.AutoPrepare,
                    AutomationConfigStore.Settings.AutoEatEnabled, AutomationConfigStore.Settings.KeepOneInBank,
                    AutomationConfigStore.Settings.AutoOpenOpenables, cache.CachedFocusUpgradeReserve, readOnly: true);

                var missingTreatDemand = new Dictionary<GamesByMalcs.Melvor2.Data.Items.Item, int>();
                foreach (var land in ranch.Passive.ActiveLand.Values.OrderBy(l => l.Land.Id, StringComparer.Ordinal))
                {
                    if (!land.IsPurchased || land.ActiveEnclosure?.CurrentEnclosure is null) continue;
                    var pen = land.ActiveEnclosure;
                    string key = "pen:" + land.Land.Id;
                    activeKeys.Add(key);
                    string encName = pen.CurrentEnclosure.DisplayName?.Text ?? pen.CurrentEnclosure.LocalId;
                    string animalSummary = pen.ActiveAnimals.Count == 0 ? "Empty"
                        : string.Join(", ", pen.ActiveAnimals.GroupBy(a => a.Recipe)
                            .Select(g => $"{g.Count()} {(g.Key.DisplayName?.GetPluralText(g.Count()) ?? g.Key.LocalId)}"));
                    double minSat = pen.ActiveAnimals.Count == 0 ? 1 : pen.ActiveAnimals.Min(a => a.Satisfaction);
                    double minSafety = pen.ActiveAnimals.Count == 0 ? pen.Maintenance : pen.ActiveAnimals.Min(a => a.Safety);
                    double minHappy = pen.ActiveAnimals.Count == 0 ? 1 : pen.ActiveAnimals.Min(a => a.Happiness);
                    int hungry = pen.ActiveAnimals.Count(a => a.Hunger < 0.5);
                    int sick = pen.ActiveAnimals.Count(a => a.IsSick);
                    int groups = pen.ActiveAnimals.GroupBy(a => a.Recipe)
                        .Sum(g => g.Key.PackSatisfactionBonuses.Count(b => g.Count() >= b.AnimalCount));
                    var soonest = pen.ActiveAnimals.MinBy(a => a.LifespanTicks);
                    string detail = pen.ActiveAnimals.Count == 0
                        ? $"Maintenance {pen.Maintenance:P0} · Waiting to stock"
                        : $"Lowest {minSat:P0} · Comfort {minSafety:P0} · Happy {minHappy:P0} · Groups {groups}"
                            + (hungry > 0 ? $" · Hungry {hungry}" : "") + (sick > 0 ? $" · Sick {sick}" : "")
                            + (soonest != null ? " · Replace " + FormatCompactDuration(Math.Max(0, soonest.LifespanTicks / GamesByMalcs.Melvor2.Core.Constants.TicksPerSecond)) : "");
                    var leadAnimal = pen.ActiveAnimals.FirstOrDefault();
                    UpdateMeterRow(_ranchRows, _ranchRowsBox, key,
                        leadAnimal?.Recipe.Icon ?? pen.CurrentEnclosure.Icon ?? ranch.Icon,
                        $"{encName} ({pen.ActiveAnimals.Count}/{pen.CurrentEnclosure.AnimalLimit}) · {animalSummary}",
                        $"{pen.AvgSatisfaction:P0}", detail, 100.0 * pen.AvgSatisfaction,
                        good: pen.ActiveAnimals.Count == 0 || (pen.AvgSatisfaction >= 0.70 && hungry == 0 && sick == 0));

                    foreach (var animal in pen.ActiveAnimals)
                    {
                        foreach (var treat in animal.Recipe.Treats)
                        {
                            if (!animal.TreatTracker.GetValueOrDefault(treat.Item) && !ranch.Passive.BlacklistedTreats.Contains(treat.Item))
                                missingTreatDemand[treat.Item] = missingTreatDemand.GetValueOrDefault(treat.Item) + Math.Max(1, treat.Quantity);
                        }
                    }
                }

                foreach (var (treatItem, need) in missingTreatDemand.Take(4))
                {
                    string key = "treat:" + treatItem.Id;
                    activeKeys.Add(key);
                    long have = taskCtx.GetUsableItemCount(treatItem);
                    UpdateMeterRow(_ranchRows, _ranchRowsBox, key,
                        treatItem.Icon ?? ranch.Icon,
                        "Treat · " + (treatItem.DisplayName?.Singular ?? treatItem.LocalId),
                        $"{HudNumber.Format(have)}/{HudNumber.Format(need)}",
                        have >= need ? "In stock for next feed" : "Needed for herd satisfaction",
                        100.0 * Math.Min(have, need) / Math.Max(1, need), good: have >= need);
                }
            }
            foreach (var (key, row) in _ranchRows)
                if (!activeKeys.Contains(key)) row.Row.Visible = false;
            _ranchRowsBox.Visible = activeKeys.Count > 0;
        }

        private static VBoxContainer InsetPanel(VBoxContainer parent, string title)
        {
            var box = new PanelContainer();
            box.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Inset, ModMenuSkin.Border, ModMenuSkin.InsetRadius));
            parent.AddChild(box);
            var content = ModMenuSkin.Column(5);
            box.AddChild(content);
            if (title.Length > 0) content.AddChild(ModMenuSkin.Label(title, 13, ModMenuSkin.Muted, strong: true));
            return content;
        }

        private static (TextureRect, Label) DetailHeading(VBoxContainer box, string text)
        {
            var row = ModMenuSkin.Row(6);
            var icon = new TextureRect { CustomMinimumSize = new Vector2(22, 22), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
            icon.Visible = false;
            row.AddChild(icon);
            var label = ModMenuSkin.CompactLabel(text, 14, ModMenuSkin.Text, strong: true);
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(label);
            box.AddChild(row);
            return (icon, label);
        }



        private void UpdateDetailRow(Dictionary<string, ReservedResourceRow> rows, VBoxContainer box, string key,
            Texture2D? icon, string name, long amount, long target = -1, string suffix = "",
            Color? labelColor = null, Color? valueColor = null, bool animateOnFirst = false, bool smoothText = false)
        {
            bool isNew = !rows.TryGetValue(key, out var existing);
            var row = existing ?? MakeReservedRow(icon, name, box);
            if (isNew) rows[key] = row;
            bool becameVisible = isNew || !row.Row.Visible;
            row.Row.Visible = true;
            WinterPalette.SetColor(row.Name, "font_color", labelColor ?? ModMenuSkin.Text);
            if (smoothText && !becameVisible)
                ModMenuSkin.SetAnimatedText(row.Name, name);
            else
                ModMenuSkin.SetText(row.Name, name);
            if (becameVisible) ModMenuSkin.RevealText(row.Row, 0.24, 0.15f);
            if (icon != null && icon != row.Icon.Texture) row.Icon.Texture = icon;
            if (row.Format == null || row.Target != target || row.Suffix != suffix)
            {
                row.Target = target;
                row.Suffix = suffix;
                row.Format = target < 0 ? v => HudNumber.Format(v) + suffix
                    : v => $"{HudNumber.Format(v)}/{HudNumber.Format(target)}{suffix}";
            }
            WinterPalette.SetColor(row.CountLabel, "font_color", valueColor ?? (target >= 0 && amount < target ? ModMenuSkin.Amber : ModMenuSkin.Teal));
            row.Counter.Set(target >= 0 ? Math.Min(amount, target) : amount, row.Format, animateOnFirst: animateOnFirst);
        }

        private void UpdateSaleRow(string key, Texture2D? icon, string itemName, int count, long gp, bool batchChanged)
        {
            if (_salesBox == null) return;
            bool isNew = !_saleRows.TryGetValue(key, out var existing);
            var row = existing ?? MakeReservedRow(icon, itemName, _salesBox);
            if (isNew) _saleRows[key] = row;
            bool becameVisible = isNew || !row.Row.Visible;
            row.Row.Visible = true;
            bool nameChanged = !string.Equals(row.NameKey, itemName, StringComparison.Ordinal);
            row.NameKey = itemName;
            row.NameCounter ??= new AnimatedCounter(row.Name, cVal => $"{row.NameKey} \u00d7{HudNumber.Format(cVal)}");
            WinterPalette.SetColor(row.Name, "font_color", ModMenuSkin.Text);
            var texture = icon ?? HudIcons.Get(HudIcon.Coin, ModMenuSkin.Amber);
            if (row.Icon.Texture != texture) row.Icon.Texture = texture;
            if (row.Format == null || row.Target != -1 || row.Suffix != " GP")
            {
                row.Target = -1;
                row.Suffix = " GP";
                row.Format = v => HudNumber.Format(v) + " GP";
            }
            WinterPalette.SetColor(row.CountLabel, "font_color", ModMenuSkin.Teal);
            if (becameVisible || batchChanged || nameChanged)
            {
                row.NameCounter.ResetForReveal();
                row.Counter.ResetForReveal();
                ModMenuSkin.RevealText(row.Row, 0.26, 0.08f);
            }
            if (AutomationConfigStore.Settings.ReducedMotion && row.Row.Modulate.A < 1)
                ModMenuSkin.RevealText(row.Row);
            row.NameCounter.Set(count, null, animateOnFirst: true);
            row.Counter.Set(gp, row.Format, animateOnFirst: true);
        }

        private static void ShowPanel(VBoxContainer? box, bool visible)
        {
            if (box?.GetParent() is Control panel && panel.Visible != visible) panel.Visible = visible;
        }



        private void BuildSpendingPanels(VBoxContainer spending)
        {
            _walletBox = InsetPanel(spending, "Wallet and bank");
            _salesBox = InsetPanel(spending, "Last auto-sale");
        }

        private void RefreshSpendingPanels()
        {
            if (_walletBox == null || _salesBox == null) return;
            var c = StaticGameCache.Get(_game);
            var wallet = c.Bank?.Wallet;
            long balance = c.GoldCurrency != null ? wallet?.GetQuantity(c.GoldCurrency) ?? 0 : 0;
            long totalProduced = c.GetTotalGoldProduced(balance);
            var coin = c.GoldCurrency?.Icon ?? HudIcons.Get(HudIcon.Coin, ModMenuSkin.Amber);
            var activeKeys = _walletActiveKeys;
            activeKeys.Clear();
            void GoldRow(string key, string name, long amount)
            {
                activeKeys.Add(key);
                UpdateDetailRow(_walletRows, _walletBox, key, coin, name, amount, suffix: " GP",
                    animateOnFirst: true, smoothText: true);
            }
            GoldRow("balance", "Wallet", balance);

            activeKeys.Add("produced");
            UpdateDetailRow(_walletRows, _walletBox, "produced", HudIcons.Get(HudIcon.Spark, ModMenuSkin.FocusAccent),
                "Total GP produced", totalProduced, suffix: " GP",
                labelColor: ModMenuSkin.FocusAccent, valueColor: ModMenuSkin.FocusAccent,
                animateOnFirst: true, smoothText: true);
            if (c.SlayerCurrency is { } slayer)
            {
                activeKeys.Add("slayer");
                UpdateDetailRow(_walletRows, _walletBox, "slayer", slayer.Icon, "Slayer Coins",
                    wallet?.GetQuantity(slayer) ?? 0, valueColor: ModMenuSkin.FocusAccent, animateOnFirst: true);
            }
            if (c.Bank?.Inventory is { } bank)
            {
                activeKeys.Add("bank"); activeKeys.Add("free");
                UpdateDetailRow(_walletRows, _walletBox, "bank", c.SkillById.GetValueOrDefault("MelvorBase:Bank")?.Icon,
                    "Bank slots used", bank.StackCount, bank.MaxStacks, animateOnFirst: true, smoothText: true);
                UpdateDetailRow(_walletRows, _walletBox, "free", c.SkillById.GetValueOrDefault("MelvorBase:Bank")?.Icon,
                    "Bank slots free", bank.MaxStacks - bank.StackCount, animateOnFirst: true, smoothText: true);
            }
            if (c.BankSpaceGoldNeeded > 0) GoldRow("bankbuy", "Next storage purchase", c.BankSpaceGoldNeeded);
            long totalSpent = 0;
            void AddToTotal(long amount) => totalSpent = totalSpent >= long.MaxValue - Math.Max(0, amount) ? long.MaxValue : totalSpent + Math.Max(0, amount);
            var skillIds = _walletSkillIds;
            skillIds.Clear();
            if (c.SkillEntities is { } skillList)
                foreach (var skill in skillList)
                {
                    skillIds.Add(skill.Id);
                    long spent = c.GetSkillGoldSpent(skill, wallet);
                    AddToTotal(spent);
                    if (!AutomationConfigStore.IsSkillEnabled(skill.Id) && spent == 0) continue;
                    activeKeys.Add(skill.Id);
                    UpdateDetailRow(_walletRows, _walletBox, skill.Id, skill.Icon as Texture2D,
                        (skill.DisplayName?.Text ?? skill.LocalId) + " · spent", spent,
                        suffix: " GP", animateOnFirst: true, smoothText: true);
                }
            // shop spending that is not a skill's own (Bank slots, Items & Materials, ...) on its own lines, then the
            // GP the mod spent outside any skill, kept in this order at the end (the total goes under Wallet, ).
            var tailKeys = _walletTailKeys;
            tailKeys.Clear();
            foreach (var (lineKey, label) in StaticGameCache.SpendingLines)
            {
                long amount = c.GetSpendingLineGold(lineKey);
                AddToTotal(amount);
                bool always = lineKey is "#BankSlots" or "#ItemsMaterials";
                if (!always && amount <= 0) continue;
                string rowKey = "line:" + lineKey;
                activeKeys.Add(rowKey);
                tailKeys.Add(rowKey);
                Texture2D? lineIcon = lineKey switch
                {
                    "#BankSlots" => c.Bank?.Icon as Texture2D,
                    "#CombatUpgrades" => c.Combat?.Icon as Texture2D,
                    _ => c.Shop?.Icon as Texture2D,
                } ?? coin;
                UpdateDetailRow(_walletRows, _walletBox, rowKey, lineIcon, label + " · spent", amount,
                    suffix: " GP", animateOnFirst: true, smoothText: true);
            }
            long otherLedger = AutomationBudget.GetLedgerGoldOutside(skillIds);
            AddToTotal(otherLedger);
            if (otherLedger > 0)
            {
                activeKeys.Add("line:other-ledger");
                tailKeys.Add("line:other-ledger");
                UpdateDetailRow(_walletRows, _walletBox, "line:other-ledger", coin, "Other automatic spending · spent", otherLedger,
                    suffix: " GP", animateOnFirst: true, smoothText: true);
            }
            activeKeys.Add("spent-total");
            UpdateDetailRow(_walletRows, _walletBox, "spent-total", coin, "Total GP spent", totalSpent, suffix: " GP",
                labelColor: ModMenuSkin.FocusAccent, valueColor: ModMenuSkin.FocusAccent, animateOnFirst: true, smoothText: true);
            // Total GP spent sits directly under the Wallet line.
            if (_walletRows["spent-total"].Row is { } totalRow && _walletRows["balance"].Row is { } walletRow
                && totalRow.GetParent() is Node walletParent && walletRow.GetParent() == walletParent)
            {
                int wantedTotal = walletRow.GetIndex() + (totalRow.GetIndex() < walletRow.GetIndex() ? 0 : 1);
                if (totalRow.GetIndex() != wantedTotal) walletParent.MoveChild(totalRow, wantedTotal);
            }
            for (int i = 0; i < tailKeys.Count; i++)
            {
                var tailRow = _walletRows[tailKeys[i]].Row;
                if (tailRow.GetParent() is Node parent)
                {
                    int wanted = parent.GetChildCount() - tailKeys.Count + i;
                    if (tailRow.GetIndex() != wanted) parent.MoveChild(tailRow, wanted);
                }
            }
            foreach (var (key, row) in _walletRows)
                if (!activeKeys.Contains(key)) row.Row.Visible = false;
            bool batchChanged = _renderedSalesSequence != c.LastSalesSequence;
            _renderedSalesSequence = c.LastSalesSequence;
            for (int i = 0; i < 4; i++)
            {
                string key = $"slot{i}";
                if (i < c.LastSales.Count)
                {
                    var (item, count, gp) = c.LastSales[i];
                    UpdateSaleRow(key, item.Icon, item.DisplayName?.Singular ?? item.LocalId, count, gp, batchChanged);
                    var slot = _saleRows[key];
                    slot.Icon.Modulate = Colors.White;
                    slot.CountLabel.Modulate = Colors.White;
                }
                else if (batchChanged || !_saleRows.ContainsKey(key))
                {
                    string name = i == 0 ? "No sales yet" : "";
                    UpdateDetailRow(_saleRows, _salesBox, key, coin, name, 0, suffix: " GP");
                    var slot = _saleRows[key];
                    slot.NameKey = null;
                    slot.NameCounter?.ResetForReveal();
                    slot.Counter.ResetForReveal();
                    slot.Icon.Modulate = i == 0 ? Colors.White : Colors.Transparent;
                    slot.CountLabel.Modulate = Colors.Transparent;
                }
                var row = _saleRows[key];
                row.Row.CustomMinimumSize = new Vector2(0, 22);
                row.Row.Visible = true;
            }
        }

        private sealed class CompletionRow
        {
            internal VBoxContainer Body = null!;
            internal ReservedResourceRow Count = null!;
            internal ProgressBar Bar = null!;
            internal double Target = -1;
            internal bool NeedsReveal = true;
            internal bool? LastComplete;
            internal Tween? Animation;
            internal Control Clip = null!;
            internal ColorRect Shine = null!;
        }

        private static readonly StyleBoxFlat CompletionTrackStyle = ModMenuSkin.Box(
            ModMenuSkin.ProgressTrack, ModMenuSkin.ProgressTrackBorder, 1, 0, 0);
        private static readonly StyleBoxFlat CompletionFillAmber = ModMenuSkin.Box(
            ModMenuSkin.Amber, ModMenuSkin.Amber.Lightened(0.12f), 1, 0, 0);
        private static readonly StyleBoxFlat CompletionFillTeal = ModMenuSkin.Box(
            ModMenuSkin.Teal, ModMenuSkin.Teal.Lightened(0.12f), 1, 0, 0);

        private void BuildCompletionPanels(VBoxContainer completion) => _completionBox = ModMenuSkin.Column(4);
        private void AttachCompletionPanels(VBoxContainer completion)
        {
            BuildCompletionPanels(completion);
            completion.AddChild(_completionBox!);
        }

        private void MarkCompletionNeedsReveal()
        {
            foreach (var row in _completionRows.Values)
            {
                row.NeedsReveal = true;
                if (row.Animation != null && GodotObject.IsInstanceValid(row.Animation)) row.Animation.Kill();
                row.Clip.Visible = false;
                if (!AutomationConfigStore.Settings.ReducedMotion) row.Bar.Value = 0;
            }
        }

        private void OnMenuVisibilityChanged()
        {
            OnFocusPageVisibilityChanged();
            OnSettingsPageVisibilityChanged();
        }

        private void OnFocusPageVisibilityChanged()
        {
            if (_pages[5].IsVisibleInTree())
            {
                if (_game.IsSaveLoaded) RefreshCompletionPanels(StaticGameCache.Get(_game));
            }
            else
            {
                MarkCompletionNeedsReveal();
            }
        }

        private void OnSettingsPageVisibilityChanged()
        {
            if (_pages[2].IsVisibleInTree() && _advanced)
                RevealAdvancedMenu(animate: true);
        }

        private void RefreshCompletionPanels(StaticGameCache cache)
        {
            if (_completionBox == null) return;
            if (_completionCardBody == null && cache.CompletionCategories.Count > 0)
            {
                _completionCardBody = InsetPanel(_completionBox, "");
                _completionCardBody.AddThemeConstantOverride("separation", 10);
            }
            if (_completionCardBody == null) return;
            string[] ids = { "Mining", "MasteryGuild", "Bank", "Attack", "Quests", "Pets", "Achievements" };
            bool reduced = AutomationConfigStore.Settings.ReducedMotion;
            for (int i = 0; i < cache.CompletionCategories.Count; i++)
            {
                var category = cache.CompletionCategories[i];
                if (!_completionRows.TryGetValue(category.Name, out var row))
                {
                    var body = ModMenuSkin.Column(5);
                    _completionCardBody.AddChild(body);
                    string fallbackIconId = i < ids.Length ? "MelvorBase:" + ids[i] : "";
                    var fallback = HudIcons.Get(i >= 5 ? HudIcon.Spark : HudIcon.Check, ModMenuSkin.Amber);
                    var count = MakeReservedRow(
                        cache.SkillById?.GetValueOrDefault(fallbackIconId)?.Icon ?? fallback, category.Name, body);
                    count.CountLabel.AddThemeFontSizeOverride("font_size", 13);

                    var bar = new ProgressBar
                    {
                        ShowPercentage = false,
                        CustomMinimumSize = new Vector2(0, 14),
                        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                        MaxValue = 100,
                        MouseFilter = Control.MouseFilterEnum.Ignore
                    };
                    bar.AddThemeStyleboxOverride("background", CompletionTrackStyle);
                    bar.AddThemeStyleboxOverride("fill", CompletionFillAmber);
                    body.AddChild(bar);
                    var clip = new Control { ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
                    var shine = new ColorRect { Color = new Color(1, 1, 1, 0.24f), MouseFilter = Control.MouseFilterEnum.Ignore };
                    clip.AddChild(shine);
                    bar.AddChild(clip);
                    row = new CompletionRow
                    {
                        Body = body, Count = count, Bar = bar, Clip = clip, Shine = shine
                    };
                    _completionRows[category.Name] = row;
                }
                long max = (long)category.Maximum, current = (long)category.Current;
                double percentValue = max > 0 ? Math.Clamp(100 * category.Current / category.Maximum, 0, 100) : 0;
                bool complete = max > 0 && percentValue >= 99.99;
                if (row.LastComplete != complete)
                {
                    row.LastComplete = complete;
                    Color tint = complete ? ModMenuSkin.Teal : ModMenuSkin.Amber;
                    row.Bar.AddThemeStyleboxOverride("fill", complete ? CompletionFillTeal : CompletionFillAmber);
                    WinterPalette.SetColor(row.Count.CountLabel, "font_color", tint);
                }
                row.Bar.Visible = true;
                if (row.Count.Format == null || row.Count.Target != max)
                {
                    row.Count.Target = max;
                    row.Count.Format = v =>
                    {
                        long p = max > 0 ? (long)Math.Round(Math.Clamp(100.0 * v / max, 0, 100)) : 0;
                        return $"{HudNumber.Format(v)}/{HudNumber.Format(max)} ({p}%)";
                    };
                }
                bool visibleInTree = row.Bar.IsVisibleInTree();
                if (reduced)
                {
                    if (row.Animation != null && GodotObject.IsInstanceValid(row.Animation)) row.Animation.Kill();
                    row.Clip.Visible = false;
                    row.NeedsReveal = false;
                    row.Bar.Value = row.Target = percentValue;
                    row.Count.Counter.Set(current, row.Count.Format);
                    continue;
                }
                if (!visibleInTree)
                {
                    if (row.Animation != null && GodotObject.IsInstanceValid(row.Animation)) row.Animation.Kill();
                    row.Clip.Visible = false;
                    row.NeedsReveal = true;
                    row.Bar.Value = 0;
                    row.Target = percentValue;
                    row.Count.Counter.Set(current, row.Count.Format);
                    continue;
                }
                bool reveal = row.NeedsReveal;
                if (!reveal && Math.Abs(row.Target - percentValue) < 0.0001)
                {
                    row.Count.Counter.Set(current, row.Count.Format, animateOnFirst: true);
                    continue;
                }
                row.NeedsReveal = false;
                row.Target = percentValue;
                row.Clip.Visible = false;
                if (row.Animation != null && GodotObject.IsInstanceValid(row.Animation)) row.Animation.Kill();
                if (reveal)
                {
                    row.Bar.Value = 0;
                    row.Count.Counter.ResetForReveal();
                    ModMenuSkin.RevealText(row.Body, 0.24, 0.25f);
                }
                row.Count.Counter.Set(current, row.Count.Format, animateOnFirst: true);
                row.Animation = row.Bar.CreateTween();
                row.Animation.TweenProperty(row.Bar, "value", percentValue, 0.70)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                if (percentValue > 0)
                {
                    row.Animation.TweenCallback(Callable.From(() =>
                    {
                        float width = Math.Max(row.Bar.Size.X, row.Bar.CustomMinimumSize.X) * (float)(row.Target / 100);
                        row.Clip.Size = new Vector2(width, row.Bar.Size.Y);
                        row.Shine.Size = new Vector2(Math.Min(24, width), row.Bar.Size.Y);
                        row.Shine.Position = new Vector2(-row.Shine.Size.X, 0);
                        row.Clip.Visible = row.Bar.IsVisibleInTree();
                    }));
                    row.Animation.TweenMethod(Callable.From<double>(v => row.Shine.Position =
                        new Vector2((float)(-row.Shine.Size.X + (row.Clip.Size.X + row.Shine.Size.X) * v), 0)), 0d, 1d, 0.35);
                    row.Animation.TweenCallback(Callable.From(() => row.Clip.Visible = false));
                }
            }
        }
    }
}
