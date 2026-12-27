param([string]$ProjectRoot = '.')
. (Join-Path $PSScriptRoot 'SourceText.ps1')
$ErrorActionPreference = 'Stop'

$source = Get-SourceText $ProjectRoot 'SkillAutomationHandlers'
$first = $source.IndexOf('        internal static IEnumerable<(Item Item, int Quantity)> GetCraftingItemCosts')
if ($first -lt 0) { $first = $source.IndexOf('        private static IEnumerable<(Item Item, int Quantity)> GetCraftingItemCosts') }
$baseline = $first -lt 0
if ($baseline) { $first = $source.IndexOf('        private static void StartCraftingTarget<') }
$end = $source.IndexOf('        private static TActive? ResolveCraftingPrerequisite<', $first)
if ($first -lt 0 -or $end -le $first) { throw 'Could not find the crafting methods.' }

$template = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'CraftingFixture.template') -Raw
$methods = $source.Substring($first, $end - $first)
$helperStart = $methods.IndexOf('        private static bool IsTreeMidCut(')
if ($helperStart -lt 0) { $helperStart = $methods.IndexOf('        internal static void FinishHelperAction(') }
if ($helperStart -ge 0) {
    $helperEnd = $methods.IndexOf('        private static void StopUnaffordableCraft<', $helperStart)
    $methods = $methods.Remove($helperStart, $helperEnd - $helperStart)
}
$fixture = $template.Replace('// PRODUCTION_METHODS', $methods)
$plan = 'StartCraftingTarget(Context, Action, target, category, forceSwitch: force);'
$pause = 'StopUnaffordableCraft(Context, Action);'
if ($baseline) {
    $plan = 'StartCraftingTarget(Context, Action, target, category, target.Ingredients, forceSwitch: force);'
    $pause = ''
}
$fixture = $fixture.Replace('// PLAN_CALL', $plan).Replace('// PAUSE_CALL', $pause)
Add-Type -TypeDefinition $fixture
exit [CraftingTests]::Run()
