param([string]$ProjectRoot='.', [string]$GameDirectory = '')
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $ProjectRoot).Path
$GameDirectory = & (Join-Path $root 'tools\Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
$dir=Join-Path ([IO.Path]::GetTempPath()) ('Melvor2-ProfileTest-'+[guid]::NewGuid().ToString('N'))
$profiles=Join-Path $dir 'profiles'
New-Item -ItemType Directory -Path $profiles -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'build/Melvor2MultiSkillMod.dll') -Destination $dir
$data=Join-Path $GameDirectory 'data_GamesByMalcs.Melvor2_windows_x86_64'
[void][Reflection.Assembly]::LoadFrom((Join-Path $data 'GamesByMalcs.Melvor2.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $root 'deps/0Harmony.dll'))
$mod=[Reflection.Assembly]::LoadFrom((Join-Path $dir 'Melvor2MultiSkillMod.dll'))
$flags=[Reflection.BindingFlags]'Static,Instance,Public,NonPublic'
$store=$mod.GetType('Melvor2MultiSkillMod.Automation.AutomationConfigStore',$true)
$controller=$mod.GetType('Melvor2MultiSkill.ModController',$true)
$count=0
function Check([bool]$pass,[string]$name){if(!$pass){throw "FAIL $name"}; $script:count++; "PASS $name"}
function Call([string]$name,[object[]]$args2){$store.GetMethod($name,$flags).Invoke($null,$args2)}
function Settings { $store.GetProperty('Settings',$flags).GetValue($null) }
function Load([string]$id) { [void](Call 'UnloadSaveProfile' @()); [void](Call 'LoadProfileForKey' @($id,'Same Name')); Settings }
function WriteJson([string]$path,[string]$json) { [IO.File]::WriteAllText($path,$json) }
function Hash([string]$path){(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
function Canonical([string]$id){Join-Path $profiles "character-$id.json"}
$globalPath=Join-Path $dir 'Melvor2MultiSkillMod.automation.json'
WriteJson $globalPath '{"AutomationEnabled":true,"FocusSkillId":"MelvorBase:Hunting","AutoSkills":{"MelvorBase:Hunting":true},"AutoSellJunk":true,"RestockHealingFood":true,"ProtectedGold":9000}'
$globalHash=Hash $globalPath
$a='0534af7d3bbb43b091abd8fdd9f5f06f'
$b='a534af7d3bbb43b091abd8fdd9f5f06f'
$c='b534af7d3bbb43b091abd8fdd9f5f06f'
$d='c534af7d3bbb43b091abd8fdd9f5f06f'
$oldA=Join-Path $profiles "$a.json"
$aliasA=Join-Path $profiles ('Local_'+$a.Substring(0,26)+'.json')
$oldB=Join-Path $profiles "$b.json"
WriteJson $oldA '{"SchemaVersion":3,"AutomationEnabled":true,"FocusSkillId":"MelvorBase:Mining","PrayerPointTarget":999,"AutoSkills":{"MelvorBase:Mining":true}}'
WriteJson $aliasA '{"SchemaVersion":3,"AutomationEnabled":true,"FocusSkillId":"MelvorBase:Smithing","PrayerPointTarget":12,"FoodStockTarget":10,"RestockHealingFood":true,"AutoSkills":{"MelvorBase:Smithing":true,"MelvorBase:Prayer":true},"SkillOptions":{"MelvorBase:Smithing":{"AllowHelper":false,"AutoLoadout":true,"UsePotions":true,"AutoEat":true}},"SkillManualTargets":{"MelvorBase:Smithing":"BEST_GP"}}'
WriteJson $oldB '{"SchemaVersion":3,"AutomationEnabled":false,"FocusSkillId":"MelvorBase:Fishing","PrayerPointTarget":66,"AutoSkills":{"MelvorBase:Fishing":true},"SkillManualTargets":{"MelvorBase:Fishing":"BEST_XP"}}'
[IO.File]::SetLastWriteTimeUtc($oldA,[datetime]::UtcNow.AddHours(-5))
[IO.File]::SetLastWriteTimeUtc($aliasA,[datetime]::UtcNow.AddHours(-2))
$oldAHash=Hash $oldA; $aliasAHash=Hash $aliasA; $oldBHash=Hash $oldB
$s=Load $a
Check ($s.FocusSkillId -eq 'MelvorBase:Smithing' -and $s.PrayerPointTarget -eq 12 -and $s.RestockHealingFood -and $s.FoodStockTarget -eq 10 -and $s.AutoSkills['MelvorBase:Prayer']) 'latest existing legacy alias wins over stale full-GUID settings'
Check ((Hash (Canonical $a)) -eq $aliasAHash -and (Hash $oldA) -eq $oldAHash -and (Hash $aliasA) -eq $aliasAHash) 'migration copies exact bytes and leaves both originals untouched'
Check ($s.CharacterDefaultsVersion -eq 0 -and $s.AutoPrepare -and $s.AutoEatEnabled -and $s.ManageCombatDarkness -and (Call 'GetManualTarget' @('MelvorBase:Smithing')) -eq 'BEST_GP' -and (Call 'AutomationRole' @('MelvorBase:Smithing')) -eq 1) 'existing settings and legacy missing-field defaults preserved'
$s=Load $b
Check (!$s.AutomationEnabled -and $s.FocusSkillId -eq 'MelvorBase:Fishing' -and $s.PrayerPointTarget -eq 66 -and (Call 'GetManualTarget' @('MelvorBase:Fishing')) -eq 'BEST_XP' -and (Hash (Canonical $b)) -eq $oldBHash) 'same-name different GUID loads separate existing settings'
$s=Load $c
Check ($s.CharacterDefaultsVersion -eq 1 -and !$s.AutomationEnabled -and !$s.MultiSkillEnabledOverride -and $null -eq $s.FocusSkillId -and $null -eq $s.CombatTrainingSkillId -and $s.AutoSkills.Count -eq 0 -and $s.SkillManualTargets.Count -eq 0 -and $s.ProtectedGold -eq 0) 'same-name new GUID starts blank and disabled instead of inheriting global configuration'
$enabledFlags=@($s.GetType().GetProperties($flags)|Where-Object {($_.PropertyType -eq [bool] -or $_.PropertyType -eq [Nullable[bool]]) -and $_.GetValue($s) -eq $true -and $_.Name -notin 'SmoothProgressBars','HoverEffects','FrostEdges','HolidayLights'})
Check ($enabledFlags.Count -eq 0 -and !$store.GetProperty('AutomationRunning',$flags).GetValue($null)) 'every top-level Boolean default off (the four purely visual Graphics options excepted)'
$passiveOn=@(foreach($obj in $s.Farming,$s.Ranching){$obj.GetType().GetProperties($flags)|Where-Object {$_.PropertyType -eq [bool] -and $_.GetValue($obj) -eq $true}})
Check ($passiveOn.Count -eq 0) 'every Farming/Ranching automation option is off'
$skills='Attack','Strength','Defence','Ranged','Magic','Prayer','Slayer','Woodcutting','Mining','Fishing','Firemaking','Cooking','Smithing','Crafting','Fletching','Runecrafting','Herblore','Hunting','Beastcrafting','Thieving','Agility','Astrology','Farming','Ranching'
foreach($skill in $skills){
 $id="MelvorBase:$skill"; $control=Call 'Controls' @($id); $role=if($skill -in 'Thieving','Farming','Ranching'){1}else{2}
 Check (!(Call 'IsSkillEnabled' @($id)) -and !(Call 'CanHelp' @($id)) -and !$control.AutoLoadout -and !$control.UsePotions -and !$control.AutoEat -and !$control.HelperOnly -and (Call 'AutomationRole' @($id)) -eq $role -and $null -eq (Call 'EffectiveMode' @($id))) "$skill disabled; preferred role=$role; cycle Auto; loadout/potions/healing off"
}
[void](Call 'SetSkillEnabled' @('MelvorBase:Smithing',$true))
Check ((Call 'CanHelp' @('MelvorBase:Smithing')) -and (Call 'AutomationRole' @('MelvorBase:Smithing')) -eq 2) 'explicit enable uses stored Train and help preference'
[void](Call 'SetSkillEnabled' @('MelvorBase:Smithing',$false))
Check (!(Call 'CanHelp' @('MelvorBase:Smithing')) -and (Call 'AutomationRole' @('MelvorBase:Smithing')) -eq 2) 'disabling blocks helper work without losing role preference'
[void](Call 'SetAutomationRole' @('MelvorBase:Smithing',0))
Check ((Call 'AutomationRole' @('MelvorBase:Smithing')) -eq 0 -and !(Call 'IsSkillEnabled' @('MelvorBase:Smithing'))) 'explicit Manual selection retained'
[void](Call 'SetManualTarget' @('MelvorBase:Smithing','BEST_GP'))
$positionType=$mod.GetType('Melvor2MultiSkillMod.Automation.PinnedSkillPosition',$true)
(Settings).FocusPlanPinPosition=[Activator]::CreateInstance($positionType,@([float]0.22,[float]0.66))
$controller.GetProperty('MultiSkillEnabled',$flags).SetValue($null,$true)
Check ($controller.GetProperty('MultiSkillEnabled',$flags).GetValue($null) -and (Settings).MultiSkillEnabledOverride) 'Multi choice is stored per character'
$s=Load $d
Check ($null -eq $s.FocusPlanPinPosition) 'new character does not inherit another pin position'
Check (!$s.AutomationEnabled -and !$controller.GetProperty('MultiSkillEnabled',$flags).GetValue($null) -and (Call 'AutomationRole' @('MelvorBase:Smithing')) -eq 2 -and $null -eq (Call 'EffectiveMode' @('MelvorBase:Smithing'))) 'another same-name new character starts clean after first new character edited'
$s=Load $c
Check ($s.FocusPlanPinPosition.X -eq [float]0.22 -and $s.FocusPlanPinPosition.Y -eq [float]0.66) 'dragged Focus pin coordinates survive profile reload'
Check ($s.MultiSkillEnabledOverride -and (Call 'GetManualTarget' @('MelvorBase:Smithing')) -eq 'BEST_GP' -and (Call 'AutomationRole' @('MelvorBase:Smithing')) -eq 0) 'edited new profile survives switching and reload'
$s=Load $a
Check ($s.FocusSkillId -eq 'MelvorBase:Smithing' -and $s.PrayerPointTarget -eq 12 -and $null -eq $s.MultiSkillEnabledOverride) 'old profile restored unchanged after new-character edits'
Check ((Hash $globalPath) -eq $globalHash -and (Hash $oldA) -eq $oldAHash -and (Hash $aliasA) -eq $aliasAHash -and (Hash $oldB) -eq $oldBHash) 'global and all existing legacy files byte-identical after profile switches'
$collision=$a.Substring(0,26)+'ffffff'
$s=Load $collision
Check ($s.CharacterDefaultsVersion -eq 1 -and !$s.AutomationEnabled -and $null -eq $s.FocusSkillId -and $store.GetProperty('ConfigLoadWarning',$flags).GetValue($null) -match 'ambiguous') 'deliberately colliding truncated GUID prefix cannot inherit another character'
$only='123456789abc43b091abd8fdd9f5f06f'
$onlyAlias=Join-Path $profiles ('Local_'+$only.Substring(0,26)+'.json')
WriteJson $onlyAlias '{"SchemaVersion":3,"AutomationEnabled":true,"FocusSkillId":"MelvorBase:Agility"}'
$onlyHash=Hash $onlyAlias
$s=Load $only
Check ($s.AutomationEnabled -and $s.FocusSkillId -eq 'MelvorBase:Agility' -and (Hash (Canonical $only)) -eq $onlyHash) 'source-prefixed-only historical settings preserved'
$corrupt='345678901abc43b091abd8fdd9f5f06f'
$corruptPath=Canonical $corrupt
WriteJson $corruptPath '{invalid json'
$corruptHash=Hash $corruptPath
$s=Load $corrupt
[void](Call 'Save' @())
Check (!$s.AutomationEnabled -and $store.GetProperty('DeferAutoOverwrite',$flags).GetValue($null) -and (Hash $corruptPath) -eq $corruptHash) 'corrupt identified profile fails closed, preserving original bytes'
[void](Call 'UnloadSaveProfile' @())
Check ((Hash $globalPath) -eq $globalHash) 'no global configuration modifications'

# Legacy BuryBonesForPrayer / AutoBurnBlessedFuel migration into AutoRefillPrayer
$legacyBothOff = Join-Path $profiles '456789012abc43b091abd8fdd9f5f06f.json'
WriteJson $legacyBothOff '{"SchemaVersion":3,"BuryBonesForPrayer":false,"AutoBurnBlessedFuel":false}'
$s = Load '456789012abc43b091abd8fdd9f5f06f'
Check ($s.AutoRefillPrayer -eq $false -and !$s.BuryBonesForPrayer -and !$s.AutoBurnBlessedFuel) 'legacy both-off stays disabled after combining toggles'
$legacyOneOn = Join-Path $profiles '567890123abc43b091abd8fdd9f5f06f.json'
WriteJson $legacyOneOn '{"SchemaVersion":3,"BuryBonesForPrayer":true,"AutoBurnBlessedFuel":false}'
$s = Load '567890123abc43b091abd8fdd9f5f06f'
Check ($s.AutoRefillPrayer -eq $true -and $s.BuryBonesForPrayer -and $s.AutoBurnBlessedFuel) 'legacy enabled bury enables unified AutoRefillPrayer for both methods'
$s.GetType().GetProperty('PrayerRefillEnabled',$flags).SetValue($s,$false)
Check ($s.AutoRefillPrayer -eq $false -and !$s.BuryBonesForPrayer -and !$s.AutoBurnBlessedFuel) 'unified toggle turns off both bone burial and blessed fuel'
[void](Call 'UnloadSaveProfile' @())
"TOTAL $count/$count passed"

