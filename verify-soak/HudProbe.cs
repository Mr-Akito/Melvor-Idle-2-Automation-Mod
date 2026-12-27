using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Godot;
using Godot.NativeInterop;

[assembly: AssemblyHasScripts(new Type[] { typeof(HudProbe) })]

// Long-session soak: loads the real game with a copied save and the player's own automation settings, then runs
// the mod's automation pass every simulated 250 ms while the native game advances by the same amount.
// Reports pass timing, planner rebuilds, action switches and retained managed memory at checkpoints.
// Usage: godot --path <soak> -- moddir=<folder with Melvor2MultiSkillMod.dll> hours=<n> gameroot=<steam dir> save=<file>
[ScriptPath("res://HudProbe.cs")]
public sealed partial class HudProbe : Node
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly System.Collections.Generic.Dictionary<string,string> _lastTraces = new();
    private static string _lastFoodLine = "";
    private static string _lastHpLine = "";
    private static object Call(object item, string name, params object[] args) => item.GetType().GetMethods(Members).First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(item, args)!;
    private static object Get(object item, string name) => item.GetType().GetProperty(name, Members).GetValue(item);

    public override void _Ready()
    {
        try
        {
            var args = OS.GetCmdlineUserArgs().Select(a => a.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
            string gameRoot = args["gameroot"];
            string gameData = Path.Combine(gameRoot, "data_GamesByMalcs.Melvor2_windows_x86_64");
            string modDir = args["moddir"];
            double hours = double.Parse((args.TryGetValue("hours", out var h) ? h : "2"), System.Globalization.CultureInfo.InvariantCulture);
            AssemblyLoadContext.Default.Resolving += (context, name) =>
            {
                if (name.Name == "GodotSharp") return typeof(Node).Assembly;
                if (name.Name == "0Harmony") { string gp = Path.Combine(gameRoot, "Melvor2Mods", "0Harmony.dll"); return context.LoadFromAssemblyPath(File.Exists(gp) ? gp : Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "deps", "0Harmony.dll"))); }
                var path = Path.Combine(gameData, name.Name + ".dll");
                return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
            };
            var bin = Assembly.LoadFrom(Path.Combine(gameData, "GamesByMalcs.Melvor2.dll"));
            int packOffset = int.TryParse(System.Environment.GetEnvironmentVariable("MELVOR2_PCK_OFFSET"), out int value)
                ? value : 109411328;
            if (!ProjectSettings.LoadResourcePack(Path.Combine(gameRoot, "Melvor2.exe"), false, packOffset))
                throw new Exception("Native package could not be mounted.");
            var game = Activator.CreateInstance(bin.GetType("GamesByMalcs.Melvor2.Game", true));
            game.GetType().GetMethod("LoadForSave", Members).Invoke(game, null);
            using (var input = File.OpenRead(args["save"]))
                bin.GetType("GamesByMalcs.Melvor2.Saves.SaveManager").GetMethod("LoadGameStateFromStream", Members).Invoke(null, new object[] { input, game });
            var mod = Assembly.LoadFrom(Path.Combine(modDir, "Melvor2MultiSkillMod.dll"));
            Type Mod(string name) => mod.GetTypes().Single(t => t.Name == name);
            Mod("ModController").GetMethod("Attach", Members).Invoke(null, new object[] { bin, modDir });
            if (args.TryGetValue("profile", out var profileKey))
            {
                // The headless harness never resolves the character, so load that character's settings explicitly.
                var storeP = Mod("AutomationConfigStore");
                storeP.GetMethod("LoadProfileForKey", Members)!.Invoke(null, new object?[] { profileKey, "soak" });
                var stP = storeP.GetProperty("Settings", Members)!.GetValue(null)!;
                System.Console.WriteLine($"SOAK profile={storeP.GetProperty("ActiveProfileKey", Members)?.GetValue(null)} focus={Get(stP, "FocusSkillId")} restockFood={Get(stP, "RestockHealingFood")} automation={Get(stP, "AutomationEnabled")}");
            }

            if (args.TryGetValue("testfocus", out var testFocus))
            {
                var cfg = Mod("AutomationConfigStore").GetProperty("Settings", Members).GetValue(null);
                cfg.GetType().GetProperty("FocusSkillId", Members).SetValue(cfg, testFocus == "none" ? null : testFocus);
                System.Console.WriteLine("TEST fixture focus override: " + testFocus);
            }
            var propagate = game.GetType().GetMethod("PropagateTick", Members);
            var constants = bin.GetTypes().First(t => t.Name == "Constants" && t.GetProperty("TickInterval", Members) != null);
            object interval = constants.GetProperty("TickInterval", Members).GetValue(null);
            System.Console.WriteLine($"SOAK PropagateTick({string.Join(", ", propagate.GetParameters().Select(p => p.ParameterType.Name))}) interval={interval}");
            double intervalMs = interval switch { TimeSpan t => t.TotalMilliseconds, double d => d, float f => f, int i => i, long l => l, _ => 50 };
            int ticksPerPass = Math.Max(1, (int)Math.Round(250 / intervalMs));
            object tickArg = propagate.GetParameters().Length == 1 ? interval : null;

            if (args.ContainsKey("profile")) Profiler.Install(mod, gameRoot);
            var engine = Mod("SkillAutomationEngine");
            var tickSlice = engine.GetMethod("TickSlice", Members);
            var cacheGet = Mod("StaticGameCache").GetMethod("Get", Members);
            var cache = cacheGet.Invoke(null, new[] { game });
            var gearFixture = args.ContainsKey("gearrecovery") ? UnequipSkillGear(mod, cache) : null;
            bool miningGear = args.ContainsKey("mininggear");
            if (miningGear) CheckMiningGear(mod, cache, false);
            bool combatDeathProbe = args.ContainsKey("combatdeath");
            bool slayerFocused = testFocus == "MelvorBase:Slayer";
            object combat = combatDeathProbe ? Get(game, "Combat") : null;
            object combatAction = combatDeathProbe ? Get(combat, "Action") : null;
            object combatHealth = combatDeathProbe ? Get(Get(combat, "Player"), "Health") : null;
            object combatAreas = combatDeathProbe ? Get(combat, "Areas") : null;
            object deathRecords = combatDeathProbe ? Get(cache, "CombatDeaths") : null;
            object fatalEnemy = null;
            bool restarted = false;
            var switchProp = cache.GetType().GetProperty("SwitchCount", Members);
            var perf = mod.GetTypes().FirstOrDefault(t => t.Name == "PerfMonitor");
            var plansProp = perf?.GetProperty("PlanRebuilds", Members);

            // Run the mod's timings (commit locks, holds, cooldowns) on simulated time when it supports that.
            var simStart = DateTime.UtcNow; int simPass = 0;
            var clock = mod.GetTypes().FirstOrDefault(t => t.Name == "ModClock")?.GetProperty("Source", Members);
            clock?.SetValue(null, (Func<DateTime>)(() => simStart.AddSeconds(simPass * 0.25)));
            System.Console.WriteLine("SOAK clock=" + (clock != null ? "simulated" : "wall"));
            bool live = args.ContainsKey("live") && clock == null;
            var timeProps = new[] { "LastGearEvalUtc", "LastCombatEquipUtc", "LastCombatDecisionUtc", "LastAutoSellUtc",
                "LastFarmingRunUtc", "LastRanchingRunUtc", "LastPrayerRefillUtc", "LastPrayerSupportUtc" }
                .Select(n => cache.GetType().GetProperty(n, Members)).Where(p => p != null).ToArray();
            var toolbeltChecks = (IDictionary)cache.GetType().GetProperty("LastToolbeltCheck", Members).GetValue(cache);
            int equipChanges = 0;
            var equipment = Get(Get(game, "Combat"), "Equipment");
            foreach (var ev in new[] { "ItemEquipped", "ItemUnequipped" })
            {
                var info = equipment.GetType().GetEvent(ev, Members);
                var handler = Delegate.CreateDelegate(info.EventHandlerType, typeof(EquipCounter).GetMethod("On"));
                info.AddEventHandler(equipment, handler);
            }
            int passes = (int)(hours * 3600 * 4);
            int checkpoint = 1200; // every 5 simulated minutes
            var sw = new Stopwatch();
            double total = 0, max = 0; int slow = 0;
            var passTimes = new double[checkpoint];
            bool offlineReturnProbe = args.ContainsKey("offlinereturn");
            if (offlineReturnProbe)
            {
                Mod("OfflineSummary").GetMethod("Begin", Members).Invoke(null, new object[] { game, 90.0 });
                Mod("OfflineSummary").GetMethod("End", Members).Invoke(null, new object[] { game, 90.0 });
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long startHeap = GC.GetTotalMemory(true);
            long startPlans = plansProp != null ? Convert.ToInt64(plansProp.GetValue(null)) : 0;
            string XpLine() => string.Join(" ", ((IEnumerable)game.GetType().GetProperty("Entities", Members).GetValue(game).GetType().GetMethod("GetAllObjects", Type.EmptyTypes).Invoke(game.GetType().GetProperty("Entities", Members).GetValue(game), null)).Cast<object>()
                .Select(e => (e, x: e.GetType().GetProperty("Experience")?.GetValue(e))).Where(t => t.x != null)
                .Select(t => t.e.GetType().GetProperty("LocalId").GetValue(t.e) + "=" + Convert.ToDouble(t.x.GetType().GetProperty("Xp")?.GetValue(t.x) ?? 0).ToString("F0")));
            // Wallet GP plus the sale value of everything in the bank, to compare how profitable two versions' choices are.
            string ValueLine()
            {
                var bankE = Get(game, "Bank"); long gp = Convert.ToInt64(Call(Get(bankE, "Wallet"), "GetQuantity", Get(cache, "GoldCurrency"))); double items = 0;
                foreach (var stack in ((IEnumerable)Get(Get(bankE, "Inventory"), "Stacks")).Cast<object>())
                    if (Get(stack, "Item") is { } it && Get(it, "SellsFor") is { } price && (string)Get(Get(price, "Currency"), "LocalId") == "GoldPieces")
                        items += Convert.ToDouble(Get(price, "Quantity")) * Convert.ToDouble(Get(stack, "Quantity"));
                return $"gp={gp} items={items:F0} total={gp + items:F0}";
            }
            Dictionary<string, (string Name, double Qty, double Price)> Stocks()
            {
                var d = new Dictionary<string, (string, double, double)>();
                foreach (var stack in ((IEnumerable)Get(Get(Get(game, "Bank"), "Inventory"), "Stacks")).Cast<object>())
                    if (Get(stack, "Item") is { } it && Get(it, "SellsFor") is { } price)
                    { string id = (string)Get(it, "Id"); d.TryGetValue(id, out var had); d[id] = ((string)Get(it, "LocalId"), had.Item2 + Convert.ToDouble(Get(stack, "Quantity")), Convert.ToDouble(Get(price, "Quantity"))); }
                return d;
            }
            // burn=<n>: use up n rolls of every action's random generator first, so repeated runs are independent samples.
            if (args.TryGetValue("burn", out var burnText))
            {
                int burned = 0;
                foreach (var act in ((IEnumerable)Get(Get(game, "ActionManager"), "Actions")).Cast<object>())
                    if (act.GetType().GetProperty("RNG", Members)?.GetValue(act) is { } rng && rng.GetType().GetMethods(Members).FirstOrDefault(m => m.Name == "NextDouble" && m.GetParameters().Length == 2) is { } roll)
                    { for (int b = 0; b < int.Parse(burnText); b++) roll.Invoke(rng, new object[] { 0.0, 1.0 }); burned++; }
                System.Console.WriteLine($"SOAK burned {burnText} rolls on {burned} generators");
            }
            var stockBefore = Stocks();
            System.Console.WriteLine("VALUESTART " + ValueLine());
            int catches = 0, attempts = 0;
            foreach (var animal in ((IDictionary)Get(Get(Get(cache, "Hunting"), "Action"), "Animals")).Values.Cast<object>())
            {
                Counters.Hook(animal, "AnimalTrapped", () => catches++);
                Counters.Hook(animal, "TrapFailCountChanged", () => attempts++);
            }
            System.Console.WriteLine("XPSTART " + XpLine());
            System.Console.WriteLine($"SOAK start heap={startHeap / 1048576.0:F1}MB passes={passes} ticksPerPass={ticksPerPass}");
            for (int n = 1; n <= passes; n++)
            {
                simPass = n;
                if (combatDeathProbe && n == 8)
                {
                    fatalEnemy = Get(Get(combat, "Enemy"), "Enemy");
                    if (!(bool)Get(combatAction, "IsStarted") || fatalEnemy == null || (string)Get(fatalEnemy, "LocalId") != "Bee")
                        throw new InvalidOperationException("Combat recovery fixture must load the pre-death Bee fight.");
                    // The next native tick triggers the actual death, equipment loss and action stop.
                    Call(combatHealth, "Set", 0);
                }
                for (int t = 0; t < ticksPerPass; t++)
                    propagate.Invoke(game, tickArg == null ? null : new[] { tickArg });
                if (live && n % 8 == 0)
                {
                    // Real play runs these time-throttled checks every ~2 s; the fast soak otherwise almost never does.
                    foreach (var p in timeProps) p.SetValue(cache, DateTime.MinValue);
                    toolbeltChecks.Clear();
                }
                if (n == 2 && (args.ContainsKey("gold") || args.ContainsKey("spendall")))
                {
                    // Spending soak: more GP and every automatic spending switch on, to exercise each GP path.
                    var goldC0 = Get(cache, "GoldCurrency"); var wallet0 = Get(Get(game, "Bank"), "Wallet");
                    if (args.TryGetValue("gold", out var goldArg)) Call(wallet0, "AddQuantity", goldC0, long.Parse(goldArg) - (long)Call(wallet0, "GetQuantity", goldC0));
                    if (args.ContainsKey("spendall"))
                    {
                        var st0 = Mod("AutomationConfigStore").GetProperty("Settings", Members).GetValue(null);
                        foreach (var name in new[] { "BuyThievingDistractions", "BuildAgilityShortcuts", "RunPaidAgilityCourses", "AutoBuyBankSpace", "AllowReservedGoldForNeededItems", "FocusShopUpgrades" })
                            st0.GetType().GetProperty(name, Members)?.SetValue(st0, true);
                        st0.GetType().GetProperty("ProtectedGold", Members)?.SetValue(st0, 0L);
                    }
                    System.Console.WriteLine($"SOAK spending setup gold={Call(wallet0, "GetQuantity", goldC0)} spendall={args.ContainsKey("spendall")}");
                }
                sw.Restart();
                tickSlice.Invoke(null, new object[] { game, true, false, n % 3 == 0 });
                sw.Stop();
                if (offlineReturnProbe && n == 1)
                {
                    long skills = Profiler.Count("SkillAutomationEngine.RunSingleNonCombat");
                    long combatPasses = Profiler.Count("SkillAutomationHandlers.HandleCombat");
                    System.Console.WriteLine($"OFFLINE RETURN first pass {sw.Elapsed.TotalMilliseconds:F1}ms, {skills} non-combat handlers, {combatPasses} combat handlers");
                    if (skills != 0 || combatPasses != 1 || Get(cache, "OfflineReturnSummary") is not string summary || summary.Length == 0)
                        throw new InvalidOperationException("Offline return must deliver its summary and review combat before processing background skills.");
                }
                if (offlineReturnProbe && n == 2)
                {
                    long skills = Profiler.Count("SkillAutomationEngine.RunSingleNonCombat");
                    if (skills is < 1 or > 6)
                        throw new InvalidOperationException("Background skills must resume in the next normal automation slice.");
                    System.Console.WriteLine("PASS | Offline return preserves its report and reviews combat immediately. Background work resumes on the next slice.");
                }
                if (fatalEnemy != null && ((IDictionary)deathRecords).Contains(fatalEnemy) && n <= 120)
                {
                    var target = Get(combatAreas, "SelectedEnemy");
                    if ((bool)Get(combatAction, "IsStarted"))
                    {
                        if (target == null || target == fatalEnemy)
                            throw new InvalidOperationException("Combat recovery must avoid the fatal enemy on cooldown.");
                        if (!restarted)
                            System.Console.WriteLine($"COMBAT RECOVERY started {Get(target, "LocalId")} at {n * 0.25:F2}s");
                        restarted = true;
                    }
                    if (n == 120)
                    {
                        var settings = Mod("AutomationConfigStore").GetProperty("Settings", Members).GetValue(null);
                        if (!(bool)Get(settings, "UseSlayerContracts") || (string)Get(settings, "CombatTrainingSkillId") != "MelvorBase:Defence")
                            throw new InvalidOperationException("Combat recovery changed the selected skill or Slayer toggle.");
                        if (restarted == slayerFocused)
                            throw new InvalidOperationException(slayerFocused ? "Explicit Slayer focus must wait for a valid contract."
                                : "Defence did not resume after death blocked the background Slayer contract.");
                        System.Console.WriteLine(slayerFocused ? "PASS | Slayer focus waits for a valid contract"
                            : "PASS | Defence resumes against a safe enemy with Slayer contracts still enabled");
                    }
                }
                if (combatDeathProbe && n == 120 && !((IDictionary)deathRecords).Contains(fatalEnemy))
                    throw new InvalidOperationException("The native death did not register during the combat recovery probe.");
                double ms = sw.Elapsed.TotalMilliseconds;
                total += ms; if (ms > max) max = ms; if (ms >= 8) slow++;
                passTimes[(n - 1) % checkpoint] = ms;
                if (args.TryGetValue("trace", out var traced) && n > (int)(double.Parse(args.TryGetValue("tracefrom", out var tf) ? tf : "0", System.Globalization.CultureInfo.InvariantCulture) * 14400))
                {
                    foreach (var x in ((IEnumerable)engine.GetProperty("Snapshot", Members).GetValue(null)).Cast<object>())
                    {
                        string lid = (string)Get(x, "LocalId");
                        if (traced != "all" && lid != traced) continue;
                        string st = Get(x, "Status")?.ToString() ?? "";
                        if (!_lastTraces.TryGetValue(lid, out var prevSt) || st != prevSt) { System.Console.WriteLine($"TRACE t={n * 0.25:F2}s {lid}: {st}"); _lastTraces[lid] = st; if (args.ContainsKey("whywait") && st.StartsWith("Waiting")) WhyWait(mod, game, cache); }
                    }
                }
                if (args.ContainsKey("helperwatch") && (n == 4 || n % 240 == 0))
                {
                    var ov = (IDictionary)Get(cache, "CachedFocusOverrides");
                    var own = (IDictionary)Get(cache, "FocusOwnPriorityTargets");
                    var inv = Get(Get(game, "Bank"), "Inventory");
                    var items = (IDictionary)Get(cache, "ItemByLocalId");
                    string qty(string id) => items.Contains(id) ? Call(inv, "GetQuantity", items[id]).ToString() : "?";
                    string o = string.Join(",", own.Keys.Cast<object>().Select(k => Get(k,"LocalId") + "=" + own[k]));
                    string req = string.Join(",", ov.Keys.Cast<object>().Where(k => k.ToString().Contains("Smithing") || k.ToString().Contains("Mining")).Select(k => k + ":" + Get(ov[k],"ActionName") + " ready=" + Get(ov[k],"Ready") + " objective=" + Get(ov[k],"Objective") + " target=" + Get(ov[k],"TargetQuantity")));
                    string status = string.Join(" | ", ((IEnumerable)engine.GetProperty("Snapshot", Members).GetValue(null)).Cast<object>().Where(x => new[]{"Mining","Smithing"}.Contains((string)Get(x,"LocalId"))).Select(x => Get(x,"LocalId") + ":" + Get(x,"Status")));
                    System.Console.WriteLine($"HELPERWATCH t={n * .25:F2}s coal={qty("Coal")} adamantite={qty("AdamantiteOre")} bars={qty("AdamantiteBar")} own[{o}] req[{req}] {status}");
                }
                if (args.ContainsKey("foodwatch") && n % 40 == 0)
                {
                    var lkF = (IDictionary)Get(cache, "ItemByLocalId"); var invF = Get(Get(game, "Bank"), "Inventory");
                    string QF(string id) => lkF.Contains(id) ? invF.GetType().GetMethod("GetQuantity").Invoke(invF, new[] { lkF[id] }).ToString() : "?";
                    var ovF = (IDictionary)Get(cache, "CachedFocusOverrides");
                    string ovs = string.Join(",", ovF.Keys.Cast<object>().Where(k => k.ToString()!.Contains("Fishing") || k.ToString()!.Contains("Cooking")).Select(k => k.ToString()!.Split(':')[^1] + "->" + Get(ovF[k], "ActionName") + "[" + Get(ovF[k], "Objective") + "]"));
                    var hpF = Get(Get(Get(game, "Combat"), "Player"), "Health");
                    string sts = string.Join(" | ", ((IEnumerable)engine.GetProperty("Snapshot", Members).GetValue(null)).Cast<object>().Where(x => new[] { "Fishing", "Cooking", "Attack", "Agility", "Thieving" }.Contains((string)Get(x, "LocalId"))).Select(x => Get(x, "LocalId") + ":" + Get(x, "Status")));
                    string lineF = $"note[{cache.GetType().GetProperty("FoodPlanNote")?.GetValue(cache)}] RawSeaBass={QF("RawSeaBass")} SeaBass={QF("SeaBass")} HP={Get(hpF, "Current")}/{Get(hpF, "Max")} ov[{ovs}] {sts}";
                    if (n == 400)
                    {
                        var ctxT = mod.GetTypes().Single(t => t.Name == "AutoContext");
                        var ctor = ctxT.GetConstructors(Members).First(c => c.GetParameters().Length > 2 && c.GetParameters()[0].ParameterType.Name == "StaticGameCache");
                        var cargs = ctor.GetParameters().Select((pp, i) => i == 0 ? cache : i == 1 ? (object?)true : pp.HasDefaultValue ? pp.DefaultValue : null).ToArray();
                        var ctx0 = ctor.Invoke(cargs);
                        var fsp = mod.GetTypes().Single(t => t.Name == "FocusSupplyPlanner");
                        var store = mod.GetTypes().Single(t => t.Name == "AutomationConfigStore");
                        var en = (Func<string, bool>)store.GetMethod("IsSkillEnabled", Members)!.CreateDelegate(typeof(Func<string, bool>));
                        var st = store.GetProperty("Settings", Members)!.GetValue(null)!;
                        string focus = (string)Get(st, "FocusSkillId");
                        var tr = fsp.GetMethod("SelectedCombatTraining", Members)!.Invoke(null, new object?[] { ctx0, focus, en });
                        var hs = fsp.GetMethod("HealingSkill", Members)!.Invoke(null, new object?[] { ctx0, focus, tr });
                        var ctl = store.GetMethod("Controls", Members)!.Invoke(null, new object[] { "MelvorBase:Attack" })!;
                        System.Console.WriteLine($"WHYFOOD focus={focus} training={(tr == null ? "null" : Get(tr, "Id"))} healing={hs ?? "null"} autoEat={Get(st, "AutoEatEnabled")} restock={Get(st, "RestockHealingFood")} chosen={Get(st, "CombatTrainingSkillId")} attackEnabled={en("MelvorBase:Attack")} attackAutoEat={Get(ctl, "AutoEat")} canRun={store.GetMethod("CanRunIndependently", Members)!.Invoke(null, new object[] { "MelvorBase:Attack" })}");
                    }
                    if (lineF != _lastFoodLine) System.Console.WriteLine($"FOOD t={n * 0.25:F0}s {lineF}");
                    _lastFoodLine = lineF;
                }
                if (args.TryGetValue("whyat", out var whyAt) && n == (int)(double.Parse(whyAt, System.Globalization.CultureInfo.InvariantCulture) * 4)) WhyWait(mod, game, cache);
                if (args.ContainsKey("hp") && (n % 40 == 0 || n <= 200))
                {
                    var cbtH = Get(game, "Combat"); var hpH = Get(Get(cbtH, "Player"), "Health");
                    if (n == 40) System.Console.WriteLine("HPMEMBERS " + string.Join(",", hpH.GetType().GetProperties(Members).Select(pp => pp.Name)) + " | COMBAT " + string.Join(",", cbtH.GetType().GetProperties(Members).Select(pp => pp.Name)));
                    object? cur = null; foreach (var nm in new[] { "Current", "Value", "Amount", "Health" }) { var pi = hpH.GetType().GetProperty(nm, Members); if (pi != null) { cur = pi.GetValue(hpH); break; } }
                    string enemyH = "?"; try { var en = Get(cbtH, "Enemy"); enemyH = string.Join(",", en.GetType().GetProperties(Members).Where(pp => pp.Name is "Monster" or "CurrentMonster" or "Entity").Select(pp => { var v = pp.GetValue(en); return pp.Name + "=" + (v == null ? "null" : v.GetType().GetProperty("LocalId", Members)?.GetValue(v) ?? v); })) + " ehp=" + Get(Get(en, "Health"), "Current"); } catch (Exception ex) { enemyH = ex.GetType().Name; }
                    string line = $"{cur}/{Get(hpH, "Max")} enemy[{enemyH}]";
                    if (n % 40 == 0 || line != _lastHpLine) System.Console.WriteLine($"HP t={n * 0.25:F2}s {line}");
                    _lastHpLine = line;
                }
                if (n % checkpoint == 0)
                {
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                    long heap = GC.GetTotalMemory(true);
                    var sorted = passTimes.OrderBy(x => x).ToArray();
                    if (args.ContainsKey("watch"))
                    {
                        var lk=(IDictionary)Get(cache,"ItemByLocalId"); var inv=Get(Get(game,"Bank"),"Inventory");
                        string Q(string id)=>lk.Contains(id)?inv.GetType().GetMethod("GetQuantity").Invoke(inv,new[]{lk[id]}).ToString():"?";
                        var ov=(IDictionary)Get(cache,"CachedFocusOverrides");
                        System.Console.WriteLine("WATCH "+string.Join(" ",args["watch"].Split(',').Select(id=>id+"="+Q(id)))+" | "+string.Join(", ",ov.Keys.Cast<object>().Select(k=>k+"->"+Get(ov[k],"ActionName")+"/"+Get(ov[k],"Ready")))
                            +" | "+string.Join(" ",((IEnumerable)engine.GetProperty("Snapshot",Members).GetValue(null)).Cast<object>().Where(x=>new[]{"Smithing","Mining"}.Contains((string)Get(x,"LocalId"))).Select(x=>Get(x,"LocalId")+":"+Get(x,"Status"))));
                    }
                    if (args.ContainsKey("reserved"))
                    {
                        string D(string name) { var d=(IDictionary)Get(cache,name); return string.Join(",", d.Keys.Cast<object>().Select(k=>Get(k,"LocalId")+"="+d[k])); }
                        { var rp = mod.GetTypes().Single(t => t.Name == "ReservationPlan"); var items = (IEnumerable)rp.GetMethod("Items", Members).Invoke(null, new object[] { cache, true });
                          foreach (var e in items.Cast<object>()) System.Console.WriteLine("RPLAN " + Get(Get(e, "Item"), "LocalId") + " q=" + Get(e, "Quantity") + " hold=" + Get(e, "ExplicitHold") + " plan=" + Get(e, "PlannedTarget") + " key=" + Get(e, "Key") + " tag=" + Get(e, "StatusTag") + " tip=" + ((string)Get(e, "Tooltip")).Replace("\n", " / ")); }
                        System.Console.WriteLine("RESERVED focus["+D("ReservedFocusItems")+"] upcoming["+D("ReservedUpcomingItems")+"] recipe["+D("ReservedRecipeItems")+"] shopTarget="+Get(cache,"CachedFocusShopTargetId")+" summary="+Get(cache,"CachedFocusSummary"));
                    }
                    System.Console.WriteLine($"SOAK t={n / 14400.0:F2}h avg={total / n:F3}ms p50={sorted[sorted.Length / 2]:F3}ms p99={sorted[(int)(sorted.Length * 0.99)]:F2}ms max={max:F1}ms slow(>=8ms)={slow} "
                        + $"heap={heap / 1048576.0:F1}MB (+{(heap - startHeap) / 1048576.0:F2}) switches={(switchProp != null ? switchProp.GetValue(cache) : "n/a")} "
                        + $"equipChanges={EquipCounter.Count} plans={(plansProp != null ? (Convert.ToInt64(plansProp.GetValue(null)) - startPlans).ToString() : "n/a")}");
                }
            }
            if (args.ContainsKey("combatloop")) CombatLoop(mod, game, cache, int.Parse(args["combatloop"]));
            var models = ((IEnumerable)engine.GetProperty("Snapshot", Members).GetValue(null)).Cast<object>();
            foreach (var skill in models.Where(x => (bool)Get(x, "IsEnabled") && (bool)Get(x, "IsUnlocked")))
                if (!args.ContainsKey("combatloop")) System.Console.WriteLine("STATUS " + Get(skill, "LocalId") + " " + Get(skill, "Status"));
            if (args.ContainsKey("tasks"))
            {
                var tb = ((System.Collections.IEnumerable)Get(cache, "CombatTaskBlockers")).Cast<object>().ToList();
                foreach (var g in tb.Select(t => (string)t.GetType().GetField("Item2")!.GetValue(t)!).GroupBy(t => { int i = t.IndexOf(": "); var r = i < 0 ? t : t[(i + 2)..]; return new string(r.Select(ch => char.IsDigit(ch) ? (char)35 : ch).ToArray()); }).OrderByDescending(g => g.Count()))
                    System.Console.WriteLine($"TASKBLOCK x{g.Count()} {g.Key} e.g. {g.First()}");
            }
            {
                var fmE = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().FirstOrDefault(e => e.GetType().Name == "FiremakingEntity");
                var bonE = fmE == null ? null : Get(fmE, "Bonfire");
                var goldC = Get(cache, "GoldCurrency"); var walletE = Get(Get(game, "Bank"), "Wallet");
                System.Console.WriteLine($"ENDSTATE gold={Call(walletE, "GetQuantity", goldC)} bonfire={(bonE == null ? "?" : Get(Get(bonE, "CurrentBonfire"), "LocalId"))}");
                // Per skill, this session's automatic GP debits against what the game recorded (shop / owned / statistics)
                // and the mod's ledger. "unmatched" > 0 would be GP a restart forgets.
                try
                {
                    var budgetT = mod.GetTypes().Single(t => t.Name == "AutomationBudget");
                    var walletIface = walletE.GetType().GetInterfaces().First(i => i.Name == "ICurrencyWallet");
                    var sess = budgetT.GetMethod("GetSessionSpending", Members, null, new[] { walletIface, typeof(string) }, null)!;
                    long S(string key) => (long)sess.Invoke(null, new[] { walletE, key })!;
                    var cT = cache.GetType();
                    var getSpentE = cT.GetMethod("GetSkillGoldSpent", Members)!;
                    var ledgerSettings = mod.GetTypes().Single(t => t.Name == "AutomationConfigStore").GetProperty("Settings", Members)!.GetValue(null)!;
                    var ledgerD = ledgerSettings.GetType().GetProperty("GoldSpentLedger")?.GetValue(ledgerSettings) as IDictionary;
                    long spentTotal = 0;
                    foreach (var sk in ((IEnumerable)Get(cache, "SkillEntities")).Cast<object>())
                    {
                        string id = (string)Get(sk, "Id"), local = (string)Get(sk, "LocalId");
                        cT.GetField("_lastNativeSkillSpentUtc", Members)!.SetValue(cache, DateTime.MinValue);
                        long row = (long)getSpentE.Invoke(cache, new[] { sk, walletE })!;
                        spentTotal += row;
                        long all = S(id), shopP = S(id + "|shop"), ledgerP = S(id + "|ledger");
                        long N(string field) { var d = cT.GetField(field, Members)?.GetValue(cache) as System.Collections.Generic.IDictionary<string, long>; return d != null && d.TryGetValue(local, out long v) ? v : 0; }
                        long otherNow = Math.Max(0, N("_cachedNativeSkillSpent") - N("_cachedNativeShopSpent"));
                        long otherBase = Math.Max(0, N("_baselineNativeSkillSpent") - N("_baselineNativeShopSpent"));
                        long otherDelta = Math.Max(0, otherNow - otherBase), sessionOther = Math.Max(0, all - shopP - ledgerP);
                        long ledgerV = ledgerD != null && ledgerD.Contains(id) ? Convert.ToInt64(ledgerD[id]) : 0;
                        if (all > 0 || ledgerV > 0)
                            System.Console.WriteLine($"SPENT {local} row={row} session={all} shop={shopP} ledgerSession={ledgerP} ledgerSaved={ledgerV} other={sessionOther} otherRecorded={otherDelta} unmatched={Math.Max(0, sessionOther - otherDelta)}");
                    }
                    System.Console.WriteLine($"SPENT skillsTotal={spentTotal}");
                }
                catch (Exception spentEx) { System.Console.WriteLine("SPENT error " + spentEx.GetType().Name + ": " + spentEx.Message); }
            }
            if (args.ContainsKey("farmdump"))
            {
                var farmEnt = Get(cache, "Farming"); var farmAct = Get(farmEnt, "Passive") ?? Get(farmEnt, "Action");
                System.Console.WriteLine("FARM entity=" + farmEnt + " comp=" + farmAct);
                var cats = (IDictionary)Get(farmAct, "ActiveCategories");
                foreach (DictionaryEntry kv in cats)
                {
                    var c = kv.Value; var data = Get(c, "Data");
                    var plots = ((IEnumerable)Get(c, "Plots")).Cast<object>().ToList();
                    System.Console.WriteLine($"FARM cat={Get(data, "LocalId")} plots={plots.Count} purchased={plots.Count(pl => (bool)Get(pl, "IsPurchased"))} canPlant={plots.Count(pl => (bool)Get(pl, "IsPurchased") && (bool)Get(pl, "CanPlant"))} firstCost={(plots.Count > 0 ? string.Join(",", ((IEnumerable)Get(Get(Get(plots[0], "Plot"), "Costs"), "Currencies")).Cast<object>().Select(q => Get(q, "Quantity"))) : "")} req={Get(data, "Requirements")}");
                }
                foreach (DictionaryEntry kv2 in cats)
                    foreach (var pl in ((IEnumerable)Get(kv2.Value, "Plots")).Cast<object>().Where(pl => (bool)Get(pl, "IsPurchased")))
                        System.Console.WriteLine("FARM plot " + string.Join(" ", pl.GetType().GetProperties(Members).Where(pp => pp.GetIndexParameters().Length == 0 && (pp.PropertyType == typeof(bool) || pp.PropertyType.IsEnum || pp.PropertyType == typeof(int) || pp.PropertyType == typeof(double) || pp.Name.Contains("Recipe") || pp.Name.Contains("State"))).Select(pp => { try { var v = pp.GetValue(pl); return pp.Name + "=" + (v == null ? "null" : (v.GetType().GetProperty("LocalId") != null ? Get(v, "LocalId") : v.GetType().GetProperty("Recipe") != null ? Get(Get(v, "Recipe"), "LocalId") : v)); } catch { return pp.Name + "=?"; } })));
                var invF = Get(Get(game, "Bank"), "Inventory");
                System.Console.WriteLine("FARM seeds: " + string.Join(", ", ((IEnumerable)Get(invF, "Stacks")).Cast<object>().Where(st => (Get(Get(st, "Item"), "LocalId") ?? "").ToString().Contains("Seed")).Select(st => Get(Get(st, "Item"), "LocalId") + "=" + Get(st, "Quantity"))));
            }
            if (args.ContainsKey("ranchdump"))
            {
                var rEnt = Get(cache, "Ranching"); var ranchP = Get(rEnt, "Passive");
                var lands = ((IDictionary)Get(ranchP, "ActiveLand")).Values.Cast<object>().ToList();
                foreach (var land in lands)
                {
                    var ld = Get(land, "Land"); var costs = Get(ld, "Costs");
                    string cur = costs == null ? "none" : string.Join(",", ((IEnumerable)Get(costs, "Currencies")).Cast<object>().Select(q => Get(Get(q, "Currency"), "LocalId") + "=" + Get(q, "Quantity")))
                        + "|" + string.Join(",", ((IEnumerable)Get(costs, "Items")).Cast<object>().Select(q => Get(Get(q, "Item"), "LocalId") + "=" + Get(q, "Quantity")));
                    var req = Get(ld, "Requirements");
                    System.Console.WriteLine($"RANCH land={Get(ld, "LocalId")} purchased={Get(land, "IsPurchased")} cost={cur} reqMet={(req == null ? "none" : Get(req, "AreMet"))} enclosure={(Get(land, "ActiveEnclosure") is { } ae ? Get(ae, "CurrentEnclosure") : "none")}");
                }
                
            }
            if (args.ContainsKey("bankshop"))
            {
                var shopC = Get(Get(cache, "Shop"), "Shop");
                foreach (var sp in ((IEnumerable)Get(shopC, "Purchases")).Cast<object>())
                {
                    var cat = Get(sp, "Category"); var sub = Get(sp, "Subcategory");
                    string cid = ((sub != null ? Get(sub, "Category") : null) is { } sc ? Get(sc, "LocalId") : cat != null ? Get(cat, "LocalId") : "")?.ToString() ?? "";
                    if (!cid.Contains("Bank")) continue;
                    var tracker = shopC.GetType().GetMethod("GetPurchaseCostTracker").Invoke(shopC, new[] { sp });
                    string curr = string.Join(",", ((IEnumerable)Get(tracker, "Currencies")).Cast<object>().Select(c => Get(Get(c, "Currency"), "LocalId") + "=" + Get(c, "Quantity")));
                    string itemsC = string.Join(",", ((IEnumerable)Get(tracker, "Items")).Cast<object>().Select(c => Get(Get(c, "Item"), "LocalId") + "=" + Get(c, "Quantity")));
                    ((IDisposable)tracker).Dispose();
                    var bonuses = Get(Get(sp, "Provides"), "Bonuses");
                    System.Console.WriteLine($"BANKSHOP {Get(sp, "LocalId")} cat={cid} limit={Get(sp, "DefaultBuyLimit")} bought={shopC.GetType().GetMethod("GetUpgradesPurchased").Invoke(shopC, new[] { sp })} cap1={shopC.GetType().GetMethod("CapPurchaseQuantity").Invoke(shopC, new object[] { sp, 1 })} cost[{curr}|{itemsC}] baseCost[{string.Join(",", ((IEnumerable)Get(Get(sp, "Costs"), "Currencies")).Cast<object>().Select(c => Get(Get(c, "Currency"), "LocalId") + "=" + Get(c, "Quantity")))}] bonuses={bonuses} req={Get(sp, "Requirements")}");
                }
                var invB = Get(Get(game, "Bank"), "Inventory");
                System.Console.WriteLine($"BANKSHOP stacks={Get(invB, "StackCount")}/{Get(invB, "MaxStacks")} base={Get(invB, "BaseMaxStacks")}");
            }
            if (args.ContainsKey("reserved"))
            {
                var invEnd = Get(Get(game, "Bank"), "Inventory");
                var props = invEnd.GetType().GetProperties(Members).Where(pp => pp.PropertyType == typeof(int) || pp.PropertyType == typeof(bool) || pp.PropertyType == typeof(long));
                System.Console.WriteLine("BANKEND " + string.Join(" ", props.Select(pp => { try { return pp.Name + "=" + pp.GetValue(invEnd); } catch { return pp.Name + "=?"; } })));
                foreach (var pp in invEnd.GetType().GetProperties(Members).Where(pp => typeof(IEnumerable).IsAssignableFrom(pp.PropertyType) && pp.PropertyType != typeof(string)))
                {
                    try { var en = ((IEnumerable)pp.GetValue(invEnd)).Cast<object>().Take(200).ToList();
                        System.Console.WriteLine("BANKLIST " + pp.Name + " n=" + en.Count + " : " + string.Join(", ", en.Select(o => { var it = o.GetType().GetProperty("Item")?.GetValue(o) ?? o.GetType().GetProperty("Key")?.GetValue(o); var q = o.GetType().GetProperty("Quantity")?.GetValue(o) ?? o.GetType().GetProperty("Value")?.GetValue(o); return (it == null ? o.ToString() : (Get(it, "LocalId") ?? it).ToString()) + "=" + q; }))); }
                    catch (Exception e) { System.Console.WriteLine("BANKLIST " + pp.Name + " err " + e.GetType().Name); }
                }
            }
            if (args.ContainsKey("blocked"))
            {
                foreach (var b in ((IEnumerable)Get(cache, "BlockedFocusUpgrades")).Cast<object>())
                {
                    System.Console.WriteLine($"BLOCKED {Get(b, "Name")} skill={Get(b, "SkillName")} gold={Get(b, "Gold")}");
                    foreach (var it in ((IEnumerable)Get(b, "Items")).Cast<object>())
                        System.Console.WriteLine($"  item={Get(it.GetType().GetField("Item1")!.GetValue(it)!, "LocalId")} q={it.GetType().GetField("Item2")!.GetValue(it)} why={it.GetType().GetField("Item3")!.GetValue(it)}");
                }
                var ad = mod.GetTypes().Single(t => t.Name == "AutomationDiagnostics");
                var txt = (string)ad.GetMethod("DescribeReservations", Members).Invoke(null, new[] { cache })!;
                foreach (var l in txt.Split('\n').Where(l => l.Contains("NOT MAKEABLE") || l.Contains("Dragonite"))) System.Console.WriteLine("DIAG " + l);
            }
            if (args.ContainsKey("smithup"))
            {
                var ups = (IEnumerable)Get(cache, "SkillShopUpgrades");
                var shopC = Get(Get(cache, "Shop"), "Shop");
                var acT = mod.GetTypes().Single(t => t.Name == "AutoContext");
                var areMet = acT.GetMethods(Members).Where(m => m.Name == "AreMet" && m.GetParameters().Length == 1).ToArray();
                bool Met(object? r) { if (r == null) return true; var m = areMet.FirstOrDefault(mm => mm.GetParameters()[0].ParameterType.IsInstanceOfType(r)); return m == null ? true : (bool)m.Invoke(null, new[] { r })!; }
                foreach (var e in ups.Cast<object>())
                {
                    var sp = e.GetType().GetField("Item1")!.GetValue(e)!; var sk = e.GetType().GetField("Item2")!.GetValue(e) as string;
                    if (sk != args["smithup"]) continue;
                    bool bought = (bool)shopC.GetType().GetMethod("IsPurchased")!.Invoke(shopC, new[] { sp })!;
                    var costs = Get(sp, "Costs");
                    string items = string.Join(",", ((IEnumerable)Get(costs, "Items")).Cast<object>().Select(c => Get(Get(c, "Item"), "LocalId") + "x" + Get(c, "Quantity")));
                    string cur = string.Join(",", ((IEnumerable)Get(costs, "Currencies")).Cast<object>().Select(c => Get(Get(c, "Currency"), "LocalId") + "x" + Get(c, "Quantity")));
                    var cat = Get(sp, "Subcategory") is { } sub ? Get(sub, "Category") : Get(sp, "Category");
                    System.Console.WriteLine($"SMITHUP {Get(sp, "LocalId")} bought={bought} req={Met(Get(sp, "Requirements"))} disp={Met(Get(sp, "DisplayRequirements"))} catReq={(cat == null ? "-" : Met(Get(cat, "Requirements")) + "/" + Met(Get(cat, "DisplayRequirements")))} items[{items}] cur[{cur}] reqText={Get(sp, "Requirements")}");
                }
            }
            Profiler.Report(passes);
            if (gearFixture != null)
            {
                foreach (var (skill, belt, slot, item) in gearFixture)
                {
                    object[] active = { slot, null };
                    Call(belt, "TryGetActiveSlot", active);
                    var equipped = Get(active[1], "Equipped");
                    if (equipped == null || Get(equipped, "Item") != item)
                        throw new InvalidOperationException($"Normal automation did not restore {Get(item,"LocalId")} for {skill}.");
                    System.Console.WriteLine($"PASS | Normal automation restored {Get(item,"LocalId")} for {skill}");
                }
            }
            if (miningGear) CheckMiningGear(mod, cache, true);
            foreach (var pair in Stocks().Select(e => (e.Key, Name: e.Value.Name, Delta: e.Value.Qty - (stockBefore.TryGetValue(e.Key, out var b) ? b.Qty : 0), e.Value.Price))
                    .Concat(stockBefore.Where(e => !Stocks().ContainsKey(e.Key)).Select(e => (e.Key, e.Value.Name, Delta: -e.Value.Qty, e.Value.Price)))
                    .Where(e => Math.Abs(e.Delta * e.Price) >= 2000).OrderByDescending(e => Math.Abs(e.Delta * e.Price)))
                System.Console.WriteLine($"ITEMDELTA {pair.Name} {pair.Delta:+0;-0} value={pair.Delta * pair.Price:+0;-0}");
            foreach (DictionaryEntry kv in (IDictionary)Get(cache, "LastSkillResults")) System.Console.WriteLine($"LASTRESULT {kv.Key}: {kv.Value}");
            System.Console.WriteLine($"HUNT catches={catches} failevents={attempts}"); System.Console.WriteLine("VALUEEND " + ValueLine());
            System.Console.WriteLine("XPEND " + XpLine());
            System.Console.WriteLine("SOAK done");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            System.Console.WriteLine("SOAK FAILED: " + ex.GetBaseException());
            GetTree().Quit(1);
        }
    }


    private static void WhyWait(Assembly mod, object game, object cache)
    {
        try
        {
            const BindingFlags M = Members;
            Type T(string name) => mod.GetTypes().Single(t => t.Name == name);
            var h = T("SkillAutomationHandlers");
            var ctx = T("AutomationDiagnostics").GetMethod("DiagnosticContext", M)!.Invoke(null, new[] { cache })!;
            var cbt = Get(game, "Combat");
            int pcl = (int)h.GetMethod("GetPlayerCombatLevel", M)!.Invoke(null, new[] { game, cbt })!;
            int pow = (int)h.GetMethod("GetPlayerPower", M)!.Invoke(null, new[] { cbt })!;
            var hp = Get(Get(cbt, "Player"), "Health"); int maxHp = Math.Max(10, (int)Get(hp, "Max"));
            var food = h.GetMethod("GetUsableFoodSummary", M)!.Invoke(null, new[] { ctx, cbt })!;
            int stacks = (int)food.GetType().GetField("Item1")!.GetValue(food)!; int best = (int)food.GetType().GetField("Item2")!.GetValue(food)!;
            var pst = Get(Get(cbt, "Player"), "Stats");
            var prot = (System.Collections.IDictionary)Get(Get(pst, "ProtectionRatings"), "Dict");
            System.Console.WriteLine($"WHY hp={Get(hp, "Current")}/{maxHp} food={food} pcl={pcl} pow={pow} prot={string.Join(",", prot.Values.Cast<object>().Select(v => Get(v, "Value")))} stance={Get(Get(Get(pst, "AttackStance"), "Value"), "LocalId")} weapon={Get(Get(Get(cbt, "Equipment"), "CurrentWeapon"), "Weapon")}");
            var perf = Activator.CreateInstance(T("CombatPerformance"), M, null, new[] { cbt }, null)!;
            var est = perf.GetType().GetMethod("Estimate", M)!;
            var pairs = ((System.Collections.IEnumerable)h.GetMethod("GetUnlockedCombatPairs", M)!.Invoke(null, new[] { cbt })!).Cast<object>().ToList();
            foreach (var pr in pairs)
            {
                var en = pr.GetType().GetField("enemy")?.GetValue(pr) ?? pr.GetType().GetField("Item2")?.GetValue(pr);
                var ar = pr.GetType().GetField("area")?.GetValue(pr) ?? pr.GetType().GetField("Item1")?.GetValue(pr);
                string lid = (string)Get(en!, "LocalId");

                var why = h.GetMethod("EnemySafetyBlocker", M)!.Invoke(null, new object[] { ctx, cbt, en!, pcl, maxHp, pow, stacks, best });
                var thr = h.GetMethod("IncomingThreat", M)!.Invoke(null, new[] { cache, cbt, en! });
                var e = est.Invoke(perf, new[] { en!, ar });
                double secs = (double)e.GetType().GetProperty("Seconds")!.GetValue(e)!; double dps = (double)thr.GetType().GetProperty("DamagePerSecond")!.GetValue(thr)!;
                if (why == null) System.Console.WriteLine($"WHY  {lid} lv={Get(en!, "CombatLevel")} perKill={dps * secs:0} ({100 * dps * secs / maxHp:0.0}% of max) secs={secs:0.0} maxHit={thr.GetType().GetProperty("MaxHit")!.GetValue(thr)} hp={Get(en!, "BaseMaxHitpoints")}");
            }
        }
        catch (Exception ex) { System.Console.WriteLine("WHY failed " + ex.GetBaseException().Message); }
    }
    private static void CheckMiningGear(Assembly mod, object cache, bool afterAutomation)
    {
        Type Mod(string name) => mod.GetTypes().Single(t => t.Name == name);
        const string id = "MelvorBase:Mining";
        var skill = ((IDictionary)Get(cache, "SkillById"))[id];
        var belt = Get(skill, "Toolbelt");
        var equipping = Get(skill, "ToolbeltEquipping");
        var context = Activator.CreateInstance(Mod("AutoContext"), new object[] { cache, true, true, true, false, 0L, null, false });
        var definitions = ((IEnumerable)Get(Get(belt, "Config"), "ToolbeltSlots")).Cast<object>()
            .Where(slot => Get(slot, "FitsType") != null).ToArray();
        var items = (IDictionary)Get(cache, "ItemByLocalId");
        var armor = new[] { ("MiningHelmet", "Hat"), ("MiningTorso", "Body"), ("MiningLegs", "Pants"), ("MiningBoots", "Boots") }
            .Select(pair => (Slot: definitions.Single(slot => (string)Get(Get(slot, "FitsType"), "LocalId") == pair.Item1),
                Intermediate: items["IntermediateMining" + pair.Item2],
                Elite: items["EliteMining" + pair.Item2])).ToArray();

        object Equipped(object slot)
        {
            object[] active = { slot, null };
            Call(belt, "TryGetActiveSlot", active);
            var held = Get(active[1], "Equipped");
            return held == null ? null : Get(held, "Item");
        }

        void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message + ". Equipped: "
                + string.Join(", ", armor.Select(part => Equipped(part.Slot) is { } item ? Get(item, "LocalId") : "empty")));
            System.Console.WriteLine("PASS | " + message);
        }

        if (!afterAutomation)
        {
            Check(armor.All(part => Equipped(part.Slot) == part.Intermediate
                && (int)Call(context, "AvailableEquipmentCount", part.Elite, false) > 0),
                "Copied save starts with four Intermediate pieces equipped and four available Elite pieces");
            return;
        }

        int NativeSetCount(object piece) => ((IEnumerable)Call(belt, "GetActiveSetBonusesForItem", piece))
            .Cast<object>().Select(active => (int)Get(active, "EquippedItemCount")).DefaultIfEmpty().Max();
        Check(armor.All(part => Equipped(part.Slot) == part.Elite), "Normal automation switched all four Mining armor slots to Elite");
        Check(NativeSetCount(armor[0].Elite) == 4, "The native toolbelt tracks four active Elite set pieces");

        foreach (var part in armor) Call(equipping, "EquipItem", part.Intermediate, 1, part.Slot);
        var stacks = ((IEnumerable)Get(Get(Get(cache, "Bank"), "Inventory"), "Stacks")).Cast<object>().ToArray();
        var locked = armor.Skip(1).Select(part => stacks.Single(stack => Get(stack, "Item") == part.Elite)).ToArray();
        void Lock(object stack, bool value) => stack.GetType().GetProperty("IsLocked", Members).SetValue(stack, value);
        void Optimize()
        {
            ((IDictionary)Get(cache, "LastToolbeltCheck")).Remove(id);
            Mod("SkillGearManager").GetMethod("OptimizeSkillToolbelt", Members).Invoke(null, new[] { context, skill });
        }

        foreach (var stack in locked) Lock(stack, true);
        Optimize();
        Check(Equipped(armor[0].Slot) == armor[0].Elite && NativeSetCount(armor[1].Intermediate) == 3,
            "One available Elite piece upgrades by itself while three Intermediate pieces keep their set bonus");
        Lock(locked[0], false);
        Lock(locked[1], false);
        Optimize();
        Check(Equipped(armor[3].Slot) == armor[3].Intermediate && NativeSetCount(armor[0].Elite) == 3,
            "Three available Elite pieces activate their set bonus while the fourth piece is bank-locked");
        Lock(locked[2], false);
        Optimize();
        Optimize();
        Check(armor.All(part => Equipped(part.Slot) == part.Elite), "Unlocking the last Elite piece completes a stable loadout");
    }

    private static (string Skill, object Belt, object Slot, object Item)[] UnequipSkillGear(Assembly mod, object cache)
    {
        var skills = (IDictionary)Get(cache, "SkillById");
        var manager = mod.GetTypes().Single(t => t.Name == "SkillGearManager");
        var consumable = manager.GetMethod("IsConsumable", Members);
        return new[] { "Mining", "Woodcutting", "Fishing", "Smithing" }.Select(skill =>
        {
            var owner = skills["MelvorBase:" + skill];
            var belt = Get(owner, "Toolbelt");
            foreach (var slot in ((IEnumerable)Get(Get(belt, "Config"), "ToolbeltSlots")).Cast<object>())
            {
                object[] active = { slot, null };
                if (!(bool)Call(belt, "TryGetActiveSlot", active) || Get(active[1], "Equipped") is not { } equipped
                    || (bool)consumable.Invoke(null, new[] { Get(equipped, "Toolbelt") })) continue;
                var item = Get(equipped, "Item");
                Call(Get(owner, "ToolbeltEquipping"), "UnequipSlot", slot);
                if (Get(active[1], "Equipped") == null) return (skill, belt, slot, item);
            }
            throw new InvalidOperationException($"Copied save lacks removable gear for {skill}.");
        }).ToArray();
    }
    private static void CombatLoop(Assembly mod, object game, object cache, int rounds)
    {
        Type Mod(string name) => mod.GetTypes().Single(t => t.Name == name);
        var combat = Get(game, "Combat");
        var profile = cache.GetType().GetProperty("ActiveCombatProfile", Members).GetValue(cache);
        if (profile == null)
        {
            var bp = Mod("CombatFocusAutomation").GetMethods(Members).First(m => m.Name == "BuildProfile");
            System.Console.WriteLine("LOOP no active profile; BuildProfile params: " + string.Join(",", bp.GetParameters().Select(p => p.Name)));
            return;
        }
        var ctxType = Mod("AutoContext");
        var ctor = ctxType.GetConstructors(Members).OrderByDescending(c => c.GetParameters().Length).First();
        var cps = ctor.GetParameters();
        var cargs = new object[cps.Length];
        cargs[0] = cache;
        for (int i = 1; i < cps.Length; i++) cargs[i] = cps[i].ParameterType == typeof(bool) ? (object)true : cps[i].ParameterType == typeof(long) ? 0L : null;
        if (cps.Length >= 8) cargs[7] = false;
        var ctx = ctor.Invoke(cargs);
        var cfa = Mod("CombatFocusAutomation");
        var steps = new[] { "AutoEquipBestPerSlot", "ManageCombatToolbelt", "ManageCombatPrayersAndBones", "ManageMagicSpellsAndImbuements" }
            .Select(n => cfa.GetMethods(Members).First(m => m.Name == n)).ToArray();
        object[] ArgsFor(MethodInfo m) => m.GetParameters().Select((p, i) => i == 0 ? ctx : i == 1 ? combat : i == 2 ? profile
            : p.ParameterType == typeof(bool) ? (object)true : null).ToArray();
        var action = Get(combat, "Action");
        var pause = action.GetType().GetMethod("Pause", Members);
        var unpause = action.GetType().GetMethod("Unpause", Members);
        var times = new double[steps.Length + 1];
        var sw = new Stopwatch();
        for (int r = 1; r <= rounds; r++)
        {
            for (int k = 0; k < steps.Length; k++)
            {
                sw.Restart(); steps[k].Invoke(null, ArgsFor(steps[k])); sw.Stop(); times[k] += sw.Elapsed.TotalMilliseconds;
            }
            sw.Restart(); pause.Invoke(action, null); unpause.Invoke(action, null); sw.Stop(); times[steps.Length] += sw.Elapsed.TotalMilliseconds;
            if (r % (rounds / 6) == 0)
            {
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                System.Console.WriteLine($"LOOP r={r} " + string.Join(" ", steps.Select((m, k) => $"{m.Name}={times[k] / (rounds / 6):F3}ms"))
                    + $" pause+resume={times[steps.Length] / (rounds / 6):F3}ms heap={GC.GetTotalMemory(true) / 1048576.0:F1}MB equipChanges={EquipCounter.Count}");
                Array.Clear(times);
            }
        }
    }

    protected override bool InvokeGodotClassMethod(in godot_string_name method, NativeVariantPtrArgs args, out godot_variant ret)
    {
        if (method == MethodName._Ready && args.Count == 0)
        {
            _Ready();
            ret = default;
            return true;
        }
        return base.InvokeGodotClassMethod(method, args, out ret);
    }

    protected override bool HasGodotClassMethod(in godot_string_name method) => method == MethodName._Ready || base.HasGodotClassMethod(method);
}

public static class Profiler
{
    private static readonly System.Collections.Generic.Dictionary<string, (long Count, double Ms)> Stats = new();
    private static readonly System.Collections.Generic.Stack<long> Starts = new();
    public static long Count(string key) => Stats.TryGetValue(key, out var stat) ? stat.Count : 0;
    public static void Prefix() => Starts.Push(Stopwatch.GetTimestamp());
    public static void Postfix(MethodBase __originalMethod)
    {
        if (Starts.Count == 0) return;
        double ms = (Stopwatch.GetTimestamp() - Starts.Pop()) * 1000.0 / Stopwatch.Frequency;
        string key = __originalMethod.DeclaringType.Name + "." + __originalMethod.Name;
        Stats.TryGetValue(key, out var v);
        Stats[key] = (v.Count + 1, v.Ms + ms);
    }
    public static void Install(Assembly mod, string gameRoot)
    {
        var harmonyAsm = Assembly.LoadFrom(Path.Combine(gameRoot, "Melvor2Mods", "0Harmony.dll"));
        var harmonyType = harmonyAsm.GetType("HarmonyLib.Harmony");
        var methodType = harmonyAsm.GetType("HarmonyLib.HarmonyMethod");
        var harmony = Activator.CreateInstance(harmonyType, "soak.profiler");
        var patch = harmonyType.GetMethods().First(m => m.Name == "Patch" && m.GetParameters().Length >= 3);
        var pre = Activator.CreateInstance(methodType, typeof(Profiler).GetMethod("Prefix"));
        var post = Activator.CreateInstance(methodType, typeof(Profiler).GetMethod("Postfix"));
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var wanted = new System.Collections.Generic.Dictionary<string, string[]>
        {
            ["SkillAutomationEngine"] = new[] { "TickSliceCore", "BuildSnapshot", "RunSingleNonCombat" },
            ["FocusSupplyPlanner"] = new[] { "BuildPlan" },
            ["SkillGearManager"] = new[] { "EnsureBestGear", "OptimizeSkillToolbelt" },
            ["AutoContext"] = System.Environment.GetEnvironmentVariable("SOAK_DEEP") == "1" ? null : new[] { "OpenAllOpenablesKeepOne", "ComputeBankSignature" },
            ["AutoSellPlanner"] = new[] { "RunAutoSell" },
            ["CombatFocusAutomation"] = null,
            ["SkillAutomationHandlers"] = null,
        };
        foreach (var (typeName, names) in wanted)
        {
            var type = mod.GetTypes().Single(t => t.Name == typeName);
            foreach (var m in type.GetMethods(flags))
            {
                if (m.IsGenericMethodDefinition || m.IsAbstract) continue;
                bool deep = System.Environment.GetEnvironmentVariable("SOAK_DEEP") == "1";
                bool pick = names == null ? (deep ? !m.Name.StartsWith("<") && !m.Name.StartsWith("get_") : m.Name.StartsWith("Handle") || m.Name.StartsWith("Run")) : names.Contains(m.Name);
                if (!pick) continue;
                try
                {
                    var p = patch.GetParameters();
                    var callArgs = new object[p.Length];
                    callArgs[0] = m; callArgs[1] = pre; callArgs[2] = post;
                    patch.Invoke(harmony, callArgs);
                }
                catch (Exception ex) { System.Console.WriteLine("PROFILE skip " + typeName + "." + m.Name + ": " + ex.GetBaseException().Message); }
            }
        }
    }
    public static void Report(int passes)
    {
        foreach (var (key, v) in Stats.OrderByDescending(kv => kv.Value.Ms).Take(45))
            System.Console.WriteLine($"PROFILE {key,-48} calls={v.Count,7} total={v.Ms,9:F0}ms perPass={v.Ms / passes,7:F3}ms perCall={v.Ms / Math.Max(1, v.Count),7:F3}ms");
    }
}

public static class EquipCounter
{
    public static int Count;
    public static void On(object sender, EventArgs args)
    {
        Count++;
        try
        {
            var t = args.GetType();
            string Describe(string n) { var v = t.GetProperty(n)?.GetValue(args); if (v == null) return ""; var lid = v.GetType().GetProperty("LocalId")?.GetValue(v); return n + "=" + (lid ?? v) + " "; }
            System.Console.WriteLine("EQUIPEV " + t.Name + " " + Describe("Item") + Describe("Slot") + Describe("Quantity") + Describe("PreviousItem") + Describe("NewItem"));
            if (Count <= 2) System.Console.WriteLine("EQUIPEV-PROPS " + string.Join(",", t.GetProperties().Select(p => p.Name)));
        }
        catch { }
    }
}

public static class Counters
{
    public static void Hook(object target, string name, Action act)
    {
        var info = target.GetType().GetEvent(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var ps = info.EventHandlerType.GetMethod("Invoke").GetParameters().Select(p => System.Linq.Expressions.Expression.Parameter(p.ParameterType)).ToArray();
        info.AddEventHandler(target, System.Linq.Expressions.Expression.Lambda(info.EventHandlerType, System.Linq.Expressions.Expression.Invoke(System.Linq.Expressions.Expression.Constant(act)), ps).Compile());
    }
}
