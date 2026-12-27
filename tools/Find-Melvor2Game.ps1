param([string]$GameDirectory = '')

$ErrorActionPreference = 'Stop'

function Test-Melvor2Dir([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path) -or -not (Test-Path -LiteralPath $Path -PathType Container)) {
        return $false
    }
    $exe = Join-Path $Path 'Melvor2.exe'
    $data = @(Get-ChildItem -LiteralPath $Path -Directory -Filter 'data_GamesByMalcs.Melvor2_windows*' -ErrorAction SilentlyContinue |
        Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'GamesByMalcs.Melvor2.dll') })
    return (Test-Path -LiteralPath $exe -PathType Leaf) -and $data.Count -ge 1
}

if (-not [string]::IsNullOrWhiteSpace($GameDirectory)) {
    if (Test-Melvor2Dir $GameDirectory) {
        return (Resolve-Path -LiteralPath $GameDirectory).Path
    }
    throw "Melvor Idle 2 was not found at '$GameDirectory'. Pass -GameDirectory '<Steam game folder>'."
}

if (-not [string]::IsNullOrWhiteSpace($env:MELVOR2_GAME_DIR) -and (Test-Melvor2Dir $env:MELVOR2_GAME_DIR)) {
    return (Resolve-Path -LiteralPath $env:MELVOR2_GAME_DIR).Path
}

$steamRoots = [System.Collections.Generic.List[string]]::new()
foreach ($regPath in @(
    @{ Path = 'HKCU:\Software\Valve\Steam'; Name = 'SteamPath' },
    @{ Path = 'HKCU:\Software\Valve\Steam'; Name = 'SteamExe' },
    @{ Path = 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam'; Name = 'InstallPath' },
    @{ Path = 'HKLM:\SOFTWARE\Valve\Steam'; Name = 'InstallPath' }
)) {
    try {
        if (Test-Path -LiteralPath $regPath.Path) {
            $val = (Get-ItemProperty -LiteralPath $regPath.Path -Name $regPath.Name -ErrorAction SilentlyContinue).($regPath.Name)
            if (-not [string]::IsNullOrWhiteSpace($val)) {
                $dir = if ($val.EndsWith('.exe', [StringComparison]::OrdinalIgnoreCase)) { Split-Path -Parent $val } else { $val }
                if (Test-Path -LiteralPath $dir -PathType Container) {
                    $steamRoots.Add($dir.Replace('/', '\'))
                }
            }
        }
    }
    catch { }
}

$libraryRoots = [System.Collections.Generic.List[string]]::new()
foreach ($root in $steamRoots) {
    $libraryRoots.Add($root)
    $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
    if (Test-Path -LiteralPath $vdf -PathType Leaf) {
        $text = Get-Content -LiteralPath $vdf -Raw -ErrorAction SilentlyContinue
        foreach ($m in [regex]::Matches($text, '"path"\s+"([^"]+)"')) {
            $lib = $m.Groups[1].Value.Replace('\\', '\')
            if (Test-Path -LiteralPath $lib -PathType Container) {
                $libraryRoots.Add($lib)
            }
        }
    }
}

foreach ($fallback in @(
    (Join-Path ${env:ProgramFiles(x86)} 'Steam'),
    (Join-Path $env:ProgramFiles 'Steam')
)) {
    if (-not [string]::IsNullOrWhiteSpace($fallback) -and (Test-Path -LiteralPath $fallback -PathType Container)) {
        $libraryRoots.Add($fallback)
    }
}

foreach ($drive in [System.IO.DriveInfo]::GetDrives()) {
    try {
        if ($drive.IsReady -and $drive.DriveType -eq [System.IO.DriveType]::Fixed) {
            $libraryRoots.Add((Join-Path $drive.RootDirectory.FullName 'SteamLibrary'))
            $libraryRoots.Add((Join-Path $drive.RootDirectory.FullName 'Games\SteamLibrary'))
        }
    }
    catch { }
}

$seen = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($lib in $libraryRoots) {
    if ([string]::IsNullOrWhiteSpace($lib) -or -not $seen.Add($lib)) { continue }
    $cand = Join-Path $lib 'steamapps\common\Melvor Idle 2'
    if (Test-Melvor2Dir $cand) {
        return (Resolve-Path -LiteralPath $cand).Path
    }
}

throw 'Could not locate Melvor Idle 2 automatically. Pass -GameDirectory "<path to Melvor Idle 2>" or set $env:MELVOR2_GAME_DIR.'
