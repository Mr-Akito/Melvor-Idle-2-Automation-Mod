#nullable enable
using System;
using System.Globalization;
using System.Threading;
using GamesByMalcs.Melvor2;
using Godot;
using Melvor2MultiSkillMod.Automation;

namespace Melvor2MultiSkill
{
    /// <summary>
    /// Theme-matched modal confirmation dialog ("question box") prompting the player when a newer
    /// GitHub release is available, showing download/SHA-256 verification progress and restarting cleanly.
    /// </summary>
    internal sealed class ModUpdateDialog
    {
        private readonly CanvasLayer _layer;
        private readonly PanelContainer _menu;
        private readonly Func<Game?> _gameProvider;
        private readonly Func<string> _modDirProvider;
        private readonly Action? _onChanged;

        private readonly Control _overlay;
        private readonly ColorRect _scrim;
        private readonly PanelContainer _card;
        private readonly Label _headerBadgeText;
        private readonly Label _versionLine;
        private readonly Label _packageLine;
        private readonly Label _questionLabel;
        private readonly ScrollContainer _notesScroll;
        private readonly VBoxContainer _notesBox;
        private readonly Label _notesLabel;
        private readonly ProgressBar _progressBar;
        private readonly Label _statusLabel;
        private readonly Button _closeButton;
        private readonly Button _installButton;
        private readonly Button _gitHubButton;
        private readonly Button _skipButton;
        private readonly Button _laterButton;

        private ModUpdateInfo? _update;
        private CancellationTokenSource? _installCts;
        private bool _installing;
        private bool _exiting;
        private bool _relayouting;

        internal ModUpdateDialog(
            CanvasLayer layer,
            PanelContainer menu,
            Func<Game?> gameProvider,
            Func<string> modDirProvider,
            Action? onChanged = null)
        {
            _layer = layer;
            _menu = menu;
            _gameProvider = gameProvider;
            _modDirProvider = modDirProvider;
            _onChanged = onChanged;

            _overlay = new Control
            {
                Name = "ModUpdateDialogOverlay",
                Visible = false,
                MouseFilter = Control.MouseFilterEnum.Stop
            };
            _scrim = new ColorRect
            {
                Name = "ModUpdateDialogScrim",
                Color = new Color(0.03f, 0.025f, 0.025f, 0.56f),
                MouseFilter = Control.MouseFilterEnum.Stop
            };
            _overlay.AddChild(_scrim);

            _card = new PanelContainer
            {
                Name = "ModUpdateDialogCard",
                Theme = menu.Theme,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                CustomMinimumSize = new Vector2(426, 0),
                MouseFilter = Control.MouseFilterEnum.Stop
            };
            _card.AddThemeStyleboxOverride("panel", ModMenuSkin.Box(
                ModMenuSkin.Background, ModMenuSkin.OuterBorder,
                radius: ModMenuSkin.ShellRadius, horizontal: 12, vertical: 11));
            _overlay.AddChild(_card);

            var body = ModMenuSkin.Column(8);
            _card.AddChild(body);

            var headerBand = MelvorNativeChrome.MakeSectionHeaderBand("Mod Update Available", window: true);
            var bandRow = (HBoxContainer)headerBand.GetChild(0);
            var badgeIcon = new PanelContainer
            {
                CustomMinimumSize = new Vector2(22, 22),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            badgeIcon.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(
                ModMenuSkin.SkillTileFill, ModMenuSkin.SectionDividerBorder, ModMenuSkin.SmallRadius, 3, 3));
            badgeIcon.AddChild(ModMenuSkin.Icon(HudIcons.Get(HudIcon.Spark, ModMenuSkin.FocusAccent), 14));
            bandRow.AddChild(badgeIcon);
            bandRow.MoveChild(badgeIcon, 0);

            _headerBadgeText = ModMenuSkin.CompactLabel("NEW", 11, ModMenuSkin.Teal, strong: true);
            _headerBadgeText.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            bandRow.AddChild(_headerBadgeText);

            _closeButton = ModMenuSkin.Button("", OnLaterPressed, "Close update prompt");
            _closeButton.Icon = HudIcons.Get(HudIcon.Close, ModMenuSkin.Muted);
            _closeButton.IconAlignment = HorizontalAlignment.Center;
            _closeButton.CustomMinimumSize = new Vector2(32, 32);
            _closeButton.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _closeButton.AccessibilityName = "Close update prompt";
            bandRow.AddChild(_closeButton);
            body.AddChild(headerBand);

            var summaryCard = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            summaryCard.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(
                ModMenuSkin.Inset, ModMenuSkin.Border, ModMenuSkin.InsetRadius, 10, 8));
            body.AddChild(summaryCard);

            var summaryCol = ModMenuSkin.Column(3);
            summaryCard.AddChild(summaryCol);
            _versionLine = ModMenuSkin.Label("", 15, ModMenuSkin.FocusAccent, wrap: true, strong: true);
            _packageLine = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
            summaryCol.AddChild(_versionLine);
            summaryCol.AddChild(_packageLine);

            _questionLabel = ModMenuSkin.Label("", 13, ModMenuSkin.Text, wrap: true);
            body.AddChild(_questionLabel);

            var notesPanel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            notesPanel.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(
                ModMenuSkin.Surface, ModMenuSkin.Border, ModMenuSkin.CardRadius, 10, 8));
            body.AddChild(notesPanel);

            var notesHeaderAndBody = ModMenuSkin.Column(4);
            notesPanel.AddChild(notesHeaderAndBody);
            notesHeaderAndBody.AddChild(ModMenuSkin.Label("What's New", 12, ModMenuSkin.Amber, strong: true));

            _notesScroll = new ScrollContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
                VerticalScrollMode = ScrollContainer.ScrollMode.Auto
            };
            notesHeaderAndBody.AddChild(_notesScroll);

            _notesBox = ModMenuSkin.Column(2);
            _notesBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _notesScroll.AddChild(_notesBox);
            _notesLabel = ModMenuSkin.Label("", 12, ModMenuSkin.Text, wrap: true);
            _notesLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _notesBox.AddChild(_notesLabel);

            _progressBar = new ProgressBar
            {
                MinValue = 0,
                MaxValue = 1,
                Value = 0,
                Step = 0.001,
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(0, 8),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                Visible = false
            };
            _progressBar.AddThemeStyleboxOverride("background",
                ModMenuSkin.Box(ModMenuSkin.ProgressTrack, ModMenuSkin.ProgressTrackBorder, 2, 0, 0));
            _progressBar.AddThemeStyleboxOverride("fill",
                ModMenuSkin.Box(ModMenuSkin.Teal, ModMenuSkin.Teal, 2, 0, 0));
            body.AddChild(_progressBar);

            _statusLabel = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
            _statusLabel.Visible = false;
            body.AddChild(_statusLabel);

            var actions = ModMenuSkin.Row(7);
            actions.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            body.AddChild(actions);

            _laterButton = ModMenuSkin.Button("Later", OnLaterPressed, "Remind me later.");
            _laterButton.CustomMinimumSize = new Vector2(68, 36);
            actions.AddChild(_laterButton);

            _skipButton = ModMenuSkin.Button("Skip", OnSkipPressed, "Skip notifications for this update version.");
            _skipButton.CustomMinimumSize = new Vector2(78, 36);
            actions.AddChild(_skipButton);

            _gitHubButton = ModMenuSkin.Button("GitHub", OnOpenGitHubPressed, "Open release notes in your browser.");
            _gitHubButton.CustomMinimumSize = new Vector2(76, 36);
            actions.AddChild(_gitHubButton);

            var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
            actions.AddChild(spacer);

            _installButton = ModMenuSkin.Button("Install & Restart", OnInstallPressed,
                "Download update, verify SHA-256 checksums, save cleanly, and restart Melvor Idle 2.");
            _installButton.CustomMinimumSize = new Vector2(142, 36);
            ModMenuSkin.Select(_installButton, true, accent: ModMenuSkin.Teal);
            actions.AddChild(_installButton);

            WinterTheme.Attach(_card);
            MelvorNativeChrome.AttachWindowBevel(_card, ModMenuSkin.ShellRadius);
            _card.Resized += Relayout;
            _card.MinimumSizeChanged += Relayout;
            _questionLabel.Resized += Relayout;
            _layer.AddChild(_overlay);
        }

        internal bool IsVisible => GodotObject.IsInstanceValid(_overlay) && _overlay.Visible;
        internal bool IsInstalling => _installing;
        internal ModUpdateInfo? CurrentUpdate => _update;

        internal void ShowUpdate(ModUpdateInfo update)
        {
            if (!GodotObject.IsInstanceValid(_overlay) || !GodotObject.IsInstanceValid(_card)) return;
            _update = update;
            _exiting = false;
            _installing = false;
            _installCts?.Cancel();
            _installCts?.Dispose();
            _installCts = null;

            _card.Theme = _menu.Theme;
            ModMenuSkin.SetText(_headerBadgeText, $"v{update.Version}");
            ModMenuSkin.SetText(_versionLine, $"Installed {ModVersion.Display}  ->  Latest v{update.Version}");
            string sizeLabel = update.ZipSizeBytes > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", update.ZipSizeBytes / (1024.0 * 1024.0))
                : "Verified archive";
            ModMenuSkin.SetText(_packageLine, $"{update.ZipName} · {sizeLabel} · SHA-256 verified");
            ModMenuSkin.SetText(_questionLabel,
                $"Download Melvor Idle 2 Automation Mod v{update.Version}, verify checksums, and restart the game to install?");
            ModMenuSkin.SetText(_notesLabel, update.NotesSummary);
            _skipButton.Text = $"Skip v{update.Version}";

            _progressBar.Visible = false;
            _progressBar.Value = 0;
            _statusLabel.Visible = false;
            ModMenuSkin.SetText(_statusLabel, "");
            SetButtonsEnabled(true);

            _overlay.Visible = true;
            _overlay.MoveToFront();
            _card.Size = new Vector2(456, 1);
            Relayout();
            Callable.From(Relayout).CallDeferred();
            WinterTheme.Refresh();
            HudMotion.Restore(_card);
            HudMotion.Enter(_card, new Vector2(0, -14), 0.96f);
            HudMotion.Run(_scrim, "scrim", HudMotion.EnterSeconds, t => _scrim.Modulate = new Color(1, 1, 1, HudMotion.Decelerate(t)));
        }

        internal void Hide(bool immediate = false)
        {
            if (!GodotObject.IsInstanceValid(_overlay) || !_overlay.Visible) return;
            if (_installing)
            {
                _installCts?.Cancel();
                _installing = false;
            }
            if (immediate || !HudMotion.Enabled)
            {
                HudMotion.Cancel(_scrim, "scrim");
                _scrim.Modulate = Colors.White;
                HudMotion.Restore(_card);
                _overlay.Visible = false;
                _exiting = false;
                return;
            }
            if (_exiting) return;
            _exiting = true;
            float startAlpha = _scrim.Modulate.A;
            HudMotion.Run(_scrim, "scrim", HudMotion.ExitSeconds, t => _scrim.Modulate = new Color(1, 1, 1, startAlpha * (1f - HudMotion.Accelerate(t))));
            HudMotion.Exit(_card, new Vector2(0, -8), 0.96f, () =>
            {
                _exiting = false;
                if (GodotObject.IsInstanceValid(_overlay))
                    _overlay.Visible = false;
            });
        }

        internal void Relayout()
        {
            if (_relayouting || !GodotObject.IsInstanceValid(_overlay) || !_overlay.Visible || !GodotObject.IsInstanceValid(_card))
                return;
            Vector2 viewport = _menu.GetViewportRect().Size;
            float scale = Math.Max(0.01f, _layer.Scale.X);
            Vector2 bounds = viewport / scale;
            if (bounds.X <= 0 || bounds.Y <= 0) return;

            _relayouting = true;
            try
            {
                _overlay.Position = Vector2.Zero;
                _overlay.Size = bounds;
                _scrim.Position = Vector2.Zero;
                _scrim.Size = bounds;

                float targetWidth = Math.Clamp(456f, 280f, Math.Max(280f, bounds.X - 24f));
                _card.CustomMinimumSize = new Vector2(targetWidth, 0);

                // Ensure wrapped children have a horizontal width before measuring height.
                float maxCardHeight = Math.Max(220f, bounds.Y - 24f);
                float maxNotesHeight = Math.Clamp(maxCardHeight - 230f, 48f, 140f);
                bool sortedWidth = _questionLabel.Size.X >= 120f;
                float notesNeed = sortedWidth ? _notesBox.GetCombinedMinimumSize().Y + 4f : maxNotesHeight;
                float notesHeight = Math.Min(Math.Max(48f, notesNeed), maxNotesHeight);
                _notesScroll.CustomMinimumSize = new Vector2(0, notesHeight);

                if (sortedWidth)
                {
                    Vector2 cardSize = _card.GetCombinedMinimumSize();
                    if (cardSize.Y > maxCardHeight)
                    {
                        float trim = cardSize.Y - maxCardHeight;
                        float tightened = Math.Max(36f, notesHeight - trim);
                        _notesScroll.CustomMinimumSize = new Vector2(0, tightened);
                        cardSize = _card.GetCombinedMinimumSize();
                    }
                    if (_card.Size.DistanceSquaredTo(cardSize) > 0.25f)
                        _card.Size = cardSize;
                    _card.Position = HudSizing.ClampPosition((bounds - cardSize) * 0.5f, bounds, cardSize);
                }
                else
                {
                    Vector2 provisional = new(targetWidth, Math.Min(320f, maxCardHeight));
                    if (_card.Size.DistanceSquaredTo(provisional) > 0.25f)
                        _card.Size = provisional;
                    _card.Position = HudSizing.ClampPosition((bounds - provisional) * 0.5f, bounds, provisional);
                    Callable.From(Relayout).CallDeferred();
                }
            }
            finally
            {
                _relayouting = false;
            }
        }

        internal void Dispose()
        {
            _installCts?.Cancel();
            _installCts?.Dispose();
            _installCts = null;
            if (GodotObject.IsInstanceValid(_overlay))
                _overlay.QueueFree();
        }

        private void OnLaterPressed()
        {
            if (_installing)
            {
                _installCts?.Cancel();
                return;
            }
            Hide();
        }

        private void OnSkipPressed()
        {
            if (_installing || _update == null) return;
            ModController.Config.SkippedUpdateVersion = _update.Version;
            ModController.SaveConfig(userInitiated: true);
            _onChanged?.Invoke();
            Hide();
        }

        private void OnOpenGitHubPressed()
        {
            if (_update == null || !ModUpdater.IsTrustedGitHubUrl(_update.HtmlUrl)) return;
            try { OS.ShellOpen(_update.HtmlUrl); } catch { }
        }

        private void OnInstallPressed() => BeginInstall();

        internal async void BeginInstall()
        {
            if (_installing || _update == null) return;
            string modDir = _modDirProvider();
            if (string.IsNullOrWhiteSpace(modDir))
            {
                ShowError("Could not determine Melvor2Mods installation directory.");
                return;
            }

            _installing = true;
            var update = _update;
            _installCts?.Cancel();
            _installCts?.Dispose();
            _installCts = new CancellationTokenSource();
            var ct = _installCts.Token;

            SetButtonsEnabled(false);
            _laterButton.Disabled = false;
            _laterButton.Text = "Cancel";
            _progressBar.Visible = true;
            _progressBar.Value = 0.03;
            _statusLabel.Visible = true;
            WinterPalette.SetColor(_statusLabel, "font_color", ModMenuSkin.Teal);
            ModMenuSkin.SetText(_statusLabel, $"Preparing update v{update.Version}...");
            Relayout();

            try
            {
                var staged = await ModUpdater.DownloadAndVerifyAsync(
                    update,
                    modDir,
                    (fraction, message) => Callable.From(() =>
                    {
                        if (!GodotObject.IsInstanceValid(_overlay)) return;
                        _progressBar.Value = Math.Clamp(fraction, 0.0, 1.0);
                        ModMenuSkin.SetText(_statusLabel, message);
                    }).CallDeferred(),
                    ct);

                if (!GodotObject.IsInstanceValid(_overlay)) return;
                _progressBar.Value = 1.0;
                WinterPalette.SetColor(_statusLabel, "font_color", ModMenuSkin.Teal);
                ModMenuSkin.SetText(_statusLabel, "Saving character and launching installer...");
                _laterButton.Disabled = true;

                // Clear any skipped flag on confirmed install.
                if (string.Equals(ModController.Config.SkippedUpdateVersion, update.Version, StringComparison.OrdinalIgnoreCase))
                {
                    ModController.Config.SkippedUpdateVersion = string.Empty;
                    ModController.SaveConfig(userInitiated: true);
                }

                ModUpdater.LaunchSelfInstallerAndExit(staged, _gameProvider(), modDir);
            }
            catch (OperationCanceledException)
            {
                if (!GodotObject.IsInstanceValid(_overlay)) return;
                _installing = false;
                SetButtonsEnabled(true);
                _laterButton.Text = "Later";
                _progressBar.Visible = false;
                WinterPalette.SetColor(_statusLabel, "font_color", ModMenuSkin.Muted);
                ModMenuSkin.SetText(_statusLabel, "Update download canceled.");
                _statusLabel.Visible = true;
                Relayout();
            }
            catch (Exception ex)
            {
                if (!GodotObject.IsInstanceValid(_overlay)) return;
                ShowError($"Update failed: {ex.Message}");
            }
        }

        private void ShowError(string message)
        {
            _installing = false;
            SetButtonsEnabled(true);
            _laterButton.Text = "Later";
            _progressBar.Visible = false;
            _statusLabel.Visible = true;
            WinterPalette.SetColor(_statusLabel, "font_color", ModMenuSkin.Red);
            ModMenuSkin.SetText(_statusLabel, message);
            Relayout();
        }

        private void SetButtonsEnabled(bool enabled)
        {
            _installButton.Disabled = !enabled;
            _skipButton.Disabled = !enabled;
            _gitHubButton.Disabled = !enabled;
            _closeButton.Disabled = !enabled;
        }
    }
}
