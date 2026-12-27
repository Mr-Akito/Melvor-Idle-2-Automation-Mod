param(
    [string]$ProjectRoot = '.',
    [string]$GameDirectory = ''
)
. (Join-Path $PSScriptRoot 'SourceText.ps1')

$ErrorActionPreference = 'Stop'
$GameDirectory = & (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
$project = (Resolve-Path -LiteralPath $ProjectRoot).Path
$data = Join-Path $GameDirectory 'data_GamesByMalcs.Melvor2_windows_x86_64'
$caseDir = Join-Path ([IO.Path]::GetTempPath()) ('MelvorUpdaterTest-' + [guid]::NewGuid().ToString('N'))
New-Item -Path $caseDir -ItemType Directory | Out-Null

$candidate = Join-Path $caseDir 'Melvor2MultiSkillMod.dll'
Copy-Item -LiteralPath (Join-Path (Join-Path $project 'build') 'Melvor2MultiSkillMod.dll') -Destination $candidate

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.Loader;
public static class UpdaterTestResolver
{
    public static void ResolveFrom(string folder)
    {
        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            string path = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(path) ? ctx.LoadFromAssemblyPath(path) : null;
        };
    }
}
'@
[UpdaterTestResolver]::ResolveFrom($data)
[void][Reflection.Assembly]::LoadFrom((Join-Path $data 'GamesByMalcs.Melvor2.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $project 'deps\0Harmony.dll'))
$mod = [Reflection.Assembly]::LoadFrom($candidate)
$flags = [Reflection.BindingFlags]'Static,Instance,Public,NonPublic'

$count = 0
function Check([bool]$condition, [string]$message) {
    if (-not $condition) { throw "FAIL $message" }
    $script:count += 1
    Write-Output "PASS $message"
}

function New-TestZipBytes([hashtable]$Entries) {
    $ms = [IO.MemoryStream]::new()
    try {
        $zip = [IO.Compression.ZipArchive]::new($ms, [IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            foreach ($kv in $Entries.GetEnumerator()) {
                $entry = $zip.CreateEntry($kv.Key)
                $s = $entry.Open()
                try {
                    [byte[]]$bytes = $kv.Value
                    $s.Write($bytes, 0, $bytes.Length)
                } finally { $s.Dispose() }
            }
        } finally { $zip.Dispose() }
        return $ms.ToArray()
    } finally { $ms.Dispose() }
}

function Get-BytesSha256([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToUpperInvariant()
    } finally { $sha.Dispose() }
}

try {
    $updater = $mod.GetType('Melvor2MultiSkillMod.Automation.ModUpdater', $true)
    $modConfigType = $mod.GetType('Melvor2MultiSkill.ModConfig', $true)

    Check (-not [bool]$updater.GetProperty('EnableBackgroundAutoCheck', $flags).GetValue($null)) 'background auto-check stays off unless live ModController enables it'

    $defaultModConfig = [Activator]::CreateInstance($modConfigType)
    Check ([bool]$modConfigType.GetProperty('AutoCheckUpdates').GetValue($defaultModConfig)) 'ModConfig.AutoCheckUpdates defaults to true globally'
    Check ($modConfigType.GetProperty('SkippedUpdateVersion').GetValue($defaultModConfig) -eq '') 'ModConfig.SkippedUpdateVersion defaults to empty'

    $isTrusted = $updater.GetMethod('IsTrustedGitHubUrl', $flags)
    Check ([bool]$isTrusted.Invoke($null, @('https://api.github.com/repos/Mr-Akito/Melvor-Idle-2-Automation-Mod/releases/latest'))) 'accepts trusted GitHub API HTTPS URL'
    Check ([bool]$isTrusted.Invoke($null, @('https://objects.githubusercontent.com/some/asset.zip'))) 'accepts trusted GitHub CDN HTTPS URL'
    Check (-not [bool]$isTrusted.Invoke($null, @('http://github.com/Mr-Akito/Melvor-Idle-2-Automation-Mod/releases/download/v1.0.1/a.zip'))) 'blocks non-HTTPS GitHub URL'
    Check (-not [bool]$isTrusted.Invoke($null, @('https://evil.example.com/payload.zip'))) 'blocks untrusted host URL'

    $isNewer = $updater.GetMethod('IsNewerVersion', $flags)
    Check ([bool]$isNewer.Invoke($null, @('v1.0.1', '1.0.0'))) 'detects newer patch release v1.0.1 > 1.0.0'
    Check ([bool]$isNewer.Invoke($null, @('v2.1.0', '2.0.9'))) 'detects newer minor release v2.1.0 > 2.0.9'
    Check (-not [bool]$isNewer.Invoke($null, @('v1.0.0', '1.0.0'))) 'does not flag identical version as newer'
    Check (-not [bool]$isNewer.Invoke($null, @('v0.9.9', '1.0.0'))) 'does not downgrade older release'
    Check (-not [bool]$isNewer.Invoke($null, @('v1.0.1-beta.1', '1.0.0'))) 'skips prerelease tag suffixes for auto-updates'

    $parse = $updater.GetMethod('ParseReleaseJson', $flags)
    $validJson = @'
{
  "tag_name": "v1.0.1",
  "name": "Melvor Idle 2 Automation Mod v1.0.1",
  "draft": false,
  "prerelease": false,
  "html_url": "https://github.com/Mr-Akito/Melvor-Idle-2-Automation-Mod/releases/tag/v1.0.1",
  "body": "# Melvor Idle 2 Automation Mod v1.0.1\n\n[![Buy Me a Coffee](https://img.shields.io/badge/x)](https://buymeacoffee.com/mr.akito)\n\n## Highlights\n- **GitHub Auto-Updater:** Checks releases cleanly.\n- Improved Combat prayer stability.\n\n## Installation (Windows x64)\n1. Extract zip",
  "assets": [
    { "name": "Melvor2-MultiSkillMod-v1.0.1-win64.zip", "size": 12345, "browser_download_url": "https://github.com/Mr-Akito/Melvor-Idle-2-Automation-Mod/releases/download/v1.0.1/Melvor2-MultiSkillMod-v1.0.1-win64.zip" },
    { "name": "SHA256SUMS.txt", "size": 400, "browser_download_url": "https://github.com/Mr-Akito/Melvor-Idle-2-Automation-Mod/releases/download/v1.0.1/SHA256SUMS.txt" }
  ]
}
'@
    $parsed = $parse.Invoke($null, @($validJson, '1.0.0'))
    Check ($null -ne $parsed -and $parsed.Version -eq '1.0.1' -and $parsed.ZipName -eq 'Melvor2-MultiSkillMod-v1.0.1-win64.zip' -and $parsed.NotesSummary.Contains('GitHub Auto-Updater') -and -not $parsed.NotesSummary.Contains('Extract zip') -and -not $parsed.NotesSummary.Contains('img.shields.io')) 'ParseReleaseJson extracts verified release metadata and cleans release notes'

    $draftJson = $validJson.Replace('"draft": false', '"draft": true')
    Check ($null -eq $parse.Invoke($null, @($draftJson, '1.0.0'))) 'ignores GitHub draft releases'

    $untrustedAssetJson = $validJson.Replace('https://github.com/Mr-Akito/Melvor-Idle-2-Automation-Mod/releases/download/v1.0.1/SHA256SUMS.txt', 'https://attacker.example/SHA256SUMS.txt')
    Check ($null -eq $parse.Invoke($null, @($untrustedAssetJson, '1.0.0'))) 'ignores releases with untrusted asset URLs'

    # Test real ZIP staging + SHA-256 verification + ZipSlip rejection + CleanupStagedUpdates
    $avrtBytes = [Text.Encoding]::UTF8.GetBytes('avrt-payload')
    $dllBytes = [Text.Encoding]::UTF8.GetBytes('mod-dll-payload')
    $harmBytes = [Text.Encoding]::UTF8.GetBytes('harmony-payload')
    $rtBytes = [Text.Encoding]::UTF8.GetBytes('{"runtimeOptions":{}}')
    $instBytes = [Text.Encoding]::UTF8.GetBytes('param() Write-Output "stub"')

    $zipBytes = New-TestZipBytes @{
        'avrt.dll' = $avrtBytes
        'Melvor2Mods/Melvor2MultiSkillMod.dll' = $dllBytes
        'Melvor2Mods/0Harmony.dll' = $harmBytes
        'Melvor2Mods/Melvor2MultiSkillMod.runtimeconfig.json' = $rtBytes
        'Install-Melvor2Mod.ps1' = $instBytes
    }
    $zipHash = Get-BytesSha256 $zipBytes
    $sumsText = @(
        "$zipHash  Melvor2-MultiSkillMod-v1.0.1-win64.zip",
        "$(Get-BytesSha256 $dllBytes)  Melvor2Mods/Melvor2MultiSkillMod.dll",
        "$(Get-BytesSha256 $avrtBytes)  avrt.dll",
        "$(Get-BytesSha256 $harmBytes)  Melvor2Mods/0Harmony.dll",
        "$(Get-BytesSha256 $rtBytes)  Melvor2Mods/Melvor2MultiSkillMod.runtimeconfig.json"
    ) -join "`n"
    $sumsBytes = [Text.Encoding]::UTF8.GetBytes($sumsText)

    $downloadOverrideProp = $updater.GetProperty('DownloadBytesOverrideForTest', $flags)
    $dlMethod = $updater.GetMethod('DownloadAndVerifyAsync', $flags)
    $cleanupMethod = $updater.GetMethod('CleanupStagedUpdates', $flags)

    $stageModDir = [string](Join-Path $caseDir 'ModDirTest')
    [void][IO.Directory]::CreateDirectory($stageModDir)
    $parsedObj = if ($parsed -is [psobject]) { $parsed.PSObject.BaseObject } else { $parsed }

    try {
        $mockDownload = [Func[string, Threading.CancellationToken, Threading.Tasks.Task[byte[]]]]{
            param($url, $ct)
            if ($url.EndsWith('SHA256SUMS.txt')) { return [Threading.Tasks.Task]::FromResult[byte[]]($sumsBytes) }
            return [Threading.Tasks.Task]::FromResult[byte[]]($zipBytes)
        }
        $downloadOverrideProp.SetValue($null, $mockDownload)
        [object[]]$dlArgs = @($parsedObj, $stageModDir.ToString(), $null, [Threading.CancellationToken]::None)
        $staged = $dlMethod.Invoke($null, $dlArgs).GetAwaiter().GetResult()
        Check ($null -ne $staged -and (Test-Path -LiteralPath $staged.InstallerScriptPath)) 'DownloadAndVerifyAsync stages verified release files cleanly'

        # Verify tampered zip is rejected before extraction
        $tamperedZip = [byte[]]$zipBytes.Clone()
        $tamperedZip[0] = $tamperedZip[0] -bxor 0xFF
        $downloadOverrideProp.SetValue($null, [Func[string, Threading.CancellationToken, Threading.Tasks.Task[byte[]]]]{
            param($url, $ct)
            if ($url.EndsWith('SHA256SUMS.txt')) { return [Threading.Tasks.Task]::FromResult[byte[]]($sumsBytes) }
            return [Threading.Tasks.Task]::FromResult[byte[]]($tamperedZip)
        })
        $rejectedTamper = $false
        try { [void]$dlMethod.Invoke($null, $dlArgs).GetAwaiter().GetResult() }
        catch { $rejectedTamper = $true }
        Check $rejectedTamper 'rejects zip failing SHA-256 verification before extracting'

        # Verify ZipSlip entry traversal is rejected
        $slipZip = New-TestZipBytes @{
            '../../escape.txt' = [Text.Encoding]::UTF8.GetBytes('bad')
            'avrt.dll' = $avrtBytes
            'Melvor2Mods/Melvor2MultiSkillMod.dll' = $dllBytes
            'Melvor2Mods/0Harmony.dll' = $harmBytes
            'Melvor2Mods/Melvor2MultiSkillMod.runtimeconfig.json' = $rtBytes
            'Install-Melvor2Mod.ps1' = $instBytes
        }
        $slipSums = [Text.Encoding]::UTF8.GetBytes($sumsText.Replace($zipHash, (Get-BytesSha256 $slipZip)))
        $downloadOverrideProp.SetValue($null, [Func[string, Threading.CancellationToken, Threading.Tasks.Task[byte[]]]]{
            param($url, $ct)
            if ($url.EndsWith('SHA256SUMS.txt')) { return [Threading.Tasks.Task]::FromResult[byte[]]($slipSums) }
            return [Threading.Tasks.Task]::FromResult[byte[]]($slipZip)
        })
        $rejectedSlip = $false
        try { [void]$dlMethod.Invoke($null, $dlArgs).GetAwaiter().GetResult() }
        catch { $rejectedSlip = $true }
        Check ($rejectedSlip -and -not (Test-Path -LiteralPath (Join-Path $caseDir 'escape.txt'))) 'blocks path traversal entries inside release zip'

        $cleanupMethod.Invoke($null, @($stageModDir))
        Check (-not (Test-Path -LiteralPath (Join-Path $stageModDir '.update-staging'))) 'CleanupStagedUpdates removes .update-staging cleanly'
    } finally {
        $downloadOverrideProp.SetValue($null, $null)
    }

    # Test real Install-Melvor2Mod.ps1 -WaitForPid self-upgrade against an isolated game copy
    $isoGame = Join-Path $caseDir 'IsoGame'
    $isoMods = Join-Path $isoGame 'Melvor2Mods'
    $isoData = Join-Path $isoGame 'data_GamesByMalcs.Melvor2_windows_x86_64'
    $isoStage = Join-Path $caseDir 'IsoStage'
    New-Item -Path $isoMods, $isoData, (Join-Path $isoStage 'Melvor2Mods') -ItemType Directory | Out-Null
    Copy-Item -LiteralPath (Join-Path $GameDirectory 'Melvor2.exe') -Destination $isoGame -Force
    Copy-Item -LiteralPath (Join-Path $data 'GamesByMalcs.Melvor2.dll') -Destination $isoData -Force
    [IO.File]::WriteAllText((Join-Path $isoMods 'Melvor2MultiSkillMod.dll'), 'OLD_VERSION_BYTES')

    Copy-Item -LiteralPath (Join-Path $project 'build\avrt.dll') -Destination $isoStage -Force
    Copy-Item -LiteralPath (Join-Path $project 'build\Melvor2MultiSkillMod.dll') -Destination (Join-Path $isoStage 'Melvor2Mods') -Force
    Copy-Item -LiteralPath (Join-Path $project 'deps\0Harmony.dll') -Destination (Join-Path $isoStage 'Melvor2Mods') -Force
    Copy-Item -LiteralPath (Join-Path $project 'loader\Melvor2MultiSkillMod.runtimeconfig.json') -Destination (Join-Path $isoStage 'Melvor2Mods') -Force
    $instRaw = [IO.File]::ReadAllText((Join-Path $project 'Install-Melvor2Mod.ps1'))
    $instStaged = $instRaw.Replace('__VERSION__', '1.0.1').
        Replace('__NEW_HASH__', (Get-FileHash (Join-Path $isoStage 'Melvor2Mods\Melvor2MultiSkillMod.dll')).Hash).
        Replace('__AVRT_HASH__', (Get-FileHash (Join-Path $isoStage 'avrt.dll')).Hash).
        Replace('__HARMONY_HASH__', (Get-FileHash (Join-Path $isoStage 'Melvor2Mods\0Harmony.dll')).Hash).
        Replace('__RUNTIME_HASH__', (Get-FileHash (Join-Path $isoStage 'Melvor2Mods\Melvor2MultiSkillMod.runtimeconfig.json')).Hash)
    [IO.File]::WriteAllText((Join-Path $isoStage 'Install-Melvor2Mod.ps1'), $instStaged, [Text.UTF8Encoding]::new($false))

    $waitProc = Start-Process -FilePath 'pwsh' -ArgumentList '-NoProfile','-Command','Start-Sleep -Milliseconds 1200' -PassThru -WindowStyle Hidden
    $upgOut = & pwsh -NoProfile -File (Join-Path $isoStage 'Install-Melvor2Mod.ps1') -GameDirectory $isoGame -WaitForPid $waitProc.Id -AllowUnknownInstalled -AllowNewGameBuild 2>&1
    Check ($LASTEXITCODE -eq 0 -and $waitProc.HasExited) 'Install-Melvor2Mod.ps1 -WaitForPid waits for running process exit before replacing files'
    Check ((Get-FileHash (Join-Path $isoMods 'Melvor2MultiSkillMod.dll')).Hash -eq (Get-FileHash (Join-Path $isoStage 'Melvor2Mods\Melvor2MultiSkillMod.dll')).Hash) 'self-update installer swaps updated mod DLL cleanly with exact SHA-256'
    Check (@(Get-ChildItem -LiteralPath (Join-Path $isoMods 'Backups') -Filter '*.bak').Count -ge 1) 'self-update backs up prior mod DLL into Melvor2Mods\Backups'

    "TOTAL $count/$count passed"
}
finally {
    if (Test-Path -LiteralPath $caseDir) {
        Remove-Item -LiteralPath $caseDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
