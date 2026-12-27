#nullable enable
using System;
using Godot;
using Melvor2MultiSkillMod.Automation;

namespace Melvor2MultiSkill
{
    internal sealed class MenuScroll
    {
        private readonly ScrollContainer _viewport;
        private readonly VScrollBar _bar;
        private Tween? _wheel;
        private double _target;
        // Scroll anchoring: the control at the top of the view and where it was, so text that grows or shrinks
        // above it (status lines, decision history, meters appearing) doesn't push what the person is reading.
        private Control? _anchor;
        private float _anchorY;
        private double _anchorScroll;
        private SceneTree? _frames;

        internal MenuScroll(ScrollContainer viewport)
        {
            _viewport = viewport;
            _bar = viewport.GetVScrollBar();
            viewport.GuiInput += Wheel;
            viewport.ScrollStarted += CancelMovement;
            viewport.TreeExiting += CancelMovement;
            viewport.TreeExiting += StopAnchoring;
            _bar.GuiInput += input =>
            {
                if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                    CancelMovement();
            };
        }

        internal void Reset() => JumpTo(0);

        internal void JumpTo(int offset)
        {
            CancelMovement();
            _anchor = null;
            _viewport.SetDeferred("scroll_vertical", offset);
        }

        /// <summary>Scrolls smoothly to an offset, clamped to the current range (instant with Reduce animations).</summary>
        internal void ScrollTo(double offset)
        {
            CancelMovement();
            _anchor = null;
            _target = Math.Clamp(offset, _bar.MinValue, Limit);
            if (AutomationConfigStore.Settings.ReducedMotion)
            {
                _bar.Value = _target;
                return;
            }
            _wheel = _viewport.CreateTween();
            _wheel.TweenProperty(_bar, "value", _target, 0.24).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }

        internal void CancelMovement()
        {
            if (_wheel != null && GodotObject.IsInstanceValid(_wheel)) _wheel.Kill();
            _wheel = null;
        }

        /// <summary>
        /// Call before the menu updates its text. On the next frame, after the containers have laid out the new
        /// content, the view is shifted by however far the remembered control moved, so it stays put on screen.
        /// </summary>
        internal void CaptureAnchor()
        {
            _anchor = null;
            if (_bar.Value <= 0.5 || _wheel?.IsRunning() == true || !_viewport.IsVisibleInTree()
                || _viewport.GetChildCount() == 0 || _viewport.GetChild(0) is not Control content)
                return;
            if (_frames == null)
            {
                _frames = _viewport.GetTree();
                if (_frames == null) return;
                _frames.ProcessFrame += RestoreAnchor;
            }
            var toContent = content.GetGlobalTransform().AffineInverse();
            _anchor = FindAnchor(content, toContent, (float)_bar.Value);
            if (_anchor == null) return;
            _anchorY = (toContent * _anchor.GlobalPosition).Y;
            _anchorScroll = _bar.Value;
        }

        /// <summary>The first visible control at the top edge of the view, as deep as the top edge cuts through.</summary>
        private static Control? FindAnchor(Control parent, Transform2D toContent, float top)
        {
            for (int i = 0, count = parent.GetChildCount(); i < count; i++)
            {
                if (parent.GetChild(i) is not Control child || !child.Visible || child.TopLevel) continue;
                float y = (toContent * child.GlobalPosition).Y;
                if (y + child.Size.Y <= top) continue;
                if (y >= top - 0.5f) return child;
                if (child is Container && child.GetChildCount() > 0 && FindAnchor(child, toContent, top) is { } inner)
                    return inner;
                return child;
            }
            return null;
        }

        private void RestoreAnchor()
        {
            var anchor = _anchor;
            if (anchor == null) return;
            _anchor = null;
            // Skip if the person scrolled in the meantime or the anchor went away (page change, Details opened).
            if (!GodotObject.IsInstanceValid(anchor) || !anchor.IsVisibleInTree() || _wheel?.IsRunning() == true
                || Math.Abs(_bar.Value - _anchorScroll) > 0.5 || _viewport.GetChildCount() == 0
                || _viewport.GetChild(0) is not Control content)
                return;
            float moved = (content.GetGlobalTransform().AffineInverse() * anchor.GlobalPosition).Y - _anchorY;
            if (Math.Abs(moved) < 0.5f) return;
            _bar.Value = Math.Clamp(_anchorScroll + moved, _bar.MinValue, Limit);
        }

        private void StopAnchoring()
        {
            _anchor = null;
            if (_frames != null) _frames.ProcessFrame -= RestoreAnchor;
            _frames = null;
        }

        private double Limit => Math.Max(_bar.MinValue, _bar.MaxValue - _bar.Page);

        internal void Wheel(InputEvent input)
        {
            if (input is not InputEventMouseButton { Pressed: true } wheel
                || wheel.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown) || !_bar.IsVisibleInTree())
                return;

            double current = _wheel?.IsRunning() == true ? _target : _bar.Value;
            double step = Math.Clamp(_bar.Page * 0.18, 38, 104) * (wheel.Factor > 0 ? wheel.Factor : 1);
            _target = Math.Clamp(current + (wheel.ButtonIndex == MouseButton.WheelDown ? step : -step), _bar.MinValue, Limit);
            _viewport.AcceptEvent();
            _anchor = null;
            CancelMovement();
            if (AutomationConfigStore.Settings.ReducedMotion)
                _bar.Value = _target;
            else
            {
                _wheel = _viewport.CreateTween();
                _wheel.TweenProperty(_bar, "value", _target, 0.19)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            }
        }
    }
}
