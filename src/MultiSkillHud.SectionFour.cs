#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GamesByMalcs.Melvor2;

namespace Melvor2MultiSkill
{
    internal sealed partial class SkillAutomationHost
    {
        private readonly FocusPlanPin? _pinnedFocus;
        private Button? _focusPinButton;
        private HBoxContainer? _focusEstimateRow;
        private Label? _focusEstimateTarget;
        private Label? _focusEstimateValue;
        private string _estimateTargetText = "";
        private string _estimatePrefix = "";
        private double _estimateSeconds;
        private DateTime _estimateUpdatedAt;
        private bool _estimateCanCountdown;
        private DateTime _lastPinnedRefresh;
        private VBoxContainer? _settingsHeader;
        private VBoxContainer? _basicSettings;
        private VBoxContainer? _advancedSettings;
        private LineEdit? _settingsSearch;
        private Button? _basicButton;
        private Button? _advancedButton;
        private Label? _noSettings;
        private bool _advanced => _settingsTab == 2;
        private int _settingsTab;
        private readonly List<(VBoxContainer Section, string Text, Control[] Controls)> _settingEntries = new();
        private Button? _copyDiagnosticsButton;
        private Label? _copyFeedback;
        private Tween? _copyFeedbackTween;

        private void ToggleFocusPin()
        {
            var settings = AutomationConfigStore.Settings;
            settings.FocusPlanPinned = !settings.FocusPlanPinned;
            AutomationConfigStore.SaveUserEdit();
            UpdateFocusPinButton();
            _lastPinnedRefresh = DateTime.MinValue;
            if (settings.FocusPlanPinned) RefreshPinnedFocus();
            else _pinnedFocus?.Hide();
        }

        private void UpdateFocusPinButton()
        {
            if (_focusPinButton == null) return;
            bool pinned = AutomationConfigStore.Settings.FocusPlanPinned;
            _focusPinButton.Text = "";
            _focusPinButton.Icon = HudIcons.Get(HudIcon.Pin, pinned ? ModMenuSkin.Teal : ModMenuSkin.Muted);
            _focusPinButton.TooltipText = pinned ? "Unpin Focus Plan" : "Pin Focus Plan";
            _focusPinButton.AccessibilityName = _focusPinButton.TooltipText;
            ModMenuSkin.Select(_focusPinButton, pinned, accent: ModMenuSkin.Teal);
        }

        private void RefreshFocusEstimate(AutoContext ctx)
        {
            var now = ModClock.UtcNow;
            var live = FocusProgress.DescribeLive(ctx);
            bool targetChanged = !string.Equals(_estimateTargetText, live.Target, StringComparison.Ordinal)
                || _estimateCanCountdown != live.CanCountdown;
            if (targetChanged || (now - _estimateUpdatedAt).TotalSeconds is < 0 or >= 2)
            {
                _estimateTargetText = live.Target;
                _estimatePrefix = live.Prefix;
                _estimateSeconds = live.TotalSeconds;
                _estimateCanCountdown = live.CanCountdown;
                _estimateUpdatedAt = now;
            }
            ApplyFocusEstimateDisplay(live.Summary.Length > 0);
        }

        private void RefreshFocusEstimateCountdown()
        {
            if (_focusEstimateRow is not { Visible: true } || !_estimateCanCountdown) return;
            double elapsed = Math.Max(0, (ModClock.UtcNow - _estimateUpdatedAt).TotalSeconds);
            double remaining = Math.Max(0, _estimateSeconds - elapsed);
            string marker = _estimatePrefix == ">= " ? ">= " : "~";
            ModMenuSkin.SetText(_focusEstimateValue!, marker + FocusProgress.FormatCountdown(remaining));
        }

        private void ApplyFocusEstimateDisplay(bool hasEstimate)
        {
            if (_focusEstimateRow == null || _focusEstimateTarget == null || _focusEstimateValue == null) return;
            if (_focusEstimateRow.Visible != hasEstimate) _focusEstimateRow.Visible = hasEstimate;
            if (!hasEstimate) return;
            string left = string.IsNullOrEmpty(_estimateTargetText) ? "Time estimate" : $"Time estimate · {_estimateTargetText}";
            ModMenuSkin.SetText(_focusEstimateTarget, left);
            if (_estimateCanCountdown)
                RefreshFocusEstimateCountdown();
            else
                ModMenuSkin.SetText(_focusEstimateValue, string.IsNullOrEmpty(_estimatePrefix) ? "Ready" : _estimatePrefix);
        }

        private void RefreshPinnedFocus()
        {
            if (_pinnedFocus == null || !_game.IsSaveLoaded) return;
            var now = ModClock.UtcNow;
            if ((now - _lastPinnedRefresh).TotalSeconds is >= 0 and < 2) return;
            _lastPinnedRefresh = now;
            var settings = AutomationConfigStore.Settings;
            var cache = StaticGameCache.Get(_game);
            var ctx = settings.PreviewOnly ? SkillAutomationEngine.ReadFocusPreview(_game)
                : new AutoContext(cache, settings.AutoPrepare, settings.AutoEatEnabled, settings.KeepOneInBank,
                    settings.AutoOpenOpenables, cache.CachedFocusUpgradeReserve, readOnly: true);
            _pinnedFocus.Update(ctx.Cache, settings.FocusSkillId);
        }

        private void BuildSettingsSearch()
        {
            var page = _pages[2];
            var header = ModMenuSkin.Column(6);
            header.Name = "SettingsPinnedHeader";
            header.Visible = false;
            _root.AddChild(header);
            _root.MoveChild(header, _viewport.GetIndex());
            header.Resized += UpdateViewportHeight;
            _settingsHeader = header;

            _settingsSearch = new LineEdit { PlaceholderText = "Search settings", TooltipText = "Find settings by name or description.",
                AccessibilityName = "Search settings", ClearButtonEnabled = true };
            _settingsSearch.TextChanged += ApplySettingsSearch;
            header.AddChild(_settingsSearch);
            var tabs = ModMenuSkin.Row(5);
            _basicButton = ModMenuSkin.Button("Basic", () => NavigateSettings(0), "Show common display and automation options.");
            _basicButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _graphicsButton = ModMenuSkin.Button("Graphics", () => NavigateSettings(1), "Show theme, effect and performance options.");
            _graphicsButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _advancedButton = ModMenuSkin.Button("Advanced", () => NavigateSettings(2), "Show spending and progress monitoring options.");
            _advancedButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            tabs.AddChild(_basicButton);
            tabs.AddChild(_graphicsButton);
            tabs.AddChild(_advancedButton);
            header.AddChild(tabs);
            _ = new SlidingSelection(tabs, new[] { _basicButton, _graphicsButton, _advancedButton }, ModMenuSkin.TabBox, ModMenuSkin.ChoiceTrack);

            _basicSettings = ModMenuSkin.Column(9);
            _graphicsSettings = ModMenuSkin.Column(9);
            _advancedSettings = ModMenuSkin.Column(9);
            page.AddChild(_basicSettings);
            page.AddChild(_graphicsSettings);
            page.AddChild(_advancedSettings);
            _noSettings = ModMenuSkin.Label("No matching settings", 13, ModMenuSkin.Muted);
            page.AddChild(_noSettings);
        }

        private void RegisterSetting(VBoxContainer section, string title, string help, params Control[] controls)
        {
            if (section.GetParent()?.GetParent() is not { } group
                || group != _basicSettings && group != _graphicsSettings && group != _advancedSettings) return;
            _settingEntries.Add((section, title + " " + help, controls));
        }

        private Tween? _settingsTabTween;
        private readonly List<Control> _revealedAdvancedNodes = new();

        private void KillAdvancedReveal()
        {
            if (_settingsTabTween != null && GodotObject.IsInstanceValid(_settingsTabTween))
                _settingsTabTween.Kill();
            _settingsTabTween = null;
            for (int i = 0; i < _revealedAdvancedNodes.Count; i++)
            {
                if (GodotObject.IsInstanceValid(_revealedAdvancedNodes[i]))
                    _revealedAdvancedNodes[i].Modulate = Colors.White;
            }
            _revealedAdvancedNodes.Clear();
        }

        private void ShowSettingsTab(bool advanced) => ShowSettingsPage(advanced ? 2 : 0);

        /// <summary>0 = Basic, 1 = Graphics, 2 = Advanced.</summary>
        private void ShowSettingsPage(int tab)
        {
            bool changed = _settingsTab != tab;
            _settingsTab = tab;
            if (tab == 1) RefreshGraphicsSettings();
            if (_settingsSearch is { } search) search.Text = "";
            ApplySettingsSearch("", forceReveal: changed);
            RefreshHealth();
        }

        private void ApplySettingsSearch(string search) => ApplySettingsSearch(search, forceReveal: false);

        private void ApplySettingsSearch(string search, bool forceReveal)
        {
            if (_basicSettings == null || _graphicsSettings == null || _advancedSettings == null || _noSettings == null) return;
            bool wasBasicVisible = _basicSettings.Visible;
            bool wasGraphicsVisible = _graphicsSettings.Visible;
            bool wasAdvancedVisible = _advancedSettings.Visible;
            search = search.Trim();
            bool filtering = search.Length > 0;
            bool found = false;
            var newlyShownControls = filtering ? new List<Control>() : null;
            foreach (var (section, match, controls) in _settingEntries)
            {
                string sectionName = MelvorNativeChrome.ReadSectionTitle(section);
                bool show = !filtering || match.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                    || sectionName.Contains(search, StringComparison.CurrentCultureIgnoreCase);
                found |= show;
                foreach (var control in controls)
                {
                    if (show && !control.Visible && newlyShownControls != null)
                        newlyShownControls.Add(control);
                    control.Visible = show;
                }
            }
            foreach (var group in new[] { _basicSettings, _graphicsSettings, _advancedSettings })
                foreach (var panel in group.GetChildren().OfType<PanelContainer>())
                {
                    var section = (VBoxContainer)panel.GetChild(0);
                    var entries = _settingEntries.Where(entry => entry.Section == section);
                    bool showPanel = !filtering || entries.Any(entry => entry.Controls[0].Visible);
                    if (showPanel && !panel.Visible && newlyShownControls != null)
                        newlyShownControls.Add(panel);
                    panel.Visible = showPanel;
                }
            _basicSettings.Visible = filtering || _settingsTab == 0;
            _graphicsSettings.Visible = filtering || _settingsTab == 1;
            _advancedSettings.Visible = filtering || _advanced;
            _noSettings.Visible = filtering && !found;
            ModMenuSkin.SelectTab(_basicButton!, _settingsTab == 0 && !filtering);
            ModMenuSkin.SelectTab(_graphicsButton!, _settingsTab == 1 && !filtering);
            ModMenuSkin.SelectTab(_advancedButton!, _advanced && !filtering);
            if (filtering)
            {
                if (newlyShownControls != null)
                    foreach (var control in newlyShownControls)
                        ModMenuSkin.RevealText(control, 0.20, 0.15f);
                if (_noSettings.Visible) ModMenuSkin.RevealText(_noSettings, 0.22, 0.20f);
                return;
            }
            if (_advanced)
                RevealAdvancedMenu((forceReveal || !wasAdvancedVisible) && !_navigating);
            else if (_settingsTab == 1)
            {
                if (forceReveal || !wasGraphicsVisible)
                    _settingsTabTween = ModMenuSkin.RevealCards(_graphicsSettings, _revealedAdvancedNodes, _settingsTabTween, !_navigating);
            }
            else if (forceReveal || !wasBasicVisible)
                _settingsTabTween = ModMenuSkin.RevealCards(_basicSettings, _revealedAdvancedNodes, _settingsTabTween, !_navigating);
        }

        private void RevealAdvancedMenu(bool animate)
        {
            KillAdvancedReveal();
            if (_advancedSettings == null) return;
            if (!animate || !_advancedSettings.IsVisibleInTree() || AutomationConfigStore.Settings.ReducedMotion)
            {
                _advancedSettings.Modulate = Colors.White;
                return;
            }
            foreach (var row in _walletRows.Values)
            {
                if (row.Row.Visible) row.Counter.ResetForReveal();
            }

            RefreshSpendingPanels();
            _advancedSettings.Modulate = Colors.White;
            _settingsTabTween = _advancedSettings.CreateTween().SetParallel();
            int idx = 0;
            foreach (var panel in _advancedSettings.GetChildren().OfType<PanelContainer>())
            {
                if (!panel.Visible) continue;
                double baseDelay = Math.Min(idx * 0.025, 0.10);
                panel.Modulate = new Color(1f, 1f, 1f, 0.18f);
                _revealedAdvancedNodes.Add(panel);
                _settingsTabTween.TweenProperty(panel, "modulate", Colors.White, 0.24)
                    .SetDelay(baseDelay).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                if (panel.GetChildCount() > 0 && panel.GetChild(0) is VBoxContainer body)
                {
                    int childIdx = 0;
                    foreach (var child in body.GetChildren().OfType<Control>())
                    {
                        if (!child.Visible) continue;
                        child.Modulate = new Color(1f, 1f, 1f, 0.0f);
                        _revealedAdvancedNodes.Add(child);
                        _settingsTabTween.TweenProperty(child, "modulate", Colors.White, 0.22)
                            .SetDelay(baseDelay + Math.Min(childIdx * 0.012, 0.09))
                            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                        childIdx++;
                    }
                }
                idx++;
            }
            _settingsTabTween.Finished += () => _revealedAdvancedNodes.Clear();
        }

        private void KillCopyFeedback()
        {
            if (_copyFeedbackTween != null && GodotObject.IsInstanceValid(_copyFeedbackTween))
                _copyFeedbackTween.Kill();
            _copyFeedbackTween = null;
        }

        private void BuildCompactDiagnostics(VBoxContainer page)
        {
            var backdrop = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            backdrop.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Surface, ModMenuSkin.Border, ModMenuSkin.CardRadius));
            page.AddChild(backdrop);
            var row = ModMenuSkin.Row(8);
            backdrop.AddChild(row);
            var title = ModMenuSkin.Label("Diagnostics", 16, strong: true);
            title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            title.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(title);
            _copyFeedback = ModMenuSkin.Label("Copied", 12, ModMenuSkin.Teal, strong: true);
            _copyFeedback.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            _copyFeedback.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _copyFeedback.Visible = false;
            row.AddChild(_copyFeedback);
            _copyDiagnosticsButton = ModMenuSkin.Button("", () =>
            {
                if (!_game.IsSaveLoaded) return;
                DisplayServer.ClipboardSet(DescribeDiagnostics());
                SetCopyDiagnosticsCopied(true);
            }, "Copy diagnostics");
            _copyDiagnosticsButton.CustomMinimumSize = new Vector2(36, 36);
            _copyDiagnosticsButton.IconAlignment = HorizontalAlignment.Center;
            _copyDiagnosticsButton.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _copyDiagnosticsButton.AccessibilityName = "Copy diagnostics";
            SetCopyDiagnosticsCopied(false);
            row.AddChild(_copyDiagnosticsButton);
        }

        private void SetCopyDiagnosticsCopied(bool copied)
        {
            if (_copyDiagnosticsButton == null) return;
            KillCopyFeedback();
            _copyDiagnosticsButton.Text = "";
            _copyDiagnosticsButton.Icon = HudIcons.Get(copied ? HudIcon.Check : HudIcon.Copy, copied ? ModMenuSkin.Teal : ModMenuSkin.Muted);
            _copyDiagnosticsButton.TooltipText = copied ? "Diagnostics copied" : "Copy the full diagnostics report.";
            ModMenuSkin.Select(_copyDiagnosticsButton, copied);
            if (_copyFeedback == null || !GodotObject.IsInstanceValid(_copyFeedback)) return;
            if (!copied)
            {
                _copyFeedback.Visible = false;
                _copyFeedback.Modulate = Colors.White;
                return;
            }
            _copyFeedback.Visible = true;
            if (!_copyFeedback.IsVisibleInTree() || AutomationConfigStore.Settings.ReducedMotion)
            {
                _copyFeedback.Modulate = Colors.White;
                return;
            }
            _copyFeedback.Modulate = new Color(1f, 1f, 1f, 0.1f);
            var tween = _copyFeedback.CreateTween();
            tween.TweenProperty(_copyFeedback, "modulate", Colors.White, 0.14)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tween.TweenInterval(1.50);
            tween.TweenProperty(_copyFeedback, "modulate", new Color(1f, 1f, 1f, 0f), 0.12)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            tween.Finished += () =>
            {
                _copyFeedbackTween = null;
                if (GodotObject.IsInstanceValid(_copyFeedback))
                {
                    _copyFeedback.Visible = false;
                    _copyFeedback.Modulate = Colors.White;
                }
                if (GodotObject.IsInstanceValid(_copyDiagnosticsButton))
                    SetCopyDiagnosticsCopied(false);
            };
            _copyFeedbackTween = tween;
        }

        private void RefreshSectionFourDiagnostics(bool force = false)
        {
            if (force) SetCopyDiagnosticsCopied(false);
        }

        private string DescribeProduction(StaticGameCache cache)
        {
            var now = ModClock.UtcNow;
            var lines = new List<string> { "Production · last hour" };
            foreach (var skill in SkillAutomationEngine.GetOrderedSkills(_game))
                if (skill.IsEnabled || skill.IsFocusSupply)
                    lines.Add($"{skill.DisplayName} · {cache.Metrics.Report(skill.EntityId, now)}");
            if (lines.Count == 1) lines.Add("No automated skills are active");
            var settings = AutomationConfigStore.Settings;
            var ctx = new AutoContext(cache, settings.AutoPrepare, settings.AutoEatEnabled, settings.KeepOneInBank,
                settings.AutoOpenOpenables, cache.CachedFocusUpgradeReserve, readOnly: true);
            var chains = cache.CachedFocusOverrides.GroupBy(pair => pair.Value.Objective);
            foreach (var chain in chains)
            {
                var bottleneck = chain.FirstOrDefault(pair => !pair.Value.Ready);
                if (bottleneck.Key == null)
                    bottleneck = chain.MaxBy(pair =>
                        pair.Value.Source is { } source ? FocusSupplyPlanner.SourceUnitMs(source) *
                            Math.Max(0, pair.Value.TargetQuantity - (pair.Value.TargetItem is { } item ? ctx.GetUsableItemCount(item) : 0)) : 0);
                string skillName = cache.SkillById.GetValueOrDefault(bottleneck.Key)?.DisplayName?.Text ?? bottleneck.Key;
                var work = bottleneck.Value;
                string supply = work.TargetItem?.DisplayName?.Singular ?? work.ActionName;
                string blocker = work.Ready ? "" : work.DescribeBlocker(ctx);
                string detail = blocker.Length > 0 ? $" · needs {blocker}" : "";
                lines.Add($"Bottleneck · {chain.Key} · {skillName} {(work.Ready ? "working on" : "waiting to provide")} {supply}{detail}");
            }
            return string.Join("\n", lines);
        }
    }

    internal sealed class FocusPlanPin
    {
        private readonly CanvasLayer _layer;
        private readonly PanelContainer _menu;
        private readonly PanelContainer _panel;
        private readonly HBoxContainer _heading;
        private readonly HBoxContainer _skillRow;
        private readonly Label _skillName;
        private PanelContainer? _skillIcon;
        private Texture2D? _skillTexture;
        private string? _skillId;
        private readonly PanelContainer _resourcesPanel;
        private readonly ScrollContainer _resourcesScroll;
        private readonly VBoxContainer _resourcesList;
        // keeps the counts clear of the scroll bar while the list scrolls.
        private readonly MarginContainer _resourcesInset;
        private readonly Label _emptyResources;
        private readonly Dictionary<string, SkillAutomationHost.ReservedResourceRow> _reservedRows = new(StringComparer.Ordinal);
        private readonly List<Rect2> _obstacles = new();
        private readonly List<Vector2> _candidates = new();
        private Action? _onLayoutChanged;
        private bool _updating;
        private bool _hasPosition;
        private Vector2 _lastBounds;
        private bool _dragging;
        private bool _moved;
        private Vector2 _startPointer;
        private Vector2 _startPosition;

        internal PanelContainer Panel => _panel;

        internal FocusPlanPin(CanvasLayer layer, PanelContainer menu, Action unpin)
        {
            _layer = layer;
            _menu = menu;
            _panel = new PanelContainer { Name = "PinnedFocusPlan", Theme = menu.Theme, Visible = false };
            _panel.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Background, ModMenuSkin.OuterBorder,
                radius: ModMenuSkin.ShellRadius, horizontal: 9, vertical: 8));
            MelvorNativeChrome.AttachWindowBevel(_panel, ModMenuSkin.ShellRadius);
            var body = ModMenuSkin.Column(7);
            _panel.AddChild(body);
            var headerBand = MelvorNativeChrome.MakeSectionHeaderBand("Focus Plan", window: true);
            _heading = (HBoxContainer)headerBand.GetChild(0);
            _heading.MouseFilter = Control.MouseFilterEnum.Stop;
            _heading.MouseDefaultCursorShape = Control.CursorShape.Drag;
            _heading.TooltipText = "Drag Focus Plan";
            var unpinButton = ModMenuSkin.Button("", unpin, "Unpin Focus Plan");
            unpinButton.Icon = HudIcons.Get(HudIcon.Pin, ModMenuSkin.Teal);
            unpinButton.IconAlignment = HorizontalAlignment.Center;
            unpinButton.CustomMinimumSize = new Vector2(36, 36);
            unpinButton.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            unpinButton.AccessibilityName = unpinButton.TooltipText;
            ModMenuSkin.Select(unpinButton, true, accent: ModMenuSkin.Teal);
            _heading.AddChild(unpinButton);
            _heading.GuiInput += input => HandleDrag(_heading, input);
            body.AddChild(headerBand);

            _skillRow = ModMenuSkin.Row(7);
            _skillRow.Visible = false;
            _skillName = ModMenuSkin.CompactLabel("", 14, ModMenuSkin.Text, strong: true);
            _skillName.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _skillName.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _skillRow.AddChild(_skillName);
            body.AddChild(_skillRow);

            // Match the resource inset in BuildFocus, including its exact row and counter renderer.
            _resourcesPanel = new PanelContainer();
            _resourcesPanel.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Inset, ModMenuSkin.Border,
                radius: ModMenuSkin.InsetRadius, horizontal: 9, vertical: 7));
            var resources = ModMenuSkin.Column(5);
            resources.AddChild(ModMenuSkin.Label("Reserved Resources", 14, ModMenuSkin.Text, strong: true));
            _resourcesList = ModMenuSkin.Column(4);
            _resourcesScroll = new ScrollContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            _resourcesList.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _resourcesInset = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            _resourcesInset.AddThemeConstantOverride("margin_right", 0);
            _resourcesInset.AddChild(_resourcesList);
            _resourcesScroll.AddChild(_resourcesInset);
            resources.AddChild(_resourcesScroll);
            _emptyResources = ModMenuSkin.Label("Nothing reserved", 13, ModMenuSkin.Muted, wrap: true);
            resources.AddChild(_emptyResources);
            _resourcesPanel.AddChild(resources);
            body.AddChild(_resourcesPanel);
            WinterTheme.Attach(_panel);
            _panel.Resized += OnResized;
            layer.AddChild(_panel);
        }

        internal void SetLayoutCallback(Action onLayoutChanged) => _onLayoutChanged = onLayoutChanged;

        private Vector2 CanvasBounds() => _menu.GetViewportRect().Size / Math.Max(0.01f, _layer.Scale.X);

        private void OnResized()
        {
            if (!_panel.Visible || _updating || _dragging) return;
            EnsureClearPosition(notifySiblingLayout: true);
        }

        internal void Update(StaticGameCache cache, string? focusSkillId)
        {
            _updating = true;
            try
            {
                bool hasSkill = !string.IsNullOrWhiteSpace(focusSkillId);
                _skillRow.Visible = hasSkill;
                if (hasSkill)
                {
                    var entity = cache.SkillById.GetValueOrDefault(focusSkillId!);
                    string? name = entity?.DisplayName?.Text;
                    if (string.IsNullOrWhiteSpace(name)) name = focusSkillId!.Split(':')[^1];
                    var texture = entity?.Icon;
                    if (_skillIcon == null || _skillId != focusSkillId || _skillTexture != texture || _skillName.Text != name)
                    {
                        if (_skillIcon != null) { _skillRow.RemoveChild(_skillIcon); _skillIcon.QueueFree(); }
                        _skillIcon = ModMenuSkin.SkillIcon(texture, name);
                        _skillIcon.MouseFilter = Control.MouseFilterEnum.Ignore;
                        _skillRow.AddChild(_skillIcon);
                        _skillRow.MoveChild(_skillIcon, 0);
                        _skillId = focusSkillId;
                        _skillTexture = texture;
                    }
                    ModMenuSkin.SetText(_skillName, name);
                }

                var holds = SkillAutomationHost.RefreshReservedRowsInto(cache, cache.Bank,
                    cache.CachedFocusUpgradeReserve, _reservedRows, _resourcesList);
                _resourcesScroll.Visible = holds.Count > 0;
                _emptyResources.Visible = holds.Count == 0;
                _panel.Show();
            }
            finally { _updating = false; }

            if (!_dragging) EnsureClearPosition(notifySiblingLayout: true);
        }

        private void CollectObstacles()
        {
            _obstacles.Clear();
            foreach (var p in _layer.GetChildren().OfType<PanelContainer>())
                if (p != _panel && p.Visible) _obstacles.Add(p.GetRect());
        }

        internal const int ScrollBarGap = 6;

        private void EnsureClearPosition(bool notifySiblingLayout)
        {
            if (_dragging) return;
            _updating = true;
            try
            {
                Vector2 bounds = CanvasBounds();
                if (bounds.X <= 0 || bounds.Y <= 0) return;
                float width = Math.Max(1, Math.Min(340, bounds.X - 16));
                if (_panel.CustomMinimumSize.X != width) _panel.CustomMinimumSize = new Vector2(width, 0);
                // Keep even a large reservation list within the viewport; no arbitrary four-item truncation.
                float maxListHeight = Math.Max(28, Math.Min(300, bounds.Y - 136));
                float fullHeight = _resourcesList.GetCombinedMinimumSize().Y;
                float listHeight = Math.Min(fullHeight, maxListHeight);
                // while the list is taller than its box the scroll bar shows on the right; leave its width plus a
                // small gap so it never touches the counts. No gap when everything fits (counts stay aligned as before).
                int gap = fullHeight > maxListHeight + 0.5f
                    ? (int)Math.Ceiling(Math.Max(8f, _resourcesScroll.GetVScrollBar().GetCombinedMinimumSize().X)) + ScrollBarGap : 0;
                if (_resourcesInset.GetThemeConstant("margin_right") != gap)
                    _resourcesInset.AddThemeConstantOverride("margin_right", gap);
                var scrollMin = new Vector2(0, listHeight);
                if (_resourcesScroll.CustomMinimumSize.DistanceSquaredTo(scrollMin) > 0.25f)
                    _resourcesScroll.CustomMinimumSize = scrollMin;
                Vector2 size = _panel.GetCombinedMinimumSize();
                if (_panel.Size.DistanceSquaredTo(size) > 0.25f) _panel.Size = size;

                CollectObstacles();
                bool boundsChanged = _lastBounds.DistanceSquaredTo(bounds) > 0.25f;
                Vector2 chosen;
                if ((!_hasPosition || boundsChanged) && AutomationConfigStore.Settings.FocusPlanPinPosition is { } saved)
                    chosen = new Vector2(saved.X, saved.Y) * bounds;
                else if (_hasPosition)
                    chosen = _panel.Position;
                else
                {
                    const float margin = 12;
                    var menu = _menu.GetRect();
                    chosen = menu.Position.X >= size.X + margin
                        ? new Vector2(menu.Position.X - size.X - margin, Math.Max(margin, menu.Position.Y))
                        : new Vector2(menu.End.X + margin, margin);
                }

                _panel.Position = PinWindowLayout.FindClearPosition(_obstacles, chosen, size, bounds, _candidates);
                _lastBounds = bounds;
                _hasPosition = true;
            }
            finally { _updating = false; }
            if (notifySiblingLayout) _onLayoutChanged?.Invoke();
        }

        private void HandleDrag(Control heading, InputEvent input)
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse)
            {
                if (mouse.Pressed)
                {
                    _dragging = true;
                    _moved = false;
                    _startPointer = heading.GetGlobalTransform() * mouse.Position;
                    _startPosition = _panel.Position;
                }
                else if (_dragging)
                {
                    _dragging = false;
                    if (_moved)
                    {
                        _lastBounds = CanvasBounds();
                        EnsureClearPosition(notifySiblingLayout: true);
                        Vector2 bounds = CanvasBounds();
                        if (bounds.X > 0 && bounds.Y > 0)
                        {
                            Vector2 normalized = _panel.Position / bounds;
                            AutomationConfigStore.Settings.FocusPlanPinPosition = new(normalized.X, normalized.Y);
                            AutomationConfigStore.SaveUserEdit();
                        }
                    }
                }
                heading.AcceptEvent();
            }
            else if (input is InputEventMouseMotion motion && _dragging)
            {
                Vector2 offset = heading.GetGlobalTransform() * motion.Position - _startPointer;
                if (!_moved && offset.LengthSquared() < 16) return;
                _moved = true;
                CollectObstacles();
                _panel.Position = PinWindowLayout.FindClearPosition(_obstacles, _startPosition + offset,
                    _panel.Size, CanvasBounds(), _candidates);
                _hasPosition = true;
                heading.AcceptEvent();
            }
        }

        internal void Hide()
        {
            _dragging = false;
            _panel.Hide();
        }
    }
}
