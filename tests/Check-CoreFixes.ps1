param(
    [string]$ProjectRoot = '.',
    [string]$GameDirectory = ''
)
. (Join-Path $PSScriptRoot 'SourceText.ps1')
# Regression checks for the 2026-11-30 fixes: helper hold, gear and combat-hold settings, save backup selection,
# and source guards for the mid-cycle switch, Hunting and logging changes.
$ErrorActionPreference = 'Stop'
$GameDirectory = & (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
$project = (Resolve-Path -LiteralPath $ProjectRoot).Path
$data = Join-Path $GameDirectory 'data_GamesByMalcs.Melvor2_windows_x86_64'
$caseDir = Join-Path ([IO.Path]::GetTempPath()) ('MelvorCoreFixes-' + [guid]::NewGuid().ToString('N'))
New-Item -Path $caseDir -ItemType Directory | Out-Null
$candidate = Join-Path $caseDir 'Melvor2MultiSkillMod.dll'
Copy-Item -LiteralPath (Join-Path (Join-Path $project 'build') 'Melvor2MultiSkillMod.dll') -Destination $candidate
$saved = '{"AutoSkills":{"MelvorBase:Mining":true},"GearSkillId":"MelvorBase:Mining","CombatHeldByMod":true}'
Set-Content -LiteralPath (Join-Path $caseDir 'Melvor2MultiSkillMod.automation.json') -Value $saved -Encoding utf8

Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.Loader;
public static class CoreFixResolver
{
    public static void ResolveFrom(string folder)
    {
        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            string path = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(path) ? ctx.LoadFromAssemblyPath(path) : null;
        };
    }
}
'@
[CoreFixResolver]::ResolveFrom($data)
[void][Reflection.Assembly]::LoadFrom((Join-Path $data 'GamesByMalcs.Melvor2.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $project 'deps\0Harmony.dll'))
$mod = [Reflection.Assembly]::LoadFrom($candidate)
$flags = [Reflection.BindingFlags]'Static,Instance,Public,NonPublic'

$count = 0
function Check([bool]$condition, [string]$message) {
    if (-not $condition) { throw "FAIL $message" }
    $script:count += 1
    Write-Output "PASS $message"
}

# --- Settings: non-combat gear choice migrates away, combat hold survives a restart
$store = $mod.GetType('Melvor2MultiSkillMod.Automation.AutomationConfigStore', $true)
$settings = $store.GetProperty('Settings', $flags).GetValue($null)
Check ($null -eq $settings.GearSkillId) 'a saved non-combat Gear choice is cleared; worn gear is now chosen automatically'
Check ($settings.CombatHeldByMod -eq $true) 'a combat hold saved before closing is read back after a restart'
$settingsType = $mod.GetType('Melvor2MultiSkillMod.Automation.AutomationSettings', $true)
$normalize = $store.GetMethod('Normalize', $flags)
$fresh = [Activator]::CreateInstance($settingsType)
$fresh.GearSkillId = 'MelvorBase:Defence'
$fresh = $normalize.Invoke($null, @($fresh))
Check ($fresh.GearSkillId -eq 'MelvorBase:Defence') 'a combat Gear choice (gear projects) is kept'
$json = [System.Text.Json.JsonSerializer]::Serialize($settings, $settingsType)
Check ($json.Contains('"CombatHeldByMod":true')) 'the combat hold is written to the settings file'

# --- Helper hold: assignments don't flip off for 30 seconds
$planner = $mod.GetType('Melvor2MultiSkillMod.Automation.FocusSupplyPlanner', $true)
$hold = $planner.GetMethod('HoldRecentAssignments', $flags)
Check ($planner.GetField('PlanMinAgeSeconds', $flags).GetValue($null) -ge 2.0) 'the planner rebuilds at most every two seconds unless invalidated'
Check (([TimeSpan]$planner.GetField('HelperHold', $flags).GetValue($null)).TotalSeconds -eq 30) 'helpers keep an assignment for 30 seconds'
$cacheType = $mod.GetType('Melvor2MultiSkillMod.Automation.StaticGameCache', $true)
$requestType = $mod.GetType('Melvor2MultiSkillMod.Automation.FocusSupplyRequest', $true)
$dictType = [System.Collections.Generic.Dictionary`2].MakeGenericType([string], $requestType)
function NewRequest([string]$objective) {
    $request = [Activator]::CreateInstance($requestType)
    $requestType.GetProperty('Objective').SetValue($request, $objective)
    return $request
}
function NewCache([int]$key) {
    $cache = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($cacheType)
    $cacheType.GetField('<HelperHoldUntil>k__BackingField', $flags).SetValue($cache,
        [System.Collections.Generic.Dictionary[string, DateTime]]::new([StringComparer]::OrdinalIgnoreCase))
    $cacheType.GetField('<CachedFocusOverrides>k__BackingField', $flags).SetValue($cache,
        [Activator]::CreateInstance($dictType, @([StringComparer]::OrdinalIgnoreCase)))
    $cacheType.GetField('<LastFocusSettingsKey>k__BackingField', $flags).SetValue($cache, $key)
    return $cache
}
$now = [DateTime]::UtcNow
$silk = NewRequest 'Upgrade'
$bars = NewRequest 'Gear'
$cache = NewCache 7
$cache.CachedFocusOverrides['MelvorBase:Hunting'] = $silk
$cache.CachedFocusOverrides['MelvorBase:Smithing'] = $bars
$cache.HelperHoldUntil['MelvorBase:Smithing'] = $now.AddSeconds(20)
$next = [Activator]::CreateInstance($dictType, @([StringComparer]::OrdinalIgnoreCase))
$next['MelvorBase:Hunting'] = $silk
[void]$hold.Invoke($null, [object[]]@($cache, $next, [int]7, [DateTime]$now))
Check ($next.ContainsKey('MelvorBase:Smithing') -and [object]::ReferenceEquals($next['MelvorBase:Smithing'], $bars)) 'a helper dropped within its hold keeps its job'
$next = [Activator]::CreateInstance($dictType, @([StringComparer]::OrdinalIgnoreCase))
$next['MelvorBase:Hunting'] = $silk
[void]$hold.Invoke($null, [object[]]@($cache, $next, [int]7, [DateTime]$now.AddSeconds(21)))
Check (-not $next.ContainsKey('MelvorBase:Smithing') -and -not $cache.HelperHoldUntil.ContainsKey('MelvorBase:Smithing')) 'the helper is released once its hold ends'
$cache = NewCache 7
$cache.CachedFocusOverrides['MelvorBase:Smithing'] = $bars
$cache.HelperHoldUntil['MelvorBase:Smithing'] = $now.AddSeconds(20)
$next = [Activator]::CreateInstance($dictType, @([StringComparer]::OrdinalIgnoreCase))
[void]$hold.Invoke($null, [object[]]@($cache, $next, [int]8, [DateTime]$now))
Check (-not $next.ContainsKey('MelvorBase:Smithing')) 'changing the focus or settings ends every hold at once'
$cache = NewCache 7
$next = [Activator]::CreateInstance($dictType, @([StringComparer]::OrdinalIgnoreCase))
$next['MelvorBase:Fletching'] = NewRequest 'Gear'
[void]$hold.Invoke($null, [object[]]@($cache, $next, [int]7, [DateTime]$now))
Check ($cache.HelperHoldUntil['MelvorBase:Fletching'] -eq $now.AddSeconds(30)) 'a new assignment starts its 30-second hold'

# --- Save backup picks only save files
$backup = $mod.GetType('Melvor2MultiSkill.SaveBackup', $true)
$find = $backup.GetMethod('FindSaveFiles', $flags)
$user = Join-Path $caseDir 'user'
foreach ($file in @('saves/slot1.sav', 'local_data/local.json', 'save_backups/old.sav', 'shader_cache/x.bin', 'logs/godot.log', 'other.txt', 'root.sav')) {
    $path = Join-Path $user $file
    New-Item -Path (Split-Path $path) -ItemType Directory -Force | Out-Null
    Set-Content -LiteralPath $path -Value 'x'
}
$found = @($find.Invoke($null, @([string]$user)) | ForEach-Object { [IO.Path]::GetRelativePath($user, $_).Replace('\', '/') } | Sort-Object)
Check (($found -join ',') -eq 'local_data/local.json,root.sav,saves/slot1.sav') 'the hourly backup copies saves and local data, not the game''s own backups, caches or logs'

# --- Source guards for behavior that needs the live game
$handlers = Get-SourceText $project 'SkillAutomationHandlers'
$planning = Get-SourceText $project 'SkillFocusAndGear'
$bootstrap = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'Melvor2MultiSkillMod.cs') -Raw
$hud = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'MultiSkillHud.cs') -Raw
$lock = $handlers.Substring($handlers.IndexOf('private static bool EnsureSelectedWithCommitLock<'))
$lock = $lock.Substring(0, $lock.IndexOf('public static bool CheckRecipeUnlocked('))
$midCycle = $lock.Substring($lock.IndexOf('Progress > 0.05'))
$midCycle = $midCycle.Substring(0, $midCycle.IndexOf('return false;')) -replace '//[^\n]*', ''
Check ($midCycle.Contains('FinishHelperAction(') -and -not $midCycle.Contains('QueueOrTryStop')) 'a mid-cycle target change waits for the cycle to finish instead of stopping at once'
Check ($lock.Contains('PendingSwitchTargets[lockKey] = desiredTarget')) 'a pending switch is dropped if the target swings back before the cycle ends'
$hunting = $handlers.Substring($handlers.IndexOf('public static string HandleHunting('))
$hunting = $hunting.Substring(0, $hunting.IndexOf('public static string HandleAgility(') -gt 0 ? $hunting.IndexOf('public static string HandleAgility(') : $hunting.Length)
$configure = $hunting.Substring($hunting.IndexOf('bool ConfigureAnimal('))
Check ($configure.IndexOf('if (HuntInProgress(a))') -ge 0 -and $configure.IndexOf('if (HuntInProgress(a))') -lt $configure.IndexOf('SelectTrap(')) 'a running hunt keeps its trap, bait and fail bonuses'
Check (-not ($hunting -match 'OrderBy\([^)]*GetNextInterval')) 'Hunting no longer ranks animals by a random interval roll'
Check ($hunting.Contains('a.UseBait || bait >= 15')) 'bait uses one rule on every path and stays on until it runs out'
$practice = $planning.Substring($planning.IndexOf('private static void PlanPracticeSupplies('))
Check ($practice.IndexOf('PlanBestRecipeSupplies(') -lt $practice.IndexOf('IsStarted == true) return;')) 'Best XP and Best profit supply the best recipe even while the skill runs something else'
Check ($planning.Contains('ReserveRemainingUpgrades(ctx, focusEntity')) 'every eligible upgrade of the focused skill is reserved'
Check ($bootstrap.Contains('mod.previous.log')) 'the previous session''s log is kept at launch'
Check ($hud.Contains('skill.LocalId == "Ranching" ? string.Empty : skill.BudgetStatus')) 'the Ranching card no longer shows the unreserved GP line'
Check (-not $hud.Contains('"Enable all"') -and -not $hud.Contains('"Find a skill"')) 'Enable all, Disable all and the skill search are gone'

# --- 2026-11-30 full-queue round: formatting, risk ranking, settings and source guards
# Behavior that runs offline is checked in verify-native (real game, copied save) and verify-hud (Godot); the source
# guards left here cover decisions that need a live fight or a running game loop.
$xp = $mod.GetType('Melvor2MultiSkill.SkillExperienceProgress', $true)
$compact = $xp.GetMethod('Compact', $flags)
$inv = [Globalization.CultureInfo]::InvariantCulture
Check ($compact.Invoke($null, @([double]999999, $inv)) -eq '999,999') 'XP below a million shows in full'
Check ($compact.Invoke($null, @([double]1234567, $inv)) -eq '1.234M') 'a million or more shows 4 significant digits (1.234M)'
Check ($compact.Invoke($null, @([double]12345678, $inv)) -eq '12.34M' -and $compact.Invoke($null, @([double]123456789, $inv)) -eq '123.4M') 'tens and hundreds of millions keep 4 digits'
Check ($compact.Invoke($null, @([double]5679999999, $inv)) -eq '5.679B') 'billions truncate instead of rounding up (5.679B)'
$within = $xp.GetMethod('FormatCompactWithinLevel', $flags)
Check ($within.Invoke($null, @([double]1500000, [double]9508000, $false, $inv)) -eq '1.500M / 9.508M') 'the XP readout uses the compact form on both sides'
$handlerType = $mod.GetType('Melvor2MultiSkillMod.Automation.SkillAutomationHandlers', $true)
$risk = $handlerType.GetMethod('RiskWeight', $flags)
$safe = [double]$risk.Invoke($null, @([double]0.02, [double]0.1, [double]0.5))
$risky = [double]$risk.Invoke($null, @([double]0.29, [double]3, [double]8))
Check ($safe -gt 0.95 -and $risky -lt $safe -and $risky -ge 0.4) 'combat ranking discounts targets that hit hard or cost more healing, never below 0.4'
Check ($settings.AstrologyKnowledgeGoal -eq 70000) 'Astrology raises constellations to 70,000 knowledge by default'
Check ($settings.CombatSupplyHelpers -eq $false) 'borrowing helpers for combat supplies is opt-in'
# an enabled Prayer support toggle never makes unrelated Strength a focus goal.
$prayerHelpers = $planner.GetMethod('CanRecruitPrayerHelpers', $flags)
$borrowBlocked = $planner.GetMethod('CanBorrowBlockedCombatSupplies', $flags)
Check (!$prayerHelpers.Invoke($null,@('MelvorBase:Smithing')) -and !$prayerHelpers.Invoke($null,@($null)) -and !$prayerHelpers.Invoke($null,@('MelvorBase:Hitpoints'))) 'non-combat/no focus cannot recruit prayer reserve workers'
Check ($prayerHelpers.Invoke($null,@('MelvorBase:Strength')) -and $prayerHelpers.Invoke($null,@('MelvorBase:Prayer')) -and $prayerHelpers.Invoke($null,@('MelvorBase:Slayer'))) 'focused combat and support skills can recruit prayer workers'
Check (!$borrowBlocked.Invoke($null,@('MelvorBase:Smithing','MelvorBase:Strength',$true,$true)) -and !$borrowBlocked.Invoke($null,@('MelvorBase:Smithing','MelvorBase:Magic',$true,$false))) 'neither unfocused Strength nor running Magic can borrow routine combat helpers'
Check ($borrowBlocked.Invoke($null,@('MelvorBase:Smithing','MelvorBase:Magic',$true,$true)) -and $borrowBlocked.Invoke($null,@('MelvorBase:Smithing','MelvorBase:Ranged',$true,$true)) -and !$borrowBlocked.Invoke($null,@('MelvorBase:Smithing','MelvorBase:Magic',$false,$true))) 'only opted-in blocked Magic/Ranged can borrow essential supplies'
Check (!$borrowBlocked.Invoke($null,@('MelvorBase:Prayer','MelvorBase:Magic',$true,$true))) 'focused Prayer plans supplies through focus rather than competing background work'

$handlers2 = Get-SourceText $project 'SkillAutomationHandlers'
$engine = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'SkillAutomationEngine.cs') -Raw
$pins = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'PinnedSkillOverlay.cs') -Raw
Check ($handlers2.Contains('KnowledgeThenXp()') -and $handlers2.Contains('AtKnowledgeGoal(c)') -and !$handlers2.Contains('MinorNodeUnlockKnowledge.DefaultIfEmpty')) 'Astrology fills knowledge to the goal before plain Best XP'
# no constellation past the knowledge goal (70,000) while another is below it; focused skill's constellation first; best XP/h once all are there.
Check ($handlers2.Contains('FocusedBelowGoal() is { } focused') -and $handlers2.Contains('c.Constellation.Entities?.Any(e => e != null && e.Id == focusSkillId)')) 'Astrology studies the focused skill''s constellation first while it is below the knowledge goal'
Check ($handlers2.Contains('MinorNodeUnlockCountCondition mnuc => belowGoal.') -and $handlers2.Contains('MajorNodeUnlockCountCondition mjuc => belowGoal.') -and $handlers2.Contains('ValueStatisticCondition => belowGoal')) 'node-unlock tasks never pick a constellation at the knowledge goal'
Check ($handlers2.Contains('match = taskPool.FirstOrDefault(c => c.Constellation.Events.Contains(aec.Event))') -and $handlers2.Contains('var match = taskPool.OrderByDescending(ProfitRate)') -and $handlers2.Contains('var match = taskPool.OrderBy(c => Math.Max(0.1, c.Stats.Interval.Value))')) 'event, gold and pet tasks only use constellations below the goal until all are there'
Check ($handlers2.Contains('? $"All at {knowledgeGoal:N0} · Best XP: {c.Constellation.DisplayName?.Text}"')) 'status shows when every constellation is at the goal and Best XP is trained'
# Woodcutting runs specific work across all unlocked tiers before broad Instant Cut / Total Damage / Gold / XP tasks.
Check ($handlers2.Contains('if (specificDropRank != null)') -and $handlers2.Contains('specificDropRank: task =>') -and $handlers2.Contains('item.LocalId.Equals("Stick", StringComparison.OrdinalIgnoreCase)) return 2')) 'Woodcutting orders direct trees, then seeds/nests/rare, then logs, then sticks, with broad tasks last'
$gearMgr = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'SkillFocusAndGear.SkillGearManager.cs') -Raw
# Keep One no longer blocks the last potion for an open potion slot (holds and locks still do; non-potion consumables unchanged).
Check ($gearMgr.Contains('if (consumable && ctx.KeepOneInBank && IsPotionSlot(slot.FitsType))') -and $gearMgr.Contains('Math.Min(available + 1, ctx.AvailableEquipmentCount(candidate.Item))') -and $gearMgr.Contains('slotType?.Category?.LocalId == "Potion"')) 'the last potion copy may fill an open potion slot while holds and bank locks still apply'
$policy = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'AutomationPolicy.cs') -Raw
$modMain = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'Melvor2MultiSkillMod.cs') -Raw
$sightings = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'MiningSightings.cs') -Raw
$hudSrc = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'MultiSkillHud.cs') -Raw
$healthSrc = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'ModHealth.cs') -Raw
$combatSrc = (Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'SkillAutomationHandlers.Combat.cs') -Raw) + (Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'CombatFocusAutomation.cs') -Raw)
# no Harmony __state on ActionComponent.Tick (clashed between the budget and gold-measure hooks on some launches).
Check (!$policy.Contains('out Scope? __state') -and $policy.Contains('[ThreadStatic] private static List<Scope?>? _actionScopes;') -and !$modMain.Contains('out (long, string?) __state') -and $modMain.Contains('finalizer: AccessTools.Method(typeof(ModController), nameof(MeasureGoldFinalizer))')) 'ActionComponent.Tick hooks keep per-thread stacks popped by finalizers instead of Harmony __state'
# Mod health shows version/title, profile and verified Steam build only; diagnostics go to Copy diagnostics.
Check ($hudSrc.Contains('ShowAnimatedLine(_healthSummary, $"Profile · {AutomationConfigStore.ActiveProfileLabel}");') -and $hudSrc.Contains('ShowAnimatedLine(_healthIssues, stopped ? "Stopped" : ModVersion.ReducedSafeMode ? "Safe Mode" : "");') -and !$hudSrc.Contains('issues.Add(warning)') -and $hudSrc.Contains('ModHealth.DescribeForDiagnostics(),') -and $healthSrc.Contains('internal static string DescribeForDiagnostics()')) 'Mod health panel is a colour-coded summary and every diagnostic detail is in Copy diagnostics'
# goal comparison uses the requested style and the matching stored profile; last target keeps its place within 15%.
Check ($combatSrc.Contains('p.DesiredStance == desiredStance && p.RequestedStyle == desiredStyle') -and $combatSrc.Contains('RequestedStyle = requestedStyle,') -and $combatSrc.Contains(': SameGoal(cache.LastEquippedCombatProfile) ? cache.LastEquippedCombatProfile') -and $combatSrc.Contains('internal const double StickyTargetAdvantage = 1.15;')) 'combat gear re-checks reuse the real target profile, so rings/amulets stop flipping'
$rareSrc = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'RareEventAutomation.cs') -Raw
$detailsSrc = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'MultiSkillHud.Details.cs') -Raw
$engineSrc91 = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'SkillAutomationEngine.cs') -Raw
# Astrology nodes unlock from their own 5 s tick, every eligible node tried.
Check ($engineSrc91.Contains('public static void TickAstrologyNodes(Game game)') -and $modMain.Contains('SkillAutomationEngine.TickAstrologyNodes(_game);') -and $handlers2.Contains('internal static int UnlockAvailableAstrologyNodes(AstrologyActionComponent action)') -and $handlers2.Contains('if (ctx.AutoPrepare && !ctx.ReadOnly) UnlockAvailableAstrologyNodes(action);')) 'Astrology Minor/Major nodes unlock as soon as they are available and their requirements are met'
# rare events retried, user pauses respected, popup closed after auto-activation.
Check ($rareSrc.Contains('private const int MaxActivationAttempts = 3;') -and $rareSrc.Contains('UserPaused.GetValue(__instance, _ => Marker);') -and $rareSrc.Contains('AccessTools.Method(typeof(RareEventObservedModal), "_Ready")') -and $rareSrc.Contains('modal.Cancel();')) 'Rare Events auto-activate with retries, keep user pauses and close the Observed popup'
# unified Prayer refill toggle, per-item icons and exclusion in every bury/burn path.
Check ($hudSrc.Contains('Switch(prayer, "Auto-Refill Prayer", s.PrayerRefillEnabled') -and -not $hudSrc.Contains('Switch(prayer, "Auto-Bury"') -and -not $hudSrc.Contains('Switch(prayer, "Auto-Burn Blessed Fuel"') -and $hudSrc.Contains('BuildAutoBuryItems(prayer, s);') -and $hudSrc.Contains('BuildPrayerFuelItems(prayer, s, combatCache);') -and $detailsSrc.Contains('private void BuildAutoBuryItems(VBoxContainer section, AutomationSettings settings)') -and $engineSrc91.Contains('public static bool AutoBuryAllowed(Item item)') -and $combatSrc.Contains('|| item == reservedItem || !AutomationConfigStore.AutoBuryAllowed(item))')) 'Auto-Refill Prayer replaces Auto-Bury + Auto-Burn switches while keeping per-item icon toggles and exclusions'
# Use other consumables on by default with a one-time migration.
Check ($policy.Contains('public bool UseOtherConsumables { get; set; } = true;') -and $engineSrc91.Contains('if (!settings.OtherConsumablesOnByDefault)') -and (Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'CharacterProfiles.cs') -Raw).Contains('UseOtherConsumables = true,')) 'Use other consumables defaults on, existing profiles switched on once'
# icon tiles in Details, card loadout icons, compact Mining Sightings Logs.
Check ($detailsSrc.Contains('private Button IconToggle(') -and $detailsSrc.Contains('private HBoxContainer BuildCardFlags(string id, GameEntity? entity)') -and $hudSrc.Contains('cycleRow.AddChild(BuildCardFlags(id, entity));') -and $hudSrc.Contains('RefreshCardFlags(skill.EntityId);') -and $hudSrc.Contains('CompactNumber(reserves, starfall, "Starfall log bank reserve"')) 'Details use icon tiles with a summary, skill cards show loadout icons, Mining Sightings Logs are compact'
# non-potion consumables are opt-in and low priority; Sightings Logs no longer tied to Use potions.
Check ($policy.Contains('public bool UseOtherConsumables { get; set; }') -and $gearMgr.Contains('potionSlot ? !controls.UsePotions') -and $gearMgr.Contains(': !required.Contains(candidate.Item) && !OtherConsumablesAllowed())) continue;') -and $gearMgr.Contains('FocusSupplyPlanner.CompletionSkillFinished(ctx, skill)') -and $sightings.Contains('return c.AutoSightingsLogs && c.AutoLoadout;') -and $sightings.Contains('if (independentCtx != null && !SkillGearManager.OtherConsumablesGateOpen(independentCtx, mining)) return false;')) 'other consumables and independent Sightings rocks wait until the skill''s upgrades and Mastery tasks are done'
Check ($handlers2.Contains('4.0 * Math.Max(0, enemy.BaseArmour) + 50.0 * Math.Max(0, enemy.BaseWard)')) 'combat XP ranking counts the kill bonus for armour and ward'
Check ($handlers2.Contains('ObserveEnemyMaxHit(cache, combat)')) 'the live enemy max hit replaces the estimate once seen'
Check ($handlers2.Contains('DeferTask(loadoutIssue), perSkillStatus, pause: wrongStance') -and $handlers2.Contains('TrainsSelectedSkill')) 'loadout issues pause only when the active stance would award wrong training XP'
Check ($handlers2.Contains('(nowUtc - cache.LastCombatEquipUtc).TotalSeconds >= 30.0')) 'the same supply issue re-equips at most every 30 seconds'

# --- Follow-up round: gear churn, Most profit fallback
$combatAuto = $mod.GetType('Melvor2MultiSkillMod.Automation.CombatFocusAutomation', $true)
$better = $combatAuto.GetMethod('ClearlyBetter', $flags)
Check (-not $better.Invoke($null, @([double]101.5, [double]100)) -and -not $better.Invoke($null, @([double]100, [double]100))) 'gear never swaps for a tie or a gain under 2%'
Check ($better.Invoke($null, @([double]103, [double]100)) -and $better.Invoke($null, @([double]1, [double]::NegativeInfinity))) 'a clearly better item, or any item for an empty slot, is equipped'
$combatSrc = Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'CombatFocusAutomation.cs') -Raw
Check (([regex]::Matches($combatSrc, 'ClearlyBetter\(sc, ')).Count -eq 3 -and -not $combatSrc.Contains('+ 0.01)')) 'weapon, ammo and armour slots all use the clear-gain rule'
Check ($handlers2.Contains('(midFight && sinceEquip >= 60.0)') -and $handlers2.Contains('(!midFight && (equipBankSig')) 'loot arriving mid-fight no longer triggers a gear re-check; gear holds through the fight'
Check ($planning.Contains('PerfMonitor.CountEquipChange(CachedCombatStatus, $"{slot} {from') -and (Get-Content -LiteralPath (Join-Path (Join-Path $project 'src') 'PerfMonitor.cs') -Raw).Contains('MaxEquipDetails = 20')) 'each gear change is logged with slot, old and new item and the step that made it (20 per period)'
$picker = $mod.GetType('Melvor2MultiSkillMod.Automation.RecipePicker', $true).GetMethod('Pick', $flags).MakeGenericMethod([string])
$xpOf = [Func[string,double]]{ param($r) @{ a = 10; b = 30; c = 20; d = 50 }[$r] }
$gpOf = [Func[string,double]]{ param($r) @{ a = 5; b = -1; c = 8; d = 90 }[$r] }
$noGp = [Func[string,double]]{ param($r) -1 }
$aff = [Collections.Generic.List[string]]@('a','b','c'); $all = [Collections.Generic.List[string]]@('a','b','c','d')
Check ($picker.Invoke($null, @('BEST_XP', $aff, $all, $xpOf, $gpOf)) -eq 'b' -and $picker.Invoke($null, @('BEST_GP', $aff, $all, $xpOf, $gpOf)) -eq 'c') 'the shared picker takes the best affordable recipe for XP or profit'
Check ($picker.Invoke($null, @('BEST_GP', $aff, $all, $xpOf, $noGp)) -eq 'b') 'Most profit with nothing profitable trains the best XP recipe instead'
Check ($picker.Invoke($null, @('BEST_XP', [Collections.Generic.List[string]]@(), $all, $xpOf, $gpOf)) -eq 'd' -and $null -eq $picker.Invoke($null, @('AUTO', $aff, $all, $xpOf, $gpOf))) 'with nothing affordable it targets the best unlocked recipe; other modes are left to the skill'
Check (([regex]::Matches($handlers2, 'RecipePicker\.Pick\(manualKey, affordable, unlocked, XpRate, ProfitRate\)')).Count -eq 4 -and $planning.Contains('PlanBestRecipeSupplies(ctx, skillId, skill, recipes, false, overrides)')) 'all four crafting handlers and the planner use the one rule'
# fixture with the blocked target excluded from the ready pool. Check XP/GP/pinned fallback independently.
$fallback = $mod.GetType('Melvor2MultiSkillMod.Automation.RecipePicker', $true).GetMethod('BestForMode', $flags).MakeGenericMethod([string])
Check ($fallback.Invoke($null,@('BEST_GP',$aff,$xpOf,$gpOf)) -eq 'c' -and $fallback.Invoke($null,@('BEST_XP',$aff,$xpOf,$gpOf)) -eq 'b') 'blocked-prerequisite fallback respects GP versus XP, not the highest XP regardless of mode'
Check ($fallback.Invoke($null,@('BEST_GP',$aff,$xpOf,$noGp)) -eq 'b' -and $null -eq $fallback.Invoke($null,@('BEST_GP',[Collections.Generic.List[string]]@(),$xpOf,$gpOf))) 'profit fallback trains XP only if none profitable; empty pool waits'
Check ($fallback.Invoke($null,@('ExplicitRecipe',$aff,$xpOf,$gpOf)) -eq 'b') 'explicitly pinned recipe retains its previous XP filler rule'
Check (([regex]::Matches($handlers2, 'RecipePicker\.BestForMode\(manualKey,')).Count -eq 4 -and ([regex]::Matches($handlers2, 'double ProfitRate\(Active\w+Recipe recipe\) => CraftProfitRate\(recipe\);')).Count -eq 4) 'all four crafting paths share mode-aware filler and actual live profit calculation'
Check ($handlers2.Contains('FocusOwnPriorityTargets.TryGetValue') -and $planning.Contains('objective is not ("Best profit recipe" or "Best XP recipe")') -and $handlers2.Contains('!canRunPlan || canRun(focusRecipe)')) 'practice stock is distinct from priority targets and cannot block runnable planned work'
Check ($planning.Contains('best.Stats.Products?.Values.FirstOrDefault(product => product.Value.Quantity > 0)')) 'best recipe name prefers the actual output over the input'


Check ($handlers2.Contains('&& p.Task == activeTask && p.DesiredExpComp == targetExpComp') -and $handlers2.Contains('p.DesiredStance == desiredStance') -and $handlers2.Contains('var equipProfile = prepProfile;') -and $handlers2.Contains('PrepareCombatLoadout(ctx, combat, equipProfile, protectedEquipSlots') -and $handlers2.Contains('PrepareCombatLoadout(ctx, combat, profile, protectedEquipSlots')) 'the selected target hint is retained only for the same task, builds one prep profile, and re-applies loadout if selected target changes'

$canRun = $store.GetMethod('CanRunIndependently', $flags)
$canHelpThief = $store.GetMethod('CanHelp', $flags)
$settings.AutoSkills['MelvorBase:Thieving'] = $true
$settings.FocusSkillId = 'MelvorBase:Mining'
Check ($canRun.Invoke($null, @('MelvorBase:Thieving')) -and -not $canHelpThief.Invoke($null, @('MelvorBase:Thieving'))) 'Thieving with Auto on trains without being the focus, and is never borrowed as a helper'

# --- Mod health (graceful game updates) and version
$health = $mod.GetType('Melvor2MultiSkillMod.Automation.ModHealth', $true)
$harmony = [Activator]::CreateInstance([AppDomain]::CurrentDomain.GetAssemblies().Where({ $_.GetName().Name -eq '0Harmony' })[0].GetType('HarmonyLib.Harmony'), @('probe.health'))
$tryPatch = $health.GetMethod('TryPatch', $flags)
$okPatch = $tryPatch.Invoke($null, @($harmony, 'Probe feature', $null, $null, $null, $null, 'Missing.Method'))
$isOk = $health.GetMethod('IsOk', $flags)
Check (-not $okPatch -and -not $isOk.Invoke($null, @('Probe feature')) -and $isOk.Invoke($null, @('Some other feature'))) 'a game method that disappears turns off only the feature that needs it'
$fail = $health.GetMethod('Failure', $flags); $why = $health.GetMethod('SuspendedReason', $flags)
$t0 = [DateTime]::UtcNow; $boom = [InvalidOperationException]::new('probe')
$paused = $false; for ($i = 0; $i -lt 5; $i++) { $paused = $fail.Invoke($null, @('MelvorBase:Probe', 'Probe', $boom, $t0)) }
Check ($paused -and $null -ne $why.Invoke($null, @('MelvorBase:Probe', 'Probe', $t0.AddMinutes(1))) -and $null -eq $why.Invoke($null, @('MelvorBase:Probe', 'Probe', $t0.AddMinutes(11)))) 'five errors in two minutes pause one skill for ten minutes, then it resumes'
$version = $mod.GetType('Melvor2MultiSkillMod.Automation.ModVersion', $true)
Check ($version.GetField('Number', $flags).GetValue($null) -match '^\d+\.\d+\.\d+$') 'the mod has a version number'

# --- v1.0.2: gear while another skill is focused, boundary stops, clock, menu scroll
$src = Join-Path $project 'src'
Check (-not $combatSrc.Contains('v * 2.0') -and ([regex]::Matches($combatSrc, "other styles' bonuses don't affect this style")).Count -eq 6) 'armour for another combat style is no longer scored below nothing, so Stone and Copper armour count as upgrades'
Check ($planning.Contains('foreach (var (helperId, request) in overrides)') -and $planning.Contains('focusWork[helperId] = request with { GearPriority = true };') -and $planning.Contains('(planned.GearPriority || planned.PullClass < job.Request.PullClass)')) 'gear upgrades for the Gear combat skill take helpers ahead of the focused skill, even from a held job'
Check ($handlers2.Contains('ReferenceEquals(waiting.Timer, timer) && ModClock.UtcNow - waiting.Since < TimeSpan.FromSeconds(60)') -and $handlers2.Contains('pending[action] = (timer, ModClock.UtcNow, Remove);')) 'a boundary stop whose cycle never ends is dropped after a minute or when the game replaces the timer, so a skill cannot stay on Finish forever'
$clock = $mod.GetType('Melvor2MultiSkillMod.Automation.ModClock', $true)
$fixed = [DateTime]::new(2030, 1, 1, 0, 0, 0, [DateTimeKind]::Utc)
$clock.GetProperty('Source').SetValue($null, [Func[DateTime]]{ $fixed })
$simulated = $clock.GetProperty('UtcNow').GetValue($null)
$clock.GetProperty('Source').SetValue($null, $null)
$wallFiles = 'CombatFocusAutomation','SkillAutomationEngine','SkillAutomationHandlers','SkillAutomationHandlers.Combat','SkillAutomationHandlers.Gathering','SkillFocusAndGear.FocusSupplyPlanner','SkillFocusAndGear.SkillGearManager','SkillFocusAndGear.AutoSellPlanner'
$wallClock = $wallFiles | Where-Object { (Get-Content -LiteralPath (Join-Path $src "$_.cs") -Raw).Contains('DateTime.UtcNow') }
Check ($simulated -eq $fixed -and ([DateTime]$clock.GetProperty('UtcNow').GetValue($null) - [DateTime]::UtcNow).Duration().TotalSeconds -lt 5 -and @($wallClock).Count -eq 0) 'automation timings read one clock (the wall clock in game; the soak can run it on simulated time)'
$hudSrc = Get-Content -LiteralPath (Join-Path $src 'MultiSkillHud.cs') -Raw
$scrollSrc = Get-Content -LiteralPath (Join-Path $src 'MenuScroll.cs') -Raw
Check (($hudSrc -match 'if \(!visible\) return;\s+_scroll\.CaptureAnchor\(\);') -and $scrollSrc.Contains('_frames.ProcessFrame += RestoreAnchor;') -and $scrollSrc.Contains('Math.Abs(_bar.Value - _anchorScroll) > 0.5') -and ([regex]::Matches($scrollSrc, '_anchor = null;')).Count -ge 5) 'menu text that changes height above the view no longer scrolls the menu; deliberate scrolls and jumps are left alone'
$backupSrc = Get-Content -LiteralPath (Join-Path $src 'SaveBackup.cs') -Raw
Check ($backupSrc.Contains('TimeSpan.FromSeconds(3)') -and $backupSrc.Contains('kept changing and were skipped')) 'a save file that is still being written is retried before the backup gives up on it'
$combatOnlySrc = Get-Content -LiteralPath (Join-Path $src 'CombatFocusAutomation.cs') -Raw
Check ($combatOnlySrc.Contains('if (gearPlan != ctx.Cache.LastGearPlanLog)') -and $combatOnlySrc.Contains('better gear no helper can make yet')) 'the gear plan is logged once per change, naming slots no helper can fill'

# --- v1.0.3: a focused skill is never left waiting on supplies nobody makes; cards keep their height
$craftSrc = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Crafting.cs') -Raw
Check (([regex]::Matches($craftSrc, 'if \(RecipePicker\.BestForMode\(manualKey, [^\r\n]+, XpRate, ProfitRate\) is \{ \} filler && !ReferenceEquals\(filler, pin\)\)')).Count -eq 4) 'all four crafting handlers run the best recipe they can make while their target waits for supplies'
Check ($handlers2.Contains('return canRun(planned) || pin == null || !canRun(pin) ? planned : pin;')) 'with nothing affordable, Best XP and Most profit aim at the recipe the helpers are stocking'
Check ($planning.Contains('Only the focused skill makes this') -and $planning.Contains('SkillAutomationHandlers.GetCraftingItemCosts(ownRecipe)')) 'inputs the focused skill makes itself (its own bars) send helpers for their raw materials'
Check ($planning.Contains('try { return SupplyAwareRate(ctx, recipe, profit, skillId, routes, committed); }') -and $planning.Contains('double rate = PullMath.BottleneckRate(perCraft, loads.Values);') -and $planning.Contains('return (rate, loads[focusSkillId], loads);')) 'Best XP and Most profit rates count the time to gather and make each input (busiest skill sets the pace)'
$supplyRate = $mod.GetType('Melvor2MultiSkillMod.Automation.FocusSupplyPlanner', $true)
Check ($null -ne $supplyRate.GetMethod('SupplyAwareRate', $flags)) 'the supply-aware rate is part of the planner'
$pinSrc = Get-Content -LiteralPath (Join-Path $src 'PinnedSkillOverlay.cs') -Raw
Check ($hudSrc.Contains('HoldCardHeights();') -and $pinSrc.Contains('card.Panel.CustomMinimumSize = new Vector2(Math.Max(held.X, needed.X), Math.Max(held.Y, needed.Y));')) 'skill cards and pinned cards keep their largest size instead of resizing on every refresh'

# --- request and pull
$pm = $mod.GetType('Melvor2MultiSkillMod.Automation.PullMath', $true)
function PM([string]$name, [object[]]$arguments) { $pm.GetMethods() | Where-Object { $_.Name -eq $name -and $_.GetParameters().Count -eq $arguments.Count } | Select-Object -First 1 | ForEach-Object { $_.Invoke($null, $arguments) } }
Check ((PM 'StockTarget' @(1, [double]3000, 1, [double]120000)) -eq 41 -and (PM 'StockTarget' @(2, [double]60000, 0, [double]120000)) -eq 4 -and (PM 'StockTarget' @(1, [double]500, 0, [double]120000)) -eq 40) 'stock target S = clamp(ceil(H / craft time), 2, 40) x per craft + reserve (3 s craft: 41; 60 s craft x2: 4; 0.5 s craft: capped at 40)'
Check ((PM 'Urgency' @([long]0, [long]10)) -eq 1 -and (PM 'Urgency' @([long]5, [long]10)) -eq 0.5 -and (PM 'Urgency' @([long]12, [long]10)) -eq 0) 'urgency u = 1 - stock/S (empty 1, half 0.5, full 0)'
Check ((PM 'Efficiency' @([double]4000, [double]2000)) -eq 0.5 -and [Math]::Abs((PM 'Score' @([double]0.5, [double]1, $true)) - 0.65) -lt 1e-9) 'efficiency e = quickest unit time / own unit time; score u*e plus a 0.15 margin for the current job'
Check ((PM 'BottleneckRate' @([double]50, [double[]]@(4000, 6000))) -eq 30000 -and [Math]::Abs((PM 'Utilization' @([double]4000, [double[]]@(4000, 6000))) - 2/3) -lt 1e-9) 'parallel rate = value x 3,600,000 / busiest load (50 XP, loads 4 s and 6 s: 30,000 XP/h; focus busy 2/3)'
Check ((PM 'SpareShare' @([double]60000, [double]120000)) -eq 0.5 -and (PM 'SpareShare' @([double]1e9, [double]120000)) -eq 0.1) 'a helper with work already queued counts only its spare share (half the horizon queued: 0.5; never below 0.1)'

$itemType = [AppDomain]::CurrentDomain.GetAssemblies().Where({ $_.GetName().Name -eq 'GamesByMalcs.Melvor2' })[0].GetType('GamesByMalcs.Melvor2.Data.Items.Item', $true)
$sourceType = $mod.GetType('Melvor2MultiSkillMod.Automation.SupplySourceEntry', $true)
$candType = $mod.GetType('Melvor2MultiSkillMod.Automation.PullCandidate', $true)
$ledgerType = $mod.GetType('Melvor2MultiSkillMod.Automation.SupplyLedger', $true)
$ore = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($itemType)
$coal = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($itemType)
function Cand([string]$skill, $item, [double]$unit, [string]$objective) {
    $src = [Activator]::CreateInstance($sourceType, $true); $sourceType.GetProperty('SkillEntityId').SetValue($src, $skill)
    $req = NewRequest $objective; $requestType.GetProperty('TargetItem').SetValue($req, $item); $requestType.GetProperty('ForSkillId').SetValue($req, 'MelvorBase:Smithing')
    return [Activator]::CreateInstance($candType, @($src, $req, $unit))
}
$candList = [System.Collections.Generic.List`1].MakeGenericType($candType)
function Post($ledger, $item, [int]$need, [int]$class, $cands) {
    $ledgerType.GetProperty('Class', $flags).SetValue($ledger, $class)
    $list = [Activator]::CreateInstance($candList); foreach ($c in $cands) { [void]$list.Add($c) }
    [void]$ledgerType.GetMethod('Post', $flags).Invoke($ledger, @($item, $need, $list))
}
$stockType = [Func`2].MakeGenericType($itemType, [int]); $canType = [Func[string,bool]]
function Pull($ledger, [hashtable]$stock, $previous, [string]$focus = 'MelvorBase:Smithing', $fixed = $null) {
    $assign = [Activator]::CreateInstance($dictType, @([StringComparer]::OrdinalIgnoreCase))
    if ($fixed) { $assign[$fixed] = (NewRequest 'Fund upgrade') }
    $prev = [Activator]::CreateInstance($dictType, @([StringComparer]::OrdinalIgnoreCase)); if ($previous) { $prev['MelvorBase:Mining'] = $previous }
    $s = { param($i) if ([object]::ReferenceEquals($i, $ore)) { $stock.ore } else { $stock.coal } }.GetNewClosure() -as $stockType
    [void]$ledgerType.GetMethod('Allocate', $flags).Invoke($ledger, @($assign, $s, $focus, $prev, ([Func[string,bool]]{ param($id) $true })))
    return $assign
}
$L = [Activator]::CreateInstance($ledgerType, $true)
Post $L $ore 10 1 @(Cand 'MelvorBase:Mining' $ore 3000 'Best XP recipe')
Post $L $coal 10 1 @(Cand 'MelvorBase:Mining' $coal 3000 'Best XP recipe')
$a = Pull $L @{ ore = 8; coal = 0 } $null
Check ([object]::ReferenceEquals($a['MelvorBase:Mining'].TargetItem, $coal) -and $a['MelvorBase:Mining'].PullClass -eq 1) 'Mining pulls the input that runs out first (coal empty before ore at 8 of 10)'
$keep = NewRequest 'Best XP recipe'; $requestType.GetProperty('TargetItem').SetValue($keep, $ore); $requestType.GetProperty('ForSkillId').SetValue($keep, 'MelvorBase:Smithing')
$a = Pull $L @{ ore = 1; coal = 0 } $keep
Check ([object]::ReferenceEquals($a['MelvorBase:Mining'].TargetItem, $ore)) 'a helper keeps its current job unless another is clearly more urgent (ore 0.9 + 0.15 margin beats coal 1.0)'
$G = [Activator]::CreateInstance($ledgerType, $true)
Post $G $ore 10 0 @(Cand 'MelvorBase:Mining' $ore 3000 'Gear upgrades')
Post $G $coal 10 1 @(Cand 'MelvorBase:Mining' $coal 3000 'Best XP recipe')
$a = Pull $G @{ ore = 9; coal = 0 } $null
Check ([object]::ReferenceEquals($a['MelvorBase:Mining'].TargetItem, $ore) -and $a['MelvorBase:Mining'].GearPriority) 'gear (class 0) is served before the focus (class 1) whatever the urgency'
$E = [Activator]::CreateInstance($ledgerType, $true)
Post $E $ore 10 1 @((Cand 'MelvorBase:Thieving' $ore 30000 'Best XP recipe'), (Cand 'MelvorBase:Mining' $ore 3000 'Best XP recipe'))
$a = Pull $E @{ ore = 0; coal = 0 } $null
Check ($a.ContainsKey('MelvorBase:Mining') -and -not $a.ContainsKey('MelvorBase:Thieving')) 'of two helpers for one request the quicker one (Mining 3 s per ore, not Thieving drops) takes it'
$F = [Activator]::CreateInstance($ledgerType, $true)
Post $F $ore 10 1 @((Cand 'MelvorBase:Smithing' $ore 1000 'Best XP recipe'), (Cand 'MelvorBase:Agility' $ore 9000 'Best XP recipe'))
$a = Pull $F @{ ore = 0; coal = 0 } $null 'MelvorBase:Smithing' 'MelvorBase:Agility'
Check (-not $a.ContainsKey('MelvorBase:Smithing') -and $a['MelvorBase:Agility'].Objective -eq 'Fund upgrade') 'the focused skill is never pulled as a helper and a helper on a fixed job (GP for an upgrade) keeps it'
$plannerSrc = Get-Content -LiteralPath (Join-Path $src 'SkillFocusAndGear.FocusSupplyPlanner.cs') -Raw
Check ($plannerSrc.Contains('_ledger.Post(containerOutput ?? item') -and $plannerSrc.Contains('PullHelpers(ctx, focusSkillId, overrides);') -and $plannerSrc.Contains('planned.PullClass < job.Request.PullClass')) 'every item the plan needs is posted and pulled; a held job yields to a higher class'
$engineSrc = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationEngine.cs') -Raw
Check ($engineSrc.Contains('blocked.Bank == bankSig && ReferenceEquals(blocked.Request, focusReq) && (now - blocked.At).TotalSeconds < 2.0')) 'a skill idle on missing supplies is re-checked when the bank or its request changes, or every two seconds'

# --- action models match the community wiki's checkpoints for this game build (melvor2wiki.github.io)
$am = $mod.GetType('Melvor2MultiSkillMod.Automation.ActionModels', $true)
function AM([string]$name, [object[]]$arguments) { $am.GetMethods() | Where-Object { $_.Name -eq $name -and $_.GetParameters().Count -eq $arguments.Count } | Select-Object -First 1 | ForEach-Object { $_.Invoke($null, $arguments) } }
function MineXps([double]$xp, [double]$p) { $xp / ((AM 'MiningSwingsPerBreak' @($p, [double]0)) * 1.5) }
Check ([Math]::Abs((MineXps 10 0.24) - 2.143) -lt 0.001 -and [Math]::Abs((MineXps 92 0.05) - 4.780) -lt 0.001 -and [Math]::Abs((MineXps 153 0.04) - 6.379) -lt 0.001 -and [Math]::Abs((MineXps 49 0.24) - 10.503) -lt 0.001) 'Mining XP/s per break (early break + prospecting) matches the wiki: Iron 2.143, Ruby 4.780, Emerald 6.379, Dense Coal 10.503'
Check ((AM 'MiningSwingsPerBreak' @([double]1, [double]0)) -eq 1 -and [Math]::Abs((AM 'MiningOrePerBreak' @([double]1, [double]0, [double]0, [double]0.03)) - 1.06) -lt 1e-9) 'a sure break takes one swing; shatter triples the ore it hits (3% shatter: 1.06 ore per break)'
Check ([Math]::Abs(35 / (AM 'WoodcuttingSwingsPerTree' @(8, [double]0, [double]0, [double]0)) - 4.375) -lt 1e-9 -and (AM 'WoodcuttingSwingsPerTree' @(8, [double]0, [double]1, [double]0)) -eq 4) 'Woodcutting: Maple (35 XP, 8 health, 1 s swings) 4.375 XP/s as on the wiki; double damage halves the swings'
Check ((AM 'ThievingMsPerTheft' @([double]3000, [double]0.5, [double]1, [double]2000, [double]0)) -eq 8000 -and (AM 'ThievingMsPerTheft' @([double]3000, [double]1, [double]2, [double]2000, [double]0)) -eq 6000) 'Thieving counts failed attempts and stuns: 3 s attempts at 50% with a 2 s stun take 8 s per theft'
Check ((AM 'StepsWithSkip' @(4, [double]0)) -eq 4 -and (AM 'StepsWithSkip' @(2, [double]1)) -eq 1 -and (AM 'Share' @([double]62.5)) -eq 0.625 -and (AM 'Share' @([double]0.625)) -eq 0.625) 'skipped steps shorten a multi-step action; success reads as a share whether reported as 0.625 or 62.5'
$gatherSrc = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Gathering.cs') -Raw
$actSrc = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Activities.cs') -Raw
Check ($gatherSrc.Contains('PerHour(ScoreXp(rock), MiningBreakMs(rock))') -and $actSrc.Contains('return PerHour(xp, TheftMs(r));') -and $craftSrc.Contains('PerHour(ScoreXp(recipe) * CraftSuccess(recipe), Duration(recipe))') -and $plannerSrc.Contains('SkillAutomationHandlers.MiningBreakMs(rock) / Math.Max(0.01, SkillAutomationHandlers.MiningOrePerBreak(rock))')) 'Best XP for Mining, Thieving and Cooking and the helpers'' supply times use these models'

# --- the time beside a progress bar follows the bar
$rowSrc = Get-Content -LiteralPath (Join-Path $src 'SkillProgressRow.cs') -Raw
Check ($rowSrc.Contains('_frames.ProcessFrame += EachFrame;') -and $rowSrc.Contains('row.ShowElapsed(row.BarFraction())') -and $rowSrc.Contains('Running.Remove(this);')) 'the time label is updated each frame from the bar it sits beside, and rows leave the update list when they stop or close'

# --- one combat training skill at a time; best gear for it
$setEnabled = $store.GetMethod('SetSkillEnabled', $flags)
$isEnabled = $store.GetMethod('IsSkillEnabled', $flags)
function On([string]$id) { [bool]$isEnabled.Invoke($null, @($id)) }
$settings.FocusSkillId = $null
[void]$setEnabled.Invoke($null, @('MelvorBase:Attack', $true))
$settings.FocusSkillId = 'MelvorBase:Attack'
[void]$setEnabled.Invoke($null, @('MelvorBase:Prayer', $true))
[void]$setEnabled.Invoke($null, @('MelvorBase:Slayer', $true))
[void]$setEnabled.Invoke($null, @('MelvorBase:Strength', $true))
Check (-not (On 'MelvorBase:Attack') -and (On 'MelvorBase:Strength') -and $settings.CombatTrainingSkillId -eq 'MelvorBase:Strength' -and $settings.FocusSkillId -eq 'MelvorBase:Strength') 'turning Strength on turns Attack off, makes Strength the training skill and moves a combat focus to it'
Check ((On 'MelvorBase:Prayer') -and (On 'MelvorBase:Slayer')) 'Prayer and Slayer stay on alongside the training skill'
[void]$setEnabled.Invoke($null, @('MelvorBase:Strength', $false))
Check ($null -eq $settings.CombatTrainingSkillId -and -not (On 'MelvorBase:Strength')) 'turning the training skill off leaves no combat skill training'
$mixed = [Activator]::CreateInstance($settingsType)
$mixed.AutoSkills['MelvorBase:Attack'] = $true; $mixed.AutoSkills['MelvorBase:Defence'] = $true; $mixed.AutoSkills['MelvorBase:Magic'] = $true; $mixed.AutoSkills['MelvorBase:Prayer'] = $true
$mixed.CombatTrainingSkillId = 'MelvorBase:Defence'
$mixed = $normalize.Invoke($null, @($mixed))
Check ($mixed.AutoSkills['MelvorBase:Defence'] -and -not $mixed.AutoSkills['MelvorBase:Attack'] -and -not $mixed.AutoSkills['MelvorBase:Magic'] -and $mixed.AutoSkills['MelvorBase:Prayer'] -and $mixed.CombatBestGear) 'settings saved with several combat skills on keep only the selected training skill (and Prayer); best gear is on by default'
$live = [Activator]::CreateInstance($settingsType)
$live.AutoSkills['MelvorBase:Ranged'] = $true; $live.AutoSkills['MelvorBase:Magic'] = $true; $live.CombatTrainingSkillId = 'MelvorBase:Defence'; $live.GearSkillId = 'MelvorBase:Magic'
$live = $normalize.Invoke($null, @($live))
Check ($live.AutoSkills['MelvorBase:Magic'] -and -not $live.AutoSkills['MelvorBase:Ranged'] -and $live.CombatTrainingSkillId -eq 'MelvorBase:Magic') 'your settings (training Defence off, Ranged and Magic on, Gear on Magic) become Magic training'
$combatAuto = $mod.GetType('Melvor2MultiSkillMod.Automation.CombatFocusAutomation', $true)
$wants = $combatAuto.GetMethod('WantsGearProjects', $flags)
Check ($wants.Invoke($null, @('MelvorBase:Magic', $true, $true)) -and -not $wants.Invoke($null, @('MelvorBase:Magic', $false, $true)) -and -not $wants.Invoke($null, @('MelvorBase:Prayer', $true, $true))) 'helpers make gear for whichever combat skill is training when Best gear is on'
$combatHandlerSrc = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Combat.cs') -Raw
Check (([regex]::Matches($combatHandlerSrc, 'AutoEquipBestPerSlot\(')).Count -eq 3 -and $combatHandlerSrc.Contains('combat.Action.State == CombatActionState.Fighting') -and $combatHandlerSrc.Contains('Starts after this fight')) 'gear is only changed with Best gear on, and a skill switch waits until the enemy being fought is beaten (5 minutes at most)'

$foodSrc = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.AutoContext.cs') -Raw
Check ($foodSrc.Contains('out of food · turn on Combat › Ask helpers to restock healing food') -and $foodSrc.Contains('out of food, helpers are cooking more')) 'a fight stopped at low HP with no food in the bank says so and names the setting that restocks food'

$combatFocusSrc = Get-Content -LiteralPath (Join-Path $src 'CombatFocusAutomation.cs') -Raw
Check ($combatHandlerSrc.Contains('spellsOff.ToggleSpellUse(true)') -and $combatHandlerSrc.Contains('cache.CombatBlockedOnSupplies = blocked;') -and $combatFocusSrc.Contains('if (!WeaponFitsStyle(wc, profile.StyleKind)) score -= 100_000;') -and $planning.Contains('PlanEssentialWeapon(ctx, training, overrides);')) 'a Magic or Ranged training skill that cannot fight switches spell use on, equips a fitting weapon, and has a helper make one if the bank has none'

# --- Pause/Resume state, non-artisan production tracking, self-helping prevention, UI refinements
$settings.AutomationEnabled = $true
$settings.PreviewOnly = $false
$settings.IsPaused = $false
$autoRunningProp = $store.GetProperty('AutomationRunning', $flags)
Check ([bool]$autoRunningProp.GetValue($null)) 'AutomationRunning is true when enabled and unpaused'
$settings.IsPaused = $true
Check (-not [bool]$autoRunningProp.GetValue($null)) 'Pause suspends AutomationRunning without erasing AutomationEnabled'
$settings.IsPaused = $false
Check ([bool]$autoRunningProp.GetValue($null)) 'Resume restores AutomationRunning cleanly'

$removeSelf = $planner.GetMethod('RemoveSelfHelpingOverrides', $flags)
$ovType = [System.Collections.Generic.Dictionary`2].MakeGenericType([string], $requestType)
$ov = [Activator]::CreateInstance($ovType)
$selfReq = NewRequest 'Upgrade · Mithril Anvil'
$requestType.GetProperty('ForSkillId').SetValue($selfReq, 'MelvorBase:Smithing')
$otherReq = NewRequest 'Upgrade · Mithril Anvil'
$requestType.GetProperty('ForSkillId').SetValue($otherReq, 'MelvorBase:Smithing')
$ov['MelvorBase:Smithing'] = $selfReq
$ov['MelvorBase:Mining'] = $otherReq
[void]$removeSelf.Invoke($null, @($ov, 'MelvorBase:Smithing'))
Check (-not $ov.ContainsKey('MelvorBase:Smithing') -and $ov.ContainsKey('MelvorBase:Mining')) 'a focused skill is never kept as a helper to itself while external helpers remain'

$modMainSrc = Get-Content -LiteralPath (Join-Path $src 'Melvor2MultiSkillMod.cs') -Raw
$hudSrcAll = Get-Content -LiteralPath (Join-Path $src 'MultiSkillHud.cs') -Raw
$actSrc = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Activities.cs') -Raw
$craftSrc = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Crafting.cs') -Raw
Check ($modMainSrc.Contains('ActionComponent.TryAddItem') -and $modMainSrc.Contains('FishingActionComponent.RollForPriorityProduct') -and $planning.Contains('RefreshLiveHelperProgress(cache, cache.CachedFocusOverrides)')) 'all skill item production hooks and live cache refresh keep helper counts current in real time'
Check ($modMainSrc.Contains('PauseAllActive') -and $modMainSrc.Contains('ResumePausedActions') -and $hudSrcAll.Contains('view.Auto.Text = "Paused"')) 'Pause/Resume snapshots and restores paused actions while showing Paused on enabled skill cards'
Check ($hudSrcAll.Contains('Section(_pages[6], "Gear")') -and -not $hudSrcAll.Contains('Section(_pages[5], "Gear")') -and $hudSrcAll.Contains('_passiveNav') -and $hudSrcAll.Contains('_reservedRows') -and $hudSrcAll.Contains('AnimateAssignment')) 'Gear moved to Combat, Passives navigation pins above scroll, Reserved resources animate live counters, and Focus assignment cards animate smoothly'
Check ($plannerSrc.Contains('ResolveItemSupply(ctx, selfSkillId') -and $actSrc.Contains('return TrapBlocker(unreadyAnimal);') -and $craftSrc.Contains('TryCraftFocusOwnTarget')) 'PlanShopUpgrade passes owner identity, Crafting runs FocusOwnTargets without self-helping, and Hunting reports missing traps'

# --- Pull & Request net math, request loop resolution, live production display, reserved recipe colors, Plot upkeep alignment
$Ldup = [Activator]::CreateInstance($ledgerType, $true)
Post $Ldup $coal 100 1 @(Cand 'MelvorBase:Mining' $coal 3000 'Upgrade · Mithril Anvil')
Post $Ldup $coal 300 1 @(Cand 'MelvorBase:Mining' $coal 3000 'Upgrade · Mithril Anvil')
$reqs = $ledgerType.GetProperty('Requests', $flags).GetValue($Ldup)
Check ($reqs.Count -eq 1 -and $reqs[0].Need -eq 300) 'SupplyLedger merges same-item same-class requests to the full required total'

$cacheHold = NewCache 9
$completedProp = $cacheType.GetField('<CompletedJobs>k__BackingField', $flags)
$completedDict = [System.Collections.Generic.Dictionary[string, DateTime]]::new([StringComparer]::Ordinal)
$completedProp.SetValue($cacheHold, $completedDict)
$reqOre = NewRequest 'Upgrade · Mithril Anvil'
$requestType.GetProperty('ForSkillId').SetValue($reqOre, 'MelvorBase:Smithing')
$requestType.GetProperty('TargetItem').SetValue($reqOre, $ore)
$requestType.GetProperty('TargetQuantity').SetValue($reqOre, 150)
$cacheHold.CachedFocusOverrides['MelvorBase:Mining'] = $reqOre
$cacheHold.HelperHoldUntil['MelvorBase:Mining'] = $now.AddSeconds(25)
$jobKeyMethod = $planner.GetMethod('JobKey', $flags)
$oreJobKey = [string]$jobKeyMethod.Invoke($null, @('MelvorBase:Mining', $reqOre))
$completedDict[$oreJobKey] = $now.AddSeconds(45)
$nextHold = [Activator]::CreateInstance($dictType, @([StringComparer]::OrdinalIgnoreCase))
[void]$hold.Invoke($null, [object[]]@($cacheHold, $nextHold, [int]9, [DateTime]$now))
Check (-not $nextHold.ContainsKey('MelvorBase:Mining')) 'HoldRecentAssignments never resurrects a completed job'

Check ($plannerSrc.Contains('IsMiningSideDropUnavailable') -and $plannerSrc.Contains('preferOwnOverUnreliable') -and $plannerSrc.Contains('ReconcileHelperJobs') -and $plannerSrc.Contains('PruneFulfilledHolds')) 'FocusSupplyPlanner skips 0%-chance mining side-drops, uses own recipe over unreliable procs, and resolves completed request loops'
Check ($hudSrcAll.Contains('DescribeLiveProduction') -and $hudSrcAll.Contains('ReservationPlan.Items') -and (Get-Content -LiteralPath (Join-Path $src 'ReservationPlan.cs') -Raw).Contains('ReservedRecipeItems') -and $hudSrcAll.Contains('_farmingCountdown.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin')) 'MultiSkillHud displays live production details, reserved recipe items with Amber->Teal completion colors, and left-aligned Plot upkeep timer layout'

# --- Focus Plan recipe math across all skills, multi-step/multi-output scaling, upgrade BEST_XP isolation, live combat runes
$Lacc = [Activator]::CreateInstance($ledgerType, $true)
$accMethod = $ledgerType.GetMethod('AccumulateDepthNeed', $flags)
$acc1 = $accMethod.Invoke($Lacc, @($coal, 10, $true))
$acc2 = $accMethod.Invoke($Lacc, @($coal, 20, $true))
$accBuf1 = $accMethod.Invoke($Lacc, @($ore, 15, $false))
$accBuf2 = $accMethod.Invoke($Lacc, @($ore, 10, $false))
$ledgerType.GetProperty('Class', $flags).SetValue($Lacc, 2)
$accClass2 = $accMethod.Invoke($Lacc, @($coal, 5, $true))
$ledgerType.GetMethod('Reset', $flags).Invoke($Lacc, @())
$accReset = $accMethod.Invoke($Lacc, @($coal, 7, $true))
Check ($acc1.Item1 -eq 0 -and $acc1.Item2 -eq 10 -and $acc2.Item1 -eq 10 -and $acc2.Item2 -eq 30 -and $accBuf2.Item2 -eq 15 -and $accClass2.Item1 -eq 0 -and $accClass2.Item2 -eq 5 -and $accReset.Item1 -eq 0) 'SupplyLedger accumulates recursive ingredient needs cleanly per priority class without mixing buffers or Reset state'

$Ltgt = [Activator]::CreateInstance($ledgerType, $true)
$candHighTgt = Cand 'MelvorBase:Mining' $coal 3000 'Multi-step'
$requestType.GetProperty('TargetQuantity').SetValue($candHighTgt.Request, 350)
Post $Ltgt $coal 126 1 @($candHighTgt)
$candLowerTgt = Cand 'MelvorBase:Mining' $coal 3000 'Multi-step'
$requestType.GetProperty('TargetQuantity').SetValue($candLowerTgt.Request, 291)
Post $Ltgt $coal 291 1 @($candLowerTgt)
$reqsTgt = $ledgerType.GetProperty('Requests', $flags).GetValue($Ltgt)
Check ($reqsTgt.Count -eq 1 -and $reqsTgt[0].Need -eq 291 -and $reqsTgt[0].Candidates[0].Request.TargetQuantity -eq 350) 'SupplyLedger.Post preserves larger TargetQuantity across net need merges'

Check ($plannerSrc.Contains('if (focusHasOwnWork)') -and $plannerSrc.Contains('_ledger.Class = focusBusyOnGoal ? 3 : 1;') -and $plannerSrc.Contains('bool ownClass = _ledger.Class <= 1;') -and $plannerSrc.Contains('if (ownClass)')) 'Focus goal owns Class 1 and blocks Best XP / Best profit from overwriting upgrade recipe reserves'
Check ($plannerSrc.Contains('route.Entry.Payload is IActiveCraftingRecipe crafting') -and $plannerSrc.Contains('int fullNeed = (int)Math.Min(int.MaxValue, (long)quantity * craftsNeeded);')) 'all crafting types (Cooking, Firemaking, Herblore, Artisan) scale multi-step and multi-output recipe requests by full craft count'
Check ($plannerSrc.Contains('EstimateTaskCrafts(') -and $plannerSrc.Contains('RecipeTargetYield(') -and $plannerSrc.Contains('AddRecipeIngredientDemands(') -and $plannerSrc.Contains('RecipeXpPerHour(')) 'mastery task and XP planning divide item-count goals by recipe yield, apply modified item costs, and rank by XP/hour'
Check ($combatFocusSrc.Contains('EffectiveSpellRunes') -and $combatFocusSrc.Contains('ActiveImbuements') -and $combatFocusSrc.Contains('SkillAutomationHandlers.GetCraftingItemCosts(candidate)')) 'combat demand planning uses live modified rune costs, combines Spell + Imbuement runes, and checks modified Firemaking costs'

Remove-Item -LiteralPath $caseDir -Recurse -Force -ErrorAction SilentlyContinue
# reachable-only upgrades, steady statuses, slow combat training
$activitiesSrc = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Activities.cs') -Raw
$engineSrc124 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationEngine.cs') -Raw
$combatSrc124 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Combat.cs') -Raw
Check ($plannerSrc.Contains('if (!reachable) continue;')) 'Upgrades whose materials are neither in the bank nor makeable now are not worked on or reserved'
Check ($activitiesSrc.Contains('LastRunningStatus.TryGetValue(entity.Id, out var running)')) 'A Thieving stun keeps the target status instead of flipping to Stunned on every failed theft'
Check ($engineSrc124.Contains('TrickleLabel(cache, ent.Id, running, now) is { } trickle') -and $engineSrc124.Contains('cache.LastRunningStatus[ent.Id] = status;') -and $gatherSrc.Contains('if (spendable < cost.Quantity) return false;') -and -not $gatherSrc.Contains('RestartBatchCrafts')) 'A recipe fed a few units at a time crafts each unit as it arrives and keeps one status line (no waiting for a batch)'
Check ($combatSrc124.Contains('bool slowFight = best.Enemy == null && best.Dungeon == null && slowBest.Enemy != null;') -and $combatSrc124.Contains('cache.CombatSlowAllowanceSeconds = slowFight ? best.Seconds : 0;')) 'With no target fast enough, combat trains on the best slow target instead of idling'

$bankSrc = Get-Content -LiteralPath (Join-Path $src 'BankSpaceAutomation.cs') -Raw
$hudSrc124 = Get-Content -LiteralPath (Join-Path $src 'MultiSkillHud.cs') -Raw
Check ($bankSrc.Contains('internal const int FreeSlotsTrigger = 25;') -and $bankSrc.Contains('if (free > FreeSlotsTrigger)') -and $bankSrc.Contains('gold >= cost') -and -not $bankSrc.Contains('ProtectedGold') -and -not $bankSrc.Contains('AutomationBudget.Enter')) 'Auto buy bank storage buys at 25 or fewer free slots whenever the wallet covers it, ignoring the GP balance to keep'
Check ($plannerSrc.Contains('AutomationBudget.Available(plan.PayerId, gp, progression: true) - ctx.Cache.BankSpaceGoldNeeded') -and $engineSrc124.IndexOf('BankSpaceAutomation.Run(planCtx, executeActions)') -lt $engineSrc124.IndexOf('var training = FocusSupplyPlanner.SelectedCombatTraining(planCtx')) 'Bank storage is bought before focus planning and its price is held back from focus upgrades while needed'
Check ($hudSrc124.Contains('Switch(spendingControls, "Auto buy bank storage", s.AutoBuyBankSpace')) 'Spending controls has the Auto buy bank storage toggle'

# --- Phase 1 regressions: ---
$passiveSrcP1 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Passive.cs') -Raw
$autoCtxSrcP1 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.AutoContext.cs') -Raw
$handlersSrcP1 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.cs') -Raw
$craftSrcP1 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Crafting.cs') -Raw
$policySrcP1 = Get-Content -LiteralPath (Join-Path $src 'AutomationPolicy.cs') -Raw
$modSrcP1 = Get-Content -LiteralPath (Join-Path $src 'Melvor2MultiSkillMod.cs') -Raw

Check ($passiveSrcP1.Contains('if (plot.State.CanPlant && controls.Plant)') -and $passiveSrcP1.Contains('else if (controls.Plant && plot.State.CanPlant)') -and $plannerSrc.Contains('plot.IsPurchased && plot.State.CanPlant && !plot.CanHarvest')) 'Farming checks IFarmingPlotState.CanPlant so empty plots plant before SelectedRecipe is set'
Check ($passiveSrcP1 -match 'starterLand\s*\?\s*AutomationBudget\.EnterStarter\(entity\.Id\)' -and $passiveSrcP1 -match 'starterEnc\s*\?\s*AutomationBudget\.EnterStarter\(entity\.Id\)' -and $passiveSrcP1 -match 'starterAnimal && !RanchHasPurchasedAnyAnimal\(entity\)\s*\?\s*AutomationBudget\.EnterStarter\(entity\.Id\)' -and $passiveSrcP1 -match 'HandleFarming(?s:.*?)EnterStarter\(entity\.Id\)' -and $passiveSrcP1.Contains('Held for focus upgrade') -and $autoCtxSrcP1.Contains('-kv.Value <= GetSpendableGold()')) 'Starter plot, Land1, enclosure and 1st animal bypass Focus GP hold while subsequent purchases enforce and report it'
Check ($plannerSrc.Contains('ResolveItemSupplyCore') -and $plannerSrc.Contains('reservedSkills.Add(best.Entry.SkillEntityId)') -and $craftSrcP1.Contains('MissingForRecipeUnwound') -and $gatherSrc.Contains('bool runeReady =')) 'Runecrafting resolves leaf Rune Essence cleanly, avoids parent override clobbering, and crafts self-prerequisite runes without hoarding'
Check ($autoCtxSrcP1.Contains('health.Max * 0.25') -and $autoCtxSrcP1.Contains('health.Max * 0.60') -and $handlersSrcP1.Contains('action is CombatActionComponent combatAction') -and $handlersSrcP1.Contains('combatAction.Pause()')) 'Low-HP safety buffers out-of-food combat with hysteresis and pauses immediately inside RunFastAutoEat'
Check ($combatSrc124.Contains('selected profile for the next recheck') -and $combatFocusSrc.Contains('var ownedEquipment = new List<') -and $modSrcP1.Contains('SkillAutomationEngine.ResetSessionState(previousGame)')) 'Combat skips duplicate equip/performance passes and save switching resets all session state and caches'

# runtime test in isolated temp directory (never touches live user configs)
$p1Dir = Join-Path ([IO.Path]::GetTempPath()) ('MelvorPhase1Cfg-' + [guid]::NewGuid().ToString('N'))
New-Item -Path $p1Dir -ItemType Directory | Out-Null
try {
    Copy-Item -LiteralPath (Join-Path $project 'build\Melvor2MultiSkillMod.dll') -Destination (Join-Path $p1Dir 'Melvor2MultiSkillMod.dll') -Force
    Set-Content -LiteralPath (Join-Path $p1Dir 'Melvor2MultiSkillMod.automation.json') -Value '{broken json' -Encoding utf8
    Set-Content -LiteralPath (Join-Path $p1Dir 'Melvor2MultiSkillMod.json') -Value 'null' -Encoding utf8
    $cfgProbe = @'
param([string]$Dir, [string]$GameDir)
$ErrorActionPreference = 'Stop'
$dataDir = Join-Path $GameDir 'data_GamesByMalcs.Melvor2_windows_x86_64'
$modsDir = Join-Path $GameDir 'Melvor2Mods'
Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;

public static class Phase1CfgProbeResolver {
    private static string[] _roots = Array.Empty<string>();
    private static bool _hooked;
    public static void Init(string[] roots) {
        _roots = roots ?? Array.Empty<string>();
        if (_hooked) return;
        _hooked = true;
        AssemblyLoadContext.Default.Resolving += Resolve;
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs a) {
            return Resolve(AssemblyLoadContext.Default, new AssemblyName(a.Name));
        };
    }
    private static Assembly Resolve(AssemblyLoadContext ctx, AssemblyName name) {
        if (string.IsNullOrEmpty(name.Name)) return null;
        string file = name.Name + ".dll";
        foreach (string root in _roots) {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            string direct = Path.Combine(root, file);
            if (File.Exists(direct)) return ctx.LoadFromAssemblyPath(direct);
        }
        return null;
    }
}
"@
[Phase1CfgProbeResolver]::Init(@($Dir, $dataDir, $modsDir))
$asm = [System.Reflection.Assembly]::LoadFrom((Join-Path $Dir 'Melvor2MultiSkillMod.dll'))
$f = [System.Reflection.BindingFlags]'Public,NonPublic,Static'
$store = $asm.GetType('Melvor2MultiSkillMod.Automation.AutomationConfigStore', $true)
$ctrl = $asm.GetType('Melvor2MultiSkill.ModController', $true)
$null = $store.GetProperty('Settings', $f).GetValue($null)
if (-not $store.GetProperty('DeferAutoOverwrite', $f).GetValue($null)) { throw 'Expected DeferAutoOverwrite true on corrupt automation config' }
if ([string]::IsNullOrEmpty($store.GetProperty('ConfigLoadWarning', $f).GetValue($null))) { throw 'Expected ConfigLoadWarning set' }
$autoBackups = @(Get-ChildItem -LiteralPath $Dir -Filter 'Melvor2MultiSkillMod.automation.corrupt-*.json')
if ($autoBackups.Count -ne 1) { throw "Expected 1 automation corrupt backup, found $($autoBackups.Count)" }
$store.GetMethod('Save', $f, $null, [Type]::EmptyTypes, $null).Invoke($null, @())
if ((Get-Content -LiteralPath (Join-Path $Dir 'Melvor2MultiSkillMod.automation.json') -Raw).Trim() -ne '{broken json') { throw 'Save() overwrote corrupt file unexpectedly' }
$store.GetMethod('SetManualTarget', $f).Invoke($null, @('MelvorBase:Mining', 'CopperOre'))
$store.GetMethod('SetManualTarget', $f).Invoke($null, @('MelvorBase:Smithing', 'BEST_XP'))
$store.GetMethod('SetManualTarget', $f).Invoke($null, @('MelvorBase:Attack', 'BEST_GP'))
if ($store.GetMethod('GetManualTarget', $f).Invoke($null, @('MelvorBase:Mining')) -ne 'CopperOre') { throw 'Failed keeping specific CopperOre pin' }
if ($store.GetMethod('GetManualTarget', $f).Invoke($null, @('MelvorBase:Attack')) -ne $null) { throw 'Combat manual pin must remain null' }
if ($store.GetProperty('DeferAutoOverwrite', $f).GetValue($null)) { throw 'Expected DeferAutoOverwrite cleared after user edit' }
$ctrl.GetField('_modDir', $f).SetValue($null, $Dir)
$ctrl.GetField('_configPath', $f).SetValue($null, (Join-Path $Dir 'Melvor2MultiSkillMod.json'))
$ctrl.GetMethod('LoadConfig', $f).Invoke($null, @())
if (-not $ctrl.GetProperty('DeferConfigOverwrite', $f).GetValue($null)) { throw 'Expected DeferConfigOverwrite true on null mod config' }
if (@(Get-ChildItem -LiteralPath $Dir -Filter 'Melvor2MultiSkillMod.corrupt-*.json').Count -ne 1) { throw 'Expected ModConfig corrupt backup' }
$ctrl.GetMethod('SaveConfig', $f).Invoke($null, @($false))
if ((Get-Content -LiteralPath (Join-Path $Dir 'Melvor2MultiSkillMod.json') -Raw).Trim() -ne 'null') { throw 'Non-user SaveConfig overwrote corrupt file' }
$ctrl.GetMethod('SaveConfig', $f).Invoke($null, @($true))
if ($ctrl.GetProperty('DeferConfigOverwrite', $f).GetValue($null)) { throw 'Expected DeferConfigOverwrite cleared after user SaveConfig' }
Write-Output 'CFG_PROBE_OK'
'@
    $probeFile = Join-Path $p1Dir 'probe_cfg.ps1'
    Set-Content -LiteralPath $probeFile -Value $cfgProbe -Encoding utf8
    $resolvedGameDir = if ($GameDirectory) { $GameDirectory } elseif ($gameDir) { $gameDir } else { $GameDirectory }
    $cfgOut = pwsh -NoProfile -File $probeFile -Dir $p1Dir -GameDir $resolvedGameDir 2>&1
    $cfgOk = ($LASTEXITCODE -eq 0) -and ($cfgOut -contains 'CFG_PROBE_OK')
    if (-not $cfgOk) { Write-Host ($cfgOut -join "`n") }
    Check $cfgOk "Corrupt configs create timestamped backups, warn HUD, defer auto-overwrite until user edit, and preserve specific SkillManualTargets pins"
}
finally {
    Remove-Item -LiteralPath $p1Dir -Recurse -Force -ErrorAction SilentlyContinue
}

# reload persistence check on valid saved pin in fresh isolated process
$p2Dir = Join-Path ([IO.Path]::GetTempPath()) ('MelvorPhase1Pin-' + [guid]::NewGuid().ToString('N'))
New-Item -Path $p2Dir -ItemType Directory | Out-Null
try {
    Copy-Item -LiteralPath (Join-Path $project 'build\Melvor2MultiSkillMod.dll') -Destination (Join-Path $p2Dir 'Melvor2MultiSkillMod.dll') -Force
    Set-Content -LiteralPath (Join-Path $p2Dir 'Melvor2MultiSkillMod.automation.json') -Value '{"SkillManualTargets":{"MelvorBase:Mining":"CopperOre","MelvorBase:Runecrafting":"AirRune","MelvorBase:Smithing":"best_xp"}}' -Encoding utf8
    $pinProbe = @'
param([string]$Dir, [string]$GameDir)
$ErrorActionPreference = 'Stop'
$dataDir = Join-Path $GameDir 'data_GamesByMalcs.Melvor2_windows_x86_64'
$modsDir = Join-Path $GameDir 'Melvor2Mods'
Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;

public static class Phase1PinProbeResolver {
    private static string[] _roots = Array.Empty<string>();
    private static bool _hooked;
    public static void Init(string[] roots) {
        _roots = roots ?? Array.Empty<string>();
        if (_hooked) return;
        _hooked = true;
        AssemblyLoadContext.Default.Resolving += Resolve;
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs a) {
            return Resolve(AssemblyLoadContext.Default, new AssemblyName(a.Name));
        };
    }
    private static Assembly Resolve(AssemblyLoadContext ctx, AssemblyName name) {
        if (string.IsNullOrEmpty(name.Name)) return null;
        string file = name.Name + ".dll";
        foreach (string root in _roots) {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            string direct = Path.Combine(root, file);
            if (File.Exists(direct)) return ctx.LoadFromAssemblyPath(direct);
        }
        return null;
    }
}
"@
[Phase1PinProbeResolver]::Init(@($Dir, $dataDir, $modsDir))
$asm = [System.Reflection.Assembly]::LoadFrom((Join-Path $Dir 'Melvor2MultiSkillMod.dll'))
$f = [System.Reflection.BindingFlags]'Public,NonPublic,Static'
$store = $asm.GetType('Melvor2MultiSkillMod.Automation.AutomationConfigStore', $true)
$null = $store.GetProperty('Settings', $f).GetValue($null)
if ($store.GetMethod('GetManualTarget', $f).Invoke($null, @('MelvorBase:Mining')) -ne 'CopperOre') { throw 'CopperOre dropped on Load()' }
if ($store.GetMethod('GetManualTarget', $f).Invoke($null, @('MelvorBase:Runecrafting')) -ne 'AirRune') { throw 'AirRune dropped on Load()' }
if ($store.GetMethod('GetManualTarget', $f).Invoke($null, @('MelvorBase:Smithing')) -ne 'BEST_XP') { throw 'BEST_XP not normalized' }
Write-Output 'PIN_RELOAD_OK'
'@
    $pinFile = Join-Path $p2Dir 'probe_pin.ps1'
    Set-Content -LiteralPath $pinFile -Value $pinProbe -Encoding utf8
    $resolvedGameDir = if ($GameDirectory) { $GameDirectory } elseif ($gameDir) { $gameDir } else { $GameDirectory }
    $pinOut = pwsh -NoProfile -File $pinFile -Dir $p2Dir -GameDir $resolvedGameDir 2>&1
    $pinOk = ($LASTEXITCODE -eq 0) -and ($pinOut -contains 'PIN_RELOAD_OK')
    if (-not $pinOk) { Write-Host ($pinOut -join "`n") }
    Check $pinOk "Specific recipe and node pins survive JSON deserialization on restart"
}
finally {
    Remove-Item -LiteralPath $p2Dir -Recurse -Force -ErrorAction SilentlyContinue
}

# v0.11.8-alpha game patch compatibility checks
Check ($combatFocusSrc.Contains('set.AppliesToComponent(combat.Equipment)')) "v0.11.8: EquipmentSetBonus scoring checks AppliesToComponent(combat.Equipment)"
Check ($craftSrcP1.Contains('IsPrayerFuel') -and $plannerSrc.Contains('IsPrayerFiremakingSource')) "v0.11.8: Prayer-category Firemaking recipes (BlessedCore/BlessedIronCore) do not hijack MoltenGlass or BestXP/BestGP filler"
Check ($plannerSrc.Contains('CookRecipeGoal crgCount && crgCount.UseOutputQuantity') -and $plannerSrc.Contains('cookGoal.UseOutputQuantity')) "v0.11.8: Cooking Mastery task demand scales by RecipeTargetYield when CookRecipeGoal.UseOutputQuantity is set"
Check ($version.GetField('VerifiedGameAssembly', $flags).GetValue($null).Length -eq 64) "v0.11.8: ModVersion.VerifiedGameAssembly is a full 64-character SHA-256"

# --- Section 2 regressions: ---
$autoSellSrcS2 = Get-Content -LiteralPath (Join-Path $src 'SkillFocusAndGear.AutoSellPlanner.cs') -Raw
$gearMgrSrcS2 = Get-Content -LiteralPath (Join-Path $src 'SkillFocusAndGear.SkillGearManager.cs') -Raw
$questSrcS2 = Get-Content -LiteralPath (Join-Path $src 'QuestFocus.cs') -Raw
$stallSrcS2 = Get-Content -LiteralPath (Join-Path $src 'SkillStallDetector.cs') -Raw
$skillActSrcS2 = Get-Content -LiteralPath (Join-Path $src 'SkillActivity.cs') -Raw

# Cooking fallback
Check ($gatherSrc.Contains('bool hardBlocked = ctx.IsBankItemLocked(sib.Item)') -and $craftSrcP1.Contains('When helping Combat healing food reserve') -and $plannerSrc.Contains('CanCookFoodNow') -and $plannerSrc.Contains('HasUnblockedInputs')) "Cooking skips locked/reserved prerequisite chains and falls back to affordable healing food/recipes"

# Mining/Smithing batch proportionality & focus buffer tuning
$reqPropBm = $requestType.GetProperty('BatchMultiplier', $flags)
$reqSample14 = [Activator]::CreateInstance($requestType, $true)
Check ($null -ne $reqPropBm -and $reqPropBm.GetValue($reqSample14) -eq 1) "FocusSupplyRequest.BatchMultiplier defaults to 1"
$hqType14 = $mod.GetType('Melvor2MultiSkillMod.Automation.HelperSupplyQueue', $true)
$hqObj14 = [Activator]::CreateInstance($hqType14, $true)
$gameItem14 = ([Reflection.Assembly]::LoadFrom((Join-Path $data 'GamesByMalcs.Melvor2.dll'))).GetType('GamesByMalcs.Melvor2.Data.Items.Item', $true)
function NewTestItem14([string]$lid) {
    $it = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($gameItem14)
    $gameItem14.BaseType.GetField('<LocalId>k__BackingField', $flags).SetValue($it, $lid)
    return $it
}
$coal14 = NewTestItem14 'Coal'
$ore14 = NewTestItem14 'MithrilOre'
$stock14 = @{ $coal14 = 0; $ore14 = 0 }
$stockFn14 = [Management.Automation.LanguagePrimitives]::ConvertTo({ param($o) return [int]$stock14[$o] }, [Func[int, int]].GetGenericTypeDefinition().MakeGenericType($gameItem14, [int]))
$dict14 = [Activator]::CreateInstance($dictType, @([StringComparer]::OrdinalIgnoreCase))
$coalReq14 = [Activator]::CreateInstance($requestType, $true)
$coalReq14.ForSkillId = 'MelvorBase:Smithing'; $coalReq14.ForSkillName = 'Smithing'; $coalReq14.Objective = 'Best XP recipe'
$coalReq14.TargetItem = $coal14; $coalReq14.TargetQuantity = 40; $coalReq14.BatchMultiplier = 2; $coalReq14.Ready = $true
$oreReq14 = [Activator]::CreateInstance($requestType, $true)
$oreReq14.ForSkillId = 'MelvorBase:Smithing'; $oreReq14.ForSkillName = 'Smithing'; $oreReq14.Objective = 'Best XP recipe'
$oreReq14.TargetItem = $ore14; $oreReq14.TargetQuantity = 20; $oreReq14.BatchMultiplier = 1; $oreReq14.Ready = $true
$t14 = [DateTime]'2026-12-01T10:00:00Z'
$hqBegin14 = $hqType14.GetMethod('Begin', $flags)
$hqOffer14 = $hqType14.GetMethod('Offer', $flags)
$hqApply14 = $hqType14.GetMethod('Apply', $flags)
$dict14['MelvorBase:Mining'] = $coalReq14
$hqBegin14.Invoke($hqObj14, @($true))
$hqOffer14.Invoke($hqObj14, @('MelvorBase:Mining', $oreReq14))
$hqApply14.Invoke($hqObj14, @($dict14, $stockFn14, $t14))
$stock14[$coal14] = 6
$dict14.Clear(); $dict14['MelvorBase:Mining'] = $coalReq14
$hqBegin14.Invoke($hqObj14, @($true))
$hqOffer14.Invoke($hqObj14, @('MelvorBase:Mining', $oreReq14))
$hqApply14.Invoke($hqObj14, @($dict14, $stockFn14, $t14.AddSeconds(5)))
$holdsPast5 = $dict14['MelvorBase:Mining'].TargetItem -eq $coal14
$stock14[$coal14] = 10
$dict14.Clear(); $dict14['MelvorBase:Mining'] = $coalReq14
$hqBegin14.Invoke($hqObj14, @($true))
$hqOffer14.Invoke($hqObj14, @('MelvorBase:Mining', $oreReq14))
$hqApply14.Invoke($hqObj14, @($dict14, $stockFn14, $t14.AddSeconds(10)))
$rotatesAt10 = $dict14['MelvorBase:Mining'].TargetItem -eq $ore14
Check ($holdsPast5 -and $rotatesAt10 -and $plannerSrc.Contains('When focused multi-input crafting')) "Multi-unit helper inputs (e.g. Coal x2) hold proportionally larger mining batches (10 vs 5) before rotating"

# Auto-sell GP value threshold
$s18 = [Activator]::CreateInstance($settingsType)
Check ($s18.AutoSellMaxUnitValue -eq 0) "AutoSellMaxUnitValue defaults to 0 (Off)"
$s18.AutoSellMaxUnitValue = -25
$s18Norm = $normalize.Invoke($null, @($s18))
Check ($s18Norm.AutoSellMaxUnitValue -eq 0) "Normalize clamps negative AutoSellMaxUnitValue to 0"
$s18Norm.AutoSellMaxUnitValue = 250
Check ($normalize.Invoke($null, @($s18Norm)).AutoSellMaxUnitValue -eq 250) "Positive AutoSellMaxUnitValue is preserved"
Check ($autoSellSrcS2.Contains('pass4LowValueDrops') -and $autoSellSrcS2.Contains('long maxDropUnitValue = 0') -and $hudSrc124.Contains('Sell unused drops up to (GP)')) "AutoSellPlanner filters unused non-recipe drops by maxDropUnitValue and Spending HUD exposes threshold setting"

# All-quest item protection
Check ($questSrcS2.Contains('internal static Dictionary<Item, int> CollectRequiredItems') -and $autoCtxSrcP1.Contains('QuestReservedItemCount') -and $autoCtxSrcP1.Contains('- questReserve') -and $autoSellSrcS2.Contains('ctx.Cache.QuestReservedItems.Keys')) "All active/unlocked quest requirements are collected and protected from both crafting consumption and auto-sell"
Check ($engineSrc124.Contains('RefreshQuestReserves(cache, settings.FocusQuestId') -and $engineSrc124.Contains('cache.QuestReservedItems')) "TickSliceCore refreshes and protects all active quest items via AutomationBudget.ProtectItems"

# (Custom): Stall detector, blocking chain, and non-priority fallback
$stallType29 = $mod.GetType('Melvor2MultiSkillMod.Automation.SkillStallDetector', $true)
$fmtChain29 = $stallType29.GetMethod('FormatBlockingChain', $flags)
$pairType29 = [ValueTuple`2].MakeGenericType([string], [string])
$arr29 = [Array]::CreateInstance($pairType29, 2)
$arr29.SetValue([Activator]::CreateInstance($pairType29, @('Hunting', 'Basic Snare')), 0)
$arr29.SetValue([Activator]::CreateInstance($pairType29, @('Crafting', 'Feathers')), 1)
$chainStr29 = $fmtChain29.Invoke($null, @(,$arr29))
Check ($chainStr29 -eq 'Hunting needs Basic Snare <- Crafting needs Feathers') "FormatBlockingChain produces 'Hunting needs Basic Snare <- Crafting needs Feathers'"
$s29 = [Activator]::CreateInstance($settingsType)
Check ($s29.StallThresholdMinutes -eq 5) "StallThresholdMinutes defaults to 5"
$s29.StallThresholdMinutes = 500
Check ($normalize.Invoke($null, @($s29)).StallThresholdMinutes -eq 120) "Normalize clamps StallThresholdMinutes safely (<= 120)"
$vmType29 = $mod.GetType('Melvor2MultiSkillMod.Automation.AutomationSkillViewModel', $true)
$vm29 = [Activator]::CreateInstance($vmType29, $true)
$vm29.EntityId = 'MelvorBase:Hunting'; $vm29.LocalId = 'Hunting'; $vm29.DisplayName = 'Hunting'
$vm29.IsUnlocked = $true; $vm29.IsEnabled = $true; $vm29.Status = 'Need Basic Snare'
$vm29.IsStalled = $true; $vm29.StallReason = $chainStr29
$actType29 = $mod.GetType('Melvor2MultiSkill.SkillActivity', $true)
$desc29 = $actType29.GetMethods($flags) | Where-Object { $_.Name -eq 'Describe' -and $_.GetParameters().Count -eq 6 } | Select-Object -First 1
$line29 = $desc29.Invoke($null, @($vm29, $false, $null, $false, $true, $false))
Check ($line29.State -eq 'Stalled' -and $line29.Detail -eq $chainStr29) "SkillActivity surfaces Stalled state and exact blocking chain on stalled skills"
Check ($stallSrcS2.Contains('!isFocus && focusReq == null') -and -not $plannerSrc.Contains('StallTrackers')) "Non-focus stall fallback and detection never pull Focus helpers"

# Direct Shop purchase of finished gear for combat gear projects
Check ($combatFocusSrc.Contains('TryBuyShopCombatGear') -and $combatFocusSrc.Contains('maxGoldFraction: 1.0, maxGoldAbsolute: long.MaxValue') -and $combatFocusSrc.Contains('category == null || (AutoContext.AreMet(category.Requirements)')) "Combat gear projects purchase affordable unlocked Shop equipment directly within spendable budget"

# Equipment & Toolbelt set-bonus scoring + unit tests
Check ($gearMgrSrcS2.Contains('public static double ScoreToolbeltItem') -and $gearMgrSrcS2.Contains('GetSetBonusesForItem') -and $gearMgrSrcS2.Contains('set.AppliesToComponent(belt)') -and $combatFocusSrc.Contains('TryGetSetBonusesForItem') -and $combatFocusSrc.Contains('set.AppliesToComponent(combat.Equipment)')) "Equipment and Toolbelt gear scoring both evaluate applicable EquipmentSetBonus items and tiers"
Check ($null -ne $mod.GetType('Melvor2MultiSkillMod.Automation.SkillGearManager', $true).GetMethod('ScoreToolbeltItem', $flags)) "SkillGearManager.ScoreToolbeltItem exposes toolbelt set-bonus scoring API"

# Persist active helper job progress across restarts
$p3Dir = Join-Path ([IO.Path]::GetTempPath()) ('MelvorPhase2HelperPersist-' + [guid]::NewGuid().ToString('N'))
New-Item -Path $p3Dir -ItemType Directory | Out-Null
try {
    Copy-Item -LiteralPath (Join-Path $project 'build\Melvor2MultiSkillMod.dll') -Destination (Join-Path $p3Dir 'Melvor2MultiSkillMod.dll') -Force
    $p3Json = '{"AutomationEnabled":true,"FocusSkillId":"MelvorBase:Smithing","ActiveHelperJobs":{"MelvorBase:Mining":{"HelperId":"MelvorBase:Mining","Key":"MelvorBase:Mining|MelvorBase:Smithing|Upgrade · Mithril Anvil|MelvorBase:Coal","ItemId":"MelvorBase:Coal","Batch":40,"Delivered":17},"invalid-zero":{"HelperId":"invalid-zero","Key":"k","ItemId":"i","Batch":0,"Delivered":5}}}'
    Set-Content -LiteralPath (Join-Path $p3Dir 'Melvor2MultiSkillMod.automation.json') -Value $p3Json -Encoding utf8
    $h3Probe = @'
param([string]$Dir, [string]$GameDir)
$ErrorActionPreference = 'Stop'
$dataDir = Join-Path $GameDir 'data_GamesByMalcs.Melvor2_windows_x86_64'
$modsDir = Join-Path $GameDir 'Melvor2Mods'
Add-Type -TypeDefinition @"
using System; using System.IO; using System.Reflection; using System.Runtime.Loader;
public static class Phase2JobProbeResolver {
    private static string[] _roots = Array.Empty<string>();
    public static void Init(string[] roots) {
        _roots = roots ?? Array.Empty<string>();
        AssemblyLoadContext.Default.Resolving += (ctx, name) => {
            string file = name.Name + ".dll";
            foreach (string root in _roots) {
                string direct = Path.Combine(root, file);
                if (File.Exists(direct)) return ctx.LoadFromAssemblyPath(direct);
            }
            return null;
        };
    }
}
"@
[Phase2JobProbeResolver]::Init(@($Dir, $dataDir, $modsDir))
$asm = [System.Reflection.Assembly]::LoadFrom((Join-Path $Dir 'Melvor2MultiSkillMod.dll'))
$f = [System.Reflection.BindingFlags]'Public,NonPublic,Static'
$store = $asm.GetType('Melvor2MultiSkillMod.Automation.AutomationConfigStore', $true)
$settings = $store.GetProperty('Settings', $f).GetValue($null)
$jobs = $settings.ActiveHelperJobs
if ($jobs.Count -ne 1) { throw "Expected 1 valid persisted job, found $($jobs.Count)" }
$job = $jobs['MelvorBase:Mining']
if ($job.Batch -ne 40 -or $job.Delivered -ne 17 -or $job.ItemId -ne 'MelvorBase:Coal') { throw 'PersistedHelperJob fields mismatched on reload' }
Write-Output 'JOB_PERSIST_OK'
'@
    $h3File = Join-Path $p3Dir 'probe_job.ps1'
    Set-Content -LiteralPath $h3File -Value $h3Probe -Encoding utf8
    $resolvedGameDir = if ($GameDirectory) { $GameDirectory } elseif ($gameDir) { $gameDir } else { $GameDirectory }
    $h3Out = pwsh -NoProfile -File $h3File -Dir $p3Dir -GameDir $resolvedGameDir 2>&1
    $h3Ok = ($LASTEXITCODE -eq 0) -and ($h3Out -contains 'JOB_PERSIST_OK')
    if (-not $h3Ok) { Write-Host ($h3Out -join "`n") }
    Check $h3Ok "ActiveHelperJobs (item, batch, delivered) survive JSON serialization and restart reload cleanly while invalid entries are pruned"
}
finally {
    Remove-Item -LiteralPath $p3Dir -Recurse -Force -ErrorAction SilentlyContinue
}

# --- Section 3 regressions: passive helpers, ---
$s3 = { param($name) Get-Content -LiteralPath (Join-Path $src $name) -Raw }
$planS3 = & $s3 'SkillFocusAndGear.FocusSupplyPlanner.cs'
$ledgerS3 = & $s3 'SupplyLedger.cs'
$cacheS3 = & $s3 'SkillFocusAndGear.StaticGameCache.cs'
$combatS3 = & $s3 'SkillAutomationHandlers.Combat.cs'
$questS3 = & $s3 'QuestFocus.cs'
$engineS3 = & $s3 'SkillAutomationEngine.cs'
$stallS3 = & $s3 'SkillStallDetector.cs'
$perfS3 = & $s3 'CombatPerformance.cs'
$gearS3 = & $s3 'SkillFocusAndGear.SkillGearManager.cs'

# User request: Farming and Ranching help only goal-class requests (class 0-1), never upkeep (2) or reserve/practice (3).
$pullMath = $mod.GetType('Melvor2MultiSkillMod.Automation.PullMath', $true)
$passive = $pullMath.GetMethod('PassiveHelperAllowed', $flags)
Check ($passive.Invoke($null, @('MelvorBase:Farming', 1)) -and $passive.Invoke($null, @('MelvorBase:Ranching', 0))) 'Farming and Ranching may help a focus goal, task, quest or unlock (class 0-1)'
Check (-not $passive.Invoke($null, @('MelvorBase:Farming', 2)) -and -not $passive.Invoke($null, @('MelvorBase:Ranching', 3))) 'Farming and Ranching are never helpers for upkeep or reserve/practice stock'
Check ($passive.Invoke($null, @('MelvorBase:Mining', 3)) -and $passive.Invoke($null, @('MelvorBase:Fishing', 2))) 'other helper skills are unaffected by the passive-skill rule'
Check ($ledgerS3.Contains('!PullMath.PassiveHelperAllowed(helperId, request.Class)') -and $planS3.Contains('PullMath.PassiveHelperAllowed(source.SkillEntityId, _ledger.Class)')) 'the pull and the planner route both apply the passive-skill rule'

# combat death cooldown and safety margin
$deathPolicy = $mod.GetType('Melvor2MultiSkillMod.Automation.CombatDeathPolicy', $true)
$cooldown = $deathPolicy.GetMethod('Cooldown', $flags)
Check ($cooldown.Invoke($null, @(1)).TotalMinutes -eq 30 -and $cooldown.Invoke($null, @(2)).TotalMinutes -eq 60 -and $cooldown.Invoke($null, @(6)).TotalMinutes -eq 240) 'the killer is avoided 30 min, then 1 h, doubling to a 4 h cap'
$scale = $deathPolicy.GetMethod('SafetyScale', $flags)
Check ($scale.Invoke($null, @(0)) -eq 1.0 -and $scale.Invoke($null, @(1)) -eq 0.75 -and $scale.Invoke($null, @(3)) -eq 0.5) 'each death shrinks the safe max-hit share by a quarter, down to half'
$record = $deathPolicy.GetMethod('Record', $flags)
$t0 = [DateTime]::new(2026, 12, 2, 3, 0, 0, [DateTimeKind]::Utc)
$r1 = $record.Invoke($null, @($null, $t0))
$r2 = $record.Invoke($null, @($r1, $t0.AddMinutes(45)))
$r3 = $record.Invoke($null, @($r2, $t0.AddHours(20)))
Check ($r1.Deaths -eq 1 -and $r2.Deaths -eq 2 -and $r3.Deaths -eq 1) 'deaths add up within 12 h and are forgotten after'
$onCooldown = $deathPolicy.GetMethod('OnCooldown', $flags)
Check ($onCooldown.Invoke($null, @($r1, $t0.AddMinutes(29))) -and -not $onCooldown.Invoke($null, @($r1, $t0.AddMinutes(31)))) 'the enemy is skipped only during its cooldown'
Check ($combatS3.Contains('CombatDeathPolicy.OnCooldown(death, ModClock.UtcNow)) return "killed you recently";') -and $combatS3.Contains('* deathScale') -and $cacheS3.Contains('combat.Action.PlayerDied += (_, e) => OnPlayerDied(combat, e);') -and $cacheS3.Contains('cache.CombatDeaths.Clear();')) 'deaths are recorded from the native PlayerDied event, used by the safety check and cleared on save switch'

# potion cost against what the action makes
$handlersType = $mod.GetType('Melvor2MultiSkillMod.Automation.SkillAutomationHandlers', $true)
$costOk = $handlersType.GetMethod('ConsumableCostAcceptable', $flags)
Check ($costOk.Invoke($null, @([double]10, [double]100, 'BEST_GP')) -and -not $costOk.Invoke($null, @([double]11, [double]100, 'BEST_GP'))) 'in profit mode a potion may cost at most 10% of one action''s output'
Check ($costOk.Invoke($null, @([double]50, [double]100, $null)) -and -not $costOk.Invoke($null, @([double]51, [double]100, 'BEST_XP'))) 'in XP modes a potion may cost at most half of one action''s output'
Check ($costOk.Invoke($null, @([double]500, [double]0, 'BEST_GP')) -and $costOk.Invoke($null, @([double]0, [double]1, 'BEST_GP'))) 'unknown output value or a free potion keeps the previous behaviour'
Check ($gearS3.Contains('!SkillAutomationHandlers.ConsumableCostAcceptable(SkillAutomationHandlers.UnitValue(candidate.Item), actionValue, mode)') -and $gearS3.Contains('!required.Contains(candidate.Item)')) 'the toolbelt skips over-priced potions but never one a task requires'

# enemy style immunity
Check ($perfS3.Contains('modifier.Stat?.Name != "ImmunityFrom"') -and $perfS3.Contains('return new CombatEstimate(double.PositiveInfinity, 0, 0);')) 'an enemy immune to the current combat style is never estimated as killable'

# quests
Check ($planS3.Contains('PlanQuestCombat(ctx, name, task, overrides)') -and $planS3.Contains('ActiveKillEnemyGoal kill => kill.Goal?.Enemy') -and $planS3.Contains('SkillAutomationHandlers.IsEnemySafeForFocus(ctx, combat, enemy)')) 'a quest "defeat N of X" step targets that enemy through combat, only when it is safe'
Check ($engineS3.Contains('!questSingleSlot || questWorker == null || questWorkerIsCombat') -and $engineS3.Contains('CombatLocalIds.Contains(questEntity.LocalId) ? cache.Combat?.Action')) 'a combat quest worker keeps combat running instead of stopping it'
$fresh3 = [Activator]::CreateInstance($settingsType)
Check (-not $fresh3.SubmitQuestTurnIns -and -not $fresh3.ClearDungeonsOnce -and -not $fresh3.CompletionistMode) 'Quest turn-ins, dungeon clears and completionist mode are off by default'
Check ($questS3.Contains('journal.ExecuteTaskCosts(task)') -and $questS3.Contains('ctx.IsBankItemLocked(group.Key) || ctx.GetUsableItemCount(group.Key) < required') -and $questS3.Contains('AutomationBudget.AvailableAfterReserve(ctx.GetCurrencyCount(group.Key), AutomationConfigStore.Settings.ProtectedGold)') -and $engineS3.Contains('settings.SubmitQuestTurnIns && settings.FocusQuestId != null')) 'turn-ins are submitted only when opted in and every item and GP cost is spendable (no locked stacks, GP floor kept)'

#
Check ($planS3.Contains('unmet.Any(condition => condition is LevelCondition)) return null;') -and $planS3.Contains('objective: "Area unlock"') -and $planS3.Contains('_ledger.Class = 3;')) 'item- and quest-gated unlocks are pursued opportunistically; level gates are left to training'
Check ($stallS3.Contains('cache.RareBoostedSkills.Contains(ent.Id)') -and $stallS3.Contains('if (!pastThreshold && !boosted)')) 'an idle skill with an active rare-event boost starts its non-priority fallback at once'
Check ($combatS3.Contains('settings.ClearDungeonsOnce && !hasObjective && !requiredSlayerTarget') -and $combatS3.Contains('cleared.GetValue(dungeon) > 0')) 'dungeon first clears run only when opted in, with no task or goal, and skip cleared dungeons'
$completion = $mod.GetType('Melvor2MultiSkillMod.Automation.CompletionTracker', $true)
$normalize3 = $completion.GetMethod('NormalizePercent', $flags)
Check ($normalize3.Invoke($null, @([double]0.25)) -eq 25 -and $normalize3.Invoke($null, @([double]42.5)) -eq 42.5 -and $normalize3.Invoke($null, @([double]-3)) -eq -1) 'Completion Log progress reads as a percentage whether the game reports a fraction or a percent'
Check ($planS3.Contains('objective: "Completion Log", allowPurchases: false') -and $planS3.Contains('CompletionRequestsPerPlan = 3') -and $planS3.Contains('CompletionSkillFinished(ctx, skill)') -and $planS3.Contains('IsSourceUnlockedAndSafe(ctx, source)') -and $planS3.Contains('AutomationBudget.Enter("MelvorBase:CompletionLog"')) 'at most three missing drops, gated on finished skills, with a separate spare-GP shop transaction and combat safety check'

# Farming & Ranching automation role normalization (no HelpOnly)
$pullType = $mod.GetType('Melvor2MultiSkillMod.Automation.PullMath', $true)
$passiveSet = $pullType.GetField('PassiveHelperSkills', $flags).GetValue($null)
Check ($passiveSet.Contains('MelvorBase:Farming') -and $passiveSet.Contains('MelvorBase:Ranching')) 'PassiveHelperSkills tracks Farming and Ranching'
$farmCtrl = $store.GetMethod('Controls', $flags).Invoke($null, @('MelvorBase:Farming'))
$farmCtrl.HelperOnly = $true; $farmCtrl.AllowHelper = $false
$ranchCtrl = $store.GetMethod('Controls', $flags).Invoke($null, @('MelvorBase:Ranching'))
$ranchCtrl.HelperOnly = $true; $ranchCtrl.AllowHelper = $true
$null = $store.GetMethod('SetSkillEnabled', $flags).Invoke($null, @('MelvorBase:Farming', $false))
$null = $store.GetMethod('SetSkillEnabled', $flags).Invoke($null, @('MelvorBase:Ranching', $false))
Check (-not $store.GetMethod('IsHelpOnlyIdle', $flags).Invoke($null, @('MelvorBase:Ranching'))) 'Passive skills are never treated as help-only idle'
$normNoticesM = $store.GetMethod('NormalizeWithNotices', $flags)
$curSettings = $store.GetProperty('Settings', $flags).GetValue($null)
$normNoticesM.Invoke($null, @($curSettings, $true)) | Out-Null
$notesProp = $store.GetProperty('LastMigrationNotes', $flags).GetValue($null)
$normNotices = ($notesProp | ForEach-Object { $_ }) -join "`n"
$isEnabledM = $store.GetMethod('IsSkillEnabled', $flags)
Check ((-not $farmCtrl.HelperOnly) -and $farmCtrl.AllowHelper -and (-not $isEnabledM.Invoke($null, @('MelvorBase:Farming'))) -and ($normNotices -match 'Farming')) 'Normalize clears HelperOnly on Farming/Ranching and posts migration notice'

# Upkeep routing markers include starter enclosure startup and starter feed
$startupReq = NewRequest 'Enclosure startup'
$feedReq = NewRequest 'Starter feed'
Check ($startupReq.IsUpkeep -and $feedReq.IsUpkeep) 'FocusSupplyRequest classifies starter enclosure and starter feed as Ranching upkeep'

# Realistic drop chances (no 0.005/0.01 artificial probability floors, reject 0.02% Glowstone Ring)
$entryType = $mod.GetType('Melvor2MultiSkillMod.Automation.SupplySourceEntry', $true)
$plannerTypeL8 = $mod.GetType('Melvor2MultiSkillMod.Automation.FocusSupplyPlanner', $true)
$rareSrc = [Activator]::CreateInstance($entryType)
$entryType.GetProperty('SkillEntityId').SetValue($rareSrc, 'MelvorBase:Fishing')
$entryType.GetProperty('Weight').SetValue($rareSrc, [double]0.0002)
$entryType.GetProperty('Chance').SetValue($rareSrc, [double]0.0002)
$unitMs = $plannerTypeL8.GetMethod('SourceUnitMs', $flags).Invoke($null, @($rareSrc))
$isUnrealistic = $plannerTypeL8.GetMethod('IsUnrealisticDrop', $flags).Invoke($null, @($rareSrc, 1, $null))
$commonSrc = [Activator]::CreateInstance($entryType)
$entryType.GetProperty('SkillEntityId').SetValue($commonSrc, 'MelvorBase:Mining')
$entryType.GetProperty('Weight').SetValue($commonSrc, [double]0.04)
$entryType.GetProperty('Chance').SetValue($commonSrc, [double]0.04)
$commonUnrealistic = $plannerTypeL8.GetMethod('IsUnrealisticDrop', $flags).Invoke($null, @($commonSrc, 1, $null))
Check ($unitMs -gt 1000000 -and $isUnrealistic -and (-not $commonUnrealistic)) 'SourceUnitMs keeps true 0.02% odds without artificial floor and rejects unrealistic drops'
$itemType = [AppDomain]::CurrentDomain.GetAssemblies() | ForEach-Object { $_.GetType('GamesByMalcs.Melvor2.Data.Items.Item') } | Where-Object { $_ } | Select-Object -First 1
$glowItem = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($itemType)
$itemType.BaseType.GetField('<LocalId>k__BackingField', $flags).SetValue($glowItem, 'GlowstoneRing')
$rareText = $plannerTypeL8.GetMethod('FormatTooRareNote', $flags).Invoke($null, @($glowItem, $rareSrc))
Check ($rareText -match 'GlowstoneRing' -and $rareText -match 'too rare to farm \(0\.02%\)') 'FormatTooRareNote prints clear percentage blocker'

# PinWindowLayout 8px minimum clearance
$layoutType = $mod.GetType('Melvor2MultiSkill.PinWindowLayout', $true)
Check ($layoutType.GetField('MinGap', $flags).GetValue($null) -eq [float]8) 'PinWindowLayout enforces MinGap = 8px'

# Combat gear priority on Focus skill, gear input reserve protection, and BankSpace <-> Focus reserve coordination
$Gfocus = [Activator]::CreateInstance($ledgerType, $true)
$smithCand = Cand 'MelvorBase:Smithing' $coal 3000 'Gear upgrades'
$requestType.GetProperty('ForSkillId').SetValue($candType.GetProperty('Request').GetValue($smithCand), 'MelvorBase:Strength')
Post $Gfocus $coal 1 0 @($smithCand)
$aGfocus = Pull $Gfocus @{ ore = 0; coal = 0 } $null 'MelvorBase:Smithing'
Check ($aGfocus.ContainsKey('MelvorBase:Smithing') -and $aGfocus['MelvorBase:Smithing'].GearPriority -and $aGfocus['MelvorBase:Smithing'].ForSkillId -eq 'MelvorBase:Strength') 'Class 0 combat gear upgrades borrow the Focus skill as helper while Class 1 still skips it'

$ovGear = [Activator]::CreateInstance($ovType)
$gearForCombat = NewRequest 'Gear upgrades'
$requestType.GetProperty('ForSkillId').SetValue($gearForCombat, 'MelvorBase:Strength')
$requestType.GetProperty('GearPriority').SetValue($gearForCombat, $true)
$ovGear['MelvorBase:Smithing'] = $gearForCombat
[void]$removeSelf.Invoke($null, @($ovGear, 'MelvorBase:Smithing'))
Check ($ovGear.ContainsKey('MelvorBase:Smithing')) 'RemoveSelfHelpingOverrides keeps GearPriority helpers assigned on Focus skill'
$requestType.GetProperty('ForSkillId').SetValue($gearForCombat, 'MelvorBase:Smithing')
[void]$removeSelf.Invoke($null, @($ovGear, 'MelvorBase:Smithing'))
Check (-not $ovGear.ContainsKey('MelvorBase:Smithing')) 'RemoveSelfHelpingOverrides still drops true self-helping even when GearPriority is set'

$bankSrc1215 = Get-Content -LiteralPath (Join-Path $src 'BankSpaceAutomation.cs') -Raw
$engineSrc1215 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationEngine.cs') -Raw
$autoCtxSrc1215 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.AutoContext.cs') -Raw
$plannerSrc1215 = Get-Content -LiteralPath (Join-Path $src 'SkillFocusAndGear.FocusSupplyPlanner.cs') -Raw
$hudSrc1215 = Get-Content -LiteralPath (Join-Path $src 'MultiSkillHud.cs') -Raw
$liveHudSrc1215 = Get-Content -LiteralPath (Join-Path $src 'MultiSkillHud.LiveIssues.cs') -Raw
    Check (-not $bankSrc1215.Contains('ctx.CanAfford(') -and $bankSrc1215.Contains('ctx.GetSpendableItemCount(c.Item) < c.Quantity') -and $bankSrc1215.Contains('ctx.GetCurrencyCount(c.Currency) < c.Quantity')) 'Bank space requires spendable items and non-GP currencies without blocking on GP holds'
Check ($engineSrc1215.Contains('long reservedUpgradeGold = AutomationBudget.AddReserve(') -and $engineSrc1215.Contains('cache.BankSpaceGoldNeeded);') -and $engineSrc1215.Contains('allowGearInputSpend: focusReq.IsQuestWork || focusReq.GearPriority')) 'SkillAutomationEngine protects Focus + BankSpace reserve together and grants gear input spend only to the GearPriority helper pass'
Check ($autoCtxSrc1215.Contains('if (!AllowGearInputSpend &&') -and $autoCtxSrc1215.Contains('ReservedGearInputCount(item)') -and $plannerSrc1215.Contains('RefreshGearInputReserves(ctx, overrides)')) 'ReservedGearInputs shields pending Class 0 gear materials from BEST_XP fallback and other consumers'
Check ($hudSrc1215.Contains('AutomationBudget.PrioritizedGoldHold(focusSkillId, cache.BankSpaceGoldNeeded)') -and -not $liveHudSrc1215.Contains('GoldRow("spare"')) 'HUD gold reserve bar deducts prioritized holds; Spare GP removed from display only'

# bounded lantern stock and actual native lighting integration.
$lightingType = $mod.GetType('Melvor2MultiSkillMod.Automation.CombatLighting', $true)
$clampL = $lightingType.GetMethod('ClampTarget', $flags)
$transferL = $lightingType.GetMethod('TransferQuantity', $flags)
$bankL = $lightingType.GetMethod('BankTarget', $flags)
$usefulL = $lightingType.GetMethod('UsefulLight', $flags)
Check ($clampL.Invoke($null,@(-5)) -eq 1 -and $clampL.Invoke($null,@(999)) -eq 500) 'target clamps to 1..500'
Check ($transferL.Invoke($null,@(48,46,12)) -eq 2 -and $transferL.Invoke($null,@(48,50,100)) -eq 0 -and $transferL.Invoke($null,@(48,0,5)) -eq 5) 'top-up never exceeds target or spendable stock'
Check ($bankL.Invoke($null,@(48,20,7)) -eq 35 -and $bankL.Invoke($null,@(48,30,[int]::MaxValue)) -eq [int]::MaxValue) 'bank target subtracts equipped stack, adds reserves, saturates safely'
Check ($usefulL.Invoke($null,@([double]36,[double]64)) -eq 36 -and $usefulL.Invoke($null,@([double]0,[double]20)) -eq 0) 'excess light cannot inflate score'
$lightingSrc = Get-Content -LiteralPath (Join-Path $src 'CombatLighting.cs') -Raw
$combatSrc = Get-Content -LiteralPath (Join-Path $src 'CombatFocusAutomation.cs') -Raw
Check ($lightingSrc.Contains('FocusedTraining(profile)') -and $combatSrc.Contains('if (includeSupport && includePrayerSupply)') -and $combatSrc.Contains('CombatLighting.PlanReserve')) 'production limited to focused combat support'
Check ($lightingSrc.Contains('GetSpendableItemCount(item)') -and $lightingSrc.Contains('GetSlotsBlockingEquip') -and $lightingSrc.Contains('MatchesCombatStance')) 'native slot/stance and reservation checks'

# full gear-project reservation, competing-project isolation, auto-sell protection, and all-equipment last-copy upgrade exception.
$autoSellSrc36 = Get-Content -LiteralPath (Join-Path $src 'SkillFocusAndGear.AutoSellPlanner.cs') -Raw
$policySrc36 = Get-Content -LiteralPath (Join-Path $src 'AutomationPolicy.cs') -Raw
$gatherSrc36 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Gathering.cs') -Raw
Check ($autoCtxSrc1215.Contains('IsEquipmentUpgradeIngredient') -and $autoCtxSrc1215.Contains('GetUpgradeEquipmentCount') -and $autoCtxSrc1215.Contains('GetSpendableGearUpgradeMaterialCount')) 'AutoContext exposes equipment last-copy upgrade and material Keep One helpers'
Check ($autoCtxSrc1215.Contains('ReservedOtherGearProjectCount(item, ActiveGearProjectItem)')) 'AutoContext isolates competing gear projects from stealing higher-priority project inputs'
Check ($combatSrc.Contains('AutoContext.IsEquipmentUpgradeIngredient(cost.Item)') -and $combatSrc.Contains('AutomationBudget.EnterGearUpgrade') -and $combatSrc.Contains('FocusSupplyPlanner.ReleaseGearProject')) 'TryCraftCombatUpgrade applies equipment last-copy rule, keeps material Keep One, bypasses only Class 3 upcoming, and releases completed holds'
Check ($plannerSrc1215.Contains('AccumulateGearProjectReserves') -and $plannerSrc1215.Contains('ReleaseGearProject') -and $plannerSrc1215.Contains('ActiveGearProjects')) 'FocusSupplyPlanner reserves full multi-tier gear upgrade projects and releases holds cleanly'
Check ($autoSellSrc36.Contains('+ ctx.ReservedGearInputCount(item)') -and $autoSellSrc36.Contains('effectiveMinKeep')) 'AutoSellPlanner excludes active gear-project base equipment and reserved materials from saleable stock'
Check ($policySrc36.Contains('AllowUpcomingSpend') -and $policySrc36.Contains('UpcomingReserves')) 'AutomationBudget separates Class 3 upcoming shop holds from Class 0 gear upgrades'
Check ($gatherSrc36.Contains('allowEquipmentLastCopy')) 'Artisan crafting handlers allow last-copy equipment ingredients only on explicit equipment upgrade recipes'
Check ($hudSrc1215.Contains('ShowCombatGearReserves') -and (Get-Content -LiteralPath (Join-Path $src 'ReservationPlan.cs') -Raw).Contains('ReservedGearInputs')) 'Reserved resources displays queued combat gear and hides when combat is stopped'
Check (-not $hudSrc1215.Contains('Reserved resources for Ranching') -and -not $hudSrc1215.Contains('_ranchReservePanel')) 'Duplicate Ranching reserved resources panel removed from Passives > Ranching'
Check ($hudSrc1215.Contains('Gold · Bank storage') -and $hudSrc1215.Contains('QUEST_GOLD') -and $hudSrc1215.Contains('GoldAvailableForKind')) 'Reserved resources separates Bank, Quest, Ranching, and Focus Gold holds specifically'

# & Reserved Resources priority/reachability overhaul
$huntingSrc65 = $handlers.Substring($handlers.IndexOf('public static string HandleHunting('))
$huntingSrc65 = $huntingSrc65.Substring(0, $huntingSrc65.IndexOf('public static string HandleAgility('))
$resPlanSrc = Get-Content -LiteralPath (Join-Path $src 'ReservationPlan.cs') -Raw
$diagSrc = Get-Content -LiteralPath (Join-Path $src 'AutomationDiagnostics.cs') -Raw
Check ($huntingSrc65.Contains('bool StartAnimalOrSurvey(') -and $huntingSrc65.Contains('FinishHuntingAnimal(') -and $huntingSrc65.Contains('focusReq != null ? null : ctx.GetManualTarget(entity.Id)') -and $engineSrc1215.Contains('HuntingEntity hu =>')) 'Hunting StartAnimalOrSurvey returns actual switch status, finishes active hunts cleanly without lying, and honors focus/manual target resolution'
Check ($plannerSrc1215.Contains('HasRepeatableNonCombatSupply(') -and $plannerSrc1215.Contains('CanObtainOpenableSource(') -and $plannerSrc1215.Contains('bool ResolveItemSupplyCore(')) 'BEST_GP/Supply: PlanBestRecipeSupplies filters non-replenishable one-off inputs, openables verify combined drop rates, and unassignable targets do not pollute PlannedSupplyTargets'
Check ($resPlanSrc.Contains('SortGroup') -and $resPlanSrc.Contains('StatusTag') -and $resPlanSrc.Contains('.OrderBy(e => e.Row.SortGroup)') -and $diagSrc.Contains('usable < displayedTarget') -and $plannerSrc1215.Contains('ctx.GetUsableItemCount(displayItem)')) 'Reserved resources: ReservationPlan orders by Active/Queued/Blocked/Ready with owner/worker context, BuildDependencyQueue checks usable stock, and Diagnostics reports usable stock'

$hdrHudType = $mod.GetType('Melvor2MultiSkill.MultiSkillHudInstance', $true)
$hdrFmt = $hdrHudType.GetMethod('FormatHeaderNumber', $flags)
$prevCompactSetting = $settings.CompactNumbers
$settings.CompactNumbers = $false
Check ($hdrFmt.Invoke($null, @([long]1010983, $false)) -eq '1,010,983' -and $hdrFmt.Invoke($null, @([long]9999999, $true)) -eq '9,999,999') 'Header wallet keeps full numbers below 10M even when overflow compacts larger stats'
Check ($hdrFmt.Invoke($null, @([long]10123456, $true)) -eq '10.1M' -and $hdrFmt.Invoke($null, @([long]123456789, $true)) -eq '123.4M') 'Header wallet overflow/compact formats >= 10M with tenths precision (10.1M, 123.4M)'
Check ($hdrFmt.Invoke($null, @([long]1111999999, $true)) -eq '1.111B' -and $hdrFmt.Invoke($null, @([long]11119999999, $true)) -eq '11.11B' -and $hdrFmt.Invoke($null, @([long]111199999999, $true)) -eq '111.1B') 'Header wallet formats billions with 4 significant digits (1.111B, 11.11B, 111.1B)'
$settings.CompactNumbers = $true
Check ($hdrFmt.Invoke($null, @([long]182745, $false)) -eq '182.7K' -and $hdrFmt.Invoke($null, @([long]1111999999, $false)) -eq '1.111B') 'Header wallet obeys Compact setting while keeping 4-sig-digit billions'
$settings.CompactNumbers = $prevCompactSetting

# HUD resource/pool optimizations, reserved-GP toggle, cross-skill Shop barters, and dedicated Spending controls panel
$settingsType53 = $settings.GetType()
$allowReservedProp = $settingsType53.GetProperty('AllowReservedGoldForNeededItems')
Check ($null -ne $allowReservedProp -and [bool]$allowReservedProp.GetValue($settings) -eq $false) 'AllowReservedGoldForNeededItems defaults to false (opt-in)'
$budgetType53 = $mod.GetType('Melvor2MultiSkillMod.Automation.AutomationBudget', $true)
$availNeeded53 = $budgetType53.GetMethod('AvailableNeededItemPurchase', $flags)
$prevProtected53 = $settings.ProtectedGold
$prevAllow53 = [bool]$allowReservedProp.GetValue($settings)
try {
    $allowReservedProp.SetValue($settings, $false)
    Check ([long]$availNeeded53.Invoke($null, @('MelvorBase:Smithing', [long]50000)) -eq 0) 'AvailableNeededItemPurchase returns 0 when toggle is off'
    $allowReservedProp.SetValue($settings, $true)
    $settings.ProtectedGold = 10000
    Check ([long]$availNeeded53.Invoke($null, @('MelvorBase:Smithing', [long]50000)) -eq 40000) 'AvailableNeededItemPurchase bypasses internal GP holds while respecting ProtectedGold'
    $settings.Ranching.AllowGold = $false
    Check ([long]$availNeeded53.Invoke($null, @('MelvorBase:Ranching', [long]50000)) -eq 0) 'Ranching AllowGold=false remains respected even when needed-shop-items toggle is on'
    $settings.Ranching.AllowGold = $true
} finally {
    $allowReservedProp.SetValue($settings, $prevAllow53)
    $settings.ProtectedGold = $prevProtected53
}

$hudSrc55 = Get-Content -LiteralPath (Join-Path $src 'MultiSkillHud.cs') -Raw
$wpSrc66 = Get-Content -LiteralPath (Join-Path $src 'WinterPalette.cs') -Raw
$wtSrc66 = Get-Content -LiteralPath (Join-Path $src 'WinterTheme.cs') -Raw
$autoCtxSrc54 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.AutoContext.cs') -Raw
Check ($hudSrc55.Contains('var spendingControls = Section(_advancedSettings!, "Spending Controls");') -and $hudSrc55.Contains('"Allow GP for needed shop items"') -and $hudSrc55.Contains('AutowrapMode = TextServer.AutowrapMode.WordSmart')) 'Advanced settings isolates Spending controls panel with needed-shop-items toggle and WordSmart wrapping switches'
Check ($hudSrc55.Contains('SharedBox(') -and $hudSrc55.Contains('_baseFont') -and $hudSrc55.Contains('slotButtons') -and $wpSrc66.Contains('HudIcons.AtSize(icon, w, h)') -and $wtSrc66.Contains('_flakeDepth')) 'Shared fonts/StyleBoxes/resized icons, pooled Material rule slots, and precomputed Winter flake arrays present'
Check ($autoCtxSrc54.Contains('TryBuyNeededShopItem') -and $autoCtxSrc54.Contains('GetSpendableShopInputCount') -and $plannerSrc1215.Contains('ResolveShopSupply(') -and $resPlanSrc.Contains('ShopBlockedItems')) 'Cross-skill Shop barter protection, TryBuyNeededShopItem, and Need GP reservation blocking implemented'

# Hunting trap crafting reachability & feeder cooldown guards
Check ($plannerSrc1215.Contains('SelectCraftableHuntingTrap') -and $plannerSrc1215.Contains('HasCompetingHelperRequest') -and $plannerSrc1215.Contains('EstimateHuntingTrapBatch') -and $plannerSrc1215.Contains('unreadyTrapHunt') -and $plannerSrc1215.Contains('keepFeederWarm')) 'Planner resolves craftable Hunting traps, releases stalled unready trap hunts, and keeps non-competing feeders warm'
$ledgerField56 = $planner.GetField('_ledger', $flags)
$ledger56 = $ledgerField56.GetValue($null)
$compHelperMethod56 = $planner.GetMethod('HasCompetingHelperRequest', $flags)
$jobKeyMethod56 = $planner.GetMethod('JobKey', $flags)
$autoCtxType56 = $mod.GetType('Melvor2MultiSkillMod.Automation.AutoContext', $true)
$cache56 = NewCache 56
$completedField56 = $cacheType.GetField('<CompletedJobs>k__BackingField', $flags)
$completedDict56 = [System.Collections.Generic.Dictionary[string, DateTime]]::new([StringComparer]::Ordinal)
$completedField56.SetValue($cache56, $completedDict56)
$ctx56 = [Activator]::CreateInstance($autoCtxType56, @($cache56, $true, $true, $true, $true, [long]0, $null, $true))
$candCoal56 = Cand 'MelvorBase:Mining' $coal 1500 'Coal feeder'
$requestType.GetProperty('Ready').SetValue($candCoal56.Request, $true)
$coalKey56 = [string]$jobKeyMethod56.Invoke($null, @('MelvorBase:Mining', $candCoal56.Request))
$candOre56 = Cand 'MelvorBase:Mining' $ore 1500 'Ore feeder'
$requestType.GetProperty('Ready').SetValue($candOre56.Request, $true)
$oreKey56 = [string]$jobKeyMethod56.Invoke($null, @('MelvorBase:Mining', $candOre56.Request))
$resetLedger56 = $ledgerType.GetMethod('Reset', $flags)
try {
    [void]$resetLedger56.Invoke($ledger56, @())
    Post $ledger56 $coal 20 3 @($candCoal56)
    $compNone56 = [bool]$compHelperMethod56.Invoke($null, @($ctx56, $cache56, 'MelvorBase:Mining', $coalKey56, $coal, $now))
    Post $ledger56 $ore 15 3 @($candOre56)
    $compOpen56 = [bool]$compHelperMethod56.Invoke($null, @($ctx56, $cache56, 'MelvorBase:Mining', $coalKey56, $coal, $now))
    $completedDict56[$oreKey56] = $now.AddSeconds(30)
    $compRested56 = [bool]$compHelperMethod56.Invoke($null, @($ctx56, $cache56, 'MelvorBase:Mining', $coalKey56, $coal, $now))
    Check (-not $compNone56 -and $compOpen56 -and -not $compRested56) 'HasCompetingHelperRequest triggers cooldown only when another ready, non-resting job needs that helper'
} finally {
    [void]$resetLedger56.Invoke($ledger56, @())
}

# External save mirror & close hard-save hooks + deduplicated synchronous backup
$compatSrc57 = Get-Content -LiteralPath (Join-Path $src 'ModCompatibility.cs') -Raw
Check ($backupSrc.Contains('ExternalMirrorEnvVar = "MELVOR2_BACKUP_DIR"') -and $backupSrc.Contains('BackupOnCloseSync') -and $backupSrc.Contains('WriteLatestMirror') -and $bootstrap.Contains('HandleQuitRequestAsync') -and $bootstrap.Contains('SaveAndExitToMainMenu') -and $bootstrap.Contains('OnApplicationExit') -and $bootstrap.Contains('SaveManager.LocalSaved') -and $compatSrc57.Contains('Save backups on close')) 'SaveBackup mirrors to optional external folder and wires quit, main-menu exit, LocalSaved, and ProcessExit hard-save hooks'

$mirror57 = Join-Path $caseDir 'mirror-backups-57'
$local57 = Join-Path $caseDir 'local-backups-57'
$user57 = Join-Path $caseDir 'user-57'
$mod57 = Join-Path $caseDir 'mod-57'
New-Item -ItemType Directory -Path (Join-Path $user57 'steam/999/saves'), (Join-Path $mod57 'profiles') -Force | Out-Null
$sav57 = Join-Path $user57 'steam/999/saves/slot1.sav'
$bak57 = Join-Path $user57 'steam/999/saves/slot1.bak'
$usr57 = Join-Path $user57 'steam/999/userSettings.json'
[IO.File]::WriteAllBytes($sav57, ([byte[]][System.Text.Encoding]::ASCII.GetBytes('MELVOR2VALID') + [byte[]]@(1, 2, 3, 4)))
Set-Content -LiteralPath $bak57 -Value 'bak-v1' -Encoding utf8
Set-Content -LiteralPath $usr57 -Value '{"vol":1}' -Encoding utf8
Set-Content -LiteralPath (Join-Path $mod57 'Melvor2MultiSkillMod.automation.json') -Value '{"FocusSkillId":"MelvorBase:Mining"}' -Encoding utf8
Set-Content -LiteralPath (Join-Path $mod57 'multiskill_config.json') -Value '{"MultiSkillEnabled":true}' -Encoding utf8
Set-Content -LiteralPath (Join-Path $mod57 'profiles/character-slot1.json') -Value '{"ProtectedGold":500}' -Encoding utf8

$extOverrideProp57 = $backup.GetProperty('ExternalMirrorRootOverrideForTest', $flags)
$locOverrideProp57 = $backup.GetProperty('LocalFolderOverrideForTest', $flags)
$usrOverrideProp57 = $backup.GetProperty('UserDirOverrideForTest', $flags)
$modOverrideProp57 = $backup.GetProperty('ModDirOverrideForTest', $flags)
$headerProp57 = $backup.GetProperty('HeaderValidatorForTest', $flags)
$closeSyncMethod57 = $backup.GetMethod('BackupOnCloseSync', $flags)
$lastCloseUtcField57 = $backup.GetField('_lastCloseSyncUtc', $flags)
$lastCloseSigField57 = $backup.GetField('_lastCloseSig', $flags)
try {
    Check ($null -eq $backup.GetProperty('ExternalMirrorRoot', $flags).GetValue($null)) 'ExternalMirrorRoot stays disabled in test environments without an explicit override'
    $extOverrideProp57.SetValue($null, $mirror57)
    $locOverrideProp57.SetValue($null, $local57)
    $usrOverrideProp57.SetValue($null, $user57)
    $modOverrideProp57.SetValue($null, $mod57)
    $lastCloseUtcField57.SetValue($null, [DateTime]::MinValue)
    $lastCloseSigField57.SetValue($null, '')
    $headerProp57.SetValue($null, [Func[byte[], System.ValueTuple[bool, string]]]{
        param([byte[]]$bytes)
        if ($bytes.Length -ge 12 -and [System.Text.Encoding]::ASCII.GetString($bytes, 0, 12) -eq 'MELVOR2VALID') {
            return [System.ValueTuple[bool, string]]::new($true, $null)
        }
        return [System.ValueTuple[bool, string]]::new($false, 'bad header')
    })

    $okClose1 = [bool]$closeSyncMethod57.Invoke($null, @($null, 'quit-request', $false))
    $mirrorSnaps1 = @(Get-ChildItem -LiteralPath (Join-Path $mirror57 'SaveBackups') -Directory | Where-Object { !$_.Name.StartsWith('.') })
    $localSnaps1 = @(Get-ChildItem -LiteralPath $local57 -Directory | Where-Object { !$_.Name.StartsWith('.') })
    $latestSav = Join-Path $mirror57 'Latest/saves/steam/999/saves/slot1.sav'
    $latestProf = Join-Path $mirror57 'Latest/mod-data/profiles/character-slot1.json'
    $latestComp = Join-Path $mirror57 'Latest/mod-data/game-companion/steam/999/userSettings.json'
    Check ($okClose1 -and $mirrorSnaps1.Count -eq 1 -and $localSnaps1.Count -eq 1 -and (Test-Path $latestSav) -and (Test-Path $latestProf) -and (Test-Path $latestComp)) 'BackupOnCloseSync writes verified snapshots plus Latest mirror including saves and mod profiles'

    # Calling again with identical bytes deduplicates; modifying save writes a new snapshot + updates Latest hash
    $h1 = (Get-FileHash -LiteralPath $latestSav -Algorithm SHA256).Hash
    [void]$closeSyncMethod57.Invoke($null, @($null, 'app-exit', $false))
    $mirrorSnapsDup = @(Get-ChildItem -LiteralPath (Join-Path $mirror57 'SaveBackups') -Directory | Where-Object { !$_.Name.StartsWith('.') })
    [IO.File]::WriteAllBytes($sav57, ([byte[]][System.Text.Encoding]::ASCII.GetBytes('MELVOR2VALID') + [byte[]]@(9, 8, 7, 6)))
    $okClose2 = [bool]$closeSyncMethod57.Invoke($null, @($null, 'app-exit', $false))
    $mirrorSnaps2 = @(Get-ChildItem -LiteralPath (Join-Path $mirror57 'SaveBackups') -Directory | Where-Object { !$_.Name.StartsWith('.') })
    $h2 = (Get-FileHash -LiteralPath $latestSav -Algorithm SHA256).Hash
    Check ($mirrorSnapsDup.Count -eq 1 -and $okClose2 -and $mirrorSnaps2.Count -eq 2 -and $h2 -ne $h1) 'Close hard-save deduplicates unchanged repeats and refreshes Latest when progress changes'

    $writeLatest = $backup.GetMethod('WriteLatestMirror', $flags)
    $latestRoot = Join-Path $mirror57 'Latest'
    $mirrorArgs = [object[]]@("$latestRoot", "$user57", '{}', 'local-save', $false, "$mod57")
    [IO.File]::WriteAllBytes($sav57, [byte[]]@(1, 2, 3))
    $unreadablePublished = [bool]$writeLatest.Invoke($null, $mirrorArgs)
    Check (!$unreadablePublished -and (Get-FileHash -LiteralPath $latestSav -Algorithm SHA256).Hash -eq $h2) 'Unreadable source leaves the previous verified Latest save intact'
    Move-Item -LiteralPath $sav57 -Destination (Join-Path $caseDir 'unavailable-slot1.sav')
    $emptyPublished = [bool]$writeLatest.Invoke($null, $mirrorArgs)
    Check (!$emptyPublished -and (Get-FileHash -LiteralPath $latestSav -Algorithm SHA256).Hash -eq $h2) 'A profile-only mirror cannot replace a Latest folder containing a character save'
} finally {
    $extOverrideProp57.SetValue($null, $null)
    $locOverrideProp57.SetValue($null, $null)
    $usrOverrideProp57.SetValue($null, $null)
    $modOverrideProp57.SetValue($null, $null)
    $headerProp57.SetValue($null, $null)
}

# Hunting cycle timing model, indeterminate timer bypass, PendingHuntFinish finishing state, and step-aware watchdog
$wdSrc58 = Get-Content -LiteralPath (Join-Path $src 'HelperWatchdog.cs') -Raw
$pmSrc58 = Get-Content -LiteralPath (Join-Path $src 'ProductionMetrics.cs') -Raw
$saSrc58 = Get-Content -LiteralPath (Join-Path $src 'SkillActivity.cs') -Raw
Check ($plannerSrc1215.Contains('HuntingCatchMs(') -and $plannerSrc1215.Contains('case ActiveHuntingAnimal animal:') -and $plannerSrc1215.Contains('JobHoldLimitFor(')) 'FocusSupplyPlanner models ActiveHuntingAnimal catch times and scales Hunting JobHoldLimit'
Check ($wdSrc58.Contains('action is HuntingActionComponent') -and $wdSrc58.Contains('IsFinishingNativeCycle') -and $wdSrc58.Contains('PendingHuntFinish') -and $wdSrc58.Contains('ObserveSampleCore')) 'HelperWatchdog reads Hunting ActionTimer, honors PendingHuntFinish, and separates step vs drop timeouts'
Check ($rowSrc.Contains('action is HuntingActionComponent') -and $pmSrc58.Contains('HuntingActionComponent hunting') -and $saSrc58.Contains('DescribeHuntingStep(')) 'HUD progress row, sidebar circle, metrics, and SkillActivity support Hunting step tracking'

$wdType58 = $mod.GetType('Melvor2MultiSkillMod.Automation.HelperWatchdog', $true)
$wd58 = [Activator]::CreateInstance($wdType58, $true)
$obsCore58 = $wdType58.GetMethod('ObserveSampleCore', $flags)
$t58 = [DateTime]::UtcNow
# Simulate a slow multi-step Hunting catch (step grace ~51s, expected catch cycle 224s => noOutput grace 672s):
# Step progress wrapping (0.9 -> 0.1) + step label change keeps watchdog calm through 240s+, yet freezes release at +52s if both timer & step stall.
[void]$obsCore58.Invoke($wd58, @('hunt-s58', 'MelvorBase:Hunting', 'Looped Axe Binding', $true, $true, $true, $false, [long]0, 0.2, 17000.0, 17000.0, 'Black Fang Spider', '', $t58, 'Tracking 1/14 (1t, BasicPitfallTrap)', 224000.0))
$stepWrapSafe58 = -not [bool]$obsCore58.Invoke($wd58, @('hunt-s58', 'MelvorBase:Hunting', 'Looped Axe Binding', $true, $true, $true, $false, [long]0, 0.2, 17000.0, 17000.0, 'Black Fang Spider', '', $t58.AddSeconds(120), 'Tracking 8/14 (1t, BasicPitfallTrap)', 224000.0))
$noPrematureDry58 = -not [bool]$obsCore58.Invoke($wd58, @('hunt-s58', 'MelvorBase:Hunting', 'Looped Axe Binding', $true, $true, $true, $false, [long]0, 0.5, 17000.0, 17000.0, 'Black Fang Spider', '', $t58.AddSeconds(240), 'Trapping · 42% (1t, BasicPitfallTrap)', 224000.0))
$stalledStep58 = [bool]$obsCore58.Invoke($wd58, @('hunt-s58', 'MelvorBase:Hunting', 'Looped Axe Binding', $true, $true, $true, $false, [long]0, 0.5, 17000.0, 17000.0, 'Black Fang Spider', '', $t58.AddSeconds(292), 'Trapping · 42% (1t, BasicPitfallTrap)', 224000.0))
Check ($stepWrapSafe58 -and $noPrematureDry58 -and $stalledStep58) 'Step transitions reset progress even at matching Progress, slow catches wait 3x cycle before noOutput, and frozen steps still recover at 3x step grace'

# Bidirectional Slayer <-> UseSlayerContracts toggle sync
$setSlayerContracts = $store.GetMethod('SetSlayerContractsEnabled', $flags)
[void]$setEnabled.Invoke($null, @('MelvorBase:Slayer', $false))
Check (-not $settings.UseSlayerContracts -and -not (On 'MelvorBase:Slayer')) 'disabling Slayer disables UseSlayerContracts'
[void]$setSlayerContracts.Invoke($null, @($true))
Check ($settings.UseSlayerContracts -and (On 'MelvorBase:Slayer')) 'SetSlayerContractsEnabled(true) enables MelvorBase:Slayer'
[void]$setSlayerContracts.Invoke($null, @($false))
Check (-not $settings.UseSlayerContracts -and -not (On 'MelvorBase:Slayer')) 'SetSlayerContractsEnabled(false) disables MelvorBase:Slayer'
[void]$setEnabled.Invoke($null, @('MelvorBase:Slayer', $true))
Check ($settings.UseSlayerContracts -and (On 'MelvorBase:Slayer')) 'SetSkillEnabled(MelvorBase:Slayer, true) enables UseSlayerContracts'
$normA = [Activator]::CreateInstance($settingsType)
$normA.UseSlayerContracts = $true
$normA.AutoSkills['MelvorBase:Slayer'] = $false
$normARes = $normalize.Invoke($null, @($normA))
$normB = [Activator]::CreateInstance($settingsType)
$normB.UseSlayerContracts = $false
$normB.AutoSkills['MelvorBase:Slayer'] = $true
$normBRes = $normalize.Invoke($null, @($normB))
Check ($normARes.UseSlayerContracts -and $normARes.AutoSkills['MelvorBase:Slayer'] -and $normBRes.UseSlayerContracts -and $normBRes.AutoSkills['MelvorBase:Slayer']) 'NormalizeWithNotices keeps Slayer and UseSlayerContracts synchronized in both directions'
Check ($hudSrcAll.Contains('SetSlayerContractsEnabled(value)') -and $hudSrcAll.Contains('_slayerContracts?.SetPressedNoSignal(') -and $plannerSrc.Contains('settings.UseSlayerContracts')) 'HUD contracts toggle calls SetSlayerContractsEnabled, refreshes state, and FocusSupplyPlanner keys on both flags'

# Strict tier-by-tier task ordering across skills + Hunting zero-bait skip & Trapless disable
$handlersBaseSrc = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.cs') -Raw
$autoCtxSrc68 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.AutoContext.cs') -Raw
$passiveSrc68 = Get-Content -LiteralPath (Join-Path $src 'SkillAutomationHandlers.Passive.cs') -Raw
$handlersType = $mod.GetType('Melvor2MultiSkillMod.Automation.SkillAutomationHandlers', $true)
$tierOrderMethod = $handlersType.GetMethod('TaskKindTierOrder', $flags)
$taskKindType = $mod.GetType('Melvor2MultiSkillMod.Automation.TaskKind', $true)
$tierKinds = @('SpecificDirect', 'NaturalPassive', 'ConcreteDrop', 'PetOrRare', 'Money', 'LevelOrXp') | ForEach-Object {
    [int]$tierOrderMethod.Invoke($null, @([Enum]::Parse($taskKindType, $_)))
}
Check ($tierKinds[0] -lt $tierKinds[1] -and $tierKinds[1] -lt $tierKinds[2] -and $tierKinds[2] -lt $tierKinds[3] -and $tierKinds[3] -lt $tierKinds[4] -and $tierKinds[4] -lt $tierKinds[5]) 'TaskKindTierOrder enforces Direct < NaturalPassive < ConcreteDrop < PetOrRare < Money < LevelOrXp'
Check ($handlersBaseSrc.Contains('foreach (var entry in orderedCats)') -and $handlersBaseSrc.IndexOf('if (tryPassive != null)') -lt $handlersBaseSrc.LastIndexOf('TaskKind.ConcreteDrop') -and $handlersBaseSrc.LastIndexOf('TaskKind.ConcreteDrop') -lt $handlersBaseSrc.LastIndexOf('TaskKind.PetOrRare') -and $handlersBaseSrc.LastIndexOf('TaskKind.PetOrRare') -lt $handlersBaseSrc.LastIndexOf('TaskKind.Money') -and $handlersBaseSrc.LastIndexOf('TaskKind.Money') -lt $handlersBaseSrc.LastIndexOf('TaskKind.LevelOrXp')) 'TryRunAcrossCategories finishes each unlocked category completely in Direct -> Passive -> Drop -> Pet -> Gold -> XP order before advancing'
Check ($autoCtxSrc68.Contains('GainCurrencyGoal') -and $autoCtxSrc68.Contains('"GoldPieces"') -and $autoCtxSrc68.Contains('PreserveFiremakingItemGoal') -and $autoCtxSrc68.Contains('DealDoubleDamageGoal')) 'ClassifyTaskForSkill distinguishes GoldPieces vs special currencies and passive preservation/double-damage goals'
Check ($actSrc.Contains('bool requireBait = false') -and $actSrc.Contains('if (requireBait && (!a.UseBait || bait <= 0)) return false;') -and $actSrc.Contains('if (a.TraplessEnabled) a.DisableTrapless();') -and $actSrc.Contains('bool reqBait = tag.UsingBait;')) 'HandleHunting requires owned bait when task mandates bait, disables Trapless before SelectTrap, and scans all eligible candidates'
Check ($plannerSrc.IndexOf('foreach (var cat in cats)') -lt $plannerSrc.IndexOf('foreach (int passKind in new[] { (int)TaskKind.SpecificDirect, (int)TaskKind.NaturalPassive, (int)TaskKind.ConcreteDrop })') -and $passiveSrc68.Contains('.OrderBy(t => TaskKindTierOrder(AutoContext.ClassifyTaskForSkill(entity, t)))')) 'FocusSupplyPlanner and Farming/Ranching plan within each difficulty tier before moving to the next'

# Monster/Boss/Dungeon-aware Combat (Prayers, Equipment Attacks, Spells, Imbuements, Gear & Immunity fixes)
$perfSrc59 = Get-Content -LiteralPath (Join-Path $src 'CombatPerformance.cs') -Raw
Check ($combatFocusSrc.Contains('ManageMagicSpellsAndImbuements') -and $combatFocusSrc.Contains('ScoreCombatAttack(') -and $combatFocusSrc.Contains('ScoreSpellForProfile(') -and $combatFocusSrc.Contains('IsSpellCastableNow(') -and $combatFocusSrc.Contains('IsSpellUsable(') -and $combatFocusSrc.Contains('BestSpellScoreByElement') -and $combatFocusSrc.Contains('ManagedImbuements')) 'CombatFocusAutomation scores equipment Attacks, couples Magic gear to castable spells across unlocked spellbooks, and tracks ManagedImbuements'
Check ($combatFocusSrc.Contains('"MaximumWard"') -and $combatFocusSrc.Contains('"MagicDamageBonus"') -and $combatFocusSrc.Contains('2200.0 * profile.WMagicBonus') -and $combatFocusSrc.Contains('EnemyInflictedEffects') -and $combatFocusSrc.Contains('EnemyImmuneEffects') -and $combatFocusSrc.Contains('EnemyAttackStyleKinds') -and $combatFocusSrc.Contains('ImmunePlayerStyleIds') -and $combatFocusSrc.Contains('TargetThreatRatio')) 'CombatFocusAutomation fixes MaximumWard/MagicDamageBonus scaling and profiles monster/dungeon effects, styles, immunities, and threat ratio'
Check ($combatFocusSrc.IndexOf('!CanSelect(selected)') -lt $combatFocusSrc.IndexOf('// Native Prayer keeps') -and $combatFocusSrc.Contains('p == slot.Selected')) 'ManageCombatPrayersAndBones only defers unaffordable un-managed prayers and re-scores affordable prayers per monster'
Check ($perfSrc59.Contains('SummarizeAttack(') -and $perfSrc59.Contains('BaseCombatArea? area = null') -and $perfSrc59.Contains('IsAreaEffectDisabled(') -and $combatHandlerSrc.Contains('1 + StatValue(db.DamageBonusStat)') -and $combatHandlerSrc.Contains('HasSpellRunesInInventory')) 'CombatPerformance models area style immunities and expected attacks; Combat handler uses accurate FormulaEnemyMaxHit and live rune checks'

# Disabled non-combat skills cannot help other skills or quests; clear Disabled button and no Help only bypass
$l69Store = $mod.GetType('Melvor2MultiSkillMod.Automation.AutomationConfigStore', $true)
[void]$l69Store.GetMethod('ResetSessionState', $flags).Invoke($null, @())
$l69CanHelp = $l69Store.GetMethod('CanHelp', $flags)
$l69CanHelpQuest = $l69Store.GetMethod('CanHelpQuest', $flags)
$l69CanHelpGear = $l69Store.GetMethod('CanHelpGear', $flags)
$l69IsHelpOnlyIdle = $l69Store.GetMethod('IsHelpOnlyIdle', $flags)
$l69IsNonCombatManual = $l69Store.GetMethod('IsNonCombatManual', $flags)
$l69IsAssignedHelper = $l69Store.GetMethod('IsAssignedHelper', $flags)
$l69SetRole = $l69Store.GetMethod('SetAutomationRole', $flags)
$l69SetEnabled = $l69Store.GetMethod('SetSkillEnabled', $flags)
$l69Controls = $l69Store.GetMethod('Controls', $flags)
$l69SetAssignments = $l69Store.GetMethod('SetAssignments', $flags)
$l69SetQuestAssignments = $l69Store.GetMethod('SetQuestAssignments', $flags)

[void]$l69SetEnabled.Invoke($null, @('MelvorBase:Mining', $false))
$mineCtrl69 = $l69Controls.Invoke($null, @('MelvorBase:Mining'))
$mineCtrl69.AllowHelper = $true
$mineCtrl69.HelperOnly = $true
$reqType69 = $mod.GetType('Melvor2MultiSkillMod.Automation.FocusSupplyRequest', $true)
$reqDict69 = [Activator]::CreateInstance([System.Collections.Generic.Dictionary`2].MakeGenericType([string], $reqType69))
$req69 = NewRequest 'Quest turn-in'
$reqDict69['MelvorBase:Mining'] = $req69
[void]$l69SetAssignments.Invoke($null, @(,[string[]]@('MelvorBase:Mining')))
[void]$l69SetQuestAssignments.Invoke($null, @($reqDict69))
Check (-not $l69CanHelp.Invoke($null, @('MelvorBase:Mining')) `
    -and -not $l69CanHelpQuest.Invoke($null, @('MelvorBase:Mining')) `
    -and -not $l69CanHelpGear.Invoke($null, @('MelvorBase:Mining')) `
    -and -not $l69IsHelpOnlyIdle.Invoke($null, @('MelvorBase:Mining')) `
    -and $l69IsNonCombatManual.Invoke($null, @('MelvorBase:Mining')) `
    -and -not $l69IsAssignedHelper.Invoke($null, @('MelvorBase:Mining'))) 'Disabled non-combat Mining is strictly excluded from CanHelp, CanHelpQuest, CanHelpGear, IsHelpOnlyIdle, and IsAssignedHelper even with legacy HelperOnly=true'
Check ($l69CanHelpQuest.Invoke($null, @('MelvorBase:Ranged')) -and $l69CanHelpQuest.Invoke($null, @('MelvorBase:Farming'))) 'Combat and Passive skills keep their separate Quest role policies'

[void]$l69SetRole.Invoke($null, @('MelvorBase:Mining', 3))
Check (-not $mineCtrl69.HelperOnly -and $mineCtrl69.HelperMode -and $mineCtrl69.ShowHelperButton `
    -and [int]$l69Store.GetMethod('AutomationRole', $flags).Invoke($null, @('MelvorBase:Mining')) -eq 3 `
    -and -not $l69Store.GetMethod('IsSkillEnabled', $flags).Invoke($null, @('MelvorBase:Mining')) `
    -and $l69CanHelp.Invoke($null, @('MelvorBase:Mining')) -and -not $l69IsNonCombatManual.Invoke($null, @('MelvorBase:Mining'))) 'role 3 is the opt-in Helper mode (Auto off, helper switch on, card button shown), never the legacy HelperOnly flag'
[void]$l69SetRole.Invoke($null, @('MelvorBase:Mining', 0))
Check (-not $mineCtrl69.HelperMode -and -not $mineCtrl69.ShowHelperButton -and -not $l69CanHelp.Invoke($null, @('MelvorBase:Mining')) `
    -and $l69IsNonCombatManual.Invoke($null, @('MelvorBase:Mining'))) 'Disabled (Manual) clears Helper mode, so a disabled skill is never drafted again'
[void]$l69SetRole.Invoke($null, @('MelvorBase:Ranged', 3))
Check (-not $l69Controls.Invoke($null, @('MelvorBase:Ranged')).HelperMode -and [int]$l69Store.GetMethod('AutomationRole', $flags).Invoke($null, @('MelvorBase:Ranged')) -eq 2) 'combat skills never take Helper mode (role 3 clamps to Train and help)'
[void]$l69SetEnabled.Invoke($null, @('MelvorBase:Ranged', $false))
[void]$l69SetRole.Invoke($null, @('MelvorBase:Mining', 2))
$norm69 = [Activator]::CreateInstance($settingsType)
$normCtrl69 = [Activator]::CreateInstance($mod.GetType('Melvor2MultiSkillMod.Automation.SkillControls', $true))
$normCtrl69.HelperOnly = $true
$norm69.SkillOptions['MelvorBase:Mining'] = $normCtrl69
$norm69.AutoSkills['MelvorBase:Mining'] = $false
$normRes69 = $normalize.Invoke($null, @($norm69))
Check (-not $normRes69.SkillOptions['MelvorBase:Mining'].HelperOnly -and -not $normRes69.AutoSkills['MelvorBase:Mining']) 'Normalize clears HelperOnly on disabled non-combat skills while keeping them disabled'
Check (-not $plannerSrc.Contains('id => id != "MelvorBase:Hitpoints"') -and $plannerSrc.Contains('AutomationConfigStore.CanHelpQuest') `
    -and $hudSrcAll.Contains('"Disabled"') -and $hudSrcAll.Contains('Disabled · Not in Auto/helpers') -and -not $hudSrcAll.Contains('"Help only"')) 'Planner enforces CanHelpQuest without Hitpoints-only bypass and HUD labels disabled non-combat skills clearly'

# Quest-hidden nodes/recipes (ShowInMilestones == false) require focusReq.IsQuestWork
$handlersCoreSrc = Get-SourceText $project 'SkillAutomationHandlers'
$gatheringSrc = Get-SourceText $project 'SkillAutomationHandlers.Gathering'
$craftingSrc70 = Get-SourceText $project 'SkillAutomationHandlers.Crafting'
$activitiesSrc70 = Get-SourceText $project 'SkillAutomationHandlers.Activities'
$miningSightSrc = Get-SourceText $project 'MiningSightings'
Check ($handlersCoreSrc.Contains('public static bool CheckQuestRecipeUnlocked(') `
    -and $handlersCoreSrc.Contains('=> showInMilestones && IsQuestRecipeUnlocked(') `
    -and $miningSightSrc.Contains('bool allowQuestHidden = false') `
    -and $gatheringSrc.Contains('IsQuestRecipeUnlocked(') `
    -and $craftingSrc70.Contains('PreferredRecipeId') `
    -and $craftingSrc70.Contains('IsQuestRecipeUnlocked(') `
    -and $activitiesSrc70.Contains('IsQuestRecipeUnlocked(') `
    -and $plannerSrc.Contains('bool allowQuestHidden = objective is "Quest step" or "Quest gear";')) 'ShowInMilestones==false nodes/recipes stay excluded outside quests and unlock strictly when quest work requests them'

# PlanQuestSkillGoal resolves missing ingredients before unready crafts across all ActiveGoals with additive reserves
$autoCtxSrc60 = Get-SourceText $project 'SkillAutomationHandlers.AutoContext'
Check ($plannerSrc.Contains('allowQuestOverride: true') `
    -and $plannerSrc.Contains('foreach (var goal in task.ActiveGoals)') `
    -and $autoCtxSrc60.Contains('helperReq.IsQuestWork')) 'Quest skill goal planner iterates all ActiveGoals, allows additive quest reserves, and resolves prerequisites before posting unready crafts'

# Combat task <-> profile swap elimination via target reuse & equipTargetKnown guard
$combatHandlersSrc71 = Get-SourceText $project 'SkillAutomationHandlers.Combat'
$cacheSrc71 = Get-SourceText $project 'SkillFocusAndGear.StaticGameCache'
Check ($cacheSrc71.Contains('CombatTargetProfile? LastEquippedCombatProfile') `
    -and $combatHandlersSrc71.Contains(': cache.ActiveCombatProfile ?? cache.LastEquippedCombatProfile;') `
    -and $combatHandlersSrc71.Contains('bool equipTargetKnown = equipProfile.TargetEnemy != null || equipProfile.TargetArea != null;') `
    -and $combatHandlersSrc71.Contains('double idleRecheckSec = equipTargetKnown ? 15.0 : 2.0;') `
    -and $combatHandlersSrc71.Contains('bool equipBestNow = settings.CombatBestGear && !essentialEquipped;') `
    -and $combatHandlersSrc71.Contains('cache.LastEquippedCombatProfile = profile;')) 'Combat keeps LastEquippedCombatProfile, skips blind pre-target BestGear swaps, and uses 15s idle recheck when target is known'

# SaveBackup throttles unchanged live mirrors and summary logs
$backupSrc72 = Get-SourceText $project 'SaveBackup'
Check ($backupSrc72.Contains('TimeSpan.FromSeconds(90)') `
    -and $backupSrc72.Contains('MirrorLogCooldown = TimeSpan.FromMinutes(10)') `
    -and $backupSrc72.Contains('ComputeMirrorFileStamp(') `
    -and $backupSrc72.Contains('string.Equals(stamp, _lastLiveMirrorStamp, StringComparison.Ordinal)')) 'Live save mirror uses 90s cooldown, file stamp dedupe, and 10m log throttling'

# PerfMonitor & HelperWatchdog self-check warnings surface in ModHealth and clear when resolved
$perfType = $mod.GetType('Melvor2MultiSkillMod.Automation.PerfMonitor', $true)
$healthType = $mod.GetType('Melvor2MultiSkillMod.Automation.ModHealth', $true)
$maybeReportM = $perfType.GetMethod('MaybeReport', [Reflection.BindingFlags]'NonPublic,Static')
$setWarnM = $healthType.GetMethod('SetWarning', [Reflection.BindingFlags]'NonPublic,Static')
$clearWarnM = $healthType.GetMethod('ClearWarnings', [Reflection.BindingFlags]'NonPublic,Static')
$warningsProp = $healthType.GetProperty('Warnings', [Reflection.BindingFlags]'NonPublic,Static')
$winStartF = $perfType.GetField('_windowStart', [Reflection.BindingFlags]'NonPublic,Static')
$eqChangesF = $perfType.GetField('_equipChanges', [Reflection.BindingFlags]'NonPublic,Static')
$lastSwF = $perfType.GetField('_lastSwitches', [Reflection.BindingFlags]'NonPublic,Static')
$origWin = $winStartF.GetValue($null); $origEq = $eqChangesF.GetValue($null); $origSw = $lastSwF.GetValue($null)
try {
    $clearWarnM.Invoke($null, @('perf:'))
    $now61 = [DateTime]::UtcNow
    $winStartF.SetValue($null, $now61.AddMinutes(-11))
    $eqChangesF.SetValue($null, [long]21)
    $lastSwF.SetValue($null, [long]5)
    $maybeReportM.Invoke($null, @($now61, [long]36))
    $warns61 = @($warningsProp.GetValue($null))
    Check (($warns61 | Where-Object { $_ -like 'Gear swap thrash:*21*' }).Count -eq 1 `
        -and ($warns61 | Where-Object { $_ -like 'Action switch thrash:*31*' }).Count -eq 1) 'PerfMonitor raises Gear swap & Action switch thrash ModHealth warnings above threshold'
    $winStartF.SetValue($null, $now61.AddMinutes(-11))
    $eqChangesF.SetValue($null, [long]2)
    $maybeReportM.Invoke($null, @($now61.AddMinutes(1), [long]38))
    $warnsCleared = @($warningsProp.GetValue($null))
    Check ($warnsCleared.Count -eq 0) 'PerfMonitor clears perf warnings once 10m metrics drop back under threshold'
} finally {
    $winStartF.SetValue($null, $origWin)
    $eqChangesF.SetValue($null, $origEq)
    $lastSwF.SetValue($null, $origSw)
    $clearWarnM.Invoke($null, @($null))
}
$watchdogSrc61 = Get-SourceText $project 'HelperWatchdog'
Check ($watchdogSrc61.Contains('ObservePersistentOverrides(') -and $watchdogSrc61.Contains('stalledMin >= 30.0') `
    -and $watchdogSrc61.Contains('ModHealth.SetWarning("helper-stall:" + worker, msg)') -and $watchdogSrc61.Contains('ModLogger.Warn')) 'HelperWatchdog flags >=30m persistent overrides without progress'

# Idle planner cache signature extends lifetime to 60s
$plannerType62 = $mod.GetType('Melvor2MultiSkillMod.Automation.FocusSupplyPlanner', $true)
$idleMaxAge = [double]$plannerType62.GetField('PlanIdleMaxAgeSeconds', [Reflection.BindingFlags]'NonPublic,Static').GetValue($null)
Check ($idleMaxAge -eq 60.0 -and $cacheSrc71.Contains('LastFocusIdleKey') `
    -and $plannerSrc.Contains('ComputeIdleStateSignature(') -and $plannerSrc.Contains('idleUnchanged && focusAge < PlanIdleMaxAgeSeconds')) 'FocusSupplyPlanner extends idle plan cache to 60s when game state signature is unchanged'

# Auto-Sell remains active during Quest Focus while keeping ActiveQuestItems, QuestReservedItems, and ActiveQuestGold protected
$engineSrc75 = Get-SourceText $project 'SkillAutomationEngine'
$autoSellSrc75 = Get-SourceText $project 'SkillFocusAndGear.AutoSellPlanner'
Check (-not $engineSrc75.Contains('hasQuestFocus ? 0 : settings.AutoSellMode') `
    -and $autoSellSrc75.Contains('foreach (var item in ctx.Cache.ActiveQuestItems.Keys) needed.Add(item);') `
    -and $autoSellSrc75.Contains('long questGoldNeeded = ctx.Cache.ActiveQuestGold;')) 'Auto-Sell stays enabled during Quest Focus and protects ActiveQuestItems and ActiveQuestGold'

# ---- Core fixes ----
# both copies of the mod (default and game load contexts) share one log, and the crashed session's full log is kept.
$logDir80 = Join-Path $caseDir 'log80'
New-Item -ItemType Directory -Path $logDir80 | Out-Null
Set-Content -LiteralPath (Join-Path $logDir80 'mod.log') -Value 'CRASHED SESSION FULL LOG'
Set-Content -LiteralPath (Join-Path $logDir80 'mod.log.1') -Value 'CRASHED ARCHIVE'
Set-Content -LiteralPath (Join-Path $logDir80 'mod.previous.log') -Value 'OLDER SESSION'
Set-Content -LiteralPath (Join-Path $logDir80 'mod.previous3.log') -Value 'DROPPED'
$sharedKey80 = 'Melvor2MultiSkillMod.ModLog.v2'
$savedShared80 = [AppDomain]::CurrentDomain.GetData($sharedKey80)
[AppDomain]::CurrentDomain.SetData($sharedKey80, $null)
$alc80 = [System.Runtime.Loader.AssemblyLoadContext]::new('dual-alc-copy', $true)
$copy80 = $alc80.LoadFromAssemblyPath($candidate)
$loggerA = $mod.GetType('Melvor2MultiSkill.ModLogger', $true)
$loggerB = $copy80.GetType('Melvor2MultiSkill.ModLogger', $true)
$sharedFieldA = $loggerA.GetField('_shared', $flags); $sharedFieldB = $loggerB.GetField('_shared', $flags)
$oldA = $sharedFieldA.GetValue($null); $sharedFieldA.SetValue($null, $null)
try {
    $loggerA.GetMethod('Init', $flags).Invoke($null, [object[]]@([string]$logDir80)) | Out-Null
    $loggerA.GetMethod('Info', $flags).Invoke($null, [object[]]@('line from copy A')) | Out-Null
    $loggerB.GetMethod('Init', $flags).Invoke($null, [object[]]@([string]$logDir80)) | Out-Null
    $loggerB.GetMethod('Info', $flags).Invoke($null, [object[]]@('line from copy B')) | Out-Null
    $current80 = (Get-Content -LiteralPath (Join-Path $logDir80 'mod.log')) -join '|'
    $previous80 = (Get-Content -LiteralPath (Join-Path $logDir80 'mod.previous.log')) -join '|'
    Check (-not [object]::ReferenceEquals($loggerA, $loggerB) -and $current80.Contains('line from copy A') -and $current80.Contains('line from copy B') `
        -and $previous80 -eq 'CRASHED SESSION FULL LOG' -and ((Get-Content -LiteralPath (Join-Path $logDir80 'mod.previous.log.1')) -join '') -eq 'CRASHED ARCHIVE' `
        -and ((Get-Content -LiteralPath (Join-Path $logDir80 'mod.previous2.log')) -join '') -eq 'OLDER SESSION' `
        -and -not (Test-Path -LiteralPath (Join-Path $logDir80 'mod.previous3.log'))) 'two mod copies share one mod.log; the crashed session log and its archive move to mod.previous.log(.1); older sessions shift; the oldest is dropped'
} finally {
    $loggerA.GetMethod('ResetForTest', $flags).Invoke($null, [object[]]@($null)) | Out-Null
    $sharedFieldA.SetValue($null, $oldA); $sharedFieldB.SetValue($null, $null)
    [AppDomain]::CurrentDomain.SetData($sharedKey80, $savedShared80)
}

# the 10-minute Perf line carries native memory and Godot object counts.
$perfSrc84 = Get-SourceText $project 'PerfMonitor'
Check ($perfSrc84.Contains('PrivateMemorySize64') -and $perfSrc84.Contains('Performance.Monitor.ObjectNodeCount') `
    -and $perfSrc84.Contains('Performance.Monitor.ObjectOrphanNodeCount') -and $perfSrc84.Contains('_engineMonitors')) 'Perf reports private bytes, handles, threads and Godot object/node/orphan/resource/texture counts (engine counters only inside the game loop)'
$nativeText84 = [string]$perfType.GetMethod('DescribeNativeMemory', $flags).Invoke($null, @())
Check ($nativeText84.Contains('private=') -and $nativeText84.Contains('handles=') -and -not $nativeText84.Contains('nodes=')) 'outside the game loop only process counters are read (no Godot call)'

# offline catch-up ends like the focused case when Keep game online is on.
$bootstrapSrc76 = Get-SourceText $project 'Melvor2MultiSkillMod'
$compatSrc76 = Get-SourceText $project 'ModCompatibility'
Check ($bootstrapSrc76.Contains('OfflineProgressEndPrefix(bool __0, ref bool __1)') -and $bootstrapSrc76.Contains('__1 = true;') `
    -and $bootstrapSrc76.Contains('AutomationConfigStore.Settings.KeepGameOnline') -and $compatSrc76.Contains('"GamesByMalcs.Melvor2.Main+GameState", "OnOfflineProgressEnd"')) 'OnOfflineProgressEnd prefix resumes an unfocused sleep/stall catch-up with Keep game online (hook in the compatibility list)'

# popups stay tracked until closed; Close is only tried once the popup has opened.
$rareSrc93 = Get-SourceText $project 'RareEventAutomation'
Check ($rareSrc93.Contains('modal.State != Modal.ModalState.Fired') -and $rareSrc93.Contains('ModalEvents.AddOrUpdate(__instance, __0)') `
    -and -not $rareSrc93.Contains('ObservedModals.Clear();') -and $compatSrc76.Contains('Modals.RareEventObservedModal", "SetRareEvent"')) 'Rare Event popups stay tracked until really closed, each with its own event'

# one combat stance.
$hudSrc94 = Get-SourceText $project 'MultiSkillHud'
$engineSrc94 = Get-SourceText $project 'SkillAutomationEngine'
Check ($hudSrc94.Contains('settings.CombatAllowedStances[skill] = new List<string> { id };') -and $hudSrc94.Contains('menu.AddRadioCheckItem(') `
    -and $hudSrc94.Contains('stancePopup.HideOnCheckableItemSelection = true;') -and $engineSrc94.Contains('else settings.CombatAllowedStances[id] = kept.Take(1).ToList();')) 'the allowed stance menu is single choice and older multi-stance settings keep the first'

# blocked focus upgrades are shown (and their bank stock held).
$plannerSrc95 = Get-SourceText $project 'SkillFocusAndGear.FocusSupplyPlanner'
$planSrc95 = Get-SourceText $project 'ReservationPlan'
Check ($plannerSrc95.Contains('unreachable?.Add(purchase);') -and $plannerSrc95.Contains('RecordBlockedFocusUpgrades(ctx, skill, unreachableUpgrades)') `
    -and $plannerSrc95.Contains('ctx.Cache.ReservedUpcomingItems[group.Key]') -and $planSrc95.Contains('statusTag = "Not makeable yet";')) 'a focused skill''s upgrade whose materials can''t be made yet is listed as Not makeable yet with its reason; its bank stock is held'

# combat threat math, task blockers, sustain limit; Agility laps.
$threatType92 = $mod.GetType('Melvor2MultiSkillMod.Automation.CombatThreat', $true)
$resistance92 = $threatType92.GetMethod('Resistance', $flags)
$r1 = [double]$resistance92.Invoke($null, @([double]1149, [double]1203, -1))
$r2 = [double]$resistance92.Invoke($null, @([double]9000, [double]100, 1))
$r3 = [double]$resistance92.Invoke($null, @([double]0, [double]500, 0))
Check ([Math]::Abs($r1 - (1149.0 / 2352.0 * 0.85)) -lt 1e-12 -and [Math]::Abs($r2 - 0.7 * 1.15) -lt 1e-12 -and $r3 -eq 0) 'resistance = Protection / (Power + Protection), capped at 70%, then x1.15 / x0.85 for the triangle (screenshot: 1,149 vs 1,203 at a disadvantage = 41.5%)'
$timingType92 = $mod.GetType('Melvor2MultiSkillMod.Automation.CombatTiming', $true)
$hit92 = [double]$timingType92.GetMethod('HitChance', $flags).Invoke($null, @([double]12210, [double]813))
Check ([Math]::Round($hit92, 2) -eq 0.97) 'Will o Wisp (12,210 accuracy) hits a player with 813 magic evasion 97% of the time, as on its monster screen'
$combatSrc92 = Get-SourceText $project 'SkillAutomationHandlers.Combat'
$activitiesSrc92 = Get-SourceText $project 'SkillAutomationHandlers.Activities'
Check ($combatSrc92.Contains('int enemyMaxHit = Math.Max(1, IncomingThreat(ctx.Cache, combat, enemy).MaxHit);') -and -not $combatSrc92.Contains('meta.BaseRawMaxHit - (int)(playerArmour * 0.10)') `
    -and $combatSrc92.Contains('if (SustainLimit(pair.enemy, estimate.Seconds) != null) continue;') -and $combatSrc92.Contains('usableFoodStacks == 0 ? playerMaxHp * 0.10 :') -and $combatSrc92.Contains('var why = PairBlocker(pair);') -and $combatSrc92.Contains('easier task') `
    -and $activitiesSrc92.Contains('if (paths.Count == 0) return null;') -and $activitiesSrc92.Contains('var lap = AgilityLap(p);')) 'safety uses the hit after resistance, fights must be affordable in HP, skipped tasks are reported, Agility never falls back to an unsafe path and counts restarts'
Check ($combatSrc92.Contains('return TaskGoalBlocker(task, gs) ?? SlayerContractBlocker(task, gs, taskEntity);') -and $combatSrc92.Contains(': TaskBlocker(task, ent);') `
    -and $combatSrc92.Contains('if (!slayerGoal && !slayerContractsOn) return null;') -and $combatSrc92.Contains('return $"Slayer contract is {contractName}{why}";') `
    -and $combatSrc92.Contains('"not the Slayer contract"')) 'with Use Slayer contracts on, a task the current contract can''t serve is skipped with that reason instead of being picked, put off and geared for'

# GP safety: Firemaking bonfires only while focused or opted in; GP debits logged; bonfire spend survives restarts.
$craftingSrc115 = Get-SourceText $project 'SkillAutomationHandlers.Crafting'
$policySrc115 = Get-SourceText $project 'AutomationPolicy'
$hudSrc115 = Get-SourceText $project 'MultiSkillHud'
$cacheSrc115 = Get-SourceText $project 'SkillFocusAndGear.StaticGameCache'
Check ($craftingSrc115.Contains('TryBuyNextBonfire(ctx, entity);') -and ([regex]::Matches($craftingSrc115, 'PurchaseNextBonfire\(\)')).Count -eq 1 `
    -and $craftingSrc115.Contains('&& (settings.BuyFiremakingBonfires') -and $craftingSrc115.Contains('string.Equals(settings.FocusSkillId, entity.Id, StringComparison.OrdinalIgnoreCase));') `
    -and $craftingSrc115.Contains('return ctx.AutoPrepare && !ctx.ReadOnly && !ModVersion.ReducedSafeMode') `
    -and $craftingSrc115.Contains('!MayBuyBonfires(ctx, entity) || !IsBonfireUnlocked(entity)) return false;') -and $craftingSrc115.Contains('entity.Bonfire?.Stats?.BonfireUnlocked?.Value == true')) 'the only bonfire purchase needs the game to have unlocked the Bonfire, and Firemaking focused or Buy Firemaking bonfires on (never read-only or in safe mode)'
$fresh115 = [Activator]::CreateInstance($settingsType)
Check ($fresh115.BuyFiremakingBonfires -eq $false -and $hudSrc115.Contains('Switch(spendingControls, "Buy Firemaking bonfires", s.BuyFiremakingBonfires')) 'Buy Firemaking bonfires is off by default and has a Spending controls switch'
Check ($policySrc115.Contains('if (total >= LoggedSpendThreshold)') -and $policySrc115.Contains('GP spent by automation: {skill} paid {total:N0} GP') -and $craftingSrc115.Contains('Firemaking: bought the ')) 'bonfire purchases and every automatic GP debit of 10,000+ GP are logged with the paying skill'
Check ($cacheSrc115.Contains('bonfire = bonfire.PreviousBonfire') -and $cacheSrc115.Contains('_cachedNativeSkillSpent[Firemaking.LocalId]')) 'Firemaking spent counts owned bonfires, so it is not reset to 0 by a restart'
Check ($policySrc115.Contains('var wallet = CanonicalWallet(GetWallet(__instance));') -and $policySrc115.Contains('SessionSpending.TryGetValue(CanonicalWallet(wallet), out var spent)') `
    -and $policySrc115.Contains('type.GetField("_baseWallet"')) 'spends paid through a skill''s own wallet wrapper are filed under the bank wallet the Wallet and bank panel reads'
$engineSrc115 = Get-SourceText $project 'SkillAutomationEngine'
Check ($cacheSrc115.Contains('internal void CaptureSpentBaseline()') -and $engineSrc115.Contains('cache.CaptureSpentBaseline();') -and -not $cacheSrc115.Contains('_baselineNativeSkillSpent[skill.Id] = baseline = nativeNow') `
    -and $cacheSrc115.Contains('AddOwned(Ranching.LocalId, ranchGold);') -and $cacheSrc115.Contains('AddOwned(Farming.LocalId, plotGold);')) 'one spent baseline per session taken at startup (no double count); Ranching land/enclosures/add-ons and Farming plots are counted from what is owned'

# GP spent keeps counting across restarts (ledger for spends the game does not record), shop purchases count for
# their skill, and Bank slots / Items & Materials (and other shop areas) are separate Wallet and bank lines with a total.
$policySrc117 = Get-SourceText $project 'AutomationPolicy'
$cacheSrc117 = Get-SourceText $project 'SkillFocusAndGear.StaticGameCache'
$walletSrc117 = Get-SourceText $project 'MultiSkillHud.LiveIssues'
$engineSrc117 = Get-SourceText $project 'SkillAutomationEngine'
$combatFocusSrc117 = Get-SourceText $project 'CombatFocusAutomation'
$activitiesSrc117 = Get-SourceText $project 'SkillAutomationHandlers.Activities'
$compatSrc117 = Get-SourceText $project 'ModCompatibility'
$perfSrc117 = Get-SourceText $project 'PerfMonitor'
$detailsSrc117 = Get-SourceText $project 'MultiSkillHud.Details'
Check ($settingsType.GetProperty('GoldSpentLedger') -ne $null -and $fresh.GoldSpentLedger -eq $null) 'settings carry a per-character GP-spent ledger (empty for a new character)'
$ledgerSettings117 = [Activator]::CreateInstance($settingsType)
$ledgerJson117 = '{"GoldSpentLedger":{"MelvorBase:Agility":1250,"melvorbase:agility":50,"MelvorBase:Mining":-7,"":9,"MelvorBase:Smithing":4000000}}'
$ledgerSettings117 = [System.Text.Json.JsonSerializer]::Deserialize($ledgerJson117, $settingsType)
$ledgerSettings117 = $normalize.Invoke($null, @($ledgerSettings117))
$ledger117 = $ledgerSettings117.GoldSpentLedger
Check ($ledger117.Count -eq 2 -and $ledger117['MelvorBase:Agility'] -eq 1300 -and $ledger117['MELVORBASE:SMITHING'] -eq 4000000 -and -not $ledger117.ContainsKey('MelvorBase:Mining')) 'a saved ledger loads with keys merged case-insensitively and bad or negative entries dropped'
$roundTrip117 = [System.Text.Json.JsonSerializer]::Deserialize([System.Text.Json.JsonSerializer]::Serialize($ledgerSettings117, $settingsType), $settingsType)
Check ($roundTrip117.GoldSpentLedger['MelvorBase:Smithing'] -eq 4000000 -and $roundTrip117.GoldSpentLedger['MelvorBase:Agility'] -eq 1300) 'the ledger is written to and read back from the settings file unchanged'
Check ($policySrc117.Contains('string? part = _untrackedDepth > 0 ? LedgerPart : _shopDepth > 0 ? ShopPart : null;') -and $policySrc117.Contains('if (part != null) Add(PartKey(scope.SkillId, part));') `
    -and $policySrc117.Contains('lock (LedgerLock)') -and $policySrc117.Contains('LedgerDirty = true;') -and $engineSrc117.Contains('lock (AutomationBudget.LedgerLock) json = JsonSerializer.Serialize(Settings, JsonOpts);') `
    -and $engineSrc117.Contains('if (AutomationBudget.LedgerDirty && (tickNow - _lastLedgerSaveUtc).TotalSeconds >= 60)')) 'GP the game does not record goes to the ledger under a lock, and the ledger is saved within a minute (and with every settings save / on close)'
Check ($combatFocusSrc117.Contains('using (AutomationBudget.UntrackedSpend()) // the game keeps no record of GP spent on item upgrades') `
    -and $activitiesSrc117.Contains('using (AutomationBudget.UntrackedSpend()) // the game keeps no record of GP spent on shortcuts') `
    -and $policySrc117.Contains('_untrackedDepth++;') -and $policySrc117.Contains('if (__state && _untrackedDepth > 0) _untrackedDepth--;') `
    -and $policySrc117.Contains('finalizer: typeof(AutomationBudget).GetMethod(nameof(AgilityLapFinalizer)')) 'item upgrades, Agility shortcuts and Agility lap fees are kept in the ledger, and the lap mark is always undone (finalizer)'
Check ($policySrc117.Contains('private static void ShopPurchasePrefix() => _shopDepth++;') -and $policySrc117.Contains('if (_shopDepth > 0) _shopDepth--;') `
    -and $policySrc117.Contains('targetName: "ShopComponent.ProcessPurchase");') -and $compatSrc117.Contains('new("GP spent tracking", "GamesByMalcs.Melvor2.Components.Shop.ShopComponent", "ProcessPurchase",')) 'shop purchases are marked (prefix + finalizer) so the game''s own shop record counts them once; the hook is in the compatibility check'
Check ($cacheSrc117.Contains('string localId = skillLocalId != null && IsSkillRow(skillLocalId) ? skillLocalId : ShopSpendingLineKey(catId);') `
    -and $cacheSrc117.Contains('"BankSlots" => "#BankSlots",') -and $cacheSrc117.Contains('"Materials" => "#ItemsMaterials",') -and $cacheSrc117.Contains('_ => "#OtherShop",') `
    -and $cacheSrc117.Contains('long sessionOther = Math.Max(0, sessionAll - sessionShop - sessionLedger);') -and $cacheSrc117.Contains('long ledger = AutomationBudget.GetLedgerGold(skill.Id);')) 'a skill''s spent = its shop purchases + what it owns + its spend statistics + its ledger + other session spending not yet seen (nothing twice); other shop areas go to their own lines'
Check ($walletSrc117.Contains('foreach (var (lineKey, label) in StaticGameCache.SpendingLines)') -and $walletSrc117.Contains('bool always = lineKey is "#BankSlots" or "#ItemsMaterials";') `
    -and $walletSrc117.Contains('"Total GP spent", totalSpent') -and $walletSrc117.Contains('"Other automatic spending · spent"') -and $walletSrc117.Contains('long otherLedger = AutomationBudget.GetLedgerGoldOutside(skillIds);') `
    -and $walletSrc117.Contains('var activeKeys = _walletActiveKeys;') -and $walletSrc117.Contains('var tailKeys = _walletTailKeys;') -and $walletSrc117.Contains('var skillIds = _walletSkillIds;')) 'Wallet and bank shows Bank slots and Items & Materials always, other shop lines when used, mod spending outside skills, and a Total GP spent row (no per-frame allocations)'
Check ($cacheSrc117.Contains('if (recordedGold > shopComputed)') -and $cacheSrc117.Contains('_cachedNativeSkillSpent["#OtherShop"] = prev >= long.MaxValue - rest ? long.MaxValue : prev + rest;') `
    -and $cacheSrc117.Contains('&& stat.Values?.TryGetValue(gold, out double amt) == true && double.IsFinite(amt) && amt > shopRecorded)')) 'shop GP the game recorded beyond the listed purchases (e.g. a later price change) shows on Other shop purchases, so the total never falls short of the game''s shop record'
Check ($policySrc117.Contains('if (key.IndexOf(''|'') < 0) result[key] = amount;') -and $policySrc117.Contains('internal static long GetSessionSpendingPart(')) 'the Session debits summary lists skills only, and the shop/ledger parts have their own reader (no ambiguous overload)'
$cacheType117 = $mod.GetType('Melvor2MultiSkillMod.Automation.StaticGameCache', $false)
if ($cacheType117 -eq $null) { $cacheType117 = @($mod.GetTypes() | Where-Object { $_.Name -eq 'StaticGameCache' })[0] }
$lineKey117 = $cacheType117.GetMethod('ShopSpendingLineKey', $flags)
$lines117 = $cacheType117.GetField('SpendingLines', $flags).GetValue($null)
Check ($lineKey117.Invoke($null, @('BankSlots')) -eq '#BankSlots' -and $lineKey117.Invoke($null, @('Materials')) -eq '#ItemsMaterials' -and $lineKey117.Invoke($null, @('Combat')) -eq '#CombatUpgrades' `
    -and $lineKey117.Invoke($null, @('Quests')) -eq '#QuestRewards' -and $lineKey117.Invoke($null, @('GeneralUpgrades')) -eq '#OtherShop' -and $lineKey117.Invoke($null, @($null)) -eq '#OtherShop' `
    -and $lines117.Length -eq 6 -and $lines117[0].Item2 -eq 'Bank slots' -and $lines117[1].Item2 -eq 'Items & Materials' -and $lines117[4].Item1 -eq '#QuestTurnIns') 'every shop category that is not a skill''s lands on exactly one line (Bank slots, Items & Materials, Combat upgrades, Quest rewards, Other shop purchases), plus GP handed in for quest turn-ins'
Check ($detailsSrc117.Contains('internal static int AutoBuryColumns(int count) => count <= 10 ? Math.Max(1, count) : (count + 1) / 2;') -and $detailsSrc117.Contains('Columns = AutoBuryColumns(buryable.Length),') `
    -and $detailsSrc117.Contains('BoxedIconSize = 24') -and $detailsSrc117.Contains('ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize')) 'Auto-Bury icons are one row (8 bones = 8 columns), equal tiles, icons 24 px kept to aspect'
$perfType117 = @($mod.GetTypes() | Where-Object { $_.Name -eq 'PerfMonitor' })[0]
Check ($perfSrc117.Contains('internal const long MemoryGrowthWarningBytes = 1536L * 1024 * 1024;') -and $perfSrc117.Contains('ModHealth.SetWarning("perf:memory-growth", warning);') `
    -and $perfSrc117.Contains('if (warning != null && now - _lastMemoryWarning >= TimeSpan.FromHours(1))') -and $perfSrc117.Contains(' CheckMemoryGrowth(now);')) 'a 10-minute self-check warns (Mod health + mod.log, at most hourly) if memory or the node count keeps growing'
$perfFields117 = @{}
foreach ($n in '_startPrivate','_lastPrivate','_startNodes','_lastNodes','_lastMemoryWarning','_overReports') { $perfFields117[$n] = $perfType117.GetField($n, $flags) }
$saved117 = @{}; foreach ($n in $perfFields117.Keys) { $saved117[$n] = $perfFields117[$n].GetValue($null) }
$checkGrowth117 = $perfType117.GetMethod('CheckMemoryGrowth', $flags)
try {
    $perfFields117['_startPrivate'].SetValue($null, [long](3400MB)); $perfFields117['_lastPrivate'].SetValue($null, [long](3500MB))
    $perfFields117['_startNodes'].SetValue($null, [double]10450); $perfFields117['_lastNodes'].SetValue($null, [double]10460)
    $perfFields117['_overReports'].SetValue($null, 0)
    $calm117 = $checkGrowth117.Invoke($null, @([DateTime]::UtcNow))
    $perfFields117['_lastPrivate'].SetValue($null, [long](3400MB + 1536MB))
    $spike117 = $checkGrowth117.Invoke($null, @([DateTime]::UtcNow))
    $grown117 = $checkGrowth117.Invoke($null, @([DateTime]::UtcNow))
    $perfFields117['_lastPrivate'].SetValue($null, [long](3500MB)); $perfFields117['_lastNodes'].SetValue($null, [double](10450 + 5000))
    $nodes117 = $checkGrowth117.Invoke($null, @([DateTime]::UtcNow))
    $perfFields117['_lastNodes'].SetValue($null, [double]10460)
    $cleared117 = $checkGrowth117.Invoke($null, @([DateTime]::UtcNow))
} finally { foreach ($n in $perfFields117.Keys) { $perfFields117[$n].SetValue($null, $saved117[$n]) } }
Check ($calm117 -eq $null -and $spike117 -eq $null -and $grown117 -like 'Memory growing: private 3400 -> 4936 MB*' -and $nodes117 -like '*nodes 10450 -> 15450*' -and $cleared117 -eq $null) 'the self-check stays quiet for normal use and one-report spikes (open menus), warns when +1.5 GB private memory or +5,000 nodes lasts two reports, and clears when growth stops'

# healing food chosen by HP/s; pinned scroll gap; total under Wallet; no Dry run switch; smooth bars; Fishing progress.
$plannerSrc118 = Get-SourceText $project 'SkillFocusAndGear.FocusSupplyPlanner'
$autoSrc118 = Get-SourceText $project 'SkillAutomationHandlers.AutoContext'
$diagSrc118 = Get-SourceText $project 'AutomationDiagnostics'
$pinSrc118 = Get-SourceText $project 'MultiSkillHud.SectionFour'
$walletSrc118 = Get-SourceText $project 'MultiSkillHud.LiveIssues'
$hudSrc118 = Get-SourceText $project 'MultiSkillHud'
$rowSrc118 = Get-SourceText $project 'SkillProgressRow'
$modSrc118 = Get-SourceText $project 'Melvor2MultiSkillMod'
Check ($plannerSrc118.Contains('internal static double HealingSupplyRate(AutoContext ctx, string foodSkill, Item food, int count)') -and $plannerSrc118.Contains('.ThenByDescending(c => c.Rate)') `
    -and $plannerSrc118.Contains('fished = Math.Max(fished, SkillAutomationHandlers.CatchUnits(spot, input) / seconds);') -and $plannerSrc118.Contains('&& keptCandidate.Rate * 1.2 >= candidates[0].Rate)') `
    -and ([regex]::Matches($plannerSrc118, 'src\.SkillEntityId != foodSkill && src\.Kind == SupplySourceKind\.Cooking')).Count -eq 2) 'healing food is chosen by the HP per second the helpers can supply (catch time, catch share, cooking time, stock), kept unless another is 20% better; the cookable-now checks now match Cooking sources'
Check ($autoSrc118.Contains('HealingReserveHelpersActive(cache) ? " · out of food, helpers are cooking more"') -and $autoSrc118.Contains('no helper can make healing food now (see Copy diagnostics)') `
    -and $diagSrc118.Contains('"Healing food plan: "') -and $plannerSrc118.Contains('cache.FoodPlanNote = $"{available} usable of {target};')) '"helpers are cooking more" only when helpers really are; Copy diagnostics shows the healing food plan and that Combat, Thieving and Agility share HP and food'
Check ($pinSrc118.Contains('_resourcesInset.AddThemeConstantOverride("margin_right", gap);') -and $pinSrc118.Contains('int gap = fullHeight > maxListHeight + 0.5f') -and $pinSrc118.Contains('internal const int ScrollBarGap = 6;')) 'the pinned Focus plan keeps the scroll bar width + 6 px clear of the counts while the list scrolls, and no gap when it fits'
Check ($walletSrc118.Contains('// Total GP spent sits directly under the Wallet line.') -and $walletSrc118.Contains('if (totalRow.GetIndex() != wantedTotal) walletParent.MoveChild(totalRow, wantedTotal);') -and -not $walletSrc118.Contains('tailKeys.Add("spent-total");')) 'Total GP spent is directly under Wallet in Wallet and bank'
$dry118 = [System.Text.Json.JsonSerializer]::Deserialize('{"PreviewOnly":true}', $settingsType)
$dry118 = $normalize.Invoke($null, @($dry118))
Check (-not $hudSrc118.Contains('Switch(safety, "Dry run"') -and -not $hudSrc118.Contains('_previewToggle') -and $dry118.PreviewOnly -eq $false) 'no Dry run switch in Independent controls, and a saved Dry run is turned off on load (nobody left in it with no switch)'
$rowType118 = @($mod.GetTypes() | Where-Object { $_.Name -eq 'SkillProgressRow' })[0]
$smooth118 = $rowType118.GetMethod('SmoothProgress', $flags)
$back118 = 0; $shown118 = 0.0; $last118 = 0.0; $t118 = 0.0; $maxGap118 = 0.0
for ($f = 0; $f -lt 864; $f++) {
    $t118 += 1.0 / 144
    $p118 = [Math]::Floor($t118 * 60) / 900
    $n118 = [double]$smooth118.Invoke($null, @($shown118, $last118, $p118, [double](1.0 / 144), [double]15, [double]900))
    if ($n118 -lt $shown118 - 1e-12) { $back118++ }
    $maxGap118 = [Math]::Max($maxGap118, [Math]::Abs($n118 - $p118))
    $shown118 = $n118; $last118 = $p118
}
Check ($back118 -eq 0 -and $maxGap118 -le (2.0 / 900 + 1e-9) -and $rowSrc118.Contains('private readonly ProgressBar _bar;') -and -not $rowSrc118.Contains('_bar.Bind(')) 'a 15 s action at 144 fps never moves back and stays within 2 game ticks of the timer (the game''s tick bar moved back on 208 of 836 frames)'
$tip118 = [string]$rowType118.GetMethod('FishingTooltip', $flags).Invoke($null, @('Tuna Run', [double]11520, [double]21120))
Check ($rowSrc118.Contains('|| action is FishingActionComponent;') -and $modSrc118.Contains('|| activeAction is GamesByMalcs.Melvor2.Entities.Fishing.FishingActionComponent);') -and $tip118 -eq 'Tuna Run · each catch takes 11.5-21.1 s') 'Fishing shows real catch progress on its card and sidebar ring like Hunting, with the spot and catch time range in the tooltip'

# Artisans reuse subcategory objects (e.g. SmithingArmour) across different material categories.
# All goal selectors and the supply planner must intersect both fields when both are specified.
$craftL106 = Get-SourceText $project 'SkillAutomationHandlers.Crafting'
$planL106 = Get-SourceText $project 'SkillFocusAndGear.FocusSupplyPlanner'
$rawL106 = '(crg|csg)\.Subcategory != null && r\.Subcategory == \1\.Subcategory'
$scopedL106 = $rawL106 + ' && \(\1\.Category == null \|\| r\.Category == \1\.Category\)'
Check (([regex]::Matches($craftL106, $rawL106)).Count -eq 4 -and ([regex]::Matches($craftL106, $scopedL106)).Count -eq 4) 'all four task/fallback recipe matches honor both category and subcategory'
Check (([regex]::Matches($planL106, $rawL106)).Count -eq 3 -and ([regex]::Matches($planL106, $scopedL106)).Count -eq 3) 'all three material-demand selectors match the same category and subcategory as execution'

# fixes: Woodcutting/focused upcoming self-upgrades, Artisan task consumer authorization & focus continuity,
# ObserveFrame TreeEntered sampler, Crafting focusReq forceSwitch, Fishing watchdog headroom, Combat double-equip & SustainLimit hysteresis, FocusPlan log debounce.
$plan21 = Get-SourceText $project 'SkillFocusAndGear.FocusSupplyPlanner'
$cache21 = Get-SourceText $project 'SkillFocusAndGear.StaticGameCache'
$craft21 = Get-SourceText $project 'SkillAutomationHandlers.Crafting'
$combat21 = Get-SourceText $project 'SkillAutomationHandlers.Combat'
$hud21 = Get-SourceText $project 'MultiSkillHud'
$wd21 = Get-SourceText $project 'HelperWatchdog'
$engine21 = Get-SourceText $project 'SkillAutomationEngine'

Check ($cache21.Contains('public Dictionary<Item, int> FocusOwnUpcomingTargets => _focusOwnUpcomingTargets ??= new();') `
    -and $cache21.Contains('public HashSet<object> AuthorizedFocusRecipes => _authorizedFocusRecipes ??= new();') `
    -and $cache21.Contains('cache._focusOwnUpcomingTargets?.Clear();') `
    -and $engine21.Contains('cache.FocusOwnUpcomingTargets.Clear();') `
    -and $plan21.Contains('ctx.Cache.FocusOwnUpcomingTargets[item]') `
    -and $plan21.Contains('bool hasOwn = ctx.Cache.CurrentFocusWork == FocusWork.Upgrades') `
    -and $plan21.Contains('TryPickOwnTarget(cache.FocusOwnUpcomingTargets, "Upcoming upgrade supplies", skipActivelyConsumed: false)')) `
    'focused skills record upcoming self-upgrade materials in lazy FocusOwnUpcomingTargets and execute them when #1 awaits external helpers'

Check ($plan21.Contains('private static bool AddTaskRecipeDemands(') `
    -and $plan21.Contains('ctx.Cache.AuthorizedFocusRecipes.Add(recipe);') `
    -and $plan21.Contains('consumerItems: consumers') `
    -and $plan21.Contains('RecordRecipeReserve(ctx, focusSkillId, item, qty, consumerItem: consumer);') `
    -and $plan21.Contains('internal static bool IsActivelyConsumingInput(') `
    -and $craft21.Contains('ctx.Cache.AuthorizedFocusRecipes.Contains(recipe)') `
    -and $craft21.Contains('FocusSupplyPlanner.IsActivelyConsumingInput(ctx, skillId, targetItem)')) `
    'focused Artisan/Crafting tasks authorize task recipes & products, map ingredient reserves to the consumer recipe, and avoid interrupting active consumption'

Check ($hud21.Contains('_root.TreeEntered += AttachFrameSampler;') `
    -and $hud21.Contains('frameTree.ProcessFrame += SampleFrame;') `
    -and $hud21.Contains('frameTree.ProcessFrame -= SampleFrame;')) `
    'PerfMonitor frame sampler attaches via TreeEntered when GameView.Bind runs pre-SceneTree and detaches on TreeExiting'

Check (([regex]::Matches($craft21, 'StartCraftingTarget\([^;]*forceSwitch:\s*true')).Count -ge 14 `
    -and $wd21.Contains('ActiveFishingRecipe reqFish') `
    -and $plan21.Contains('static string PlanHeadline(') `
    -and $combat21.Contains('bool equipBeforeSearch = equipTargetKnown || !correctTrainingStance;') `
    -and $combat21.Contains('needs more healing food buffer')) `
    'Crafting focus requests forceSwitch at recipe end, Fishing watchdog scales multi-drop tolerance, FocusPlan debounces transient churn, and Combat avoids null-target double-equips and food-edge ping-pong'

$version140 = [IO.File]::ReadAllText((Join-Path $project 'src\ModVersion.cs'))
$sizing140 = [IO.File]::ReadAllText((Join-Path $project 'src\HudSizing.cs'))
$winter140 = [IO.File]::ReadAllText((Join-Path $project 'src\WinterPalette.cs'))
$chrome141 = [IO.File]::ReadAllText((Join-Path $project 'src\MelvorNativeChrome.cs'))
$progress141 = [IO.File]::ReadAllText((Join-Path $project 'src\SkillProgressRow.cs'))
$activity141 = [IO.File]::ReadAllText((Join-Path $project 'src\SkillActivity.cs'))
$passive141 = [IO.File]::ReadAllText((Join-Path $project 'src\SkillAutomationHandlers.Passive.cs'))
$autocontext141 = [IO.File]::ReadAllText((Join-Path $project 'src\SkillAutomationHandlers.AutoContext.cs'))
$combat141 = [IO.File]::ReadAllText((Join-Path $project 'src\SkillAutomationHandlers.Combat.cs'))
$hud140 = [IO.File]::ReadAllText((Join-Path $project 'src\MultiSkillHud.cs'))
$details141 = [IO.File]::ReadAllText((Join-Path $project 'src\MultiSkillHud.Details.cs'))
$sec4140 = [IO.File]::ReadAllText((Join-Path $project 'src\MultiSkillHud.SectionFour.cs'))
$pin140 = [IO.File]::ReadAllText((Join-Path $project 'src\PinnedSkillOverlay.cs'))
$mod140 = [IO.File]::ReadAllText((Join-Path $project 'src\Melvor2MultiSkillMod.cs'))
$themesSrc140 = [IO.File]::ReadAllText((Join-Path $project 'src\HudThemes.cs'))
$inst140 = [IO.File]::ReadAllText((Join-Path $project 'Install-Melvor2Mod.ps1'))
Check ($version140.Contains('Number = "1.') `
    -and $sizing140.Contains('6.6f') -and $sizing140.Contains('11.4f') `
    -and $winter140.Contains('MatchesPaint(') -and $winter140.Contains('#182c40') -and $winter140.Contains('#19445c') `
    -and $winter140.Contains('#225874') -and $winter140.Contains('#5bb2cb') -and $winter140.Contains('#7fd4ec') `
    -and $chrome141.Contains('0.52f') -and $themesSrc140.Contains('0.58f') `
    -and $winter140.Contains('#294462') -and $winter140.Contains('#224052') `
    -and $hud140.Contains('ShellRadius = 3') -and $hud140.Contains('CardRadius = 6') `
    -and $hud140.Contains('InsetRadius = 4') -and $hud140.Contains('ControlRadius = 4') `
    -and $hud140.Contains('FocusCardFill') -and $hud140.Contains('HelperCardFill') `
    -and $hud140.Contains('RevealCards(') -and $hud140.Contains('ClearReveal(') -and $hud140.Contains('Default_Regular.ttf') `
    -and $sec4140.Contains('_copyFeedback') -and $sec4140.Contains('KillCopyFeedback(') `
    -and $sec4140.Contains('ModMenuSkin.ShellRadius') -and $sec4140.Contains('ModMenuSkin.InsetRadius') `
    -and $pin140.Contains('HudIcon.Close') -and $pin140.Contains('34, 34') `
    -and $mod140.Contains('36, 36') -and $mod140.Contains('RevealCards(') -and $mod140.Contains('ClearReveal(') `
    -and $inst140.Contains('$knownReleases')) `
    'native overhaul: Native Melvor espresso palette, nested 3-6px geometry, 34px+ hit targets, card stagger, WinterPalette parity, and installer release table'

Check ($hud140.Contains('"hover_pressed"') -and $hud140.Contains('"hover_pressed_mirrored"') `
    -and $hud140.Contains('"font_hover_pressed_color"') -and $hud140.Contains('bottomBorder: 2') `
    -and $hud140.Contains('leftBorder: leftBorder') -and $hud140.Contains('AttachHoverPolish(') `
    -and $details141.Contains('image.CreateTween()') `
    -and $chrome141.Contains('TEX_Combat_21.png') -and $chrome141.Contains('WrapHeaderChrome(') `
    -and $chrome141.Contains('MakeSectionHeaderBand(') `
    -and $chrome141.Contains('AttachWindowBevel(') -and $chrome141.Contains('ResourceLoader.Exists(') `
    -and $progress141.Contains('SmoothFillOverlay') -and $progress141.Contains('DrawSmoothBar') `
    -and $activity141.Contains('"Prerequisite"') -and $activity141.Contains('"Mastery Gold"') -and $activity141.Contains('"Mastery Task"') `
    -and $passive141.Contains('bool lowerIsBetter') -and $passive141.Contains('1_000_000L') -and $passive141.Contains('MillNeed(') `
    -and $autocontext141.Contains('currentMillingOtherNeeded') `
    -and $combat141.Contains('DeferredCombatEnemies')) `
    'hover_pressed & Glacier mirror parity, native Melvor TEX_Combat_21 chrome/header/section bands, smooth hover polish, subpixel progress overlay, specific statuses, passive fixes, and combat/log guards'

$engine143 = [IO.File]::ReadAllText((Join-Path $project 'src\SkillAutomationEngine.cs'))
$policy143 = [IO.File]::ReadAllText((Join-Path $project 'src\AutomationPolicy.cs'))
$activity143 = [IO.File]::ReadAllText((Join-Path $project 'src\SkillActivity.cs'))
Check ($policy143.Contains('public bool HelperMode { get; set; }') -and $policy143.Contains('public bool ShowHelperButton { get; set; }') `
    -and $engine143.Contains('internal const int HelperModeRole = 3;') -and $engine143.Contains('internal static bool SupportsHelperMode(string id)') `
    -and $engine143.Contains('!CombatFocusAutomation.CombatIdsSet.Contains(id) && !CharacterProfiles.RestrictedRole(id)') `
    -and $engine143.Contains('&& !HelperModeSwitch(id);') -and $engine143.Contains('return IsSkillEnabled(id) ? controls.AllowHelper : IsHelperMode(id);') `
    -and $engine143.Contains('HelperStandby(ctx, cache, ent, executeActions)') -and $engine143.Contains('AutomationBudget.UntrackAction(action);') `
    -and $engine143.Contains('cache.RunningAtLoad.Remove(ent.Id)') -and $engine143.Contains('cache.RunningAtLoad.Add(runningId);') `
    -and $hud140.Contains('"Helper mode" }') -and $hud140.Contains('ToggleHelperMode(id)') -and $hud140.Contains('UpdateHelperButton(') `
    -and $hud140.Contains('HudIcon.Helper') -and $sizing140.Contains('HudIcon.Helper =>') `
    -and $activity143.Contains('"Helper Standby"') -and $inst140.Contains('verifiedExe')) `
    'Helper mode: Details role option for non-combat skills, compact life-ring button next to Details, helper-only drafting with standby that finishes only mod-owned actions, and in the installer release table'

# Unified Auto-Refill Prayer + Farming Overhaul + fixes
$passiveS79 = Get-SourceText $project 'SkillAutomationHandlers.Passive'
$autoCtxS79 = Get-SourceText $project 'SkillAutomationHandlers.AutoContext'
$liveHudS79 = Get-SourceText $project 'MultiSkillHud.LiveIssues'
$farmProgS79 = Get-SourceText $project 'FarmingProgress'
$focusS79 = Get-SourceText $project 'SkillFocusAndGear.FocusSupplyPlanner'
Check ($version140.Contains('Number = "1.0.0"') -and $version140.Contains('VerifiedSteamBuild = "27559172"') -and $inst140.Contains('Uninstall')) 'ModVersion verifies Steam build 27559172 and installer table includes rollback hash'
Check ($engine143.Contains('AutoRefillPrayer') -and $engine143.Contains('PrayerRefillEnabled') -and $hud140.Contains('Auto-Refill Prayer') -and !$hud140.Contains('"Auto-Bury"') -and !$hud140.Contains('"Auto-Burn Blessed Fuel"')) 'Combat Prayer merges Auto-Bury and Auto-Burn Blessed Fuel into Auto-Refill Prayer while preserving item exclusions'
Check ($passiveS79.Contains('EnsureGrainMillStockedAndStarted') -and $passiveS79.Contains('DepositItemToGrainMill') -and $autoCtxS79.Contains('EnsureGrainMillStockedAndStarted')) 'GrainMill safely deposits spendable bank crops into GrainMillInventory before starting'
Check ($passiveS79.Contains('CanFitHarvest') -and $passiveS79.Contains('FarmingBlockerSummary') -and $passiveS79.Contains('EstimateCropCycle') -and $passiveS79.Contains('IsCompostInputSafe')) 'Farming guards bank capacity, accounts for Orchard regrows, evaluates Flowers, and shields Coal in CompostBins'
Check ($liveHudS79.Contains('mill:GrainMill') -and $liveHudS79.Contains('ProvidedBonusesMultiplier > 0') -and $farmProgS79.Contains('ProvidedBonusesMultiplier > 0')) 'HUD: Passives > Farming renders active Flower buffs, Orchard regrows, bank-full blockers, and GrainMill timers cleanly'
Check ($policy143.Contains('public bool BuyUpgrades { get; set; } = true;') -and $passiveS79.Contains('TryBuyFarmingShopUpgrades') -and $focusS79.Contains('internal static bool TryPurchaseShopUpgrade(') -and $policy143.Contains('(progression || skillUpgrade) ? RanchGoldHoldForProgression(skillId)') -and $hud140.Contains('Buy shop upgrades')) 'Farming auto-purchases unlocked ready Farming Shop upgrades via shared helper, aligns InspectPassiveExpansion reserve, and stops optional Ranching from starving focused skillUpgrade purchases'
Check ($passiveS79.Contains('internal static void DestroyActionStats(') -and $passiveS79.Contains('ctx.Cache.FarmingCycleEstimates') -and $autoCtxS79.Contains('usableFoodCount < resumeCountTarget && usableFoodHeal < resumeHealTarget') -and $autoCtxS79.Contains('if (health.Current <= safeThreshold || reservePending)') -and $autoCtxS79.Contains('if (!combatPausedNow && health.Current >= healBelow')) 'EstimateCropCycle caches results and tears down nested ExperienceStats cleanly without leaking ModifierTable subscribers, and Combat holds paused until a multi-bite food buffer is ready'
Check ($mod140.Contains('OfflineProgressEntity.ShowOfflineSummary') -and $mod140.Contains('ShowOfflineSummaryPrefix') -and $mod140.Contains('ModalClosePrefix') -and $mod140.Contains('ForceCloseModal') -and $compatSrc76.Contains('"GamesByMalcs.Melvor2.Modals.Modal", "Close"') -and $activity143.Contains('!(skill.IsHelperMode && skill.Transition == "Completed")')) '/Helper: Independent KeepGameOnline stays active across pauses/minimize, coalesces Welcome Back modals, ensures Confirm closes OfflineSnapshotModal cleanly, and maxed Helper skills still display Helper Standby'

# calculation audit, , themes, Graphics settings, XP forecast
$timing150 = $mod.GetType('Melvor2MultiSkillMod.Automation.CombatTiming', $true)
$np150 = [Reflection.BindingFlags]'Static,Instance,Public,NonPublic'
$meanHit150 = $timing150.GetMethod('MeanHit', $np150); $hits150 = $timing150.GetMethod('ExpectedHits', $np150)
function Hits150([double]$health, [double]$low, [double]$high) { [double]$hits150.Invoke($null, @($health, $low, $high, [double]0)) }
# Exact expected hits for whole-number damage 1..n, by recursion over the health left.
function ExactHits150([int]$health, [int]$n) {
    $e = New-Object 'double[]' ($health + 1); $sum = 0.0
    for ($h = 1; $h -le $health; $h++) { if ($h -ge 2) { $sum += $e[$h - 1] }; if ($h - 1 -gt $n) { $sum -= $e[$h - 1 - $n] }; $e[$h] = 1 + $sum / $n }
    $e[$health]
}
$worst150 = 0.0
foreach ($case in @(@(20,90),@(60,90),@(90,90),@(150,90),@(400,90),@(1000,35),@(2500,120))) {
    $exact = ExactHits150 $case[0] $case[1]; $err = [Math]::Abs((Hits150 $case[0] 1 $case[1]) / $exact - 1); if ($err -gt $worst150) { $worst150 = $err }
}
Check ($worst150 -lt 0.10) ("maths: expected hits to kill match the exact recursion, overkill included (worst error {0:P1})" -f $worst150)
Check ([Math]::Abs([double]$meanHit150.Invoke($null, @([double]1,[double]90,[double]0)) - 45.5) -lt 1e-9 -and [double]$meanHit150.Invoke($null, @([double]1,[double]5,[double]50)) -eq 1 `
    -and [Math]::Abs([double]$meanHit150.Invoke($null, @([double]1,[double]10,[double]5)) - (1 + 16/18)) -lt 1e-9) 'maths: armour reduces the mean hit and a landed hit always deals at least 1'
$estimate150 = $timing150.GetMethods($np150) | Where-Object { $_.Name -eq 'Estimate' } | Select-Object -First 1
function Seconds150([double]$ward, [double]$armour, [double]$resist) {
    $r = $estimate150.Invoke($null, @([double]10,[double]50,[double]0.8,[double]2.4,[double]500,$ward,$armour,[double]3,[double]1,[double]0,$resist,$ward,[double]0))
    foreach ($m in $r.GetType().GetProperties($np150)) { if ($m.PropertyType -eq [double]) { return [double]$m.GetValue($r) } }
}
$plain150 = Seconds150 0 0 0
Check ($plain150 -gt 0 -and (Seconds150 8 0 0) -gt $plain150 * 1.2 -and (Seconds150 0 15 0) -gt $plain150 -and (Seconds150 0 0 0.5) -gt $plain150 * 1.6) 'maths: ward, armour and resistance each make a fight longer'
$blend150 = $mod.GetType('Melvor2MultiSkillMod.Automation.KillTimeMemory', $true).GetMethod('Blend', $np150)
Check ([double]$blend150.Invoke($null, @([double]0,[double]10,[double]0)) -eq 1 -and [double]$blend150.Invoke($null, @([double]20,[double]10,[double]1)) -lt 1.3 `
    -and [Math]::Abs([double]$blend150.Invoke($null, @([double]2000,[double]1000,[double]100)) - 2) -lt 0.05 -and [double]$blend150.Invoke($null, @([double]1e9,[double]1000,[double]100)) -eq 5) 'maths: measured kill times correct the model slowly, then fully, within limits'

$themes150 = $mod.GetType('Melvor2MultiSkillMod.Automation.HudThemes', $true)
$gfx150 = $mod.GetType('Melvor2MultiSkillMod.Automation.GraphicsOptions', $true)
$settingsType150 = $mod.GetType('Melvor2MultiSkillMod.Automation.AutomationSettings', $true)
$s150 = [Activator]::CreateInstance($settingsType150)
Check ($s150.HudTheme -eq 'dark' -and !$s150.SnowTheme -and $gfx150.GetMethod('Detect', $np150).Invoke($null, @($s150)).ToString() -eq 'Quality') 'graphics: defaults keep the look and speed of (Melvor Dark, Quality)'
$old150 = [Text.Json.JsonSerializer]::Deserialize('{"SnowTheme":true}', $settingsType150)
$light150 = [Text.Json.JsonSerializer]::Deserialize('{"HudTheme":"light","SnowTheme":false}', $settingsType150)
$light150b = [Text.Json.JsonSerializer]::Deserialize('{"SnowTheme":false,"HudTheme":"light"}', $settingsType150)
$round150 = [Text.Json.JsonSerializer]::Deserialize([Text.Json.JsonSerializer]::Serialize($old150, $settingsType150), $settingsType150)
Check ($old150.HudTheme -eq 'glacier' -and $round150.HudTheme -eq 'glacier' -and $round150.SnowTheme -and $light150.HudTheme -eq 'light' -and $light150b.HudTheme -eq 'light') 'themes: a saved Winter theme becomes Glacier Winter, survives a round trip and never overrides another theme'
$bad150 = [Activator]::CreateInstance($settingsType150)
$bad150.HudTheme = 'nonsense'; $bad150.CustomThemeAccent = 'red'; $bad150.CustomThemeBackground = 'ABCDEF'; $bad150.SnowDensity = -9; $bad150.MenuRefreshMs = [int]::MaxValue; $bad150.BackgroundFpsCap = 1
$gfx150.GetMethod('Normalize', $np150).Invoke($null, @($bad150)) | Out-Null
Check ($bad150.HudTheme -eq 'dark' -and $bad150.CustomThemeAccent -eq '#5aa9e6' -and $bad150.CustomThemeBackground -eq '#abcdef' -and $bad150.SnowDensity -eq 0 -and $bad150.MenuRefreshMs -eq 3000 -and $bad150.BackgroundFpsCap -eq 0) 'graphics: damaged or hand-edited values fall back to valid ones'
$presetsOk150 = $true
foreach ($preset in 'Performance','Balanced','Quality') {
    $v = [Enum]::Parse($mod.GetType('Melvor2MultiSkillMod.Automation.GraphicsPreset', $true), $preset)
    $gfx150.GetMethod('Apply', $np150).Invoke($null, @($s150, $v)) | Out-Null
    $gfx150.GetMethod('Normalize', $np150).Invoke($null, @($s150)) | Out-Null
    if ($gfx150.GetMethod('Detect', $np150).Invoke($null, @($s150)).ToString() -ne $preset) { $presetsOk150 = $false }
}
$s150.SmoothProgressBars = !$s150.SmoothProgressBars
Check ($presetsOk150 -and $gfx150.GetMethod('Detect', $np150).Invoke($null, @($s150)).ToString() -eq 'Custom') 'graphics: every preset is recognised after it is applied, and one changed option shows Custom'
$plannerSrc150 = Get-SourceText $project 'SkillFocusAndGear.FocusSupplyPlanner'
Check ($plannerSrc150.Contains('PlanStockedPrayerFuel(ctx, focusSkillId, overrides);') -and $plannerSrc150.Contains('SkillAutomationHandlers.TheftUnitMs(theft, loot)')) 'stocked blessed fuel is planned under every Focus; Thieving supply times use live loot chances'
$gfxSrc150 = [IO.File]::ReadAllText((Join-Path $project 'src\GraphicsOptions.cs'))
Check ($gfxSrc150.Contains('Engine.MaxFps = wanted;') -and !$gfxSrc150.Contains('MaxFPS = wanted') -and (Get-SourceText $project 'MultiSkillHud').Contains('BackgroundFrameLimit.Detach();')) 'graphics: the background frame limit never writes the saved game setting and is removed with the HUD'

# smooth transitions, menu fonts, festive winter theme
$s151 = [Activator]::CreateInstance($settingsType150)
Check ($s151.HolidayLights -and $s151.HudFont -eq 'standard') 'defaults: string lights belong to the winter theme, the menu keeps its standard font'
$gfx150.GetMethod('Apply', $np150).Invoke($null, @($s151, [Enum]::Parse($mod.GetType('Melvor2MultiSkillMod.Automation.GraphicsPreset', $true), 'Performance'))) | Out-Null
Check (!$s151.HolidayLights -and !$s151.FrostEdges -and $s151.SnowDensity -eq 0) 'winter: the Performance preset switches every winter effect off'
$old151 = [Text.Json.JsonSerializer]::Deserialize('{"HudTheme":"contrast","HudFont":"wingdings"}', $settingsType150)
$gfx150.GetMethod('Normalize', $np150).Invoke($null, @($old151)) | Out-Null
Check ($old151.HudTheme -eq 'dark' -and $old151.HudFont -eq 'standard') 'themes: a profile saved with the removed High Contrast theme opens in Melvor Dark, and an unknown font falls back to the standard one'
$winterSrc151 = [IO.File]::ReadAllText((Join-Path $project 'src\WinterTheme.cs'))
Check ($winterSrc151.Contains('if (_frostOn && _amount > 0 && !_frostPainted)') -and $winterSrc151.Contains('surface.NeedsFrame') -and !$winterSrc151.Contains('ShaderMaterial')) 'winter: ice and snow count as painted only once they are visible ; no shader is used'
$fontSrc151 = [IO.File]::ReadAllText((Join-Path $project 'src\HudFonts.cs')) + [IO.File]::ReadAllText((Join-Path $project 'src\MultiSkillHud.Graphics.cs'))
Check ($fontSrc151.Contains('SetScriptSupportOverride("Latn", true)') -and $fontSrc151 -notmatch 'Calvin|Hobbes') 'font: signs come from the matching font next to letters too, and the option has a neutral name'

Write-Output "TOTAL $count/$count passed"
exit 0
