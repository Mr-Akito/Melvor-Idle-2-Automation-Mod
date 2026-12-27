#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Entities.Astrology;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Farming;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Ranching;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using GamesByMalcs.Melvor2.Components.Experience;

namespace Melvor2MultiSkill
{
    internal static class ModMenuSkin
    {
        // Melvor Idle 2 Dark Espresso tokens (matched directly to modal_panel_container, panel_body_2,
        // panel_header_1, default_panel_1_detail, OutlineToggleButton8x, and panel_flat_progress_bar_bg).
        internal static readonly Color Background = new("#161210");
        internal static readonly Color Surface = new("#221c1a");
        internal static readonly Color HeaderSurface = new("#2d2623");
        internal static readonly Color Inset = new("#1b1715");
        internal static readonly Color ControlFill = new("#252422");
        internal static readonly Color ControlHover = new("#373330");
        internal static readonly Color Border = new("#524943");
        internal static readonly Color OuterBorder = new("#6e6259");
        internal static readonly Color ControlBorder = new("#4a4945");
        internal static readonly Color ControlHoverBorder = new("#8d8c86");
        internal static readonly Color SectionDividerBorder = new("#66563d");
        internal static readonly Color Text = new("#ece5d8");
        internal static readonly Color Muted = new("#a89e90");
        internal static readonly Color Amber = new("#e8bd62");
        internal static readonly Color Teal = new("#6cd49d");
        internal static readonly Color ActiveBtnFill = new("#1b3b19");
        internal static readonly Color ActiveBtnBorder = new("#419e3d");
        internal static readonly Color ActiveBtnHoverFill = new("#275124");
        internal static readonly Color ActiveBtnHoverBorder = new("#4ab745");
        internal static readonly Color ActiveBtnPressedFill = new("#152e14");
        internal static readonly Color ActiveBtnInk = new("#c8f5cd");
        internal static readonly Color Red = new("#eb8b88");
        internal static readonly Color FocusAccent = new("#c9b5eb");
        internal static readonly Color FocusButtonAccent = new("#efc15d");
        internal static readonly Color HitpointsBorder = new("#b44d4e");
        internal static readonly Color GearAccent = new("#87ccf0");
        internal static readonly Color HelperAccent = new("#e6b173");
        internal static readonly Color ProgressTrack = new("#111110");
        internal static readonly Color ProgressTrackBorder = new("#50483d");
        internal static readonly Color ExperienceAccent = new("#4bb8cf");
        internal static readonly Color ScrollTrack = new("#191513");
        internal static readonly Color ScrollGrabber = new("#6e635c");
        internal static readonly Color ScrollGrabberHighlight = new("#857970");
        internal static readonly Color SkillTileFill = new("#171412");
        internal static readonly Color SkillTileBorder = new("#524943");
        internal static readonly Color HelperSpineBorder = new("#876846");
        internal static readonly Color FocusCardFill = Surface.Lerp(FocusButtonAccent, 0.08f);
        internal static readonly Color HelperCardFill = Surface.Lerp(HelperAccent, 0.07f);
        internal const int ShellRadius = 3;
        internal const int CardRadius = 6;
        internal const int InsetRadius = 4;
        internal const int ControlRadius = 4;
        internal const int SmallRadius = 4;
        private readonly record struct ButtonStyleSet(StyleBoxFlat Normal, StyleBoxFlat Hover, StyleBoxFlat Pressed, StyleBoxFlat HoverPressed);
        private static readonly Dictionary<Color, ButtonStyleSet> AccentButtons = new();
        private static ButtonStyleSet? _selectedButtonSet;
        private static ButtonStyleSet? _regularButtonSet;
        private static ButtonStyleSet? _selectedTabSet;
        private static ButtonStyleSet? _regularTabSet;
        private static Font? _baseFont;
        private static Font? _strongFont;
        private static readonly Dictionary<(Color Bg, Color Border, int Radius, int H, int V, int BottomBorder, int LeftBorder), StyleBoxFlat> SharedBoxes = new();

        internal static StyleBoxFlat SharedBox(Color background, Color border, int radius = 8, int horizontal = 9, int vertical = 7) =>
            SharedStyledBox(background, border, radius, horizontal, vertical, 1, 1);

        internal static StyleBoxFlat SharedStyledBox(Color background, Color border, int radius = 8, int horizontal = 9, int vertical = 7, int bottomBorder = 1, int leftBorder = 1)
        {
            var key = (background, border, radius, horizontal, vertical, bottomBorder, leftBorder);
            if (SharedBoxes.TryGetValue(key, out var existing) && GodotObject.IsInstanceValid(existing))
                return existing;
            var created = StyledBox(background, border, radius, horizontal, vertical, bottomBorder, leftBorder);
            SharedBoxes[key] = created;
            return created;
        }

        internal static StyleBoxFlat Box(Color background, Color border, int radius = 8, int horizontal = 9, int vertical = 7) =>
            StyledBox(background, border, radius, horizontal, vertical, 1, 1);

        internal static StyleBoxFlat StyledBox(Color background, Color border, int radius = 8, int horizontal = 9, int vertical = 7, int bottomBorder = 1, int leftBorder = 1)
        {
            var box = new StyleBoxFlat
            {
                BgColor = background, BorderColor = border,
                BorderWidthBottom = bottomBorder, BorderWidthTop = 1, BorderWidthLeft = leftBorder, BorderWidthRight = 1,
                CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius,
                CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
                ContentMarginLeft = horizontal, ContentMarginRight = horizontal,
                ContentMarginTop = vertical, ContentMarginBottom = vertical
            };
            return WinterPalette.RegisterBox(box, background, border);
        }

        private const string NativeDefaultFontPath = "res://Assets/Fonts/Default/Static/Default_Regular.ttf";
        private const string NativeStrongFontPath = "res://Assets/Fonts/Inter/Variations/inter_w600.tres";

        private static bool TryLoadNativeFonts()
        {
            try
            {
                if (!ResourceLoader.Exists(NativeDefaultFontPath)) return false;
                var gameFont = ResourceLoader.Load<Font>(NativeDefaultFontPath);
                if (gameFont == null) return false;
                var baseVar = new FontVariation { BaseFont = gameFont };
                long tnumTag = TextServerManager.GetPrimaryInterface()?.NameToTag("tnum") ?? 0;
                if (tnumTag > 0)
                    baseVar.OpentypeFeatures = new Godot.Collections.Dictionary { [tnumTag] = 1 };
                _baseFont = baseVar;
                if (ResourceLoader.Exists(NativeStrongFontPath) && ResourceLoader.Load<Font>(NativeStrongFontPath) is { } strong)
                    _strongFont = strong;
                else
                    _strongFont = new FontVariation { BaseFont = _baseFont, VariationOpentype = new Godot.Collections.Dictionary { ["wght"] = 600 } };
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static Theme CreateTheme()
        {
            var theme = new Theme { DefaultFontSize = 14 };
            if ((_baseFont == null || !GodotObject.IsInstanceValid(_baseFont)) && !TryLoadNativeFonts())
            {
                using var stream = typeof(ModMenuSkin).Assembly.GetManifestResourceStream("Melvor2MultiSkill.GeistMono.ttf");
                if (stream != null)
                {
                    using var bytes = new MemoryStream();
                    stream.CopyTo(bytes);
                    var fallback = new FontFile { Data = bytes.ToArray(), Oversampling = 2f, Hinting = TextServer.Hinting.Light };
                    long zeroTag = TextServerManager.GetPrimaryInterface()?.NameToTag("zero") ?? 0;
                    if (zeroTag > 0)
                        fallback.OpentypeFeatureOverrides = new Godot.Collections.Dictionary { [zeroTag] = 1 };
                    _baseFont = fallback;
                    _strongFont = new FontVariation
                    {
                        BaseFont = fallback,
                        VariationOpentype = new Godot.Collections.Dictionary { ["wght"] = 600 }
                    };
                }
            }
            if (_baseFont != null)
            {
                if (_strongFont == null || !GodotObject.IsInstanceValid(_strongFont))
                {
                    _strongFont = new FontVariation
                    {
                        BaseFont = _baseFont,
                        VariationOpentype = new Godot.Collections.Dictionary { ["wght"] = 600 }
                    };
                }
                // Every label shares these two faces, so the font can be changed while the menu is open.
                HudFonts.SetStandard(_baseFont, _strongFont);
                theme.DefaultFont = HudFonts.Regular;
            }
            var normalControl = SharedStyledBox(ControlFill, ControlBorder, ControlRadius, 11, 7, bottomBorder: 2);
            var hoverControl = SharedStyledBox(ControlHover, ControlHoverBorder, ControlRadius, 11, 7, bottomBorder: 2);
            var pressedControl = SharedStyledBox(ActiveBtnFill, ActiveBtnBorder, ControlRadius, 11, 7, bottomBorder: 2);
            var hoverPressedControl = SharedStyledBox(ActiveBtnHoverFill, ActiveBtnHoverBorder, ControlRadius, 11, 7, bottomBorder: 2);
            var disabledControl = SharedStyledBox(Background, Border.Darkened(0.32f), ControlRadius, 11, 7, bottomBorder: 2);
            var focusControl = SharedBox(Colors.Transparent, Amber, ControlRadius, 11, 7);
            foreach (string type in new[] { "Button", "OptionButton", "MenuButton", "LineEdit", "CheckButton", "CheckBox" })
            {
                WinterPalette.SetThemeColor(theme, "font_color", type, Text);
                WinterPalette.SetThemeColor(theme, "font_hover_color", type, Text);
                WinterPalette.SetThemeColor(theme, "font_pressed_color", type, ActiveBtnInk);
                WinterPalette.SetThemeColor(theme, "font_hover_pressed_color", type, ActiveBtnInk);
                WinterPalette.SetThemeColor(theme, "font_focus_color", type, Text);
                WinterPalette.SetThemeColor(theme, "font_disabled_color", type, Muted.Darkened(0.17f));
                theme.SetStylebox("normal", type, normalControl);
                theme.SetStylebox("hover", type, hoverControl);
                theme.SetStylebox("pressed", type, pressedControl);
                theme.SetStylebox("hover_pressed", type, hoverPressedControl);
                theme.SetStylebox("disabled", type, disabledControl);
                theme.SetStylebox("focus", type, focusControl);
                if (type is "CheckButton" or "CheckBox" or "OptionButton")
                {
                    theme.SetStylebox("normal_mirrored", type, normalControl);
                    theme.SetStylebox("hover_mirrored", type, hoverControl);
                    theme.SetStylebox("pressed_mirrored", type, pressedControl);
                    theme.SetStylebox("hover_pressed_mirrored", type, hoverPressedControl);
                    theme.SetStylebox("disabled_mirrored", type, disabledControl);
                }
                theme.SetConstant("h_separation", type, 7);
            }
            // Switch rows stay quiet: the switch itself shows the state, so a page of enabled options is not a wall of green.
            var rowNormal = SharedStyledBox(Inset, Inset, ControlRadius, 11, 5);
            var rowHover = SharedStyledBox(ControlHover, Border, ControlRadius, 11, 5);
            var rowDisabled = SharedStyledBox(Background, Background, ControlRadius, 11, 5);
            foreach (string mirrored in new[] { "", "_mirrored" })
            {
                theme.SetStylebox("normal" + mirrored, "CheckButton", rowNormal);
                theme.SetStylebox("pressed" + mirrored, "CheckButton", rowNormal);
                theme.SetStylebox("hover" + mirrored, "CheckButton", rowHover);
                theme.SetStylebox("hover_pressed" + mirrored, "CheckButton", rowHover);
                theme.SetStylebox("disabled" + mirrored, "CheckButton", rowDisabled);
            }
            WinterPalette.SetThemeColor(theme, "font_pressed_color", "CheckButton", Text);
            WinterPalette.SetThemeColor(theme, "font_hover_pressed_color", "CheckButton", Text);
            theme.SetConstant("icon_max_width", "Button", 18);
            theme.SetConstant("icon_max_width", "OptionButton", 18);
            theme.SetConstant("icon_max_width", "MenuButton", 18);
            theme.SetConstant("icon_max_width", "PopupMenu", 18);
            theme.SetConstant("icon_max_width", "CheckButton", 50);
            WinterPalette.SetThemeColor(theme, "font_placeholder_color", "LineEdit", Muted);
            WinterPalette.SetThemeColor(theme, "font_color", "Label", Text);
            WinterPalette.SetThemeColor(theme, "font_color", "PopupMenu", Text);
            WinterPalette.SetThemeColor(theme, "font_hover_color", "PopupMenu", Text);
            theme.SetStylebox("panel", "PopupMenu", SharedBox(Surface, OuterBorder, ShellRadius));
            theme.SetStylebox("hover", "PopupMenu", SharedBox(HeaderSurface, Border, InsetRadius));
            theme.SetConstant("v_separation", "PopupMenu", 10);
            theme.SetConstant("item_start_padding", "PopupMenu", 10);
            theme.SetConstant("item_end_padding", "PopupMenu", 10);
            theme.SetStylebox("scroll", "VScrollBar", SharedBox(ScrollTrack, ScrollTrack, 0, 3, 0));
            theme.SetStylebox("grabber", "VScrollBar", SharedBox(ScrollGrabber, Border, 0, 3, 1));
            theme.SetStylebox("grabber_highlight", "VScrollBar", SharedBox(ScrollGrabberHighlight, OuterBorder, 0, 3, 1));
            theme.SetStylebox("grabber_pressed", "VScrollBar", SharedBox(Teal, Border, 0, 3, 1));
            theme.SetIcon("arrow", "OptionButton", HudIcons.Get(HudIcon.Down, Muted));
            theme.SetIcon("checked", "CheckButton", HudIcons.Get(HudIcon.SwitchOn, ActiveBtnBorder));
            theme.SetIcon("unchecked", "CheckButton", HudIcons.Get(HudIcon.SwitchOff, Muted));
            theme.SetIcon("grabber", "HSlider", HudIcons.Get(HudIcon.SliderThumb, ActiveBtnBorder));
            theme.SetIcon("grabber_highlight", "HSlider", HudIcons.Get(HudIcon.SliderThumb, Text));
            theme.SetIcon("grabber_disabled", "HSlider", HudIcons.Get(HudIcon.SliderThumb, Muted));
            theme.SetStylebox("slider", "HSlider", SharedBox(Inset, Border, 2, 2, 4));
            theme.SetStylebox("grabber_area", "HSlider", SharedBox(ActiveBtnBorder.Darkened(0.15f), Border, 2, 2, 4));
            theme.SetStylebox("grabber_area_highlight", "HSlider", SharedBox(ActiveBtnHoverBorder, Border, 2, 2, 4));
            // Mod-only inherited defaults used by dropdowns, tooltips, horizontal scrollbars,
            // text selection and popup focus states. Do not change ordinary mode.
            WinterPalette.AddWinterStyle(theme, "panel", "TooltipPanel", Box(Background, OuterBorder, ShellRadius, 8, 5));
            WinterPalette.AddWinterStyle(theme, "scroll", "HScrollBar", Box(ScrollTrack, ScrollTrack, 0, 0, 3));
            WinterPalette.AddWinterStyle(theme, "grabber", "HScrollBar", Box(ScrollGrabber, Border, 0, 1, 3));
            WinterPalette.AddWinterStyle(theme, "grabber_highlight", "HScrollBar", Box(ScrollGrabberHighlight, OuterBorder, 0, 1, 3));
            WinterPalette.AddWinterStyle(theme, "grabber_pressed", "HScrollBar", Box(Teal, Border, 0, 1, 3));
            WinterPalette.AddWinterStyle(theme, "scroll_focus", "VScrollBar", Box(Colors.Transparent, GearAccent, 0, 3, 0));
            WinterPalette.AddWinterStyle(theme, "scroll_focus", "HScrollBar", Box(Colors.Transparent, GearAccent, 0, 0, 3));
            WinterPalette.AddWinterStyle(theme, "read_only", "LineEdit", Box(Background, Border.Darkened(0.32f), ControlRadius, 11, 7));
            WinterPalette.AddWinterStyle(theme, "panel", "PanelContainer", Box(Surface, Border, CardRadius, 0, 0));
            WinterPalette.AddWinterStyle(theme, "background", "ProgressBar", Box(ProgressTrack, ProgressTrackBorder, 1, 0, 0));
            WinterPalette.AddWinterStyle(theme, "fill", "ProgressBar", Box(ExperienceAccent, ExperienceAccent, 1, 0, 0));
            WinterPalette.AddWinterColor(theme, "font_color", "TooltipLabel", new Color("#eff8ff"));
            WinterPalette.AddWinterColor(theme, "font_accelerator_color", "PopupMenu", new Color("#aac8e1"));
            WinterPalette.AddWinterColor(theme, "font_separator_color", "PopupMenu", new Color("#b1cce1"));
            WinterPalette.AddWinterColor(theme, "font_disabled_color", "PopupMenu", new Color("#819eb5"));
            WinterPalette.AddWinterColor(theme, "caret_color", "LineEdit", new Color("#b6edff"));
            WinterPalette.AddWinterColor(theme, "selection_color", "LineEdit", new Color("#365f82"));
            WinterPalette.AddWinterColor(theme, "font_selected_color", "LineEdit", new Color("#ffffff"));
            WinterPalette.AddWinterColor(theme, "font_uneditable_color", "LineEdit", new Color("#a0b8cf"));
            // Keep native image colors as authored: do not globally tint button/TextureRect icons.
            // Every theme needs these: the game's own disabled switch all but vanishes on the menu's dark rows.
            theme.SetIcon("checked_disabled", "CheckButton", HudIcons.Get(HudIcon.SwitchOnDisabled, ActiveBtnBorder));
            theme.SetIcon("unchecked_disabled", "CheckButton", HudIcons.Get(HudIcon.SwitchOffDisabled, Muted));
            WinterPalette.AddWinterIcon(theme, "checked_mirrored", "CheckButton", HudIcons.Get(HudIcon.SwitchOnMirrored, ActiveBtnBorder));
            WinterPalette.AddWinterIcon(theme, "unchecked_mirrored", "CheckButton", HudIcons.Get(HudIcon.SwitchOffMirrored, Muted));
            WinterPalette.AddWinterIcon(theme, "checked_disabled_mirrored", "CheckButton", HudIcons.Get(HudIcon.SwitchOnDisabledMirrored, ActiveBtnBorder));
            WinterPalette.AddWinterIcon(theme, "unchecked_disabled_mirrored", "CheckButton", HudIcons.Get(HudIcon.SwitchOffDisabledMirrored, Muted));
            WinterPalette.AddWinterIcon(theme, "checked", "PopupMenu", HudIcons.Get(HudIcon.Check, Teal));
            WinterPalette.AddWinterIcon(theme, "unchecked", "PopupMenu", HudIcons.Get(HudIcon.EmptyCircle, Muted));
            WinterPalette.AddWinterIcon(theme, "radio_checked", "PopupMenu", HudIcons.Get(HudIcon.SelectedCircle, Teal));
            WinterPalette.AddWinterIcon(theme, "radio_unchecked", "PopupMenu", HudIcons.Get(HudIcon.EmptyCircle, Muted));
            WinterPalette.AddWinterIcon(theme, "checked_disabled", "PopupMenu", HudIcons.Get(HudIcon.Check, Muted.Darkened(0.17f)));
            WinterPalette.AddWinterIcon(theme, "unchecked_disabled", "PopupMenu", HudIcons.Get(HudIcon.EmptyCircle, Muted.Darkened(0.17f)));
            WinterPalette.AddWinterIcon(theme, "radio_checked_disabled", "PopupMenu", HudIcons.Get(HudIcon.SelectedCircle, Muted.Darkened(0.17f)));
            WinterPalette.AddWinterIcon(theme, "radio_unchecked_disabled", "PopupMenu", HudIcons.Get(HudIcon.EmptyCircle, Muted.Darkened(0.17f)));
            WinterPalette.AddWinterIcon(theme, "submenu", "PopupMenu", HudIcons.Get(HudIcon.Right, Muted));
            WinterPalette.AddWinterIcon(theme, "submenu_mirrored", "PopupMenu", HudIcons.Get(HudIcon.Left, Muted));
            WinterPalette.AddWinterIcon(theme, "clear", "LineEdit", HudIcons.Get(HudIcon.Close, Muted));
            return theme;
        }

        internal static Label Label(string text, int size = 14, Color? color = null, bool wrap = false, bool strong = false)
        {
            var label = new Label
            {
                Text = text,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            if (wrap) label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            if (strong && _strongFont != null) label.AddThemeFontOverride("font", HudFonts.Strong);
            label.AddThemeFontSizeOverride("font_size", size);
            WinterPalette.SetColor(label, "font_color", color ?? Text);
            return label;
        }

        internal static Label CompactLabel(string text, int size, Color? color = null, bool strong = false)
        {
            var label = Label(text, size, color, strong: strong);
            label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            label.MaxLinesVisible = 1;
            label.CustomMinimumSize = new Vector2(0, size + 8);
            label.MouseFilter = Control.MouseFilterEnum.Pass;
            return label;
        }

        internal static void SetCompactText(Label label, string text)
        {
            SetText(label, text.Replace("\r", "").Replace("\n", " \u00b7 "));
            HudTooltip.Set(label, text);
        }

        internal static void SetText(Label label, string text)
        {
            if (label.Text != text) label.Text = text;
        }

        internal static VBoxContainer Column(int gap = 8)
        {
            var column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            column.AddThemeConstantOverride("separation", gap);
            return column;
        }

        internal static HBoxContainer Row(int gap = 7)
        {
            var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", gap);
            return row;
        }

        internal static Button Button(string text, Action click, string? tooltip = null)
        {
            var button = new Button
            {
                Text = text,
                CustomMinimumSize = new Vector2(0, 36),
                MouseDefaultCursorShape = Control.CursorShape.PointingHand
            };
            button.Pressed += click;
            if (!string.IsNullOrEmpty(tooltip)) HudTooltip.Set(button, tooltip);
            AttachHoverPolish(button);
            return button;
        }

        internal static void Select(Button button, bool selected, bool checkmark = false, Color? accent = null)
        {
            ButtonStyleSet styles;
            if (selected && accent.HasValue)
            {
                Color keyInk = accent.Value;
                if (!AccentButtons.TryGetValue(keyInk, out styles) || !GodotObject.IsInstanceValid(styles.Normal))
                {
                    styles = new ButtonStyleSet(
                        SharedStyledBox(Inset.Lerp(keyInk, 0.16f), Border.Lerp(keyInk, 0.56f), ControlRadius, 10, 6, bottomBorder: 2),
                        SharedStyledBox(Inset.Lerp(keyInk, 0.24f), Border.Lerp(keyInk, 0.72f), ControlRadius, 10, 6, bottomBorder: 2),
                        SharedStyledBox(Inset.Lerp(keyInk, 0.30f), Border.Lerp(keyInk, 0.88f), ControlRadius, 10, 6, bottomBorder: 2),
                        SharedStyledBox(Inset.Lerp(keyInk, 0.28f), Border.Lerp(keyInk, 0.80f), ControlRadius, 10, 6, bottomBorder: 2));
                    AccentButtons[keyInk] = styles;
                }
            }
            else if (selected)
            {
                if (_selectedButtonSet is not { } existing || !GodotObject.IsInstanceValid(existing.Normal))
                {
                    existing = new ButtonStyleSet(
                        SharedStyledBox(ActiveBtnFill, ActiveBtnBorder, ControlRadius, 10, 6, bottomBorder: 2),
                        SharedStyledBox(ActiveBtnHoverFill, ActiveBtnHoverBorder, ControlRadius, 10, 6, bottomBorder: 2),
                        SharedStyledBox(ActiveBtnPressedFill, ActiveBtnHoverBorder, ControlRadius, 10, 6, bottomBorder: 2),
                        SharedStyledBox(ActiveBtnHoverFill, ActiveBtnHoverBorder, ControlRadius, 10, 6, bottomBorder: 2));
                    _selectedButtonSet = existing;
                }
                styles = existing;
            }
            else
            {
                if (_regularButtonSet is not { } existing || !GodotObject.IsInstanceValid(existing.Normal))
                {
                    existing = new ButtonStyleSet(
                        SharedStyledBox(ControlFill, ControlBorder, ControlRadius, 10, 6, bottomBorder: 2),
                        SharedStyledBox(ControlHover, ControlHoverBorder, ControlRadius, 10, 6, bottomBorder: 2),
                        SharedStyledBox(ActiveBtnFill, ActiveBtnBorder, ControlRadius, 10, 6, bottomBorder: 2),
                        SharedStyledBox(ActiveBtnHoverFill, ActiveBtnHoverBorder, ControlRadius, 10, 6, bottomBorder: 2));
                    _regularButtonSet = existing;
                }
                styles = existing;
            }
            Color ink = accent ?? ActiveBtnInk;
            if (button.HasThemeStyleboxOverride("normal") && button.GetThemeStylebox("normal") is StyleBoxFlat before && before != styles.Normal)
                HudMotion.BlendFrom(button, before);
            if (button.GetThemeStylebox("normal") != styles.Normal || button.GetThemeStylebox("hover") != styles.Hover
                || button.GetThemeStylebox("hover_pressed") != styles.HoverPressed)
            {
                button.AddThemeStyleboxOverride("normal", styles.Normal);
                button.AddThemeStyleboxOverride("hover", styles.Hover);
                button.AddThemeStyleboxOverride("pressed", styles.Pressed);
                button.AddThemeStyleboxOverride("hover_pressed", styles.HoverPressed);
                WinterPalette.SetColor(button, "font_color", selected ? ink : Text);
                WinterPalette.SetColor(button, "font_hover_color", selected ? ink : Text);
                WinterPalette.SetColor(button, "font_pressed_color", selected ? ink : Text);
                WinterPalette.SetColor(button, "font_hover_pressed_color", selected ? ink : Text);
            }
            if (checkmark)
            {
                var icon = selected ? HudIcons.Get(HudIcon.Check, ink) : null;
                if (button.Icon != icon) button.Icon = icon;
            }
            AttachHoverPolish(button);
        }

        /// <summary>The box of the selected tab; a <see cref="SlidingSelection"/> paints it behind the tabs and moves it.</summary>
        internal static StyleBoxFlat TabBox() => SharedStyledBox(HeaderSurface, Amber, SmallRadius, 7, 6, bottomBorder: 2);
        internal static StyleBoxFlat ChoiceBox() => SharedStyledBox(ActiveBtnFill, ActiveBtnBorder, SmallRadius, 7, 6, bottomBorder: 2);
        internal static StyleBoxFlat ChoiceTrack() => SharedBox(Inset, Border, SmallRadius, 0, 0);
        private static StyleBoxFlat ClearBox() => SharedStyledBox(Colors.Transparent, Colors.Transparent, SmallRadius, 7, 6, bottomBorder: 2);

        private static void StyleSliding(Button button, bool selected)
        {
            var clear = ClearBox();
            var hover = selected ? clear : SharedStyledBox(Surface, Border, SmallRadius, 7, 6, bottomBorder: 2);
            if (button.GetThemeStylebox("normal") != clear) button.AddThemeStyleboxOverride("normal", clear);
            if (button.GetThemeStylebox("hover") == hover) return;
            button.AddThemeStyleboxOverride("hover", hover);
            button.AddThemeStyleboxOverride("pressed", hover);
            button.AddThemeStyleboxOverride("hover_pressed", hover);
        }

        /// <summary>One option of a segmented choice (theme, preset, font): the group's highlight slides to it.</summary>
        internal static void SelectChoice(Button button, bool selected)
        {
            StyleSliding(button, selected);
            SlidingSelection.Set(button, selected);
            foreach (string name in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
                WinterPalette.SetColor(button, name, selected ? ActiveBtnInk : Text);
            AttachHoverPolish(button);
        }

        internal static void SelectTab(Button button, bool selected)
        {
            if (SlidingSelection.Of(button) != null)
            {
                StyleSliding(button, selected);
                SlidingSelection.Set(button, selected);
                WinterPalette.SetColor(button, "font_color", selected ? Text : Muted);
                WinterPalette.SetColor(button, "font_hover_color", Text);
                WinterPalette.SetColor(button, "font_pressed_color", Text);
                WinterPalette.SetColor(button, "font_hover_pressed_color", Text);
                AttachHoverPolish(button);
                return;
            }
            ButtonStyleSet styles;
            if (selected)
            {
                if (_selectedTabSet is not { } existing || !GodotObject.IsInstanceValid(existing.Normal))
                {
                    existing = new ButtonStyleSet(
                        SharedStyledBox(HeaderSurface, Amber, SmallRadius, 7, 6, bottomBorder: 2),
                        SharedStyledBox(ControlHover, FocusButtonAccent, SmallRadius, 7, 6, bottomBorder: 2),
                        SharedStyledBox(Surface, Amber, SmallRadius, 7, 6, bottomBorder: 2),
                        SharedStyledBox(ControlHover, FocusButtonAccent, SmallRadius, 7, 6, bottomBorder: 2));
                    _selectedTabSet = existing;
                }
                styles = existing;
            }
            else
            {
                if (_regularTabSet is not { } existing || !GodotObject.IsInstanceValid(existing.Normal))
                {
                    existing = new ButtonStyleSet(
                        SharedStyledBox(Inset, Inset, SmallRadius, 7, 6, bottomBorder: 2),
                        SharedStyledBox(Surface, Border, SmallRadius, 7, 6, bottomBorder: 2),
                        SharedStyledBox(HeaderSurface, Amber, SmallRadius, 7, 6, bottomBorder: 2),
                        SharedStyledBox(ControlHover, FocusButtonAccent, SmallRadius, 7, 6, bottomBorder: 2));
                    _regularTabSet = existing;
                }
                styles = existing;
            }
            if (button.GetThemeStylebox("normal") != styles.Normal || button.GetThemeStylebox("hover_pressed") != styles.HoverPressed)
            {
                button.AddThemeStyleboxOverride("normal", styles.Normal);
                button.AddThemeStyleboxOverride("hover", styles.Hover);
                button.AddThemeStyleboxOverride("pressed", styles.Pressed);
                button.AddThemeStyleboxOverride("hover_pressed", styles.HoverPressed);
            }
            WinterPalette.SetColor(button, "font_color", selected ? Text : Muted);
            WinterPalette.SetColor(button, "font_hover_color", Text);
            WinterPalette.SetColor(button, "font_pressed_color", Amber);
            WinterPalette.SetColor(button, "font_hover_pressed_color", Amber);
            AttachHoverPolish(button);
        }

        internal static TextureRect Icon(Texture2D texture, int size)
        {
            return new TextureRect
            {
                Texture = texture, CustomMinimumSize = new Vector2(size, size),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
        }

        internal static PanelContainer SkillIcon(Texture2D? texture, string label)
        {
            var tile = new PanelContainer { CustomMinimumSize = new Vector2(34, 34), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            tile.AddThemeStyleboxOverride("panel", SharedBox(SkillTileFill, SkillTileBorder, ControlRadius, 5, 5));
            if (texture != null) tile.AddChild(Icon(texture, 22));
            else
            {
                var initials = Label(label.Length > 2 ? label[..2].ToUpperInvariant() : label.ToUpperInvariant(), 12, Amber, strong: true);
                initials.HorizontalAlignment = HorizontalAlignment.Center;
                tile.AddChild(initials);
            }
            return tile;
        }

        private static readonly Dictionary<ulong, Tween> TextTweens = new();
        private static readonly Dictionary<ulong, Tween> HoverTweens = new();
        private static readonly HashSet<ulong> PolishedButtons = new();
        private static readonly HashSet<ulong> HoveredButtons = new();
        private static readonly Color HoverTint = new(1.06f, 1.06f, 1.06f, 1f);
        private static readonly Color PressTint = new(0.94f, 0.94f, 0.94f, 1f);

        internal static void AttachHoverPolish(Button button)
        {
            if (!GodotObject.IsInstanceValid(button)) return;
            ulong id = button.GetInstanceId();
            if (!PolishedButtons.Add(id)) return;

            void TweenTint(Color target, double duration)
            {
                if (!GodotObject.IsInstanceValid(button)) return;
                if (!AutomationConfigStore.Settings.HoverEffects) target = Colors.White;
                if (HoverTweens.TryGetValue(id, out var existing) && GodotObject.IsInstanceValid(existing))
                    existing.Kill();
                HoverTweens.Remove(id);
                if (AutomationConfigStore.Settings.ReducedMotion || !button.IsVisibleInTree())
                {
                    if (button.SelfModulate != target) button.SelfModulate = target;
                    return;
                }
                if (button.SelfModulate == target) return;
                var tween = button.CreateTween();
                tween.TweenProperty(button, "self_modulate", target, duration)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                tween.Finished += () => HoverTweens.Remove(id);
                HoverTweens[id] = tween;
            }

            button.MouseEntered += () =>
            {
                HoveredButtons.Add(id);
                if (!button.Disabled) TweenTint(HoverTint, 0.09);
            };
            button.MouseExited += () =>
            {
                HoveredButtons.Remove(id);
                TweenTint(Colors.White, 0.12);
            };
            button.ButtonDown += () =>
            {
                if (button.Disabled) return;
                TweenTint(PressTint, 0.06);
                if (AutomationConfigStore.Settings.HoverEffects) HudMotion.Press(button, down: true);
            };
            button.ButtonUp += () =>
            {
                TweenTint(HoveredButtons.Contains(id) && !button.Disabled ? HoverTint : Colors.White, 0.11);
                HudMotion.Press(button, down: false);
            };
            button.VisibilityChanged += () =>
            {
                if (!button.Visible)
                {
                    HoveredButtons.Remove(id);
                    TweenTint(Colors.White, 0);
                }
            };
            button.TreeExiting += () =>
            {
                PolishedButtons.Remove(id);
                HoveredButtons.Remove(id);
                if (HoverTweens.TryGetValue(id, out var active) && GodotObject.IsInstanceValid(active))
                    active.Kill();
                HoverTweens.Remove(id);
            };
        }

        internal static void ClearReveal(List<Control>? tracked, Tween? previous)
        {
            if (previous != null && GodotObject.IsInstanceValid(previous))
                previous.Kill();
            if (tracked == null) return;
            for (int i = 0; i < tracked.Count; i++)
            {
                if (GodotObject.IsInstanceValid(tracked[i]))
                    tracked[i].Modulate = Colors.White;
            }
            tracked.Clear();
        }

        internal static Tween? RevealCards(Control? container, List<Control>? tracked, Tween? previous, bool animate,
            int maxCards = 8, double duration = 0.17, double step = 0.016)
        {
            ClearReveal(tracked, previous);
            if (container == null || !GodotObject.IsInstanceValid(container)) return null;
            container.Modulate = Colors.White;
            if (!animate || !container.IsVisibleInTree() || AutomationConfigStore.Settings.ReducedMotion)
                return null;
            var tween = container.CreateTween().SetParallel();
            int idx = 0;
            foreach (Node childNode in container.GetChildren())
            {
                if (childNode is not Control child || !child.Visible) continue;
                if (idx >= maxCards) break;
                double delay = Math.Min(idx * step, 0.064);
                child.Modulate = new Color(1f, 1f, 1f, 0.38f);
                tracked?.Add(child);
                tween.TweenProperty(child, "modulate", Colors.White, duration)
                    .SetDelay(delay).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                idx++;
            }
            if (idx == 0)
            {
                tween.Kill();
                return null;
            }
            if (tracked != null) tween.Finished += () => tracked.Clear();
            return tween;
        }

        internal static Tween? Reveal(Control view, Tween? previous, bool animate)
        {
            if (previous != null && GodotObject.IsInstanceValid(previous)) previous.Kill();
            view.Modulate = Colors.White;
            if (!animate || !view.IsInsideTree() || AutomationConfigStore.Settings.ReducedMotion) return null;
            view.Modulate = new Color(1, 1, 1, 0.55f);
            var tween = view.CreateTween();
            tween.TweenProperty(view, "modulate", Colors.White, 0.16)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            return tween;
        }

        internal static void RevealText(Control control, double duration = 0.24, float fromAlpha = 0.25f, double delay = 0)
        {
            if (!GodotObject.IsInstanceValid(control)) return;
            ulong id = control.GetInstanceId();
            if (TextTweens.TryGetValue(id, out var prev) && GodotObject.IsInstanceValid(prev))
                prev.Kill();
            TextTweens.Remove(id);
            if (!control.IsVisibleInTree() || AutomationConfigStore.Settings.ReducedMotion)
            {
                control.Modulate = Colors.White;
                return;
            }
            control.Modulate = new Color(1f, 1f, 1f, fromAlpha);
            var tween = control.CreateTween();
            if (delay > 0) tween.TweenInterval(delay);
            tween.TweenProperty(control, "modulate", Colors.White, duration)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tween.Finished += () => TextTweens.Remove(id);
            TextTweens[id] = tween;
        }

        internal static void SetAnimatedText(Label label, string text, bool pulse = true)
        {
            if (label.Text == text) return;
            label.Text = text;
            if (pulse) RevealText(label, 0.24, 0.35f);
        }
    }

    internal sealed partial class SkillAutomationHost
    {
        private readonly Game _game;
        private readonly MultiSkillHudInstance _hud;
        private readonly VBoxContainer _root;
        private readonly ScrollContainer _viewport;
        private readonly MenuScroll _scroll;
        private readonly Label _gear;
        private readonly Label _sales;
        private readonly Label _noSkills;
        private readonly Button[] _tabs;
        private static readonly int[] TabPages = { 0, 5, 6, 3, 2 };
        private readonly VBoxContainer[] _pages;
        private readonly VBoxContainer _cards;
        private readonly VBoxContainer _browse;
        private readonly VBoxContainer _inspector;
        private readonly HFlowContainer _skillJump;
        private readonly HBoxContainer _passiveNav;
        private readonly Button[] _passiveButtons;
        private readonly VBoxContainer _pageStack;
        private readonly Dictionary<string, Button> _jumpButtons = new(StringComparer.OrdinalIgnoreCase);
        private readonly PinnedSkillOverlay? _pinnedSkills;
        private readonly Dictionary<string, SkillCard> _views = new(StringComparer.OrdinalIgnoreCase);
        private Label? _inspectorTitle;
        private Label? _inspectorAssignment;
        private Label? _inspectorHistory;
        private VBoxContainer? _questPreview;
        private HBoxContainer? _questObjectiveRow;
        private Label? _questObjective;
        private HBoxContainer? _questRequirementsRow;
        private Label? _questRequirements;
        private HBoxContainer? _questSuppliersRow;
        private Label? _questSuppliers;
        private HBoxContainer? _questJournalRow;
        private Label? _questJournal;
        private Label? _completionDetails;
        private CheckButton? _healTrainingSkill;
        private Label? _spendingDetails;
        private Label? _focusDetails;
        private Label? _focusPotionStatus;
        private PanelContainer? _reservedPanel;
        private VBoxContainer? _reservedList;
        private Label? _reservedDetails;
        private readonly Dictionary<string, ReservedResourceRow> _reservedRows = new(StringComparer.Ordinal);
        private VBoxContainer? _focusAssignments;
        private Label? _focusAssignmentsEmpty;
        private VBoxContainer? _farmingUpkeep;
        private Label? _ranchSatisfaction;
        private Label? _farmingUpkeepEmpty;
        private VBoxContainer? _ranchUpkeep;
        private Label? _ranchUpkeepEmpty;
        private readonly Dictionary<string, FocusAssignment> _assignmentViews = new(StringComparer.OrdinalIgnoreCase);
        private CheckButton? _combatPrayer;
        private CheckButton? _slayerContracts;
        private Label? _questDetails;
        private OptionButton? _skillTarget;
        private OptionButton? _questTarget;
        private OptionButton? _combatTarget;
        private MenuButton? _combatStances;
        private Label? _combatStanceStatus;
        private string _stanceMenuKey = "";
        private AttackStance[] _stanceChoices = Array.Empty<AttackStance>();
        private (string Id, string Name)[] _skillOptions = Array.Empty<(string, string)>();
        private (string Id, string Name)[] _questOptions = Array.Empty<(string, string)>();
        private OptionButton? _inspectorMode;
        private string? _editedSkill;
        private Tween? _transition;
        private readonly List<Control> _revealedPageNodes = new();
        private Tween? _inspectorTween;
        private readonly List<Control> _revealedInspectorNodes = new();
        private bool _dirty = true;
        private int _ticks;
        private int _previousSkillScroll;
        private Label? _ranchMaintenance;
        private Label? _farmingStatus;
        private Label? _farmingForecast;
        private Label? _farmingTimer;
        private Label? _farmingCountdown;
        private HBoxContainer? _farmingTimerRow;
        private Label? _prayerReserve;
        private Label? _combatLightingStatus;
        private ModUpdateDialog? _updateDialog;
        private Label? _updateStatusLabel;
        private Button? _checkUpdatesButton;
        private Button? _installUpdateButton;
        private ModUpdateInfo? _availableUpdate;
        private bool _startupUpdateCheckStarted;
        private bool _updateCheckInFlight;

        private sealed record SkillCard(PanelContainer Panel, Label State, Label Assignment, Label? Cycle,
            Button Pin, Button? Focus, Button? Gear, Button? Auto, SkillProgressRow? Progress,
            HitpointsProgress? Health, SkillExperienceProgress Experience, Button? Helper = null);

        /// <summary>Last painted Helper mode button state per skill (0 hidden, 1 off, 2 on with Auto on, 3 on and in
        /// charge), so card refreshes restyle the button only when something changed.</summary>
        private readonly Dictionary<string, int> _helperButtonState = new(StringComparer.OrdinalIgnoreCase);

        internal enum GoldRowKind { None, Bank, Quest, Ranch, Focus, Queued }

        internal sealed class ReservedResourceRow
        {
            public HBoxContainer Row = null!;
            public TextureRect Icon = null!;
            public Label Name = null!;
            public Label StatusLabel = null!;
            public Label CountLabel = null!;
            public AnimatedCounter Counter = null!;
            public AnimatedCounter? NameCounter;
            public string? NameKey;
            public Item? Item;
            public bool IsGold;
            public bool SubtractsFocusHolds;
            public GoldRowKind GoldKind;
            public long PriorGold;
            public bool AllowLastCopy;
            public long Target;
            public string Suffix = "";
            public string ReadyTag = "";
            public Func<long, string> Format = null!;
        }

        private sealed class FocusAssignment
        {
            public Control Wrapper = null!;
            public PanelContainer Card = null!;
            public TextureRect Icon = null!;
            public Label SkillName = null!;
            public Label TargetTag = null!;
            public Label CounterLabel = null!;
            public AnimatedCounter Counter = null!;
            public Label Status = null!;
            public Label Details = null!;
            public ProgressBar Progress = null!;
            public long ProgressTarget = -1;
            public string CounterUnit = "";
            public Func<long, string>? CounterFormat;
            public bool IsShowing;
            public Tween? AnimTween;
        }

        private SkillAutomationHost(Game game, MultiSkillHudInstance hud, VBoxContainer parent)
        {
            _game = game;
            _hud = hud;
            var settings = AutomationConfigStore.Settings;
            _pinnedSkills = hud.AttachPinnedSkills(TogglePinnedSkill);
            _pinnedFocus = hud.AttachPinnedFocus(ToggleFocusPin);
            _pinnedSkills?.SetFocusPinWindow(_pinnedFocus?.Panel);
            _pinnedFocus?.SetLayoutCallback(() => _pinnedSkills?.ResolveOverlaps());
            _updateDialog = hud.AttachUpdateDialog(() => RefreshUpdateSettingsUi());
            _root = ModMenuSkin.Column(9);
            _root.Name = "AutomationControlCenter";
            _root.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            parent.AddChild(_root);

            var navigationPanel = new PanelContainer();
            navigationPanel.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Inset, ModMenuSkin.Border, ModMenuSkin.ShellRadius, 4, 4));
            _root.AddChild(navigationPanel);
            var navigation = ModMenuSkin.Row(4);
            navigationPanel.AddChild(navigation);
            string[] names = { "Skills", "Focus", "Combat", "Passives", "Settings" };
            _tabs = new Button[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int target = TabPages[i];
                var tab = ModMenuSkin.Button(names[i], () => NavigateTo(target));
                tab.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                tab.AddThemeFontSizeOverride("font_size", 13);
                _tabs[i] = tab;
                navigation.AddChild(tab);
            }
            _ = new SlidingSelection(navigation, _tabs, ModMenuSkin.TabBox);

            _viewport = new ScrollContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                // Don't propagate the page's minimum width or height into the fixed HUD.
                // A long dynamic label cannot push the surrounding window wider.
                HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever,
                VerticalScrollMode = ScrollContainer.ScrollMode.ShowAlways,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                FollowFocus = false
            };
            _root.AddChild(_viewport);
            _scroll = new MenuScroll(_viewport);
            var pageStack = ModMenuSkin.Column();
            _pageStack = pageStack;
            _viewport.AddChild(pageStack);
            _pages = new VBoxContainer[7];
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i] = ModMenuSkin.Column(10);
                pageStack.AddChild(_pages[i]);
            }

            _gear = ModMenuSkin.Label("", 13, ModMenuSkin.Muted, wrap: true);
            _sales = ModMenuSkin.Label("", 13, ModMenuSkin.Muted, wrap: true);
            _browse = ModMenuSkin.Column(9);
            _pages[0].AddChild(_browse);

            // Compact skill icons replace search and filter; each jumps to its card. The bar sits above the
            // scrolling area so it stays in place while the skill list scrolls.
            _skillJump = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            _skillJump.AddThemeConstantOverride("h_separation", 4);
            _skillJump.AddThemeConstantOverride("v_separation", 4);
            _root.AddChild(_skillJump);
            _root.MoveChild(_skillJump, _viewport.GetIndex());
            // Its height depends on the menu width (icons wrap), known only after layout.
            _skillJump.Resized += UpdateViewportHeight;

            _passiveNav = ModMenuSkin.Row(7);
            _passiveNav.Visible = false;
            var passiveSpecs = new[] { ("Farming", 3), ("Ranching", 4) };
            _passiveButtons = new Button[passiveSpecs.Length];
            for (int i = 0; i < passiveSpecs.Length; i++)
            {
                var (name, target) = passiveSpecs[i];
                var button = ModMenuSkin.Button(name, () => NavigateTo(target));
                button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                _passiveButtons[i] = button;
                _passiveNav.AddChild(button);
            }
            _ = new SlidingSelection(_passiveNav, _passiveButtons, ModMenuSkin.TabBox, ModMenuSkin.ChoiceTrack);
            _root.AddChild(_passiveNav);
            _root.MoveChild(_passiveNav, _viewport.GetIndex());
            _passiveNav.Resized += UpdateViewportHeight;

            hud.PauseStateChanged += OnPauseStateChanged;

            _inspector = ModMenuSkin.Column(7);
            _inspector.Visible = false;
            _pages[0].AddChild(_inspector);
            _cards = ModMenuSkin.Column(8);
            _browse.AddChild(_cards);
            _noSkills = ModMenuSkin.Label("No matching skills", 13, ModMenuSkin.Muted);
            _browse.AddChild(_noSkills);

            BuildFocus();
            BuildCombat();
            BuildSettings();
            BuildFarming();
            BuildRanching();
            int initialPage = settings.ActiveMenuTab == 1 ? 0 : Math.Clamp(settings.ActiveMenuTab, 0, _pages.Length - 1);
            OpenPage(initialPage, false);
            _root.VisibilityChanged += RefreshRunningProgress;
            _root.VisibilityChanged += OnMenuVisibilityChanged;
            _pages[0].VisibilityChanged += RefreshRunningProgress;
            _pages[5].VisibilityChanged += OnFocusPageVisibilityChanged;
            _pages[2].VisibilityChanged += OnSettingsPageVisibilityChanged;
            UpdateViewportHeight();

            var timer = new Godot.Timer { WaitTime = 0.25, Autostart = true };
            timer.Timeout += Tick;
            _root.AddChild(timer);
            var farmTimer = new Godot.Timer { WaitTime = 0.10, Autostart = true };
            farmTimer.Timeout += RefreshFarmingLiveTimers;
            _root.AddChild(farmTimer);
            // SceneTree.ProcessFrame is emitted once per main-loop frame, even with the menu closed.
            // GameView.Bind runs before GameView enters the SceneTree, so subscribe on TreeEntered too
            // and always detach on TreeExiting to prevent duplicate sampling or retaining a previous save.
            SceneTree? frameTree = null;
            void SampleFrame() => PerfMonitor.ObserveFrame(_game.IsSaveLoaded && frameTree?.Paused == false && !BackgroundFrameLimit.Active);
            void AttachFrameSampler()
            {
                if (!_root.IsInsideTree()) return;
                var nextTree = _root.GetTree();
                if (nextTree == null || ReferenceEquals(frameTree, nextTree)) return;
                if (frameTree != null && GodotObject.IsInstanceValid(frameTree))
                    frameTree.ProcessFrame -= SampleFrame;
                frameTree = nextTree;
                frameTree.ProcessFrame += SampleFrame;
                BackgroundFrameLimit.Attach(frameTree.Root);
            }
            AttachFrameSampler();
            _root.TreeEntered += AttachFrameSampler;
            _root.TreeExiting += () =>
            {
                hud.PauseStateChanged -= OnPauseStateChanged;
                ModMenuSkin.ClearReveal(_revealedPageNodes, _transition);
                _transition = null;
                ModMenuSkin.ClearReveal(_revealedInspectorNodes, _inspectorTween);
                _inspectorTween = null;
                KillAdvancedReveal();
                KillCopyFeedback();
                if (frameTree != null && GodotObject.IsInstanceValid(frameTree)) frameTree.ProcessFrame -= SampleFrame;
                frameTree = null;
                BackgroundFrameLimit.Detach();
                HudMotion.Clear();
                PerfMonitor.ObserveFrame(false);
                _updateDialog?.Dispose();
                _updateDialog = null;
            };
        }

        internal static void Attach(Game game, MultiSkillHudInstance hud)
        {
            if (hud.AutomationContainer is { } container)
                _ = new SkillAutomationHost(game, hud, container);
        }

        private void Tick()
        {
            BackgroundFrameLimit.Sync();
            if (!_game.IsSaveLoaded || OfflineSummary.Running(_game) || _root.GetTree()?.Paused == true) return;
            MaybeStartStartupUpdateCheck();
            bool windowVisible = !MultiSkillHudInstance.IsWindowMinimized();
            bool visible = windowVisible && _root.IsVisibleInTree();
            bool pinsVisible = windowVisible && AutomationConfigStore.Settings.PinnedSkillIds.Count > 0;
            bool focusPinVisible = windowVisible && AutomationConfigStore.Settings.FocusPlanPinned;
            bool refresh = (visible || pinsVisible) && (_dirty || ++_ticks % GraphicsOptions.RefreshPasses(AutomationConfigStore.Settings) == 0);
            long hudStarted = 0;
            try
            {
                SkillAutomationEngine.TickSlice(_game, executeActions: true, forceAll: false, rebuildSnapshot: refresh);
                hudStarted = PerfMonitor.Start();
                if (focusPinVisible) RefreshPinnedFocus();
                else _pinnedFocus?.Hide();
                if (refresh)
                {
                    _dirty = false;
                    if (pinsVisible) _pinnedSkills?.Update(_game, SkillAutomationEngine.Snapshot);
                }
                if (pinsVisible && !refresh) _pinnedSkills?.RefreshExperience(_game);
                if (!visible) return;
                _scroll.CaptureAnchor();
                if (!refresh)
                {
                    RefreshRunningProgress();
                    if ((_pages[5].Visible || _pages[3].Visible || _pages[4].Visible) && _game.IsSaveLoaded) RefreshFocusLiveCounters();
                    if (_pages[2].Visible && _game.IsSaveLoaded) RefreshSpendingPanels();
                    if (_pages[3].Visible && _game.IsSaveLoaded) RefreshFarmingCountdown();
                    return;
                }
                UpdateViewportHeight();
                ModMenuSkin.SetText(_gear, "Gear · " + SkillAutomationEngine.GearSummary);
                ModMenuSkin.SetText(_sales, "Bank · " + SkillAutomationEngine.AutoSellSummary);
                if (_pages[0].Visible) UpdateCards();
                RefreshFocusOptions();
                if (_pages[2].Visible) { RefreshSpending(); RefreshHealth(); RefreshSectionFourDiagnostics(); }
                if (_pages[3].Visible) RefreshFarmingStatus();
                if (_pages[4].Visible) RefreshRanchMaintenance();
            }
            catch (Exception ex)
            {
                ModLogger.Error($"Control center: {ex.Message}");
            }
            finally
            {
                if (hudStarted != 0) PerfMonitor.EndHudPass(hudStarted);
            }
        }

        private void OnPauseStateChanged()
        {
            if (!GodotObject.IsInstanceValid(_root)) return;
            _dirty = true;
            if (!_game.IsSaveLoaded) return;
            UpdateCards();
            RefreshFocusOptions();
        }

        private void UpdateViewportHeight()
        {
            SyncSkillJumpBar();
            // The fixed parent allocates the remaining height to the ExpandFill scroll area.
            // Visible pinned headers consume that budget, never increase the panel size.
        }

        private void SyncSkillJumpBar()
        {
            bool show = _pages[0].Visible && _browse.Visible && _skillJump.GetChildCount() > 0;
            if (_skillJump.Visible != show) _skillJump.Visible = show;
            bool showPassive = _pages[3].Visible || _pages[4].Visible;
            if (_passiveNav.Visible != showPassive) _passiveNav.Visible = showPassive;
            bool showSettings = _pages[2].Visible;
            if (_settingsHeader != null && _settingsHeader.Visible != showSettings) _settingsHeader.Visible = showSettings;
            if (showPassive && _passiveButtons.Length >= 2)
            {
                ModMenuSkin.SelectTab(_passiveButtons[0], _pages[3].Visible);
                ModMenuSkin.SelectTab(_passiveButtons[1], _pages[4].Visible);
            }
        }

        private void OpenPage(int page, bool animate)
        {
            for (int i = 0; i < _pages.Length; i++)
                _pages[i].Visible = i == page;
            UpdateViewportHeight();
            for (int i = 0; i < _tabs.Length; i++)
                ModMenuSkin.SelectTab(_tabs[i], TabPages[i] == (page == 4 ? 3 : page));
            _scroll.Reset();
            Control? revealRoot = page switch
            {
                0 => _browse.Visible ? _cards : _inspector,
                2 => _settingsTab switch { 0 => _basicSettings, 1 => _graphicsSettings, _ => null },
                _ => _pages[page]
            };
            _transition = ModMenuSkin.RevealCards(revealRoot, _revealedPageNodes, _transition, animate && !_navigating);
            RefreshRunningProgress();
            if (page != 5) MarkCompletionNeedsReveal();
            if (page is 5 or 6) RefreshFocusOptions();
            if (page == 2 && _game.IsSaveLoaded)
            {
                RefreshSpending();
                RefreshSectionFourDiagnostics(force: true);
            }
            if (page == 2) RefreshHealth();
            if (page == 3 && _game.IsSaveLoaded) RefreshFarmingStatus();
            if (page == 4 && _game.IsSaveLoaded) RefreshRanchMaintenance();
            if (animate)
            {
                AutomationConfigStore.Settings.ActiveMenuTab = page;
                AutomationConfigStore.Save();
            }
            _dirty = true;
        }

        private void Commit()
        {
            AutomationConfigStore.SaveUserEdit();
            SkillAutomationEngine.InvalidateFocusCache(_game);
            SkillAutomationEngine.InvalidateGearCache(_game);
            SkillAutomationEngine.InvalidateCombatCache(_game);
            SkillAutomationEngine.InvalidateAutoSellCache(_game);
            _dirty = true;
        }

        private VBoxContainer Section(VBoxContainer page, string title)
        {
            var backdrop = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            backdrop.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Surface, ModMenuSkin.Border, ModMenuSkin.CardRadius, 10, 9));
            page.AddChild(backdrop);
            var column = ModMenuSkin.Column(8);
            backdrop.AddChild(column);
            column.AddChild(MelvorNativeChrome.MakeSectionHeaderBand(title));
            WinterTheme.Attach(backdrop, WinterSurface.Ledge);
            return column;
        }

        private CheckButton Switch(VBoxContainer section, string title, bool value, Action<bool> apply, string? info = null)
        {
            var control = new CheckButton
            {
                Text = title, ButtonPressed = value,
                CustomMinimumSize = new Vector2(0, 44),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                ClipText = false, TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming
            };
            HudMotion.AttachSwitch(control);
            control.Toggled += state => { apply(state); Commit(); };
            section.AddChild(control);
            HudTooltip.Set(control, info ?? title);
            RegisterSetting(section, title, info ?? title, control);
            return control;
        }

        private OptionButton Choose(VBoxContainer section, string title, IReadOnlyList<string> names, int selected, Action<int> apply, string? info = null)
        {
            var caption = ModMenuSkin.Label(title, 12, ModMenuSkin.Muted);
            section.AddChild(caption);
            var box = CreateChoice();
            string tip = info ?? $"Choose how {title.ToLowerInvariant()} is applied.";
            box.AccessibilityName = title;
            foreach (string name in names) box.AddItem(name);
            box.Select(Math.Clamp(selected, 0, names.Count - 1));
            box.ItemSelected += index => { apply((int)index); Commit(); };
            section.AddChild(box);
            HudTooltip.Set(box, tip);
            RegisterSetting(section, title, tip, caption, box);
            return box;
        }

        private void NamedChoice(VBoxContainer section, string title, string current, IEnumerable<(string Id, string Name)> choices, Action<string> apply)
        {
            var options = new[] { (Id: "", Name: "Automatic") }.Concat(choices
                .Where(option => option.Id.Length > 0).DistinctBy(option => option.Id)
                .OrderBy(option => option.Name, StringComparer.CurrentCultureIgnoreCase)).ToArray();
            Choose(section, title, options.Select(option => option.Name).ToArray(),
                Array.FindIndex(options, option => option.Id == current), index => apply(options[index].Id));
        }

        private LineEdit Number(VBoxContainer section, string title, long initial, long min, long max, Action<long> apply, string? info = null)
        {
            var row = ModMenuSkin.Row();
            row.AddChild(ModMenuSkin.Label(title, 12, wrap: true));
            var input = new LineEdit
            {
                Text = initial.ToString(CultureInfo.InvariantCulture),
                CustomMinimumSize = new Vector2(110, 32),
                Alignment = HorizontalAlignment.Right, AccessibilityName = title,
                TooltipText = info ?? $"Set {title.ToLowerInvariant()} from {min:N0} to {max:N0}."
            };
            long saved = initial;
            void Submit()
            {
                if (long.TryParse(input.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
                {
                    value = Math.Clamp(value, min, max);
                    if (value != saved)
                    {
                        saved = value;
                        apply(value);
                        Commit();
                    }
                }
                input.Text = saved.ToString(CultureInfo.InvariantCulture);
            }
            input.TextSubmitted += _ => Submit();
            input.FocusExited += Submit;
            row.AddChild(input);
            section.AddChild(row);
            RegisterSetting(section, title, input.TooltipText, row);
            return input;
        }

        private void Slider(VBoxContainer section, string title, int current, int minimum, int maximum, Action<int> apply)
        {
            var value = ModMenuSkin.Label($"{title}  {current}%", 14, ModMenuSkin.Muted, wrap: true);
            section.AddChild(value);
            var slider = new HSlider
            {
                MinValue = minimum,
                MaxValue = maximum,
                Step = 1,
                Value = current,
                Scrollable = false,
                CustomMinimumSize = new Vector2(0, 44),
                AccessibilityName = title,
                TooltipText = $"Set {title.ToLowerInvariant()} between {minimum}% and {maximum}%."
            };
            bool dragging = false;
            slider.DragStarted += () => dragging = true;
            slider.DragEnded += changed =>
            {
                dragging = false;
                if (changed) Commit();
            };
            slider.ValueChanged += selected =>
            {
                apply((int)selected);
                ModMenuSkin.SetText(value, $"{title}  {(int)selected}%");
                if (!dragging) Commit();
            };
            section.AddChild(slider);
        }

        private OptionButton TargetChoice(VBoxContainer parent, string title, Action<int> onSelected)
        {
            parent.AddChild(ModMenuSkin.Label(title, 13, ModMenuSkin.Muted));
            var list = CreateChoice();
            list.ItemSelected += index => onSelected((int)index);
            parent.AddChild(list);
            return list;
        }

        private OptionButton CreateChoice(bool expand = true)
        {
            var choice = new OptionButton
            {
                SizeFlagsHorizontal = expand ? Control.SizeFlags.ExpandFill : Control.SizeFlags.ShrinkEnd,
                CustomMinimumSize = new Vector2(expand ? 0 : 122, 40),
                FitToLongestItem = false, ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
            };
            var popup = choice.GetPopup();
            popup.MaxSize = new Vector2I(0, 420);
            popup.AddThemeConstantOverride("icon_max_width", 18);
            popup.VisibilityChanged += () =>
            {
                foreach (var part in popup.GetChildren(includeInternal: true).OfType<Control>()) HudMotion.Restore(part);
                if (!popup.Visible || !HudMotion.Enabled) return;
                _scroll.CancelMovement();
                // The list's own contents count as visible only after this signal.
                Callable.From(() =>
                {
                    if (!GodotObject.IsInstanceValid(popup) || !popup.Visible) return;
                    foreach (var part in popup.GetChildren(includeInternal: true).OfType<Control>())
                        HudMotion.Enter(part, new Vector2(0, -12), seconds: 0.24f);
                }).CallDeferred();
            };
            return choice;
        }

        /// <summary>Changes the shown choice only when it differs and the list isn't open, so an open dropdown is never reset.</summary>
        private static void SelectQuietly(OptionButton list, int index)
        {
            if (list.GetPopup().Visible || list.Selected == index) return;
            list.Select(index);
        }

        private static void FillChoices(OptionButton list, (string Id, string Name)[] entries, string empty)
        {
            list.Clear();
            list.AddItem(empty);
            foreach (var entry in entries) list.AddItem(entry.Name);
        }

        private void BuildFocus()
        {
            var s = AutomationConfigStore.Settings;
            var plan = Section(_pages[5], "Focus Plan");
            _focusPinButton = ModMenuSkin.Button("", ToggleFocusPin, "Pin Focus Plan");
            _focusPinButton.CustomMinimumSize = new Vector2(36, 36);
            _focusPinButton.IconAlignment = HorizontalAlignment.Center;
            _focusPinButton.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            if (plan.GetChild(0) is PanelContainer band && band.GetChildCount() > 0 && band.GetChild(0) is HBoxContainer bandRow)
                bandRow.AddChild(_focusPinButton);
            else if (plan.GetChild(0) is Label headingLabel)
            {
                var headingRow = ModMenuSkin.Row(8);
                headingLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                headingLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                headingLabel.Reparent(headingRow);
                headingRow.AddChild(_focusPinButton);
                plan.AddChild(headingRow);
                plan.MoveChild(headingRow, 0);
            }
            else
                plan.AddChild(_focusPinButton);
            UpdateFocusPinButton();
            _focusDetails = ModMenuSkin.Label("", 15, ModMenuSkin.FocusAccent, wrap: true, strong: true);
            _focusDetails.Visible = false;
            plan.AddChild(_focusDetails);
            _skillTarget = TargetChoice(plan, "Skill", index =>
            {
                if (index < 1) AutomationConfigStore.ToggleFocusSkill(null);
                else if (index <= _skillOptions.Length && s.FocusSkillId != _skillOptions[index - 1].Id)
                    AutomationConfigStore.ToggleFocusSkill(_skillOptions[index - 1].Id);
                Commit();
                RefreshFocusOptions();
            });
            var orders = Enum.GetValues<FocusOrder>();
            Choose(plan, "Priority", orders.Select(FocusPolicy.Label).ToArray(), (int)s.FocusOrder,
                index => s.FocusOrder = orders[index]);
            _reservedPanel = new PanelContainer { Visible = true };
            _reservedPanel.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Inset, ModMenuSkin.Border, ModMenuSkin.InsetRadius));
            plan.AddChild(_reservedPanel);
            var reservations = ModMenuSkin.Column(5);
            _reservedPanel.AddChild(reservations);
            reservations.AddChild(ModMenuSkin.Label("Reserved Resources", 14, ModMenuSkin.Text, strong: true));
            _reservedList = ModMenuSkin.Column(4);
            _reservedList.Visible = false;
            reservations.AddChild(_reservedList);
            _reservedDetails = ModMenuSkin.Label("", 13, ModMenuSkin.Muted, wrap: true);
            reservations.AddChild(_reservedDetails);

            _focusEstimateRow = ModMenuSkin.Row(8);
            _focusEstimateRow.Visible = false;
            plan.AddChild(_focusEstimateRow);
            _focusEstimateTarget = ModMenuSkin.Label("", 13, ModMenuSkin.Muted);
            _focusEstimateTarget.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _focusEstimateTarget.ClipText = true;
            _focusEstimateTarget.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _focusEstimateRow.AddChild(_focusEstimateTarget);
            _focusEstimateValue = ModMenuSkin.Label("", 13, ModMenuSkin.Teal, strong: true);
            _focusEstimateValue.HorizontalAlignment = HorizontalAlignment.Right;
            _focusEstimateValue.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            _focusEstimateValue.AutowrapMode = TextServer.AutowrapMode.Off;
            _focusEstimateRow.AddChild(_focusEstimateValue);

            _focusPotionStatus = ModMenuSkin.Label("", 13, ModMenuSkin.Muted, wrap: true);
            _focusPotionStatus.Visible = false;
            plan.AddChild(_focusPotionStatus);
            _focusAssignments = Section(_pages[5], "Focus Assignments");
            _focusAssignmentsEmpty = ModMenuSkin.Label("No helpers assigned", 13, ModMenuSkin.Muted);
            _focusAssignments.AddChild(_focusAssignmentsEmpty);

            var quests = Section(_pages[5], "Quest");
            _questTarget = TargetChoice(quests, "Journal quest", index =>
            {
                AutomationConfigStore.SetQuestFocus(index > 0 && index <= _questOptions.Length ? _questOptions[index - 1].Id : null);
                Commit();
                RefreshFocusOptions();
            });
            Switch(quests, "Prepare turn-in items", s.PrepareQuestTurnIns, value => s.PrepareQuestTurnIns = value,
                "Run one eligible skill at a time for the current item requirement.");
            Switch(quests, "Submit turn-ins and claim rewards", s.SubmitQuestTurnIns, value => s.SubmitQuestTurnIns = value,
                "Off by default. Hands in the quest's items and currency once all are spendable, confirms met objectives, starts the quest and claims its rewards. Turn-ins can't be undone; dialogue stays manual.");
            quests.AddChild(ModMenuSkin.Button("Open Journal", () => _hud.NavigateToSkillPage("MelvorBase:Quests")));

            var completion = Section(_pages[5], "Completion Log");
            Switch(completion, "Completionist mode", s.CompletionistMode, value => s.CompletionistMode = value,
                "Off by default. Free helpers make one of each of the next few items you haven't found yet. Focus work always comes first; combat drops and slow passive crops aren't chased.");
            _completionDetails = ModMenuSkin.Label("Completion Log not read yet", 13, ModMenuSkin.Muted, wrap: true);
            completion.AddChild(_completionDetails);
            AttachCompletionPanels(completion);
            _questPreview = ModMenuSkin.Column(6);
            _questPreview.Visible = false;
            quests.AddChild(_questPreview);
            var questCard = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            questCard.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Inset, ModMenuSkin.Border, ModMenuSkin.InsetRadius));
            _questPreview.AddChild(questCard);
            var questCardBody = ModMenuSkin.Column(6);
            questCard.AddChild(questCardBody);
            _questDetails = ModMenuSkin.Label("", 15, ModMenuSkin.FocusAccent, strong: true);
            _questDetails.ClipText = true;
            _questDetails.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            questCardBody.AddChild(_questDetails);

            static Label MakeQuestRow(VBoxContainer parent, string key, Color valueColor, out HBoxContainer row)
            {
                row = ModMenuSkin.Row(8);
                parent.AddChild(row);
                var caption = ModMenuSkin.Label(key, 12, ModMenuSkin.Muted);
                caption.CustomMinimumSize = new Vector2(88, 0);
                caption.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
                caption.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
                caption.AutowrapMode = TextServer.AutowrapMode.Off;
                row.AddChild(caption);
                var value = ModMenuSkin.Label("", 13, valueColor, wrap: true);
                value.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                value.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
                value.MaxLinesVisible = 8;
                row.AddChild(value);
                return value;
            }

            _questObjective = MakeQuestRow(questCardBody, "Objective", ModMenuSkin.Text, out _questObjectiveRow);
            _questRequirements = MakeQuestRow(questCardBody, "Needs", ModMenuSkin.Amber, out _questRequirementsRow);
            _questSuppliers = MakeQuestRow(questCardBody, "Helpers", ModMenuSkin.HelperAccent, out _questSuppliersRow);
            _questJournal = MakeQuestRow(questCardBody, "Next step", ModMenuSkin.Teal, out _questJournalRow);
        }

        private static readonly (string Id, string Name)[] CombatOptions =
            new[] { "Attack", "Strength", "Defence", "Ranged", "Magic" }.Select(name => ("MelvorBase:" + name, name)).ToArray();

        private void BuildSalePreview(VBoxContainer section)
        {
            var previewBox = new VBoxContainer { Visible = false };
            var summary = ModMenuSkin.Label("", 13, ModMenuSkin.Teal, wrap: true);
            var lines = ModMenuSkin.Column(3);
            previewBox.AddChild(summary);
            previewBox.AddChild(lines);
            const int previewCap = 6;
            var previewRows = new (HBoxContainer Row, TextureRect Icon, Label Name, Label Price)[previewCap];
            for (int i = 0; i < previewCap; i++)
            {
                var row = ModMenuSkin.Row(4);
                row.Visible = false;
                var icon = ModMenuSkin.Icon(HudIcons.Get(HudIcon.Coin, ModMenuSkin.Amber), 18);
                var label = ModMenuSkin.Label("", 12);
                label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                label.ClipText = true;
                label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                var price = ModMenuSkin.Label("", 12, ModMenuSkin.Muted);
                row.AddChild(icon);
                row.AddChild(label);
                row.AddChild(price);
                lines.AddChild(row);
                previewRows[i] = (row, icon, label, price);
            }
            var overflowLabel = ModMenuSkin.Label("", 12, ModMenuSkin.Muted);
            overflowLabel.Visible = false;
            lines.AddChild(overflowLabel);
            AutoSellPlanner.SalePreview? approved = null;
            Button confirm = null!, copy = null!;
            void ShowPreview(string prefix = "")
            {
                approved = SkillAutomationEngine.PreviewManualSale(_game);
                previewBox.Visible = true;
                summary.Text = prefix + approved.Summary;
                for (int i = 0; i < previewCap; i++)
                {
                    var slot = previewRows[i];
                    if (i < approved.Lines.Count)
                    {
                        var entry = approved.Lines[i];
                        slot.Icon.Visible = entry.Item.Icon != null;
                        if (entry.Item.Icon != null && slot.Icon.Texture != entry.Item.Icon)
                            slot.Icon.Texture = entry.Item.Icon;
                        ModMenuSkin.SetText(slot.Name, entry.Item.DisplayName?.Singular ?? entry.Item.LocalId);
                        ModMenuSkin.SetText(slot.Price, $"x{HudNumber.Format(entry.Quantity)} / {HudNumber.Format(entry.Gold)} GP");
                        slot.Row.Visible = true;
                    }
                    else
                    {
                        slot.Row.Visible = false;
                    }
                }
                if (approved.Lines.Count > previewCap)
                {
                    ModMenuSkin.SetText(overflowLabel, $"+{approved.Lines.Count - previewCap} more - copy full list");
                    overflowLabel.Visible = true;
                }
                else
                {
                    overflowLabel.Visible = false;
                }
                confirm.Disabled = approved.Lines.Count == 0 || AutomationConfigStore.Settings.PreviewOnly;
                copy.Disabled = approved.Lines.Count == 0;
            }
            var preview = ModMenuSkin.Button("Preview Sale", () => ShowPreview(), "Preview the next manual sweep using current protections. Nothing is sold.");
            section.AddChild(preview);
            RegisterSetting(section, preview.Text, preview.TooltipText, preview);
            copy = ModMenuSkin.Button("Copy Full List", () => { if (approved != null) DisplayServer.ClipboardSet(approved.Describe()); });
            confirm = ModMenuSkin.Button("Confirm Sale", () =>
            {
                if (approved == null || AutomationConfigStore.Settings.PreviewOnly) return;
                if (!SkillAutomationEngine.ExecuteApprovedManualSale(_game, approved))
                {
                    ShowPreview("Changed - review again: ");
                    return;
                }
                approved = null; previewBox.Visible = false; _dirty = true;
            }, "Sell only after a fresh preview matches the approved quantities. Dry run cannot sell.");
            var actions = new HBoxContainer();
            copy.SizeFlagsHorizontal = confirm.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            actions.AddChild(copy); actions.AddChild(confirm);
            previewBox.AddChild(actions);
            section.AddChild(previewBox);
        }

        private void BuildMaterialSaleRules(VBoxContainer section, AutomationSettings settings)
        {
            var cache = StaticGameCache.Get(_game);
            var items = _game.Data.GetDataRegistryOutput<Item>().GetAllObjects()
                .DistinctBy(item => item.Id).OrderBy(item => item.DisplayName?.Singular ?? item.LocalId).ToArray();
            if (items.Length == 0) return;
            settings.AutoSellMaterialReserves ??= new(StringComparer.Ordinal);

            section.AddChild(ModMenuSkin.Label("Material Sale Rules", 15, ModMenuSkin.Text));
            var search = new LineEdit { PlaceholderText = "Search items by name...", AccessibilityName = "Search materials",
                CustomMinimumSize = new Vector2(0, 36), ClearButtonEnabled = true };
            section.AddChild(search);
            var filter = CreateChoice();
            foreach (var name in new[] { "Configured rules", "In bank", "All items" }) filter.AddItem(name);
            filter.Select(settings.AutoSellMaterialReserves.Count > 0 ? 0 : 1);
            filter.AccessibilityName = "Material rule filter";
            section.AddChild(filter);
            const int pageSize = 12;
            const int rowHeight = 38;
            const int rowGap = 4;
            const int totalRows = pageSize / 2;
            const int gridHeight = totalRows * rowHeight + (totalRows - 1) * rowGap;
            var count = ModMenuSkin.Label("", 12, ModMenuSkin.Muted);
            count.AutowrapMode = TextServer.AutowrapMode.Off;
            count.ClipText = true;
            count.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            count.CustomMinimumSize = new Vector2(0, 28);
            var gridHost = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, gridHeight) };
            gridHost.AddThemeConstantOverride("separation", 0);
            var rows = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, gridHeight) };
            rows.AddThemeConstantOverride("h_separation", 4);
            rows.AddThemeConstantOverride("v_separation", rowGap);
            var emptyState = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
            emptyState.CustomMinimumSize = new Vector2(0, gridHeight);
            emptyState.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            emptyState.HorizontalAlignment = HorizontalAlignment.Center;
            emptyState.VerticalAlignment = VerticalAlignment.Center;
            emptyState.Visible = false;
            gridHost.AddChild(rows);
            gridHost.AddChild(emptyState);
            section.AddChild(gridHost);
            var pages = new HBoxContainer { CustomMinimumSize = new Vector2(0, 34) };
            section.AddChild(pages);
            int page = 0;
            Item[] visibleItems = Array.Empty<Item>();
            Item? chosen = null;
            string Name(Item item) => item.DisplayName?.Singular ?? item.LocalId;
            int Stock(Item item) => cache.Bank?.Inventory?.GetQuantity(item) ?? 0;
            var editor = new PanelContainer();
            editor.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Inset, ModMenuSkin.Border, ModMenuSkin.InsetRadius));
            var body = ModMenuSkin.Column(6);
            editor.AddChild(body);
            section.AddChild(editor);
            var selectedName = ModMenuSkin.Label("", 14, ModMenuSkin.Text, wrap: true);
            var status = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
            string acceptedKeepText = "1,000";
            var keep = new LineEdit { Text = acceptedKeepText, PlaceholderText = "Spare quantity to keep",
                AccessibilityName = "Material spare quantity to retain", CustomMinimumSize = new Vector2(0, 34) };
            static bool TryKeepQuantity(string text, out int quantity)
            {
                quantity = 0;
                return text.All(ch => char.IsAsciiDigit(ch) || ch == ',')
                    && int.TryParse(text.Replace(",", "", StringComparison.Ordinal), NumberStyles.None,
                        CultureInfo.InvariantCulture, out quantity);
            }
            keep.TextChanged += input =>
            {
                int digitsBeforeCaret = input.Take(keep.CaretColumn).Count(char.IsAsciiDigit);
                if (input.Length == 0)
                    acceptedKeepText = "";
                else if (TryKeepQuantity(input, out int quantity))
                    acceptedKeepText = quantity.ToString("N0", CultureInfo.InvariantCulture);
                if (keep.Text == acceptedKeepText) return;
                keep.Text = acceptedKeepText;
                int position = 0;
                while (position < acceptedKeepText.Length && digitsBeforeCaret > 0)
                    if (char.IsAsciiDigit(acceptedKeepText[position++])) digitsBeforeCaret--;
                keep.CaretColumn = position;
            };
            keep.GuiInput += input =>
            {
                if (input is not InputEventKey { Pressed: true, ShiftPressed: false, CtrlPressed: false, AltPressed: false, MetaPressed: false } key
                    || keep.HasSelection()) return;
                int caret = keep.CaretColumn;
                if (key.Keycode == Key.Delete && caret < keep.Text.Length && keep.Text[caret] == ',')
                    keep.CaretColumn = caret + 1;
                else if (key.Keycode == Key.Backspace && caret > 0 && keep.Text[caret - 1] == ',')
                    keep.CaretColumn = caret - 1;
            };
            body.AddChild(selectedName);
            body.AddChild(status);
            body.AddChild(ModMenuSkin.Label("Keep this many spare units", 12, ModMenuSkin.Muted));
            body.AddChild(keep);
            var slotButtons = new Button[pageSize];
            var slotItems = new Item?[pageSize];
            Button save = null!, protect = null!, prev = null!, next = null!, protectPage = null!;
            for (int slot = 0; slot < pageSize; slot++)
            {
                int slotIdx = slot;
                var cell = new Control
                {
                    CustomMinimumSize = new Vector2(0, rowHeight),
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                var button = ModMenuSkin.Button(string.Empty, () =>
                {
                    if (slotItems[slotIdx] is not { } picked) return;
                    chosen = picked;
                    RefreshEditor();
                    RefreshRows();
                });
                button.AddThemeConstantOverride("icon_max_width", 18);
                button.Alignment = HorizontalAlignment.Left;
                button.ClipText = true;
                button.CustomMinimumSize = new Vector2(0, rowHeight);
                button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                button.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                button.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                button.Visible = false;
                slotButtons[slot] = button;
                cell.AddChild(button);
                rows.AddChild(cell);
            }
            save = ModMenuSkin.Button("Save Material Sale Rule", () =>
            {
                if (chosen == null || !AutoSellPlanner.SupportsMaterialRule(chosen)) return;
                if (!TryKeepQuantity(keep.Text, out int floor))
                {
                    status.Text = "Enter a non-negative whole number.";
                    return;
                }
                settings.AutoSellMaterialReserves[chosen.Id] = floor;
                SkillAutomationEngine.InvalidateAutoSellCache(_game);
                Commit();
                RefreshEditor(); RefreshRows();
            });
            protect = ModMenuSkin.Button("Remove Rule / Protect Item", () =>
            {
                if (chosen == null) return;
                settings.AutoSellMaterialReserves.Remove(chosen.Id);
                SkillAutomationEngine.InvalidateAutoSellCache(_game);
                Commit();
                RefreshEditor(); RefreshRows();
            });
            body.AddChild(save);
            body.AddChild(protect);
            prev = ModMenuSkin.Button("", () => { page--; RefreshRows(); }, "Previous materials page");
            next = ModMenuSkin.Button("", () => { page++; RefreshRows(); }, "Next materials page");
            prev.AccessibilityName = "Previous materials page";
            next.AccessibilityName = "Next materials page";
            prev.Icon = HudIcons.Get(HudIcon.Left, ModMenuSkin.Text);
            next.Icon = HudIcons.Get(HudIcon.Right, ModMenuSkin.Text);
            foreach (var nav in new[] { prev, next })
            {
                nav.CustomMinimumSize = new Vector2(34, 34);
                nav.IconAlignment = HorizontalAlignment.Center;
                nav.AddThemeStyleboxOverride("normal", ModMenuSkin.SharedBox(ModMenuSkin.Inset, ModMenuSkin.Border, ModMenuSkin.SmallRadius, 4, 3));
                nav.AddThemeStyleboxOverride("hover", ModMenuSkin.SharedBox(ModMenuSkin.Surface, ModMenuSkin.Teal, ModMenuSkin.SmallRadius, 4, 3));
            }
            count.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            count.HorizontalAlignment = HorizontalAlignment.Center;
            count.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            pages.AddChild(prev); pages.AddChild(count); pages.AddChild(next);
            protectPage = ModMenuSkin.Button("Protect Page", () =>
            {
                foreach (var item in visibleItems) settings.AutoSellMaterialReserves.Remove(item.Id);
                SkillAutomationEngine.InvalidateAutoSellCache(_game);
                Commit(); RefreshEditor(); RefreshRows();
            }, "Remove sale rules for all items shown on this page; no items are sold.");
            section.AddChild(protectPage);

            void RefreshEditor()
            {
                editor.Visible = chosen != null;
                if (chosen == null) return;
                bool active = settings.AutoSellMaterialReserves.TryGetValue(chosen.Id, out int floor);
                int stock = Stock(chosen);
                selectedName.Text = Name(chosen);
                acceptedKeepText = (active ? floor : 1000).ToString("N0", CultureInfo.InvariantCulture);
                keep.Text = acceptedKeepText;
                bool supportsRule = AutoSellPlanner.SupportsMaterialRule(chosen);
                if (active)
                {
                    var ctx = new AutoContext(cache, settings.AutoPrepare, settings.AutoEatEnabled, settings.KeepOneInBank,
                        settings.AutoOpenOpenables, cache.CachedFocusUpgradeReserve, readOnly: true);
                    status.Text = $"{stock:N0} in bank · {AutoSellPlanner.DescribeMaterialRule(ctx, chosen, settings)}";
                }
                else
                {
                    status.Text = supportsRule ? $"Protected · {stock:N0} in bank" : $"{stock:N0} in bank · no GP sale price";
                }
                keep.Editable = supportsRule;
                save.Disabled = !supportsRule;
                protect.Disabled = !active;
                save.Text = active ? "Update sale rule" : "Allow excess sale";
            }

            void RefreshRows()
            {
                string query = search.Text.Trim();
                IEnumerable<Item> candidates = items;
                if (filter.Selected == 1 && cache.Bank?.Inventory is { } inventory)
                    candidates = inventory.Stacks.Where(stack => stack.Item != null && stack.Quantity > 0)
                        .Select(stack => stack.Item!).DistinctBy(item => item.Id).OrderBy(Name);
                var matches = candidates.Where(item => (filter.Selected != 0 || settings.AutoSellMaterialReserves.ContainsKey(item.Id))
                    && (query.Length == 0 || Name(item).Contains(query, StringComparison.CurrentCultureIgnoreCase)
                        || item.LocalId.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
                int totalPages = Math.Max(1, (matches.Length + pageSize - 1) / pageSize);
                page = Math.Clamp(page, 0, totalPages - 1);
                count.Text = $"{settings.AutoSellMaterialReserves.Count:N0} rules · {matches.Length:N0} matches · {page + 1}/{totalPages}";
                prev.Disabled = page == 0;
                next.Disabled = page + 1 >= totalPages;
                visibleItems = matches.Skip(page * pageSize).Take(pageSize).ToArray();
                protectPage.Disabled = !visibleItems.Any(item => settings.AutoSellMaterialReserves.ContainsKey(item.Id));
                rows.Visible = matches.Length > 0;
                emptyState.Visible = matches.Length == 0;
                if (matches.Length == 0)
                {
                    for (int slot = 0; slot < pageSize; slot++)
                    {
                        slotItems[slot] = null;
                        var b = slotButtons[slot];
                        b.Visible = false;
                        b.AccessibilityName = string.Empty;
                    }
                    emptyState.Text = filter.Selected == 0
                        ? "No matching rules. Choose In bank or All materials to add one."
                        : "No matching materials.";
                    return;
                }
                for (int slot = 0; slot < pageSize; slot++)
                {
                    var button = slotButtons[slot];
                    if (slot >= visibleItems.Length)
                    {
                        slotItems[slot] = null;
                        button.Visible = false;
                        button.AccessibilityName = string.Empty;
                        button.Text = string.Empty;
                        button.Icon = null;
                        continue;
                    }
                    var item = visibleItems[slot];
                    slotItems[slot] = item;
                    bool active = settings.AutoSellMaterialReserves.TryGetValue(item.Id, out int floor);
                    string itemName = Name(item);
                    button.Text = itemName;
                    if (button.Icon != item.Icon) button.Icon = item.Icon;
                    button.AccessibilityName = "Material " + itemName;
                    HudTooltip.Set(button, $"{itemName} · {Stock(item):N0} in bank\n" + (active ? $"Keep {floor:N0} spare units, plus protected stock" : "Protected from material sales"));
                    ModMenuSkin.Select(button, active || chosen == item,
                        accent: chosen == item ? ModMenuSkin.GearAccent : ModMenuSkin.Teal);
                    button.Visible = true;
                }
            }
            search.TextChanged += _ => { page = 0; RefreshRows(); };
            filter.ItemSelected += _ => { page = 0; RefreshRows(); };
            editor.Visible = false;
            RefreshRows();
            HudTooltip.Set(filter, "Highlighted items have sale rules. Each rule keeps the specified spare quantity in addition to active reservations.");
            editor.TooltipText = "Retains the configured spare units plus locks and active reservations.";
        }

        private static void AddSectionIcon(VBoxContainer section, Texture2D? icon)
        {
            if (icon == null || section.GetChildCount() == 0) return;
            if (section.GetChild(0) is PanelContainer band && band.GetChildCount() > 0 && band.GetChild(0) is HBoxContainer bandRow)
            {
                var tex = ModMenuSkin.Icon(icon, 20);
                tex.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                bandRow.AddChild(tex);
                bandRow.MoveChild(tex, 0);
                return;
            }
            if (section.GetChild(0) is not Label heading) return;
            var row = ModMenuSkin.Row(7);
            row.AddChild(ModMenuSkin.Icon(icon, 24));
            heading.Reparent(row);
            heading.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            section.AddChild(row);
            section.MoveChild(row, 0);
        }

        private void BuildCombat()
        {
            var s = AutomationConfigStore.Settings;
            var training = Section(_pages[6], "Combat Training");
            var combatCache = StaticGameCache.Get(_game);
            AddSectionIcon(training, combatCache.SkillById?.GetValueOrDefault("MelvorBase:Attack")?.Icon as Texture2D);
            _combatTarget = TargetChoice(training, "Training skill", index =>
            {
                if (index == 0)
                {
                    if (s.CombatTrainingSkillId is { } trainingId) AutomationConfigStore.SetSkillEnabled(trainingId, false);
                    s.CombatTrainingSkillId = null;
                    RefreshCombatStances();
                    Commit();
                    return;
                }
                if (index > CombatOptions.Length) return;
                s.CombatTrainingSkillId = CombatOptions[index - 1].Id;
                AutomationConfigStore.SetSkillEnabled(s.CombatTrainingSkillId, true);
                RefreshCombatStances();
                Commit();
            });
            FillChoices(_combatTarget, CombatOptions, "Select a combat skill");
            for (int index = 0; index < CombatOptions.Length; index++)
                if (combatCache.SkillById?.GetValueOrDefault(CombatOptions[index].Id)?.Icon is Texture2D skillIcon)
                    _combatTarget.SetItemIcon(index + 1, skillIcon);
            training.AddChild(ModMenuSkin.Label("Allowed stance · select one", 13, ModMenuSkin.Muted));
            _combatStances = new MenuButton { Text = "Primary only (auto)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 40), AccessibilityName = "Allowed combat stance",
                Flat = false, Alignment = HorizontalAlignment.Left, IconAlignment = HorizontalAlignment.Right,
                Icon = HudIcons.Get(HudIcon.Down, ModMenuSkin.Muted), ClipText = true,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand };
            HudTooltip.Set(_combatStances, "Choose one native stance at a time. Primary only uses the automatic choice. Stances marked + also train another skill.");
            var stancePopup = _combatStances.GetPopup();
            stancePopup.HideOnCheckableItemSelection = true; // single choice
            stancePopup.AddThemeConstantOverride("icon_max_width", 18);
            _combatStances.AboutToPopup += () => { _stanceMenuKey = ""; RefreshCombatStances(); };
            stancePopup.IdPressed += id => ChangeCombatStance((int)id);
            training.AddChild(_combatStances);
            _combatStanceStatus = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
            training.AddChild(_combatStanceStatus);
            RefreshCombatStances();

            _slayerContracts = Switch(training, "Use Slayer contracts",
                s.UseSlayerContracts || AutomationConfigStore.IsSkillEnabled(GameIds.Slayer),
                value => AutomationConfigStore.SetSlayerContractsEnabled(value),
                "Enables Slayer and prefers safe contract targets while you train your selected combat skill. " +
                "If no safe contract is available, ordinary training can continue. A Slayer focus waits for a valid contract.");
            Switch(training, "Clear each dungeon once", s.ClearDungeonsOnce, value => s.ClearDungeonsOnce = value,
                "Off by default. When no task or goal needs combat, clear every unlocked dungeon one time once it passes the safety check (quickest first), then go back to normal training.");

            var healing = Section(_pages[6], "Healing");
            Switch(healing, "Automatic healing", s.AutoEatEnabled, value => s.AutoEatEnabled = value,
                "Use food automatically for combat, Thieving, and Agility when allowed in the skill's Details.");
            _healTrainingSkill = Switch(healing, "Heal the selected training skill", true, value =>
            {
                if (s.CombatTrainingSkillId is { } id) AutomationConfigStore.Controls(id).AutoEat = value;
            });
            int threshold = s.CombatEatBelowPercent ?? AutomationConfigStore.Controls(s.CombatTrainingSkillId ?? "MelvorBase:Attack").EatBelowPercent;
            Slider(healing, "Heal below", threshold, 1, 100, value => s.CombatEatBelowPercent = value);

            var supplies = Section(_pages[6], "Supplies");
            Switch(supplies, "Ask helpers to restock healing food", s.RestockHealingFood, value => s.RestockHealingFood = value,
                "Helpers keep the healing food target in stock for combat, Thieving and Agility.");
            Number(supplies, "Healing food target", s.FoodStockTarget, 1, 1000, value => s.FoodStockTarget = (int)value);
            Switch(supplies, "Borrow helpers for combat supplies", s.CombatSupplyHelpers, value => s.CombatSupplyHelpers = value,
                "If Ranged or Magic is not focused and cannot fight, allow helpers to recover essential ammo or runes. Routine combat supplies and Prayer sourcing require combat focus. Gear upgrades and healing have separate settings.");

            var lighting = Section(_pages[6], "Darkness & Lanterns");
            Switch(lighting, "Manage lanterns automatically", s.ManageCombatDarkness, value => s.ManageCombatDarkness = value,
                "Use spare native offhand light in dark areas. Requires best gear, prepare supplies and the selected skill's Auto Loadout. The selected combat stance and task gear are protected.");
            Switch(lighting, "Craft/restock lit lanterns", s.CraftCombatLanterns, value => s.CraftCombatLanterns = value,
                "Only while the selected combat training skill is focused, ask enabled helpers to make lit lanterns when compatible light is needed. Never borrow helpers for routine background lantern supplies.");
            Switch(lighting, "Prefer permanent light sources", s.PreferPermanentLight, value => s.PreferPermanentLight = value,
                "Use a usable permanent light source instead of consuming lanterns when it covers the remaining darkness.");
            Number(lighting, "Lantern stock target", s.LanternStockTarget, 1, 500, value => s.LanternStockTarget = (int)value);
            _combatLightingStatus = ModMenuSkin.Label("", 13, ModMenuSkin.Text, wrap: true);
            lighting.AddChild(_combatLightingStatus);

            var prayer = Section(_pages[6], "Prayer");
            AddSectionIcon(prayer, combatCache.SkillById?.GetValueOrDefault("MelvorBase:Prayer")?.Icon as Texture2D);
            const string prayerId = "MelvorBase:Prayer";
            _combatPrayer = Switch(prayer, "Enable Prayer support", AutomationConfigStore.IsSkillEnabled(prayerId),
                value => AutomationConfigStore.SetSkillEnabled(prayerId, value));
            Switch(prayer, "Keep prayers active", s.MaintainCombatPrayers, value => s.MaintainCombatPrayers = value);
            Switch(prayer, "Auto-Refill Prayer", s.PrayerRefillEnabled, value => s.PrayerRefillEnabled = value,
                "Turn on Auto-Bury and Firemaking Blessed Fuel to refill toward the Prayer point target from spare stock with Auto and Prayer enabled. Stocked blessed fuel is burned under any Focus; helpers gather more only while combat or Prayer is focused. Bank locks and reserves stay protected; choose allowed items below.");
            // one icon per buryable item; highlighted = buried, click to keep that item out of Auto-Bury.
            var buryHeader = ModMenuSkin.Label("Allowed bones and ashes", 12, ModMenuSkin.Muted);
            prayer.AddChild(buryHeader);
            BuildAutoBuryItems(prayer, s);
            var fuelHeader = ModMenuSkin.Label("Allowed blessed fuel", 12, ModMenuSkin.Muted);
            prayer.AddChild(fuelHeader);
            BuildPrayerFuelItems(prayer, s, combatCache);
            Number(prayer, "Prayer point target", s.PrayerPointTarget, 12, 10000, value => s.PrayerPointTarget = (int)value);
            _prayerReserve = ModMenuSkin.Label("", 13, ModMenuSkin.Text, wrap: true);
            prayer.AddChild(_prayerReserve);

            var equipment = Section(_pages[6], "Gear");
            Choose(equipment, "Combat gear", new[] { "Off", "Base gear", "Best gear" },
                !s.CombatBestGear ? 0 : s.CombatBaseGearOnly ? 1 : 2,
                choice => { s.CombatBestGear = choice != 0; s.CombatBaseGearOnly = choice == 1; },
                "Base gear requests ordinary equipment without Bank upgrades. Best gear also requests upgraded equipment. Both can equip better owned gear; Off leaves gear alone.");
            equipment.AddChild(_gear);
            equipment.AddChild(ModMenuSkin.Label("Every skill equips its own best gear, tool, potion and utility items in its own loadout. "
                + "Combat equipment is only changed for combat. Turn this off per skill under Details › Loadout.", 12, ModMenuSkin.Muted, wrap: true));
            Switch(equipment, "Prepare supplies and upgrades", s.AutoPrepare, value => s.AutoPrepare = value);
        }

        private Label? _healthVersion;
        private Label? _healthSummary;
        private Label? _healthBuild;
        private Label? _healthIssues;

        /// <summary>only the version and title, the profile (name and ID) and the verified Steam build, colour-coded,
        /// plus one coloured word when the mod runs in safe mode or has stopped itself. Feature counts, Harmony details,
        /// errors, helper stalls and config warnings live in Copy diagnostics (ModHealth.DescribeForDiagnostics).</summary>
        private void RefreshHealth()
        {
            if (_healthSummary == null || _healthIssues == null) return;
            ShowAnimatedLine(_healthSummary, $"Profile · {AutomationConfigStore.ActiveProfileLabel}");
            if (_healthBuild != null)
            {
                var (buildText, buildColor) = ModVersion.GameVerified switch
                {
                    true => ($"Steam build {ModVersion.VerifiedSteamBuild} · verified", ModMenuSkin.Teal),
                    false => ($"Steam build not verified (expected {ModVersion.VerifiedSteamBuild})", ModMenuSkin.Amber),
                    _ => ("Steam build not checked yet", ModMenuSkin.Muted)
                };
                WinterPalette.SetColor(_healthBuild, "font_color", buildColor);
                ShowAnimatedLine(_healthBuild, buildText);
            }
            bool stopped = !string.IsNullOrEmpty(ModHealth.GlobalSafeStopReason);
            WinterPalette.SetColor(_healthIssues, "font_color", stopped ? ModMenuSkin.Red : ModMenuSkin.Amber);
            ShowAnimatedLine(_healthIssues, stopped ? "Stopped" : ModVersion.ReducedSafeMode ? "Safe Mode" : "");
        }

        private void MaybeStartStartupUpdateCheck()
        {
            if (_startupUpdateCheckStarted || !ModUpdater.EnableBackgroundAutoCheck) return;
            if (!ModController.Config.AutoCheckUpdates) return;
            _startupUpdateCheckStarted = true;
            BeginUpdateCheck(userInitiated: false);
        }

        internal async void BeginUpdateCheck(bool userInitiated)
        {
            if (_updateCheckInFlight) return;
            _updateCheckInFlight = true;
            if (userInitiated)
                RefreshUpdateSettingsUi("Checking GitHub Releases...");

            UpdateCheckResult result;
            try
            {
                result = await ModUpdater.CheckForUpdateAsync(ModVersion.Number).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                result = new UpdateCheckResult(false, false, null, "Update check failed.", ex.Message);
            }

            Callable.From(() =>
            {
                _updateCheckInFlight = false;
                if (!GodotObject.IsInstanceValid(_root)) return;
                ApplyUpdateCheckResult(result, userInitiated);
            }).CallDeferred();
        }

        private void ApplyUpdateCheckResult(UpdateCheckResult result, bool userInitiated)
        {
            if (result.UpdateAvailable && result.Update is { } update)
            {
                bool alreadyKnown = string.Equals(_availableUpdate?.Version, update.Version, StringComparison.OrdinalIgnoreCase);
                _availableUpdate = update;
                if (!alreadyKnown)
                {
                    Melvor2MultiSkill.ModLogger.Info($"GitHub update available: v{update.Version} ({update.ZipName})");
                    ModNotifications.Post(NoticeLevel.Info, $"Mod update v{update.Version} is available on GitHub.");
                }
                RefreshUpdateSettingsUi();

                bool skipped = string.Equals(ModController.Config.SkippedUpdateVersion,
                    update.Version, StringComparison.OrdinalIgnoreCase);
                if (userInitiated || !skipped)
                    _updateDialog?.ShowUpdate(update);
                return;
            }

            if (result.Checked && !result.UpdateAvailable)
            {
                _availableUpdate = null;
                RefreshUpdateSettingsUi(result.StatusMessage, isError: false);
                return;
            }

            if (userInitiated)
            {
                string err = string.IsNullOrWhiteSpace(result.ErrorMessage) ? result.StatusMessage : result.ErrorMessage;
                RefreshUpdateSettingsUi($"Update check failed: {err}", isError: true);
            }
            else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                Melvor2MultiSkill.ModLogger.Info($"Background update check skipped: {result.ErrorMessage}");
            }
        }

        private void RefreshUpdateSettingsUi(string? customStatus = null, bool isError = false)
        {
            if (_updateStatusLabel == null) return;
            if (_checkUpdatesButton != null)
            {
                _checkUpdatesButton.Disabled = _updateCheckInFlight;
                _checkUpdatesButton.Text = _updateCheckInFlight ? "Checking..." : "Check for updates";
            }
            if (!string.IsNullOrWhiteSpace(customStatus))
            {
                WinterPalette.SetColor(_updateStatusLabel, "font_color",
                    isError ? ModMenuSkin.Red : _updateCheckInFlight ? ModMenuSkin.Muted : ModMenuSkin.Teal);
                ModMenuSkin.SetText(_updateStatusLabel, customStatus);
                if (_installUpdateButton != null) _installUpdateButton.Visible = _availableUpdate != null;
                return;
            }
            if (_availableUpdate is { } update)
            {
                bool skipped = string.Equals(ModController.Config.SkippedUpdateVersion,
                    update.Version, StringComparison.OrdinalIgnoreCase);
                string suffix = skipped ? " (skipped prompt)" : "";
                WinterPalette.SetColor(_updateStatusLabel, "font_color", ModMenuSkin.Teal);
                ModMenuSkin.SetText(_updateStatusLabel, $"Update available: v{update.Version} (installed {ModVersion.Display}){suffix}");
                if (_installUpdateButton != null)
                {
                    _installUpdateButton.Visible = true;
                    _installUpdateButton.Text = $"Install v{update.Version}...";
                }
                return;
            }
            WinterPalette.SetColor(_updateStatusLabel, "font_color", ModMenuSkin.Muted);
            ModMenuSkin.SetText(_updateStatusLabel, $"Installed: {ModVersion.Display}");
            if (_installUpdateButton != null) _installUpdateButton.Visible = false;
        }

        private void ChangeCombatStance(int index)
        {
            var settings = AutomationConfigStore.Settings;
            if (settings.CombatTrainingSkillId is not { } skill || !CombatFocusAutomation.IsPrimaryCombatSkill(skill)) return;
            settings.CombatAllowedStances ??= new(StringComparer.OrdinalIgnoreCase);
            if (index < 0) return;
            // one stance at a time - a character trains with a single stance. Picking the selected stance again goes
            // back to the automatic choice.
            if (index == 0) settings.CombatAllowedStances.Remove(skill);
            else if (index <= _stanceChoices.Length)
            {
                string id = _stanceChoices[index - 1].Id;
                if (settings.CombatAllowedStances.TryGetValue(skill, out var selected) && selected.Count == 1 && selected[0] == id)
                    settings.CombatAllowedStances.Remove(skill);
                else
                    settings.CombatAllowedStances[skill] = new List<string> { id };
            }
            _stanceMenuKey = "";
            RefreshCombatStances();
            Commit();
        }

        private void RefreshCombatStances()
        {
            if (_combatStances == null || _combatStanceStatus == null) return;
            var settings = AutomationConfigStore.Settings;
            var id = settings.CombatTrainingSkillId;
            var cache = StaticGameCache.Get(_game);
            var local = id?.Split(':')[^1] ?? "";
            var selected = CombatFocusAutomation.AllowedStanceIds(local);
            string key = id + "|" + (cache.AllEquipmentItems?.Count ?? 0) + "|" + string.Join("|", selected);
            if (_stanceMenuKey != key)
            {
                _stanceMenuKey = key;
                _stanceChoices = CombatFocusAutomation.TrainingStances(cache, local);
                var menu = _combatStances.GetPopup();
                menu.Clear();
                menu.AddRadioCheckItem("Primary only (automatic)", 0);
                menu.SetItemChecked(0, selected.Count == 0);
                menu.SetItemTooltip(0, $"Only stances awarding {local} and passive Hitpoints XP.");
                menu.AddSeparator(local.Length == 0 ? "Native stances" : local + " stances");
                var availabilityContext = new AutoContext(cache, settings.AutoPrepare, settings.AutoEatEnabled,
                    settings.KeepOneInBank, settings.AutoOpenOpenables, cache.CachedFocusUpgradeReserve, readOnly: true);
                for (int i = 0; i < _stanceChoices.Length; i++)
                {
                    var stance = _stanceChoices[i];
                    var name = stance.DisplayName?.Text ?? stance.LocalId;
                    var other = stance.ExperienceGain.Where(g => g.Component?.Entity != null && g.Component.Entity.LocalId != "Hitpoints" && g.Component.Entity.LocalId != local && g.ExperiencePerDamage > 0)
                        .Select(g => g.Component.Entity.LocalId).Distinct().ToArray();
                    var available = CombatFocusAutomation.Availability(availabilityContext, stance);
                    menu.AddRadioCheckItem(name + (other.Length == 0 ? "" : " +" + string.Join(", ", other)) + " · " + available.Badge, i + 1);
                    int menuIndex = menu.ItemCount - 1;
                    menu.SetItemChecked(menuIndex, selected.Contains(stance.Id, StringComparer.Ordinal));
                    if (stance.ExperienceGain.Where(g => g.Component?.Entity != null && g.Component.Entity.LocalId != "Hitpoints")
                        .OrderByDescending(g => g.ExperiencePerDamage).FirstOrDefault()?.Component?.Entity?.Icon is Texture2D stanceIcon)
                        menu.SetItemIcon(menuIndex, stanceIcon);
                    menu.SetItemTooltip(menuIndex, CombatFocusAutomation.DescribeStance(stance) + "\n" + available.Reason);
                }
                _combatStances.Disabled = id == null || _stanceChoices.Length == 0;
                _combatStances.Text = selected.Count == 0 ? "Primary only (auto)" : string.Join(", ", _stanceChoices
                    .Where(stance => selected.Contains(stance.Id, StringComparer.Ordinal)).Select(stance => stance.DisplayName?.Text ?? stance.LocalId));
            HudTooltip.Set(_combatStances, "Click to choose the " + local + " stance. Stances marked + also train another skill. Hover each choice for the native XP split.");
            }
            var active = cache.Combat?.Player?.Stats.AttackStance.Value;
            string status = id != null && active != null && cache.Combat?.Action.IsStarted == true
                ? "Active: " + (active.DisplayName?.Text ?? active.LocalId) : "";
            _combatStanceStatus.Visible = status.Length > 0;
            ModMenuSkin.SetText(_combatStanceStatus, status);
        }

        private void RefreshFocusOptions()
        {
            if (!_game.IsSaveLoaded || !_pages[5].Visible && !_pages[6].Visible) return;
            var s = AutomationConfigStore.Settings;
            bool prayerEnabled = AutomationConfigStore.IsSkillEnabled("MelvorBase:Prayer");
            _combatPrayer?.SetPressedNoSignal(prayerEnabled);
            bool slayerContracts = AutomationConfigStore.Settings.UseSlayerContracts || AutomationConfigStore.IsSkillEnabled(GameIds.Slayer);
            _slayerContracts?.SetPressedNoSignal(slayerContracts);
            if (_pages[6].Visible)
                ShowLine(_combatLightingStatus, AutomationConfigStore.AutomationRunning && s.CombatTrainingSkillId != null && AutomationConfigStore.IsSkillEnabled(s.CombatTrainingSkillId)
                    ? StaticGameCache.Get(_game).CombatLightingStatus : "Automatic lantern management paused");
            if (_pages[6].Visible)
                ShowLine(_prayerReserve, prayerEnabled && (s.BuryBonesForPrayer || s.AutoBurnBlessedFuel) && AutomationConfigStore.AutomationRunning
                    ? StaticGameCache.Get(_game).PrayerReserveStatus
                    : !prayerEnabled && s.PrayerRefillEnabled ? "Auto-Refill Prayer is waiting: turn on Enable Prayer support" : "Automatic Prayer refill paused");
            if (_combatTarget != null)
                SelectQuietly(_combatTarget, Array.FindIndex(CombatOptions, option => option.Id == s.CombatTrainingSkillId) + 1);
            if (_pages[6].Visible) RefreshCombatStances();
            if (_pages[6].Visible)
            {
                if (_healTrainingSkill != null)
                {
                    string? training = s.CombatTrainingSkillId;
                    _healTrainingSkill.Disabled = training == null;
                    _healTrainingSkill.SetPressedNoSignal(training != null && AutomationConfigStore.Controls(training).AutoEat);
                }
            }
            if (!_pages[5].Visible || _skillTarget == null || _questTarget == null) return;
            // Alphabetical, so the lists don't reshuffle whenever skills start or stop.
            var skills = SkillAutomationEngine.GetOrderedSkills(_game).Where(skill => skill.LocalId != "Hitpoints")
                .Select(skill => (skill.EntityId, skill.DisplayName))
                .OrderBy(skill => skill.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
            if ((_skillTarget.ItemCount == 0 || !_skillOptions.SequenceEqual(skills))
                && !_skillTarget.GetPopup().Visible)
            {
                _skillOptions = skills;
                FillChoices(_skillTarget, _skillOptions, "No skill focus");
            }
            SelectQuietly(_skillTarget, Array.FindIndex(_skillOptions, choice => choice.Id == s.FocusSkillId) + 1);
            var quests = QuestFocus.Available(_game);
            var questOptions = new[] { (QuestFocus.AutoId, "Auto (next quest)") }
                .Concat(quests.Select(quest => (quest.Data.Id, quest.DisplayName?.Text ?? quest.Data.Id))).ToArray();
            if ((_questTarget.ItemCount == 0 || !_questOptions.SequenceEqual(questOptions)) && !_questTarget.GetPopup().Visible)
            {
                _questOptions = questOptions;
                FillChoices(_questTarget, _questOptions, "No quest focus");
            }
            SelectQuietly(_questTarget, Array.FindIndex(_questOptions, choice => choice.Id == s.FocusQuestId) + 1);
            var current = QuestFocus.Selected(_game, s.FocusQuestId);
            var ctx = RefreshFocusPlan();
            if (_questPreview != null) _questPreview.Visible = current != null;
            if (current != null && ctx != null)
            {
                var plan = QuestFocus.Preview(ctx, current);
                ShowLine(_questDetails, plan.Heading);
                ShowQuestRow(_questObjectiveRow, _questObjective, plan.Objective);
                ShowQuestRow(_questRequirementsRow, _questRequirements, plan.Requirements);
                ShowQuestRow(_questSuppliersRow, _questSuppliers, plan.Preparation);
                ShowQuestRow(_questJournalRow, _questJournal, plan.Journal);
            }
        }

        private static void ShowQuestRow(HBoxContainer? row, Label? label, string value)
        {
            ShowLine(label, value);
            if (row != null) row.Visible = value.Length > 0;
        }

        private static void ShowLine(Label? label, string value)
        {
            if (label == null) return;
            ModMenuSkin.SetText(label, value);
            label.Visible = value.Length > 0;
        }

        private static void ShowAnimatedLine(Label? label, string value)
        {
            if (label == null) return;
            bool becameVisible = !label.Visible && value.Length > 0;
            label.Visible = value.Length > 0;
            if (value.Length == 0) return;
            if (becameVisible)
            {
                ModMenuSkin.SetText(label, value);
                ModMenuSkin.RevealText(label, 0.24, 0.25f);
            }
            else
            {
                ModMenuSkin.SetAnimatedText(label, value);
            }
        }

        private static string JoinLines(string a, string b, string c)
        {
            int nonEmpty = (a.Length > 0 ? 1 : 0) + (b.Length > 0 ? 1 : 0) + (c.Length > 0 ? 1 : 0);
            if (nonEmpty == 0) return string.Empty;
            if (nonEmpty == 1) return a.Length > 0 ? a : (b.Length > 0 ? b : c);
            var sb = new System.Text.StringBuilder(a.Length + b.Length + c.Length + 2);
            if (a.Length > 0) sb.Append(a);
            if (b.Length > 0) { if (sb.Length > 0) sb.Append('\n'); sb.Append(b); }
            if (c.Length > 0) { if (sb.Length > 0) sb.Append('\n'); sb.Append(c); }
            return sb.ToString();
        }

        private static readonly StyleBoxFlat AssignmentBarTrack = ModMenuSkin.Box(ModMenuSkin.ProgressTrack, ModMenuSkin.ProgressTrackBorder, 1, 0, 0);
        private static readonly StyleBoxFlat AssignmentBarFill = ModMenuSkin.Box(ModMenuSkin.ExperienceAccent, ModMenuSkin.ExperienceAccent, 1, 0, 0);
        private static readonly StyleBoxFlat JumpNormalStyle = ModMenuSkin.Box(ModMenuSkin.SkillTileFill, ModMenuSkin.SkillTileBorder, ModMenuSkin.SmallRadius, 3, 3);
        private static readonly StyleBoxFlat JumpHoverStyle = ModMenuSkin.Box(ModMenuSkin.HeaderSurface, ModMenuSkin.Amber, ModMenuSkin.SmallRadius, 3, 3);
        private static readonly StyleBoxFlat JumpPressedStyle = ModMenuSkin.Box(ModMenuSkin.Inset.Lerp(ModMenuSkin.Amber, 0.22f), ModMenuSkin.Amber, ModMenuSkin.SmallRadius, 3, 3);

        private AutoContext? RefreshFocusPlan()
        {
            if (_focusDetails == null || _reservedPanel == null || _reservedDetails == null
                || _focusAssignments == null) return null;

            var settings = AutomationConfigStore.Settings;
            var live = StaticGameCache.Get(_game);
            bool preview = settings.PreviewOnly;
            var ctx = preview ? SkillAutomationEngine.ReadFocusPreview(_game)
                : new AutoContext(live, settings.AutoPrepare, settings.AutoEatEnabled, settings.KeepOneInBank,
                    settings.AutoOpenOpenables, live.CachedFocusUpgradeReserve, readOnly: true);
            var cache = ctx.Cache;
            var bank = cache.Bank;
            long gold = cache.CachedFocusUpgradeReserve;
            var summary = preview ? "Preview · " + cache.CachedFocusSummary : SkillAutomationEngine.FocusSummary;
            if (!preview && cache.CachedFocusShopTargetName.Length > 0 && (gold > 0 || cache.ReservedFocusItems.Count > 0))
                summary = $"Upgrade · {cache.CachedFocusShopTargetName}";
            ModMenuSkin.SetAnimatedText(_focusDetails, summary);
            if (_focusPotionStatus != null)
            {
                string potionStatus = cache.FocusPotionOwner == settings.FocusSkillId ? (cache.FocusPotionStatus ?? "") : "";
                _focusPotionStatus.Visible = potionStatus.Length > 0;
                ModMenuSkin.SetText(_focusPotionStatus, potionStatus);
            }
            RefreshFocusEstimate(ctx);
            if (_completionDetails != null)
            {
                CompletionTracker.Refresh(_game, live, ModClock.UtcNow);
                ModMenuSkin.SetAnimatedText(_completionDetails, CompletionTracker.Describe(live));
                RefreshCompletionPanels(live);
            }

            var holds = RefreshReservedRows(cache, bank, gold);
            ModMenuSkin.SetText(_reservedDetails, holds.Count > 0 ? string.Join("\n", holds) : "Nothing reserved");
            _reservedDetails.Visible = holds.Count == 0;
            if (_reservedList != null) _reservedList.Visible = holds.Count > 0;

            RefreshHelperAssignments(live, ctx, preview);
            return ctx;
        }

        private void RefreshPassiveUpkeepAssignments()
        {
            if (!_game.IsSaveLoaded) return;
            var settings = AutomationConfigStore.Settings;
            var live = StaticGameCache.Get(_game);
            bool preview = settings.PreviewOnly;
            var ctx = preview ? SkillAutomationEngine.ReadFocusPreview(_game)
                : new AutoContext(live, settings.AutoPrepare, settings.AutoEatEnabled, settings.KeepOneInBank,
                    settings.AutoOpenOpenables, live.CachedFocusUpgradeReserve, readOnly: true);
            RefreshHelperAssignments(live, ctx, preview);
        }

        private void RefreshHelperAssignments(StaticGameCache live, AutoContext ctx, bool preview)
        {
            if (_focusAssignments == null) return;
            var cache = ctx.Cache;
            var settings = AutomationConfigStore.Settings;
            var skills = SkillAutomationEngine.GetOrderedSkills(_game);
            var active = SidebarCircleSync.GetActiveSkillActions(_game);
            int focusCount = 0;
            int farmUpkeepCount = 0;
            int ranchUpkeepCount = 0;
            var visibleAssignments = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool animateCards = _ticks > 0 && (_pages[5].IsVisibleInTree() || _pages[3].IsVisibleInTree() || _pages[4].IsVisibleInTree())
                && !settings.ReducedMotion;
            foreach (var skill in skills)
            {
                var request = preview ? cache.CachedFocusOverrides.GetValueOrDefault(skill.EntityId) : skill.SupplyRequest;
                if (request == null) continue;
                if (!string.IsNullOrEmpty(request.ForSkillId) && string.Equals(request.ForSkillId, skill.EntityId, StringComparison.OrdinalIgnoreCase))
                    continue;

                VBoxContainer? group;
                if (!request.IsUpkeep)
                {
                    group = _focusAssignments;
                    focusCount++;
                }
                else if (string.Equals(request.ForSkillId, "MelvorBase:Ranching", StringComparison.OrdinalIgnoreCase)
                    || request.Objective is "Enclosure repairs" or "Feed buffer")
                {
                    group = _ranchUpkeep;
                    if (group != null) ranchUpkeepCount++;
                }
                else
                {
                    group = _farmingUpkeep;
                    if (group != null) farmUpkeepCount++;
                }
                if (group == null) continue;

                visibleAssignments.Add(skill.EntityId);
                if (!_assignmentViews.TryGetValue(skill.EntityId, out var view))
                    _assignmentViews[skill.EntityId] = view = MakeAssignment(skill, group);
                else if (view.Wrapper.GetParent() != group)
                {
                    if (view.AnimTween != null && GodotObject.IsInstanceValid(view.AnimTween))
                    {
                        view.AnimTween.Kill();
                        view.AnimTween = null;
                    }
                    view.Wrapper.Reparent(group);
                }

                var action = FindLiveAction(live, active, skill.EntityId);
                var status = preview
                    ? new SkillActivityLine(request.Ready ? SkillActivityKind.Helping : SkillActivityKind.Waiting,
                        request.Ready ? "Ready to start" : "Needs supplies", "", "")
                    : SkillActivity.Describe(skill, action, AutomationConfigStore.AutomationRunning);
                string blocker = preview ? request.DescribeBlocker(ctx) : skill.HelperBlocker;
                var (currentQty, targetQty, unit, hasProgress) = ResolveAssignmentProgress(ctx, cache, skill.EntityId, request);

                ModMenuSkin.SetText(view.TargetTag, request.IsUpkeep ? "Upkeep" : $"For {request.ForSkillName}");
                Color tagColor = request.IsUpkeep ? ModMenuSkin.HelperAccent : ModMenuSkin.FocusAccent;
                WinterPalette.SetColor(view.TargetTag, "font_color", tagColor);

                ApplyAssignmentCounter(view, currentQty, targetQty, unit, hasProgress);
                var liveProd = DescribeLiveProduction(action, request);
                ModMenuSkin.SetText(view.Status, FormatAssignmentStatus(status, request, liveProd, blocker, skill.Status, preview));
                SetActivityColor(view.Status, AssignmentStatusKind(status, liveProd, request, preview));
                ModMenuSkin.SetText(view.Details, FormatAssignmentDetails(ctx, cache, skill.EntityId, request, skill.HelperDetails, preview, hasProgress));
                AnimateAssignment(view, show: true, animateCards);
            }
            foreach (var (id, view) in _assignmentViews)
                if (!visibleAssignments.Contains(id))
                    AnimateAssignment(view, show: false, animateCards);

            // Sections stay in place; an empty one shows a short placeholder instead of disappearing.
            if (_focusAssignmentsEmpty != null) _focusAssignmentsEmpty.Visible = focusCount == 0;
            if (_farmingUpkeepEmpty != null) _farmingUpkeepEmpty.Visible = farmUpkeepCount == 0;
            if (_ranchUpkeepEmpty != null) _ranchUpkeepEmpty.Visible = ranchUpkeepCount == 0;
        }

        private List<string> RefreshReservedRows(StaticGameCache cache, BankEntity? bank, long gold) =>
            RefreshReservedRowsInto(cache, bank, gold, _reservedRows, _reservedList);

        private static bool ShowCombatGearReserves(StaticGameCache cache) =>
            AutomationConfigStore.Settings.AutoPrepare
            && AutomationConfigStore.Settings.CombatBestGear
            && CombatFocusAutomation.CombatIdsSet.Any(id =>
                CombatFocusAutomation.IsPrimaryCombatSkill(id) && AutomationConfigStore.IsSkillEnabled(id));

        private static long GoldAvailableForKind(StaticGameCache cache, string? focusSkillId, long walletGold,
            GoldRowKind kind, bool subtractsFocusHolds)
        {
            switch (kind)
            {
                case GoldRowKind.Bank:
                    return Math.Max(0, walletGold);
                case GoldRowKind.Quest:
                    return Math.Max(0, walletGold - Math.Max(0, cache.BankSpaceGoldNeeded));
                case GoldRowKind.Ranch:
                {
                    long focusOnly = Math.Max(0, cache.CachedFocusUpgradeReserve - Math.Max(0, cache.ActiveQuestGold));
                    long prior = AutomationBudget.AddReserve(cache.BankSpaceGoldNeeded, cache.ActiveQuestGold);
                    if (!cache.RanchInvestmentIsStarter && !string.Equals(focusSkillId, "MelvorBase:Ranching", StringComparison.OrdinalIgnoreCase))
                        prior = AutomationBudget.AddReserve(prior, focusOnly);
                    return Math.Max(0, walletGold - prior);
                }
                case GoldRowKind.Focus:
                {
                    if (!subtractsFocusHolds) return Math.Max(0, walletGold);
                    long budgetHold = AutomationBudget.PrioritizedGoldHold(focusSkillId, cache.BankSpaceGoldNeeded);
                    long cacheHold = AutomationBudget.AddReserve(
                        Math.Max(0, cache.BankSpaceGoldNeeded),
                        string.Equals(focusSkillId, "MelvorBase:Quests", StringComparison.OrdinalIgnoreCase)
                            ? 0 : Math.Max(0, cache.ActiveQuestGold));
                    return Math.Max(0, walletGold - Math.Max(budgetHold, cacheHold));
                }
                default:
                    return Math.Max(0, walletGold);
            }
        }

        private static long ItemAvailableForRow(StaticGameCache cache, BankEntity? bank, Item? item, bool keepOne, bool allowLastCopy)
        {
            if (item == null || bank?.Inventory == null) return 0;
            int raw = bank.Inventory.GetQuantity(item);
            if (cache.IsBankItemLocked(bank.Inventory, item)) return 0;
            if (allowLastCopy) return raw;
            return keepOne ? Math.Max(0, raw - 1) : raw;
        }

        // Both the Focus menu and its floating pin use the exact same resource rows and reservation math.
        internal static List<string> RefreshReservedRowsInto(StaticGameCache cache, BankEntity? bank, long gold,
            Dictionary<string, ReservedResourceRow> rows, VBoxContainer? destination)
        {
            var holds = new List<string>();
            var activeKeys = new HashSet<string>(StringComparer.Ordinal);
            bool keepOne = AutomationConfigStore.Settings.KeepOneInBank;
            bool showGear = ShowCombatGearReserves(cache);
            Texture2D? coinIcon = null;
            int order = 0;

            void UpsertRow(string key, Texture2D? icon, string labelName, long banked, long target, string suffix,
                Item? item, bool isGold, bool subtractsFocusHolds = false, GoldRowKind goldKind = GoldRowKind.None, bool allowLastCopy = false, long priorGold = 0,
                string statusTag = "", string readyTag = "", string tooltip = "")
            {
                activeKeys.Add(key);
                if (!rows.TryGetValue(key, out var row))
                    row = rows[key] = CreateReservedRow(icon, labelName, destination);
                row.Item = item;
                row.IsGold = isGold;
                row.SubtractsFocusHolds = subtractsFocusHolds;
                row.GoldKind = goldKind;
                row.PriorGold = priorGold;
                row.AllowLastCopy = allowLastCopy;
                row.ReadyTag = readyTag;
                row.Row.Visible = true;
                if (destination != null && row.Row.GetIndex() != order)
                    destination.MoveChild(row.Row, order);
                order++;
                if (icon != null && row.Icon.Texture != icon) row.Icon.Texture = icon;
                ModMenuSkin.SetText(row.Name, labelName);
                bool hasStatus = !string.IsNullOrEmpty(statusTag);
                row.StatusLabel.Visible = hasStatus;
                if (hasStatus) ModMenuSkin.SetText(row.StatusLabel, statusTag);
            HudTooltip.Set(row.Row, tooltip);
            HudTooltip.Set(row.Name, tooltip);
            HudTooltip.Set(row.StatusLabel, tooltip);
                if (row.Target != target || row.Suffix != suffix || row.Format == null)
                {
                    row.Target = target;
                    row.Suffix = suffix;
                    long t = target;
                    string s = suffix;
                    row.Format = val => $"{HudNumber.Format(val)}/{HudNumber.Format(t)}{s}";
                }
                row.Counter.Set(Math.Min(banked, target), row.Format);
                bool complete = banked >= target;
                Color countColor = complete ? ModMenuSkin.Teal : ModMenuSkin.Amber;
                Color nameColor = complete ? ModMenuSkin.Teal : ModMenuSkin.Text;
                Color tagColor = complete ? ModMenuSkin.Teal : ModMenuSkin.Muted;
                WinterPalette.SetColor(row.CountLabel, "font_color", countColor);
                WinterPalette.SetColor(row.Name, "font_color", nameColor);
                WinterPalette.SetColor(row.StatusLabel, "font_color", tagColor);
            }

            foreach (var entry in ReservationPlan.Items(cache, showGear))
            {
                long banked = ItemAvailableForRow(cache, bank, entry.Item, keepOne, entry.AllowLastCopy);
                string name = entry.Item.DisplayName?.Singular ?? entry.Item.LocalId;
                holds.Add($"{name} - {HudNumber.Format(Math.Min(banked, entry.Quantity))}/{HudNumber.Format(entry.Quantity)}");
                UpsertRow(entry.Key, entry.Item.Icon, name, banked, entry.Quantity, "", entry.Item,
                    isGold: false, allowLastCopy: entry.AllowLastCopy, statusTag: entry.StatusTag, readyTag: entry.ReadyTag, tooltip: entry.Tooltip);
            }
            long bankGold = Math.Max(0, cache.BankSpaceGoldNeeded);
            long questGold = Math.Max(0, cache.ActiveQuestGold);
            long ranchGold = Math.Max(0, cache.RanchHeldGold);
            long focusGold = Math.Max(0, gold - questGold);
            if (bankGold > 0 || questGold > 0 || ranchGold > 0 || focusGold > 0 || cache.UpcomingUpgradeGold.Count > 0 || (showGear && cache.GearProjectGold.Count > 0)
                || cache.BlockedFocusUpgrades.Any(blocked => blocked.Gold > 0))
            {
                long walletGold = cache.GoldCurrency != null ? bank?.Wallet.GetQuantity(cache.GoldCurrency) ?? 0 : 0;
                string? focusSkillId = AutomationConfigStore.Settings.FocusSkillId;
                coinIcon = cache.GoldCurrency?.Icon ?? HudIcons.Get(HudIcon.Coin, ModMenuSkin.Amber);
                if (bankGold > 0)
                {
                    long availBank = GoldAvailableForKind(cache, focusSkillId, walletGold, GoldRowKind.Bank, false);
                    holds.Add($"Gold · Bank storage · {HudNumber.Format(Math.Min(availBank, bankGold))}/{HudNumber.Format(bankGold)} GP");
                    UpsertRow("BANK_GOLD", coinIcon, "Gold · Bank storage", availBank, bankGold, " GP", item: null, isGold: true, goldKind: GoldRowKind.Bank,
                        tooltip: "Priority 1: Next bank storage expansion");
                }
                if (questGold > 0)
                {
                    string questLabel = cache.PlanView is { Mode: "Quest", Focus.Length: > 0 }
                        ? $"Gold · {cache.PlanView.Focus}" : "Gold · Quest";
                    long availQuest = GoldAvailableForKind(cache, focusSkillId, walletGold, GoldRowKind.Quest, false);
                    holds.Add($"{questLabel} · {HudNumber.Format(Math.Min(availQuest, questGold))}/{HudNumber.Format(questGold)} GP");
                    UpsertRow("QUEST_GOLD", coinIcon, questLabel, availQuest, questGold, " GP", item: null, isGold: true, goldKind: GoldRowKind.Quest,
                        tooltip: "Priority 2: Active quest gold requirement");
                }
                if (ranchGold > 0)
                {
                    string ranchGoldLabel = !string.IsNullOrEmpty(cache.RanchInvestmentName)
                        ? $"Gold · {cache.RanchInvestmentName}"
                        : (cache.RanchInvestmentIsStarter ? "Gold · Ranch starter" : "Gold · Ranch upgrade");
                    long availRanch = GoldAvailableForKind(cache, focusSkillId, walletGold, GoldRowKind.Ranch, false);
                    holds.Add($"{ranchGoldLabel} · {HudNumber.Format(Math.Min(availRanch, ranchGold))}/{HudNumber.Format(ranchGold)} GP");
                    UpsertRow("RANCH_GOLD", coinIcon, ranchGoldLabel, availRanch, ranchGold, " GP", item: null, isGold: true, goldKind: GoldRowKind.Ranch,
                        tooltip: cache.RanchInvestmentIsStarter ? "Starter Ranching expansion" : "Ranching expansion after Focus upgrade");
                }
                if (focusGold > 0)
                {
                    string focusGoldLabel = !string.IsNullOrEmpty(cache.CachedFocusShopTargetName)
                        ? $"Gold · {cache.CachedFocusShopTargetName}" : "Gold · Focus upgrade";
                    long availableForUpgrade = GoldAvailableForKind(cache, focusSkillId, walletGold, GoldRowKind.Focus, true);
                    holds.Add($"{focusGoldLabel} · {HudNumber.Format(Math.Min(availableForUpgrade, focusGold))}/{HudNumber.Format(focusGold)} GP");
                    UpsertRow("GOLD", coinIcon, focusGoldLabel, availableForUpgrade, focusGold, " GP",
                        item: null, isGold: true, subtractsFocusHolds: true, goldKind: GoldRowKind.Focus,
                        tooltip: "Active Focus upgrade gold target");
                }
                long priorGold = AutomationBudget.AddReserve(AutomationBudget.AddReserve(bankGold, questGold),
                    AutomationBudget.AddReserve(ranchGold, focusGold));
                void AddQueuedGold(string key, string name, long amount, string? tooltip = null)
                {
                    long avail = AutomationBudget.AvailableAfterReserve(walletGold, priorGold);
                    string label = $"Gold • {name}";
                    holds.Add($"{label} • {HudNumber.Format(Math.Min(avail, amount))}/{HudNumber.Format(amount)} GP");
                    UpsertRow(key, coinIcon, label, avail, amount, " GP", item: null, isGold: true,
                        goldKind: GoldRowKind.Queued, priorGold: priorGold,
                        tooltip: tooltip ?? $"Queued after {HudNumber.Format(priorGold)} GP of higher-priority holds");
                    priorGold = AutomationBudget.AddReserve(priorGold, amount);
                }
                foreach (var upgrade in cache.UpcomingUpgradeGold)
                    AddQueuedGold("UPGRADE_GOLD:" + upgrade.Key, upgrade.Key, upgrade.Value);
                if (showGear)
                    foreach (var item in cache.GearProjectOrder)
                        if (cache.GearProjectGold.TryGetValue(item, out long amount))
                            AddQueuedGold("GEAR_GOLD:" + item.Id, item.DisplayName?.Singular ?? item.LocalId, amount);
                // display only (not held): what the blocked upgrade will cost once its materials can be made.
                foreach (var blocked in cache.BlockedFocusUpgrades)
                    if (blocked.Gold > 0)
                        AddQueuedGold("BLOCKED_GOLD:" + blocked.Id, blocked.Name + " (not makeable yet)", blocked.Gold,
                            $"{blocked.Name} ({blocked.SkillName} upgrade) costs {HudNumber.Format(blocked.Gold)} GP.\nNot held yet: gold is reserved once its materials can be made.");
            }
            foreach (var (key, row) in rows)
                if (!activeKeys.Contains(key))
                    row.Row.Visible = false;
            return holds;
        }

        private ReservedResourceRow MakeReservedRow(Texture2D? icon, string name, VBoxContainer? destination = null) =>
            CreateReservedRow(icon, name, destination ?? _reservedList);

        private static ReservedResourceRow CreateReservedRow(Texture2D? icon, string name, VBoxContainer? destination)
        {
            var row = ModMenuSkin.Row(7);
            var tex = ModMenuSkin.Icon(icon ?? HudIcons.Get(HudIcon.Coin, ModMenuSkin.Amber), 18);
            row.AddChild(tex);
            var label = ModMenuSkin.CompactLabel(name, 13, ModMenuSkin.Text);
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(label);
            var statusTag = ModMenuSkin.CompactLabel("", 12, ModMenuSkin.Muted);
            statusTag.HorizontalAlignment = HorizontalAlignment.Right;
            statusTag.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            statusTag.CustomMinimumSize = Vector2.Zero;
            statusTag.Visible = false;
            row.AddChild(statusTag);
            var count = ModMenuSkin.Label("", 13, ModMenuSkin.Amber, strong: true);
            count.HorizontalAlignment = HorizontalAlignment.Right;
            count.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            row.AddChild(count);
            destination?.AddChild(row);
            var counter = new AnimatedCounter(count, HudNumber.Format);
            return new ReservedResourceRow
            {
                Row = row,
                Icon = tex,
                Name = label,
                StatusLabel = statusTag,
                CountLabel = count,
                Counter = counter
            };
        }

        private void RefreshFocusLiveCounters()
        {
            if (_pages[5].Visible) RefreshFocusEstimateCountdown();
            var settings = AutomationConfigStore.Settings;
            bool preview = settings.PreviewOnly;
            var liveCtx = preview ? SkillAutomationEngine.ReadFocusPreview(_game) : null;
            var cache = liveCtx?.Cache ?? StaticGameCache.Get(_game);
            var bank = cache.Bank;
            bool keepOne = settings.KeepOneInBank;
            if (_pages[5].Visible)
            {
                foreach (var row in _reservedRows.Values)
                {
                    if (!row.Row.Visible || row.Format == null) continue;
                    long banked = row.IsGold
                        ? row.GoldKind == GoldRowKind.Queued
                            ? AutomationBudget.AvailableAfterReserve(cache.GoldCurrency != null ? bank?.Wallet.GetQuantity(cache.GoldCurrency) ?? 0 : 0, row.PriorGold)
                            : GoldAvailableForKind(cache, settings.FocusSkillId,
                                cache.GoldCurrency != null ? bank?.Wallet.GetQuantity(cache.GoldCurrency) ?? 0 : 0,
                                row.GoldKind, row.SubtractsFocusHolds)
                        : ItemAvailableForRow(cache, bank, row.Item, keepOne, row.AllowLastCopy);
                    row.Counter.Set(Math.Min(banked, row.Target), row.Format);
                    bool complete = banked >= row.Target;
                    if (!row.IsGold && complete && !string.IsNullOrEmpty(row.ReadyTag))
                    {
                        row.StatusLabel.Visible = true;
                        ModMenuSkin.SetText(row.StatusLabel, row.ReadyTag);
                    }
                    Color countColor = complete ? ModMenuSkin.Teal : ModMenuSkin.Amber;
                    Color nameColor = complete ? ModMenuSkin.Teal : ModMenuSkin.Text;
                    Color tagColor = complete ? ModMenuSkin.Teal : ModMenuSkin.Muted;
                    WinterPalette.SetColor(row.CountLabel, "font_color", countColor);
                    WinterPalette.SetColor(row.Name, "font_color", nameColor);
                    WinterPalette.SetColor(row.StatusLabel, "font_color", tagColor);
                }
            }

            if (preview || cache.CachedFocusOverrides == null) return;
            var ctx = new AutoContext(cache, settings.AutoPrepare, settings.AutoEatEnabled, keepOne,
                settings.AutoOpenOpenables, cache.CachedFocusUpgradeReserve, readOnly: true);
            var active = SidebarCircleSync.GetActiveSkillActions(_game);
            var skillsById = SkillAutomationEngine.Snapshot.ToDictionary(s => s.EntityId, StringComparer.OrdinalIgnoreCase);
            foreach (var (skillId, view) in _assignmentViews)
            {
                if (!view.IsShowing || !cache.CachedFocusOverrides.TryGetValue(skillId, out var req)) continue;
                long current = 0;
                long target = view.ProgressTarget;
                string unit = view.CounterUnit;
                bool hasProgress = target > 0;
                if (req.ContainerOutput is { } outItem)
                {
                    int have = bank?.Inventory.GetQuantity(outItem) ?? 0;
                    if (keepOne) have = Math.Max(0, have - 1);
                    target = Math.Max(1, req.ContainerOutputQuantity);
                    current = Math.Min(have, target);
                    hasProgress = true;
                }
                else if (req.TargetItem is { } item)
                {
                    if (cache.HelperJobs.TryGetValue(skillId, out var job) && job.Item == item)
                    {
                        target = Math.Max(1, job.Batch);
                        current = Math.Clamp(cache.ProducedBy(skillId, item) - job.Start, 0, target);
                    }
                    else
                    {
                        target = Math.Max(1, req.TargetQuantity);
                        int have = bank?.Inventory.GetQuantity(item) ?? 0;
                        if (keepOne) have = Math.Max(0, have - 1);
                        current = Math.Min(have, target);
                    }
                    hasProgress = true;
                }
                else if (req.TargetCurrency is { } curr)
                {
                    target = Math.Max(1, req.TargetQuantity);
                    current = Math.Min(bank?.Wallet.GetQuantity(curr) ?? 0, target);
                    unit = " GP";
                    hasProgress = true;
                }
                if (hasProgress)
                    ApplyAssignmentCounter(view, current, target, unit, hasProgress: true);

                var action = FindLiveAction(cache, active, skillId);
                skillsById.TryGetValue(skillId, out var skillVm);
                var status = skillVm != null
                    ? SkillActivity.Describe(skillVm, action, AutomationConfigStore.AutomationRunning)
                    : new SkillActivityLine(SkillActivityKind.Waiting, "Helper Queued", "", "");
                string blocker = skillVm?.HelperBlocker ?? req.DescribeBlocker(ctx);
                var liveProd = DescribeLiveProduction(action, req);
                ModMenuSkin.SetText(view.Status, FormatAssignmentStatus(status, req, liveProd, blocker, skillVm?.Status ?? "", false));
                SetActivityColor(view.Status, AssignmentStatusKind(status, liveProd, req, false));
                ModMenuSkin.SetText(view.Details, FormatAssignmentDetails(ctx, cache, skillId, req, skillVm?.HelperDetails ?? "", false, hasProgress));
            }
        }

        private static (long Current, long Target, string Unit, bool HasProgress) ResolveAssignmentProgress(
            AutoContext ctx, StaticGameCache cache, string skillId, FocusSupplyRequest request)
        {
            if (request.ContainerOutput is { } outItem)
            {
                long target = Math.Max(1, request.ContainerOutputQuantity);
                return (Math.Min(ctx.GetUsableItemCount(outItem), target), target, "", true);
            }
            if (request.TargetItem is { } item)
            {
                if (cache.HelperJobs.TryGetValue(skillId, out var job) && job.Item == item)
                {
                    long target = Math.Max(1, job.Batch);
                    long done = Math.Clamp(cache.ProducedBy(skillId, item) - job.Start, 0, job.Batch);
                    return (done, target, "", true);
                }
                long reqTarget = Math.Max(1, request.TargetQuantity);
                return (Math.Min(ctx.GetUsableItemCount(item), reqTarget), reqTarget, "", true);
            }
            if (request.TargetCurrency is { } curr)
            {
                long target = Math.Max(1, request.TargetQuantity);
                return (Math.Min(ctx.GetCurrencyCount(curr), target), target, " GP", true);
            }
            return (0, 0, "", false);
        }

        private static void ApplyAssignmentCounter(FocusAssignment view, long current, long target, string unit, bool hasProgress)
        {
            view.CounterLabel.Visible = hasProgress;
            view.Progress.Visible = hasProgress;
            if (!hasProgress) return;
            if (view.ProgressTarget != target || view.CounterUnit != unit || view.CounterFormat == null)
            {
                view.ProgressTarget = target;
                view.CounterUnit = unit;
                long t = target;
                string u = unit;
                view.CounterFormat = value => $"{HudNumber.Format(value)}/{HudNumber.Format(t)}{u}";
            }
            view.Counter.Set(Math.Clamp(current, 0, target), view.CounterFormat);
            view.Progress.Value = target > 0 ? Math.Clamp((double)current * 100.0 / target, 0.0, 100.0) : 0.0;
        }

        private readonly record struct LiveActionProduction(bool Running, string Verb, string ActionName, Item? ProductItem, string ProductName);

        private static LiveActionProduction DescribeLiveProduction(ActionComponent? action, FocusSupplyRequest request)
        {
            if (action?.IsStarted != true)
                return new(false, "", "", null, "");

            string verb = action switch
            {
                WoodcuttingActionComponent => "Woodcutting",
                MiningActionComponent => "Mining",
                FishingActionComponent => "Fishing",
                HuntingActionComponent => "Hunting",
                ThievingActionComponent => "Thieving",
                AgilityActionComponent => "Agility",
                AstrologyActionComponent => "Studying",
                CookingActionComponent => "Cooking",
                FiremakingActionComponent => "Burning",
                HerbloreActionComponent => "Brewing",
                ArtisanActionComponent => "Crafting",
                CombatActionComponent => "Fighting",
                _ => "Active"
            };
            string activeName = (action switch
            {
                WoodcuttingActionComponent wc => wc.CuttingTree?.Recipe.DisplayName?.Text,
                MiningActionComponent mn => mn.CurrentRock?.Recipe.DisplayName?.Text,
                FishingActionComponent fs => fs.CurrentRecipe?.Recipe.DisplayName?.Text ?? fs.CurrentLocation?.Location.DisplayName?.Text,
                HuntingActionComponent hu => hu.CurrentAnimal?.Animal.DisplayName?.Text,
                ThievingActionComponent th => th.CurrentRecipe?.Recipe.DisplayName?.Text,
                AgilityActionComponent ag => ag.CurrentCourse?.Course.DisplayName?.Text,
                AstrologyActionComponent ast => ast.StudiedConstellation?.Constellation.DisplayName?.Text,
                CookingActionComponent ck => ck.CreatingRecipe?.Recipe.DisplayName?.Text,
                FiremakingActionComponent fm => fm.CreatingRecipe?.Recipe.DisplayName?.Text,
                HerbloreActionComponent hb => hb.CreatingRecipe?.Recipe.DisplayName?.Text,
                ArtisanActionComponent ar => ar.CreatingRecipe?.Recipe.DisplayName?.Text,
                CombatActionComponent cb => cb.Enemy.Enemy?.DisplayName?.Text,
                _ => null
            }) ?? action.CurrentDescription?.DisplayName?.Text ?? "";

            Item? goal = request.TargetItem ?? request.ContainerOutput;
            Item? prod = action switch
            {
                WoodcuttingActionComponent wc => wc.CuttingTree?.Recipe.Product.Item,
                MiningActionComponent mn => mn.CurrentRock?.Recipe.Product.Item,
                FishingActionComponent fs => goal != null && fs.CurrentRecipe?.Recipe.RandomProducts.Items.Any(p => p.Item == goal) == true
                    ? goal
                    : fs.CurrentRecipe?.PriorityProduct ?? fs.CurrentRecipe?.Recipe.RandomProducts.Items.Select(p => p.Item).FirstOrDefault(),
                HuntingActionComponent hu => goal != null && hu.CurrentAnimal?.Animal.Products.Any(p => p.Item == goal) == true
                    ? goal
                    : hu.CurrentAnimal?.Animal.Products.Select(p => p.Item).FirstOrDefault(),
                CookingActionComponent ck => ck.CreatingRecipe?.Recipe.Products.FirstOrDefault()?.Item,
                FiremakingActionComponent fm => fm.CreatingRecipe?.Recipe.Products.FirstOrDefault()?.Item,
                HerbloreActionComponent hb => hb.CreatingRecipe?.Recipe.Products.FirstOrDefault()?.Item,
                ArtisanActionComponent ar => ar.CreatingRecipe?.Recipe.Products.FirstOrDefault()?.Item,
                _ => null
            };
            string prodName = prod?.DisplayName?.Singular ?? prod?.LocalId ?? activeName;
            return new(true, verb, activeName, prod, prodName);
        }

        private static bool MatchesRequestedAction(LiveActionProduction live, FocusSupplyRequest request)
        {
            if (!live.Running) return false;
            if (request.TargetItem != null && live.ProductItem == request.TargetItem) return true;
            if (request.ContainerOutput != null && live.ProductItem == request.ContainerOutput) return true;
            return request.ActionName.Length > 0
                && string.Equals(live.ActionName, request.ActionName, StringComparison.OrdinalIgnoreCase);
        }

        private static SkillActivityKind AssignmentStatusKind(SkillActivityLine status, LiveActionProduction live, FocusSupplyRequest request, bool preview)
        {
            if (preview || !live.Running) return status.Kind;
            if (MatchesRequestedAction(live, request)) return SkillActivityKind.Helping;
            return status.Kind == SkillActivityKind.Waiting ? SkillActivityKind.Finishing : status.Kind;
        }

        private static string FormatAssignmentStatus(
            SkillActivityLine status, FocusSupplyRequest request, LiveActionProduction live, string blocker, string skillStatus, bool preview)
        {
            string itemName = request.ContainerOutput?.DisplayName?.Singular
                ?? request.TargetItem?.DisplayName?.Singular
                ?? request.TargetCurrency?.DisplayName?.Message
                ?? "";
            if (status.Kind == SkillActivityKind.Paused)
                return request.ActionName.Length > 0 ? $"Paused · {request.ActionName}" : "Paused";
            if (!preview && live.Running)
            {
                bool matches = MatchesRequestedAction(live, request);
                string what = live.ProductName.Length > 0 ? live.ProductName : live.ActionName;
                if (matches)
                {
                    if (live.ActionName.Length > 0 && itemName.Length > 0
                        && !string.Equals(live.ActionName, itemName, StringComparison.OrdinalIgnoreCase))
                        return $"{live.Verb} · {live.ActionName} → {itemName}";
                    return what.Length > 0 ? $"{live.Verb} · {what}" : ActivityText(status);
                }
                string currentLabel = what.Length > 0 ? $"{live.Verb} · {what}" : ActivityText(status);
                string nextGoal = itemName.Length > 0 ? itemName : request.ActionName;
                return nextGoal.Length > 0 ? $"{currentLabel} → Next: {nextGoal}" : currentLabel;
            }
            return status.Kind switch
            {
                SkillActivityKind.Helping => itemName.Length > 0 && request.ActionName.Length > 0
                    && !string.Equals(itemName, request.ActionName, StringComparison.OrdinalIgnoreCase)
                    ? $"Active · {request.ActionName} → {itemName}"
                    : request.ActionName.Length > 0 ? $"Active · {request.ActionName}"
                    : itemName.Length > 0 ? $"Active · {itemName}" : ActivityText(status),
                SkillActivityKind.Finishing => status.Detail.Length > 0
                    ? $"Finishing {status.Detail}" + (request.ActionName.Length > 0 ? $" · next {request.ActionName}" : "")
                    : "Finishing current action",
                SkillActivityKind.Waiting => preview
                    ? (request.Ready ? (request.ActionName.Length > 0 ? $"Ready · {request.ActionName}" : "Ready to start")
                        : (blocker.Length > 0 ? $"Needs {blocker}" : "Needs supplies"))
                    : blocker.Length > 0 ? $"Blocked · Need {blocker}"
                    : status.Detail.Length > 0 ? $"Blocked · {status.Detail}"
                    : skillStatus.StartsWith("Need ", StringComparison.OrdinalIgnoreCase) ? $"Blocked · {skillStatus}"
                    : "Helper Queued",
                _ => ActivityText(status)
            };
        }

        private static string FormatAssignmentDetails(
            AutoContext ctx, StaticGameCache cache, string skillId, FocusSupplyRequest request,
            string helperDetails, bool preview, bool hasProgress)
        {
            string purpose = request.Objective.Length > 0 ? request.Objective : "Supply task";
            string main;
            if (request.ContainerOutput is { } outItem)
            {
                main = $"{purpose} · {HudNumber.Format(request.ContainerOutputQuantity)} {outItem.DisplayName?.Singular ?? outItem.LocalId} "
                    + $"from {request.TargetItem?.DisplayName?.GetPluralText(2) ?? request.TargetItem?.LocalId}";
            }
            else if (request.TargetItem is { } item)
            {
                int banked = ctx.GetUsableItemCount(item);
                string itemName = item.DisplayName?.Singular ?? item.LocalId;
                if (cache.HelperJobs.TryGetValue(skillId, out var job) && job.Item == item)
                    main = $"{purpose} · need {HudNumber.Format(job.Batch)} {itemName} · {HudNumber.Format(banked)}/{HudNumber.Format(request.TargetQuantity)} in bank";
                else
                {
                    int needed = Math.Max(0, request.TargetQuantity - banked);
                    main = hasProgress && request.TargetQuantity > 0
                        ? $"{purpose} · need {HudNumber.Format(needed)} {itemName} · {HudNumber.Format(banked)}/{HudNumber.Format(request.TargetQuantity)} in bank"
                        : purpose;
                }
            }
            else if (request.TargetCurrency != null)
                main = $"{purpose} · target {HudNumber.Format(request.TargetQuantity)} GP";
            else if (!preview && helperDetails.Length > 0)
                main = helperDetails;
            else
                main = $"{purpose} · {request.Requirements}";

            return request.NextHelperJob.Length > 0 ? $"{main}\nNext: {request.NextHelperJob}" : main;
        }

        private static void AnimateAssignment(FocusAssignment view, bool show, bool animate)
        {
            float naturalHeight = Math.Max(54f, view.Card.GetCombinedMinimumSize().Y);
            if (view.IsShowing == show)
            {
                if (show && view.AnimTween == null && Math.Abs(view.Wrapper.CustomMinimumSize.Y - naturalHeight) > 0.5f)
                    view.Wrapper.CustomMinimumSize = new Vector2(0, naturalHeight);
                return;
            }
            view.IsShowing = show;
            if (view.AnimTween != null && GodotObject.IsInstanceValid(view.AnimTween))
            {
                view.AnimTween.Kill();
                view.AnimTween = null;
            }
            bool instant = !animate || !view.Wrapper.IsInsideTree() || AutomationConfigStore.Settings.ReducedMotion;
            if (instant)
            {
                view.Card.Modulate = Colors.White;
                view.Wrapper.Visible = show;
                view.Wrapper.CustomMinimumSize = show ? new Vector2(0, naturalHeight) : Vector2.Zero;
                return;
            }
            if (show)
            {
                view.Wrapper.Visible = true;
                view.Wrapper.CustomMinimumSize = Vector2.Zero;
                view.Card.Modulate = new Color(1, 1, 1, 0f);
                var tween = view.Wrapper.CreateTween();
                tween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                tween.TweenMethod(Callable.From<float>(fraction =>
                {
                    if (!GodotObject.IsInstanceValid(view.Wrapper) || !GodotObject.IsInstanceValid(view.Card)) return;
                    float h = Math.Max(54f, view.Card.GetCombinedMinimumSize().Y);
                    view.Wrapper.CustomMinimumSize = new Vector2(0, h * fraction);
                    view.Card.Modulate = new Color(1, 1, 1, fraction);
                }), 0f, 1f, 0.22);
                tween.Finished += () =>
                {
                    view.AnimTween = null;
                    if (!GodotObject.IsInstanceValid(view.Wrapper) || !GodotObject.IsInstanceValid(view.Card)) return;
                    if (view.IsShowing)
                    {
                        view.Wrapper.CustomMinimumSize = new Vector2(0, Math.Max(54f, view.Card.GetCombinedMinimumSize().Y));
                        view.Card.Modulate = Colors.White;
                    }
                };
                view.AnimTween = tween;
            }
            else
            {
                float startH = Math.Max(view.Wrapper.CustomMinimumSize.Y, naturalHeight);
                float startA = view.Card.Modulate.A;
                var tween = view.Wrapper.CreateTween();
                tween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
                tween.TweenMethod(Callable.From<float>(fraction =>
                {
                    if (!GodotObject.IsInstanceValid(view.Wrapper) || !GodotObject.IsInstanceValid(view.Card)) return;
                    view.Wrapper.CustomMinimumSize = new Vector2(0, startH * fraction);
                    view.Card.Modulate = new Color(1, 1, 1, startA * fraction);
                }), 1f, 0f, 0.18);
                tween.Finished += () =>
                {
                    view.AnimTween = null;
                    if (!GodotObject.IsInstanceValid(view.Wrapper) || !GodotObject.IsInstanceValid(view.Card)) return;
                    if (!view.IsShowing)
                    {
                        view.Wrapper.Visible = false;
                        view.Wrapper.CustomMinimumSize = Vector2.Zero;
                        view.Card.Modulate = Colors.White;
                    }
                };
                view.AnimTween = tween;
            }
        }

        private FocusAssignment MakeAssignment(AutomationSkillViewModel skill, VBoxContainer group)
        {
            var wrapper = new Control
            {
                Visible = false,
                ClipContents = true,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = Vector2.Zero
            };
            group.AddChild(wrapper);

            var card = new PanelContainer();
            card.SetAnchorsPreset(Control.LayoutPreset.TopWide);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            card.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Inset, ModMenuSkin.Border, ModMenuSkin.InsetRadius, 10, 8));
            wrapper.AddChild(card);

            var body = ModMenuSkin.Column(4);
            card.AddChild(body);
            var heading = ModMenuSkin.Row(7);
            body.AddChild(heading);

            StaticGameCache.Get(_game).SkillById.TryGetValue(skill.EntityId, out var entity);
            var icon = ModMenuSkin.Icon(entity?.Icon ?? HudIcons.Get(HudIcon.Spark, ModMenuSkin.HelperAccent), 18);
            heading.AddChild(icon);

            var skillLabel = ModMenuSkin.Label(skill.DisplayName, 14, ModMenuSkin.Text, strong: true);
            skillLabel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            skillLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            heading.AddChild(skillLabel);

            var targetTag = ModMenuSkin.CompactLabel("", 12, ModMenuSkin.FocusAccent, strong: true);
            targetTag.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            targetTag.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            heading.AddChild(targetTag);

            var counterLabel = ModMenuSkin.Label("", 13, ModMenuSkin.Teal, strong: true);
            counterLabel.HorizontalAlignment = HorizontalAlignment.Right;
            counterLabel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            counterLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            heading.AddChild(counterLabel);

            var open = ModMenuSkin.Button("", () => _hud.NavigateToSkillPage(skill.EntityId), $"Open {skill.DisplayName}");
            open.CustomMinimumSize = new Vector2(34, 34);
            open.IconAlignment = HorizontalAlignment.Center;
            open.Icon = HudIcons.Get(HudIcon.Open, ModMenuSkin.Muted);
            open.AccessibilityName = open.TooltipText;
            heading.AddChild(open);

            var status = ModMenuSkin.Label("", 13, wrap: true, strong: true);
            var details = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
            body.AddChild(status);
            body.AddChild(details);

            var progress = new ProgressBar
            {
                MinValue = 0,
                MaxValue = 100,
                Step = 0,
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(0, 4),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            progress.AddThemeStyleboxOverride("background", AssignmentBarTrack);
            progress.AddThemeStyleboxOverride("fill", AssignmentBarFill);
            body.AddChild(progress);

            var view = new FocusAssignment
            {
                Wrapper = wrapper,
                Card = card,
                Icon = icon,
                SkillName = skillLabel,
                TargetTag = targetTag,
                CounterLabel = counterLabel,
                Counter = new AnimatedCounter(counterLabel, HudNumber.Format),
                Status = status,
                Details = details,
                Progress = progress
            };
            card.MinimumSizeChanged += () =>
            {
                if (view.IsShowing && view.AnimTween == null && GodotObject.IsInstanceValid(wrapper) && GodotObject.IsInstanceValid(card))
                    wrapper.CustomMinimumSize = new Vector2(0, Math.Max(54f, card.GetCombinedMinimumSize().Y));
            };
            return view;
        }

        private void BuildSettings()
        {
            var s = AutomationConfigStore.Settings;
            BuildSettingsSearch();
            var display = Section(_basicSettings!, "Display");
            Choose(display, "Number format", new[] { "Full", "Compact" }, s.CompactNumbers ? 1 : 0,
                index => s.CompactNumbers = index == 1, "Show full values or abbreviated amounts such as 12.5K.");
            var graphicsLink = ModMenuSkin.Button("Theme, font, menu size and effects", () => NavigateSettings(1), "Open the Graphics tab.");
            graphicsLink.Alignment = HorizontalAlignment.Left;
            display.AddChild(graphicsLink);
            RegisterSetting(display, "Theme, font, menu size and effects", "Open the Graphics tab.", graphicsLink);
            BuildGraphicsSettings();

            var spending = Section(_advancedSettings!, "Spending and Bank");
            spending.AddChild(_sales);
            _spendingDetails = ModMenuSkin.Label("", 13, ModMenuSkin.Text, wrap: true);
            spending.AddChild(_spendingDetails);
            _sales.Visible = false;
            _spendingDetails.Visible = false;
            BuildSpendingPanels(spending);
            var spendingControls = Section(_advancedSettings!, "Spending Controls");
            Number(spendingControls, "GP balance to keep", s.ProtectedGold, 0, 9_000_000_000_000, value => s.ProtectedGold = value, "Save this much GP before spending on training and upkeep.");
            Switch(spendingControls, "Apply the GP minimum to upgrades", s.ApplyGoldFloorToUpgrades,
                value => s.ApplyGoldFloorToUpgrades = value, "Keep the same GP minimum when buying skill upgrades.");
            Switch(spendingControls, "Allow GP for needed shop items", s.AllowReservedGoldForNeededItems,
                value => s.AllowReservedGoldForNeededItems = value, "Allow spending available GP on missing shop materials and items needed by Focus or active dependencies even while GP is held for larger upgrades. Still respects GP balance to keep.");
            Switch(spendingControls, "Buy distractions for current Thieving location", s.BuyThievingDistractions, v => s.BuyThievingDistractions = v, "Allow spending on eligible distractions at the location being trained.");
            Switch(spendingControls, "Buy Firemaking bonfires", s.BuyFiremakingBonfires, v => s.BuyFiremakingBonfires = v,
                "Off: the next bonfire (up to 30M GP) is bought only while Firemaking is the Focus skill. On: also when Firemaking is not focused, with GP that is not reserved. Never while the game still has the Bonfire locked.");
            Switch(spendingControls, "Build shortcuts on the active Agility route", s.BuildAgilityShortcuts, v => s.BuildAgilityShortcuts = v, "Buy affordable shortcuts on the current Agility route.");
            Switch(spendingControls, "Allow paid Agility laps", s.RunPaidAgilityCourses, v => s.RunPaidAgilityCourses = v, "Allow Agility to choose courses that charge entry costs.");
            Switch(spendingControls, "Keep at least one item", s.KeepOneInBank, v => s.KeepOneInBank = v, "Keep the last unit of each item when automation spends from the bank.");
            Switch(spendingControls, "Auto buy bank storage", s.AutoBuyBankSpace, v => s.AutoBuyBankSpace = v,
                "When 25 or fewer bank slots are free, buy the cheapest unlocked bank space as soon as there is enough GP. It ignores the GP balance to keep and comes before focus upgrades.");
            Switch(spendingControls, "Open containers automatically", s.AutoOpenOpenables, v => s.AutoOpenOpenables = v, "Open eligible bank containers automatically while respecting reserved stock.");
            var autoSell = Section(_advancedSettings!, "Auto-Sell");
            Choose(autoSell, "Auto-Sell", new[] { "Off", "When an Upgrade Needs GP", "Surplus" },
                s.AutoSellMode, index => s.AutoSellMode = index, "Choose when automation can sell eligible surplus items.");
            var sellJunkToggle = Switch(autoSell, "Sell junk", s.AutoSellJunk, v => s.AutoSellJunk = v, "Allow sales of drops classified as junk after protecting their known uses.");
            var sellGearToggle = Switch(autoSell, "Sell spare equipment", s.AutoSellExtraGear, v => s.AutoSellExtraGear = v, "Allow sales of duplicate or superseded equipment under the sale policy.");
            var sellMatsToggle = Switch(autoSell, "Use material sale rules", s.AutoSellExcessMats, v => s.AutoSellExcessMats = v, "Sell only explicitly allowed materials above their configured spare stock and protected quantities.");
            BuildMaterialSaleRules(autoSell, s);
            var dropLimitEdit = Number(autoSell, "Sell unused drops up to (GP)", s.AutoSellMaxUnitValue, 0, 1_000_000_000,
                v => s.AutoSellMaxUnitValue = v, "Allow sales of unprotected non-recipe drops up to this GP value per item. Zero disables it.");
            var presets = new HBoxContainer();
            void SalePreset(bool materials)
            {
                s.AutoSellJunk = !materials; s.AutoSellExtraGear = false; s.AutoSellExcessMats = materials;
                sellJunkToggle.SetPressedNoSignal(s.AutoSellJunk);
                sellGearToggle.SetPressedNoSignal(false);
                sellMatsToggle.SetPressedNoSignal(materials);
                dropLimitEdit.Text = "0";
                dropLimitEdit.EmitSignal(LineEdit.SignalName.TextSubmitted, "0");
                Commit();
            }
            var junkOnly = ModMenuSkin.Button("Junk Only", () => SalePreset(false), "Conservative preset: only known junk; does not change the automatic sale mode.");
            var rulesOnly = ModMenuSkin.Button("Rules Only", () => SalePreset(true), "Only explicitly approved material rules; does not change the automatic sale mode.");
            junkOnly.SizeFlagsHorizontal = rulesOnly.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            presets.AddChild(junkOnly); presets.AddChild(rulesOnly); autoSell.AddChild(presets);
            BuildSalePreview(autoSell);

            Switch(Section(_advancedSettings!, "Shop"), "Plan upgrades without a focus", s.FocusShopUpgrades,
                value => s.FocusShopUpgrades = value, "Look for funded shop upgrades when no skill or quest is focused.");

            // the Dry run switch was removed from Independent controls at the user's request (a saved Dry run is
            // turned off when settings load, so nobody is left in it with no switch).
            var safety = Section(_basicSettings!, "Independent Controls");
            Switch(safety, "Work toward Mastery Guild unlocks", s.WorkTowardGuildRanks, value => s.WorkTowardGuildRanks = value,
                "A skill on Best XP or Most profit runs its Mastery Guild tasks until it reaches a rank that unlocks something, such as Skilled Angler for Fishing's priority fish, then returns to its cycle.");

            Switch(safety, "Activate Rare Events", s.AutoActivateRareEvents, v => s.AutoActivateRareEvents = v,
                "Activate earned skill bonuses even when Auto and Multi are off. A manually paused event stays paused.");
            Switch(safety, "Keep game awake", s.KeepGameOnline, v => s.KeepGameOnline = v, "Prevent brief Windows wake or frame stalls from triggering the game’s offline screen.");

            var updates = Section(_basicSettings!, "Mod Updates");
            Switch(updates, "Check GitHub for updates automatically", ModController.Config.AutoCheckUpdates,
                v => { ModController.Config.AutoCheckUpdates = v; ModController.SaveConfig(userInitiated: true); },
                "Check GitHub Releases on launch and open a question prompt when a verified update is available.");
            _updateStatusLabel = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
            updates.AddChild(_updateStatusLabel);
            var updateRow = ModMenuSkin.Row(7);
            updates.AddChild(updateRow);
            _checkUpdatesButton = ModMenuSkin.Button("Check for updates", () => BeginUpdateCheck(userInitiated: true),
                "Check GitHub Releases now for a newer version of Melvor Idle 2 Automation Mod.");
            _checkUpdatesButton.CustomMinimumSize = new Vector2(0, 36);
            updateRow.AddChild(_checkUpdatesButton);
            _installUpdateButton = ModMenuSkin.Button("Install update...", () =>
            {
                if (_availableUpdate != null) _updateDialog?.ShowUpdate(_availableUpdate);
            }, "Open the update prompt to review changes and install.");
            _installUpdateButton.CustomMinimumSize = new Vector2(0, 36);
            _installUpdateButton.Visible = false;
            ModMenuSkin.Select(_installUpdateButton, true, accent: ModMenuSkin.Teal);
            updateRow.AddChild(_installUpdateButton);
            RegisterSetting(updates, "Mod Updates", "Check GitHub Releases now for a newer version of Melvor Idle 2 Automation Mod.",
                _updateStatusLabel, _checkUpdatesButton);
            RefreshUpdateSettingsUi();

            var monitoring = Section(_advancedSettings!, "Progress Monitoring");
            Number(monitoring, "Stall alert after no XP (min)", s.StallThresholdMinutes, 1, 60,
                v => s.StallThresholdMinutes = (int)v, "Time without XP before automation checks a fallback and reports what is blocking the skill.");
            Switch(monitoring, "Pause automation if 3+ modules fail", s.PauseAutomationOnRepeatedErrors,
                v => s.PauseAutomationOnRepeatedErrors = v,
                "Optional safe stop: automatically turn Auto off if 3 or more modules fail repeatedly in the same session.");

            var health = Section(_pages[2], "Mod Health");
            _healthVersion = ModMenuSkin.Label(ModVersion.Display, 14, ModMenuSkin.FocusAccent, wrap: true, strong: true);
            health.AddChild(_healthVersion);
            _healthSummary = ModMenuSkin.Label("", 13, ModMenuSkin.Text, wrap: true);
            health.AddChild(_healthSummary);
            _healthBuild = ModMenuSkin.Label("", 13, ModMenuSkin.Teal, wrap: true);
            health.AddChild(_healthBuild);
            _healthIssues = ModMenuSkin.Label("", 13, ModMenuSkin.Amber, wrap: false, strong: true);
            health.AddChild(_healthIssues);
            RefreshHealth();

            BuildCompactDiagnostics(_pages[2]);
            ApplySettingsSearch("");
        }

        private string DescribeSpending()
        {
            var settings = AutomationConfigStore.Settings;
            var cache = StaticGameCache.Get(_game);
            var wallet = cache.Bank?.Wallet;
            long balance = cache.GoldCurrency != null ? wallet?.GetQuantity(cache.GoldCurrency) ?? 0 : 0;
            long reserve = cache.CachedFocusUpgradeReserve;
            long training = AutomationBudget.AvailableAfterReserve(balance, Math.Max(settings.ProtectedGold, reserve));
            string label = settings.FocusQuestId != null ? "Quest reserve"
                : settings.ApplyGoldFloorToUpgrades && reserve > 0 ? "Upgrade reserve with GP floor" : "Upgrade reserve";
            var extraDebits = AutomationBudget.GetAllSessionSpending(wallet)
                .Where(kv => !kv.Key.Equals("MelvorBase:Agility", StringComparison.OrdinalIgnoreCase)
                    && !kv.Key.Equals("MelvorBase:Thieving", StringComparison.OrdinalIgnoreCase)
                    && kv.Value > 0)
                .OrderByDescending(kv => kv.Value)
                .Select(kv => $" · {kv.Key.Replace("MelvorBase:", "")} {kv.Value:N0} GP");
            return $"Available for training · {HudNumber.Format(training)} GP\nProtected GP floor · {HudNumber.Format(settings.ProtectedGold)} GP\n"
                + $"{label} · {HudNumber.Format(reserve)} GP\nSession debits · Agility {AutomationBudget.GetSessionSpending(wallet, "MelvorBase:Agility"):N0} GP"
                + $" · Thieving {AutomationBudget.GetSessionSpending(wallet, "MelvorBase:Thieving"):N0} GP"
                + string.Concat(extraDebits)
                + $"\nBank storage · {cache.BankSpaceStatus}";
        }

        private void RefreshSpending()
        {
            ModMenuSkin.SetText(_spendingDetails!, DescribeSpending());
            RefreshSpendingPanels();
        }

        private string DescribeDiagnostics()
        {
            var settings = AutomationConfigStore.Settings;
            var cache = StaticGameCache.Get(_game);
            string focus = settings.PreviewOnly ? SkillAutomationEngine.ReadFocusPreview(_game).Cache.CachedFocusSummary
                : SkillAutomationEngine.FocusSummary;
            string mode = settings.PreviewOnly ? "Dry run" : AutomationConfigStore.AutomationRunning ? "Auto on" : "Auto off";
            var lines = new List<string> { "Melvor Idle 2 Automation Mod " + ModVersion.Display,
                $"Game assembly {typeof(Game).Assembly.GetName().Version}",
                $"Profile: {AutomationConfigStore.ActiveProfileLabel}",
                ModHealth.DescribeForDiagnostics(),
                $"Safe mode: {(ModVersion.ReducedSafeMode ? "Reduced (GP spending and auto-sell off)" : "Full")}",
                $"Watchdog: {ModWatchdog.Describe(cache)}",
                $"Backups: {(string.IsNullOrEmpty(BackgroundStatus.LastBackupNote) ? "none" : BackgroundStatus.LastBackupNote)} ({BackgroundStatus.UnreadableSaveCount} unreadable)",
                mode, focus, DescribeSpending() };
            if (ModHealth.OverlapsFound.Count > 0)
                lines.Add("Harmony overlaps: " + string.Join("; ", ModHealth.OverlapsFound));
            lines.Add(_hud.DescribeBackgroundModules(cache));
            lines.Add("Main-loop performance (current 10-minute window):" + PerfMonitor.DescribeFrames());
            string feed = ModNotifications.Read(NoticeLevel.Info);
            if (feed.Length > 0) lines.Add("Notifications\n" + feed);
            lines.Add(DescribeProduction(cache));
            var diagnosticCache = settings.PreviewOnly ? SkillAutomationEngine.ReadFocusPreview(_game).Cache : cache;
            lines.Add(AutomationDiagnostics.DescribeReservations(diagnosticCache));
            lines.Add(AutomationDiagnostics.DescribeHelpers(cache));
            void AddDiagnostic(string name, Func<string> copy)
            {
                try { lines.Add(copy()); }
                catch (Exception ex) { lines.Add(name + ": unavailable - " + ex.Message); }
            }
            AddDiagnostic("Quest diagnostics", () => AutomationDiagnostics.DescribeQuest(diagnosticCache));
            AddDiagnostic("Stance diagnostics", () => AutomationDiagnostics.DescribeStances(diagnosticCache));
            AddDiagnostic("Passive diagnostics", () => AutomationDiagnostics.DescribePassives(diagnosticCache));
            AddDiagnostic("Thieving and Agility damage", () => AutomationDiagnostics.DescribeDamageSkills(diagnosticCache));
            AddDiagnostic("Sale history", () => AutomationDiagnostics.DescribeSales(cache));
            if (cache.Combat?.Player?.Stats.AttackStance.Value is { } stance)
                lines.Add("Combat stance\n" + CombatFocusAutomation.DescribeStance(stance));
            if (cache.OfflineReturnSummary is { } offline) lines.Add(offline);
            foreach (var skill in SkillAutomationEngine.GetOrderedSkills(_game))
            {
                if (!skill.IsEnabled && !skill.IsFocusSupply) continue;
                string recent = SkillDecisionHistory.Read(_game, skill.EntityId);
                string header = skill.IsStalled && skill.StallReason.Length > 0 ? $"{skill.DisplayName} [Stalled: {skill.StallReason}]" : skill.DisplayName;
                if (recent.Length > 0) lines.Add($"{header}\n{recent}");
                else if (skill.IsStalled && skill.StallReason.Length > 0) lines.Add(header);
            }
            var combat = CombatSupplyForecast.Read(cache);
            if (combat.Supplies.Length > 0) lines.Add($"{combat.Summary}\n{combat.Supplies}");
            return string.Join("\n\n", lines);
        }

        private void BuildFarming()
        {
            var f = AutomationConfigStore.Settings.Farming!;
            var page = _pages[3];
            var upkeep = Section(page, "Plot Upkeep");
            _farmingStatus = ModMenuSkin.Label("", 13, ModMenuSkin.Text, wrap: true);
            var farmStatusBox = InsetPanel(upkeep, "Plots");
            farmStatusBox.AddThemeConstantOverride("separation", 7);
            farmStatusBox.AddChild(_farmingStatus);
            // The countdown has its own fixed-width, non-wrapping label so the line never reflows as digits change.
            _farmingTimerRow = ModMenuSkin.Row(8);
            _farmingTimerRow.Visible = false;
            farmStatusBox.AddChild(_farmingTimerRow);
            _farmingCountdown = ModMenuSkin.Label("", 13, ModMenuSkin.Teal, strong: true);
            _farmingCountdown.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            _farmingCountdown.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            _farmingCountdown.CustomMinimumSize = new Vector2(102, 0);
            _farmingCountdown.AutowrapMode = TextServer.AutowrapMode.Off;
            _farmingTimerRow.AddChild(_farmingCountdown);
            _farmingTimer = ModMenuSkin.Label("", 13, ModMenuSkin.Teal, wrap: true);
            _farmingTimer.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _farmingTimer.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            _farmingTimerRow.AddChild(_farmingTimer);
            _farmingRowsBox = ModMenuSkin.Column(6);
            _farmingRowsBox.Visible = false;
            farmStatusBox.AddChild(_farmingRowsBox);
            _farmingForecast = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
            _farmingForecast.Visible = false;
            farmStatusBox.AddChild(_farmingForecast);
            _farmingUpkeep = ModMenuSkin.Column(6);
            InsetPanel(upkeep, "Supplies and helpers").AddChild(_farmingUpkeep);
            _farmingUpkeepEmpty = ModMenuSkin.Label("No Farming upkeep helpers active", 12, ModMenuSkin.Muted);
            _farmingUpkeep.AddChild(_farmingUpkeepEmpty);
            Switch(upkeep, "Harvest ripe crops", f.Harvest, v => f.Harvest = v,
                "Collect mature crops and orchard regrows once free bank space is available.");
            Switch(upkeep, "Plant crops", f.Plant, v => f.Plant = v,
                "Plant eligible empty plots by priority, including Orchards, Trees, Flowers, and Compost Bins.");
            Switch(upkeep, "Water when needed", f.Water, v => f.Water = v,
                "Water plots (+15 Disease protection) for free once planted.");
            Switch(upkeep, "Apply compost before planting", f.Compost, v => f.Compost = v,
                "Compost empty plots first, reserving scarce high-tier compost for Trees and Orchards.");
            Switch(upkeep, "Run and collect the grain mill", f.GrainMill, v => f.GrainMill = v,
                "Deposit spare bank Wheat, Sugarcane, or Corn into the mill hopper and collect finished Grain, Flour, or Sugar.");
            var farm = StaticGameCache.Get(_game).Farming?.Passive;
            var stock = Section(page, "Crops and Supplies");
            if (farm?.ActiveCategories != null)
            {
                NamedChoice(stock, "Preferred crop", f.CropId, farm.ActiveCategories.Values.SelectMany(c => c.Recipes)
                    .Select(r => (r.Id, r.DisplayName?.Text ?? r.Id)), v => f.CropId = v);
                NamedChoice(stock, "Preferred compost", f.CompostId, farm.CompostItems
                    .Select(item => (item.Id, item.DisplayName?.Singular ?? item.Id)), v => f.CompostId = v);
            }
            Number(stock, "Seed reserve per item", f.SeedReserve, 0, 100_000, v => f.SeedReserve = (int)v);
            Number(stock, "Compost reserve per item", f.CompostReserve, 0, 100_000, v => f.CompostReserve = (int)v);
            Number(stock, "Min plantings seed buffer", f.MinPlantingsReserve, 0, 100, v => f.MinPlantingsReserve = (int)v,
                "Minimum plantings' worth of seeds to keep protected and source for active Focus crops.");
            if (farm?.ActiveCategories != null)
            {
                var strategies = new (string Id, string Label)[]
                {
                    ("AUTO", "Auto (Tasks & XP)"),
                    ("BEST_XP", "Best XP"),
                    ("BEST_GP", "Best Profit"),
                    ("SUPPLY_NEEDED", "Supply Needed"),
                    ("ROTATION", "Rotation")
                };
                foreach (var fCat in farm.ActiveCategories.Values)
                {
                    if (!AutoContext.AreMet(fCat.Data.Requirements) || !AutoContext.AreMet(fCat.Data.DisplayRequirements))
                        continue;
                    string catId = fCat.Data.Id;
                    string catName = fCat.Data.DisplayName?.Text ?? fCat.Data.LocalId;
                    NamedChoice(stock, $"{catName} strategy", f.GetCategoryStrategy(catId, fCat.Data.LocalId), strategies,
                        v => f.CategoryStrategies[catId] = string.IsNullOrEmpty(v) ? "AUTO" : v);
                }
            }
            Switch(stock, "Buy seeds offered by the shop", f.BuySeeds, v => f.BuySeeds = v,
                "Uses only spendable GP; avoids spending on native Farmhand Wine unless needed for a task.");
            Switch(stock, "Ask helpers for missing seeds", f.SourceSeeds, v => f.SourceSeeds = v,
                "Find a non-combat source for an empty plot, including drops from auto-opened Bird Nests.");
            Switch(stock, "Buy unlocked plots", f.BuyPlots, v => f.BuyPlots = v);
            Switch(stock, "Buy shop upgrades", f.BuyUpgrades, v => f.BuyUpgrades = v,
                "Automatically purchase unlocked Farming shop upgrades once skills gather the required materials and unreserved GP is ready.");
        }

        private static string CleanFarmingSummary(string? status)
        {
            if (string.IsNullOrWhiteSpace(status)) return "";
            string text = status.Trim();
            if (text.StartsWith("Growing: ", StringComparison.Ordinal))
                text = text["Growing: ".Length..];
            var parts = text.Split(" · ", StringSplitOptions.RemoveEmptyEntries)
                .Where(p => !p.Equals("0 newly planted", StringComparison.Ordinal)
                    && !p.Equals("0 composted", StringComparison.Ordinal)
                    && !p.Equals("0 harvested", StringComparison.Ordinal))
                .ToList();
            if (parts.Count > 1 && parts[0].Equals("0 growing", StringComparison.Ordinal))
                parts.RemoveAt(0);
            string joined = string.Join(" · ", parts);
            if (joined.Length == 0) return text;
            return char.IsLower(joined[0]) ? char.ToUpper(joined[0]) + joined[1..] : joined;
        }

        private void RefreshFarmingStatus()
        {
            var farm = SkillAutomationEngine.Snapshot.FirstOrDefault(skill => skill.LocalId == "Farming");
            var cache = StaticGameCache.Get(_game);
            ShowLine(_farmingStatus, farm is { IsUnlocked: true } ? CleanFarmingSummary(farm.Status) : "");
            RefreshFarmingCountdown();
            RefreshFarmingStructuredRows(cache, farm?.IsUnlocked != false);
            RefreshPassiveUpkeepAssignments();
        }

        private void RefreshFarmingCountdown()
        {
            if (_farmingTimerRow == null || _farmingCountdown == null || _farmingTimer == null) return;
            var countdown = FarmingProgress.Read(StaticGameCache.Get(_game).Farming);
            bool show = countdown.Subject.Length > 0;
            if (_farmingTimerRow.Visible != show) _farmingTimerRow.Visible = show;
            if (!show) return;
            ModMenuSkin.SetText(_farmingCountdown, countdown.Caption);
            ModMenuSkin.SetText(_farmingTimer, countdown.Subject);
            HudTooltip.Set(_farmingTimerRow, countdown.Detail);
        }

        private void BuildRanching()
        {
            var r = AutomationConfigStore.Settings.Ranching!;
            var page = _pages[4];
            var ranchSection = Section(page, "Ranch Upkeep");
            _ranchRowsBox = ModMenuSkin.Column(6);
            _ranchRowsBox.Visible = false;
            var ranchStatusBox = InsetPanel(ranchSection, "Enclosures");
            _ranchSatisfaction = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
            ranchStatusBox.AddChild(_ranchSatisfaction);
            ranchStatusBox.AddChild(_ranchRowsBox);
            _ranchUpkeep = ModMenuSkin.Column(6);
            InsetPanel(ranchSection, "Supplies and helpers").AddChild(_ranchUpkeep);
            _ranchUpkeepEmpty = ModMenuSkin.Label("No Ranching upkeep helpers active", 12, ModMenuSkin.Muted);
            _ranchUpkeep.AddChild(_ranchUpkeepEmpty);
            var upkeep = Section(page, "Animal Care");
            Switch(upkeep, "Pet animals", r.Pet, v => r.Pet = v);
            Switch(upkeep, "Treat illness", r.TreatIllness, v => r.TreatIllness = v);
            Switch(upkeep, "Repair enclosures", r.Repair, v => r.Repair = v);
            _ranchMaintenance = ModMenuSkin.Label("", 13, ModMenuSkin.Text, wrap: true);
            upkeep.AddChild(_ranchMaintenance);
            Switch(upkeep, "Repair when wear appears", r.RepairAnyWear, value => r.RepairAnyWear = value,
                "Repair worn enclosures as resources allow. Turn off to use the threshold.");
            Slider(upkeep, "Repair at or below", r.RepairBelowPercent, 1, 100, v => r.RepairBelowPercent = v);
            Switch(upkeep, "Gather repair materials", r.SourceRepairMaterials, v => r.SourceRepairMaterials = v);
            Switch(upkeep, "Allow GP spending", r.AllowGold, v => r.AllowGold = v);
            Switch(upkeep, "Source feed", r.RestockFeed, v => r.RestockFeed = v);
            Switch(upkeep, "Buy missing feed", r.BuyFeed, v => r.BuyFeed = v);
            Number(upkeep, "Feed cycles to stock", r.FeedCycles, 1, 100, v => r.FeedCycles = (int)v);
            var expansion = Section(page, "Expansion");
            Switch(expansion, "Hold materials for enclosure upgrades", r.HoldUpgradeMaterials, v =>
            {
                r.HoldUpgradeMaterials = v;
                RefreshFocusPlan();
            }, "Starter materials are always held. Also hold supplies for later enclosures, add-ons and land when enabled.");
            Switch(expansion, "Buy unlocked land", r.BuyLand, v => r.BuyLand = v);
            Switch(expansion, "Build and upgrade enclosures", r.UpgradeEnclosures, v => r.UpgradeEnclosures = v);
            Switch(expansion, "Buy or replace animals", r.BuyAnimals, v => r.BuyAnimals = v);
            Slider(expansion, "Max occupancy", r.FillPercent, 0, 100, v => r.FillPercent = v);
            if (StaticGameCache.Get(_game).Ranching?.Passive is { } ranch)
                NamedChoice(expansion, "Preferred animal", r.AnimalId, ranch.ActiveLand.Values.SelectMany(land => land.Animals)
                    .Select(a => (a.Id, a.DisplayName?.GetPluralText(1) ?? a.Id)), v => r.AnimalId = v);
        }

        private void RefreshRanchMaintenance()
        {
            var cache = StaticGameCache.Get(_game);
            ShowLine(_ranchMaintenance, cache.RanchMaintenanceSummary);
            RefreshRanchingStructuredRows(cache);
            ShowLine(_ranchSatisfaction, _ranchRowsBox?.Visible == true ? "" : (cache.RanchSatisfactionSummary ?? ""));
            RefreshPassiveUpkeepAssignments();
        }

        private void TogglePinnedSkill(string id)
        {
            AutomationConfigStore.TogglePinnedSkill(id);
            _pinnedSkills?.Update(_game, SkillAutomationEngine.GetOrderedSkills(_game));
            if (_views.TryGetValue(id, out var card))
                UpdatePinButton(card.Pin, AutomationConfigStore.IsSkillPinned(id));
        }

        private static void UpdatePinButton(Button pin, bool pinned)
        {
            pin.Text = "";
            pin.Icon = HudIcons.Get(HudIcon.Pin, pinned ? ModMenuSkin.Teal : ModMenuSkin.Muted);
            pin.TooltipText = pinned ? "Remove from pinned skills" : "Show this skill in a movable panel";
            ModMenuSkin.Select(pin, pinned, accent: ModMenuSkin.Teal);
        }

        private SkillCard MakeCard(AutomationSkillViewModel skill)
        {
            string id = skill.EntityId;
            var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            panel.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Surface, ModMenuSkin.Border, ModMenuSkin.CardRadius));
            var body = ModMenuSkin.Column(8);
            panel.AddChild(body);
            var heading = ModMenuSkin.Row(10);
            Button? helperButton = null;
            StaticGameCache.Get(_game).SkillById.TryGetValue(id, out var entity);
            heading.AddChild(ModMenuSkin.SkillIcon(entity?.Icon, skill.DisplayName));
            var detail = ModMenuSkin.Column(2);
            var name = ModMenuSkin.CompactLabel(skill.DisplayName, 16, strong: true);
            var state = ModMenuSkin.CompactLabel("", 13, ModMenuSkin.Muted, strong: true);
            bool hitpoints = skill.LocalId == "Hitpoints";
            detail.AddChild(name);
            detail.AddChild(state);
            heading.AddChild(detail);
            if (hitpoints)
            {
                var passive = ModMenuSkin.Label("Always on", 12, ModMenuSkin.Red, strong: true);
                passive.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
                passive.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                heading.AddChild(passive);
            }
            else
            {
                var options = ModMenuSkin.Button("Details", () => OpenDetails(id), "View this skill’s reasons, recent decisions and options.");
                options.CustomMinimumSize = new Vector2(76, 36);
                options.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
                heading.AddChild(options);
                if (AutomationConfigStore.SupportsHelperMode(id))
                {
                    // Helper mode switch: hidden until Helper mode is chosen as the automation role in Details.
                    helperButton = ModMenuSkin.Button("", () => ToggleHelperMode(id));
                    helperButton.CustomMinimumSize = new Vector2(36, 36);
                    helperButton.IconAlignment = HorizontalAlignment.Center;
                    helperButton.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
                    helperButton.AccessibilityName = "Helper mode for " + skill.DisplayName;
                    heading.AddChild(helperButton);
                    _helperButtonState.Remove(id);
                    UpdateHelperButton(helperButton, id);
                }
            }
            var pin = ModMenuSkin.Button("", () => TogglePinnedSkill(id));
            pin.CustomMinimumSize = new Vector2(36, 36);
            pin.IconAlignment = HorizontalAlignment.Center;
            pin.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            pin.AccessibilityName = "Pin or unpin " + skill.DisplayName;
            pin.AddThemeFontSizeOverride("font_size", 12);
            UpdatePinButton(pin, AutomationConfigStore.IsSkillPinned(id));
            name.TooltipText = skill.DisplayName;
            heading.AddChild(pin);
            body.AddChild(heading);
            var assignment = ModMenuSkin.CompactLabel("", 12, ModMenuSkin.HelperAccent, strong: true);
            assignment.Visible = false;
            WinterTheme.Attach(panel, WinterSurface.Ledge);
            _cards.AddChild(panel);
            if (hitpoints || skill.IsCombat) body.AddChild(assignment);
            if (hitpoints)
            {
                var health = new HitpointsProgress(body);
                var hpExperience = new SkillExperienceProgress(body, skill.DisplayName, id);
                var hpProgress = new SkillProgressRow(body, skill.DisplayName, false, MultiSkillHudInstance.StopSingleAction);
                return new SkillCard(panel, state, assignment, null, pin, null, null, null, hpProgress, health, hpExperience);
            }

            Label? cycle = skill.IsCombat ? null : ModMenuSkin.CompactLabel("", 12, ModMenuSkin.Muted);
            if (cycle != null)
            {
                // the cycle line carries small loadout icons (lit = on) so settings are visible without opening Details.
                var cycleRow = ModMenuSkin.Row(6);
                cycle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                cycleRow.AddChild(cycle);
                cycleRow.AddChild(assignment);
                if (skill.LocalId is not ("Farming" or "Ranching")) cycleRow.AddChild(BuildCardFlags(id, entity));
                body.AddChild(cycleRow);
            }
            var controls = ModMenuSkin.Row(7);
            var toggle = ModMenuSkin.Button("Disabled", () =>
            {
                AutomationConfigStore.Controls(id).HelperOnly = false;
                AutomationConfigStore.SetSkillEnabled(id, !AutomationConfigStore.IsSkillEnabled(id));
                Commit();
            });
            var focus = ModMenuSkin.Button("Focus", () => { AutomationConfigStore.ToggleFocusSkill(id); Commit(); });
            var gear = ModMenuSkin.Button("Gear", () => { AutomationConfigStore.ToggleGearSkill(id); Commit(); },
                CombatFocusAutomation.IsPrimaryCombatSkill(id)
                    ? "Ask helpers for gear upgrades when this is the selected combat training skill."
                    : "Prioritize this skill's equipment and toolbelt.");
            // Combat gear is one setting for the training skill (Combat › Best gear for the training skill).
            gear.Visible = false;
            foreach (var button in new[] { toggle, focus, gear })
            {
                button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                button.ClipText = true;
                controls.AddChild(button);
            }
            body.AddChild(controls);
            var experience = new SkillExperienceProgress(body, skill.DisplayName, id);
            var progress = new SkillProgressRow(body, skill.DisplayName,
                skill.LocalId is not ("Prayer" or "Slayer"), MultiSkillHudInstance.StopSingleAction);
            return new SkillCard(panel, state, assignment, cycle, pin, focus, gear, toggle, progress, null, experience, helperButton);
        }

        private void ToggleHelperMode(string id)
        {
            AutomationConfigStore.SetHelperMode(id, !AutomationConfigStore.HelperModeSwitch(id));
            Commit();
            if (_views.TryGetValue(id, out var card) && card.Helper != null) UpdateHelperButton(card.Helper, id);
        }

        /// <summary>Paints the compact Helper mode button: shown only after Helper mode was chosen in Details; lit while
        /// Helper mode is in charge (Auto off), dimmed while Auto is also on, plain when switched off.</summary>
        private void UpdateHelperButton(Button button, string id)
        {
            bool shown = AutomationConfigStore.ShowsHelperButton(id);
            bool on = shown && AutomationConfigStore.HelperModeSwitch(id);
            bool autoOn = AutomationConfigStore.IsSkillEnabled(id);
            int state = !shown ? 0 : !on ? 1 : autoOn ? 2 : 3;
            if (_helperButtonState.TryGetValue(id, out int painted) && painted == state) return;
            _helperButtonState[id] = state;
            button.Visible = shown;
            if (!shown) return;
            button.Text = "";
            button.Icon = HudIcons.Get(HudIcon.Helper, state == 3 ? ModMenuSkin.HelperAccent : ModMenuSkin.Muted);
            HudTooltip.Set(button, state switch
            {
                3 => "Helper mode is on: this skill stays idle and runs only when another skill, a quest or a gear project needs its output, then stops. Click to turn Helper mode off (Manual).",
                2 => "Helper mode is on, but Auto is also on, so this skill still trains on its own. Turn Auto off to keep it helper-only. Click to turn Helper mode off.",
                _ => "Helper mode is off (Manual). Click to turn it on: with Auto off, this skill runs only when something needs help."
            });
            ModMenuSkin.Select(button, on, accent: state == 3 ? ModMenuSkin.HelperAccent : ModMenuSkin.Muted);
        }

        /// <summary>
        /// A skill card keeps the tallest height it has needed: a line or meter that comes and goes (an XP bar
        /// appearing, a status changing) can grow a card once but never makes it shrink and grow again, which is
        /// what made the list jump and flicker while it refreshed.
        /// </summary>
        private static void FitCycleLabel(Label cycle, bool shared)
        {
            // Mode and assignment share one line: the mode takes its own width (up to a limit), the assignment the rest.
            var flags = shared ? Control.SizeFlags.ShrinkBegin : Control.SizeFlags.ExpandFill;
            float width = shared && cycle.GetThemeFont("font") is { } font
                ? Math.Min(168f, MathF.Ceiling(font.GetStringSize(cycle.Text, HorizontalAlignment.Left, -1, cycle.GetThemeFontSize("font_size")).X) + 2f) : 0f;
            if (cycle.SizeFlagsHorizontal != flags) cycle.SizeFlagsHorizontal = flags;
            if (cycle.CustomMinimumSize.X != width) cycle.CustomMinimumSize = new Vector2(width, cycle.CustomMinimumSize.Y);
        }

        private void HoldCardHeights()
        {
            if (!_pages[0].IsVisibleInTree() || !_browse.Visible) return;
            foreach (var view in _views.Values)
            {
                if (!view.Panel.Visible || view.Panel.Size.X < 100f) continue;
                float needed = view.Panel.GetCombinedMinimumSize().Y;
                if (needed > view.Panel.CustomMinimumSize.Y + 0.5f)
                    view.Panel.CustomMinimumSize = new Vector2(0, needed);
            }
        }

        private void RefreshRunningProgress()
        {
            bool visible = _pages[0].IsVisibleInTree() && _browse.Visible && _game.IsSaveLoaded;
            var active = visible ? SidebarCircleSync.GetActiveSkillActions(_game) : null;
            var cache = visible ? StaticGameCache.Get(_game) : null;
            foreach (var (id, card) in _views)
            {
                var entity = cache?.SkillById.GetValueOrDefault(id);
                if (cache == null || !card.Panel.IsVisibleInTree())
                {
                    card.Progress?.Update(null);
                    continue;
                }
                var action = entity != null && active!.TryGetValue(entity, out var running) ? running : null;
                if (entity is FarmingEntity farm && card.Progress is { } farmingRow)
                {
                    var progress = FarmingProgress.Read(farm);
                    farmingRow.UpdatePassive(progress.Fraction, progress.Caption);
                }
                else if (entity is RanchingEntity)
                {
                    card.Progress?.UpdateIdle("Upkeep");
                }
                else
                {
                    card.Progress?.Update(action);
                }
                card.Experience.Update((entity as ILeveledEntity<ExperienceComponent>)?.Experience, cache.Metrics);
                if (card.Health == null) continue;
                var player = cache.Combat?.Player?.Health;
                card.Health.Update(player?.Current ?? 0, player?.Max ?? 0);
            }
        }

        private static ActionComponent? FindLiveAction(StaticGameCache cache,
            IReadOnlyDictionary<IGameEntity, ActionComponent> active, string id) =>
            cache.SkillById.GetValueOrDefault(id) is { } entity && active.TryGetValue(entity, out var action) ? action : null;

        internal static string ActivityText(SkillActivityLine activity) =>
            activity.Detail.Length > 0 ? $"{activity.State} · {activity.Detail}" : activity.State;

        internal static void SetActivityColor(Label label, SkillActivityKind state)
        {
            var color = state switch
            {
                SkillActivityKind.Helping => ModMenuSkin.HelperAccent,
                SkillActivityKind.Pinned or SkillActivityKind.Experience => ModMenuSkin.GearAccent,
                SkillActivityKind.Profit => ModMenuSkin.Amber,
                SkillActivityKind.Mastery => ModMenuSkin.FocusAccent,
                SkillActivityKind.Upkeep or SkillActivityKind.Training => ModMenuSkin.Teal,
                SkillActivityKind.Finishing or SkillActivityKind.Waiting => ModMenuSkin.Amber,
                SkillActivityKind.Error => ModMenuSkin.Red,
                _ => ModMenuSkin.Muted
            };
            WinterPalette.SetColor(label, "font_color", color);
        }

        private void BuildSkillJumpBar(IReadOnlyList<AutomationSkillViewModel> skills)
        {
            var cache = StaticGameCache.Get(_game);
            foreach (var skill in skills)
            {
                string id = skill.EntityId;
                if (_jumpButtons.ContainsKey(id)) continue;
                cache.SkillById.TryGetValue(id, out var entity);
                var button = new Button
                {
                    CustomMinimumSize = new Vector2(34, 34),
                    TooltipText = skill.DisplayName,
                    AccessibilityName = "Jump to " + skill.DisplayName,
                    ExpandIcon = true,
                    IconAlignment = HorizontalAlignment.Center,
                    MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                    FocusMode = Control.FocusModeEnum.None
                };
                if (entity?.Icon is Texture2D icon) button.Icon = icon;
                else button.Text = skill.DisplayName.Length > 0 ? skill.DisplayName[..1] : "?";
                button.AddThemeConstantOverride("icon_max_width", 28);
                ModMenuSkin.Select(button, false);
                button.AddThemeStyleboxOverride("normal", JumpNormalStyle);
                button.AddThemeStyleboxOverride("hover", JumpHoverStyle);
                button.AddThemeStyleboxOverride("pressed", JumpPressedStyle);
                button.AddThemeStyleboxOverride("hover_pressed", JumpHoverStyle);
                button.Pressed += () => JumpToSkill(id);
                _skillJump.AddChild(button);
                _jumpButtons[id] = button;
            }
        }

        private void JumpToSkill(string id)
        {
            if (!_views.TryGetValue(id, out var view) || !view.Panel.IsVisibleInTree()) return;
            _scroll.ScrollTo(view.Panel.GlobalPosition.Y - _pageStack.GlobalPosition.Y - 4);
            ModMenuSkin.RevealText(view.Panel, 0.22, 0.68f);
        }

        /// <summary>Applies a scroll offset after the next layout pass, when the restored page has its full height.</summary>
        private void RestoreScrollAfterLayout(int offset)
        {
            var tree = _root.GetTree();
            if (tree == null) { _scroll.JumpTo(offset); return; }
            tree.Connect(SceneTree.SignalName.ProcessFrame, Callable.From(() =>
            {
                if (GodotObject.IsInstanceValid(_viewport)) _scroll.JumpTo(offset);
            }), (uint)GodotObject.ConnectFlags.OneShot);
        }

        private void UpdateCards()
        {
            if (!_game.IsSaveLoaded) return;
            var skills = SkillAutomationEngine.GetOrderedSkills(_game);
            if (_jumpButtons.Count == 0) { BuildSkillJumpBar(skills); UpdateViewportHeight(); }
            var settings = AutomationConfigStore.Settings;
            bool foundSkill = false;
            var active = SidebarCircleSync.GetActiveSkillActions(_game);
            var cache = StaticGameCache.Get(_game);
            bool autoRunning = AutomationConfigStore.AutomationRunning;
            foreach (var skill in skills)
            {
                if (!_views.TryGetValue(skill.EntityId, out var view))
                    _views[skill.EntityId] = view = MakeCard(skill);
                var action = FindLiveAction(cache, active, skill.EntityId);
                view.Panel.Visible = _editedSkill == null;
                if (!view.Panel.Visible) continue;
                foundSkill = true;
                Color bg = view.Health != null ? ModMenuSkin.Surface
                    : skill.IsFocusSelected ? ModMenuSkin.FocusCardFill
                    : skill.IsFocusSupply ? ModMenuSkin.HelperCardFill : ModMenuSkin.Surface;
                Color accent = view.Health != null ? ModMenuSkin.HitpointsBorder
                    : skill.IsFocusSelected ? ModMenuSkin.FocusButtonAccent.Darkened(0.32f)
                    : skill.IsFocusSupply ? ModMenuSkin.HelperSpineBorder : ModMenuSkin.Border;
                int leftBorder = view.Health != null || skill.IsFocusSelected || skill.IsFocusSupply ? 3 : 1;
                var current = view.Panel.GetThemeStylebox("panel") as StyleBoxFlat;
                if (!WinterPalette.MatchesPaint(current, bg, accent) || current?.BorderWidthLeft != leftBorder)
                    view.Panel.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedStyledBox(bg, accent, ModMenuSkin.CardRadius, leftBorder: leftBorder));
                var status = SkillActivity.Describe(skill, action, autoRunning);
                string activityText = ActivityText(status);
                ModMenuSkin.SetCompactText(view.State, activityText);
                SetActivityColor(view.State, status.Kind);
                // Ranching's card omits the GP spending check; it remains under Details.
                string budget = skill.LocalId == "Ranching" ? string.Empty : skill.BudgetStatus;
                string progression = skill.Progression switch
                {
                    ProgressionState.Temporary => string.IsNullOrWhiteSpace(skill.ProgressionReason) ? "" : skill.ProgressionReason,
                    ProgressionState.Complete => "Completed",
                    _ => ""
                };
                string secondary = JoinLines(status.Assignment, budget, progression);
                ModMenuSkin.SetCompactText(view.Assignment, secondary);
                if (view.Assignment.Visible != secondary.Length > 0) view.Assignment.Visible = secondary.Length > 0;
                string tooltip = JoinLines(skill.DisplayName, activityText, secondary);
            HudTooltip.Set(view.Panel, tooltip);
                if (view.Health != null) continue;
                bool isPassive = skill.LocalId is "Farming" or "Ranching";
                bool nonCombatStandard = !skill.IsCombat && !isPassive;
                ShowLine(view.Cycle, skill.IsFocusSupply ? $"{skill.ManualTargetLabel} · Held while helping"
                    : skill.IsHelperMode ? "Helper mode · Helps only when needed"
                    : !skill.IsEnabled && nonCombatStandard ? "Disabled · Not in Auto/helpers"
                    : skill.ManualTargetLabel);
                if (view.Cycle != null) FitCycleLabel(view.Cycle, secondary.Length > 0);
                if (view.Helper != null) UpdateHelperButton(view.Helper, skill.EntityId);
                RefreshCardFlags(skill.EntityId);
                bool globalPause = AutomationConfigStore.Settings.IsPaused;
                view.Auto!.Disabled = !skill.IsUnlocked;
                if (!skill.IsUnlocked)
                {
                    view.Auto.Text = "Locked";
                    HudTooltip.Set(view.Auto, "Skill is locked.");
                    ModMenuSkin.Select(view.Auto, false, checkmark: true);
                    if (view.Auto.Icon != null) view.Auto.Icon = null;
                }
                else if (globalPause && skill.IsEnabled)
                {
                    view.Auto.Text = "Paused";
                    HudTooltip.Set(view.Auto, "Automation is paused globally. Click to disable this skill.");
                    ModMenuSkin.Select(view.Auto, true, checkmark: false, accent: ModMenuSkin.Amber);
                    var pauseIcon = HudIcons.Get(HudIcon.Pause, ModMenuSkin.Amber);
                    if (view.Auto.Icon != pauseIcon) view.Auto.Icon = pauseIcon;
                }
                else
                {
                    view.Auto.Text = skill.IsEnabled ? "Enabled" : "Disabled";
                    HudTooltip.Set(view.Auto, skill.IsEnabled
                        ? (nonCombatStandard
                            ? (skill.CanHelp
                                ? "Enabled (Train and help): runs automatically and can help other skills/quests. Click to disable (no auto/help)."
                                : "Enabled (Train independently): runs automatically without helping other skills. Click to disable.")
                            : "Enabled in Auto. Click to disable (Combat and Passives also have dedicated tab toggles).")
                        : skill.IsHelperMode
                            ? "Disabled (Helper mode): not in Auto on; runs only when something needs help. Click to enable Auto (trains on its own)."
                        : (nonCombatStandard
                            ? "Disabled: not part of Auto on or the helper system (manual control only). Click to enable."
                            : "Disabled: automation switch is off (check Combat or Passives tabs for shared toggles). Click to enable."));
                    ModMenuSkin.Select(view.Auto, skill.IsEnabled, checkmark: true);
                    if (!skill.IsEnabled && view.Auto.Icon != null) view.Auto.Icon = null;
                }
                HudTooltip.Set(view.Focus!, !skill.IsUnlocked ? "Skill is locked."
                    : skill.IsFocusSelected ? "Click to clear Focus from this skill."
                    : "Focus this skill (enables it and prioritizes its upgrades and tasks).");
                ModMenuSkin.Select(view.Focus!, skill.IsFocusSelected, checkmark: true, accent: ModMenuSkin.FocusButtonAccent);
                ModMenuSkin.Select(view.Gear!, skill.IsGearSelected, checkmark: true, accent: ModMenuSkin.GearAccent);
            }
            _noSkills.Visible = !foundSkill && _editedSkill == null;
            HoldCardHeights();
            if (_editedSkill != null && skills.FirstOrDefault(skill => skill.EntityId == _editedSkill) is { } edited)
            {
                if (_inspectorTitle != null) ModMenuSkin.SetText(_inspectorTitle, edited.DisplayName);
                var action = FindLiveAction(cache, active, edited.EntityId);
                var status = SkillActivity.Describe(edited, action, autoRunning);
                ShowLine(_inspectorAssignment, ExplainDecision(edited, status, cache));
                string history = SkillDecisionHistory.Read(_game, edited.EntityId);
                ShowLine(_inspectorHistory, history.Length > 0 ? "Recent decisions\n" + history : "");
                if (_inspectorMode != null)
                {
                    _inspectorMode.Disabled = edited.IsFocusSupply || !edited.IsUnlocked;
                    HudTooltip.Set(_inspectorMode, edited.IsFocusSupply
                        ? "The selected cycle resumes when this helper assignment ends."
                        : "Auto follows the Focus priority. The other cycles compare available actions by their hourly estimates.");
                }
            }
            RefreshRunningProgress();
        }

        private static string ExplainDecision(AutomationSkillViewModel skill, SkillActivityLine status, StaticGameCache cache)
        {
            var lines = new List<string> { ActivityText(status) };
            string explanation = status.Kind switch
            {
                SkillActivityKind.Experience => "Training on the best available XP choice.",
                SkillActivityKind.Profit => "Training on the best available GP choice.",
                SkillActivityKind.Mastery => "Working toward a Mastery Guild task.",
                SkillActivityKind.Finishing => "Waiting for the current action to finish before switching.",
                _ => ""
            };
            if (explanation.Length > 0) lines.Add(explanation);
            if (skill.IsHelperMode && !skill.IsFocusSupply)
                lines.Add("Helper mode: Auto is off, so this skill stays idle. It runs only when another skill, a quest or a gear project needs its output, then stops at a safe point.");
            if (skill.IsStalled && skill.StallReason.Length > 0)
                lines.Add("Blocking chain · " + skill.StallReason);
            if (status.Assignment.Length > 0) lines.Add(status.Assignment);
            if (skill.BudgetStatus.Length > 0) lines.Add("Last spending check · " + skill.BudgetStatus);
            if (AutomationConfigStore.Settings.PreviewOnly)
                lines.Add("Dry run is holding new automation actions.");
            if (skill.LocalId == "Prayer" && cache.Combat?.Prayer is { } prayer)
            {
                foreach (var slot in prayer.ActiveSlots.Values)
                {
                    if (slot.Selected is not { } selected || slot.Active != null) continue;
                    var cost = selected.Stats.Cost.Value;
                    long available = cache.Bank?.Wallet.GetQuantity(cost.Currency) ?? 0;
                    lines.Add(available < cost.Quantity ? $"Selected prayer needs {cost.Quantity:N0} points. Available {available:N0}."
                        : "The selected prayer is waiting to activate.");
                }
            }
            return string.Join("\n", lines);
        }

        private void OpenDetails(string id) => Transition(() => EditSkill(id), Vector2.Zero, 1.02f, 0.945f, _skillJump, null);

        private void CloseDetails()
        {
            ModMenuSkin.ClearReveal(_revealedInspectorNodes, _inspectorTween);
            _inspectorTween = null;
            _editedSkill = null;
            _inspector.Visible = false;
            _browse.Visible = true;
            UpdateCards();
            UpdateViewportHeight();
            RestoreScrollAfterLayout(_previousSkillScroll);
            _transition = ModMenuSkin.RevealCards(_cards, _revealedPageNodes, _transition, animate: !_navigating);
            if (_navigating) HudMotion.Enter(_skillJump, Vector2.Zero);
        }

        private void EditSkill(string id)
        {
            if (id == "MelvorBase:Hitpoints") return;
            _inspectorMode = null;
            _previousSkillScroll = _viewport.ScrollVertical;
            foreach (var child in _inspector.GetChildren())
            {
                _inspector.RemoveChild(child);
                child.QueueFree();
            }
            _editedSkill = id;
            _browse.Visible = false;
            _inspector.Visible = true;
            SyncSkillJumpBar();
            _scroll.Reset();
            _inspector.AddChild(ModMenuSkin.Button("Back to Skills", () => Transition(CloseDetails, Vector2.Zero, 0.985f, 1.035f, null, null)));
            _inspectorTitle = ModMenuSkin.Label("", 17, ModMenuSkin.Amber);
            _inspector.AddChild(_inspectorTitle);
            var decision = Section(_inspector, "Why This Action?");
            _inspectorAssignment = ModMenuSkin.Label("", 13, ModMenuSkin.Text, wrap: true);
            decision.AddChild(_inspectorAssignment);
            _inspectorHistory = ModMenuSkin.Label("", 12, ModMenuSkin.Muted, wrap: true);
            decision.AddChild(_inspectorHistory);

            var controls = AutomationConfigStore.Controls(id);
            bool combat = CombatFocusAutomation.CombatIdsSet.Contains(id);
            var role = Section(_inspector, combat ? "Role" : "Role and Cycle");
            if (id == AutomationConfigStore.ThievingId || PullMath.PassiveHelperSkills.Contains(id))
            {
                // Thieving and Farming/Ranching upkeep never act as focus helpers, so they offer only Manual and Train independently.
                Choose(role, "Automation role", new[] { "Manual", "Train independently" },
                    AutomationConfigStore.AutomationRole(id), option =>
                        AutomationConfigStore.SetAutomationRole(id, option));
            }
            else if (AutomationConfigStore.SupportsHelperMode(id))
            {
                Choose(role, "Automation role", new[] { "Disabled (Manual)", "Train independently", "Train and help", "Helper mode" },
                    AutomationConfigStore.AutomationRole(id), option => AutomationConfigStore.SetAutomationRole(id, option),
                    "Disabled (Manual): you control this skill manually; excluded from Auto on and never helps other skills or quests. "
                    + "Train independently: runs Auto without helping others. Train and help: runs Auto and can help other skills and quests. "
                    + "Helper mode: Auto off; the skill stays idle and runs only when another skill, a quest or a gear project needs its output, "
                    + "then stops, so it uses no resources on its own. Choosing it adds a small Helper mode button next to Details on the skill card.");
            }
            else
            {
                Choose(role, "Automation role", new[] { "Disabled (Manual)", "Train independently", "Train and help" },
                    AutomationConfigStore.AutomationRole(id), option => AutomationConfigStore.SetAutomationRole(id, option),
                    combat
                        ? "Disabled (Manual): manual combat control (Combat tab also has shared toggles). Train independently / Train and help: runs Auto when enabled."
                        : "Disabled (Manual): you control this skill manually; excluded from Auto on and never helps other skills or quests. Train independently: runs Auto without helping others. Train and help: runs Auto and can help other skills and quests.");
            }
            if (!combat)
            {
                string? mode = AutomationConfigStore.GetManualTarget(id);
                var ent = StaticGameCache.Get(_game).SkillById.GetValueOrDefault(id);
                bool customPin = !string.IsNullOrWhiteSpace(mode) && mode != "BEST_XP" && mode != "BEST_GP";
                string[] modeOptions = customPin
                    ? new[] { "Auto", "Best XP per hour", "Most profit per hour",
                        "Pin: " + (ent != null ? SkillAutomationEngine.ResolveManualTargetLabel(_game, ent, mode) : mode!) }
                    : new[] { "Auto", "Best XP per hour", "Most profit per hour" };
                int selected = customPin ? 3 : mode == "BEST_XP" ? 1 : mode == "BEST_GP" ? 2 : 0;
                _inspectorMode = Choose(role, "Skill cycle", modeOptions, selected, option =>
                {
                    if (customPin && option == 3) return;
                    AutomationConfigStore.SetManualTarget(id, option == 1 ? "BEST_XP" : option == 2 ? "BEST_GP" : null);
                });
            }

            // loadout as icon tiles (lit = on) with a one-line summary; numbers as compact boxes.
            var loadout = Section(_inspector, "Loadout");
            StaticGameCache.Get(_game).SkillById.TryGetValue(id, out var loadoutEntity);
            var summary = ModMenuSkin.Label(LoadoutSummary(id, combat), 12, ModMenuSkin.Muted, wrap: true);
            loadout.AddChild(summary);
            void Refresh() { summary.Text = LoadoutSummary(id, combat); RefreshCardFlags(id); }
            var spark = HudIcons.Get(HudIcon.Spark, ModMenuSkin.Teal);
            var tiles = TileGrid(loadout);
            IconToggle(tiles, SlotIcon(loadoutEntity, type => IsCategory(type, "Tool")) ?? loadoutEntity?.Icon ?? spark,
                combat ? "Optimize combat toolbelt" : "Equip best skill gear", controls.AutoLoadout,
                v => { controls.AutoLoadout = v; Refresh(); },
                combat ? "Equip the best combat toolbelt items for this skill." : "Equip this skill's best tool, outfit and toolbelt items.");
            var potionIcon = SlotIcon(loadoutEntity, type => IsCategory(type, "Potion")) ?? spark;
            if (combat)
                IconToggle(tiles, potionIcon, "Potions and consumables", controls.UsePotions, v => { controls.UsePotions = v; Refresh(); },
                    "Use combat potions and consumables.");
            else
            {
                IconToggle(tiles, potionIcon, "Use potions", controls.UsePotions, v => { controls.UsePotions = v; Refresh(); },
                    "Keep the potion slot filled. Also covers items a Mastery task asks to equip.");
                IconToggle(tiles, SlotIcon(loadoutEntity, type => !IsCategory(type, "Potion"), consumableOnly: true) ?? HudIcons.Get(HudIcon.Coin, ModMenuSkin.Amber),
                    "Use other consumables", controls.UseOtherConsumables, v => { controls.UseOtherConsumables = v; Refresh(); },
                    "Utility, tool and catalyst items that get used up. Low priority: only after this skill's upgrades and Mastery tasks are finished.");
            }
            if (!combat && id != "MelvorBase:Herblore")
            {
                IconToggle(tiles, SkillIconTexture("MelvorBase:Herblore") ?? spark, "Brew potions while focused", controls.BrewFocusPotions,
                    v => { controls.BrewFocusPotions = v; Refresh(); },
                    "Request beneficial potions from eligible Herblore helpers only while this skill is focused.");
                Number(loadout, "Potion stock target", controls.FocusPotionStock, 8, 96, v => controls.FocusPotionStock = (int)v,
                    "Minimum stock to refill to; a complete native brew can yield more than this target.");
            }
            if (id == "MelvorBase:Mining")
            {
                // one master tile, three log icons (highlighted = mine independently), reserves on one line.
                loadout.AddChild(ModMenuSkin.Label("Sightings Logs", 14, ModMenuSkin.Text, strong: true));
                // Native log icons; distinct fallback icons if the item art is not loaded yet.
                var starfall = ItemIcon("StarfallSightingsLog") ?? HudIcons.Get(HudIcon.Spark, ModMenuSkin.Teal);
                var golden = ItemIcon("GoldenStarfallSightingsLog") ?? HudIcons.Get(HudIcon.Spark, ModMenuSkin.Amber);
                var meteorite = ItemIcon("MeteoriteSightingsLog") ?? HudIcons.Get(HudIcon.Spark, ModMenuSkin.Red);
                var logsRow = ModMenuSkin.Row(6);
                loadout.AddChild(logsRow);
                IconToggle(logsRow, starfall, "Auto-equip Sightings Logs", controls.AutoSightingsLogs,
                    v => { controls.AutoSightingsLogs = v; Refresh(); },
                    "Equip the log for a rock a task, Focus, quest or Completionist request needs. Requires Equip best skill gear.");
                const string independentTip = "Mine it on its own. Low priority: only after Mining's upgrades and Mastery tasks are finished.";
                IconToggle(logsRow, starfall, "Mine Fallen Stars independently", controls.MineFallenStars, v => controls.MineFallenStars = v,
                    independentTip, iconOnly: true);
                IconToggle(logsRow, golden, "Mine Golden Fallen Stars independently", controls.MineGoldenStars, v => controls.MineGoldenStars = v,
                    independentTip, iconOnly: true);
                IconToggle(logsRow, meteorite, "Mine Meteorites independently", controls.MineMeteorites, v => controls.MineMeteorites = v,
                    independentTip, iconOnly: true);
                var reserveCaption = ModMenuSkin.Label("Keep in bank", 12, ModMenuSkin.Muted);
                loadout.AddChild(reserveCaption);
                var reserves = ModMenuSkin.Row(4);
                loadout.AddChild(reserves);
                CompactNumber(reserves, starfall, "Starfall log bank reserve", controls.StarfallLogReserve, 0, 1000000, v => controls.StarfallLogReserve = (int)v);
                CompactNumber(reserves, golden, "Golden log bank reserve", controls.GoldenLogReserve, 0, 1000000, v => controls.GoldenLogReserve = (int)v);
                CompactNumber(reserves, meteorite, "Meteorite log bank reserve", controls.MeteoriteLogReserve, 0, 1000000, v => controls.MeteoriteLogReserve = (int)v);
            }
            if (id is "MelvorBase:Agility" or "MelvorBase:Thieving")
            {
                var eatTiles = TileGrid(loadout);
                IconToggle(eatTiles, HudIcons.Get(HudIcon.Heart, ModMenuSkin.Red), "Auto-eat for this skill", controls.AutoEat,
                    v => { controls.AutoEat = v; Refresh(); }, "Eat food while this skill runs when health drops below the threshold.");
                Slider(loadout, "Heal below", controls.EatBelowPercent, 1, 100, v => { controls.EatBelowPercent = v; Refresh(); });
            }
            _inspectorTween = ModMenuSkin.RevealCards(_inspector, _revealedInspectorNodes, _inspectorTween, !_navigating);
            UpdateCards();
        }
    }
}
