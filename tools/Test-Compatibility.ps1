param(
    [string]$GameDirectory = '',
    [string]$ModDll = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build\Melvor2MultiSkillMod.dll')
)

$ErrorActionPreference = 'Stop'
$GameDirectory = & (Join-Path $PSScriptRoot 'Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
$gameData = Join-Path $GameDirectory 'data_GamesByMalcs.Melvor2_windows_x86_64'
$gameDll = Join-Path $gameData 'GamesByMalcs.Melvor2.dll'
$harmonyDll = Join-Path (Split-Path -Parent $PSScriptRoot) 'deps\0Harmony.dll'
if (-not (Test-Path -LiteralPath $harmonyDll)) {
    $harmonyDll = Join-Path (Join-Path $GameDirectory 'Melvor2Mods') '0Harmony.dll'
}

if (-not (Test-Path -LiteralPath $ModDll)) { throw "Missing mod DLL: $ModDll" }
if (-not (Test-Path -LiteralPath $gameDll)) { throw "Missing game DLL: $gameDll" }
if (-not (Test-Path -LiteralPath $harmonyDll)) { throw "Missing 0Harmony.dll: $harmonyDll" }

$onResolve = [System.ResolveEventHandler]{
    param($sender, $args)
    $name = ([System.Reflection.AssemblyName]::new($args.Name)).Name + '.dll'
    foreach ($dir in @($gameData, (Split-Path -Parent $harmonyDll), (Split-Path -Parent $ModDll))) {
        $cand = Join-Path $dir $name
        if (Test-Path -LiteralPath $cand) {
            return [System.Reflection.Assembly]::LoadFrom($cand)
        }
    }
    return $null
}

[System.AppDomain]::CurrentDomain.add_AssemblyResolve($onResolve)
try {
    $modAsm = [System.Reflection.Assembly]::LoadFrom($ModDll)
    $gameAsm = [System.Reflection.Assembly]::LoadFrom($gameDll)
    $compatType = $modAsm.GetType('Melvor2MultiSkillMod.Automation.ModCompatibility', $true)
    $inspect = $compatType.GetMethod('Inspect', [System.Reflection.BindingFlags]'Public,Static')
    $format = $compatType.GetMethod('FormatReport', [System.Reflection.BindingFlags]'Public,Static')
    $report = $inspect.Invoke($null, @($gameAsm))
    $text = $format.Invoke($null, @($report))
    Write-Host $text
    $ok = [bool]$report.GetType().GetProperty('Ok').GetValue($report)
    if (-not $ok) { exit 1 }
}
finally {
    [System.AppDomain]::CurrentDomain.remove_AssemblyResolve($onResolve)
}
