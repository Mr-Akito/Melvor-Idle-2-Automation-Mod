#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using Godot;

namespace Melvor2MultiSkill;

internal static class HudTooltip
{
    private sealed class TooltipContent
    {
        public string Text = string.Empty;
    }

    private static readonly ConditionalWeakTable<Control, TooltipContent> Content = new();

    internal static void Set(Control owner, string text)
    {
        if (!Content.TryGetValue(owner, out var content))
        {
            content = new TooltipContent();
            Content.Add(owner, content);
            owner.MouseEntered += () => Refresh(owner, content.Text);
        }
        if (content.Text == text && owner.TooltipText.Length > 0) return;
        content.Text = text;
        Refresh(owner, text);
    }

    private static void Refresh(Control owner, string text)
    {
        float width = 360;
        if (owner.IsInsideTree())
        {
            float scale = Math.Abs(owner.GetGlobalTransformWithCanvas().Scale.X);
            width = Math.Min(width, Math.Max(1, owner.GetViewportRect().Size.X - 28) / Math.Max(0.1f, scale));
        }
        string wrapped = Wrap(text, owner.GetThemeFont("font", "TooltipLabel"), owner.GetThemeFontSize("font_size", "TooltipLabel"), width);
        if (owner.TooltipText != wrapped) owner.TooltipText = wrapped;
    }

    internal static string Wrap(string text, Font font, int fontSize, float width)
    {
        if (text.Length == 0) return text;
        var lines = text.Replace("\r", "").Split('\n');
        if (Array.TrueForAll(lines, line => font.GetStringSize(line, fontSize: fontSize).X <= width)) return text;

        var wrapped = new List<string>();
        foreach (string line in lines)
        {
            if (font.GetStringSize(line, fontSize: fontSize).X <= width)
            {
                wrapped.Add(line);
                continue;
            }
            using var paragraph = new TextParagraph
            {
                Width = width,
                BreakFlags = TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive
            };
            paragraph.AddString(line, font, fontSize);
            // Godot reports code point offsets, while .NET string slicing uses UTF-16 code units.
            var offsets = new List<int> { 0 };
            foreach (Rune rune in line.EnumerateRunes()) offsets.Add(offsets[^1] + rune.Utf16SequenceLength);
            for (int i = 0; i < paragraph.GetLineCount(); i++)
            {
                Vector2I range = paragraph.GetLineRange(i);
                wrapped.Add(line[offsets[range.X]..offsets[range.Y]].Trim());
            }
        }
        return string.Join("\n", wrapped);
    }
}
