#nullable enable
using System;
using System.Globalization;
using GamesByMalcs.Melvor2.Components.Experience;
using Godot;
using Melvor2MultiSkillMod.Automation;

namespace Melvor2MultiSkill
{
    internal sealed class SkillMeter
    {
        private static readonly StyleBoxFlat Track = ModMenuSkin.Box(ModMenuSkin.ProgressTrack, ModMenuSkin.ProgressTrackBorder, 1, 0, 0);
        private readonly ProgressBar _bar;
        private readonly Label _label;
        private Label? _aside;
        private readonly HBoxContainer _line = ModMenuSkin.Row(8);
        private readonly StyleBoxFlat _fill;
        private readonly VBoxContainer _group = ModMenuSkin.Column(3);
        private Tween? _tween;
        private double _target = -1;

        internal SkillMeter(VBoxContainer parent, string name, Color color, int height)
        {
            _label = ModMenuSkin.Label(name, 12, ModMenuSkin.Muted);
            _line.AddChild(_label);
            _group.AddChild(_line);
            _bar = new ProgressBar
            {
                MinValue = 0, MaxValue = 1, Step = 0, ShowPercentage = false,
                CustomMinimumSize = new Vector2(0, height),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore, AccessibilityName = name
            };
            _fill = ModMenuSkin.Box(color, color, 1, 0, 0);
            _bar.AddThemeStyleboxOverride("background", Track);
            _bar.AddThemeStyleboxOverride("fill", _fill);
            _group.AddChild(_bar);
            parent.AddChild(_group);
        }

        internal void SetVisible(bool visible) => _group.Visible = visible;

        /// <summary>Optional text at the right end of the label line.</summary>
        internal void SetAside(string text)
        {
            if (_aside == null)
            {
                if (text.Length == 0) return;
                _aside = ModMenuSkin.Label("", 12, ModMenuSkin.GearAccent);
                _aside.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
                _aside.HorizontalAlignment = HorizontalAlignment.Right;
                _line.AddChild(_aside);
                _label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            }
            ModMenuSkin.SetText(_aside, text);
        }

        internal bool IsShowing => _group.IsVisibleInTree();

        internal void SetText(string text) => ModMenuSkin.SetText(_label, text);

        /// <summary>Full numbers on hover; the label itself may show the compact form.</summary>
        internal void SetTooltip(string text)
        {
            if (_label.MouseFilter != Control.MouseFilterEnum.Pass) _label.MouseFilter = Control.MouseFilterEnum.Pass;
            if (_label.TooltipText != text) _label.TooltipText = text;
        }

        internal Tween CreateTween() => _label.CreateTween();

        internal void SetColor(Color color)
        {
            WinterPalette.SetBoxColors(_fill, color, color);
            WinterPalette.SetColor(_label, "font_color", color);
        }

        internal static double Fraction(double current, double maximum) =>
            double.IsFinite(current) && double.IsFinite(maximum) && maximum > 0 ? Math.Clamp(current / maximum, 0, 1) : 0;

        internal void Update(string label, double value, bool reset = false)
        {
            ModMenuSkin.SetText(_label, label);
            bool immediate = AutomationConfigStore.Settings.ReducedMotion || !_bar.IsVisibleInTree();
            if (_target == value && (!immediate || _bar.Value == value) && !reset) return;
            if (_tween != null && GodotObject.IsInstanceValid(_tween)) _tween.Kill();
            if (immediate || _target < 0 || reset)
                _bar.Value = value;
            else
            {
                _tween = _bar.CreateTween();
                _tween.TweenProperty(_bar, "value", value, 0.18)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            }
            _target = value;
        }
    }

    internal sealed class SkillExperienceProgress
    {
        private const double RollSeconds = 0.35;
        private readonly SkillMeter _meter;
        private int _level;
        private double _shown = -1;
        private double _target = -1;
        private double _needed;
        private Tween? _roll;

        private readonly string _skillId;
        private readonly bool _timeOnly;
        private string _forecast = "";

        /// <param name="timeOnly">Narrow panels show only the time to the next level; the XP rate is in the tooltip.</param>
        internal SkillExperienceProgress(VBoxContainer parent, string skillName, string skillId = "", bool timeOnly = false)
        {
            _skillId = skillId;
            _timeOnly = timeOnly;
            _meter = new SkillMeter(parent, skillName + " XP", ModMenuSkin.ExperienceAccent, 6);
            _meter.SetVisible(false);
        }

        internal void Update(ExperienceComponent? experience) => Update(experience, null);

        internal void Update(ExperienceComponent? experience, ProductionMetrics? metrics)
        {
            _meter.SetVisible(experience != null);
            if (experience == null)
            {
                _level = 0;
                return;
            }
            var (earned, needed) = experience.ProgressToNextLevel;
            UpdateForecast(experience, needed - earned, experience.IsAtLevelCap || metrics == null ? 0 : metrics.RecentXpRate(_skillId, ModClock.UtcNow));
            UpdateWindow(earned, needed, experience.Level, experience.IsAtLevelCap);
        }

        private void UpdateForecast(ExperienceComponent experience, double missing, double xpPerHour)
        {
            if (xpPerHour <= 0 || missing <= 0)
            {
                _forecast = "";
                _meter.SetAside("");
                return;
            }
            string next = LevelTime(missing / xpPerHour * 3600);
            _meter.SetAside(_timeOnly ? next : $"{HudNumber.Format((long)xpPerHour, xpPerHour >= 100_000)} XP/h \u00b7 {next}");
            string cap = "";
            if (experience.LevelCap > experience.Level + 1)
            {
                double total = experience.Table.GetXpForLevel(experience.LevelCap) - experience.Xp;
                if (total > 0 && double.IsFinite(total)) cap = $"\nLevel {experience.LevelCap} in about {LevelTime(total / xpPerHour * 3600)}";
            }
            _forecast = $"\n{xpPerHour:N0} XP/h over the last {ProductionMetrics.RecentMinutes} minutes\nLevel {experience.Level + 1} in about {next}{cap}";
        }

        /// <summary>Two units at most, so the text keeps its width: 45s, 12m 05s, 3h 20m, 12d 4h.</summary>
        internal static string LevelTime(double seconds)
        {
            if (!double.IsFinite(seconds) || seconds < 0) return "";
            if (seconds >= 86400.0 * 999) return "999d+";
            var time = TimeSpan.FromSeconds(Math.Ceiling(seconds));
            return time.TotalDays >= 1 ? $"{(int)time.TotalDays}d {time.Hours}h"
                : time.TotalHours >= 1 ? $"{time.Hours}h {time.Minutes:D2}m"
                : time.TotalMinutes >= 1 ? $"{time.Minutes}m {time.Seconds:D2}s" : $"{time.Seconds}s";
        }

        private void UpdateWindow(double earned, double needed, int level, bool atCap)
        {
            _meter.SetVisible(level > 0);
            bool reset = level != _level || atCap || _shown < 0 || needed != _needed;
            bool immediate = reset || AutomationConfigStore.Settings.ReducedMotion || !_meter.IsShowing;
            if (earned != _target || reset)
            {
                if (_roll != null && GodotObject.IsInstanceValid(_roll)) _roll.Kill();
                _roll = null;
                double from = _shown;
                _target = earned;
                _needed = needed;
                _level = level;
                if (immediate) _shown = earned;
                else
                {
                    // Roll the XP number toward the new total, like the wallet counters.
                    _roll = _meter.CreateTween();
                    _roll.TweenMethod(Callable.From<double>(value => { _shown = value; ShowText(atCap); }), from, earned, RollSeconds)
                        .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                }
            }
            _meter.Update(Text(_shown, atCap), atCap ? 1 : SkillMeter.Fraction(earned, needed), reset: reset);
            _meter.SetTooltip(atCap ? $"Level {level} · Maximum level"
                : $"Level {level} · {FormatWithinLevel(earned, needed, false, CultureInfo.CurrentCulture)} XP{_forecast}");
        }

        private void ShowText(bool atCap) => _meter.SetText(Text(_shown, atCap));

        private string Text(double earned, bool atCap) =>
            $"Level {_level} · {(AutomationConfigStore.Settings.CompactNumbers
                ? FormatCompactWithinLevel(earned, _needed, atCap, CultureInfo.CurrentCulture)
                : FormatWithinLevel(earned, _needed, atCap, CultureInfo.CurrentCulture))}{(atCap ? "" : " XP")}";

        /// <summary>Like <see cref="FormatWithinLevel"/>, but a million or more shows 4 significant digits: 1.234M, 12.34M, 5.679B.</summary>
        internal static string FormatCompactWithinLevel(double earned, double needed, bool atCap, IFormatProvider culture)
        {
            if (atCap) return "Maximum level";
            double goal = double.IsFinite(needed) ? Math.Max(0, needed) : 0;
            double current = double.IsFinite(earned) ? Math.Clamp(earned, 0, goal) : 0;
            return $"{Compact(Math.Floor(current), culture)} / {Compact(Math.Ceiling(goal), culture)}";
        }

        internal static string Compact(double value, IFormatProvider culture)
        {
            if (!double.IsFinite(value) || Math.Abs(value) < 1_000_000) return value.ToString("N0", culture);
            (double unit, string suffix) = Math.Abs(value) >= 1e12 ? (1e12, "T") : Math.Abs(value) >= 1e9 ? (1e9, "B") : (1e6, "M");
            double scaled = value / unit;
            int whole = (int)Math.Floor(Math.Log10(Math.Max(1, Math.Abs(scaled)))) + 1;
            int decimals = Math.Clamp(4 - whole, 0, 3);
            double factor = Math.Pow(10, decimals);
            // Truncate rather than round, so 9.9999M never shows as 10.000M before it is earned.
            double shown = Math.Floor(scaled * factor) / factor;
            return shown.ToString("F" + decimals, culture) + suffix;
        }

        internal static string FormatWithinLevel(double earned, double needed, bool atCap, IFormatProvider culture)
        {
            if (atCap) return "Maximum level";
            double goal = double.IsFinite(needed) ? Math.Max(0, needed) : 0;
            double current = double.IsFinite(earned) ? Math.Clamp(earned, 0, goal) : 0;
            return $"{Math.Floor(current).ToString("N0", culture)} / {Math.Ceiling(goal).ToString("N0", culture)}";
        }
    }

    internal sealed class HitpointsProgress
    {
        private readonly SkillMeter _meter;

        internal HitpointsProgress(VBoxContainer parent) => _meter = new SkillMeter(parent, "Health", ModMenuSkin.Red, 9);

        internal void Update(int health, int maximum)
        {
            double fraction = SkillMeter.Fraction(health, maximum);
            _meter.SetColor(MultiSkillHudInstance.HitpointsColor((int)(fraction * 100)));
            _meter.Update(maximum > 0 ? $"{health:N0}/{maximum:N0} HP" : "Health", fraction);
        }
    }
}
