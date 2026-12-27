[CmdletBinding()]
param(
    [string]$GameDirectory = '',
    [string]$Baseline = '',
    [string]$OutputDirectory = '',
    [switch]$CaptureBaseline
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Core') { throw 'Run this with PowerShell 7 (pwsh).' }
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$GameDirectory = & (Join-Path $repoRoot 'tools\Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
if (!$OutputDirectory) { $OutputDirectory = Join-Path (Split-Path $PSScriptRoot) 'builds' }
if (!$Baseline -and !$CaptureBaseline) {
    $savedReference = Join-Path (Split-Path $PSScriptRoot) 'builds\BASELINE.txt'
    $baselineName = (Get-Content -LiteralPath $savedReference -Raw).Trim()
    if ($baselineName -notmatch '^steam-[a-zA-Z0-9-]+\.json\.gz$') { throw 'Invalid baseline filename.' }
    $Baseline = Join-Path (Split-Path $savedReference) $baselineName
}
if ($Baseline -and !(Test-Path -LiteralPath $Baseline -PathType Leaf)) { throw "No baseline snapshot found at $Baseline" }

$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$gameData = @(Get-ChildItem -LiteralPath $game -Directory -Filter 'data_GamesByMalcs.Melvor2_windows*' |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'GamesByMalcs.Melvor2.dll') })
if ($gameData.Count -ne 1) { throw 'Expected one managed game directory.' }
$python = Get-Command python -CommandType Application | Select-Object -First 1
$nativeApi = [IO.Path]::GetTempFileName()
try {
    if (!('MelvorGameMetadata' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'GameApi.cs') }
    $managed = Join-Path $gameData[0].FullName 'GamesByMalcs.Melvor2.dll'
    $apiAssemblyHash = (Get-FileHash -LiteralPath $managed -Algorithm SHA256).Hash
    [MelvorGameMetadata]::Write($managed, $nativeApi)
    $scan = @((Join-Path $PSScriptRoot 'melvor_build.py'), '--game', $game, '--api-json', $nativeApi, '--api-hash', $apiAssemblyHash,
        '--output', [IO.Path]::GetFullPath($OutputDirectory))
    if (!$CaptureBaseline) { $scan += @('--baseline', $Baseline) }
    & $python.Source @scan
    if ($LASTEXITCODE -ne 0) { throw "Build capture failed with exit code $LASTEXITCODE." }
}
finally {
    Remove-Item -LiteralPath $nativeApi
}
