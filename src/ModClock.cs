using System;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// The clock automation timings use (commit locks, boundary-stop timeouts, plan holds, cooldowns).
    /// In the game it is the wall clock. The soak harness runs the game far faster than real time and sets
    /// <see cref="Source"/> to the simulated time, so a 10-second lock lasts 10 game seconds there as well.
    /// Real-time measurements (performance timing, save backups) keep using DateTime.UtcNow.
    /// </summary>
    public static class ModClock
    {
        public static Func<DateTime>? Source { get; set; }

        public static DateTime UtcNow => Source?.Invoke() ?? DateTime.UtcNow;
    }
}
