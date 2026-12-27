#nullable enable
using System;
using GamesByMalcs.Melvor2.Settings;
using Godot;
using Melvor2MultiSkill;

namespace Melvor2MultiSkillMod.Automation
{
    internal enum GraphicsPreset { Performance, Balanced, Quality, Custom }

    /// <summary>
    /// The choices behind Settings > Graphics. Mod options live in <see cref="AutomationSettings"/>; the game's own display
    /// options are read from and written to the game's settings, so both menus always show the same values.
    /// </summary>
    internal static class GraphicsOptions
    {
        internal const int TickMs = 250, DefaultRefreshMs = 750;
        internal static readonly int[] RefreshChoices = { 500, 750, 1500, 3000 };
        internal static readonly int[] SnowChoices = { 0, 35, 70, 100 };
        // The game simulates at most 8 steps of 1/60 s per frame, so at 15 FPS or more no game time is lost.
        internal static readonly int[] BackgroundCaps = { 0, 30, 20, 15 };
        internal static readonly int[] FrameLimits = { 30, 60, 90, 120, 144, 165, 240, 0 };

        private readonly record struct Look(bool Reduced, bool Smooth, bool Hover, bool Frost, bool Lights, int Snow, int RefreshMs, int BackgroundFps);
        private static readonly Look[] Presets =
        {
            new(true, false, false, false, false, 0, 1500, 15),
            new(false, true, true, true, true, 35, 750, 30),
            new(false, true, true, true, true, 100, 750, 0)
        };

        internal static int Nearest(int[] choices, int value)
        {
            int best = choices[0];
            foreach (int choice in choices)
                if (Math.Abs((long)choice - value) < Math.Abs((long)best - value)) best = choice;
            return best;
        }

        internal static void Normalize(AutomationSettings s)
        {
            s.HudTheme = HudThemes.Normalize(s.HudTheme);
            s.HudFont = HudFonts.Normalize(s.HudFont);
            s.CustomThemeBackground = HudThemes.NormalizeHex(s.CustomThemeBackground, HudThemes.DefaultCustomBackground);
            s.CustomThemeAccent = HudThemes.NormalizeHex(s.CustomThemeAccent, HudThemes.DefaultCustomAccent);
            s.SnowDensity = Nearest(SnowChoices, s.SnowDensity);
            s.MenuRefreshMs = Nearest(RefreshChoices, s.MenuRefreshMs);
            s.BackgroundFpsCap = Nearest(BackgroundCaps, s.BackgroundFpsCap);
        }

        internal static GraphicsPreset Detect(AutomationSettings s)
        {
            var now = new Look(s.ReducedMotion, s.SmoothProgressBars, s.HoverEffects, s.FrostEdges, s.HolidayLights, s.SnowDensity, s.MenuRefreshMs, s.BackgroundFpsCap);
            int index = Array.IndexOf(Presets, now);
            return index < 0 ? GraphicsPreset.Custom : (GraphicsPreset)index;
        }

        internal static void Apply(AutomationSettings s, GraphicsPreset preset)
        {
            if (preset is < GraphicsPreset.Performance or > GraphicsPreset.Quality) return;
            var look = Presets[(int)preset];
            s.ReducedMotion = look.Reduced; s.SmoothProgressBars = look.Smooth; s.HoverEffects = look.Hover; s.FrostEdges = look.Frost; s.HolidayLights = look.Lights;
            s.SnowDensity = look.Snow; s.MenuRefreshMs = look.RefreshMs; s.BackgroundFpsCap = look.BackgroundFps;
        }

        /// <summary>Menu refreshes happen every this many 250 ms automation passes.</summary>
        internal static int RefreshPasses(AutomationSettings s) => Math.Max(1, s.MenuRefreshMs / TickMs);

        /// <summary>The game's own display settings, or null before the game has loaded them.</summary>
        internal static DisplaySettings? GameDisplay()
        {
            try { return LocalSettingsManager.SettingsLoaded ? LocalSettingsManager.Device?.Display : null; }
            catch (Exception ex)
            {
                if (!_displayFailed) { _displayFailed = true; ModLogger.Warn($"The game's display settings could not be read: {ex.Message}"); }
                return null;
            }
        }
        private static bool _displayFailed;
    }

    /// <summary>
    /// Lowers the frame limit while the game window is in the background and puts the game's own limit back as soon as it
    /// is focused again. The game's saved setting is never changed.
    /// </summary>
    internal static class BackgroundFrameLimit
    {
        private static Window? _window;
        private static int _applied;

        internal static bool Active => _applied > 0;

        internal static void Attach(Window? window)
        {
            if (ReferenceEquals(_window, window)) return;
            Detach();
            _window = window;
            if (_window == null) return;
            _window.FocusEntered += OnFocused;
            _window.FocusExited += OnUnfocused;
        }

        internal static void Detach()
        {
            Restore();
            if (_window != null && GodotObject.IsInstanceValid(_window))
            {
                _window.FocusEntered -= OnFocused;
                _window.FocusExited -= OnUnfocused;
            }
            _window = null;
        }

        private static void OnFocused() => Restore();
        // A dropdown of the game also takes the focus: look again once the new window has it.
        private static void OnUnfocused() => Callable.From(Sync).CallDeferred();

        /// <summary>Called on every automation pass too, in case a focus signal is missed.</summary>
        internal static void Sync() =>
            Sync(_window == null || !GodotObject.IsInstanceValid(_window) || _window.HasFocus() || AnyWindowFocused());

        private static bool AnyWindowFocused()
        {
            foreach (int id in DisplayServer.GetWindowList())
                if (DisplayServer.WindowIsFocused(id)) return true;
            return false;
        }

        internal static void Sync(bool focused)
        {
            int cap = AutomationConfigStore.Settings.BackgroundFpsCap;
            if (focused || cap <= 0) { Restore(); return; }
            int own = OwnLimit();
            int wanted = own > 0 ? Math.Min(own, cap) : cap;
            if (_applied == wanted && Engine.MaxFps == wanted) return;
            _applied = wanted;
            Engine.MaxFps = wanted;
        }

        private static int _ownBefore;
        private static int OwnLimit()
        {
            if (_applied == 0) _ownBefore = Engine.MaxFps;
            return GraphicsOptions.GameDisplay()?.MaxFPS ?? _ownBefore;
        }

        private static void Restore()
        {
            if (_applied == 0) return;
            // Only undo our own limit; if something else changed it meanwhile, that newer value stays.
            if (Engine.MaxFps == _applied) Engine.MaxFps = GraphicsOptions.GameDisplay()?.MaxFPS ?? _ownBefore;
            _applied = 0;
        }
    }
}
