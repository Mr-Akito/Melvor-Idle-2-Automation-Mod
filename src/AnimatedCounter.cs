#nullable enable
using System;
using Godot;
using Melvor2MultiSkillMod.Automation;

namespace Melvor2MultiSkill
{
    /// <summary>
    /// Rolls a numeric label from its previous value to the new one instead of jumping.
    /// Instant on the first value, while hidden, or with Reduce animations on. Formats text only while moving.
    /// </summary>
    internal sealed class AnimatedCounter
    {
        private const double Seconds = 0.35;
        private readonly Label _label;
        private Func<long, string> _format;
        private long _shown;
        private long _target;
        private bool _initialized;
        private bool _compact;
        private Tween? _tween;

        internal AnimatedCounter(Label label, Func<long, string> format)
        {
            _label = label;
            _format = format;
        }

        internal void Set(long value, Func<long, string>? format = null) => Set(value, format, animateOnFirst: false);

        internal void Set(long value, Func<long, string>? format, bool animateOnFirst)
        {
            bool compact = AutomationConfigStore.Settings.CompactNumbers;
            bool formatChanged = compact != _compact || format != null && !ReferenceEquals(format, _format);
            _compact = compact;
            if (format != null) _format = format;
            if (_initialized && value == _target && !formatChanged)
            {
                // A setting/visibility change can happen midway through a number tween.
                if (_shown != value && GodotObject.IsInstanceValid(_label)
                    && (AutomationConfigStore.Settings.ReducedMotion || !_label.IsVisibleInTree()))
                {
                    Stop();
                    Show(value);
                }
                return;
            }
            _target = value;
            Stop();
            if (!GodotObject.IsInstanceValid(_label)) { _initialized = true; _shown = value; return; }
            bool reduced = AutomationConfigStore.Settings.ReducedMotion;
            bool visible = _label.IsVisibleInTree();
            if ((!_initialized && (!animateOnFirst || value == 0)) || (formatChanged && value == _shown) || reduced || !visible)
            {
                _initialized = true;
                Show(value);
                return;
            }
            long from = _initialized ? _shown : 0;
            if (!_initialized)
            {
                _initialized = true;
                Show(0);
            }
            if (from == value) return;
            _tween = _label.CreateTween();
            _tween.TweenMethod(Callable.From<double>(step => Show((long)Math.Round(step))), (double)from, (double)value, Seconds)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }

        internal void ResetForReveal()
        {
            Stop();
            _initialized = false;
            _shown = 0;
        }

        private void Show(long value)
        {
            _shown = value;
            if (GodotObject.IsInstanceValid(_label)) ModMenuSkin.SetText(_label, _format(value));
        }

        private void Stop()
        {
            if (_tween != null && GodotObject.IsInstanceValid(_tween)) _tween.Kill();
            _tween = null;
        }
    }
}
