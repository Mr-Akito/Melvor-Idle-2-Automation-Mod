#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using Melvor2MultiSkill;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// The HUD's colour themes. Every mod control is painted with Melvor Dark role colours (<see cref="ModMenuSkin"/>);
    /// a theme is a map from those roles to its own colours, so controls never need to know which theme is active.
    /// </summary>
    internal static class HudThemes
    {
        internal const string Dark = "dark", Light = "light", Glacier = "glacier", Custom = "custom";
        internal static readonly (string Id, string Name)[] Choices =
        {
            (Dark, "Melvor Dark"), (Light, "Parchment Light"), (Glacier, "Glacier Winter"),
            (Custom, "Custom")
        };
        internal const string DefaultCustomBackground = "#1a1f29", DefaultCustomAccent = "#5aa9e6";
        internal static readonly string[] BackgroundSwatches =
            { "#1a1f29", "#1e1a26", "#16211d", "#241a1a", "#101114", "#f2f4f7", "#eef3ea", "#f6ece6" };
        internal static readonly string[] AccentSwatches =
            { "#5aa9e6", "#58b98a", "#e0a84a", "#e2776b", "#a98be8", "#e07fb4", "#4fc1c1", "#9aa7b8" };

        internal static string Normalize(string? id)
        {
            foreach (var choice in Choices)
                if (string.Equals(choice.Id, id, StringComparison.OrdinalIgnoreCase)) return choice.Id;
            return Dark;
        }

        /// <summary>A valid opaque #rrggbb value, or the fallback.</summary>
        internal static string NormalizeHex(string? value, string fallback)
        {
            string hex = (value ?? "").Trim().TrimStart('#');
            if (hex.Length != 6) return fallback;
            foreach (char c in hex) if (!Uri.IsHexDigit(c)) return fallback;
            return "#" + hex.ToLowerInvariant();
        }

        internal static float Luminance(Color color)
        {
            static float Linear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
            return 0.2126f * Linear(color.R) + 0.7152f * Linear(color.G) + 0.0722f * Linear(color.B);
        }

        /// <summary>WCAG contrast ratio, 1 to 21.</summary>
        internal static float ContrastRatio(Color a, Color b)
        {
            float x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05f) / (Math.Min(x, y) + 0.05f);
        }

        /// <summary>Moves an ink toward black or white, keeping its hue, until it is readable on the surface.</summary>
        internal static Color Readable(Color ink, Color surface, float ratio)
        {
            if (ContrastRatio(ink, surface) >= ratio) return ink;
            var end = Luminance(surface) > 0.18f ? Colors.Black : Colors.White;
            for (int step = 1; step <= 20; step++)
            {
                var candidate = ink.Lerp(end, step / 20f);
                if (ContrastRatio(candidate, surface) >= ratio) return new Color(candidate.R, candidate.G, candidate.B, ink.A);
            }
            return new Color(end.R, end.G, end.B, ink.A);
        }
    }

    /// <summary>One theme: role colours, the shades derived from them, and the few colours only non-default themes set.</summary>
    internal sealed class HudPalette
    {
        internal string Id { get; private init; } = "";
        internal bool IsLight { get; private init; }
        internal bool Snow { get; private init; }
        internal Color FrameTint { get; private init; }
        internal Color Spec { get; private init; }
        internal Color BottomShade { get; private init; }
        internal Color SwitchKnob { get; private init; }
        internal Color SwitchOn { get; private init; }
        internal Color SwitchOff { get; private init; }
        private readonly Dictionary<Color, Color> _map = new();
        private readonly Dictionary<string, Color> _extra = new(StringComparer.Ordinal);
        private readonly Dictionary<Color, Color> _fallback = new();
        private Color _surface, _background;
        private float _inkRatio = 3f;

        private HudPalette() { }

        // Kept here rather than in HudThemes: settings are read (and theme ids checked) before any Godot type is needed.
        private static readonly Dictionary<string, HudPalette> Cache = new(StringComparer.Ordinal);

        /// <summary>The palette for a theme, or null for Melvor Dark.</summary>
        internal static HudPalette? For(string id, string background, string accent)
        {
            id = HudThemes.Normalize(id);
            if (id == HudThemes.Dark) return null;
            string key = id == HudThemes.Custom ? $"{id}|{background}|{accent}" : id;
            if (Cache.TryGetValue(key, out var palette)) return palette;
            // A custom theme being edited makes one palette per colour tried; keep only a few of them.
            if (Cache.Count > 12) Cache.Clear();
            palette = id switch
            {
                HudThemes.Glacier => Glacier(),
                HudThemes.Light => Parchment(),
                _ => FromColors(key, new Color(HudThemes.NormalizeHex(background, HudThemes.DefaultCustomBackground)),
                    new Color(HudThemes.NormalizeHex(accent, HudThemes.DefaultCustomAccent)))
            };
            return Cache[key] = palette;
        }

        internal Color this[Color role] => _map[role];

        /// <summary>Colours the default theme leaves to Godot (tooltip text, caret, selection). Named by "type/name".</summary>
        internal Color Extra(string key, Color glacier) => _extra.TryGetValue(key, out var value) ? value : glacier;

        /// <summary>A solid bar's colour: bars need less contrast than text, so on light themes they keep more of their own hue.</summary>
        internal Color MapBar(Color normal)
        {
            if (!IsLight || normal == ModMenuSkin.ExperienceAccent || HudThemes.Luminance(normal) < 0.085f) return Map(normal);
            var bar = HudThemes.Readable(new Color(normal.R, normal.G, normal.B), _surface, 2.4f);
            return new Color(bar.R, bar.G, bar.B, normal.A);
        }

        internal Color Map(Color normal)
        {
            if (normal.A <= 0) return normal;
            if (_map.TryGetValue(normal, out var exact)) return exact;
            if (Id == HudThemes.Glacier) return GlacierFallback(normal);
            if (_fallback.TryGetValue(normal, out var known)) return known;
            var opaque = new Color(normal.R, normal.G, normal.B);
            float max = Math.Max(opaque.R, Math.Max(opaque.G, opaque.B)), min = Math.Min(opaque.R, Math.Min(opaque.G, opaque.B));
            Color result;
            // Dark shades are fills in the default theme; bright ones are inks and bars, which keep their hue.
            if (HudThemes.Luminance(opaque) < 0.085f)
            {
                float saturation = max <= 0 ? 0 : (max - min) / max;
                var basis = _background.Lerp(IsLight ? Colors.Black : Colors.White, Math.Clamp(max * 0.30f, 0, 0.12f));
                result = saturation > 0.45f ? basis.Lerp(opaque.Lightened(0.35f), 0.30f) : basis;
            }
            else result = HudThemes.Readable(opaque, _surface, _inkRatio);
            result.A = normal.A;
            // Health colours are animated: never let their in-between shades grow this without bound.
            if (_fallback.Count >= 512) _fallback.Clear();
            return _fallback[normal] = result;
        }

        private static Color GlacierFallback(Color normal)
        {
            // Unlisted shades (including animated health colors) preserve strong semantic hues.
            // Neutral/warm low-saturation paints become cold slate rather than residual brown.
            float max = Math.Max(normal.R, Math.Max(normal.G, normal.B));
            float min = Math.Min(normal.R, Math.Min(normal.G, normal.B));
            if (max < 0.63f && (max - min < 0.25f || normal.R >= normal.G && normal.G >= normal.B))
                return Color.FromHsv(0.575f, 0.39f, Math.Clamp(max + 0.065f, 0.12f, 0.73f), normal.A);
            if (max >= 0.63f && max - min < 0.12f)
                { var tint = new Color("#e1f1ff").Lerp(normal, 0.16f); return new Color(tint.R, tint.G, tint.B, normal.A); }
            return normal;
        }

        internal static HudPalette Parchment() => Build(HudThemes.Light, light: true, new Color("#d9cdb6"), new Color("#3f7d3a"), 4.6f, p =>
        {
            p(ModMenuSkin.Background, "#ddd2bd"); p(ModMenuSkin.Surface, "#f4eddf"); p(ModMenuSkin.HeaderSurface, "#e7dcc6");
            p(ModMenuSkin.Inset, "#eae1cf"); p(ModMenuSkin.ControlFill, "#fbf6ea"); p(ModMenuSkin.ControlHover, "#fffdf7");
            p(ModMenuSkin.Border, "#c4b496"); p(ModMenuSkin.OuterBorder, "#8f7a58"); p(ModMenuSkin.ControlBorder, "#b7a583");
            p(ModMenuSkin.ControlHoverBorder, "#8a7450"); p(ModMenuSkin.SectionDividerBorder, "#b8954f");
            p(ModMenuSkin.Text, "#2b231a"); p(ModMenuSkin.Muted, "#63553f");
            p(ModMenuSkin.ActiveBtnFill, "#d3e6c9"); p(ModMenuSkin.ActiveBtnHoverFill, "#c4ddb7"); p(ModMenuSkin.ActiveBtnPressedFill, "#b8d4aa");
            p(ModMenuSkin.ActiveBtnBorder, "#4e8f47"); p(ModMenuSkin.ActiveBtnHoverBorder, "#3b7a35"); p(ModMenuSkin.ActiveBtnInk, "#1f4a1b");
            p(ModMenuSkin.Amber, "#875a05"); p(ModMenuSkin.FocusButtonAccent, "#8a5c00"); p(ModMenuSkin.Teal, "#1f6b43");
            p(ModMenuSkin.Red, "#a8322f"); p(ModMenuSkin.FocusAccent, "#65479c"); p(ModMenuSkin.GearAccent, "#1d6189"); p(ModMenuSkin.HelperAccent, "#8a5018");
            p(ModMenuSkin.ExperienceAccent, "#2b8ba3"); p(ModMenuSkin.ProgressTrack, "#d8ccb4"); p(ModMenuSkin.ProgressTrackBorder, "#b9a988");
            p(ModMenuSkin.ScrollTrack, "#e3d8c3"); p(ModMenuSkin.ScrollGrabber, "#ab987a"); p(ModMenuSkin.ScrollGrabberHighlight, "#8f7a58");
            p(ModMenuSkin.SkillTileFill, "#e3d8c2"); p(ModMenuSkin.HelperSpineBorder, "#b98a55"); p(ModMenuSkin.HitpointsBorder, "#b9504f");
            p(ModMenuSkin.FocusCardFill, "#f8ebc9"); p(ModMenuSkin.HelperCardFill, "#f5e6d3");
        });

        /// <summary>A whole theme from one background and one accent colour. Text colours are corrected until they are readable.</summary>
        internal static HudPalette FromColors(string id, Color background, Color accent) =>
            Build(id, HudThemes.Luminance(background) > 0.18f, background, accent, 5.1f, _ => { });

        private static HudPalette Build(string id, bool light, Color background, Color accent, float ratio, Action<Action<Color, string>> overrides)
        {
            Color ink = light ? Colors.Black : Colors.White;
            var end = light ? Colors.White : Colors.White;
            // Raised surfaces move toward white on both light and dark backgrounds.
            Color Raise(float dark, float bright) => background.Lerp(end, light ? bright : dark);
            Color Edge(float amount) => background.Lerp(ink, amount);
            var roles = new Dictionary<Color, Color>
            {
                [ModMenuSkin.Background] = background,
                [ModMenuSkin.Surface] = Raise(0.055f, 0.55f),
                [ModMenuSkin.HeaderSurface] = Raise(0.10f, 0.25f),
                [ModMenuSkin.Inset] = Raise(0.025f, 0.35f),
                [ModMenuSkin.ControlFill] = Raise(0.08f, 0.80f),
                [ModMenuSkin.ControlHover] = Raise(0.16f, 0.95f),
                [ModMenuSkin.SkillTileFill] = Raise(0.02f, 0.15f),
                [ModMenuSkin.Border] = Edge(light ? 0.17f : 0.25f),
                [ModMenuSkin.OuterBorder] = Edge(light ? 0.42f : 0.36f),
                [ModMenuSkin.ControlBorder] = Edge(light ? 0.23f : 0.23f),
                [ModMenuSkin.ControlHoverBorder] = Edge(light ? 0.48f : 0.50f),
                [ModMenuSkin.SectionDividerBorder] = Edge(0.25f).Lerp(accent, 0.55f),
                [ModMenuSkin.ProgressTrack] = light ? Edge(0.08f) : background.Darkened(0.35f),
                [ModMenuSkin.ProgressTrackBorder] = Edge(0.22f),
                [ModMenuSkin.ScrollTrack] = Raise(0.01f, 0.20f),
                [ModMenuSkin.ScrollGrabber] = Edge(0.34f),
                [ModMenuSkin.ScrollGrabberHighlight] = Edge(0.46f),
                [ModMenuSkin.HitpointsBorder] = ModMenuSkin.HitpointsBorder,
                [ModMenuSkin.HelperSpineBorder] = Edge(0.25f).Lerp(ModMenuSkin.HelperAccent, 0.35f)
            };
            var palette = new HudPalette
            {
                Id = id, IsLight = light, Snow = id == HudThemes.Glacier,
                FrameTint = new Color(Edge(light ? 0.50f : 0.62f), light ? 0.72f : 0.55f),
                Spec = light ? new Color(1, 1, 1, 0.65f) : new Color(1, 1, 1, 0.13f),
                BottomShade = new Color(0, 0, 0, light ? 0.10f : 0.30f),
                SwitchKnob = light ? new Color("#ffffff") : new Color("#f4f4f4"),
                SwitchOn = HudThemes.Readable(accent, light ? Colors.White : Colors.Black, 2.2f).Lerp(Colors.Black, light ? 0 : 0.12f),
                SwitchOff = Edge(light ? 0.34f : 0.26f)
            };
            void Overrides(params Color[] only) =>
                overrides((role, hex) => { if (only.Length == 0 || Array.IndexOf(only, role) >= 0) roles[role] = new Color(hex); });
            Overrides(ModMenuSkin.Surface, ModMenuSkin.Inset, ModMenuSkin.Border);
            var surface = roles[ModMenuSkin.Surface];
            Color Ink(Color wanted, float needed) => HudThemes.Readable(wanted, surface, needed);
            roles[ModMenuSkin.Text] = Ink(ink.Lerp(background, 0.07f), 9f);
            roles[ModMenuSkin.Muted] = Ink(ink.Lerp(background, light ? 0.32f : 0.33f), ratio);
            foreach (var role in new[] { ModMenuSkin.Amber, ModMenuSkin.Teal, ModMenuSkin.Red, ModMenuSkin.FocusAccent,
                ModMenuSkin.FocusButtonAccent, ModMenuSkin.GearAccent, ModMenuSkin.HelperAccent }) roles[role] = Ink(role, ratio);
            roles[ModMenuSkin.ExperienceAccent] = Ink(accent, 2.6f);
            roles[ModMenuSkin.ActiveBtnFill] = surface.Lerp(accent, light ? 0.24f : 0.27f);
            roles[ModMenuSkin.ActiveBtnHoverFill] = surface.Lerp(accent, light ? 0.34f : 0.38f);
            roles[ModMenuSkin.ActiveBtnPressedFill] = surface.Lerp(accent, light ? 0.40f : 0.20f);
            roles[ModMenuSkin.ActiveBtnBorder] = Ink(accent, 2.6f);
            roles[ModMenuSkin.ActiveBtnHoverBorder] = Ink(accent.Lerp(ink, 0.15f), 3f);
            roles[ModMenuSkin.ActiveBtnInk] = HudThemes.Readable(accent.Lerp(ink, 0.45f), roles[ModMenuSkin.ActiveBtnHoverFill], Math.Max(4.6f, ratio - 1));
            roles[ModMenuSkin.FocusCardFill] = surface.Lerp(roles[ModMenuSkin.FocusButtonAccent], light ? 0.07f : 0.08f);
            roles[ModMenuSkin.HelperCardFill] = surface.Lerp(roles[ModMenuSkin.HelperAccent], light ? 0.06f : 0.07f);
            Overrides();
            palette._inkRatio = ratio;
            palette.Fill(roles, light ? 0.55f : 1f);
            palette._extra["TooltipLabel/font_color"] = roles[ModMenuSkin.Text];
            palette._extra["PopupMenu/font_accelerator_color"] = roles[ModMenuSkin.Muted];
            palette._extra["PopupMenu/font_separator_color"] = roles[ModMenuSkin.Muted];
            palette._extra["PopupMenu/font_disabled_color"] = roles[ModMenuSkin.Muted].Lerp(roles[ModMenuSkin.Surface], 0.35f);
            palette._extra["LineEdit/caret_color"] = roles[ModMenuSkin.ActiveBtnBorder];
            palette._extra["LineEdit/selection_color"] = roles[ModMenuSkin.Surface].Lerp(accent, light ? 0.35f : 0.45f);
            palette._extra["LineEdit/font_selected_color"] = roles[ModMenuSkin.Text];
            palette._extra["LineEdit/font_uneditable_color"] = roles[ModMenuSkin.Muted];
            return palette;
        }

        /// <summary>Adds the roles and every shade the HUD derives from them.</summary>
        private void Fill(Dictionary<Color, Color> roles, float tintScale)
        {
            foreach (var pair in roles) _map[pair.Key] = pair.Value;
            _surface = roles[ModMenuSkin.Surface];
            _background = roles[ModMenuSkin.Background];
            Color text = roles[ModMenuSkin.Text];
            // "Darkened" means closer to the surface and "lightened" further from it, also when the surface is light.
            void Quiet(Color role, params float[] steps) { foreach (float step in steps) _map[role.Darkened(step)] = _map[role].Lerp(_surface, step); }
            void Loud(Color role, params float[] steps) { foreach (float step in steps) _map[role.Lightened(step)] = _map[role].Lerp(text, step * 0.8f); }
            Quiet(ModMenuSkin.ActiveBtnBorder, 0.15f);
            Quiet(ModMenuSkin.Border, 0.30f, 0.32f, 0.35f);
            Loud(ModMenuSkin.Border, 0.20f);
            Loud(ModMenuSkin.Surface, 0.07f);
            Loud(ModMenuSkin.Inset, 0.10f);
            Quiet(ModMenuSkin.Muted, 0.17f, 0.30f);
            Quiet(ModMenuSkin.Teal, 0.16f, 0.18f, 0.30f);
            Loud(ModMenuSkin.Teal, 0.12f);
            Loud(ModMenuSkin.Amber, 0.12f);
            Quiet(ModMenuSkin.FocusButtonAccent, 0.32f, 0.38f);
            _map[ModMenuSkin.ProgressTrack.Darkened(0.05f)] = _map[ModMenuSkin.ProgressTrack];
            AddInkTints(tintScale);
        }

        private void AddInkTints(float tintScale)
        {
            Color inset = ModMenuSkin.Inset, border = ModMenuSkin.Border;
            foreach (var ink in new[] { ModMenuSkin.ActiveBtnInk, ModMenuSkin.Teal, ModMenuSkin.Amber, ModMenuSkin.Red, ModMenuSkin.FocusAccent,
                ModMenuSkin.FocusButtonAccent, ModMenuSkin.GearAccent, ModMenuSkin.HelperAccent, ModMenuSkin.Muted, ModMenuSkin.Text })
            {
                foreach (var (from, to) in new[] { (0.14f, 0.18f), (0.16f, 0.20f), (0.22f, 0.27f), (0.24f, 0.30f), (0.28f, 0.34f), (0.30f, 0.36f) })
                    // The ink is written on this tint, so the tint gives way until the ink is readable on it.
                    _map[inset.Lerp(ink, from)] = HudThemes.Readable(_map[inset].Lerp(_map[ink], to * tintScale), _map[ink], _inkRatio);
                foreach (var (from, to) in new[] { (0.45f, 0.48f), (0.56f, 0.58f), (0.72f, 0.76f), (0.80f, 0.84f), (0.88f, 0.90f) })
                    _map[border.Lerp(ink, from)] = _map[border].Lerp(_map[ink], to);
            }
        }

        /// <summary>The original winter theme, value for value.</summary>
        internal static HudPalette Glacier()
        {
            var palette = new HudPalette
            {
                Id = HudThemes.Glacier, Snow = true,
                FrameTint = new Color(new Color("#9fd2f0"), 0.58f),
                Spec = new Color(0.76f, 0.94f, 1.00f, 0.24f),
                BottomShade = new Color(0.02f, 0.05f, 0.09f, 0.30f),
                SwitchKnob = new Color("#f1faff"), SwitchOn = new Color("#4a9ec0"), SwitchOff = new Color("#2f4a62")
            };
            foreach (var pair in WinterPalette.GlacierColors) palette._map[pair.Key] = pair.Value;
            palette._surface = palette._map[ModMenuSkin.Surface];
            palette._background = palette._map[ModMenuSkin.Background];
            return palette;
        }
    }
}
