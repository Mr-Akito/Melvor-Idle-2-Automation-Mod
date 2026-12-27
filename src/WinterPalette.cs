#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// A single palette for mod-owned Godot resources. Record the original paint, not the
    /// already recolored paint, so toggles and dynamic updates are exactly reversible.
    /// Instance ids do not retain freed native resources or UI nodes.
    /// </summary>
    internal static class WinterPalette
    {
        private sealed record BoxPaint(Color Background, Color Border, bool Blend);
        private sealed class TrackedRef<T> where T : GodotObject
        {
            internal readonly WeakReference<T> Weak;
            internal T? Strong;
            internal bool WasAttached;
            internal bool Grace;

            internal TrackedRef(T obj)
            {
                Weak = new WeakReference<T>(obj);
                Strong = obj;
                Grace = true;
            }

            internal void Touch(T obj)
            {
                Strong = obj;
                Grace = true;
            }

            internal T? ResolveLive()
            {
                T? obj = Strong;
                if (obj == null && !Weak.TryGetTarget(out obj)) return null;
                return GodotObject.IsInstanceValid(obj) ? obj : null;
            }

            internal bool SweepKeep(bool isRefCounted, bool dropUnattachedStrong)
            {
                T? obj = ResolveLive();
                if (obj == null)
                {
                    Strong = null;
                    return false;
                }
                if (!isRefCounted)
                {
                    Strong = obj;
                    return true;
                }
                if (((RefCounted)(GodotObject)obj).GetReferenceCount() >= 2)
                {
                    WasAttached = true;
                    Grace = false;
                    Strong = obj;
                    return true;
                }
                if (WasAttached)
                {
                    // Previously owned by a live Control/Theme that has since released it.
                    Strong = null;
                    return false;
                }
                if (Grace && !dropUnattachedStrong)
                {
                    Grace = false;
                    Strong = obj;
                    return true;
                }
                // Release strong ref when unattached across a deferred sweep so unused resources can GC naturally.
                if (dropUnattachedStrong) Strong = null;
                return true;
            }
        }
        private readonly record struct LocalKey(ulong Id, string Name);
        private readonly record struct ThemeKey(ulong Id, string Name, string Type);

        private static readonly Dictionary<ulong, BoxPaint> Boxes = new();
        private static readonly Dictionary<ulong, TrackedRef<StyleBoxFlat>> BoxRefs = new();
        private static readonly Dictionary<ulong, Control> Controls = new();
        private static readonly Dictionary<ulong, TrackedRef<Theme>> Themes = new();
        private static readonly Dictionary<LocalKey, Color> LocalColors = new();
        private static readonly Dictionary<ThemeKey, Color> ThemeColors = new();
        private static readonly Dictionary<ThemeKey, StyleBoxFlat> ExtraStyles = new();
        private static readonly Dictionary<ThemeKey, Color> ExtraColors = new();
        private static readonly Dictionary<ThemeKey, Texture2D> ExtraIcons = new();
        private static readonly List<ulong> _applyBoxIds = new();
        private static readonly List<BoxPaint> _applyBoxPaints = new();
        private static readonly List<(LocalKey Key, Color Original)> _applyLocalPairs = new();
        private static readonly List<(ThemeKey Key, Color Original)> _applyThemeColorPairs = new();
        private static readonly List<(ThemeKey Key, StyleBoxFlat Box)> _applyExtraStylePairs = new();
        private static readonly List<(ThemeKey Key, Color Color)> _applyExtraColorPairs = new();
        private static readonly List<(ThemeKey Key, Texture2D Icon)> _applyExtraIconPairs = new();
        private static readonly HashSet<ulong> _applyThemeIds = new();
        private static readonly List<Theme> _applyThemes = new();
        private static readonly List<ulong> _sweepIds = new();
        private static readonly List<LocalKey> _sweepLocal = new();
        private static readonly List<ThemeKey> _sweepThemes = new();
        private static int _registrations;
        private static bool _sweepScheduled;
        private static float _target;
        private static float _progress;
        private static HudPalette? _palette;
        /// <summary>0 while the default Melvor Dark colours show, 1 while any other theme does.</summary>
        internal static float Amount { get; private set; }
        internal static bool WinterIcons { get; private set; }
        /// <summary>The active theme's colours, or null for Melvor Dark.</summary>
        internal static HudPalette? Palette => WinterIcons ? _palette : null;
        internal static bool Transitioning => _progress != _target;
        internal static int TrackedPaints => Boxes.Count + LocalColors.Count + ThemeColors.Count;

        private static Dictionary<Color, Color>? _colors;
        internal static IReadOnlyDictionary<Color, Color> GlacierColors => _colors ??= CreateMap();
        private static HudPalette? _glacier;

        private static Dictionary<Color, Color> CreateMap()
        {
            // Cold, opaque Glacier Slate layers with crisp frosted edges matching every Melvor Dark surface.
            var map = new Dictionary<Color, Color>();
            void Put(Color normal, string winter) => map[normal] = new Color(winter);
            Put(Melvor2MultiSkill.ModMenuSkin.Background, "#0f1c2c");
            Put(Melvor2MultiSkill.ModMenuSkin.Surface, "#182c40");
            Put(Melvor2MultiSkill.ModMenuSkin.HeaderSurface, "#213950");
            Put(Melvor2MultiSkill.ModMenuSkin.Inset, "#132334");
            Put(Melvor2MultiSkill.ModMenuSkin.ControlFill, "#1b3146");
            Put(Melvor2MultiSkill.ModMenuSkin.ControlHover, "#27435e");
            Put(Melvor2MultiSkill.ModMenuSkin.Border, "#527796");
            Put(Melvor2MultiSkill.ModMenuSkin.OuterBorder, "#6992b4");
            Put(Melvor2MultiSkill.ModMenuSkin.ControlBorder, "#4c6f8e");
            Put(Melvor2MultiSkill.ModMenuSkin.ControlHoverBorder, "#89b5d6");
            Put(Melvor2MultiSkill.ModMenuSkin.SectionDividerBorder, "#6794b8");
            Put(Melvor2MultiSkill.ModMenuSkin.Text, "#eff8ff");
            Put(Melvor2MultiSkill.ModMenuSkin.Muted, "#b1cce1");
            Put(Melvor2MultiSkill.ModMenuSkin.Amber, "#ffdd9d");
            Put(Melvor2MultiSkill.ModMenuSkin.Teal, "#9ce8dc");
            Put(Melvor2MultiSkill.ModMenuSkin.ActiveBtnFill, "#19445c");
            Put(Melvor2MultiSkill.ModMenuSkin.ActiveBtnBorder, "#5bb2cb");
            Put(Melvor2MultiSkill.ModMenuSkin.ActiveBtnHoverFill, "#225874");
            Put(Melvor2MultiSkill.ModMenuSkin.ActiveBtnHoverBorder, "#7fd4ec");
            Put(Melvor2MultiSkill.ModMenuSkin.ActiveBtnPressedFill, "#15384d");
            Put(Melvor2MultiSkill.ModMenuSkin.ActiveBtnInk, "#c8f4ff");
            Put(Melvor2MultiSkill.ModMenuSkin.Red, "#ffb8c4");
            Put(Melvor2MultiSkill.ModMenuSkin.FocusAccent, "#d0caff");
            Put(Melvor2MultiSkill.ModMenuSkin.FocusButtonAccent, "#c0cfff");
            Put(Melvor2MultiSkill.ModMenuSkin.HitpointsBorder, "#c17691");
            Put(Melvor2MultiSkill.ModMenuSkin.GearAccent, "#a9dcff");
            Put(Melvor2MultiSkill.ModMenuSkin.HelperAccent, "#92d8ce");
            Put(Melvor2MultiSkill.ModMenuSkin.ProgressTrack, "#0d1826");
            Put(Melvor2MultiSkill.ModMenuSkin.ProgressTrackBorder, "#476c8c");
            Put(Melvor2MultiSkill.ModMenuSkin.ExperienceAccent, "#82caf6");
            Put(Melvor2MultiSkill.ModMenuSkin.ScrollTrack, "#112233");
            Put(Melvor2MultiSkill.ModMenuSkin.ScrollGrabber, "#799eb8");
            Put(Melvor2MultiSkill.ModMenuSkin.ScrollGrabberHighlight, "#92bed8");
            Put(Melvor2MultiSkill.ModMenuSkin.SkillTileFill, "#15293d");
            Put(Melvor2MultiSkill.ModMenuSkin.HelperSpineBorder, "#6ea6aa");
            Put(Melvor2MultiSkill.ModMenuSkin.FocusCardFill, "#294462");
            Put(Melvor2MultiSkill.ModMenuSkin.HelperCardFill, "#224052");
            Put(Melvor2MultiSkill.ModMenuSkin.ActiveBtnBorder.Darkened(0.15f), "#4994ad");
            Put(Melvor2MultiSkill.ModMenuSkin.Border.Darkened(0.32f), "#3a556c");
            Put(Melvor2MultiSkill.ModMenuSkin.Border.Darkened(0.30f), "#3b566d");
            Put(Melvor2MultiSkill.ModMenuSkin.Border.Darkened(0.35f), "#395268");
            Put(Melvor2MultiSkill.ModMenuSkin.Border.Lightened(0.20f), "#84abca");
            Put(Melvor2MultiSkill.ModMenuSkin.Surface.Lightened(0.07f), "#254059");
            Put(Melvor2MultiSkill.ModMenuSkin.Inset.Lightened(0.1f), "#1d354c");
            Put(Melvor2MultiSkill.ModMenuSkin.Muted.Darkened(0.17f), "#819eb5");
            Put(Melvor2MultiSkill.ModMenuSkin.Muted.Darkened(0.30f), "#9cc0da");
            Put(Melvor2MultiSkill.ModMenuSkin.Teal.Darkened(0.16f), "#71bfd7");
            Put(Melvor2MultiSkill.ModMenuSkin.Teal.Darkened(0.18f), "#82c9da");
            Put(Melvor2MultiSkill.ModMenuSkin.Teal.Darkened(0.30f), "#508da9");
            Put(Melvor2MultiSkill.ModMenuSkin.Teal.Lightened(0.12f), "#baf2e8");
            Put(Melvor2MultiSkill.ModMenuSkin.Amber.Lightened(0.12f), "#ffe6b5");
            Put(Melvor2MultiSkill.ModMenuSkin.FocusButtonAccent.Darkened(0.32f), "#959ddf");
            Put(Melvor2MultiSkill.ModMenuSkin.FocusButtonAccent.Darkened(0.38f), "#939bdb");
            var inset = Melvor2MultiSkill.ModMenuSkin.Inset;
            var border = Melvor2MultiSkill.ModMenuSkin.Border;
            foreach (var ink in new[] { Melvor2MultiSkill.ModMenuSkin.ActiveBtnInk, Melvor2MultiSkill.ModMenuSkin.Teal,
                Melvor2MultiSkill.ModMenuSkin.Amber, Melvor2MultiSkill.ModMenuSkin.Red, Melvor2MultiSkill.ModMenuSkin.FocusAccent,
                Melvor2MultiSkill.ModMenuSkin.FocusButtonAccent, Melvor2MultiSkill.ModMenuSkin.GearAccent,
                Melvor2MultiSkill.ModMenuSkin.HelperAccent, Melvor2MultiSkill.ModMenuSkin.Muted, Melvor2MultiSkill.ModMenuSkin.Text })
            {
                map[inset.Lerp(ink, 0.16f)] = map[inset].Lerp(map[ink], 0.20f);
                map[border.Lerp(ink, 0.56f)] = map[border].Lerp(map[ink], 0.58f);
                map[inset.Lerp(ink, 0.24f)] = map[inset].Lerp(map[ink], 0.30f);
                map[border.Lerp(ink, 0.72f)] = map[border].Lerp(map[ink], 0.76f);
                map[inset.Lerp(ink, 0.28f)] = map[inset].Lerp(map[ink], 0.34f);
                map[border.Lerp(ink, 0.80f)] = map[border].Lerp(map[ink], 0.84f);
                map[inset.Lerp(ink, 0.30f)] = map[inset].Lerp(map[ink], 0.36f);
                map[border.Lerp(ink, 0.88f)] = map[border].Lerp(map[ink], 0.90f);
            }
            map[inset.Lerp(Melvor2MultiSkill.ModMenuSkin.Amber, 0.22f)] = new Color("#26435e");
            map[inset.Lerp(Melvor2MultiSkill.ModMenuSkin.Teal, 0.14f)] = new Color("#224258");
            map[border.Lerp(Melvor2MultiSkill.ModMenuSkin.Teal, 0.45f)] = new Color("#729db7");
            map[inset.Lerp(Melvor2MultiSkill.ModMenuSkin.Teal, 0.24f)] = new Color("#2d546d");
            map[Melvor2MultiSkill.ModMenuSkin.ProgressTrack.Darkened(0.05f)] = new Color("#0c1623");
            return map;
        }

        internal static Color WinterColor(Color normal)
        {
            // The Glacier Winter colour of a role, whichever theme is active.
            return (_glacier ??= HudPalette.Glacier()).Map(normal);
        }

        internal static Color Paint(Color normal) => Amount <= 0 || _palette == null ? normal : _palette.Map(normal);
        internal static Color IconPaint(Color normal) => WinterIcons && _palette != null ? _palette.Map(normal) : normal;

        private static StyleBoxFlat? ResolveBox(ulong id) =>
            BoxRefs.TryGetValue(id, out var tr) ? tr.ResolveLive() : null;

        private static Theme? ResolveTheme(ulong id) =>
            Themes.TryGetValue(id, out var tr) ? tr.ResolveLive() : null;

        private static void TrackTheme(Theme theme)
        {
            ulong id = theme.GetInstanceId();
            if (Themes.TryGetValue(id, out var tr)) tr.Touch(theme);
            else Themes[id] = new TrackedRef<Theme>(theme);
        }

        internal static StyleBoxFlat RegisterBox(StyleBoxFlat box, Color bg, Color border)
        {
            ulong id = box.GetInstanceId();
            Boxes[id] = new BoxPaint(bg, border, box.BorderBlend);
            if (BoxRefs.TryGetValue(id, out var tr)) tr.Touch(box);
            else BoxRefs[id] = new TrackedRef<StyleBoxFlat>(box);
            ApplyBox(box, Boxes[id]);
            SweepOccasionally();
            return box;
        }

        internal static void SetBoxColors(StyleBoxFlat box, Color bg, Color border)
        {
            ulong id = box.GetInstanceId();
            if (!Boxes.TryGetValue(id, out var current))
            {
                RegisterBox(box, bg, border);
                return;
            }
            if (BoxRefs.TryGetValue(id, out var tr)) tr.Touch(box);
            else BoxRefs[id] = new TrackedRef<StyleBoxFlat>(box);
            if (current.Background == bg && current.Border == border) return;
            Boxes[id] = current with { Background = bg, Border = border };
            ApplyBox(box, Boxes[id]);
        }

        internal static bool MatchesBorder(StyleBoxFlat? box, Color original) =>
            box != null && (Boxes.TryGetValue(box.GetInstanceId(), out var paint)
                ? paint.Border == original : box.BorderColor == Paint(original));

        internal static bool MatchesPaint(StyleBoxFlat? box, Color originalBg, Color originalBorder) =>
            box != null && (Boxes.TryGetValue(box.GetInstanceId(), out var paint)
                ? paint.Background == originalBg && paint.Border == originalBorder
                : box.BgColor == Paint(originalBg) && box.BorderColor == Paint(originalBorder));

        internal static void SetColor(Control control, string name, Color original)
        {
            ulong id = control.GetInstanceId();
            Controls[id] = control;
            var key = new LocalKey(id, name);
            if (!LocalColors.TryGetValue(key, out var old) || old != original)
            {
                LocalColors[key] = original;
                SweepOccasionally();
            }
            Color value = Paint(original);
            if (!control.HasThemeColorOverride(name) || control.GetThemeColor(name) != value)
                control.AddThemeColorOverride(name, value);
        }

        internal static void SetThemeColor(Theme theme, string name, string type, Color original)
        {
            TrackTheme(theme);
            ThemeColors[new ThemeKey(theme.GetInstanceId(), name, type)] = original;
            theme.SetColor(name, type, Paint(original));
            SweepOccasionally();
        }

        // Additional winter-only types preserve existing theme/fallback content margins so sizes never shift.
        internal static void AddWinterStyle(Theme theme, string name, string type, StyleBoxFlat box)
        {
            TrackTheme(theme);
            StyleBox? normal = theme.HasStylebox(name, type)
                ? theme.GetStylebox(name, type)
                : ThemeDB.GetDefaultTheme() is { } fallback && fallback.HasStylebox(name, type)
                    ? fallback.GetStylebox(name, type)
                    : null;
            if (normal != null)
            {
                foreach (Side side in new[] { Side.Left, Side.Top, Side.Right, Side.Bottom })
                    box.SetContentMargin(side, normal.GetMargin(side));
            }
            ExtraStyles[new ThemeKey(theme.GetInstanceId(), name, type)] = box;
            if (Amount > 0) theme.SetStylebox(name, type, box);
        }

        internal static void AddWinterColor(Theme theme, string name, string type, Color winter)
        {
            TrackTheme(theme);
            ExtraColors[new ThemeKey(theme.GetInstanceId(), name, type)] = winter;
            if (Amount > 0) theme.SetColor(name, type, ExtraColor(name, type, winter));
        }

        private static Color ExtraColor(string name, string type, Color winter) => _palette?.Extra(type + "/" + name, winter) ?? winter;

        internal static void AddWinterIcon(Theme theme, string name, string type, Texture2D icon)
        {
            TrackTheme(theme);
            string? sibling = type == "CheckButton" && name.StartsWith("checked", StringComparison.Ordinal) ? "checked"
                : type == "CheckButton" && name.StartsWith("unchecked", StringComparison.Ordinal) ? "unchecked"
                : null;
            Texture2D? normal = theme.HasIcon(name, type) ? theme.GetIcon(name, type)
                : sibling != null && theme.HasIcon(sibling, type) ? theme.GetIcon(sibling, type)
                : ThemeDB.GetDefaultTheme() is { } fallback && fallback.HasIcon(name, type) ? fallback.GetIcon(name, type)
                : null;
            if (normal != null)
            {
                if (normal.GetSize() != icon.GetSize())
                {
                    int w = Math.Max(1, normal.GetWidth()), h = Math.Max(1, normal.GetHeight());
                    icon = Melvor2MultiSkill.HudIcons.AtSize(icon, w, h) ?? icon;
                }
            }
            ExtraIcons[new ThemeKey(theme.GetInstanceId(), name, type)] = icon;
            if (Amount > 0) theme.SetIcon(name, type, icon);
        }

        internal static void SetTarget(HudPalette? palette, bool immediate)
        {
            bool enabled = palette != null;
            float target = enabled ? 1 : 0;
            bool repaint = enabled && _palette != null && !ReferenceEquals(_palette, palette) && Amount > 0;
            if (_target == target && !repaint && (!immediate || !Transitioning)) return;
            _target = target;
            // Keep the old palette when returning to Melvor Dark: nothing reads it at Amount 0.
            bool icons = WinterIcons != enabled || enabled && !ReferenceEquals(_palette, palette);
            if (enabled) _palette = palette;
            if (icons)
            {
                WinterIcons = enabled;
                Melvor2MultiSkill.HudIcons.RefreshPalette();
            }
            if (repaint)
            {
                // From one coloured theme to another: every recorded paint is applied again at once.
                _progress = _target;
                Apply(_target, force: true);
                Sweep();
                return;
            }
            if (immediate)
            {
                _progress = _target;
                Apply(_target);
            }
            Sweep();
        }

        internal static void Advance(float delta)
        {
            if (!Transitioning) return;
            _progress = Mathf.MoveToward(_progress, _target, delta / 0.40f);
            // Apply the complete paint once on the first animation frame; frost and snow
            // continue their 400ms fade independently. Avoid ten global layout invalidations.
            Apply(_target);
        }

        private static void Apply(float amount, bool force = false)
        {
            if (Amount == amount && !force) return;
            bool wasWinter = Amount > 0;
            Amount = amount;
            // A Theme owns styles and notifies every descendant when any style/color changes.
            // Block its changed signal across the entire transaction, then notify once.
            _applyThemeIds.Clear();
            _applyThemes.Clear();
            void CollectThemeId(ulong id)
            {
                if (_applyThemeIds.Add(id) && ResolveTheme(id) is { } t && !t.IsBlockingSignals())
                    _applyThemes.Add(t);
            }
            foreach (var key in ThemeColors.Keys) CollectThemeId(key.Id);
            foreach (var key in ExtraStyles.Keys) CollectThemeId(key.Id);
            foreach (var key in ExtraColors.Keys) CollectThemeId(key.Id);
            foreach (var key in ExtraIcons.Keys) CollectThemeId(key.Id);
            for (int i = 0; i < _applyThemes.Count; i++) _applyThemes[i].SetBlockSignals(true);
            try
            {
                // Paint-only style edits have no geometry changes and need redraw, not a theme-
                // changed notification for each individual style.
                _applyBoxIds.Clear(); _applyBoxPaints.Clear();
                foreach (var pair in Boxes) { _applyBoxIds.Add(pair.Key); _applyBoxPaints.Add(pair.Value); }
                for (int i = 0; i < _applyBoxIds.Count; i++)
                    if (ResolveBox(_applyBoxIds[i]) is { } box)
                        ApplyBox(box, _applyBoxPaints[i], notify: false);

                _applyLocalPairs.Clear();
                foreach (var pair in LocalColors) _applyLocalPairs.Add((pair.Key, pair.Value));
                _applyLocalPairs.Sort((a, b) => a.Key.Id.CompareTo(b.Key.Id));
                int idx = 0;
                while (idx < _applyLocalPairs.Count)
                {
                    ulong ctrlId = _applyLocalPairs[idx].Key.Id;
                    Control? c = Controls.TryGetValue(ctrlId, out var rawCtrl)
                        && GodotObject.IsInstanceValid(rawCtrl) && !rawCtrl.IsQueuedForDeletion()
                        ? rawCtrl : null;
                    if (c != null) c.BeginBulkThemeOverride();
                    try
                    {
                        while (idx < _applyLocalPairs.Count && _applyLocalPairs[idx].Key.Id == ctrlId)
                        {
                            if (c != null)
                            {
                                var color = Paint(_applyLocalPairs[idx].Original);
                                if (c.GetThemeColor(_applyLocalPairs[idx].Key.Name) != color)
                                    c.AddThemeColorOverride(_applyLocalPairs[idx].Key.Name, color);
                            }
                            idx++;
                        }
                    }
                    finally { if (c != null && GodotObject.IsInstanceValid(c)) c.EndBulkThemeOverride(); }
                }

                _applyThemeColorPairs.Clear();
                foreach (var pair in ThemeColors) _applyThemeColorPairs.Add((pair.Key, pair.Value));
                for (int i = 0; i < _applyThemeColorPairs.Count; i++)
                    if (ResolveTheme(_applyThemeColorPairs[i].Key.Id) is { } theme)
                        theme.SetColor(_applyThemeColorPairs[i].Key.Name, _applyThemeColorPairs[i].Key.Type,
                            Paint(_applyThemeColorPairs[i].Original));

                if (force || wasWinter != (amount > 0))
                {
                    _applyExtraStylePairs.Clear();
                    foreach (var pair in ExtraStyles) _applyExtraStylePairs.Add((pair.Key, pair.Value));
                    for (int i = 0; i < _applyExtraStylePairs.Count; i++)
                        if (ResolveTheme(_applyExtraStylePairs[i].Key.Id) is { } theme)
                        {
                            if (amount > 0) theme.SetStylebox(_applyExtraStylePairs[i].Key.Name, _applyExtraStylePairs[i].Key.Type, _applyExtraStylePairs[i].Box);
                            else theme.ClearStylebox(_applyExtraStylePairs[i].Key.Name, _applyExtraStylePairs[i].Key.Type);
                        }

                    _applyExtraColorPairs.Clear();
                    foreach (var pair in ExtraColors) _applyExtraColorPairs.Add((pair.Key, pair.Value));
                    for (int i = 0; i < _applyExtraColorPairs.Count; i++)
                        if (ResolveTheme(_applyExtraColorPairs[i].Key.Id) is { } theme)
                        {
                            if (amount > 0) theme.SetColor(_applyExtraColorPairs[i].Key.Name, _applyExtraColorPairs[i].Key.Type,
                                ExtraColor(_applyExtraColorPairs[i].Key.Name, _applyExtraColorPairs[i].Key.Type, _applyExtraColorPairs[i].Color));
                            else theme.ClearColor(_applyExtraColorPairs[i].Key.Name, _applyExtraColorPairs[i].Key.Type);
                        }

                    _applyExtraIconPairs.Clear();
                    foreach (var pair in ExtraIcons) _applyExtraIconPairs.Add((pair.Key, pair.Value));
                    for (int i = 0; i < _applyExtraIconPairs.Count; i++)
                        if (ResolveTheme(_applyExtraIconPairs[i].Key.Id) is { } theme)
                        {
                            if (amount > 0) theme.SetIcon(_applyExtraIconPairs[i].Key.Name, _applyExtraIconPairs[i].Key.Type, _applyExtraIconPairs[i].Icon);
                            else theme.ClearIcon(_applyExtraIconPairs[i].Key.Name, _applyExtraIconPairs[i].Key.Type);
                        }
                }
            }
            finally
            {
                for (int i = 0; i < _applyThemes.Count; i++)
                {
                    if (!GodotObject.IsInstanceValid(_applyThemes[i])) continue;
                    _applyThemes[i].SetBlockSignals(false);
                    _applyThemes[i].EmitChanged();
                }
                _applyThemes.Clear();
                _applyThemeIds.Clear();
            }
            WinterTheme.RedrawPaintedSurfaces();
        }

        private static void ApplyBox(StyleBoxFlat box, BoxPaint paint, bool notify = true)
        {
            bool bar = Amount > 0 && _palette?.IsLight == true && paint.Background == paint.Border && paint.Background.A > 0;
            Color bg = bar ? _palette!.MapBar(paint.Background) : Paint(paint.Background), border = bar ? bg : Paint(paint.Border);
            // Keep content margins, width and corner geometry exactly the same.
            bool blend = Amount > 0 && _palette?.Snow == true && paint.Background.A > 0 && paint.Background != paint.Border || paint.Blend;
            if (box.BgColor == bg && box.BorderColor == border && box.BorderBlend == blend) return;
            bool blocked = box.IsBlockingSignals();
            if (!blocked) box.SetBlockSignals(true);
            try
            {
                if (box.BgColor != bg) box.BgColor = bg;
                if (box.BorderColor != border) box.BorderColor = border;
                if (box.BorderBlend != blend) box.BorderBlend = blend;
            }
            finally { if (!blocked) box.SetBlockSignals(false); }
            if (!blocked && notify) box.EmitChanged();
        }

        private static void SweepOccasionally()
        {
            // A single menu rebuild registers thousands of paints. Coalesce the costly full
            // native-instance sweep into one deferred pass after queued UI frees, rather than
            // scanning the entire palette again for every 192 new registrations.
            if (++_registrations < 192 || _sweepScheduled) return;
            _sweepScheduled = true;
            Callable.From(DeferredSweep).CallDeferred();
        }

        private static void DeferredSweep()
        {
            _sweepScheduled = false;
            _registrations = 0;
            Sweep(dropUnattachedStrong: true);
        }

        private static void Sweep(bool dropUnattachedStrong = false)
        {
            _sweepIds.Clear();
            foreach (var pair in BoxRefs)
                if (!pair.Value.SweepKeep(isRefCounted: true, dropUnattachedStrong: dropUnattachedStrong))
                    _sweepIds.Add(pair.Key);
            foreach (var id in Boxes.Keys)
                if (!BoxRefs.ContainsKey(id))
                    _sweepIds.Add(id);
            for (int i = 0; i < _sweepIds.Count; i++)
            {
                Boxes.Remove(_sweepIds[i]);
                BoxRefs.Remove(_sweepIds[i]);
            }

            _sweepIds.Clear();
            foreach (var pair in Controls)
                if (!GodotObject.IsInstanceValid(pair.Value))
                    _sweepIds.Add(pair.Key);
            for (int i = 0; i < _sweepIds.Count; i++) Controls.Remove(_sweepIds[i]);
            _sweepLocal.Clear();
            foreach (var key in LocalColors.Keys)
                if (!Controls.ContainsKey(key.Id))
                    _sweepLocal.Add(key);
            for (int i = 0; i < _sweepLocal.Count; i++) LocalColors.Remove(_sweepLocal[i]);

            _sweepIds.Clear();
            foreach (var pair in Themes)
                if (!pair.Value.SweepKeep(isRefCounted: true, dropUnattachedStrong: dropUnattachedStrong))
                    _sweepIds.Add(pair.Key);
            for (int i = 0; i < _sweepIds.Count; i++) Themes.Remove(_sweepIds[i]);

            _sweepThemes.Clear();
            foreach (var key in ThemeColors.Keys) if (!Themes.ContainsKey(key.Id)) _sweepThemes.Add(key);
            for (int i = 0; i < _sweepThemes.Count; i++) ThemeColors.Remove(_sweepThemes[i]);
            _sweepThemes.Clear();
            foreach (var key in ExtraStyles.Keys) if (!Themes.ContainsKey(key.Id)) _sweepThemes.Add(key);
            for (int i = 0; i < _sweepThemes.Count; i++) ExtraStyles.Remove(_sweepThemes[i]);
            _sweepThemes.Clear();
            foreach (var key in ExtraColors.Keys) if (!Themes.ContainsKey(key.Id)) _sweepThemes.Add(key);
            for (int i = 0; i < _sweepThemes.Count; i++) ExtraColors.Remove(_sweepThemes[i]);
            _sweepThemes.Clear();
            foreach (var key in ExtraIcons.Keys) if (!Themes.ContainsKey(key.Id)) _sweepThemes.Add(key);
            for (int i = 0; i < _sweepThemes.Count; i++) ExtraIcons.Remove(_sweepThemes[i]);
            _sweepIds.Clear();
            _sweepLocal.Clear();
            _sweepThemes.Clear();
        }
    }
}