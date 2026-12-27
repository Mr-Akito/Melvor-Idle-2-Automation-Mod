[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build')
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$loaderDir = Join-Path $repoRoot 'loader'
$depsDir = Join-Path $repoRoot 'deps'

$gcc = Get-Command gcc.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $gcc) {
    $gcc = Get-Command gcc -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
}
if (-not $gcc) {
    throw 'gcc (MinGW-w64 x86_64) was not found on PATH. Install MinGW-w64 / WinLibs to compile loader\avrt.dll.'
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$avrtOut = Join-Path $OutputDirectory 'avrt.dll'
$args = @(
    '-shared', '-O2', '-Wall', '-Wextra', '-Werror',
    (Join-Path $loaderDir 'avrt_proxy.c'),
    (Join-Path $loaderDir 'avrt_stubs.S'),
    (Join-Path $loaderDir 'avrt.def'),
    '-o', $avrtOut,
    '-lkernel32'
)
& $gcc.Source @args
if ($LASTEXITCODE -ne 0) {
    throw "Failed to compile avrt.dll (gcc exit $LASTEXITCODE)."
}

Copy-Item -LiteralPath (Join-Path $loaderDir 'Melvor2MultiSkillMod.runtimeconfig.json') -Destination $OutputDirectory -Force
$harmony = Join-Path $depsDir '0Harmony.dll'
if (Test-Path -LiteralPath $harmony -PathType Leaf) {
    Copy-Item -LiteralPath $harmony -Destination $OutputDirectory -Force
}

$hash = (Get-FileHash -LiteralPath $avrtOut -Algorithm SHA256).Hash
Write-Output "Native proxy loader built: $avrtOut ($((Get-Item $avrtOut).Length) bytes, SHA-256 $hash)"
