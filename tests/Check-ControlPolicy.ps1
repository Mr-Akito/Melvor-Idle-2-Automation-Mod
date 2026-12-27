param([string]$ProjectRoot = '.')
$ErrorActionPreference = 'Stop'
$source = Get-Content -Raw -LiteralPath (Join-Path $ProjectRoot 'src/AutomationPolicy.cs')
$head = $source.IndexOf('    internal enum FocusOrder')
$tail = $source.IndexOf('    internal static class AutomationBudget', $head)
$policy = $source.Substring($head, $tail - $head)
$fixture = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
{POLICY}
public static class ControlChecks
{
    private static int total, failed;

    private static void Check(string label, bool result)
    {
        total++;
        if (!result) failed++;
        Console.WriteLine((result ? "PASS " : "FAIL ") + label);
    }

    public static int Run()
    {
        Check("Prefer upgrades selects a runnable purchase or supply route",
            FocusPolicy.Choose(FocusOrder.PreferUpgrades, true, true, true, true) == FocusWork.Upgrades);
        Check("Prefer upgrades falls back to runnable tasks when the upgrade is blocked",
            FocusPolicy.Choose(FocusOrder.PreferUpgrades, true, false, true, true) == FocusWork.Tasks);
        Check("Prefer tasks selects the runnable task",
            FocusPolicy.Choose(FocusOrder.PreferTasks, true, true, true, true) == FocusWork.Tasks);
        Check("Prefer tasks falls back to an upgrade when the task is blocked",
            FocusPolicy.Choose(FocusOrder.PreferTasks, true, true, true, false) == FocusWork.Upgrades);
        Check("All upgrades first waits even when a task could run",
            FocusPolicy.Choose(FocusOrder.AllUpgradesThenTasks, true, false, true, true) == FocusWork.Upgrades);
        Check("All upgrades first advances after eligible upgrades finish",
            FocusPolicy.Choose(FocusOrder.AllUpgradesThenTasks, false, false, true, true) == FocusWork.Tasks);
        Check("All tasks first waits even when an upgrade is affordable",
            FocusPolicy.Choose(FocusOrder.AllTasksThenUpgrades, true, true, true, false) == FocusWork.Tasks);
        Check("All tasks first advances after eligible tasks finish",
            FocusPolicy.Choose(FocusOrder.AllTasksThenUpgrades, true, true, false, false) == FocusWork.Upgrades);
        Check("Both strict policies idle in the task lane without objectives",
            FocusPolicy.Choose(FocusOrder.AllTasksThenUpgrades, false, false, false, false) == FocusWork.Tasks
            && FocusPolicy.Choose(FocusOrder.AllUpgradesThenTasks, false, false, false, false) == FocusWork.Tasks);
        Check("Each focus order has its own label",
            new HashSet<string>(Array.ConvertAll(Enum.GetValues<FocusOrder>(), FocusPolicy.Label)).Count == 4);
        Check("Independent ranch maintenance and supply gathering default on",
            new RanchingControls().Repair && new RanchingControls().SourceRepairMaterials);
        Check("The independent ranch gold switch preserves the existing default",
            new RanchingControls().AllowGold);
        Check("Passive expansion defaults to opt-in",
            !new FarmingControls().BuyPlots && !new RanchingControls().BuyLand && !new RanchingControls().BuyAnimals);
        Console.WriteLine($"TOTAL {total-failed}/{total} passed");
        return failed;
    }
}
'@
Add-Type -TypeDefinition ("#nullable enable" + [Environment]::NewLine + $fixture.Replace('{POLICY}', $policy))
exit [ControlChecks]::Run()

