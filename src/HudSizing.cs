using System;
using System.Collections.Generic;
using Godot;
using Melvor2MultiSkillMod.Automation;

namespace Melvor2MultiSkill
{
    internal static class HudSizing
    {
        internal const float MinimumWidth = 380f;
        internal const float PreferredWidth = 492f;
        internal const float HeaderHeight = 224f;
        internal static readonly int[] ScaleChoices = { 0, 90, 100, 110, 125, 150, 175, 200 };

        internal static float Scale(Vector2 viewport, float pixelsPerUnit, int dpi, int percent)
        {
            float desired = percent > 0 ? percent / 100f : Math.Clamp(dpi / 96f, 1f, 2.5f);
            float fit = Math.Min(viewport.X / (MinimumWidth + 20f), viewport.Y / (HeaderHeight + 170f));
            return Math.Min(desired / Math.Max(0.1f, pixelsPerUnit), fit);
        }

        internal static Vector2 ClampPosition(Vector2 position, Vector2 viewport, Vector2 size)
        {
            return new Vector2(
                Math.Clamp(position.X, 0, Math.Max(0, viewport.X - size.X)),
                Math.Clamp(position.Y, 0, Math.Max(0, viewport.Y - size.Y)));
        }

        // The expanded outer window is sized only from the viewport and user scale.
        // Its tab headers and page content share this budget; they never add to it.
        internal static float ExpandedHeight(Vector2 viewport, float scale) =>
            Math.Min(viewport.Y / scale, HeaderHeight + 12f + ContentHeight(viewport, scale));

        internal static float ContentHeight(Vector2 viewport, float scale)
        {
            return Math.Clamp(viewport.Y / scale - HeaderHeight - 30f, 140f, 580f);
        }
    }

    internal enum HudIcon
    {
        Check,
        Down,
        Minimize,
        Stop,
        Pause,
        Play,
        Open,
        Coin,
        Spark,
        Heart,
        Pin,
        Copy,
        SwitchOn,
        SwitchOff,
        SliderThumb,
        EmptyCircle,
        SelectedCircle,
        Right,
        Left,
        Close,
        SwitchOnDisabled,
        SwitchOffDisabled,
        SwitchOnMirrored,
        SwitchOffMirrored,
        SwitchOnDisabledMirrored,
        SwitchOffDisabledMirrored,
        Helper
    }

    internal static class HudIcons
    {
        // Icons are drawn at twice their layout size, so they stay sharp at the 150-200% menu scales used on 4K screens.
        private const int Density = 2, Oversample = 4;
        private sealed record PaletteIcon(ImageTexture Texture, HudIcon Icon, Color Color, int Width, int Height, byte[] Coverage);
        private static readonly Dictionary<(HudIcon, Color, int, int), PaletteIcon> Cache = new();
        private static readonly Dictionary<ulong, PaletteIcon> ByTexture = new();

        internal static Texture2D Get(HudIcon icon, Color color)
        {
            int width = IsToggle(icon) ? 50 : icon == HudIcon.SliderThumb ? 24 : 18;
            int height = IsToggle(icon) ? 26 : icon == HudIcon.SliderThumb ? 24 : 18;
            return GetSized(icon, color, width, height);
        }

        /// <summary>The same icon laid out at another size; it follows theme changes like the original.</summary>
        internal static Texture2D? AtSize(Texture2D texture, int width, int height) =>
            ByTexture.TryGetValue(texture.GetInstanceId(), out var entry) ? GetSized(entry.Icon, entry.Color, width, height) : null;

        private static Texture2D GetSized(HudIcon icon, Color color, int width, int height)
        {
            var key = (icon, color, width, height);
            if (Cache.TryGetValue(key, out var existing)) return existing.Texture;
            // The shape is rasterized once; a theme change only colours the stored coverage again.
            byte[] coverage = IsToggle(icon) ? Array.Empty<byte>() : Rasterize(icon, width, height);
            using var image = Colored(icon, color, width, height, coverage);
            var texture = ImageTexture.CreateFromImage(image);
            texture.SetSizeOverride(new Vector2I(width, height));
            var entry = new PaletteIcon(texture, icon, color, width, height, coverage);
            Cache[key] = entry;
            ByTexture[texture.GetInstanceId()] = entry;
            return texture;
        }

        internal static void RefreshPalette()
        {
            // Uploads new pixels into the same textures: no layout or theme notifications.
            foreach (var entry in Cache.Values)
            {
                using var image = Colored(entry.Icon, entry.Color, entry.Width, entry.Height, entry.Coverage);
                RenderingServer.Texture2DUpdate(entry.Texture.GetRid(), image, 0);
            }
            // Animation frames are only pixels; draw them again in the new colours when next needed.
            Array.Clear(Frames);
        }

        private static bool IsToggle(HudIcon icon) => icon is HudIcon.SwitchOn or HudIcon.SwitchOff or HudIcon.SwitchOnDisabled or HudIcon.SwitchOffDisabled
            or HudIcon.SwitchOnMirrored or HudIcon.SwitchOffMirrored or HudIcon.SwitchOnDisabledMirrored or HudIcon.SwitchOffDisabledMirrored;

        private static byte[] Rasterize(HudIcon icon, int width, int height)
        {
            int w = width * Density, h = height * Density;
            float unitX = (icon == HudIcon.SliderThumb ? 24f : 18f) / (w * Oversample), unitY = (icon == HudIcon.SliderThumb ? 24f : 18f) / (h * Oversample);
            var coverage = new byte[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < Oversample; sy++)
                        for (int sx = 0; sx < Oversample; sx++)
                            if (IsStroke(icon, new Vector2((x * Oversample + sx + 0.5f) * unitX, (y * Oversample + sy + 0.5f) * unitY))) hits++;
                    coverage[y * w + x] = (byte)(hits * 255 / (Oversample * Oversample));
                }
            return coverage;
        }

        private static Image Colored(HudIcon icon, Color baseColor, int width, int height, byte[] coverage)
        {
            int w = width * Density, h = height * Density;
            var pixels = new byte[w * h * 4];
            if (!IsToggle(icon))
            {
                Color color = WinterPalette.IconPaint(baseColor);
                byte r = (byte)color.R8, g = (byte)color.G8, b = (byte)color.B8;
                for (int i = 0; i < coverage.Length; i++)
                {
                    pixels[i * 4] = r; pixels[i * 4 + 1] = g; pixels[i * 4 + 2] = b;
                    pixels[i * 4 + 3] = (byte)(coverage[i] * color.A);
                }
                return Image.CreateFromData(w, h, false, Image.Format.Rgba8, pixels);
            }
            bool selected = icon is HudIcon.SwitchOn or HudIcon.SwitchOnDisabled or HudIcon.SwitchOnMirrored or HudIcon.SwitchOnDisabledMirrored;
            bool disabled = icon is HudIcon.SwitchOnDisabled or HudIcon.SwitchOffDisabled or HudIcon.SwitchOnDisabledMirrored or HudIcon.SwitchOffDisabledMirrored;
            bool mirrored = icon is HudIcon.SwitchOnMirrored or HudIcon.SwitchOffMirrored or HudIcon.SwitchOnDisabledMirrored or HudIcon.SwitchOffDisabledMirrored;
            return SwitchImage(width, height, selected ? 1f : 0f, disabled, mirrored);
        }

        /// <summary>number of moves between off (0) and on (this value) for an animated switch.</summary>
        internal const int SwitchSteps = 9;
        private static readonly ImageTexture?[] Frames = new ImageTexture?[SwitchSteps + 1];

        internal static Texture2D SwitchFrame(int step)
        {
            step = Math.Clamp(step, 0, SwitchSteps);
            if (Frames[step] is { } ready && GodotObject.IsInstanceValid(ready)) return ready;
            using var image = SwitchImage(50, 26, step / (float)SwitchSteps, false, false);
            var texture = ImageTexture.CreateFromImage(image);
            texture.SetSizeOverride(new Vector2I(50, 26));
            return Frames[step] = texture;
        }

        private static Image SwitchImage(int width, int height, float on, bool disabled, bool mirrored)
        {
            int w = width * Density, h = height * Density;
            var pixels = new byte[w * h * 4];
            var palette = WinterPalette.Palette;
            Color knob = palette?.SwitchKnob ?? ModMenuSkin.Muted.Lerp(ModMenuSkin.Text, on);
            Color track = (palette?.SwitchOff ?? NormalSwitchOff).Lerp(palette?.SwitchOn ?? ModMenuSkin.ActiveBtnBorder, on);
            if (disabled) { knob = knob.Darkened(0.30f); track = track.Darkened(0.30f); }
            var center = new Vector2(9 + 16 * on, 9);
            float stepX = 34f / (w * Oversample), stepY = 18f / (h * Oversample);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int onTrack = 0, onKnob = 0;
                    for (int sy = 0; sy < Oversample; sy++)
                        for (int sx = 0; sx < Oversample; sx++)
                        {
                            var point = new Vector2((x * Oversample + sx + 0.5f) * stepX, (y * Oversample + sy + 0.5f) * stepY);
                            if (mirrored) point.X = 34 - point.X;
                            if (Distance(point, new Vector2(9, 9), new Vector2(25, 9)) >= 8) continue;
                            onTrack++;
                            if (point.DistanceTo(center) <= 5.5f) onKnob++;
                        }
                    if (onTrack == 0) continue;
                    var color = track.Lerp(knob, onKnob / (float)onTrack);
                    int i = (y * w + x) * 4;
                    pixels[i] = (byte)color.R8; pixels[i + 1] = (byte)color.G8; pixels[i + 2] = (byte)color.B8;
                    pixels[i + 3] = (byte)(onTrack * 255 / (Oversample * Oversample));
                }
            return Image.CreateFromData(w, h, false, Image.Format.Rgba8, pixels);
        }

        private static bool IsStroke(HudIcon icon, Vector2 p)
        {
            bool Line(float x1, float y1, float x2, float y2) =>
                Distance(p, new Vector2(x1, y1), new Vector2(x2, y2)) < 0.9f;
            return icon switch
            {
                HudIcon.SliderThumb => p.DistanceTo(new Vector2(12, 12)) <= 9,
                HudIcon.Check => Line(3.5f, 9f, 7f, 12.5f) || Line(7f, 12.5f, 14.5f, 5.5f),
                HudIcon.EmptyCircle => Math.Abs(p.DistanceTo(new Vector2(9, 9)) - 5.5f) < 0.9f,
                HudIcon.SelectedCircle => Math.Abs(p.DistanceTo(new Vector2(9, 9)) - 5.5f) < 0.9f
                    || p.DistanceTo(new Vector2(9, 9)) < 2.7f,
                HudIcon.Right => Line(7, 4.5f, 11.5f, 9) || Line(11.5f, 9, 7, 13.5f),
                HudIcon.Left => Line(11.5f, 4.5f, 7, 9) || Line(7, 9, 11.5f, 13.5f),
                HudIcon.Close => Line(5.5f, 5.5f, 12.5f, 12.5f) || Line(5.5f, 12.5f, 12.5f, 5.5f),
                HudIcon.Down => Line(4.5f, 7f, 9f, 11.5f) || Line(9f, 11.5f, 13.5f, 7f),
                HudIcon.Minimize => Line(4f, 9f, 14f, 9f),
                HudIcon.Stop => Line(5f, 5f, 13f, 5f) || Line(13f, 5f, 13f, 13f) ||
                                Line(13f, 13f, 5f, 13f) || Line(5f, 13f, 5f, 5f),
                HudIcon.Pause => Line(6.6f, 4.8f, 6.6f, 13.2f) || Line(11.4f, 4.8f, 11.4f, 13.2f),
                HudIcon.Play => p.X >= 5.5f && p.X <= 13.5f && Math.Abs(p.Y - 9f) <= (13.5f - p.X) * 0.58f,
                HudIcon.Open => Line(4.5f, 13.5f, 13.5f, 4.5f) || Line(7.5f, 4.5f, 13.5f, 4.5f) ||
                                Line(13.5f, 4.5f, 13.5f, 10.5f),
                HudIcon.Coin => Math.Abs(p.DistanceTo(new Vector2(9f, 9f)) - 6.3f) < 0.85f || Line(9f, 6f, 9f, 12f),
                HudIcon.Heart => Line(9, 14, 3.7f, 8.3f) || Line(3.7f, 8.3f, 3.7f, 5.8f)
                    || Line(3.7f, 5.8f, 6.4f, 3.8f) || Line(6.4f, 3.8f, 9, 6.2f)
                    || Line(9, 6.2f, 11.6f, 3.8f) || Line(11.6f, 3.8f, 14.3f, 5.8f)
                    || Line(14.3f, 5.8f, 14.3f, 8.3f) || Line(14.3f, 8.3f, 9, 14),
                HudIcon.Pin => Math.Abs(p.DistanceTo(new Vector2(9f, 5.6f)) - 2.9f) < 0.9f || Line(4.8f, 9.6f, 13.2f, 9.6f)
                    || Line(6.6f, 7.4f, 6.6f, 9.6f) || Line(11.4f, 7.4f, 11.4f, 9.6f) || Line(9f, 9.6f, 9f, 16f),
                HudIcon.Copy => Line(6.2f, 5.8f, 13.8f, 5.8f) || Line(13.8f, 5.8f, 13.8f, 14.5f)
                    || Line(13.8f, 14.5f, 6.2f, 14.5f) || Line(6.2f, 14.5f, 6.2f, 5.8f)
                    || Line(3.8f, 3.2f, 11.2f, 3.2f) || Line(3.8f, 3.2f, 3.8f, 11.5f),
                HudIcon.Spark => Line(9f, 2.8f, 9f, 15.2f) || Line(2.8f, 9f, 15.2f, 9f) ||
                                 Line(5.6f, 5.6f, 12.4f, 12.4f) || Line(5.6f, 12.4f, 12.4f, 5.6f),
                // Helper mode: a life ring (outer and inner circle joined by four diagonal bands).
                HudIcon.Helper => Math.Abs(p.DistanceTo(new Vector2(9f, 9f)) - 6.6f) < 0.85f
                    || Math.Abs(p.DistanceTo(new Vector2(9f, 9f)) - 3.1f) < 0.8f
                    || p.DistanceTo(new Vector2(9f, 9f)) is > 3.1f and < 6.6f
                        && Math.Abs(Math.Abs(p.X - 9f) - Math.Abs(p.Y - 9f)) < 1.25f,
                _ => false
            };
        }

        private static readonly Color NormalSwitchOff = new("#3a332f");

        private static float Distance(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 segment = end - start;
            float fraction = Math.Clamp((point - start).Dot(segment) / segment.LengthSquared(), 0f, 1f);
            return point.DistanceTo(start + fraction * segment);
        }
    }
}
