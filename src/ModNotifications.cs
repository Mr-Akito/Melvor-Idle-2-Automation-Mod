#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Melvor2MultiSkillMod.Automation
{
    internal enum NoticeLevel { Info, Warning, Error, Off }

    internal static class ModNotifications
    {
        private const int Capacity = 24;
        private static readonly object Gate = new();
        private static readonly List<(NoticeLevel Level, string Text, DateTime At)> Entries = new(Capacity);
        private static int _revision;

        internal static void Post(NoticeLevel level, string text)
        {
            if (text.Length == 0) return;
            if (text.Length > 900) text = text[..899] + "…";
            var now = DateTime.Now;
            lock (Gate)
            {
                if (Entries.Any(entry => entry.Level == level && entry.Text == text
                    && (now - entry.At).TotalMinutes < 2)) return;
                if (Entries.Count == Capacity) Entries.RemoveAt(0);
                Entries.Add((level, text, now));
                _revision++;
            }
        }

        internal static int Revision { get { lock (Gate) return _revision; } }

        internal static string Read(NoticeLevel minimum)
        {
            if (minimum == NoticeLevel.Off) return "";
            lock (Gate)
                return string.Join("\n", Entries.AsEnumerable().Reverse().Where(entry => entry.Level >= minimum).Take(6)
                    .Select(entry => $"{entry.At:t}  {entry.Level} · {entry.Text}"));
        }

        internal static void Reset()
        {
            lock (Gate)
            {
                Entries.Clear();
                _revision++;
            }
        }
    }
}
