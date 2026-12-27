param(
    [string]$ProjectRoot = '.',
    [string]$GameDirectory = ''
)
$ErrorActionPreference = 'Stop'
$GameDirectory = & (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
$project = (Resolve-Path -LiteralPath $ProjectRoot).Path
$data = Join-Path $GameDirectory 'data_GamesByMalcs.Melvor2_windows_x86_64'
$gameAsm = [Reflection.Assembly]::LoadFrom((Join-Path $data 'GamesByMalcs.Melvor2.dll'))
$harmonyAsm = [Reflection.Assembly]::LoadFrom((Join-Path $project 'deps\0Harmony.dll'))
$mod = [Reflection.Assembly]::LoadFrom((Join-Path $project 'build/Melvor2MultiSkillMod.dll'))
$binding = [Reflection.BindingFlags]'Static,Instance,Public,NonPublic'
$count = 0

function Check([bool]$pass, [string]$label) {
    if (!$pass) { throw "FAIL $label" }
    $script:count++
    "PASS $label"
}
function ModType([string]$name) {
    foreach ($ns in 'Melvor2MultiSkillMod.Automation', 'Melvor2MultiSkill') {
        $t = $mod.GetType("$ns.$name", $false)
        if ($null -ne $t) { return $t }
    }
    throw "Type not found: $name"
}
function DoCall($type, $instance, [string]$method, [object[]]$parameters) {
    $raw = [object[]]::new($parameters.Length)
    for ($i = 0; $i -lt $parameters.Length; $i++) {
        $v = $parameters[$i]
        $raw[$i] = if ($null -eq $v) { $null } else { $v.PSObject.BaseObject }
    }
    ($type.GetMethods($binding) | Where-Object { $_.Name -eq $method -and $_.GetParameters().Count -eq $raw.Length } |
        Select-Object -First 1).Invoke($instance, $raw)
}

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('melvor2-sec5-test-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null

try {
    # Pure-reflection Harmony & member compatibility dry-run
    $compatType = ModType 'ModCompatibility'
    $report = $compatType.GetMethod('Inspect', $binding).Invoke($null, @($gameAsm))
    Check ([bool]$report.Ok -and $report.CheckedHooks -ge 24 -and $report.CheckedMembers -ge 15) 'ModCompatibility passes on real GamesByMalcs.Melvor2.dll (24 hooks, 15 members)'
    Check ($report.WatchTypes.Count -ge 2 -and ($report.WatchTypes -join ',') -match 'GamemodeSelectionView') 'WatchTypes detects Gamemode types in game assembly'
    $badReport = $compatType.GetMethod('Inspect', $binding).Invoke($null, @([object].Assembly))
    Check ((!$badReport.Ok) -and $badReport.MissingHooks.Count -eq $report.CheckedHooks -and $badReport.MissingMembers.Count -eq $report.CheckedMembers) 'ModCompatibility flags missing hooks/members on incompatible assembly'

    # Guard scan forbidding any save-reset, wipe, delete-save, or prestige API invocations in src/*.cs
    $forbidden = @('DeleteSaveWithId', 'DeleteSave\w*\(', 'ClearActiveSaveId\(', 'ResetSave\w*\(', 'EraseSave\w*\(', 'WipeSave\w*\(', 'ResetAccount\w*\(', '\bPrestige\w*\(', '\bRebirth\w*\(')
    $pattern = $forbidden -join '|'
    $hits = @()
    foreach ($cs in Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs') {
        if ($cs.Name -eq 'ModCompatibility.cs') { continue }
        $lines = Get-Content -LiteralPath $cs.FullName
        for ($i = 0; $i -lt $lines.Count; $i++) {
            $ln = $lines[$i].Trim()
            if ($ln.StartsWith('//') -or $ln.StartsWith('*') -or $ln.StartsWith('///')) { continue }
            if ($ln -match $pattern) { $hits += "$($cs.Name):$($i+1): $ln" }
        }
    }
    Check ($hits.Count -eq 0) "Static source guard rejects reset/prestige/delete-save API calls ($($hits.Count) hits)"
    $trackerPy = Get-Content -Raw -LiteralPath (Join-Path $project 'reference/tools/melvor_build.py')
    Check ($trackerPy -match 'Saves, resets, prestige, and game modes') 'Build tracker watches reset/prestige/gamemode symbols'

    # Version-upgrade stamp + pre-action threshold constants
    $backupType = ModType 'SaveBackup'
    $upgDir = Join-Path $tempRoot 'backups-upg'
    Check ([bool](DoCall $backupType $null 'NeedsVersionUpgradeBackup' @($upgDir, '1.2.10|deadbeef'))) 'Fresh install requires upgrade safety backup'
    DoCall $backupType $null 'WriteVersionMarker' @($upgDir, '1.2.10|deadbeef') | Out-Null
    Check (-not [bool](DoCall $backupType $null 'NeedsVersionUpgradeBackup' @($upgDir, '1.2.10|deadbeef'))) 'Same mod marker skips redundant upgrade backup'
    Check ([bool](DoCall $backupType $null 'NeedsVersionUpgradeBackup' @($upgDir, '1.2.11|cafebabe'))) 'Updated mod version/hash triggers upgrade backup'
    Check ([long]$backupType.GetField('BulkSellValueThreshold', $binding).GetValue($null) -eq 50000L `
        -and [int]$backupType.GetField('BulkSellCountThreshold', $binding).GetValue($null) -eq 200 `
        -and [int]$backupType.GetField('BulkSellStacksThreshold', $binding).GetValue($null) -eq 15 `
        -and [long]$backupType.GetField('LargePurchaseGoldThreshold', $binding).GetValue($null) -eq 100000L) 'Pre-action backup thresholds match policy'

    # ModLogger rolls within session at byte cap keeping max 2 archives
    $loggerType = ModType 'ModLogger'
    $logFile = Join-Path $tempRoot 'logs/mod.log'
    $oldCap = [long]$loggerType.GetProperty('MaxSessionLogBytes', $binding).GetValue($null)
    try {
        $loggerType.GetProperty('MaxSessionLogBytes', $binding).SetValue($null, 320L)
        DoCall $loggerType $null 'ResetForTest' @($logFile) | Out-Null
        for ($i = 1; $i -le 18; $i++) {
            DoCall $loggerType $null 'Info' @("Rolling log entry number $i with extra payload to roll archives") | Out-Null
        }
        Check ((Test-Path $logFile) -and (Test-Path "$logFile.1") -and (Test-Path "$logFile.2") -and !(Test-Path "$logFile.3")) 'ModLogger rolls within session keeping at most 2 archives'
    }
    finally {
        $loggerType.GetProperty('MaxSessionLogBytes', $binding).SetValue($null, $oldCap)
        DoCall $loggerType $null 'ResetForTest' @($null) | Out-Null
    }

    # Offline finalizers don't swallow silently; plain-English exception explanations
    $feedType = ModType 'ModNotifications'
    $noticeLevel = ModType 'NoticeLevel'
    $controllerType = ModType 'ModController'
    $healthType = ModType 'ModHealth'
    DoCall $loggerType $null 'ResetForTest' @(Join-Path $tempRoot 'errors/mod.log') | Out-Null
    DoCall $feedType $null 'Reset' @() | Out-Null
    $loggedSet = $controllerType.GetField('LoggedHeaderXpExceptionTypes', $binding).GetValue($null)
    $loggedSet.Clear()
    $hdrFin = $controllerType.GetMethod('SuppressOfflineExceptionFinalizer', $binding)
    $r1 = $hdrFin.Invoke($null, @([NullReferenceException]::new('null hdr 1')))
    $r2 = $hdrFin.Invoke($null, @([NullReferenceException]::new('null hdr 2')))
    $r3 = $hdrFin.Invoke($null, @([InvalidOperationException]::new('inv hdr')))
    $errLogText = Get-Content -Raw -LiteralPath (Join-Path $tempRoot 'errors/mod.log')
    Check ($null -eq $r1 -and $null -eq $r2 -and $null -eq $r3 `
        -and ([regex]::Matches($errLogText, 'Skill header XP skipped NullReferenceException')).Count -eq 1 `
        -and ([regex]::Matches($errLogText, 'Skill header XP skipped InvalidOperationException')).Count -eq 1) 'Header XP finalizer suppresses deadlock and logs once per exception type'

    $offFin = $controllerType.GetMethod('RunOfflineTicksFinalizer', $binding)
    $dummy = [object]::new()
    $offRet = $offFin.Invoke($null, @($dummy, [MissingMethodException]::new('GameTickMissing')))
    $errLogAfter = Get-Content -Raw -LiteralPath (Join-Path $tempRoot 'errors/mod.log')
    $noticeText = DoCall $feedType $null 'Read' @([Enum]::Parse($noticeLevel, 'Info'))
    Check ($null -eq $offRet -and $errLogAfter -match 'Suppressed RunOfflineTicks exception.*Game updated' -and $noticeText -match 'Offline catch-up stopped early') 'RunOfflineTicksFinalizer logs explained cause and posts HUD warning'

    $exMissing = DoCall $healthType $null 'ExplainException' @('Mining', [MissingMethodException]::new('x'))
    $exJson = DoCall $healthType $null 'ExplainException' @('Config', [System.Text.Json.JsonException]::new('bad json'))
    $exIo = DoCall $healthType $null 'ExplainException' @('Save', [IO.IOException]::new('locked'))
    Check ($exMissing -match 'Mod health' -and $exJson -match 'Settings file' -and $exIo -match 'permissions|another app') 'ExplainException maps MissingMethod, Json, and IO errors to plain-English hints'

    # Escalating backoff (10m -> 30m -> 2h), 12-pass strike reset, repeated warning & optional global safe stop
    DoCall $healthType $null 'ResetRuntimeState' @() | Out-Null
    DoCall $feedType $null 'Reset' @() | Out-Null
    $t0 = [DateTime]::new(2026, 12, 2, 12, 0, 0, [DateTimeKind]::Utc)
    $errEx = [InvalidOperationException]::new('boom')
    for ($n = 1; $n -le 5; $n++) { $tripped = [bool](DoCall $healthType $null 'Failure' @('MelvorBase:Mining', 'Mining', $errEx, $t0)) }
    $until1 = [DateTime](DoCall $healthType $null 'CooldownUntil' @('MelvorBase:Mining'))
    Check ($tripped -and [int][Math]::Round(($until1 - $t0).TotalMinutes) -eq 10) 'First suspension lasts 10 minutes'
    $null = DoCall $healthType $null 'SuspendedReason' @('MelvorBase:Mining', 'Mining', $t0.AddMinutes(11))
    $t1 = $t0.AddMinutes(11)
    for ($n = 1; $n -le 5; $n++) { $null = DoCall $healthType $null 'Failure' @('MelvorBase:Mining', 'Mining', $errEx, $t1) }
    $until2 = [DateTime](DoCall $healthType $null 'CooldownUntil' @('MelvorBase:Mining'))
    $warnNotes = DoCall $feedType $null 'Read' @([Enum]::Parse($noticeLevel, 'Warning'))
    Check ([int][Math]::Round(($until2 - $t1).TotalMinutes) -eq 30 -and $warnNotes -match 'Mining suspended 2x \(30 min backoff\)') 'Second suspension escalates to 30 min and posts repeated warning'
    $null = DoCall $healthType $null 'SuspendedReason' @('MelvorBase:Mining', 'Mining', $t1.AddMinutes(31))
    $t2 = $t1.AddMinutes(31)
    for ($n = 1; $n -le 5; $n++) { $null = DoCall $healthType $null 'Failure' @('MelvorBase:Mining', 'Mining', $errEx, $t2) }
    $until3 = [DateTime](DoCall $healthType $null 'CooldownUntil' @('MelvorBase:Mining'))
    Check ([int][Math]::Round(($until3 - $t2).TotalHours) -eq 2) 'Third suspension escalates to 2 hours'
    $null = DoCall $healthType $null 'SuspendedReason' @('MelvorBase:Mining', 'Mining', $t2.AddHours(3))
    for ($p = 1; $p -le 12; $p++) { DoCall $healthType $null 'Success' @('MelvorBase:Mining') | Out-Null }
    Check ([int](DoCall $healthType $null 'CurrentStrikes' @('MelvorBase:Mining')) -eq 0) '12 clean passes reset escalation strikes'

    $storeType = ModType 'AutomationConfigStore'
    $settingsObj = $storeType.GetProperty('Settings', $binding).GetValue($null)
    $oldPauseOpt = [bool]$settingsObj.PauseAutomationOnRepeatedErrors
    $oldHandler = $healthType.GetProperty('GlobalSafeStopHandler', $binding).GetValue($null)
    try {
        $script:stopTriggered = ''
        $settingsObj.PauseAutomationOnRepeatedErrors = $true
        $healthType.GetProperty('GlobalSafeStopHandler', $binding).SetValue($null, [Action[string]]{ param($r) $script:stopTriggered = $r })
        DoCall $healthType $null 'ResetRuntimeState' @() | Out-Null
        foreach ($modPair in @(@('MelvorBase:Woodcutting','Woodcutting'), @('MelvorBase:Fishing','Fishing'), @('MelvorBase:Smithing','Smithing'))) {
            for ($n = 1; $n -le 5; $n++) { $null = DoCall $healthType $null 'Failure' @($modPair[0], $modPair[1], $errEx, $t2.AddMinutes(200)) }
        }
        $safeStopReason = [string]$healthType.GetProperty('GlobalSafeStopReason', $binding).GetValue($null)
        Check ((-not [string]::IsNullOrEmpty($safeStopReason)) -and $script:stopTriggered -eq $safeStopReason) 'Optional global safe stop fires when >=3 modules fail in window'
    }
    finally {
        $settingsObj.PauseAutomationOnRepeatedErrors = $oldPauseOpt
        $healthType.GetProperty('GlobalSafeStopHandler', $binding).SetValue($null, $oldHandler)
        DoCall $healthType $null 'ResetRuntimeState' @() | Out-Null
        DoCall $loggerType $null 'ResetForTest' @($null) | Out-Null
    }

    # Watchdog heartbeat gap + repeated stage latency spikes
    $wdType = ModType 'ModWatchdog'
    DoCall $wdType $null 'ResetSessionState' @() | Out-Null
    $wt = [DateTime]::new(2026, 12, 2, 15, 0, 0, [DateTimeKind]::Utc)
    DoCall $wdType $null 'RecordTick' @($wt, $true, $false) | Out-Null
    DoCall $wdType $null 'CheckExternalHeartbeat' @($wt.AddSeconds(25), $true, $true) | Out-Null
    Check ([int]$wdType.GetProperty('HeartbeatGapCount', $binding).GetValue($null) -eq 0) 'Watchdog does not false-alarm when game tree is paused'
    DoCall $wdType $null 'CheckExternalHeartbeat' @($wt.AddSeconds(25), $true, $false) | Out-Null
    Check ([int]$wdType.GetProperty('HeartbeatGapCount', $binding).GetValue($null) -eq 1) 'Watchdog flags >=15s active heartbeat stall'
    DoCall $wdType $null 'RecordStageTiming' @('plan', 30.0, $wt) | Out-Null
    DoCall $wdType $null 'RecordStageTiming' @('plan', 31.0, $wt.AddSeconds(10)) | Out-Null
    DoCall $wdType $null 'RecordStageTiming' @('plan', 32.0, $wt.AddSeconds(20)) | Out-Null
    Check ([int]$wdType.GetProperty('RepeatedSpikeAlerts', $binding).GetValue($null) -eq 1 -and ($wdType.GetProperty('LastModuleSpikeAlert', $binding).GetValue($null) -match 'plan took 32\.0 ms')) 'Watchdog alerts on >=3 step latency spikes >=25ms'

    # Verified SHA-256 backup + unreadable .sav flagging + 48+daily pruning
    $bFolder = Join-Path $tempRoot 'verified-backups'
    $userSrc = Join-Path $tempRoot 'fake-user'
    $savesSub = Join-Path $userSrc 'saves'
    New-Item -ItemType Directory -Path $savesSub -Force | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $savesSub 'corrupt.sav'), [byte[]]@(1, 2, 3, 4, 5))
    [IO.File]::WriteAllBytes((Join-Path $savesSub 'good.sav'), ([byte[]][System.Text.Encoding]::ASCII.GetBytes('MELVOR2VALID') + [byte[]]@(10, 20, 30)))
    # Backdate timestamp >3s so WriteVerified copies immediately on first attempt
    (Get-Item (Join-Path $savesSub 'corrupt.sav')).LastWriteTimeUtc = [DateTime]::UtcNow.AddMinutes(-2)
    (Get-Item (Join-Path $savesSub 'good.sav')).LastWriteTimeUtc = [DateTime]::UtcNow.AddMinutes(-2)
    $headerProp = $backupType.GetProperty('HeaderValidatorForTest', $binding)
    try {
        $headerProp.SetValue($null, [Func[byte[], System.ValueTuple[bool, string]]]{
            param([byte[]]$bytes)
            if ($bytes.Length -ge 12 -and [System.Text.Encoding]::ASCII.GetString($bytes, 0, 12) -eq 'MELVOR2VALID') {
                return [System.ValueTuple[bool, string]]::new($true, $null)
            }
            return [System.ValueTuple[bool, string]]::new($false, 'SaveHeader marked corrupt')
        })
        $okBackup = [bool](DoCall $backupType $null 'WriteVerified' @($bFolder, $userSrc, '{"test":true}', 'pre-test'))
    }
    finally {
        $headerProp.SetValue($null, $null)
    }
    $createdDir = Get-ChildItem -LiteralPath $bFolder -Directory | Where-Object { !$_.Name.StartsWith('.') } | Select-Object -First 1
    $manifestPath = Join-Path $createdDir.FullName 'backup-manifest.json'
    $bgType = ModType 'BackgroundStatus'
    $unreadableCount = [int]$bgType.GetProperty('UnreadableSaveCount', $binding).GetValue($null)
    $tmpDirs = Get-ChildItem -LiteralPath $bFolder -Directory | Where-Object { $_.Name.StartsWith('.tmp-') }
    $manifestJson = Get-Content -Raw -LiteralPath $manifestPath
    Check ($okBackup -and (Test-Path $manifestPath) -and $tmpDirs.Count -eq 0 -and $unreadableCount -eq 1 -and $manifestJson -match 'corrupt\.sav' -and $manifestJson -match 'good\.sav' -and $manifestJson -match 'sha256') 'Verified backup promotes atomically, writes SHA-256 manifest, and flags unreadable .sav'

    $sampleFolders = [System.Collections.Generic.List[string]]::new()
    for ($d = 1; $d -le 5; $d++) {
        for ($h = 0; $h -lt 12; $h++) {
            $sampleFolders.Add(("202611{0:D2}-{1:D2}0000" -f (10 + $d), $h))
        }
    }
    $sampleFolders.Add('.tmp-incomplete-9999')
    $pruneMethod = $backupType.GetMethod('SelectFoldersToPrune', $binding)
    $toPrune = @($pruneMethod.Invoke($null, [object[]]@([string[]]$sampleFolders.ToArray(), 48)))
    $retained = @($sampleFolders | Where-Object { !$_.StartsWith('.') -and $toPrune -notcontains $_ })
    Check ($retained -contains '20261111-110000' -and $retained -contains '20261112-000000' -and $retained.Count -eq 49 -and ($toPrune -notcontains '.tmp-incomplete-9999')) 'Pruning keeps 48 newest plus daily anchor outside rotation and ignores .tmp dirs'

    # Profile seeding/isolation + Schema v3 upgrade + repair notices + save failure banner
    $globalJsonPath = Join-Path $tempRoot 'Melvor2MultiSkillMod.automation.json'
    $charJsonPath = Join-Path $tempRoot 'profiles/Steam_aaa.json'
    New-Item -ItemType Directory -Path (Split-Path $charJsonPath) -Force | Out-Null
    Set-Content -LiteralPath $globalJsonPath -Encoding utf8 -Value '{"FocusSkillId":"MelvorBase:Mining","ProtectedGold":-250,"StallThresholdMinutes":999}'
    $loadedSettings = DoCall $storeType $null 'LoadFromPath' @($charJsonPath, $globalJsonPath)
    $notes = @($storeType.GetProperty('LastMigrationNotes', $binding).GetValue($null))
    $loadWarn = [string]$storeType.GetProperty('ConfigLoadWarning', $binding).GetValue($null)
    Check ($loadedSettings.SchemaVersion -eq 3 -and $loadedSettings.FocusSkillId -eq 'MelvorBase:Mining' -and $loadedSettings.ProtectedGold -eq 0 -and $loadedSettings.StallThresholdMinutes -eq 120 -and ($notes -join '|') -match 'Upgraded settings schema v0 -> v3' -and $loadWarn -match 'Protected GP') 'Profile falls back to global config, upgrades schema v0->v3, and surfaces field repairs'

    $profilesDir = Join-Path (Join-Path $project 'build') 'profiles'
    $profilesPreExisted = Test-Path -LiteralPath $profilesDir
    $blockingDir = Join-Path $profilesDir 'sec5_save_fail_test.json'
    try {
        New-Item -ItemType Directory -Path $blockingDir -Force | Out-Null
        DoCall $storeType $null 'LoadProfileForKey' @('sec5_save_fail_test', 'Readonly Char') | Out-Null
        DoCall $storeType $null 'Save' @() | Out-Null
        $saveWarn = [string]$storeType.GetProperty('ConfigSaveWarning', $binding).GetValue($null)
        Check ((-not [string]::IsNullOrEmpty($saveWarn)) -and [string]$storeType.GetProperty('ActiveProfileLabel', $binding).GetValue($null) -eq 'Readonly Char') 'Active profile tracks character label and sets HUD ConfigSaveWarning on write failure'
    }
    finally {
        DoCall $storeType $null 'UnloadSaveProfile' @() | Out-Null
        if (Test-Path -LiteralPath $blockingDir) { Remove-Item -LiteralPath $blockingDir -Recurse -Force -ErrorAction SilentlyContinue }
        $tmpArtifact = "$blockingDir.tmp"
        if (Test-Path -LiteralPath $tmpArtifact) { Remove-Item -LiteralPath $tmpArtifact -Force -ErrorAction SilentlyContinue }
        if (!$profilesPreExisted -and (Test-Path -LiteralPath $profilesDir) -and (Get-ChildItem -LiteralPath $profilesDir).Count -eq 0) {
            Remove-Item -LiteralPath $profilesDir -Force -ErrorAction SilentlyContinue
        }
    }

    $corruptPath = Join-Path $tempRoot 'bad/automation.json'
    New-Item -ItemType Directory -Path (Split-Path $corruptPath) -Force | Out-Null
    Set-Content -LiteralPath $corruptPath -Encoding utf8 -Value '{not valid json'
    $null = DoCall $storeType $null 'LoadFromPath' @($corruptPath, $null)
    $corruptBackups = @(Get-ChildItem -LiteralPath (Split-Path $corruptPath) -Filter 'automation.corrupt-*.json')
    $deferFlag = [bool]$storeType.GetProperty('DeferAutoOverwrite', $binding).GetValue($null)
    $corruptWarn = [string]$storeType.GetProperty('ConfigLoadWarning', $binding).GetValue($null)
    Check ($corruptBackups.Count -eq 1 -and $deferFlag -and $corruptWarn -match 'corrupt') 'Corrupt JSON backs up original and sets warning + DeferAutoOverwrite'

    # Harmony overlap detection via Harmony.GetPatchInfo
    if (-not ('CheckSection5Stubs' -as [type])) {
        Add-Type -TypeDefinition 'public static class CheckSection5Stubs { public static bool NoopPrefix() => true; }'
    }
    $targetMethod = $wdType.GetMethod('ResetSessionState', $binding)
    $harmonyType = $harmonyAsm.GetType('HarmonyLib.Harmony', $true)
    $hmType = $harmonyAsm.GetType('HarmonyLib.HarmonyMethod', $true)
    $hOwn = [Activator]::CreateInstance($harmonyType, 'com.local.melvor2.multiskill.test')
    $hOther = [Activator]::CreateInstance($harmonyType, 'other.mod.overlap.test')
    $noopMethod = [CheckSection5Stubs].GetMethod('NoopPrefix', [Reflection.BindingFlags]'Public,Static')
    $extraType = [System.ValueTuple[Reflection.MethodBase, string]]
    $listType = [System.Collections.Generic.List`1].MakeGenericType($extraType)
    $extraList = [Activator]::CreateInstance($listType)
    try {
        $hm = [Activator]::CreateInstance($hmType, $noopMethod)
        $patchMeth = $harmonyType.GetMethods() | Where-Object { $_.Name -eq 'Patch' -and $_.GetParameters().Count -ge 4 } | Select-Object -First 1
        [void]$patchMeth.Invoke($hOwn, @($targetMethod, $hm, $null, $null, $null))
        [void]$patchMeth.Invoke($hOther, @($targetMethod, $hm, $null, $null, $null))
        $itemTuple = [Activator]::CreateInstance($extraType, @([Reflection.MethodBase]$targetMethod, 'ModWatchdog.ResetSessionState'))
        $extraList.Add($itemTuple) | Out-Null
        $detectMethod = $healthType.GetMethod('DetectHarmonyOverlaps', $binding)
        $overlaps = @($detectMethod.Invoke($null, [object[]]@('com.local.melvor2.multiskill.test', $extraList)))
        Check ($overlaps.Count -eq 1 -and $overlaps[0].Owners -match 'other\.mod\.overlap\.test') 'DetectHarmonyOverlaps identifies competing Harmony mod owner via GetPatchInfo'
    }
    finally {
        $unpatchAll = $harmonyType.GetMethod('UnpatchAll', [Type[]]@([string]))
        try { $unpatchAll.Invoke($hOwn, @('com.local.melvor2.multiskill.test')) | Out-Null } catch {}
        try { $unpatchAll.Invoke($hOther, @('other.mod.overlap.test')) | Out-Null } catch {}
        $overlapsField = $healthType.GetField('Overlaps', $binding).GetValue($null)
        $overlapsField.Clear()
    }

    # Centralized GameIds table + Reduced Safe Mode enforcement
    $idsType = ModType 'GameIds'
    $entries = @($idsType.GetField('CheckedEntries', $binding).GetValue($null))
    Check ($entries.Count -ge 40 -and ($entries | Where-Object { $_.IdOrLocalId -eq 'MelvorBase:Attack' }) -and ($entries | Where-Object { $_.IdOrLocalId -eq 'GoldPieces' }) -and ($entries | Where-Object { $_.IdOrLocalId -eq 'Weapon' })) 'GameIds central table tracks all skill/currency/slot IDs'
    $verType = ModType 'ModVersion'
    $budgetType = ModType 'AutomationBudget'
    try {
        $verType.GetProperty('ForceReducedSafeModeForTest', $binding).SetValue($null, [Nullable[bool]]$true)
        Check ([bool]$verType.GetProperty('ReducedSafeMode', $binding).GetValue($null) `
            -and [long](DoCall $budgetType $null 'Available' @('MelvorBase:Smithing', 1000000L, 0L, $false, $false)) -eq 0L) 'ReducedSafeMode zeros spendable automation GP budget'
    }
    finally {
        $verType.GetProperty('ForceReducedSafeModeForTest', $binding).SetValue($null, [Nullable[bool]]$null)
    }

    "TOTAL $count/$count passed"
}
finally {
    if (Test-Path -LiteralPath $tempRoot) {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
