param(
    [string]$ProjectRoot = '.',
    [string]$GameDirectory = ''
)
$ErrorActionPreference = 'Stop'
$GameDirectory = & (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
$project = (Resolve-Path -LiteralPath $ProjectRoot).Path
$data = Join-Path $GameDirectory 'data_GamesByMalcs.Melvor2_windows_x86_64'
[void][Reflection.Assembly]::LoadFrom((Join-Path $data 'GamesByMalcs.Melvor2.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $project 'deps\0Harmony.dll'))
$mod = [Reflection.Assembly]::LoadFrom((Join-Path $project 'build/Melvor2MultiSkillMod.dll'))
$binding = [Reflection.BindingFlags]'Static,Instance,Public,NonPublic'
$count = 0
function Check([bool]$pass, [string]$label) {
    if (!$pass) { throw "FAIL $label" }
    $script:count++
    "PASS $label"
}
function ModType([string]$name) { $mod.GetType("Melvor2MultiSkillMod.Automation.$name", $true) }
function DoCall($type, $instance, [string]$method, [object[]]$parameters) {
    ($type.GetMethods($binding) | Where-Object { $_.Name -eq $method -and $_.GetParameters().Count -eq $parameters.Count } |
        Select-Object -First 1).Invoke($instance, $parameters)
}
$metrics = ModType 'ProductionMetrics'
$rate = [Activator]::CreateInstance($metrics, $true)
$start = [DateTime]::new(2026, 12, 2, 0, 0, 0, [DateTimeKind]::Utc)
$oremock = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject(
    [Reflection.Assembly]::LoadFrom((Join-Path $data 'GamesByMalcs.Melvor2.dll')).GetType('GamesByMalcs.Melvor2.Data.Items.Item', $true))
$rateDrop = $false
for ($n = 0; $n -le 13; $n++) {
    $rateDrop = (DoCall $metrics $rate 'Observe' @('Mining', $start.AddSeconds(10*$n), 'Copper', '', [double](10*$n), [long](2*$n), [double](4*$n), $oremock, [long]$n, $true)) -or $rateDrop
}
$at = $start.AddSeconds(130)
Check (!$rateDrop) 'A steady task does not trigger a re-plan'
Check ((DoCall $metrics $rate 'XpRate' @('Mining','Copper',$at)) -eq 3600) 'Measured XP per hour comes from elapsed time and experience gains'
Check ((DoCall $metrics $rate 'GoldRate' @('Mining','Copper',$at)) -eq 1440) 'Per-task measured GP per hour is used'
Check ((DoCall $metrics $rate 'Report' @('Mining',$at)) -match '720 items/h') 'The production report tracks items per hour'
Check ((DoCall $metrics $null 'BlendModel' @([double]100,[double]200)) -eq 135) 'Observations blend conservatively with the modeled rate'
$delivery = $metrics.GetField('_skills',$binding).GetValue($rate)['Mining']
$task = $delivery.GetType().GetField('Tasks',$binding).GetValue($delivery)['Copper']
Check ($task.GetType().GetField('OutputItems',$binding).GetValue($task) -eq 360) 'Actual output item rate is measured separately from total items'
Check ($task.GetType().GetField('Deliveries',$binding).GetValue($task) -eq 360) 'Helper deliveries are tracked for the exact assigned item'
for ($n = 14; $n -le 66; $n++) {
    $rateDrop = (DoCall $metrics $rate 'Observe' @('Mining', $start.AddSeconds(10*$n), 'Copper', '', [double]130, [long]26, [double]52, $oremock, [long]13, $true)) -or $rateDrop
}
Check $rateDrop 'Sustained XP/h and GP/h decline triggers task re-evaluation'
for ($n = 67; $n -le 95; $n++) {
    $null = DoCall $metrics $rate 'Observe' @('Mining', $start.AddSeconds(10*$n), '', 'Bank full', [double]130, [long]26, [double]52, $null, [long]0, $false)
}
Check ((DoCall $metrics $rate 'Report' @('Mining',$start.AddSeconds(950))) -match 'idle \(Bank full\)') 'Diagnostics reports idle share and the main wait reason'
Check ((DoCall $metrics $rate 'Report' @('Mining',$start.AddHours(2))) -eq 'Collecting data') 'Expired samples leave the hourly report'
$focus = ModType 'FocusProgress'
Check ((DoCall $focus $null 'Estimate' @([double]7800000)) -eq '2h 10m') 'Focus ETA formats hours and minutes'
Check ((DoCall $focus $null 'Estimate' @([double]::PositiveInfinity)) -eq '') 'Missing rates do not display a fabricated ETA'
Check ((DoCall $focus $null 'FormatCountdown' @([double]185)) -eq '3m 05s') 'Focus live countdown formats minutes and seconds'
$number = ModType 'HudNumber'
Check ((DoCall $number $null 'Format' @([long]12345,$true)) -eq '12.3K') 'Compact numbers preserve one useful decimal'
Check ((DoCall $number $null 'Format' @([long]12345,$false)) -match '\D') 'Full preserves all digits with grouping'
Check ((DoCall $number $null 'Format' @([long]::MinValue,$true)).EndsWith('T')) 'The full signed quantity range is safe'
$feed = ModType 'ModNotifications'
$level = ModType 'NoticeLevel'
$warning = [Enum]::Parse($level,'Warning')
$errorLevel = [Enum]::Parse($level,'Error')
$info = [Enum]::Parse($level,'Info')
$off = [Enum]::Parse($level,'Off')
$null = DoCall $feed $null 'Reset' @()
$null = DoCall $feed $null 'Post' @($info,'Upgrade purchased')
$null = DoCall $feed $null 'Post' @($warning,'Skill stalled')
$null = DoCall $feed $null 'Post' @($warning,'Skill stalled')
$null = DoCall $feed $null 'Post' @($errorLevel,'Offline error')
$filtered = DoCall $feed $null 'Read' @($warning)
Check ($filtered -match 'Offline error' -and $filtered -notmatch 'Upgrade' -and ([regex]::Matches($filtered,'Skill stalled')).Count -eq 1) 'Severity filtering and duplicate suppression'
Check ((DoCall $feed $null 'Read' @($off)) -eq '') 'Off hides all notification severities'
$viewType = ModType 'AutomationSkillViewModel'
$progression = ModType 'SkillProgression'
$view = [Activator]::CreateInstance($viewType,$true)
$view.Status = 'Bank full'
$view.IsUnlocked = $true
$case = DoCall $progression $null 'Classify' @($view,$false,$true,$false,$false,$false,'',$false)
Check ($case.Item1.ToString() -eq 'Temporary' -and $case.Item2 -eq 'Bank full') 'A full bank reports Temporary with plain reason (NeedsYou removed)'
$view.Status = 'Need seeds'
$case = DoCall $progression $null 'Classify' @($view,$false,$true,$false,$true,$false,'',$true)
Check ($case.Item1.ToString() -eq 'Temporary') 'Transient inputs stay Temporary'
$view.MasteryDone = $view.MasteryTotal = 5
$case = DoCall $progression $null 'Classify' @($view,$true,$true,$false,$false,$false,'',$false)
Check ($case.Item1.ToString() -eq 'Complete') 'Level cap and finished Mastery mark a skill complete'
$view.MasteryDone = 4
$case = DoCall $progression $null 'Classify' @($view,$true,$true,$false,$false,$false,'Finish the quest',$false)
Check ($case.Item1.ToString() -eq 'Temporary' -and $case.Item2 -eq 'Finish the quest') 'A gated unlock names what is needed under Temporary'
"TOTAL $count/$count passed"
