[CmdletBinding()]
param(
    [string]$GameDirectory = '',
    [switch]$VerifyOnly,
    [switch]$Uninstall,
    # Install on a game build this release was not verified on. The mod turns off any feature whose game hook is missing.
    [switch]$AllowNewGameBuild,
    # Replace an installed DLL that is not one of the known releases (it is still backed up first).
    [switch]$AllowUnknownInstalled,
    # Wait for the running game process to exit before replacing locked mod files.
    [int]$WaitForPid = 0,
    # Optional relaunch target after self-update completes.
    [string]$RelaunchExe = '',
    [string]$RelaunchSteamAppId = ''
)

# Unified installer, updater, verifier, and uninstaller for Melvor Idle 2 Automation Mod.
# Compatible with Windows PowerShell 5.1 and PowerShell 7+.
$ErrorActionPreference = 'Stop'

$version = '__VERSION__'
$expectedModHash = '__NEW_HASH__'
$expectedAvrtHash = '__AVRT_HASH__'
$expectedHarmonyHash = '__HARMONY_HASH__'
$expectedRuntimeHash = '__RUNTIME_HASH__'

$knownReleases = [ordered]@{
    # Add SHA-256 -> version mappings here for future releases so upgrades recognize previous public builds automatically.
}
$verifiedExe = '067E46AAA00F85EE08BD354896548DB189501E7AB9F3D22F6524EC0B1C3A4CAD'
$verifiedGame = 'DE76D7E447CA080229CAEB2C31643B0693E57104BAD68782E332354BC58080F8'

$modName = 'Melvor2MultiSkillMod.dll'
$avrtName = 'avrt.dll'
$harmonyName = '0Harmony.dll'
$runtimeName = 'Melvor2MultiSkillMod.runtimeconfig.json'

function Test-Melvor2Dir([string]$Dir) {
    if ([string]::IsNullOrWhiteSpace($Dir) -or -not (Test-Path -LiteralPath $Dir -PathType Container)) { return $false }
    $exe = Join-Path $Dir 'Melvor2.exe'
    $data = Join-Path (Join-Path $Dir 'data_GamesByMalcs.Melvor2_windows_x86_64') 'GamesByMalcs.Melvor2.dll'
    return (Test-Path -LiteralPath $exe -PathType Leaf) -and (Test-Path -LiteralPath $data -PathType Leaf)
}

function Find-GameDir([string]$Explicit) {
    if (-not [string]::IsNullOrWhiteSpace($Explicit)) {
        if (Test-Melvor2Dir $Explicit) { return (Resolve-Path -LiteralPath $Explicit).Path }
        throw "Melvor Idle 2 was not found at '$Explicit'. Pass -GameDirectory '<path to Melvor Idle 2>'."
    }
    if (-not [string]::IsNullOrWhiteSpace($env:MELVOR2_GAME_DIR) -and (Test-Melvor2Dir $env:MELVOR2_GAME_DIR)) {
        return (Resolve-Path -LiteralPath $env:MELVOR2_GAME_DIR).Path
    }
    $libs = New-Object 'System.Collections.Generic.List[string]'
    foreach ($reg in @(
        @{ Path = 'HKCU:\Software\Valve\Steam'; Name = 'SteamPath' },
        @{ Path = 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam'; Name = 'InstallPath' },
        @{ Path = 'HKLM:\SOFTWARE\Valve\Steam'; Name = 'InstallPath' }
    )) {
        try {
            if (Test-Path -LiteralPath $reg.Path) {
                $val = (Get-ItemProperty -LiteralPath $reg.Path -Name $reg.Name -ErrorAction SilentlyContinue).($reg.Name)
                if (-not [string]::IsNullOrWhiteSpace($val)) {
                    $root = $val.Replace('/', '\')
                    $libs.Add($root)
                    $vdf = Join-Path (Join-Path $root 'steamapps') 'libraryfolders.vdf'
                    if (Test-Path -LiteralPath $vdf -PathType Leaf) {
                        $txt = Get-Content -LiteralPath $vdf -Raw -ErrorAction SilentlyContinue
                        foreach ($m in [regex]::Matches($txt, '"path"\s+"([^"]+)"')) {
                            $libs.Add($m.Groups[1].Value.Replace('\\', '\'))
                        }
                    }
                }
            }
        } catch { }
    }
    if (${env:ProgramFiles(x86)}) { $libs.Add((Join-Path ${env:ProgramFiles(x86)} 'Steam')) }
    if ($env:ProgramFiles) { $libs.Add((Join-Path $env:ProgramFiles 'Steam')) }
    foreach ($d in [System.IO.DriveInfo]::GetDrives()) {
        try {
            if ($d.IsReady -and $d.DriveType -eq [System.IO.DriveType]::Fixed) {
                $libs.Add((Join-Path $d.RootDirectory.FullName 'SteamLibrary'))
            }
        } catch { }
    }
    foreach ($lib in $libs) {
        if ([string]::IsNullOrWhiteSpace($lib)) { continue }
        $cand = Join-Path (Join-Path (Join-Path $lib 'steamapps') 'common') 'Melvor Idle 2'
        if (Test-Melvor2Dir $cand) { return (Resolve-Path -LiteralPath $cand).Path }
    }
    throw 'Could not find your Steam Melvor Idle 2 folder automatically. Pass -GameDirectory "<path to Melvor Idle 2>".'
}

function Find-PackageAsset([string[]]$RelativeCandidates, [string]$Label) {
    foreach ($rel in $RelativeCandidates) {
        $p = Join-Path $PSScriptRoot $rel
        if (Test-Path -LiteralPath $p -PathType Leaf) { return (Resolve-Path -LiteralPath $p).Path }
    }
    throw "Missing required package file for $Label."
}

function Wait-ForPidExit([int]$TargetPid) {
    if ($TargetPid -le 0) { return }
    $deadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $deadline) {
        $alive = Get-Process -Id $TargetPid -ErrorAction SilentlyContinue
        if (-not $alive) { break }
        Start-Sleep -Milliseconds 250
    }
    Start-Sleep -Milliseconds 600
}

function Assert-NotRunningInFolder([string]$GamePath) {
    $norm = [IO.Path]::GetFullPath($GamePath).TrimEnd('\') + '\'
    foreach ($proc in (Get-Process -Name 'Melvor2', 'GamesByMalcs.Melvor2' -ErrorAction SilentlyContinue)) {
        $exePath = $null
        try { $exePath = $proc.MainModule.FileName } catch { }
        if ($null -eq $exePath -or $exePath.StartsWith($norm, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Close Melvor Idle 2 running from $GamePath before modifying files."
        }
    }
}

$game = Find-GameDir $GameDirectory
$exe = Join-Path $game 'Melvor2.exe'
$managed = Join-Path (Join-Path $game 'data_GamesByMalcs.Melvor2_windows_x86_64') 'GamesByMalcs.Melvor2.dll'
$mods = Join-Path $game 'Melvor2Mods'
$targetMod = Join-Path $mods $modName
$targetAvrt = Join-Path $game $avrtName
$targetHarmony = Join-Path $mods $harmonyName
$targetRuntime = Join-Path $mods $runtimeName

$sameBuild = ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -eq $verifiedExe) -and
    ((Get-FileHash -LiteralPath $managed -Algorithm SHA256).Hash -eq $verifiedGame)

$installedModHash = if (Test-Path -LiteralPath $targetMod -PathType Leaf) { (Get-FileHash -LiteralPath $targetMod -Algorithm SHA256).Hash } else { '' }
$installedAvrt = Test-Path -LiteralPath $targetAvrt -PathType Leaf
$installedHarmony = Test-Path -LiteralPath $targetHarmony -PathType Leaf
$installedRuntime = Test-Path -LiteralPath $targetRuntime -PathType Leaf

if ($Uninstall) {
    if ($VerifyOnly) {
        Write-Output "Uninstall check on ${game}: avrt.dll present=$installedAvrt, mod present=$($installedModHash -ne ''), 0Harmony=$installedHarmony, runtimeconfig=$installedRuntime."
        return
    }
    Wait-ForPidExit $WaitForPid
Assert-NotRunningInFolder $game
    $removed = New-Object 'System.Collections.Generic.List[string]'
    foreach ($f in @($targetAvrt, $targetMod, $targetRuntime, $targetHarmony)) {
        if (Test-Path -LiteralPath $f -PathType Leaf) {
            Remove-Item -LiteralPath $f -Force
            $removed.Add([IO.Path]::GetFileName($f))
        }
    }
    if ($removed.Count -eq 0) {
        Write-Output "No mod loader or mod binaries were found in $game."
    } else {
        Write-Output "Uninstalled cleanly from ${game}: removed $($removed -join ', ')."
        Write-Output "Kept player settings, logs, and save backups in $mods (delete that folder manually if you want a full wipe)."
    }
    return
}

$pkgMod = Find-PackageAsset @((Join-Path 'Melvor2Mods' $modName), (Join-Path 'build' $modName), $modName) $modName
$pkgAvrt = Find-PackageAsset @($avrtName, (Join-Path 'build' $avrtName)) $avrtName
$pkgHarmony = Find-PackageAsset @((Join-Path 'Melvor2Mods' $harmonyName), (Join-Path 'deps' $harmonyName), (Join-Path 'build' $harmonyName)) $harmonyName
$pkgRuntime = Find-PackageAsset @((Join-Path 'Melvor2Mods' $runtimeName), (Join-Path 'loader' $runtimeName), (Join-Path 'build' $runtimeName)) $runtimeName

$actualModHash = (Get-FileHash -LiteralPath $pkgMod -Algorithm SHA256).Hash
$actualAvrtHash = (Get-FileHash -LiteralPath $pkgAvrt -Algorithm SHA256).Hash
$actualHarmonyHash = (Get-FileHash -LiteralPath $pkgHarmony -Algorithm SHA256).Hash
$actualRuntimeHash = (Get-FileHash -LiteralPath $pkgRuntime -Algorithm SHA256).Hash

if (-not $expectedModHash.StartsWith('__') -and $actualModHash -ne $expectedModHash) { throw 'Release integrity check failed for Melvor2MultiSkillMod.dll.' }
if (-not $expectedAvrtHash.StartsWith('__') -and $actualAvrtHash -ne $expectedAvrtHash) { throw 'Release integrity check failed for avrt.dll.' }
if (-not $expectedHarmonyHash.StartsWith('__') -and $actualHarmonyHash -ne $expectedHarmonyHash) { throw 'Release integrity check failed for 0Harmony.dll.' }
if (-not $expectedRuntimeHash.StartsWith('__') -and $actualRuntimeHash -ne $expectedRuntimeHash) { throw 'Release integrity check failed for runtimeconfig.json.' }

if ($version.StartsWith('__')) { $version = '1.0.0-local' }
$installedName = if ($installedModHash -eq $actualModHash) { "v$version" }
    elseif ($knownReleases.Contains($installedModHash)) { $knownReleases[$installedModHash] }
    elseif ($installedModHash -eq '') { 'none' }
    else { 'unknown' }

$loaderComplete = $installedAvrt -and $installedHarmony -and $installedRuntime -and
    ((Get-FileHash -LiteralPath $targetAvrt -Algorithm SHA256).Hash -eq $actualAvrtHash) -and
    ((Get-FileHash -LiteralPath $targetHarmony -Algorithm SHA256).Hash -eq $actualHarmonyHash) -and
    ((Get-FileHash -LiteralPath $targetRuntime -Algorithm SHA256).Hash -eq $actualRuntimeHash)

if ($VerifyOnly) {
    Write-Output ("Verified at {0}: game build {1}, installed mod={2}, loader ready={3}, package=v{4}. Verification is read-only." -f `
        $game, $(if ($sameBuild) { 'matches Steam 27559172' } else { 'differs from verified build' }), $installedName, $loaderComplete, $version)
    return
}

if (-not $sameBuild) {
    if (-not $AllowNewGameBuild) {
        throw 'This Steam game build differs from the one verified for this release. Re-run with -AllowNewGameBuild to install anyway (safe mode automatically disables spending/selling if any hook is missing).'
    }
    Write-Warning 'Installing on a game build this release was not verified on.'
}

if ($installedName -eq 'unknown' -and -not $AllowUnknownInstalled) {
    throw 'The installed Melvor2MultiSkillMod.dll is not a recognized release. Re-run with -AllowUnknownInstalled to back it up and replace it.'
}

Wait-ForPidExit $WaitForPid
Assert-NotRunningInFolder $game

if (-not (Test-Path -LiteralPath $mods -PathType Container)) {
    [void](New-Item -ItemType Directory -Path $mods)
}
$archivePath = [IO.Path]::GetFullPath((Join-Path $mods 'Backups'))
if ([IO.Path]::GetDirectoryName($archivePath) -ne [IO.Path]::GetFullPath($mods)) { throw 'The backup directory must remain inside Melvor2Mods.' }
if (-not (Test-Path -LiteralPath $archivePath -PathType Container)) { [void](New-Item -ItemType Directory -Path $archivePath) }
$archive = Get-Item -LiteralPath $archivePath -Force
if (-not $archive.PSIsContainer -or ($archive.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $archive.FullName -ne $archivePath) {
    throw 'Backups must be a regular directory inside Melvor2Mods.'
}

function Install-VerifiedFile([string]$SourceFile, [string]$DestFile, [string]$ExpectedHash, [string]$BackupDir, [string]$PriorLabel) {
    $currentHash = if (Test-Path -LiteralPath $DestFile -PathType Leaf) { (Get-FileHash -LiteralPath $DestFile -Algorithm SHA256).Hash } else { '' }
    if ($currentHash -eq $ExpectedHash) { return $null }
    $parent = Split-Path -Parent $DestFile
    $leaf = [IO.Path]::GetFileName($DestFile)
    $token = [guid]::NewGuid().ToString('N')
    $staged = Join-Path $parent (".$leaf.$token.pending")
    $backup = if ($currentHash) { Join-Path $BackupDir ("$leaf.before-v$version.$PriorLabel.$token.bak") } else { $null }
    try {
        [IO.File]::Copy($SourceFile, $staged, $false)
        if (-not $currentHash) {
            [IO.File]::Move($staged, $DestFile)
        } else {
            if ((Get-FileHash -LiteralPath $DestFile -Algorithm SHA256).Hash -ne $currentHash) { throw "$leaf changed during staging." }
            [IO.File]::Replace($staged, $DestFile, $backup)
        }
    }
    finally {
        if (Test-Path -LiteralPath $staged -PathType Leaf) { Remove-Item -LiteralPath $staged -Force }
    }
    if ((Get-FileHash -LiteralPath $DestFile -Algorithm SHA256).Hash -ne $ExpectedHash -or
        ($backup -and (Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash -ne $currentHash)) {
        throw "Verification failed after writing $DestFile."
    }
    return $backup
}

$avrtBackup = Install-VerifiedFile $pkgAvrt $targetAvrt $actualAvrtHash $archivePath $installedName
$harmonyBackup = Install-VerifiedFile $pkgHarmony $targetHarmony $actualHarmonyHash $archivePath $installedName
$runtimeBackup = Install-VerifiedFile $pkgRuntime $targetRuntime $actualRuntimeHash $archivePath $installedName
$modBackup = Install-VerifiedFile $pkgMod $targetMod $actualModHash $archivePath $installedName

if ($null -eq $avrtBackup -and $null -eq $harmonyBackup -and $null -eq $runtimeBackup -and $null -eq $modBackup -and $installedName -eq "v$version") {
    Write-Output "Version $version and native loader are already up to date in $game."
} else {
    $verb = if ($installedName -eq 'none') { "Installed v$version (fresh install)" } else { "Updated to v$version (over $installedName)" }
    Write-Output "$verb in $game."
    if ($modBackup) { Write-Output "Previous mod DLL backed up to: $modBackup" }
}

# Migrate legacy root SaveBackups folder into Melvor2Mods\SaveBackups if present.
$oldBackups = Join-Path $game 'SaveBackups'
$newBackups = Join-Path $mods 'SaveBackups'
if (Test-Path -LiteralPath $oldBackups -PathType Container) {
    if (-not (Test-Path -LiteralPath $newBackups -PathType Container)) { [void](New-Item -ItemType Directory -Path $newBackups) }
    $moved = 0
    foreach ($dir in Get-ChildItem -LiteralPath $oldBackups -Directory) {
        $destination = Join-Path $newBackups $dir.Name
        if (Test-Path -LiteralPath $destination) { continue }
        Move-Item -LiteralPath $dir.FullName -Destination $destination
        $moved++
    }
    if (-not (Get-ChildItem -LiteralPath $oldBackups -Force)) {
        try { Remove-Item -LiteralPath $oldBackups } catch { }
    }
    if ($moved -gt 0) { Write-Output "Moved $moved legacy save backup(s) into $newBackups." }
}

if (-not [string]::IsNullOrWhiteSpace($RelaunchSteamAppId) -and $RelaunchSteamAppId -match '^\d+$') {
    Start-Sleep -Milliseconds 500
    Start-Process -FilePath "steam://rungameid/$RelaunchSteamAppId"
} elseif (-not [string]::IsNullOrWhiteSpace($RelaunchExe) -and (Test-Path -LiteralPath $RelaunchExe -PathType Leaf)) {
    Start-Process -FilePath $RelaunchExe -WorkingDirectory $game
}
