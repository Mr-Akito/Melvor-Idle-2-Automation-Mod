[CmdletBinding()]
param(
    [string]$GameDirectory = '',
    [string]$OutDirectory = '',
    [switch]$SkipBuild
)

# Builds a self-contained GitHub release package (no unsigned .exe installer, no proprietary fonts).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$build = Join-Path $root 'build'

if (-not $SkipBuild) {
    $resolvedGame = & (Join-Path $PSScriptRoot 'Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
    & (Join-Path $PSScriptRoot 'Build-Loader.ps1') -OutputDirectory $build
    & (Join-Path $root 'Build-Managed.ps1') -GameDirectory $resolvedGame
    & (Join-Path $PSScriptRoot 'Test-Compatibility.ps1') -GameDirectory $resolvedGame -ModDll (Join-Path $build 'Melvor2MultiSkillMod.dll')
}

$modSrc = Join-Path $build 'Melvor2MultiSkillMod.dll'
$avrtSrc = Join-Path $build 'avrt.dll'
$harmonySrc = Join-Path $root 'deps\0Harmony.dll'
$runtimeSrc = Join-Path $root 'loader\Melvor2MultiSkillMod.runtimeconfig.json'
foreach ($req in @($modSrc, $avrtSrc, $harmonySrc, $runtimeSrc)) {
    if (-not (Test-Path -LiteralPath $req -PathType Leaf)) { throw "Missing release input: $req" }
}

$verMatch = [regex]::Match((Get-Content -LiteralPath (Join-Path $root 'src\ModVersion.cs') -Raw), 'Number\s*=\s*"([^"]+)"')
if (-not $verMatch.Success) { throw 'Could not read ModVersion.Number from src\ModVersion.cs.' }
$version = $verMatch.Groups[1].Value

if ([string]::IsNullOrWhiteSpace($OutDirectory)) {
    $OutDirectory = Join-Path $build ("Melvor2-MultiSkillMod-v$version-win64")
}
$stage = [IO.Path]::GetFullPath($OutDirectory)
$zip = "$stage.zip"
$modsOut = Join-Path $stage 'Melvor2Mods'

if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
New-Item -ItemType Directory -Path $modsOut -Force | Out-Null

# Copy payload files (works via Install-Mod.cmd OR manual extraction to Melvor Idle 2 directory)
Copy-Item -LiteralPath $avrtSrc -Destination (Join-Path $stage 'avrt.dll')
Copy-Item -LiteralPath $modSrc -Destination (Join-Path $modsOut 'Melvor2MultiSkillMod.dll')
Copy-Item -LiteralPath $harmonySrc -Destination (Join-Path $modsOut '0Harmony.dll')
Copy-Item -LiteralPath $runtimeSrc -Destination (Join-Path $modsOut 'Melvor2MultiSkillMod.runtimeconfig.json')
Copy-Item -LiteralPath (Join-Path $root 'Install-Mod.cmd') -Destination $stage

foreach ($doc in @('README.md', 'RELEASE_NOTES.md', 'LICENSE', 'THIRD-PARTY-NOTICES.txt')) {
    $p = Join-Path $root $doc
    if (Test-Path -LiteralPath $p -PathType Leaf) { Copy-Item -LiteralPath $p -Destination $stage }
}

$modHash = (Get-FileHash -LiteralPath $modSrc -Algorithm SHA256).Hash
$avrtHash = (Get-FileHash -LiteralPath $avrtSrc -Algorithm SHA256).Hash
$harmonyHash = (Get-FileHash -LiteralPath $harmonySrc -Algorithm SHA256).Hash
$runtimeHash = (Get-FileHash -LiteralPath $runtimeSrc -Algorithm SHA256).Hash

$installer = (Get-Content -LiteralPath (Join-Path $root 'Install-Melvor2Mod.ps1') -Raw).
    Replace('__VERSION__', $version).
    Replace('__NEW_HASH__', $modHash).
    Replace('__AVRT_HASH__', $avrtHash).
    Replace('__HARMONY_HASH__', $harmonyHash).
    Replace('__RUNTIME_HASH__', $runtimeHash)
[IO.File]::WriteAllText((Join-Path $stage 'Install-Melvor2Mod.ps1'), $installer, [Text.UTF8Encoding]::new($false))

# Sanity guard: never allow proprietary fonts in release staging
if (Get-ChildItem -LiteralPath $stage -Recurse -Filter 'handwritten*' -ErrorAction SilentlyContinue) {
    throw 'Release staging contains forbidden custom font file.'
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)

$zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
$sumsPath = Join-Path (Split-Path -Parent $zip) 'SHA256SUMS.txt'
$sumsContent = @(
    "$zipHash  $(Split-Path -Leaf $zip)",
    "$modHash  Melvor2Mods/Melvor2MultiSkillMod.dll",
    "$avrtHash  avrt.dll",
    "$harmonyHash  Melvor2Mods/0Harmony.dll",
    "$runtimeHash  Melvor2Mods/Melvor2MultiSkillMod.runtimeconfig.json"
) -join "`r`n"
[IO.File]::WriteAllText($sumsPath, $sumsContent + "`r`n", [Text.UTF8Encoding]::new($false))

Write-Output "Packaged: $zip ($((Get-Item $zip).Length) bytes, SHA-256 $zipHash)"
Write-Output "Checksums: $sumsPath"
