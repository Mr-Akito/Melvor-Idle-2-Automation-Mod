#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>Full native save GUID, never a name or a transient save source. Legacy files are retained.</summary>
    internal static class CharacterProfiles
    {
        internal static string CanonicalName(string id) => "character-" + id + ".json";
        internal static bool TryFullId(string value, out string id)
        {
            if (value.StartsWith("character-", StringComparison.OrdinalIgnoreCase)) value = value[10..];
            if (Guid.TryParseExact(value, "N", out var guid) && guid != Guid.Empty)
            {
                id = guid.ToString("N");
                return true;
            }
            id = string.Empty;
            return false;
        }

        private static string? LegacySuffix(string stem)
        {
            int split = stem.LastIndexOf('_');
            if (split < 1 || split == stem.Length - 1) return null;
            string suffix = stem[(split + 1)..];
            if (suffix.Length < 16 || suffix.Length > 32 || !suffix.All(Uri.IsHexDigit)) return null;
            // Earlier versions stopped sanitizing the ENTIRE key at 32 chars, including its source prefix.
            return suffix.Length == 32 || stem.Length == 32 ? suffix.ToLowerInvariant() : null;
        }

        internal static string? FindLegacy(string directory, string fullId, out string? warning)
        {
            warning = null;
            if (!Directory.Exists(directory)) return null;
            var files = Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
                .Select(path => new FileInfo(path)).ToArray();
            var fullIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { fullId };
            foreach (var f in files)
            {
                string stem = Path.GetFileNameWithoutExtension(f.Name);
                if (TryFullId(stem, out var exact)) fullIds.Add(exact);
                else if (LegacySuffix(stem) is { Length: 32 } legacy) fullIds.Add(legacy);
            }
            var candidates = new List<(FileInfo File, bool Exact)>();
            foreach (var f in files)
            {
                // Never treat a different canonical profile as a legacy alias.
                string stem = Path.GetFileNameWithoutExtension(f.Name);
                if (stem.StartsWith("character-", StringComparison.OrdinalIgnoreCase)) continue;
                if (TryFullId(stem, out var exact))
                {
                    if (exact == fullId) candidates.Add((f, true));
                    continue;
                }
                var suffix = LegacySuffix(stem);
                if (suffix == null || !fullId.StartsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                if (fullIds.Count(id => id.StartsWith(suffix, StringComparison.OrdinalIgnoreCase)) > 1)
                {
                    warning = "An ambiguous legacy profile alias was ignored; another full save ID shares its prefix.";
                    continue;
                }
                candidates.Add((f, suffix.Length == 32));
            }
            // The user may already have edited the newer source-prefixed profile. Preserve the newest
            // existing values; ties prefer the complete GUID, then a deterministic filename.
            return candidates.OrderByDescending(c => c.File.LastWriteTimeUtc).ThenByDescending(c => c.Exact)
                .ThenBy(c => c.File.Name, StringComparer.OrdinalIgnoreCase).Select(c => c.File.FullName).FirstOrDefault();
        }

        /// <summary>Only for truly new characters, never the deserialization defaults of existing profiles.</summary>
        internal static AutomationSettings Fresh() => new()
        {
            CharacterDefaultsVersion = 1,
            AutomationEnabled = false,
            MultiSkillEnabledOverride = false,
            WorkTowardGuildRanks = false,
            MaintainCombatPrayers = false,
            ManageCombatDarkness = false,
            CraftCombatLanterns = false,
            PreferPermanentLight = false,
            BuryBonesForPrayer = false,
            AutoBurnBlessedFuel = false,
            AutoRefillPrayer = false,
            AutoActivateRareEvents = false,
            RestockHealingFood = false,
            ShowAutomation = false,
            AutoPrepare = false,
            AutoEatEnabled = false,
            KeepOneInBank = false,
            AutoOpenOpenables = false,
            KeepGameOnline = false,
            AutoSellJunk = false,
            AutoSellExtraGear = false,
            FarmingAutoCompostPlant = false,
            RanchingAutoRebuy = false,
            RanchingAutoPet = false,
            RanchingAutoFeed = false,
            RanchingAutoMaintenance = false,
            CombatBestGear = false,
            Farming = new FarmingControls
            {
                Harvest = false, Plant = false, Water = false, Compost = false, GrainMill = false, SourceSeeds = false, BuyUpgrades = false
            },
            Ranching = new RanchingControls
            {
                Pet = false, RestockFeed = false, TreatIllness = false, Repair = false, SourceRepairMaterials = false,
                AllowGold = false, RepairAnyWear = false
            }
        };

        internal static bool RestrictedRole(string id) => id == AutomationConfigStore.ThievingId
            || PullMath.PassiveHelperSkills.Contains(id);

        internal static SkillControls FreshSkill(string id) => new()
        {
            PreferredRole = RestrictedRole(id) ? 1 : 2,
            AllowHelper = id != AutomationConfigStore.ThievingId && id != "MelvorBase:Hitpoints",
            HelperOnly = false,
            AutoLoadout = false,
            UsePotions = false,
            UseOtherConsumables = true,
            AutoEat = false
        };
    }
}

