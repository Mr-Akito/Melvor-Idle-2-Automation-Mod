#nullable enable
using System;
using System.Collections.Generic;
using Melvor2MultiSkillMod.Automation;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Core.TickTimer;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Hunting;
using Godot;

namespace Melvor2MultiSkill
{
    internal sealed class SkillProgressRow
    {
        private static readonly StyleBoxFlat Track = ModMenuSkin.Box(ModMenuSkin.ProgressTrack, ModMenuSkin.ProgressTrackBorder, 1, 0, 0);
        private static readonly StyleBoxFlat Fill = ModMenuSkin.Box(ModMenuSkin.Teal, ModMenuSkin.Teal, 1, 0, 0);

        private readonly HBoxContainer _row = ModMenuSkin.Row(8);
        // a plain bar moved by the mod each frame. The game's TickTimerProgressBar jumps back and forth when the
        // screen refreshes faster than the game's 60 ticks a second (measured at 144 fps: it moved backwards on 208 of 836
        // frames), which shows on long actions.
        private readonly ProgressBar _bar;
        private readonly Control _smoothCanvas;
        private readonly Label _metric;
        private readonly Button? _stop;
        private readonly Action<ActionComponent> _stopAction;
        private TickTimer? _timer;
        private ActionComponent? _action;
        // The time label follows the bar's own (frame-interpolated) value, so it counts up in step with the bar
        // instead of jumping on each 0.25-0.75 s refresh.
        private bool _timed;
        private double _seconds;
        private int _shownTenths = -1;
        private double _shown;
        private double _lastProgress;
        private static ulong _lastFrameUsec;
        private ulong _lastStepUsec;
        // Rows with a running timer; one per-frame hook updates their time labels (the native bar moves every
        // frame without emitting value_changed).
        private static readonly HashSet<SkillProgressRow> Running = new();
        private static SceneTree? _frames;

        internal SkillProgressRow(VBoxContainer parent, string skillName, bool allowStop, Action<ActionComponent> stop)
        {
            _stopAction = stop;
            _bar = new ProgressBar
            {
                MinValue = 0,
                MaxValue = 1,
                Step = 0,
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(0, 8),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                ProcessMode = Node.ProcessModeEnum.Disabled,
                AccessibilityName = skillName + " progress"
            };
            _bar.AddThemeStyleboxOverride("background", Track);
            _bar.AddThemeStyleboxOverride("fill", Fill);
            _bar.SelfModulate = Colors.Transparent;
            _smoothCanvas = new Control
            {
                Name = "SmoothFillOverlay",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = Vector2.Zero
            };
            _smoothCanvas.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _smoothCanvas.Draw += DrawSmoothBar;
            _smoothCanvas.Resized += () => { if (_smoothCanvas.Visible) _smoothCanvas.QueueRedraw(); };
            _bar.AddChild(_smoothCanvas);
            _row.AddChild(_bar);
            _metric = ModMenuSkin.Label("", 12, ModMenuSkin.Muted);
            _metric.HorizontalAlignment = HorizontalAlignment.Right;
            _metric.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            _metric.CustomMinimumSize = new Vector2(99, 0);
            _row.AddChild(_metric);
            if (allowStop)
            {
                _stop = ModMenuSkin.Button("", () => { if (_action != null) _stopAction(_action); }, "Stop " + skillName);
                _stop.AccessibilityName = _stop.TooltipText;
                _stop.Icon = HudIcons.Get(HudIcon.Stop, ModMenuSkin.Red);
                _stop.CustomMinimumSize = new Vector2(0, 26);
                _stop.AddThemeStyleboxOverride("normal", ModMenuSkin.Box(ModMenuSkin.ControlFill, ModMenuSkin.ControlBorder, ModMenuSkin.SmallRadius, 5, 3));
                _row.AddChild(_stop);
            }
            parent.AddChild(_row);
            _row.TreeExiting += Detach;
            Update(null);
        }

        internal void Update(ActionComponent? action)
        {
            if (action?.IsStarted != true)
            {
                UpdateIdle();
                return;
            }

            _action = action;
            // Fishing rolls each catch's time (the game calls its timer indeterminate), but the timer holds that
            // attempt's time, so the bar shows the real catch progress like Hunting instead of a moving dot.
            bool determinate = !action.IsTimerIndeterminate || action is HuntingActionComponent || action is FishingActionComponent;
            var timer = determinate ? action.ActionTimer : null;
            if (action is HuntingActionComponent { CurrentAnimal: { } hunt })
                SetTooltip($"{hunt.Animal.DisplayName?.Text ?? "Hunting"} · {SkillActivity.DescribeHuntingStep(hunt)}");
            else if (action is FishingActionComponent { CurrentRecipe: { } spot })
                SetTooltip(FishingTooltip(spot.Recipe.DisplayName?.Text, spot.Stats.Interval.Value.Item1, spot.Stats.Interval.Value.Item2));
            else if (_row.TooltipText.Length > 0)
                HudTooltip.Set(_row, string.Empty);
            if (!ReferenceEquals(timer, _timer))
            {
                _timer = timer;
                ResyncBar();
            }

            bool animate = timer == null && !AutomationConfigStore.Settings.ReducedMotion;
            if (_bar.Indeterminate != animate) _bar.Indeterminate = animate;
            SyncSmoothCanvasVisibility();
            if (timer == null)
            {
                var mode = animate ? Node.ProcessModeEnum.Inherit : Node.ProcessModeEnum.Disabled;
                if (_bar.ProcessMode != mode) _bar.ProcessMode = mode;
            }
            bool timed = !action.QueueStop && timer is { IsRunning: true, IsPaused: false };
            double seconds = timed ? Math.Max(0, timer!.WaitTime / 1000.0) : 0;
            if (timed && (!_timed || seconds != _seconds)) _shownTenths = -1;
            if (!timed || !_timed) ResyncBar();
            _timed = timed;
            _seconds = seconds;
            if (timed)
            {
                Running.Add(this);
                HookFrames();
                ShowElapsed(BarFraction());
            }
            else
            {
                Running.Remove(this);
                ModMenuSkin.SetText(_metric, FormatMetricText(action, timer));
            }
            if (_stop != null)
            {
                _stop.Disabled = false;
                var icon = HudIcons.Get(HudIcon.Stop, action.QueueStop ? ModMenuSkin.Amber : ModMenuSkin.Red);
                if (_stop.Icon != icon) _stop.Icon = icon;
                _stop.TooltipText = action.QueueStop ? "Stop immediately" : _stop.AccessibilityName;
            }
        }

        internal void UpdateIdle(string caption = "Idle") => UpdatePassive(0, caption);

        internal void UpdatePassive(double fraction, string caption)
        {
            Detach();
            if (_bar.Value != fraction) _bar.Value = fraction;
            SyncSmoothCanvasVisibility();
            _smoothCanvas.QueueRedraw();
            ModMenuSkin.SetText(_metric, caption);
        }

        internal static void ClearSessionState()
        {
            Running.Clear();
            _lastFrameUsec = 0;
            if (_frames != null && GodotObject.IsInstanceValid(_frames))
                _frames.ProcessFrame -= EachFrame;
            _frames = null;
        }

        private void HookFrames()
        {
            if (_frames != null && GodotObject.IsInstanceValid(_frames)) return;
            _lastFrameUsec = 0;
            _frames = _row.GetTree();
            if (_frames != null) _frames.ProcessFrame += EachFrame;
        }

        private static void EachFrame()
        {
            if (Running.Count == 0)
            {
                _lastFrameUsec = 0;
                return;
            }
            ulong now = Time.GetTicksUsec();
            double dt = _lastFrameUsec == 0 || now < _lastFrameUsec ? 0 : Math.Min(0.25, (now - _lastFrameUsec) / 1e6);
            _lastFrameUsec = now;
            bool smooth = AutomationConfigStore.Settings.SmoothProgressBars;
            foreach (var row in Running)
            {
                if (!row._row.IsVisibleInTree()) continue;
                // Stepped bars follow the timer four times a second.
                if (!smooth)
                {
                    if (now - row._lastStepUsec < 250_000 && now >= row._lastStepUsec) continue;
                    row._lastStepUsec = now;
                    row.ResyncBar();
                    row.ShowElapsed(row.BarFraction());
                    continue;
                }
                row.Advance(dt);
                row.ShowElapsed(row.BarFraction());
            }
        }

        /// <summary>
        /// moves the bar at the action's own speed every frame, kept within two game ticks of the timer (so it never
        /// runs ahead of a paused or lagging game, and catches up after a hitch), never backwards within one action.
        /// </summary>
        private void Advance(double dt)
        {
            if (_timer is not { } timer || !_timed) return;
            double progress = Math.Clamp(timer.Progress, 0, 1);
            _shown = SmoothProgress(_shown, _lastProgress, progress, dt, _seconds, timer.WaitTicks);
            _lastProgress = progress;
            if (_bar.Value != _shown) _bar.Value = _shown;
            if (_smoothCanvas.Visible) _smoothCanvas.QueueRedraw();
        }

        /// <summary>the next shown share of the bar (pure; see <see cref="Advance"/>).</summary>
        internal static double SmoothProgress(double shown, double lastProgress, double progress, double dt, double seconds, double waitTicks)
        {
            if (progress < lastProgress - 1e-6) return progress; // the action started a new cycle
            double lead = 2.0 / Math.Max(1, waitTicks);
            double next = Math.Min(shown + Math.Max(0, dt) / Math.Max(0.05, seconds), progress + lead);
            if (next < progress - lead) next = progress - lead;
            return Math.Clamp(Math.Max(shown, next), 0, 1);
        }

        /// <summary>Puts the bar exactly where the timer is (a new timer, a pause, a stop or a resume).</summary>
        private void ResyncBar()
        {
            double progress = _timer != null ? Math.Clamp(_timer.Progress, 0, 1) : 0;
            _shown = progress;
            _lastProgress = progress;
            if (_timer != null && _bar.Value != progress) _bar.Value = progress;
            if (_smoothCanvas.Visible) _smoothCanvas.QueueRedraw();
        }

        private void SyncSmoothCanvasVisibility()
        {
            bool subpixel = !_bar.Indeterminate;
            var mod = subpixel ? Colors.Transparent : Colors.White;
            if (_bar.SelfModulate != mod) _bar.SelfModulate = mod;
            if (_smoothCanvas.Visible != subpixel) _smoothCanvas.Visible = subpixel;
        }

        private void DrawSmoothBar()
        {
            if (_bar.Indeterminate) return;
            Vector2 size = _smoothCanvas.Size;
            float w = size.X, h = size.Y;
            if (w < 4f || h < 2f) return;

            var trackBox = _bar.GetThemeStylebox("background") as StyleBoxFlat ?? Track;
            var fillBox = _bar.GetThemeStylebox("fill") as StyleBoxFlat ?? Fill;
            _smoothCanvas.DrawStyleBox(trackBox, new Rect2(0f, 0f, w, h));

            double fraction = Math.Clamp(BarFraction(), 0, 1);
            float pad = h >= 6f ? 1f : 0f;
            float innerW = Math.Max(0f, w - pad * 2f);
            float innerH = Math.Max(1f, h - pad * 2f);
            float exactW = innerW * (float)fraction;
            if (exactW <= 0.01f) return;

            Color fill = fillBox.BgColor;
            if (exactW < 1.5f)
            {
                _smoothCanvas.DrawRect(new Rect2(pad, pad, exactW, innerH),
                    new Color(fill, fill.A * Math.Clamp(exactW * 0.72f, 0.25f, 1f)));
                return;
            }

            float bodyW = Math.Min(MathF.Floor(exactW), innerW);
            if (bodyW >= 1f)
                _smoothCanvas.DrawRect(new Rect2(pad, pad, bodyW, innerH), fill);

            float rightStart = MathF.Floor(exactW);
            float sub = exactW - rightStart;
            if (rightStart < innerW && sub > 0.005f)
                _smoothCanvas.DrawRect(new Rect2(pad + rightStart, pad, 1f, innerH), new Color(fill, fill.A * sub));

            if (bodyW >= 3f && innerH >= 3f)
            {
                float sheenW = Math.Max(1f, Math.Min(exactW, innerW));
                _smoothCanvas.DrawRect(new Rect2(pad, pad, sheenW, 1f), new Color(1f, 1f, 1f, 0.16f));
                if (!AutomationConfigStore.Settings.ReducedMotion && fraction is > 0.015 and < 0.992)
                {
                    Color glint = fill.Lightened(0.28f);
                    _smoothCanvas.DrawRect(new Rect2(pad + Math.Max(0f, exactW - 1.5f), pad, 1.5f, innerH),
                        new Color(glint, 0.62f));
                }
            }
        }

        private void SetTooltip(string text)
        {
            HudTooltip.Set(_row, text);
        }

        /// <summary>the Fishing row's tooltip: the spot and the range each catch can take.</summary>
        internal static string FishingTooltip(string? spot, double minMs, double maxMs) =>
            $"{(string.IsNullOrWhiteSpace(spot) ? "Fishing" : spot)} · each catch takes {minMs / 1000.0:0.0}-{maxMs / 1000.0:0.0} s";

        /// <summary>The bar's position as a share of its range (the native bar counts in the timer's own units).</summary>
        private double BarFraction()
        {
            double span = _bar.MaxValue - _bar.MinValue;
            return span > 0 ? (_bar.Value - _bar.MinValue) / span : 0;
        }

        private void ShowElapsed(double fraction)
        {
            if (!_timed) return;
            int tenths = (int)Math.Floor(Math.Clamp(fraction, 0, 1) * _seconds * 10 + 1e-6);
            if (tenths == _shownTenths) return;
            _shownTenths = tenths;
            ModMenuSkin.SetText(_metric, $"{tenths / 10.0:0.0}/{_seconds:0.0} s");
        }

        private void Detach()
        {
            Running.Remove(this);
            if (Running.Count == 0) _lastFrameUsec = 0;
            _timed = false;
            _shownTenths = -1;
            if (_action != null)
            {
                _action = null;
                _timer = null;
                _bar.Indeterminate = false;
                _bar.ProcessMode = Node.ProcessModeEnum.Disabled;
                SyncSmoothCanvasVisibility();
            }
            if (_stop != null)
            {
                _stop.Disabled = true;
                _stop.TooltipText = _stop.AccessibilityName;
            }
        }

        private static string FormatMetricText(ActionComponent action, TickTimer? timer)
        {
            if (action.QueueStop) return "Finishing";
            if (timer?.IsPaused == true) return "Paused";
            if (timer?.IsRunning != true) return "Active";
            double seconds = Math.Max(0, timer.WaitTime / 1000.0);
            double elapsed = Math.Clamp(timer.Progress, 0, 1) * seconds;
            return $"{elapsed:0.0}/{seconds:0.0} s";
        }
    }
}
