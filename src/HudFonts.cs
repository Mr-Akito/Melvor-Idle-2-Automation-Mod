#nullable enable
using System;
using System.IO;
using Godot;
using Melvor2MultiSkill;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// the menu's two font faces (regular and strong). Every label uses these two objects, so choosing another font
    /// changes their contents and all text follows. "Handwritten" reads fonts/handwritten.ttf from the mod folder; it is the
    /// player's own file and is not built into the mod. Characters it lacks come from a matching symbol font.
    /// </summary>
    internal static class HudFonts
    {
        internal const string Standard = "standard", Handwritten = "handwritten";
        private const string SymbolResource = "Melvor2MultiSkill.HandwrittenSymbols.ttf";

        private static FontVariation? _regular, _strong;
        private static Font? _standardRegular, _standardStrong;
        private static FontFile? _hand, _symbols;
        private static bool _tried;
        private static string _shown = "";

        internal static FontVariation Regular => Valid(ref _regular);
        internal static FontVariation Strong => Valid(ref _strong);
        private static FontVariation Valid(ref FontVariation? font) =>
            font != null && GodotObject.IsInstanceValid(font) ? font : font = new FontVariation();

        internal static string Normalize(string? id) => string.Equals(id, Handwritten, StringComparison.OrdinalIgnoreCase) ? Handwritten : Standard;

        internal static string HandwrittenPath =>
            Path.Combine(ModController.ModDirectory.Length > 0 ? ModController.ModDirectory : ModBootstrap.ModDir, "fonts", "handwritten.ttf");

        internal static bool HandwrittenAvailable => LoadHand() != null;

        internal static void SetStandard(Font regular, Font strong)
        {
            (_standardRegular, _standardStrong) = (regular, strong);
            _shown = "";
            Apply();
        }

        /// <summary>Shows the font from the settings (the standard one when the handwritten file is missing or unreadable).</summary>
        internal static void Apply()
        {
            if (_standardRegular == null || _standardStrong == null) return;
            string wanted = AutomationConfigStore.Settings.HudFont == Handwritten && LoadHand() != null ? Handwritten : Standard;
            if (_shown == wanted) return;
            _shown = wanted;
            if (wanted == Standard)
            {
                Copy(_standardRegular, Regular);
                Copy(_standardStrong, Strong);
                return;
            }
            // The font has one weight: a little extra ink for small text, more for headings.
            Hand(Regular, 0.12f);
            Hand(Strong, 0.55f);
        }

        private static void Hand(FontVariation target, float ink)
        {
            target.SetBlockSignals(true);
            target.BaseFont = _hand;
            target.OpentypeFeatures = new Godot.Collections.Dictionary();
            target.VariationOpentype = new Godot.Collections.Dictionary();
            target.VariationEmbolden = ink;
            var fallbacks = new Godot.Collections.Array<Font>();
            if (_symbols != null) fallbacks.Add(new FontVariation { BaseFont = _symbols, VariationEmbolden = ink });
            fallbacks.Add(_standardRegular!);
            target.Fallbacks = fallbacks;
            target.SetBlockSignals(false);
            target.EmitChanged();
        }

        /// <summary>Makes one variation look exactly like another font (a variation of a variation would lose its settings).</summary>
        private static void Copy(Font source, FontVariation target)
        {
            target.SetBlockSignals(true);
            if (source is FontVariation variation)
            {
                target.BaseFont = variation.BaseFont;
                target.OpentypeFeatures = variation.OpentypeFeatures;
                target.VariationOpentype = variation.VariationOpentype;
                target.VariationEmbolden = variation.VariationEmbolden;
                target.VariationTransform = variation.VariationTransform;
                target.VariationFaceIndex = variation.VariationFaceIndex;
                target.SpacingGlyph = variation.SpacingGlyph;
                target.SpacingSpace = variation.SpacingSpace;
                target.SpacingTop = variation.SpacingTop;
                target.SpacingBottom = variation.SpacingBottom;
                target.Fallbacks = variation.Fallbacks;
            }
            else
            {
                target.BaseFont = source;
                target.OpentypeFeatures = new Godot.Collections.Dictionary();
                target.VariationOpentype = new Godot.Collections.Dictionary();
                target.VariationEmbolden = 0;
                target.Fallbacks = new Godot.Collections.Array<Font>();
            }
            target.SetBlockSignals(false);
            target.EmitChanged();
        }

        private static FontFile? LoadHand()
        {
            if (_tried) return _hand;
            _tried = true;
            try
            {
                string path = HandwrittenPath;
                if (!File.Exists(path) || new FileInfo(path).Length is < 1000 or > 20_000_000) return null;
                var font = Make(File.ReadAllBytes(path));
                // A damaged file loads as an empty font: use it only if it can really write.
                if (!font.HasChar('A') || !font.HasChar('a') || !font.HasChar('0') || font.GetStringSize("Aa0").X < 4)
                {
                    ModLogger.Warn("fonts/handwritten.ttf could not be used; the menu keeps its standard font.");
                    return null;
                }
                using var stream = typeof(HudFonts).Assembly.GetManifestResourceStream(SymbolResource);
                if (stream != null)
                {
                    using var bytes = new MemoryStream();
                    stream.CopyTo(bytes);
                    _symbols = Make(bytes.ToArray());
                    // It holds signs only, so the engine would take it for a font without Latin and pick the standard font's
                    // signs instead whenever a text also has letters.
                    _symbols.SetScriptSupportOverride("Latn", true);
                }
                _hand = font;
            }
            catch (Exception ex) { ModLogger.Warn($"The handwritten font could not be read: {ex.Message}"); }
            return _hand;
        }

        private static FontFile Make(byte[] data) => new() { Data = data, Oversampling = 2f, Hinting = TextServer.Hinting.None };
    }
}
