param(
    [string]$ProjectRoot = '.',
    [string]$GameDirectory = ''
)
$ErrorActionPreference = 'Stop'
$GameDirectory = & (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
$project = (Resolve-Path -LiteralPath $ProjectRoot).Path
$data = Join-Path $GameDirectory 'data_GamesByMalcs.Melvor2_windows_x86_64'
$caseDir = Join-Path ([IO.Path]::GetTempPath()) ('MelvorRareEvents-' + [guid]::NewGuid().ToString('N'))
New-Item -Path $caseDir -ItemType Directory | Out-Null
$candidate = Join-Path $caseDir 'Melvor2MultiSkillMod.dll'
Copy-Item -LiteralPath (Join-Path $project 'build\Melvor2MultiSkillMod.dll') -Destination $candidate
$script:melvorData = $data
[Runtime.Loader.AssemblyLoadContext]::Default.add_Resolving([Func[Runtime.Loader.AssemblyLoadContext,Reflection.AssemblyName,Reflection.Assembly]]{
    param($context, $name)
    $path = Join-Path $script:melvorData ($name.Name + '.dll')
    if (Test-Path -LiteralPath $path) { return $context.LoadFromAssemblyPath($path) }
    return $null
})
$gameAssembly = [Reflection.Assembly]::LoadFrom((Join-Path $data 'GamesByMalcs.Melvor2.dll'))
$harmonyLibrary = [Reflection.Assembly]::LoadFrom((Join-Path $project 'deps\0Harmony.dll'))
$mod = [Reflection.Assembly]::LoadFrom($candidate)
$flags = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'
$rare = 'GamesByMalcs.Melvor2.Components.RareEvents.'
$modifier = 'GamesByMalcs.Melvor2.Modifiers.'
$gameType = $gameAssembly.GetType('GamesByMalcs.Melvor2.Game', $true)
$eventType = $gameAssembly.GetType($rare + 'RareBonusesEvent', $true)
$activeType = $gameAssembly.GetType($rare + 'ActiveRareBonusesEvent', $true)
$componentType = $gameAssembly.GetType($rare + 'RareEventsComponent', $true)
$valuesType = $gameAssembly.GetType($modifier + 'ModifierValues', $true)
$modifierSystemType = $gameAssembly.GetType($modifier + 'ModifierSystem', $true)
$namespaceType = $gameAssembly.GetType('GamesByMalcs.Melvor2.Data.DataNamespace', $true)
$serviceType = $mod.GetType('Melvor2MultiSkillMod.Automation.RareEventAutomation', $true)
$configType = $mod.GetType('Melvor2MultiSkillMod.Automation.AutomationConfigStore', $true)
$settings = $configType.GetProperty('Settings', $flags).GetValue($null)
$harmony = [Activator]::CreateInstance($harmonyLibrary.GetType('HarmonyLib.Harmony', $true), @('local.melvor.rare.test'))
$serviceType.GetMethod('Install', $flags).Invoke($null, @($harmony))

$valueCtor = $valuesType.GetConstructors().Where({$_.GetParameters().Count -eq 3})[0]
$lists = foreach ($parameter in $valueCtor.GetParameters()) { ,([Activator]::CreateInstance($parameter.ParameterType)) }
$values = $valueCtor.Invoke([object[]]$lists)
$eventCtor = $eventType.GetConstructors($flags).Where({$_.GetParameters().Count -eq 9})[0]
$triggerList = [Activator]::CreateInstance($eventCtor.GetParameters()[2].ParameterType)
$ns = [Activator]::CreateInstance($namespaceType, @('Test', 'Test', $false))
$game = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($gameType)
$components = [Array]::CreateInstance($componentType, 2)
$service = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($serviceType)
$serviceType.GetField('_game', $flags).SetValue($service, $game)
$serviceType.GetField('_components', $flags).SetValue($service, $components)
$tick = $serviceType.GetMethod('Tick', $flags)
$loaded = $gameType.GetProperty('IsSaveLoaded', $flags)
$pendingField = $componentType.GetField('_activeBonuses', $flags)
foreach ($index in 0,1) {
    $components[$index] = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($componentType)
}
function Pending([int]$index, [int]$charges) {
    $event = $eventCtor.Invoke(@($values, $charges, $triggerList, $null, $null, 1.0, $null, $ns, 'TestEvent'))
    $modifiers = $modifierSystemType.GetConstructors()[0].Invoke([object[]]@($null))
    $active = $activeType.GetConstructors()[0].Invoke(@($event,$components[$index],$modifiers,$charges))
    $pendingField.SetValue($components[$index], $active)
    return $active
}
$script:checks = 0
function Check([bool]$pass, [string]$name) {
    if (!$pass) { throw "FAIL | $name" }
    $script:checks += 1
    "PASS | $name"
}
Check ($settings.AutoActivateRareEvents -eq $true) 'rare events default to automatic'
$settings.AutomationEnabled = $false
$settings.AutoActivateRareEvents = $true
$first = Pending 0 3
$second = Pending 1 4
$tick.Invoke($service, @())
Check (!$first.IsActivated -and !$second.IsActivated) 'save loading does not activate events'
$loaded.SetValue($game, $true)
$settings.AutoActivateRareEvents = $false
$tick.Invoke($service, @())
Check (!$first.IsActivated -and !$second.IsActivated) 'dedicated rare event switch disables the service'
$settings.AutoActivateRareEvents = $true
$tick.Invoke($service, @())
Check ($first.IsActivated -and $second.IsActivated) 'two native events activate independently with Auto off and no skill actions'
Check ($first.ChargesLeft -eq 3 -and $second.ChargesLeft -eq 4) 'activation preserves charges until native skill events consume them'
$first.Pause()
$tick.Invoke($service, @())
Check (!$first.IsActivated -and $second.IsActivated) 'native pause holds for one event without affecting the other'
$next = Pending 0 2
$depleted = Pending 1 0
$tick.Invoke($service, @())
Check ($next.IsActivated -and !$depleted.IsActivated) 'a new observation activates and depleted events are skipped'
$neverActivated = Pending 1 1
$neverActivated.Pause()
$tick.Invoke($service, @())
Check (!$neverActivated.IsActivated) 'manual pause is respected before an event is seen by the timer'
"TOTAL $checks/$checks passed"
