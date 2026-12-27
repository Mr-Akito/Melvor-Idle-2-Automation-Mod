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
        private VBoxContainer? _graphicsSettings;
        private Button? _graphicsButton;
        private Control? _customThemeEditor;
        private Button[] _themeButtons = Array.Empty<Button>();
        private Button[] _presetButtons = Array.Empty<Button>();
        private Button[] _fontButtons = Array.Empty<Button>();
        private Label? _presetNote;
        private readonly List<Action> _graphicsRefresh = new();

        private static readonly (GraphicsPreset Id, string Name, string Info)[] PresetChoices =
        {
            (GraphicsPreset.Performance, "Performance", "No motion or snow, half as many menu refreshes, 15 FPS in the background."),
            (GraphicsPreset.Balanced, "Balanced", "Smooth motion, light snow, 30 FPS in the background."),
            (GraphicsPreset.Quality, "Quality", "Every effect at full, no background limit.")
        };

        private void BuildGraphicsSettings()
        {
            var s = AutomationConfigStore.Settings;
            var group = _graphicsSettings!;

            var theme = Section(group, "Theme");
            _themeButtons = ChoiceRow(theme, "Color theme", HudThemes.Choices.Select(choice => choice.Name).ToArray(), index =>
            {
                s.HudTheme = HudThemes.Choices[index].Id;
                WinterTheme.Refresh();
            }, "Dark, light, a festive winter with snow and lights, or your own colors, for the menu and every pinned panel.", perRow: 2);
            _customThemeEditor = BuildCustomTheme(theme, s);
            if (HudFonts.HandwrittenAvailable)
                _fontButtons = ChoiceRow(theme, "Menu font", new[] { "Standard", "Handwritten" }, index =>
                {
                    s.HudFont = index == 1 ? HudFonts.Handwritten : HudFonts.Standard;
                    HudFonts.Apply();
                    UpdateViewportHeight();
                }, "The lettering of the mod menu and pinned panels. The game's own screens keep their font.", perRow: 2);

            var menu = Section(group, "Menu");
            var scales = HudSizing.ScaleChoices;
            var scale = Choose(menu, "Menu scale", scales.Select(percent => percent == 0 ? "Match display DPI" : $"{percent}%").ToArray(),
                Array.IndexOf(scales, s.HudScalePercent), index =>
                {
                    s.HudScalePercent = scales[index];
                    _hud.UpdateLayout();
                    UpdateViewportHeight();
                }, "Change the mod menu and pinned panel size.");
            _graphicsRefresh.Add(() => SelectQuietly(scale, Array.IndexOf(scales, s.HudScalePercent)));
            GraphicsChoice(menu, "Menu refresh", GraphicsOptions.RefreshChoices, value => value switch
            {
                500 => "Fast (0.5 s)", 750 => "Normal (0.75 s)", 1500 => "Relaxed (1.5 s)", _ => "Slow (3 s)"
            }, () => s.MenuRefreshMs, value => s.MenuRefreshMs = value,
                "How often the open menu updates its text and counts. Slower uses less CPU. Automation itself always runs at full speed.");

            var quality = Section(group, "Effects and Performance");
            _presetButtons = ChoiceRow(quality, "Preset", PresetChoices.Select(choice => choice.Name).ToArray(), index =>
            {
                GraphicsOptions.Apply(s, PresetChoices[index].Id);
                WinterTheme.Refresh();
                BackgroundFrameLimit.Sync();
                RefreshRunningProgress();
            }, "Sets the options below. The theme and the game's own display options are not changed.", perRow: 3);
            _presetNote = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
            quality.AddChild(_presetNote);
            GraphicsSwitch(quality, "Reduce animations", () => s.ReducedMotion, value => { s.ReducedMotion = value; WinterTheme.Refresh(); },
                "Update counters and change pages without transitions, and hold the snow still.");
            GraphicsSwitch(quality, "Smooth progress bars", () => s.SmoothProgressBars, value => { s.SmoothProgressBars = value; RefreshRunningProgress(); },
                "On: action bars move every frame. Off: they step four times a second, which uses less CPU.");
            GraphicsSwitch(quality, "Button hover effects", () => s.HoverEffects, value => s.HoverEffects = value,
                "Fade buttons brighter under the pointer and darker when pressed.");
            GraphicsSwitch(quality, "Snow and ice on windows", () => s.FrostEdges, value => { s.FrostEdges = value; WinterTheme.Refresh(); },
                "Snow that settles on the windows and pins, icicles and holly, in the Glacier Winter theme.");
            GraphicsSwitch(quality, "String lights", () => s.HolidayLights, value => { s.HolidayLights = value; WinterTheme.Refresh(); },
                "Colored lights along the menu and pinned windows in the Glacier Winter theme.");
            GraphicsChoice(quality, "Falling snow", GraphicsOptions.SnowChoices, value => value switch
            {
                0 => "None", 35 => "Light", 70 => "Medium", _ => "Full"
            }, () => s.SnowDensity, value => { s.SnowDensity = value; WinterTheme.Refresh(); }, "Snow in the Glacier Winter theme.");
            GraphicsChoice(quality, "Frame limit in the background", GraphicsOptions.BackgroundCaps, value => value == 0 ? "Same as in front" : $"{value} FPS",
                () => s.BackgroundFpsCap, value => { s.BackgroundFpsCap = value; BackgroundFrameLimit.Sync(); },
                "Draw fewer frames while another window is in front, for less GPU use and heat. Skills keep their full speed, and the normal limit returns when you click the game.");

            BuildGameDisplaySettings(group);
            RefreshGraphicsSettings();
        }

        private void BuildGameDisplaySettings(VBoxContainer group)
        {
            var section = Section(group, "Game Display");
            if (GraphicsOptions.GameDisplay() == null)
            {
                section.AddChild(ModMenuSkin.Label("The game's display options are not available yet. They are also in the game's own settings.", 12, ModMenuSkin.Muted, wrap: true));
                return;
            }
            section.AddChild(ModMenuSkin.Label("The game's own options, shared with its Settings menu.", 12, ModMenuSkin.Muted, wrap: true));
            void With(Action<GamesByMalcs.Melvor2.Settings.DisplaySettings> apply)
            {
                if (GraphicsOptions.GameDisplay() is { } display) apply(display);
            }
            GraphicsChoice(section, "Frame limit", GraphicsOptions.FrameLimits, value => value == 0 ? "Unlimited" : $"{value} FPS",
                () => GraphicsOptions.GameDisplay()?.MaxFPS ?? 60, value => With(display => display.MaxFPS = value),
                "The most frames the game draws each second. Lower values reduce GPU use, heat and noise.", unit: " FPS");
            GraphicsSwitch(section, "Vertical sync", () => GraphicsOptions.GameDisplay()?.VSync == true, value => With(display => display.VSync = value),
                "Match frames to the monitor so moving graphics do not tear.");
            GraphicsChoice(section, "Edge smoothing (MSAA)", new[] { 0, 1, 2, 3 }, value => value == 0 ? "Off" : $"{1 << value}x",
                () => GraphicsOptions.GameDisplay()?.MsaaLevel ?? 0, value => With(display => display.MsaaLevel = value),
                "Smoother edges in the game's graphics. Higher values need more GPU power and memory.");
            GraphicsSwitch(section, "Game particle effects", () => GraphicsOptions.GameDisplay()?.ParticleEffects == true, value => With(display => display.ParticleEffects = value),
                "Particles the game draws, such as sparks and hits.");
            GraphicsSwitch(section, "Game animations", () => GraphicsOptions.GameDisplay()?.Animations == true, value => With(display => display.Animations = value),
                "Animated pictures in the game's own screens.");
        }

        private void GraphicsSwitch(VBoxContainer section, string title, Func<bool> read, Action<bool> write, string info)
        {
            var control = Switch(section, title, read(), value => { write(value); RefreshGraphicsSettings(); }, info);
            _graphicsRefresh.Add(() => { if (control.ButtonPressed != read()) control.SetPressedNoSignal(read()); });
        }

        private void GraphicsChoice(VBoxContainer section, string title, int[] values, Func<int, string> name, Func<int> read, Action<int> write, string info, string? unit = null)
        {
            var box = Choose(section, title, values.Select(name).ToArray(), Array.IndexOf(values, GraphicsOptions.Nearest(values, read())), index =>
            {
                // An extra last entry shows a value set in the game's own menu that this list does not have; choosing it changes nothing.
                if (index < values.Length) write(values[index]);
                RefreshGraphicsSettings();
            }, info);
            _graphicsRefresh.Add(() =>
            {
                int current = read(), index = Array.IndexOf(values, current);
                if (index < 0)
                {
                    string text = current + (unit ?? "");
                    if (box.ItemCount == values.Length) box.AddItem(text);
                    else if (box.GetItemText(values.Length) != text) box.SetItemText(values.Length, text);
                    index = values.Length;
                }
                else if (box.ItemCount > values.Length) box.RemoveItem(values.Length);
                SelectQuietly(box, index);
            });
        }

        /// <summary>A set of equal buttons for a choice where every option should be visible at once.</summary>
        private Button[] ChoiceRow(VBoxContainer section, string title, string[] names, Action<int> apply, string info, int perRow)
        {
            var caption = ModMenuSkin.Label(title, 12, ModMenuSkin.Muted);
            section.AddChild(caption);
            var grid = new GridContainer { Columns = perRow, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 0);
            grid.AddThemeConstantOverride("v_separation", 0);
            var buttons = new Button[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                buttons[i] = ModMenuSkin.Button(names[i], () => { apply(index); Commit(); RefreshGraphicsSettings(); }, info);
                buttons[i].SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                buttons[i].AccessibilityName = $"{title}: {names[i]}";
                grid.AddChild(buttons[i]);
            }
            section.AddChild(grid);
            _ = new SlidingSelection(grid, buttons, ModMenuSkin.ChoiceBox, ModMenuSkin.ChoiceTrack);
            RegisterSetting(section, title, info + " " + string.Join(" ", names), caption, grid);
            return buttons;
        }

        private Control BuildCustomTheme(VBoxContainer section, AutomationSettings s)
        {
            var editor = ModMenuSkin.Column(6);
            editor.Name = "CustomThemeEditor";
            void Row(string title, string[] swatches, Func<string> read, Action<string> write, string fallback)
            {
                var head = ModMenuSkin.Row(8);
                var caption = ModMenuSkin.Label(title, 12, ModMenuSkin.Muted);
                caption.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                head.AddChild(caption);
                var input = new LineEdit
                {
                    Text = read(), MaxLength = 7, CustomMinimumSize = new Vector2(104, 32), Alignment = HorizontalAlignment.Right,
                    PlaceholderText = "#rrggbb", AccessibilityName = $"Custom theme {title.ToLowerInvariant()} color",
                    TooltipText = "Type any color as #rrggbb, or pick one below."
                };
                head.AddChild(input);
                editor.AddChild(head);
                var row = ModMenuSkin.Row(6);
                var chips = new List<(Button Button, string Hex)>();
                void Set(string value)
                {
                    string hex = HudThemes.NormalizeHex(value, read());
                    if (hex != read())
                    {
                        write(hex);
                        WinterTheme.Refresh();
                        Commit();
                    }
                    RefreshGraphicsSettings();
                }
                foreach (string hex in swatches)
                {
                    var chip = new Button { CustomMinimumSize = new Vector2(0, 28), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                        MouseDefaultCursorShape = Control.CursorShape.PointingHand, AccessibilityName = $"{title} {hex}", TooltipText = hex };
                    chip.Pressed += () => Set(hex);
                    // Swatches show the colour itself in every theme, so their boxes are not registered with the palette.
                    foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed" })
                        chip.AddThemeStyleboxOverride(state, Swatch(new Color(hex), state != "normal"));
                    row.AddChild(chip);
                    chips.Add((chip, hex));
                }
                input.TextSubmitted += Set;
                input.FocusExited += () => Set(input.Text);
                editor.AddChild(row);
                _graphicsRefresh.Add(() =>
                {
                    string current = read();
                    if (!input.HasFocus() && input.Text != current || HudThemes.NormalizeHex(input.Text, "") != current && !input.HasFocus()) input.Text = current;
                    foreach (var (button, hex) in chips)
                    {
                        string mark = hex == current ? "\u2713" : "";
                        if (button.Text != mark) button.Text = mark;
                        var ink = HudThemes.Luminance(new Color(hex)) > 0.18f ? Colors.Black : Colors.White;
                        foreach (string name in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
                            if (!button.HasThemeColorOverride(name)) button.AddThemeColorOverride(name, ink);
                    }
                });
            }
            Row("Background", HudThemes.BackgroundSwatches, () => s.CustomThemeBackground, value => s.CustomThemeBackground = value, HudThemes.DefaultCustomBackground);
            Row("Accent", HudThemes.AccentSwatches, () => s.CustomThemeAccent, value => s.CustomThemeAccent = value, HudThemes.DefaultCustomAccent);
            editor.AddChild(ModMenuSkin.Label("Text colors adjust themselves so they stay readable on any background.", 12, ModMenuSkin.Muted, wrap: true));
            section.AddChild(editor);
            return editor;
        }

        private static StyleBoxFlat Swatch(Color color, bool raised)
        {
            var edge = HudThemes.Luminance(color) > 0.18f ? Colors.Black : Colors.White;
            int width = raised ? 2 : 1;
            var box = new StyleBoxFlat { BgColor = color, BorderColor = color.Lerp(edge, raised ? 0.75f : 0.35f) };
            box.SetBorderWidthAll(width);
            box.SetCornerRadiusAll(ModMenuSkin.ControlRadius);
            return box;
        }

        private void RefreshGraphicsSettings()
        {
            if (_graphicsSettings == null) return;
            var s = AutomationConfigStore.Settings;
            for (int i = 0; i < _themeButtons.Length; i++)
                ModMenuSkin.SelectChoice(_themeButtons[i], HudThemes.Choices[i].Id == s.HudTheme);
            for (int i = 0; i < _fontButtons.Length; i++)
                ModMenuSkin.SelectChoice(_fontButtons[i], i == 1 == (s.HudFont == HudFonts.Handwritten));
            if (_customThemeEditor != null && _customThemeEditor.Visible != (s.HudTheme == HudThemes.Custom))
            {
                _customThemeEditor.Visible = s.HudTheme == HudThemes.Custom;
                if (_customThemeEditor.Visible) HudMotion.Enter(_customThemeEditor, new Vector2(0, -14));
            }
            var preset = GraphicsOptions.Detect(s);
            for (int i = 0; i < _presetButtons.Length; i++)
                ModMenuSkin.SelectChoice(_presetButtons[i], PresetChoices[i].Id == preset);
            if (_presetNote != null)
                ModMenuSkin.SetText(_presetNote, preset == GraphicsPreset.Custom ? "Custom: the options below differ from the presets."
                    : PresetChoices[(int)preset].Info);
            foreach (var refresh in _graphicsRefresh) refresh();
        }
    }
}
