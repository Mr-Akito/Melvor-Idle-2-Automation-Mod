#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>The mod's version, shown in the Mod Menu and the log, and the game build it was verified against.</summary>
    internal static class ModVersion
    {
        internal const string Number = "1.0.0";
        internal const string Name = "";
        internal const string VerifiedSteamBuild = "27559172";
        /// <summary>SHA-256 of GamesByMalcs.Melvor2.dll in the verified Steam build.</summary>
        internal const string VerifiedGameAssembly = "DE76D7E447CA080229CAEB2C31643B0693E57104BAD68782E332354BC58080F8";

        internal static string Display => string.IsNullOrWhiteSpace(Name) ? $"v{Number}" : $"v{Number} · {Name}";

        /// <summary>Null until checked; true when the running game matches the build this version was verified on.</summary>
        internal static bool? GameVerified { get; private set; }

        /// <summary>
        /// When running against an unverified game build, run in reduced safe mode (disable automated spending and auto-selling).
        /// Can also be forced in tests without altering disk files.
        /// </summary>
        internal static bool? ForceReducedSafeModeForTest { get; set; }
        internal static bool ReducedSafeMode => ForceReducedSafeModeForTest ?? (GameVerified == false);

        /// <summary>Hashes the game's managed assembly once at startup (a few milliseconds) and records the result.</summary>
        internal static void CheckGameBuild(string? assemblyPath)
        {
            try
            {
                if (string.IsNullOrEmpty(assemblyPath) || !File.Exists(assemblyPath))
                {
                    ModHealth.Record("Game build", true, "game files not readable; build not checked");
                    return;
                }
                using var stream = File.OpenRead(assemblyPath);
                string hash = Convert.ToHexString(SHA256.HashData(stream));
                GameVerified = hash == VerifiedGameAssembly;
                ModHealth.Record("Game build", true, GameVerified == true
                    ? $"Steam build {VerifiedSteamBuild} (verified)"
                    : $"new game build ({hash[..8]}), not verified; safe mode (no spending or selling) active");
                if (ReducedSafeMode)
                    ModNotifications.Post(NoticeLevel.Warning, $"New game build ({hash[..8]}): running in safe mode (no spending or auto-selling).");
                Melvor2MultiSkill.ModLogger.Info($"Mod {Display}; game assembly {hash[..8]} ({(GameVerified == true ? "verified build" : "new build -> reduced safe mode")})");
            }
            catch (Exception ex)
            {
                ModHealth.Record("Game build", true, $"build not checked ({ex.GetType().Name})");
            }
        }
    }
}
