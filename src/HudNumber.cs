#nullable enable
using System;

namespace Melvor2MultiSkillMod.Automation
{
    internal static class HudNumber
    {
        internal static string Format(long value) => Format(value, AutomationConfigStore.Settings.CompactNumbers);

        internal static string Format(long value, bool compact)
        {
            if (!compact || value is > -1000 and < 1000) return $"{value:N0}";
            double absolute = Math.Abs((double)value);
            if (absolute >= 999_950_000_000) return $"{value / 1e12:0.#}T";
            if (absolute >= 999_950_000) return $"{value / 1e9:0.#}B";
            if (absolute >= 999_950) return $"{value / 1e6:0.#}M";
            return $"{value / 1e3:0.#}K";
        }
    }
}
