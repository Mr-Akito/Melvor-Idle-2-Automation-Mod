param(
    [string]$ProjectRoot = '.',
    [string]$GameDirectory = ''
)
$ErrorActionPreference = 'Stop'
$GameDirectory = & (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
$project = (Resolve-Path -LiteralPath $ProjectRoot).Path
$script:melvorData = Join-Path $GameDirectory 'data_GamesByMalcs.Melvor2_windows_x86_64'
[Runtime.Loader.AssemblyLoadContext]::Default.add_Resolving([Func[Runtime.Loader.AssemblyLoadContext,Reflection.AssemblyName,Reflection.Assembly]]{
    param($context,$name)
    $dll = Join-Path $script:melvorData ($name.Name + '.dll')
    if (Test-Path -LiteralPath $dll) { return $context.LoadFromAssemblyPath($dll) }
    return $null
})
$dir = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('MelvorInsights-' + [guid]::NewGuid().ToString('N')))
Copy-Item -LiteralPath (Join-Path $project 'build\Melvor2MultiSkillMod.dll') -Destination $dir.FullName
$game = [Reflection.Assembly]::LoadFrom((Join-Path $script:melvorData 'GamesByMalcs.Melvor2.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $project 'deps\0Harmony.dll'))
$mod = [Reflection.Assembly]::LoadFrom((Join-Path $dir.FullName 'Melvor2MultiSkillMod.dll'))
$f = [Reflection.BindingFlags]'Public,NonPublic,Instance,Static'
$ns = 'Melvor2MultiSkillMod.Automation.'
$count = 0
function Check([bool]$pass, [string]$name) {
    if (!$pass) { throw "FAIL $name" }
    $script:count++
    "PASS $name"
}
function Empty([type]$type) { [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($type) }
function Field($value, [string]$name, $replacement) {
    for ($type = $value.GetType(); $type; $type = $type.BaseType) {
        $field = $type.GetField($name, ($f -bor [Reflection.BindingFlags]::DeclaredOnly))
        if ($field) { $field.SetValue($value,$replacement); return }
    }
    throw "Missing $name on $($value.GetType().Name)"
}
function Back($value, [string]$property, $replacement) {
    Field $value ("<" + $property + ">k__BackingField") $replacement
}
function Native([string]$name) {
    $game.GetTypes().Where({$_.Name -eq $name})[0]
}

$planner = $mod.GetType($ns + 'FocusSupplyPlanner',$true)
$buffer = $planner.GetMethod('CraftingInputBuffer',$f)
Check ($buffer.Invoke($null,@(0,6,55,1,$false)) -eq 30) 'a shortage starts a Coal buffer for five Runite Bar crafts'
Check ($buffer.Invoke($null,@(6,6,54,1,$true)) -eq 30) 'after one craft is possible the helper keeps gathering'
Check ($buffer.Invoke($null,@(29,6,52,1,$true)) -eq 30) 'an existing helper remains on the job up to its high threshold'
Check ($buffer.Invoke($null,@(30,6,52,1,$true)) -eq 0) 'a filled buffer releases the helper'
Check ($buffer.Invoke($null,@(29,6,51,1,$false)) -eq 0) 'the next craft does not immediately reassign the helper'
Check ($buffer.Invoke($null,@(11,6,48,1,$false)) -eq 30) 'the helper returns below the two-craft threshold'
Check ($buffer.Invoke($null,@(0,6,1,1,$false)) -eq 6) 'the final needed bar requests only one craft of Coal'
Check ($buffer.Invoke($null,@(0,2,18,15,$false)) -eq 4) 'batch size accounts for deterministic multi-item outputs'
Check ($buffer.Invoke($null,@(0,6,18,0,$false)) -eq 0) 'random results use the ordinary supply path'

$forecast = $mod.GetType($ns + 'CombatSupplyForecast',$true)
$seconds = $forecast.GetMethod('SecondsOfSupply',$f)
$runsOut = $forecast.GetMethod('RunsOut',$f)
Check ($seconds.Invoke($null,@(25.0,0.5)) -eq 50.0) 'supply timing follows the current rate'
Check ($seconds.Invoke($null,@(0.0,1.0)) -eq 0.0) 'zero stock is shown as empty'
Check ([double]::IsPositiveInfinity($seconds.Invoke($null,@(50.0,0.0)))) 'unknown or unused supply is not given a false expiry'
Check ($runsOut.Invoke($null,@(50.0,51.0)) -and !$runsOut.Invoke($null,@(51.0,51.0))) 'a shortage appears only if the supply ends before the fight'
Check (!$runsOut.Invoke($null,@([double]::PositiveInfinity,51.0))) 'an unknown rate does not create a shortage alert'

$historyType = $mod.GetType($ns+'SkillDecisionHistory',$true)
$history = [Activator]::CreateInstance($historyType, $true)
$add = $historyType.GetMethod('Add',$f)
$read = $historyType.GetMethod('Recent',$f)
$skill = [Activator]::CreateInstance($mod.GetType($ns+'AutomationSkillViewModel',$true),$true)
$request = [Activator]::CreateInstance($mod.GetType($ns+'FocusSupplyRequest',$true),$true)
$skill.EntityId = 'MelvorBase:Mining'
$skill.LocalId = 'Mining'
$skill.Status = 'Focus->Smithing: Coal'
$skill.SupplyRequest = $request
$request.ForSkillName = 'Smithing'
$request.ActionName = 'Coal'
$request.Objective = 'Upgrade'
$now = [DateTimeOffset]'2026-11-29T08:00:00-05:00'
$add.Invoke($history,@($skill,$now))
$skill.HelperDetails = '4/30 ready'
$add.Invoke($history,@($skill,$now.AddSeconds(1)))
$recent = $read.Invoke($history,@($skill.EntityId))
Check (($recent.Split([char]10)).Count -eq 1 -and $recent.Contains('Smithing')) 'history records assignments once despite changing counters'
$request.Ready = $false
$add.Invoke($history,@($skill,$now.AddSeconds(2)))
Check (($read.Invoke($history,@($skill.EntityId)).Split([char]10)).Count -eq 2) 'a change in readiness records a new decision'
for ($i=0; $i -lt 7; $i++) {
    $skill.Status = "Decision $i"
    $add.Invoke($history,@($skill,$now.AddSeconds(3+$i)))
}
$recent = $read.Invoke($history,@($skill.EntityId))
Check ($recent.StartsWith('08:00:09') -and ($recent.Split([char]10)).Count -eq 5 -and !$recent.Contains('Decision 0')) 'five recent decisions are retained newest first'
Check ($read.Invoke($history,@('MelvorBase:Thieving')) -eq '') 'unrelated skills do not borrow decision history'

$store = $mod.GetType($ns+'AutomationConfigStore',$true)
$settings = $store.GetProperty('Settings',$f).GetValue($null)
$settings.AutomationEnabled = $true
$settings.PreviewOnly = $true
Check (!$store.GetProperty('AutomationRunning',$f).GetValue($null) -and $settings.AutomationEnabled) 'Dry run suspends new decisions while preserving the configured Auto switch'
$settings.PreviewOnly = $false
Check ($store.GetProperty('AutomationRunning',$f).GetValue($null)) 'leaving Dry run restores the saved automation mode'
$settings.AutomationEnabled = $false
Check (!$store.GetProperty('AutomationRunning',$f).GetValue($null)) 'normal Auto off remains independent'

# The real data types and the real view formatter handle a quest with two item costs and GP.
$cache = Empty ($mod.GetType($ns+'StaticGameCache',$true))
Back $cache 'CachedFocusOverrides' ([Activator]::CreateInstance($cache.GetType().GetProperty('CachedFocusOverrides',$f).PropertyType))
Back $cache 'ProducersByItem' ([Activator]::CreateInstance($cache.GetType().GetProperty('ProducersByItem',$f).PropertyType))
Back $cache 'SkillById' ([Activator]::CreateInstance($cache.GetType().GetProperty('SkillById',$f).PropertyType))
$ctx = [Activator]::CreateInstance($mod.GetType($ns+'AutoContext',$true),$f,$null,[object[]]@($cache,$true,$true,$true,$false,0L,$null,$true),$null)
Check ($ctx.ReadOnly) 'the planning context carries the read-only flag'

$quest = Empty (Native 'ActiveQuest')
$data = Empty (Native 'Quest')
Back $data 'Id' 'MelvorBase:SampleQuest'
Back $quest 'Data' $data
$questState = Native 'QuestState'
Field $quest '_state' ([Enum]::Parse($questState,'Unstarted'))
$preview = $mod.GetType($ns+'QuestFocus',$true).GetMethod('Preview',$f)
Check ($preview.Invoke($null,@($ctx,$quest)).Journal -match 'Start') 'unstarted quests point to starting in the Journal'
Field $quest '_state' ([Enum]::Parse($questState,'Completed'))
Check ($preview.Invoke($null,@($ctx,$quest)).Journal -match 'Claim') 'completed quests identify the reward claim'
Field $quest '_state' ([Enum]::Parse($questState,'InProgress'))
$qstepType = Native 'ActiveQuestStep'
$qtaskType = Native 'ActiveQuestTask'
$state = [Enum]::Parse((Native 'QuestStepState'),'Active')
$step = Empty $qstepType
Back $step 'Data' (Empty (Native 'QuestStep'))
Field $step '_state' $state
Field $step '_stepVisible' $true
$task = Empty $qtaskType
Field $task '_state' $state
Field $task '_taskVisible' $true
$array = [Array]::CreateInstance($qtaskType,1)
$array[0] = $task
Back $step 'ActiveTasks' $array
$ss = [Activator]::CreateInstance([Collections.Generic.List[int]].GetGenericTypeDefinition().MakeGenericType(@($qstepType)))
$ss.Add($step)
$readOnly = $quest.GetType().GetProperty('ActiveSteps',$f).PropertyType
Back $quest 'ActiveSteps' ([Activator]::CreateInstance($readOnly,[object[]]@(,$ss)))
$goalType = $qtaskType.GetProperty('ActiveGoals',$f).PropertyType.GetGenericArguments()[0]
Back $task 'ActiveGoals' ([Array]::CreateInstance($goalType,0))
$item = Empty (Native 'Item')
Back $item 'LocalId' 'Stone Arrowtips'
$currency = Empty (Native 'Currency')
Back $currency 'LocalId' 'GoldPieces'
$iq = Native 'ItemQuantity'
$cq = Native 'CurrencyQuantity'
$items = [Activator]::CreateInstance([Collections.Generic.List[int]].GetGenericTypeDefinition().MakeGenericType(@($iq)))
$currencies = [Activator]::CreateInstance([Collections.Generic.List[int]].GetGenericTypeDefinition().MakeGenericType(@($cq)))
$items.Add([Activator]::CreateInstance($iq,[object[]]@($item,4)))
$items.Add([Activator]::CreateInstance($iq,[object[]]@($item,6)))
$currencies.Add([Activator]::CreateInstance($cq,[object[]]@($currency,100L)))
$costs = [Activator]::CreateInstance((Native 'RecipeIngredients'),[object[]]@($items,$currencies))
$taskData = Empty (Native 'QuestTask')
Back $taskData 'Costs' $costs
Back $task 'Data' $taskData
$summary = $preview.Invoke($null,@($ctx,$quest))
Check ($summary.Heading -match 'Step 1/1' -and $summary.Requirements -match 'Stone Arrowtips.*0/10' -and $summary.Requirements -match 'GoldPieces.*0/100') 'quest preview displays exact grouped requirements and native step progress'
Check ($summary.Preparation -match 'No enabled supplier' -and $summary.Journal -match 'when ready') 'a missing route and the required Journal step are visible'

"TOTAL $count/$count passed"

