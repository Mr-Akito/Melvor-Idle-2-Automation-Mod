#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Saves;
using Godot;
using Melvor2MultiSkillMod.Automation;

namespace Melvor2MultiSkill
{
    /// <summary>
    /// Independent copy of the player's progress and mod settings/profiles, kept outside the game's own save folder in
    /// <c>Melvor2Mods\SaveBackups</c> and optionally mirrored when <c>MELVOR2_BACKUP_DIR</c> is set (<c>SaveBackups</c> +
    /// rolling <c>Latest</c>). Writes into a temporary folder, verifies SHA-256 checksums of copied files,
    /// validates `.sav` readability via <see cref="SaveManager.TryGetHeaderFromSaveData"/>, atomically renames on
    /// completion, retains at least one daily snapshot outside the 48-count rotation, and takes synchronous hard-save
    /// backups whenever the game closes or exits to the main menu.
    /// </summary>
    internal static class SaveBackup
    {
        private const int Keep = 48;
        internal const string ExternalMirrorEnvVar = "MELVOR2_BACKUP_DIR";
        internal const long BulkSellValueThreshold = 50_000;
        internal const int BulkSellCountThreshold = 200;
        internal const int BulkSellStacksThreshold = 15;
        internal const long LargePurchaseGoldThreshold = 100_000;

        private static readonly TimeSpan FirstBackupAfter = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
        private static readonly TimeSpan PreActionCooldown = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan LiveMirrorCooldown = TimeSpan.FromSeconds(90);
        private static readonly TimeSpan MirrorLogCooldown = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan CloseDedupeWindow = TimeSpan.FromSeconds(30);
        private static readonly object MirrorStateLock = new();
        private static readonly object LatestPublishLock = new();
        private static long _latestCopySequence;
        private static long _latestPublishedSequence;
        private static string _lastLiveMirrorStamp = string.Empty;
        private static DateTime _lastMirrorLogUtc = DateTime.MinValue;
        private static readonly JsonSerializerOptions JsonPretty = new() { WriteIndented = true };
        private static readonly object CloseSyncLock = new();

        private static DateTime _nextBackupUtc = DateTime.MaxValue;
        private static DateTime _lastPreActionUtc = DateTime.MinValue;
        private static DateTime _lastLiveMirrorUtc = DateTime.MinValue;
        private static DateTime _lastCloseSyncUtc = DateTime.MinValue;
        private static string _lastCloseSig = string.Empty;
        private static volatile string _cachedUserDir = string.Empty;
        private static volatile string _cachedModDir = string.Empty;
        private static volatile bool _godotNativeActive;
        private static bool _versionBackupChecked;
        private static Task? _running;
        private static Task? _mirrorRunning;

        internal static string? ExternalMirrorRootOverrideForTest { get; set; }
        internal static string? LocalFolderOverrideForTest { get; set; }
        internal static string? UserDirOverrideForTest { get; set; }
        internal static string? ModDirOverrideForTest { get; set; }

        // The controller's folder is the Melvor2Mods directory; ModBootstrap.ModDir can be empty in the native loader.
        internal static string Folder => !string.IsNullOrEmpty(LocalFolderOverrideForTest)
            ? LocalFolderOverrideForTest!
            : Path.Combine(ModController.ModDirectory.Length > 0 ? ModController.ModDirectory : ModBootstrap.ModDir, "SaveBackups");

        internal static string? ExternalMirrorRoot => ResolveExternalMirrorRoot();
        internal static string? ExternalMirrorBackupFolder => ExternalMirrorRoot is { Length: > 0 } root ? Path.Combine(root, "SaveBackups") : null;
        internal static string? ExternalMirrorLatestFolder => ExternalMirrorRoot is { Length: > 0 } root ? Path.Combine(root, "Latest") : null;

        internal static bool IsTestHarnessEnvironment => DetectTestHarness();

        internal static void MarkGodotNativeActive() => _godotNativeActive = true;

        private static bool HasGodotNativeRuntime()
        {
            if (_godotNativeActive) return true;
            try
            {
                string exe = Path.GetFileNameWithoutExtension(System.Environment.ProcessPath ?? string.Empty);
                if (exe.Contains("Melvor2", StringComparison.OrdinalIgnoreCase)
                    || exe.Contains("Godot", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch { }
            return false;
        }

        private static bool DetectTestHarness()
        {
            if (ExternalMirrorRootOverrideForTest != null) return false;
            if (!HasGodotNativeRuntime()) return true;
            try
            {
                string appName = ProjectSettings.GetSetting("application/config/name").AsString() ?? string.Empty;
                if (appName.Equals("Melvor HUD Probe", StringComparison.OrdinalIgnoreCase))
                    return true;
                string display = DisplayServer.GetName() ?? string.Empty;
                if (display.Equals("headless", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch
            {
                // Outside Godot (offline unit tests): disallow writing external mirrors unless ExternalMirrorRootOverrideForTest is set.
                return true;
            }
            string modDir = SafeResolveModDir();
            if (string.IsNullOrEmpty(modDir)) return true;
            string leaf = Path.GetFileName(modDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (leaf.Equals("build", StringComparison.OrdinalIgnoreCase)) return true;
            string tempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
            return Path.GetFullPath(modDir).StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase);
        }

        private static string? ResolveExternalMirrorRoot()
        {
            if (ExternalMirrorRootOverrideForTest != null)
                return string.IsNullOrWhiteSpace(ExternalMirrorRootOverrideForTest) ? null : ExternalMirrorRootOverrideForTest;
            if (DetectTestHarness()) return null;
            try
            {
                string? env = System.Environment.GetEnvironmentVariable(ExternalMirrorEnvVar);
                return string.IsNullOrWhiteSpace(env) ? null : env.Trim();
            }
            catch
            {
                return null;
            }
        }

        internal static void CacheEnvironmentDirs(string? modDir = null)
        {
            if (!string.IsNullOrWhiteSpace(modDir))
                _cachedModDir = modDir!;
            else if (ModController.ModDirectory.Length > 0)
                _cachedModDir = ModController.ModDirectory;
            else if (ModBootstrap.ModDir.Length > 0)
                _cachedModDir = ModBootstrap.ModDir;

            if (!HasGodotNativeRuntime()) return;
            try
            {
                string resolved = ProjectSettings.GlobalizePath("user://");
                if (!string.IsNullOrWhiteSpace(resolved))
                    _cachedUserDir = resolved;
            }
            catch { }
        }

        private static string SafeResolveModDir()
        {
            if (ModDirOverrideForTest != null) return ModDirOverrideForTest;
            if (ModController.ModDirectory.Length > 0) return ModController.ModDirectory;
            if (ModBootstrap.ModDir.Length > 0) return ModBootstrap.ModDir;
            return _cachedModDir;
        }

        private static string SafeResolveUserDir()
        {
            if (UserDirOverrideForTest != null) return UserDirOverrideForTest;
            if (HasGodotNativeRuntime())
            {
                try
                {
                    string resolved = ProjectSettings.GlobalizePath("user://");
                    if (!string.IsNullOrWhiteSpace(resolved))
                    {
                        _cachedUserDir = resolved;
                        return resolved;
                    }
                }
                catch { }
            }
            return _cachedUserDir;
        }

        private static bool ShouldWriteLocalFolder()
        {
            if (!string.IsNullOrEmpty(LocalFolderOverrideForTest)) return true;
            return ModController.ModDirectory.Length > 0 && Directory.Exists(ModController.ModDirectory);
        }

        internal static void Tick(Game game)
        {
            MarkGodotNativeActive();
            CacheEnvironmentDirs();
            if (!game.IsSaveLoaded) return;
            var now = DateTime.UtcNow;
            if (!_versionBackupChecked)
            {
                _versionBackupChecked = true;
                if (NeedsVersionUpgradeBackup(Folder, CurrentModMarker()))
                {
                    StartBackupTask(game, $"upgrade-v{ModVersion.Number}", markVersionComplete: true);
                    _nextBackupUtc = now + Interval;
                    return;
                }
            }
            if (_nextBackupUtc == DateTime.MaxValue)
            {
                _nextBackupUtc = now + FirstBackupAfter;
                string folder = Folder;
                _running = Task.Run(() => RefreshBackupStatus(folder));
                return;
            }
            if (now < _nextBackupUtc || _running is { IsCompleted: false }) return;
            _nextBackupUtc = now + Interval;
            StartBackupTask(game, "hourly", markVersionComplete: false);
        }

        internal static bool RequestPreActionBackup(Game? game, string reason)
        {
            if (game == null || !game.IsSaveLoaded || string.IsNullOrWhiteSpace(reason)) return false;
            var now = ModClock.UtcNow;
            if (now - _lastPreActionUtc < PreActionCooldown) return false;
            if (_running is { IsCompleted: false }) return false;
            _lastPreActionUtc = now;
            _nextBackupUtc = DateTime.UtcNow + Interval;
            StartBackupTask(game, reason, markVersionComplete: false);
            return true;
        }

        internal static void RequestLiveMirror(Game? game, string reason = "local-save")
        {
            if (DetectTestHarness() && ExternalMirrorRootOverrideForTest == null) return;
            string? mirrorRoot = ExternalMirrorRoot;
            if (string.IsNullOrEmpty(mirrorRoot)) return;
            var now = ModClock.UtcNow;
            if (now - _lastLiveMirrorUtc < LiveMirrorCooldown) return;
            if (_mirrorRunning is { IsCompleted: false }) return;
            _lastLiveMirrorUtc = now;

            CacheEnvironmentDirs();
            string userDir = SafeResolveUserDir();
            string modDir = SafeResolveModDir();
            if (string.IsNullOrEmpty(userDir) && string.IsNullOrEmpty(modDir)) return;
            // Only the main thread may read the active Game and its mutable entity cache.
            string summary = SafeBuildSummary(game != null && HasGodotNativeRuntime()
                && OS.GetThreadCallerId() == OS.GetMainThreadId() ? game : null, reason);
            _mirrorRunning = Task.Run(() =>
            {
                try
                {
                    string stamp = ComputeMirrorFileStamp(userDir, modDir);
                    lock (MirrorStateLock)
                    {
                        if (reason == "local-save" && stamp.Length > 0 && string.Equals(stamp, _lastLiveMirrorStamp, StringComparison.Ordinal))
                            return;
                    }
                    if (WriteMirrorSet(
                        localFolder: null,
                        mirrorRoot: mirrorRoot,
                        userDir: userDir,
                        modDir: modDir,
                        summary: summary,
                        reason: reason,
                        waitForQuietWrite: false,
                        createSnapshot: false,
                        updateStatus: false,
                        markVersionComplete: false,
                        marker: string.Empty))
                    {
                        lock (MirrorStateLock) _lastLiveMirrorStamp = stamp;
                    }
                }
                catch (Exception ex)
                {
                    ModLogger.Error($"External live save mirror ({reason}): {ex.Message}");
                }
            });
        }

        internal static bool BackupOnCloseSync(Game? game, string reason = "close", bool flushLiveGameSave = true)
        {
            if (DetectTestHarness() && ExternalMirrorRootOverrideForTest == null) return false;
            lock (CloseSyncLock)
            {
                try
                {
                    if (flushLiveGameSave)
                    {
                        FlushModConfigsSafely();
                        FlushLiveGameSaveSafely(game, reason);
                    }

                    // Let any in-flight background backup finish before copying so temp dirs and file reads never contend.
                    WaitQuietly(_running);
                    WaitQuietly(_mirrorRunning);

                    string userDir = SafeResolveUserDir();
                    string modDir = SafeResolveModDir();
                    string? mirrorRoot = ExternalMirrorRoot;
                    string? localFolder = ShouldWriteLocalFolder() ? Folder : null;
                    if (string.IsNullOrEmpty(mirrorRoot) && string.IsNullOrEmpty(localFolder)) return false;

                    string sig = ComputeContentSignature(userDir, modDir);
                    var now = DateTime.UtcNow;
                    if (!string.IsNullOrEmpty(sig) && string.Equals(sig, _lastCloseSig, StringComparison.Ordinal)
                        && (now - _lastCloseSyncUtc) < CloseDedupeWindow)
                    {
                        return true;
                    }

                    string summary = SafeBuildSummary(game, reason);
                    bool wrote = WriteMirrorSet(
                        localFolder: localFolder,
                        mirrorRoot: mirrorRoot,
                        userDir: userDir,
                        modDir: modDir,
                        summary: summary,
                        reason: reason,
                        waitForQuietWrite: false,
                        createSnapshot: true,
                        updateStatus: true,
                        markVersionComplete: false,
                        marker: string.Empty);

                    if (wrote)
                    {
                        _lastCloseSig = sig;
                        _lastCloseSyncUtc = now;
                        ModLogger.Info($"Hard save on close ({reason}) completed cleanly" + (mirrorRoot != null ? $" -> {mirrorRoot}" : string.Empty));
                    }
                    return wrote;
                }
                catch (Exception ex)
                {
                    ModLogger.Error($"Hard save on close failed ({reason}): {ex.Message}");
                    return false;
                }
            }
        }

        private static void WaitQuietly(Task? task)
        {
            if (task == null || task.IsCompleted) return;
            try { task.Wait(TimeSpan.FromSeconds(5)); } catch { }
        }

        private static void FlushModConfigsSafely()
        {
            try { ModController.SaveConfig(userInitiated: false); } catch { }
            try
            {
                if (!AutomationConfigStore.DeferAutoOverwrite && !string.IsNullOrEmpty(AutomationConfigStore.ActiveProfileKey))
                    AutomationConfigStore.Save();
            }
            catch { }
        }

        private static void FlushLiveGameSaveSafely(Game? game, string reason)
        {
            if (game == null) return;
            try
            {
                if (!game.IsSaveLoaded || !SaveManager.HasActiveSaveId) return;
                game.LocalSave();
            }
            catch (Exception ex)
            {
                ModLogger.Error($"Close LocalSave ({reason}) skipped: {ex.Message}");
            }
        }

        private static string SafeBuildSummary(Game? game, string reason)
        {
            if (game == null || !game.IsSaveLoaded)
            {
                return JsonSerializer.Serialize(new
                {
                    savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    modVersion = ModVersion.Number,
                    reason
                }, JsonPretty);
            }
            try { return BuildSummary(game, reason); }
            catch (Exception ex)
            {
                ModLogger.Error($"Save backup summary: {ex.Message}");
                return "{}";
            }
        }

        private static string CurrentModMarker()
        {
            string dllPath = typeof(SaveBackup).Assembly.Location;
            string hash = !string.IsNullOrEmpty(dllPath) && File.Exists(dllPath) ? ComputeSha256(dllPath)[..12] : "dev";
            return $"{ModVersion.Number}|{hash}";
        }

        internal static bool NeedsVersionUpgradeBackup(string backupFolder, string marker)
        {
            try
            {
                string stampPath = Path.Combine(backupFolder, ".last-mod-version");
                if (!File.Exists(stampPath)) return true;
                string saved = File.ReadAllText(stampPath).Trim();
                return !string.Equals(saved, marker, StringComparison.Ordinal);
            }
            catch
            {
                return true;
            }
        }

        private static void WriteVersionMarker(string backupFolder, string marker)
        {
            try
            {
                Directory.CreateDirectory(backupFolder);
                File.WriteAllText(Path.Combine(backupFolder, ".last-mod-version"), marker);
            }
            catch { }
        }

        private static void StartBackupTask(Game game, string reason, bool markVersionComplete)
        {
            CacheEnvironmentDirs();
            string summary = SafeBuildSummary(game, reason);
            string userDir = SafeResolveUserDir();
            string modDir = SafeResolveModDir();
            string marker = markVersionComplete ? CurrentModMarker() : string.Empty;
            string? localFolder = ShouldWriteLocalFolder() ? Folder : null;
            string? mirrorRoot = ExternalMirrorRoot;
            _running = Task.Run(() =>
            {
                WriteMirrorSet(
                    localFolder: localFolder,
                    mirrorRoot: mirrorRoot,
                    userDir: userDir,
                    modDir: modDir,
                    summary: summary,
                    reason: reason,
                    waitForQuietWrite: true,
                    createSnapshot: true,
                    updateStatus: true,
                    markVersionComplete: markVersionComplete,
                    marker: marker);
            });
        }

        private static bool WriteMirrorSet(
            string? localFolder,
            string? mirrorRoot,
            string userDir,
            string? modDir,
            string summary,
            string reason,
            bool waitForQuietWrite,
            bool createSnapshot,
            bool updateStatus,
            bool markVersionComplete,
            string marker)
        {
            bool anyOk = false;
            if (createSnapshot && !string.IsNullOrEmpty(localFolder))
            {
                bool localOk = WriteVerifiedCore(localFolder!, userDir, summary, reason, waitForQuietWrite, modDir, updateStatus);
                if (localOk && markVersionComplete && marker.Length > 0)
                    WriteVersionMarker(localFolder!, marker);
                anyOk |= localOk;
            }

            if (!string.IsNullOrEmpty(mirrorRoot))
            {
                bool mirrorSnapshotOk = true;
                if (createSnapshot)
                {
                    string mirrorBackups = Path.Combine(mirrorRoot!, "SaveBackups");
                    mirrorSnapshotOk = WriteVerifiedCore(mirrorBackups, userDir, summary, reason, waitForQuietWrite, modDir,
                        updateStatus: updateStatus && string.IsNullOrEmpty(localFolder));
                    if (mirrorSnapshotOk && markVersionComplete && marker.Length > 0)
                        WriteVersionMarker(mirrorBackups, marker);
                    anyOk |= mirrorSnapshotOk;
                }

                string mirrorLatest = Path.Combine(mirrorRoot!, "Latest");
                bool latestOk = WriteLatestMirror(mirrorLatest, userDir, summary, reason, waitForQuietWrite, modDir);
                anyOk |= latestOk;
            }

            return anyOk;
        }

        private static string BuildSummary(Game game, string reason)
        {
            var cache = StaticGameCache.Get(game);
            var skills = new SortedDictionary<string, object>(StringComparer.Ordinal);
            foreach (var entity in cache.SkillEntities)
            {
                if (entity is not ILeveledEntity<ExperienceComponent> leveled || leveled.Experience is not { } xp) continue;
                skills[entity.LocalId] = new { level = xp.Level, xp = xp.Xp };
            }
            long gold = cache.GoldCurrency != null && cache.Bank?.Wallet is { } wallet ? wallet.GetQuantity(cache.GoldCurrency) : 0;
            long upgrades = 0;
            if (cache.Shop?.Shop is { } shop)
                upgrades = cache.SkillShopUpgrades.Count(entry => shop.IsPurchased(entry.Purchase));
            return JsonSerializer.Serialize(new
            {
                savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                modVersion = ModVersion.Number,
                reason,
                gold,
                shopUpgradesPurchased = upgrades,
                skills
            }, JsonPretty);
        }

        internal static string ComputeSha256(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        internal static Func<byte[], (bool Ok, string? Error)>? HeaderValidatorForTest { get; set; }

        internal static bool IsSaveFileReadable(string filePath, out string? error)
        {
            error = null;
            try
            {
                byte[] data = File.ReadAllBytes(filePath);
                if (data.Length == 0)
                {
                    error = "save file is empty";
                    return false;
                }
                if (HeaderValidatorForTest is { } testValidator)
                {
                    var result = testValidator(data);
                    error = result.Error;
                    return result.Ok;
                }
                if (SaveManager.TryGetHeaderFromSaveData(data, out var header))
                {
                    if (header.IsCorrupt)
                    {
                        error = "SaveHeader marked corrupt";
                        return false;
                    }
                    return true;
                }
                error = "SaveHeader could not be parsed";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        internal static bool WriteVerified(string backupFolder, string userDir, string summary, string reason = "hourly")
            => WriteVerifiedCore(backupFolder, userDir, summary, reason, waitForQuietWrite: true, modDir: null, updateStatus: true);

        private static bool WriteVerifiedCore(
            string backupFolder,
            string userDir,
            string summary,
            string reason,
            bool waitForQuietWrite,
            string? modDir,
            bool updateStatus)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string finalTarget = UniqueTargetPath(backupFolder, stamp);
            string tempTarget = Path.Combine(backupFolder, ".tmp-" + Path.GetFileName(finalTarget) + "-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                if (!PopulateStagingFolder(tempTarget, userDir, modDir, summary, reason, waitForQuietWrite,
                        out int copied, out int modDataCount, out var unreadable))
                    return false;

                Directory.Move(tempTarget, finalTarget);
                Prune(backupFolder);
                if (updateStatus)
                {
                    RefreshBackupStatus(backupFolder);
                    if (unreadable.Count > 0)
                    {
                        string warn = $"Save backup flagged {unreadable.Count} unreadable save(s): {string.Join(", ", unreadable)}";
                        BackgroundStatus.SetBackupIntegrity(unreadable.Count, warn);
                        ModLogger.Error(warn);
                    }
                    else
                    {
                        BackgroundStatus.SetBackupIntegrity(0, $"Verified {copied} file(s) ({reason})");
                    }
                }
                ModLogger.Info($"Save backup ({reason}): {copied} verified save file(s) in {finalTarget}");
                return true;
            }
            catch (Exception ex)
            {
                ModLogger.Error($"Save backup failed ({reason}): {ex.Message}");
                try { if (Directory.Exists(tempTarget)) Directory.Delete(tempTarget, recursive: true); } catch { }
                return false;
            }
        }

        private static bool WriteLatestMirror(
            string latestFolder,
            string userDir,
            string summary,
            string reason,
            bool waitForQuietWrite,
            string? modDir)
        {
            string parentDir = Path.GetDirectoryName(latestFolder) ?? latestFolder;
            string token = Guid.NewGuid().ToString("N")[..6];
            string tempTarget = Path.Combine(parentDir, $".tmp-latest-{token}");
            string prevTarget = Path.Combine(parentDir, $".prev-latest-{token}");
            long sequence = System.Threading.Interlocked.Increment(ref _latestCopySequence);
            try
            {
                if (!PopulateStagingFolder(tempTarget, userDir, modDir, summary, reason, waitForQuietWrite,
                        out int copied, out int modDataCount, out _, requireComplete: true))
                    return false;

                lock (LatestPublishLock)
                {
                    // Hourly, exit and live copies can overlap. Publish only a complete, current copy.
                    if (sequence < _latestPublishedSequence
                        || (copied == 0 && (modDataCount == 0 || Directory.Exists(Path.Combine(latestFolder, "saves")))))
                        return false;

                    bool movedPrev = Directory.Exists(latestFolder);
                    if (movedPrev) Directory.Move(latestFolder, prevTarget);
                    try
                    {
                        Directory.Move(tempTarget, latestFolder);
                        _latestPublishedSequence = sequence;
                    }
                    catch
                    {
                        if (movedPrev && !Directory.Exists(latestFolder)) Directory.Move(prevTarget, latestFolder);
                        throw;
                    }
                }
                try { if (Directory.Exists(prevTarget)) Directory.Delete(prevTarget, recursive: true); } catch { }

                bool shouldLog = !string.Equals(reason, "local-save", StringComparison.Ordinal);
                var logNow = ModClock.UtcNow;
                lock (MirrorStateLock)
                {
                    if (shouldLog || _lastMirrorLogUtc == DateTime.MinValue || (logNow - _lastMirrorLogUtc) >= MirrorLogCooldown)
                    {
                        shouldLog = true;
                        _lastMirrorLogUtc = logNow;
                    }
                }
                if (shouldLog)
                    ModLogger.Info($"External latest mirror updated ({reason}): {copied} verified save file(s) -> {latestFolder}");
                return true;
            }
            catch (Exception ex)
            {
                ModLogger.Error($"External latest mirror failed ({reason}): {ex.Message}");
                return false;
            }
            finally
            {
                try { if (Directory.Exists(tempTarget)) Directory.Delete(tempTarget, recursive: true); } catch { }
            }
        }

        private static bool PopulateStagingFolder(
            string tempTarget,
            string userDir,
            string? modDir,
            string summary,
            string reason,
            bool waitForQuietWrite,
            out int copied,
            out int modDataCount,
            out List<string> unreadable,
            bool requireComplete = false)
        {
            copied = 0;
            modDataCount = 0;
            unreadable = new List<string>();
            Directory.CreateDirectory(tempTarget);
            File.WriteAllText(Path.Combine(tempTarget, "character-summary.json"), summary);

            var pending = FindSaveFiles(userDir).ToList();
            var verifiedHashes = new SortedDictionary<string, string>(StringComparer.Ordinal);

            if (waitForQuietWrite)
            {
                // A file the game wrote in the last 3 seconds may be mid-save: wait and retry it (this runs off the
                // game thread), so the active save is never left out of a backup.
                for (int attempt = 0; attempt < 6 && pending.Count > 0; attempt++)
                {
                    if (attempt > 0) System.Threading.Thread.Sleep(TimeSpan.FromSeconds(3));
                    var retry = new List<string>();
                    foreach (var file in pending)
                    {
                        if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromSeconds(3)) { retry.Add(file); continue; }
                        if (!TryCopyAndVerifySave(userDir, file, tempTarget, verifiedHashes, unreadable, ref copied))
                            retry.Add(file);
                    }
                    pending = retry;
                }
                if (pending.Count > 0) ModLogger.Info($"Save backup: {pending.Count} file(s) kept changing and were skipped (or failed checksum verification)");
            }
            else
            {
                for (int attempt = 0; attempt < 3 && pending.Count > 0; attempt++)
                {
                    if (attempt > 0) System.Threading.Thread.Sleep(100);
                    var retry = new List<string>();
                    foreach (var file in pending)
                    {
                        if (!TryCopyAndVerifySave(userDir, file, tempTarget, verifiedHashes, unreadable, ref copied))
                            retry.Add(file);
                    }
                    pending = retry;
                }
                if (pending.Count > 0) ModLogger.Info($"Save backup: {pending.Count} file(s) kept changing and were skipped (or failed checksum verification)");
            }

            if (requireComplete && (pending.Count > 0 || unreadable.Count > 0))
            {
                ModLogger.Info("External latest mirror kept its previous copy because the source saves were incomplete or unreadable");
                return false;
            }

            var modDataHashes = CopyCompanionAndModData(tempTarget, userDir, modDir);
            modDataCount = modDataHashes.Count;
            object manifest = modDataHashes.Count > 0
                ? new { reason, verifiedFiles = copied, unreadableSaves = unreadable, sha256 = verifiedHashes, modDataSha256 = modDataHashes }
                : new { reason, verifiedFiles = copied, unreadableSaves = unreadable, sha256 = verifiedHashes };
            File.WriteAllText(Path.Combine(tempTarget, "backup-manifest.json"), JsonSerializer.Serialize(manifest, JsonPretty));
            return true;
        }

        private static bool TryCopyAndVerifySave(
            string userDir,
            string file,
            string tempTarget,
            SortedDictionary<string, string> verifiedHashes,
            List<string> unreadable,
            ref int copied)
        {
            try
            {
                string relative = Path.GetRelativePath(userDir, file);
                string destination = Path.Combine(tempTarget, "saves", relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

                string srcHash = ComputeSha256(file);
                File.Copy(file, destination, overwrite: true);
                string dstHash = ComputeSha256(destination);
                if (!string.Equals(srcHash, dstHash, StringComparison.Ordinal))
                    return false;
                if (file.EndsWith(".sav", StringComparison.OrdinalIgnoreCase) && !IsSaveFileReadable(destination, out string? readErr))
                    unreadable.Add($"{relative} ({readErr ?? "unreadable"})");
                verifiedHashes[relative.Replace('\\', '/')] = dstHash;
                copied++;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static SortedDictionary<string, string> CopyCompanionAndModData(string tempTarget, string userDir, string? modDir)
        {
            var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var (relativeKey, sourcePath) in EnumerateModAndCompanionFiles(userDir, modDir))
            {
                try
                {
                    string destination = Path.Combine(tempTarget, "mod-data", relativeKey.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    string srcHash = ComputeSha256(sourcePath);
                    File.Copy(sourcePath, destination, overwrite: true);
                    string dstHash = ComputeSha256(destination);
                    if (string.Equals(srcHash, dstHash, StringComparison.Ordinal))
                        hashes[relativeKey] = dstHash;
                }
                catch { }
            }
            return hashes;
        }

        private static IEnumerable<(string RelativeKey, string FullPath)> EnumerateModAndCompanionFiles(string userDir, string? modDir)
        {
            if (!string.IsNullOrEmpty(modDir) && Directory.Exists(modDir))
            {
                foreach (string name in new[] { "Melvor2MultiSkillMod.automation.json", "multiskill_config.json" })
                {
                    string full = Path.Combine(modDir, name);
                    if (File.Exists(full)) yield return (name, full);
                }
                string profilesDir = Path.Combine(modDir, "profiles");
                if (Directory.Exists(profilesDir))
                {
                    foreach (string profileFile in Directory.EnumerateFiles(profilesDir, "*.json", SearchOption.TopDirectoryOnly).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                        yield return ("profiles/" + Path.GetFileName(profileFile), profileFile);
                }
            }

            if (!string.IsNullOrEmpty(userDir) && Directory.Exists(userDir))
            {
                foreach (string file in Directory.EnumerateFiles(userDir, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    string rel = Path.GetRelativePath(userDir, file).Replace('\\', '/');
                    if (rel.Contains("save_backups/", StringComparison.OrdinalIgnoreCase)
                        || rel.Contains("legacy_saves/", StringComparison.OrdinalIgnoreCase)
                        || rel.StartsWith("logs/", StringComparison.OrdinalIgnoreCase)
                        || rel.StartsWith("shader_cache/", StringComparison.OrdinalIgnoreCase)
                        || rel.StartsWith("vulkan/", StringComparison.OrdinalIgnoreCase))
                        continue;
                    bool companion = file.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(Path.GetFileName(file), "userSettings.json", StringComparison.OrdinalIgnoreCase);
                    if (companion)
                        yield return ("game-companion/" + rel, file);
                }
            }
        }

        private static string ComputeMirrorFileStamp(string userDir, string? modDir)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var file in FindSaveFiles(userDir).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var fi = new FileInfo(file);
                    if (!fi.Exists) continue;
                    string rel = Path.GetRelativePath(userDir, file).Replace('\\', '/');
                    sb.Append("S|").Append(rel).Append('|').Append(fi.Length).Append('|').Append(fi.LastWriteTimeUtc.Ticks).Append('\n');
                }
                catch { }
            }
            if (!string.IsNullOrEmpty(modDir))
            {
                foreach (var (rel, full) in EnumerateModAndCompanionFiles(userDir, modDir))
                {
                    try
                    {
                        var fi = new FileInfo(full);
                        if (!fi.Exists) continue;
                        sb.Append("M|").Append(rel).Append('|').Append(fi.Length).Append('|').Append(fi.LastWriteTimeUtc.Ticks).Append('\n');
                    }
                    catch { }
                }
            }
            return sb.ToString();
        }

        private static string ComputeContentSignature(string userDir, string? modDir)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var file in FindSaveFiles(userDir).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    string rel = Path.GetRelativePath(userDir, file).Replace('\\', '/');
                    sb.Append("S|").Append(rel).Append('|').Append(ComputeSha256(file)).Append('\n');
                }
                catch { }
            }
            if (!string.IsNullOrEmpty(modDir))
            {
                foreach (var (rel, full) in EnumerateModAndCompanionFiles(userDir, modDir))
                {
                    try { sb.Append("M|").Append(rel).Append('|').Append(ComputeSha256(full)).Append('\n'); }
                    catch { }
                }
            }
            return sb.ToString();
        }

        private static string UniqueTargetPath(string backupFolder, string stamp)
        {
            string candidate = Path.Combine(backupFolder, stamp);
            if (!Directory.Exists(candidate)) return candidate;
            for (int i = 1; i <= 99; i++)
            {
                string next = Path.Combine(backupFolder, $"{stamp}-{i:D2}");
                if (!Directory.Exists(next)) return next;
            }
            return Path.Combine(backupFolder, $"{stamp}-{Guid.NewGuid().ToString("N")[..4]}");
        }

        /// <summary>Save files live under the game's user folder (saves, local_data); its own backup folder is skipped.</summary>
        private static IEnumerable<string> FindSaveFiles(string userDir)
        {
            if (string.IsNullOrEmpty(userDir) || !Directory.Exists(userDir)) yield break;
            foreach (var file in Directory.EnumerateFiles(userDir, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(userDir, file).Replace('\\', '/');
                if (relative.Contains("save_backups/", StringComparison.OrdinalIgnoreCase)
                    || relative.Contains("legacy_saves/", StringComparison.OrdinalIgnoreCase)
                    || relative.StartsWith("logs/", StringComparison.OrdinalIgnoreCase)
                    || relative.StartsWith("shader_cache/", StringComparison.OrdinalIgnoreCase)
                    || relative.StartsWith("vulkan/", StringComparison.OrdinalIgnoreCase))
                    continue;
                bool save = file.EndsWith(".sav", StringComparison.OrdinalIgnoreCase)
                    || relative.StartsWith("saves/", StringComparison.OrdinalIgnoreCase)
                    || relative.StartsWith("local_data/", StringComparison.OrdinalIgnoreCase);
                if (save) yield return file;
            }
        }

        internal static bool TryParseBackupTimestamp(string folderName, out DateTime timestamp)
        {
            timestamp = default;
            if (string.IsNullOrEmpty(folderName) || folderName.StartsWith('.')) return false;
            string stamp = folderName.Length >= 15 ? folderName[..15] : folderName;
            return DateTime.TryParseExact(stamp, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out timestamp);
        }

        private static void RefreshBackupStatus() => RefreshBackupStatus(Folder);

        private static void RefreshBackupStatus(string backupFolder)
        {
            try
            {
                var latest = DateTime.MinValue;
                int retained = 0;
                if (Directory.Exists(backupFolder))
                    foreach (string directory in Directory.EnumerateDirectories(backupFolder))
                    {
                        string name = Path.GetFileName(directory);
                        if (!TryParseBackupTimestamp(name, out var timestamp) || !Directory.Exists(Path.Combine(directory, "saves"))) continue;
                        retained++;
                        if (timestamp > latest) latest = timestamp;
                    }
                BackgroundStatus.SetBackups(latest, retained);
            }
            catch (Exception ex) { ModLogger.Error($"Save backup status: {ex.Message}"); }
        }

        /// <summary>
        /// Returns backup folder names that may be deleted while retaining the <paramref name="keepRecent"/> newest
        /// plus at least the newest valid backup for every distinct calendar day.
        /// </summary>
        internal static IReadOnlyList<string> SelectFoldersToPrune(IEnumerable<string> folderNames, int keepRecent = Keep)
        {
            var valid = new List<(string Name, DateTime Ts)>();
            foreach (string name in folderNames)
            {
                if (TryParseBackupTimestamp(name, out var ts))
                    valid.Add((name, ts));
            }
            valid.Sort((a, b) => string.CompareOrdinal(b.Name, a.Name));

            var retained = new HashSet<string>(StringComparer.Ordinal);
            var seenDates = new HashSet<DateTime>();
            for (int i = 0; i < valid.Count; i++)
            {
                if (i < keepRecent || seenDates.Add(valid[i].Ts.Date))
                    retained.Add(valid[i].Name);
            }

            var prune = new List<string>();
            for (int i = 0; i < valid.Count; i++)
                if (!retained.Contains(valid[i].Name))
                    prune.Add(valid[i].Name);
            return prune;
        }

        private static void Prune(string backupFolder)
        {
            if (!Directory.Exists(backupFolder)) return;
            var dirs = new DirectoryInfo(backupFolder).GetDirectories()
                .Where(d => !d.Name.StartsWith('.'))
                .ToDictionary(d => d.Name, d => d, StringComparer.Ordinal);
            foreach (string name in SelectFoldersToPrune(dirs.Keys, Keep))
            {
                try { dirs[name].Delete(recursive: true); } catch { }
            }
        }
    }
}
