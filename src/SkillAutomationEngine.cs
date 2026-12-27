global using Melvor2MultiSkillMod.Automation;
#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Entities.Astrology;
using GamesByMalcs.Melvor2.Entities.Beastcrafting;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Crafting;
using GamesByMalcs.Melvor2.Entities.Farming;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Fletching;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Ranching;
using GamesByMalcs.Melvor2.Entities.Runecrafting;
using GamesByMalcs.Melvor2.Entities.Smithing;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Entities.Woodcutting;

namespace Melvor2MultiSkillMod.Automation
{
    internal sealed record PinnedSkillPosition(float X, float Y);

    internal sealed class PersistedHelperJob
    {
        public string HelperId { get; set; } = string.Empty;
        public string Key { get; set; } = string.Empty;
        public string ItemId { get; set; } = string.Empty;
        public int Batch { get; set; }
        public long Delivered { get; set; }
    }

    internal sealed class AutomationSettings
    {
        internal const int CurrentSchemaVersion = 3;
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        // Additive fields: missing on existing profiles means keep their legacy behavior.
        public int CharacterDefaultsVersion { get; set; }
        /// <summary>set once "Use other consumables" was switched on for every saved skill (had saved it off);
        /// afterwards the player's own choices are kept.</summary>
        public bool OtherConsumablesOnByDefault { get; set; }
        /// <summary>item ids the player turned off under Auto-Bury (empty = every bone/ash may be buried; new items are on).</summary>
        public HashSet<string>? AutoBuryExcludedItems { get; set; } = new(StringComparer.Ordinal);
        public bool? MultiSkillEnabledOverride { get; set; }
        public bool? AutomationEnabled { get; set; }
        public bool IsPaused { get; set; }
        public bool PreviewOnly { get; set; }
        public FocusOrder FocusOrder { get; set; } = FocusOrder.PreferUpgrades;
        public long ProtectedGold { get; set; }
        public bool ApplyGoldFloorToUpgrades { get; set; }
        public bool AllowReservedGoldForNeededItems { get; set; }
        public string? CombatTrainingSkillId { get; set; }
        public Dictionary<string, List<string>> CombatAllowedStances { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Let a non-focused Ranged/Magic skill borrow helpers only when blocked on essential ammo/runes.</summary>
        public bool CombatSupplyHelpers { get; set; }
        /// <summary>Best XP / Most profit skills run Mastery Guild tasks until a rank that unlocks something is reached.</summary>
        public bool WorkTowardGuildRanks { get; set; } = true;
        /// <summary>Knowledge each Astrology constellation is raised to once nothing is left to unlock (Early Access cap 70,000).</summary>
        public int AstrologyKnowledgeGoal { get; set; } = 70000;
        /// <summary>True while combat is paused by the mod's safety or supply checks; survives a restart.</summary>
        public bool CombatHeldByMod { get; set; }
        public bool MaintainCombatPrayers { get; set; } = true;
        public bool ManageCombatDarkness { get; set; } = true;
        public bool CraftCombatLanterns { get; set; } = true;
        public bool PreferPermanentLight { get; set; } = true;
        public int LanternStockTarget { get; set; } = 48;
        public bool UseSlayerContracts { get; set; }
        public bool BuryBonesForPrayer { get; set; } = true;
        public bool AutoBurnBlessedFuel { get; set; }
        /// <summary>unified switch controlling both Auto-Bury and Auto-Burn Blessed Fuel. Null on legacy profiles until migrated.</summary>
        public bool? AutoRefillPrayer { get; set; }
        internal bool PrayerRefillEnabled
        {
            get => AutoRefillPrayer ?? (BuryBonesForPrayer || AutoBurnBlessedFuel);
            set
            {
                AutoRefillPrayer = value;
                BuryBonesForPrayer = value;
                AutoBurnBlessedFuel = value;
            }
        }
        public HashSet<string>? AutoBurnExcludedFuel { get; set; } = new(StringComparer.Ordinal);
        public int PrayerPointTarget { get; set; } = 120;
        public int? CombatEatBelowPercent { get; set; }
        public string? FocusQuestId { get; set; }
        public bool PrepareQuestTurnIns { get; set; }
        /// <summary>submit the Journal quest's turn-ins when ready and move it on.</summary>
        public bool SubmitQuestTurnIns { get; set; }
        /// <summary>clear each unlocked dungeon once when it's safe.</summary>
        public bool ClearDungeonsOnce { get; set; }
        /// <summary>idle skills work toward missing Completion Log items.</summary>
        public bool CompletionistMode { get; set; }
        public bool ReducedMotion { get; set; }
        /// <summary>HUD colour theme id (<see cref="HudThemes"/>).</summary>
        public string HudTheme { get; set; } = HudThemes.Dark;
        /// <summary>The switch legacy settings saved. Kept so old profiles keep their Winter theme and a rollback still reads it.</summary>
        public bool SnowTheme
        {
            get => HudTheme == HudThemes.Glacier;
            set { if (value) HudTheme = HudThemes.Glacier; else if (HudTheme == HudThemes.Glacier) HudTheme = HudThemes.Dark; }
        }
        /// <summary>menu font id (<see cref="HudFonts"/>).</summary>
        public string HudFont { get; set; } = HudFonts.Standard;
        public string CustomThemeBackground { get; set; } = HudThemes.DefaultCustomBackground;
        public string CustomThemeAccent { get; set; } = HudThemes.DefaultCustomAccent;
        // graphics options (Settings > Graphics). ReducedMotion above overrides the motion ones.
        public bool SmoothProgressBars { get; set; } = true;
        public bool HoverEffects { get; set; } = true;
        public bool FrostEdges { get; set; } = true;
        /// <summary>string lights along the windows in the Glacier Winter theme.</summary>
        public bool HolidayLights { get; set; } = true;
        /// <summary>Falling snow in the Glacier theme, percent of the full number of flakes (0 = none).</summary>
        public int SnowDensity { get; set; } = 100;
        /// <summary>How often the open menu refreshes its text, in milliseconds.</summary>
        public int MenuRefreshMs { get; set; } = GraphicsOptions.DefaultRefreshMs;
        /// <summary>Frame limit while the game window is in the background; 0 keeps the game's own limit.</summary>
        public int BackgroundFpsCap { get; set; }
        public bool FocusPlanPinned { get; set; }
        public PinnedSkillPosition? FocusPlanPinPosition { get; set; }
        public bool CompactNumbers { get; set; }
        public NoticeLevel NotificationMinimum { get; set; } = NoticeLevel.Info;
        public bool AutoActivateRareEvents { get; set; } = true;
        public int HudScalePercent { get; set; }
        public bool BuyThievingDistractions { get; set; }
        /// <summary>off (default) = Firemaking bonfires are bought only while Firemaking is the Focus skill.</summary>
        public bool BuyFiremakingBonfires { get; set; }
        /// <summary>GP the automation spent that the game does not record (item upgrading, Agility laps and shortcuts),
        /// per paying skill id, for this character. Shown in Wallet and bank; kept across restarts.</summary>
        public Dictionary<string, long>? GoldSpentLedger { get; set; }
        public bool BuildAgilityShortcuts { get; set; }
        public bool RunPaidAgilityCourses { get; set; }
        public bool RestockHealingFood { get; set; } = true;
        public int FoodStockTarget { get; set; } = 25;
        public FarmingControls? Farming { get; set; }
        public RanchingControls? Ranching { get; set; }
        public Dictionary<string, SkillControls> SkillOptions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public bool ShowAutomation { get; set; } = true;
        public bool AutoPrepare { get; set; } = true;
        public bool AutoEatEnabled { get; set; } = true;
        public bool KeepOneInBank { get; set; } = true;
        public bool AutoOpenOpenables { get; set; } = true;
        public bool KeepGameOnline { get; set; } = true;
        public bool AutoSellJunk { get; set; } = true;
        /// <summary>Buy bank space when 25 or fewer slots are free, whenever the wallet covers it.</summary>
        public bool AutoBuyBankSpace { get; set; }
        public bool AutoSellExtraGear { get; set; } = true;
        public bool AutoSellExcessMats { get; set; } = false;
        // Explicit per-item retention; absent IDs are never sold as excess materials.
        public Dictionary<string, int> AutoSellMaterialReserves { get; set; } = new(StringComparer.Ordinal);
        public bool CombatBaseGearOnly { get; set; }
        public bool FarmingAutoCompostPlant { get; set; } = true;
        public bool RanchingAutoRebuy { get; set; } = true;
        public bool RanchingAutoPet { get; set; } = true;
        public bool RanchingAutoFeed { get; set; } = true;
        public bool RanchingAutoMaintenance { get; set; } = true;
        public string? GearSkillId { get; set; } = null;
        /// <summary>Equip, and ask helpers to make, the best gear for the combat skill being trained (Combat menu).</summary>
        public bool CombatBestGear { get; set; } = true;
        public string? FocusSkillId { get; set; } = null;
        public bool FocusShopUpgrades { get; set; } = false;
        public int AutoSellMode { get; set; } = 0; // 0 = Off, 1 = Need GP (Upgrades/Farm/Ranch), 2 = All Surplus
        public long AutoSellMaxUnitValue { get; set; } = 0; // sell non-recipe unprotected drops <= N GP (0 = Off)
        public int ActiveMenuTab { get; set; } = 0; // Skills, Running, Settings, Farming, Ranching
        public int SkillFilterMode { get; set; } = 0; // 0 = All, 1 = Skilling, 2 = Combat, 3 = Active Only
        public Dictionary<string, bool> AutoSkills { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> SkillManualTargets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> PinnedSkillIds { get; set; } = new();
        public Dictionary<string, PinnedSkillPosition> PinnedSkillPositions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public int StallThresholdMinutes { get; set; } = 5;
        public bool PauseAutomationOnRepeatedErrors { get; set; }
        public Dictionary<string, PersistedHelperJob> ActiveHelperJobs { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    internal sealed class AutomationSkillViewModel
    {
        public string EntityId { get; init; } = string.Empty;
        public string LocalId { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
        public bool IsCombat { get; init; }
        public bool IsUnlocked { get; set; }
        public bool IsEnabled { get; set; }
        public bool IsGearSelected { get; set; }
        public bool IsFocusSelected { get; set; }
        public bool IsFocusSupply { get; set; }
        public bool CanHelp { get; set; }
        /// <summary>Helper mode is in charge (switch on, Auto off): runs only when assigned as a helper.</summary>
        public bool IsHelperMode { get; set; }
        public string HelperDetails { get; set; } = string.Empty;
        public string HelperBlocker { get; set; } = string.Empty;
        public FocusSupplyRequest? SupplyRequest { get; set; }
        public string BudgetStatus { get; set; } = string.Empty;
        public string? ManualTargetKey { get; set; }
        public string ManualTargetLabel { get; set; } = "Auto";
        public int MasteryDone { get; set; }
        public int MasteryTotal { get; set; }
        public string Status { get; set; } = "Off";
        public string UnlockHint { get; set; } = string.Empty;
        public bool IsStalled { get; set; }
        public string StallReason { get; set; } = string.Empty;
        public string Transition { get; set; } = string.Empty;
        public ProgressionState Progression { get; set; }
        public string ProgressionReason { get; set; } = string.Empty;
    }

    internal static class AutomationConfigStore
    {
        private static readonly string ConfigDirectory = Path.GetDirectoryName(typeof(AutomationConfigStore).Assembly.Location) ?? AppContext.BaseDirectory;
        private static readonly string ConfigPath = Path.Combine(ConfigDirectory, "Melvor2MultiSkillMod.automation.json");

        private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
        private static AutomationSettings? _settings;
        private static bool _pendingCharacterIdentity;
        private static HashSet<string> AssignedHelpers = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> QuestHelpers = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> CompletionWorkers = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> GearWorkers = new(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> _lastMigrationNotes = new();

        public static bool DeferAutoOverwrite { get; private set; }
        public static string? ConfigLoadWarning { get; private set; }
        public static string? ConfigSaveWarning { get; private set; }
        public static string? ActiveProfileKey { get; private set; }
        public static string ActiveProfileLabel { get; private set; } = "Global default";
        public static IReadOnlyList<string> LastMigrationNotes => _lastMigrationNotes;

        private static string ActiveConfigPath => string.IsNullOrEmpty(ActiveProfileKey)
            ? ConfigPath
            : Path.Combine(ConfigDirectory, "profiles", CharacterProfiles.TryFullId(ActiveProfileKey, out var id)
                ? CharacterProfiles.CanonicalName(id) : $"{ActiveProfileKey}.json");

        private static readonly System.Reflection.PropertyInfo? SaveIdProp =
            typeof(GamesByMalcs.Melvor2.Saves.SaveManager).GetProperty("ActiveSaveId",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        internal static string ResolveSaveProfileKey(Game? game, out string displayLabel)
        {
            displayLabel = "Global default";
            if (game == null || !game.IsSaveLoaded) return string.Empty;
            try
            {
                if (!GamesByMalcs.Melvor2.Saves.SaveManager.HasActiveSaveId) return string.Empty;
                var rawId = SaveIdProp?.GetValue(null);
                if (rawId is not Guid saveId || saveId == Guid.Empty) return string.Empty;

                string shortId = saveId.ToString("N");
                string charName = string.IsNullOrWhiteSpace(game.CharacterName) ? "Character" : game.CharacterName.Trim();
                displayLabel = $"{charName} ({shortId[..8]})";
                return shortId;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string SanitizeProfileToken(string raw)
        {
            var chars = new char[raw.Length];
            int count = 0;
            for (int i = 0; i < raw.Length && count < 96; i++)
            {
                char ch = raw[i];
                if (char.IsLetterOrDigit(ch) || ch == '-' || ch == '_')
                    chars[count++] = ch;
            }
            return count == 0 ? "save" : new string(chars, 0, count);
        }

        internal static void LoadProfileForGame(Game? game)
        {
            string key = ResolveSaveProfileKey(game, out string label);
            if (game != null && string.IsNullOrEmpty(key))
            {
                // Never execute or persist another account's global settings if native identity is unavailable.
                ActiveProfileKey = null;
                ActiveProfileLabel = "Unidentified character (automation off)";
                _pendingCharacterIdentity = true;
                _settings = CharacterProfiles.Fresh();
                DeferAutoOverwrite = true;
                ConfigLoadWarning = "Save identity unavailable. Automation is off; reload the character before editing settings.";
                ConfigSaveWarning = null;
                _lastMigrationNotes.Clear();
                Melvor2MultiSkill.ModLogger.Info(ConfigLoadWarning);
                return;
            }
            LoadProfileForKey(string.IsNullOrEmpty(key) ? null : key, label);
        }

        internal static void LoadProfileForKey(string? profileKey, string? displayLabel = null)
        {
            bool character = CharacterProfiles.TryFullId(profileKey ?? "", out string fullId);
            string? nextKey = character ? fullId : string.IsNullOrWhiteSpace(profileKey) ? null : SanitizeProfileToken(profileKey);
            string nextLabel = nextKey == null ? "Global default" : (string.IsNullOrWhiteSpace(displayLabel) ? nextKey : displayLabel);
            if (!_pendingCharacterIdentity && string.Equals(ActiveProfileKey, nextKey, StringComparison.OrdinalIgnoreCase) && _settings != null)
            {
                ActiveProfileLabel = nextLabel;
                return;
            }

            _pendingCharacterIdentity = false;
            ActiveProfileKey = nextKey;
            ActiveProfileLabel = nextLabel;
            _settings = null;
            if (character)
                LoadIdentifiedCharacter(fullId);
            else
                _settings = LoadFromPath(ActiveConfigPath, fallbackGlobalPath: nextKey != null ? ConfigPath : null);
            Melvor2MultiSkill.ModLogger.Info($"Automation profile loaded: {ActiveProfileLabel}");
        }

        private static void LoadIdentifiedCharacter(string fullId)
        {
            string path = ActiveConfigPath;
            string? legacy = null;
            string? notice = null;
            try
            {
                if (!File.Exists(path))
                {
                    legacy = CharacterProfiles.FindLegacy(Path.GetDirectoryName(path)!, fullId, out notice);
                    if (legacy != null)
                    {
                        // Copy raw bytes first, without replacing or normalizing any legacy profile.
                        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".migration";
                        try
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                            File.Copy(legacy, tmp, overwrite: false);
                            File.Move(tmp, path, overwrite: false);
                        }
                        finally
                        {
                            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                        }
                        string migrated = $"Preserved existing character settings from {Path.GetFileName(legacy)}; using stable full save ID. Legacy files retained.";
                        notice = string.IsNullOrEmpty(notice) ? migrated : notice + " " + migrated;
                    }
                    else
                    {
                        _settings = CharacterProfiles.Fresh();
                        ConfigLoadWarning = null;
                        ConfigSaveWarning = null;
                        DeferAutoOverwrite = false;
                        _lastMigrationNotes.Clear();
                        SaveCore(userInitiated: false);
                        Melvor2MultiSkill.ModLogger.Info($"Initialized new character profile '{ActiveProfileLabel}' with all automation off.");
                    }
                }
                if (_settings == null)
                {
                    _settings = LoadFromPath(path);
                    if (DeferAutoOverwrite) _settings = CharacterProfiles.Fresh();
                }
                if (!string.IsNullOrEmpty(notice))
                {
                    _lastMigrationNotes.Add(notice);
                    Melvor2MultiSkill.ModLogger.Info(notice);
                    ConfigLoadWarning = string.IsNullOrEmpty(ConfigLoadWarning) ? notice : ConfigLoadWarning + " " + notice;
                }
            }
            catch (Exception ex)
            {
                // A filesystem failure must not redirect writes to another character or the global file.
                _settings = legacy != null && File.Exists(legacy) ? LoadFromPath(legacy) : CharacterProfiles.Fresh();
                if (DeferAutoOverwrite) _settings = CharacterProfiles.Fresh();
                DeferAutoOverwrite = true;
                ConfigLoadWarning = ModHealth.ExplainException("character profile migration", ex)
                    + " Existing profile files retained; automatic saves deferred until a user edit.";
                Melvor2MultiSkill.ModLogger.Error(ConfigLoadWarning);
            }
        }

        internal static void UnloadSaveProfile()
        {
            if (ActiveProfileKey == null && !_pendingCharacterIdentity) return;
            _pendingCharacterIdentity = false;
            ActiveProfileKey = null;
            ActiveProfileLabel = "Global default";
            _settings = null;
        }

        // Read only the already loaded settings: Normalize can ask for the global Multi value while loading.
        internal static bool? ActiveMultiSkillOverride => _pendingCharacterIdentity ? false
            : ActiveProfileKey != null ? _settings?.MultiSkillEnabledOverride : null;

        internal static bool TrySetProfileMultiSkill(bool enabled)
        {
            if (_pendingCharacterIdentity) return true;
            if (ActiveProfileKey == null) return false;
            Settings.MultiSkillEnabledOverride = enabled;
            SaveUserEdit();
            return true;
        }

        internal static string? BackupCorruptConfig(string configPath, string reason)
        {
            try
            {
                if (!File.Exists(configPath)) return null;
                string dir = Path.GetDirectoryName(configPath) ?? ".";
                string stem = Path.GetFileNameWithoutExtension(configPath);
                string ext = Path.GetExtension(configPath);
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
                string backup = Path.Combine(dir, $"{stem}.corrupt-{stamp}{ext}");
                File.Copy(configPath, backup, overwrite: false);
                Melvor2MultiSkill.ModLogger.Error($"Corrupt config '{Path.GetFileName(configPath)}' copied to '{Path.GetFileName(backup)}': {reason}");
                return backup;
            }
            catch (Exception ex)
            {
                Melvor2MultiSkill.ModLogger.Error($"Failed backing up corrupt config '{configPath}': {ex.Message}");
                return null;
            }
        }

        internal const string ThievingId = "MelvorBase:Thieving";
        public static bool AutomationRunning => !_pendingCharacterIdentity && Settings.AutomationEnabled == true && !Settings.PreviewOnly && !Settings.IsPaused;

        /// <summary>whether Auto-Bury may bury (or plan to supply for burying) this item.</summary>
        public static bool AutoBuryAllowed(Item item) => Settings.AutoBuryExcludedItems?.Contains(item.Id) != true;

        public static SkillControls Controls(string id)
        {
            if (!Settings.SkillOptions.TryGetValue(id, out var controls))
                Settings.SkillOptions[id] = controls = Settings.CharacterDefaultsVersion > 0
                    ? CharacterProfiles.FreshSkill(id) : new SkillControls();
            return controls;
        }

        /// <summary>Automation role option index of Helper mode in Details (after Manual, Train independently, Train and help).</summary>
        internal const int HelperModeRole = 3;

        /// <summary>Helper mode is offered for every non-combat skill that can act as a helper. Combat skills, Hitpoints,
        /// Thieving (shares HP with combat and is never drafted as a helper) and the passive Farming/Ranching upkeep skills
        /// keep their own roles.</summary>
        internal static bool SupportsHelperMode(string id) =>
            !string.IsNullOrWhiteSpace(id) && id != "MelvorBase:Hitpoints"
            && !CombatFocusAutomation.CombatIdsSet.Contains(id) && !CharacterProfiles.RestrictedRole(id);

        /// <summary>The Helper mode switch is on (whether or not Auto is also on).</summary>
        internal static bool HelperModeSwitch(string id) =>
            Settings.SkillOptions.TryGetValue(id, out var controls) && controls.HelperMode && SupportsHelperMode(id);

        /// <summary>Helper mode is in charge: the switch is on and Auto is off, so the skill only runs when it is assigned
        /// as a helper and otherwise stays idle.</summary>
        internal static bool IsHelperMode(string id) => !IsSkillEnabled(id) && HelperModeSwitch(id);

        internal static bool ShowsHelperButton(string id) =>
            Settings.SkillOptions.TryGetValue(id, out var controls) && controls.ShowHelperButton && SupportsHelperMode(id);

        internal static void SetHelperMode(string id, bool on)
        {
            if (!SupportsHelperMode(id)) return;
            var controls = Controls(id);
            controls.HelperMode = on;
            if (on) controls.ShowHelperButton = true;
            SaveUserEdit();
        }

        internal static int AutomationRole(string id)
        {
            var controls = Controls(id);
            if (CharacterProfiles.RestrictedRole(id))
                return IsSkillEnabled(id) ? 1 : controls.PreferredRole is 1 ? 1 : 0;
            if (IsHelperMode(id)) return HelperModeRole;
            return IsSkillEnabled(id) ? (controls.AllowHelper ? 2 : 1)
                : controls.PreferredRole is 1 or 2 ? controls.PreferredRole.Value : 0;
        }

        internal static void SetAutomationRole(string id, int option)
        {
            var controls = Controls(id);
            bool restricted = CharacterProfiles.RestrictedRole(id);
            option = Math.Clamp(option, 0, restricted ? 1 : SupportsHelperMode(id) ? HelperModeRole : 2);
            if (option == HelperModeRole)
            {
                // Helper mode: Auto off, helper switch on and its card button shown. The skill's own training stops;
                // a helper action the mod started is finished at its next boundary by the engine (HelperStandby).
                controls.HelperMode = true;
                controls.ShowHelperButton = true;
                controls.HelperOnly = false;
                if (Settings.CharacterDefaultsVersion > 0) controls.PreferredRole = 0;
                SetSkillEnabled(id, false);
                return;
            }
            if (option == 0)
            {
                controls.HelperMode = false;
                controls.ShowHelperButton = false;
            }
            if (Settings.CharacterDefaultsVersion > 0) controls.PreferredRole = option;
            controls.AllowHelper = restricted ? PullMath.PassiveHelperSkills.Contains(id) : option == 2;
            controls.HelperOnly = false;
            SetSkillEnabled(id, option is 1 or 2);
        }

        internal static bool IsNonCombatManual(string id) =>
            !CombatFocusAutomation.CombatIdsSet.Contains(id)
            && !PullMath.PassiveHelperSkills.Contains(id)
            && !IsSkillEnabled(id)
            && !HelperModeSwitch(id);

        public static bool CanHelp(string id)
        {
            if (id == "MelvorBase:Hitpoints" || id.Equals(ThievingId, StringComparison.OrdinalIgnoreCase)) return false;
            var controls = Controls(id);
            if (CharacterProfiles.RestrictedRole(id)) return false;
            return IsSkillEnabled(id) ? controls.AllowHelper : IsHelperMode(id);
        }

        internal static bool CanHelpQuest(string id)
        {
            if (id == "MelvorBase:Hitpoints") return false;
            if (CombatFocusAutomation.CombatIdsSet.Contains(id) || PullMath.PassiveHelperSkills.Contains(id))
                return true;
            return CanHelp(id);
        }

        // Thieving trains on its own like any non-combat skill when Auto is on. It is never a helper (CanHelp), so
        // another skill's plan (e.g. Farming seeds) can't take it over.
        public static bool CanRunIndependently(string id) => IsSkillEnabled(id);
        internal static bool CanHelpGear(string id) => CanHelp(id)
            || (id != ThievingId && id != "MelvorBase:Hitpoints" && Settings.CombatBestGear
                && Settings.AutoPrepare && IsSkillEnabled(id) && PullMath.PassiveHelperSkills.Contains(id));

        public static bool CanAutomate(string id) => CanRunIndependently(id) || IsAssignedHelper(id);
        public static bool IsAssignedHelper(string id) => !IsNonCombatManual(id) && AssignedHelpers.Contains(id) && (CanHelp(id) || QuestHelpers.Contains(id)
            || CompletionWorkers.Contains(id) && IsSkillEnabled(id) || GearWorkers.Contains(id) && CanHelpGear(id));

        public static void SetAssignments(IEnumerable<string> ids)
        {
            AssignedHelpers = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
            QuestHelpers.Clear();
            CompletionWorkers.Clear();
            GearWorkers.Clear();
        }

        internal static void SetQuestAssignments(IReadOnlyDictionary<string, FocusSupplyRequest> requests)
        {
            QuestHelpers.Clear();
            CompletionWorkers.Clear();
            GearWorkers.Clear();
            foreach (var (id, request) in requests)
            {
                if (request.IsQuestWork) QuestHelpers.Add(id);
                if (request.GearPriority && request.GearProjectItem != null) GearWorkers.Add(id);
                if (request.Objective == "Completion Log") CompletionWorkers.Add(id);
            }
        }

        internal static bool IsQuestAssigned(string id) => QuestHelpers.Contains(id);

        private static AutomationSettings Normalize(AutomationSettings settings) =>
            NormalizeWithNotices(settings, recordNotices: false);

        private static AutomationSettings NormalizeWithNotices(AutomationSettings settings, bool recordNotices)
        {
            settings.CombatAllowedStances ??= new(StringComparer.OrdinalIgnoreCase);
            foreach (string id in settings.CombatAllowedStances.Keys.ToArray())
            {
                if (!CombatFocusAutomation.IsPrimaryCombatSkill(id) || settings.CombatAllowedStances[id] == null)
                    settings.CombatAllowedStances.Remove(id);
                else
                {
                    // only one stance can be trained at a time; older settings could hold several. Keep the first.
                    var kept = settings.CombatAllowedStances[id].Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal).ToList();
                    if (kept.Count > 1)
                        Melvor2MultiSkill.ModLogger.Info($"Settings: allowed {id.Split(':')[^1]} stances reduced to one ({kept[0].Split(':')[^1]}); only one stance can be trained at a time.");
                    if (kept.Count == 0) settings.CombatAllowedStances.Remove(id);
                    else settings.CombatAllowedStances[id] = kept.Take(1).ToList();
                }
            }
            bool migrateOccupancy = settings.SchemaVersion < 3;
            if (settings.SchemaVersion < AutomationSettings.CurrentSchemaVersion)
            {
                if (recordNotices)
                    _lastMigrationNotes.Add($"Upgraded settings schema v{settings.SchemaVersion} -> v{AutomationSettings.CurrentSchemaVersion}.");
                settings.SchemaVersion = AutomationSettings.CurrentSchemaVersion;
            }
            else if (settings.SchemaVersion > AutomationSettings.CurrentSchemaVersion && recordNotices)
            {
                _lastMigrationNotes.Add($"Settings schema v{settings.SchemaVersion} is newer than mod v{AutomationSettings.CurrentSchemaVersion}; existing options preserved.");
            }

            settings.AutomationEnabled ??= Melvor2MultiSkill.ModController.MultiSkillEnabled;
            if (settings.AutoRefillPrayer == null)
            {
                bool combined = settings.BuryBonesForPrayer || settings.AutoBurnBlessedFuel;
                settings.PrayerRefillEnabled = combined;
                if (recordNotices && settings.CharacterDefaultsVersion == 0)
                    _lastMigrationNotes.Add($"Combined Auto-Bury and Auto-Burn Blessed Fuel under Auto-Refill Prayer ({(combined ? "on" : "off")}).");
            }
            else if (settings.AutoRefillPrayer is bool activeRefill)
            {
                settings.BuryBonesForPrayer = activeRefill;
                settings.AutoBurnBlessedFuel = activeRefill;
            }
            // Dry run no longer has a switch; a saved Dry run is turned off so automation is not held with no way back.
            if (settings.PreviewOnly)
            {
                settings.PreviewOnly = false;
                if (recordNotices) _lastMigrationNotes.Add("Dry run was on; it no longer has a switch in Settings, so it was turned off.");
            }
            settings.Farming ??= new FarmingControls
            {
                Compost = settings.FarmingAutoCompostPlant,
                Plant = settings.FarmingAutoCompostPlant || (settings.AutoSkills?.GetValueOrDefault("MelvorBase:Farming") == true)
            };
            settings.Ranching ??= new RanchingControls
            {
                Pet = settings.RanchingAutoPet,
                RestockFeed = settings.RanchingAutoFeed,
                TreatIllness = settings.RanchingAutoMaintenance,
                Repair = settings.RanchingAutoMaintenance,
                BuyAnimals = settings.RanchingAutoRebuy && settings.AutoSkills?.GetValueOrDefault("MelvorBase:Ranching") == true
            };
            if (migrateOccupancy && settings.Ranching.FillPercent == 70) settings.Ranching.FillPercent = 100;
            if (settings.Ranching.RepairBelowPercent <= 0) settings.Ranching.RepairBelowPercent = 75;
            if (settings.FocusSkillId == "MelvorBase:Hitpoints") settings.FocusSkillId = null;
            if (settings.GearSkillId == "MelvorBase:Hitpoints") settings.GearSkillId = null;
            // Non-combat worn gear is chosen automatically now; the Gear choice only remains for combat gear projects.
            if (settings.GearSkillId != null && !CombatFocusAutomation.IsPrimaryCombatSkill(settings.GearSkillId)) settings.GearSkillId = null;
            if (!Enum.IsDefined(settings.NotificationMinimum))
            {
                settings.NotificationMinimum = NoticeLevel.Info;
                if (recordNotices) _lastMigrationNotes.Add("Reset invalid notification level to Info.");
            }
            if (settings.ProtectedGold < 0)
            {
                settings.ProtectedGold = 0;
                if (recordNotices) _lastMigrationNotes.Add("Reset negative Protected GP floor to 0.");
            }
            if (settings.AutoSellMaxUnitValue < 0)
            {
                settings.AutoSellMaxUnitValue = 0;
                if (recordNotices) _lastMigrationNotes.Add("Reset negative Auto-sell unit cap to 0.");
            }
            if (!Enum.IsDefined(settings.FocusOrder))
            {
                settings.FocusOrder = FocusOrder.PreferUpgrades;
                if (recordNotices) _lastMigrationNotes.Add("Reset invalid Focus priority to Prefer upgrades.");
            }
            GraphicsOptions.Normalize(settings);
            settings.LanternStockTarget = CombatLighting.ClampTarget(settings.LanternStockTarget);
            int clampedPrayer = Math.Clamp(settings.PrayerPointTarget, 12, 10000);
            if (clampedPrayer != settings.PrayerPointTarget)
            {
                if (recordNotices) _lastMigrationNotes.Add($"Clamped Prayer target {settings.PrayerPointTarget} -> {clampedPrayer}.");
                settings.PrayerPointTarget = clampedPrayer;
            }
            if (settings.CombatEatBelowPercent is { } combatThreshold)
            {
                int clampedEat = Math.Clamp(combatThreshold, 1, 100);
                if (clampedEat != combatThreshold && recordNotices)
                    _lastMigrationNotes.Add($"Clamped Auto-eat threshold {combatThreshold}% -> {clampedEat}%.");
                settings.CombatEatBelowPercent = clampedEat;
            }
            if (!CombatFocusAutomation.IsPrimaryCombatSkill(settings.CombatTrainingSkillId))
                settings.CombatTrainingSkillId = null;
            // One combat training skill at a time (Prayer, Slayer and Hitpoints are separate): keep the selected one if
            // is on, else the first one on, and turn the others off.
            if (settings.AutoSkills != null)
            {
                var onCombat = CombatFocusAutomation.PrimaryCombatIds.Where(id => settings.AutoSkills.GetValueOrDefault(id)).ToList();
                // Keep the training skill if it is on, else the old per-card Gear choice if that is on, else the first.
                string? keep = onCombat.Contains(settings.CombatTrainingSkillId ?? "") ? settings.CombatTrainingSkillId
                    : onCombat.Contains(settings.GearSkillId ?? "") ? settings.GearSkillId : onCombat.FirstOrDefault();
                foreach (string id in onCombat.Where(id => id != keep)) settings.AutoSkills[id] = false;
                if (keep != null) settings.CombatTrainingSkillId = keep;
            }
            // Keep Slayer automation and Slayer contracts synchronized when either is enabled.
            bool slayerAuto = settings.AutoSkills?.TryGetValue(GameIds.Slayer, out bool slayerOn) == true && slayerOn;
            if (slayerAuto || settings.UseSlayerContracts)
            {
                settings.AutoSkills ??= new(StringComparer.OrdinalIgnoreCase);
                settings.AutoSkills[GameIds.Slayer] = true;
                settings.UseSlayerContracts = true;
            }
            settings.PinnedSkillIds = (settings.PinnedSkillIds ?? new()).Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            int beforePins = settings.PinnedSkillPositions?.Count ?? 0;
            settings.PinnedSkillPositions = (settings.PinnedSkillPositions ?? new())
                .Where(entry => entry.Value != null && float.IsFinite(entry.Value.X) && float.IsFinite(entry.Value.Y)
                    && settings.PinnedSkillIds.Contains(entry.Key, StringComparer.OrdinalIgnoreCase))
                .GroupBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group =>
                {
                    var position = group.First().Value;
                    return new PinnedSkillPosition(Math.Clamp(position.X, 0, 1), Math.Clamp(position.Y, 0, 1));
                }, StringComparer.OrdinalIgnoreCase);
            if (recordNotices && settings.PinnedSkillPositions.Count < beforePins)
                _lastMigrationNotes.Add("Dropped invalid pinned skill coordinates.");
            if (settings.FocusPlanPinPosition is { } focusPinPosition)
            {
                if (float.IsFinite(focusPinPosition.X) && float.IsFinite(focusPinPosition.Y))
                    settings.FocusPlanPinPosition = new PinnedSkillPosition(Math.Clamp(focusPinPosition.X, 0, 1), Math.Clamp(focusPinPosition.Y, 0, 1));
                else
                {
                    settings.FocusPlanPinPosition = null;
                    if (recordNotices) _lastMigrationNotes.Add("Dropped invalid Focus Plan pin coordinates.");
                }
            }
            settings.SkillOptions = (settings.SkillOptions ?? new()).Where(kv => kv.Value != null)
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
            settings.AutoBuryExcludedItems = settings.AutoBuryExcludedItems == null
                ? new HashSet<string>(StringComparer.Ordinal)
                : new HashSet<string>(settings.AutoBuryExcludedItems.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.Ordinal);
            settings.AutoBurnExcludedFuel = settings.AutoBurnExcludedFuel == null
                ? new HashSet<string>(StringComparer.Ordinal)
                : new HashSet<string>(settings.AutoBurnExcludedFuel.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.Ordinal);
            if (!settings.OtherConsumablesOnByDefault)
            {
                // one-time switch-on (still low priority: only after the skill's upgrades and Mastery tasks).
                foreach (var skillCtrl in settings.SkillOptions.Values) skillCtrl.UseOtherConsumables = true;
                settings.OtherConsumablesOnByDefault = true;
                if (recordNotices && settings.SkillOptions.Count > 0)
                    Melvor2MultiSkill.ModLogger.Info("Settings: Use other consumables switched on for every skill (new default, low priority).");
            }
            foreach (var (optId, skillCtrl) in settings.SkillOptions)
            {
                bool isPassive = PullMath.PassiveHelperSkills.Contains(optId);
                if (isPassive) skillCtrl.AllowHelper = true;
                if (!SupportsHelperMode(optId))
                {
                    if (recordNotices && skillCtrl.HelperMode)
                        _lastMigrationNotes.Add($"Helper mode is not offered for {optId}; switched it off.");
                    skillCtrl.HelperMode = false;
                    skillCtrl.ShowHelperButton = false;
                }
                else if (skillCtrl.HelperMode) skillCtrl.ShowHelperButton = true;
                if (!skillCtrl.HelperOnly) continue;
                skillCtrl.HelperOnly = false;
                if (recordNotices)
                {
                    _lastMigrationNotes.Add(isPassive
                        ? $"Switched passive skill {optId} from Help only to Manual."
                        : $"Switched {optId} from Help only to Disabled (Manual); disabled non-combat skills never act as helpers.");
                }
            }
            int fixedStall = Math.Clamp(settings.StallThresholdMinutes <= 0 ? 5 : settings.StallThresholdMinutes, 1, 120);
            if (recordNotices && settings.StallThresholdMinutes != fixedStall)
                _lastMigrationNotes.Add($"Adjusted stall alert minutes {settings.StallThresholdMinutes} -> {fixedStall}.");
            settings.StallThresholdMinutes = fixedStall;
            int beforeJobs = settings.ActiveHelperJobs?.Count ?? 0;
            settings.ActiveHelperJobs = (settings.ActiveHelperJobs ?? new())
                .Where(kv => !string.IsNullOrWhiteSpace(kv.Key)
                    && kv.Value != null
                    && !string.IsNullOrWhiteSpace(kv.Value.Key)
                    && !string.IsNullOrWhiteSpace(kv.Value.ItemId)
                    && kv.Value.Batch > 0
                    && kv.Value.Delivered >= 0)
                .GroupBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
            if (recordNotices && settings.ActiveHelperJobs.Count < beforeJobs)
                _lastMigrationNotes.Add("Removed invalid saved helper job entries.");
            // the GP-spent ledger keeps only real skill keys with positive totals (merged case-insensitively).
            if (settings.GoldSpentLedger != null)
            {
                var ledger = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                foreach (var (key, amount) in settings.GoldSpentLedger)
                {
                    if (string.IsNullOrWhiteSpace(key) || amount <= 0 || ledger.Count >= 256) continue;
                    long kept = ledger.GetValueOrDefault(key);
                    ledger[key] = kept >= long.MaxValue - amount ? long.MaxValue : kept + amount;
                }
                settings.GoldSpentLedger = ledger.Count > 0 ? ledger : null;
            }
            return settings;
        }

        public static AutomationSettings Settings
        {
            get
            {
                if (_settings != null) return _settings;
                _settings = Load();
                return _settings;
            }
        }

        private static AutomationSettings Load() =>
            LoadFromPath(ActiveConfigPath, string.IsNullOrEmpty(ActiveProfileKey) ? null : ConfigPath);

        internal static AutomationSettings LoadFromPath(string path, string? fallbackGlobalPath = null)
        {
            DeferAutoOverwrite = false;
            ConfigLoadWarning = null;
            ConfigSaveWarning = null;
            _lastMigrationNotes.Clear();

            string? readPath = File.Exists(path)
                ? path
                : (!string.IsNullOrEmpty(fallbackGlobalPath) && File.Exists(fallbackGlobalPath) ? fallbackGlobalPath : null);
            bool seededFromGlobal = readPath != null && !string.Equals(readPath, path, StringComparison.OrdinalIgnoreCase);

            if (readPath != null)
            {
                try
                {
                    var raw = File.ReadAllText(readPath);
                    int rawSchema = 0;
                    using (var doc = JsonDocument.Parse(raw))
                    {
                        if (doc.RootElement.ValueKind != JsonValueKind.Object)
                            throw new JsonException("Root JSON element must be an object.");
                        if (doc.RootElement.TryGetProperty(nameof(AutomationSettings.SchemaVersion), out var verEl)
                            && verEl.TryGetInt32(out int parsedVer))
                        {
                            rawSchema = parsedVer;
                        }
                    }

                    var loaded = JsonSerializer.Deserialize<AutomationSettings>(raw);
                    if (loaded != null)
                    {
                        loaded.SchemaVersion = rawSchema;
                        loaded.AutoSkills = loaded.AutoSkills != null
                            ? new Dictionary<string, bool>(loaded.AutoSkills, StringComparer.OrdinalIgnoreCase)
                            : new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                        var sanitizedModes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        if (loaded.SkillManualTargets != null)
                        {
                            foreach (var kv in loaded.SkillManualTargets)
                            {
                                string? val = kv.Value?.Trim();
                                if (string.IsNullOrWhiteSpace(val) || val.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
                                    continue;
                                sanitizedModes[kv.Key] = val.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase)
                                    || val.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase)
                                    ? val.ToUpperInvariant()
                                    : val;
                            }
                        }
                        loaded.SkillManualTargets = sanitizedModes;
                        var normalized = NormalizeWithNotices(loaded, recordNotices: true);
                        if (_lastMigrationNotes.Count > 0)
                        {
                            string joined = string.Join(" ", _lastMigrationNotes);
                            Melvor2MultiSkill.ModLogger.Info($"Config ({Path.GetFileName(readPath)}): {joined}");
                            if (rawSchema > AutomationSettings.CurrentSchemaVersion || _lastMigrationNotes.Any(n => !n.StartsWith("Upgraded settings schema", StringComparison.Ordinal)))
                                ConfigLoadWarning = joined;
                        }
                        if (seededFromGlobal)
                            Melvor2MultiSkill.ModLogger.Info($"Initialized character profile '{ActiveProfileLabel}' from global defaults ({Path.GetFileName(readPath)}).");
                        return normalized;
                    }

                    string? nullBackup = BackupCorruptConfig(readPath, "deserialized to null");
                    DeferAutoOverwrite = true;
                    ConfigLoadWarning = nullBackup != null
                        ? $"Automation config '{Path.GetFileName(readPath)}' couldn't be read (saved backup {Path.GetFileName(nullBackup)}); using defaults until you edit a setting."
                        : $"Automation config '{Path.GetFileName(readPath)}' couldn't be read; using defaults until you edit a setting.";
                }
                catch (Exception ex)
                {
                    string? backup = BackupCorruptConfig(readPath, ex.Message);
                    DeferAutoOverwrite = true;
                    string explained = ModHealth.ExplainException("automation config load", ex);
                    ConfigLoadWarning = backup != null
                        ? $"Automation config was corrupt ({explained}; saved backup {Path.GetFileName(backup)}); using defaults until you edit a setting."
                        : $"Automation config was corrupt ({explained}); using defaults until you edit a setting.";
                }
            }
            return Normalize(new AutomationSettings());
        }

        public static void Save() => SaveCore(userInitiated: false);

        internal static void SaveUserEdit() => SaveCore(userInitiated: true);

        private static void SaveCore(bool userInitiated)
        {
            if (_pendingCharacterIdentity || (DeferAutoOverwrite && !userInitiated)) return;
            string targetPath = ActiveConfigPath;
            string temporary = targetPath + ".tmp";
            bool hadSaveWarning = !string.IsNullOrEmpty(ConfigSaveWarning);
            try
            {
                string? dir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                Settings.SchemaVersion = AutomationSettings.CurrentSchemaVersion;
                string json;
                lock (AutomationBudget.LedgerLock) json = JsonSerializer.Serialize(Settings, JsonOpts); // ledger may change mid-save
                File.WriteAllText(temporary, json);
                File.Move(temporary, targetPath, overwrite: true);
                ConfigSaveWarning = null;
                if (userInitiated)
                {
                    DeferAutoOverwrite = false;
                    ConfigLoadWarning = null;
                }
            }
            catch (Exception ex)
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
                ConfigSaveWarning = ModHealth.ExplainException($"saving {Path.GetFileName(targetPath)}", ex);
                if (!hadSaveWarning)
                    Melvor2MultiSkill.ModLogger.Error(ConfigSaveWarning);
            }
        }

        internal static void ResetSessionState()
        {
            AssignedHelpers.Clear();
            QuestHelpers.Clear();
            CompletionWorkers.Clear();
            GearWorkers.Clear();
            CappedSkills.Clear();
        }

        public static bool IsSkillEnabled(string entityId)
        {
            return entityId != "MelvorBase:Hitpoints"
                && Settings.AutoSkills.TryGetValue(entityId, out bool enabled) && enabled;
        }

        internal static bool IsSkillPinned(string entityId) =>
            Settings.PinnedSkillIds.Contains(entityId, StringComparer.OrdinalIgnoreCase);

        internal static void TogglePinnedSkill(string entityId)
        {
            var pins = Settings.PinnedSkillIds;
            int existing = pins.FindIndex(id => string.Equals(id, entityId, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0)
            {
                pins.RemoveAt(existing);
                Settings.PinnedSkillPositions.Remove(entityId);
            }
            else pins.Add(entityId);
            SaveUserEdit();
        }

        public static void SetSkillEnabled(string entityId, bool enabled)
        {
            if (entityId == "MelvorBase:Hitpoints") return;
            Settings.AutoSkills[entityId] = enabled;
            if (string.Equals(entityId, GameIds.Slayer, StringComparison.OrdinalIgnoreCase))
                Settings.UseSlayerContracts = enabled;
            if (enabled && Settings.CharacterDefaultsVersion > 0)
            {
                var controls = Controls(entityId);
                controls.HelperOnly = false;
                controls.PreferredRole = CharacterProfiles.RestrictedRole(entityId) || !controls.AllowHelper ? 1 : 2;
            }
            if (!enabled)
            {
                AssignedHelpers.Remove(entityId);
                QuestHelpers.Remove(entityId);
                CompletionWorkers.Remove(entityId);
                GearWorkers.Remove(entityId);
                if (string.Equals(Settings.FocusSkillId, entityId, StringComparison.OrdinalIgnoreCase))
                    Settings.FocusSkillId = null;
            }
            if (CombatFocusAutomation.IsPrimaryCombatSkill(entityId))
            {
                if (enabled)
                {
                    // Only one combat training skill runs: turning one on turns the others off (the current fight
                    // finishes with the old skill first). A focus on the old combat skill moves to the new one.
                    foreach (string other in CombatFocusAutomation.PrimaryCombatIds.Where(id => id != entityId))
                    {
                        if (Settings.AutoSkills.GetValueOrDefault(other)) Settings.AutoSkills[other] = false;
                        if (string.Equals(Settings.FocusSkillId, other, StringComparison.OrdinalIgnoreCase)) Settings.FocusSkillId = entityId;
                    }
                    Settings.CombatTrainingSkillId = entityId;
                }
                else if (string.Equals(Settings.CombatTrainingSkillId, entityId, StringComparison.OrdinalIgnoreCase))
                    Settings.CombatTrainingSkillId = null;
            }
            SaveUserEdit();
        }

        public static void SetSlayerContractsEnabled(bool enabled)
        {
            SetSkillEnabled(GameIds.Slayer, enabled);
        }

        public static void ToggleGearSkill(string? entityId)
        {
            if (entityId == "MelvorBase:Hitpoints") return;
            Settings.GearSkillId = string.IsNullOrWhiteSpace(entityId) || string.Equals(Settings.GearSkillId, entityId, StringComparison.OrdinalIgnoreCase)
                ? null
                : entityId;
            SaveUserEdit();
        }

        public static void ToggleFocusSkill(string? entityId, bool autoEnable = true)
        {
            if (entityId == "MelvorBase:Hitpoints") return;
            if (string.IsNullOrWhiteSpace(entityId) || string.Equals(Settings.FocusSkillId, entityId, StringComparison.OrdinalIgnoreCase))
            {
                Settings.FocusSkillId = null;
            }
            else
            {
                Settings.FocusSkillId = entityId;
                if (CombatFocusAutomation.IsPrimaryCombatSkill(entityId))
                    Settings.CombatTrainingSkillId = entityId;
                if (autoEnable)
                {
                    Settings.FocusSkillId = entityId;
                    SetSkillEnabled(entityId, true); // one combat training skill at a time
                    Settings.FocusSkillId = entityId;
                }
            }
            SaveUserEdit();
        }

        public static void SetQuestFocus(string? questId)
        {
            Settings.FocusQuestId = questId;
            SaveUserEdit();
        }

        public static void ToggleFocusShopUpgrades()
        {
            Settings.FocusShopUpgrades = !Settings.FocusShopUpgrades;
            SaveUserEdit();
        }

        public static void CycleAutoSellMode()
        {
            Settings.AutoSellMode = (Settings.AutoSellMode + 1) % 3;
            SaveUserEdit();
        }

        public static string? GetManualTarget(string entityId)
        {
            if (CombatFocusAutomation.CombatIdsSet.Contains(entityId)) return null;
            if (Settings.SkillManualTargets != null && Settings.SkillManualTargets.TryGetValue(entityId, out var tgt))
            {
                string trimmed = tgt?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(trimmed) || trimmed.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
                    return null;
                return trimmed.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase)
                    || trimmed.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase)
                    ? trimmed.ToUpperInvariant()
                    : trimmed;
            }
            return null;
        }

        public static bool HasManualTarget(string entityId) => GetManualTarget(entityId) != null;

        /// <summary>Skills at their level cap; Best XP moves on to Most profit for them.</summary>
        internal static readonly HashSet<string> CappedSkills = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Disabled non-combat skills remain under manual player control and never auto-train or help.</summary>
        public static bool IsHelpOnlyIdle(string entityId) => false;

        /// <summary>
        /// The cycle a skill actually runs. Help only with no assignment trains toward max level (Best XP); any skill on
        /// Best XP that has reached its level cap moves to Most profit. The saved setting shown in Details is unchanged.
        /// </summary>
        public static string? EffectiveMode(string entityId)
        {
            if (CombatFocusAutomation.CombatIdsSet.Contains(entityId)) return null;
            string? mode = IsHelpOnlyIdle(entityId) ? "BEST_XP" : GetManualTarget(entityId);
            // A rank-gated unlock waits: run the skill's Mastery Guild tasks (Auto) until the rank is reached.
            if (mode is "BEST_XP" or "BEST_GP" && Settings.WorkTowardGuildRanks && MasteryGuildGoals.Goals.ContainsKey(entityId)) return null;
            if (mode == "BEST_XP" && CappedSkills.Contains(entityId)) mode = "BEST_GP";
            return mode;
        }

        public static void SetManualTarget(string entityId, string? targetKey)
        {
            if (IsAssignedHelper(entityId) || CombatFocusAutomation.CombatIdsSet.Contains(entityId)) return;
            Settings.SkillManualTargets ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string trimmed = targetKey?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                Settings.SkillManualTargets.Remove(entityId);
            }
            else if (trimmed.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase))
            {
                Settings.SkillManualTargets[entityId] = trimmed.ToUpperInvariant();
            }
            else
            {
                Settings.SkillManualTargets[entityId] = trimmed;
            }
            SaveUserEdit();
        }
    }

    internal static class SkillAutomationEngine
    {
        private static readonly HashSet<string> CombatLocalIds = new(StringComparer.OrdinalIgnoreCase)
        {
            "Attack", "Strength", "Defence", "Hitpoints", "Ranged", "Magic", "Prayer", "Slayer"
        };

        private static readonly List<AutomationSkillViewModel> _snapshot = new();
        private static string _focusSummary = "None";
        private static string _gearSummary = "Auto Combat";
        private static string _autoSellSummary = "Off";

        public static IReadOnlyList<AutomationSkillViewModel> Snapshot => _snapshot;
        public static string FocusSummary => _focusSummary;
        public static string GearSummary => _gearSummary;
        public static string AutoSellSummary => _autoSellSummary;

        public static void InvalidateGearCache(Game? game)
        {
            if (game == null) return;
            var cache = StaticGameCache.Get(game);
            cache.LastGearEvalUtc = DateTime.MinValue;
            cache.LastToolbeltCheck.Clear();
            StaticGameCache.Get(game).LastCombatEquipUtc = DateTime.MinValue;
        }

        public static void InvalidateAutoSellCache(Game? game)
        {
            if (game == null) return;
            var cache = StaticGameCache.Get(game);
            cache.LastAutoSellUtc = DateTime.MinValue;
            cache.LastAutoSellFlagsHash = int.MinValue;
            cache.LoggedAutoSellDiag = false;
        }

        public static void InvalidateCombatCache(Game? game)
        {
            if (game == null) return;
            var cache = StaticGameCache.Get(game);
            cache.LastCombatDecisionUtc = DateTime.MinValue;
            cache.LastCombatEquipUtc = DateTime.MinValue;
            cache.CombatPreparationProfile = null;
            cache.DeferredCombatPreparation = null;
        }

        public static void InvalidateFocusCache(Game? game)
        {
            if (game == null) return;
            var cache = StaticGameCache.Get(game);
            cache.LastFocusPlanUtc = DateTime.MinValue;
            cache.ClearFarmingCycleCache();
            cache.LastAutoSellUtc = DateTime.MinValue;
            cache.LastAutoSellFlagsHash = int.MinValue;
            cache.PendingTreeFinish?.Cancel();
            cache.PendingHuntFinish?.Cancel();
            cache.RunningLineBySkill?.Clear();
            if (cache.SkillEntities != null)
            {
                foreach (var ent in cache.SkillEntities)
                {
                    if (ent?.Id == null || !AutomationConfigStore.IsNonCombatManual(ent.Id)) continue;
                    cache.OwnedHelpers?.Remove(ent.Id);
                    cache.HelperHoldUntil?.Remove(ent.Id);
                    cache.ActionCommitLocks?.Remove(ent.Id);
                    cache.PendingSwitchTargets?.Remove(ent.Id);
                    cache.CraftCommitLocks?.Remove(ent.Id);
                    var manualAct = ActionFor(ent);
                    if (manualAct != null)
                    {
                        AutomationBudget.UntrackAction(manualAct);
                        if (cache.PendingForegroundStops != null && cache.PendingForegroundStops.TryGetValue(manualAct, out var stop))
                            stop.Cancel();
                        if (cache.PendingCraftStops != null && cache.PendingCraftStops.Remove(manualAct, out var craftCancel))
                            try { craftCancel(); } catch { }
                    }
                }
            }
            StaticGameCache.InvalidatePreview(game);
        }

        internal static AutoContext ReadFocusPreview(Game game)
        {
            var settings = AutomationConfigStore.Settings;
            var cache = StaticGameCache.GetPreview(game);
            var ctx = new AutoContext(cache, settings.AutoPrepare, settings.AutoEatEnabled, settings.KeepOneInBank,
                settings.AutoOpenOpenables, manualTargetLookup: AutomationConfigStore.EffectiveMode, readOnly: true);
            FocusSupplyPlanner.BuildPlan(ctx, settings.FocusSkillId, QuestFocus.Selected(game, settings.FocusQuestId) == null && settings.FocusShopUpgrades,
                AutomationConfigStore.IsSkillEnabled, out _, out _, out _, out _, AutomationConfigStore.CanHelp);
            return ctx;
        }

        public static IReadOnlyList<AutomationSkillViewModel> GetOrderedSkills(Game game)
        {
            if (_snapshot.Count == 0 && game.IsSaveLoaded)
                Tick(game, executeActions: false);
            return _snapshot;
        }

        public static void SetAllSkillsEnabled(Game game, bool enabled)
        {
            var cache = StaticGameCache.Get(game);
            foreach (var ent in cache.SkillEntities)
            {
                if (ent.LocalId != "Hitpoints") AutomationConfigStore.Settings.AutoSkills[ent.Id] = enabled;
                if (!enabled) AutomationConfigStore.Controls(ent.Id).HelperOnly = false;
            }
            if (!enabled)
            {
                AutomationConfigStore.Settings.FocusSkillId = null;
                AutomationConfigStore.Settings.FocusQuestId = null;
                InvalidateFocusCache(game);
            }
            AutomationConfigStore.SaveUserEdit();
            Tick(game, executeActions: enabled);
        }

        public static void TickAutoEatOnly(Game? game)
        {
            if (game == null || !game.IsSaveLoaded || OfflineSummary.Running(game) || !AutomationConfigStore.AutomationRunning) return;
            var settings = AutomationConfigStore.Settings;
            if (!settings.AutoEatEnabled) return;
            SkillAutomationHandlers.RunFastAutoEat(game, settings.AutoEatEnabled, settings.KeepOneInBank);
        }

        private static DateTime _lastAstrologyNodeCheckUtc;

        /// <summary>node unlocks no longer depend on the Astrology handler being dispatched (it can wait behind another
        /// action for a long time). Every 5 s, with automation on, Prepare supplies and upgrades on and Astrology enabled,
        /// every available node whose requirements are met is unlocked.</summary>
        public static void TickAstrologyNodes(Game game)
        {
            if (!game.IsSaveLoaded || OfflineSummary.Running(game) || !AutomationConfigStore.AutomationRunning) return;
            var settings = AutomationConfigStore.Settings;
            if (settings.PreviewOnly || !settings.AutoPrepare || !AutomationConfigStore.IsSkillEnabled("MelvorBase:Astrology")) return;
            var now = ModClock.UtcNow;
            if ((now - _lastAstrologyNodeCheckUtc).TotalSeconds < 5) return;
            _lastAstrologyNodeCheckUtc = now;
            try
            {
                if (game.Entities.GetAllObjects().OfType<AstrologyEntity>().FirstOrDefault() is { Action: { } action })
                    SkillAutomationHandlers.UnlockAvailableAstrologyNodes(action);
            }
            catch (Exception ex)
            {
                Melvor2MultiSkill.ModLogger.Error($"Astrology node unlock: {ex.Message}");
            }
        }

        public static void TickPrayerReserve(Game game)
        {
            if (!game.IsSaveLoaded || OfflineSummary.Running(game) || !AutomationConfigStore.AutomationRunning) return;
            var settings = AutomationConfigStore.Settings;
            var cache = StaticGameCache.Get(game);
            // Say why the reserve is not refilling instead of showing a silent 0 in the wallet.
            if (!AutomationConfigStore.IsSkillEnabled("MelvorBase:Prayer")) { cache.PrayerReserveStatus = "Turn on Prayer support to refill points"; return; }
            if (!settings.BuryBonesForPrayer && !settings.AutoBurnBlessedFuel) { cache.PrayerReserveStatus = "Automatic Prayer refill is off"; return; }
            if (cache.Combat is not { } combat) return;
            var now = ModClock.UtcNow;
            if ((now - cache.LastPrayerRefillUtc).TotalSeconds < 1) return;
            cache.LastPrayerRefillUtc = now;
            try
            {
                using var budget = AutomationBudget.Enter("MelvorBase:Prayer", cache.CachedFocusUpgradeReserve);
                var ctx = new AutoContext(cache, settings.AutoPrepare, settings.AutoEatEnabled,
                    settings.KeepOneInBank, settings.AutoOpenOpenables, cache.CachedFocusUpgradeReserve);
                var goal = cache.ActiveCombatProfile?.GoalSpec;
                CombatFocusAutomation.RefillStandardPrayer(ctx, combat, goal);
                if (CombatFocusAutomation.GetPrayerCurrency(combat, null) is { } currency)
                {
                    long points = ctx.GetCurrencyCount(currency);
                    int target = CombatFocusAutomation.PrayerBuffer(goal);
                    string reason = "";
                    if (points < target)
                    {
                        var fuel = cache.CachedFocusOverrides.GetValueOrDefault("MelvorBase:Firemaking");
                        var supplier = cache.CachedFocusOverrides.FirstOrDefault(pair =>
                            pair.Value.ForSkillId == "MelvorBase:Prayer" && pair.Value.TargetItem != null);
                        if (settings.AutoBurnBlessedFuel && fuel?.Objective == "Prayer supply")
                            reason = $" · Firemaking: {fuel.ActionName}";
                        else if (settings.BuryBonesForPrayer && supplier.Value?.TargetItem is { } bones)
                            reason = $" · {cache.SkillById.GetValueOrDefault(supplier.Key)?.DisplayName?.Text ?? supplier.Key.Split(':')[^1]} sourcing {bones.DisplayName?.Plural ?? bones.LocalId}";
                        else if (settings.AutoBurnBlessedFuel && settings.BuryBonesForPrayer)
                            reason = FocusSupplyPlanner.CanRecruitPrayerHelpers(settings.FocusSkillId)
                                ? " · Waiting for bones, ashes, or blessed fuel" : " · Need spare bones, ashes or blessed fuel (gathering more requires combat focus)";
                        else if (settings.AutoBurnBlessedFuel)
                            reason = FocusSupplyPlanner.CanRecruitPrayerHelpers(settings.FocusSkillId)
                                ? " · Waiting for Prayer fuel" : " · Need spare, unlocked blessed fuel (gathering it requires combat focus)";
                        else
                            reason = " · Need spare, unlocked bones or ashes"
                                + (FocusSupplyPlanner.CanRecruitPrayerHelpers(settings.FocusSkillId) ? "" : " (Prayer helpers require combat focus)");
                    }
                    cache.PrayerReserveStatus = $"{points:N0}/{target:N0} Prayer Points{reason}";
                    if (points < target && (now - cache.LastPrayerReserveLogUtc).TotalMinutes >= 5)
                    {
                        cache.LastPrayerReserveLogUtc = now;
                        Melvor2MultiSkill.ModLogger.Info($"Prayer reserve: {cache.PrayerReserveStatus}");
                    }
                }
            }
            catch (Exception ex)
            {
                if ((now - cache.LastPrayerRefillErrorUtc).TotalSeconds >= 30)
                {
                    cache.LastPrayerRefillErrorUtc = now;
                    Melvor2MultiSkill.ModLogger.Error($"Prayer refill: {ex.Message}");
                }
            }
        }

        public static void Tick(Game? game, bool executeActions = true)
        {
            if (game != null)
            {
                var cache = StaticGameCache.Get(game);
                cache.LastFocusPlanUtc = DateTime.MinValue;
                cache.LastCombatDecisionUtc = DateTime.MinValue;
            }
            TickSlice(game, executeActions, forceAll: true, rebuildSnapshot: true);
        }

        /// <summary>
        /// Runs once per loaded save. Records which native actions the game resumed and restores the mod's own
        /// combat hold, which the game saves as a plain pause.
        /// </summary>
        private static void ReviewStartupState(Game game, StaticGameCache cache, AutomationSettings settings)
        {
            cache.StartupChecked = true;
            GameIds.ValidateAtStartup(game, cache);
            cache.CaptureSpentBaseline();
            ModHealth.GlobalSafeStopHandler = reason =>
            {
                AutomationConfigStore.Settings.IsPaused = true;
                AutomationConfigStore.SaveUserEdit();
                InvalidateFocusCache(game);
                try { Melvor2MultiSkill.ModController.PauseAllActive(game); } catch { }
            };
            try
            {
                if (cache.Combat is { } combat && combat.Action.IsStarted && combat.Action.IsPaused && settings.CombatHeldByMod)
                    cache.CombatPausedForSafety = true;
                foreach (var running in game.ActionManager.ActiveActions)
                    if (running.IsStarted && running is not CombatActionComponent && running.Entity?.Id is { } runningId)
                        cache.RunningAtLoad.Add(runningId);
                var resumed = game.ActionManager.ActiveActions.Where(action => action.IsStarted)
                    .Select(action => (action.Entity?.LocalId ?? "?") + (action is GamesByMalcs.Melvor2.Entities.Combat.CombatActionComponent c && c.IsPaused ? " (paused)" : ""))
                    .ToArray();
                var enabled = settings.AutoSkills.Where(pair => pair.Value).Select(pair => pair.Key.Replace("MelvorBase:", "")).ToArray();
                Melvor2MultiSkill.ModLogger.Info($"Startup: game resumed [{string.Join(", ", resumed)}] | automation {(AutomationConfigStore.AutomationRunning ? "on" : "off")}" +
                    $" | enabled [{string.Join(", ", enabled)}] | combat hold {(settings.CombatHeldByMod ? "restored" : "none")}");
            }
            catch (Exception ex)
            {
                Melvor2MultiSkill.ModLogger.Error($"Startup review: {ex.Message}");
            }
        }

        public static void RebuildSnapshotOnly(Game? game)
        {
            if (game == null || !game.IsSaveLoaded) return;
            var settings = AutomationConfigStore.Settings;
            var cache = StaticGameCache.Get(game);
            var ctx = new AutoContext(
                cache,
                settings.AutoPrepare,
                settings.AutoEatEnabled,
                settings.KeepOneInBank,
                settings.AutoOpenOpenables,
                0,
                AutomationConfigStore.EffectiveMode);
            var focusOverrides = cache.CachedFocusOverrides;
            BuildSnapshot(ctx, cache, settings, focusOverrides);
        }

        internal static AutoSellPlanner.SalePreview PreviewManualSale(Game game)
        {
            var settings = AutomationConfigStore.Settings;
            var cache = StaticGameCache.Get(game);
            if (!game.IsSaveLoaded) return new("No save loaded", Array.Empty<AutoSellPlanner.SaleLine>());
            RefreshQuestReserves(cache, settings.FocusQuestId, ModClock.UtcNow, force: true);
            var ctx = new AutoContext(cache, settings.AutoPrepare, settings.AutoEatEnabled, settings.KeepOneInBank,
                settings.AutoOpenOpenables, cache.CachedFocusUpgradeReserve, readOnly: true);
            return AutoSellPlanner.Preview(ctx, settings.AutoSellMode, cache.CachedFocusShopGoldNeeded,
                cache.CachedFocusShopTargetName, cache.CachedFocusOverrides, settings.AutoSellJunk,
                settings.AutoSellExtraGear, settings.AutoSellExcessMats, AutomationConfigStore.IsSkillEnabled, settings.AutoSellMaxUnitValue);
        }

        internal static bool ExecuteApprovedManualSale(Game game, AutoSellPlanner.SalePreview approved)
        {
            if (!game.IsSaveLoaded || AutomationConfigStore.Settings.PreviewOnly || approved.Lines.Count == 0) return false;
            if (!approved.SameAs(PreviewManualSale(game))) return false;
            var s = AutomationConfigStore.Settings;
            var cache = StaticGameCache.Get(game);
            var ctx = new AutoContext(cache, s.AutoPrepare, s.AutoEatEnabled, s.KeepOneInBank,
                s.AutoOpenOpenables, cache.CachedFocusUpgradeReserve, AutomationConfigStore.EffectiveMode);
            _autoSellSummary = AutoSellPlanner.ExecuteApproved(ctx, s.AutoSellMode, cache.CachedFocusShopGoldNeeded,
                cache.CachedFocusShopTargetName, cache.CachedFocusOverrides, s.AutoSellJunk, s.AutoSellExtraGear,
                s.AutoSellExcessMats, AutomationConfigStore.IsSkillEnabled, s.AutoSellMaxUnitValue, approved);
            return true;
        }

        public static void TriggerManualSellSweep(Game? game)
        {
            if (game == null || !game.IsSaveLoaded || AutomationConfigStore.Settings.PreviewOnly) return;
            var settings = AutomationConfigStore.Settings;
            var cache = StaticGameCache.Get(game);
            RefreshQuestReserves(cache, settings.FocusQuestId, ModClock.UtcNow, force: true);
            var ctx = new AutoContext(
                cache,
                settings.AutoPrepare,
                settings.AutoEatEnabled,
                settings.KeepOneInBank,
                settings.AutoOpenOpenables,
                0,
                AutomationConfigStore.EffectiveMode);
            _autoSellSummary = AutoSellPlanner.RunAutoSell(
                ctx,
                settings.AutoSellMode,
                cache.CachedFocusShopGoldNeeded,
                cache.CachedFocusShopTargetName,
                cache.CachedFocusOverrides,
                settings.AutoSellJunk,
                settings.AutoSellExtraGear,
                settings.AutoSellExcessMats,
                forceSellOnce: true,
                AutomationConfigStore.IsSkillEnabled,
                maxDropUnitValue: settings.AutoSellMaxUnitValue);
        }

        private static void RefreshQuestReserves(StaticGameCache cache, string? focusQuestId, DateTime now, bool force = false)
        {
            if (focusQuestId == QuestFocus.AutoId) focusQuestId = QuestFocus.Selected(cache.Game, focusQuestId)?.Data.Id;
            if (!force && string.Equals(cache.LastQuestReserveFocusId, focusQuestId, StringComparison.OrdinalIgnoreCase)
                && (now - cache.LastQuestReserveUtc).TotalSeconds < 1.5)
                return;

            cache.LastQuestReserveUtc = now;
            cache.LastQuestReserveFocusId = focusQuestId;
            cache.QuestReservedItems.Clear();
            int hash = 17;
            foreach (var kv in QuestFocus.CollectRequiredItems(cache.Game, focusQuestId))
            {
                cache.QuestReservedItems[kv.Key] = kv.Value;
                unchecked
                {
                    hash = hash * 31 + kv.Key.GetHashCode();
                    hash = hash * 31 + kv.Value;
                }
            }
            cache.LastQuestReserveHash = hash;
        }

        public static void TickSlice(Game? game, bool executeActions, bool forceAll, bool rebuildSnapshot)
        {
            if (game == null || !game.IsSaveLoaded || OfflineSummary.Running(game)) return;
            long started = PerfMonitor.StartAutomationPass();
            try
            {
                TickSliceCore(game, executeActions, forceAll, rebuildSnapshot);
            }
            finally
            {
                PerfMonitor.EndAutomationPass(started, StaticGameCache.Get(game).SwitchCount);
            }
        }

        private static void PublishReserves(StaticGameCache cache)
        {
            if (cache.Bank?.Inventory is { } inventory)
            {
                cache.CombinedProtectedItems.Clear();
                foreach (var kv in cache.ReservedFocusItems)
                    cache.CombinedProtectedItems[kv.Key] = kv.Value;
                foreach (var kv in cache.ActiveQuestItems)
                    cache.CombinedProtectedItems[kv.Key] = (int)Math.Min(int.MaxValue, (long)cache.CombinedProtectedItems.GetValueOrDefault(kv.Key) + kv.Value);
                foreach (var kv in cache.RanchHeldItems)
                    cache.CombinedProtectedItems[kv.Key] = (int)Math.Min(int.MaxValue, (long)cache.CombinedProtectedItems.GetValueOrDefault(kv.Key) + kv.Value);
                foreach (var kv in cache.QuestReservedItems)
                    cache.CombinedProtectedItems[kv.Key] = (int)Math.Min(int.MaxValue, (long)cache.CombinedProtectedItems.GetValueOrDefault(kv.Key) + kv.Value);
                cache.RefreshAllQuestHolds();
                AutomationBudget.ProtectItems(inventory, cache.CombinedProtectedItems);
                AutomationBudget.ProtectAdditionalItems(inventory, (skill, item, explicitProject) =>
                {
                    // A ready gear worker consumes only its own project allocation, not earlier projects' stock.
                    var project = explicitProject;
                    if (project == null && cache.CachedFocusOverrides.TryGetValue(skill, out var job)
                        && job.Ready && job.GearPriority) project = job.GearProjectItem;
                    long qty = skill == "MelvorBase:Ranching" && AutomationBudget.IsSkillUpgrade
                        ? 0 : cache.ReservedGearInputs.GetValueOrDefault(item);
                    if (project != null && cache.GearProjectOrder.Contains(project))
                    {
                        qty = 0;
                        foreach (var earlier in cache.GearProjectOrder)
                        {
                            if (earlier == project) break;
                            if (cache.ReservedGearInputsByProject.TryGetValue(earlier, out var items))
                                qty += items.GetValueOrDefault(item);
                        }
                    }
                    bool recipeAuthorized = AutomationBudget.AllowRecipeSpendNow
                        && ((cache.ActiveRecipeOwnerId is { } owner && string.Equals(skill, owner, StringComparison.OrdinalIgnoreCase))
                            || (cache.CachedFocusOverrides.TryGetValue(skill, out var req) && req.Ready
                                && (req.IsQuestWork || req.ForSkillId == cache.ActiveRecipeOwnerId)));
                    if (!recipeAuthorized)
                        qty += cache.ReservedRecipeItems.GetValueOrDefault(item);
                    return (int)Math.Min(int.MaxValue, qty);
                });
                long queuedGold = 0;
                foreach (long amount in cache.GearProjectGold.Values.Concat(cache.UpcomingUpgradeGold.Values))
                    queuedGold = AutomationBudget.AddReserve(queuedGold, amount);
                AutomationBudget.SetQueuedGold(queuedGold);
                AutomationBudget.ProtectUpcomingItems(inventory, cache.ReservedUpcomingItems);
                AutomationBudget.SetPriorityReserves(inventory, cache.RanchHeldItems, cache.AllQuestHolds,
                    cache.ActiveQuestGold, cache.RanchHeldGold, cache.RanchInvestmentIsStarter);
            }
        }

        private static DateTime _lastLedgerSaveUtc = DateTime.MinValue;

        private static void TickSliceCore(Game game, bool executeActions, bool forceAll, bool rebuildSnapshot)
        {
            executeActions &= AutomationConfigStore.AutomationRunning;

            var settings = AutomationConfigStore.Settings;
            var cache = StaticGameCache.Get(game);
            var tickNow = ModClock.UtcNow;
            bool starting = !cache.StartupChecked;
            if (starting) ReviewStartupState(game, cache, settings);
            ModWatchdog.RecordTick(tickNow, AutomationConfigStore.AutomationRunning, false);
            // Rebuild offline-invalidated plans immediately, while keeping normal background work sliced.
            bool returningFromOffline = OfflineSummary.ApplyPending(game, cache);
            // keep the GP-spent ledger on disk (at most once a minute; also saved with every other settings save).
            if (AutomationBudget.LedgerDirty && (tickNow - _lastLedgerSaveUtc).TotalSeconds >= 60)
            {
                _lastLedgerSaveUtc = tickNow;
                AutomationBudget.LedgerDirty = false;
                AutomationConfigStore.Save();
            }
            if (!AutomationConfigStore.AutomationRunning)
            {
                if (cache.StallTrackers.Count > 0) cache.StallTrackers.Clear();
                cache.HelperWatchdog.Clear();
                if (cache.LastMetricsUtc != DateTime.MinValue)
                {
                    cache.Metrics.BreakSamples();
                    cache.LastMetricsUtc = DateTime.MinValue;
                }
            }
            RefreshQuestReserves(cache, settings.FocusQuestId, tickNow);
            PublishReserves(cache);
            var planCtx = new AutoContext(
                cache,
                settings.AutoPrepare,
                settings.AutoEatEnabled,
                settings.KeepOneInBank,
                settings.AutoOpenOpenables,
                0,
                AutomationConfigStore.EffectiveMode);

            // Bank storage comes before focus upgrades: buy it first, and hold its price back from upgrades while needed.
            try { BankSpaceAutomation.Run(planCtx, executeActions); }
            catch (Exception ex) { Melvor2MultiSkill.ModLogger.Error($"Bank storage: {ex.Message}"); }

            // move the Journal quest on when its turn-in is ready, at most once every 2 s.
            if (executeActions && settings.SubmitQuestTurnIns && settings.FocusQuestId != null
                && (ModClock.UtcNow - cache.LastQuestAdvanceUtc).TotalSeconds >= 2)
            {
                cache.LastQuestAdvanceUtc = ModClock.UtcNow;
                try
                {
                    if (QuestFocus.Selected(game, settings.FocusQuestId) is { } focusQuest
                        && QuestFocus.TryAdvance(planCtx, focusQuest) is { } questLog)
                    {
                        Melvor2MultiSkill.ModLogger.Info(questLog);
                        cache.LastFocusPlanUtc = DateTime.MinValue;
                        RefreshQuestReserves(cache, settings.FocusQuestId, ModClock.UtcNow, force: true);
                    }
                }
                catch (Exception ex) { Melvor2MultiSkill.ModLogger.Error($"Quest turn-in: {ex.Message}"); }
            }

            var training = FocusSupplyPlanner.SelectedCombatTraining(planCtx, settings.FocusSkillId, AutomationConfigStore.IsSkillEnabled);
            // Combat equipment belongs to combat only. Non-combat and passive skills wear their gear in their own
            // toolbelt loadouts, filled per skill below (OptimizeSkillToolbelt).
            string? gearFocus = training?.Id;
            HashSet<EquipmentSlot>? protectedEquipSlots = null;
            bool planSupport = settings.CompletionistMode || (settings.Ranching is { } ranchingControls
                && (ranchingControls.BuyLand || ranchingControls.UpgradeEnclosures || ranchingControls.BuyAnimals
                    || ranchingControls.RestockFeed || (ranchingControls.Repair && ranchingControls.SourceRepairMaterials))
                && cache.Ranching is { } ranching && AutomationConfigStore.IsSkillEnabled(ranching.Id))
                || (settings.Farming is { Plant: true, SourceSeeds: true }
                    && cache.Farming is { } farming && AutomationConfigStore.IsSkillEnabled(farming.Id))
                || ((settings.BuryBonesForPrayer || settings.AutoBurnBlessedFuel) && AutomationConfigStore.IsSkillEnabled("MelvorBase:Prayer"))
                || (training != null && settings.AutoPrepare)
                || FocusSupplyPlanner.HealingSkill(planCtx, settings.FocusSkillId, training) != null;

            bool hasQuestFocus = QuestFocus.Selected(game, settings.FocusQuestId) != null;
            bool shopFocus = settings.FocusShopUpgrades;
            // Quest assignments have priority on their workers; the independent plan continues.
            Dictionary<string, FocusSupplyRequest> focusOverrides;
            long shopGoldNeeded = 0;
            string shopTargetName = string.Empty;
            if (string.IsNullOrWhiteSpace(settings.FocusSkillId) && !shopFocus && !hasQuestFocus && !planSupport)
            {
                _focusSummary = "No skill focused";
                focusOverrides = new Dictionary<string, FocusSupplyRequest>(StringComparer.OrdinalIgnoreCase);
            }
            else if (!executeActions)
            {
                // Building a plan can buy upgrades, open containers, or start the grain mill.
                _focusSummary = cache.CachedFocusSummary;
                focusOverrides = cache.CachedFocusOverrides;
            }
            else
            {
                try
                {
                    FocusSupplyPlanner.BuildPlan(
                        planCtx,
                        settings.FocusSkillId,
                        shopFocus,
                        AutomationConfigStore.IsSkillEnabled,
                        out _focusSummary,
                        out focusOverrides,
                        out shopGoldNeeded,
                        out shopTargetName,
                        AutomationConfigStore.CanHelp);
                }
                catch (Exception ex)
                {
                    _focusSummary = "Err";
                    focusOverrides = new Dictionary<string, FocusSupplyRequest>(StringComparer.OrdinalIgnoreCase);
                    Melvor2MultiSkill.ModLogger.Error($"FocusSupplyPlanner error: {ex}");
                }
            }
            PerfMonitor.Mark("plan");
            PublishReserves(cache);

            long reservedUpgradeGold = AutomationBudget.AddReserve(
                string.IsNullOrWhiteSpace(settings.FocusSkillId) && !shopFocus && !hasQuestFocus ? 0 : cache.CachedFocusUpgradeReserve,
                cache.BankSpaceGoldNeeded);
            if (!planSupport && string.IsNullOrWhiteSpace(settings.FocusSkillId) && !shopFocus && !hasQuestFocus && executeActions)
            {
                cache.CachedFocusOverrides.Clear();
                cache.CachedFocusSummary = _focusSummary;
                cache.PlanView = null;
                cache.CachedFocusUpgradeReserve = 0;
                if (cache.ReservedFocusItems.Count > 0) cache.LastOpenableBankSig = int.MinValue;
                cache.ReservedFocusItems.Clear();
                cache.ActiveGearProjects.Clear();
                cache.ClearGearProjectReserves();
                cache.ActiveQuestItems.Clear();
                cache.ActiveQuestGold = 0;
                cache.RanchHeldItems.Clear();
                cache.RanchHeldGold = 0;
                cache.RanchInvestmentIsStarter = false;
                cache.RanchInvestmentId = "";
                cache.ReservedRecipeItems.Clear();
                cache.PlannedSupplyTargets.Clear();
                cache.PlannedGearTargets.Clear();
                cache.AuthorizedFocusTargetItems.Clear();
                cache.AuthorizedFocusRecipes.Clear();
                cache.FocusOwnTargets.Clear();
                cache.FocusOwnPriorityTargets.Clear();
                cache.FocusOwnUpcomingTargets.Clear();
                cache.ReservedUpcomingItems.Clear();
                cache.UpcomingUpgradeGold.Clear();
                cache.UpcomingItemOwners.Clear();
                cache.BlockedFocusUpgrades.Clear();
                cache.ActiveRecipeOwnerId = null;
                PublishReserves(cache);
                cache.OpenableStockToHold.Clear();
                cache.SelectedFocusTask = null;
                cache.CurrentFocusWork = null;
            }

            var ctx = new AutoContext(
                cache,
                settings.AutoPrepare,
                settings.AutoEatEnabled,
                settings.KeepOneInBank,
                settings.AutoOpenOpenables,
                reservedUpgradeGold,
                AutomationConfigStore.EffectiveMode);

            if (executeActions && cache.Combat?.Action.IsStarted != true)
            {
                try
                {
                    using var loadoutScope = AutomationBudget.Enter(gearFocus ?? "MelvorBase:Bank", reservedUpgradeGold);
                    SkillGearManager.EnsureBestGear(ctx, gearFocus, out _gearSummary, out protectedEquipSlots, out _);
                }
                catch (Exception ex)
                {
                    _gearSummary = "Loadout unavailable";
                    Melvor2MultiSkill.ModLogger.Error($"EnsureBestGear error: {ex}");
                }
            }
            else
                protectedEquipSlots = cache.ProtectedEquipSlots;
            PerfMonitor.Mark("gear");

            if (executeActions && settings.AutoOpenOpenables)
            {
                using var bankScope = AutomationBudget.Enter("MelvorBase:Bank", reservedUpgradeGold);
                try { ctx.OpenAllOpenablesKeepOne(); } catch { }
            }
            PerfMonitor.Mark("open containers");

            // Prevent Ranching native Auto-Buy from silently draining GP when disabled or saving for Shop Upgrades
            if (executeActions && cache.Ranching is { } ranch
                && (AutomationConfigStore.IsSkillEnabled(ranch.Id) || focusOverrides.ContainsKey(ranch.Id)))
            {
                try { ctx.DisableRanchingNativeAutoBuy(); } catch { }
            }

            // Smart Auto-Sell Overhaul (Off / Need GP / Surplus + Junk / Extra Gear / Craft Excess)
            if (executeActions)
            {
                try
                {
                    _autoSellSummary = ModVersion.ReducedSafeMode
                        ? "Safe mode (new game build)"
                        : AutoSellPlanner.RunAutoSell(
                            ctx,
                            settings.AutoSellMode,
                            shopGoldNeeded,
                            shopTargetName,
                            focusOverrides,
                            settings.AutoSellJunk,
                            settings.AutoSellExtraGear,
                            settings.AutoSellExcessMats,
                            forceSellOnce: false,
                            AutomationConfigStore.IsSkillEnabled,
                            maxDropUnitValue: settings.AutoSellMaxUnitValue);
                    if (shopFocus && shopGoldNeeded > 0 && _autoSellSummary.StartsWith("Sold", StringComparison.Ordinal))
                    {
                        cache.LastFocusPlanKey = int.MinValue;
                        FocusSupplyPlanner.BuildPlan(
                            ctx,
                            settings.FocusSkillId,
                            shopFocus,
                            AutomationConfigStore.IsSkillEnabled,
                            out _focusSummary,
                            out focusOverrides,
                            out shopGoldNeeded,
                            out shopTargetName,
                            AutomationConfigStore.CanHelp);
                    }
                }
                catch (Exception ex)
                {
                    _autoSellSummary = "Err";
                    Melvor2MultiSkill.ModLogger.Error($"AutoSell error: {ex}");
                }
            }
            else
            {
                _autoSellSummary = cache.CachedAutoSellSummary;
            }
            PerfMonitor.Mark("auto-sell");

            if (executeActions)
            {
                foreach (string released in cache.OwnedHelpers.Where(id => !focusOverrides.ContainsKey(id)).ToArray())
                {
                    cache.OwnedHelpers.Remove(released);
                    if (AutomationConfigStore.IsNonCombatManual(released))
                    {
                        if (cache.SkillById.TryGetValue(released, out var manualEntity))
                            AutomationBudget.UntrackAction(ActionFor(manualEntity));
                        continue;
                    }
                    if ((!Melvor2MultiSkill.ModController.MultiSkillEnabled || !AutomationConfigStore.IsSkillEnabled(released))
                        && cache.SkillById.TryGetValue(released, out var oldHelper))
                        SkillAutomationHandlers.FinishHelperAction(ctx, ActionFor(oldHelper), released);
                }
                AutomationConfigStore.SetAssignments(focusOverrides.Keys);
                AutomationConfigStore.SetQuestAssignments(focusOverrides);
            }
            else if (!AutomationConfigStore.AutomationRunning)
            {
                AutomationConfigStore.SetAssignments(Array.Empty<string>());
            }

            if (executeActions && cache.OwnsThievingAction && cache.Thieving is { } thieving
                && !AutomationConfigStore.CanAutomate(thieving.Id))
            {
                SkillAutomationHandlers.FinishHelperAction(ctx, thieving.Action, thieving.Id,
                    stopStillWanted: () => !AutomationConfigStore.CanAutomate(thieving.Id));
            }

            bool questSingleSlot = !Melvor2MultiSkill.ModController.MultiSkillEnabled;
            string? questWorker = hasQuestFocus && settings.PrepareQuestTurnIns
                ? focusOverrides.FirstOrDefault(pair => pair.Value.Ready && pair.Value.IsQuestWork
                    && cache.SkillById.TryGetValue(pair.Key, out var worker)
                    && (ActionFor(worker) != null || CombatFocusAutomation.IsPrimaryCombatSkill(pair.Key))).Key : null;
            if (executeActions && questSingleSlot && questWorker != null && cache.SkillById.TryGetValue(questWorker, out var questEntity))
            {
                // a quest step that asks for kills runs combat as its worker.
                ActionComponent? wanted = CombatLocalIds.Contains(questEntity.LocalId) ? cache.Combat?.Action : ActionFor(questEntity);
                foreach (var action in game.ActionManager.ActiveActions.Where(action => action.IsStarted && action != wanted).ToArray())
                {
                    if (!AutomationBudget.IsTracked(action) || action.Entity is not { } owner) continue;
                    if (action == cache.Combat?.Action && !cache.CombatEncounterCompleted) continue;
                    SkillAutomationHandlers.FinishHelperAction(ctx, action, owner.Id);
                }
            }

            var entities = cache.SkillEntities;
            var nonCombatActive = cache.NonCombatActiveScratch;
            nonCombatActive.Clear();
            var combatEntities = cache.CombatEntitiesScratch;
            combatEntities.Clear();
            var results = cache.LastSkillResults;

            MasteryGuildGoals.Update(cache, ModClock.UtcNow);
            for (int i = 0; i < entities.Count; i++)
            {
                var ent = entities[i];
                bool isCombat = CombatLocalIds.Contains(ent.LocalId);
                if (isCombat)
                {
                    combatEntities.Add(ent);
                    continue;
                }

                if (cache.RunningAtLoad.Count > 0 && cache.RunningAtLoad.Contains(ent.Id) && ActionFor(ent)?.IsStarted != true)
                    cache.RunningAtLoad.Remove(ent.Id);
                bool unlocked = ctx.IsEntityUnlocked(ent);
                if (ent is ILeveledEntity<ExperienceComponent> { Experience: { } xp } && xp.IsAtLevelCap)
                    AutomationConfigStore.CappedSkills.Add(ent.Id);
                else
                    AutomationConfigStore.CappedSkills.Remove(ent.Id);
                bool enabled = AutomationConfigStore.CanRunIndependently(ent.Id);
                bool nonCombatManual = !isCombat && !PullMath.PassiveHelperSkills.Contains(ent.Id) && !enabled
                    && !AutomationConfigStore.HelperModeSwitch(ent.Id);
                focusOverrides.TryGetValue(ent.Id, out var focusReq);

                if (!unlocked)
                {
                    bool isFocusUnlock = string.Equals(settings.FocusSkillId, ent.Id, StringComparison.OrdinalIgnoreCase);
                    results[ent.Id] = isFocusUnlock ? "Focus: Unlocking" : "Locked";
                    continue;
                }

                bool assigned = !nonCombatManual && focusReq != null && (focusReq.IsQuestWork || focusReq.Objective == "Completion Log" && enabled
                    || focusReq.GearPriority && AutomationConfigStore.CanHelpGear(ent.Id)
                    || AutomationConfigStore.CanHelp(ent.Id));
                if (questSingleSlot && questWorker != null && ent.Id != questWorker && ActionFor(ent) != null)
                {
                    results[ent.Id] = "Quest focus";
                    continue;
                }
                if (questSingleSlot && questWorker == ent.Id && !CanRunForeground(game, ActionFor(ent), single: true))
                {
                    results[ent.Id] = "Finishing other actions";
                    continue;
                }
                if (!enabled && !assigned)
                {
                    results[ent.Id] = AutomationConfigStore.IsHelperMode(ent.Id)
                        ? HelperStandby(ctx, cache, ent, executeActions)
                        : "Manual";
                    continue;
                }
                if (!executeActions)
                {
                    results[ent.Id] = AutomationConfigStore.AutomationRunning ? "Pending" : "Automation paused";
                    continue;
                }

                nonCombatActive.Add((ent, enabled, assigned ? focusReq : null));
            }

            // Keep the first multi-skill pass for planning and combat safety. Background skills are evaluated
            // on the next timer slice, after the fresh plan and reserves are available.
            bool deferBackgroundWork = (starting || returningFromOffline) && !forceAll && !questSingleSlot;
            if (executeActions && !deferBackgroundWork && nonCombatActive.Count > 0)
            {
                var now = ModClock.UtcNow;
                bool singleSkill = !Melvor2MultiSkill.ModController.MultiSkillEnabled;
                ActionComponent? preferredForeground = null;
                if (singleSkill)
                {
                    nonCombatActive = nonCombatActive
                        .OrderByDescending(e => e.FocusReq?.Ready == true)
                        .ThenByDescending(e => string.Equals(e.Ent.Id, settings.FocusSkillId, StringComparison.OrdinalIgnoreCase))
                        .ThenByDescending(e => IsSkillActionRunning(e.Ent)).ToList();
                    var preferredHelper = nonCombatActive.FirstOrDefault(e => e.FocusReq?.Ready == true && ActionFor(e.Ent) != null).Ent;
                    if (preferredHelper != null) preferredForeground = ActionFor(preferredHelper);
                    else if (settings.FocusSkillId is { } focused)
                    {
                        if (CombatFocusAutomation.CombatIdsSet.Contains(focused)) preferredForeground = cache.Combat?.Action;
                        else if (nonCombatActive.FirstOrDefault(e => e.Ent.Id == focused).Ent is { } skill)
                            preferredForeground = ActionFor(skill);
                    }

                    var active = game.ActionManager.ActiveActions.Where(a => a.IsStarted).ToArray();
                    var keep = preferredForeground ?? active.FirstOrDefault();
                    foreach (var action in active)
                    {
                        if (action == keep || action.Entity?.Id is not { } owner) continue;
                        bool owned = AutomationBudget.IsTracked(action);
                        if (action == cache.Combat?.Action && !cache.CombatEncounterCompleted) continue;
                        if (owned || active.Length > 1)
                            SkillAutomationHandlers.FinishHelperAction(ctx, action, owner);
                    }
                }
                if (singleSkill || forceAll || nonCombatActive.Count <= 5)
                {
                    bool combatFirst = singleSkill && settings.FocusSkillId is { } combatId
                        && CombatFocusAutomation.CombatIdsSet.Contains(combatId) && AutomationConfigStore.IsSkillEnabled(combatId)
                        && !nonCombatActive.Any(entry => entry.FocusReq?.Ready == true)
                        && CanRunForeground(game, cache.Combat?.Action);
                    combatFirst |= singleSkill && questWorker != null && CombatFocusAutomation.IsPrimaryCombatSkill(questWorker);
                    for (int i = 0; i < nonCombatActive.Count; i++)
                    {
                        var (ent, enabled, focusReq) = nonCombatActive[i];
                        var action = ActionFor(ent);
                        if (combatFirst && action != null)
                        {
                            results[ent.Id] = "Waiting for combat in single-skill mode";
                            continue;
                        }
                        if (singleSkill && preferredForeground != null && action?.IsStarted == true
                            && action != preferredForeground && AutomationBudget.IsTracked(action))
                        {
                            results[ent.Id] = "Finishing before the focused action";
                            continue;
                        }
                        RunSingleNonCombat(ctx, cache, ent, enabled, settings, focusReq, forceAll, now, results);
                        PerfMonitor.Mark(ent.LocalId);
                    }
                }
                else
                {
                    // Stagger non-combat evaluation across ~0.25s slices (4 rotating + up to 2 idle starters) to eliminate single-frame stalls
                    int n = nonCombatActive.Count;
                    var pickedIndices = new HashSet<int>();
                    int cursor = ((cache.NonCombatSliceCursor % n) + n) % n;
                    const int rotatingQuota = 4;
                    for (int step = 0; step < rotatingQuota && step < n; step++)
                    {
                        int idx = (cursor + step) % n;
                        pickedIndices.Add(idx);
                    }
                    cache.NonCombatSliceCursor = (cursor + rotatingQuota) % n;

                    int idleExtras = 0;
                    for (int idx = 0; idx < n && idleExtras < 2; idx++)
                    {
                        if (pickedIndices.Contains(idx)) continue;
                        var item = nonCombatActive[idx];
                        if (!IsSkillActionRunning(item.Ent) || item.FocusReq != null)
                        {
                            pickedIndices.Add(idx);
                            idleExtras++;
                        }
                    }

                    foreach (int idx in pickedIndices)
                    {
                        var (ent, enabled, focusReq) = nonCombatActive[idx];
                        RunSingleNonCombat(ctx, cache, ent, enabled, settings, focusReq, false, now, results);
                    }
                }
            }

            bool questWorkerIsCombat = questWorker != null && cache.SkillById.TryGetValue(questWorker, out var questWorkerEntity)
                && CombatLocalIds.Contains(questWorkerEntity.LocalId);
            if (combatEntities.Count > 0 && (!questSingleSlot || questWorker == null || questWorkerIsCombat))
            {
                bool anyCombatEnabled = combatEntities.Any(e => AutomationConfigStore.IsSkillEnabled(e.Id));
                FocusSupplyRequest? combatFocusReq = null;
                string? combatFocusSkillId = null;
                foreach (var skill in combatEntities)
                {
                    if (!ctx.IsEntityUnlocked(skill) || !focusOverrides.TryGetValue(skill.Id, out var request))
                        continue;
                    bool questStepOverride = hasQuestFocus && request.IsQuestWork && request.Ready;
                    if (request.IsQuestWork && !request.Ready) continue;
                    if (!questStepOverride && !AutomationConfigStore.IsSkillEnabled(skill.Id))
                        continue;
                    combatFocusReq = request;
                    combatFocusSkillId = skill.Id;
                    break;
                }

                if (!executeActions)
                {
                    foreach (var ce in combatEntities)
                        results[ce.Id] = !ctx.IsEntityUnlocked(ce) ? "Locked" : (AutomationConfigStore.IsSkillEnabled(ce.Id) ? "Pending" : "Off");
                }
                else
                {
                    if (!anyCombatEnabled && combatFocusReq == null && cache.Combat is { } ownedCombat
                        && cache.CombatSkillInUse != null && AutomationBudget.IsTracked(ownedCombat.Action)
                        && ownedCombat.Action.IsStarted
                        && (cache.CombatEncounterCompleted || ownedCombat.Action.State != CombatActionState.Fighting))
                    {
                        ownedCombat.Action.TryStop(true);
                        cache.CombatSkillInUse = null;
                    }
                    bool runCombatNow = forceAll || starting || returningFromOffline || !Melvor2MultiSkill.ModController.MultiSkillEnabled
                        || combatFocusReq != null || !anyCombatEnabled || (++cache.CombatSliceDivider >= 3);
                    if (runCombatNow && CanRunForeground(game, cache.Combat?.Action)
                        && ModHealth.SuspendedReason("Combat", "Combat", ModClock.UtcNow) == null)
                    {
                        cache.CombatSliceDivider = 0;
                        string budgetSkill = cache.Combat?.Action.IsStarted == true && cache.ActiveCombatProfile?.FocusLocalId is { } liveSkill
                            ? $"MelvorBase:{liveSkill}"
                            : CombatFocusAutomation.SelectTrainingSkill(settings.CombatTrainingSkillId, settings.FocusSkillId,
                                combatEntities.Where(e => AutomationConfigStore.IsSkillEnabled(e.Id)).Select(e => e.Id)) ?? "MelvorBase:Combat";
                        using var budgetScope = AutomationBudget.Enter(budgetSkill, ctx.ReservedUpgradeGold);
                        if (cache.Combat?.Action != null) AutomationBudget.TrackAction(cache.Combat.Action, budgetSkill, ctx.ReservedUpgradeGold);
                        try
                        {
                            SkillAutomationHandlers.HandleCombat(
                                ctx,
                                combatEntities,
                                AutomationConfigStore.IsSkillEnabled,
                                out var combatPerSkill,
                                protectedEquipSlots,
                                gearFocus,
                                settings.FocusSkillId,
                                combatFocusReq,
                                combatFocusSkillId);
                            foreach (var kv in combatPerSkill)
                                results[kv.Key] = kv.Value;
                            PerfMonitor.Mark("combat");
                            ModHealth.Success("Combat");
                        }
                        catch (Exception ex)
                        {
                            ModHealth.Failure("Combat", "Combat", ex, ModClock.UtcNow);
                            if ((ModClock.UtcNow - cache.LastCombatErrorUtc).TotalSeconds >= 30)
                            {
                                cache.LastCombatErrorUtc = ModClock.UtcNow;
                                Melvor2MultiSkill.ModLogger.Error($"Combat automation: {ex}");
                            }
                            foreach (var ce in combatEntities)
                                results[ce.Id] = AutomationConfigStore.IsSkillEnabled(ce.Id) ? $"Err: {ex.GetType().Name}" : "Off";
                        }
                    }
                }
            }

            // A combat skill waiting for the current enemy to be beaten says so on its card.
            if (cache.CombatSwitchStatus is { Skill: { } switchTo } pending && AutomationConfigStore.IsSkillEnabled(switchTo))
                results[switchTo] = pending.Status;
            if (executeActions)
            {
                var evalNow = ModClock.UtcNow;
                foreach (var ce in combatEntities)
                {
                    bool ceEnabled = AutomationConfigStore.IsSkillEnabled(ce.Id);
                    results.TryGetValue(ce.Id, out var cStatus);
                    focusOverrides.TryGetValue(ce.Id, out var cReq);
                    SkillStallDetector.EvaluateSkill(ctx, cache, ce, ceEnabled, cStatus ?? "", cReq,
                        settings.StallThresholdMinutes, evalNow, null, out _);
                }
            }
            if (executeActions)
            {
                cache.HasPlanned = _focusSummary != "Err";
                MeasureProduction(cache, focusOverrides, tickNow);
            }
            if (rebuildSnapshot)
                BuildSnapshot(ctx, cache, settings, focusOverrides);
            PerfMonitor.Mark("snapshot");
        }

        private static void MeasureProduction(StaticGameCache cache, IReadOnlyDictionary<string, FocusSupplyRequest> assignments, DateTime now)
        {
            if ((now - cache.LastMetricsUtc).TotalSeconds is >= 0 and < 10) return;
            cache.LastMetricsUtc = now;
            cache.Metrics.ObserveGoal(FocusProgress.SelectedGoal(cache.Game, cache), now);
            if (cache.GoldCurrency != null && cache.Bank?.Wallet is { } wallet)
                cache.Metrics.ObserveWallet(wallet.GetQuantity(cache.GoldCurrency), now);
            foreach (var entity in cache.SkillEntities)
            {
                if (!AutomationConfigStore.CanAutomate(entity.Id)
                    || entity is not ILeveledEntity<ExperienceComponent> { Experience: { } experience }) continue;
                var action = ActionFor(entity);
                bool working = action is { IsStarted: true } && action is not CombatActionComponent { IsPaused: true };
                if (entity.LocalId == "Ranching" && cache.Ranching is { } ranch)
                    working = ranch.Passive.ActiveLand.Values.Any(land =>
                        land.IsPurchased && land.ActiveEnclosure?.ActiveAnimals.Count > 0);
                string status = cache.LastSkillResults.GetValueOrDefault(entity.Id, "");
                if (entity.LocalId == "Farming" && (status.Contains(" watered", StringComparison.Ordinal)
                    || status.Contains("flower", StringComparison.OrdinalIgnoreCase)
                    || status.Contains("Mill:", StringComparison.Ordinal)))
                    working = Melvor2MultiSkill.FarmingProgress.Read(cache.Farming).Subject.Length > 0;
                string wait = working ? "" : SkillProgression.WaitReason(status);
                string task = working ? ProductionMetrics.TaskName(action) : "";
                var delivery = assignments.GetValueOrDefault(entity.Id) is { Ready: true } work
                    && (work.ActionName == task || work.ActionName.Length == 0) ? work.TargetItem : null;
                var output = delivery ?? ProductionMetrics.PrimaryOutput(action);
                if (!cache.Metrics.Observe(entity.Id, now, task, wait, experience.Xp, cache.ItemTotal(entity.Id),
                    cache.GoldTotal(entity.Id), output, output == null ? 0 : cache.ProducedBy(entity.Id, output), delivery != null)) continue;

                cache.BestRecipeGoals.Remove(entity.Id);
                cache.BlockedSkills.Remove(entity.Id);
                cache.LastFocusPlanUtc = DateTime.MinValue;
                if (CombatLocalIds.Contains(entity.LocalId)) cache.LastCombatDecisionUtc = DateTime.MinValue;
                ModNotifications.Post(NoticeLevel.Info, $"{entity.DisplayName?.Text ?? entity.LocalId} throughput fell. Rechecking the current task.");
            }
        }

        internal const string HelperStandbyStatus = "Helper mode: standby";

        /// <summary>
        /// Helper mode with no assignment: the skill does nothing on its own. An action the mod started (tracked) is
        /// finished at its next safe boundary and then released, so no inputs are spent after the help is done. An action
        /// still running from before the save loaded is adopted the same way (the mod's tracking is not saved). An action
        /// the player starts by hand during the session is never tracked, so it is left alone.
        /// </summary>
        private static string HelperStandby(AutoContext ctx, StaticGameCache cache, GameEntity ent, bool executeActions)
        {
            var action = ActionFor(ent);
            if (action == null) return HelperStandbyStatus;
            if (!AutomationBudget.IsTracked(action))
            {
                if (!executeActions || !action.IsStarted || action is CombatActionComponent || !cache.RunningAtLoad.Remove(ent.Id))
                    return HelperStandbyStatus;
                AutomationBudget.TrackAction(action, ent.Id, ctx.ReservedUpgradeGold);
                Melvor2MultiSkill.ModLogger.Info($"Helper mode: {ent.DisplayName?.Text ?? ent.LocalId} was still running from before the save loaded; finishing it.");
            }
            if (!executeActions) return action.IsStarted ? "Helper mode: finishing" : HelperStandbyStatus;
            if (action.IsStarted && action is not CombatActionComponent)
            {
                SkillAutomationHandlers.FinishHelperAction(ctx, action, ent.Id);
                return "Helper mode: finishing";
            }
            AutomationBudget.UntrackAction(action);
            cache.OwnedHelpers.Remove(ent.Id);
            return HelperStandbyStatus;
        }

        private static void RunSingleNonCombat(
            AutoContext ctx,
            StaticGameCache cache,
            GameEntity ent,
            bool enabled,
            AutomationSettings settings,
            FocusSupplyRequest? focusReq,
            bool forceAll,
            DateTime now,
            Dictionary<string, string> results)
        {
            var currentTime = ModClock.UtcNow;
            if (ModHealth.SuspendedReason(ent.Id, ent.LocalId, currentTime) is { } suspended)
            {
                results[ent.Id] = "Paused by mod health: " + suspended;
                return;
            }
            if (results.GetValueOrDefault(ent.Id)?.StartsWith("Paused by mod health:", StringComparison.Ordinal) == true)
                cache.SkillRecoveryUntil[ent.Id] = currentTime.AddSeconds(2);
            try
            {
                var liveAction = ActionFor(ent);
                if (liveAction != null && !CanRunForeground(ctx.Game, liveAction))
                {
                    results[ent.Id] = "Waiting for current action";
                    return;
                }

                // Own upgrade/task inputs are normal focused work, not a helper assignment.
                // A real external request (including combat gear/quest gear) retains its priority.
                bool ownFocusWork = false;
                if (focusReq == null && enabled && string.Equals(settings.FocusSkillId, ent.Id, StringComparison.OrdinalIgnoreCase))
                {
                    focusReq = FocusSupplyPlanner.SelectOwnFocusRequest(ctx, ent);
                    ownFocusWork = focusReq != null;
                }
                bool questOnly = focusReq?.IsQuestWork == true && !AutomationConfigStore.CanRunIndependently(ent.Id);
                if (focusReq is { Ready: false })
                {
                    if (!enabled || questOnly)
                    {
                        if (cache.OwnedHelpers.Remove(ent.Id))
                            SkillAutomationHandlers.FinishHelperAction(ctx, liveAction, ent.Id);
                        results[ent.Id] = "Waiting for " + focusReq.Requirements;
                        return;
                    }
                    cache.OwnedHelpers.Remove(ent.Id);
                    focusReq = null;
                    if (enabled && string.Equals(settings.FocusSkillId, ent.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        focusReq = FocusSupplyPlanner.SelectOwnFocusRequest(ctx, ent);
                        ownFocusWork = focusReq != null;
                    }
                }

                bool authorizedRecipe = ownFocusWork || focusReq != null;
                Item? budgetGearProject = !ownFocusWork && focusReq?.GearPriority == true ? focusReq.GearProjectItem : null;
                long ownGearGold = budgetGearProject != null
                    ? cache.GearProjectOrder.SkipWhile(item => item != budgetGearProject)
                        .Aggregate(0L, (sum, item) => AutomationBudget.AddReserve(sum, cache.GearProjectGold.GetValueOrDefault(item)))
                    : 0L;
                if (liveAction != null)
                    AutomationBudget.TrackAction(liveAction, ent.Id, ctx.ReservedUpgradeGold,
                        allowRecipeSpend: authorizedRecipe, gearProject: budgetGearProject);
                using var budgetScope = budgetGearProject != null
                    ? AutomationBudget.EnterGearUpgradeRecipe(ent.Id, ctx.ReservedUpgradeGold, budgetGearProject, ownGearGold, allowRecipeSpend: authorizedRecipe)
                    : AutomationBudget.EnterRecipe(ent.Id, ctx.ReservedUpgradeGold, allowRecipeSpend: authorizedRecipe);
                cache.WatchProduction(ent.Id, ActionFor(ent));
                // Each skill's own loadout (gear, tool, potion, utility); its Details › Loadout switches decide.
                if (!questOnly) SkillGearManager.OptimizeSkillToolbelt(ctx, ent);

                if (!forceAll && focusReq == null)
                {
                    if (ent is FarmingEntity && (now - cache.LastFarmingRunUtc).TotalSeconds < 1.50)
                        return;
                    if (ent is RanchingEntity && (now - cache.LastRanchingRunUtc).TotalSeconds < 1.50)
                        return;
                }
                if (ent is FarmingEntity) cache.LastFarmingRunUtc = now;
                else if (ent is RanchingEntity) cache.LastRanchingRunUtc = now;

                // An idle skill blocked on supplies is checked again only when the bank or its request changes, or after
                // two seconds; re-resolving every recipe chain four times a second cost ~4 ms per pass while it waited.
                int bankSig = ctx.ComputeBankSignature();
                if (!forceAll && liveAction?.IsStarted == false && cache.BlockedSkills.TryGetValue(ent.Id, out var blocked)
                    && blocked.Bank == bankSig && ReferenceEquals(blocked.Request, focusReq) && (now - blocked.At).TotalSeconds < 2.0)
                {
                    results[ent.Id] = blocked.Status;
                    return;
                }

                var theft = (ent as ThievingEntity)?.Action;
                bool theftWasStarted = theft?.IsStarted == true;
                var previousTarget = theft?.CurrentRecipe;
                cache.TrickleInputBySkill.Remove(ent.Id);
                var actionContext = ownFocusWork
                    ? new AutoContext(ctx.Cache, ctx.AutoPrepare, ctx.AutoEatEnabled, ctx.KeepOneInBank,
                        ctx.AutoOpenOpenables, ctx.ReservedUpgradeGold,
                        manualTargetLookup: id => id == ent.Id ? null : ctx.GetManualTarget(id), readOnly: ctx.ReadOnly,
                        allowGearInputSpend: false, activeGearProjectItem: null,
                        allowRecipeInputSpend: true, authorizedTargetItem: focusReq?.TargetItem)
                    : focusReq != null
                    ? new AutoContext(ctx.Cache, questOnly ? false : ctx.AutoPrepare, ctx.AutoEatEnabled, ctx.KeepOneInBank,
                        ctx.AutoOpenOpenables, ctx.ReservedUpgradeGold, manualTargetLookup: _ => null, readOnly: ctx.ReadOnly,
                        allowGearInputSpend: focusReq.IsQuestWork || focusReq.GearPriority,
                        activeGearProjectItem: focusReq.GearPriority ? focusReq.GearProjectItem : null,
                        allowRecipeInputSpend: true, authorizedTargetItem: focusReq.TargetItem)
                    : ctx.WithAuthorization(allowRecipeInputSpend: false);
                string status = DispatchNonCombatSkill(actionContext, ent, enabled && !questOnly, settings, focusReq);
                if (ownFocusWork)
                {
                    string prefix = "Focus->" + focusReq!.ForSkillName + ":";
                    if (status.StartsWith(prefix, StringComparison.Ordinal))
                        status = "Focus supplies:" + status[prefix.Length..];
                    else if (status.StartsWith("Helping ", StringComparison.Ordinal))
                        status = "Focus supplies";
                }
                if (focusReq?.GearProjectItem is { } gearGoal && gearGoal != focusReq.TargetItem
                    && status.StartsWith("Focus->", StringComparison.Ordinal))
                    status += " · for " + (gearGoal.DisplayName?.Singular ?? gearGoal.LocalId);
                bool ranHelper = focusReq != null && !ownFocusWork;
                if (!questOnly && enabled && (ranHelper || ownFocusWork) && liveAction?.IsStarted == false
                    && status.StartsWith("Waiting for ", StringComparison.Ordinal))
                {
                    string independent = DispatchNonCombatSkill(ctx.WithAuthorization(allowRecipeInputSpend: false), ent, enabled, settings, null);
                    if (liveAction.IsStarted)
                    {
                        status = independent;
                        ranHelper = false;
                    }
                }
                // A recipe fed by another skill a few units at a time crafts each unit as it arrives. Show one line for
                // both the crafting and the short waits in between, instead of flipping on every delivered unit.
                bool trickleWait = false;
                if (liveAction?.IsStarted == true)
                    cache.LastRunningStatus[ent.Id] = status;
                if (liveAction != null)
                {
                    string running = liveAction.IsStarted ? status : cache.LastRunningStatus.GetValueOrDefault(ent.Id) ?? status;
                    if (TrickleLabel(cache, ent.Id, running, now) is { } trickle)
                    {
                        status = $"{running}{TrickleSuffix}{trickle} as delivered";
                        trickleWait = !liveAction.IsStarted;
                    }
                }
                // While the action keeps running (short waits for a delivered input included), hold its line for 10 s: a task picker that alternates between
                // two tasks as single units arrive would otherwise change the line every second, while the recipe lock
                // keeps the same recipe running anyway.
                if ((liveAction?.IsStarted == true || trickleWait) && !ReportsBlocker(status))
                {
                    if (cache.RunningLineBySkill.TryGetValue(ent.Id, out var line) && line.Status != status
                        && (now - line.Since).TotalSeconds < RunningLineHoldSeconds)
                        status = line.Status;
                    else if (!cache.RunningLineBySkill.TryGetValue(ent.Id, out line) || line.Status != status)
                        cache.RunningLineBySkill[ent.Id] = (status, now);
                }
                else if (liveAction != null)
                    cache.RunningLineBySkill.Remove(ent.Id);
                if (liveAction?.IsStarted == false && !trickleWait && !ReportsBlocker(status))
                    status = $"Waiting for the game to start the action ({status})";
                if (MasteryGuildGoals.Goals.ContainsKey(ent.Id) && AutomationConfigStore.GetManualTarget(ent.Id) is "BEST_XP" or "BEST_GP")
                    status += MasteryGuildGoals.Suffix(ent.Id);
                SkillStallDetector.EvaluateSkill(ctx, cache, ent, enabled, status, ownFocusWork ? null : focusReq,
                    settings.StallThresholdMinutes, now,
                    (baseCtx, targetEnt) =>
                    {
                        var fbCtx = new AutoContext(baseCtx.Cache, baseCtx.AutoPrepare, baseCtx.AutoEatEnabled,
                            baseCtx.KeepOneInBank, baseCtx.AutoOpenOpenables, baseCtx.ReservedUpgradeGold,
                            manualTargetLookup: _ => "BEST_XP", readOnly: baseCtx.ReadOnly);
                        return DispatchNonCombatSkill(fbCtx, targetEnt, enabled, settings, null);
                    },
                    out status);
                results[ent.Id] = status;
                if (liveAction?.IsStarted == false && (trickleWait || ReportsBlocker(status)))
                    cache.BlockedSkills[ent.Id] = (now, bankSig, status, focusReq);
                else
                    cache.BlockedSkills.Remove(ent.Id);
                if (!cache.OwnsThievingAction && theft is { IsStarted: true } startedThieving
                    && (!theftWasStarted || startedThieving.CurrentRecipe != previousTarget))
                {
                    cache.OwnsThievingAction = true;
                    startedThieving.Stopped += ReleaseThieving;

                    void ReleaseThieving(object? sender, ActionEventArgs args)
                    {
                        startedThieving.Stopped -= ReleaseThieving;
                        cache.OwnsThievingAction = false;
                    }
                }
                if (ranHelper && liveAction?.IsStarted == true)
                    cache.OwnedHelpers.Add(ent.Id);
                else if (enabled)
                    cache.OwnedHelpers.Remove(ent.Id);
                ModHealth.Success(ent.Id);
            }
            catch (Exception ex)
            {
                // Repeated errors (e.g. after a game update) pause just this skill for a while instead of every pass.
                ModHealth.Failure(ent.Id, ent.LocalId, ex, ModClock.UtcNow);
                string explained = ModHealth.ExplainException(ent.LocalId, ex);
                string status = $"Err: {ex.GetType().Name}";
                if (!results.TryGetValue(ent.Id, out string? previous) || previous != status)
                    Melvor2MultiSkill.ModLogger.Error($"{ent.LocalId} automation: {explained}\n{ex}");
                results[ent.Id] = status;
            }
        }

        internal const string TrickleSuffix = " · using ";
        internal const double RunningLineHoldSeconds = 10;

        /// <summary>
        /// The trickling inputs to name on a skill's line for the task it runs: those noted this pass plus those already
        /// shown that are still being delivered, for up to 20 s after any was last noted. A new task starts a new list,
        /// so the line names only that task's inputs and doesn't change with every delivered unit.
        /// </summary>
        private static string? TrickleLabel(StaticGameCache cache, string skillId, string baseStatus, DateTime now)
        {
            cache.TrickleInputBySkill.TryGetValue(skillId, out var noted);
            if (cache.TrickleShownBySkill.TryGetValue(skillId, out var line) && (line.Base != baseStatus || now > line.Until))
            {
                cache.TrickleShownBySkill.Remove(skillId);
                line = null;
            }
            if (line == null)
            {
                if (noted == null) return null;
                line = new StaticGameCache.TrickleLine(baseStatus);
                cache.TrickleShownBySkill[skillId] = line;
            }
            if (noted != null)
            {
                if (!line.Items.Contains(noted)) line.Items.Add(noted);
                line.Until = now.AddSeconds(20);
            }
            line.Items.RemoveAll(item => !cache.IsArrivingFromOtherSkill(item, skillId));
            if (line.Items.Count == 0)
            {
                cache.TrickleShownBySkill.Remove(skillId);
                return null;
            }
            return string.Join(" and ", line.Items.Select(item => item.DisplayName?.Plural ?? item.DisplayName?.Singular ?? item.LocalId));
        }

        private static bool ReportsBlocker(string status) =>
            status.StartsWith("Need", StringComparison.OrdinalIgnoreCase)
            || status.StartsWith("Waiting", StringComparison.OrdinalIgnoreCase)
            || status.StartsWith("Wait", StringComparison.OrdinalIgnoreCase)
            || status.StartsWith("No ", StringComparison.OrdinalIgnoreCase)
            || status.StartsWith("Locked", StringComparison.OrdinalIgnoreCase)
            || status.StartsWith("Pin Locked", StringComparison.OrdinalIgnoreCase)
            || status.StartsWith("Unsafe", StringComparison.OrdinalIgnoreCase)
            || status.StartsWith("Stunned", StringComparison.OrdinalIgnoreCase)
            || status.Contains("blocked", StringComparison.OrdinalIgnoreCase);

        private static bool CanRunForeground(Game game, ActionComponent? action, bool single = false) =>
            (!single && Melvor2MultiSkill.ModController.MultiSkillEnabled)
            || !game.ActionManager.ActiveActions.Any(active => active.IsStarted && active != action);

        private static bool IsSkillActionRunning(GameEntity ent) => ActionFor(ent)?.IsStarted ?? true;

        internal static ActionComponent? ActionFor(GameEntity ent) => ent switch
        {
            WoodcuttingEntity wc => wc.Action,
            MiningEntity mn => mn.Action,
            FishingEntity fs => fs.Action,
            FiremakingEntity fm => fm.Action,
            CookingEntity ck => ck.Action,
            HerbloreEntity hb => hb.Action,
            SmithingEntity sm => sm.Action,
            CraftingEntity cr => cr.Action,
            FletchingEntity fl => fl.Action,
            RunecraftingEntity rc => rc.Action,
            BeastcraftingEntity bc => bc.Action,
            ThievingEntity th => th.Action,
            HuntingEntity hu => hu.Action,
            AgilityEntity ag => ag.Action,
            AstrologyEntity ast => ast.Action,
            _ => null
        };

        private static void BuildSnapshot(
            AutoContext ctx,
            StaticGameCache cache,
            AutomationSettings settings,
            IReadOnlyDictionary<string, FocusSupplyRequest> focusOverrides)
        {
            var entities = cache.SkillEntities;
            var results = cache.LastSkillResults;
            _snapshot.Clear();
            foreach (var ent in entities)
            {
                var (done, total, _) = AutoContext.GetMasterySummary((ent as IMasteryGuildEntity)?.MasteryGuild);
                focusOverrides.TryGetValue(ent.Id, out var request);
                if (request != null && !request.IsQuestWork && (string.Equals(ent.Id, settings.FocusSkillId, StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrEmpty(request.ForSkillId) && string.Equals(ent.Id, request.ForSkillId, StringComparison.OrdinalIgnoreCase))))
                    request = null;
                bool isFocusSupply = request != null && AutomationConfigStore.IsAssignedHelper(ent.Id);
                string? manualKey = AutomationConfigStore.GetManualTarget(ent.Id);
                string manualLabel = ResolveManualTargetLabel(ctx.Game, ent, manualKey);

                bool unlocked = ctx.IsEntityUnlocked(ent);
                string status = results.TryGetValue(ent.Id, out var current) ? current : "Idle";
                // A line already saying the skill uses a delivered input as it arrives stays as it is between units.
                if (ent.Id == settings.FocusSkillId && unlocked && ActionFor(ent)?.IsStarted == false
                    && AutomationConfigStore.IsSkillEnabled(ent.Id) && !status.Contains(" as delivered", StringComparison.Ordinal))
                {
                    var helpers = cache.HelperNamesScratch;
                    helpers.Clear();
                    foreach (var pair in focusOverrides)
                    {
                        if (pair.Key == ent.Id || pair.Value.ForSkillId != ent.Id || !pair.Value.Ready) continue;
                        string hName = cache.SkillById.GetValueOrDefault(pair.Key)?.DisplayName?.Text ?? pair.Key.Split(':')[^1];
                        if (!helpers.Contains(hName))
                        {
                            helpers.Add(hName);
                            if (helpers.Count >= 3) break;
                        }
                    }
                    if (helpers.Count > 0)
                        status += " · Supplies: " + string.Join(", ", helpers);
                    else if (cache.CachedFocusShopGoldNeeded > 0)
                        status += $" · Upgrade needs {cache.CachedFocusShopGoldNeeded:N0} GP";
                }

                cache.StallTrackers.TryGetValue(ent.Id, out var stallTracker);
                bool isStalled = stallTracker?.IsStalled == true && (viewModelStallAllowed(ent, status, request));
                static bool viewModelStallAllowed(GameEntity e, string st, FocusSupplyRequest? req) =>
                    !string.IsNullOrEmpty(st) || req != null;
                var view = new AutomationSkillViewModel
                {
                    EntityId = ent.Id,
                    LocalId = ent.LocalId,
                    DisplayName = ent.DisplayName?.Text ?? ent.LocalId,
                    IsCombat = CombatLocalIds.Contains(ent.LocalId),
                    IsUnlocked = unlocked,
                    IsEnabled = AutomationConfigStore.IsSkillEnabled(ent.Id),
                    IsGearSelected = settings.CombatBestGear && string.Equals(settings.CombatTrainingSkillId, ent.Id, StringComparison.OrdinalIgnoreCase),
                    IsFocusSelected = string.Equals(settings.FocusSkillId, ent.Id, StringComparison.OrdinalIgnoreCase),
                    IsFocusSupply = isFocusSupply,
                    CanHelp = AutomationConfigStore.CanHelp(ent.Id),
                    IsHelperMode = AutomationConfigStore.IsHelperMode(ent.Id),
                    SupplyRequest = isFocusSupply ? request : null,
                    HelperDetails = isFocusSupply ? request!.Describe(ctx) : string.Empty,
                    HelperBlocker = isFocusSupply && !request!.Ready ? request.DescribeBlocker(ctx) : string.Empty,
                    BudgetStatus = AutomationBudget.GetBlockReason(ent.Id) ?? string.Empty,
                    ManualTargetKey = manualKey,
                    ManualTargetLabel = manualLabel,
                    MasteryDone = done,
                    MasteryTotal = total,
                    Status = status,
                    UnlockHint = !unlocked ? AutoContext.DescribeUnlockRequirements(ctx, ent) : string.Empty,
                    IsStalled = isStalled,
                    StallReason = isStalled ? stallTracker!.BlockingChain : string.Empty
                };
                SkillProgression.Update(ctx, entity: ent, view, request,
                    ent is ILeveledEntity<ExperienceComponent> { Experience.IsAtLevelCap: true });
                _snapshot.Add(view);
                if (AutomationConfigStore.AutomationRunning && (view.IsEnabled || view.IsFocusSupply))
                    SkillDecisionHistory.Record(ctx.Game, view);

            }
        }

        public static void ResetSessionState(Game? game)
        {
            if (game != null)
            {
                try { FocusSupplyPlanner.FlushHelperJobs(StaticGameCache.Get(game)); } catch { }
            }
            ModNotifications.Reset();
            ModWatchdog.ResetSessionState();
            ModHealth.ResetRuntimeState();
            GameIds.ResetSessionState();
            _snapshot.Clear();
            _focusSummary = "None";
            _gearSummary = "Auto Combat";
            _autoSellSummary = "Off";
            AutomationConfigStore.ResetSessionState();
            AutomationConfigStore.UnloadSaveProfile();
            AutomationBudget.ClearSessionState();
            SkillAutomationHandlers.ClearSessionCaches();
            MasteryGuildGoals.Reset();
            StaticGameCache.Detach(game);
        }

        internal static string ResolveManualTargetLabel(Game game, GameEntity ent, string? manualKey)
        {
            if (string.IsNullOrWhiteSpace(manualKey)) return "Auto";
            if (manualKey.Equals("BEST_XP", StringComparison.OrdinalIgnoreCase)) return "Best XP per hour";
            if (manualKey.Equals("BEST_GP", StringComparison.OrdinalIgnoreCase)) return "Most profit per hour";
            foreach (var (key, label) in SkillAutomationHandlers.GetSkillTargetOptions(game, ent))
                if (key.Equals(manualKey, StringComparison.OrdinalIgnoreCase)) return label;

            static bool Matches(string localId, string fullId, string key) =>
                localId.Equals(key, StringComparison.OrdinalIgnoreCase) || fullId.Equals(key, StringComparison.OrdinalIgnoreCase);

            string? resolved = ent switch
            {
                WoodcuttingEntity wc => wc.Action.Trees.Values.Select(t => t.Recipe)
                    .FirstOrDefault(t => Matches(t.LocalId, t.Id, manualKey))?.DisplayName?.Text,
                MiningEntity mn => mn.Action.Rocks.Values.Select(r => r.Recipe)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                FishingEntity fs => fs.Action.Recipes.Values.Select(r => r.Recipe)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                FiremakingEntity fm => fm.Action.ActiveRecipes.Values.Select(r => r.Recipe)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                CookingEntity ck => ck.Action.ActiveRecipes.Values.Select(r => r.Recipe)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                HerbloreEntity hb => hb.Action.ActiveRecipes.Values.Select(r => r.Recipe)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                SmithingEntity sm => sm.Action.ActiveRecipes.Values.Select(r => r.Recipe)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                CraftingEntity cr => cr.Action.ActiveRecipes.Values.Select(r => r.Recipe)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                FletchingEntity fl => fl.Action.ActiveRecipes.Values.Select(r => r.Recipe)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                RunecraftingEntity rc => rc.Action.ActiveRecipes.Values.Select(r => r.Recipe)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                BeastcraftingEntity bc => bc.Action.ActiveRecipes.Values.Select(r => r.Recipe)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                ThievingEntity th => th.Action.ActiveRecipes.Values.Select(r => r.Recipe)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                HuntingEntity hu => hu.Action.Animals.Values.Select(a => a.Animal)
                    .FirstOrDefault(a => Matches(a.LocalId, a.Id, manualKey))?.DisplayName?.Text,
                FarmingEntity frm => frm.Passive.ActiveCategories.Values.SelectMany(cat => cat.Recipes)
                    .FirstOrDefault(r => Matches(r.LocalId, r.Id, manualKey))?.DisplayName?.Text,
                RanchingEntity rnc => rnc.Passive.ActiveLand.Values.SelectMany(l => l.DummyActiveEnclosures.Values)
                    .SelectMany(e => e.DummyActiveAnimals.Keys)
                    .FirstOrDefault(a => Matches(a.LocalId, a.Id, manualKey))?.DisplayName?.GetPluralText(1),
                AstrologyEntity ast => ast.Action.ActiveConstellations.Values.Select(c => c.Constellation)
                    .FirstOrDefault(c => Matches(c.LocalId, c.Id, manualKey))?.DisplayName?.Text,
                _ => null
            };
            return string.IsNullOrWhiteSpace(resolved) ? manualKey : resolved;
        }

        private static string DispatchNonCombatSkill(
            AutoContext ctx,
            GameEntity ent,
            bool guildAutoEnabled,
            AutomationSettings settings,
            FocusSupplyRequest? focusReq)
        {
            return ent switch
            {
                WoodcuttingEntity wc => SkillAutomationHandlers.HandleWoodcutting(ctx, wc, focusReq),
                MiningEntity mn => SkillAutomationHandlers.HandleMining(ctx, mn, focusReq),
                FishingEntity fs => SkillAutomationHandlers.HandleFishing(ctx, fs, focusReq),
                FiremakingEntity fm => SkillAutomationHandlers.HandleFiremaking(ctx, fm, focusReq),
                CookingEntity ck => SkillAutomationHandlers.HandleCooking(ctx, ck, focusReq),
                HerbloreEntity hb => SkillAutomationHandlers.HandleHerblore(ctx, hb, focusReq),
                SmithingEntity sm => SkillAutomationHandlers.HandleArtisan(ctx, sm.Action, sm.MasteryGuild, sm.Toolbelt, sm.ToolbeltEquipping, focusReq),
                CraftingEntity cr => SkillAutomationHandlers.HandleArtisan(ctx, cr.Action, cr.MasteryGuild, cr.Toolbelt, cr.ToolbeltEquipping, focusReq),
                FletchingEntity fl => SkillAutomationHandlers.HandleArtisan(ctx, fl.Action, fl.MasteryGuild, fl.Toolbelt, fl.ToolbeltEquipping, focusReq),
                RunecraftingEntity rc => SkillAutomationHandlers.HandleArtisan(ctx, rc.Action, rc.MasteryGuild, rc.Toolbelt, rc.ToolbeltEquipping, focusReq),
                BeastcraftingEntity bc => SkillAutomationHandlers.HandleArtisan(ctx, bc.Action, bc.MasteryGuild, bc.Toolbelt, bc.ToolbeltEquipping, focusReq),
                ThievingEntity th => SkillAutomationHandlers.HandleThieving(ctx, th, focusReq),
                HuntingEntity hu => SkillAutomationHandlers.HandleHunting(ctx, hu, focusReq),
                AgilityEntity ag => SkillAutomationHandlers.HandleAgility(ctx, ag, focusReq),
                AstrologyEntity ast => SkillAutomationHandlers.HandleAstrology(ctx, ast, focusReq),
                FarmingEntity frm => SkillAutomationHandlers.HandleFarming(ctx, frm, guildAutoEnabled, settings.Farming!, focusReq),
                RanchingEntity rnc => SkillAutomationHandlers.HandleRanching(ctx, rnc, guildAutoEnabled, settings.Ranching!, focusReq),
                _ => "Unsupported"
            };
        }
    }
}
