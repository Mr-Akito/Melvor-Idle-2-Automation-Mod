#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text.Json;
using System.Threading;
using GamesByMalcs.Melvor2.Components.Experience;
using Godot;
using HarmonyLib;
using Melvor2MultiSkillMod.Automation;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.CategorizedCraftingAction;
using GamesByMalcs.Melvor2.Components.CombatAreas;
using GamesByMalcs.Melvor2.Core.SleepDetection;
using GamesByMalcs.Melvor2.Core.TickTimer.Views;
using GamesByMalcs.Melvor2.Data;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Data.Recipes;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Entities.Astrology;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Components.CurrencyWallets;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.OfflineProgress;
using GamesByMalcs.Melvor2.Modals;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using GamesByMalcs.Melvor2.GameMenus;
using GamesByMalcs.Melvor2.GameMenus.Pages;
using GamesByMalcs.Melvor2.GameMenus.Sidebar;
using GamesByMalcs.Melvor2.GameMenus.SidebarLegacy;

internal static class StartupHook
{
    public static void Initialize()
    {
        Melvor2MultiSkill.ModBootstrap.Install();
    }

    [UnmanagedCallersOnly]
    public static int NativeEntry(IntPtr arg, int argSize)
    {
        try
        {
            Melvor2MultiSkill.ModBootstrap.Install();
            return 0;
        }
        catch
        {
            return -1;
        }
    }
}

namespace Melvor2MultiSkill
{
    internal static class ModLogger
    {
        // the mod assembly is loaded twice in one game process (the native bootstrap in the default load context, then
        // again next to the game in its isolated load context), and each copy has its own statics. Before, the second copy's
        // Init copied the first copy's few startup lines over mod.previous.log, so the log of a crashed session was lost.
        // Both copies now share one writer, one lock and one byte count through process-wide AppDomain data (framework types
        // only), and only the first Init in a process keeps the earlier sessions' logs.
        private const string SharedKey = "Melvor2MultiSkillMod.ModLog.v2";
        private const int LockIx = 0, WriterIx = 1, BytesIx = 2, PathIx = 3;
        private static object?[]? _shared;
        internal static long MaxSessionLogBytes { get; set; } = 1024L * 1024L;
        internal const int MaxSessionArchives = 2;
        /// <summary>Earlier sessions kept at launch: mod.previous.log (last session), mod.previous2.log, mod.previous3.log,
        /// each with its in-session archives (.1, .2). At most (1 + MaxSessionArchives) MB per session.</summary>
        internal const int KeptPreviousSessions = 3;

        private static object?[] Shared()
        {
            var state = _shared;
            if (state != null) return state;
            lock (string.Intern(SharedKey))
            {
                if (AppDomain.CurrentDomain.GetData(SharedKey) is not object?[] existing || existing.Length != 4 || existing[LockIx] == null)
                {
                    existing = new object?[] { new object(), null, 0L, string.Empty };
                    AppDomain.CurrentDomain.SetData(SharedKey, existing);
                }
                return _shared = existing;
            }
        }

        private static string LogPath(object?[] state) => state[PathIx] as string ?? string.Empty;

        public static void Init(string modDir)
        {
            var state = Shared();
            lock (state[LockIx]!)
            {
                // The other copy (or an earlier call) already opened this session's log: share it, keep the old logs.
                if (LogPath(state).Length > 0) return;
                string path = Path.Combine(modDir, "mod.log");
                state[PathIx] = path;
                try
                {
                    KeepPreviousSessions(modDir, path);
                    OpenFreshLogLocked(state, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Melvor2MultiSkillMod initialized (pid {System.Environment.ProcessId})");
                }
                catch
                {
                    state[WriterIx] = null;
                }
            }
        }

        /// <summary>Moves the last sessions' logs one generation back (mod.log -> mod.previous.log -> mod.previous2.log ...),
        /// dropping the oldest, so a crashed session's full log survives the restart.</summary>
        private static void KeepPreviousSessions(string modDir, string logPath)
        {
            if (!File.Exists(logPath)) return;
            string Generation(int generation, int part) => Path.Combine(modDir,
                (generation == 1 ? "mod.previous.log" : $"mod.previous{generation}.log") + (part == 0 ? "" : "." + part));
            string Current(int part) => part == 0 ? logPath : $"{logPath}.{part}";
            void TryMove(string from, string to)
            {
                try { if (File.Exists(from)) File.Move(from, to, overwrite: true); }
                catch { }
            }
            for (int part = 0; part <= MaxSessionArchives; part++)
            {
                try { if (File.Exists(Generation(KeptPreviousSessions, part))) File.Delete(Generation(KeptPreviousSessions, part)); }
                catch { }
            }
            for (int generation = KeptPreviousSessions - 1; generation >= 1; generation--)
                for (int part = 0; part <= MaxSessionArchives; part++)
                    TryMove(Generation(generation, part), Generation(generation + 1, part));
            for (int part = 0; part <= MaxSessionArchives; part++)
                TryMove(Current(part), Generation(1, part));
        }

        private static void OpenFreshLogLocked(object?[] state, string headerLine)
        {
            var stream = new FileStream(LogPath(state), FileMode.Create, System.IO.FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            var writer = new StreamWriter(stream) { AutoFlush = true };
            writer.WriteLine(headerLine);
            state[WriterIx] = writer;
            state[BytesIx] = (long)(System.Text.Encoding.UTF8.GetByteCount(headerLine) + System.Environment.NewLine.Length);
        }

        private static void RotateWithinSessionLocked(object?[] state)
        {
            try
            {
                (state[WriterIx] as StreamWriter)?.Dispose();
                state[WriterIx] = null;
                string logPath = LogPath(state);
                for (int i = MaxSessionArchives; i >= 1; i--)
                {
                    string src = i == 1 ? logPath : $"{logPath}.{i - 1}";
                    string dst = $"{logPath}.{i}";
                    if (File.Exists(dst)) File.Delete(dst);
                    if (File.Exists(src)) File.Move(src, dst, overwrite: true);
                }
                OpenFreshLogLocked(state, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Melvor2MultiSkillMod log rolled (kept {MaxSessionArchives} archive(s))");
            }
            catch
            {
                state[WriterIx] = null;
            }
        }

        public static void Info(string message) => Write("INFO", message);
        public static void Warn(string message)
        {
            ModNotifications.Post(NoticeLevel.Warning, message);
            Write("WARN", message);
        }
        public static void Error(string message)
        {
            ModNotifications.Post(NoticeLevel.Error, message);
            Write("ERROR", message);
        }

        private static void Write(string level, string message)
        {
            var state = Shared();
            try
            {
                lock (state[LockIx]!)
                {
                    string logPath = LogPath(state);
                    if (logPath.Length == 0) return;
                    string line = $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] {message}";
                    int lineBytes = System.Text.Encoding.UTF8.GetByteCount(line) + System.Environment.NewLine.Length;
                    long written = state[BytesIx] is long bytes ? bytes : 0L;
                    if (MaxSessionLogBytes > 0 && written + lineBytes > MaxSessionLogBytes)
                    {
                        RotateWithinSessionLocked(state);
                        written = state[BytesIx] is long rolled ? rolled : 0L;
                    }
                    if (state[WriterIx] is StreamWriter writer) writer.WriteLine(line);
                    else File.AppendAllText(logPath, line + System.Environment.NewLine);
                    state[BytesIx] = written + lineBytes;
                }
            }
            catch
            {
            }
        }

        internal static void ResetForTest(string? logPath = null)
        {
            var state = Shared();
            lock (state[LockIx]!)
            {
                (state[WriterIx] as StreamWriter)?.Dispose();
                state[WriterIx] = null;
                state[BytesIx] = 0L;
                state[PathIx] = logPath ?? string.Empty;
                if (!string.IsNullOrEmpty(logPath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(logPath) ?? ".");
                    OpenFreshLogLocked(state, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Melvor2MultiSkillMod initialized");
                }
            }
        }
    }

    internal static class ModBootstrap
    {
        private static int _installed;
        private static int _attached;
        private static string _modDir = string.Empty;
        private static string _gameDataDir = string.Empty;
        private static readonly HashSet<AssemblyLoadContext> HookedContexts = new HashSet<AssemblyLoadContext>();

        public static string ModDir => _modDir;

        public static void Install()
        {
            if (Interlocked.Exchange(ref _installed, 1) != 0) return;

            string asmLoc = typeof(ModBootstrap).Assembly.Location;
            _modDir = Path.GetDirectoryName(asmLoc) ?? AppContext.BaseDirectory;
            string? gameRoot = Directory.GetParent(_modDir)?.FullName;
            if (!string.IsNullOrEmpty(gameRoot))
            {
                string candidate = Path.Combine(gameRoot, "data_GamesByMalcs.Melvor2_windows_x86_64");
                if (Directory.Exists(candidate))
                {
                    _gameDataDir = candidate;
                }
            }
            if (string.IsNullOrEmpty(_gameDataDir))
            {
                _gameDataDir = AppContext.BaseDirectory;
            }

            ModLogger.Init(_modDir);
            ModLogger.Info($"ModDir={_modDir} | GameDataDir={_gameDataDir}");

            AttachContextResolver(AssemblyLoadContext.Default);
            AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;

            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (string.Equals(loaded.GetName().Name, "GamesByMalcs.Melvor2", StringComparison.Ordinal))
                {
                    OnGameAssemblyLoaded(loaded);
                    break;
                }
            }
        }

        private static void AttachContextResolver(AssemblyLoadContext? ctx)
        {
            if (ctx == null) return;
            lock (HookedContexts)
            {
                if (!HookedContexts.Add(ctx)) return;
            }
            ctx.Resolving += ResolveAssembly;
        }

        private static Assembly? ResolveAssembly(AssemblyLoadContext context, AssemblyName name)
        {
            if (string.IsNullOrEmpty(name.Name)) return null;

            string modCandidate = Path.Combine(_modDir, name.Name + ".dll");
            if (File.Exists(modCandidate))
            {
                ModLogger.Info($"Resolving {name.Name} from ModDir into ALC '{context.Name ?? "Default"}'");
                return context.LoadFromAssemblyPath(modCandidate);
            }

            string gameCandidate = Path.Combine(_gameDataDir, name.Name + ".dll");
            if (File.Exists(gameCandidate))
            {
                return context.LoadFromAssemblyPath(gameCandidate);
            }

            return null;
        }

        private static void OnAssemblyLoad(object? sender, AssemblyLoadEventArgs args)
        {
            Assembly asm = args.LoadedAssembly;
            if (string.Equals(asm.GetName().Name, "GamesByMalcs.Melvor2", StringComparison.Ordinal))
            {
                OnGameAssemblyLoaded(asm);
            }
        }

        private static void OnGameAssemblyLoaded(Assembly gameAsm)
        {
            if (Interlocked.Exchange(ref _attached, 1) != 0) return;

            AssemblyLoadContext? gameAlc = AssemblyLoadContext.GetLoadContext(gameAsm);
            ModLogger.Info($"GamesByMalcs.Melvor2 loaded in ALC: '{gameAlc?.Name ?? "<null>"}' (IsDefault={gameAlc == AssemblyLoadContext.Default})");

            if (gameAlc != null && gameAlc != AssemblyLoadContext.Default)
            {
                AttachContextResolver(gameAlc);
                string modPath = typeof(ModBootstrap).Assembly.Location;
                Assembly modInGameAlc = gameAlc.LoadFromAssemblyPath(modPath);
                Type? entryType = modInGameAlc.GetType("Melvor2MultiSkill.ModController");
                MethodInfo? attachMethod = entryType?.GetMethod("Attach", BindingFlags.Public | BindingFlags.Static);
                attachMethod?.Invoke(null, new object[] { gameAsm, _modDir });
                return;
            }

            InvokeControllerAttach(gameAsm, _modDir);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void InvokeControllerAttach(Assembly gameAsm, string modDir)
        {
            ModController.Attach(gameAsm, modDir);
        }
    }

    internal sealed class ModConfig
    {
        internal const int CurrentSchemaVersion = 1;
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public bool MultiSkillEnabled { get; set; } = true;
        public bool ShowHud { get; set; } = true;
        public bool HudCollapsed { get; set; } = false;
        public float HudX { get; set; } = -1f;
        public float HudY { get; set; } = -1f;
        public bool ShowAutomation { get; set; } = true;
        public bool AutoPrepare { get; set; } = true;
        public bool AutoCheckUpdates { get; set; } = true;
        public string SkippedUpdateVersion { get; set; } = string.Empty;
        public System.Collections.Generic.Dictionary<string, bool> AutoSkills { get; set; } = new(System.StringComparer.OrdinalIgnoreCase);
    }

    public static class ModController
    {
        private static int _patched;
        private static string _modDir = string.Empty;
        private static string _configPath = string.Empty;
        private static ModConfig _config = new ModConfig();
        private static Harmony? _harmony;

        internal static bool AllowStopAll;
        internal static bool DeferConfigOverwrite { get; private set; }
        internal static string? ConfigLoadWarning { get; private set; }
        internal static string? ConfigSaveWarning { get; private set; }

        internal static ModConfig Config => _config;
        internal static string ModDirectory => _modDir;
        internal static bool MultiSkillEnabled
        {
            get => ModHealth.IsOk("Multi-skill (several actions at once)")
                && (AutomationConfigStore.ActiveMultiSkillOverride ?? _config.MultiSkillEnabled);
            set
            {
                if (AutomationConfigStore.TrySetProfileMultiSkill(value)) return;
                _config.MultiSkillEnabled = value;
                SaveConfig(userInitiated: true);
            }
        }

        public static void Attach(Assembly gameAsm, string modDir)
        {
            if (Interlocked.Exchange(ref _patched, 1) != 0) return;

            _modDir = modDir;
            ModLogger.Init(_modDir);
            _configPath = Path.Combine(_modDir, "multiskill_config.json");
            LoadConfig();
            ModVersion.CheckGameBuild(gameAsm.Location);

            try
            {
                _harmony = new Harmony("com.local.melvor2.multiskill");
                try { AutomationBudget.Install(_harmony); ModHealth.Record("Per-skill GP budgets", true); }
                catch (Exception ex) { ModHealth.Record("Per-skill GP budgets", false, ex.Message); }
                try { RareEventAutomation.Install(_harmony); ModHealth.Record("Rare Events", true); }
                catch (Exception ex) { ModHealth.Record("Rare Events", false, ex.Message); }

                MethodInfo? tryStopActive = typeof(ActiveActionManager).GetMethod(
                    nameof(ActiveActionManager.TryStopActive),
                    BindingFlags.Public | BindingFlags.Instance);
                MethodInfo? tryStopActivePrefix = typeof(ModController).GetMethod(
                    nameof(TryStopActivePrefix),
                    BindingFlags.NonPublic | BindingFlags.Static);

                ModHealth.TryPatch(_harmony, "Multi-skill (several actions at once)", tryStopActive, prefix: tryStopActivePrefix,
                    targetName: "ActiveActionManager.TryStopActive");

                MethodInfo? gameViewBind = typeof(GameView).GetMethod(
                    nameof(GameView.Bind),
                    BindingFlags.Public | BindingFlags.Instance);
                MethodInfo? gameViewBindPostfix = typeof(ModController).GetMethod(
                    nameof(GameViewBindPostfix),
                    BindingFlags.NonPublic | BindingFlags.Static);

                MethodInfo? gameViewUnbind = typeof(GameView).GetMethod(
                    nameof(GameView.Unbind),
                    BindingFlags.Public | BindingFlags.Instance);
                MethodInfo? gameViewUnbindPrefix = typeof(ModController).GetMethod(
                    nameof(GameViewUnbindPrefix),
                    BindingFlags.NonPublic | BindingFlags.Static);

                ModHealth.TryPatch(_harmony, "Mod Menu", gameViewBind, postfix: gameViewBindPostfix, targetName: "GameView.Bind");
                ModHealth.TryPatch(_harmony, "Mod Menu", gameViewUnbind, prefix: gameViewUnbindPrefix, targetName: "GameView.Unbind");

                Type? mainMenuViewType = gameAsm.GetType("GamesByMalcs.Melvor2.MainMenu.MainMenuView");
                MethodInfo? mainMenuReady = mainMenuViewType?.GetMethod("_Ready", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo? mainMenuReadyPostfix = typeof(ModController).GetMethod(nameof(MainMenuReadyPostfix), BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Startup log", mainMenuReady, postfix: mainMenuReadyPostfix, targetName: "MainMenuView._Ready");

                // Rotating action circle restoration patches (Modern + Legacy Sidebars)
                MethodInfo? legacyUpdate = typeof(GameSidebarLegacy).GetMethod(
                    nameof(GameSidebarLegacy.Update),
                    BindingFlags.Public | BindingFlags.Instance);
                MethodInfo? legacyUpdatePostfix = typeof(ModController).GetMethod(
                    nameof(GameSidebarLegacyUpdatePostfix),
                    BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Sidebar action rings", legacyUpdate, postfix: legacyUpdatePostfix, targetName: "GameSidebarLegacy.Update");

                MethodInfo? legacyStopped = typeof(GameSidebarLegacy).GetMethod(
                    "ActionManagerActionStoppedHandler",
                    BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                MethodInfo? legacyStoppedPostfix = typeof(ModController).GetMethod(
                    nameof(GameSidebarLegacyStoppedPostfix),
                    BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Sidebar action rings", legacyStopped, postfix: legacyStoppedPostfix, targetName: "GameSidebarLegacy.ActionManagerActionStoppedHandler");

                MethodInfo? modernUpdate = typeof(GameSidebar).GetMethod(
                    nameof(GameSidebar.Update),
                    BindingFlags.Public | BindingFlags.Instance);
                MethodInfo? modernUpdatePostfix = typeof(ModController).GetMethod(
                    nameof(GameSidebarUpdatePostfix),
                    BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Sidebar action rings", modernUpdate, postfix: modernUpdatePostfix, targetName: "GameSidebar.Update");

                MethodInfo? setPage = typeof(GameView).GetMethod(
                    nameof(GameView.SetCurrentPage),
                    BindingFlags.Public | BindingFlags.Instance,
                    null,
                    new[] { typeof(GamePage) },
                    null);
                MethodInfo? setPagePostfix = typeof(ModController).GetMethod(
                    nameof(GameViewSetCurrentPagePostfix),
                    BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Page tracking", setPage, postfix: setPagePostfix, targetName: "GameView.SetCurrentPage");

                // Offline/Sleep freeze & background-thread UI crash guards
                MethodInfo? sleepTimeout = typeof(SleepDetector).GetMethod(
                    "SyncTimerTimeoutHandler",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                MethodInfo? sleepTimeoutPrefix = typeof(ModController).GetMethod(
                    nameof(SleepDetectorSyncTimeoutPrefix),
                    BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Sleep and wake guard", sleepTimeout, prefix: sleepTimeoutPrefix, targetName: "SleepDetector.SyncTimerTimeoutHandler");
                // after a long stall (>= 5 min, e.g. Windows paging) the game runs its offline catch-up and then, when its
                // window is not focused, parks in Sleeping mode (tree paused) until the window is focused again. With Keep game
                // online the catch-up now ends like the focused case, so the game keeps running unattended.
                MethodInfo? sleepOfflineEnd = gameAsm.GetType("GamesByMalcs.Melvor2.Main+GameState")?.GetMethod(
                    "OnOfflineProgressEnd", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null,
                    new[] { typeof(bool), typeof(bool) }, null);
                MethodInfo? sleepOfflineEndPrefix = typeof(ModController).GetMethod(
                    nameof(OfflineProgressEndPrefix), BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Sleep and wake guard", sleepOfflineEnd, prefix: sleepOfflineEndPrefix, targetName: "GameState.OnOfflineProgressEnd");

                MethodInfo? showOfflineSummary = typeof(OfflineProgressEntity).GetMethod(
                    nameof(OfflineProgressEntity.ShowOfflineSummary),
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null,
                    new[] { typeof(double), typeof(List<OfflineSnapshotMessage>), typeof(bool) },
                    null);
                ModHealth.TryPatch(_harmony, "Sleep and wake guard", showOfflineSummary,
                    prefix: AccessTools.Method(typeof(ModController), nameof(ShowOfflineSummaryPrefix)),
                    targetName: "OfflineProgressEntity.ShowOfflineSummary");

                MethodInfo? offlineModalReady = typeof(OfflineSnapshotModal).GetMethod(
                    nameof(OfflineSnapshotModal._Ready),
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null);
                ModHealth.TryPatch(_harmony, "Welcome modal close guard", offlineModalReady,
                    postfix: AccessTools.Method(typeof(ModController), nameof(OfflineSnapshotModalReadyPostfix)),
                    targetName: "OfflineSnapshotModal._Ready");

                MethodInfo? modalClose = typeof(Modal).GetMethod(
                    "Close",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(Modal.CloseReason) }, null);
                ModHealth.TryPatch(_harmony, "Welcome modal close guard", modalClose,
                    prefix: AccessTools.Method(typeof(ModController), nameof(ModalClosePrefix)),
                    targetName: "Modal.Close");

                MethodInfo? modalSetClosing = typeof(Modal).GetMethod(
                    "SetClosing",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null);
                ModHealth.TryPatch(_harmony, "Welcome modal close guard", modalSetClosing,
                    postfix: AccessTools.Method(typeof(ModController), nameof(ModalSetClosingPostfix)),
                    targetName: "Modal.SetClosing");

                Type? headerXpViewType = gameAsm.GetType("GamesByMalcs.Melvor2.Components.Experience.HeaderExperienceComponentView");
                MethodInfo? updateXp = headerXpViewType?.GetMethod("UpdateExperienceProgress", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                MethodInfo? updateXpPrefix = typeof(ModController).GetMethod(nameof(HeaderXpUpdatePrefix), BindingFlags.NonPublic | BindingFlags.Static);
                MethodInfo? updateXpFinalizer = typeof(ModController).GetMethod(nameof(SuppressOfflineExceptionFinalizer), BindingFlags.NonPublic | BindingFlags.Static);
                MethodInfo? updateXpPostfix = typeof(ModController).GetMethod(nameof(HeaderXpUpdatePostfix), BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Skill header XP", updateXp, prefix: updateXpPrefix, postfix: updateXpPostfix,
                    finalizer: updateXpFinalizer, targetName: "HeaderExperienceComponentView.UpdateExperienceProgress");

                Type? gameStateType = gameAsm.GetType("GamesByMalcs.Melvor2.Main+GameState");
                MethodInfo? runOfflineTicks = gameStateType?.GetMethod("RunOfflineTicks", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                OfflineGameProperty = gameStateType?.GetProperty("Game", AccessTools.all);
                OfflineProgressProperty = gameStateType?.GetProperty("OfflineCounter", AccessTools.all);
                var offlineBegin = gameStateType?.GetMethod("RunOfflineProgress", AccessTools.all);
                var offlineEnd = gameStateType?.GetMethod("OnOfflineProgressEnd", AccessTools.all);
                ModHealth.TryPatch(_harmony, "Offline summary start", offlineBegin,
                    prefix: AccessTools.Method(typeof(ModController), nameof(OfflineBeginPrefix)));
                ModHealth.TryPatch(_harmony, "Offline summary return", offlineEnd,
                    postfix: AccessTools.Method(typeof(ModController), nameof(OfflineEndPostfix)));
                ModHealth.TryPatch(_harmony, "Measured action GP", AccessTools.DeclaredMethod(typeof(ActionComponent), nameof(ActionComponent.Tick)),
                    prefix: AccessTools.Method(typeof(ModController), nameof(MeasureGoldPrefix)),
                    finalizer: AccessTools.Method(typeof(ModController), nameof(MeasureGoldFinalizer)));
                MethodInfo? runOfflineFinalizer = typeof(ModController).GetMethod(nameof(RunOfflineTicksFinalizer), BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Offline catch-up guard", runOfflineTicks, finalizer: runOfflineFinalizer,
                    targetName: "Main+GameState.RunOfflineTicks");

                MethodInfo? tryAddItem = typeof(ActionComponent).GetMethod(
                    "TryAddItem",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null,
                    new[] { typeof(Item), typeof(int) },
                    null);
                MethodInfo? tryAddItemPostfix = typeof(ModController).GetMethod(
                    nameof(TryAddItemPostfix),
                    BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Production tracking", tryAddItem, postfix: tryAddItemPostfix,
                    targetName: "ActionComponent.TryAddItem");

                MethodInfo? rollPriorityFish = typeof(FishingActionComponent).GetMethod(
                    "RollForPriorityProduct",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null,
                    new[] { typeof(Item) },
                    null);
                MethodInfo? rollPriorityFishPostfix = typeof(ModController).GetMethod(
                    nameof(RollPriorityFishPostfix),
                    BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Production tracking", rollPriorityFish, postfix: rollPriorityFishPostfix,
                    targetName: "FishingActionComponent.RollForPriorityProduct");

                SaveBackup.CacheEnvironmentDirs(_modDir);
                ModUpdater.EnableBackgroundAutoCheck = true;
                System.Threading.Tasks.Task.Run(() => ModUpdater.CleanupStagedUpdates(_modDir));
                Type? mainType = gameAsm.GetType("GamesByMalcs.Melvor2.Main");
                MethodInfo? handleQuit = mainType?.GetMethod("HandleQuitRequestAsync", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                MethodInfo? quitPrefix = typeof(ModController).GetMethod(nameof(QuitRequestPrefix), BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Save backups on close", handleQuit, prefix: quitPrefix, targetName: "Main.HandleQuitRequestAsync");

                MethodInfo? saveAndExit = typeof(GameView).GetMethod("SaveAndExitToMainMenu", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                MethodInfo? saveAndExitPrefix = typeof(ModController).GetMethod(nameof(SaveAndExitToMainMenuPrefix), BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Save backups on close", saveAndExit, prefix: saveAndExitPrefix, targetName: "GameView.SaveAndExitToMainMenu");

                Type? localSettingsType = gameAsm.GetType("GamesByMalcs.Melvor2.Settings.LocalSettingsManager");
                MethodInfo? appExit = localSettingsType?.GetMethod("OnApplicationExit", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
                MethodInfo? appExitPrefix = typeof(ModController).GetMethod(nameof(ApplicationExitPrefix), BindingFlags.NonPublic | BindingFlags.Static);
                ModHealth.TryPatch(_harmony, "Save backups on close", appExit, prefix: appExitPrefix, targetName: "LocalSettingsManager.OnApplicationExit");

                try
                {
                    GamesByMalcs.Melvor2.Saves.SaveManager.LocalSaved -= OnGameLocalSaved;
                    GamesByMalcs.Melvor2.Saves.SaveManager.LocalSaved += OnGameLocalSaved;
                }
                catch (Exception ex)
                {
                    ModLogger.Error($"SaveManager.LocalSaved subscribe error: {ex.Message}");
                }
                AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
                AppDomain.CurrentDomain.ProcessExit += OnProcessExit;

                ModHealth.DetectHarmonyOverlaps(_harmony.Id);
                if (!ModHealth.IsOk("Multi-skill (several actions at once)") && _config.MultiSkillEnabled)
                {
                    // Without the hook the game stops other actions whenever one starts; run one action at a time.
                    _config.MultiSkillEnabled = false;
                    ModLogger.Info("Multi-skill is off for this session because its game hook is missing.");
                }
                var broken = ModHealth.Broken.Select(f => f.Name).Distinct().ToArray();
                ModLogger.Info(broken.Length == 0
                    ? $"All patches active. MultiSkillEnabled={_config.MultiSkillEnabled}"
                    : $"Patches active except: {string.Join(", ", broken)}. MultiSkillEnabled={_config.MultiSkillEnabled}");
            }
            catch (Exception ex)
            {
                ModLogger.Error($"Patch failure: {ex}");
            }
        }

        private static void MainMenuReadyPostfix()
        {
            SaveBackup.MarkGodotNativeActive();
            ModLogger.Info("MainMenuView._Ready reached");
        }

        internal static void LoadConfig()
        {
            DeferConfigOverwrite = false;
            ConfigLoadWarning = null;
            if (File.Exists(_configPath))
            {
                try
                {
                    string json = File.ReadAllText(_configPath);
                    ModConfig? parsed = JsonSerializer.Deserialize<ModConfig>(json);
                    if (parsed != null)
                    {
                        if (parsed.SchemaVersion < ModConfig.CurrentSchemaVersion)
                        {
                            ModLogger.Info($"Display config migrated schema v{parsed.SchemaVersion} -> v{ModConfig.CurrentSchemaVersion}.");
                            ModNotifications.Post(NoticeLevel.Info, $"Display config upgraded to schema v{ModConfig.CurrentSchemaVersion}.");
                            parsed.SchemaVersion = ModConfig.CurrentSchemaVersion;
                        }
                        parsed.SkippedUpdateVersion = (parsed.SkippedUpdateVersion ?? string.Empty).Trim();
                        _config = parsed;
                        return;
                    }
                    string? backup = AutomationConfigStore.BackupCorruptConfig(_configPath, "deserialized to null");
                    DeferConfigOverwrite = true;
                    ConfigLoadWarning = backup != null
                        ? $"Display config couldn't be read (saved backup {Path.GetFileName(backup)}); using defaults until you edit a setting."
                        : "Display config couldn't be read; using defaults until you edit a setting.";
                    _config = new ModConfig();
                    return;
                }
                catch (Exception ex)
                {
                    ModLogger.Error($"Failed reading config: {ex.Message}");
                    string? backup = AutomationConfigStore.BackupCorruptConfig(_configPath, ex.Message);
                    DeferConfigOverwrite = true;
                    ConfigLoadWarning = backup != null
                        ? $"Display config was corrupt (saved backup {Path.GetFileName(backup)}); using defaults until you edit a setting."
                        : "Display config was corrupt; using defaults until you edit a setting.";
                    _config = new ModConfig();
                    return;
                }
            }
            _config = new ModConfig();
            SaveConfig(userInitiated: false);
        }

        internal static void SaveConfig(bool userInitiated = true)
        {
            if (string.IsNullOrEmpty(_configPath) || (DeferConfigOverwrite && !userInitiated)) return;
            try
            {
                string json = JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_configPath, json);
                if (userInitiated)
                {
                    DeferConfigOverwrite = false;
                    ConfigLoadWarning = null;
                    if (!SaveBackup.IsTestHarnessEnvironment)
                        SaveBackup.RequestLiveMirror(null, "display-config");
                }
                ConfigSaveWarning = null;
            }
            catch (Exception ex)
            {
                ConfigSaveWarning = $"Could not save display config ({Path.GetFileName(_configPath)}): {ModHealth.ExplainException("display settings", ex)}";
                ModLogger.Error($"Failed writing config: {ex.Message}");
            }
        }

        internal static void StopAllActive(Game game)
        {
            if (game?.ActionManager == null) return;
            try
            {
                AllowStopAll = true;
                if (!game.ActionManager.TryStopActive(false))
                {
                    game.ActionManager.TryStopActive(true);
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error($"StopAllActive failed: {ex}");
            }
            finally
            {
                AllowStopAll = false;
            }
        }

        internal static void PauseAllActive(Game game)
        {
            if (game == null) return;
            var cache = StaticGameCache.Get(game);
            cache.PausedActionRestorers?.Clear();
            if (game.ActionManager?.ActiveActions != null)
            {
                foreach (var action in game.ActionManager.ActiveActions.ToArray())
                {
                    if (action == null || !action.IsStarted) continue;
                    var restorer = CaptureActionRestorer(action);
                    if (restorer != null) cache.PausedActionRestorers?.Add(restorer);
                }
            }
            StopAllActive(game);
        }

        internal static void ResumePausedActions(Game game)
        {
            if (game == null) return;
            var cache = StaticGameCache.Get(game);
            var restorers = cache.PausedActionRestorers?.ToArray() ?? Array.Empty<Func<bool>>();
            cache.PausedActionRestorers?.Clear();
            foreach (var restore in restorers)
            {
                try
                {
                    restore();
                }
                catch (Exception ex)
                {
                    ModLogger.Error($"Resume action failed: {ex.Message}");
                }
            }
            if (AutomationConfigStore.AutomationRunning && game.IsSaveLoaded && (cache.SkillEntities?.Count ?? 0) > 0)
                SkillAutomationEngine.Tick(game, executeActions: true);
        }

        private static Func<bool>? CaptureActionRestorer(ActionComponent action) => action switch
        {
            WoodcuttingActionComponent wc when wc.CuttingTree is { } tree => () =>
            {
                wc.SelectTree(tree);
                return wc.IsStarted;
            },
            MiningActionComponent mn when mn.CurrentRock is { } rock => () =>
            {
                mn.SelectRock(rock);
                return mn.IsStarted;
            },
            FishingActionComponent fs when fs.CurrentRecipe is { } spot => () =>
            {
                if (spot.ActiveLocation != null && fs.CurrentLocation != spot.ActiveLocation)
                    fs.SetCurrentLocation(spot.ActiveLocation);
                fs.SelectRecipe(spot);
                return fs.IsStarted;
            },
            HuntingActionComponent ht when ht.CurrentAnimal is { } animal => () =>
            {
                if (animal.Location != null && ht.SelectedLocation != animal.Location)
                    ht.SelectLocation(animal.Location);
                ht.SelectAnimal(animal);
                ht.StartTracking();
                return ht.IsStarted;
            },
            ThievingActionComponent th when th.CurrentRecipe is { } target => () =>
            {
                if (target.Recipe.Category != null && th.SelectedCategory?.Data != target.Recipe.Category)
                {
                    var loc = th.ActiveLocations.Values.FirstOrDefault(l => l.Data == target.Recipe.Category);
                    if (loc != null) th.SelectCategory(loc);
                }
                th.TryStartActiveRecipe(target);
                return th.IsStarted;
            },
            AgilityActionComponent ag when ag.CurrentCourse is { } course => CaptureAgilityRestorer(ag, course),
            AstrologyActionComponent ast when ast.StudiedConstellation is { } constellation => () =>
            {
                ast.StudyConstellation(constellation);
                return ast.IsStarted;
            },
            ArtisanActionComponent art when art.CreatingRecipe is { } recipe => CaptureCraftRestorer(art, recipe),
            CookingActionComponent ck when ck.CreatingRecipe is { } recipe => CaptureCraftRestorer(ck, recipe),
            FiremakingActionComponent fm when fm.CreatingRecipe is { } recipe => CaptureCraftRestorer(fm, recipe),
            HerbloreActionComponent hb when hb.CreatingRecipe is { } recipe => CaptureCraftRestorer(hb, recipe, () =>
            {
                if (recipe.Recipe.PotionGroup != null && hb.ActivePotionGroups.TryGetValue(recipe.Recipe.PotionGroup, out var grp))
                {
                    if (hb.SelectedPotionGroup != grp) hb.SelectPotionGroup(grp);
                    grp.SelectPotion(recipe);
                }
            }),
            CombatActionComponent cb when cb.Entity is CombatEntity combat => CaptureCombatRestorer(combat),
            _ => null
        };

        private static Func<bool> CaptureAgilityRestorer(AgilityActionComponent ag, ActiveAgilityCourse course)
        {
            var path = course.SelectedPath;
            return () =>
            {
                if (path != null && course.SelectedPath != path) course.SelectPath(path);
                ag.SelectCourse(course);
                return ag.IsStarted;
            };
        }

        private static Func<bool> CaptureCraftRestorer<TCat, TActiveCat, TRecipe, TActive>(
            CategorizedCraftingActionComponent<TCat, TActiveCat, TRecipe, TActive> craft,
            TActive recipe,
            Action? beforeSelect = null)
            where TCat : RecipeCategory, INamespacedDataClass<TCat>
            where TActiveCat : class, IActiveCraftingRecipeCategory
            where TRecipe : class, ICategorizedRecipe<TCat>, INamespacedDataClass<TRecipe>
            where TActive : class, IActiveCategorizedRecipe
        {
            var cat = craft.SelectedCategory;
            return () =>
            {
                beforeSelect?.Invoke();
                if (cat != null && craft.SelectedCategory != cat) craft.SelectCategory(cat);
                if (!ReferenceEquals(craft.SelectedRecipe, recipe)) craft.SelectRecipe(recipe);
                craft.StartCreating();
                return craft.IsStarted;
            };
        }

        private static Func<bool>? CaptureCombatRestorer(CombatEntity combat)
        {
            if (combat.Areas.CurrentArea?.Area is Dungeon dungeon)
                return () =>
                {
                    combat.Areas.SelectDungeon(dungeon);
                    return combat.Action.IsStarted;
                };
            if (combat.Areas.CurrentArea?.Area is CombatArea area
                && (combat.Areas.SelectedEnemy ?? combat.Enemy.Enemy) is { } enemy)
                return () =>
                {
                    combat.Areas.SelectEnemy(area, enemy);
                    return combat.Action.IsStarted;
                };
            return null;
        }

        private static void TryAddItemPostfix(ActionComponent __instance, Item item, int __result)
        {
            if (__result > 0)
                StaticGameCache.OnActionItemProduced(__instance, item, __result);
        }

        private static void RollPriorityFishPostfix(FishingActionComponent __instance, ItemQuantity __result)
        {
            if (__result?.Item != null && __result.Quantity > 0)
                StaticGameCache.OnActionItemProduced(__instance, __result.Item, __result.Quantity);
        }

        private static bool TryStopActivePrefix(ref bool __result)
        {
            if (MultiSkillEnabled && !AllowStopAll)
            {
                __result = true;
                return false;
            }
            return true;
        }

        private static void GameViewBindPostfix(GameView __instance, Game game)
        {
            try
            {
                SaveBackup.MarkGodotNativeActive();
                SaveBackup.CacheEnvironmentDirs(_modDir);
                MultiSkillHudManager.Attach(__instance, game);
            }
            catch (Exception ex)
            {
                ModLogger.Error($"GameViewBindPostfix error: {ex}");
            }
        }

        private static void GameViewUnbindPrefix(GameView __instance)
        {
            try
            {
                SaveBackup.BackupOnCloseSync(MultiSkillHudManager.AttachedGame, "session-end", flushLiveGameSave: false);
                MultiSkillHudManager.Detach(__instance);
            }
            catch (Exception ex)
            {
                ModLogger.Error($"GameViewUnbindPrefix error: {ex}");
            }
        }

        private static void OnGameLocalSaved(object? sender, EventArgs e)
        {
            try
            {
                PerfMonitor.RecordLocalSave();
                SaveBackup.RequestLiveMirror(MultiSkillHudManager.AttachedGame, "local-save");
            }
            catch (Exception ex)
            {
                ModLogger.Error($"OnGameLocalSaved error: {ex.Message}");
            }
        }

        private static void QuitRequestPrefix()
        {
            SaveBackup.BackupOnCloseSync(MultiSkillHudManager.AttachedGame, "quit-request", flushLiveGameSave: true);
        }

        private static void SaveAndExitToMainMenuPrefix()
        {
            SaveBackup.BackupOnCloseSync(MultiSkillHudManager.AttachedGame, "exit-to-menu", flushLiveGameSave: true);
        }

        private static void ApplicationExitPrefix()
        {
            SaveBackup.BackupOnCloseSync(MultiSkillHudManager.AttachedGame, "app-exit", flushLiveGameSave: false);
        }

        private static void OnProcessExit(object? sender, EventArgs e)
        {
            SaveBackup.BackupOnCloseSync(null, "process-exit", flushLiveGameSave: false);
        }

        private static void GameSidebarLegacyUpdatePostfix(GameSidebarLegacy __instance)
        {
            try
            {
                SidebarCircleSync.SyncLegacySidebar(__instance);
            }
            catch (Exception ex)
            {
                ModLogger.Error($"GameSidebarLegacyUpdatePostfix error: {ex.Message}");
            }
        }

        private static void GameSidebarLegacyStoppedPostfix(GameSidebarLegacy __instance)
        {
            try
            {
                SidebarCircleSync.SyncLegacySidebar(__instance);
            }
            catch (Exception ex)
            {
                ModLogger.Error($"GameSidebarLegacyStoppedPostfix error: {ex.Message}");
            }
        }

        private static void GameSidebarUpdatePostfix(GameSidebar __instance)
        {
            try
            {
                SidebarCircleSync.SyncModernSidebar(__instance, null);
            }
            catch (Exception ex)
            {
                ModLogger.Error($"GameSidebarUpdatePostfix error: {ex.Message}");
            }
        }

        private static void GameViewSetCurrentPagePostfix(GameView __instance, GamePage pageData)
        {
            try
            {
                SidebarCircleSync.SyncFromView(__instance, pageData);
            }
            catch (Exception ex)
            {
                ModLogger.Error($"GameViewSetCurrentPagePostfix error: {ex.Message}");
            }
        }

        private static readonly PropertyInfo? SleepSyncTsProp = typeof(SleepDetector).GetProperty(
            "SyncTimestamp", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly PropertyInfo? SleepElapsedProp = typeof(SleepDetector).GetProperty(
            "ElapsedPhysicsTime", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly MethodInfo? SleepSyncMethod = typeof(SleepDetector).GetMethod(
            "Sync", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly MethodInfo? ModalSetFiredMethod = typeof(Modal).GetMethod(
            "SetFired", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly MethodInfo? ModalSetClosedMethod = typeof(Modal).GetMethod(
            "SetClosed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly PropertyInfo? QueuedModalProp = typeof(QueuedModal).GetProperty(
            "Modal", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly PropertyInfo? ModalManagerCurrentProp = typeof(ModalManager).GetProperty(
            "CurrentModal", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly PropertyInfo? ModalManagerQueueProp = typeof(ModalManager).GetProperty(
            "ModalQueue", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly PropertyInfo? MainModalsProp = typeof(GamesByMalcs.Melvor2.Main).GetProperty(
            "Modals", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly PropertyInfo? OfflineCurrentModalProp = typeof(OfflineProgressEntity).GetProperty(
            "CurrentModal", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly PropertyInfo? OfflineModalQueuedProp = typeof(OfflineSnapshotModal).GetProperty(
            "Queued", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly PropertyInfo? ModalAnimatorProp = typeof(Modal).GetProperty(
            "Animator", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static bool SleepDetectorSyncTimeoutPrefix(SleepDetector __instance)
        {
            try
            {
                if (!AutomationConfigStore.Settings.KeepGameOnline)
                    return true;

                // Keep game awake lives under Independent Controls: suppress transient frame/minimize stalls
                // under 5 minutes even while Auto is paused, so minimizing never drops straight into offline mode.
                double nowUnix = Time.GetUnixTimeFromSystem();
                double syncTs = SleepSyncTsProp != null ? Convert.ToDouble(SleepSyncTsProp.GetValue(__instance)) : nowUnix;
                double elapsed = SleepElapsedProp != null ? Convert.ToDouble(SleepElapsedProp.GetValue(__instance)) : 0.0;
                double drift = nowUnix - syncTs - elapsed;
                if (drift >= __instance.MinOffset && drift < 300.0)
                {
                    SleepSyncMethod?.Invoke(__instance, null);
                    BackgroundStatus.SleepGuardAt = DateTime.Now;
                    return false;
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error($"SleepDetectorSyncTimeoutPrefix error: {ex.Message}");
            }
            return true;
        }

        /// <summary>OnOfflineProgressEnd(fromSleepWake, windowFocused) parks the game in Sleeping mode when
        /// catch-up finishes while unfocused or minimized. With Keep game awake on, take ExitOfflineMode instead.</summary>
        private static void OfflineProgressEndPrefix(bool __0, ref bool __1)
        {
            try
            {
                if (!__0 || __1 || !AutomationConfigStore.Settings.KeepGameOnline) return;
                __1 = true;
                BackgroundStatus.SleepGuardAt = DateTime.Now;
                ModLogger.Info("Sleep and wake: offline catch-up finished while the window was not focused; resumed (Keep game online).");
            }
            catch (Exception ex)
            {
                ModLogger.Error($"OfflineProgressEndPrefix error: {ex.Message}");
            }
        }

        internal static bool ShouldCombineOfflineSummary(QueuedOfflineSnapshotModal? currentModal, ModalManager? modalManager)
        {
            if (currentModal == null) return false;
            if (QueuedModalProp?.GetValue(currentModal) is OfflineSnapshotModal active
                && GodotObject.IsInstanceValid(active) && active.State != Modal.ModalState.Closed)
                return true;
            if (modalManager != null)
            {
                if (ModalManagerCurrentProp?.GetValue(modalManager) is OfflineSnapshotModal showing
                    && GodotObject.IsInstanceValid(showing) && showing.State != Modal.ModalState.Closed
                    && ReferenceEquals(OfflineModalQueuedProp?.GetValue(showing), currentModal))
                    return true;
                if (ModalManagerQueueProp?.GetValue(modalManager) is Queue<QueuedModal> queue && queue.Contains(currentModal))
                    return true;
            }
            return false;
        }

        private static ModalManager? FindModalManager()
        {
            try
            {
                if (Engine.GetMainLoop() is not SceneTree tree || tree.Root == null) return null;
                foreach (Node child in tree.Root.GetChildren())
                {
                    if (child is GamesByMalcs.Melvor2.Main main
                        && MainModalsProp?.GetValue(main) is ModalManager modals
                        && GodotObject.IsInstanceValid(modals))
                        return modals;
                }
            }
            catch { }
            return null;
        }

        // Repeated background sleep-wakes called ShowOfflineSummary(..., combineSummary: false) and stacked
        // duplicate Welcome Back dialogs in ModalQueue. Combine into the live/queued Welcome Back modal instead.
        private static void ShowOfflineSummaryPrefix(OfflineProgressEntity __instance, ref bool __2)
        {
            try
            {
                if (__2) return;
                if (OfflineCurrentModalProp?.GetValue(__instance) is QueuedOfflineSnapshotModal currentModal
                    && ShouldCombineOfflineSummary(currentModal, FindModalManager()))
                    __2 = true;
            }
            catch (Exception ex)
            {
                ModLogger.Error($"ShowOfflineSummaryPrefix error: {ex.Message}");
            }
        }

        private static void EnsureOfflineModalProcessAlways(OfflineSnapshotModal modal)
        {
            if (!GodotObject.IsInstanceValid(modal)) return;
            modal.ProcessMode = Node.ProcessModeEnum.Always;
            if (ModalAnimatorProp?.GetValue(modal) is AnimationPlayer animator && GodotObject.IsInstanceValid(animator))
                animator.ProcessMode = Node.ProcessModeEnum.Always;
        }

        private static void OfflineSnapshotModalReadyPostfix(OfflineSnapshotModal __instance)
        {
            try { EnsureOfflineModalProcessAlways(__instance); }
            catch (Exception ex) { ModLogger.Error($"OfflineSnapshotModalReadyPostfix error: {ex.Message}"); }
        }

        internal static void ForceCloseModal(Modal modal)
        {
            if (!GodotObject.IsInstanceValid(modal)) return;
            if (modal.Visible) modal.Hide();
            if (GodotObject.IsInstanceValid(modal) && modal.State != Modal.ModalState.Closed)
                ModalSetClosedMethod?.Invoke(modal, null);
        }

        // Modal.Close silently ignores Confirm while State == Firing or Closing; also if the firing/closing
        // animation is interrupted or tree-paused, Window.Hide() -> SetClosed() never fires.
        private static bool ModalClosePrefix(Modal __instance)
        {
            try
            {
                if (__instance is not OfflineSnapshotModal offlineModal || !GodotObject.IsInstanceValid(offlineModal))
                    return true;
                EnsureOfflineModalProcessAlways(offlineModal);
                if (offlineModal.State == Modal.ModalState.Firing)
                    ModalSetFiredMethod?.Invoke(offlineModal, null);
                else if (offlineModal.State == Modal.ModalState.Closing)
                {
                    ForceCloseModal(offlineModal);
                    return false;
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error($"ModalClosePrefix error: {ex.Message}");
            }
            return true;
        }

        private static void ModalSetClosingPostfix(Modal __instance)
        {
            try
            {
                if (__instance is not OfflineSnapshotModal offlineModal || !GodotObject.IsInstanceValid(offlineModal))
                    return;
                EnsureOfflineModalProcessAlways(offlineModal);
                var tree = offlineModal.GetTree();
                if (tree != null)
                {
                    var timer = tree.CreateTimer(0.35, processAlways: true);
                    timer.Timeout += () =>
                    {
                        try
                        {
                            if (GodotObject.IsInstanceValid(offlineModal) && offlineModal.State == Modal.ModalState.Closing)
                                ForceCloseModal(offlineModal);
                        }
                        catch { }
                    };
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error($"ModalSetClosingPostfix error: {ex.Message}");
            }
        }

        private static bool HeaderXpUpdatePrefix(object __instance)
        {
            if (__instance is Node node && (!GodotObject.IsInstanceValid(node) || !node.IsInsideTree()))
                return false;
            return true;
        }

        private static readonly PropertyInfo? HeaderExperienceComponent = AccessTools.Property(typeof(HeaderExperienceComponentView), "Component");
        private static readonly PropertyInfo? HeaderExperienceLabel = AccessTools.Property(typeof(HeaderExperienceComponentView), "Experience");

        private static void HeaderXpUpdatePostfix(HeaderExperienceComponentView __instance, bool __runOriginal)
        {
            if (!__runOriginal || !GodotObject.IsInstanceValid(__instance) || !__instance.IsInsideTree()) return;
            if (HeaderExperienceComponent?.GetValue(__instance) is not ExperienceComponent component
                || component.Entity is not ILeveledEntity<ExperienceComponent> skill || !ReferenceEquals(skill.Experience, component)
                || HeaderExperienceLabel?.GetValue(__instance) is not Label label || !GodotObject.IsInstanceValid(label))
                return;
            var (earned, needed) = component.ProgressToNextLevel;
            label.Text = SkillExperienceProgress.FormatWithinLevel(earned, needed, component.IsAtLevelCap,
                GamesByMalcs.Melvor2.Localization.Locale.Current);
        }

        private static readonly HashSet<Type> LoggedHeaderXpExceptionTypes = new();
        private static readonly object HeaderXpExceptionLock = new();

        private static Exception? SuppressOfflineExceptionFinalizer(Exception? __exception)
        {
            if (__exception != null)
            {
                var exType = __exception.GetType();
                bool logNow;
                lock (HeaderXpExceptionLock) logNow = LoggedHeaderXpExceptionTypes.Add(exType);
                if (logNow)
                    ModLogger.Error($"Skill header XP skipped {exType.Name} (logged once per type): {__exception.Message}");
            }
            return null;
        }

        private static PropertyInfo? OfflineGameProperty;
        private static PropertyInfo? OfflineProgressProperty;

        private static void OfflineBeginPrefix(object __instance, double __0)
        {
            try
            {
                if (OfflineGameProperty?.GetValue(__instance) is Game game) OfflineSummary.Begin(game, __0 / 1000d);
            }
            catch (Exception ex) { ModLogger.Error($"Offline summary start: {ex.Message}"); }
        }

        private static void OfflineEndPostfix(object __instance)
        {
            try
            {
                if (OfflineGameProperty?.GetValue(__instance) is Game game
                    && OfflineProgressProperty?.GetValue(__instance) is GamesByMalcs.Melvor2.OfflineProgress.ProgressCounter progress)
                    OfflineSummary.End(game, progress.GetProgress().Item1 / 1000d);
            }
            catch (Exception ex) { ModLogger.Error($"Offline summary return: {ex.Message}"); }
        }

        // no Harmony __state here (it clashed with the budget hooks on ActionComponent.Tick on some launches). A
        // per-thread stack holds each tick's sample; the finalizer always pops it and records gold only after a clean tick.
        [ThreadStatic] private static List<(long, string?)>? _goldSamples;

        private static void MeasureGoldPrefix(ActionComponent __instance) =>
            (_goldSamples ??= new List<(long, string?)>()).Add(StaticGameCache.BeginGoldSample(__instance));

        private static Exception? MeasureGoldFinalizer(ActionComponent __instance, Exception? __exception)
        {
            if (_goldSamples is { Count: > 0 } samples)
            {
                var sample = samples[samples.Count - 1];
                samples.RemoveAt(samples.Count - 1);
                if (__exception == null) StaticGameCache.EndGoldSample(__instance, sample);
            }
            return __exception;
        }

        private static Exception? RunOfflineTicksFinalizer(object __instance, Exception? __exception)
        {
            if (__exception != null)
            {
                BackgroundStatus.OfflineGuardAt = DateTime.Now;
                try
                {
                    if (OfflineGameProperty?.GetValue(__instance) is Game game) OfflineSummary.Interrupt(game);
                }
                catch (Exception ex) { ModLogger.Error($"Offline guard summary: {ex.Message}"); }
                ModNotifications.Post(NoticeLevel.Warning, $"Offline catch-up stopped early ({__exception.GetType().Name}: {__exception.Message}).");
                ModLogger.Error($"Suppressed RunOfflineTicks exception to prevent offline deadlock: {ModHealth.ExplainException("offline catch-up", __exception)} ({__exception.Message})");
                return null;
            }
            return null;
        }
    }

    internal static class SidebarCircleSync
    {
        private const BindingFlags AnyInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly PropertyInfo? ViewSidebarProp = typeof(GameView).GetProperty("Sidebar", AnyInst);
        private static readonly PropertyInfo? ViewLegacyProp = typeof(GameView).GetProperty("SidebarLegacy", AnyInst);
        private static readonly PropertyInfo? ViewPageProp = typeof(GameView).GetProperty("CurrentPage", AnyInst);

        private static readonly PropertyInfo? ModernGameProp = typeof(GameSidebar).GetProperty("Game", AnyInst);
        private static readonly FieldInfo? ModernOptionsField = typeof(GameSidebar).GetField("_options", AnyInst);
        private static readonly PropertyInfo? ModernActiveBtnProp = typeof(GameSidebar).GetProperty("ActiveActionButton", AnyInst);
        private static readonly MethodInfo? ModernUpdateForActiveMethod = typeof(GameSidebar).GetMethod("UpdateForActiveAction", AnyInst);

        private static readonly PropertyInfo? LegacyGameProp = typeof(GameSidebarLegacy).GetProperty("Game", AnyInst);
        private static readonly FieldInfo? LegacyOptionsField = typeof(GameSidebarLegacy).GetField("_options", AnyInst);

        private static readonly PropertyInfo? ActiveBtnActionProp = typeof(ActiveActionButton).GetProperty("Action", AnyInst);
        private static readonly PropertyInfo? SkillBtnExpProp = typeof(SkillNavigationButton).GetProperty("ExperienceProgress", AnyInst);

        private static readonly PropertyInfo? LegacyBtnActionProp = typeof(LegacySkillNavigationButton).GetProperty("Action", AnyInst);
        private static readonly PropertyInfo? LegacyBtnIntervalProp = typeof(LegacySkillNavigationButton).GetProperty("IntervalProgress", AnyInst);
        private static readonly PropertyInfo? LegacyBtnRandIntervalProp = typeof(LegacySkillNavigationButton).GetProperty("RandomIntervalProgress", AnyInst);
        private static readonly MethodInfo? LegacyBtnShowTimerMethod = typeof(LegacySkillNavigationButton).GetMethod("ShowActionTimer", AnyInst);
        private static readonly MethodInfo? LegacyBtnHideTimerMethod = typeof(LegacySkillNavigationButton).GetMethod("HideActionTimer", AnyInst);

        private static readonly PropertyInfo? TickBarTimerProp = typeof(TickTimerTextureProgressBar).GetProperty("Timer", AnyInst);

        private const string CircleNodeName = "MultiSkillActiveCircle";

        private static readonly Color ColorTimerCircle = new Color(0.28f, 0.96f, 0.58f, 0.92f);

        private sealed class ModernEntry
        {
            public IGameEntity Entity = null!;
            public SkillNavigationButton SkillBtn = null!;
            public TextureProgressBar ExpBar = null!;
            public Node Parent = null!;
            public TickTimerTextureProgressBar? Circle;
            public object? LastBoundTimer;
        }

        private sealed class ModernSidebarCache
        {
            public Game? Game;
            public int LastOptionsCount = -1;
            public ulong LastSyncFrame = ulong.MaxValue;
            public readonly List<ModernEntry> Entries = new();
        }

        private sealed class LegacyEntry
        {
            public IGameEntity Entity = null!;
            public LegacySkillNavigationButton Btn = null!;
            public Control? IntervalCtrl;
            public Control? RandIntervalCtrl;
        }

        private sealed class LegacySidebarCache
        {
            public Game? Game;
            public int LastOptionsCount = -1;
            public ulong LastSyncFrame = ulong.MaxValue;
            public readonly List<LegacyEntry> Entries = new();
        }

        private static readonly ConditionalWeakTable<GameSidebar, ModernSidebarCache> ModernCaches = new();
        private static readonly ConditionalWeakTable<GameSidebarLegacy, LegacySidebarCache> LegacyCaches = new();
        private static readonly Dictionary<IGameEntity, ActionComponent> ReusableActiveMap = new();
        private static ulong _reusableMapFrame = ulong.MaxValue;
        private static WeakReference<Game>? _mappedGame;

        internal static void InvalidateActiveActions() => _reusableMapFrame = ulong.MaxValue;

        internal static IReadOnlyDictionary<IGameEntity, ActionComponent> GetActiveSkillActions(Game game)
        {
            PopulateActiveActionMap(game);
            return ReusableActiveMap;
        }

        public static void SyncFromView(GameView? view, GamePage? explicitPage = null)
        {
            if (view == null || !GodotObject.IsInstanceValid(view)) return;
            if (MultiSkillHudInstance.IsWindowMinimized()) return;
            try
            {
                if (ViewLegacyProp?.GetValue(view) is GameSidebarLegacy legacy && GodotObject.IsInstanceValid(legacy))
                {
                    SyncLegacySidebar(legacy);
                }
                if (ViewSidebarProp?.GetValue(view) is GameSidebar modern && GodotObject.IsInstanceValid(modern))
                {
                    GamePage? page = explicitPage ?? ViewPageProp?.GetValue(view) as GamePage;
                    SyncModernSidebar(modern, page);
                }
            }
            catch
            {
                // Ignore transient scene teardown
            }
        }

        private static void PopulateActiveActionMap(Game game)
        {
            ulong frame = Engine.GetProcessFrames();
            if (_reusableMapFrame == frame && _mappedGame?.TryGetTarget(out var mapped) == true && mapped == game) return;
            if (_mappedGame?.TryGetTarget(out var previous) != true || previous != game)
                _mappedGame = new WeakReference<Game>(game);
            _reusableMapFrame = frame;

            ReusableActiveMap.Clear();
            var activeActions = game.ActionManager.ActiveActions;
            for (int i = 0; i < activeActions.Count; i++)
            {
                ActionComponent a = activeActions[i];
                if (!a.IsStarted || a.Entity == null) continue;
                ReusableActiveMap[a.Entity] = a;

                if (a.Entity is GamesByMalcs.Melvor2.Entities.Combat.CombatEntity ce)
                {
                    MapCombatSkillActions(ce, a);
                }
            }
        }

        private static void MapCombatSkillActions(GamesByMalcs.Melvor2.Entities.Combat.CombatEntity ce, ActionComponent combatAction)
        {
            var weaponType = ce.Equipment.CurrentWeapon.Weapon?.Type;
            var stance = weaponType != null ? ce.Player.GetSelectedStance(weaponType) : null;
            bool prayerActive = ce.Prayer?.IsAnyPrayerActive() == true;
            bool slayerActive = ce.Enemy.Enemy != null && ce.SlayerTasks?.SelectedMaster?.CurrentTask == ce.Enemy.Enemy;

            foreach (var kv in ce.CombatExperienceComponents)
            {
                var skillEnt = kv.Key;
                string lid = skillEnt.LocalId;
                bool active = false;
                if (lid.Equals("Hitpoints", StringComparison.OrdinalIgnoreCase))
                    active = true;
                else if (lid.Equals("Prayer", StringComparison.OrdinalIgnoreCase))
                    active = prayerActive;
                else if (lid.Equals("Slayer", StringComparison.OrdinalIgnoreCase))
                    active = slayerActive;
                else if (stance != null)
                {
                    foreach (var eg in stance.ExperienceGain)
                    {
                        if (ReferenceEquals(eg.Component, kv.Value))
                        {
                            active = true;
                            break;
                        }
                    }
                }

                if (active)
                    ReusableActiveMap[skillEnt] = combatAction;
            }
        }

        public static void SyncLegacySidebar(GameSidebarLegacy legacy)
        {
            if (MultiSkillHudInstance.IsWindowMinimized()) return;
            var cache = LegacyCaches.GetValue(legacy, _ => new LegacySidebarCache());
            ulong frame = Engine.GetProcessFrames();
            if (cache.LastSyncFrame == frame) return;
            cache.LastSyncFrame = frame;

            cache.Game ??= LegacyGameProp?.GetValue(legacy) as Game;
            var game = cache.Game;
            if (game == null || !game.IsSaveLoaded) return;

            if (LegacyOptionsField?.GetValue(legacy) is not Dictionary<IGameEntity, SidebarOptionContainer> options)
                return;

            if (cache.LastOptionsCount != options.Count)
            {
                cache.Entries.Clear();
                cache.LastOptionsCount = options.Count;
                foreach (var kv in options)
                {
                    if (kv.Value == null || !GodotObject.IsInstanceValid(kv.Value)) continue;
                    if (kv.Value.Button is not LegacySkillNavigationButton btn || !GodotObject.IsInstanceValid(btn)) continue;
                    cache.Entries.Add(new LegacyEntry
                    {
                        Entity = kv.Key,
                        Btn = btn,
                        IntervalCtrl = LegacyBtnIntervalProp?.GetValue(btn) as Control,
                        RandIntervalCtrl = LegacyBtnRandIntervalProp?.GetValue(btn) as Control
                    });
                }
            }

            PopulateActiveActionMap(game);
            for (int i = 0; i < cache.Entries.Count; i++)
            {
                var e = cache.Entries[i];
                if (!GodotObject.IsInstanceValid(e.Btn)) continue;
                ReusableActiveMap.TryGetValue(e.Entity, out var act);
                ActionComponent? bound = LegacyBtnActionProp?.GetValue(e.Btn) as ActionComponent;
                if (act != null && act.IsStarted)
                {
                    if (!ReferenceEquals(bound, act))
                    {
                        e.Btn.BindActionComponent(act);
                        LegacyBtnShowTimerMethod?.Invoke(e.Btn, null);
                    }
                    else
                    {
                        bool ipVis = e.IntervalCtrl != null && GodotObject.IsInstanceValid(e.IntervalCtrl) && e.IntervalCtrl.Visible;
                        bool ripVis = e.RandIntervalCtrl != null && GodotObject.IsInstanceValid(e.RandIntervalCtrl) && e.RandIntervalCtrl.Visible;
                        if (!ipVis && !ripVis)
                            LegacyBtnShowTimerMethod?.Invoke(e.Btn, null);
                    }
                }
                else
                {
                    if (bound != null) e.Btn.UnbindActionComponent();
                    if (e.IntervalCtrl?.Visible == true || e.RandIntervalCtrl?.Visible == true)
                        LegacyBtnHideTimerMethod?.Invoke(e.Btn, null);
                }
            }
        }

        public static void SyncModernSidebar(GameSidebar sidebar, GamePage? currentPage)
        {
            if (MultiSkillHudInstance.IsWindowMinimized()) return;
            var cache = ModernCaches.GetValue(sidebar, _ => new ModernSidebarCache());
            ulong frame = Engine.GetProcessFrames();
            if (cache.LastSyncFrame == frame && currentPage == null) return;
            cache.LastSyncFrame = frame;

            cache.Game ??= ModernGameProp?.GetValue(sidebar) as Game;
            var game = cache.Game;
            if (game == null || !game.IsSaveLoaded) return;

            PopulateActiveActionMap(game);

            // Keep top ActiveActionButton bound cleanly without spamming UpdateForActiveAction
            ActiveActionButton? topBtn = ModernActiveBtnProp?.GetValue(sidebar) as ActiveActionButton;
            if (topBtn != null && GodotObject.IsInstanceValid(topBtn))
            {
                ActionComponent? topBound = ActiveBtnActionProp?.GetValue(topBtn) as ActionComponent;
                ActionComponent? pageAction = (currentPage is EntityPage ep && ReusableActiveMap.TryGetValue(ep.Entity, out var pa))
                    ? pa
                    : null;

                if (pageAction != null && pageAction.IsStarted)
                {
                    if (!ReferenceEquals(topBound, pageAction))
                        ModernUpdateForActiveMethod?.Invoke(sidebar, new object[] { pageAction });
                }
                else if (game.ActionManager.HasActiveAction && (topBound == null || !topBound.IsStarted))
                {
                    var activeList = game.ActionManager.ActiveActions;
                    ActionComponent? fallback = activeList.Count > 0 ? activeList[activeList.Count - 1] : null;
                    if (fallback != null && fallback.IsStarted)
                        ModernUpdateForActiveMethod?.Invoke(sidebar, new object[] { fallback });
                }
            }

            if (ModernOptionsField?.GetValue(sidebar) is not Dictionary<IGameEntity, SidebarOptionContainer> options)
                return;

            if (cache.LastOptionsCount != options.Count)
            {
                cache.Entries.Clear();
                cache.LastOptionsCount = options.Count;
                foreach (var kv in options)
                {
                    if (kv.Value == null || !GodotObject.IsInstanceValid(kv.Value)) continue;
                    if (kv.Value.Button is not SkillNavigationButton skillBtn || !GodotObject.IsInstanceValid(skillBtn)) continue;
                    TextureProgressBar? expBar = SkillBtnExpProp?.GetValue(skillBtn) as TextureProgressBar;
                    if (expBar == null || !GodotObject.IsInstanceValid(expBar)) continue;
                    Node? parent = expBar.GetParent();
                    if (parent == null || !GodotObject.IsInstanceValid(parent)) continue;

                    cache.Entries.Add(new ModernEntry
                    {
                        Entity = kv.Key,
                        SkillBtn = skillBtn,
                        ExpBar = expBar,
                        Parent = parent,
                        Circle = parent.GetNodeOrNull<TickTimerTextureProgressBar>(CircleNodeName)
                    });
                }
            }

            for (int i = 0; i < cache.Entries.Count; i++)
            {
                var entry = cache.Entries[i];
                if (!GodotObject.IsInstanceValid(entry.ExpBar) || !GodotObject.IsInstanceValid(entry.Parent)) continue;
                ReusableActiveMap.TryGetValue(entry.Entity, out var act);
                EnsureSkillButtonCircleCached(entry, act);
            }
        }

        private static void EnsureSkillButtonCircleCached(ModernEntry entry, ActionComponent? activeAction)
        {
            // Fishing's timer holds each catch's rolled time, so its ring shows real progress like Hunting.
            bool determinate = activeAction != null && (!activeAction.IsTimerIndeterminate || activeAction is HuntingActionComponent
                || activeAction is GamesByMalcs.Melvor2.Entities.Fishing.FishingActionComponent);
            if (activeAction?.IsStarted != true || !determinate
                || activeAction.ActionTimer?.IsRunning != true || activeAction.ActionTimer.WaitTicks <= 0)
            {
                if (entry.Circle != null && GodotObject.IsInstanceValid(entry.Circle))
                {
                    if (entry.LastBoundTimer != null)
                    {
                        entry.Circle.Unbind();
                        entry.LastBoundTimer = null;
                    }
                    if (entry.Circle.Visible) entry.Circle.Visible = false;
                }
                return;
            }

            if (entry.Circle == null || !GodotObject.IsInstanceValid(entry.Circle))
            {
                entry.Circle = new TickTimerTextureProgressBar
                {
                    Name = CircleNodeName,
                    TextureProgress = entry.ExpBar.TextureProgress,
                    FillMode = (int)TextureProgressBar.FillModeEnum.Clockwise,
                    NinePatchStretch = entry.ExpBar.NinePatchStretch,
                    RadialFillDegrees = 360f,
                    RadialCenterOffset = entry.ExpBar.RadialCenterOffset,
                    AnchorLeft = entry.ExpBar.AnchorLeft,
                    AnchorTop = entry.ExpBar.AnchorTop,
                    AnchorRight = entry.ExpBar.AnchorRight,
                    AnchorBottom = entry.ExpBar.AnchorBottom,
                    OffsetLeft = entry.ExpBar.OffsetLeft,
                    OffsetTop = entry.ExpBar.OffsetTop,
                    OffsetRight = entry.ExpBar.OffsetRight,
                    OffsetBottom = entry.ExpBar.OffsetBottom,
                    CustomMinimumSize = entry.ExpBar.CustomMinimumSize,
                    Size = entry.ExpBar.Size,
                    Scale = entry.ExpBar.Scale,
                    PivotOffset = entry.ExpBar.PivotOffset,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    ZIndex = entry.ExpBar.ZIndex + 2,
                    MinValue = 0,
                    MaxValue = 100,
                    TintProgress = ColorTimerCircle
                };
                entry.Parent.AddChild(entry.Circle);
            }

            if (entry.Circle.Size != entry.ExpBar.Size && entry.ExpBar.Size.X > 0 && entry.ExpBar.Size.Y > 0)
            {
                entry.Circle.Position = entry.ExpBar.Position;
                entry.Circle.Size = entry.ExpBar.Size;
                entry.Circle.PivotOffset = entry.ExpBar.Size * 0.5f;
            }

            if (!ReferenceEquals(entry.LastBoundTimer, activeAction.ActionTimer))
            {
                entry.Circle.Bind(activeAction.ActionTimer);
                entry.LastBoundTimer = activeAction.ActionTimer;
            }
            entry.Circle.TintProgress = ColorTimerCircle;
            entry.Circle.RadialInitialAngle = 0;
            entry.Circle.Visible = true;
        }
    }

    internal static class MultiSkillHudManager
    {
        private static readonly ConditionalWeakTable<GameView, MultiSkillHudInstance> Instances =
            new ConditionalWeakTable<GameView, MultiSkillHudInstance>();
        private static Game? _attachedGame;
        private static GameView? _attachedView;
        internal static Game? AttachedGame => _attachedGame;

        public static void Attach(GameView view, Game game)
        {
            if (_attachedView != null && !ReferenceEquals(_attachedView, view)) Detach(_attachedView);
            Detach(view);
            _attachedGame = game;
            _attachedView = view;
            // Detach flushes old helper state and unloads its profile; load the next one only after it finishes.
            AutomationConfigStore.LoadProfileForGame(game);
            if (!ModController.Config.ShowHud) return;

            var hud = new MultiSkillHudInstance(view, game);
            Instances.Add(view, hud);
            hud.Mount();
            SkillAutomationHost.Attach(game, hud);
        }

        public static void Detach(GameView view)
        {
            bool ownsSession = ReferenceEquals(_attachedView, view);
            Game? previousGame = ownsSession ? _attachedGame : null;
            if (Instances.TryGetValue(view, out MultiSkillHudInstance? existing))
            {
                Instances.Remove(view);
                existing.Unmount();
            }
            // An unbind from a stale view must not flush the current character's jobs or settings.
            if (!ownsSession) return;
            SkillProgressRow.ClearSessionState();
            SidebarCircleSync.InvalidateActiveActions();
            if (previousGame != null)
                SkillAutomationEngine.ResetSessionState(previousGame);
            _attachedGame = null;
            _attachedView = null;
        }
    }

    internal sealed class MultiSkillHudInstance
    {
        private readonly GameView _gameView;
        private readonly Game _game;

        private CanvasLayer? _layer;
        private PanelContainer? _panel;
        private VBoxContainer? _panelContent;
        private VBoxContainer? _rowsContainer;
        private PanelContainer? _walletCard;
        private HBoxContainer? _walletRow;
        private HBoxContainer? _goldColumn;
        private HBoxContainer? _slayerColumn;
        private Label? _goldTitleLabel;
        private Label? _slayerTitleLabel;
        private VBoxContainer? _walletSide;
        private Label? _goldBalance;
        private Label? _compactGold;
        private Button? _compactStop;
        private Label? _prayerBalance;
        private Label? _slayerBalance;
        private AnimatedCounter? _slayerCounter;
        private Control? _prayerWalletRow;
        private readonly Currency? _prayerCurrency;
        private readonly Texture2D? _prayerIcon;
        private readonly Texture2D? _hitpointsIcon;
        private readonly CurrencyWalletComponent? _wallet;
        private readonly Currency[] _currencies;
        private readonly RareEventAutomation _rareEvents;
        private Button? _toggleButton;
        private Button? _multitaskButton;
        private Button? _pauseButton;
        private Button? _collapseButton;
        internal event Action? PauseStateChanged;
        private PanelContainer? _headerBadge;
        private Label? _headerTitle;
        private Label? _countLabel;
        private Label? _hpLabel;
        private AnimatedCounter? _goldCounter;
        private AnimatedCounter? _compactGoldCounter;
        private AnimatedCounter? _prayerCounter;
        private AnimatedCounter? _hpCounter;
        private Func<long, string>? _hpFormat;
        private Func<long, string>? _hpOverflowFormat;
        private int _hpFormatMax = -1;
        private long _lastGoldBalance;
        private long _lastSlayerBalance;
        private long _lastPrayerPoints;
        private int _lastHpCurrent;
        private int _lastHpMax = -1;
        private bool _goldOverflowCompact;
        private bool _slayerOverflowCompact;
        private bool _prayerOverflowCompact;
        private bool _hpOverflowCompact;
        private int _walletAppliedMainSize = -1;
        private int _walletAppliedSideSize = -1;
        private float _walletAppliedGoldMinX = -1f;
        private float _walletAppliedSlayerMinX = -1f;
        private static readonly (int Main, int Side)[] WalletFontTiers =
        {
            (16, 13), (15, 13), (14, 12), (13, 12), (12, 11)
        };
        private static readonly Func<long, string> GoldText = value => $"{HudNumber.Format(value)} GP";
        private static readonly Func<long, string> GoldHeaderFullText = value => FormatHeaderNumber(value, forceOverflowCompact: false);
        private static readonly Func<long, string> GoldHeaderOverflowText = value => FormatHeaderNumber(value, forceOverflowCompact: true);
        private static readonly Func<long, string> SlayerHeaderFullText = value => FormatHeaderNumber(value, forceOverflowCompact: false);
        private static readonly Func<long, string> SlayerHeaderOverflowText = value => FormatHeaderNumber(value, forceOverflowCompact: true);
        private static readonly Func<long, string> PrayerHeaderFullText = value => $"{FormatHeaderNumber(value, forceOverflowCompact: false)} Prayer";
        private static readonly Func<long, string> PrayerHeaderOverflowText = value => $"{FormatHeaderNumber(value, forceOverflowCompact: true)} Prayer";

        /// <summary>
        /// Formats top-header wallet/status counters: preserves full values when <see cref="AutomationSettings.CompactNumbers"/>
        /// is off and only compacts >= 10,000,000 when compact mode is selected or horizontal header space overflows.
        /// </summary>
        internal static string FormatHeaderNumber(long value, bool forceOverflowCompact = false)
        {
            bool settingCompact = AutomationConfigStore.Settings.CompactNumbers;
            if (!settingCompact && !forceOverflowCompact) return $"{value:N0}";
            if (value > -10_000_000L && value < 10_000_000L)
                return settingCompact ? HudNumber.Format(value, compact: true) : $"{value:N0}";
            decimal dec = value;
            decimal abs = Math.Abs(dec);
            if (abs < 1_000_000_000m)
            {
                decimal tenths = Math.Truncate(dec / 100_000m) / 10m;
                return $"{tenths.ToString("F1", CultureInfo.CurrentCulture)}M";
            }
            (decimal unit, string suffix) = abs >= 1_000_000_000_000_000m ? (1_000_000_000_000_000m, "Q")
                : abs >= 1_000_000_000_000m ? (1_000_000_000_000m, "T")
                : (1_000_000_000m, "B");
            decimal scaled = dec / unit;
            decimal absScaled = Math.Abs(scaled);
            int whole = absScaled >= 1000m ? 4 : absScaled >= 100m ? 3 : absScaled >= 10m ? 2 : 1;
            int decimals = Math.Clamp(4 - whole, 0, 3);
            decimal factor = decimals switch { 3 => 1000m, 2 => 100m, 1 => 10m, _ => 1m };
            decimal shown = Math.Truncate(scaled * factor) / factor;
            return shown.ToString("F" + decimals, CultureInfo.CurrentCulture) + suffix;
        }
        private Godot.Timer? _refreshTimer;
        private ModUpdateDialog? _updateDialog;

        internal Game Game => _game;
        internal VBoxContainer? AutomationContainer => _rowsContainer;

        internal PinnedSkillOverlay? AttachPinnedSkills(Action<string> unpin) =>
            _layer != null && _panel != null ? new PinnedSkillOverlay(_layer, _panel, unpin) : null;

        internal FocusPlanPin? AttachPinnedFocus(Action unpin) =>
            _layer != null && _panel != null ? new FocusPlanPin(_layer, _panel, unpin) : null;

        internal ModUpdateDialog? AttachUpdateDialog(Action? onChanged = null)
        {
            if (_layer == null || _panel == null) return null;
            _updateDialog = new ModUpdateDialog(
                _layer,
                _panel,
                () => _game,
                () => ModController.ModDirectory.Length > 0 ? ModController.ModDirectory : ModBootstrap.ModDir,
                onChanged);
            return _updateDialog;
        }

        internal string DescribeBackgroundModules(StaticGameCache cache)
        {
            var settings = AutomationConfigStore.Settings;
            var rare = _rareEvents?.LastActivation ?? default;
            var backup = BackgroundStatus.Backups;
            var opened = cache.LastContainerOpened;
            string rareLast = rare.At == DateTime.MinValue ? "none this session" : $"{rare.Name} at {rare.At:t}";
            string containerLast = opened.At == DateTime.MinValue ? "none this session"
                : $"{HudNumber.Format(opened.Count)} {opened.Name} at {opened.At:t}";
            string backupNote = string.IsNullOrEmpty(BackgroundStatus.LastBackupNote)
                ? "none recorded yet"
                : BackgroundStatus.LastBackupNote;
            string unreadable = BackgroundStatus.UnreadableSaveCount > 0
                ? $" · {BackgroundStatus.UnreadableSaveCount} unreadable save(s)"
                : "";
            string mirrorNote = SaveBackup.ExternalMirrorRoot is { Length: > 0 } ? " · External mirror active" : string.Empty;
            return $"Rare Events · {(settings.AutoActivateRareEvents ? "Auto" : "Manual")} · {HudNumber.Format(_rareEvents?.ActiveCharges() ?? 0)} active charges · last {rareLast}\n"
                + $"Backups · {HudNumber.Format(backup.Count)} retained · last {BackgroundStatus.Time(backup.At)} · {backupNote}{mirrorNote}{unreadable}\n"
                + $"Containers · {(settings.AutoOpenOpenables ? "Auto" : "Off")} · last {containerLast}\n"
                + $"Sleep guard · {(settings.KeepGameOnline ? "On" : "Off")} · last {BackgroundStatus.Time(BackgroundStatus.SleepGuardAt)}\n"
                + $"Offline guard · last {BackgroundStatus.Time(BackgroundStatus.OfflineGuardAt)}\n"
                + $"Watchdog · {ModWatchdog.Describe(cache)}";
        }

        private Tween? _collapseTween;
        private List<Control>? _revealedRowsNodes;
        private GamesByMalcs.Melvor2.Entities.Combat.CombatEntity? _cachedCombat;
        private string _lastHpText = string.Empty;
        private string _lastCountText = string.Empty;
        private int _circleSyncDivider;
        private bool _sidebarSyncDirty;
        private bool _deferredActionFlush;

        private static readonly Color ColorHpHigh = new("#b0e7b6");
        private static readonly Color ColorHpMid = ModMenuSkin.Amber;
        private static readonly Color ColorHpLow = ModMenuSkin.Red;

        internal static Color HitpointsColor(int percent) =>
            percent >= 75 ? ColorHpHigh : percent >= 35 ? ColorHpMid : ColorHpLow;

        internal static bool IsWindowMinimized()
        {
            try
            {
                return DisplayServer.WindowGetMode(0) == DisplayServer.WindowMode.Minimized;
            }
            catch
            {
                return false;
            }
        }

        private bool _dragging;
        private Vector2 _dragOffset;

        public MultiSkillHudInstance(GameView gameView, Game game)
        {
            _gameView = gameView;
            _game = game;
            _rareEvents = new RareEventAutomation(game);
            foreach (var entity in game.Entities.GetAllObjects())
            {
                if (entity is BankEntity bank) _wallet = bank.Wallet;
                if (entity is GamesByMalcs.Melvor2.Entities.Combat.CombatEntity combat) _cachedCombat = combat;
                if (entity.LocalId == "Hitpoints") _hitpointsIcon = entity.Icon;
                if (entity.LocalId == "Prayer") _prayerIcon = entity.Icon;
            }
            _currencies = game.Data.GetDataRegistryOutput<Currency>().GetAllObjects()
                .OrderBy(currency => currency.LocalId == "GoldPieces" ? 0 : 1)
                .ThenBy(currency => currency.DisplayPriority)
                .ToArray();
            _prayerCurrency = _currencies.FirstOrDefault(currency => currency.LocalId == "PrayerPoints")
                ?? (_cachedCombat != null ? CombatFocusAutomation.GetPrayerCurrency(_cachedCombat, null) : null);
        }

        private static Button IconButton(HudIcon icon, Color color, string text, Action pressed, string tooltip)
        {
            var button = ModMenuSkin.Button(text, pressed, tooltip);
            button.Icon = HudIcons.Get(icon, color);
            if (text.Length == 0) button.AccessibilityName = tooltip;
            return button;
        }

        private void BuildHeader(VBoxContainer root)
        {
            var header = ModMenuSkin.Row(7);
            header.MouseFilter = Control.MouseFilterEnum.Stop;
            header.GuiInput += OnHeaderGuiInput;
            root.AddChild(MelvorNativeChrome.WrapHeaderChrome(header));
            var badge = new PanelContainer { CustomMinimumSize = new Vector2(24, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
            badge.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.SkillTileFill, ModMenuSkin.SectionDividerBorder, ModMenuSkin.SmallRadius, 4, 4));
            badge.AddChild(ModMenuSkin.Icon(HudIcons.Get(HudIcon.Spark, ModMenuSkin.Amber), 14));
            _headerBadge = badge;
            header.AddChild(badge);
            var title = ModMenuSkin.CompactLabel("Melvor Automation", 17, ModMenuSkin.Text, strong: true);
            title.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _headerTitle = title;
            header.AddChild(title);
            _countLabel = ModMenuSkin.Label("0 running", 12, ModMenuSkin.Muted, strong: true);
            _countLabel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            _countLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            header.AddChild(_countLabel);
            _compactGold = ModMenuSkin.Label("", 12, ModMenuSkin.Amber, strong: true); _compactGoldCounter = null;
            _compactGold.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            _compactGold.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _compactGold.Visible = false;
            header.AddChild(_compactGold);
            _compactStop = IconButton(HudIcon.Pause, ModMenuSkin.Amber, "", OnPauseResumePressed, "Pause automation and stop running skills");
            _compactStop.CustomMinimumSize = new Vector2(36, 36);
            _compactStop.IconAlignment = HorizontalAlignment.Center;
            _compactStop.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _compactStop.Visible = false;
            header.AddChild(_compactStop);
            _collapseButton = IconButton(HudIcon.Minimize, ModMenuSkin.Muted, "", OnCollapsePressed, "Minimize mod menu");
            _collapseButton.CustomMinimumSize = new Vector2(36, 36);
            _collapseButton.IconAlignment = HorizontalAlignment.Center;
            _collapseButton.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            header.AddChild(_collapseButton);
        }

        private void BuildWallet(VBoxContainer root)
        {
            var card = new PanelContainer();
            card.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Surface, ModMenuSkin.Border,
                ModMenuSkin.CardRadius, 11, 8));
            card.Resized += FitWalletLayout;
            _walletCard = card;
            root.AddChild(card);
            var row = ModMenuSkin.Row(7);
            _walletRow = row;
            card.AddChild(row);
            // Two flexible currency columns plus compact right-aligned Prayer & HP vitals so full big numbers fit cleanly.
            HBoxContainer CurrencyColumn(Texture2D? texture, string name, string initial, Color color,
                out Label titleLabel, out Label balance)
            {
                var column = ModMenuSkin.Row(5);
                column.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                column.AddChild(ModMenuSkin.Icon(texture ?? HudIcons.Get(HudIcon.Coin, color), 23));
                var text = ModMenuSkin.Column(1);
                column.AddChild(text);
                titleLabel = ModMenuSkin.CompactLabel(name, 12, ModMenuSkin.Muted);
                text.AddChild(titleLabel);
                balance = ModMenuSkin.CompactLabel(initial, 16, color, strong: true);
                text.AddChild(balance);
                row.AddChild(column);
                return column;
            }
            var gold = _currencies.FirstOrDefault(currency => currency.LocalId == "GoldPieces");
            _goldColumn = CurrencyColumn(gold?.Icon, "Gold", "0", ModMenuSkin.Amber, out _goldTitleLabel, out _goldBalance);
            _goldCounter = null;
            var slayer = _currencies.FirstOrDefault(currency => currency.LocalId == "SlayerCoins");
            _slayerColumn = CurrencyColumn(slayer?.Icon, "Slayer Coins", "0", ModMenuSkin.FocusAccent, out _slayerTitleLabel, out _slayerBalance);
            _slayerColumn.Visible = slayer != null;
            _slayerCounter = null;
            var side = ModMenuSkin.Column(3);
            side.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            side.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            _walletSide = side;
            row.AddChild(side);
            var prayer = ModMenuSkin.Row(6);
            side.AddChild(prayer);
            _prayerWalletRow = prayer;
            prayer.MouseFilter = Control.MouseFilterEnum.Pass;
            _prayerBalance = ModMenuSkin.Label("0 Prayer", 13, ModMenuSkin.FocusAccent, strong: true); _prayerCounter = null;
            _prayerBalance.HorizontalAlignment = HorizontalAlignment.Right;
            _prayerBalance.CustomMinimumSize = new Vector2(0, 18);
            prayer.AddChild(_prayerBalance);
            prayer.AddChild(ModMenuSkin.Icon(_prayerIcon ?? _prayerCurrency?.Icon ?? HudIcons.Get(HudIcon.Spark, ModMenuSkin.FocusAccent), 17));
            prayer.Visible = _prayerCurrency != null;

            var hitpoints = ModMenuSkin.Row(6);
            side.AddChild(hitpoints);
            _hpLabel = ModMenuSkin.Label("— HP", 13, ColorHpHigh, strong: true); _hpCounter = null;
            _hpLabel.HorizontalAlignment = HorizontalAlignment.Right;
            _hpLabel.CustomMinimumSize = new Vector2(0, 18);
            _hpLabel.MouseFilter = Control.MouseFilterEnum.Pass;
            hitpoints.AddChild(_hpLabel);
            hitpoints.AddChild(ModMenuSkin.Icon(_hitpointsIcon ?? HudIcons.Get(HudIcon.Heart, ModMenuSkin.Red), 17));
            hitpoints.Visible = _cachedCombat != null || _hitpointsIcon != null;
            _walletAppliedMainSize = -1;
            _walletAppliedSideSize = -1;
            _walletAppliedGoldMinX = -1f;
            _walletAppliedSlayerMinX = -1f;
            RefreshWallet();
        }

        private static float MeasureLabelWidth(Label? label, string text, int fontSize)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            Font? font = label != null && GodotObject.IsInstanceValid(label) ? label.GetThemeFont("font") : null;
            if (font != null)
                return (float)Math.Ceiling(font.GetStringSize(text, HorizontalAlignment.Left, -1f, fontSize).X);
            return (float)Math.Ceiling(text.Length * fontSize * 0.62f);
        }

        private void FitWalletLayout()
        {
            if (_walletCard == null || _goldColumn == null || _goldBalance == null) return;
            float cardOuter = _walletCard.Size.X > 100f
                ? _walletCard.Size.X
                : _panel != null && _panel.Size.X > 100f
                    ? _panel.Size.X - 26f
                    : HudSizing.PreferredWidth - 26f;
            float availWidth = Math.Max(180f, cardOuter - 22f);
            bool slayerVisible = _slayerColumn != null && _slayerColumn.Visible && _slayerBalance != null;
            bool prayerVisible = _prayerWalletRow != null && _prayerWalletRow.Visible && _prayerBalance != null;
            bool hpVisible = _hpLabel != null && (_hpLabel.GetParent() as Control)?.Visible != false;
            bool sideVisible = prayerVisible || hpVisible;
            int childCount = 1 + (slayerVisible ? 1 : 0) + (sideVisible ? 1 : 0);
            float contentBudget = Math.Max(120f, availWidth - Math.Max(0, childCount - 1) * 7f);

            string FormatHp(int current, int max, bool overflow) =>
                max <= 0 ? (_hpLabel?.Text ?? "— HP") : $"{FormatHeaderNumber(current, overflow)}/{FormatHeaderNumber(max, overflow)} HP";

            float MeasureSideText(bool cPrayer, bool cHp, int sideSize, bool includeCurrent)
            {
                float pw = 0f;
                if (prayerVisible)
                {
                    string target = $"{FormatHeaderNumber(_lastPrayerPoints, cPrayer)} Prayer";
                    pw = MeasureLabelWidth(_prayerBalance, target, sideSize);
                    if (includeCurrent) pw = Math.Max(pw, MeasureLabelWidth(_prayerBalance, _prayerBalance!.Text, sideSize));
                }
                float hw = 0f;
                if (hpVisible)
                {
                    string target = FormatHp(_lastHpCurrent, _lastHpMax, cHp);
                    hw = MeasureLabelWidth(_hpLabel, target, sideSize);
                    if (includeCurrent) hw = Math.Max(hw, MeasureLabelWidth(_hpLabel, _hpLabel!.Text, sideSize));
                }
                return sideVisible ? Math.Max(pw, hw) + 4f + 6f + 17f : 0f;
            }

            float MeasureGoldCol(bool cGold, int mainSize, bool includeCurrent)
            {
                string target = FormatHeaderNumber(_lastGoldBalance, cGold);
                float titleW = MeasureLabelWidth(_goldTitleLabel, "Gold", 12);
                float valW = MeasureLabelWidth(_goldBalance, target, mainSize);
                if (includeCurrent) valW = Math.Max(valW, MeasureLabelWidth(_goldBalance, _goldBalance!.Text, mainSize));
                return 23f + 5f + Math.Max(titleW, valW + 4f);
            }

            float MeasureSlayerCol(bool cSlayer, int mainSize, bool includeCurrent)
            {
                if (!slayerVisible) return 0f;
                string target = FormatHeaderNumber(_lastSlayerBalance, cSlayer);
                float titleW = MeasureLabelWidth(_slayerTitleLabel, "Slayer Coins", 12);
                float valW = MeasureLabelWidth(_slayerBalance, target, mainSize);
                if (includeCurrent) valW = Math.Max(valW, MeasureLabelWidth(_slayerBalance, _slayerBalance!.Text, mainSize));
                return 23f + 5f + Math.Max(titleW, valW + 4f);
            }

            bool TryFindTier(bool cGold, bool cSlayer, bool cPrayer, bool cHp, bool includeCurrent,
                out (int Main, int Side) chosen, out float goldW, out float slayerW, out float sideW)
            {
                foreach (var tier in WalletFontTiers)
                {
                    goldW = MeasureGoldCol(cGold, tier.Main, includeCurrent);
                    slayerW = MeasureSlayerCol(cSlayer, tier.Main, includeCurrent);
                    sideW = MeasureSideText(cPrayer, cHp, tier.Side, includeCurrent);
                    if (goldW + slayerW + sideW <= contentBudget)
                    {
                        chosen = tier;
                        return true;
                    }
                }
                chosen = WalletFontTiers[^1];
                goldW = MeasureGoldCol(cGold, chosen.Main, includeCurrent);
                slayerW = MeasureSlayerCol(cSlayer, chosen.Main, includeCurrent);
                sideW = MeasureSideText(cPrayer, cHp, chosen.Side, includeCurrent);
                return false;
            }

            bool compGold = false, compSlayer = false, compPrayer = false, compHp = false;
            bool fits = TryFindTier(compGold, compSlayer, compPrayer, compHp, includeCurrent: false, out var bestTier, out float gW, out float sW, out float rW);
            if (!fits)
            {
                // Keep all values < 10M untouched and compact only the largest overflow savings at 10M+.
                for (int pass = 0; pass < 4 && !fits; pass++)
                {
                    int bestKind = -1;
                    float bestSavings = 0.5f;
                    if (!compGold)
                    {
                        float save = MeasureGoldCol(false, 12, false) - MeasureGoldCol(true, 12, false);
                        if (save > bestSavings) { bestSavings = save; bestKind = 0; }
                    }
                    if (!compSlayer && slayerVisible)
                    {
                        float save = MeasureSlayerCol(false, 12, false) - MeasureSlayerCol(true, 12, false);
                        if (save > bestSavings) { bestSavings = save; bestKind = 1; }
                    }
                    if (!compHp && hpVisible)
                    {
                        float save = MeasureSideText(compPrayer, false, 11, false) - MeasureSideText(compPrayer, true, 11, false);
                        if (save > bestSavings) { bestSavings = save; bestKind = 2; }
                    }
                    if (!compPrayer && prayerVisible)
                    {
                        float save = MeasureSideText(false, compHp, 11, false) - MeasureSideText(true, compHp, 11, false);
                        if (save > bestSavings) { bestSavings = save; bestKind = 3; }
                    }
                    if (bestKind < 0) break;
                    if (bestKind == 0) compGold = true;
                    else if (bestKind == 1) compSlayer = true;
                    else if (bestKind == 2) compHp = true;
                    else compPrayer = true;
                    fits = TryFindTier(compGold, compSlayer, compPrayer, compHp, includeCurrent: false, out bestTier, out gW, out sW, out rW);
                }
            }
            // If an animated tween is still rolling down from a wider prior text, keep room for it when possible.
            if (TryFindTier(compGold, compSlayer, compPrayer, compHp, includeCurrent: true, out var tweenTier, out float tgW, out float tsW, out float trW))
            {
                bestTier = tweenTier;
                gW = tgW; sW = tsW; rW = trW;
            }

            _goldOverflowCompact = compGold;
            _slayerOverflowCompact = compSlayer;
            _prayerOverflowCompact = compPrayer;
            _hpOverflowCompact = compHp;

            if (_walletAppliedMainSize != bestTier.Main)
            {
                _walletAppliedMainSize = bestTier.Main;
                _goldBalance.AddThemeFontSizeOverride("font_size", bestTier.Main);
                _slayerBalance?.AddThemeFontSizeOverride("font_size", bestTier.Main);
            }
            if (_walletAppliedSideSize != bestTier.Side)
            {
                _walletAppliedSideSize = bestTier.Side;
                _prayerBalance?.AddThemeFontSizeOverride("font_size", bestTier.Side);
                _hpLabel?.AddThemeFontSizeOverride("font_size", bestTier.Side);
            }

            float cappedSide = Math.Min(rW, contentBudget);
            float remainingForCols = Math.Max(0f, contentBudget - cappedSide);
            float goldColMin = Math.Min(gW, remainingForCols);
            float slayerColMin = slayerVisible ? Math.Min(sW, Math.Max(0f, remainingForCols - goldColMin)) : 0f;
            if (Math.Abs(_walletAppliedGoldMinX - goldColMin) > 0.5f)
            {
                _walletAppliedGoldMinX = goldColMin;
                _goldColumn.CustomMinimumSize = new Vector2(goldColMin, 0);
            }
            if (_slayerColumn != null && Math.Abs(_walletAppliedSlayerMinX - slayerColMin) > 0.5f)
            {
                _walletAppliedSlayerMinX = slayerColMin;
                _slayerColumn.CustomMinimumSize = new Vector2(slayerColMin, 0);
            }
        }

        private void RefreshWallet()
        {
            if (_wallet == null || _goldBalance == null) return;
            foreach (var currency in _currencies)
            {
                long balance = _wallet.GetQuantity(currency);
                if (currency.LocalId == "SlayerCoins" && _slayerBalance != null)
                {
                    _lastSlayerBalance = balance;
                    string slayerTip = $"{balance:N0} Slayer Coins";
                    if (_slayerBalance.TooltipText != slayerTip) _slayerBalance.TooltipText = slayerTip;
                }
                if (currency.LocalId == "GoldPieces")
                {
                    _lastGoldBalance = balance;
                    string goldTip = $"{balance:N0} GP";
                    if (_goldBalance.TooltipText != goldTip) _goldBalance.TooltipText = goldTip;
                    if (_compactGold != null) (_compactGoldCounter ??= new AnimatedCounter(_compactGold, GoldText)).Set(balance);
                }
            }
            if (_prayerCurrency != null && _prayerBalance != null && _prayerWalletRow != null)
            {
                long points = _wallet.GetQuantity(_prayerCurrency);
                _lastPrayerPoints = points;
                var prayer = _cachedCombat?.Prayer;
                bool active = prayer?.IsAnyPrayerActive() == true;
                bool selected = prayer?.ActiveSlots.Values.Any(slot => slot.Selected != null) == true;
                bool inactive = !active && selected;
                var color = points <= 0 ? ModMenuSkin.Red : inactive ? ModMenuSkin.Amber
                    : active ? ModMenuSkin.Teal : ModMenuSkin.FocusAccent;
                WinterPalette.SetColor(_prayerBalance, "font_color", color);
                string statusText = !selected && !active ? "Prayer Points · no prayer selected"
                    : active ? "Prayer Points · prayer active" : "Prayer Points · prayer selected, waiting to activate";
                string tooltip = $"{points:N0} {statusText}";
                if (_prayerWalletRow.TooltipText != tooltip) _prayerWalletRow.TooltipText = tooltip;
                if (_prayerWalletRow.AccessibilityName != tooltip) _prayerWalletRow.AccessibilityName = tooltip;
            }
            FitWalletLayout();
            (_goldCounter ??= new AnimatedCounter(_goldBalance, GoldHeaderFullText)).Set(
                _lastGoldBalance, _goldOverflowCompact ? GoldHeaderOverflowText : GoldHeaderFullText);
            if (_slayerBalance != null)
            {
                (_slayerCounter ??= new AnimatedCounter(_slayerBalance, SlayerHeaderFullText)).Set(
                    _lastSlayerBalance, _slayerOverflowCompact ? SlayerHeaderOverflowText : SlayerHeaderFullText);
            }
            if (_prayerCurrency != null && _prayerBalance != null && _prayerWalletRow != null)
            {
                (_prayerCounter ??= new AnimatedCounter(_prayerBalance, PrayerHeaderFullText)).Set(
                    _lastPrayerPoints, _prayerOverflowCompact ? PrayerHeaderOverflowText : PrayerHeaderFullText);
            }
            if (_hpLabel != null && _cachedCombat?.Player?.Health is { } health)
                UpdateHitpoints(health.Current, health.Max);
        }

        private void BuildControls(VBoxContainer root)
        {
            var controls = ModMenuSkin.Row(7);
            root.AddChild(controls);
            _toggleButton = ModMenuSkin.Button("Auto On", OnToggleAutomationPressed, "Toggle automatic skill decisions.");
            _toggleButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            controls.AddChild(_toggleButton);
            _multitaskButton = ModMenuSkin.Button("Multi On", OnToggleMultiSkillPressed, "Allow multiple native skills to run.");
            _multitaskButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            controls.AddChild(_multitaskButton);
            var pause = IconButton(HudIcon.Pause, ModMenuSkin.Amber, "Pause", OnPauseResumePressed, "Pause automation and stop running skills.");
            pause.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _pauseButton = pause;
            controls.AddChild(pause);
        }

        // Plain Control isolates content minimum sizes from the outer PanelContainer.
        // A scrolling page can become arbitrarily tall or contain a long label without
        // altering the window geometry or repositioning pinned overlays.
        private VBoxContainer CreatePanelContent()
        {
            var bounds = new Control { Name = "FixedHudContent", ClipContents = true,
                MouseFilter = Control.MouseFilterEnum.Ignore };
            _panel!.AddChild(bounds);
            var root = ModMenuSkin.Column(9);
            bounds.AddChild(root);
            root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _panelContent = root;
            return root;
        }

        public void Mount()
        {
            _layer = new CanvasLayer
            {
                Name = "Melvor2MultiSkillHudLayer",
                Layer = 50
            };

            _panel = new PanelContainer
            {
                Name = "MultiSkillHudPanel",
                Theme = ModMenuSkin.CreateTheme(),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                CustomMinimumSize = new Vector2(HudSizing.PreferredWidth, 0)
            };
            _panel.AddThemeStyleboxOverride("panel", ModMenuSkin.Box(ModMenuSkin.Background,
                ModMenuSkin.OuterBorder, radius: ModMenuSkin.ShellRadius, horizontal: 12, vertical: 11));

            var root = CreatePanelContent();
            BuildHeader(root);
            _rowsContainer = ModMenuSkin.Column(8);
            _rowsContainer.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            root.AddChild(_rowsContainer);
            BuildWallet(_rowsContainer);
            BuildControls(_rowsContainer);

            WinterTheme.Attach(_panel);
            MelvorNativeChrome.AttachWindowBevel(_panel, ModMenuSkin.ShellRadius);
            _layer.AddChild(_panel);

            _refreshTimer = new Godot.Timer
            {
                WaitTime = 0.25,
                Autostart = true,
                OneShot = false
            };
            _refreshTimer.Timeout += RefreshProgressLabels;
            _layer.AddChild(_refreshTimer);

            _gameView.AddChild(_layer);

            UpdateToggleButtonVisual();
            UpdateCollapseVisual(animate: false);

            _game.ActionManager.ActionStarted += OnActionListChanged;
            _game.ActionManager.ActionStopped += OnActionListChanged;
            UpdateActiveCount();
            Callable.From(UpdateLayout).CallDeferred();
            Callable.From(() => SidebarCircleSync.SyncFromView(_gameView)).CallDeferred();

            ModLogger.Info("MultiSkillHud mounted");
        }

        public void Unmount()
        {
            try
            {
                _game.ActionManager.ActionStarted -= OnActionListChanged;
                _game.ActionManager.ActionStopped -= OnActionListChanged;
            }
            catch
            {
            }

            ModMenuSkin.ClearReveal(_revealedRowsNodes, _collapseTween);
            _collapseTween = null;
            if (_refreshTimer != null && GodotObject.IsInstanceValid(_refreshTimer))
            {
                _refreshTimer.Stop();
            }

            if (_layer != null && GodotObject.IsInstanceValid(_layer))
                _layer.QueueFree();
            _layer = null;
            _panel = null;
            _panelContent = null;
            _rowsContainer = null;
            _walletCard = null;
            _walletRow = null;
            _goldColumn = null;
            _slayerColumn = null;
            _goldTitleLabel = null;
            _slayerTitleLabel = null;
            _walletSide = null;
            _goldBalance = null;
            _compactGold = null;
            _compactStop = null;
            _headerBadge = null;
            _headerTitle = null;
            _prayerBalance = null;
            _slayerBalance = null;
            _slayerCounter = null;
            _prayerWalletRow = null;
            _toggleButton = null;
            _multitaskButton = null;
            _pauseButton = null;
            _collapseButton = null;
            PauseStateChanged = null;
            _countLabel = null;
            _hpLabel = null;
            _goldCounter = _compactGoldCounter = _prayerCounter = _hpCounter = null;
            _hpFormat = _hpOverflowFormat = null;
            _hpFormatMax = -1;
            _lastHpMax = -1;
            _walletAppliedMainSize = _walletAppliedSideSize = -1;
            _walletAppliedGoldMinX = _walletAppliedSlayerMinX = -1f;
            _refreshTimer = null;
            _updateDialog = null;
            ModLogger.Info("MultiSkillHud unmounted");
        }

        internal float AvailableContentHeight()
        {
            if (_panel == null || _layer == null || !_panel.IsInsideTree()) return 320;
            return HudSizing.ContentHeight(_panel.GetViewportRect().Size, _layer.Scale.X);
        }

        internal void UpdateLayout()
        {
            if (_panel == null || _layer == null || !_panel.IsInsideTree() || _dragging) return;
            Vector2 viewport = _panel.GetViewportRect().Size;
            if (viewport.X <= 0 || viewport.Y <= 0) return;
            Vector2 windowPixels = _panel.GetWindow().Size;
            float pixelsPerUnit = Math.Min(windowPixels.X / viewport.X, windowPixels.Y / viewport.Y);
            int dpi = DisplayServer.ScreenGetDpi(DisplayServer.WindowGetCurrentScreen());
            float scale = HudSizing.Scale(viewport, pixelsPerUnit, dpi, AutomationConfigStore.Settings.HudScalePercent);
            if (scale <= 0) return;
            if (Math.Abs(_layer.Scale.X - scale) > 0.002f)
                _layer.Scale = new Vector2(scale, scale);
            else
                scale = _layer.Scale.X;

            Vector2 bounds = viewport / scale;
            float width = Math.Min(HudSizing.PreferredWidth, bounds.X - 20);
            float height = ModController.Config.HudCollapsed
                ? (_panelContent?.GetCombinedMinimumSize().Y ?? 36f) + _panel.GetThemeStylebox("panel").GetMinimumSize().Y
                : HudSizing.ExpandedHeight(viewport, scale);
            Vector2 menuSize = new(width, height);
            if (_panel.CustomMinimumSize.DistanceSquaredTo(menuSize) > 0.01f)
                _panel.CustomMinimumSize = menuSize;
            if (_panel.Size.DistanceSquaredTo(menuSize) > 0.01f)
                _panel.Size = menuSize;
            Vector2 saved = new(ModController.Config.HudX, ModController.Config.HudY);
            Vector2 preferred = saved.X < 0 || saved.Y < 0
                ? new Vector2(bounds.X - menuSize.X - 10, 56)
                : saved / scale;
            _panel.Position = HudSizing.ClampPosition(preferred, bounds, menuSize);
            if (!ModController.Config.HudCollapsed)
                FitWalletLayout();
            _updateDialog?.Relayout();
        }

        private void OnHeaderGuiInput(InputEvent @event)
        {
            if (_panel == null || _layer == null) return;
            if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    _dragging = true;
                    _dragOffset = _panel.GetGlobalMousePosition() - _panel.Position;
                }
                else if (_dragging)
                {
                    _dragging = false;
                    ModController.Config.HudX = _panel.Position.X * _layer.Scale.X;
                    ModController.Config.HudY = _panel.Position.Y * _layer.Scale.Y;
                    ModController.SaveConfig();
                }
            }
            else if (@event is InputEventMouseMotion && _dragging)
            {
                Vector2 bounds = _panel.GetViewportRect().Size / _layer.Scale.X;
                _panel.Position = HudSizing.ClampPosition(_panel.GetGlobalMousePosition() - _dragOffset, bounds, _panel.Size);
            }
        }

        private void OnToggleAutomationPressed()
        {
            if (AutomationConfigStore.Settings.PreviewOnly)
                AutomationConfigStore.Settings.PreviewOnly = false;
            else if (AutomationConfigStore.Settings.IsPaused)
            {
                AutomationConfigStore.Settings.IsPaused = false;
                AutomationConfigStore.Settings.AutomationEnabled = true;
                AutomationConfigStore.SaveUserEdit();
                SkillAutomationEngine.InvalidateFocusCache(_game);
                UpdateToggleButtonVisual();
                ModController.ResumePausedActions(_game);
                PauseStateChanged?.Invoke();
                return;
            }
            else
                AutomationConfigStore.Settings.AutomationEnabled = AutomationConfigStore.Settings.AutomationEnabled != true;
            AutomationConfigStore.SaveUserEdit();
            SkillAutomationEngine.InvalidateFocusCache(_game);
            UpdateToggleButtonVisual();
            PauseStateChanged?.Invoke();
        }

        private void OnToggleMultiSkillPressed()
        {
            _ = AutomationConfigStore.Settings;
            ModController.MultiSkillEnabled = !ModController.MultiSkillEnabled;
            UpdateToggleButtonVisual();
            ModLogger.Info($"MultiSkillEnabled toggled to {ModController.MultiSkillEnabled}");
        }

        private void OnPauseResumePressed()
        {
            var settings = AutomationConfigStore.Settings;
            if (settings.IsPaused)
            {
                settings.IsPaused = false;
                AutomationConfigStore.SaveUserEdit();
                SkillAutomationEngine.InvalidateFocusCache(_game);
                UpdateToggleButtonVisual();
                ModController.ResumePausedActions(_game);
            }
            else
            {
                settings.IsPaused = true;
                AutomationConfigStore.SaveUserEdit();
                SkillAutomationEngine.InvalidateFocusCache(_game);
                UpdateToggleButtonVisual();
                ModController.PauseAllActive(_game);
            }
            PauseStateChanged?.Invoke();
        }

        private void OnCollapsePressed()
        {
            ModController.Config.HudCollapsed = !ModController.Config.HudCollapsed;
            ModController.SaveConfig();
            UpdateCollapseVisual(animate: true);
        }

        internal void UpdateToggleButtonVisual()
        {
            var settings = AutomationConfigStore.Settings;
            bool paused = settings.IsPaused;
            if (_toggleButton != null)
            {
                bool running = AutomationConfigStore.AutomationRunning;
                _toggleButton.Text = settings.PreviewOnly ? "Preview"
                    : paused && settings.AutomationEnabled == true ? "Auto Paused"
                    : running ? "Auto On" : "Auto Off";
                _toggleButton.TooltipText = settings.PreviewOnly ? "Leave preview mode" : "Toggle automatic skill decisions.";
                ModMenuSkin.Select(_toggleButton, running, checkmark: true);
            }
            if (_pauseButton != null)
            {
                _pauseButton.Text = paused ? "Resume" : "Pause";
                _pauseButton.TooltipText = paused
                    ? "Resume paused skills and automation."
                    : "Pause automation and stop running skills.";
                if (paused)
                {
                    ModMenuSkin.Select(_pauseButton, true, checkmark: false, accent: ModMenuSkin.Teal);
                    _pauseButton.Icon = HudIcons.Get(HudIcon.Play, ModMenuSkin.Teal);
                }
                else
                {
                    ModMenuSkin.Select(_pauseButton, false, checkmark: false);
                    WinterPalette.SetColor(_pauseButton, "font_color", ModMenuSkin.Amber);
                    _pauseButton.Icon = HudIcons.Get(HudIcon.Pause, ModMenuSkin.Amber);
                }
            }
            if (_compactStop != null)
            {
                _compactStop.Icon = HudIcons.Get(paused ? HudIcon.Play : HudIcon.Pause,
                    paused ? ModMenuSkin.Teal : ModMenuSkin.Amber);
                _compactStop.AccessibilityName = paused
                    ? "Resume paused skills and automation"
                    : "Pause automation and stop running skills";
                _compactStop.TooltipText = _compactStop.AccessibilityName;
            }
            if (_multitaskButton != null)
            {
                _multitaskButton.Text = ModController.MultiSkillEnabled ? "Multi On" : "Multi Off";
                ModMenuSkin.Select(_multitaskButton, ModController.MultiSkillEnabled, checkmark: true);
            }
        }

        private void UpdateCollapseVisual(bool animate)
        {
            bool collapsed = ModController.Config.HudCollapsed;
            if (collapsed && animate && HudMotion.Enabled && _rowsContainer is { } leaving && leaving.IsVisibleInTree())
            {
                // The content leaves first, then the window folds up. The setting is read again in case it was reopened meanwhile.
                HudMotion.Exit(leaving, new Vector2(0, -16), 0.985f, () => { UpdateCollapseVisual(animate: false); HudMotion.Restore(leaving); });
                return;
            }
            if (_headerBadge != null) _headerBadge.Visible = !collapsed;
            if (_headerTitle != null) _headerTitle.AddThemeFontSizeOverride("font_size", collapsed ? 14 : 17);
            if (_compactGold != null) _compactGold.Visible = collapsed;
            if (_compactStop != null) _compactStop.Visible = collapsed;
            if (_collapseButton != null && GodotObject.IsInstanceValid(_collapseButton))
            {
                _collapseButton.Icon = HudIcons.Get(collapsed ? HudIcon.Down : HudIcon.Minimize, ModMenuSkin.Muted);
                _collapseButton.AccessibilityName = collapsed ? "Expand mod menu" : "Minimize mod menu";
                _collapseButton.TooltipText = _collapseButton.AccessibilityName;
            }
            ModMenuSkin.ClearReveal(_revealedRowsNodes, _collapseTween);
            _collapseTween = null;
            if (_rowsContainer != null && GodotObject.IsInstanceValid(_rowsContainer))
            {
                _rowsContainer.Visible = !collapsed;
                if (!collapsed)
                {
                    _collapseTween = ModMenuSkin.RevealCards(_rowsContainer, _revealedRowsNodes ??= new(), null, animate: false, maxCards: 6);
                    if (animate) HudMotion.Enter(_rowsContainer, new Vector2(0, -26), 0.97f);
                }
            }
            if (_panel != null && GodotObject.IsInstanceValid(_panel))
            {
                _panel.ResetSize();
                Callable.From(UpdateLayout).CallDeferred();
            }
        }

        private void OnActionListChanged(object? sender, EventArgs e)
        {
            SidebarCircleSync.InvalidateActiveActions();
            _sidebarSyncDirty = true;
            if (_deferredActionFlush) return;
            _deferredActionFlush = true;
            Callable.From(FlushDeferredActionChanges).CallDeferred();
        }

        private void FlushDeferredActionChanges()
        {
            _deferredActionFlush = false;

            UpdateActiveCount();
            if (IsWindowMinimized()) return;

            if (_sidebarSyncDirty)
            {
                _sidebarSyncDirty = false;
                SidebarCircleSync.SyncFromView(_gameView);
            }

        }

        private void UpdateActiveCount()
        {
            if (_countLabel == null) return;
            int active = _game.ActionManager.ActiveActions.Count;
            string count = $"{active} running";
            if (_lastCountText == count) return;
            _countLabel.Text = count;
            _lastCountText = count;
            WinterPalette.SetColor(_countLabel, "font_color", active > 0 ? ModMenuSkin.Teal : ModMenuSkin.Muted);
        }

        private void RefreshProgressLabels()
        {
            long started = PerfMonitor.Start();
            try { RefreshProgressLabelsCore(); }
            finally { PerfMonitor.RecordAuxiliaryWork(started); }
        }

        private void RefreshProgressLabelsCore()
        {
            bool treePaused = _gameView.GetTree()?.Paused == true;
            if (!AutomationConfigStore.Settings.PreviewOnly) _rareEvents.Tick();
            SkillAutomationEngine.TickAutoEatOnly(_game);
            SaveBackup.Tick(_game);
            if (!treePaused) SkillAutomationEngine.TickPrayerReserve(_game);
            if (!treePaused) SkillAutomationEngine.TickAstrologyNodes(_game);
            ModWatchdog.CheckExternalHeartbeat(ModClock.UtcNow, AutomationConfigStore.AutomationRunning, treePaused);
            if (IsWindowMinimized()) return;
            UpdateLayout();
            UpdateActiveCount();
            RefreshWallet();

            if (++_circleSyncDivider >= 6)
            {
                _circleSyncDivider = 0;
                _sidebarSyncDirty = false;
                SidebarCircleSync.SyncFromView(_gameView);
            }

            if (_hpLabel != null && _cachedCombat?.Player?.Health is { } health)
                UpdateHitpoints(health.Current, health.Max);

        }

        private void UpdateHitpoints(int current, int max)
        {
            if (_hpLabel == null) return;
            int percent = max > 0 ? (int)Math.Clamp((long)current * 100 / max, 0L, 100L) : 0;
            _lastHpCurrent = current;
            _lastHpMax = max;
            string hpTip = $"{current:N0}/{max:N0} HP ({percent}%)";
            if (_hpLabel.TooltipText != hpTip) _hpLabel.TooltipText = hpTip;
            if (_hpFormatMax != max || _hpFormat == null || _hpOverflowFormat == null)
            {
                _hpFormatMax = max;
                _hpFormat = value => $"{FormatHeaderNumber(value, forceOverflowCompact: false)}/{FormatHeaderNumber(max, forceOverflowCompact: false)} HP";
                _hpOverflowFormat = value => $"{FormatHeaderNumber(value, forceOverflowCompact: true)}/{FormatHeaderNumber(max, forceOverflowCompact: true)} HP";
            }
            FitWalletLayout();
            var activeFormat = _hpOverflowCompact ? _hpOverflowFormat : _hpFormat;
            (_hpCounter ??= new AnimatedCounter(_hpLabel, _hpFormat)).Set(current, activeFormat);
            string hp = $"{current:N0}/{max:N0} HP";
            if (_lastHpText != hp)
            {
                _hpLabel.AccessibilityName = $"{hp}, {percent}% health";
                _lastHpText = hp;
            }
            Color color = HitpointsColor(percent);
            WinterPalette.SetColor(_hpLabel, "font_color", color);
        }

        internal void NavigateToSkillPage(string entityId)
        {
            try
            {
                if (!string.IsNullOrEmpty(entityId) && _game.Data.TryGetObject<GamePage>(entityId, out GamePage? page) && page != null)
                {
                    _gameView.SetCurrentPage(page);
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error($"NavigateToActionPage error: {ex.Message}");
            }
        }

        internal static void StopSingleAction(ActionComponent action)
        {
            try
            {
                if (action.QueueStop)
                {
                    action.TryStop(true);
                }
                else
                {
                    action.QueueOrTryStop();
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error($"StopSingleAction error: {ex.Message}");
            }
        }
    }
}
