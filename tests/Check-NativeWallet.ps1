param(
    [string]$ProjectRoot = '.',
    [string]$GameDirectory = ''
)
$ErrorActionPreference = 'Stop'
$GameDirectory = & (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
$project = (Resolve-Path -LiteralPath $ProjectRoot).Path
$data = Join-Path $GameDirectory 'data_GamesByMalcs.Melvor2_windows_x86_64'
$caseDir = Join-Path ([IO.Path]::GetTempPath()) ('MelvorWalletSmoke-' + [guid]::NewGuid().ToString('N'))
New-Item -Path $caseDir -ItemType Directory | Out-Null
$candidate = Join-Path $caseDir 'Melvor2MultiSkillMod.dll'
Copy-Item -LiteralPath (Join-Path $project 'build\Melvor2MultiSkillMod.dll') -Destination $candidate
$legacy = '{"AutoSkills":{"MelvorBase:Thieving":true},"SkillManualTargets":{"MelvorBase:Thieving":"BEST_XP"},"FarmingAutoCompostPlant":false,"RanchingAutoRebuy":false,"GpLedger":{"Day":"2026-11-29","Amounts":{"MelvorBase:Agility":10000}},"SkillOptions":{"MelvorBase:Agility":{"DailyGpLimit":0}}}'
Set-Content -LiteralPath (Join-Path $caseDir 'Melvor2MultiSkillMod.automation.json') -Value $legacy -Encoding utf8

Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Collections;
using System.Reflection;
using System.Runtime.Loader;

public class MelvorTestWallet : DispatchProxy
{
    public long Balance = 10000;
    public static void ResolveFrom(string folder)
    {
        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            string path = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(path) ? ctx.LoadFromAssemblyPath(path) : null;
        };
    }
    protected override object Invoke(MethodInfo method, object[] args)
    {
        return method.Name switch
        {
            "GetQuantity" => Balance,
            "AddQuantity" => Balance += (long)args[1],
            "IsTransactionValid" => Enum.ToObject(method.ReturnType, Balance >= 0 ? 0 : 1),
            _ => throw new NotSupportedException(method.Name)
        };
    }
}
public class MelvorTestInventory : DispatchProxy
{
    public int Quantity = 20;
    protected override object Invoke(MethodInfo method, object[] args)
    {
        if (method.Name == "GetQuantity") return Quantity;
        if (method.Name == "IsTransactionValid") return Enum.ToObject(method.ReturnType, 0);
        if (method.Name == "RemoveQuantity")
        {
            int requested = args.Length == 2 ? (int)args[1] : (int)args[0].GetType().GetProperty("Quantity").GetValue(args[0]);
            int removed = Math.Min(Quantity, requested);
            Quantity -= removed;
            return removed;
        }
        throw new NotSupportedException(method.Name);
    }
}
'@

[MelvorTestWallet]::ResolveFrom($data)
$game = [Reflection.Assembly]::LoadFrom((Join-Path $data 'GamesByMalcs.Melvor2.dll'))
$harmonyAssembly = [Reflection.Assembly]::LoadFrom((Join-Path $project 'deps\0Harmony.dll'))
$mod = [Reflection.Assembly]::LoadFrom($candidate)
$automation = $mod.GetType('Melvor2MultiSkillMod.Automation.AutomationConfigStore', $true)
$budget = $mod.GetType('Melvor2MultiSkillMod.Automation.AutomationBudget', $true)
$flags = [Reflection.BindingFlags]'Static,Public,NonPublic'
$cfg = $automation.GetProperty('Settings', $flags).GetValue($null)
$cfg.ProtectedGold = 5000L
$cfg.AutomationEnabled = $true
$currency = $game.GetType('GamesByMalcs.Melvor2.Data.Currencies.Currency', $true)
$gp = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($currency)
$currency.BaseType.GetField('<LocalId>k__BackingField', [Reflection.BindingFlags]'NonPublic,Instance').SetValue($gp, 'GoldPieces')
$walletType = $game.GetType('GamesByMalcs.Melvor2.Components.CurrencyWallets.ICurrencyWallet', $true)
$wallet = [Reflection.DispatchProxy]::Create($walletType, [MelvorTestWallet])
$transactionType = $game.GetType('GamesByMalcs.Melvor2.Components.CurrencyWallets.WalletTransaction', $true)
$quantityType = $game.GetType('GamesByMalcs.Melvor2.Data.Currencies.CurrencyQuantity', $true)
$enter = $budget.GetMethod('Enter', $flags)
$harmony = [Activator]::CreateInstance($harmonyAssembly.GetType('HarmonyLib.Harmony', $true), @('local.melvor.wallet.fixture'))
try {
    [void]$budget.GetMethod('Install', $flags).Invoke($null, @($harmony))
} catch { throw $_.Exception.GetBaseException() }

$count = 0
function Check([bool]$condition, [string]$message) {
    if (-not $condition) { throw "FAIL $message" }
    $script:count += 1
    Write-Output "PASS $message"
}

Check ($cfg.AutomationEnabled -eq $true -and !$cfg.Farming.Compost -and !$cfg.Ranching.BuyAnimals) 'legacy configuration loads into the new controls'
$controller = $mod.GetType('Melvor2MultiSkill.ModController', $true)
$controller.GetProperty('MultiSkillEnabled', $flags).SetValue($null, $false)
Check ($automation.GetProperty('AutomationRunning', $flags).GetValue($null) -eq $true) 'turning off multitasking leaves automation enabled'
$assign = $automation.GetMethod('SetAssignments', $flags)
$setMode = $automation.GetMethod('SetManualTarget', $flags)
$readMode = $automation.GetMethod('GetManualTarget', $flags)
$helperId = 'MelvorBase:Mining'
$cfg.AutoSkills[$helperId] = $true
$cfg.SkillManualTargets[$helperId] = 'BEST_XP'
[void]$assign.Invoke($null, [object[]]@(,([string[]]@($helperId))))
[void]$setMode.Invoke($null, @($helperId,'BEST_GP'))
Check ($readMode.Invoke($null, @($helperId)) -eq 'BEST_XP') 'an assigned helper cannot change its saved cycle'
[void]$assign.Invoke($null, [object[]]@(,([string[]]@())))
[void]$setMode.Invoke($null, @($helperId,'BEST_GP'))
Check ($readMode.Invoke($null, @($helperId)) -eq 'BEST_GP') 'a released helper can change its cycle again'
$thievingId = 'MelvorBase:Thieving'
$canTrain = $automation.GetMethod('CanRunIndependently', $flags)
$canHelp = $automation.GetMethod('CanHelp', $flags)
$oldFocus = $cfg.FocusSkillId
$cfg.FocusSkillId = 'MelvorBase:Farming'
Check ($canTrain.Invoke($null, @($thievingId)) -and !$canHelp.Invoke($null, @($thievingId))) 'enabled Thieving trains on its own and can never be taken over as a helper'
$cfg.FocusSkillId = $thievingId
Check ($canTrain.Invoke($null, @($thievingId)) -and $readMode.Invoke($null, @($thievingId)) -eq 'BEST_XP') 'Thieving focus uses its saved skill cycle'
$cfg.FocusSkillId = $oldFocus
$cfg.SkillManualTargets['MelvorBase:Attack'] = 'BEST_GP'
Check ($null -eq $readMode.Invoke($null, @('MelvorBase:Attack'))) 'legacy combat cycle values do not affect training'
$cfg.AutoSkills['MelvorBase:Hitpoints'] = $true
Check (!$automation.GetMethod('IsSkillEnabled',$flags).Invoke($null,@('MelvorBase:Hitpoints'))) 'a legacy Hitpoints opt-in cannot start combat'
$focus = $cfg.FocusSkillId
[void]$automation.GetMethod('ToggleFocusSkill',$flags).Invoke($null,@('MelvorBase:Hitpoints',$true))
Check ($cfg.FocusSkillId -eq $focus) 'Hitpoints cannot replace the selected focus'


function Debit([long]$amount) {
    $tx = [Activator]::CreateInstance($transactionType, [object[]]@($wallet))
    $qty = [Activator]::CreateInstance($quantityType, [object[]]@($gp, $amount))
    $tx.Remove($qty)
    return $tx.Execute().ToString()
}
function SpendingScope([string]$skill, [long]$hold = 0, [bool]$selected = $false, [bool]$upgrade = $false) {
    $enter.Invoke($null, [object[]]@($skill, $hold, $selected, $upgrade))
}
$use = SpendingScope 'MelvorBase:Agility'
try {
    Check ((Debit 1800) -eq 'Success' -and (Debit 3000) -eq 'Success' -and $wallet.Balance -eq 5200) 'repeated action charges have no daily cap'
    Check ((Debit 201) -eq 'CantAfford' -and $wallet.Balance -eq 5200) 'ordinary spending preserves the global floor'
}
finally { $use.Dispose() }
Check ((Debit 300) -eq 'Success' -and $wallet.Balance -eq 4900) 'manual spending remains independent'
$spent = $budget.GetMethod('GetSessionSpending',$flags)
Check ($spent.Invoke($null,@($wallet,'MelvorBase:Agility')) -eq 4800L) 'session debits count only successful scoped expenses'
Check ($spent.Invoke($null,@($wallet,'MelvorBase:Thieving')) -eq 0L) 'per-skill accounting keeps Thieving separate'
$otherWallet = [Reflection.DispatchProxy]::Create($walletType, [MelvorTestWallet])
Check ($spent.Invoke($null,@($otherWallet,'MelvorBase:Agility')) -eq 0L) 'per-wallet accounting keeps different saves separate'
$wallet.Balance = 8700
$use = SpendingScope 'MelvorBase:Cooking' 8200
try {
    Check ((Debit 501) -eq 'CantAfford' -and (Debit 500) -eq 'Success' -and $wallet.Balance -eq 8200) 'training spends only GP above the selected upgrade reserve'
}
finally { $use.Dispose() }
$use = SpendingScope 'MelvorBase:Smithing' 8200 $true
try { Check ((Debit 8199) -eq 'Success' -and $wallet.Balance -eq 1) 'chosen upgrade uses held GP and bypasses the floor by default' }
finally { $use.Dispose() }

$wallet.Balance = 8700
$cfg.ApplyGoldFloorToUpgrades = $true
$use = SpendingScope 'MelvorBase:Smithing' 8200 $true
try {
    Check ((Debit 3701) -eq 'CantAfford' -and (Debit 3700) -eq 'Success' -and $wallet.Balance -eq 5000) 'dedicated toggle protects the floor during upgrade purchases'
}
finally { $use.Dispose() }
Check ($budget.GetMethod('UpgradeReserve', $flags).Invoke($null, @(8200L)) -eq 13200L) 'price plus floor remains reserved with the toggle on'
$cfg.ApplyGoldFloorToUpgrades = $false
$cfg.Ranching.AllowGold = $false
$use = SpendingScope 'MelvorBase:Ranching' 0 $true
try { Check ((Debit 1) -eq 'CantAfford') 'the Ranching GP switch gates even a focused upgrade' }
finally { $use.Dispose() }
$cfg.Ranching.AllowGold = $true
$use = SpendingScope 'MelvorBase:Ranching' 2000 $false $true
try {
    Check ((Debit 3001) -eq 'CantAfford' -and (Debit 3000) -eq 'Success') 'a passive upgrade can bypass the floor while preserving another upgrade reserve'
}
finally { $use.Dispose() }
$automation.GetMethod('Save', $flags).Invoke($null, @())
$config = Get-Content -LiteralPath (Join-Path $caseDir 'Melvor2MultiSkillMod.automation.json') -Raw
Check ($config -notmatch 'GpLedger|DailyGpLimit') 'obsolete daily settings are retired after saving'

$inventoryType = $game.GetType('GamesByMalcs.Melvor2.Components.Inventories.IInventory', $true)
$inventory = [Reflection.DispatchProxy]::Create($inventoryType, [MelvorTestInventory])
$itemType = $game.GetType('GamesByMalcs.Melvor2.Data.Items.Item', $true)
$item = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($itemType)
$itemType.BaseType.GetField('<LocalId>k__BackingField', [Reflection.BindingFlags]'NonPublic,Instance').SetValue($item, 'TestOre')
$inventoryTx = $game.GetType('GamesByMalcs.Melvor2.Components.Inventories.InventoryTransaction', $true)
$typeArgs = $budget.GetMethod('ProtectItems', $flags).GetParameters()[1].ParameterType.GetGenericArguments()
$reserveType = [type]'System.Collections.Generic.Dictionary`2'
$reserved = [Activator]::CreateInstance($reserveType.MakeGenericType($typeArgs))
$reserved.Add($item, 12)
$budget.GetMethod('ProtectItems', $flags).Invoke($null, @($inventory, $reserved))
function SpendOre([int[]]$quantities) {
    $tx = [Activator]::CreateInstance($inventoryTx, [object[]]@($inventory))
    foreach ($part in $quantities) { $tx.Remove($item, $part) }
    return $tx.Execute().ToString()
}
$cfg.KeepOneInBank = $true
$use = SpendingScope 'MelvorBase:Smithing'
try {
    Check ((SpendOre @(4,4)) -eq 'CantAfford' -and $inventory.Quantity -eq 20) 'combined training costs cannot touch the upgrade material hold or Keep 1'
    Check ((SpendOre @(4,3)) -eq 'Success' -and $inventory.Quantity -eq 13) 'training can still consume surplus of held materials'
}
finally { $use.Dispose() }
$use = SpendingScope 'MelvorBase:Smithing' 0 $true
try { Check ((SpendOre @(12)) -eq 'Success' -and $inventory.Quantity -eq 1) 'the chosen upgrade consumes the reserved item quantity' }
finally { $use.Dispose() }
$reserved.Clear()
$inventory.Quantity = 20
$use = SpendingScope 'MelvorBase:Smithing'
try { Check ((SpendOre @(15)) -eq 'Success' -and $inventory.Quantity -eq 5) 'clearing a reservation restores normal training costs' }
finally { $use.Dispose() }

# one reservation mechanism for starter logs, quest stock, and spare GP.
$ranchHold = [Activator]::CreateInstance($reserveType.MakeGenericType($typeArgs))
$questHold = [Activator]::CreateInstance($reserveType.MakeGenericType($typeArgs))
$ranchHold.Add($item, 12)
$questHold.Add($item, 3)
$reserved.Clear()
$reserved.Add($item,15)
$priority = $budget.GetMethod('SetPriorityReserves', $flags)
$priority.Invoke($null, @($inventory,$ranchHold,$questHold,1000L,2000L,$false))
$inventory.Quantity = 20
$cfg.KeepOneInBank = $true
$priorFocus = $cfg.FocusSkillId
$cfg.FocusSkillId = $null
$use = SpendingScope 'MelvorBase:Smithing' 0 $true
try { Check ((SpendOre @(5)) -eq 'CantAfford' -and $inventory.Quantity -eq 20) 'non-focus shop upgrades cannot consume Ranching starter materials' }
finally { $use.Dispose(); $cfg.FocusSkillId = $priorFocus }
$use = SpendingScope 'MelvorBase:Firemaking'
try {
    Check ((SpendOre @(5)) -eq 'CantAfford' -and $inventory.Quantity -eq 20) 'Firemaking cannot consume Ranching starter logs or quest stock'
    Check ((SpendOre @(4)) -eq 'Success' -and $inventory.Quantity -eq 16) 'Firemaking may consume only surplus logs'
} finally { $use.Dispose() }
$use = SpendingScope 'MelvorBase:Ranching' 0 $false $true
try { Check ((SpendOre @(12)) -eq 'Success' -and $inventory.Quantity -eq 4) 'Ranching consumes its own hold, leaving quest supplies and Keep 1' }
finally { $use.Dispose() }
$cfg.ProtectedGold = 5000L
$cfg.ApplyGoldFloorToUpgrades = $false
$wallet.Balance = 12000L
$use = SpendingScope 'MelvorBase:Ranching' 4000
try {
    Check ((Debit 1001) -eq 'CantAfford' -and (Debit 1000) -eq 'Success') 'animal purchases use only GP spare after floor, goal and Ranching reserves'
} finally { $use.Dispose() }
$wallet.Balance = 12000L
$use = SpendingScope 'MelvorBase:CompletionLog' 4000
try { Check ((Debit 1001) -eq 'CantAfford' -and (Debit 1000) -eq 'Success') 'Completion Log purchases obey the same spare GP limit' }
finally { $use.Dispose() }
$ranchHold.Clear()
$questHold.Clear()
$reserved.Clear()
$priority.Invoke($null, @($inventory,$ranchHold,$questHold,0L,0L,$false))
$inventory.Quantity = 20
$use = SpendingScope 'MelvorBase:Fletching'
try { Check ((SpendOre @(12)) -eq 'Success') 'releasing a completed investment restores log spending' }
finally { $use.Dispose() }

$combat = $mod.GetType('Melvor2MultiSkillMod.Automation.CombatFocusAutomation', $true)
$pick = $combat.GetMethod('SelectTrainingSkill', $flags)
$attack = 'MelvorBase:Attack'
$ranged = 'MelvorBase:Ranged'
$prayer = 'MelvorBase:Prayer'
$hitpoints = 'MelvorBase:Hitpoints'
Check ($pick.Invoke($null, [object[]]@($ranged,$prayer,[string[]]@($attack,$ranged,$prayer))) -eq $ranged) 'a primary combat choice survives enabled alternatives and Prayer focus'
Check ($pick.Invoke($null, [object[]]@($ranged,$null,[string[]]@($attack))) -eq $ranged) 'a disabled selected primary cannot silently switch'
Check ($null -eq $pick.Invoke($null, [object[]]@($null,$prayer,[string[]]@($prayer,$hitpoints)))) 'support skills alone do not start a training style'
# Native quest states determine the visible current work, independently of the order of records.
$allFlags = [Reflection.BindingFlags]'Public,NonPublic,Instance,Static'
$qbase = 'GamesByMalcs.Melvor2.Entities.Quests.'
$questType = $game.GetType($qbase + 'ActiveQuest', $true)
$stepType = $game.GetType($qbase + 'ActiveQuestStep', $true)
$taskType = $game.GetType($qbase + 'ActiveQuestTask', $true)
$states = $game.GetType($qbase + 'QuestStepState', $true)
function Slot([type]$type, [string]$state, [string]$visibleField, [bool]$visible) {
    $slot = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($type)
    $type.GetField('_state', $allFlags).SetValue($slot, [Enum]::Parse($states, $state))
    $type.GetField($visibleField, $allFlags).SetValue($slot, $visible)
    return $slot
}
$quest = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($questType)
$oldStep = Slot $stepType Complete '_stepVisible' $true
$current = Slot $stepType Active '_stepVisible' $true
$next = Slot $stepType Inactive '_stepVisible' $true
$stepListType = [System.Collections.Generic.List[int]].GetGenericTypeDefinition().MakeGenericType(@($stepType))
$stepList = [Activator]::CreateInstance($stepListType)
$stepList.Add($oldStep)
$stepList.Add($current)
$stepList.Add($next)
$readOnly = $questType.GetProperty('ActiveSteps').PropertyType
$questType.GetField('<ActiveSteps>k__BackingField', $allFlags).SetValue($quest,
    [Activator]::CreateInstance($readOnly, [object[]]@(,$stepList)))
$taskList = [Array]::CreateInstance($taskType, 3)
$taskList[0] = Slot $taskType Complete '_taskVisible' $true
$taskList[1] = Slot $taskType Active '_taskVisible' $false
$taskList[2] = Slot $taskType Active '_taskVisible' $true
$stepType.GetField('<ActiveTasks>k__BackingField', $allFlags).SetValue($current, $taskList)
$questFocus = $mod.GetType('Melvor2MultiSkillMod.Automation.QuestFocus', $true)
$readStep = $questFocus.GetMethod('CurrentStep', $flags)
$readTask = $questFocus.GetMethod('CurrentTask', $flags)
Check ([object]::ReferenceEquals($readStep.Invoke($null, @($quest)), $current)) 'the focus panel selects only the native visible active quest step'
Check ([object]::ReferenceEquals($readTask.Invoke($null, @($current)), $taskList[2])) 'completed and hidden quest tasks are skipped'
$stepType.GetField('_state', $allFlags).SetValue($current, [Enum]::Parse($states, 'Complete'))
$stepType.GetField('_state', $allFlags).SetValue($next, [Enum]::Parse($states, 'Active'))
Check ([object]::ReferenceEquals($readStep.Invoke($null, @($quest)), $next)) 'the next native quest step is read after completion'
$componentType = $game.GetType($qbase + 'QuestsComponent', $true)
Check ($null -ne $componentType.GetMethod('ExecuteTaskCosts', $allFlags) -and $null -ne $componentType.GetMethod('ClaimRewards', $allFlags)) 'quest turn-ins and claiming use distinct native operations'
$font = $mod.GetManifestResourceStream('Melvor2MultiSkill.GeistMono.ttf')
$notice = $mod.GetManifestResourceStream('Melvor2MultiSkill.GeistMono-OFL.txt')
try {
    Check ($font.Length -gt 100000 -and $font.ReadByte() -eq 0 -and $font.ReadByte() -eq 1) 'native assembly embeds the TrueType asset'
    $reader = [IO.StreamReader]::new($notice)
    Check ($reader.ReadToEnd().Contains('SIL OPEN FONT LICENSE Version 1.1')) 'native assembly includes the exact license notice'
}
finally {
    if ($font) { $font.Dispose() }
    if ($notice) { $notice.Dispose() }
}
$metricsType = $mod.GetType('Melvor2MultiSkillMod.Automation.ProductionMetrics',$true)
$metrics = [Activator]::CreateInstance($metricsType,$true)
$observeWallet = $metricsType.GetMethod('ObserveWallet',$allFlags)
$walletRate = $metricsType.GetMethod('WalletGoldRate',$allFlags)
$t = [DateTime]::UtcNow
for($i=0;$i -le 12;$i++) { $observeWallet.Invoke($metrics,@([long](1000+100*$i),$t.AddSeconds(10*$i))) }
Check ([Math]::Abs([double]$walletRate.Invoke($metrics,@($t.AddSeconds(120))) - 36000) -lt 1) 'whole-wallet observed GP growth measures income without an assigned funder'
Check ([double]$walletRate.Invoke($metrics,@($t.AddSeconds(180))) -eq 0) 'stale wallet samples never promise a countdown'
$prevFocus1215 = $cfg.FocusSkillId
$cfg.FocusSkillId = 'MelvorBase:Smithing'
$priority.Invoke($null, @($inventory, $ranchHold, $questHold, 1000L, 2000L, $false))
try {
    $priorMethod = $budget.GetMethod('PrioritizedGoldHold', $flags)
    Check ($priorMethod.Invoke($null, @('MelvorBase:Smithing', 5000L)) -eq 6000L) 'PrioritizedGoldHold counts Quest and BankSpace holds for Focus while letting Focus use optional Ranching hold'
    Check ($priorMethod.Invoke($null, @('MelvorBase:Quests', 5000L)) -eq 5000L) 'PrioritizedGoldHold keeps BankSpace ahead of Quests without double-counting Quest hold'
    Check ($priorMethod.Invoke($null, @($null, 5000L)) -eq 8000L) 'PrioritizedGoldHold sums Quest, Ranching, and BankSpace holds when un-focused'
} finally {
    $priority.Invoke($null, @($inventory, $ranchHold, $questHold, 0L, 0L, $false))
    $cfg.FocusSkillId = $prevFocus1215
}
# real transaction hooks, with a Focus reserve nested around starter spending.
$cfg.FocusSkillId = 'MelvorBase:Smithing'
$cfg.Ranching.AllowGold = $true
$cfg.ProtectedGold = 0L
$cfg.ApplyGoldFloorToUpgrades = $false
$starter = $budget.GetMethod('EnterStarter',$flags)
$wallet.Balance = 7000L
$outer = SpendingScope 'MelvorBase:Ranching' 15000
try {
    $scope = $starter.Invoke($null,@('MelvorBase:Ranching'))
    try { Check ((Debit 5000) -eq 'Success' -and $wallet.Balance -eq 2000L) 'starter Land1 costs 5000 GP despite 15000 Focus hold' }
    finally { $scope.Dispose() }
    $wallet.Balance = 13000L
    Check ((Debit 13000) -eq 'CantAfford') 'ordinary animal purchase respects the Focus hold'
    $scope = $starter.Invoke($null,@('MelvorBase:Ranching'))
    try {
        $cfg.Ranching.AllowGold = $false
        Check ((Debit 13000) -eq 'CantAfford') 'starter cannot bypass AllowGold'
        $cfg.Ranching.AllowGold = $true
        $cfg.ProtectedGold = 1L
        $cfg.ApplyGoldFloorToUpgrades = $true
        Check ((Debit 13000) -eq 'CantAfford') 'starter respects configured upgrade floor'
        $cfg.ProtectedGold = 0L
        Check ((Debit 13000) -eq 'Success' -and $wallet.Balance -eq 0L) 'first Sheep costs exactly 13000 GP despite 15000 Focus hold'
    } finally { $scope.Dispose() }
} finally { $outer.Dispose() }
$wallet.Balance = 15000L
$priority.Invoke($null,@($inventory,$ranchHold,$questHold,1000L,5000L,$true))
$use = SpendingScope 'MelvorBase:Smithing' 15000 $true
try {
    Check ((Debit 15000) -eq 'CantAfford' -and (Debit 9000) -eq 'Success') 'Focus cannot consume mandatory Ranch starter or Quest GP'
    Check ($priorMethod.Invoke($null,@('MelvorBase:Smithing',2000L)) -eq 8000L) 'HUD reserve includes mandatory starter GP exactly once'
} finally { $use.Dispose() }
$priority.Invoke($null,@($inventory,$ranchHold,$questHold,0L,0L,$false))
# A planned subsequent animal may spend its own hold exactly once, not the Focus hold or floor.
$cfg.ProtectedGold = 1000L
$cfg.ApplyGoldFloorToUpgrades = $false
$priority.Invoke($null,@($inventory,$ranchHold,$questHold,0L,13000L,$false))
$wallet.Balance = 29000L
$use = SpendingScope 'MelvorBase:Ranching' 15000
try {
    Check ((Debit 13000) -eq 'CantAfford') 'feed and unrelated animal spending preserve the planned animal hold'
    $animalScope = $budget.GetMethod('EnterRanchAnimal',$flags).Invoke($null,@('MelvorBase:Ranching',15000L))
    try {
        Check ((Debit 13001) -eq 'CantAfford' -and (Debit 13000) -eq 'Success' -and $wallet.Balance -eq 16000L) 'planned later animal uses its own hold once and leaves Focus reserve plus configured floor'
    } finally {$animalScope.Dispose()}
} finally {$use.Dispose()}
$priority.Invoke($null,@($inventory,$ranchHold,$questHold,0L,0L,$false))

# queued project GP protects discretionary spending but does not block the ranch owner.
$setQueued = $budget.GetMethod('SetQueuedGold',$flags)
$setQueued.Invoke($null,@(5000L))
$cfg.FocusSkillId = $null
$cfg.ProtectedGold = 1000L
$wallet.Balance = 8000L
$use = SpendingScope 'MelvorBase:Smithing'
try {
    Check ((Debit 2001) -eq 'CantAfford' -and (Debit 2000) -eq 'Success') 'ordinary spending preserves queued gear GP plus protected floor'
} finally {$use.Dispose()}
$wallet.Balance = 8000L
$use = SpendingScope 'MelvorBase:Ranching' 0 $false $true
try { Check ((Debit 5000) -eq 'Success') 'no-focus Ranch expansion outranks future gear GP' }
finally {$use.Dispose()}
$wallet.Balance = 8000L
$gear = $budget.GetMethod('EnterGearUpgrade',$flags).Invoke($null,@('MelvorBase:Defence',0L,$item,5000L))
try { Check ((Debit 5000) -eq 'Success') 'selected gear project spends its own held GP' }
finally {$gear.Dispose()}
$setQueued.Invoke($null,@(0L))
# hard native transaction guard protects additional queued materials.
$reserved.Clear()
$inventory.Quantity = 20
$fnType = [Func[string,int,int,int]].GetGenericTypeDefinition().MakeGenericType([string],$item.GetType(),$item.GetType(),[int])
$fn = [Management.Automation.LanguagePrimitives]::ConvertTo({param($skill,$i,$project) if ($null -ne $project) {return 0}; return 12},$fnType)
$budget.GetMethod('ProtectAdditionalItems',$flags).Invoke($null,@($inventory,$fn))
$use = SpendingScope 'MelvorBase:Smithing'
try { Check ((SpendOre @(8)) -eq 'CantAfford' -and (SpendOre @(7)) -eq 'Success') 'native recipe debit cannot touch queued gear reserve and kept copy' }
finally {$use.Dispose()}
$use = $budget.GetMethod('EnterGearUpgrade',$flags).Invoke($null,@('MelvorBase:Defence',0L,$item,0L))
try { Check ((SpendOre @(12)) -eq 'Success' -and $inventory.Quantity -eq 1) 'owning gear project can consume its own allocation' }
finally {$use.Dispose()}

$materialSale = $mod.GetType('Melvor2MultiSkillMod.Automation.AutoSellPlanner',$true).GetMethod('MaterialSaleQuantity',$flags)
Check ($materialSale.Invoke($null,@(1500,1,0L,-1)) -eq 0) 'unset or malformed material retention fails closed'
Check ($materialSale.Invoke($null,@(1500,1,200L,1000)) -eq 300) 'explicitly allowed excess material retains chosen stock plus every active reservation'
Check ($materialSale.Invoke($null,@(1,1,0L,0)) -eq 0) 'explicit zero retention still honors Keep One'
Check ($materialSale.Invoke($null,@(2147483647,1,2147483647L,100)) -eq 0) 'very large holds never overflow into a sale'
$canHelp = $automation.GetMethod('CanHelp',$flags)
$canGear = $automation.GetMethod('CanHelpGear',$flags)
$null = $automation.GetMethod('SetSkillEnabled',$flags).Invoke($null,@('MelvorBase:Farming',$true))
$cfg.CombatBestGear = $false; $cfg.AutoPrepare = $true
Check (!$canHelp.Invoke($null,@('MelvorBase:Farming')) -and !$canGear.Invoke($null,@('MelvorBase:Farming'))) 'independent Farming is never a routine helper'
$cfg.CombatBestGear = $true
Check (!$canHelp.Invoke($null,@('MelvorBase:Farming')) -and $canGear.Invoke($null,@('MelvorBase:Farming'))) 'only explicit gear preparation permits an enabled passive gear supplier'

$wdType=$mod.GetType('Melvor2MultiSkillMod.Automation.HelperWatchdog',$true)
$wd=[Activator]::CreateInstance($wdType,$true)
$observe=$wdType.GetMethod('ObserveSample',[Reflection.BindingFlags]'Instance,NonPublic,Public')
$t=[DateTime]::new(2026,12,5,14,0,0,[DateTimeKind]::Utc)
function Sample([string]$key,[int]$sec,[bool]$ready,[bool]$eligible,[bool]$match,[bool]$finishing,[long]$delivered,[double]$progress,[double]$rate=1000) {
  [bool]$observe.Invoke($wd,@($key,'MelvorBase:Mining','Upgrade',$ready,$eligible,$match,$finishing,$delivered,$progress,$rate,1000.0,'Native action','ore',$t.AddSeconds($sec)))
}
Check (!(Sample 'wrong' 0 $true $true $false $false 0 0.1)) 'fresh assignment receives a grace window'
Check (!(Sample 'wrong' 29 $true $true $false $false 0 0.7)) 'unrelated action timer does not count as target progress'
Check (Sample 'wrong' 31 $true $true $false $false 0 0.9) 'stalled ready request releases worker after grace'
Check (!(Sample 'wrong' 32 $true $true $false $false 0 0.9)) 'retry cooldown prevents instant repeated retries'
Check (!(Sample 'wrong' 61 $true $true $false $false 0 0.9)) 'retry receives a new full grace period'
Check (!(Sample 'pending' 0 $false $true $false $false 0 0.0) -and !(Sample 'pending' 300 $false $true $false $false 0 0.0)) 'blocked material requests are not mistaken for stalls'
Check (!(Sample 'passive' 0 $true $false $false $false 0 0.0) -and !(Sample 'passive' 600 $true $false $false $false 0 0.0)) 'passive/rare/manual/quest jobs remain observe-only'
Check (!(Sample 'correct' 0 $true $true $true $false 0 0.1) -and !(Sample 'correct' 31 $true $true $true $false 0 0.7)) 'advancing correct native action is not stalled'
Check (!(Sample 'produced' 0 $true $true $false $false 0 0.1) -and !(Sample 'produced' 31 $true $true $false $false 1 0.1)) 'actual production resets watchdog independently of unrelated XP'
Check (!(Sample 'long' 0 $true $true $true $false 0 0.1 120000) -and !(Sample 'long' 179 $true $true $true $false 0 0.1 120000)) 'long native cycle receives source-scaled grace'
Check (!(Sample 'no-output' 0 $true $true $true $false 0 0.1) -and !(Sample 'no-output' 45 $true $true $true $false 0 0.4) -and (Sample 'no-output' 91 $true $true $true $false 0 0.9)) 'repeated timer movement without output eventually releases deterministic work'

$null=Sample 'rotation' 0 $true $true $false $false 0 0.0
$wdType.GetMethod('RefreshAssignmentWindow',[Reflection.BindingFlags]'Instance,NonPublic,Public').Invoke($wd,@('rotation',$t.AddSeconds(100)))
Check (!(Sample 'rotation' 100 $true $true $false $false 0 0.0)) 'returned queue job does not inherit elapsed time from its inactive period'
Write-Output "TOTAL $count/$count passed"

