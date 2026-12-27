#nullable enable
using System;
using System.Collections.Generic;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// what a combat death changes. The enemy that killed the player is skipped for a cooldown that doubles with
    /// each further death (30 min, 1 h, 2 h, capped at 4 h), and while the deaths are remembered it must also pass a
    /// stricter max-hit check (the safe share of max HP shrinks by a quarter per death, down to half). Pure arithmetic
    /// so the regression suite checks it directly; the per-game record lives in <c>StaticGameCache.CombatDeaths</c>.
    /// </summary>
    public static class CombatDeathPolicy
    {
        public static readonly TimeSpan BaseCooldown = TimeSpan.FromMinutes(30);
        public static readonly TimeSpan MaxCooldown = TimeSpan.FromHours(4);

        /// <summary>A death record older than this is forgotten (the player has likely outgrown the enemy).</summary>
        public static readonly TimeSpan Memory = TimeSpan.FromHours(12);

        public static TimeSpan Cooldown(int deaths)
        {
            if (deaths <= 0) return TimeSpan.Zero;
            double minutes = BaseCooldown.TotalMinutes * Math.Pow(2, Math.Min(10, deaths - 1));
            return TimeSpan.FromMinutes(Math.Min(MaxCooldown.TotalMinutes, minutes));
        }

        /// <summary>Multiplier for the safe max-hit share of the player's HP: 1, 0.75, 0.5, 0.5 …</summary>
        public static double SafetyScale(int deaths) => deaths <= 0 ? 1.0 : Math.Max(0.5, 1.0 - 0.25 * deaths);

        public static bool OnCooldown(CombatDeathRecord? record, DateTime nowUtc) =>
            record != null && nowUtc < record.LastUtc + Cooldown(record.Deaths);

        public static bool Remembered(CombatDeathRecord? record, DateTime nowUtc) =>
            record != null && nowUtc - record.LastUtc < Memory;

        /// <summary>Adds one death to the record (a record past <see cref="Memory"/> starts over).</summary>
        public static CombatDeathRecord Record(CombatDeathRecord? previous, DateTime nowUtc) =>
            new(previous != null && Remembered(previous, nowUtc) ? previous.Deaths + 1 : 1, nowUtc);
    }

    public sealed record CombatDeathRecord(int Deaths, DateTime LastUtc);
}
