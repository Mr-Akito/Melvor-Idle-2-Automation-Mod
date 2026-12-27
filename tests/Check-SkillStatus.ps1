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
$dir = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('MelvorSkillStatus-' + [guid]::NewGuid().ToString('N')))
Copy-Item -LiteralPath (Join-Path $project 'build\Melvor2MultiSkillMod.dll') -Destination $dir.FullName
$game = [Reflection.Assembly]::LoadFrom((Join-Path $script:melvorData 'GamesByMalcs.Melvor2.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $project 'deps\0Harmony.dll'))
$mod = [Reflection.Assembly]::LoadFrom((Join-Path $dir.FullName 'Melvor2MultiSkillMod.dll'))
$members = [Reflection.BindingFlags]'Public,NonPublic,Instance,Static'
$count = 0
function Check([bool]$pass, [string]$name) {
    if (!$pass) { throw "FAIL $name" }
    $script:count++
    "PASS $name"
}
function Empty([type]$type) {
    [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($type)
}
function SetField($object, [string]$name, $value) {
    for ($type = $object.GetType(); $type; $type = $type.BaseType) {
        $field = $type.GetField($name, ($members -bor [Reflection.BindingFlags]::DeclaredOnly))
        if ($field) { $field.SetValue($object, $value); return }
    }
    throw "Missing field $name"
}

$automation = 'Melvor2MultiSkillMod.Automation.'
$view = [Activator]::CreateInstance($mod.GetType($automation + 'AutomationSkillViewModel', $true), $true)
$request = [Activator]::CreateInstance($mod.GetType($automation + 'FocusSupplyRequest', $true), $true)
$activity = $mod.GetType('Melvor2MultiSkill.SkillActivity', $true)
$describe = $activity.GetMethods($members).Where({$_.Name -eq 'Describe' -and $_.GetParameters().Count -eq 6})[0]
function Status([bool]$running, [string]$target, [bool]$stopping = $false, [bool]$auto = $true, [bool]$paused = $false) {
    $describe.Invoke($null, [object[]]@($view,$running,$target,$stopping,$auto,$paused))
}
$view.IsUnlocked = $true
$view.IsEnabled = $true
$view.LocalId = 'Woodcutting'
$view.Status = 'Finish: Magic Tree'
$view.HelperDetails = 'Enclosure repairs · Willow Tree · 2 Willow Logs'
$request.ForSkillName = 'Ranching'
$request.ActionName = 'Willow Tree'
$view.SupplyRequest = $request
$line = Status $true 'Magic Tree'
Check ($line.State -eq 'Finishing' -and $line.Detail -eq 'Magic Tree' -and $line.Assignment -match '^Next . Ranching') 'the live Magic Tree and future Willow assignment are distinct'
$line = Status $true 'Willow Tree'
Check ($line.Kind.ToString() -eq 'Helping' -and $line.State -eq 'Helping Ranching') 'the live Willow match changes the activity to Helping'
Check ((Status $false '').State -eq 'Helper Queued') 'an idle planned helper is queued and not shown as active'
$request.Ready = $false
$view.Status = 'MaxXP: Magic Tree'
Check ((Status $true 'Magic Tree').State -eq 'Best XP') 'training is labelled separately while an assignment is waiting'
Check ((Status $false '').State -eq 'Waiting for Supplies') 'a blocked idle helper exposes the wait'
$view.HelperBlocker = '6 Coal'
$request.ActionName = 'Runite Bar'
$request.ForSkillName = 'Smithing'
$view.HelperDetails = 'Upgrade | Runite Bar | 170/350 ready'
$view.IsEnabled = $true
$view.Status = 'Ordinary training'
$line = Status $true 'Steel 2H Sword'
Check ($line.Detail -eq 'Steel 2H Sword' -and $line.Assignment.StartsWith('Waiting for 6 Coal') -and $line.Assignment.Contains('Runite Bar')) 'the current craft and the exact held-up upgrade work use separate lines'
$view.SupplyRequest = $null
$view.HelperBlocker = ''
$view.LocalId = 'Hitpoints'
$view.IsCombat = $true
$view.IsEnabled = $false
$line = Status $true 'Hobgoblin' $false $false
Check ($line.State -eq 'Training in Combat' -and $line.Detail -eq 'Hobgoblin') 'Hitpoints follows actual combat with no independent automation flag'
Check ((Status $false '').State -eq 'Trains in Combat') 'an idle Hitpoints skill stays read-only'
$view.LocalId = 'Firemaking'
$view.IsCombat = $false
$view.IsEnabled = $true
$view.Status = 'Pin: Magic Log'
$view.ManualTargetKey = 'BEST_XP'
Check ((Status $true 'Magic Log').State -eq 'Best XP') 'crafting XP mode is not labelled as a manual pin'
$view.ManualTargetKey = 'MagicLog'
Check ((Status $true 'Magic Log').State -eq 'Pinned Action') 'live pinned action has its own label'
$view.IsCombat = $true
$view.Status = 'MaxXP: Cave Bat 1m 2s'
Check ((Status $true 'Cave Bat').State -eq 'Best XP') 'combat estimates retain the active target and training mode'
$view.IsCombat = $false
$view.Status = 'ModeGP: Willow Tree'
Check ((Status $true 'Willow Tree').State -eq 'Best Profit') 'Best Profit is shown only on the matching live target'
Check ((Status $true 'Magic Tree').State -eq 'Training') 'a stale profit suggestion cannot label another live tree'
$view.LocalId = 'Firemaking'
$view.ManualTargetKey = $null
$view.MasteryTotal = 10
$view.MasteryDone = 2
$view.Status = 'Novice: Normal Log · using Normal Logs as delivered'
$runningLine = Status $true 'Normal Log'
$waitingLine = Status $false ''
Check ($runningLine.State -eq $waitingLine.State -and $runningLine.Detail -eq $waitingLine.Detail -and $runningLine.Assignment -eq $waitingLine.Assignment -and $runningLine.State -eq 'Mastery Task' -and $runningLine.Detail -eq 'Normal Log' -and $runningLine.Assignment -eq 'Using Normal Logs as delivered') 'a skill crafting a delivered input shows the same card line while it crafts and between units'
$view.LocalId = 'Woodcutting'
$view.MasteryTotal = 0
Check ((Status $true 'Magic Tree' $false $false).State -eq 'Auto Paused') 'global Auto pause is distinct from a running activity'
Check ((Status $true 'Magic Tree' $false $true $true).State -eq 'Paused') 'native pause is visible'

$planner = $mod.GetType($automation + 'FocusSupplyPlanner', $true)
$openings = $planner.GetMethod('RequiredOpenings',$members)
Check ($openings.Invoke($null,@(1,10)) -eq 1) 'one guaranteed box covers a small output shortage'
Check ($openings.Invoke($null,@(25,10)) -eq 3) 'guaranteed output is rounded to the right number of containers'
Check ($openings.Invoke($null,@(25,0)) -eq 1) 'a random drop requests one opening before re-evaluation'

# Deliver the same native TreeCut event the game raises while processing the last hit.
$actionType = $game.GetType('GamesByMalcs.Melvor2.Entities.Woodcutting.WoodcuttingActionComponent', $true)
$treeType = $game.GetType('GamesByMalcs.Melvor2.Entities.Woodcutting.WoodcuttingTree', $true)
$cutArgs = $game.GetType('GamesByMalcs.Melvor2.Entities.Woodcutting.TreeCutEventArgs', $true)
$cache = Empty $mod.GetType($automation + 'StaticGameCache', $true)
$handlers = $mod.GetType($automation + 'SkillAutomationHandlers', $true)
$perHour = $handlers.GetMethod('PerHour',$members)
Check ($perHour.Invoke($null,@(8.0,1000.0)) -gt $perHour.Invoke($null,@(14.0,2500.0))) 'a smaller reward wins when it gives more XP per hour'
Check ($perHour.Invoke($null,@(6.0,3000.0)) -eq 7200.0) 'native millisecond intervals are converted to hours'
Check ($perHour.Invoke($null,@(-2.0,1000.0)) -lt 0.0) 'loss-making recipes keep a negative profit score'
$ranch = [Activator]::CreateInstance($mod.GetType($automation + 'RanchingControls',$true),$true)
Check ($ranch.NeedsRepair(0.97) -and !$ranch.NeedsRepair(1.0)) 'repair on wear matches the native eligibility rule'
$ranch.RepairAnyWear = $false
$ranch.RepairBelowPercent = 75
Check (!$ranch.NeedsRepair(0.83) -and $ranch.NeedsRepair(0.75)) 'threshold mode waits and includes the chosen boundary'
$ranch.Repair = $false
Check (!$ranch.NeedsRepair(0.20)) 'disabling automatic repair stops all eligibility'
$finish = $handlers.GetMethod('FinishWoodcuttingTree',$members)
$pending = $cache.GetType().GetProperty('PendingTreeFinish',$members)
$config = $mod.GetType($automation + 'AutomationConfigStore', $true).GetProperty('Settings',$members).GetValue($null)
$config.AutomationEnabled = $true
$config.AutoSkills['MelvorBase:Woodcutting'] = $true
$action = Empty $actionType
$tree = Empty $treeType
$otherTree = Empty $treeType
SetField $action '<IsStarted>k__BackingField' $true
SetField $action '<IsPerformingAction>k__BackingField' $true
$cutProperty = $actionType.GetProperty('CuttingTree',$members)
$cutProperty.SetValue($action,$tree)
$cutEvent = $actionType.GetField('TreeCut',$members)
function NotifyCut($item) {
    $callback = $cutEvent.GetValue($action)
    if ($callback) {
        $args = [Activator]::CreateInstance($cutArgs, @($item,$false))
        [void]$callback.DynamicInvoke([object[]]@($action,$args))
    }
}
$finish.Invoke($null, [object[]]@($cache,$action,$tree,'MelvorBase:Woodcutting',$false))
Check ($null -ne $pending.GetValue($cache) -and !$action.QueueStop) 'an assignment waits without queuing a mid-tree stop'
NotifyCut $otherTree
Check ($null -ne $pending.GetValue($cache) -and !$action.QueueStop) 'cutting another tree cannot trigger the pending switch'
NotifyCut $tree
Check ($null -eq $pending.GetValue($cache) -and $action.QueueStop -and !$cutEvent.GetValue($action)) 'the matching tree queues the native stop and removes the handler'
SetField $action '<QueueStop>k__BackingField' $false
$finish.Invoke($null, [object[]]@($cache,$action,$tree,'MelvorBase:Woodcutting',$false))
$config.AutomationEnabled = $false
NotifyCut $tree
Check (!$action.QueueStop -and $null -eq $pending.GetValue($cache)) 'Auto off prevents the pending switch from stopping the native action'
$config.AutomationEnabled = $true
$config.AutoSkills['MelvorBase:Woodcutting'] = $false
$finish.Invoke($null, [object[]]@($cache,$action,$tree,'MelvorBase:Woodcutting',$false))
NotifyCut $tree
Check (!$action.QueueStop -and $null -eq $pending.GetValue($cache)) 'disabled non-combat skill prevents pending switch from stopping manual native action'

$view.IsUnlocked = $true
$view.IsEnabled = $true
$view.LocalId = 'Smithing'
$view.DisplayName = 'Smithing'
$view.Status = 'Focus->Smithing: Mithril Bar'
$request.ForSkillId = 'MelvorBase:Smithing'
$request.ForSkillName = 'Smithing'
$request.ActionName = 'Mithril Bar'
$request.Ready = $true
$view.SupplyRequest = $request
Check ((Status $true 'Mithril Bar').State -ne 'Helping Smithing') 'skill activity never shows Helping itself when SupplyRequest targets the same skill'
$view.SupplyRequest = $null
$view.Status = 'Focus upgrade: Mithril Bar'
Check ((Status $true 'Mithril Bar').State -eq 'Focus Upgrade') 'focused upgrade self-work shows Focus Upgrade'
$view.LocalId = 'Smithing'
$view.DisplayName = 'Smithing'
$view.MasteryTotal = 20
$view.MasteryDone = 4
$view.Status = 'Adept Prep (Gold Dagger): Gold Bar'
$prepLine = Status $true 'Gold Bar'
Check ($prepLine.State -eq 'Prerequisite' -and $prepLine.Detail -eq 'Gold Bar' -and $prepLine.Assignment.Contains('Gold Dagger')) 'crafting prerequisite bar for a Mastery task shows Prerequisite instead of Mastery Task'
$view.Status = 'Adept GP: Gold Bar'
Check ((Status $true 'Gold Bar').State -eq 'Mastery Gold') 'tier Gold task shows Mastery Gold instead of Mastery Task'
$view.Status = 'MaxXP: Gold Bar'
Check ((Status $true 'Gold Bar').State -eq 'Best XP') 'MaxXP fallback shows Best XP even while Mastery tasks remain'
$view.Status = 'Meanwhile: Copper Bar · waiting on Steel'
$meanwhileLine = Status $true 'Copper Bar'
Check ($meanwhileLine.State -eq 'Meanwhile' -and $meanwhileLine.Detail -eq 'Copper Bar' -and $meanwhileLine.Assignment.Contains('waiting on Steel')) 'Meanwhile status stays distinct and preserves filler note'
$view.Status = 'Quest: Smithing: Iron Bar'
$questLine = Status $true 'Iron Bar'
Check ($questLine.State -eq 'Quest Step' -and $questLine.Detail -eq 'Iron Bar') 'Quest craft shows Quest Step cleanly without nested prefix'
$view.Status = 'Focus supplies: Mithril Bar'
Check ((Status $true 'Mithril Bar').State -eq 'Focus Support') 'Focus supply fallback keeps Focus Support status'
$view.MasteryTotal = 0
$view.LocalId = 'Hunting'
$view.DisplayName = 'Hunting'
$view.SupplyRequest = $request
$request.ForSkillId = 'MelvorBase:Magic'
$request.ForSkillName = 'Magic'
$view.Status = 'Need Box Trap for Thornback Lizard'
Check ((Status $false '').State -eq 'Waiting for Supplies' -and (Status $false '').Detail.Contains('Box Trap')) 'blocked helper exposes trap blocker instead of Helper Queued'
$view.SupplyRequest = $null
Check ((Status $false '' $false $false $true).State -eq 'Paused') 'globally paused enabled idle skill displays Paused'
$extractHeadline = $planner.GetMethod('ExtractPlanHeadline', $members)
Check ($extractHeadline.Invoke($null, @('Upgrade · Dragon Fire Pit · Needs 2,610,892 GP')) -eq 'Upgrade · Dragon Fire Pit') 'PlanHeadline strips volatile Needs GP suffix so steady focus progress does not spam mod.log'
"TOTAL $count/$count passed"

