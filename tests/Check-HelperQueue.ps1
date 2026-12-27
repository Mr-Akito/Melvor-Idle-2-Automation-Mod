param(
    [string]$ProjectRoot = '.',
    [string]$GameDirectory = ''
)
$ErrorActionPreference = 'Stop'
$GameDirectory = & (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
$project = (Resolve-Path -LiteralPath $ProjectRoot).Path
$script:gameData = Join-Path $GameDirectory 'data_GamesByMalcs.Melvor2_windows_x86_64'
[Runtime.Loader.AssemblyLoadContext]::Default.add_Resolving([Func[Runtime.Loader.AssemblyLoadContext,Reflection.AssemblyName,Reflection.Assembly]]{
    param($context, $name)
    $path = Join-Path $script:gameData ($name.Name + '.dll')
    if (Test-Path -LiteralPath $path) { return $context.LoadFromAssemblyPath($path) }
    return $null
})
$game = [Reflection.Assembly]::LoadFrom((Join-Path $script:gameData 'GamesByMalcs.Melvor2.dll'))
$mod = [Reflection.Assembly]::LoadFrom((Join-Path $project 'build\Melvor2MultiSkillMod.dll'))
$ns = 'Melvor2MultiSkillMod.Automation.'
$flags = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'
$item = $game.GetType('GamesByMalcs.Melvor2.Data.Items.Item', $true)
$request = $mod.GetType($ns + 'FocusSupplyRequest', $true)
$queueType = $mod.GetType($ns + 'HelperSupplyQueue', $true)
$queue = [Activator]::CreateInstance($queueType, $true)
$stateType = [Collections.Generic.Dictionary[string,int]].GetGenericTypeDefinition().MakeGenericType([string], $request)
$assignments = [Activator]::CreateInstance($stateType)
$helper = 'MelvorBase:Mining'
$script:ore = @{}
$inventory = [Management.Automation.LanguagePrimitives]::ConvertTo({
    param($output)
    return [int]$script:ore[$output]
}, [Func[int,int]].GetGenericTypeDefinition().MakeGenericType($item, [int]))
$checkCount = 0
function Check([bool]$condition, [string]$name) {
    if (!$condition) { throw "FAIL $name" }
    $script:checkCount++
    "PASS $name"
}
function New-ItemObject([string]$name) {
    $value = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($item)
    $item.BaseType.GetField('<LocalId>k__BackingField', $flags).SetValue($value, $name)
    return $value
}
function Job($output, [string]$purpose = 'Gear upgrades', [bool]$ready = $true) {
    $value = [Activator]::CreateInstance($request, $true)
    $value.ForSkillId = 'MelvorBase:Defence'
    $value.ForSkillName = 'Defence'
    $value.Objective = $purpose
    $value.TargetItem = $output
    $value.TargetQuantity = 30
    $value.Ready = $ready
    return $value
}
$begin = $queueType.GetMethod('Begin', $flags)
$offer = $queueType.GetMethod('Offer', $flags)
$apply = $queueType.GetMethod('Apply', $flags)
function Simulate([datetime]$now, $primary, [object[]]$waiting = @(), [bool]$allowQueues = $true) {
    $assignments.Clear()
    if ($primary) { $assignments[$helper] = $primary }
    $begin.Invoke($queue, @($allowQueues))
    foreach ($choice in $waiting) { $offer.Invoke($queue, @($helper, $choice)) }
    $apply.Invoke($queue, @($assignments, $inventory, $now))
}
$now = [datetime]'2026-11-29T21:00:00Z'
$copper = New-ItemObject 'CopperOre'
$tin = New-ItemObject 'TinOre'
$coal = New-ItemObject 'CoalOre'
$script:ore[$copper] = 0
$script:ore[$tin] = 0
$script:ore[$coal] = 0
$first = Job $copper
$second = Job $tin
$third = Job $coal
Simulate $now $first @($second, $third)
Check ($assignments[$helper].TargetItem -eq $copper -and $assignments[$helper].NextHelperJob -eq 'TinOre and 1 more') 'a single mining worker shows the next items in its queue'
$script:ore[$copper] = 1
Simulate ($now.AddSeconds(1)) $second @($first,$third)
Check ($assignments[$helper].TargetItem -eq $copper) 'reordering eligible requirements does not interrupt a live batch'
$script:ore[$copper] = 5
Simulate ($now.AddSeconds(5)) $first @($second,$third)
Check ($assignments[$helper].TargetItem -eq $tin) 'after the amount is obtained the helper rotates to a second item'
Simulate ($now.AddSeconds(51)) $first @($second,$third)
Check ($assignments[$helper].TargetItem -eq $coal) 'time-bounded retries give other ready jobs a turn'
$third.Ready = $false
Simulate ($now.AddSeconds(52)) $third @($first,$second)
Check ($assignments[$helper].TargetItem -eq $copper) 'a blocked job yields to a ready one'
Simulate ($now.AddSeconds(53)) (Job $tin 'Combat supplies') @($first)
Check ($assignments[$helper].TargetItem -eq $tin -and !$assignments[$helper].NextHelperJob) 'previous gear work cannot override higher-priority combat supplies'
Simulate ($now.AddSeconds(54)) $null
Check ($assignments.Count -eq 0) 'no helper assignment survives removal of its objective'
Simulate ($now.AddSeconds(55)) $first @($second) $false
Check ($assignments[$helper].TargetItem -eq $copper -and !$assignments[$helper].NextHelperJob) 'the single-skill quest path skips queue rotation'
$target = $queueType.GetMethod('BatchTarget', $flags)
Check ($target.Invoke($null, @(12,30,2)) -eq 22) 'two items per action produce a ten-item batch'
Check ($target.Invoke($null, @(27,30,3)) -eq 30 -and $target.Invoke($null, @(2147483646,2147483647,2147483647)) -eq 2147483647) 'batch calculation respects the demand ceiling and integer range'

$combat = $mod.GetType($ns + 'CombatFocusAutomation', $true)
$projects = $combat.GetMethod('WantsGearProjects', $flags)
$attack = 'MelvorBase:Attack'
$defence = 'MelvorBase:Defence'
Check ($projects.Invoke($null, @($attack,$true,$true)) -and $projects.Invoke($null, @($defence,$true,$true))) 'Best gear enables optional projects for whichever combat skill is training'
Check (!$projects.Invoke($null, @($attack,$false,$true)) -and !$projects.Invoke($null, @('MelvorBase:Prayer',$true,$true))) 'Best gear off, or a support skill, makes no gear projects'
Check (!$projects.Invoke($null, @($attack,$true,$false))) 'disabling preparation stops optional projects'

# Watchdog cooldown applies to the exact worker/request pair; the real ledger selects an alternate candidate.
$wdType=$mod.GetType($ns+'HelperWatchdog',$true)
$wd=[Activator]::CreateInstance($wdType,$true)
$req1=Job $copper; $req2=Job $copper
# The fixture's uninitialized native items do not have a namespace; avoid using an artificial native Id.
$req1.TargetItem=$null; $req2.TargetItem=$null
$req1.ActionName='Gather Copper'; $req2.ActionName='Gather Copper'
$key=$wdType.GetMethod('Key',$flags).Invoke($null,@($helper,$req1))
$sample=$wdType.GetMethod('ObserveSample',$flags)
$null=$sample.Invoke($wd,@($key,$helper,'Gear upgrades',$true,$true,$false,$false,0L,0.1,1000.0,1000.0,'Idle','',$now))
Check ($sample.Invoke($wd,@($key,$helper,'Gear upgrades',$true,$true,$false,$false,0L,0.2,1000.0,1000.0,'Idle','',$now.AddSeconds(31)))) 'watchdog releases a real assignment key'
$sourceType=$mod.GetType($ns+'SupplySourceEntry',$true)
$source1=[Activator]::CreateInstance($sourceType,$true);$source1.SkillEntityId=$helper
$source2=[Activator]::CreateInstance($sourceType,$true);$source2.SkillEntityId='MelvorBase:Woodcutting'
$pullType=$mod.GetType($ns+'PullCandidate',$true)
$list=[Activator]::CreateInstance([Collections.Generic.List[int]].GetGenericTypeDefinition().MakeGenericType($pullType))
$list.Add([Activator]::CreateInstance($pullType,[object[]]@($source1,$req1,1.0)))
$list.Add([Activator]::CreateInstance($pullType,[object[]]@($source2,$req2,2.0)))
$ledgerType=$mod.GetType($ns+'SupplyLedger',$true);$ledger=[Activator]::CreateInstance($ledgerType,$true)
$ledgerType.GetMethod('Post',$flags).Invoke($ledger,@($copper,30,$list))
$allow=$wdType.GetMethod('Allows',$flags)
$filter=[Management.Automation.LanguagePrimitives]::ConvertTo({param($id,$req) [bool]$allow.Invoke($wd,@($id,$req,$now.AddSeconds(32)))}, [Func[string,int,bool]].GetGenericTypeDefinition().MakeGenericType([string],$request,[bool]))
$ledgerType.GetProperty('CandidateFilter',$flags).SetValue($ledger,$filter)
$can=[Func[string,bool]]{param($id) return $true}
$assignments.Clear();$prev=[Activator]::CreateInstance($stateType)
$ledgerType.GetMethod('Allocate',$flags).Invoke($ledger,@($assignments,$inventory,'MelvorBase:Smithing',$prev,$can))
Check (!$assignments.ContainsKey($helper) -and $assignments.ContainsKey('MelvorBase:Woodcutting')) 'real pull ledger reassigns a stalled request to another ready eligible worker'

# blocked craftsmen are demand, not an active worker; when inputs arrive the same job can pull.
$artisan = $game.GetType('GamesByMalcs.Melvor2.Components.ArtisanAction.ActiveArtisanRecipe', $true)
$blockedSource = [Activator]::CreateInstance($sourceType,$true)
$blockedSource.SkillEntityId = 'MelvorBase:Smithing'
$blockedSource.Payload = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($artisan)
$barJob = Job $coal 'Enclosure repairs' $false
$barJob.Source = $blockedSource
$barJob.ForSkillId = 'MelvorBase:Ranching'
$barJob.ForSkillName = 'Ranching'
$blockedProp = $request.GetProperty('IsBlockedCraft',$flags)
Check ($blockedProp.GetValue($barJob)) 'unready non-quest artisan job is demand-only'
function Pull-BlockedCraft($job) {
    $newLedger = [Activator]::CreateInstance($ledgerType,$true)
    $candidates = [Activator]::CreateInstance([Collections.Generic.List[int]].GetGenericTypeDefinition().MakeGenericType($pullType))
    $candidates.Add([Activator]::CreateInstance($pullType,[object[]]@($blockedSource,$job,1.0)))
    [void]$ledgerType.GetMethod('Post',$flags).Invoke($newLedger,@($coal,30,$candidates))
    $assignments.Clear()
    [void]$ledgerType.GetMethod('Allocate',$flags).Invoke($newLedger,@($assignments,$inventory,'MelvorBase:Mining',$prev,$can))
    return [bool]$assignments.ContainsKey('MelvorBase:Smithing')
}
$script:ore[$coal]=1
Check (!(Pull-BlockedCraft $barJob)) 'blocked craft never claims Smithing'
$barJob.Ready=$true
Check ((Pull-BlockedCraft $barJob)) 'ready craft claims Smithing when its inputs are available'
$barJob.Ready=$false
$barJob.Objective='Quest step'
Check (!$blockedProp.GetValue($barJob) -and (Pull-BlockedCraft $barJob)) 'preserves explicit quest workflow'
$barJob.Objective='Enclosure repairs'
$barJob.Source=$null
Check (!$blockedProp.GetValue($barJob)) 'noncraft sources keep their specialized behavior'

# Frame diagnostics record a real elapsed frame gap and reset continuity across inactive periods.
$perf=$mod.GetType($ns+'PerfMonitor',$true)
$observe=$perf.GetMethod('ObserveFrame',$flags)
$describe=$perf.GetMethod('DescribeFrames',$flags)
$observe.Invoke($null,@($true))
Start-Sleep -Milliseconds 115
$observe.Invoke($null,@($true))
Check ($describe.Invoke($null,@()) -match 'frame100\+=1') 'Frame monitor counts a 100 ms gap separately from automation work'
$observe.Invoke($null,@($false))
$observe.Invoke($null,@($true))
Check ($describe.Invoke($null,@()) -match 'frames=1 ') 'Frame monitor ignores time spent inactive'
"TOTAL $checkCount/$checkCount passed"
