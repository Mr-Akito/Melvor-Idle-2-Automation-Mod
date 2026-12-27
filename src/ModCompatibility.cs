#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Melvor2MultiSkillMod.Automation
{
    internal sealed record CompatibilityReport(
        string GameAssemblyName,
        string GameAssemblyVersion,
        int CheckedHooks,
        int CheckedMembers,
        IReadOnlyList<string> MissingHooks,
        IReadOnlyList<string> MissingMembers,
        IReadOnlyList<string> WatchTypes)
    {
        public bool Ok => MissingHooks.Count == 0 && MissingMembers.Count == 0;
    }

    /// <summary>
    /// Pure-reflection compatibility pre-check against any target <c>GamesByMalcs.Melvor2.dll</c>
    /// without starting Godot or running game code, plus a type-watch for reset/prestige/gamemode additions.
    /// </summary>
    internal static class ModCompatibility
    {
        private const BindingFlags AnyMember =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private sealed record HookSpec(string Feature, string TypeName, string MethodName, string[]? ParamTypeNames = null);
        private sealed record MemberSpec(string Purpose, string TypeName, string MemberName, bool IsProperty = false, bool IsField = false);

        private static readonly HookSpec[] HookSpecs =
        {
            new("Multi-skill", "GamesByMalcs.Melvor2.Components.Actions.ActiveActionManager", "TryStopActive"),
            new("Mod Menu", "GamesByMalcs.Melvor2.GameMenus.GameView", "Bind"),
            new("Mod Menu", "GamesByMalcs.Melvor2.GameMenus.GameView", "Unbind"),
            new("Startup log", "GamesByMalcs.Melvor2.MainMenu.MainMenuView", "_Ready"),
            new("Sidebar action rings", "GamesByMalcs.Melvor2.GameMenus.SidebarLegacy.GameSidebarLegacy", "Update"),
            new("Sidebar action rings", "GamesByMalcs.Melvor2.GameMenus.SidebarLegacy.GameSidebarLegacy", "ActionManagerActionStoppedHandler"),
            new("Sidebar action rings", "GamesByMalcs.Melvor2.GameMenus.Sidebar.GameSidebar", "Update"),
            new("Page tracking", "GamesByMalcs.Melvor2.GameMenus.GameView", "SetCurrentPage", new[] { "GamesByMalcs.Melvor2.GameMenus.Pages.GamePage" }),
            new("Sleep and wake guard", "GamesByMalcs.Melvor2.Core.SleepDetection.SleepDetector", "SyncTimerTimeoutHandler"),
            new("Sleep and wake guard", "GamesByMalcs.Melvor2.Main+GameState", "OnOfflineProgressEnd"),
            new("Sleep and wake guard", "GamesByMalcs.Melvor2.Entities.OfflineProgress.OfflineProgressEntity", "ShowOfflineSummary"),
            new("Welcome modal close guard", "GamesByMalcs.Melvor2.Entities.OfflineProgress.OfflineSnapshotModal", "_Ready"),
            new("Welcome modal close guard", "GamesByMalcs.Melvor2.Modals.Modal", "Close"),
            new("Welcome modal close guard", "GamesByMalcs.Melvor2.Modals.Modal", "SetClosing"),
            new("Skill header XP", "GamesByMalcs.Melvor2.Components.Experience.HeaderExperienceComponentView", "UpdateExperienceProgress"),
            new("Offline catch-up guard", "GamesByMalcs.Melvor2.Main+GameState", "RunOfflineTicks"),
            new("Offline summary start", "GamesByMalcs.Melvor2.Main+GameState", "RunOfflineProgress"),
            new("Offline summary return", "GamesByMalcs.Melvor2.Main+GameState", "OnOfflineProgressEnd"),
            new("Measured action GP", "GamesByMalcs.Melvor2.Components.Actions.ActionComponent", "Tick"),
            new("Production tracking", "GamesByMalcs.Melvor2.Components.Actions.ActionComponent", "TryAddItem",
                new[] { "GamesByMalcs.Melvor2.Data.Items.Item", "System.Int32" }),
            new("Production tracking", "GamesByMalcs.Melvor2.Entities.Fishing.FishingActionComponent", "RollForPriorityProduct",
                new[] { "GamesByMalcs.Melvor2.Data.Items.Item" }),
            new("Per-skill GP budgets", "GamesByMalcs.Melvor2.Components.CurrencyWallets.WalletTransaction", "Validate"),
            new("Per-skill GP budgets", "GamesByMalcs.Melvor2.Components.CurrencyWallets.WalletTransaction", "Execute"),
            new("Per-skill GP budgets", "GamesByMalcs.Melvor2.Components.Inventories.InventoryTransaction", "Validate"),
            new("Per-skill GP budgets", "GamesByMalcs.Melvor2.Components.Inventories.InventoryTransaction", "Execute"),
            new("Per-skill GP budgets", "GamesByMalcs.Melvor2.Entities.Fishing.FishingBaitComponent", "ConsumeSelectedBait"),
            new("Per-skill GP budgets", "GamesByMalcs.Melvor2.Entities.Agility.ActiveAgilityCoursePath", "Start"),
            new("Per-skill GP budgets", "GamesByMalcs.Melvor2.Entities.Ranching.ActiveRanchingEnclosure", "AutoRebuyAnimal"),
            new("GP spent tracking", "GamesByMalcs.Melvor2.Components.Shop.ShopComponent", "ProcessPurchase",
                new[] { "GamesByMalcs.Melvor2.Entities.Shop.ShopPurchase", "System.Int32" }),
            new("Rare Events", "GamesByMalcs.Melvor2.Components.RareEvents.ActiveRareBonusesEvent", "Pause"),
            new("Rare Events", "GamesByMalcs.Melvor2.Modals.RareEventObservedModal", "_Ready"),
            new("Rare Events", "GamesByMalcs.Melvor2.Modals.RareEventObservedModal", "SetRareEvent"),
            new("Save backups on close", "GamesByMalcs.Melvor2.Main", "HandleQuitRequestAsync"),
            new("Save backups on close", "GamesByMalcs.Melvor2.GameMenus.GameView", "SaveAndExitToMainMenu"),
            new("Save backups on close", "GamesByMalcs.Melvor2.Settings.LocalSettingsManager", "OnApplicationExit")
        };

        private static readonly MemberSpec[] MemberSpecs =
        {
            new("Per-character profiles", "GamesByMalcs.Melvor2.Saves.SaveManager", "HasActiveSaveId", IsProperty: true),
            new("Per-character profiles", "GamesByMalcs.Melvor2.Saves.SaveManager", "ActiveSaveId", IsProperty: true),
            new("Per-character profiles", "GamesByMalcs.Melvor2.Saves.SaveManager", "ActiveSaveSource", IsProperty: true),
            new("Backup header verification", "GamesByMalcs.Melvor2.Saves.SaveManager", "TryGetHeaderFromSaveData"),
            new("Offline progress link", "GamesByMalcs.Melvor2.Main+GameState", "Game", IsProperty: true),
            new("Offline progress link", "GamesByMalcs.Melvor2.Main+GameState", "OfflineCounter", IsProperty: true),
            new("Sidebar action rings", "GamesByMalcs.Melvor2.GameMenus.Sidebar.GameSidebar", "UpdateForActiveAction"),
            new("Sidebar legacy timers", "GamesByMalcs.Melvor2.GameMenus.Pages.LegacySkillNavigationButton", "ShowActionTimer"),
            new("Sidebar legacy timers", "GamesByMalcs.Melvor2.GameMenus.Pages.LegacySkillNavigationButton", "HideActionTimer"),
            new("Game tick", "GamesByMalcs.Melvor2.Game", "IsSaveLoaded", IsProperty: true),
            new("Game tick", "GamesByMalcs.Melvor2.Game", "CharacterName", IsProperty: true),
            new("Game tick", "GamesByMalcs.Melvor2.Game", "Entities", IsProperty: true),
            new("Game tick", "GamesByMalcs.Melvor2.Game", "Data", IsProperty: true),
            new("Game tick", "GamesByMalcs.Melvor2.Game", "Bank", IsProperty: true),
            new("Game tick", "GamesByMalcs.Melvor2.Game", "Combat", IsProperty: true)
        };

        private static readonly string[] WatchKeywords =
        {
            "Prestige", "Rebirth", "NewGamePlus", "ResetSave", "SaveReset", "Hardcore", "Gamemode"
        };

        public static CompatibilityReport Inspect(Assembly gameAsm)
        {
            if (gameAsm == null) throw new ArgumentNullException(nameof(gameAsm));

            var missingHooks = new List<string>();
            foreach (var hook in HookSpecs)
            {
                Type? type = gameAsm.GetType(hook.TypeName);
                MethodInfo? method = FindMethod(type, hook.MethodName, hook.ParamTypeNames);
                if (method == null)
                {
                    string sig = hook.ParamTypeNames == null
                        ? $"{hook.TypeName}.{hook.MethodName}"
                        : $"{hook.TypeName}.{hook.MethodName}({string.Join(", ", hook.ParamTypeNames.Select(ShortTypeName))})";
                    missingHooks.Add($"[{hook.Feature}] {sig}");
                }
            }

            var missingMembers = new List<string>();
            foreach (var member in MemberSpecs)
            {
                Type? type = gameAsm.GetType(member.TypeName);
                bool found = type != null && (member.IsProperty
                    ? type.GetProperty(member.MemberName, AnyMember) != null
                    : member.IsField
                        ? type.GetField(member.MemberName, AnyMember) != null
                        : type.GetMethods(AnyMember).Any(m => m.Name == member.MemberName));
                if (!found)
                    missingMembers.Add($"[{member.Purpose}] {member.TypeName}.{member.MemberName}");
            }

            var watchTypes = new List<string>();
            try
            {
                foreach (Type t in gameAsm.GetTypes())
                {
                    if (t.IsNested && t.Name is "MethodName" or "PropertyName" or "SignalName") continue;
                    string name = t.FullName ?? t.Name;
                    if (name.Contains("<>c", StringComparison.Ordinal)) continue;
                    foreach (string kw in WatchKeywords)
                    {
                        if (name.Contains(kw, StringComparison.OrdinalIgnoreCase))
                        {
                            watchTypes.Add(name);
                            break;
                        }
                    }
                }
            }
            catch (ReflectionTypeLoadException rtle)
            {
                foreach (Type? t in rtle.Types)
                {
                    if (t == null || (t.IsNested && t.Name is "MethodName" or "PropertyName" or "SignalName")) continue;
                    string name = t.FullName ?? t.Name;
                    if (name.Contains("<>c", StringComparison.Ordinal)) continue;
                    foreach (string kw in WatchKeywords)
                    {
                        if (name.Contains(kw, StringComparison.OrdinalIgnoreCase))
                        {
                            watchTypes.Add(name);
                            break;
                        }
                    }
                }
            }
            watchTypes.Sort(StringComparer.Ordinal);

            var asmName = gameAsm.GetName();
            return new CompatibilityReport(
                asmName.Name ?? "GamesByMalcs.Melvor2",
                asmName.Version?.ToString() ?? "unknown",
                HookSpecs.Length,
                MemberSpecs.Length,
                missingHooks,
                missingMembers,
                watchTypes);
        }

        public static string FormatReport(CompatibilityReport report)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Compatibility check: {report.GameAssemblyName} v{report.GameAssemblyVersion}");
            sb.AppendLine($"Hooks checked: {report.CheckedHooks - report.MissingHooks.Count}/{report.CheckedHooks} ok");
            sb.AppendLine($"Reflected members checked: {report.CheckedMembers - report.MissingMembers.Count}/{report.CheckedMembers} ok");
            if (report.MissingHooks.Count > 0)
            {
                sb.AppendLine("Missing Harmony hooks:");
                foreach (string h in report.MissingHooks) sb.AppendLine("  - " + h);
            }
            if (report.MissingMembers.Count > 0)
            {
                sb.AppendLine("Missing reflected members:");
                foreach (string m in report.MissingMembers) sb.AppendLine("  - " + m);
            }
            sb.AppendLine($"Reset/prestige/gamemode watch types ({report.WatchTypes.Count}): {(report.WatchTypes.Count == 0 ? "none" : string.Join(", ", report.WatchTypes))}");
            sb.Append("Result: ").Append(report.Ok ? "PASS" : "FAIL");
            return sb.ToString();
        }

        private static MethodInfo? FindMethod(Type? type, string name, string[]? paramTypeNames)
        {
            if (type == null) return null;
            if (paramTypeNames == null)
                return type.GetMethods(AnyMember).FirstOrDefault(m => m.Name == name);
            foreach (var method in type.GetMethods(AnyMember))
            {
                if (method.Name != name) continue;
                var parameters = method.GetParameters();
                if (parameters.Length != paramTypeNames.Length) continue;
                bool match = true;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (!string.Equals(parameters[i].ParameterType.FullName, paramTypeNames[i], StringComparison.Ordinal))
                    {
                        match = false;
                        break;
                    }
                }
                if (match) return method;
            }
            return null;
        }

        private static string ShortTypeName(string fullName)
        {
            int dot = fullName.LastIndexOf('.');
            return dot >= 0 ? fullName[(dot + 1)..] : fullName;
        }
    }
}
