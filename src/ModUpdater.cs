#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GamesByMalcs.Melvor2;
using Melvor2MultiSkill;

namespace Melvor2MultiSkillMod.Automation
{
    internal sealed record ModUpdateInfo(
        string Version,
        string TagName,
        string Title,
        string NotesSummary,
        string HtmlUrl,
        string ZipName,
        string ZipUrl,
        long ZipSizeBytes,
        string ChecksumsUrl);

    internal sealed record StagedModUpdate(
        ModUpdateInfo Info,
        string StagingDir,
        string ExtractDir,
        string InstallerScriptPath);

    internal sealed record UpdateCheckResult(
        bool Checked,
        bool UpdateAvailable,
        ModUpdateInfo? Update,
        string StatusMessage,
        string? ErrorMessage = null);

    /// <summary>
    /// Checks GitHub Releases for newer verified builds, downloads and SHA-256 validates release archives,
    /// and coordinates clean self-replacement on Windows once <c>Melvor2.exe</c> exits.
    /// </summary>
    internal static class ModUpdater
    {
        internal const string RepoOwner = "Mr-Akito";
        internal const string RepoName = "Melvor-Idle-2-Automation-Mod";
        internal const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";

        private static readonly HashSet<string> TrustedHosts = new(StringComparer.OrdinalIgnoreCase)
        {
            "api.github.com",
            "github.com",
            "objects.githubusercontent.com",
            "release-assets.githubusercontent.com",
            "codeload.github.com"
        };

        private static readonly string[] RequiredPayloadFiles =
        {
            "avrt.dll",
            "Melvor2Mods/Melvor2MultiSkillMod.dll",
            "Melvor2Mods/0Harmony.dll",
            "Melvor2Mods/Melvor2MultiSkillMod.runtimeconfig.json"
        };

        private static readonly HttpClient Client = CreateHttpClient();

        /// <summary>Enabled only when injected into the live game by <see cref="ModController"/>.</summary>
        internal static bool EnableBackgroundAutoCheck { get; set; }

        internal static Func<CancellationToken, Task<string?>>? FetchReleaseJsonOverrideForTest { get; set; }
        internal static Func<string, CancellationToken, Task<byte[]>>? DownloadBytesOverrideForTest { get; set; }
        internal static Action<StagedModUpdate, string, int, string?, string?>? LaunchInstallerOverrideForTest { get; set; }
        internal static Action? RequestExitOverrideForTest { get; set; }

        private static HttpClient CreateHttpClient()
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false
            };
            var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(120)
            };
            client.DefaultRequestHeaders.UserAgent.Clear();
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MelvorIdle2AutomationMod", ModVersion.Number));
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            return client;
        }

        internal static bool IsTrustedGitHubUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
                return false;
            return string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                && TrustedHosts.Contains(uri.Host);
        }

        internal static bool TryNormalizeCoreVersion(string? raw, out Version parsed, out string normalizedText)
        {
            parsed = new Version(0, 0, 0);
            normalizedText = string.Empty;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string trimmed = raw.Trim();
            if (trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed[1..];
            // Reject prerelease suffixes such as -alpha / -rc1 on auto-update targets.
            int dash = trimmed.IndexOf('-');
            if (dash >= 0) return false;
            int plus = trimmed.IndexOf('+');
            if (plus >= 0) trimmed = trimmed[..plus];

            string[] parts = trimmed.Split('.');
            if (parts.Length < 2 || parts.Length > 4) return false;
            int[] nums = new int[4];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int n))
                    return false;
                nums[i] = n;
            }
            parsed = new Version(nums[0], nums[1], nums[2], nums[3]);
            normalizedText = trimmed;
            return true;
        }

        internal static bool IsNewerVersion(string? candidateTag, string currentVersion)
        {
            if (!TryNormalizeCoreVersion(candidateTag, out var candidate, out _)) return false;
            if (!TryNormalizeCoreVersion(currentVersion, out var current, out _)) return false;
            return candidate > current;
        }

        internal static string SummarizeReleaseNotes(string? rawMarkdown, int maxLines = 6, int maxChars = 420)
        {
            if (string.IsNullOrWhiteSpace(rawMarkdown))
                return "Includes mod improvements and compatibility updates.";

            var lines = new List<string>();
            int totalChars = 0;
            bool truncated = false;
            foreach (string rawLine in rawMarkdown.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("|", StringComparison.Ordinal)
                    || line.StartsWith("![", StringComparison.Ordinal)
                    || line.StartsWith("[![", StringComparison.Ordinal)
                    || line.StartsWith("---", StringComparison.Ordinal)
                    || line.StartsWith("```", StringComparison.Ordinal)
                    || line.StartsWith("Created by:", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    string heading = line[3..].Trim();
                    if (heading.Equals("Demo Video & Screenshots", StringComparison.OrdinalIgnoreCase)
                        || heading.Equals("Release Assets & SHA-256 Checksums", StringComparison.OrdinalIgnoreCase)
                        || heading.Equals("Legal Disclaimer", StringComparison.OrdinalIgnoreCase)
                        || heading.Equals("Disclaimer", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (heading.Equals("Installation (Windows x64)", StringComparison.OrdinalIgnoreCase))
                        break;
                }
                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    if (lines.Count == 0 && line.StartsWith("# Melvor", StringComparison.OrdinalIgnoreCase))
                        continue;
                    line = line.TrimStart('#', ' ');
                }
                if (line.StartsWith("First public release", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("- **[Download", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("**`", StringComparison.Ordinal))
                    continue;

                line = StripSimpleMarkdown(line);
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
                    line = "• " + line[2..].TrimStart();

                if (lines.Count >= maxLines || totalChars + line.Length + 1 > maxChars)
                {
                    truncated = true;
                    break;
                }
                lines.Add(line);
                totalChars += line.Length + 1;
            }

            if (lines.Count == 0)
                return "Includes mod improvements and compatibility updates.";
            if (truncated) lines.Add("• ...");
            return string.Join("\n", lines);
        }

        private static string StripSimpleMarkdown(string text)
        {
            var sb = new StringBuilder(text.Length);
            int i = 0;
            while (i < text.Length)
            {
                if (text[i] == '[' && !text.AsSpan(i).StartsWith("[![", StringComparison.Ordinal))
                {
                    int closeBracket = text.IndexOf(']', i + 1);
                    if (closeBracket > i && closeBracket + 1 < text.Length && text[closeBracket + 1] == '(')
                    {
                        int closeParen = text.IndexOf(')', closeBracket + 2);
                        if (closeParen > closeBracket + 2)
                        {
                            sb.Append(text, i + 1, closeBracket - (i + 1));
                            i = closeParen + 1;
                            continue;
                        }
                    }
                }
                if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*')
                {
                    i += 2;
                    continue;
                }
                if (text[i] == '`')
                {
                    i++;
                    continue;
                }
                sb.Append(text[i++]);
            }
            return sb.ToString().Trim();
        }

        internal static ModUpdateInfo? ParseReleaseJson(string json, string currentVersion)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (root.TryGetProperty("draft", out var draftEl) && draftEl.ValueKind == JsonValueKind.True) return null;
            if (root.TryGetProperty("prerelease", out var preEl) && preEl.ValueKind == JsonValueKind.True) return null;

            string tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
            if (!IsNewerVersion(tag, currentVersion)) return null;
            if (!TryNormalizeCoreVersion(tag, out _, out string cleanVer)) return null;

            string htmlUrl = root.TryGetProperty("html_url", out var htmlEl) ? htmlEl.GetString() ?? "" : "";
            if (!IsTrustedGitHubUrl(htmlUrl))
                htmlUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/{Uri.EscapeDataString(tag)}";

            string title = root.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(title)) title = $"Melvor Idle 2 Automation Mod v{cleanVer}";
            string body = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? "" : "";

            string? zipName = null;
            string? zipUrl = null;
            long zipSize = 0;
            string? checksumsUrl = null;

            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string assetName = asset.TryGetProperty("name", out var aName) ? aName.GetString() ?? "" : "";
                    string downloadUrl = asset.TryGetProperty("browser_download_url", out var aUrl) ? aUrl.GetString() ?? "" : "";
                    long size = asset.TryGetProperty("size", out var aSize) && aSize.TryGetInt64(out long sVal) ? sVal : 0L;
                    if (!IsTrustedGitHubUrl(downloadUrl)) continue;

                    if (assetName.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                        checksumsUrl = downloadUrl;
                    else if (assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                        && (assetName.EndsWith("-win64.zip", StringComparison.OrdinalIgnoreCase) || zipUrl == null))
                    {
                        zipName = assetName;
                        zipUrl = downloadUrl;
                        zipSize = size;
                    }
                }
            }

            if (string.IsNullOrEmpty(zipName) || string.IsNullOrEmpty(zipUrl) || string.IsNullOrEmpty(checksumsUrl))
                return null;

            return new ModUpdateInfo(
                Version: cleanVer,
                TagName: tag,
                Title: title,
                NotesSummary: SummarizeReleaseNotes(body),
                HtmlUrl: htmlUrl,
                ZipName: zipName,
                ZipUrl: zipUrl,
                ZipSizeBytes: zipSize,
                ChecksumsUrl: checksumsUrl);
        }

        internal static bool TryParseSha256Sums(string text, out Dictionary<string, string> hashes)
        {
            hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(text)) return false;

            foreach (string rawLine in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim();
                if (line.Length < 67 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                int sep = line.IndexOfAny(new[] { ' ', '\t' });
                if (sep != 64) continue;
                string hash = line[..64].Trim();
                if (!IsHex64(hash)) continue;
                string path = line[(sep + 1)..].Trim().TrimStart('*').Replace('\\', '/');
                if (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
                if (path.Length == 0) continue;
                hashes[path] = hash.ToUpperInvariant();
            }
            return hashes.Count > 0;
        }

        private static bool IsHex64(string value)
        {
            if (value.Length != 64) return false;
            foreach (char ch in value)
            {
                if (!((ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F')))
                    return false;
            }
            return true;
        }

        internal static async Task<UpdateCheckResult> CheckForUpdateAsync(string currentVersion, CancellationToken ct = default)
        {
            try
            {
                string? json = FetchReleaseJsonOverrideForTest != null
                    ? await FetchReleaseJsonOverrideForTest(ct).ConfigureAwait(false)
                    : await GetStringTrustedAsync(LatestReleaseApiUrl, ct).ConfigureAwait(false);

                if (string.IsNullOrWhiteSpace(json))
                    return new UpdateCheckResult(false, false, null, "Could not read GitHub release metadata.", "Empty GitHub response.");

                var info = ParseReleaseJson(json, currentVersion);
                if (info == null)
                    return new UpdateCheckResult(true, false, null, $"Up to date (v{currentVersion}).");

                return new UpdateCheckResult(true, true, info, $"Update v{info.Version} is available.");
            }
            catch (OperationCanceledException)
            {
                return new UpdateCheckResult(false, false, null, "Update check canceled.");
            }
            catch (Exception ex)
            {
                return new UpdateCheckResult(false, false, null, "Update check failed.", ex.Message);
            }
        }

        internal static async Task<StagedModUpdate> DownloadAndVerifyAsync(
            ModUpdateInfo update,
            string modDir,
            Action<double, string>? onProgress = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(modDir))
                throw new InvalidOperationException("Mod directory is unavailable.");

            if (!IsTrustedGitHubUrl(update.ChecksumsUrl) || !IsTrustedGitHubUrl(update.ZipUrl))
                throw new InvalidOperationException("Blocked untrusted update asset URL.");

            onProgress?.Invoke(0.03, "Downloading SHA256SUMS.txt...");
            byte[] sumsBytes = DownloadBytesOverrideForTest != null
                ? await DownloadBytesOverrideForTest(update.ChecksumsUrl, ct).ConfigureAwait(false)
                : await DownloadBytesTrustedAsync(update.ChecksumsUrl, null, ct).ConfigureAwait(false);
            string sumsText = Encoding.UTF8.GetString(sumsBytes);
            if (!TryParseSha256Sums(sumsText, out var expectedHashes))
                throw new InvalidDataException("Release SHA256SUMS.txt is missing valid checksums.");
            if (!expectedHashes.TryGetValue(update.ZipName.Replace('\\', '/'), out string? expectedZipHash))
                throw new InvalidDataException($"SHA256SUMS.txt does not list {update.ZipName}.");
            foreach (string required in RequiredPayloadFiles)
            {
                if (!expectedHashes.ContainsKey(required))
                    throw new InvalidDataException($"SHA256SUMS.txt is missing checksum for {required}.");
            }

            string stagingRoot = Path.Combine(modDir, ".update-staging");
            string stagingDir = Path.Combine(stagingRoot, $"update-v{update.Version}");
            if (Directory.Exists(stagingDir))
                Directory.Delete(stagingDir, recursive: true);
            Directory.CreateDirectory(stagingDir);

            string stagedZipPath = Path.Combine(stagingDir, update.ZipName);
            onProgress?.Invoke(0.08, $"Downloading {update.ZipName}...");

            if (DownloadBytesOverrideForTest != null)
            {
                byte[] zipBytes = await DownloadBytesOverrideForTest(update.ZipUrl, ct).ConfigureAwait(false);
                await File.WriteAllBytesAsync(stagedZipPath, zipBytes, ct).ConfigureAwait(false);
                onProgress?.Invoke(0.82, "Download complete.");
            }
            else
            {
                await DownloadFileTrustedAsync(update.ZipUrl, stagedZipPath, update.ZipSizeBytes,
                    fraction => onProgress?.Invoke(0.08 + 0.74 * fraction,
                        $"Downloading {update.ZipName}... {(int)Math.Round(fraction * 100)}%"), ct).ConfigureAwait(false);
            }

            onProgress?.Invoke(0.86, "Verifying SHA-256 checksum...");
            string actualZipHash = ComputeFileSha256(stagedZipPath);
            if (!string.Equals(actualZipHash, expectedZipHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Checksum mismatch for {update.ZipName}.");

            onProgress?.Invoke(0.92, "Extracting verified release...");
            string extractDir = Path.Combine(stagingDir, "pkg");
            Directory.CreateDirectory(extractDir);
            string extractRootFull = Path.GetFullPath(extractDir);
            if (!extractRootFull.EndsWith(Path.DirectorySeparatorChar))
                extractRootFull += Path.DirectorySeparatorChar;

            using (var archive = ZipFile.OpenRead(stagedZipPath))
            {
                foreach (var entry in archive.Entries)
                {
                    string rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    if (string.IsNullOrEmpty(rel)) continue;
                    string destPath = Path.GetFullPath(Path.Combine(extractRootFull, rel));
                    if (!destPath.StartsWith(extractRootFull, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"Blocked unsafe archive entry: {entry.FullName}");

                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                    {
                        Directory.CreateDirectory(destPath);
                        continue;
                    }
                    string? parent = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    entry.ExtractToFile(destPath, overwrite: true);
                }
            }

            onProgress?.Invoke(0.96, "Validating extracted binaries...");
            foreach (string required in RequiredPayloadFiles)
            {
                string payloadPath = Path.Combine(extractDir, required.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(payloadPath))
                    throw new FileNotFoundException($"Update package is missing {required}.", payloadPath);
                string fileHash = ComputeFileSha256(payloadPath);
                if (!string.Equals(fileHash, expectedHashes[required], StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Checksum mismatch for extracted {required}.");
            }

            string installerPath = Path.Combine(extractDir, "Install-Melvor2Mod.ps1");
            if (!File.Exists(installerPath))
                throw new FileNotFoundException("Update package is missing Install-Melvor2Mod.ps1.", installerPath);

            onProgress?.Invoke(1.0, "Ready to install update.");
            return new StagedModUpdate(update, stagingDir, extractDir, installerPath);
        }

        internal static void CleanupStagedUpdates(string? modDir)
        {
            if (string.IsNullOrWhiteSpace(modDir)) return;
            try
            {
                string stagingRoot = Path.Combine(modDir, ".update-staging");
                if (!Directory.Exists(stagingRoot)) return;
                Directory.Delete(stagingRoot, recursive: true);
            }
            catch
            {
                // Ignore if a helper script just finished or files are briefly locked.
            }
        }

        internal static void LaunchSelfInstallerAndExit(StagedModUpdate staged, Game? game, string modDir)
        {
            string? processPath = Environment.ProcessPath;
            string? gameDir = !string.IsNullOrWhiteSpace(processPath)
                ? Path.GetDirectoryName(processPath)
                : (string.Equals(Path.GetFileName(modDir), "Melvor2Mods", StringComparison.OrdinalIgnoreCase)
                    ? Path.GetDirectoryName(modDir)
                    : null);
            if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
                throw new DirectoryNotFoundException("Could not determine the Melvor Idle 2 installation folder.");

            if (LaunchInstallerOverrideForTest != null)
            {
                LaunchInstallerOverrideForTest(staged, gameDir, Environment.ProcessId, processPath, Environment.GetEnvironmentVariable("SteamAppId"));
                RequestExitOverrideForTest?.Invoke();
                return;
            }

            // Persist mod settings and take a synchronous local save + backup before exiting.
            AutomationConfigStore.Save();
            ModController.SaveConfig();
            SaveBackup.BackupOnCloseSync(game, "mod-self-update", flushLiveGameSave: true);

            string? steamAppId = Environment.GetEnvironmentVariable("SteamAppId");
            if (!IsDigitsOnly(steamAppId)) steamAppId = null;

            string shellExe = FindPowerShellExecutable();
            var psi = new ProcessStartInfo(shellExe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = staged.ExtractDir
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(staged.InstallerScriptPath);
            psi.ArgumentList.Add("-GameDirectory");
            psi.ArgumentList.Add(gameDir);
            psi.ArgumentList.Add("-WaitForPid");
            psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            psi.ArgumentList.Add("-AllowUnknownInstalled");
            psi.ArgumentList.Add("-AllowNewGameBuild");
            if (!string.IsNullOrEmpty(processPath))
            {
                psi.ArgumentList.Add("-RelaunchExe");
                psi.ArgumentList.Add(processPath);
            }
            if (!string.IsNullOrEmpty(steamAppId))
            {
                psi.ArgumentList.Add("-RelaunchSteamAppId");
                psi.ArgumentList.Add(steamAppId);
            }

            var proc = Process.Start(psi);
            if (proc == null)
                throw new InvalidOperationException("Failed to start the update installer process.");

            Melvor2MultiSkill.ModLogger.Info($"Self-update v{staged.Info.Version} staged cleanly; exiting to complete install and restart.");
            if (RequestExitOverrideForTest != null)
            {
                RequestExitOverrideForTest();
                return;
            }

            var tree = Godot.Engine.GetMainLoop() as Godot.SceneTree;
            tree?.Quit();
        }

        private static string FindPowerShellExecutable()
        {
            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                foreach (string dir in pathEnv.Split(Path.PathSeparator))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    try
                    {
                        string pwsh = Path.Combine(dir.Trim(), "pwsh.exe");
                        if (File.Exists(pwsh)) return pwsh;
                    }
                    catch { }
                }
            }
            string sysWinPs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            return File.Exists(sysWinPs) ? sysWinPs : "powershell.exe";
        }

        private static bool IsDigitsOnly(string? value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            foreach (char ch in value)
                if (ch < '0' || ch > '9') return false;
            return true;
        }

        private static string ComputeFileSha256(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        private static async Task<string> GetStringTrustedAsync(string url, CancellationToken ct)
        {
            byte[] bytes = await DownloadBytesTrustedAsync(url, null, ct).ConfigureAwait(false);
            return Encoding.UTF8.GetString(bytes);
        }

        private static async Task<byte[]> DownloadBytesTrustedAsync(string url, Action<double>? onFraction, CancellationToken ct)
        {
            using var response = await SendFollowTrustedRedirectsAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long? total = response.Content.Headers.ContentLength;
            await using var src = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var ms = new MemoryStream();
            byte[] buffer = new byte[32768];
            long readTotal = 0;
            while (true)
            {
                int read = await src.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
                if (read <= 0) break;
                ms.Write(buffer, 0, read);
                readTotal += read;
                if (onFraction != null && total > 0)
                    onFraction(Math.Clamp((double)readTotal / total.Value, 0, 1));
            }
            return ms.ToArray();
        }

        private static async Task DownloadFileTrustedAsync(string url, string destPath, long expectedSizeHint, Action<double>? onFraction, CancellationToken ct)
        {
            using var response = await SendFollowTrustedRedirectsAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? (expectedSizeHint > 0 ? expectedSizeHint : 0);
            await using var src = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 32768, useAsync: true);
            byte[] buffer = new byte[32768];
            long readTotal = 0;
            while (true)
            {
                int read = await src.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
                if (read <= 0) break;
                await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                readTotal += read;
                if (onFraction != null && total > 0)
                    onFraction(Math.Clamp((double)readTotal / total, 0, 1));
            }
        }

        private static async Task<HttpResponseMessage> SendFollowTrustedRedirectsAsync(string url, HttpCompletionOption completion, CancellationToken ct)
        {
            string currentUrl = url;
            for (int hop = 0; hop < 6; hop++)
            {
                if (!IsTrustedGitHubUrl(currentUrl))
                    throw new InvalidOperationException($"Blocked untrusted update URL: {currentUrl}");
                using var req = new HttpRequestMessage(HttpMethod.Get, currentUrl);
                var resp = await Client.SendAsync(req, completion, ct).ConfigureAwait(false);
                int status = (int)resp.StatusCode;
                if (status is 301 or 302 or 303 or 307 or 308)
                {
                    var location = resp.Headers.Location;
                    resp.Dispose();
                    if (location == null)
                        throw new HttpRequestException($"Redirect missing Location header from {currentUrl}");
                    currentUrl = location.IsAbsoluteUri
                        ? location.AbsoluteUri
                        : new Uri(new Uri(currentUrl), location).AbsoluteUri;
                    continue;
                }
                return resp;
            }
            throw new HttpRequestException("Too many redirects while contacting GitHub.");
        }
    }
}
