# Reads a source area that is split across partial files, in the original order, so text checks see one stream.
$script:SourceParts = @{
    'SkillAutomationHandlers' = @('SkillAutomationHandlers.cs', 'SkillAutomationHandlers.AutoContext.cs',
        'SkillAutomationHandlers.Gathering.cs', 'SkillAutomationHandlers.Crafting.cs', 'SkillAutomationHandlers.Activities.cs',
        'SkillAutomationHandlers.Passive.cs', 'SkillAutomationHandlers.Combat.cs')
    'SkillFocusAndGear' = @('SkillFocusAndGear.cs', 'SkillFocusAndGear.StaticGameCache.cs', 'SkillFocusAndGear.SkillGearManager.cs',
        'SkillFocusAndGear.FocusSupplyPlanner.cs', 'SkillFocusAndGear.AutoSellPlanner.cs')
}
function Get-SourceText([string]$Root, [string]$Name) {
    $src = Join-Path $Root 'src'
    $parts = if ($script:SourceParts.ContainsKey($Name)) { $script:SourceParts[$Name] } else { @("$Name.cs") }
    ($parts | ForEach-Object { Get-Content -Raw -LiteralPath (Join-Path $src $_) }) -join "`n"
}
