#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using Melvor2MultiSkill;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// Native Melvor Idle 2 visual chrome: dark espresso / glacier slate header plaques,
    /// subtle carved-stone panel texture overlay when the game pack is mounted,
    /// sharp 1 px bevel highlights, and structured section header bars.
    /// </summary>
    internal static class MelvorNativeChrome
    {
        private const string PanelTexturePath = "res://Assets/UI/Textures/Combat/TEX_Combat_21.png";
        private const string CardTexturePath = "res://Assets/UI/Textures/Combat/TEX_Combat_22.png";
        private static readonly Color WarmFrameTint = new(new Color("#e6ddd0"), 0.52f);
        private static readonly Color WarmSpec = new(0.95f, 0.89f, 0.78f, 0.16f);
        private static readonly Color WarmBottomShade = new(0.02f, 0.02f, 0.02f, 0.28f);

        private static Texture2D? _panelTexture;
        private static bool _panelTextureLoaded;
        private static Texture2D? _cardTexture;
        private static bool _cardTextureLoaded;
        private static readonly List<NinePatchRect> FramePatches = new();

        internal static Texture2D? TryLoadPanelTexture()
        {
            if (_panelTextureLoaded && (_panelTexture == null || GodotObject.IsInstanceValid(_panelTexture)))
                return _panelTexture;
            _panelTextureLoaded = true;
            _panelTexture = TryLoadTexture(PanelTexturePath);
            return _panelTexture;
        }

        internal static Texture2D? TryLoadCardTexture()
        {
            if (_cardTextureLoaded && (_cardTexture == null || GodotObject.IsInstanceValid(_cardTexture)))
                return _cardTexture;
            _cardTextureLoaded = true;
            _cardTexture = TryLoadTexture(CardTexturePath);
            return _cardTexture;
        }

        private static Texture2D? TryLoadTexture(string path)
        {
            try
            {
                if (ResourceLoader.Exists(path))
                    return ResourceLoader.Load<Texture2D>(path);
            }
            catch
            {
                // Standalone verification environments do not mount Melvor2.exe.
            }
            return null;
        }

        /// <summary>
        /// Wraps the top window title bar inside a solid dark charcoal header strip modeled after
        /// Melvor Idle 2's native panel headers (#2d2623 / #213950 in Glacier Winter).
        /// </summary>
        internal static PanelContainer WrapHeaderChrome(Control header)
        {
            var bar = new PanelContainer
            {
                Name = "MelvorHeaderChrome",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            bar.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedStyledBox(
                ModMenuSkin.HeaderSurface, ModMenuSkin.Border,
                radius: ModMenuSkin.ShellRadius, horizontal: 10, vertical: 7, bottomBorder: 2, leftBorder: 1));
            bar.AddChild(header);
            return bar;
        }

        /// <summary>
        /// Builds a structured Melvor-style section heading band (warm gold / glacial accent bar,
        /// bold title text, and subtle bottom hairline divider).
        /// </summary>
        internal static PanelContainer MakeSectionHeaderBand(string title, bool window = false)
        {
            var band = new PanelContainer
            {
                Name = "MelvorSectionHeader",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            // A plain heading over a hairline: sections already sit in their own card, so the title needs no box.
            var underline = ModMenuSkin.SharedStyledBox(Colors.Transparent, ModMenuSkin.SectionDividerBorder,
                radius: 0, horizontal: 2, vertical: 3, bottomBorder: 1, leftBorder: 0);
            underline.BorderWidthTop = underline.BorderWidthRight = 0;
            // Pinned windows keep a filled title bar: it is the only bar they have, and the part that is dragged.
            band.AddThemeStyleboxOverride("panel", window ? ModMenuSkin.SharedStyledBox(ModMenuSkin.HeaderSurface, ModMenuSkin.SectionDividerBorder,
                radius: ModMenuSkin.InsetRadius, horizontal: 9, vertical: 5, bottomBorder: 1, leftBorder: 3) : underline);
            var row = ModMenuSkin.Row(8);
            var label = ModMenuSkin.Label(title, 15, ModMenuSkin.Text, strong: true);
            label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(label);
            band.AddChild(row);
            return band;
        }

        internal static string ReadSectionTitle(VBoxContainer section)
        {
            if (section.GetChildCount() == 0) return "";
            var first = section.GetChild(0);
            if (first is Label direct) return direct.Text;
            if (first is PanelContainer band && band.GetChildCount() > 0 && band.GetChild(0) is HBoxContainer row
                && row.GetChildCount() > 0 && row.GetChild(0) is Label bandLabel)
                return bandLabel.Text;
            return "";
        }

        /// <summary>
        /// Attaches a subtle non-layout carved-stone Melvor texture frame (when PCK is mounted)
        /// plus a crisp 1 px top highlight and grounded bottom edge onto outer HUD windows.
        /// </summary>
        internal static void AttachWindowBevel(PanelContainer panel, int cornerRadius = 2)
        {
            if (!GodotObject.IsInstanceValid(panel)) return;
            if (panel.GetNodeOrNull<Control>("MelvorBevelOverlay") != null) return;

            var overlay = new Control
            {
                Name = "MelvorBevelOverlay",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = Vector2.Zero,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };

            if (TryLoadPanelTexture() is { } frameTex)
            {
                var patch = new NinePatchRect
                {
                    Name = "MelvorPanelFrame",
                    Texture = frameTex,
                    PatchMarginLeft = 10,
                    PatchMarginRight = 10,
                    PatchMarginTop = 10,
                    PatchMarginBottom = 10,
                    DrawCenter = false,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    CustomMinimumSize = Vector2.Zero,
                    SelfModulate = CurrentFrameTint()
                };
                patch.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
                FramePatches.Add(patch);
                patch.TreeExiting += () => FramePatches.Remove(patch);
                overlay.AddChild(patch);
                overlay.Resized += () =>
                {
                    if (!GodotObject.IsInstanceValid(patch)) return;
                    patch.Position = -overlay.Position;
                    patch.Size = panel.Size;
                };
            }

            overlay.Draw += () => DrawWindowBevel(panel, overlay, cornerRadius);
            overlay.Resized += () => { if (overlay.Visible) overlay.QueueRedraw(); };
            panel.AddChild(overlay);
        }

        internal static void RefreshPalette()
        {
            Color tint = CurrentFrameTint();
            for (int i = FramePatches.Count - 1; i >= 0; i--)
            {
                var patch = FramePatches[i];
                if (!GodotObject.IsInstanceValid(patch))
                {
                    FramePatches.RemoveAt(i);
                    continue;
                }
                if (patch.SelfModulate != tint) patch.SelfModulate = tint;
            }
        }

        private static Color CurrentFrameTint() =>
            WinterPalette.Amount > 0 && WinterPalette.Palette is { } palette ? palette.FrameTint : WarmFrameTint;

        private static void DrawWindowBevel(PanelContainer panel, Control bevel, int cornerRadius)
        {
            if (!panel.IsVisibleInTree()) return;
            Vector2 size = panel.Size;
            float inset = Math.Max(cornerRadius + 2f, 4f);
            if (size.X <= inset * 2f + 6f || size.Y < 20f) return;

            var palette = WinterPalette.Amount > 0 ? WinterPalette.Palette : null;
            Vector2 origin = -bevel.Position;
            float left = origin.X + inset;
            float right = origin.X + size.X - inset;

            // Crisp top inner specular rim and bottom shadow inside the outer border.
            bevel.DrawLine(new Vector2(left, origin.Y + 2f), new Vector2(right, origin.Y + 2f),
                palette?.Spec ?? WarmSpec, 1f, true);
            bevel.DrawLine(new Vector2(left, origin.Y + size.Y - 2f), new Vector2(right, origin.Y + size.Y - 2f),
                palette?.BottomShade ?? WarmBottomShade, 1f, true);
        }
    }
}
