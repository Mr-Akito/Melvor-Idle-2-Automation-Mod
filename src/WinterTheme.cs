#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace Melvor2MultiSkillMod.Automation
{
    internal enum WinterSurface { Window, Card, Ledge }

    /// <summary>
    /// Decorative winter layers on outer mod windows only. The independent WinterPalette
    /// owns all UI paint, including nested and dynamically created controls.
    /// One frame driver; static frost does not redraw during steady snowfall.
    /// snow falls at three depths in a shared wind and settles on the windows, with icicles, holly and string
    /// lights. Everything is drawn here with vectors and one small generated texture; no artwork is loaded.
    /// </summary>
    internal static class WinterTheme
    {
        private static readonly List<Surface> Surfaces = new();
        private static SceneTree? _driver;
        private static ulong _lastFrame;

        internal static int SurfaceCount => Surfaces.Count;
        internal static bool IsAnimating => _driver != null;

        /// <param name="kind">Windows get everything; a card inside a window gets snow and ice but no lights.</param>
        internal static void Attach(PanelContainer panel, WinterSurface kind = WinterSurface.Window)
        {
            if (panel.GetThemeStylebox("panel") is not StyleBoxFlat) return;
            var surface = new Surface(panel, kind);
            panel.TreeEntered += () =>
            {
                if (!Surfaces.Contains(surface)) Surfaces.Add(surface);
                Refresh();
            };
            panel.TreeExiting += () =>
            {
                Surfaces.Remove(surface);
                if (Surfaces.Count == 0) WinterPalette.SetTarget(null, true);
                else SyncPalette();
                UpdateDriver();
            };
            panel.VisibilityChanged += () =>
            {
                if (panel.IsInsideTree())
                {
                    surface.Refresh();
                    SyncPalette();
                    UpdateDriver();
                }
            };
            if (panel.IsInsideTree())
            {
                Surfaces.Add(surface);
                Refresh();
            }
        }

        internal static void RedrawPaintedSurfaces()
        {
            MelvorNativeChrome.RefreshPalette();
            static void Redraw(Node node)
            {
                if (node is CanvasItem canvas)
                {
                    if (!canvas.IsVisibleInTree()) return;
                    canvas.QueueRedraw();
                }
                foreach (Node child in node.GetChildren()) Redraw(child);
            }
            foreach (var surface in Surfaces)
                if (GodotObject.IsInstanceValid(surface.Panel)) Redraw(surface.Panel);
        }

        private static void SyncPalette()
        {
            var settings = AutomationConfigStore.Settings;
            bool visible = false;
            foreach (var surface in Surfaces)
                if (surface.Panel.IsVisibleInTree()) { visible = true; break; }
            WinterPalette.SetTarget(HudPalette.For(settings.HudTheme, settings.CustomThemeBackground, settings.CustomThemeAccent),
                settings.ReducedMotion || !visible);
        }

        internal static void Refresh()
        {
            SyncPalette();
            foreach (var surface in Surfaces) surface.Refresh();
            UpdateDriver();
        }

        private static void UpdateDriver()
        {
            SceneTree? desired = null;
            foreach (var surface in Surfaces)
                if (surface.NeedsFrame || WinterPalette.Transitioning && surface.Panel.IsVisibleInTree())
                {
                    desired = surface.Panel.GetTree();
                    break;
                }
            if (ReferenceEquals(desired, _driver)) return;
            if (_driver != null && GodotObject.IsInstanceValid(_driver))
                _driver.ProcessFrame -= Frame;
            _driver = desired;
            if (_driver != null)
            {
                _lastFrame = Time.GetTicksUsec();
                _driver.ProcessFrame += Frame;
            }
        }

        // One weather for every window, so a gust crosses the menu and the pins together.
        private static float _time, _blown;
        private static float Wind(float t) => 0.35f + 0.30f * MathF.Sin(t * 0.21f) + 0.18f * MathF.Sin(t * 0.53f + 1.3f)
            + 0.9f * MathF.Pow(Math.Max(0f, MathF.Sin(t * 0.083f + 0.6f)), 6);

        private static void Frame()
        {
            ulong now = Time.GetTicksUsec();
            if (now - _lastFrame < 16000) return;
            float delta = Math.Clamp((now - _lastFrame) / 1000000f, 0, 0.20f);
            _lastFrame = now;
            _time = (_time + delta) % 7200f;
            _blown = (_blown + delta * Wind(_time) * 16f) % 1_000_000f;
            WinterPalette.Advance(delta);
            foreach (var surface in Surfaces)
                if (surface.NeedsFrame) surface.Advance(delta);
            UpdateDriver();
        }

        // ---- One texture with every shape, so each layer is a single batch for the graphics card ----
        private const int Cell = 48, Cells = 5;
        private static ImageTexture? _flakes;
        private static ImageTexture Flakes()
        {
            if (_flakes != null && GodotObject.IsInstanceValid(_flakes)) return _flakes;
            var pixels = new byte[Cell * Cells * Cell * 4];
            for (int shape = 0; shape < Cells; shape++)
                for (int y = 0; y < Cell; y++)
                    for (int x = 0; x < Cell; x++)
                    {
                        float dx = (x + 0.5f) / Cell * 2 - 1, dy = (y + 0.5f) / Cell * 2 - 1, r = MathF.Sqrt(dx * dx + dy * dy);
                        float alpha = shape switch
                        {
                            0 => Smooth(0.92f, 0.55f, r),                                   // a small clear speck
                            1 => MathF.Pow(Math.Max(0, 1 - r / 0.96f), 1.5f),               // close to the eye: large and out of focus
                            2 => Crystal(dx, dy, r, 0.50f, 0.34f),
                            3 => Crystal(dx, dy, r, 0.68f, 0.22f),
                            _ => Smooth(1f, 0.30f, Math.Abs(dy))                            // across a line: soft edges
                        };
                        int at = (y * Cell * Cells + shape * Cell + x) * 4;
                        pixels[at] = pixels[at + 1] = pixels[at + 2] = 255;
                        pixels[at + 3] = (byte)(Math.Clamp(alpha, 0, 1) * 255);
                    }
            using var image = Image.CreateFromData(Cell * Cells, Cell, false, Image.Format.Rgba8, pixels);
            image.GenerateMipmaps(); // flakes are drawn far smaller than the texture
            return _flakes = ImageTexture.CreateFromImage(image);
        }

        private static float Smooth(float outer, float inner, float value)
        {
            float t = Math.Clamp((outer - value) / (outer - inner), 0, 1);
            return t * t * (3 - 2 * t);
        }

        /// <summary>A six-armed crystal: arms along 0, 60 and 120 degrees with two pairs of side branches each.</summary>
        private static float Crystal(float x, float y, float r, float branchAt, float branchLength)
        {
            float angle = MathF.Atan2(y, x), sector = MathF.PI / 3;
            angle -= sector * MathF.Round(angle / sector);
            float along = r * MathF.Cos(angle), across = Math.Abs(r * MathF.Sin(angle));
            float line = along is > 0 and < 0.94f ? Smooth(0.085f, 0.035f, across) : 0;
            foreach (float root in new[] { branchAt * 0.62f, branchAt })
            {
                // A branch leaves the arm at 60 degrees.
                float bx = along - root, by = across, length = bx * 0.5f + by * 0.866f, off = Math.Abs(-bx * 0.866f + by * 0.5f);
                if (length > 0 && length < branchLength * (root == branchAt ? 1f : 0.72f)) line = Math.Max(line, Smooth(0.075f, 0.03f, off));
            }
            return Math.Max(line, Smooth(0.13f, 0.07f, r));
        }

        /// <summary>Collects filled shapes and soft-edged lines and hands them over as one triangle list.</summary>
        private sealed class Ink
        {
            private readonly List<Vector2> _points = new(), _uvs = new();
            private readonly List<Color> _colors = new();
            private readonly List<int> _indices = new();
            private static readonly Vector2 Solid = new(0.5f / Cells, 0.5f);

            private int Add(Vector2 point, Vector2 uv, Color color)
            {
                _points.Add(point); _uvs.Add(uv); _colors.Add(color);
                return _points.Count - 1;
            }

            private void Quad(int a, int b, int c, int d)
            {
                _indices.Add(a); _indices.Add(b); _indices.Add(c); _indices.Add(a); _indices.Add(c); _indices.Add(d);
            }

            /// <summary>The area between two edges with the same number of points.</summary>
            internal void Band(ReadOnlySpan<Vector2> upper, ReadOnlySpan<Vector2> lower, Color color)
            {
                for (int i = 0; i < upper.Length; i++)
                {
                    int at = Add(upper[i], Solid, color); Add(lower[i], Solid, color);
                    if (i > 0) Quad(at - 2, at, at + 1, at - 1);
                }
            }

            internal void Triangle(Vector2 a, Vector2 b, Vector2 c, Color color)
            {
                _indices.Add(Add(a, Solid, color)); _indices.Add(Add(b, Solid, color)); _indices.Add(Add(c, Solid, color));
            }

            internal void Line(Vector2 a, Vector2 b, Color color, float width)
            {
                Vector2 along = b - a;
                if (along.LengthSquared() < 0.0001f) return;
                along = along.Normalized();
                Vector2 side = new Vector2(-along.Y, along.X) * (width * 0.5f + 0.6f);
                const float u = 4.5f / Cells;
                int at = Add(a - side, new Vector2(u, 0), color); Add(b - side, new Vector2(u, 0), color);
                Add(b + side, new Vector2(u, 1), color); Add(a + side, new Vector2(u, 1), color);
                Quad(at, at + 1, at + 2, at + 3);
            }

            internal void Path(ReadOnlySpan<Vector2> points, Color color, float width)
            {
                for (int i = 1; i < points.Length; i++) Line(points[i - 1], points[i], color, width);
            }

            /// <summary>A round dot (cell 0) or a soft glow (cell 1).</summary>
            internal void Dot(Vector2 at, float radius, Color color, int cell = 0)
            {
                // The disc in the texture reaches full strength at about 0.74 of the cell.
                float half = cell == 0 ? radius / 0.74f : radius, left = cell / (float)Cells, right = (cell + 1) / (float)Cells;
                int first = Add(at + new Vector2(-half, -half), new Vector2(left, 0), color); Add(at + new Vector2(half, -half), new Vector2(right, 0), color);
                Add(at + new Vector2(half, half), new Vector2(right, 1), color); Add(at + new Vector2(-half, half), new Vector2(left, 1), color);
                Quad(first, first + 1, first + 2, first + 3);
            }

            internal void Flush(Control target)
            {
                if (_indices.Count > 0)
                    RenderingServer.CanvasItemAddTriangleArray(target.GetCanvasItem(), CollectionsMarshal.AsSpan(_indices), CollectionsMarshal.AsSpan(_points),
                        CollectionsMarshal.AsSpan(_colors), CollectionsMarshal.AsSpan(_uvs), ReadOnlySpan<int>.Empty, ReadOnlySpan<float>.Empty, Flakes().GetRid(), -1);
                _points.Clear(); _uvs.Clear(); _colors.Clear(); _indices.Clear();
            }
        }
        // Drawing happens on one thread, one layer at a time, so every surface shares it.
        private static readonly Ink Brush = new();

        private sealed class Surface
        {
            private const int MaxFlakes = 96;
            private const float PileSeconds = 240f;
            internal readonly PanelContainer Panel;
            private readonly WinterSurface _kind;
            private readonly Control? _snow;
            private readonly Control _frost;
            private readonly Control? _lights;
            private readonly bool _originalClip;
            private float _amount;
            private bool _frostPainted;
            private bool _met;
            private bool _target;
            private bool _reduced;
            private float _snowShare = 1f;
            private bool _frostOn = true;
            private bool _lightsOn = true;
            private float _pile = 0.55f, _drawnPile = -1f, _sinceLights;
            private readonly float _seed;
            private readonly float[] _flakeDepth;
            private readonly float[] _flakeX0;
            private readonly float[] _flakeY0;
            private readonly float[] _flakeSway;
            internal bool NeedsFrame => Panel.IsInsideTree() && Panel.IsVisibleInTree() && !_reduced
                && (_target ? _amount < 1f || _kind != WinterSurface.Ledge && (_snowShare > 0 || _lightsOn && _lights != null) || _frostOn && _pile < 1f
                    : _amount > 0f);

            internal Surface(PanelContainer panel, WinterSurface kind)
            {
                Panel = panel;
                _kind = kind;
                _originalClip = panel.ClipContents;
                _seed = (panel.GetInstanceId() % 997) / 997f;
                uint seedScaled = (uint)(_seed * 65535);
                int count = kind == WinterSurface.Ledge ? 0 : MaxFlakes;
                _flakeDepth = new float[count]; _flakeX0 = new float[count]; _flakeY0 = new float[count]; _flakeSway = new float[count];
                for (int i = 0; i < count; i++)
                {
                    uint key = (uint)(i + 1) * 97U + seedScaled * 17U;
                    _flakeDepth[i] = Hash01(key + 11U);
                    _flakeSway[i] = Hash01(key + 29U);
                    _flakeX0[i] = Hash01(key + 47U);
                    _flakeY0[i] = Hash01(key + 71U);
                }
                if (kind != WinterSurface.Ledge)
                {
                    _snow = Layer("WinterSnowOverlay", clip: true);
                    _snow.TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps;
                    _snow.Draw += DrawSnow;
                    _snow.Resized += () => { if (_snow.Visible) _snow.QueueRedraw(); };
                    panel.AddChild(_snow);
                }
                _frost = Layer("WinterFrostOverlay", clip: false);
                _frost.TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps;
                _frost.Draw += DrawFrost;
                _frost.Resized += () => { if (_frost.Visible) _frost.QueueRedraw(); };
                panel.AddChild(_frost);
                if (kind == WinterSurface.Window)
                {
                    _lights = Layer("WinterLightsOverlay", clip: false);
                    _lights.TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps;
                    _lights.Draw += DrawLights;
                    panel.AddChild(_lights);
                }
            }

            private static Control Layer(string name, bool clip) => new()
            {
                Name = name,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = Vector2.Zero,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                ClipContents = clip,
                Visible = false
            };

            internal void Refresh()
            {
                var settings = AutomationConfigStore.Settings;
                _target = settings.HudTheme == HudThemes.Glacier;
                _snowShare = settings.SnowDensity / 100f;
                _frostOn = settings.FrostEdges;
                _lightsOn = settings.HolidayLights;
                bool motionChanged = _reduced != settings.ReducedMotion;
                _reduced = settings.ReducedMotion;
                if (_reduced || _kind == WinterSurface.Ledge) _pile = 1f;
                // A card built while the theme is already on arrives with its snow instead of fading it in again.
                bool arriving = !_met && _kind == WinterSurface.Ledge && !WinterPalette.Transitioning;
                _met = true;
                if (!Panel.IsVisibleInTree() || _reduced || arriving)
                {
                    Apply(_target ? 1 : 0);
                    if (motionChanged && _target) _snow?.QueueRedraw();
                    return;
                }
                if (_target || _amount > 0) Show();
            }

            /// <summary>Shows the layers that are switched on and paints the still ones once they can be seen.</summary>
            private void Show()
            {
                if (_snow != null) _snow.Visible = _snowShare > 0;
                _frost.Visible = _frostOn;
                if (_lights != null)
                {
                    if (_lights.Visible != _lightsOn) { _lights.Visible = _lightsOn; _lights.QueueRedraw(); }
                    _lights.Modulate = new Color(1, 1, 1, _amount);
                }
                _frost.Modulate = new Color(1, 1, 1, _amount);
                // Nothing is drawn at zero strength, so it only counts as painted above it (lost the ice on pins here).
                if (_frostOn && _amount > 0 && !_frostPainted) { _frostPainted = true; _frost.QueueRedraw(); }
            }

            internal void Advance(float delta)
            {
                if (!NeedsFrame) return;
                float next = Mathf.MoveToward(_amount, _target ? 1 : 0, delta / 0.40f);
                if (next != _amount) Apply(next);
                if (_amount <= 0) return;
                if (_snowShare > 0) _snow?.QueueRedraw();
                if (_frostOn && _pile < 1f && _target)
                {
                    // Snow settles on the ledges over a few minutes; the still layer is redrawn in small steps only.
                    _pile = Math.Min(1f, _pile + delta / PileSeconds);
                    if (_pile - _drawnPile >= 0.03f || _pile >= 1f) _frost.QueueRedraw();
                }
                if (_lights == null || !_lightsOn) return;
                _sinceLights += delta;
                if (_sinceLights < 0.03f) return; // about 30 pictures a second are plenty for a twinkle
                _sinceLights = 0;
                _lights.QueueRedraw();
            }

            private void Apply(float amount)
            {
                bool changed = _amount != amount;
                _amount = amount;
                if (amount <= 0)
                {
                    if (Panel.ClipContents != _originalClip) Panel.ClipContents = _originalClip;
                    if (_snow != null) _snow.Visible = false;
                    if (_lights != null) _lights.Visible = false;
                    _frost.Visible = false; _frostPainted = false;
                    return;
                }
                Show();
                if (changed && _snowShare > 0) _snow?.QueueRedraw();
            }

            private static float Fract(float x) => x - MathF.Floor(x);
            private static Vector2 Direction(float radians) => new(MathF.Cos(radians), MathF.Sin(radians));

            // Independent scrambled offsets (not two complementary golden-ratio sequences).
            // This avoids rows/diagonal streaks of particles and needs no per-frame random objects.
            private static float Hash01(uint x)
            {
                unchecked
                {
                    x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15;
                    x *= 0x846ca68bU; x ^= x >> 16;
                    return (x & 0x00ffffffU) / 16777216f;
                }
            }

            /// <summary>Smooth hills between 0 and 1 along a ledge.</summary>
            private float Hills(float x, float width)
            {
                float at = x / width + _seed * 40f;
                int cell = (int)MathF.Floor(at);
                float t = at - cell;
                t = t * t * (3 - 2 * t);
                uint salt = (uint)(_seed * 9973f);
                return Mathf.Lerp(Hash01((uint)(cell + 1000) * 31U + salt), Hash01((uint)(cell + 1001) * 31U + salt), t);
            }

            private void DrawFrost()
            {
                if (_amount <= 0 || !Panel.IsVisibleInTree()) return;
                var size = Panel.Size;
                if (size.X < 24 || size.Y < 24) return;
                _drawnPile = _pile;
                // The overlay is laid out in the content box. Offset to the actual outer rim, so the snow lies on the
                // window's edge and hangs over it instead of covering text.
                Vector2 origin = -_frost.Position;
                float left = origin.X, right = origin.X + size.X, top = origin.Y, bottom = origin.Y + size.Y;
                bool window = _kind == WinterSurface.Window, ledge = _kind == WinterSurface.Ledge;

                if (!ledge)
                {
                    Color glaze = new(0.62f, 0.86f, 1, 0.22f);
                    Brush.Line(new Vector2(left + 1.5f, top + 6), new Vector2(left + 1.5f, bottom - 6), glaze, 2);
                    Brush.Line(new Vector2(right - 1.5f, top + 6), new Vector2(right - 1.5f, bottom - 6), glaze, 2);
                    float fern = Math.Clamp(Math.Min(size.X, size.Y) * 0.09f, 8, window ? 30 : 11);
                    Crystals(new Vector2(left + 3, bottom - 3), -0.62f, fern, 0.55f);
                    Crystals(new Vector2(left + 3, bottom - 3), -1.25f, fern * 0.8f, 0.45f);
                    Crystals(new Vector2(right - 3, bottom - 3), MathF.PI + 0.62f, fern, 0.55f);
                    Crystals(new Vector2(right - 3, bottom - 3), MathF.PI + 1.25f, fern * 0.8f, 0.45f);
                    if (window) Bank(left + 1, right - 1, bottom - 1);
                    Drift(new Vector2(left + 1, bottom - 1), 1, window ? 34 : 18, window ? 9 : 5);
                    Drift(new Vector2(right - 1, bottom - 1), -1, window ? 26 : 14, window ? 7 : 4);
                    Icicles(left, right, top, window);
                }
                SnowCap(left, right, top, window ? 7.5f : ledge ? 3.2f : 4.6f, window ? 5.5f : ledge ? 2.4f : 3.8f);
                if (window) Holly(new Vector2(left + 5, top + 1), 1f);
                Brush.Flush(_frost);
            }

            private static Vector2[] _upper = new Vector2[262], _lower = new Vector2[262], _shade = new Vector2[262];
            /// <summary>Snow lying on the top edge: soft mounds above it and rounded lips hanging over it.</summary>
            private void SnowCap(float left, float right, float top, float above, float below)
            {
                float width = right - left;
                int steps = Math.Clamp((int)(width / 3.5f), 10, 260), count = steps + 1;
                float grown = 0.35f + 0.65f * _pile;
                for (int i = 0; i <= steps; i++)
                {
                    float u = i / (float)steps, x = left - 1.5f + (width + 3) * u;
                    float round = MathF.Sqrt(Math.Clamp(Math.Min(u, 1 - u) * width / 11f, 0, 1));
                    float hill = 0.35f + 0.65f * (0.7f * Hills(x, 46f) + 0.3f * Hills(x + 777, 15f));
                    float lip = MathF.Pow(0.5f + 0.5f * MathF.Sin(x * 0.155f + _seed * 20 + 2.2f * Hills(x, 60f)), 1.6f) * (0.35f + 0.65f * Hills(x + 311, 34f));
                    float lower = top + 1.4f + (0.8f + below * lip) * grown * round;
                    _upper[i] = new Vector2(x, top + 1f - above * hill * grown * round);
                    _lower[i] = new Vector2(x, lower);
                    _shade[i] = new Vector2(x, lower + 1.3f * round);
                }
                ReadOnlySpan<Vector2> upper = _upper.AsSpan(0, count), under = _lower.AsSpan(0, count);
                Brush.Band(under, _shade.AsSpan(0, count), new Color(0.03f, 0.08f, 0.14f, 0.34f));
                Brush.Band(upper, under, new Color("#f3f9ff"));
                // A cool underside and a bright crest give the mounds volume.
                Brush.Path(under, new Color("#a9cbe4"), 1.2f);
                Brush.Path(upper, new Color(1, 1, 1, 0.95f), 0.9f);
                for (int i = 0; i < (int)(width / 38f); i++)
                {
                    int at = 2 + (int)(Hash01((uint)i * 53U + (uint)(_seed * 7919f)) * (steps - 4));
                    Brush.Dot(upper[at].Lerp(under[at], 0.45f), 0.6f, new Color(0.60f, 0.82f, 1, 0.85f));
                }
            }

            private void Icicles(float left, float right, float top, bool window)
            {
                float width = right - left, longest = (window ? 13f : 7.5f) * (0.45f + 0.55f * _pile);
                int count = Math.Clamp((int)(width / (window ? 30f : 34f)), 3, 26);
                for (int i = 0; i < count; i++)
                {
                    uint key = (uint)i * 71U + (uint)(_seed * 6151f);
                    float x = left + 9 + (width - 18) * (i + 0.15f + 0.7f * Hash01(key)) / count;
                    // Longer near the corners, short over the title.
                    float side = MathF.Pow(Math.Abs((x - left) / width * 2 - 1), 1.5f);
                    float length = longest * (0.30f + 0.70f * side) * (0.55f + 0.45f * Hash01(key + 9U)), half = 1.1f + length * 0.09f;
                    float y = top + 1.5f;
                    Brush.Triangle(new Vector2(x - half, y), new Vector2(x + half, y), new Vector2(x + 0.3f, y + length + 2), new Color(0.70f, 0.90f, 1, 0.62f));
                    Brush.Line(new Vector2(x - half * 0.35f, y), new Vector2(x + 0.1f, y + length * 0.86f), new Color(1, 1, 1, 0.75f), 0.7f);
                }
            }

            /// <summary>Snow blown into a bottom corner.</summary>
            private void Drift(Vector2 corner, int side, float width, float height)
            {
                float grown = 0.4f + 0.6f * _pile;
                for (int i = 0; i <= 10; i++)
                {
                    float u = i / 10f;
                    _upper[i] = corner + new Vector2(side * width * u, -height * grown * MathF.Pow(1 - u, 1.8f) * (0.9f + 0.1f * MathF.Sin(u * 9 + _seed * 6)));
                    _lower[i] = new Vector2(_upper[i].X, corner.Y);
                }
                Brush.Band(_upper.AsSpan(0, 11), _lower.AsSpan(0, 11), new Color(0.94f, 0.975f, 1, 0.92f));
            }

            /// <summary>A low bank along the bottom rim, inside the window's margin so it never reaches the content.</summary>
            private void Bank(float left, float right, float bottom)
            {
                int steps = Math.Clamp((int)((right - left) / 5f), 8, 180);
                float grown = 0.3f + 0.7f * _pile;
                for (int i = 0; i <= steps; i++)
                {
                    float x = left + (right - left) * i / steps;
                    _upper[i] = new Vector2(x, bottom - 1f - (1.2f + 4.2f * Hills(x + 1931, 58f)) * grown);
                    _lower[i] = new Vector2(x, bottom);
                }
                Brush.Band(_upper.AsSpan(0, steps + 1), _lower.AsSpan(0, steps + 1), new Color(0.90f, 0.955f, 1, 0.94f));
                Brush.Path(_upper.AsSpan(0, steps + 1), new Color(1, 1, 1, 0.9f), 0.8f);
            }

            // Window frost is dendritic: branching, tapered fern-like ice crystals at the frame corners.
            private void Crystals(Vector2 root, float radians, float length, float tint)
            {
                Vector2 axis = Direction(radians), endPoint = root + axis * length;
                Color crystal = new(0.82f, 0.95f, 1, tint);
                Brush.Line(root, endPoint, crystal, 1.15f);
                for (int branch = 1; branch <= 4; branch++)
                {
                    float u = branch / 5f;
                    Vector2 node = root + axis * length * u;
                    float branchLength = length * (1 - u) * (0.32f + 0.18f * Fract(_seed + branch * 0.618f + radians));
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector2 tip = node + Direction(radians + side * (0.74f + 0.29f * Fract(_seed + branch * 0.381f))) * branchLength;
                        Brush.Line(node, tip, crystal, 0.75f);
                        Vector2 twig = node.Lerp(tip, 0.58f);
                        Brush.Line(twig, twig + Direction(radians + side * 0.30f) * branchLength * 0.34f, crystal, 0.55f);
                    }
                }
            }

            private void Holly(Vector2 at, float scale)
            {
                foreach (var (angle, length) in new[] { (-0.55f, 15f), (0.42f, 16f), (2.75f, 11f) })
                {
                    Vector2 axis = Direction(angle), across = new(-axis.Y, axis.X);
                    for (int i = 0; i <= 8; i++)
                    {
                        float u = i / 8f;
                        // Holly's spiny edge: every other point stands out.
                        float bulge = MathF.Sin(u * MathF.PI) * length * 0.27f * (i % 2 == 0 ? 0.72f : 1.22f);
                        _upper[i] = at + (axis * length * u - across * bulge) * scale;
                        _lower[i] = at + (axis * length * u + across * bulge) * scale;
                    }
                    Brush.Band(_upper.AsSpan(0, 9), _lower.AsSpan(0, 9), new Color(angle > 1 ? "#1f6b3a" : "#2b8a4b"));
                    Brush.Line(at + axis * 2 * scale, at + axis * length * 0.86f * scale, new Color("#8fd6a2"), 0.8f);
                }
                foreach (var (x, y) in new[] { (-1.5f, 2.2f), (3.2f, 3.4f), (1.4f, -1.6f) })
                {
                    var berry = at + new Vector2(x, y) * scale;
                    Brush.Dot(berry, 2.7f * scale, new Color("#8f1420"));
                    Brush.Dot(berry, 2.2f * scale, new Color("#e0323f"));
                    Brush.Dot(berry + new Vector2(-0.8f, -0.8f) * scale, 0.7f * scale, new Color(1, 0.86f, 0.86f, 0.95f));
                }
            }

            private static readonly Color[] Bulbs = { new("#ff5a5a"), new("#ffd35c"), new("#5fe08a"), new("#5fb8ff"), new("#ff9b4a"), new("#d88bff") };
            private static readonly Color Wire = new("#0c2a1c"), Socket = new("#17402c");
            /// <summary>
            /// How bright a bulb is (0 to about 1) and how strongly it sparkles right now. Every bulb has its own rhythm of 1.8 to
            /// 3.8 seconds; in each round it flashes, dips almost dark, or just glows, at a random moment. Bulbs never flash together,
            /// and one bulb flashes at most once per round, so the string twinkles without flickering.
            /// </summary>
            internal static (float Glow, float Spark) Twinkle(uint bulb, float time)
            {
                float own = Hash01(bulb * 37U + 5U), period = 1.8f + 2f * own, at = time / period + own * 7f;
                uint round = (uint)Math.Max(0, (int)MathF.Floor(at));
                float moment = Fract(at) * period - Hash01(bulb * 131U + round * 977U) * (period - 0.85f);
                float roll = Hash01(bulb * 53U + round * 619U + 17U);
                float glow = 0.46f + 0.12f * MathF.Sin(time * (0.8f + own) + own * 6.28f);
                if (moment is < 0 or > 0.85f || roll > 0.88f) return (glow, 0);
                // A quick rise and a slower fade.
                float pulse = moment < 0.12f ? moment / 0.12f : 1 - (moment - 0.12f) / 0.73f;
                pulse *= pulse;
                return roll < 0.66f ? (glow + (1f - glow) * pulse, pulse) : (glow * (1 - 0.85f * pulse), 0);
            }

            /// <summary>Colored lights on a wire that swags along the top edge, twinkling at random.</summary>
            private void DrawLights()
            {
                if (_lights == null || _amount <= 0 || !Panel.IsVisibleInTree()) return;
                var size = Panel.Size;
                if (size.X < 90) return;
                Vector2 origin = -_lights.Position;
                float left = origin.X + 24, right = origin.X + size.X - 8, y = origin.Y + 2.5f;
                int bulbs = Math.Clamp((int)((right - left) / 25f), 4, 34), spans = Math.Max(1, bulbs / 4);
                float span = (right - left) / spans;
                float Sag(float x) { float u = Fract((x - left) / span); return 6.2f * 4 * u * (1 - u); }
                for (int i = 0; i <= spans * 8; i++) _upper[i] = new Vector2(left + span * i / 8f, y + (i % 8 == 0 ? 0 : Sag(left + span * i / 8f)));
                Brush.Path(_upper.AsSpan(0, spans * 8 + 1), Wire, 0.9f);
                float time = _reduced ? 0 : _time;
                for (int i = 0; i < bulbs; i++)
                {
                    float x = left + (right - left) * (i + 0.5f) / bulbs;
                    var at = new Vector2(x, y + Sag(x) + 2.6f);
                    Color color = Bulbs[i % Bulbs.Length];
                    var (glow, spark) = _reduced ? (0.8f, 0f) : Twinkle((uint)i + (uint)(_seed * 4093f), time);
                    Brush.Dot(at, 7f + 4f * glow + 5f * spark, new Color(color, 0.05f + 0.34f * glow + 0.22f * spark), cell: 1);
                    Brush.Line(new Vector2(at.X, at.Y - 3.8f), new Vector2(at.X, at.Y - 1.6f), Socket, 1.8f);
                    Color lit = color.Darkened(0.60f * (1 - glow)).Lerp(Colors.White, 0.35f * spark);
                    Brush.Dot(at, 2.5f, lit);
                    Brush.Dot(at + new Vector2(0, 1.3f), 1.7f, lit);
                    Brush.Dot(at + new Vector2(-0.8f, -0.6f), 0.8f, new Color(1, 1, 1, 0.20f + 0.65f * glow));
                    if (spark < 0.05f) continue;
                    // A small four-pointed glint at the height of the flash.
                    Color glint = new(color.Lerp(Colors.White, 0.7f), 0.85f * spark);
                    float reach = 2.5f + 5.5f * spark;
                    Brush.Line(at - new Vector2(reach, 0), at + new Vector2(reach, 0), glint, 0.5f);
                    Brush.Line(at - new Vector2(0, reach), at + new Vector2(0, reach), glint, 0.5f);
                }
                Brush.Flush(_lights);
            }

            private void DrawSnow()
            {
                if (_snow == null || _amount <= 0 || !Panel.IsVisibleInTree()) return;
                Vector2 size = _snow.Size;
                if (size.X < 8 || size.Y < 8) return;
                int flakes = Math.Max(1, (int)Math.Ceiling(Math.Clamp((int)(size.X * size.Y / 4600), 9, MaxFlakes) * _snowShare));
                float time = _reduced ? 0 : _time, drift = _reduced ? 0 : _blown;
                float tall = Math.Max(40f, size.Y + 16), wide = Math.Max(40f, size.X + 24);
                var texture = Flakes();
                for (int i = 0; i < flakes; i++)
                {
                    float depth = _flakeDepth[i], sway = _flakeSway[i];
                    // From far to near: many small slow specks, soft flakes, crystals, and a few large ones out of focus.
                    int shape; float radius, speed, alpha;
                    if (depth < 0.46f) { shape = 0; radius = 0.9f + depth * 1.5f; speed = 13 + depth * 20; alpha = 0.36f + depth * 0.4f; }
                    else if (depth < 0.72f) { shape = 1; radius = 2.6f + (depth - 0.46f) * 7f; speed = 24 + (depth - 0.46f) * 40; alpha = 0.62f; }
                    else if (depth < 0.94f) { shape = 2 + (i & 1); radius = 4.2f + (depth - 0.72f) * 13f; speed = 32 + (depth - 0.72f) * 60; alpha = 0.50f; }
                    else { shape = 1; radius = 8f + (depth - 0.94f) * 80f; speed = 54 + (depth - 0.94f) * 180; alpha = 0.20f; }
                    float near = speed / 40f;
                    float y = Fract(_flakeY0[i] + time * speed / tall) * tall - 8;
                    float x = Fract(_flakeX0[i] + (drift * near + (3 + 5 * near) * MathF.Sin(time * (0.45f + sway * 0.8f) + i * 1.7f)) / wide) * wide - 12;
                    // Flakes melt away before the bottom edge instead of vanishing on it.
                    alpha *= _amount * Math.Clamp((size.Y - y) / 26f, 0, 1) * (0.86f + 0.14f * MathF.Sin(time * 1.7f + i));
                    if (alpha <= 0.01f) continue;
                    if (shape >= 2)
                    {
                        _snow.DrawSetTransform(new Vector2(x, y), sway * 6.28f + time * (sway - 0.5f) * 0.9f);
                        _snow.DrawTextureRectRegion(texture, new Rect2(-radius, -radius, radius * 2, radius * 2),
                            new Rect2(shape * Cell, 0, Cell, Cell), new Color(0.94f, 0.975f, 1, alpha));
                        _snow.DrawSetTransform(Vector2.Zero);
                    }
                    else
                        _snow.DrawTextureRectRegion(texture, new Rect2(x - radius, y - radius, radius * 2, radius * 2),
                            new Rect2(shape * Cell, 0, Cell, Cell), new Color(0.94f, 0.975f, 1, alpha));
                }
            }
        }
    }
}
