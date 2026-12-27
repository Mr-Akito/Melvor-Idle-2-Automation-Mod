#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using Melvor2MultiSkill;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// the menu's motion. One per-frame driver steps every running animation by at most a thirtieth of a second, so
    /// a slow frame (building a page) delays an animation instead of skipping it. Movement uses Godot's visual offset
    /// transform and never changes layout, sizes or clicks. With no animation running nothing is hooked to the frame.
    /// </summary>
    internal static class HudMotion
    {
        internal const float ExitSeconds = 0.09f, EnterSeconds = 0.30f, SlideSeconds = 0.34f;
        internal const float PageShift = 34f;

        private sealed class Motion
        {
            public ulong Owner;
            public string Key = "";
            public Control Control = null!;
            public float Elapsed, Duration;
            public Action<float> Step = null!;
            public Action? Done;
            public bool Over;
        }

        private static readonly List<Motion> Running = new();
        private static SceneTree? _tree;
        private static ulong _last;

        internal static bool Enabled => !AutomationConfigStore.Settings.ReducedMotion;
        internal static int RunningCount => Running.Count;

        /// <summary>
        /// Calls <paramref name="step"/> with 0 to 1 over the duration, then <paramref name="done"/>. A new animation with the
        /// same control and key replaces the old one, whose done is not called. Without motion (or off screen) it ends at once.
        /// </summary>
        internal static void Run(Control control, string key, float seconds, Action<float> step, Action? done = null)
        {
            Cancel(control, key);
            if (!Enabled || !control.IsVisibleInTree() || control.GetTree() is not { } tree)
            {
                step(1f);
                done?.Invoke();
                return;
            }
            step(0f);
            Running.Add(new Motion { Owner = control.GetInstanceId(), Key = key, Control = control, Duration = Math.Max(0.01f, seconds), Step = step, Done = done });
            if (ReferenceEquals(_tree, tree)) return;
            Unhook();
            _tree = tree;
            _last = 0;
            _tree.ProcessFrame += Frame;
        }

        internal static void Cancel(Control control, string key)
        {
            ulong id = control.GetInstanceId();
            foreach (var motion in Running)
                if (motion.Owner == id && motion.Key == key) motion.Over = true;
        }

        /// <summary>Ends everything at once at its final state (the menu is closing or its save is being unloaded).</summary>
        internal static void Clear()
        {
            foreach (var motion in Running.ToArray()) Finish(motion);
            Running.Clear();
            Unhook();
        }

        private static void Unhook()
        {
            if (_tree != null && GodotObject.IsInstanceValid(_tree)) _tree.ProcessFrame -= Frame;
            _tree = null;
        }

        private static void Frame()
        {
            ulong now = Time.GetTicksUsec();
            float delta = _last == 0 || now < _last ? 0f : Math.Min(1f / 30f, (now - _last) / 1_000_000f);
            _last = now;
            // Steps may start further animations; those join at the end and get their first real step next frame.
            for (int i = 0, count = Running.Count; i < count; i++)
            {
                var motion = Running[i];
                if (motion.Over) continue;
                if (!GodotObject.IsInstanceValid(motion.Control)) { motion.Over = true; continue; }
                motion.Elapsed += delta;
                if (motion.Elapsed >= motion.Duration || !motion.Control.IsVisibleInTree()) { Finish(motion); continue; }
                try { motion.Step(motion.Elapsed / motion.Duration); }
                catch (Exception ex) { motion.Over = true; ModLogger.Error($"Menu animation {motion.Key}: {ex.Message}"); }
            }
            Running.RemoveAll(static motion => motion.Over);
            if (Running.Count == 0) Unhook();
        }

        private static void Finish(Motion motion)
        {
            if (motion.Over) return;
            motion.Over = true;
            if (!GodotObject.IsInstanceValid(motion.Control)) return;
            try { motion.Step(1f); motion.Done?.Invoke(); }
            catch (Exception ex) { ModLogger.Error($"Menu animation {motion.Key}: {ex.Message}"); }
        }

        // ---- Easing: Material's emphasized curves, the ones Android uses for its own screens ----
        private static readonly float[] DecelerateCurve = Bezier(0.05f, 0.7f, 0.1f, 1f);
        private static readonly float[] AccelerateCurve = Bezier(0.3f, 0f, 0.8f, 0.15f);
        internal static float Decelerate(float t) => Sample(DecelerateCurve, t);
        internal static float Accelerate(float t) => Sample(AccelerateCurve, t);

        private static float[] Bezier(float x1, float y1, float x2, float y2)
        {
            static float At(float a, float b, float s) => 3 * (1 - s) * (1 - s) * s * a + 3 * (1 - s) * s * s * b + s * s * s;
            var table = new float[65];
            for (int i = 0; i < table.Length; i++)
            {
                float x = i / 64f, low = 0, high = 1;
                for (int k = 0; k < 24; k++)
                {
                    float middle = (low + high) / 2;
                    if (At(x1, x2, middle) < x) low = middle; else high = middle;
                }
                table[i] = At(y1, y2, (low + high) / 2);
            }
            table[0] = 0; table[64] = 1;
            return table;
        }

        private static float Sample(float[] table, float t)
        {
            float at = Math.Clamp(t, 0, 1) * 64;
            int index = Math.Min(63, (int)at);
            return Mathf.Lerp(table[index], table[index + 1], at - index);
        }

        // ---- Moves ----
        private static void Place(Control control, Vector2 offset, float scale, float alpha)
        {
            bool moved = offset != Vector2.Zero || scale != 1f;
            if (moved && !control.OffsetTransformEnabled)
            {
                control.OffsetTransformVisualOnly = true;
                control.OffsetTransformPivotRatio = new Vector2(0.5f, 0.5f);
                control.OffsetTransformEnabled = true;
            }
            if (control.OffsetTransformEnabled)
            {
                control.OffsetTransformPosition = offset;
                control.OffsetTransformScale = new Vector2(scale, scale);
                if (!moved) control.OffsetTransformEnabled = false;
            }
            var tint = new Color(1, 1, 1, alpha);
            if (control.Modulate != tint) control.Modulate = tint;
        }

        /// <summary>Slides and fades a control in from an offset (and optionally from a smaller or larger size).</summary>
        internal static void Enter(Control control, Vector2 from, float fromScale = 1f, float seconds = EnterSeconds, float fromAlpha = 0f) =>
            Run(control, "place", seconds, p =>
            {
                float eased = Decelerate(p);
                Place(control, from * (1 - eased), Mathf.Lerp(fromScale, 1f, eased), Mathf.Lerp(fromAlpha, 1f, Math.Min(1f, p * 2.2f)));
            });

        /// <summary>Fades a control out in a short move, then calls <paramref name="done"/>. The control is left hidden by its
        /// transparency; <see cref="Enter"/> or <see cref="Restore"/> brings it back.</summary>
        internal static void Exit(Control control, Vector2 to, float toScale, Action done)
        {
            float alpha = control.Modulate.A;
            Run(control, "place", ExitSeconds, p =>
            {
                float eased = Accelerate(p);
                Place(control, to * eased, Mathf.Lerp(1f, toScale, eased), alpha * (1 - p));
            }, done);
        }

        internal static void Restore(Control control)
        {
            Cancel(control, "place");
            Place(control, Vector2.Zero, 1f, 1f);
        }

        /// <summary>A button gives slightly under the pointer and settles back when released.</summary>
        internal static void Press(Control control, bool down)
        {
            float from = control.OffsetTransformEnabled ? control.OffsetTransformScale.X : 1f, to = down ? 0.965f : 1f;
            if (from == to) return;
            Run(control, "press", down ? 0.07f : 0.20f, p => Place(control, Vector2.Zero, Mathf.Lerp(from, to, Decelerate(p)), control.Modulate.A));
        }

        // ---- Box colours ----
        /// <summary>Draws the box a control had before over its new one and fades it out, so a state change blends.</summary>
        internal static void BlendFrom(Control control, StyleBoxFlat? previous, float seconds = 0.22f)
        {
            if (!Enabled || previous == null || !GodotObject.IsInstanceValid(previous) || previous.BgColor.A <= 0 || !control.IsVisibleInTree()) return;
            var old = (StyleBoxFlat)previous.Duplicate();
            Color background = old.BgColor, border = old.BorderColor;
            float alpha = 1;
            Action draw = () =>
            {
                old.BgColor = new Color(background, background.A * alpha);
                old.BorderColor = new Color(border, border.A * alpha);
                control.DrawStyleBox(old, new Rect2(Vector2.Zero, control.Size));
            };
            // A blend already running on this control simply ends: its handler is removed by its own token.
            if (Blends.Remove(control.GetInstanceId(), out var running)) running();
            bool removed = false;
            void Remove()
            {
                if (removed) return;
                removed = true;
                if (!GodotObject.IsInstanceValid(control)) return;
                control.Draw -= draw;
                control.QueueRedraw();
            }
            Blends[control.GetInstanceId()] = Remove;
            control.Draw += draw;
            Run(control, "blend", seconds, p => { alpha = 1 - Decelerate(p); if (!removed) control.QueueRedraw(); }, () =>
            {
                Remove();
                if (Blends.TryGetValue(control.GetInstanceId(), out var mine) && mine == Remove) Blends.Remove(control.GetInstanceId());
            });
        }
        private static readonly Dictionary<ulong, Action> Blends = new();

        /// <summary>Moves a switch's knob across instead of swapping its picture.</summary>
        internal static void AttachSwitch(CheckButton control)
        {
            control.Toggled += on =>
            {
                if (!Enabled || !control.IsVisibleInTree()) return;
                string name = on ? "checked" : "unchecked";
                control.RemoveThemeIconOverride(on ? "unchecked" : "checked");
                int shown = -1;
                Run(control, "switch", 0.18f, p =>
                {
                    int step = (int)MathF.Round(Decelerate(p) * HudIcons.SwitchSteps);
                    if (!on) step = HudIcons.SwitchSteps - step;
                    if (step == shown) return;
                    shown = step;
                    control.AddThemeIconOverride(name, HudIcons.SwitchFrame(step));
                }, () => control.RemoveThemeIconOverride(name));
            };
        }
    }

    /// <summary>
    /// One highlight shared by a row or grid of buttons: choosing another button slides it there. It is painted by the
    /// container behind its buttons, whose own boxes are transparent, so it adds no nodes and cannot affect layout.
    /// </summary>
    internal sealed class SlidingSelection
    {
        private static readonly Dictionary<ulong, (SlidingSelection Group, int Index)> Members = new();
        private readonly Container _host;
        private readonly Button[] _buttons;
        private readonly Func<StyleBoxFlat> _box;
        private readonly Func<StyleBoxFlat>? _track;
        private int _wanted = -1, _index = -1;
        private bool _queued, _placed;
        private Rect2 _from;
        private float _lead = 1, _trail = 1, _alpha, _fromAlpha;

        internal SlidingSelection(Container host, Button[] buttons, Func<StyleBoxFlat> box, Func<StyleBoxFlat>? track = null)
        {
            (_host, _buttons, _box, _track) = (host, buttons, box, track);
            // Forget groups of a menu that has been closed.
            foreach (ulong old in new List<ulong>(Members.Keys))
                if (!GodotObject.IsInstanceIdValid(old)) Members.Remove(old);
            for (int i = 0; i < buttons.Length; i++)
            {
                ulong id = buttons[i].GetInstanceId();
                Members[id] = (this, i);
            }
            host.Draw += Draw;
            // The buttons were moved or resized: the highlight follows them.
            host.SortChildren += host.QueueRedraw;
        }

        internal static SlidingSelection? Of(Button button) => Members.TryGetValue(button.GetInstanceId(), out var member) ? member.Group : null;
        internal int Index => _wanted;
        internal bool Moving => _lead < 1 || _trail < 1;
        internal Rect2 Shown => _index < 0 ? _from : Between(_from, _buttons[_index].GetRect(), _lead, _trail);

        internal static void Set(Button button, bool selected)
        {
            if (!Members.TryGetValue(button.GetInstanceId(), out var member)) return;
            var group = member.Group;
            if (selected) group._wanted = member.Index;
            else if (group._wanted == member.Index) group._wanted = -1;
            else return;
            // Callers update every button in turn; act once, on the final answer.
            if (group._queued || group._wanted == group._index) return;
            group._queued = true;
            Callable.From(group.Apply).CallDeferred();
        }

        private void Apply()
        {
            _queued = false;
            if (_wanted == _index || !GodotObject.IsInstanceValid(_host)) return;
            bool first = !_placed || _alpha <= 0.01f;
            _from = first && _wanted >= 0 ? _buttons[_wanted].GetRect() : Shown;
            _fromAlpha = _alpha;
            _index = _wanted;
            _placed = true;
            float target = _index >= 0 ? 1 : 0;
            HudMotion.Run(_host, "selection", HudMotion.SlideSeconds, p =>
            {
                // The front edge leaves first and the back edge catches up, so the box stretches as it travels.
                _lead = p >= 1 ? 1 : HudMotion.Decelerate(p);
                _trail = p >= 1 ? 1 : HudMotion.Decelerate(Math.Max(0, (p - 0.10f) / 0.90f));
                _alpha = Mathf.Lerp(_fromAlpha, target, Math.Min(1, p * 2.5f));
                _host.QueueRedraw();
            });
        }

        internal static Rect2 Between(Rect2 from, Rect2 to, float lead, float trail)
        {
            static (float, float) Axis(float a0, float a1, float b0, float b1, float lead, float trail) =>
                b0 >= a0 ? (Mathf.Lerp(a0, b0, trail), Mathf.Lerp(a1, b1, lead)) : (Mathf.Lerp(a0, b0, lead), Mathf.Lerp(a1, b1, trail));
            var (left, right) = Axis(from.Position.X, from.End.X, to.Position.X, to.End.X, lead, trail);
            var (top, bottom) = Axis(from.Position.Y, from.End.Y, to.Position.Y, to.End.Y, lead, trail);
            return new Rect2(left, top, right - left, bottom - top);
        }

        private StyleBoxFlat? _faded;
        private void Draw()
        {
            if (_track != null) _host.DrawStyleBox(_track(), new Rect2(Vector2.Zero, _host.Size));
            if (_alpha <= 0.01f) return;
            var box = _box();
            if (_alpha < 0.99f)
            {
                _faded ??= (StyleBoxFlat)box.Duplicate();
                _faded.BgColor = new Color(box.BgColor, box.BgColor.A * _alpha);
                _faded.BorderColor = new Color(box.BorderColor, box.BorderColor.A * _alpha);
                box = _faded;
            }
            _host.DrawStyleBox(box, Shown);
        }
    }
}
