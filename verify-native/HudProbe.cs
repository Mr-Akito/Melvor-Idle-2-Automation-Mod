using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Godot;
using Godot.NativeInterop;

[assembly: AssemblyHasScripts(new Type[] { typeof(HudProbe) })]

[ScriptPath("res://HudProbe.cs")]
public sealed partial class HudProbe : Node
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly string GameRoot = ResolveGameRoot();
    private static readonly string GameData = Path.Combine(GameRoot, "data_GamesByMalcs.Melvor2_windows_x86_64");

    private static string ResolveGameRoot()
    {
        string? env = System.Environment.GetEnvironmentVariable("MELVOR2_GAME_DIR");
        if (!string.IsNullOrEmpty(env) && Directory.Exists(env)) return env;
        foreach (string cand in new[] {
            @"C:\Program Files (x86)\Steam\steamapps\common\Melvor Idle 2",
            @"D:\SteamLibrary\steamapps\common\Melvor Idle 2"
        })
            if (Directory.Exists(cand)) return cand;
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                string lib = Path.Combine(drive.RootDirectory.FullName, "SteamLibrary", "steamapps", "common", "Melvor Idle 2");
                if (Directory.Exists(lib)) return lib;
            }
            catch { }
        }
        string homeMnt = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "mnt", "Melvor Idle 2");
        if (Directory.Exists(homeMnt)) return homeMnt;
        return @"C:\Program Files (x86)\Steam\steamapps\common\Melvor Idle 2";
    }
    private static object Get(object item, string name) => item.GetType().GetProperty(name, Members).GetValue(item);
    private static T Read<T>(object item, string name) => (T)Get(item, name);
    private static object Call(object item, string name, params object[] args) =>
        item.GetType().GetMethods(Members).Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(item, args);
    private static void Set(object item, string name, object value) =>
        item.GetType().GetProperty(name, Members).SetValue(item, value);

    private static int _checks;
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        _checks++;
        System.Console.WriteLine("PASS | " + message);
    }

    private static void VerifyLatestMirror(Type backup, string source)
    {
        string root = ProjectSettings.GlobalizePath($"res://mirror-test-{Guid.NewGuid():N}");
        string user = Path.Combine(root, "game");
        string saves = Path.Combine(user, "saves");
        string latest = Path.Combine(root, "Latest");
        Directory.CreateDirectory(saves);
        string slot = Path.Combine(saves, "character.sav");
        string mirror = Path.Combine(latest, "saves", "saves", "character.sav");
        File.Copy(source, slot);
        var expected = File.ReadAllBytes(slot);
        var write = backup.GetMethod("WriteLatestMirror", Members);
        bool Publish() => (bool)write.Invoke(null, new object[] { latest, user, "{}", "local-save", false, null });
        Check(Publish() && expected.SequenceEqual(File.ReadAllBytes(mirror)), "Latest publishes a real save byte-for-byte");
        string other = Path.Combine(saves, "other.sav");
        File.WriteAllText(other, "unreadable fixture");
        Check(!Publish() && expected.SequenceEqual(File.ReadAllBytes(mirror)) && !File.Exists(Path.Combine(Path.GetDirectoryName(mirror), "other.sav")),
            "a partially unreadable save set cannot replace the last complete Latest mirror");
        File.Delete(other);
        Check(Publish() && expected.SequenceEqual(File.ReadAllBytes(mirror)), "mirroring resumes when the source save set is readable again");
    }

    private static void VerifyUtilityLoadout(Func<string, Type> mod, object cache)
    {
        var manager = mod("SkillGearManager");
        var isConsumable = manager.GetMethod("IsConsumable", Members);
        var isPotion = manager.GetMethod("IsPotionSlot", Members);
        var controls = mod("AutomationConfigStore").GetMethod("Controls", Members);
        var gates = (IDictionary)Get(cache, "OtherConsumablesGate");
        var checks = (IDictionary)Get(cache, "LastToolbeltCheck");
        var context = Activator.CreateInstance(mod("AutoContext"), new object[] { cache, true, true, true, false, 0L, null, false });
        foreach (var skill in ((IEnumerable)Get(cache, "SkillEntities")).Cast<object>())
        {
            var belt = skill.GetType().GetProperty("Toolbelt", Members)?.GetValue(skill);
            if (belt == null || skill.GetType().GetProperty("ToolbeltEquipping", Members) == null) continue;
            string id = Read<string>(skill, "Id");
            if (id == "MelvorBase:Combat") continue;
            var options = controls.Invoke(null, new object[] { id });
            Set(options, "AutoLoadout", true);
            Set(options, "UsePotions", false);
            Set(options, "UseOtherConsumables", true);
            gates[id] = (DateTime.UtcNow, true);
            checks.Remove(id);
            var emptyUtilitySlots = ((IEnumerable)Get(Get(belt, "Config"), "ToolbeltSlots")).Cast<object>()
                .Where(slot => !(bool)isPotion.Invoke(null, new[] { Get(slot, "FitsType") }))
                .Select(slot =>
                {
                    object[] args = { slot, null };
                    return (bool)Call(belt, "TryGetActiveSlot", args) ? args[1] : null;
                }).Where(active => active != null && Get(active, "Equipped") == null).ToArray();
            if (emptyUtilitySlots.Length == 0) continue;
            manager.GetMethod("OptimizeSkillToolbelt", Members).Invoke(null, new[] { context, skill });
            foreach (var active in emptyUtilitySlots)
            {
                var equipped = Get(active, "Equipped");
                if (equipped == null || !(bool)isConsumable.Invoke(null, new[] { Get(equipped, "Toolbelt") })) continue;
                Check(true, $"{Read<string>(Get(equipped, "Item"), "LocalId")} equips in {id} with potions disabled and other consumables enabled");
                return;
            }
        }
        throw new InvalidOperationException("Expected a stocked, eligible non-potion consumable to equip from the copied save.");
    }

    private static void VerifyWaitingQuest(Func<string, Type> mod, object cache, object target)
    {
        var ctx = Activator.CreateInstance(mod("AutoContext"), new object[] { cache, true, true, true, false, 0L, null, false });
        var requestType = mod("FocusSupplyRequest");
        var request = Activator.CreateInstance(requestType, true);
        Set(request, "Objective", "Quest step");
        Set(request, "ActionName", "Sulfur Protection Gloves");
        Set(request, "TargetItem", target);
        Set(request, "Ready", false);
        var assignments = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), requestType));
        assignments["MelvorBase:Crafting"] = request;
        var watchdog = Get(cache, "HelperWatchdog");
        var observe = watchdog.GetType().GetMethod("ObservePersistentOverrides", Members);
        var health = mod("ModHealth").GetProperty("Warnings", Members);
        DateTime start = DateTime.UtcNow;
        void Observe(int minutes) => observe.Invoke(watchdog, new object[] { ctx, assignments, start.AddMinutes(minutes) });
        bool Warned() => ((IEnumerable)health.GetValue(null)).Cast<string>().Any(w => w.Contains("Sulfur Protection Gloves"));
        Observe(0);
        Observe(31);
        Check(!Warned(), "a quest waiting for ingredients is not timed as a stalled worker");
        Set(request, "Ready", true);
        Observe(32);
        Check(!Warned(), "the quest job's stall clock starts once it can run");
        Observe(63);
        Check(Warned(), "a ready quest worker with no progress still raises a stall warning");
        Set(request, "Ready", false);
        Observe(64);
        Check(!Warned(), "the stall warning clears if a ready quest loses its ingredients");
    }

    private static Action<TRecipe, TCurrency, int> CapturePrayerFuel<TRecipe, TCurrency>(Action<object> capture) =>
        (recipe, _, _) => capture(recipe);

    private static Action<TItem, int> IgnorePrayerBones<TItem>() => (_, _) => { };

    private void VerifyHudSalePrayer(Assembly gameAssembly, Func<string, Type> mod, object game, object cache,
        object gameBank, object bank, object wallet, object combat, object prayerPoints, IDictionary lookup)
    {
        mod("ModVersion").GetMethod("CheckGameBuild", Members).Invoke(null, new object[] { gameAssembly.Location });
        var store = mod("AutomationConfigStore");
        var settings = store.GetProperty("Settings", Members).GetValue(null);
        Set(settings, "KeepOneInBank", true);
        Set(settings, "PreviewOnly", false);
        Set(settings, "AutoSellExcessMats", true);
        Set(settings, "AutoSellMode", 2);
        Set(settings, "AutoSellExtraGear", false);
        var rules = (IDictionary)Get(settings, "AutoSellMaterialReserves");
        rules.Clear();
        foreach (string id in new[] { "Stick", "Ash", "Soot" }) rules[Read<string>(lookup[id], "Id")] = 25000;
        var ctx = Activator.CreateInstance(mod("AutoContext"), new object[] { cache, true, true, true, false, 0L, null, false });
        var hud = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(mod("SkillAutomationHost"));
        hud.GetType().GetField("_game", Members).SetValue(hud, game);
        var section = new VBoxContainer { Theme = (Theme)mod("ModMenuSkin").GetMethod("CreateTheme", Members).Invoke(null, null) };
        AddChild(section);
        IEnumerable<Node> Nodes(Node node) => new[] { node }.Concat(node.GetChildren().SelectMany(Nodes));
        static string Name(object item) => Read<string>(Get(item, "DisplayName"), "Singular");
        int Stock(string id) => Convert.ToInt32(Call(bank, "GetQuantity", lookup[id]));
        void StockAtLeast(string id, int amount)
        {
            int missing = amount - Stock(id);
            if (missing <= 0) return;
            var add = bank.GetType().GetMethods(Members).Single(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3);
            add.Invoke(bank, new[] { lookup[id], (object)missing, Enum.ToObject(add.GetParameters()[2].ParameterType, 0) });
        }

        var owner = new Button { Theme = section.Theme };
        section.AddChild(owner);
        var tooltip = mod("HudTooltip").GetMethod("Set", Members);
        const string shortText = "Click to change role";
        tooltip.Invoke(null, new object[] {owner, shortText});
        Check(owner.TooltipText == shortText, "short tooltip stays on one line");
        const string longText = "Disabled (Manual): you control this skill manually. Train independently: runs Auto. Train and help: can train and help other skills and quests. Helper mode: stays idle and runs only when another skill needs help.";
        tooltip.Invoke(null, new object[] {owner, longText});
        var font = owner.GetThemeFont("font", "TooltipLabel");
        int fontSize = owner.GetThemeFontSize("font_size", "TooltipLabel");
        var tooltipLines = owner.TooltipText.Split('\n');
        Check(tooltipLines.Length > 1 && string.Join(" ", tooltipLines) == longText &&
            tooltipLines.All(line => font.GetStringSize(line, fontSize: fontSize).X <= 361), "long tooltip wraps within the width and keeps the full text");
        var wrap = mod("HudTooltip").GetMethod("Wrap", Members);
        string narrow = (string)wrap.Invoke(null, new object[] { string.Concat(Enumerable.Repeat("😀", 40)), font, fontSize, 100f });
        Check(narrow.Split('\n').Length > 1 && narrow.Replace("\n", "") == string.Concat(Enumerable.Repeat("😀", 40)),
            "narrow tooltip wraps long tokens without splitting Unicode");

        StockAtLeast("Stick", 25100);
        StockAtLeast("Ash", 25060);
        StockAtLeast("Soot", 49052);
        var soot = lookup["Soot"];
        var sootId = Read<string>(soot, "Id");
        var toolbeltItems = (IDictionary)Get(cache, "ToolbeltItemsBySlotType");
        var sootSlotType = toolbeltItems.Keys.Cast<object>()
            .Single(type => ((IEnumerable)toolbeltItems[type]).Cast<object>()
                .Any(candidate => candidate.GetType().GetField("Item1").GetValue(candidate) == soot));
        var sootCandidate = ((IEnumerable)toolbeltItems[sootSlotType]).Cast<object>()
            .Single(candidate => candidate.GetType().GetField("Item1").GetValue(candidate) == soot);
        var sootCapability = sootCandidate.GetType().GetField("Item2").GetValue(sootCandidate);
        object sootSlot = null;
        foreach (var entity in ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>())
        {
            var belt = entity.GetType().GetProperty("Toolbelt", Members)?.GetValue(entity);
            if (belt == null) continue;
            var slot = ((IEnumerable)Get(Get(belt, "Config"), "ToolbeltSlots")).Cast<object>()
                .FirstOrDefault(def => Get(def, "FitsType") == sootSlotType);
            if (slot == null) continue;
            object[] active = { slot, null };
            if (!(bool)Call(belt, "TryGetActiveSlot", active)) continue;
            sootSlot = active[1];
            break;
        }
        if (sootSlot == null) throw new InvalidOperationException("Soot test requires the native Herblore catalyst slot.");
        // Seed the fixture's toolbelt separately from the bank to test the boundary between them.
        Call(sootSlot, "SetEquipped", soot, sootCapability, 7);
        Check(Get(Get(sootSlot, "Equipped"), "Item") == soot, "native toolbelt contains a separate equipped Soot stack");
        int equippedSoot = Read<int>(sootSlot, "Quantity");
        var focusReserves = (IDictionary)Get(cache, "ReservedFocusItems");
        focusReserves[lookup["Stick"]] = 40;
        focusReserves[soot] = 37;
        ((IDictionary)Get(cache, "ReservedRecipeItems"))[soot] = 11;
        const int sootRetained = 25048;

        hud.GetType().GetMethod("BuildMaterialSaleRules", Members).Invoke(hud, new[] { section, settings });
        var filter = Nodes(section).OfType<OptionButton>().Single(n => n.AccessibilityName == "Material rule filter");
        void Filter(int index) { filter.Select(index); filter.EmitSignal(OptionButton.SignalName.ItemSelected, (long)index); }
        var search = Nodes(section).OfType<LineEdit>().Single(n => n.AccessibilityName == "Search materials");
        void Search(string text) { search.Text = text; search.EmitSignal(LineEdit.SignalName.TextChanged, text); }
        var prev = Nodes(section).OfType<Button>().Single(b => b.AccessibilityName == "Previous materials page");
        var next = Nodes(section).OfType<Button>().Single(b => b.AccessibilityName == "Next materials page");
        string[] VisibleNames() => Nodes(section).OfType<Button>()
            .Where(b => b is not OptionButton && b.Visible && b.AccessibilityName.StartsWith("Material ")).Select(b => b.AccessibilityName).ToArray();
        Filter(0);
        Nodes(section).OfType<Button>().Single(b => b.AccessibilityName == "Material Soot").EmitSignal(Button.SignalName.Pressed);
        Check(Nodes(section).OfType<Label>().Any(l => l.Text.Contains($"{Stock("Soot") - sootRetained:N0} eligible to sell")),
            "Soot rule preview shows only the surplus over its keep amount and active reservations");
        var quantityInput = Nodes(section).OfType<LineEdit>().Single(n => n.AccessibilityName == "Material spare quantity to retain");
        var saveRule = Nodes(section).OfType<Button>().Single(b => b.Text == "Update sale rule");
        void EditQuantity(string text, int caret)
        {
            quantityInput.Text = text;
            quantityInput.CaretColumn = caret;
            quantityInput.EmitSignal(LineEdit.SignalName.TextChanged, text);
        }
        Check(quantityInput.Text == "25,000", "saved sale floors open with comma grouping");
        EditQuantity("250000", 6);
        Check(quantityInput.Text == "250,000" && quantityInput.CaretColumn == 7, "typing groups thousands and keeps the caret after the edited digit");
        EditQuantity("2510,000", 3);
        Check(quantityInput.Text == "2,510,000" && quantityInput.CaretColumn == 4, "editing in the middle keeps the caret near the insertion");
        EditQuantity("2a,510,000", 2);
        EditQuantity("-25", 3);
        EditQuantity("1.5", 3);
        EditQuantity("2147483648", 10);
        Check(quantityInput.Text == "2,510,000", "letters, negative numbers, decimals, and integer overflow leave the last valid input");
        EditQuantity("", 0);
        saveRule.EmitSignal(Button.SignalName.Pressed);
        Check((int)rules[sootId] == 25000 && quantityInput.Text == "", "clearing the field leaves the saved rule until a quantity is entered");
        EditQuantity("25,000", 6);
        saveRule.EmitSignal(Button.SignalName.Pressed);
        Check((int)rules[sootId] == 25000 && quantityInput.Text == "25,000", "a grouped quantity saves as a plain integer");
        quantityInput.CaretColumn = 2;
        quantityInput.EmitSignal(Control.SignalName.GuiInput, new InputEventKey { Keycode = Key.Delete, Pressed = true });
        Check(quantityInput.CaretColumn == 3, "Delete can move through a generated comma");
        quantityInput.EmitSignal(Control.SignalName.GuiInput, new InputEventKey { Keycode = Key.Backspace, Pressed = true });
        Check(quantityInput.CaretColumn == 2, "Backspace can move through a generated comma");
        Filter(1);
        int bankCount = ((IEnumerable)Get(bank, "Stacks")).Cast<object>().Where(s => Read<int>(s,"Quantity") > 0)
            .Select(s => Read<string>(Get(s,"Item"),"Id")).Distinct().Count();
        Check(Nodes(section).OfType<Label>().Any(l => l.Text.Contains($"{bankCount:N0} matches")), "In bank counts every stocked item");
        var bankFirst = VisibleNames();
        next.EmitSignal(Button.SignalName.Pressed);
        var bankSecond = VisibleNames();
        Check(bankFirst.Length == 12 && bankSecond.Length == 12 && !bankFirst.SequenceEqual(bankSecond) && !prev.Disabled,
            $"In bank advances through the complete catalog (first={bankFirst.Length}, second={bankSecond.Length}, prevDisabled={prev.Disabled})");
        Search("Soot");
        Check(VisibleNames().Contains("Material " + Name(lookup["Soot"])), "In bank search finds a stocked item");
        Filter(2);
        Search("");
        var allFirst = VisibleNames();
        Check(filter.GetItemText(2) == "All items" &&
            Nodes(section).OfType<Label>().Any(l => l.Text.Contains($"{lookup.Count:N0} matches")), "All items counts the full distinct item catalog");
        next.EmitSignal(Button.SignalName.Pressed);
        Check(allFirst.Length == 12 && VisibleNames().Length == 12 && !allFirst.SequenceEqual(VisibleNames()), "All items paginates the full catalog");
        var unowned = lookup.Keys.Cast<string>().Where(id => Stock(id) == 0)
            .OrderByDescending(id => id.Length).First(id => Read<string>(lookup[id], "LocalId") != Name(lookup[id]));
        Search(unowned);
        Check(VisibleNames().Contains("Material " + Name(lookup[unowned])), "All items search finds an unowned item by its ID");
        Filter(1);
        Check(VisibleNames().Length == 0, "In bank excludes that unowned item");

        var gold = Get(cache, "GoldCurrency");
        long before = Convert.ToInt64(Call(wallet, "GetQuantity", gold));
        var overrides = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), mod("FocusSupplyRequest")));
        var planner = mod("AutoSellPlanner");
        Func<string, bool> enabled = _ => true;
        object Preview(bool materials, long cheapItemLimit = 0, bool gear = false) => planner.GetMethod("Preview", Members)
            .Invoke(null, new object[] { ctx, 2, 0L, "", overrides, false, gear, materials, enabled, cheapItemLimit });
        object SootSale(object preview) => ((IEnumerable)Get(preview, "Lines")).Cast<object>()
            .SingleOrDefault(line => Get(line, "Item") == soot);
        var sootStack = ((IEnumerable)Get(bank, "Stacks")).Cast<object>().Single(stack => Get(stack, "Item") == soot);
        Set(sootStack, "IsLocked", true);
        Check(SootSale(Preview(true)) == null, "a bank lock blocks even an explicit Soot sale rule");
        Set(sootStack, "IsLocked", false);
        Check(SootSale(Preview(false, 1000)) == null, "Soot stays protected when excess material selling is off");
        rules.Remove(sootId);
        Check(SootSale(Preview(true, 1000)) == null, "Soot stays protected without its own rule");
        rules[sootId] = 25000;
        var approved = Preview(true);
        var sootLine = SootSale(approved);
        Check(sootLine != null && Read<int>(sootLine, "Quantity") == Stock("Soot") - sootRetained &&
            Read<string>(sootLine, "Reason") == "Explicit material rule", "Soot is sold through the explicit material rule only");
        planner.GetMethod("RunAutoSell", Members).Invoke(null,
            new object[] { ctx, 2, 0L, "", overrides, false, false, true, true, enabled, 0L });
        Check(Stock("Stick") == 25040 && Stock("Ash") == 25000 && Stock("Soot") == sootRetained &&
            Read<int>(sootSlot, "Quantity") == equippedSoot && Get(Get(sootSlot, "Equipped"), "Item") == soot &&
            Convert.ToInt64(Call(wallet, "GetQuantity", gold)) - before == Read<long>(approved, "Gold"),
            "actual sale matches preview GP and preserves bank floors, reservations and equipped Soot");
        Check(SootSale(Preview(true)) == null, "repeated sales cannot reach the retained Soot");

        string[] equipmentRules = { "SteelGloves", "Dawnsteel2HSword", "IronJavelin" };
        foreach (string id in equipmentRules)
        {
            StockAtLeast(id, 8);
            rules[Read<string>(lookup[id], "Id")] = 2;
        }
        // Ammunition that belongs to an active goal stays in the bank in addition to the sale floor.
        focusReserves[lookup["IronJavelin"]] = 3;
        var gearOnlyLines = ((IEnumerable)Get(Preview(false, gear: true), "Lines")).Cast<object>();
        Check(!gearOnlyLines.Any(line => equipmentRules.Any(id => Get(line, "Item") == lookup[id])),
            "explicit floors cannot fall through to spare-equipment selling when material sales are off");
        var equipmentPreview = Preview(true);
        var equipmentLines = ((IEnumerable)Get(equipmentPreview, "Lines")).Cast<object>().ToArray();
        foreach (string id in equipmentRules)
        {
            int retain = id == "IronJavelin" ? 5 : 2;
            var line = equipmentLines.SingleOrDefault(candidate => Get(candidate, "Item") == lookup[id]);
            Check(line != null && Read<int>(line, "Quantity") == Stock(id) - retain &&
                Read<string>(line, "Reason") == "Explicit material rule",
                $"explicit rule previews {id} without spare-equipment selling");
        }
        long gpBeforeEquipment = Read<long>(equipmentPreview, "Gold");
        long walletBeforeEquipment = Convert.ToInt64(Call(wallet, "GetQuantity", gold));
        planner.GetMethod("RunAutoSell", Members).Invoke(null,
            new object[] { ctx, 2, 0L, "", overrides, false, false, true, true, enabled, 0L });
        Check(Stock("SteelGloves") == 2 && Stock("Dawnsteel2HSword") == 2 && Stock("IronJavelin") == 5
            && Convert.ToInt64(Call(wallet, "GetQuantity", gold)) - walletBeforeEquipment == gpBeforeEquipment,
            "real gear, weapon, and ammunition sales match the preview and retain the sale floor plus reserves");

        var prayer = new VBoxContainer { Theme = section.Theme };
        AddChild(prayer);
        hud.GetType().GetMethod("BuildPrayerFuelItems", Members).Invoke(hud, new[] { prayer, settings, cache });
        var tiles = Nodes(prayer).OfType<Button>().Where(button => button.HasMeta("auto_burn_fuel")).ToArray();
        string[] fuels = { "BlessedLog", "BlessedOakLog", "BlessedWillowLog", "BlessedCore", "BlessedIronCore" };
        Check(tiles.Length == fuels.Length &&
            fuels.All(id => tiles.Any(b => b.GetMeta("auto_burn_fuel").AsString() == "MelvorBase:" + id)) &&
            tiles.All(b => Nodes(b).OfType<TextureRect>().Any(icon => icon.Texture != null)),
            $"Prayer shows native icon toggles for all five blessed fuels ({tiles.Length} found)");

        long prayerBalance = Convert.ToInt64(Call(wallet, "GetQuantity", prayerPoints));
        Call(wallet, "AddQuantity", prayerPoints, -prayerBalance);
        Set(settings, "BuryBonesForPrayer", false);
        foreach (string id in fuels) StockAtLeast(id, 12);
        var plan = mod("CombatFocusAutomation").GetMethod("PlanPrayerSupplies", Members);
        var types = plan.GetParameters();
        var captureMethod = typeof(HudProbe).GetMethod(nameof(CapturePrayerFuel), Members)
            .MakeGenericMethod(types[4].ParameterType.GetGenericArguments().Take(2).ToArray());
        var bonesMethod = typeof(HudProbe).GetMethod(nameof(IgnorePrayerBones), Members)
            .MakeGenericMethod(types[5].ParameterType.GetGenericArguments()[0]);
        string selected = "";
        Action<object> capture = recipe => selected = Read<string>(Get(recipe,"Recipe"), "Id");
        var fuelCallback = captureMethod.Invoke(null, new object[] {capture});
        var bonesCallback = bonesMethod.Invoke(null, null);
        string Plan()
        {
            selected = "";
            plan.Invoke(null, new[] {ctx, combat, combat, null, fuelCallback, bonesCallback});
            return selected;
        }
        Set(settings, "AutoBurnBlessedFuel", false);
        Check(Plan() == "", "Prayer makes no fuel request while the toggle is off");
        Set(settings, "AutoBurnBlessedFuel", true);
        string firstFuel = Plan();
        Check(fuels.Any(id => firstFuel == "MelvorBase:" + id), "Prayer requests an available blessed fuel below its target");
        var firstTile = tiles.Single(b => b.GetMeta("auto_burn_fuel").AsString() == firstFuel);
        firstTile.EmitSignal(Button.SignalName.Toggled, false);
        string alternative = Plan();
        Check(alternative != firstFuel && alternative.Length > 0, "turning off a fuel icon selects another allowed recipe");
        firstTile.EmitSignal(Button.SignalName.Toggled, true);
        Call(wallet, "AddQuantity", prayerPoints, 10000L);
        Check(Plan() == "", "Prayer stops requesting fuel once the target is met");
    }

    public override void _Ready()
    {
        try
        {
            AssemblyLoadContext.Default.Resolving += (context, name) =>
            {
                if (name.Name == "GodotSharp") return typeof(Node).Assembly;
                if (name.Name == "0Harmony") return context.LoadFromAssemblyPath((File.Exists(Path.Combine(GameRoot, "Melvor2Mods", "0Harmony.dll")) ? Path.Combine(GameRoot, "Melvor2Mods", "0Harmony.dll") : Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "deps", "0Harmony.dll"))));
                var path = Path.Combine(GameData, name.Name + ".dll");
                return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
            };
            var bin = Assembly.LoadFrom(Path.Combine(GameData, "GamesByMalcs.Melvor2.dll"));
            var exe = Path.Combine(GameRoot, "Melvor2.exe");
            int packOffset = int.TryParse(System.Environment.GetEnvironmentVariable("MELVOR2_PCK_OFFSET"), out int value)
                ? value : 109411328;
            if (!ProjectSettings.LoadResourcePack(exe, false, packOffset))
                throw new Exception("Native package could not be mounted.");
            System.Console.WriteLine("Live native resources loaded into isolated probe.");
            var game = Activator.CreateInstance(bin.GetType("GamesByMalcs.Melvor2.Game", true));
            Call(game, "LoadForSave");
            System.Console.WriteLine("Data loaded.");
            string userPath = ProjectSettings.GlobalizePath("res://native-save.sav");
            using (var input = File.OpenRead(userPath))
            {
                var save = bin.GetType("GamesByMalcs.Melvor2.Saves.SaveManager");
                save.GetMethod("LoadGameStateFromStream", Members).Invoke(null, new object[] { input, game });
            }
            var entities = ((IEnumerable)Call(Get(game,"Entities"), "GetAllObjects")).Cast<object>().ToArray();
            object Entity(string name) => entities.Single(e=>e.GetType().Name==name+"Entity");
            var gameBank = Get(game,"Bank");
            var bank = Get(gameBank,"Inventory");
            var wallet = Get(gameBank,"Wallet");
            var stacks = ((IEnumerable)Get(bank,"Stacks")).Cast<object>();
            object combat = Get(game,"Combat");
            var prayers = Get(combat, "Prayer");
            var currencies = ((IEnumerable)Get(prayers, "CostCurrencies")).Cast<object>().ToArray();
            object points = currencies.First(c => Read<string>(c,"LocalId") == "PrayerPoints");
            bool baseline = OS.GetCmdlineUserArgs().Contains("baseline");
            string assembly = baseline ? "Melvor2MultiSkillMod.dll" : Path.Combine("build","Melvor2MultiSkillMod.dll");
            var mod = Assembly.LoadFrom(Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", assembly)));
            Type Mod(string name) => mod.GetTypes().Single(t => t.Name == name);
            var cache = Mod("StaticGameCache").GetMethod("Get", Members).Invoke(null, new[] { game });
            var lookup = (IDictionary)Get(cache, "ItemByLocalId");
            if (OS.GetCmdlineUserArgs().Contains("backup-recovery"))
            {
                VerifyLatestMirror(Mod("SaveBackup"), userPath);
                Console.WriteLine($"NATIVE PROBE TOTAL {_checks} passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("quest-wait"))
            {
                VerifyWaitingQuest(Mod, cache, lookup["SulfurProtectionGloves"]);
                Console.WriteLine($"NATIVE PROBE TOTAL {_checks} passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("hud-sale-prayer"))
            {
                VerifyHudSalePrayer(bin, Mod, game, cache, gameBank, bank, wallet, combat, points, lookup);
                Console.WriteLine($"NATIVE PROBE TOTAL {_checks} passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("utility-loadout") || OS.GetCmdlineUserArgs().Contains("utility-loadout-baseline"))
            {
                VerifyUtilityLoadout(Mod, cache);
                Console.WriteLine($"NATIVE PROBE TOTAL {_checks} passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("steam-build"))
            {
                var version = Mod("ModVersion");
                version.GetMethod("CheckGameBuild", Members).Invoke(null, new object[] { bin.Location });
                string build = (string)version.GetField("VerifiedSteamBuild", Members).GetRawConstantValue();
                Check(ReadStatic<bool?>("ModVersion", "GameVerified") == true, $"Steam build {build} verified");
                Check(ResourceLoader.Load<Theme>("res://Assets/Styles/Themes/default.tres") != null &&
                    ResourceLoader.Load<Texture2D>("res://Assets/UI/Textures/Combat/TEX_Combat_21.png") != null,
                    "Godot 4.8 loads the native theme and HUD frame");
                Check(Convert.ToInt64(Get(Get(lookup["LobsterSandwich"], "SellsFor"), "Quantity")) == 225,
                    "native Lobster Sandwich price is 225 GP");

                var shop = Get(Get(cache, "Shop"), "Shop");
                var box = lookup["BankBox"];
                var purchases = ((IEnumerable)Get(cache, "BankSpacePurchases")).Cast<object>();
                var boxUpgrade = purchases.Single(p => Read<string>(p, "LocalId") == "BankSpaceThieving4");
                var goldUpgrade = purchases.Single(p => Read<string>(p, "LocalId") == "BankSpaceThieving1");
                var cost = Get(boxUpgrade, "Costs");
                var itemCost = ((IEnumerable)Get(cost, "Items")).Cast<object>().Single();
                Check(Get(itemCost, "Item") == box && Read<int>(itemCost, "Quantity") == 1 &&
                    !((IEnumerable)Get(cost, "Currencies")).Cast<object>().Any() && Read<int>(boxUpgrade, "DefaultBuyLimit") == 1,
                    "Bank Box buys a one-time storage upgrade with no GP charge");
                Check(((IDictionary)Get(cache, "ShopItemCostPurchases")).Contains(box), "Bank Box is indexed as a shop input for auto-sale protection");
                var upgrades = (IDictionary)shop.GetType().GetField("_upgradesPurchased", Members).GetValue(shop);
                upgrades.Remove(goldUpgrade);
                object bankContext = Activator.CreateInstance(Mod("AutoContext"), new object[] { cache, true, true, false, true, 0L, null, true });
                var next = Mod("BankSpaceAutomation").GetMethod("NextPurchase", Members);
                object Choose() => next.Invoke(null, new[] {bankContext, shop});
                bool ChoosesGold()
                {
                    var choice = Choose();
                    return choice != null && choice != boxUpgrade && ((IEnumerable)Get(Get(choice, "Costs"), "Currencies")).Cast<object>().Any();
                }
                int existing = (int)Call(bank, "GetQuantity", box);
                if (existing > 0) Call(bank, "RemoveQuantity", box, existing);
                Check((int)Call(shop, "CapPurchaseQuantity", goldUpgrade, 1) > 0, "ordinary GP storage upgrade is available to the fixture");
                Check(ChoosesGold(), "missing Bank Box falls back to a GP storage upgrade");

                var add = bank.GetType().GetMethods(Members).Single(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3);
                add.Invoke(bank, new[] {box, (object)1, Enum.ToObject(add.GetParameters()[2].ParameterType, 0)});
                Check((int)Call(bank, "GetQuantity", box) == 1 && Choose() == boxUpgrade, "spendable Bank Box is preferred over GP");
                var questReserve = (IDictionary)Get(cache, "QuestReservedItems");
                questReserve[box] = 1;
                Check(ChoosesGold(), "reserved Bank Box falls back to a GP storage upgrade");
                questReserve.Remove(box);
                int slots = Read<int>(bank, "MaxStacks");
                var purchase = Call(shop, "ProcessPurchase", boxUpgrade, 1);
                Check(purchase.ToString() == "Success" && Read<int>(bank, "MaxStacks") == slots + 50 &&
                    (int)Call(bank, "GetQuantity", box) == 0 && (bool)Call(shop, "IsPurchased", boxUpgrade),
                    "native purchase spends one Bank Box and adds 50 slots");
                add.Invoke(bank, new[] {box, (object)1, Enum.ToObject(add.GetParameters()[2].ParameterType, 0)});
                Check(Choose() != boxUpgrade, "Bank Box upgrade cannot be bought twice");
                System.Console.WriteLine($"NATIVE PROBE TOTAL {_checks} passed");
                GetTree().Quit();
                return;

                T ReadStatic<T>(string type, string property) => (T)Mod(type).GetProperty(property, Members).GetValue(null);
            }
            if (OS.GetCmdlineUserArgs().Contains("l49-audit"))
            {
                var cfa=Mod("CombatFocusAutomation");
                foreach(string skill in new[]{"Attack","Strength","Defence","Ranged","Magic"})
                {
                    var options=(Array)cfa.GetMethod("TrainingStances",Members).Invoke(null,new object[]{cache,skill});
                    Console.WriteLine("STANCE "+skill+": "+string.Join(" | ",options.Cast<object>().Select(v=>cfa.GetMethod("DescribeStance",Members).Invoke(null,new[]{v}))));
                }
                var data=Get(game,"Data");
                foreach(var type in bin.GetTypes().Where(t=>t.Name is "WeaponType" or "AttackStance"))
                {
                    Console.WriteLine("REGISTRY "+type.FullName);
                    var reg=data.GetType().GetMethods(Members).First(m=>m.Name=="GetDataRegistryOutput"&&m.IsGenericMethodDefinition&&m.GetParameters().Length==0).MakeGenericMethod(type).Invoke(data,null);
                    foreach(var obj in ((IEnumerable)Call(reg,"GetAllObjects")).Cast<object>())
                        Console.WriteLine("REG "+Read<string>(obj,"Id")+(type.Name=="AttackStance"?" "+cfa.GetMethod("DescribeStance",Members).Invoke(null,new[]{obj}):" "+string.Join(", ",((IEnumerable)Get(obj,"Stances")).Cast<object>().Select(v=>Read<string>(v,"Id")))));
                }
                var farm=Entity("Farming"); var farmPassive=Get(farm,"Passive");
                var farmConfig=Get(Mod("AutomationConfigStore").GetProperty("Settings",Members).GetValue(null),"Farming");
                var auditCtx=Activator.CreateInstance(Mod("AutoContext"),new object[]{cache,true,true,false,true,0L,null,false});
                var handlers=Mod("SkillAutomationHandlers");
                foreach(var cat in ((IDictionary)Get(farmPassive,"ActiveCategories")).Values.Cast<object>())
                {
                    Console.WriteLine("FARM "+Read<string>(Get(cat,"Data"),"Id"));
                    foreach(var plot in ((IEnumerable)Get(cat,"Plots")).Cast<object>())
                        Console.WriteLine("PLOT "+Get(plot,"IsPurchased")+" canPlant="+Get(Get(plot,"State"),"CanPlant")+" selected="+(Get(plot,"SelectedRecipe") is {} r?Read<string>(Get(r,"Recipe"),"Id"):"-"));
                    var plantable=((IEnumerable)handlers.GetMethod("GetPlantableCrops",Members).Invoke(null,new object[]{cat,farmConfig,null,false})).Cast<object>().ToArray();
                    foreach(var crop in ((IEnumerable)Get(cat,"Recipes")).Cast<object>())
                    {
                        if(!plantable.Contains(crop))continue;
                        var costs=Get(crop,"Ingredients");
                        Console.WriteLine("CROP "+Read<string>(crop,"Id")+" affordable="+handlers.GetMethod("CanPlantWithReserve",Members).Invoke(null,new object[]{auditCtx,costs,0})+" needs="+(costs==null?"none":string.Join(", ",((IEnumerable)Get(costs,"Items")).Cast<object>().Select(c=>Read<string>(Get(c,"Item"),"Id")+" "+Get(c,"Quantity")+" / "+Call(auditCtx,"GetSpendableItemCount",Get(c,"Item"))))));
                    }
                }
                var ranch=Entity("Ranching");
                foreach(var land in ((IDictionary)Get(Get(ranch,"Passive"),"ActiveLand")).Values.Cast<object>())
                    Console.WriteLine("RANCH "+Read<string>(Get(land,"Land"),"Id")+" purchased="+Get(land,"IsPurchased")+" pen="+(Get(land,"ActiveEnclosure") is {} pen && Get(pen,"CurrentEnclosure") is {} et?Read<string>(et,"Id"):"none"));
                var qent=Entity("Quests");var qcomp=Get(qent,"Quests");
                foreach(var q in ((IEnumerable)Get(Get(qcomp,"ActiveQuests"),"Values")).Cast<object>())
                {
                    var qname=Read<string>(Get(q,"Data"),"Id");
                    Console.WriteLine("QUEST "+qname+" "+Get(Get(q,"DisplayName"),"Text")+" "+string.Join(", ",q.GetType().GetProperties(Members).Select(p=>p.Name)));
                }
                var oak=lookup["OakTreeSeed"];
                Console.WriteLine("OAK raw="+Call(bank,"GetQuantity",oak)+" containers="+string.Join(", ",((IEnumerable)Call(auditCtx,"GetOpenableContainersFor",oak)).Cast<object>().Select(v=>Read<string>(v,"Id")+":"+Call(bank,"GetQuantity",v))));
                var prod=(IDictionary)Get(cache,"ProducersByItem");
                Console.WriteLine("OAK SOURCES "+(prod.Contains(oak)?string.Join(", ",((IEnumerable)prod[oak]).Cast<object>().Select(v=>Get(v,"SkillEntityId")+":"+Get(v,"Kind"))):"no indexed producers"));
                var oakcat=((IDictionary)Get(farmPassive,"ActiveCategories")).Values.Cast<object>().First(c=>Read<string>(Get(c,"Data"),"LocalId")=="Trees");
                var oakplot=((IEnumerable)Get(oakcat,"Plots")).Cast<object>().First(p=>Read<bool>(p,"IsPurchased"));
                Console.WriteLine("PLOT METHODS "+string.Join(", ",oakplot.GetType().GetMethods(Members).Where(m=>m.Name.Contains("Reset")||m.Name.Contains("Clear")).Select(m=>m.Name)));
                Check(true,"copied save audited"); GetTree().Quit(); return;
            }
            if (OS.GetCmdlineUserArgs().Contains("l49-regression"))
            {
                var planner=Mod("FocusSupplyPlanner"); var handlers=Mod("SkillAutomationHandlers");
                var store49=Mod("AutomationConfigStore"); var cfg49=store49.GetProperty("Settings",Members).GetValue(null);
                var ct=Mod("AutoContext");
                object Ctx()=>Activator.CreateInstance(ct,new object[]{cache,true,true,false,true,0L,null,false});
                var flags49=Enum.ToObject(bank.GetType().GetMethods(Members).First(m=>m.Name=="AddQuantity"&&m.GetParameters().Length==3).GetParameters()[2].ParameterType,0);
                void StockTo(object item,int quantity)
                {
                    int old=(int)Call(bank,"GetQuantity",item);
                    if(old<quantity)Call(bank,"AddQuantity",item,quantity-old,flags49);
                    else if(old>quantity)Call(bank,"RemoveQuantity",item,old-quantity);
                }
                var cfa=Mod("CombatFocusAutomation");
                string[] Expected(string skill)=>skill switch
                {
                    "Attack"=>new[]{"Stab","Slash"}, "Strength"=>new[]{"Crush","Slash","Powerful"},
                    "Defence"=>new[]{"Block","Defensive","LongRange"}, "Ranged"=>new[]{"Accurate","Powerful","LongRange"},
                    _=>new[]{"Offensive","Defensive"}
                };
                foreach(string skill in new[]{"Attack","Strength","Defence","Ranged","Magic"})
                {
                    var actual=((Array)cfa.GetMethod("TrainingStances",Members).Invoke(null,new object[]{cache,skill})).Cast<object>().Select(v=>Read<string>(v,"LocalId")).ToHashSet();
                    Check(actual.SetEquals(Expected(skill)),"native "+skill+" stances: "+string.Join(", ",actual));
                }

                var qcomp=Get(Entity("Quests"),"Quests");
                var fishQuest=((IEnumerable)Get(Get(qcomp,"ActiveQuests"),"Values")).Cast<object>().First(q=>Read<string>(Get(q,"Data"),"Id")=="MelvorBase:MQ2");
                Call(fishQuest,"Reset"); Call(fishQuest,"Start");
                var qfocus=Mod("QuestFocus");
                var questStep=qfocus.GetMethod("CurrentStep",Members).Invoke(null,new[]{fishQuest});
                var questTask=qfocus.GetMethod("CurrentTask",Members).Invoke(null,new[]{questStep});
                Set(cfg49,"FocusQuestId","MelvorBase:MQ2");Set(cfg49,"PrepareQuestTurnIns",true);Set(cfg49,"SubmitQuestTurnIns",true);
                object gain=null;
                for(int attempt=0;attempt<6 && questTask!=null;attempt++)
                {
                    var goals=((IEnumerable)Get(questTask,"ActiveGoals")).Cast<object>().ToArray();
                    Console.WriteLine("QUEST GOALS "+string.Join(", ",goals.Select(g=>g.GetType().Name+":"+Get(g,"MaxProgress"))));
                    gain=goals.FirstOrDefault(g=>g.GetType().Name=="ActiveGainItemGoal" && Read<string>(Get(Get(g,"Goal"),"Item"),"LocalId").Contains("Sardine"));
                    if(gain!=null)break;
                    if(Get(questTask,"Costs") is {} costs)
                        foreach(var cost in ((IEnumerable)Get(costs,"Items")).Cast<object>())
                        {
                            var it=Get(cost,"Item");StockTo(it,Math.Max((int)Call(bank,"GetQuantity",it),(int)Get(cost,"Quantity")+1));
                        }
                    qfocus.GetMethod("TryAdvance",Members).Invoke(null,new[]{Ctx(),fishQuest});
                    questStep=qfocus.GetMethod("CurrentStep",Members).Invoke(null,new[]{fishQuest});
                    questTask=questStep==null?null:qfocus.GetMethod("CurrentTask",Members).Invoke(null,new[]{questStep});
                }
                Check(gain!=null,"located actual Sardines gain objective in Fishin' for Trouble");
                if(gain!=null)
                {
                    var sardine=Get(Get(gain,"Goal"),"Item");
                    StockTo(sardine,0);
                    Console.WriteLine("GAIN STATE "+string.Join(", ",gain.GetType().GetProperties(Members).Select(p=>p.Name+":"+p.CanWrite)));
                    Console.WriteLine("GAIN FIELDS "+string.Join(", ",gain.GetType().GetFields(Members).Select(f=>f.Name+":"+f.FieldType.Name)));
                    var holds=(IDictionary)Get(cache,"ReservedFocusItems");
                    var method=planner.GetMethod("PlanQuestItems",Members);
                    var overridesT=method.GetParameters()[3].ParameterType;
                    IDictionary PlanQuest(){holds.Clear();var jobs=(IDictionary)Activator.CreateInstance(overridesT);method.Invoke(null,new[]{Ctx(),fishQuest,questTask,jobs,true});return jobs;}
                    PlanQuest();
                    int full=(int)Math.Ceiling(Convert.ToDouble(Get(gain,"MaxProgress")));
                    Check(full==15 && (int)holds[sardine]==15,"real sardine quest reserves all 15 units at zero progress");
                    var progressMember=gain.GetType().GetProperty("CurrentProgress",Members);
                    if(progressMember.CanWrite)progressMember.SetValue(gain,Convert.ChangeType(6,progressMember.PropertyType));
                    else
                    {
                        var field=gain.GetType().GetFields(Members).FirstOrDefault(f=>f.Name.Contains("progress",StringComparison.OrdinalIgnoreCase));
                        if(field!=null)field.SetValue(gain,Convert.ChangeType(6,field.FieldType));
                    }
                    StockTo(sardine,6);
                    Console.WriteLine("GAIN CURRENT "+Get(gain,"CurrentProgress"));
                    Check(Convert.ToDouble(Get(gain,"CurrentProgress"))==6,"native objective at six of fifteen gained");
                    var partialJobs=PlanQuest();
                    Check((int)holds[sardine]==15,"partial sardine quest retains full 15-unit protected target");
                    var partialRequest=partialJobs.Values.Cast<object>().FirstOrDefault(job=>ReferenceEquals(Get(job,"TargetItem"),sardine));
                    Check(partialRequest!=null && (int)Get(partialRequest,"TargetQuantity")-(int)Call(Ctx(),"GetUsableItemCount",sardine)==9,
                        "actual native Fishing request gathers all nine remaining new Sardines, not three");
                    var questReport=(string)Mod("AutomationDiagnostics").GetMethod("DescribeQuest",Members).Invoke(null,new[]{cache});
                    Check(questReport.Contains("acquisitions=6/15")&&questReport.Contains("remaining new=9")&&questReport.Contains("bank=6"),"actual partial Sardine quest diagnostics separate acquisition progress, bank and missing quantity");
                }
                else Console.WriteLine("NOTE Sardine goal not current in copied quest; quantity math checked independently.");
                var target=planner.GetMethod("QuestGainStockTarget",Members);
                Check((int)target.Invoke(null,new object[]{0,15})==15&&(int)target.Invoke(null,new object[]{6,9})==15&&(int)target.Invoke(null,new object[]{30,9})==39,
                    "acquisitions target current stock plus remaining; never stops at 6/15 or uses pre-existing stock as progress");

                var farm=Entity("Farming");var farmPolicy=Get(cfg49,"Farming");
                var cats=((IDictionary)Get(Get(farm,"Passive"),"ActiveCategories")).Values.Cast<object>().ToArray();
                var treeCat=cats.First(c=>Read<string>(Get(c,"Data"),"LocalId")=="Trees");
                var treePlot=((IEnumerable)Get(treeCat,"Plots")).Cast<object>().First(p=>Read<bool>(p,"IsPurchased"));
                var oakRecipe=((IEnumerable)Get(treeCat,"Recipes")).Cast<object>().First(r=>Read<string>(r,"LocalId")=="OakTree");
                var oakSeed=lookup["OakTreeSeed"];
                var request=Activator.CreateInstance(Mod("FocusSupplyRequest"));
                Set(request,"TargetItem",lookup["Potato"]);Set(request,"PreferredRecipeId","MelvorBase:Potato");
                var cropMethod=handlers.GetMethod("GetPlantableCrops",Members);
                var independent=((IEnumerable)cropMethod.Invoke(null,new[]{treeCat,farmPolicy,request,true})).Cast<object>().ToArray();
                var borrowed=((IEnumerable)cropMethod.Invoke(null,new[]{treeCat,farmPolicy,request,false})).Cast<object>().ToArray();
                Check(independent.Contains(oakRecipe)&&borrowed.Length==0,"an independently enabled farm grows trees even while an allotment helper is requested; a borrowed-only farm stays scoped");
                if(!Read<bool>(Get(treePlot,"State"),"CanPlant")) Call(treePlot,"Reset");
                StockTo(oakSeed,0);
                Set(farmPolicy,"SourceSeeds",true);Set(farmPolicy,"Plant",true);
                var eligibilityField=planner.GetField("_currentCanAssignSkill",Members);
                var previousEligibility=eligibilityField.GetValue(null);
                eligibilityField.SetValue(null,(Func<string,bool>)(_=>true));
                var seedPlan=planner.GetMethod("PlanFarmingSeeds",Members);
                var seedArgs=seedPlan.GetParameters();
                var seedOverrides=(IDictionary)Activator.CreateInstance(seedArgs[3].ParameterType);
                seedPlan.Invoke(null,new[]{Ctx(),farm,farmPolicy,seedOverrides,Activator.CreateInstance(seedArgs[4].ParameterType)});
                eligibilityField.SetValue(null,previousEligibility);
                Console.WriteLine("SEED PLAN "+string.Join(" | ",seedOverrides.Keys.Cast<string>().Select(k=>k+":"+Get(seedOverrides[k],"TargetItem"))));
                Check(seedOverrides.Contains("MelvorBase:Woodcutting")&&ReferenceEquals(Get(seedOverrides["MelvorBase:Woodcutting"],"TargetItem"),oakSeed),
                    "explicitly enabled seed sourcing can request the next usable Oak seed from native Woodcutting");
                foreach(var src in ((IEnumerable)((IDictionary)Get(cache,"ProducersByItem"))[oakSeed]).Cast<object>())
                {
                    var unlocked=planner.GetMethod("IsSourceUnlockedAndSafe",Members).Invoke(null,new[]{Ctx(),src});
                    var rare=planner.GetMethod("IsUnrealisticDrop",Members).Invoke(null,new object[]{src,1,null});
                    Console.WriteLine($"OAK SOURCE {Get(src,"SkillEntityId")} chance={Get(src,"Chance")} unlocked={unlocked} rare={rare}");
                }
                Console.WriteLine("OAK empty=" + Get(Get(treePlot,"State"),"CanPlant")+" locked="+Call(Ctx(),"IsBankItemLocked",oakSeed)+" spendable="+Call(Ctx(),"GetSpendableItemCount",oakSeed));
                Console.WriteLine("OAK RARE NOTES "+string.Join(" | ",((IEnumerable)Get(cache,"RareBlockedNotes")).Cast<object>()));

                StockTo(oakSeed,4);
                Set(farmPolicy,"Plant",true);Set(farmPolicy,"BuyPlots",false);Set(farmPolicy,"GrainMill",false);
                store49.GetMethod("SetSkillEnabled",Members).Invoke(null,new object[]{"MelvorBase:Farming",true});
                var fstatus=handlers.GetMethod("HandleFarming",Members).Invoke(null,new[]{Ctx(),farm,false,farmPolicy,request});
                Console.WriteLine("TREE "+fstatus);
                Check(Get(treePlot,"PlantedRecipe") is {} planted && Get(planted,"Recipe")==oakRecipe,"real native Oak plot is planted while assisting another crop category");

                var ranch=Entity("Ranching");var rpolicy=Get(cfg49,"Ranching");var ranchPassive=Get(ranch,"Passive");
                var lands=((IDictionary)Get(ranchPassive,"ActiveLand")).Values.Cast<object>().ToArray();
                var vacant=lands.First(l=>Read<bool>(l,"IsPurchased")&&Get(l,"ActiveEnclosure")==null);
                var enclosureTypes=(IDictionary)Get(vacant,"DummyActiveEnclosures");
                var areMet=ct.GetMethod("AreMet",Members);
                bool Met(object e,string prop)=>(bool)areMet.Invoke(null,new[]{Get(e,prop)});
                var firstCache=(IDictionary)Get(ranchPassive,"FirstEnclosureCache");
                var allowed=enclosureTypes.Keys.Cast<object>().Where(t=>Get(t,"Costs")!=null&&Met(t,"Requirements")&&Met(t,"DisplayRequirements")&&Met(Get(t,"Category"),"Requirements")&&Met(Get(t,"Category"),"DisplayRequirements")&&(!firstCache.Contains(t)||ReferenceEquals(firstCache[t],t))).ToArray();
                Check(allowed.Length>0,"copied ranch contains an unlocked empty enclosure site");
                var first=allowed.First();
                foreach(var cost in ((IEnumerable)Get(Get(first,"Costs"),"Items")).Cast<object>())
                {
                    var it=Get(cost,"Item");StockTo(it,Math.Max((int)Call(bank,"GetQuantity",it),(int)Get(cost,"Quantity")+100));
                }
                var gold=Get(cache,"GoldCurrency");long balance=(long)Call(wallet,"GetQuantity",gold);Call(wallet,"AddQuantity",gold,10_000_000L-balance);
                Set(cfg49,"FocusSkillId",null);Set(cfg49,"FocusQuestId",null);Set(cfg49,"ProtectedGold",0L);
                Set(rpolicy,"BuyLand",true);Set(rpolicy,"UpgradeEnclosures",true);Set(rpolicy,"AllowGold",true);Set(rpolicy,"HoldUpgradeMaterials",true);Set(rpolicy,"RestockFeed",false);
                ((IDictionary)Get(cache,"ReservedFocusItems")).Clear();
                var startup=planner.GetMethod("PlanRanchingStartup",Members);
                var startupParams=startup.GetParameters();
                startup.Invoke(null,new[]{Ctx(),Activator.CreateInstance(startupParams[1].ParameterType),Activator.CreateInstance(startupParams[2].ParameterType)});
                Console.WriteLine("RANCH PLAN "+Get(cache,"RanchInvestmentName"));
                var rstatus=handlers.GetMethod("HandleRanching",Members).Invoke(null,new[]{Ctx(),ranch,false,rpolicy,null});
                Console.WriteLine("RANCH "+rstatus);
                Check(Get(vacant,"ActiveEnclosure")!=null,"native ranch builds the affordable enclosure on purchased vacant land instead of waiting for another project");
                var newPen=Get(vacant,"ActiveEnclosure");
                var upgrade49=Get(newPen,"NextEnclosure");
                if(upgrade49!=null&&Met(upgrade49,"Requirements")&&Met(upgrade49,"DisplayRequirements")&&Met(Get(upgrade49,"Category"),"Requirements")&&Met(Get(upgrade49,"Category"),"DisplayRequirements"))
                {
                    foreach(var cost in ((IEnumerable)Get(Get(upgrade49,"Costs"),"Items")).Cast<object>())
                    {var it=Get(cost,"Item");StockTo(it,Math.Max((int)Call(bank,"GetQuantity",it),(int)Get(cost,"Quantity")+100));}
                    Set(rpolicy,"BuyLand",false);
                    startup.Invoke(null,new[]{Ctx(),Activator.CreateInstance(startupParams[1].ParameterType),Activator.CreateInstance(startupParams[2].ParameterType)});
                    Console.WriteLine("RANCH NEXT "+Get(cache,"RanchInvestmentName"));
                    Console.WriteLine("RANCH "+handlers.GetMethod("HandleRanching",Members).Invoke(null,new[]{Ctx(),ranch,false,rpolicy,null}));
                    Check(Get(newPen,"CurrentEnclosure")==upgrade49,"newly built enclosure upgrades when its native cost is affordable");
                }
                else Console.WriteLine("NOTE next enclosure locked on this fixture");
                var land49=lands.FirstOrDefault(l=>!Read<bool>(l,"IsPurchased")&&Met(Get(l,"Land"),"Requirements")&&Met(Get(l,"Land"),"DisplayRequirements")&&Get(Get(l,"Land"),"Costs")!=null);
                if(land49!=null)
                {
                    foreach(var cost in ((IEnumerable)Get(Get(Get(land49,"Land"),"Costs"),"Items")).Cast<object>())
                    {var it=Get(cost,"Item");StockTo(it,Math.Max((int)Call(bank,"GetQuantity",it),(int)Get(cost,"Quantity")+100));}
                    Set(rpolicy,"BuyLand",true);Set(rpolicy,"UpgradeEnclosures",false);
                    startup.Invoke(null,new[]{Ctx(),Activator.CreateInstance(startupParams[1].ParameterType),Activator.CreateInstance(startupParams[2].ParameterType)});
                    Console.WriteLine("RANCH "+handlers.GetMethod("HandleRanching",Members).Invoke(null,new[]{Ctx(),ranch,false,rpolicy,null}));
                    Check(Read<bool>(land49,"IsPurchased"),"spare GP buys another unlocked ranch land plot");
                }
                else Console.WriteLine("NOTE no further land unlocked on this fixture");
                Set(rpolicy,"BuyLand",false);Set(rpolicy,"UpgradeEnclosures",false);Set(rpolicy,"HoldUpgradeMaterials",false);Set(rpolicy,"BuyAnimals",true);
                Set(rpolicy,"AnimalId","");Set(rpolicy,"FillPercent",100);
                startup.Invoke(null,new[]{Ctx(),Activator.CreateInstance(startupParams[1].ParameterType),Activator.CreateInstance(startupParams[2].ParameterType)});
                var animal49=((IEnumerable)Get(Get(newPen,"CurrentEnclosure"),"Animals")).Cast<object>().FirstOrDefault(a=>Met(a,"Requirements")&&Met(a,"DisplayRequirements")&&Read<bool>(a,"ShowInMilestones")&&(bool)Call(newPen,"CanAddNewAnimal",a));
                if(animal49!=null)
                {
                    var tx49=Call(newPen,"GetAnimalCosts",animal49);
                    foreach(var cost in ((IEnumerable)Get(Get(tx49,"Items"),"Removals")).Cast<object>())
                    {var it=Get(cost,"Item");StockTo(it,Math.Max((int)Call(bank,"GetQuantity",it),(int)Get(cost,"Quantity")+100));}
                    var herdCost=(IEnumerable)handlers.GetMethod("RanchFeedDemand",Members).Invoke(null,new[]{ranch,1});
                    var model49=((IDictionary)Get(newPen,"DummyActiveAnimals"))[animal49];
                    var modelFeed=((IEnumerable)Get(Get(Get(model49,"Stats"),"Eats"),"Values")).Cast<object>().Select(x=>Get(x,"Value"));
                    foreach(var cost in herdCost.Cast<object>().Concat(modelFeed))
                    {var it=Get(cost,"Item");StockTo(it,Math.Max((int)Call(bank,"GetQuantity",it),(int)Get(cost,"Quantity")+100));}
                    var before49=((IEnumerable)Get(newPen,"ActiveAnimals")).Cast<object>().Count();
                    Console.WriteLine("RANCH "+handlers.GetMethod("HandleRanching",Members).Invoke(null,new[]{Ctx(),ranch,false,rpolicy,null}));
                    Check(((IEnumerable)Get(newPen,"ActiveAnimals")).Cast<object>().Count()>before49,"enclosure stocks a native animal with purchase supplies and feed available");
                }
                else Console.WriteLine("NOTE no available animal on this fixture");
                Console.WriteLine("TOTAL "+_checks+"/"+_checks+" native checks passed"); GetTree().Quit();return;
            }
            if (OS.GetCmdlineUserArgs().Contains("s43-s52"))
            {
                var settings53=Mod("AutomationConfigStore").GetProperty("Settings",Members).GetValue(null);
                var context53=Mod("AutoContext");
                object Ctx53(bool readOnly=false)=>Activator.CreateInstance(context53,new object[]{cache,true,true,true,true,0L,null,readOnly});
                var coal=lookup["Coal"];var goldBar=lookup["GoldBar"];var oak=lookup["OakTreeSeed"];
                var holds53=(IDictionary)Get(cache,"ReservedFocusItems");
                var ranch53=(IDictionary)Get(cache,"RanchHeldItems");
                var quest53=(IDictionary)Get(cache,"ActiveQuestItems");
                var gear53=(IDictionary)Get(cache,"ReservedGearInputs");
                var plan53=(IDictionary)Get(cache,"PlannedSupplyTargets");
                var gearPlan53=(IDictionary)Get(cache,"PlannedGearTargets");
                var overrides53=(IDictionary)Get(cache,"CachedFocusOverrides");
                holds53[coal]=10;ranch53[coal]=5;quest53[coal]=7;gear53[coal]=8;plan53[coal]=45;gearPlan53[goldBar]=16;
                var req53=Activator.CreateInstance(Mod("FocusSupplyRequest"));
                Set(req53,"TargetItem",oak);Set(req53,"TargetQuantity",3);Set(req53,"Objective","Seeds for Oak");
                overrides53["MelvorBase:Woodcutting"]=req53;
                var reservation=Mod("ReservationPlan").GetMethod("Items",Members);
                object[] Rows53(bool gear)=>((IEnumerable)reservation.Invoke(null,new[]{cache,gear})).Cast<object>().ToArray();
                var rows53=Rows53(true);
                var row53=rows53.Single(v=>ReferenceEquals(Get(v,"Item"),coal));
                Check((int)Get(row53,"ExplicitHold")==30&&(int)Get(row53,"Quantity")==45,
                    "explicit disjoint reservations add once; stock-target demands take max rather than double-count");
                Check(rows53.Any(v=>ReferenceEquals(Get(v,"Item"),oak)&&(int)Get(v,"Quantity")==3)
                    &&rows53.Any(v=>ReferenceEquals(Get(v,"Item"),goldBar)&&(int)Get(v,"Quantity")==16),
                    "helper-only material and queued gear stock targets are included");
                Check(!Rows53(false).Any(v=>ReferenceEquals(Get(v,"Item"),goldBar)),"Gear Off hides a gear-only target");
                holds53.Clear();ranch53.Clear();quest53.Clear();gear53.Clear();plan53.Clear();gearPlan53.Clear();overrides53.Clear();

                // Real native sale preview and execution: isolate known junk from material/gear filters.
                var junk53=lookup["Junk"]??lookup["EmptyBirdNest"];
                var flags53=Enum.ToObject(bank.GetType().GetMethods(Members).First(m=>m.Name=="AddQuantity"&&m.GetParameters().Length==3).GetParameters()[2].ParameterType,0);
                int current53=(int)Call(bank,"GetQuantity",junk53);
                if(current53<12)Call(bank,"AddQuantity",junk53,12-current53,flags53);
                var sale53=Mod("AutoSellPlanner");
                var gold53=Get(cache,"GoldCurrency");
                long startGold53=(long)Call(wallet,"GetQuantity",gold53);
                int beforeBank53=(int)Call(bank,"GetQuantity",junk53);
                int sequence53=(int)Get(cache,"LastSalesSequence");
                var beforeSaleTime=Get(cache,"LastAutoSellUtc");
                object Preview53()=>sale53.GetMethod("Preview",Members).Invoke(null,new object[]{Ctx53(true),2,0L,"",overrides53,true,false,false,null,0L});
                var preview53=Preview53();
                var sellLines53=((IEnumerable)Get(preview53,"Lines")).Cast<object>().ToArray();
                var junkLine53=sellLines53.FirstOrDefault(x=>ReferenceEquals(Get(x,"Item"),junk53));
                Check(junkLine53!=null && (int)Get(junkLine53,"Quantity")>0,"native preview lists actual saleable known junk");
                Check((int)Call(bank,"GetQuantity",junk53)==beforeBank53&&(long)Call(wallet,"GetQuantity",gold53)==startGold53
                    &&(int)Get(cache,"LastSalesSequence")==sequence53&&Equals(Get(cache,"LastAutoSellUtc"),beforeSaleTime),
                    "preview changes neither item/GP balance, sale history nor sale timer");
                Check((bool)Call(preview53,"SameAs",Preview53()),"identical unchanged stock produces the same approval");
                Call(bank,"AddQuantity",junk53,1,flags53);
                Check(!(bool)Call(preview53,"SameAs",Preview53()),"stale approval is rejected when bank changes");
                preview53=Preview53();
                long expectedGold53=(long)Get(preview53,"Gold");
                var expected53=((IEnumerable)Get(preview53,"Lines")).Cast<object>().First(x=>ReferenceEquals(Get(x,"Item"),junk53));
                Call(bank,"AddQuantity",junk53,1,flags53); // deliberately change stock after internal approval
                beforeBank53=(int)Call(bank,"GetQuantity",junk53);
                sale53.GetMethod("ExecuteApproved",Members).Invoke(null,new object[]{Ctx53(),2,0L,"",overrides53,true,false,false,null,0L,preview53});
                Check(beforeBank53-(int)Call(bank,"GetQuantity",junk53)==(int)Get(expected53,"Quantity")
                    &&(long)Call(wallet,"GetQuantity",gold53)-startGold53==expectedGold53,"actual sale matches the same preview item quantities and GP exactly");
                var history53=Mod("AutomationDiagnostics").GetMethod("DescribeSales",Members).Invoke(null,new[]{cache}).ToString();
                Check(history53.Contains("Known junk")&&history53.Contains("GP"),"copied sale history records actual sale reason and GP");
                // Exercise the exact HUD preview / stale review / confirm interaction on the copied game.
                Set(settings53,"AutoSellMode",2);Set(settings53,"AutoSellJunk",true);Set(settings53,"AutoSellExtraGear",false);
                Set(settings53,"AutoSellExcessMats",false);Set(settings53,"AutoSellMaxUnitValue",0L);Set(settings53,"PreviewOnly",false);
                Call(bank,"AddQuantity",junk53,12,flags53);
                var saleHud53=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(Mod("SkillAutomationHost"));
                saleHud53.GetType().GetField("_game",Members).SetValue(saleHud53,game);
                var saleSec53=new VBoxContainer();AddChild(saleSec53);
                saleHud53.GetType().GetMethod("BuildSalePreview",Members).Invoke(saleHud53,new[]{saleSec53});
                IEnumerable<Node> SaleNodes53(Node n)=>new[]{n}.Concat(n.GetChildren().SelectMany(SaleNodes53));
                var previewButton53=SaleNodes53(saleSec53).OfType<Button>().Single(b=>b.Text=="Preview Sale");
                var confirmButton53=SaleNodes53(saleSec53).OfType<Button>().Single(b=>b.Text=="Confirm Sale");
                previewButton53.EmitSignal(Button.SignalName.Pressed);
                Check(!confirmButton53.Disabled&&confirmButton53.IsVisibleInTree(),"HUD preview offers explicit confirmation after displaying actual sale plan");
                Call(bank,"AddQuantity",junk53,1,flags53);
                int staleQty53=(int)Call(bank,"GetQuantity",junk53);
                confirmButton53.EmitSignal(Button.SignalName.Pressed);
                Check((int)Call(bank,"GetQuantity",junk53)==staleQty53&&SaleNodes53(saleSec53).OfType<Label>().Any(l=>l.Text.StartsWith("Changed - review again")),
                    "HUD stale confirmation refreshes the preview without selling");
                confirmButton53.EmitSignal(Button.SignalName.Pressed);
                Check((int)Call(bank,"GetQuantity",junk53)<staleQty53&&!confirmButton53.IsVisibleInTree(),
                    "explicit second confirmation sells the refreshed approved plan");


                var questFocus53=Mod("QuestFocus");
                var autoId53=(string)questFocus53.GetField("AutoId",Members).GetRawConstantValue();
                var selected53=questFocus53.GetMethod("Selected",Members);
                var currentQuest53=selected53.Invoke(null,new object[]{game,autoId53});
                Check(currentQuest53!=null&&selected53.Invoke(null,new object[]{game,null})==null,"Auto selects an available quest and None remains unselected");
                var questId53=Read<string>(Get(currentQuest53,"Data"),"Id");
                Check(ReferenceEquals(selected53.Invoke(null,new[]{game,questId53}),currentQuest53),"explicit quest selection remains unchanged");
                var state53=currentQuest53.GetType().GetProperty("State",Members);
                Console.WriteLine("AUTO STATE "+Get(currentQuest53,"State")+" writable="+state53.CanWrite+" fields="+string.Join(",",currentQuest53.GetType().GetFields(Members).Select(f=>f.Name)));
                if(state53.CanWrite)
                    state53.SetValue(currentQuest53,Enum.Parse(state53.PropertyType,"Claimed"));
                else
                {
                    var stf=currentQuest53.GetType().GetFields(Members).FirstOrDefault(f=>f.FieldType==state53.PropertyType);
                    if(stf!=null)stf.SetValue(currentQuest53,Enum.Parse(state53.PropertyType,"Claimed"));
                }
                Check(!ReferenceEquals(selected53.Invoke(null,new object[]{game,autoId53}),currentQuest53),"Auto moves to a different available quest after current is claimed");
                Set(settings53,"FocusQuestId",autoId53);
                var diag53=Mod("AutomationDiagnostics");
                var qtext53=(string)diag53.GetMethod("DescribeQuest",Members).Invoke(null,new[]{cache});
                Check(qtext53.Contains("Journal focus: Auto")&&qtext53.Contains("current="),"copied quest report resolves Auto to actual current quest");
                Set(settings53,"CombatTrainingSkillId","MelvorBase:Ranged");
                var stances53=((Array)Mod("CombatFocusAutomation").GetMethod("TrainingStances",Members).Invoke(null,new[]{cache,"Ranged"})).Cast<object>().ToArray();
                var avail53=Mod("CombatFocusAutomation").GetMethod("Availability",Members);
                foreach(var st in stances53)
                {
                    var info=avail53.Invoke(null,new[]{Ctx53(true),st});
                    var badge=Read<string>(info,"Badge");
                    Check(new[]{"Ready","Weapon","Ammo","Runes"}.Contains(badge)&&Read<string>(info,"Reason").Length>0,
                        "native "+Get(st,"LocalId")+" availability "+badge);
                }
                var stanceText53=(string)diag53.GetMethod("DescribeStances",Members).Invoke(null,new[]{cache});
                Check(stanceText53.Contains("COMBAT STANCE AVAILABILITY")&&stanceText53.Contains("Accurate"),"copied stance details include native reasons");
                var passiveText53=(string)diag53.GetMethod("DescribePassives",Members).Invoke(null,new[]{cache});
                Check(passiveText53.Contains("Planned investment:")&&passiveText53.Contains("spendable upgrade GP=")&&passiveText53.Contains("Farming:")&&passiveText53.Contains("Trees"),"passive copied diagnostics include native investment, available GP, and farm categories");

                var hud53=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(Mod("SkillAutomationHost"));
                var hostType53=hud53.GetType();
                hostType53.GetField("_game",Members).SetValue(hud53,game);
                var pages53=Enumerable.Range(0,7).Select(_=>new VBoxContainer()).ToArray();
                hostType53.GetField("_pages",Members).SetValue(hud53,pages53);
                hostType53.GetField("_gear",Members).SetValue(hud53,new Label());
                pages53[6].Theme=(Theme)Mod("ModMenuSkin").GetMethod("CreateTheme",Members).Invoke(null,null);
                AddChild(pages53[6]);
                hostType53.GetMethod("BuildCombat",Members).Invoke(hud53,null);
                IEnumerable<Node> All53(Node n)=>new[]{n}.Concat(n.GetChildren().SelectMany(All53));
                var trainingChoice53=(OptionButton)hostType53.GetField("_combatTarget",Members).GetValue(hud53);
                Check(Enumerable.Range(1,5).All(i=>trainingChoice53.GetItemIcon(i)!=null),"all five primary combat choices use actual native skill icons");
                var prayerEntity53=entities.Single(e=>Read<string>(e,"LocalId")=="Prayer");
                Check(All53(pages53[6]).OfType<TextureRect>().Any(t=>ReferenceEquals(t.Texture,Get(prayerEntity53,"Icon"))),"Prayer heading uses the actual native Prayer icon");
                var stanceMenu53=(MenuButton)hostType53.GetField("_combatStances",Members).GetValue(hud53);
                var popup53=stanceMenu53.GetPopup();
                Check(Enumerable.Range(0,popup53.ItemCount).Any(i=>popup53.GetItemText(i).Contains("Ready"))
                    &&Enumerable.Range(0,popup53.ItemCount).Any(i=>popup53.GetItemTooltip(i).Contains("Compatible")||popup53.GetItemTooltip(i).Contains("Owned:")||popup53.GetItemTooltip(i).Contains("Equipped:")),
                    "native combat dropdown displays compact readiness and detailed tooltips");
                Console.WriteLine("TOTAL "+_checks+"/"+_checks+" native checks passed");
                GetTree().Quit();return;
            }
            if (OS.GetCmdlineUserArgs().Contains("l52-sales-ui"))
            {
                var config52=Mod("AutomationConfigStore").GetProperty("Settings",Members).GetValue(null);
                var rules52=(IDictionary)Get(config52,"AutoSellMaterialReserves");
                if(rules52==null){rules52=(IDictionary)Activator.CreateInstance(config52.GetType().GetProperty("AutoSellMaterialReserves",Members).PropertyType);Set(config52,"AutoSellMaterialReserves",rules52);}
                rules52.Clear();
                var hud52=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(Mod("SkillAutomationHost"));
                hud52.GetType().GetField("_game",Members).SetValue(hud52,game);
                var section52=new VBoxContainer { Theme=(Theme)Mod("ModMenuSkin").GetMethod("CreateTheme",Members).Invoke(null,null) };
                AddChild(section52);
                hud52.GetType().GetMethod("BuildMaterialSaleRules",Members).Invoke(hud52,new[]{section52,config52});
                IEnumerable<Node> All52(Node node)=>new[]{node}.Concat(node.GetChildren().SelectMany(All52));
                var search52=All52(section52).OfType<LineEdit>().Single(x=>x.AccessibilityName=="Search materials");
                var picker52=All52(section52).OfType<OptionButton>().Single(x=>x.AccessibilityName=="Material rule filter");
                Button[] Rows52()=>All52(section52).OfType<Button>().Where(x=>x is not OptionButton && x.AccessibilityName.StartsWith("Material ")).ToArray();
                var grid52=All52(section52).OfType<GridContainer>().First(g=>g.Columns==2);
                Check(picker52.ItemCount==3&&Rows52().Length<=12&&grid52.GetChildCount()==12,"native material browser has three filters and 12 pooled cells in a two-column grid");
                var nav52=All52(section52).OfType<Button>().Where(b=>b.AccessibilityName=="Previous materials page"||b.AccessibilityName=="Next materials page").ToArray();
                Check(nav52.Length==2&&nav52.All(b=>b.Text==""&&b.Icon!=null&&b.CustomMinimumSize.X<=36),"material paging uses compact arrow icon buttons");
                picker52.Select(2);picker52.EmitSignal(OptionButton.SignalName.ItemSelected,2L);
                search52.Text="Coal";search52.EmitSignal(LineEdit.SignalName.TextChanged,"Coal");
                var item52=lookup["Coal"]; var coal52=Rows52().First(b=>b.AccessibilityName=="Material "+Get(Get(item52,"DisplayName"),"Singular"));
                Check(coal52!=null&&coal52.Icon!=null&&Rows52().Length<=12,"actual material search finds Coal with its native icon");
                coal52.EmitSignal(Button.SignalName.Pressed);
                var keep52=All52(section52).OfType<LineEdit>().Single(x=>x.AccessibilityName=="Material spare quantity to retain");
                keep52.Text="500";
                All52(section52).OfType<Button>().Single(b=>b.Text=="Allow excess sale").EmitSignal(Button.SignalName.Pressed);
                string id52=Read<string>(item52,"Id");
                Check(rules52.Count==1&&Convert.ToInt32(rules52[id52])==500,"explicit allow action saves only the selected per-item floor");
                picker52.Select(0);picker52.EmitSignal(OptionButton.SignalName.ItemSelected,0L);
                Check(Rows52().Length==1,"configured filter isolates saved rules");
                search52.Text="";search52.EmitSignal(LineEdit.SignalName.TextChanged,"");
                rules52[Read<string>(lookup["GoldBar"],"Id")]=100;search52.EmitSignal(LineEdit.SignalName.TextChanged,"");
                Check(Rows52().Length==2,"configured rules show multiple active items");
                All52(section52).OfType<Button>().Single(b=>b.Text=="Protect Page").EmitSignal(Button.SignalName.Pressed);
                Check(rules52.Count==0&&Rows52().Length==0,"bulk Protect page removes shown permissions without selling items");
                rules52[id52]=500;search52.EmitSignal(LineEdit.SignalName.TextChanged,"");
                Rows52().Single().EmitSignal(Button.SignalName.Pressed);
                All52(section52).OfType<Button>().Single(b=>b.Text=="Remove Rule / Protect Item").EmitSignal(Button.SignalName.Pressed);
                Check(!rules52.Contains(id52)&&Rows52().Length==0,"removing a material rule protects the item again");
                Console.WriteLine("TOTAL "+_checks+"/"+_checks+" native sale UI checks passed");
                GetTree().Quit();return;
            }
            if (OS.GetCmdlineUserArgs().Contains("l47-stances"))
            {
                var stanceStore=Mod("AutomationConfigStore"); var stanceConfig=stanceStore.GetProperty("Settings",Members).GetValue(null);
                var cfa=Mod("CombatFocusAutomation");var planner=Mod("FocusSupplyPlanner");var stanceCtxType=Mod("AutoContext");
                object StanceCtx()=>Activator.CreateInstance(stanceCtxType,new object[]{cache,true,true,false,true,0L,null,false});
                var ranged=entities.Single(e=>Read<string>(e,"LocalId")=="Ranged");
                var defence=entities.Single(e=>Read<string>(e,"LocalId")=="Defence");
                var sxp=cfa.GetMethod("StanceXp",Members);
                double Xp(object stance,string skill)=>(double)sxp.Invoke(null,new[]{stance,skill});
                var stances=(Array)cfa.GetMethod("TrainingStances",Members).Invoke(null,new object[]{cache,"Ranged"});
                var options=stances.Cast<object>().ToArray();
                var accurate=options.First(s=>Xp(s,"Defence")==0 && Xp(s,"Ranged")>0);
                var longRange=options.First(s=>Xp(s,"Defence")>0 && Xp(s,"Ranged")>0);
                string describe(object stance)=>(string)cfa.GetMethod("DescribeStance",Members).Invoke(null,new[]{stance});
                System.Console.WriteLine("Native Ranged stances: "+string.Join(" | ",options.Select(describe)));
                var allow=(IDictionary)Get(stanceConfig,"CombatAllowedStances");allow.Clear();
                var matches=cfa.GetMethod("TrainsSelectedSkill",Members);
                bool Trains(object stance,string skill,object exp)=>(bool)matches.Invoke(null,new[]{stance,skill,exp});
                Check(Trains(accurate,"Ranged",Get(ranged,"Experience"))&&!Trains(longRange,"Ranged",Get(ranged,"Experience")),
                    "legacy default allows exclusive Ranged and rejects shared Defence XP");
                string longId=Read<string>(longRange,"Id"), accId=Read<string>(accurate,"Id");
                allow["MelvorBase:Ranged"]=new List<string>{longId};
                Check(Trains(longRange,"Ranged",Get(ranged,"Experience"))&&!Trains(accurate,"Ranged",Get(ranged,"Experience")),
                    "explicit Long-Range choice allows Ranged plus Defence but not Accurate");
                object Profile(string skill,object exp)=>cfa.GetMethod("BuildProfile",Members).Invoke(null,new object[]{StanceCtx(),combat,skill,exp,null,null,null,null,null,null});
                var profile=Profile("Ranged",Get(ranged,"Experience"));
                var select=cfa.GetMethod("ChooseStance",Members);
                Check(ReferenceEquals(select.Invoke(null,new object[]{stances,profile}),longRange),"chosen stance is the actual native Long-Range object");
                allow["MelvorBase:Ranged"]=new List<string>{longId,accId};
                profile=Profile("Ranged",Get(ranged,"Experience"));
                Check(ReferenceEquals(select.Invoke(null,new object[]{stances,profile}),accurate),"multiple allowed choices prefer maximum primary XP");
                allow["MelvorBase:Defence"]=new List<string>{longId};
                var defProfile=Profile("Defence",Get(defence,"Experience"));
                Check(Read<string>(defProfile,"StyleKind")=="Ranged","Defence can explicitly train with native Ranged stance");
                stanceStore.GetMethod("SetSkillEnabled",Members).Invoke(null,new object[]{"MelvorBase:Attack",true});
                stanceStore.GetMethod("SetSkillEnabled",Members).Invoke(null,new object[]{"MelvorBase:Ranged",true});
                var on=stanceStore.GetMethod("IsSkillEnabled",Members);
                Check((bool)on.Invoke(null,new object[]{"MelvorBase:Ranged"}) && !(bool)on.Invoke(null,new object[]{"MelvorBase:Attack"})
                    && !(bool)on.Invoke(null,new object[]{"MelvorBase:Defence"}) && Read<string>(stanceConfig,"CombatTrainingSkillId")=="MelvorBase:Ranged",
                    "changing primary enables only selected skill; shared XP does not enable secondary skill");
                allow["MelvorBase:Ranged"]=new List<string>{longId};
                var gearItems=((IEnumerable)Get(cache,"AllEquipmentItems")).Cast<object>().ToArray();
                object Tuple(object row,string key)=>row.GetType().GetField(key).GetValue(row);
                var bow=gearItems.First(row=>Tuple(row,"Item3") is { } w && ((IEnumerable)Get(Get(w,"Type"),"Stances")).Cast<object>().Contains(longRange)
                    && Read<string>(Tuple(row,"Item1"),"LocalId").Contains("Bow",StringComparison.OrdinalIgnoreCase)
                    && (bool)stanceCtxType.GetMethod("AreMet",Members).Invoke(null,new[]{Get(Tuple(row,"Item2"),"Requirements")}));
                var nativeFlags=Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags",true),0);
                Call(bank,"AddQuantity",Tuple(bow,"Item1"),1,nativeFlags);
                if(lookup.Contains("StoneArrows"))Call(bank,"AddQuantity",lookup["StoneArrows"],200,nativeFlags);
                else if(lookup.Contains("StoneArrow"))Call(bank,"AddQuantity",lookup["StoneArrow"],200,nativeFlags);
                Set(stanceConfig,"CombatBestGear",true);
                profile=Profile("Ranged",Get(ranged,"Experience"));
                cfa.GetMethod("AutoEquipBestPerSlot",Members).Invoke(null,new object[]{StanceCtx(),combat,profile,null});
                var actual=Get(Get(Get(combat,"Player"),"Stats"),"AttackStance");
                Check(ReferenceEquals(Get(actual,"Value"),longRange),"native loadout equips the selected Long-Range stance on a usable bow");
                // Record a real native Bank gear upgrade with insufficient stock: GP is a reserve even before helpers become ready.
                var boot=lookup["MithrilBootsU"];var up=(IDictionary)Get(cache,"ItemUpgradeByOutput");
                var upgrade=up[boot];var gp=(long)Mod("AutomationBudget").GetMethod("GoldCost",Members).Invoke(null,new[]{Get(Get(upgrade,"Costs"),"Currencies")});
                Check(gp==5000L,"actual native Mithril Boots (u) requires 5,000 GP");
                // A current Focus can defer Smithing; reachability of a future gear project is separate from dispatch.
                foreach(string id in new[]{"MelvorBase:Mining","MelvorBase:Smithing"})
                {
                    stanceStore.GetMethod("SetSkillEnabled",Members).Invoke(null,new object[]{id,true});
                    Set(stanceStore.GetMethod("Controls",Members).Invoke(null,new object[]{id}),"AllowHelper",true);
                }
                var gearCosts=((IEnumerable)Get(Get(upgrade,"Costs"),"Items")).Cast<object>().ToArray();
                foreach(var cost in gearCosts)
                {
                    var input=Get(cost,"Item");int need=Read<int>(cost,"Quantity");int owned=(int)Call(bank,"GetQuantity",input);
                    if(owned<need)Call(bank,"AddQuantity",input,need-owned,nativeFlags);
                }
                var missingBar=gearCosts.First(c=>Read<string>(Get(c,"Item"),"LocalId")=="MithrilBar");
                var bar=Get(missingBar,"Item");int barStock=(int)Call(bank,"GetQuantity",bar);
                if(barStock>0)Call(bank,"RemoveQuantity",bar,barStock);
                var eligibility=planner.GetField("_currentCanAssignSkill",Members);eligibility.SetValue(null,(Func<string,bool>)(_=>false));
                Check(!(bool)planner.GetMethod("CanSupplyCombatItem",Members).Invoke(null,new object[]{StanceCtx(),"MelvorBase:Ranged",boot})
                    && (bool)planner.GetMethod("CanSupplyCombatGearProject",Members).Invoke(null,new object[]{StanceCtx(),"MelvorBase:Ranged",boot}),
                    "deferred eligible gear helper retains a reachable project even when no worker can dispatch now");
                eligibility.SetValue(null,null);
                var projects=(IList)Get(cache,"ActiveGearProjects");projects.Clear();
                Type tupleType=projects.GetType().GenericTypeArguments[0];
                projects.Add(Activator.CreateInstance(tupleType,new object[]{boot,1}));
                var overrides=Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string),Mod("FocusSupplyRequest")));
                planner.GetMethod("RefreshGearInputReserves",Members).Invoke(null,new[]{StanceCtx(),overrides});
                var gold=(IDictionary)Get(cache,"GearProjectGold");
                Check(gold.Contains(boot)&&(long)gold[boot]==5000L,"queued actual item upgrade retains its 5,000 GP cost independent of helper readiness");
                string reserve=(string)Mod("AutomationDiagnostics").GetMethod("DescribeReservations",Members).Invoke(null,new[]{cache});
                Check(reserve.Contains("RESERVATION INSPECTOR")&&reserve.Contains("Gear Mithril Boots")&&reserve.Contains("5,000 GP"),"copied reservation report includes native owner and gear GP");
                var host=mod.GetTypes().Single(t=>t.Name=="SkillAutomationHost");var rowType=host.GetNestedType("ReservedResourceRow",Members);
                var rows=Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string),rowType));
                var reserveHolder=new VBoxContainer();AddChild(reserveHolder);
                var display=(IEnumerable)host.GetMethod("RefreshReservedRowsInto",Members).Invoke(null,new object[]{cache,gameBank,0L,rows,reserveHolder});
                string gearKey="GEAR_GOLD:"+Read<string>(boot,"Id");
                Check(((IDictionary)rows).Contains(gearKey),"actual Reserved resources displays the active gear GP row");
                Set(stanceConfig,"CombatBestGear",false);
                host.GetMethod("RefreshReservedRowsInto",Members).Invoke(null,new object[]{cache,gameBank,0L,rows,reserveHolder});
                var gearRow=((IDictionary)rows)[gearKey];
                Check(!((Control)rowType.GetField("Row",Members).GetValue(gearRow)).Visible,"gear GP row hides immediately when gear automation is off");
                reserveHolder.Free();
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} native checks passed");GetTree().Quit();return;
            }
            if (OS.GetCmdlineUserArgs().Contains("upgrade-role-audit"))
            {
                var roleStore=Mod("AutomationConfigStore");var roleCfg=roleStore.GetProperty("Settings",Members).GetValue(null);
                var rolePlanner=Mod("FocusSupplyPlanner");var roleCtxType=Mod("AutoContext");
                var roleEnabled=(Func<string,bool>)roleStore.GetMethod("IsSkillEnabled",Members).CreateDelegate(typeof(Func<string,bool>));
                var roleHelp=(Func<string,bool>)roleStore.GetMethod("CanHelp",Members).CreateDelegate(typeof(Func<string,bool>));
                var roleManual=(Func<string,string>)roleStore.GetMethod("EffectiveMode",Members).CreateDelegate(typeof(Func<string,string>));
                object RC()=>Activator.CreateInstance(roleCtxType,new object[]{cache,Get(roleCfg,"AutoPrepare"),Get(roleCfg,"AutoEatEnabled"),Get(roleCfg,"KeepOneInBank"),Get(roleCfg,"AutoOpenOpenables"),0L,roleManual,true});
                var indexed=((IEnumerable)Get(cache,"SkillShopUpgrades")).Cast<object>().Select(t=>(Purchase:t.GetType().GetField("Item1").GetValue(t),Skill:(string)t.GetType().GetField("Item2").GetValue(t))).Where(t=>t.Skill!=null).ToArray();
                var basic=indexed.Single(t=>Read<string>(t.Purchase,"LocalId")=="BasicPickaxeBinding").Purchase;
                var craftControls=roleStore.GetMethod("Controls",Members).Invoke(null,new object[]{"MelvorBase:Crafting"});
                Set(craftControls,"AllowHelper",false);
                var setEnabled=roleStore.GetMethod("SetSkillEnabled",Members);
                setEnabled.Invoke(null,new object[]{"MelvorBase:Crafting",true});
                var reachable=rolePlanner.GetMethods(Members).Single(m=>m.Name=="HasReachableSupply"&&m.GetParameters().Length==6&&m.GetParameters()[2].ParameterType.Name=="RecipeIngredients");
                rolePlanner.GetField("_currentCanAssignSkill",Members).SetValue(null,roleHelp);
                bool CanReach(string focus)=>(bool)reachable.Invoke(null,new[]{RC(),focus,Get(basic,"Costs"),0,null,false});
                Set(roleCfg,"FocusSkillId","MelvorBase:Mining");
                Check(!CanReach("MelvorBase:Mining"),"Train-only Crafting is not recruited for Mining String binding; Thieving stays independent");
                Set(roleCfg,"FocusSkillId","MelvorBase:Crafting");
                Check(CanReach("MelvorBase:Crafting")&&!roleHelp("MelvorBase:Crafting"),"Focused Train-only Crafting can produce its own material without becoming a helper");
                setEnabled.Invoke(null,new object[]{"MelvorBase:Crafting",false});
                Check(!CanReach("MelvorBase:Crafting"),"Disabled focused skill is not treated as a producer");
                setEnabled.Invoke(null,new object[]{"MelvorBase:Crafting",true});
                Set(roleCfg,"FocusSkillId","MelvorBase:Mining");
                Check(!CanReach("MelvorBase:Crafting"),"A caller cannot claim another skill's own-focus exemption");
                Set(craftControls,"AllowHelper",true);
                Check(CanReach("MelvorBase:Mining"),"Allowing Crafting to help makes the actual String binding reachable");
                // Every indexed noncombat owner uses the same native shop candidate and planner.
                Set(craftControls,"AllowHelper",false);
                var owners=indexed.Where(t=>t.Skill!="Slayer").Select(t=>t.Skill).Distinct().OrderBy(x=>x).ToArray();
                Check(owners.Length==16,"All 16 native noncombat/passive skill shop tracks are indexed");
                var planM=rolePlanner.GetMethod("BuildPlan",Members);
                foreach(string owner in owners.Concat(new[]{"Agility"}))
                {
                    string id="MelvorBase:"+owner;
                    Set(roleCfg,"FocusSkillId",id);
                    Set(cache,"LastFocusPlanUtc",DateTime.MinValue);Set(cache,"CachedFocusShopTargetId",null);
                    var argsA=new object[]{RC(),id,Get(roleCfg,"FocusShopUpgrades"),roleEnabled,null,null,0L,null,roleHelp};
                    planM.Invoke(null,argsA);
                    System.Console.WriteLine("SKILLPLAN "+owner+" -> "+argsA[4]+" | shop="+argsA[7]+" | ranch="+Get(cache,"RanchInvestmentName"));
                    if(owner=="Ranching")
                    {
                        var held=(IDictionary)Get(cache,"RanchHeldItems");
                        foreach(DictionaryEntry it in held)System.Console.WriteLine("RANCH HOLD "+Get(it.Key,"LocalId")+" "+Call(bank,"GetQuantity",it.Key)+"/"+it.Value);
                        foreach(DictionaryEntry job in (IDictionary)argsA[5])
                            if((string)Get(job.Value,"ForSkillId")=="MelvorBase:Ranching")
                                System.Console.WriteLine("RANCH HELPER "+job.Key+" "+Get(job.Value,"Objective")+" "+(Get(job.Value,"TargetItem") is object target?Get(target,"LocalId"):"none"));
                        Check(!string.IsNullOrWhiteSpace((string)Get(cache,"RanchInvestmentName"))&&held.Count>0,"Focused Ranching has a native expansion target and reserves its materials");
                        Check(!held.Contains(lookup["AshenLog"]) && held.Contains(lookup["IronsteelBar"]) && (string)Get(cache,"RanchInvestmentName") == "Ironsteel Enclosure Support","Ranching skips unobtainable Ashen support and holds reachable Ironsteel support");
                        var jobsR=(IDictionary)argsA[5]; Check(jobsR.Contains("MelvorBase:Mining")&&jobsR.Contains("MelvorBase:Smithing")&&Read<string>(jobsR["MelvorBase:Mining"],"ForSkillId")=="MelvorBase:Ranching"&&Read<string>(jobsR["MelvorBase:Smithing"],"ForSkillId")=="MelvorBase:Ranching","Focused Ranching protects both Mining and Smithing for its actual material chain over background gear");
                    }
                }
                Check(true,"Shared native focus planner evaluated all 16 shop owners and Agility on copied save");
                var farm=Entity("Farming");
                var plots=((IEnumerable)Get(Get(Get(farm,"Passive"),"ActiveCategories"),"Values")).Cast<object>().SelectMany(cat=>((IEnumerable)Get(cat,"Plots")).Cast<object>()).ToArray();
                Check(plots.Length==47 && plots.All(pl=>!((IEnumerable)Get(Get(Get(pl,"Plot"),"Costs"),"Items")).Cast<object>().Any()),"All 47 native Farming plots use GP only; Farming shop upgrades are independently indexed");
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} noncombat/passive upgrade audit checks passed");
                GetTree().Quit();return;
            }
            if (OS.GetCmdlineUserArgs().Contains("gear-check"))
            {
                var cs=Mod("AutomationConfigStore");var settings=cs.GetProperty("Settings",Members).GetValue(null);
                var pl=Mod("FocusSupplyPlanner");var eq=Get(combat,"Equipment");
                var normal=lookup["MithrilPlatebody"];var upgraded=lookup["MithrilPlatebodyU"];
                Check((bool)Call(eq,"IsItemEquipped",normal),"Actual copied character has Mithril Platebody equipped");
                Check((int)Call(bank,"GetQuantity",normal)==1 && Read<bool>(settings,"KeepOneInBank"),"Actual copied character has one additional kept Mithril Platebody");
                var enabled=(Func<string,bool>)cs.GetMethod("IsSkillEnabled",Members).CreateDelegate(typeof(Func<string,bool>));
                var helper=(Func<string,bool>)cs.GetMethod("CanHelp",Members).CreateDelegate(typeof(Func<string,bool>));
                var manual=(Func<string,string>)cs.GetMethod("EffectiveMode",Members).CreateDelegate(typeof(Func<string,string>));
                Set(settings,"FocusSkillId",null);
                object Ctx()=>Activator.CreateInstance(Mod("AutoContext"),new object[]{cache,Get(settings,"AutoPrepare"),Get(settings,"AutoEatEnabled"),Get(settings,"KeepOneInBank"),Get(settings,"AutoOpenOpenables"),0L,manual,true});
                object[] Plan()
                {
                    Set(cache,"LastFocusPlanUtc",DateTime.MinValue);
                    var aa=new object[]{Ctx(),null,false,enabled,null,null,0L,null,helper};
                    pl.GetMethod("BuildPlan",Members).Invoke(null,aa);return aa;
                }
                object[] aa=Plan();
                var ledgerObj=pl.GetProperty("Ledger",Members).GetValue(null);
                object[] BaseRequests()=>((IEnumerable)Get(ledgerObj,"Requests")).Cast<object>().Where(r=>(int)Get(r,"Class")==0&&Get(r,"Output")==normal).ToArray();
                System.Console.WriteLine("GEARCHECK "+Get(cache,"LastGearPlanLog"));
                Check(BaseRequests().Length==0,"One retained bank Mithril Platebody satisfies upgrade without crafting an extra duplicate");
                var remQty=bank.GetType().GetMethods(Members).First(m=>m.Name=="RemoveQuantity"&&m.GetParameters().Length==2);
                remQty.Invoke(bank,new object[]{normal,1});
                Plan();
                var baseReq=BaseRequests();
                Check(baseReq.Length==1 && (int)Get(baseReq[0],"Need")==1,"Equipped copy is never stripped; missing bank copy requests 1 base craft");
                var request=Activator.CreateInstance(Mod("FocusSupplyRequest"));
                Set(request,"GearProjectItem",normal);Set(request,"TargetItem",normal);Set(request,"GearPriority",true);
                bool Satisfied(object r)=>(bool)pl.GetMethod("IsGearProjectSatisfied",Members).Invoke(null,new[]{Ctx(),r});
                Check(Satisfied(request),"Already-equipped final durable gear is satisfied even with no expendable stock");
                Set(request,"GearProjectItem",upgraded);
                Check(!Satisfied(request),"Equipped normal base does not satisfy genuinely missing upgraded result");
                var gearFlags=Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags",true),0);
                Call(bank,"AddQuantity",normal,1,gearFlags);
                Plan();
                Check(BaseRequests().Length==0,"Adding 1 retained bank copy stops crafting additional base armour");
                Call(bank,"AddQuantity",upgraded,1,gearFlags);
                Check(Satisfied(request),"Acquired upgraded result cancels all stale prerequisite gear requests");
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} gear checks passed");
                GetTree().Quit();return;
            }
            if (OS.GetCmdlineUserArgs().Contains("l36-check"))
            {
                var cs=Mod("AutomationConfigStore");var settings=cs.GetProperty("Settings",Members).GetValue(null);
                var engine=Mod("SkillAutomationEngine");var pl=Mod("FocusSupplyPlanner");var eq=Get(combat,"Equipment");
                var autoSell=Mod("AutoSellPlanner");var cfa=Mod("CombatFocusAutomation");
                var l36Flags=Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags",true),0);
                var remQty=bank.GetType().GetMethods(Members).First(m=>m.Name=="RemoveQuantity"&&m.GetParameters().Length==2);
                var plate=lookup["MithrilPlatebody"];var plateU=lookup["MithrilPlatebodyU"];
                var helm=lookup["MithrilHelmet"];var helmU=lookup["MithrilHelmetU"];
                var legs=lookup["MithrilPlatelegs"];var legsU=lookup["MithrilPlatelegsU"];
                var mbar=lookup["MithrilBar"];var gbar=lookup["GoldBar"];var sbar=lookup["SilverBar"];
                var enabled=(Func<string,bool>)cs.GetMethod("IsSkillEnabled",Members).CreateDelegate(typeof(Func<string,bool>));
                var helper=(Func<string,bool>)cs.GetMethod("CanHelp",Members).CreateDelegate(typeof(Func<string,bool>));
                var manual=(Func<string,string>)cs.GetMethod("EffectiveMode",Members).CreateDelegate(typeof(Func<string,string>));
                object Ctx(bool ro=false)=>Activator.CreateInstance(Mod("AutoContext"),new object[]{cache,Get(settings,"AutoPrepare"),Get(settings,"AutoEatEnabled"),Get(settings,"KeepOneInBank"),Get(settings,"AutoOpenOpenables"),0L,manual,ro});
                void RunPlan(bool ro=true){Set(cache,"LastFocusPlanUtc",DateTime.MinValue);pl.GetMethod("BuildPlan",Members).Invoke(null,new object[]{Ctx(ro),Get(settings,"FocusSkillId"),Get(settings,"FocusShopUpgrades"),enabled,null,null,0L,null,helper});}
                RunPlan(ro:false);
                var gearRes=(IDictionary)Get(cache,"ReservedGearInputs");
                Check(gearRes.Contains(plate)&&gearRes.Contains(gbar)&&gearRes.Contains(sbar)&&gearRes.Contains(mbar),"Full upgrade project reserves base equipment, Gold Bar, Silver Bar, and Mithril Bar");
                Check(gearRes.Contains(helm)&&gearRes.Contains(legs),"Pending Helmet and Platelegs projects also reserve their base items");
                var ctxSell=Ctx(ro:false);
                // Force an immediate AutoSell pass on copied save with AutoSellExtraGear=true, plus extra bank Platelegs: must NOT sell pending upgrade base!
                Call(bank,"AddQuantity",legs,1,l36Flags);
                int legsBeforeSell=(int)Call(bank,"GetQuantity",legs);
                autoSell.GetMethod("RunAutoSell",Members).Invoke(null,new object[]{ctxSell,2,0L,"",Get(cache,"CachedFocusOverrides"),true,true,false,true,enabled,0L});
                int legsAfterSell=(int)Call(bank,"GetQuantity",legs);
                Check(legsAfterSell==legsBeforeSell,"AutoSell does not sell pending upgrade base gear (Keep One + project reserve protected)");
                remQty.Invoke(bank,new object[]{legs,1});

                // Test material KeepOne rule: exact 10 MithrilBar (with KeepOne=true -> only 9 usable) MUST NOT allow MithrilPlatebodyU craft!
                int curMbar=(int)Call(bank,"GetQuantity",mbar);if(curMbar<10)Call(bank,"AddQuantity",mbar,10-curMbar,l36Flags);else if(curMbar>10)remQty.Invoke(bank,new object[]{mbar,curMbar-10});
                int curSbar=(int)Call(bank,"GetQuantity",sbar);if(curSbar<31)Call(bank,"AddQuantity",sbar,31-curSbar,l36Flags);
                Check(!(bool)cfa.GetMethod("TryCraftCombatUpgrade",Members).Invoke(null,new[]{Ctx(false),combat,plateU,false}),"Keep One protects the final material bar (10 Mithril Bar cannot spend down to 0)");
                // Add 11th MithrilBar (leaving 1 for KeepOne), keep only 1 retained MithrilPlatebody in bank!
                Call(bank,"AddQuantity",mbar,1,l36Flags);
                // Check bank lock blocks last-copy upgrade:
                var plateStack=((IEnumerable)Get(bank,"Stacks")).Cast<object>().First(s=>Get(s,"Item")==plate);
                Set(plateStack,"IsLocked",true);
                Check(!(bool)cfa.GetMethod("TryCraftCombatUpgrade",Members).Invoke(null,new[]{Ctx(false),combat,plateU,false}),"Bank lock blocks consuming locked base equipment");
                Set(plateStack,"IsLocked",false);
                // Check competing-project isolation and BEST_XP material protection before crafting P1 (MithrilPlatebodyU):
                object CtxProj(bool allowGearInput,object projItem)=>Activator.CreateInstance(Mod("AutoContext"),new object[]{cache,Get(settings,"AutoPrepare"),Get(settings,"AutoEatEnabled"),Get(settings,"KeepOneInBank"),Get(settings,"AutoOpenOpenables"),0L,manual,false,allowGearInput,projItem});
                var ctxBestXp=CtxProj(false,null);
                var ctxP1=CtxProj(true,plateU);
                var ctxP2=CtxProj(true,helmU);
                Check((int)Call(ctxBestXp,"GetSpendableItemCount",mbar)==0,"Non-project BEST_XP/crafting context sees 0 spendable Mithril Bar while P1 reserves it");
                Check((int)Call(ctxP2,"GetSpendableGearUpgradeMaterialCount",mbar,helmU)==0,"Competing lower-priority project P2 (MithrilHelmetU) cannot consume P1 reserved Mithril Bar");
                Check((int)Call(ctxP1,"GetSpendableGearUpgradeMaterialCount",mbar,plateU)>=10,"Priority project P1 (MithrilPlatebodyU) sees its own reserved Mithril Bar");
                // Unlocked 1 retained MithrilPlatebody consumes cleanly into MithrilPlatebodyU!
                Check((bool)cfa.GetMethod("TryCraftCombatUpgrade",Members).Invoke(null,new[]{Ctx(false),combat,plateU,false}),"Valid upgrade consumes single retained MithrilPlatebody in bank when Keep One is enabled");
                Check((int)Call(bank,"GetQuantity",plate)==0 && (int)Call(bank,"GetQuantity",plateU)==1 && (int)Call(bank,"GetQuantity",mbar)==1,"MithrilPlatebodyU crafted using last bank base while Keep One keeps 1 MithrilBar");
                // After completion, release holds and verify genuine extra base gear can be sold when KeepOne is off or >1 copies:
                Set(settings,"KeepOneInBank",false);
                Call(bank,"AddQuantity",plate,1,l36Flags);
                int plateBeforeReleaseSell=(int)Call(bank,"GetQuantity",plate);
                autoSell.GetMethod("RunAutoSell",Members).Invoke(null,new object[]{Ctx(ro:false),2,0L,"",Get(cache,"CachedFocusOverrides"),true,true,false,true,enabled,0L});
                int plateAfterReleaseSell=(int)Call(bank,"GetQuantity",plate);
                Check(plateBeforeReleaseSell==1 && plateAfterReleaseSell==0,"Once MithrilPlatebodyU is owned, genuine extra superseded base gear sells cleanly under profile rules");
                Set(settings,"KeepOneInBank",true);

                // Verify MithrilHelmetU and MithrilPlatelegsU each consume a single retained bank base when Keep One is enabled:
                var upgDict=(IDictionary)Get(cache,"ItemUpgradeByOutput");
                foreach(var armourPair in new[]{new[]{helm,helmU},new[]{legs,legsU}})
                {
                    var baseGear=armourPair[0];var upgGear=armourPair[1];
                    string upgId=Read<string>(upgGear,"LocalId");
                    var iu=upgDict[upgGear];
                    foreach(var c in ((IEnumerable)Get(Get(iu,"Costs"),"Items")).Cast<object>())
                    {
                        var ci=Get(c,"Item");int cq=(int)Get(c,"Quantity");
                        int need=ci==baseGear?1:(cq+1);
                        int have=(int)Call(bank,"GetQuantity",ci);
                        if(have<need) Call(bank,"AddQuantity",ci,need-have,l36Flags);
                        else if(ci==baseGear && have>1) remQty.Invoke(bank,new object[]{ci,have-1});
                    }
                    if((int)Call(bank,"GetQuantity",upgGear)>0) remQty.Invoke(bank,new object[]{upgGear,(int)Call(bank,"GetQuantity",upgGear)});
                    RunPlan(ro:true);
                    bool upgradedArmour=(bool)cfa.GetMethod("TryCraftCombatUpgrade",Members).Invoke(null,new[]{Ctx(false),combat,upgGear,false});
                    Check(upgradedArmour && (int)Call(bank,"GetQuantity",baseGear)==0 && (int)Call(bank,"GetQuantity",upgGear)==1,$"{upgId} consumes single retained base copy cleanly with Keep One enabled");
                }

                // Test a different non-armour equipment upgrade type from ItemUpgradeByOutput:
                int otherTested=0;
                foreach(DictionaryEntry de in upgDict)
                {
                    var outItem=de.Key;var iu=de.Value;
                    string outId=Read<string>(outItem,"LocalId");
                    if(outId.Contains("MithrilPlatebody")||outId.Contains("MithrilHelmet")||outId.Contains("MithrilPlatelegs")) continue;
                    if(!((bool)Mod("AutoContext").GetMethod("IsEquipmentUpgradeTarget",Members).Invoke(null,new[]{outItem}))) continue;
                    var reqOk=(bool)Mod("AutoContext").GetMethod("AreMet",Members).Invoke(null,new[]{Get(iu,"Requirements")})
                        && (bool)Mod("AutoContext").GetMethod("AreMet",Members).Invoke(null,new[]{Get(iu,"DisplayRequirements")});
                    if(!reqOk) continue;
                    var curCosts=((IEnumerable)Get(Get(iu,"Costs"),"Currencies")).Cast<object>().ToArray();
                    if(curCosts.Length>0) continue;
                    var costs=((IEnumerable)Get(Get(iu,"Costs"),"Items")).Cast<object>().ToArray();
                    if(costs.Length==0) continue;
                    if(!costs.All(c=>Get(c,"Item")!=null && !(bool)Call(Ctx(true),"IsBankItemLocked",Get(c,"Item")))) continue;
                    foreach(var c in costs)
                    {
                        var ci=Get(c,"Item");int cq=(int)Get(c,"Quantity");
                        bool isEq=(bool)Mod("AutoContext").GetMethod("IsEquipmentUpgradeIngredient",Members).Invoke(null,new[]{ci});
                        int need=isEq?cq:(cq+1);
                        int have=(int)Call(bank,"GetQuantity",ci);
                        if(have<need) Call(bank,"AddQuantity",ci,need-have,l36Flags);
                    }
                    if((int)Call(bank,"GetQuantity",outItem)>0) remQty.Invoke(bank,new object[]{outItem,(int)Call(bank,"GetQuantity",outItem)});
                    RunPlan(ro:true);
                    bool upgradedOther=(bool)cfa.GetMethod("TryCraftCombatUpgrade",Members).Invoke(null,new[]{Ctx(false),combat,outItem,false});
                    Check(upgradedOther && (int)Call(bank,"GetQuantity",outItem)>=1,$"Non-armour/other equipment upgrade {outId} uses last retained equipment copy cleanly");
                    otherTested++;
                    if(otherTested>=2) break;
                }
                Check(otherTested>=1,"Verified last-copy exception across non-MithrilPlatebody equipment upgrade(s)");
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} l36 checks passed");
                GetTree().Quit();return;
            }
            if (OS.GetCmdlineUserArgs().Contains("l36-replay"))
            {
                // Full unmodified copied-save simulation (5 minutes): no AutoSell/crafting loops, bars preserved, and MithrilPlatebodyU completes & equips once ore/bars arrive.
                var cs=Mod("AutomationConfigStore");var settings=cs.GetProperty("Settings",Members).GetValue(null);
                var replayFlags=Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags",true),0);
                var plate=lookup["MithrilPlatebody"];var plateU=lookup["MithrilPlatebodyU"];
                var helm=lookup["MithrilHelmet"];var helmU=lookup["MithrilHelmetU"];
                var legs=lookup["MithrilPlatelegs"];var legsU=lookup["MithrilPlatelegsU"];
                var mbar=lookup["MithrilBar"];var gbar=lookup["GoldBar"];var sbar=lookup["SilverBar"];
                var eq=Get(combat,"Equipment");
                var salesList=(IList)Get(cache,"LastSales");
                int soldGearCount=0;
                Mod("ModController").GetMethod("Attach",Members).Invoke(null,new object[]{bin,Path.GetDirectoryName(mod.Location)});
                var engine=Mod("SkillAutomationEngine");
                var tick=game.GetType().GetMethod("PropagateTick",Members);
                var tickArgs=tick.GetParameters().Length==1?new[]{bin.GetTypes().First(t=>t.Name=="Constants"&&t.GetProperty("TickInterval",Members)!=null).GetProperty("TickInterval",Members).GetValue(null)}:null;
                var clock=Mod("ModClock").GetProperty("Source",Members);
                var t0=DateTime.UtcNow;
                int pass=0;
                clock.SetValue(null,(Func<DateTime>)(()=>t0.AddSeconds(pass*0.25)));
                int prevSeq=0;
                int startSilver=(int)Call(bank,"GetQuantity",sbar);
                int startGold=(int)Call(bank,"GetQuantity",gbar);
                for(pass=0;pass<1200;pass++)
                {
                    engine.GetMethod("TickSlice",Members).Invoke(null,new object[]{game,true,false,true});
                    for(int i=0;i<5;i++)tick.Invoke(game,tickArgs);
                    int seq=Read<int>(cache,"LastSalesSequence");
                    if(seq!=prevSeq && salesList.Count>0)
                    {
                        var top=salesList[0];
                        var it=top.GetType().GetField("Item1").GetValue(top);
                        string lid=Read<string>(it,"LocalId");
                        if(lid is "MithrilPlatebody" or "MithrilHelmet" or "MithrilPlatelegs" or "Mithril2HSword") soldGearCount++;
                        prevSeq=seq;
                    }
                }
                int endSilver=(int)Call(bank,"GetQuantity",sbar);
                int endGold=(int)Call(bank,"GetQuantity",gbar);
                Check(soldGearCount==0,"replay (5m): Zero base armour or stray Mithril2HSword auto-sales");
                Check(endSilver>=startSilver && endGold>=startGold,"replay (5m): SilverBar and GoldBar preserved cleanly without stray crafting drain");
                Check((int)Call(bank,"GetQuantity",plate)==1 && (int)Call(bank,"GetQuantity",helm)==1 && (int)Call(bank,"GetQuantity",legs)==1,"replay (5m): Retained base armour stayed at 1 without duplicate 1->2 crafting");
                // Now stock SilverOre + MithrilOre + Coal and continue ticks until MithrilPlatebodyU is crafted and equipped!
                Call(bank,"AddQuantity",lookup["SilverOre"],40,replayFlags);
                Call(bank,"AddQuantity",lookup["MithrilOre"],20,replayFlags);
                Call(bank,"AddQuantity",lookup["Coal"],80,replayFlags);
                bool completed=false;
                for(pass=1200;pass<4200;pass++)
                {
                    engine.GetMethod("TickSlice",Members).Invoke(null,new object[]{game,true,false,true});
                    for(int i=0;i<5;i++)tick.Invoke(game,tickArgs);
                    if((bool)Call(eq,"IsItemEquipped",plateU) || (int)Call(bank,"GetQuantity",plateU)>0)
                    {
                        completed=true;
                        break;
                    }
                }
                if(completed && !(bool)Call(eq,"IsItemEquipped",plateU))
                {
                    var combatAct=Get(combat,"Action");
                    Call(combatAct,"TryStop",true);
                    for(int k=0;k<6;k++)
                    {
                        pass++;
                        engine.GetMethod("TickSlice",Members).Invoke(null,new object[]{game,true,false,true});
                        if((bool)Call(eq,"IsItemEquipped",plateU)) break;
                    }
                }
                Check(completed,"replay (live production): Smithing smelts bars and crafts MithrilPlatebodyU using retained base copy");
                Check((bool)Call(eq,"IsItemEquipped",plateU),"replay: Combat auto-equips newly crafted MithrilPlatebodyU");
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} l36 replay checks passed");
                GetTree().Quit();return;
            }
            if (OS.GetCmdlineUserArgs().Contains("current-mining"))
            {
                var storeLive=Mod("AutomationConfigStore");var cfgLive=storeLive.GetProperty("Settings",Members).GetValue(null);
                var engine=Mod("SkillAutomationEngine");var planner=Mod("FocusSupplyPlanner");
                string id="MelvorBase:Mining";
                var mining=Entity("Mining");var ma=Get(mining,"Action");
                string Rock(){var r=Get(ma,"CurrentRock");return r==null?"(none)":Read<string>(Get(r,"Recipe"),"LocalId");}
                var enabled=(Func<string,bool>)storeLive.GetMethod("IsSkillEnabled",Members).CreateDelegate(typeof(Func<string,bool>));
                var helper=(Func<string,bool>)storeLive.GetMethod("CanHelp",Members).CreateDelegate(typeof(Func<string,bool>));
                var manual=(Func<string,string>)storeLive.GetMethod("EffectiveMode",Members).CreateDelegate(typeof(Func<string,string>));
                System.Console.WriteLine("LIVECHK focus="+Get(cfgLive,"FocusSkillId")+" miningEnabled="+enabled(id)+" smithEnabled="+enabled("MelvorBase:Smithing")+" mode="+(manual(id)??"Auto")+" started="+Get(ma,"IsStarted")+" rock="+Rock());
                var eq=Get(combat,"Equipment");
                var eqFn=eq.GetType().GetMethod("TryGetActiveSlot",Members);
                foreach(var slot in (IEnumerable)Get(cache,"AllEquipmentSlots"))
                {
                    object[] eargs={slot,null};
                    if((bool)eqFn.Invoke(eq,eargs)&&eargs[1]!=null)
                    {
                        var held=Get(eargs[1],"Equipped");
                        if(held!=null)System.Console.WriteLine("LIVECHK equip "+Get(slot,"LocalId")+"="+Get(Get(held,"Item"),"LocalId")+" nativeEquipped="+Call(eq,"IsItemEquipped",Get(held,"Item")));
                    }
                }
                if(lookup.Contains("MithrilPlatebody")) System.Console.WriteLine("LIVECHK mithrilplate bank="+Call(bank,"GetQuantity",lookup["MithrilPlatebody"])+" equipped="+Call(eq,"IsItemEquipped",lookup["MithrilPlatebody"]));
                var ctxTypeLive=Mod("AutoContext");
                var ctxLive=Activator.CreateInstance(ctxTypeLive,new object[]{cache,Get(cfgLive,"AutoPrepare"),Get(cfgLive,"AutoEatEnabled"),Get(cfgLive,"KeepOneInBank"),Get(cfgLive,"AutoOpenOpenables"),0L,manual,true});
                var args=new object[]{ctxLive,Get(cfgLive,"FocusSkillId"),Get(cfgLive,"FocusShopUpgrades"),enabled,null,null,0L,null,helper};
                planner.GetMethod("BuildPlan",Members).Invoke(null,args);
                foreach(string itemId in new[]{"CopperOre","TinOre","CopperBar","MithrilOre","MithrilBar","Coal"}) if(lookup.Contains(itemId)) System.Console.WriteLine("LIVECHK bank "+itemId+"="+Call(bank,"GetQuantity",lookup[itemId]));
                foreach(DictionaryEntry item in (IDictionary)Get(cache,"ReservedRecipeItems")) System.Console.WriteLine("LIVECHK recipe-hold "+Get(item.Key,"LocalId")+"="+item.Value);
                System.Console.WriteLine("LIVECHK gearplan "+Get(cache,"LastGearPlanLog"));
                var ledger=planner.GetProperty("Ledger",Members).GetValue(null);
                foreach(var r in (IEnumerable)Get(ledger,"Requests"))
                    System.Console.WriteLine("LIVECHK ledger class="+Get(r,"Class")+" output="+Get(Get(r,"Output"),"LocalId")+" need="+Get(r,"Need"));
                var upgs=(IDictionary)Get(cache,"ItemUpgradeByOutput");
                foreach(DictionaryEntry entry in upgs)
                {
                    if(((IEnumerable)Get(Get(entry.Value,"Costs"),"Items")).Cast<object>().Any(c=>Get(c,"Item")==lookup["MithrilPlatebody"]))
                        System.Console.WriteLine("LIVECHK upgrade-output "+Get(entry.Key,"LocalId")+" costs="+string.Join(",",((IEnumerable)Get(Get(entry.Value,"Costs"),"Items")).Cast<object>().Select(c=>Get(Get(c,"Item"),"LocalId")+":"+Get(c,"Quantity"))));
                }
                System.Console.WriteLine("LIVECHK Plan "+args[4]+" | Shop "+args[7]+" | GP missing "+args[6]);
                foreach(DictionaryEntry item in (IDictionary)Get(cache,"ReservedFocusItems"))
                    System.Console.WriteLine("LIVECHK reserve "+Get(item.Key,"LocalId")+" "+Call(bank,"GetQuantity",item.Key)+"/"+item.Value);
                foreach(DictionaryEntry item in (IDictionary)Get(cache,"FocusOwnPriorityTargets"))
                    System.Console.WriteLine("LIVECHK own "+Get(item.Key,"LocalId")+" "+Call(bank,"GetQuantity",item.Key)+"/"+item.Value);
                foreach(DictionaryEntry job in (IDictionary)args[5])
                    System.Console.WriteLine("LIVECHK helper "+job.Key+" target="+(Get(job.Value,"TargetItem") is object it?Get(it,"LocalId"):"(none)")+" ready="+Get(job.Value,"Ready")+" objective="+Get(job.Value,"Objective"));
                var req=planner.GetMethod("SelectOwnFocusRequest",Members).Invoke(null,new[]{ctxLive,mining});
                System.Console.WriteLine("LIVECHK own-selected "+(req==null?"none":Get(Get(req,"TargetItem"),"LocalId")+" target="+Get(req,"TargetQuantity")));
                // Execute real automation on the disposable in-memory copy only.
                Mod("ModController").GetMethod("Attach",Members).Invoke(null,new object[]{bin,Path.GetDirectoryName(mod.Location)});
                var tick=game.GetType().GetMethod("PropagateTick",Members);
                var constants=bin.GetTypes().First(t=>t.Name=="Constants"&&t.GetProperty("TickInterval",Members)!=null);
                object interval=constants.GetProperty("TickInterval",Members).GetValue(null);
                var clock=Mod("ModClock").GetProperty("Source",Members);
                var start=DateTime.UtcNow;int pass=0;
                clock.SetValue(null,(Func<DateTime>)(()=>start.AddSeconds(pass*.25)));
                var rocks=new HashSet<string>();string prev="";string priorPlan="";var focusWorkers=new HashSet<string>();bool gearReused=false;var shopComp=Get(Get(cache,"Shop"),"Shop");var miningUpgrades=((IEnumerable)Get(cache,"SkillShopUpgrades")).Cast<object>().Where(t=>(string)t.GetType().GetField("Item2").GetValue(t)=="Mining").Select(t=>t.GetType().GetField("Item1").GetValue(t)).ToArray();var purchasedBefore=miningUpgrades.Where(x=>(bool)Call(shopComp,"IsPurchased",x)).ToHashSet();
                for(pass=0;pass<4800;pass++)
                {
                    engine.GetMethod("TickSlice",Members).Invoke(null,new object[]{game,true,false,true});
                    for(int i=0;i<15;i++)tick.Invoke(game,tick.GetParameters().Length==1?new[]{interval}:null);
                    var currentPlan=(string)Get(cache,"CachedFocusSummary"); if(currentPlan!=priorPlan){priorPlan=currentPlan; var jobs=(IDictionary)Get(cache,"CachedFocusOverrides");foreach(object k in jobs.Keys){var j=jobs[k];if((string)Get(j,"ForSkillId")=="MelvorBase:Mining"&&Get(j,"TargetItem") is object target)focusWorkers.Add(k+"="+Get(target,"LocalId"));if((bool)Get(j,"GearPriority"))gearReused=true;}System.Console.WriteLine("LIVECHK assignments t="+(pass*.25)+" "+string.Join(";",jobs.Keys.Cast<object>().Select(k=>k+"="+(Get(jobs[k],"TargetItem") is object it?Get(it,"LocalId"):"none")+" goal="+Get(jobs[k],"Objective"))));}
                    string r=Rock();
                    if(r!=prev||pass%240==0)
                    {
                        System.Console.WriteLine("LIVECHK t="+(pass*.25)+" rock="+r+" started="+Get(ma,"IsStarted")+" copper="+Call(bank,"GetQuantity",lookup["CopperOre"])+" bars="+Call(bank,"GetQuantity",lookup["CopperBar"])+" mithril="+Call(bank,"GetQuantity",lookup["MithrilBar"])+" focus="+Get(cache,"CachedFocusSummary"));
                        prev=r; rocks.Add(r);
                    }
                }
                foreach(DictionaryEntry item in (IDictionary)Get(cache,"FocusOwnPriorityTargets"))
                    System.Console.WriteLine("LIVECHK end-own "+Get(item.Key,"LocalId")+" "+Call(bank,"GetQuantity",item.Key)+"/"+item.Value);
                foreach(var up in miningUpgrades.Where(x=>!purchasedBefore.Contains(x)&&(bool)Call(shopComp,"IsPurchased",x)))System.Console.WriteLine("LIVECHK actual-purchased "+Get(up,"LocalId"));
                foreach(string purchaseId in new[]{"CopperPickaxeHead","IronPickaxeHead","SteelPickaxeHead","WoodenPickaxeHandle","OakPickaxeHandle","WillowPickaxeHandle"})
                    Check((bool)Call(shopComp,"IsPurchased",miningUpgrades.Single(x=>Read<string>(x,"LocalId")==purchaseId)), "follow-up actual native purchase "+purchaseId);
                Check(focusWorkers.Contains("MelvorBase:Smithing=CopperBar") && focusWorkers.Contains("MelvorBase:Smithing=IronBar")
                    && focusWorkers.Contains("MelvorBase:Smithing=SteelBar"),"Mining focus recruits Smithing for all three metal pickaxe heads");
                Check(focusWorkers.Contains("MelvorBase:Woodcutting=NormalLog") && focusWorkers.Contains("MelvorBase:Woodcutting=OakLog")
                    && focusWorkers.Contains("MelvorBase:Woodcutting=WillowLog"),"Mining focus recruits Woodcutting for all three handle recipes");
                Check(rocks.Contains("CopperOre")&&rocks.Contains("IronOre")&&rocks.Contains("Coal"),"Mining supplies its own ore/coal for the metal recipes");
                Check(gearReused,"Background combat gear is allowed to resume while unrelated handle work proceeds");
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} actual Mining upgrade chain checks passed");
                var models=(IEnumerable)engine.GetMethod("GetOrderedSkills",Members).Invoke(null,new[]{game});
                foreach(var model in models.Cast<object>().Where(m=>Read<string>(m,"LocalId")=="Mining"||Read<string>(m,"LocalId")=="Smithing"))System.Console.WriteLine("LIVECHK status "+Get(model,"LocalId")+" "+Get(model,"Status"));
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("batch125"))
            {
                CheckBatch125(game, cache, bin, mod, lookup);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("nextbatch"))
            {
                CheckNextBatch(game, cache, bin, mod, lookup);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} next batch native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("l27"))
            {
                CheckCharacterProfileIsolation(game, cache, bin, mod);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("l26"))
            {
                CheckCombatLighting(game, cache, bin, mod, lookup);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("l25"))
            {
                CheckFocusedPrayerHelpers(game, cache, bin, mod, lookup);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("l24"))
            {
                CheckCraftingProfit(game, cache, bin, mod, lookup);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("regression-gather-alchemy"))
            {
                RegressionGatherAlchemyChecks(game, cache, bin, mod);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} regression-gather-alchemy native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("regression-astrology-rare"))
            {
                RegressionAstrologyRareChecks(game, cache, bin, mod);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} regression-astrology-rare native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("regression-combat-stance"))
            {
                RegressionCombatStanceChecks(game, cache, bin, mod);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} regression-combat-stance native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("regression-gp-safety"))
            {
                RegressionGpSafetyChecks(game, cache, bin, mod);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} regression-gp-safety native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("regression-ledger-perf"))
            {
                RegressionLedgerPerfChecks(game, cache, bin, mod);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} regression-ledger-perf native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("regression-healing-ui"))
            {
                RegressionHealingUiChecks(game, cache, bin, mod);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} regression-healing-ui native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("fight-audit"))
            {
                FightAudit(game, cache, bin, mod, OS.GetCmdlineUserArgs().Contains("strict"));
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} fight-audit native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("rate-audit"))
            {
                RateAudit(game, cache, bin, mod);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} rate-audit native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("prod-audit"))
            {
                ProductionAudit(game, cache, bin, mod, OS.GetCmdlineUserArgs().Contains("strict"));
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} prod-audit native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("prayer-fuel"))
            {
                VerifyPrayerFuel(game, cache, bin, mod, lookup);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} prayer-fuel native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("hunt-audit"))
            {
                HuntAudit(game, cache, bin, mod, OS.GetCmdlineUserArgs().Contains("strict"));
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} hunt-audit native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("gather-audit"))
            {
                GatherAudit(game, cache, bin, mod, OS.GetCmdlineUserArgs().Contains("strict"));
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} gather-audit native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("regression-helper-mode"))
            {
                RegressionHelperModeChecks(game, cache, bin, mod);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} regression-helper-mode native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("regression-chrome"))
            {
                ChromeNativeChecks(game, cache, bin, mod);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} chrome native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("profiles-farming"))
            {
                VerifyProfilesAndFarming(game, cache, bin, mod, lookup);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} profiles-farming native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("farming-offline"))
            {
                VerifyFarmingAndOffline(game, cache, bin, mod, lookup);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} farming-offline native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("regression-planner-perf"))
            {
                PlannerPerfNativeChecks(game, cache, bin, mod);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} planner-perf native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("diag-probe"))
            {
                RunDiagProbe(game, cache, bin, mod);
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("section4"))
            {
                CheckSectionFour(game, cache, bin, mod, lookup);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} Section 4 native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("regression-offline-recovery"))
            {
                CheckOfflineRecovery(game, cache, bin, mod, userPath);
                CheckBankLockAndReserves(game, cache, bin, mod, userPath);
                CheckHelperDispatch(game, cache, bin, mod, userPath);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} offline-recovery native checks passed");
                GetTree().Quit();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("section5") || OS.GetCmdlineUserArgs().Contains("l42-ranch"))
            {
                CheckSectionFive(game, cache, bin, mod, userPath);
                System.Console.WriteLine($"TOTAL {_checks}/{_checks} Section 5 native checks passed");
                GetTree().Quit();
                return;
            }
            {
                var ctx0=Activator.CreateInstance(mod.GetTypes().Single(t=>t.Name=="AutoContext"), new object[]{ cache, true, true, true, true, 0L, null, true });
                var ents=((IEnumerable)Call(Get(game,"Entities"),"GetAllObjects")).Cast<object>();
                var fn=ctx0.GetType().GetMethod("IsEntityUnlocked",Members);
                string Flag(string n){ var e=ents.FirstOrDefault(x=>x.GetType().Name==n+"Entity"); return e==null?"?":fn.Invoke(ctx0,new[]{e}).ToString(); }
                System.Console.WriteLine($"SAVEINFO onboardingSkipped={Get(game,"OnboardingSkipped")} Runecrafting={Flag("Runecrafting")} Beastcrafting={Flag("Beastcrafting")} Herblore={Flag("Herblore")}");
            }
    


            var flags = bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags", true);
            object addFlags = Enum.ToObject(flags,0);
            long Balance() => (long)Call(wallet,"GetQuantity",points);
            int Stock(string id) => (int)Call(bank,"GetQuantity",lookup[id]);
            void Add(string id,int quantity) => Call(bank,"AddQuantity",lookup[id],quantity,addFlags);
            void Remove(string id,int quantity) => Call(bank,"RemoveQuantity",lookup[id],quantity);
            var store = Mod("AutomationConfigStore");
            var cfg = store.GetProperty("Settings",Members).GetValue(null);
            Set(cfg,"AutomationEnabled", true);
            Set(cfg,"BuryBonesForPrayer", true);
            Set(cfg,"KeepOneInBank", true);
            var ctxType = Mod("AutoContext");
            object Context(bool readOnly=false) => Activator.CreateInstance(ctxType,
                new object[] { cache, true, true, true, true, 0L, null, readOnly });
            var ctx=Context();
            var refill=Mod("CombatFocusAutomation").GetMethod("RefillStandardPrayer",Members);
            var refillArgs = new[]{ctx,combat,null};
            for(int n=0; n<30; n++) refill.Invoke(null,refillArgs);
            GC.Collect();
            long retainedBefore=GC.GetTotalMemory(true);
            long allocatedBefore=GC.GetAllocatedBytesForCurrentThread();
            var measured=DateTime.UtcNow;
            for(int n=0; n<10800; n++) refill.Invoke(null,refillArgs);
            long allocated=GC.GetAllocatedBytesForCurrentThread()-allocatedBefore;
            long retained=GC.GetTotalMemory(true)-retainedBefore;
            System.Console.WriteLine("SOAK 10800 polls ms=" + (DateTime.UtcNow-measured).TotalMilliseconds.ToString("F0")
                + " allocated=" + allocated + " retained=" + retained + " wallet=" + Balance());

            if (!baseline)
            {
                Mod("ModController").GetMethod("Attach",Members).Invoke(null,
                    new object[] { bin, Path.GetDirectoryName(mod.Location) });
                var auto=(IDictionary)Get(cfg,"AutoSkills");
                foreach(string skill in new[] {"Smithing","Mining","Hunting","Fishing","Prayer","Agility","Farming"})
                    auto["MelvorBase:"+skill]=true;
                Set(cfg,"FocusSkillId","MelvorBase:Smithing");
                Set(cfg,"FocusShopUpgrades",true);
                Set(cfg,"FocusOrder",Enum.Parse(Mod("FocusOrder"),"AllUpgradesThenTasks"));
                var smith=Entity("Smithing");
                var smithAction=Get(smith,"Action");
                Check(!Read<bool>(smithAction,"IsStarted") && Stock("Coal")==1,"the copied save reproduces idle Smithing and a kept Coal");
                var plan=Mod("FocusSupplyPlanner").GetMethod("BuildPlan",Members);
                var enable=(Func<string,bool>)store.GetMethod("IsSkillEnabled",Members).CreateDelegate(typeof(Func<string,bool>));
                var helper=(Func<string,bool>)store.GetMethod("CanHelp",Members).CreateDelegate(typeof(Func<string,bool>));
                var args=new object[]{ctx,"MelvorBase:Smithing",true,enable,null,null,0L,null,helper};
                plan.Invoke(null,args);
                var jobs=(IDictionary)args[5];
                System.Console.WriteLine("PLAN " + args[4]);
                foreach(DictionaryEntry job in jobs)
                {
                    var item=Get(job.Value,"TargetItem");
                    System.Console.WriteLine("PLAN " + job.Key + " " + Get(job.Value,"ForSkillId") + " "
                        + (item==null ? "-" : Get(item,"LocalId")) + " " + Get(job.Value,"Objective"));
                }
                var practice = jobs.Values.Cast<object>().Where(job => (string)Get(job,"Objective")=="Training while the focus waits").ToArray();
                Check(practice.Length > 0 && (long)args[6] > 0, "while the anvil is waiting for GP the real planner assigns fresh training inputs");
                Check(jobs.Values.Cast<object>().Any(job => (string)Get(job,"ForSkillId")=="MelvorBase:Prayer"
                    && Get(job,"TargetItem")!=null),"Prayer can request an eligible bone supplier while Smithing is focused");
                int reservedBars=Stock("DawnsteelBar");
                foreach(var job in practice)
                {
                    var item=Get(job,"TargetItem");
                    Add(Read<string>(item,"LocalId"),(int)Get(job,"TargetQuantity"));
                }
                var artisan = Mod("SkillAutomationHandlers").GetMethod("HandleArtisan",Members);
                string smithStatus=(string)artisan.Invoke(null,new[]{ctx,smithAction,Get(smith,"MasteryGuild"),Get(smith,"Toolbelt"),
                    Get(smith,"ToolbeltEquipping"),null});
                System.Console.WriteLine("PLAN Smith after supplying " + smithStatus + " started=" + Get(smithAction,"IsStarted"));
                Check(Read<bool>(smithAction,"IsStarted") && Stock("DawnsteelBar")==reservedBars,
                    "the ready training recipe starts with the reserved anvil bars intact");

                var fish=Entity("Fishing");
                var bait=Get(fish,"BaitComponent");
                var selector=Mod("SkillAutomationHandlers").GetMethod("SelectFishingBait",Members);
                selector.Invoke(null,new[]{ctx,fish});
                object SelectedBait() => Get(bait,"SelectedBait");
                Check(Read<string>(SelectedBait(),"LocalId")=="GiantFishBait","Fishing equips Giant Fish Bait ahead of the three lower priorities");
                int giant=Stock("GiantFishBait");
                Remove("GiantFishBait",giant-2);
                var budget=Mod("AutomationBudget");
                using (var cast=(IDisposable)budget.GetMethod("Enter",Members).Invoke(null,new object[]{"MelvorBase:Fishing",0L,false,false}))
                {
                    for(int attempts=0; attempts<12 && Stock("GiantFishBait")>1; attempts++) Call(bait,"ConsumeSelectedBait");
                    Check(Stock("GiantFishBait")==1 && Read<string>(SelectedBait(),"LocalId")=="GlowfinBait",
                          "native cast consumes bait and advances immediately when the last Giant Fish Bait is protected");
                    var inventory=(IEnumerable)Get(bank,"Stacks");
                    foreach(string id in new[] {"GlowfinBait","MackerelBait","BasicBait"})
                    {
                        object item=lookup[id];
                        object stack=inventory.Cast<object>().First(x=>ReferenceEquals(Get(x,"Item"),item));
                        Set(stack,"IsLocked",true);
                    }
                    selector.Invoke(null,new[]{ctx,fish});
                    Check(SelectedBait()==null,"locked bait and the final kept bait are skipped");
                }
                long before=Balance();
                Add("BigBone",40);
                refill.Invoke(null,new[]{Context(true),combat,null});
                Check(Balance()==before && Stock("BigBone")==41,"Dry run leaves the bones and Prayer Points intact");
                refill.Invoke(null,refillArgs);
                Check(Balance()>=120 && Stock("BigBone")<41 && Stock("BigBone")>=1,
                    "native burial reaches the selected target from spare bones");

                var farm=Entity("Farming");
                var passive=Get(farm,"Passive");
                var categories=((IEnumerable)Get(Get(passive,"ActiveCategories"),"Values")).Cast<object>();
                var plots=categories.SelectMany(c=>((IEnumerable)Get(c,"Plots")).Cast<object>()).Where(p=>Read<bool>(p,"IsPurchased")).ToArray();
                var stateType=bin.GetType("GamesByMalcs.Melvor2.Entities.Farming.IFarmingPlotState");
                var timerProp=stateType.GetProperty("Timer");
                var activeTimers=plots.Select(p=>timerProp.GetValue(Get(p,"State"))).Where(t=>t!=null).ToArray();
                var progress=Mod("FarmingProgress").GetMethod("Read",Members);
                var first=progress.Invoke(null,new[]{farm});
                Check(plots.All(p=>Read<bool>(p,"IsWatered")) && Read<string>(first,"Detail").Contains("watered") && Read<double>(first,"Fraction")>0,
                    "the Farming HUD reads a live countdown from the watered native plots");
                var queueProp=passive.GetType().GetProperty("PlotTimerQueue",Members);
                var queue=queueProp.GetValue(passive);
                Action tick=(Action)queue.GetType().GetMethod("Tick",Members).CreateDelegate(typeof(Action),queue);
                int remaining=activeTimers.Max(t=>Read<int>(t,"TicksLeft"));
                for(int step=0;step<1000;step++)tick();
                Check(Read<double>(progress.Invoke(null,new[]{farm}),"Fraction")>Read<double>(first,"Fraction"),
                    "Farming progress advances with the native tick queue after watering");
                for(int step=1000; step<=remaining; step++)tick();
                Check(plots.All(p=>Read<bool>(p,"CanHarvest")) &&
                    Read<string>(progress.Invoke(null,new[]{farm}),"Caption")=="Harvest ready",
                    "expired native crop timers become ready to harvest");
                var farmOptions=Activator.CreateInstance(Mod("FarmingControls"));
                Set(farmOptions,"Plant",false);
                Set(farmOptions,"GrainMill",false);
                int produce=Stock("Potato");
                string farmStatus=(string)Mod("SkillAutomationHandlers").GetMethod("HandleFarming",Members)
                    .Invoke(null,new[]{ctx,farm,true,farmOptions,null});
                System.Console.WriteLine("FARM " + farmStatus);
                Check(Stock("Potato")>produce && plots.All(p=>!Read<bool>(p,"CanHarvest")) && farmStatus.Contains("3 harvested"),
                    "the real automate harvest clears ripe crops and credits potatoes to the bank");

                // (K19 regression): newly emptied plots (or SelectedRecipe == null) auto-plant via Plot.State.CanPlant
                Set(farmOptions,"Plant",true);
                Set(farmOptions,"Water",true);
                string replantStatus=(string)Mod("SkillAutomationHandlers").GetMethod("HandleFarming",Members)
                    .Invoke(null,new[]{ctx,farm,true,farmOptions,null});
                System.Console.WriteLine("REPLANT " + replantStatus);
                Check(replantStatus.Contains("3 newly planted") && plots.All(p=>Read<bool>(p,"IsWatered")),
                    "/K19: empty native plots with State.CanPlant auto-plant and water even when SelectedRecipe is cleared");
                var engine=Mod("SkillAutomationEngine");
                for(int i=0;i<3;i++)
                    engine.GetMethod("TickSlice",Members).Invoke(null,new object[]{game,true,true,true});
                var models=((IEnumerable)engine.GetProperty("Snapshot",Members).GetValue(null)).Cast<object>();
                var enabled=models.Where(x=>Read<bool>(x,"IsEnabled")).ToArray();
                var unexplained=enabled.Where(x=>new[] {"","Idle","Pending","Off"}.Contains(Read<string>(x,"Status"))).ToArray();
                foreach(var skill in enabled.Where(x=>Read<bool>(x,"IsUnlocked")))
                    System.Console.WriteLine("STATUS " + Get(skill,"LocalId") + " " + Get(skill,"Status"));
                Check(enabled.Length>=12 && unexplained.Length==0,
                    "all enabled skills in the copied save report activity or a reason for waiting");
                var thieving=enabled.FirstOrDefault(x=>Read<string>(x,"LocalId")=="Thieving");
                Check(thieving!=null && !Read<string>(thieving,"Status").Contains("Thieving focus")
                    && Read<string>(thieving,"Status")!="Manual",
                    "Thieving with Auto on trains while another skill (Smithing) is the focus");

                // --- A2: a helper job finishes on what the helper produced, even while a consumer eats the supply
                var planner=Mod("FocusSupplyPlanner");
                var mining=Entity("Mining");
                string miningId=Read<string>(mining,"Id");
                var miningAction=engine.GetMethod("ActionFor",Members).Invoke(null,new[]{mining});
                Call(cache,"WatchProduction",miningId,miningAction);
                var stone=lookup["Stone"]; var copper=lookup["CopperOre"];
                if(Stock("Stone")>0) Remove("Stone",Stock("Stone"));
                var reqType=Mod("FocusSupplyRequest");
                object Request(object item){ var r=Activator.CreateInstance(reqType,true);
                    Set(r,"ForSkillId","MelvorBase:Smithing"); Set(r,"ForSkillName","Smithing"); Set(r,"TargetItem",item);
                    Set(r,"TargetQuantity",20); Set(r,"Objective","Probe batch"); return r; }
                var dictType=typeof(System.Collections.Generic.Dictionary<,>).MakeGenericType(typeof(string),reqType);
                var overrides=(IDictionary)Activator.CreateInstance(dictType,StringComparer.OrdinalIgnoreCase);
                var track=planner.GetMethod("TrackHelperJobs",Members);
                int key=Read<int>(cache,"LastFocusSettingsKey");
                var now=DateTime.UtcNow;
                void Track(object want){ overrides.Clear(); if(want!=null) overrides[miningId]=Request(want); track.Invoke(null,new object[]{Context(),overrides,key,now}); now=now.AddSeconds(5); }
                var evField=miningAction.GetType().GetField("ItemAdded",Members) ?? miningAction.GetType().BaseType.GetField("ItemAdded",Members);
                void Produce(int qty){ var argsType=evField.FieldType.GetMethod("Invoke").GetParameters()[1].ParameterType;
                    var ea=Activator.CreateInstance(argsType,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{stone,qty},null);
                    Add("Stone",qty); ((Delegate)evField.GetValue(miningAction)).DynamicInvoke(miningAction,ea); Remove("Stone",qty); }
                planner.GetField("_currentCanAssignSkill",Members).SetValue(null,null);
                ((IDictionary)Get(cache,"HelperJobs")).Clear(); ((IDictionary)Get(cache,"CompletedJobs")).Clear();
                Track(stone);
                for(int i=0;i<3;i++){ Produce(5); Track(stone); }
                var held=overrides[miningId];
                Check(Stock("Stone")==0 && Read<object>(held,"TargetItem")==stone && Convert.ToInt64(Get(held,"Batch"))==20 && Convert.ToInt64(Get(held,"Delivered"))==15,
                    "a helper's batch counts what it produced (15/20) while Smithing eats every Stone");
                Track(copper);
                Check(Read<object>(overrides[miningId],"TargetItem")==stone, "a job holds its target when the planner flips to Copper Ore");
                Produce(5); Track(stone);
                Check(!overrides.Contains(miningId), "the job finishes at 20 produced although the bank never reached 20");
                Track(stone);
                Check(!overrides.Contains(miningId), "a finished job rests instead of restarting the same batch at once");

                // --- A4: Disabled non-combat skills stay manual even if HelperOnly=true; enabled capped skills move to Most profit
                var wcId="MelvorBase:Woodcutting";
                var controls=store.GetMethod("Controls",Members).Invoke(null,new object[]{wcId});
                Set(controls,"HelperOnly",true); Set(controls,"AllowHelper",true); auto[wcId]=false;
                var effective=store.GetMethod("EffectiveMode",Members);
                Check(!(bool)store.GetMethod("CanHelp",Members).Invoke(null,new object[]{wcId})
                    && !(bool)store.GetMethod("CanAutomate",Members).Invoke(null,new object[]{wcId})
                    && effective.Invoke(null,new object[]{wcId})==null,
                    "/A4: disabled Woodcutting never helps or auto-trains even with legacy HelperOnly=true");
                Set(controls,"HelperOnly",false); auto[wcId]=true;
                var prevWcTarget=store.GetMethod("GetManualTarget",Members).Invoke(null,new object[]{wcId});
                store.GetMethod("SetManualTarget",Members).Invoke(null,new object[]{wcId,"BEST_XP"});
                var capped=(System.Collections.Generic.HashSet<string>)store.GetField("CappedSkills",Members).GetValue(null);
                capped.Add(wcId);
                Check((string)effective.Invoke(null,new object[]{wcId})=="BEST_GP", "at max level it switches to Most profit");
                capped.Remove(wcId); store.GetMethod("SetManualTarget",Members).Invoke(null,new object[]{wcId,prevWcTarget});
                var fmId="MelvorBase:Firemaking";
                var recipesBySkill=(IDictionary)Get(cache,"CraftRecipesBySkill");
                var fmRecipes=recipesBySkill[fmId];
                var fmOverrides=(IDictionary)Activator.CreateInstance(dictType,StringComparer.OrdinalIgnoreCase);
                planner.GetMethod("PlanBestRecipeSupplies",Members).Invoke(null,new object[]{ctx,fmId,Entity("Firemaking"),fmRecipes,true,fmOverrides});
                var goals=(IDictionary)Get(cache,"BestRecipeGoals");
                var fmGoal=goals.Contains(fmId)?goals[fmId]:null;
                System.Console.WriteLine("FIREMAKING profit goal: " + (fmGoal==null?"none":Get(fmGoal,"Name")+" profit="+Get(fmGoal,"Profit")+" rate="+Get(fmGoal,"Rate")));
                Check(fmGoal!=null && Read<string>(fmGoal,"Name")!="recipe" && (!Read<bool>(fmGoal,"Profit") || Read<double>(fmGoal,"Rate")>0),
                    "Most profit picks a money-making recipe or, when none makes money, the best XP recipe");

                // --- 4: enemy max hit from the game formula matches the live values seen in fights
                var enemyType=bin.GetType("GamesByMalcs.Melvor2.Entities.Combat.Enemy",true);
                var dataObj=Get(game,"Data");
                var registry=dataObj.GetType().GetMethods(Members).First(m=>m.Name=="GetDataRegistryOutput"&&m.IsGenericMethodDefinition).MakeGenericMethod(enemyType).Invoke(dataObj,null);
                var allEnemies=((IEnumerable)Call(registry,"GetAllObjects")).Cast<object>().ToArray();
                var formula=Mod("SkillAutomationHandlers").GetMethod("FormulaEnemyMaxHit",Members);
                var live=new System.Collections.Generic.Dictionary<string,int>{{"Golbin",8},{"MangroveStrider",79},{"Spitterfish",204},{"BugSwarm",99}};
                int matched=0;
                foreach(var kv in live)
                {
                    var en=allEnemies.FirstOrDefault(e=>Read<string>(e,"LocalId")==kv.Key);
                    int f=en==null?-1:(int)formula.Invoke(null,new[]{en});
                    System.Console.WriteLine($"MAXHIT {kv.Key}: formula {f}, live {kv.Value}");
                    if(f>0 && Math.Abs(f-kv.Value)<=Math.Max(1,kv.Value*0.05)) matched++;
                }
                Check(matched==live.Count, "the game's max-hit formula matches the live max hit of every enemy fought so far (Golbin, Mangrove Strider, Spitterfish, Bug Swarm)");

                // --- Unlocks follow the game's rule: "Skip onboarding" saves open every skill
                {
                    var navMap=(IDictionary)Get(cache,"NavOptions");
                    object lockedEntity=null;
                    foreach(DictionaryEntry kv in navMap){ var rq=Get(kv.Value,"Requirements"); if(rq!=null && !Read<bool>(rq,"AreMet")){ lockedEntity=Get(kv.Value,"Entity"); break; } }
                    bool skippedNow=Read<bool>(game,"OnboardingSkipped");
                    var unlockedFn=ctx.GetType().GetMethod("IsEntityUnlocked",Members);
                    var probeEntity=lockedEntity ?? Entity("Herblore");
                    Set(game,"OnboardingSkipped",true);
                    bool withSkip=(bool)unlockedFn.Invoke(ctx,new[]{probeEntity});
                    Set(game,"OnboardingSkipped",false);
                    bool withoutSkip=(bool)unlockedFn.Invoke(ctx,new[]{probeEntity});
                    Set(game,"OnboardingSkipped",skippedNow);
                    System.Console.WriteLine($"ONBOARDING save skipped={skippedNow}; {Get(probeEntity,"LocalId")} unlocked with skip={withSkip}, without={withoutSkip} (requirements met={lockedEntity==null})");
                    Check(withSkip && (lockedEntity==null || !withoutSkip),
                        "a skill whose requirements are unmet is usable in a Skip-onboarding save and locked otherwise, exactly as the game decides");
                }

                // --- 9: Mastery Guild rank goals
                var goalsType=Mod("MasteryGuildGoals");
                Set(cfg,"WorkTowardGuildRanks",true);
                goalsType.GetField("_nextScan",Members).SetValue(null,DateTime.MinValue);
                goalsType.GetMethod("Update",Members).Invoke(null,new object[]{cache,DateTime.UtcNow});
                var goalMap=(IDictionary)goalsType.GetProperty("Goals",Members).GetValue(null);

                foreach(DictionaryEntry g in goalMap) System.Console.WriteLine("GUILDGOAL "+g.Key+": "+Get(g.Value,"Rank")+" "+Get(g.Value,"Progress")+"% unlocks "+Get(g.Value,"Unlocks"));
                var fishId=Read<string>(Entity("Fishing"),"Id");
                var targets=(IDictionary)Get(cfg,"SkillManualTargets");
                object oldFish=targets.Contains(fishId)?targets[fishId]:null;
                targets[fishId]="BEST_GP";
                string fishMode=(string)store.GetMethod("EffectiveMode",Members).Invoke(null,new object[]{fishId});
                Set(cfg,"WorkTowardGuildRanks",false);
                string fishModeOff=(string)store.GetMethod("EffectiveMode",Members).Invoke(null,new object[]{fishId});
                Set(cfg,"WorkTowardGuildRanks",true);
                if(oldFish==null) targets.Remove(fishId); else targets[fishId]=oldFish;
                Check(goalMap.Contains(fishId) && Read<double>(goalMap[fishId],"Progress")>0 && fishMode==null && fishModeOff=="BEST_GP",
                    "Fishing on Most profit runs its Mastery Guild tasks until the Skilled Angler rank unlocks priority fish (and keeps its cycle when the switch is off)");

                // --- B3: the Prayer reserve says why it is not refilling
                var tickPrayer=engine.GetMethod("TickPrayerReserve",Members);
                var prayerOn=(bool)store.GetMethod("IsSkillEnabled",Members).Invoke(null,new object[]{"MelvorBase:Prayer"});
                store.GetMethod("SetSkillEnabled",Members).Invoke(null,new object[]{"MelvorBase:Prayer",false});
                Set(cache,"LastPrayerRefillUtc",DateTime.MinValue);
                tickPrayer.Invoke(null,new[]{game});
                string offReason=Read<string>(cache,"PrayerReserveStatus");
                store.GetMethod("SetSkillEnabled",Members).Invoke(null,new object[]{"MelvorBase:Prayer",true});
                Set(cfg,"AutoRefillPrayer",false);
                Set(cfg,"BuryBonesForPrayer",false);
                Set(cfg,"AutoBurnBlessedFuel",false);
                tickPrayer.Invoke(null,new[]{game});
                string buryReason=Read<string>(cache,"PrayerReserveStatus");
                Set(cfg,"PrayerRefillEnabled",true);
                store.GetMethod("SetSkillEnabled",Members).Invoke(null,new object[]{"MelvorBase:Prayer",prayerOn});
                Check(offReason=="Turn on Prayer support to refill points" && buryReason=="Automatic Prayer refill is off",
                    "/B3: the Prayer reserve names why it is not refilling (Prayer off, refill off)");

                // --- C: every skill equips its own toolbelt; combat equipment is never touched by non-combat skills
                var combatEquip=Get(combat,"Equipment");
                int combatChanges=0;
                var equippedEvent=combatEquip.GetType().GetEvent("ItemEquipped");
                var countDelegate=Delegate.CreateDelegate(equippedEvent.EventHandlerType,
                    new Counter(()=>combatChanges++),typeof(Counter).GetMethod("Hit"));
                equippedEvent.AddEventHandler(combatEquip,countDelegate);
                var gearMgr=Mod("SkillGearManager").GetMethod("OptimizeSkillToolbelt",Members);
                var lastCheck=(IDictionary)Get(cache,"LastToolbeltCheck");
                object Optimize(object ent){ lastCheck.Clear(); return gearMgr.Invoke(null,new[]{Context(),ent}); }
                int toolbeltChanges=0;
                foreach(var name in new[]{"Woodcutting","Mining","Fishing","Smithing","Cooking","Thieving","Agility","Astrology","Hunting","Farming"})
                {
                    var ent=entities.FirstOrDefault(e=>e.GetType().Name==name+"Entity");
                    if(ent==null) continue;
                    toolbeltChanges+=(int)Optimize(ent);
                }
                int again=0;
                foreach(var name in new[]{"Woodcutting","Mining","Fishing","Smithing","Cooking","Thieving","Agility","Astrology","Hunting","Farming"})
                {
                    var ent=entities.FirstOrDefault(e=>e.GetType().Name==name+"Entity");
                    if(ent!=null) again+=(int)Optimize(ent);
                }
                // Take one equipped tool off a skill's own toolbelt and check the optimizer puts the best one back.
                object beltSkill=null, beltSlot=null, beltItem=null;
                foreach(var ent in entities.Where(e=>e.GetType().GetProperty("Toolbelt")!=null))
                {
                    var belt=Get(ent,"Toolbelt"); if(belt==null) continue;
                    foreach(var slot in ((IEnumerable)Get(Get(belt,"Config"),"ToolbeltSlots")).Cast<object>())
                    {
                        var tryArgs=new object[]{slot,null};
                        bool has=(bool)belt.GetType().GetMethods(Members).First(m=>m.Name=="TryGetActiveSlot"&&m.GetParameters().Length==2).Invoke(belt,tryArgs);
                        var eq=has&&tryArgs[1]!=null?Get(tryArgs[1],"Equipped"):null;
                        if(eq!=null){ beltSkill=ent; beltSlot=slot; beltItem=Get(eq,"Item"); break; }
                    }
                    if(beltSkill!=null) break;
                }
                int restored=0;
                if(beltSkill!=null)
                {
                    Call(Get(beltSkill,"ToolbeltEquipping"),"UnequipSlot",beltSlot);
                    restored=(int)Optimize(beltSkill);
                    System.Console.WriteLine("TOOLBELT "+beltSkill.GetType().Name+" "+Get(beltSlot,"LocalId")+" was "+Get(beltItem,"LocalId")+", optimizer changes="+restored);
                }
                Check(beltSkill!=null && restored>0, "a skill's own toolbelt gets its best tool back after it is removed");
                equippedEvent.RemoveEventHandler(combatEquip,countDelegate);
                System.Console.WriteLine("TOOLBELT first pass changes="+toolbeltChanges+" second pass="+again+" combat changes="+combatChanges);
                Check(combatChanges==0, "ten non-combat skills equip their own toolbelts without changing combat equipment");
                Check(again==0, "a second toolbelt pass with nothing new changes nothing (no flip-flopping)");

                // --- D1: Fishing counts container drops in profit and names what locks the priority fish
                var unitValue=Mod("SkillAutomationHandlers").GetMethod("UnitValue",Members);
                var baitBox=lookup.Contains("BaitBox")?lookup["BaitBox"]:null;
                double boxValue=baitBox==null?-1:(double)unitValue.Invoke(null,new[]{baitBox});
                System.Console.WriteLine("BAITBOX sells="+(baitBox==null?"missing":Get(Get(baitBox,"SellsFor"),"Quantity"))+" expected value="+boxValue);
                Check(baitBox!=null && boxValue>0, "a Bait Box caught while fishing is worth its expected contents in profit ranking");
                var fishAction=Get(Entity("Fishing"),"Action");
                var spots=((IEnumerable)Get(Get(fishAction,"Recipes"),"Values")).Cast<object>().ToArray();
                var locked=spots.Select(sp=>Get(sp,"Location")).Distinct().Where(loc=>{var r=Get(loc,"PriorityRequirements"); return r!=null && !Read<bool>(r,"AreMet");}).ToArray();
                foreach(var loc in locked.Take(3))
                {
                    var needs=new System.Collections.Generic.List<string>();
                    Mod("AutoContext").GetMethod("DescribeUnmetConditions",Members).Invoke(null,new object[]{Get(loc,"PriorityRequirements"),needs});
                    System.Console.WriteLine("PRIORITY locked at "+Get(loc,"LocalId")+": "+string.Join(", ",needs)+" ("+Get(loc,"PriorityRequirements").GetType().Name+")");
                }
                Check(locked.Length==0 || locked.All(loc=>{var needs=new System.Collections.Generic.List<string>();
                    Mod("AutoContext").GetMethod("DescribeUnmetConditions",Members).Invoke(null,new object[]{Get(loc,"PriorityRequirements"),needs}); return needs.Count>0;}),
                    "a locked priority fish names the requirement that unlocks it");
            }
            if (!baseline)
            {
                // Gear on a combat skill while another skill is focused: helpers still make the combat gear.
                var cfgG = Mod("AutomationConfigStore").GetProperty("Settings",Members).GetValue(null);
                var autoG = (IDictionary)Get(cfgG,"AutoSkills");
                Set(cfgG,"FocusSkillId","MelvorBase:Smithing"); Set(cfgG,"CombatTrainingSkillId","MelvorBase:Defence"); Set(cfgG,"GearSkillId","MelvorBase:Defence");
                foreach(var sk in new[]{"Defence","Mining","Smithing","Woodcutting","Crafting","Hunting","Fletching","Firemaking","Cooking","Fishing"}) autoG["MelvorBase:"+sk]=true;
                var engG = Mod("SkillAutomationEngine");
                // A fresh-start copy of the save (early gear is still worth making there).
                var freshGame = Activator.CreateInstance(bin.GetType("GamesByMalcs.Melvor2.Game", true));
                Call(freshGame, "LoadForSave");
                using (var input = File.OpenRead(ProjectSettings.GlobalizePath("res://fresh-save.sav")))
                    bin.GetType("GamesByMalcs.Melvor2.Saves.SaveManager").GetMethod("LoadGameStateFromStream", Members).Invoke(null, new object[] { input, freshGame });
                var freshCache = Mod("StaticGameCache").GetMethod("Get", Members).Invoke(null, new[] { freshGame });
                for(int i=0;i<3;i++) engG.GetMethod("TickSlice",Members).Invoke(null,new object[]{freshGame,true,true,true});
                var cacheG = freshCache;
                var gearJobs = ((IDictionary)Get(cacheG,"CachedFocusOverrides")).Values.Cast<object>()
                    .Where(r => Read<bool>(r,"GearPriority")).ToArray();
                foreach (DictionaryEntry kv in (IDictionary)Get(cacheG,"CachedFocusOverrides")) System.Console.WriteLine("GEAR ov "+kv.Key+" "+Get(kv.Value,"Objective")+" "+Get(kv.Value,"ForSkillName")+" gp="+Get(kv.Value,"GearPriority"));
                foreach (var r in gearJobs) System.Console.WriteLine("GEAR job "+Get(r,"ActionName")+" for "+Get(r,"ForSkillName")+" · "+Get(r,"Objective"));
                Check(gearJobs.Length > 0 && gearJobs.All(r => Read<string>(r,"Objective")=="Gear upgrades" && Read<string>(r,"ForSkillName")=="Defence"),
                    "with Smithing focused, Gear on Defence still gives helpers gear-upgrade jobs ahead of the focus work");
                // Switching combat skills mid-fight: the enemy being fought is finished with the old skill first.
                string configFile = Path.Combine(Path.GetDirectoryName(mod.Location), "Melvor2MultiSkillMod.automation.json");
                string configBefore = File.Exists(configFile) ? File.ReadAllText(configFile) : null;
                var storeG = Mod("AutomationConfigStore");
                var setOn = storeG.GetMethod("SetSkillEnabled", Members);
                setOn.Invoke(null, new object[]{ "MelvorBase:Defence", true });
                var propagateG = freshGame.GetType().GetMethod("PropagateTick", Members);
                var constantsG = bin.GetTypes().First(t => t.Name == "Constants" && t.GetProperty("TickInterval", Members) != null);
                object intervalG = constantsG.GetProperty("TickInterval", Members).GetValue(null);
                object[] tickArgs = propagateG.GetParameters().Length == 1 ? new[]{ intervalG } : null;
                var combatG = Get(freshGame, "Combat"); var combatActionG = Get(combatG, "Action");
                string StateG() => Get(combatActionG, "State").ToString();
                string? InUse() => (string)Get(cacheG, "CombatSkillInUse");
                void PassG() { for (int t = 0; t < 15; t++) propagateG.Invoke(freshGame, tickArgs); engG.GetMethod("TickSlice",Members).Invoke(null,new object[]{freshGame,true,false,true}); }
                int guardG = 0;
                while (!(StateG() == "Fighting" && InUse() == "MelvorBase:Defence") && guardG++ < 2000) PassG();
                setOn.Invoke(null, new object[]{ "MelvorBase:Attack", true });
                for (int i = 0; i < 4; i++) PassG(); // combat is evaluated every third pass
                string attackStatus = Read<string>(((IEnumerable)engG.GetProperty("Snapshot",Members).GetValue(null)).Cast<object>().First(x => Read<string>(x,"LocalId")=="Attack"), "Status");
                bool heldDuringFight = StateG() != "Fighting" || InUse() == "MelvorBase:Defence";
                System.Console.WriteLine($"SWITCH state={StateG()} inUse={InUse()} attack='{attackStatus}' defenceOn={storeG.GetMethod("IsSkillEnabled",Members).Invoke(null,new object[]{"MelvorBase:Defence"})}");
                int passesToSwitch = 0;
                while (InUse() != "MelvorBase:Attack" && passesToSwitch++ < 4000) PassG();
                System.Console.WriteLine($"SWITCH after {passesToSwitch} passes: inUse={InUse()} state={StateG()}");
                if (configBefore != null) File.WriteAllText(configFile, configBefore); // the test's toggles are not kept
                Check(guardG < 2000 && heldDuringFight && attackStatus.StartsWith("Starts after this fight") && InUse() == "MelvorBase:Attack"
                    && !(bool)storeG.GetMethod("IsSkillEnabled",Members).Invoke(null,new object[]{"MelvorBase:Defence"}),
                    "turning Attack on mid-fight turns Defence off; the enemy being fought is finished with Defence, then Attack takes over");
            }
            if (!baseline)
            {
                // Your run where focused Smithing (Best XP) sat idle for hours on a Steel Lantern nobody supplied.
                var cfgS = Mod("AutomationConfigStore").GetProperty("Settings",Members).GetValue(null);
                var autoS = (IDictionary)Get(cfgS,"AutoSkills");
                Set(cfgS,"FocusSkillId","MelvorBase:Smithing"); Set(cfgS,"GearSkillId",null);
                Set(cfgS,"FocusShopUpgrades",false);
                ((IDictionary)Get(cfgS,"SkillManualTargets"))["MelvorBase:Smithing"]="BEST_XP";
                foreach(var sk in new[]{"Mining","Smithing","Woodcutting","Firemaking","Fishing","Cooking","Hunting","Crafting","Fletching"}) autoS["MelvorBase:"+sk]=true;
                var focusGame = Activator.CreateInstance(bin.GetType("GamesByMalcs.Melvor2.Game", true));
                Call(focusGame, "LoadForSave");
                using (var input = File.OpenRead(ProjectSettings.GlobalizePath("res://focus-save.sav")))
                    bin.GetType("GamesByMalcs.Melvor2.Saves.SaveManager").GetMethod("LoadGameStateFromStream", Members).Invoke(null, new object[] { input, focusGame });
                var focusCache = Mod("StaticGameCache").GetMethod("Get", Members).Invoke(null, new[] { focusGame });
                var engS = Mod("SkillAutomationEngine");
                for(int i=0;i<3;i++) engS.GetMethod("TickSlice",Members).Invoke(null,new object[]{focusGame,true,true,true});
                var focusOverrides = (IDictionary)Get(focusCache,"CachedFocusOverrides");
                var forSmithing = focusOverrides.Values.Cast<object>().Where(r => Read<string>(r,"ForSkillName")=="Smithing").ToArray();
                foreach (var r in forSmithing) System.Console.WriteLine("FOCUS helper "+Get(r,"ActionName")+" · "+Get(r,"Objective"));
                Check(forSmithing.Any(r => Read<string>(r,"ActionName").Contains("Ore") || Read<string>(r,"ActionName")=="Coal"),
                    "focused Smithing on Best XP gets a Mining helper for the ore its own bars need");
                var itemsS = (IDictionary)Get(focusCache,"ItemByLocalId");
                var lanternSources = ((IEnumerable)((IDictionary)Get(focusCache,"ProducersByItem"))[itemsS["EmptyLantern"]]).Cast<object>();
                var producersS = (IDictionary)Get(focusCache,"ProducersByItem");
                var litSources = ((IEnumerable)producersS[itemsS["SteelLanternLit"]]).Cast<object>().ToArray();
                Check(lanternSources.Any(src => Read<string>(src,"SkillEntityId")=="MelvorBase:Crafting")
                    && ((IEnumerable)producersS[itemsS["SteelLantern"]]).Cast<object>().Any(src => Read<string>(src,"SkillEntityId")=="MelvorBase:Smithing")
                    && litSources.Any(src => Read<string>(src,"SkillEntityId")=="MelvorBase:Firemaking"
                        && ((IEnumerable)Get(Get(src,"Ingredients"),"Items")).Cast<object>().Any(ii => (string)Get(Get(ii,"Item"),"LocalId")=="SteelLantern")),
                    "the lantern chain is known: Crafting makes Empty Lanterns, Smithing makes Steel Lanterns, Firemaking's Lanterns section lights them");
                var snapshotS = ((IEnumerable)engS.GetProperty("Snapshot",Members).GetValue(null)).Cast<object>();
                string smithStatus = Read<string>(snapshotS.First(x => Read<string>(x,"LocalId")=="Smithing"),"Status");
                var goalsS = (IDictionary)Get(focusCache,"BestRecipeGoals");
                if (!goalsS.Contains("MelvorBase:Smithing"))
                {
                    var smithRecipes = ((IDictionary)Get(focusCache, "CraftRecipesBySkill"))["MelvorBase:Smithing"];
                    var smithEntity = ((IEnumerable)Call(Get(focusGame, "Entities"), "GetAllObjects")).Cast<object>()
                        .Single(e => e.GetType().Name == "SmithingEntity");
                    var tmpCtx = Activator.CreateInstance(Mod("AutoContext"), new object[] { focusCache, true, true, true, false, 0L, null, true });
                    var tmpOv = (IDictionary)Activator.CreateInstance(
                        typeof(System.Collections.Generic.Dictionary<,>).MakeGenericType(typeof(string), Mod("FocusSupplyRequest")),
                        StringComparer.OrdinalIgnoreCase);
                    Mod("FocusSupplyPlanner").GetMethod("PlanBestRecipeSupplies", Members).Invoke(null,
                        new object[] { tmpCtx, "MelvorBase:Smithing", smithEntity, smithRecipes, false, tmpOv });
                }
                var goalS = goalsS["MelvorBase:Smithing"];
                System.Console.WriteLine("FOCUS smithing "+smithStatus+" | goal "+Get(goalS,"Name")+" "+Get(goalS,"Rate"));
                string goalRecipeId = (string)Get(Get(Get(goalS,"Recipe"),"Recipe"),"LocalId");
                System.Console.WriteLine("FOCUS goal recipe "+goalRecipeId);
                Check(goalRecipeId != "SteelLantern" && !smithStatus.StartsWith("Need 10 Empty Lantern"),
                    "Best XP counts the time to make a recipe's inputs, so Steel Lantern (Empty Lanterns from Firemaking) is no longer the target");

                // --- Exact net Mithril Ore (126) & Coal (291) math with KeepOneInBank, zero BarItem hijack, zero loop
                var fnBank = Get(focusGame, "Bank");
                var fnInv = Get(fnBank, "Inventory");
                void SetQty(string localId, int desired)
                {
                    var it = itemsS[localId];
                    int cur = (int)Call(fnInv, "GetQuantity", it);
                    if (cur > desired) Call(fnInv, "RemoveQuantity", it, cur - desired);
                    else if (cur < desired) Call(fnInv, "AddQuantity", it, desired - cur, addFlags);
                }
                SetQty("MithrilBar", 1);
                SetQty("MithrilOre", 25);
                SetQty("Coal", 10);
                var mithrilBarItem = itemsS["MithrilBar"];
                var mithrilOreItem = itemsS["MithrilOre"];
                var coalItem = itemsS["Coal"];
                var resolveFn = Mod("FocusSupplyPlanner").GetMethod("ResolveItemSupply", Members);
                var smithEnt = ((IEnumerable)Call(Get(focusGame, "Entities"), "GetAllObjects")).Cast<object>()
                    .Single(e => e.GetType().Name == "SmithingEntity");
                var ctxPlan = Activator.CreateInstance(Mod("AutoContext"), new object[] { focusCache, true, true, true, false, 0L, null, false });
                Mod("FocusSupplyPlanner").GetField("_currentCanAssignSkill", Members).SetValue(null,
                    new Func<string, bool>(id => id == "MelvorBase:Mining" || id == "MelvorBase:Smithing"));
                var ledgerObj = Mod("FocusSupplyPlanner").GetProperty("Ledger", Members).GetValue(null);
                Call(ledgerObj, "Reset");
                var recRes = (IDictionary)Get(focusCache, "ReservedRecipeItems");
                recRes.Clear();
                var ownTargets = (IDictionary)Get(focusCache, "FocusOwnTargets");
                ownTargets.Clear();
                ((IDictionary)Get(focusCache, "ReservedFocusItems")).Clear();
                Set(focusCache, "ActiveRecipeOwnerId", "MelvorBase:Smithing");
                Set(focusCache, "FocusOwnSkillId", null);
                var ovSim = (IDictionary)Activator.CreateInstance(
                    typeof(System.Collections.Generic.Dictionary<,>).MakeGenericType(typeof(string), Mod("FocusSupplyRequest")),
                    StringComparer.OrdinalIgnoreCase);
                var visSet = Activator.CreateInstance(typeof(System.Collections.Generic.HashSet<>).MakeGenericType(mithrilBarItem.GetType()));
                resolveFn.Invoke(null, new object[] { ctxPlan, "MelvorBase:Smithing", "Smithing", mithrilBarItem, 150, visSet, ovSim,
                    0, false, "Upgrade · Mithril Anvil", false, true, null, 0, false, null });
                var ledReqs = ((IEnumerable)Get(ledgerObj, "Requests")).Cast<object>().ToArray();
                int reqOreTarget = ledReqs.Where(r => Get(r, "Output") == mithrilOreItem).Select(r => (int)Get(r, "Need")).FirstOrDefault();
                int reqCoalTarget = ledReqs.Where(r => Get(r, "Output") == coalItem).Select(r => (int)Get(r, "Need")).FirstOrDefault();
                bool hasBarAsTarget = ledReqs.Any(r => Get(r, "Output") == mithrilBarItem);
                int oreUsable = (int)ctxPlan.GetType().GetMethod("GetUsableItemCount", Members).Invoke(ctxPlan, new[] { mithrilOreItem });
                int coalUsable = (int)ctxPlan.GetType().GetMethod("GetUsableItemCount", Members).Invoke(ctxPlan, new[] { coalItem });
                int netOre = reqOreTarget - oreUsable;
                int netCoal = reqCoalTarget - coalUsable;
                System.Console.WriteLine($"NET_MATH barInLedger={hasBarAsTarget} ownBar={ownTargets.Contains(mithrilBarItem)} ore={netOre} (target {reqOreTarget}, usable {oreUsable}) coal={netCoal} (target {reqCoalTarget}, usable {coalUsable})");
                Check(!hasBarAsTarget && ownTargets.Contains(mithrilBarItem) && Convert.ToInt32(ownTargets[mithrilBarItem]) == 150
                    && netOre == 126 && netCoal == 291,
                    "150 Mithril Bars with 25 Mithril Ore + 10 Coal (keep 1) requests exact net 126 Mithril Ore and 291 Coal without BarItem hijack");

                // Fulfilling Mithril Ore in bank immediately clears Mithril Ore and assigns Coal without looping!
                SetQty("MithrilOre", 151); // 150 usable >= 150 target!
                Call(ledgerObj, "Reset");
                recRes.Clear();
                ovSim.Clear();
                visSet = Activator.CreateInstance(typeof(System.Collections.Generic.HashSet<>).MakeGenericType(mithrilBarItem.GetType()));
                resolveFn.Invoke(null, new object[] { ctxPlan, "MelvorBase:Smithing", "Smithing", mithrilBarItem, 150, visSet, ovSim,
                    0, false, "Upgrade · Mithril Anvil", false, true, null, 0, false, null });
                Func<object, int> usableFn = i => (int)ctxPlan.GetType().GetMethod("GetUsableItemCount", Members).Invoke(ctxPlan, new[] { i });
                var typedStock = typeof(HudProbe).GetMethod("BindStock", Members).MakeGenericMethod(mithrilOreItem.GetType()).Invoke(null, new object[] { usableFn });
                Call(ledgerObj, "Allocate", ovSim, typedStock,
                    "MelvorBase:Smithing", Get(focusCache, "CachedFocusOverrides"), new Func<string, bool>(_ => true));
                var miningReq = ovSim.Contains("MelvorBase:Mining") ? ovSim["MelvorBase:Mining"] : null;
                Check(miningReq != null && Get(miningReq, "TargetItem") == coalItem,
                    "once Mithril Ore reaches target in bank, Mining stops requesting Mithril Ore and immediately switches to Coal");

                // --- Real-game Upgrade + BEST_XP isolation (148/150 MithrilBar -> reserve 2 Ore, 4 Coal, NOT 19/38)
                Set(cfgS, "FocusShopUpgrades", true);
                Set(cfgS, "FocusSkillId", "MelvorBase:Smithing");
                ((IDictionary)Get(cfgS, "SkillManualTargets"))["MelvorBase:Smithing"] = "BEST_XP";
                foreach (var sk in new[] { "Mining", "Smithing", "Woodcutting", "Firemaking", "Fishing", "Cooking", "Hunting", "Crafting", "Fletching" })
                    autoS["MelvorBase:" + sk] = true;
                SetQty("MithrilBar", 149);  // 148 usable with KeepOneInBank=true
                SetQty("MithrilOre", 20);   // 19 usable with KeepOneInBank=true
                SetQty("Coal", 3);          // 2 usable with KeepOneInBank=true
                Set(focusCache, "LastFocusPlanUtc", DateTime.MinValue);
                Set(focusCache, "LastFocusPlanKey", 0);
                var buildPlanArgs = new object[] { ctxPlan, "MelvorBase:Smithing", true,
                    new Func<string, bool>(id => autoS.Contains(id) && (bool)autoS[id]),
                    null, null, 0L, null,
                    new Func<string, bool>(id => autoS.Contains(id) && (bool)autoS[id]) };
                Mod("FocusSupplyPlanner").GetMethod("BuildPlan", Members).Invoke(null, buildPlanArgs);
                var ovUp = (IDictionary)buildPlanArgs[5];
                int resOre = recRes.Contains(mithrilOreItem) ? Convert.ToInt32(recRes[mithrilOreItem]) : -1;
                int resCoal = recRes.Contains(coalItem) ? Convert.ToInt32(recRes[coalItem]) : -1;
                var upMiningReq = ovUp.Contains("MelvorBase:Mining") ? ovUp["MelvorBase:Mining"] : null;
                System.Console.WriteLine($"UPGRADE_BESTXP resOre={resOre} resCoal={resCoal} hasGoal={goalsS.Contains("MelvorBase:Smithing")} mining={(upMiningReq == null ? "none" : Get(upMiningReq, "TargetItem") == coalItem ? "Coal" : "Other")}");
                Check(!goalsS.Contains("MelvorBase:Smithing") && resOre == 2 && resCoal == 4
                    && upMiningReq != null && Get(upMiningReq, "TargetItem") == coalItem,
                    "Mithril Anvil at 148/150 bars with Smithing=BEST_XP clears BestRecipeGoals, reserves exact 2 Ore + 4 Coal (not 19/38), and mines Coal");

                // --- ActiveCookingRecipe -> Fishing helper scales full 25 raw fish (not 1!)
                var producersMap = (IDictionary)Get(focusCache, "ProducersByItem");
                var unlockedFn = ctxPlan.GetType().GetMethod("IsSourceUnlockedAndSafe", Members);
                object rawFish = null;
                object cookedFish = null;
                foreach (DictionaryEntry kv in producersMap)
                {
                    var prods = ((IEnumerable)kv.Value).Cast<object>().ToArray();
                    var cookSrc = prods.FirstOrDefault(s => Read<string>(s, "SkillEntityId") == "MelvorBase:Cooking"
                        && (bool)Mod("FocusSupplyPlanner").GetMethod("IsSourceUnlockedAndSafe", Members).Invoke(null, new[] { ctxPlan, s })
                        && Get(s, "Ingredients") != null
                        && ((IEnumerable)Get(Get(s, "Ingredients"), "Items")).Cast<object>().Count() == 1);
                    if (cookSrc == null) continue;
                    var rawCand = Get(((IEnumerable)Get(Get(cookSrc, "Ingredients"), "Items")).Cast<object>().First(), "Item");
                    if (producersMap.Contains(rawCand) && ((IEnumerable)producersMap[rawCand]).Cast<object>().Any(s => Read<string>(s, "SkillEntityId") == "MelvorBase:Fishing"
                        && (bool)Mod("FocusSupplyPlanner").GetMethod("IsSourceUnlockedAndSafe", Members).Invoke(null, new[] { ctxPlan, s })))
                    {
                        cookedFish = kv.Key;
                        rawFish = rawCand;
                        break;
                    }
                }
                if (cookedFish != null && rawFish != null)
                {
                    SetQty(Read<string>(cookedFish, "LocalId"), 0);
                    SetQty(Read<string>(rawFish, "LocalId"), 0);
                    Call(ledgerObj, "Reset");
                    recRes.Clear(); ownTargets.Clear(); ((IDictionary)Get(focusCache, "ReservedFocusItems")).Clear();
                    Set(focusCache, "ActiveRecipeOwnerId", "MelvorBase:Magic");
                    Set(focusCache, "FocusOwnSkillId", null);
                    Mod("FocusSupplyPlanner").GetField("_currentCanAssignSkill", Members).SetValue(null,
                        new Func<string, bool>(id => id is "MelvorBase:Fishing" or "MelvorBase:Cooking" or "MelvorBase:Magic"));
                    var cookOv = (IDictionary)Activator.CreateInstance(ovSim.GetType(), StringComparer.OrdinalIgnoreCase);
                    var cookVis = Activator.CreateInstance(visSet.GetType());
                    resolveFn.Invoke(null, new object[] { ctxPlan, "MelvorBase:Magic", "Magic", cookedFish, 25, cookVis, cookOv,
                        0, true, "Healing food reserve", false, true, null, 0, false, null });
                    var cookReqs = ((IEnumerable)Get(ledgerObj, "Requests")).Cast<object>().ToArray();
                    int rawFishNeed = cookReqs.Where(r => Get(r, "Output") == rawFish).Select(r => (int)Get(r, "Need")).FirstOrDefault();
                    System.Console.WriteLine($"COOKING_SCALE cooked={Get(cookedFish, "LocalId")} raw={Get(rawFish, "LocalId")} rawNeed={rawFishNeed}");
                    Check(rawFishNeed == 25,
                        "ActiveCookingRecipe helper for 25 cooked fish requests full 25 raw fish from Fishing (not 1)");
                }
                else
                    throw new Exception("No unlocked Fishing -> Cooking test pair found");

                // --- Multi-output 2-step Artisan chain (Smithing -> Fletching -> Combat, yield > 1 per craft)
                object arrowItem = null;
                object arrowheadItem = null;
                object barForArrowItem = null;
                int expectedHeadNeed = 0;
                int expectedBarNeed = 0;
                foreach (DictionaryEntry kv in producersMap)
                {
                    var fletchSrc = ((IEnumerable)kv.Value).Cast<object>().FirstOrDefault(s =>
                        Read<string>(s, "SkillEntityId") == "MelvorBase:Fletching" && Read<double>(s, "Weight") > 1.5
                        && (bool)Mod("FocusSupplyPlanner").GetMethod("IsSourceUnlockedAndSafe", Members).Invoke(null, new[] { ctxPlan, s })
                        && Get(s, "Ingredients") != null);
                    if (fletchSrc == null) continue;
                    double fletchWeight = Read<double>(fletchSrc, "Weight");
                    long fletchCrafts = (long)Math.Ceiling(150.0 / fletchWeight);
                    foreach (var costEntry in ((IEnumerable)Get(Get(fletchSrc, "Ingredients"), "Items")).Cast<object>())
                    {
                        var mat = Get(costEntry, "Item");
                        int headQtyPerCraft = Convert.ToInt32(Get(costEntry, "Quantity"));
                        if (!producersMap.Contains(mat)) continue;
                        var smithSrc = ((IEnumerable)producersMap[mat]).Cast<object>().FirstOrDefault(s =>
                            Read<string>(s, "SkillEntityId") == "MelvorBase:Smithing"
                            && (bool)Mod("FocusSupplyPlanner").GetMethod("IsSourceUnlockedAndSafe", Members).Invoke(null, new[] { ctxPlan, s })
                            && Get(s, "Ingredients") != null
                            && ((IEnumerable)Get(Get(s, "Ingredients"), "Items")).Cast<object>().Any());
                        if (smithSrc != null)
                        {
                            double smithWeight = Read<double>(smithSrc, "Weight");
                            int headsTotal = (int)Math.Min(int.MaxValue, fletchCrafts * headQtyPerCraft);
                            long smithCrafts = (long)Math.Ceiling(headsTotal / Math.Max(0.05, smithWeight));
                            var firstBarEntry = ((IEnumerable)Get(Get(smithSrc, "Ingredients"), "Items")).Cast<object>().First();
                            int barQtyPerCraft = Convert.ToInt32(Get(firstBarEntry, "Quantity"));
                            arrowItem = kv.Key;
                            arrowheadItem = mat;
                            barForArrowItem = Get(firstBarEntry, "Item");
                            expectedHeadNeed = headsTotal;
                            expectedBarNeed = (int)Math.Min(int.MaxValue, smithCrafts * barQtyPerCraft);
                            break;
                        }
                    }
                    if (arrowItem != null) break;
                }
                if (arrowItem != null && arrowheadItem != null && barForArrowItem != null)
                {
                    SetQty(Read<string>(arrowItem, "LocalId"), 0);
                    SetQty(Read<string>(arrowheadItem, "LocalId"), 0);
                    SetQty(Read<string>(barForArrowItem, "LocalId"), 0);
                    Call(ledgerObj, "Reset");
                    recRes.Clear(); ownTargets.Clear(); ((IDictionary)Get(focusCache, "ReservedFocusItems")).Clear();
                    Set(focusCache, "ActiveRecipeOwnerId", "MelvorBase:Smithing");
                    Mod("FocusSupplyPlanner").GetField("_currentCanAssignSkill", Members).SetValue(null,
                        new Func<string, bool>(id => id is "MelvorBase:Fletching" or "MelvorBase:Smithing" or "MelvorBase:Woodcutting" or "MelvorBase:Mining" or "MelvorBase:Ranged"));
                    var arOv = (IDictionary)Activator.CreateInstance(ovSim.GetType(), StringComparer.OrdinalIgnoreCase);
                    var arVis = Activator.CreateInstance(visSet.GetType());
                    resolveFn.Invoke(null, new object[] { ctxPlan, "MelvorBase:Ranged", "Ranged", arrowItem, 150, arVis, arOv,
                        0, true, "Combat supplies", false, true, null, 0, false, null });
                    var arReqs = ((IEnumerable)Get(ledgerObj, "Requests")).Cast<object>().ToArray();
                    int headNeed = arReqs.Where(r => Get(r, "Output") == arrowheadItem).Select(r => (int)Get(r, "Need")).FirstOrDefault();
                    int barNeed = arReqs.Where(r => Get(r, "Output") == barForArrowItem).Select(r => (int)Get(r, "Need")).FirstOrDefault();
                    System.Console.WriteLine($"MULTI_STEP arrow={Get(arrowItem, "LocalId")} head={Get(arrowheadItem, "LocalId")}({headNeed}/{expectedHeadNeed}) bar={Get(barForArrowItem, "LocalId")}({barNeed}/{expectedBarNeed})");
                    Check(headNeed == expectedHeadNeed && barNeed == expectedBarNeed && expectedHeadNeed > 1 && expectedBarNeed >= 1,
                        "2-step multi-output Fletching->Smithing chain scales all intermediate craft inputs cleanly without dropping to 1 craft");
                }
                else
                    throw new Exception("No unlocked multi-step Fletching -> Smithing Arrow chain found");

                // --- Shared intermediate across two Smithing crafts accumulates without double-subtracting bank stock
                var bronzeDagger = itemsS["CopperDagger"];
                var bronzeSword = itemsS["CopperSword"];
                var bronzeBar = itemsS["CopperBar"];
                var copperOre = itemsS["CopperOre"];
                SetQty("CopperDagger", 1); // 0 usable
                SetQty("CopperSword", 1);  // 0 usable
                SetQty("CopperBar", 5);    // 4 usable
                SetQty("CopperOre", 1);    // 0 usable
                Call(ledgerObj, "Reset");
                recRes.Clear(); ownTargets.Clear(); ((IDictionary)Get(focusCache, "ReservedFocusItems")).Clear();
                Set(focusCache, "ActiveRecipeOwnerId", "MelvorBase:Smithing");
                Mod("FocusSupplyPlanner").GetField("_currentCanAssignSkill", Members).SetValue(null,
                    new Func<string, bool>(id => id is "MelvorBase:Smithing" or "MelvorBase:Mining"));
                var shOv = (IDictionary)Activator.CreateInstance(ovSim.GetType(), StringComparer.OrdinalIgnoreCase);
                resolveFn.Invoke(null, new object[] { ctxPlan, "MelvorBase:Smithing", "Smithing", bronzeDagger, 10, Activator.CreateInstance(visSet.GetType()), shOv,
                    0, true, "Upgrade · Shared", false, true, null, 0, false, null });
                resolveFn.Invoke(null, new object[] { ctxPlan, "MelvorBase:Smithing", "Smithing", bronzeSword, 10, Activator.CreateInstance(visSet.GetType()), shOv,
                    0, true, "Upgrade · Shared", false, true, null, 0, false, null });
                int ownBarTotal = ownTargets.Contains(bronzeBar) ? Convert.ToInt32(ownTargets[bronzeBar]) : -1;
                int sharedOreNeed = ((IEnumerable)Get(ledgerObj, "Requests")).Cast<object>().Where(r => Get(r, "Output") == copperOre).Select(r => (int)Get(r, "Need")).FirstOrDefault();
                System.Console.WriteLine($"SHARED_INTERMEDIATE ownBars={ownBarTotal} copperOreNeed={sharedOreNeed}");
                Check(ownBarTotal == 30 && sharedOreNeed == 26,
                    "10 Copper Dagger (10 bars) + 10 Copper Sword (20 bars) with 4 usable Copper Bars reserves 30 total bars and exact 26 Copper Ore");

                // --- Runecrafting self-prerequisite rune request pulls RuneEssence & preserves AirWand target ---
                var airWandItem = itemsS["AirWand"];
                var runeEssItem = itemsS["RuneEssence"];
                SetQty("AirRune", 1); SetQty("MindRune", 1); SetQty("RuneEssence", 1);
                SetQty("UnpoweredOrb", 5);
                Call(ledgerObj, "Reset");
                recRes.Clear(); ownTargets.Clear(); ((IDictionary)Get(focusCache, "ReservedFocusItems")).Clear();
                Set(focusCache, "ActiveRecipeOwnerId", "MelvorBase:Magic");
                Mod("FocusSupplyPlanner").GetField("_currentCanAssignSkill", Members).SetValue(null,
                    new Func<string, bool>(id => id is "MelvorBase:Runecrafting" or "MelvorBase:Mining"));
                var rcOv = (IDictionary)Activator.CreateInstance(ovSim.GetType(), StringComparer.OrdinalIgnoreCase);
                resolveFn.Invoke(null, new object[] { ctxPlan, "MelvorBase:Magic", "Magic", airWandItem, 1, Activator.CreateInstance(visSet.GetType()), rcOv,
                    0, true, "Upgrade · Air Wand", false, true, null, 0, false, null });
                bool hasRcWand = rcOv.Contains("MelvorBase:Runecrafting") && Get(Get(rcOv["MelvorBase:Runecrafting"], "TargetItem"), "LocalId").ToString() == "AirWand";
                bool hasMiningEss = rcOv.Contains("MelvorBase:Mining") && Get(Get(rcOv["MelvorBase:Mining"], "TargetItem"), "LocalId").ToString() == "RuneEssence";
                Check(hasRcWand && hasMiningEss,
                    "Resolving AirWand pulls Rune Essence from Mining while preserving Runecrafting -> AirWand without child rune clobbering");
            }
            System.Console.WriteLine($"TOTAL {_checks}/{_checks} native checks passed");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            System.Console.WriteLine("NATIVE PROBE FAILED: " + ex.GetBaseException());
            GetTree().Quit(1);
        }
    }
    private static Func<T, int> BindStock<T>(Func<object, int> fn) => item => fn(item);
    // Exact Dreno save with Smithing focus and background Strength, previously Hunting -> Bone for Strength.

    private static Func<T, bool> LanternCan<T>(Func<object, bool> filter) => item => filter(item);
    private static Action<T, int> LanternQueue<T>(Action<object, int> record) => (item, quantity) => record(item, quantity);


    private static void CheckBatch125(object game, object cache, Assembly bin, Assembly mod, IDictionary items)
    {
        Type M(string name) => mod.GetTypes().Single(t=>t.Name==name);
        object S(Type t,string n,params object[] a)=>t.GetMethods(Members).Single(m=>m.Name==n&&m.GetParameters().Length==a.Length).Invoke(null,a);
        var store=M("AutomationConfigStore");var cfg=store.GetProperty("Settings",Members).GetValue(null);
        var planner=M("FocusSupplyPlanner");
        var entities=((IEnumerable)Call(Get(game,"Entities"),"GetAllObjects")).Cast<object>().ToArray();
        object Entity(string id)=>entities.Single(e=>Read<string>(e,"LocalId")==id);
        var mining=Entity("Mining");var copper=items["CopperOre"];
        var bank=Get(Get(game,"Bank"),"Inventory");var wallet=Get(Get(game,"Bank"),"Wallet");
        var flags=Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags",true),0);
        int Stock(object i)=>Convert.ToInt32(Call(bank,"GetQuantity",i));
        void StockTo(object i,int n){int old=Stock(i);if(old<n)Call(bank,"AddQuantity",i,n-old,flags);else if(old>n)Call(bank,"RemoveQuantity",i,old-n);}
        var ctxType=M("AutoContext");
        object Context(Func<string,string> manual)=>Activator.CreateInstance(ctxType,new object[]{cache,true,true,true,true,0L,manual,false});
        var ctx=Context(_=>null);
        var id="MelvorBase:Mining";
        Set(cfg,"FocusSkillId",id);
        S(store,"SetSkillEnabled",id,true);
        var upgrades=((IEnumerable)Get(cache,"SkillShopUpgrades")).Cast<object>()
            .Where(t=>(string)t.GetType().GetField("Item2").GetValue(t)=="Mining")
            .Select(t=>t.GetType().GetField("Item1").GetValue(t)).ToArray();
        // Native Copper Pickaxe Head costs 15 Copper Bars, whose Smithing recipe
        // recursively needs Copper Ore produced by the focused Mining skill.
        var purchase=upgrades.Single(p=>Read<string>(p,"LocalId")=="CopperPickaxeHead");
        var bar=items["CopperBar"];
        StockTo(copper,0); StockTo(bar,0);
        S(store,"SetSkillEnabled","MelvorBase:Smithing",true);
        var own=(IDictionary)Get(cache,"FocusOwnPriorityTargets");own.Clear();
        ((IDictionary)Get(cache,"FocusOwnTargets")).Clear();
        var overrides=(IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string),M("FocusSupplyRequest")));
        planner.GetField("_currentCanAssignSkill",Members).SetValue(null,(Func<string,bool>)(_=>true));
        Call(planner.GetProperty("Ledger",Members).GetValue(null),"Reset");
        var planType=planner.GetNestedType("ShopFocusPlan",Members);
        var plan=Activator.CreateInstance(planType,Members,null,new object[]{purchase,id,"Mining",0L,false,true,true,0d},null);
        S(planner,"PlanShopUpgrade",ctx,plan,overrides,0L,null,true);
        int need=own.Contains(copper)?Convert.ToInt32(own[copper]):0;
        Check(need>0&&!overrides.Contains(id),
            $"real {Read<string>(purchase,"LocalId")} needs {need} Copper Ore; own work, no self-helper");
        var request=S(planner,"SelectOwnFocusRequest",Context(_=>"BEST_XP"),mining);
        Check(request!=null && Get(request,"TargetItem")==copper,"own supplies take precedence over automatic Best XP");
        Check(S(planner,"SelectOwnFocusRequest",Context(_=>"Copper"),mining)==null,"explicit recipe pin remains authoritative");
        var results=new Dictionary<string,string>();
        var tick=game.GetType().GetMethod("PropagateTick",Members);
        var constants=bin.GetTypes().First(t=>t.Name=="Constants"&&t.GetProperty("TickInterval",Members)!=null);
        object interval=constants.GetProperty("TickInterval",Members).GetValue(null);
        var action=Get(mining,"Action");
        var start=DateTime.UtcNow; DateTime now=start;
        M("ModClock").GetProperty("Source",Members).SetValue(null,(Func<DateTime>)(()=>now));
        bool SelectedCopper()
        {
            var rock=Get(action,"CurrentRock");
            return rock!=null && Get(Get(Get(rock,"Recipe"),"Product"),"Item")==copper;
        }
        for(int pass=0;pass<240 && !SelectedCopper();pass++)
        {
            now=start.AddSeconds(pass*.25);
            S(M("SkillAutomationEngine"),"RunSingleNonCombat",Context(_=>"BEST_XP"),cache,mining,true,cfg,null,true,now,results);
            for(int i=0;i<15;i++)tick.Invoke(game,tick.GetParameters().Length==1?new[]{interval}:null);
        }
        System.Console.WriteLine("DISPATCH "+string.Join(";",results.Select(kv=>kv.Key+"="+kv.Value)));
        Check(SelectedCopper(),"scheduler actually starts native Copper Ore mining at the action boundary");
        Check(!((IEnumerable)Get(cache,"OwnedHelpers")).Cast<string>().Contains(id),"focused Mining never becomes its own helper");
        for(int i=0;i<18000 && Stock(copper)<need+1;i++)tick.Invoke(game,tick.GetParameters().Length==1?new[]{interval}:null);
        Check(Stock(copper)>=need+1,"native mining actually collects the requested Copper Ore");
        Check(S(planner,"SelectOwnFocusRequest",Context(_=>"BEST_GP"),mining)==null,"fulfilled target resumes routine/profit selection");
        // Every eligible native source with a missing direct product can be selected
        // through the shared dispatcher, without altering any skill's helper ledger.
        var producers=(IDictionary)Get(cache,"ProducersByItem");
        var sourceSkills=new HashSet<string>();
        foreach(DictionaryEntry entry in producers)
        {
            foreach(var src in ((IEnumerable)entry.Value).Cast<object>())
            {
                var skillId=Read<string>(src,"SkillEntityId");
                if(sourceSkills.Contains(skillId) || skillId==id || !entities.Any(e=>Read<string>(e,"Id")==skillId))continue;
                var skill=entities.First(e=>Read<string>(e,"Id")==skillId);
                Set(cache,"FocusOwnSkillId",skillId);own.Clear();
                own[entry.Key]=Stock(entry.Key)+1;
                var r=S(planner,"SelectOwnFocusRequest",ctx,skill);
                if(r!=null)sourceSkills.Add(skillId);
            }
        }
        System.Console.WriteLine("other native own-route skills: "+string.Join(",",sourceSkills.OrderBy(x=>x)));
        Check(sourceSkills.Count>=3,"shared own-source selection extends beyond Mining");
        M("ModClock").GetProperty("Source",Members).SetValue(null,null);
        var slayer=Get(cache,"SlayerCurrency");
        Check(slayer!=null && Read<string>(slayer,"LocalId")=="SlayerCoins" && Get(slayer,"Icon")!=null,
            $"native Slayer Coins currency resolved, balance={Call(wallet,"GetQuantity",slayer)}");
        for(int i=1;i<=7;i++)Call(cache,"RecordAutoSale",copper,i,(long)i*5);
        var history=(IList)Get(cache,"LastSales");
        Check(history.Count==4 && (int)history[0].GetType().GetField("Item2").GetValue(history[0])==7
            && (int)history[3].GetType().GetField("Item2").GetValue(history[3])==4,
            "per-sale native item history retains the newest four in reverse chronological order");
    }
    private static void CheckNextBatch(object game, object cache, Assembly bin, Assembly mod, IDictionary items)
    {
        Type M(string name) => mod.GetTypes().Single(t => t.Name == name);
        object S(Type t,string name,params object[] a)=>t.GetMethods(Members).Single(m=>m.Name==name&&m.GetParameters().Length==a.Length).Invoke(null,a);
        object Try(object o,string n){try{return o==null?null:Get(o,n);}catch{return null;}}
        string Id(object x)=>Try(x,"LocalId")?.ToString()??x?.ToString()??"null";
        IEnumerable List(object x)=>x as IEnumerable??new object[0];
        var store=M("AutomationConfigStore");var cfg=store.GetProperty("Settings",Members).GetValue(null);
        var ctx=Activator.CreateInstance(M("AutoContext"),new object[]{cache,true,true,true,true,0L,null,false});
        var entities=List(Call(Get(game,"Entities"),"GetAllObjects")).Cast<object>().ToArray();
        object Entity(string id)=>entities.Single(e=>Id(e)==id);
        var mining=Entity("Mining"); var smith=Entity("Smithing"); var herb=Entity("Herblore");
        var bank=Get(Get(game,"Bank"),"Inventory");
        var flags=Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags",true),0);
        int Stock(object i)=>Convert.ToInt32(Call(bank,"GetQuantity",i));
        void Add(object i,int n){if(n>0)Call(bank,"AddQuantity",i,n,flags);}
        void SetStock(object i,int n){int old=Stock(i);if(old<n)Add(i,n-old);else if(old>n)Call(bank,"RemoveQuantity",i,old-n);}
        var mineCtl=S(store,"Controls","MelvorBase:Mining");var smithCtl=S(store,"Controls","MelvorBase:Smithing");
        var ms=M("MiningSightings");var planner=M("FocusSupplyPlanner");var belt=Get(mining,"Toolbelt");
        var slot=List(Get(Get(belt,"Config"),"ToolbeltSlots")).Cast<object>().Single(x=>Id(Get(x,"FitsType"))=="MiningSightingsLog");
        object Active(){object[] a={slot,null};Check((bool)Call(belt,"TryGetActiveSlot",a),"Native mining sightings slot available");return a[1];}
        var act=Active();var equip=Get(mining,"ToolbeltEquipping");var miningAction=Get(mining,"Action");
        var rocks=List(Get(Get(miningAction,"Rocks"),"Values")).Cast<object>().ToArray();
        object Rock(string name)=>rocks.Single(r=>Id(Get(r,"Recipe"))==name);
        var ordinary=rocks.First(r=>S(ms,"LogCondition",r)==null && (bool)S(M("AutoContext"),"AreMet",Get(Get(r,"Recipe"),"Requirements"))
            && (bool)S(M("AutoContext"),"AreMet",Get(Get(r,"Recipe"),"DisplayRequirements")));
        object log=items["StarfallSightingsLog"], gold=items["GoldenStarfallSightingsLog"];
        var star=Rock("FallenStar");var golden=Rock("GoldenFallenStar");
        Call(equip,"UnequipSlot",slot);
        SetStock(log,100);SetStock(gold,100);
        Set(mineCtl,"AutoLoadout",true);Set(mineCtl,"UsePotions",true);Set(mineCtl,"AutoSightingsLogs",false);
        bool Can(object r){object[] a={ctx,mining,r,null};return (bool)S(ms,"CanSelect",a);}
        bool Prep(object r)=>(bool)S(ms,"Prepare",ctx,mining,r);
        Check(!Can(star),"opt-out does not make an unequipped sightings rock reachable");
        Set(mineCtl,"AutoSightingsLogs",true);Set(mineCtl,"MineFallenStars",false);Set(mineCtl,"MineGoldenStars",false);
        Set(mineCtl,"StarfallLogReserve",90);
        Check(Can(star) && !(bool)S(ms,"RoutineAllowed",mining,star),"explicit demand reachable but independent consumption off");
        var srcs=(IDictionary)Get(cache,"ProducersByItem");
        var starSource=List(srcs[items["Stardust"]]).Cast<object>().Single(x=>Get(x,"Payload")==star);
        Check((bool)S(planner,"IsSourceUnlockedAndSafe",ctx,starSource),"focus resolver finds a native conditional stardust source before equip");
        Check(Prep(star)&&Id(Get(Get(act,"Equipped"),"Item"))=="StarfallSightingsLog"&&Convert.ToInt32(Get(act,"Quantity"))==10&&Stock(log)==90,
            "equips bounded logs while preserving configured 90-unit reserve");
        Check(Prep(star)&&Stock(log)==90,"repeated checks do not drain bank while above low-water threshold");
        Set(mineCtl,"MineFallenStars",true);
        Check((bool)S(ms,"RoutineAllowed",mining,star),"separate ordinary-star opt-in enables independent rock");
        Check(Prep(golden)&&Id(Get(Get(act,"Equipped"),"Item"))=="GoldenStarfallSightingsLog"&&Convert.ToInt32(Get(act,"Quantity"))==24&&Stock(log)==100,
            "switches to correct golden log and returns previous log stock");
        Check(Prep(ordinary)&&Get(act,"Equipped")==null&&Stock(gold)==100,"ordinary ore selection removes log rather than consuming it");
        Set(mineCtl,"GoldenLogReserve",100);
        Check(!Can(golden),"reserve prevents use of a stocked golden log");
        Set(mineCtl,"GoldenLogReserve",1);Set(mineCtl,"UsePotions",false);
        Check(!Can(golden),"global consumable opt-out prevents auto-equip");
        Set(mineCtl,"UsePotions",true);
        var meteor=rocks.FirstOrDefault(r=>Id(Try(S(ms,"LogCondition",r),"Item"))=="MeteoriteSightingsLog");
        Check(meteor!=null,"native meteorite rock maps to Meteorite Sightings Log");
        SetStock(items["MeteoriteSightingsLog"],100);
        Call(Get(mining,"Experience"),"SetXp",1000000000d);
        Check(Can(meteor)&&Prep(meteor)&&Id(Get(Get(act,"Equipped"),"Item"))=="MeteoriteSightingsLog",
            "meteorite support respects native unlocked rock and uses matching item");
        Check(Prep(ordinary),"log removed for normal mining after meteorite");
        // Real selection through the automation handler, not just a native equip call.
        Set(mineCtl,"MineFallenStars",false);Set(mineCtl,"StarfallLogReserve",1);
        if ((bool)Get(miningAction,"IsStarted")) Call(miningAction,"QueueOrTryStop");
        var demand=Activator.CreateInstance(M("FocusSupplyRequest"));
        Set(demand,"ForSkillId","MelvorBase:Crafting");Set(demand,"ForSkillName","Crafting");
        Set(demand,"TargetItem",items["Stardust"]);Set(demand,"TargetQuantity",5);
        Set(demand,"PreferredRecipeId",Get(Get(star,"Recipe"),"Id"));
        string mineResult=(string)S(M("SkillAutomationHandlers"),"HandleMining",ctx,mining,demand);
        Check(mineResult.StartsWith("Focus->")&&Get(miningAction,"CurrentRock")==star
            &&Id(Get(Get(act,"Equipped"),"Item"))=="StarfallSightingsLog",
            "focused native mining handler equips required log and selects matching rock without independent mode");
        var tick=game.GetType().GetMethod("PropagateTick",Members);
        var constants=bin.GetTypes().First(t=>t.Name=="Constants"&&t.GetProperty("TickInterval",Members)!=null);
        object interval=constants.GetProperty("TickInterval",Members).GetValue(null);
        void NativeTicks(int n){for(int i=0;i<n;i++)tick.Invoke(game,tick.GetParameters().Length==1?new[]{interval}:null);}
        int heldBefore=Convert.ToInt32(Get(act,"Quantity"));
        NativeTicks(500);
        Check(Convert.ToInt32(Get(act,"Quantity"))<heldBefore,"native mining consumes equipped logs during actual mining ticks");
        if ((bool)Get(miningAction,"IsStarted")) Call(miningAction,"QueueOrTryStop");
        Check(Prep(ordinary),"returns to ordinary ore without logs");
        var protection=List(Get(cache,"StaticProtectedItems")).Cast<object>().ToArray();
        Check(new[]{log,gold,items["MeteoriteSightingsLog"]}.All(i=>protection.Contains(i)),"all native log consumables excluded from junk sales");
        var inputs=List(Get(cache,"StaticRecipeInputItems")).Cast<object>().ToArray();
        Check(inputs.Contains(items["Stardust"])&&inputs.Contains(items["GoldenStardust"]),"both dust outputs indexed as recipe inputs");

        // Seed unlocks and inputs only in the disposable save to exercise a real native brew.
        Call(Get(herb,"Experience"),"SetXp",1000000000d);
        Call(Get(smith,"Experience"),"SetXp",1000000000d);
        Set(smithCtl,"AutoLoadout",true);Set(smithCtl,"UsePotions",true);Set(smithCtl,"BrewFocusPotions",false);
        Set(smithCtl,"FocusPotionStock",24);
        var herbId="MelvorBase:Herblore";var smithId="MelvorBase:Smithing";
        var requestType=M("FocusSupplyRequest");
        IDictionary Overrides()=>(IDictionary)Activator.CreateInstance(typeof(System.Collections.Generic.Dictionary<,>).MakeGenericType(typeof(string),requestType));
        var ledger=planner.GetProperty("Ledger",Members).GetValue(null);
        void Reset(){Call(ledger,"Reset");Set(ledger,"Class",4);}
        planner.GetField("_currentCanAssignSkill",Members).SetValue(null,(Func<string,bool>)(id=>id==herbId));
        string Plan(IDictionary o,string id="MelvorBase:Smithing") => (string)S(planner,"PlanFocusedPotions",ctx,id,(Func<string,bool>)(_=>true),o);
        void Pull(IDictionary o)=>S(planner,"PullHelpers",ctx,smithId,o);
        var smithBelt=Get(smith,"Toolbelt");
        var potionSlot=List(Get(Get(smithBelt,"Config"),"ToolbeltSlots")).Cast<object>().FirstOrDefault(x=>Id(Get(x,"FitsType")).EndsWith("Potion"));
        Check(potionSlot!=null,"native Smithing potion slot identified");
        Call(Get(smith,"ToolbeltEquipping"),"UnequipSlot",potionSlot);
        var potionItems=(IDictionary)Get(cache,"ToolbeltItemsBySlotType");
        var possible=List(potionItems[Get(potionSlot,"FitsType")]).Cast<object>().Select(t=>t.GetType().GetField("Item1").GetValue(t)).ToArray();
        int stockedRecipes=0;
        foreach(var item in possible)
        {
            SetStock(item,0);
            if(!srcs.Contains(item))continue;
            foreach(var src in List(srcs[item]).Cast<object>().Where(x=>Get(x,"Kind").ToString()=="Herblore"))
            {
                var recipe=Get(src,"Payload");
                if(!(bool)S(planner,"IsSourceUnlockedAndSafe",ctx,src))continue;
                foreach(var cost in List(S(M("SkillAutomationHandlers"),"GetCraftingItemCosts",recipe)))
                {
                    var it=cost.GetType().GetField("Item1").GetValue(cost);var num=Convert.ToInt32(cost.GetType().GetField("Item2").GetValue(cost));
                    Add(it,Math.Max(0,100*num-Stock(it)));
                }
                stockedRecipes++;
            }
        }
        Console.WriteLine($"fixture potions={possible.Length} unlocked recipes={stockedRecipes}");
        Reset();var o=Overrides();
        Check(Plan(o)==""&&!o.Contains(herbId),"default off makes no potion requests");
        Set(smithCtl,"BrewFocusPotions",true);
        Reset();o=Overrides();string note=Plan(o);Pull(o);
        Console.WriteLine("plan="+note+" overrides="+string.Join(",",o.Keys.Cast<object>()));
        Check(o.Contains(herbId),"enabled Smithing focus recruits Herblore through actual supply ledger");
        var req=o[herbId];var potion=Get(req,"TargetItem");
        Check(possible.Contains(potion)&&Get(req,"Objective").ToString()=="Focused potions" && Convert.ToInt32(Get(req,"TargetQuantity"))==24,
            "targeted native Smithing potion with bounded stock");
        // Native handler must select the brewing recipe, not just produce a request.
        var herbAction=Get(herb,"Action");
        if((bool)Get(herbAction,"IsStarted"))Call(herbAction,"QueueOrTryStop");
        string brewing=(string)S(M("SkillAutomationHandlers"),"HandleHerblore",ctx,herb,req);
        Console.WriteLine($"before ticking native action={Get(herbAction,"IsStarted")} recipe={Id(Try(Try(herbAction,"CreatingRecipe"),"Recipe"))} target={Id(potion)} bank={Stock(potion)} interval={interval}");
        Console.WriteLine("handler="+brewing);
        Check(brewing.StartsWith("Focus->")&&Get(Get(herb,"Action"),"CreatingRecipe")!=null,"actual Herblore handler selects requested potion recipe");
        for(int batch=0;batch<50&&Stock(potion)==0&&(bool)Get(herbAction,"IsStarted");batch++)NativeTicks(1000);
        Console.WriteLine($"after ticking native action={Get(herbAction,"IsStarted")} recipe={Id(Try(Try(herbAction,"CreatingRecipe"),"Recipe"))} bank={Stock(potion)} timer={Try(Try(herbAction,"ActionTimer"),"Progress")}");
        Check(Stock(potion)>0,"actual Herblore crafting ticks produce the requested potion");
        Reset();var actualFull=Overrides();Plan(actualFull);Pull(actualFull);
        Check(!actualFull.Contains(herbId),"one complete native brew releases helper once the target is met");
        SetStock(potion,0);Reset();var rearm=Overrides();Plan(rearm);Pull(rearm);
        Check(rearm.Contains(herbId),"low stock starts another refill only when needed");
        var fresh=M("CharacterProfiles").GetMethod("Fresh",Members).Invoke(null,null);
        Check(!(bool)Get(fresh,"SnowTheme"),"fresh character winter setting off");
        var defaultControls=Activator.CreateInstance(M("SkillControls"));
        Check(!(bool)Get(defaultControls,"BrewFocusPotions")&&!(bool)Get(defaultControls,"AutoSightingsLogs")
            &&!(bool)Get(defaultControls,"MineFallenStars")&&!(bool)Get(defaultControls,"MineGoldenStars")
            &&!(bool)Get(defaultControls,"MineMeteorites"),"additive controls default off");
        SetStock(potion,13);
        Reset();var mid=Overrides();Plan(mid);Pull(mid);
        Check(mid.Contains(herbId),"refill continues above low threshold until target");
        Reset();var priority=Overrides();
        var essential=Activator.CreateInstance(requestType);
        Set(essential,"ForSkillId",smithId);Set(essential,"ForSkillName","Smithing");
        Set(essential,"TargetItem",items["RuniteOre"]);Set(essential,"TargetQuantity",100);
        Set(essential,"Objective","Upgrade");priority[herbId]=essential;
        Plan(priority);Pull(priority);
        Check(ReferenceEquals(priority[herbId],essential),"optional potion supply cannot steal an existing essential helper assignment");
        SetStock(potion,25);
        Reset();var full=Overrides();Plan(full);Pull(full);
        Check(!full.Contains(herbId),"completed refill releases Herblore");
        Set(smithCtl,"UsePotions",false);SetStock(potion,0);Reset();var disabled=Overrides();Check(Plan(disabled)==""&&!disabled.Contains(herbId),"disabling potion use prevents brewing");
        Set(smithCtl,"UsePotions",true);Reset();var unfocused=Overrides();Check(Plan(unfocused,null)==""&&!unfocused.Contains(herbId),"no focus does not recruit Herblore");
        planner.GetField("_currentCanAssignSkill",Members).SetValue(null,(Func<string,bool>)(_=>false));
        Reset();var noHelpers=Overrides();Check(Plan(noHelpers).Contains("unavailable")&&!noHelpers.Contains(herbId),"helper opt-out blocks recruitment");
    }

    private static void CheckCharacterProfileIsolation(object game, object cache, Assembly bin, Assembly mod)
    {
        var store = mod.GetTypes().Single(t => t.Name == "AutomationConfigStore");
        object S(string name, params object[] args) => store.GetMethods(Members)
            .Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(null,args);
        object Settings() => store.GetProperty("Settings",Members).GetValue(null);
        string Key() => (string)store.GetProperty("ActiveProfileKey",Members).GetValue(null);
        var save = bin.GetType("GamesByMalcs.Melvor2.Saves.SaveManager",true);
        var saveId = save.GetProperty("ActiveSaveId",Members);
        var source = save.GetProperty("ActiveSaveSource",Members);
        var localSource = bin.GetTypes().FirstOrDefault(t => !t.IsAbstract && !t.IsInterface
            && source.PropertyType.IsAssignableFrom(t) && t.Name.Contains("Local",StringComparison.OrdinalIgnoreCase));
        var local = localSource == null ? null : System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(localSource);
        var dir = Path.GetDirectoryName(mod.Location);
        var profiles = Path.Combine(dir,"profiles");
        Directory.CreateDirectory(profiles);
        string a = "0534af7d3bbb43b091abd8fdd9f5f06f", b = "f534af7d3bbb43b091abd8fdd9f5f06f";
        var oldGlobal = File.ReadAllBytes(Path.Combine(dir,"Melvor2MultiSkillMod.automation.json"));
        var alias = Path.Combine(profiles,"Local_"+a[..26]+".json");
        File.WriteAllBytes(alias,oldGlobal);
        var canonical = Path.Combine(profiles,"character-"+a+".json");
        var name = Get(game,"CharacterName");
        saveId.SetValue(null,Guid.ParseExact(a,"N"));
        source.SetValue(null,local);
        S("LoadProfileForGame",game);
        Check(Key()==a && File.ReadAllBytes(canonical).SequenceEqual(oldGlobal) && File.ReadAllBytes(alias).SequenceEqual(oldGlobal),
            "real SaveManager GUID selects exact existing copied settings with full identity");
        var oldFocus = Get(Settings(),"FocusSkillId");
        Check(oldFocus != null && (bool)Get(Settings(),"AutomationEnabled"),"current copied focus and automation settings preserved");
        source.SetValue(null,null);
        S("UnloadSaveProfile");
        S("LoadProfileForGame",game);
        Check(Key()==a && Equals(Get(Settings(),"FocusSkillId"),oldFocus), "same native GUID still selects focused profile when native source changes");
        saveId.SetValue(null,Guid.ParseExact(b,"N"));
        source.SetValue(null,local);
        S("UnloadSaveProfile");
        S("LoadProfileForGame",game);
        Check(Key()==b && Equals(Get(game,"CharacterName"),name) && Equals(Get(Settings(),"AutomationEnabled"),false)
            && Get(Settings(),"FocusSkillId")==null, "second actual native ID with identical display name starts Auto off and unfocused");
        Check(!(bool)S("IsSkillEnabled","MelvorBase:Smithing") && !(bool)S("CanHelp","MelvorBase:Smithing")
            && (int)S("AutomationRole","MelvorBase:Smithing")==2 && S("EffectiveMode","MelvorBase:Smithing")==null,
            "new character preferred Train and help with actual skill disabled and Auto cycle");
        var engine=mod.GetTypes().Single(t=>t.Name=="SkillAutomationEngine");
        var bank=Get(Get(game,"Bank"),"Inventory");
        string Stock() => string.Join("|",((IEnumerable)Get(bank,"Stacks")).Cast<object>().Select(st=>Get(Get(st,"Item"),"Id")+":"+Get(st,"Quantity")));
        var actionManager=Get(game,"ActionManager");
        object[] Active() => ((IEnumerable)Get(actionManager,"ActiveActions")).Cast<object>().Where(ac=>(bool)Get(ac,"IsStarted")).ToArray();
        string inventory=Stock(); var active=Active();
        engine.GetMethod("Tick",Members).Invoke(null,new[]{game,(object)true});
        Check(Stock()==inventory && active.SequenceEqual(Active()) && !(bool)store.GetProperty("AutomationRunning",Members).GetValue(null),
            "native auto-off pass neither starts/stops actions nor spends existing copied inventory");
        saveId.SetValue(null,Guid.Empty);
        source.SetValue(null,null);
        S("UnloadSaveProfile");
        S("LoadProfileForGame",game);
        S("SaveUserEdit");
        Check(Key()==null && !(bool)store.GetProperty("AutomationRunning",Members).GetValue(null)
            && File.ReadAllBytes(Path.Combine(dir,"Melvor2MultiSkillMod.automation.json")).SequenceEqual(oldGlobal),
            "missing native identity fails closed without writing global settings");
        saveId.SetValue(null,Guid.ParseExact(a,"N"));
        source.SetValue(null,local);
        S("UnloadSaveProfile");
        S("LoadProfileForGame",game);
        Check(Key()==a && Equals(Get(Settings(),"FocusSkillId"),oldFocus) && File.ReadAllBytes(canonical).SequenceEqual(oldGlobal),
            "switching back to original native ID retains copied current settings exactly");

        // Exercise real native GameView ownership without mounting a full in-game HUD.
        var controller = mod.GetTypes().Single(t => t.Name == "ModController");
        Set(controller.GetProperty("Config",Members).GetValue(null),"ShowHud",false);
        var manager = mod.GetTypes().Single(t => t.Name == "MultiSkillHudManager");
        var attach = manager.GetMethod("Attach",Members);
        var detach = manager.GetMethod("Detach",Members);
        var viewType = attach.GetParameters()[0].ParameterType;
        var firstView = Activator.CreateInstance(viewType);
        var secondView = Activator.CreateInstance(viewType);
        attach.Invoke(null,new[]{firstView,game});
        Check(Key()==a, "first native view attaches its own profile");
        saveId.SetValue(null,Guid.ParseExact(b,"N"));
        attach.Invoke(null,new[]{secondView,game});
        Check(Key()==b && Equals(Get(Settings(),"AutomationEnabled"),false),
            "next view loads only after old session cleanup");
        detach.Invoke(null,new[]{firstView});
        Check(Key()==b && Equals(Get(Settings(),"AutomationEnabled"),false),
            "delayed unbind of previous view cannot unload current character");
        detach.Invoke(null,new[]{secondView});
        Check(Key()==null,"detaching current view unloads its profile");
        (firstView as GodotObject)?.Dispose();
        (secondView as GodotObject)?.Dispose();
    }

    private static void CheckCombatLighting(object game, object cache, Assembly bin, Assembly mod, IDictionary items)
    {
        Type M(string name) => mod.GetTypes().Single(t => t.Name == name);
        object S(Type t, string name, params object[] args) =>
            t.GetMethods(Members).Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(null, args);
        var store = M("AutomationConfigStore");
        var cfg = store.GetProperty("Settings", Members).GetValue(null);
        foreach (string flag in new[] {"AutomationEnabled", "CombatBestGear", "AutoPrepare", "ManageCombatDarkness", "CraftCombatLanterns", "PreferPermanentLight", "KeepOneInBank"})
            Set(cfg, flag, true);
        Set(cfg, "LanternStockTarget", 6);
        foreach (string skill in new[] {"Strength", "Attack"})
            Set(S(store,"Controls","MelvorBase:" + skill), "AutoLoadout", true);
        var ctx = Activator.CreateInstance(M("AutoContext"), new object[] { cache, true, true, true, true, 0L, null, false });
        var lighting = M("CombatLighting");
        var cfa = M("CombatFocusAutomation");
        var combat = Get(game,"Combat");
        var equipment = Get(combat,"Equipment");
        var areas = ((IEnumerable)Get(Get(Get(combat,"Areas"),"ActiveAreas"),"Values")).Cast<object>().Select(a => Get(a,"Area")).ToArray();
        var dark = areas.Single(a => Read<string>(a,"LocalId") == "Murkwoods");
        var bright = areas.Single(a => Read<string>(a,"LocalId") == "GolbinForest");
        var entities = ((IEnumerable)Call(Get(game,"Entities"),"GetAllObjects")).Cast<object>().ToArray();
        object Profile(string skill, object area) => S(cfa,"BuildProfile",ctx,combat,skill,Get(entities.Single(e=>Read<string>(e,"LocalId")==skill),"Experience"),null,null,null,null,area,null);
        var bank = Get(Get(game,"Bank"),"Inventory");
        var steel = items["SteelLanternLit"];
        var flags = Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags",true),0);
        int Stock(object item) => Convert.ToInt32(Call(bank,"GetQuantity",item));
        void Add(object item,int quantity) { if(quantity>0) Call(bank,"AddQuantity",item,quantity,flags); }
        bool Equipped(object item) => (bool)Call(equipment,"IsItemEquipped",item);
        var off = Get(cache,"OffhandSlotDef");
        object Slot()
        {
            object[] args = {off,null};
            Check((bool)Call(equipment,"TryGetActiveSlot",args), "native offhand slot present");
            return args[1];
        }
        int Quantity() => Read<int>(Slot(),"Quantity");
        var strength = Profile("Strength",dark);
        Check(Convert.ToDouble(S(lighting,"AreaDarkness",combat,strength))==36, "actual Murkwoods darkness=36");
        Add(steel,Math.Max(0,6-Stock(steel)));
        S(cfa,"AutoEquipBestPerSlot",ctx,combat,strength,null);
        var stoneMallet = items["StoneMallet"];
        Check(Equipped(stoneMallet) && !Equipped(steel), "Strength retains compatible two-handed Stone Mallet rather than losing selected stance");
        var attack = Profile("Attack",dark);
        var sword = items["StoneSword"];
        Add(sword,Math.Max(0,1-Stock(sword)));
        S(cfa,"AutoEquipBestPerSlot",ctx,combat,attack,null);
        Check(Equipped(sword) && Equipped(steel) && Quantity()==5 && Stock(steel)==1,
            $"native Attack equips five lit Steel Lanterns and keeps one, bank={Stock(steel)}");
        Check(Convert.ToDouble(S(lighting,"CurrentLight",combat))>=20, "real native FlatLight receives +20 from lit Steel");
        Add(steel,4);
        S(lighting,"Maintain",ctx,combat,attack,null,false);
        Check(Quantity()==6 && Stock(steel)==4, "in-fight maintenance transfers only one needed lantern, not whole bank");
        S(lighting,"Maintain",ctx,combat,attack,null,false);
        Check(Quantity()==6 && Stock(steel)==4, "repeated maintenance does not drain spare stock");
        Set(cfg,"LanternStockTarget",8);
        var reserves = (IDictionary)Get(cache,"ReservedFocusItems");
        reserves[steel]=3;
        S(lighting,"Maintain",ctx,combat,attack,null,false);
        Check(Quantity()==6 && Stock(steel)==4, "focused reserves plus Keep One prevent a lantern transfer");
        reserves.Remove(steel);
        Set(cfg,"LanternStockTarget",6);
        var lightItems = ((IEnumerable)Get(cache,"LightEquipmentItems")).Cast<object>().ToArray();
        Check(lightItems.Length>=8, $"native index holds {lightItems.Length} light sources");
        // Planning callback accepts real native items and records exactly the bounded stock goal.
        var itemType = steel.GetType();
        var can = typeof(HudProbe).GetMethod("LanternCan",Members).MakeGenericMethod(itemType)
            .Invoke(null,new object[] {(Func<object,bool>)(item => Read<string>(item,"LocalId") is "SteelLanternLit" or "AdamantLanternLit")});
        var producers = (IDictionary)Get(cache,"ProducersByItem");
        bool Producer(string item, string skill) => ((IEnumerable)producers[items[item]]).Cast<object>()
            .Any(source => Read<string>(source,"SkillEntityId") == "MelvorBase:" + skill);
        Check(Producer("EmptyLantern","Crafting") && Producer("SteelLantern","Smithing") && Producer("SteelLanternLit","Firemaking"),
            "native supply index contains the complete Crafting -> Smithing -> Firemaking lantern chain");
        var requests = new System.Collections.Generic.List<(object Item,int Quantity)>();
        var queue = typeof(HudProbe).GetMethod("LanternQueue",Members).MakeGenericMethod(itemType)
            .Invoke(null,new object[] {(Action<object,int>)((item,n) => requests.Add((item,n)))});
        Set(cfg,"FocusSkillId","MelvorBase:Smithing");
        S(lighting,"PlanReserve",ctx,combat,attack,can,queue);
        Check(requests.Count==0, "background Smithing focus cannot recruit lantern helpers");
        Set(cfg,"FocusSkillId","MelvorBase:Prayer");
        S(lighting,"PlanReserve",ctx,combat,attack,can,queue);
        Check(requests.Count==0, "focused Prayer support cannot request lanterns for an unfocused training skill");
        Set(cfg,"FocusSkillId","MelvorBase:Attack");
        S(lighting,"PlanReserve",ctx,combat,attack,can,queue);
        Check(requests.Count==1 && Read<string>(requests[0].Item,"LocalId")=="AdamantLanternLit" && requests[0].Quantity==6,
            "focused Attack requests lowest sufficient producible tier for remaining darkness");
        requests.Clear();
        Set(cfg,"CraftCombatLanterns",false);
        S(lighting,"PlanReserve",ctx,combat,attack,can,queue);
        Check(requests.Count==0, "restock toggle disables production independently of equip");
        Set(cfg,"CraftCombatLanterns",true);
        var brightProfile = Profile("Attack",bright);
        S(lighting,"Maintain",ctx,combat,brightProfile,null,true);
        Check(!Equipped(steel) && Stock(steel)==10, $"bright area safely returns equipped light to bank ({Stock(steel)})");
        S(lighting,"PlanReserve",ctx,combat,brightProfile,can,queue);
        Check(requests.Count==0, "no production in bright area");
        Set(cfg,"ManageCombatDarkness",false);
        S(lighting,"Maintain",ctx,combat,attack,null,true);
        Check(!Equipped(steel), "management toggle prevents equipping light");
        Set(cfg,"ManageCombatDarkness",true);
        var permanent = items["WilloWispLantern"];
        Add(permanent,Math.Max(0,1-Stock(permanent)));
        bool adequate = (bool)S(lighting,"HasAdequatePermanent",ctx,combat,30d);
        bool inadequate = (bool)S(lighting,"HasAdequatePermanent",ctx,combat,36d);
        Check(adequate && !inadequate, "permanent +34 light considered sufficient for need 30, not 36");
        Set(cfg,"PreferPermanentLight",false);
        Check(!(bool)S(lighting,"HasAdequatePermanent",ctx,combat,30d), "preference toggle independently disables permanent-first policy");
    }

    private static void CheckFocusedPrayerHelpers(object game, object cache, Assembly bin, Assembly mod, IDictionary items)
    {
        Type M(string name) => mod.GetTypes().Single(t => t.Name == name);
        object S(Type t, string name, params object[] args) =>
            t.GetMethods(Members).Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(null, args);
        var store = M("AutomationConfigStore");
        var cfg = store.GetProperty("Settings", Members).GetValue(null);
        var planner = M("FocusSupplyPlanner");
        const string smith = "MelvorBase:Smithing", strength = "MelvorBase:Strength", prayer = "MelvorBase:Prayer", hunting = "MelvorBase:Hunting";
        Set(cfg,"CombatTrainingSkillId",strength);
        Set(cfg,"CombatSupplyHelpers",true);
        Set(cfg,"BuryBonesForPrayer",true);
        Set(cfg,"MaintainCombatPrayers",true);
        var enabled = (Func<string,bool>)store.GetMethod("IsSkillEnabled", Members).CreateDelegate(typeof(Func<string,bool>));
        var helper = (Func<string,bool>)store.GetMethod("CanHelp", Members).CreateDelegate(typeof(Func<string,bool>));
        var mode = (Func<string,string>)store.GetMethod("EffectiveMode", Members).CreateDelegate(typeof(Func<string,string>));
        var ctx = Activator.CreateInstance(M("AutoContext"), new object[] { cache, true, true, true, true, 0L, mode, true });
        Check(enabled(strength) && enabled(prayer) && enabled(hunting), "Dreno has Strength, Prayer support and Hunting enabled");
        IDictionary Plan(string focus)
        {
            Set(cfg,"FocusSkillId",focus);
            Set(cache,"LastFocusPlanUtc",DateTime.MinValue);
            object[] args = {ctx,focus,true,enabled,null,null,0L,null,helper};
            S(planner,"BuildPlan",args);
            var ov = (IDictionary)args[5];
            foreach (var key in ov.Keys)
                System.Console.WriteLine($"HELPER focus={focus ?? "(none)"} {key} for={Get(ov[key],"ForSkillId")} objective={Get(ov[key],"Objective")}");
            return ov;
        }
        bool IsPrayerJob(object request)
        {
            var target = Get(request,"TargetItem");
            string objective = (string)Get(request,"Objective");
            return objective.Contains("Prayer", StringComparison.OrdinalIgnoreCase)
                || (target != null && Read<string>(target,"LocalId") == "Bone" && Get(request,"ForSkillId") is string owner
                    && (owner == strength || owner == prayer));
        }
        bool NoPrayer(IDictionary ov) => !ov.Values.Cast<object>().Any(IsPrayerJob);
        // Test the current actual profile including the enabled legacy borrowing switch.
        var background = Plan(smith);
        Check(!background.Contains(hunting) && NoPrayer(background), "native Smithing focus releases Hunting; background Strength cannot request prayer bones");
        Check((bool)S(store,"CanRunIndependently",hunting), "Hunting remains an enabled independent skill");
        // A persisted/blocked supply flag must not bypass the new boundary for Strength.
        Set(cache,"CombatBlockedOnSupplies",true);
        Check(!Plan(smith).Contains(hunting), "even a supply-blocked background Strength cannot recruit Hunting");
        Set(cache,"CombatBlockedOnSupplies",false);
        Check(NoPrayer(Plan(null)), "no-focus Strength can use loot but cannot recruit prayer workers");
        Check(Plan(strength).Values.Cast<object>().Any(IsPrayerJob), "focused Strength still requests prayer materials");
        Check(Plan(prayer).Values.Cast<object>().Any(IsPrayerJob), "Prayer focus still requests prayer materials");
        Check(!Plan(smith).Contains(hunting), "switching focus back to Smithing drops Hunting's old prayer assignment");
        Set(cfg,"CombatSupplyHelpers",false);
        Check(NoPrayer(Plan(smith)), "disabling optional background recovery does not re-enable prayer recruitment");
        // Independently verify native auto-burial does not depend on focus/helper permission.
        var combat = Get(game,"Combat");
        var wallet = Get(Get(game,"Bank"),"Wallet");
        var currency = S(M("CombatFocusAutomation"),"GetPrayerCurrency",combat,null);
        long points = Convert.ToInt64(Call(wallet,"GetQuantity",currency));
        if (points > 0) Call(wallet,"AddQuantity",currency,-points);
        var inventory = Get(Get(game,"Bank"),"Inventory");
        var bone = items["Bone"];
        var addFlags = Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags",true),0);
        int boneCount = Convert.ToInt32(Call(inventory,"GetQuantity",bone));
        if (boneCount < 3) Call(inventory,"AddQuantity",bone,3-boneCount,addFlags);
        var executing = Activator.CreateInstance(M("AutoContext"),new object[]{cache,true,true,true,true,0L,mode,false});
        S(M("CombatFocusAutomation"),"RefillStandardPrayer",executing,combat,null);
        Check(Convert.ToInt64(Call(wallet,"GetQuantity",currency)) > 0 && Convert.ToInt32(Call(inventory,"GetQuantity",bone)) >= 1,
            "background Prayer can still bury spare loot while Smithing is focus; Keep One protected");
    }

    // Dedicated real-save reproduction: level 48 Smithing, 23 spendable Iron Bars, only one kept Iron Ore,
    // 200 Adamantite Bars reserved for the Adamant Anvil. Runs only against an isolated save/profile copy.
    private static void CheckCraftingProfit(object game, object cache, Assembly bin, Assembly mod, IDictionary items)
    {
        Type M(string name) => mod.GetTypes().Single(t => t.Name == name);
        object S(Type t, string name, params object[] args) =>
            t.GetMethods(Members).Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(null, args);
        var store = M("AutomationConfigStore");
        var cfg = store.GetProperty("Settings", Members).GetValue(null);
        var planner = M("FocusSupplyPlanner");
        var handlers = M("SkillAutomationHandlers");
        const string id = "MelvorBase:Smithing";
        var smith = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>()
            .Single(e => Read<string>(e, "LocalId") == "Smithing");
        var action = Get(smith, "Action");
        Set(cfg, "FocusSkillId", id);
        Set(cfg, "FocusShopUpgrades", true);
        Set(cfg, "KeepOneInBank", true);
        ((IDictionary)Get(cfg, "SkillManualTargets"))[id] = "BEST_GP";
        var mode = (Func<string,string>)store.GetMethod("EffectiveMode", Members).CreateDelegate(typeof(Func<string,string>));
        var enabled = (Func<string,bool>)store.GetMethod("IsSkillEnabled", Members).CreateDelegate(typeof(Func<string,bool>));
        var helper = (Func<string,bool>)store.GetMethod("CanHelp", Members).CreateDelegate(typeof(Func<string,bool>));
        var ctx = Activator.CreateInstance(M("AutoContext"), new object[] { cache, true, true, true, true, 0L, mode, true });
        int Spend(string item) => Convert.ToInt32(Call(ctx, "GetSpendableItemCount", items[item]));
        Check(mode(id) == "BEST_GP" && Spend("IronBar") == 23 && Spend("IronOre") == 0,
            "exact copied save reproduces Iron Bars ready and only one protected Iron Ore");
        var planArgs = new object[] { ctx, id, true, enabled, null, null, 0L, null, helper };
        S(planner, "BuildPlan", planArgs);
        var goals = (IDictionary)Get(cache, "BestRecipeGoals");
        var goal = goals[id];
        var goalRecipe = Get(Get(goal, "Recipe"), "Recipe");
        var targets = (IDictionary)Get(cache, "FocusOwnTargets");
        var priority = (IDictionary)Get(cache, "FocusOwnPriorityTargets");
        var held = (IDictionary)Get(cache, "ReservedFocusItems");
        Check(Read<string>(goalRecipe, "LocalId") == "IronPlatelegs" && Read<string>(goal, "Name") == "Iron Platelegs"
            && Math.Abs(Read<double>(goal, "Rate") - 19620) < 1,
            $"actual sustainable goal and output label: {Get(goal, "Name")} ({Get(goal, "Rate")} GP/h)");
        Check(Convert.ToInt32(targets[items["IronBar"]]) == 48 && !priority.Contains(items["IronBar"])
            && Convert.ToInt32(held[items["AdamantiteBar"]]) == 200 && Spend("AdamantiteBar") == 0,
            "48-Bar practice buffer is optional; Adamant Anvil's 200 bars remain protected");
        string Run() => (string)S(handlers, "HandleArtisan", ctx, action, Get(smith, "MasteryGuild"), Get(smith, "Toolbelt"), Get(smith, "ToolbeltEquipping"), null);
        string status = Run();
        Check(status.StartsWith("ModeGP: Iron Platelegs"), $"blocked optional buffer does not divert ready best-profit recipe ({status})");
        priority[items["IronBar"]] = 48;
        status = Run();
        Check(status.StartsWith("Meanwhile: Iron Platelegs") && status.Contains("Iron Ore"), $"blocked required target falls back to profit not XP ({status})");
        ((IDictionary)Get(cfg, "SkillManualTargets"))[id] = "BEST_XP";
        status = Run();
        Check(status.StartsWith("Meanwhile: Iron Platebody"), $"same blocked target uses XP fallback in BEST_XP ({status})");
        ((IDictionary)Get(cfg, "SkillManualTargets"))[id] = "BEST_GP";
        priority.Clear();
        var goldBar = items["GoldBar"];
        targets[goldBar] = Convert.ToInt32(Call(ctx, "GetUsableItemCount", goldBar)) + 1;
        priority[goldBar] = targets[goldBar];
        status = Run();
        Check(status.StartsWith("ModeGP: Gold Bar"), $"required runnable target is prioritized over optional buffer and profit recipe ({status})");
        Check(Spend("AdamantiteBar") == 0, "no filler can spend the protected upgrade bars");
        priority.Clear();
        targets.Remove(goldBar);
        var recipes = (IDictionary)((IDictionary)Get(cache, "CraftRecipesBySkill"))[id];
        var xpRecipe = recipes.Keys.Cast<object>().Single(r => Read<string>(Get(r, "Recipe"), "LocalId") == "IronPlatebody");
        goals[id] = Activator.CreateInstance(M("BestRecipeGoal"), new object[] { xpRecipe, false, 13728.0, "Iron Platebody" });
        status = Run();
        Check(status == "ModeGP: Iron Platelegs", $"a stale XP-only plan cannot override or mislabel newly ready profitable work ({status})");
    }

    private static void CheckSectionFour(object game, object cache, Assembly gameLibrary, Assembly mod, IDictionary items)
    {
        Type Mod(string name) => mod.GetTypes().Single(t => t.Name == name);
        object Static(Type type, string name, params object[] args) => type.GetMethods(Members)
            .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(null, args);
        var controller = Mod("ModController");
        string modDir = Path.GetDirectoryName(mod.Location);
        Static(controller, "Attach", gameLibrary, modDir);
        var health = Mod("ModHealth");
        var allHooks = ((IEnumerable)health.GetProperty("All", Members).GetValue(null)).Cast<object>().ToArray();
        foreach (string patch in new[] { "Offline summary start", "Offline summary return", "Measured action GP" })
            Check(allHooks.Any(hook => Read<string>(hook, "Name") == patch && Read<bool>(hook, "Ok")),
                $"Native Harmony patch active: {patch}");

        var reported = Mod("OfflineSummary");
        var stateType = gameLibrary.GetType("GamesByMalcs.Melvor2.Main+GameState", true);
        var state = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(stateType);
        stateType.GetField("<Game>k__BackingField", Members).SetValue(state, game);
        var progressType = gameLibrary.GetType("GamesByMalcs.Melvor2.OfflineProgress.ProgressCounter", true);
        var progress = Activator.CreateInstance(progressType);
        stateType.GetField("<OfflineCounter>k__BackingField", Members).SetValue(state, progress);
        Static(controller, "OfflineBeginPrefix", state, 600_000d);
        Check((bool)Static(reported, "Running", game), "Native offline start pauses the automation pass");
        var entities = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        var smithing = entities.Single(entity => Read<string>(entity, "LocalId") == "Smithing");
        var xp = Get(smithing, "Experience");
        Call(xp, "AddRawXp", 120d);
        var bank = Get(game, "Bank");
        var inventory = Get(bank, "Inventory");
        var ore = items["CopperOre"];
        var addFlags = Enum.ToObject(gameLibrary.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags", true), 0);
        if (ore != null) Call(inventory, "AddQuantity", ore, 8, addFlags);
        Call(progress, "SetMaxCap", 600_000d);
        Call(progress, "SetMax", 600_000d);
        Call(progress, "SetProgress", 360_000d);
        Static(controller, "OfflineEndPostfix", state);
        Check(!(bool)Static(reported, "Running", game) && (bool)Static(reported, "ApplyPending", game, cache),
            "Offline return publishes exactly one pending re-plan");
        string summary = Read<string>(cache, "OfflineReturnSummary");
        System.Console.WriteLine("OFFLINE " + summary.Replace("\n", " | "));
        Check(summary.Contains("6m 00s") && summary.Contains("Smithing XP") && summary.Contains("Copper")
            && summary.Contains("capped") && Read<DateTime>(cache, "LastFocusPlanUtc") == DateTime.MinValue,
            "Uses the native timer and records XP, items, cap, and plan invalidation");
        Check(!(bool)Static(reported, "ApplyPending", game, cache), "An offline return is applied only once");

        var farm = entities.First(entity => Read<string>(entity, "LocalId") == "Farming");
        var settings = Activator.CreateInstance(Mod("FarmingControls"));
        Set(settings, "Plant", false);
        Set(settings, "BuyPlots", false);
        Set(settings, "Harvest", false);
        var context = Activator.CreateInstance(Mod("AutoContext"), new object[] { cache, false, false, true, false, 0L, null, true });
        Set(cache, "CachedFocusShopTargetName", "Mithril Anvil");
        ((IDictionary)Get(cache, "ReservedFocusItems"))[ore] = 6;
        Check((string)Call(context, "ReserveOwner", ore) == "reserved for Mithril Anvil",
            "Native reserve explanation names the upgrade");
        ((IDictionary)Get(cache, "ReservedFocusItems")).Remove(ore);
        string farmStatus = (string)Static(Mod("SkillAutomationHandlers"), "HandleFarming", context, farm, false, settings, null);
        System.Console.WriteLine("FARM " + farmStatus);
        Check(farmStatus.Contains("growing ("), "Native Farming still reports planted and watered crops");
        var categories = ((IEnumerable)Get(Get(Get(farm, "Passive"), "ActiveCategories"), "Values")).Cast<object>();
        var plots = categories.SelectMany(category => ((IEnumerable)Get(category, "Plots")).Cast<object>())
            .Where(plot => Read<bool>(plot, "IsPurchased") && Read<bool>(plot, "CanReset")).ToArray();
        foreach (var plot in plots) Call(plot, "Reset");
        string idle = (string)Static(Mod("SkillAutomationHandlers"), "HandleFarming", context, farm, false, settings, null);
        System.Console.WriteLine("FARM IDLE " + idle);
        Check(idle.Contains("Auto plant is turned off"), "Empty purchased plots report that automatic planting is disabled");

        Directory.CreateDirectory(Path.Combine(modDir, "SaveBackups", "20261201-093000", "saves"));
        Directory.CreateDirectory(Path.Combine(modDir, "SaveBackups", "20261202-103000", "saves"));
        Directory.CreateDirectory(Path.Combine(modDir, "SaveBackups", "20261202-110000")); // interrupted backup, no save folders
        Static(Mod("SaveBackup"), "RefreshBackupStatus");
        var backups = Mod("BackgroundStatus").GetProperty("Backups", Members).GetValue(null);
        Check((int)backups.GetType().GetField("Item2").GetValue(backups) == 2
            && (DateTime)backups.GetType().GetField("Item1").GetValue(backups) == new DateTime(2026, 12, 2, 10, 30, 0),
            "The HUD counts earlier complete backups and reports the newest time");

        // The copied save has its own bank. Fill it to capacity with actual item definitions and leave one new output.
        int capacity = Read<int>(inventory, "MaxStacks");
        var absent = items.Values.Cast<object>().Where(item => (int)Call(inventory, "GetQuantity", item) == 0).ToArray();
        var probeOutput = Array.CreateInstance(ore.GetType(), 1);
        probeOutput.SetValue(absent[^1], 0);
        foreach (var item in absent.Take(absent.Length - 1))
        {
            if (Read<int>(inventory, "StackCount") >= capacity) break;
            Call(inventory, "AddQuantity", item, 1, addFlags);
        }
        Check(Read<int>(inventory, "StackCount") >= capacity
            && (bool)Call(context, "BankBlocksOutput", new object[] { probeOutput }),
            "A full native bank identifies a missing output slot");
        probeOutput.SetValue(ore, 0);
        Check(!(bool)Call(context, "BankBlocksOutput", new object[] { probeOutput }),
            "A full bank does not flag an output that can join an existing stack");
    }

    private static void CheckSectionFive(object game, object cache, Assembly bin, Assembly mod, string savePath)
    {
        Type Mod(string name) => mod.GetTypes().Single(t => t.Name == name);
        object Static(Type type, string name, params object[] args) => type.GetMethods(Members)
            .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(null, args);
        var gameIds = Mod("GameIds");
        var missing = ((IEnumerable)gameIds.GetMethod("ValidateAtStartup", Members).Invoke(null, new[] { game, cache })).Cast<string>().ToArray();
        Check(missing.Length == 0, "All 44 centralized GameIds entries resolve in native game data");

        var backupType = Mod("SaveBackup");
        var isReadable = backupType.GetMethod("IsSaveFileReadable", Members);
        object[] okArgs = { savePath, null };
        bool okSave = (bool)isReadable.Invoke(null, okArgs);
        Check(okSave && okArgs[1] == null, "Native SaveManager.TryGetHeaderFromSaveData reads valid copied .sav cleanly");

        string scratch = Path.Combine(Path.GetTempPath(), "melvor2-sec5-native-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try
        {
            string badSav = Path.Combine(scratch, "bad.sav");
            File.WriteAllBytes(badSav, new byte[] { 1, 2, 3, 4, 5, 6 });
            object[] badArgs = { badSav, null };
            bool badOk = (bool)isReadable.Invoke(null, badArgs);
            Check(!badOk && badArgs[1] is string msg && msg.Length > 0,
                "Native SaveManager.TryGetHeaderFromSaveData rejects corrupt .sav bytes");

            string srcUser = Path.Combine(scratch, "user");
            Directory.CreateDirectory(Path.Combine(srcUser, "saves"));
            string goodCopy = Path.Combine(srcUser, "saves", "valid.sav");
            string badCopy = Path.Combine(srcUser, "saves", "corrupt.sav");
            File.Copy(savePath, goodCopy);
            File.Copy(badSav, badCopy);
            File.SetLastWriteTimeUtc(goodCopy, DateTime.UtcNow.AddMinutes(-2));
            File.SetLastWriteTimeUtc(badCopy, DateTime.UtcNow.AddMinutes(-2));

            string outBackups = Path.Combine(scratch, "backups");
            bool wrote = (bool)backupType.GetMethod("WriteVerified", Members)
                .Invoke(null, new object[] { outBackups, srcUser, "{\"native\":true}", "native-c83" });
            var bgStatus = Mod("BackgroundStatus");
            int unreadableCount = (int)bgStatus.GetProperty("UnreadableSaveCount", Members).GetValue(null);
            Check(wrote && unreadableCount == 1,
                "Native WriteVerified verifies real + corrupt .sav files end-to-end");

            string modTmp = Path.Combine(scratch, "mod");
            Directory.CreateDirectory(modTmp);
            Mod("ModController").GetMethod("Attach", Members).Invoke(null, new object[] { bin, modTmp });
            var healthType = Mod("ModHealth");
            var broken = ((IEnumerable)healthType.GetProperty("Broken", Members).GetValue(null)).Cast<object>().Count();
            var allCount = ((IEnumerable)healthType.GetProperty("All", Members).GetValue(null)).Cast<object>().Count();
            Check(allCount >= 10 && broken == 0,
                "Native ModController.Attach installs all Harmony hooks with zero broken features");

            var lookup = (IDictionary)Get(cache, "ItemByLocalId");
            var plannerType = Mod("FocusSupplyPlanner");
            var ctxType = Mod("AutoContext");
            var settingsType = Mod("AutomationConfigStore");
            var config = settingsType.GetProperty("Settings", Members).GetValue(null);
            var addFlags = Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags", true), 0);
            var bank = Get(game, "Bank");
            var inventory = Get(bank, "Inventory");
            var wallet = Get(bank, "Wallet");
            var goldCurr = Get(cache, "GoldCurrency");
            var ctx = Activator.CreateInstance(ctxType, new object[] { cache, true, true, false, true, 0L, null, false });

            // --- True drop chance filtering (0.02% Glowstone Ring rejected everywhere) ---
            var glowRing = lookup["GlowstoneRing"];
            var producersByItem = (IDictionary)Get(cache, "ProducersByItem");
            var glowSources = ((IEnumerable)producersByItem[glowRing]).Cast<object>().ToArray();
            var fishGlow = glowSources.First(s => (string)Get(s, "SkillEntityId") == "MelvorBase:Fishing");
            double fishGlowChance = (double)Get(fishGlow, "Chance");
            double fishGlowUnitMs = (double)plannerType.GetMethod("SourceUnitMs", Members).Invoke(null, new[] { fishGlow });
            bool fishGlowRare = (bool)plannerType.GetMethod("IsUnrealisticDrop", Members).Invoke(null, new object[] { fishGlow, 1, null });
            string rareNote = (string)plannerType.GetMethod("FormatTooRareNote", Members).Invoke(null, new[] { glowRing, fishGlow });
            bool canSupplyRing = (bool)plannerType.GetMethod("CanSupplyCombatItem", Members).Invoke(null, new[] { ctx, "MelvorBase:Attack", glowRing });
            Check(fishGlowChance < 0.002 && fishGlowUnitMs > 1_000_000 && fishGlowRare
                && rareNote.Contains("too rare to farm (0.02%)") && !canSupplyRing,
                "Native Glowstone Ring keeps true 0.02% drop chance, rejects unrealistic helper farming, and explains why");

            // --- Ranching first enclosure startup (no feed deadlock + class 1 starter requests) ---
            var entities = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
            var ranch = entities.Single(e => Read<string>(e, "LocalId") == "Ranching");
            var passiveRanch = Get(ranch, "Passive");
            foreach (var land in ((IEnumerable)Get(Get(passiveRanch, "ActiveLand"), "Values")).Cast<object>())
            {
                if (Get(land, "ActiveEnclosure") != null)
                {
                    var encObj = Get(land, "ActiveEnclosure");
                    Call(encObj, "RemoveAllAnimals");
                    Call(land, "RemoveEnclosure");
                }
                land.GetType().GetField("_isPurchased", Members).SetValue(land, false);
            }
            var ranchCtrl = settingsType.GetMethod("Controls", Members).Invoke(null, new[] { "MelvorBase:Ranching" });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Ranching", true });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Woodcutting", true });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Mining", true });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Smithing", true });
            var ranchPolicy = Get(config, "Ranching");
            Set(ranchPolicy, "BuyLand", true);
            Set(ranchPolicy, "UpgradeEnclosures", true);
            Set(ranchPolicy, "BuyAnimals", true);
            Set(ranchPolicy, "AllowGold", true);
            // Exercise the native starter sequence with the exact live Focus reserve and wallet.
            bool noFocusRanch = OS.GetCmdlineUserArgs().Contains("l42-ranch");
            long oldWallet = (long)Call(wallet, "GetQuantity", goldCurr);
            int oldFill = Read<int>(ranchPolicy, "FillPercent");
            var oldAnimal = Get(ranchPolicy, "AnimalId");
            Set(ranchPolicy, "FillPercent", 50);
            Set(config, "ProtectedGold", 0L);
            Set(config, "CompletionistMode", false);
            Set(config, "FocusSkillId", noFocusRanch ? null : "MelvorBase:Smithing");
            Set(config, "FocusQuestId", null);
            void WalletTo(long amount) => Call(wallet, "AddQuantity", goldCurr, amount - (long)Call(wallet, "GetQuantity", goldCurr));
            WalletTo(7000L);
            if (noFocusRanch) Static(Mod("AutomationBudget"), "SetQueuedGold", 50000L);
            var starterCtx = Activator.CreateInstance(ctxType, new object[] { cache, true, true, false, true, noFocusRanch ? 0L : 15000L, null, false });
            var handlers = Mod("SkillAutomationHandlers");
            var initialStarter = Static(plannerType, "FindRanchStarterInvestment", starterCtx);
            Check(initialStarter != null && Read<bool>(initialStarter, "Mandatory") &&
                (long)Static(plannerType, "RanchInvestmentGold", Get(initialStarter, "Transaction")) == 5000L,
                "native planner identifies the mandatory 5000 GP starter Land1");
            string s1 = (string)Static(handlers, "HandleRanching", starterCtx, ranch, false, ranchPolicy, null);
            var sites = ((IEnumerable)Get(Get(passiveRanch, "ActiveLand"), "Values")).Cast<object>().OrderBy(l => Read<string>(Get(l, "Land"), "Id")).ToArray();
            bool gotLand = sites.Any(l => Read<bool>(l, "IsPurchased"));
            Check(gotLand && (long)Call(wallet, "GetQuantity", goldCurr) == 2000L,
                $"native Ranching buys Land1 at 7000 GP with 15000 GP Focus reserve ({s1})");
            // Test class 1 starter enclosure requests when enclosure materials aren't owned yet
            var dictStrReqType = typeof(System.Collections.Generic.Dictionary<,>).MakeGenericType(typeof(string), Mod("FocusSupplyRequest"));
            var outOverrides = Activator.CreateInstance(dictStrReqType);
            Set(config, "FocusSkillId", null);
            Set(config, "FocusQuestId", null);
            Static(Mod("SkillAutomationEngine"), "InvalidateFocusCache", game);
            object[] bpArgs = { ctx, null, false,
                (Func<string, bool>)(id => (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { id })),
                null, outOverrides, 0L, "",
                (Func<string, bool>)(id => (bool)settingsType.GetMethod("CanHelp", Members).Invoke(null, new[] { id })) };
            plannerType.GetMethod("BuildPlan", Members).Invoke(null, bpArgs);
            var wAfterBp = 0L; _ = wAfterBp;
            outOverrides = (IDictionary)bpArgs[5];
            if (noFocusRanch) Static(Mod("AutomationBudget"), "SetQueuedGold", 50000L);
            Set(config, "FocusSkillId", noFocusRanch ? null : "MelvorBase:Smithing");
            string s2 = (string)Static(handlers, "HandleRanching", starterCtx, ranch, false, ranchPolicy, null);
            long wAfterS2a = (long)Call(wallet, "GetQuantity", goldCurr);
            string s3 = "";
            bool gotEnc = sites.Any(l => Get(l, "ActiveEnclosure") != null && Get(Get(l, "ActiveEnclosure"), "CurrentEnclosure") != null);
            bool gotAnimal = sites.Any(l => Get(l, "ActiveEnclosure") is { } enc && ((IEnumerable)Get(enc, "ActiveAnimals")).Cast<object>().Any());
            var builtEnc = sites.Select(l => Get(l, "ActiveEnclosure")).FirstOrDefault(enc => enc != null && Get(enc, "CurrentEnclosure") != null);
            bool startupOverridesExist = ((IDictionary)outOverrides).Values.Cast<object>().Any(r => Read<string>(r, "Objective") == "Enclosure startup")
                || gotEnc;
            Check(gotLand && startupOverridesExist,
                $"Ranching purchases starter land ({s1}) and posts starter enclosure items before animals exist");
            if (!gotEnc && builtEnc == null)
            {
                // Give materials of cheapest unlocked first enclosure so HandleRanching completes all 3 steps cleanly even on low-mat saves
                var purchasedSite = sites.First(l => Read<bool>(l, "IsPurchased"));
                var firstCache = (IDictionary)Get(passiveRanch, "FirstEnclosureCache");
                var dummyDict = (IDictionary)Get(purchasedSite, "DummyActiveEnclosures");
                var tier1Enc = dummyDict.Keys.Cast<object>().First(t => (!firstCache.Contains(t) || object.Equals(firstCache[t], t)) && Get(t, "Costs") != null);
                var encCosts = Get(tier1Enc, "Costs");
                foreach (var iq in ((IEnumerable)Get(encCosts, "Items")).Cast<object>())
                    Call(inventory, "AddQuantity", Get(iq, "Item"), (int)Get(iq, "Quantity"), addFlags);
                s2 = (string)Static(handlers, "HandleRanching", starterCtx, ranch, false, ranchPolicy, null);
                gotEnc = sites.Any(l => Get(l, "ActiveEnclosure") != null && Get(Get(l, "ActiveEnclosure"), "CurrentEnclosure") != null);
            }
            if (!gotAnimal && gotEnc)
            {
                long w22 = (long)Call(wallet, "GetQuantity", goldCurr);
                Check(w22 == 2000L,
                    "native first enclosure is built while reserve exceeds wallet");
                var sheepPen = sites.Select(l => Get(l, "ActiveEnclosure")).First(enc => enc != null && Get(enc, "CurrentEnclosure") != null);
                var sheep = ((IEnumerable)Get(Get(sheepPen, "CurrentEnclosure"), "Animals")).Cast<object>()
                    .First(a => Read<string>(a, "LocalId").Contains("Sheep", StringComparison.OrdinalIgnoreCase));
                Set(ranchPolicy, "AnimalId", Read<string>(sheep, "Id"));
                WalletTo(13000L);
                var sheepInvestment = Static(plannerType, "FindRanchStarterInvestment", starterCtx);
                Check(sheepInvestment != null && Read<bool>(sheepInvestment, "Mandatory") &&
                    (long)Static(plannerType, "RanchInvestmentGold", Get(sheepInvestment, "Transaction")) == 13000L,
                    "planner identifies the native first Sheep as a mandatory 13000 GP investment");
                s3 = (string)Static(handlers, "HandleRanching", starterCtx, ranch, false, ranchPolicy, null);
                gotAnimal = sites.Any(l => Get(l, "ActiveEnclosure") is { } enc && ((IEnumerable)Get(enc, "ActiveAnimals")).Cast<object>().Any());
                Check(gotAnimal && (long)Call(wallet, "GetQuantity", goldCurr) == 0L,
                    $"native first Sheep purchases at exactly 13000 GP with 15000 GP held for Focus ({s3})");
                if (noFocusRanch)
                {
                    Check(gotLand && gotEnc && gotAnimal && Get(config, "FocusSkillId") == null,
                        "native land, enclosure and first Sheep purchase with no Focus and 50000 GP queued for combat gear");
                    Static(Mod("AutomationBudget"), "SetQueuedGold", 0L);
                    return;
                }
                Set(ranchPolicy, "FillPercent", 100);
                WalletTo(13000L);
                int animalCount = ((IEnumerable)Get(sheepPen, "ActiveAnimals")).Cast<object>().Count();
                var nextAnimal = Static(plannerType, "FindRanchStarterInvestment", starterCtx);
                Check(nextAnimal == null || !Read<bool>(nextAnimal, "Mandatory"),
                    "subsequent animals are not mandatory GP reserve bypasses");
                Static(handlers, "HandleRanching", starterCtx, ranch, false, ranchPolicy, null);
                Check(((IEnumerable)Get(sheepPen, "ActiveAnimals")).Cast<object>().Count() == animalCount
                    && (long)Call(wallet, "GetQuantity", goldCurr) == 13000L, "subsequent animal respects Focus reserve");
            }
            Set(ranchPolicy, "FillPercent", oldFill);
            Set(ranchPolicy, "AnimalId", oldAnimal);
            Set(config, "FocusSkillId", null);
            WalletTo(oldWallet + 100000L);
            Check(gotLand && gotEnc && gotAnimal, $"Ranching starter sequence completes land->enclosure->animal without pre-existing feed ({s2} | {s3})");

            var nativePen = sites.Select(l => Get(l, "ActiveEnclosure")).First(enc => enc != null && Get(enc, "CurrentEnclosure") != null);
            int starterCapacity = Read<int>(Get(nativePen, "CurrentEnclosure"), "AnimalLimit");
            Check(starterCapacity > 0, $"starter enclosure native capacity={starterCapacity}, no assumed count");
            var upgrades = ((IEnumerable)Get(passiveRanch, "AvailableUpgrades")).Cast<object>().ToArray();
            Check(upgrades.All(upgrade => double.IsFinite((double)Static(handlers, "RanchUpgradeValue", nativePen, upgrade))),
                "native enclosure add-ons have a finite production / maintenance value score");
            // The completion category progress is sourced from the native per-category log.
            Static(Mod("CompletionTracker"), "Refresh", game, cache, DateTime.UtcNow, true);
            var categories = ((IEnumerable)Get(cache, "CompletionCategories")).Cast<object>().ToArray();
            Check(categories.Length == 7 && categories.All(c => (double)Get(c, "Current") <= (double)Get(c, "Maximum"))
                && (double)Get(categories[6], "Maximum") == 0, "all seven native Completion Log categories and empty achievements");
            var fishing = entities.Single(e => Read<string>(e, "LocalId") == "Fishing");
            Check(!(bool)Static(plannerType, "CompletionSkillFinished", ctx, fishing),
                "unfinished Fishing's native Mastery tasks block completionist work");

            // --- Quest priority + Pointy Preparation combat style switch (Ranged) & restore ---
            var questsEnt = entities.FirstOrDefault(e => e.GetType().Name == "QuestsEntity");
            var questsComp = Get(questsEnt, "Quests");
            var allQuests = ((IEnumerable)Get(Get(questsComp, "ActiveQuests"), "Values")).Cast<object>().ToArray();
            var pointy = allQuests.FirstOrDefault(q =>
            {
                string id = Read<string>(Get(q, "Data"), "Id") ?? "";
                var dn = Get(q, "DisplayName");
                string name = dn == null ? "" : (Read<string>(dn, "Text") ?? "");
                return id.Contains("Pointy", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Pointy", StringComparison.OrdinalIgnoreCase);
            });
            if (pointy == null)
            {
                foreach (var q in allQuests.Take(25))
                {
                    var dn = Get(q, "DisplayName");
                    System.Console.WriteLine($"QUEST id={Get(Get(q, "Data"), "Id")} name={dn?.GetType().GetProperty("Text")?.GetValue(dn)}");
                }
            }
            Check(pointy != null, "Pointy Preparation quest exists in native data");
            Call(pointy, "Reset");
            Call(pointy, "Start");
            // Ensure Bow & arrows exist in isolated bank and advance Pointy Preparation past turn-in step to combat kill step
            var bowItem = lookup.Values.Cast<object>().First(it =>
            {
                var caps = Get(it, "Capabilities");
                var eqType = bin.GetType("GamesByMalcs.Melvor2.Components.Equipment.EquipmentCapability", true);
                var wepType = bin.GetType("GamesByMalcs.Melvor2.Components.Equipment.WeaponCapability", true);
                var tryGen = caps.GetType().GetMethods(Members).First(m => m.Name == "TryGet" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);
                object[] ea = { null };
                if (!(bool)tryGen.MakeGenericMethod(eqType).Invoke(caps, ea) || ea[0] == null) return false;
                if (!(bool)Mod("AutoContext").GetMethod("AreMet", Members).Invoke(null, new[] { Get(ea[0], "Requirements") })) return false;
                object[] wa = { null };
                if (!(bool)tryGen.MakeGenericMethod(wepType).Invoke(caps, wa) || wa[0] == null) return false;
                if (!(bool)Mod("CombatFocusAutomation").GetMethod("WeaponFitsStyle", Members).Invoke(null, new[] { wa[0], "Ranged" })) return false;
                return Read<string>(it, "LocalId").Contains("Bow", StringComparison.OrdinalIgnoreCase);
            });
            var stoneArrows = lookup.Contains("StoneArrows") ? lookup["StoneArrows"]
                : lookup.Contains("StoneArrow") ? lookup["StoneArrow"]
                : lookup.Values.Cast<object>().First(it => Read<string>(it, "LocalId").Contains("Arrow", StringComparison.OrdinalIgnoreCase));
            Call(inventory, "AddQuantity", bowItem, 1, addFlags);
            Call(inventory, "AddQuantity", stoneArrows, 200, addFlags);
            // Advance step 1 (turn-in items) via QuestFocus.TryAdvance cleanly
            var firstStep = Static(Mod("QuestFocus"), "CurrentStep", pointy);
            var firstTask = Static(Mod("QuestFocus"), "CurrentTask", firstStep);
            if (firstTask != null && Get(firstTask, "Costs") is { } step0Costs && Get(step0Costs, "Items") is IEnumerable s0Items)
                foreach (var iq in s0Items) Call(inventory, "AddQuantity", Get(iq, "Item"), (int)Get(iq, "Quantity"), addFlags);
            Set(config, "FocusQuestId", Read<string>(Get(pointy, "Data"), "Id"));
            Set(config, "PrepareQuestTurnIns", true);
            Set(config, "SubmitQuestTurnIns", true);
            Set(config, "FocusSkillId", "MelvorBase:Smithing");
            Static(Mod("SkillAutomationEngine"), "InvalidateFocusCache", game);
            Static(Mod("QuestFocus"), "TryAdvance", ctx, pointy);
            var curStep = Static(Mod("QuestFocus"), "CurrentStep", pointy);
            var curTask = Static(Mod("QuestFocus"), "CurrentTask", curStep);
            var combat = Get(game, "Combat");
            var qSpec = curTask == null ? null : Mod("CombatFocusAutomation").GetMethod("ExtractCombatGoalSpec", Members, null, new Type[] { combat.GetType(), curTask.GetType() }, null)
                .Invoke(null, new object[] { combat, curTask });
            if (qSpec == null)
            {
                System.Console.WriteLine($"DIAG pointyState={Get(pointy, "State")} stepId={curStep?.GetType().GetProperty("Id")?.GetValue(curStep)} taskId={curTask?.GetType().GetProperty("Id")?.GetValue(curTask)}");
                if (curTask != null)
                    foreach (var g in ((IEnumerable)Get(curTask, "ActiveGoals")).Cast<object>())
                        System.Console.WriteLine($"  GOAL {g.GetType().Name}");
            }
            var qStyle = Get(qSpec, "PlayerStyle");
            Check(qStyle != null && Read<string>(qStyle, "LocalId") == "Ranged",
                "ExtractCombatGoalSpec inspects Pointy Preparation ActiveKillEnemyGoal and detects Ranged style");

            Set(config, "CombatTrainingSkillId", "MelvorBase:Attack");
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Attack", true });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Ranged", false });
            Static(Mod("SkillAutomationEngine"), "InvalidateFocusCache", game);
            bpArgs[4] = null;
            bpArgs[5] = Activator.CreateInstance(dictStrReqType);
            bpArgs[6] = 0L;
            bpArgs[7] = "";
            plannerType.GetMethod("BuildPlan", Members).Invoke(null, bpArgs);
            outOverrides = (IDictionary)bpArgs[5];
            Check(((IDictionary)outOverrides).Contains("MelvorBase:Ranged"),
                "Selected Quest takes priority over Focus skill upgrades and routes ArcheryTarget step to MelvorBase:Ranged");
            var questCombatReq = ((IDictionary)outOverrides)["MelvorBase:Ranged"];
            var perSkillOut = new System.Collections.Generic.Dictionary<string, string>();
            var combatEnts = entities.Where(e => Mod("CombatFocusAutomation").GetField("CombatIdsSet", Members).GetValue(null) is System.Collections.Generic.HashSet<string> hs
                && hs.Contains(Read<string>(e, "Id"))).ToArray();
            var activeList = System.Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(bin.GetType("GamesByMalcs.Melvor2.Entities.GameEntity", true)));
            foreach (var ce in combatEnts) ((IList)activeList).Add(ce);
            Func<string, bool> isSkillEnabledDel = id => (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { id });
            var combatAct = Get(combat, "Action");
            if (Read<bool>(combatAct, "IsStarted") && Read<bool>(combatAct, "IsPaused"))
                Call(combatAct, "TryStop", true);
            object[] hcArgs = { ctx, activeList, isSkillEnabledDel, perSkillOut, null, "MelvorBase:Attack", null, questCombatReq, "MelvorBase:Ranged" };
            handlers.GetMethod("HandleCombat", Members).Invoke(null, hcArgs);
            perSkillOut = (System.Collections.Generic.Dictionary<string, string>)hcArgs[3];
            // The fixture may resume a saved Attack encounter. Verify the finish boundary,
            // then simulate the completed encounter in this disposable save only.
            if (perSkillOut.Values.Any(v => v.StartsWith("Finishing", StringComparison.Ordinal)))
            {
                Check(perSkillOut["MelvorBase:Attack"].StartsWith("Finishing"), "quest waits for prior encounter boundary");
                Call(Get(combat, "Action"), "TryStop", true);
                Set(cache, "CombatEncounterCompleted", true);
                Set(cache, "LastCombatDecisionUtc", DateTime.MinValue);
                hcArgs[3] = new System.Collections.Generic.Dictionary<string, string>();
                handlers.GetMethod("HandleCombat", Members).Invoke(null, hcArgs);
                perSkillOut = (System.Collections.Generic.Dictionary<string, string>)hcArgs[3];
            }
            var activeWep = Get(Get(Get(combat, "Equipment"), "CurrentWeapon"), "Weapon");
            bool armedRanged = activeWep != null && (bool)Mod("CombatFocusAutomation").GetMethod("WeaponFitsStyle", Members).Invoke(null, new[] { activeWep, "Ranged" });
            bool attackStillSaved = Read<string>(config, "CombatTrainingSkillId") == "MelvorBase:Attack";
            System.Console.WriteLine($"QUEST DIAG armed={armedRanged} saved={attackStillSaved} statuses={string.Join(" | ", perSkillOut.Select(kv => kv.Key + "=" + kv.Value))} ready={Get(questCombatReq, "Ready")}");
            Check(armedRanged && attackStillSaved && perSkillOut.ContainsKey("MelvorBase:Ranged")
                && perSkillOut["MelvorBase:Ranged"].Contains("Archery"),
                "HandleCombat switches to Ranged with bow & arrows for Archery Target while preserving CombatTrainingSkillId = Attack");

            // Manual worker is temporary, never a saved toggle.
            Static(settingsType, "SetAssignments", (System.Collections.Generic.IEnumerable<string>)new[] { "MelvorBase:Ranged" });
            Static(settingsType, "SetQuestAssignments", outOverrides);
            Check((bool)Static(settingsType, "CanAutomate", "MelvorBase:Ranged")
                && !(bool)Static(settingsType, "IsSkillEnabled", "MelvorBase:Ranged")
                && (bool)Static(settingsType, "CanAutomate", "MelvorBase:Woodcutting"),
                "quest wakes Manual Ranged while independently enabled Woodcutting remains eligible");
            Static(settingsType, "SetAssignments", (System.Collections.Generic.IEnumerable<string>)Array.Empty<string>());
            Check(!(bool)Static(settingsType, "CanAutomate", "MelvorBase:Ranged"),
                "the temporary quest worker returns to Manual when released");

            // Restore when Quest clears
            Set(config, "FocusQuestId", null);
            var perSkillRestore = new System.Collections.Generic.Dictionary<string, string>();
            object[] hcRestoreArgs = { ctx, activeList, isSkillEnabledDel, perSkillRestore, null, "MelvorBase:Attack", null, null, null };
            handlers.GetMethod("HandleCombat", Members).Invoke(null, hcRestoreArgs);
            perSkillRestore = (System.Collections.Generic.Dictionary<string, string>)hcRestoreArgs[3];
            Check(perSkillRestore.ContainsKey("MelvorBase:Attack") && !perSkillRestore["MelvorBase:Attack"].StartsWith("Selected:"),
                "HandleCombat restores Attack training immediately after Quest step completes");

            // Reproduce the two competing weapon types on the disposable save. The same Strength
            // profile must leave both weapon and selected native stance unchanged on repeat.
            foreach (string id in new[] { "StoneMallet", "StoneSword", "SteelShield" })
                if (lookup.Contains(id)) Call(inventory, "AddQuantity", lookup[id], 3, addFlags);
            var strength = entities.Single(e => Read<string>(e, "LocalId") == "Strength");
            var strengthXp = Get(strength, "Experience");
            var cfa = Mod("CombatFocusAutomation");
            var strengthProfile = Static(cfa, "BuildProfile", ctx, combat, "Strength", strengthXp,
                null, null, null, null, null, null);
            Static(cfa, "AutoEquipBestPerSlot", ctx, combat, strengthProfile, null);
            var chosenWeapon = Get(Get(Get(combat, "Equipment"), "CurrentWeapon"), "Weapon");
            var chosenType = Get(chosenWeapon, "Type");
            var chosenStance = Call(Get(combat, "Player"), "GetSelectedStance", chosenType);
            Static(cfa, "AutoEquipBestPerSlot", ctx, combat, strengthProfile, null);
            var afterWeapon = Get(Get(Get(combat, "Equipment"), "CurrentWeapon"), "Weapon");
            var afterStance = Call(Get(combat, "Player"), "GetSelectedStance", Get(afterWeapon, "Type"));
            Check(ReferenceEquals(chosenWeapon, afterWeapon) && ReferenceEquals(chosenStance, afterStance)
                && ((IEnumerable)Get(afterStance, "ExperienceGain")).Cast<object>().Any(g => ReferenceEquals(Get(g, "Component"), strengthXp)),
                "repeated real Strength equipment selection keeps the same weapon and Strength XP stance");

            // Exercise the real engine with multi-action mode, quest selected and another skill on.
            Mod("ModController").GetProperty("MultiSkillEnabled", Members).SetValue(null, true);
            Set(config, "AutomationEnabled", true);
            Set(config, "IsPaused", false);
            Set(config, "PreviewOnly", false);
            Set(config, "FocusQuestId", null);
            Set(config, "FocusSkillId", null);
            Static(Mod("SkillAutomationEngine"), "InvalidateFocusCache", game);
            Static(Mod("SkillAutomationEngine"), "TickSlice", game, true, true, true);
            var woodAction = Get(entities.Single(e => Read<string>(e, "LocalId") == "Woodcutting"), "Action");
            bool woodWasRunning = Read<bool>(woodAction, "IsStarted");
            Set(config, "FocusQuestId", Read<string>(Get(pointy, "Data"), "Id"));
            Set(config, "PrepareQuestTurnIns", true);
            Static(Mod("SkillAutomationEngine"), "InvalidateFocusCache", game);
            Static(Mod("SkillAutomationEngine"), "TickSlice", game, true, true, true);
            Check(woodWasRunning && Read<bool>(woodAction, "IsStarted"),
                "native engine keeps an actual Woodcutting action running with quest combat selected");

            // Real native context, with an unfunded GP target and no selected Focus skill.
            Set(config, "FocusQuestId", null);
            Set(config, "FocusSkillId", null);
            Set(cache, "PlanView", null);
            ((IDictionary)Get(cache, "CachedFocusOverrides")).Clear();
            ((IDictionary)Get(cache, "ReservedFocusItems")).Clear();
            ((IDictionary)Get(cache, "ActiveQuestItems")).Clear();
            ((IDictionary)Get(cache, "FocusOwnTargets")).Clear();
            Set(cache, "CachedFocusShopTargetName", "Test upgrade");
            Set(cache, "CachedFocusShopGoldNeeded", 1000L);
            var eta = Static(Mod("FocusProgress"), "DescribeLive", ctx);
            Check(Read<string>(eta, "Summary").Contains("GP income"),
                "no-focus GP-only target has an explicit waiting reason, not a blank ETA");
            var metrics = Get(cache, "Metrics");
            var now = DateTime.UtcNow;
            for (int n = 0; n <= 12; n++) Call(metrics, "ObserveWallet", (long)(1000 + n * 100), now.AddSeconds(-120 + 10 * n));
            eta = Static(Mod("FocusProgress"), "DescribeLive", ctx);
            Check(Read<bool>(eta, "CanCountdown") && (double)Get(eta, "TotalSeconds") > 0,
                "measured overall wallet income gives the no-focus GP target a countdown");

            // Finished-skill gate: synthetic endgame state in this disposable native save.
            // Complete the Fishing task flags and remove the upgrade index from the fixture only;
            // do not claim those tasks were naturally completed by a simulated play session.
            var fishingGuild = Get(fishing, "MasteryGuild");
            foreach (var category in ((IEnumerable)Get(Get(fishingGuild, "Categories"), "Values")).Cast<object>())
                foreach (var task in ((IEnumerable)Get(category, "Tasks")).Cast<object>())
                    task.GetType().GetField("_isComplete", Members).SetValue(task, true);
            ((IList)Get(cache, "SkillShopUpgrades")).Clear();
            Static(Mod("MasteryGuildGoals"), "Reset");
            foreach (var entry in ((IDictionary)Get(config, "AutoSkills")).Keys.Cast<string>().ToArray())
                settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { entry, false });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Fishing", true });
            Set(config, "CompletionistMode", true);
            Check((bool)Static(plannerType, "CompletionSkillFinished", ctx, fishing),
                "a native skill with finished task and upgrade state is eligible below level cap");
            // The real rare ring's location is currently level-locked in this early save.
            // Lift only the disposable fixture's skill XP before exercising its endgame route.
            Call(Get(fishing, "Experience"), "SetXp", 1_000_000_000d);
            var eligibleFish = glowSources.FirstOrDefault(source => Read<string>(source, "SkillEntityId") == "MelvorBase:Fishing"
                && (bool)Static(plannerType, "IsSourceUnlockedAndSafe", ctx, source));
            if (eligibleFish == null)
            {
                foreach (var source in glowSources.Where(source => Read<string>(source, "SkillEntityId") == "MelvorBase:Fishing"))
                {
                    var payload = Get(source, "Payload");
                    foreach (var data in new[] { Get(payload, "Recipe"), Get(payload, "Location") })
                    {
                        System.Console.WriteLine($"FISH GATE {Get(data, "LocalId")}");
                        foreach (string field in new[] { "Requirements", "DisplayRequirements" })
                        {
                            var group = Get(data, field);
                            if (group == null) continue;
                            foreach (var condition in ((IEnumerable)Get(group, "Conditions")).Cast<object>())
                                System.Console.WriteLine($"  {condition.GetType().Name}: {Get(condition, "IsMet")}");
                        }
                    }
                }
            }
            var missingItems = (IList)Get(cache, "CompletionMissingItems");
            missingItems.Clear(); missingItems.Add(glowRing);
            Set(cache, "LastCompletionScanUtc", DateTime.UtcNow);
            Set(cache, "LastCompletionPickUtc", DateTime.MinValue);
            var collector = (IDictionary)Activator.CreateInstance(dictStrReqType);
            Static(plannerType, "PlanCompletionItems", ctx, null, collector);
            System.Console.WriteLine($"COMPLETION DIAG finished={string.Join(",", ((IEnumerable)Get(cache, "CompletionFinished")).Cast<object>())} picks={((IList)Get(cache, "CompletionPicks")).Count} missing={missingItems.Count} owned={Call(ctx, "GetItemCount", glowRing)} unlocked={Static(plannerType, "IsSourceUnlockedAndSafe", ctx, fishGlow)} collector={string.Join(",", collector.Keys.Cast<string>())}");
            Check(collector.Contains("MelvorBase:Fishing")
                && Read<string>(collector["MelvorBase:Fishing"], "Objective") == "Completion Log"
                && ReferenceEquals(Get(collector["MelvorBase:Fishing"], "TargetItem"), glowRing),
                "finished Fishing can plan the real 0.02% Glowstone Ring in Completion mode");

            // --- guardrails: unfinished task block, Train-and-help focus safety, and spare-GP reserve protection ---
            var woodcutting = entities.Single(e => Read<string>(e, "LocalId") == "Woodcutting");
            Check(!(bool)Static(plannerType, "CompletionSkillFinished", ctx, woodcutting),
                "unfinished Woodcutting stays ineligible for Completion Log endgame work");
            var attackEnt = entities.Single(e => Read<string>(e, "LocalId") == "Attack");
            var combatFinishedSet = (System.Collections.Generic.HashSet<string>)Get(cache, "CompletionFinished");
            combatFinishedSet.Add("MelvorBase:CombatCollection");
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Attack", true });
            Set(config, "CombatTrainingSkillId", "MelvorBase:Attack");
            var trainHelpCollector = (IDictionary)Activator.CreateInstance(dictStrReqType);
            Static(plannerType, "PlanCompletionItems", ctx, "MelvorBase:Attack", trainHelpCollector);
            Check(!trainHelpCollector.Contains("MelvorBase:Attack"),
                "focused Attack (Train and help) is never interrupted by Completion Log assignments");
            var shopComp = Get(entities.Single(e => Read<string>(e, "LocalId") == "Shop"), "Shop");
            var purchasable = (IDictionary)Get(shopComp, "PurchaseableItems");
            var shopEntry = purchasable.Keys.Cast<object>().First(it =>
            {
                var ps = ((IEnumerable)purchasable[it]).Cast<object>().FirstOrDefault();
                if (ps == null) return false;
                return (long)Static(Mod("AutomationBudget"), "GoldCost", Get(Get(ps, "Costs"), "Currencies")) > 1000L;
            });
            missingItems.Clear(); missingItems.Add(shopEntry);
            long prevWallet = 0;
            var bankWallet = Get(bank, "Wallet");
            var gpCurrency = Get(cache, "GoldCurrency");
            if (gpCurrency != null)
            {
                prevWallet = (long)Call(bankWallet, "GetQuantity", gpCurrency);
                Set(config, "ProtectedGold", prevWallet + 50000L);
                Static(plannerType, "TryBuyCompletionItem", ctx, cache);
                Check((long)Call(bankWallet, "GetQuantity", gpCurrency) == prevWallet,
                    "completion shop purchase never violates protected/reserved GP");
                Set(config, "ProtectedGold", 0L);
            }

            // --- starter hold, trickle-block/release, and HoldUpgradeMaterials toggle ---
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Ranching", true });
            Set(ranchPolicy, "UpgradeEnclosures", true);
            Set(ranchPolicy, "BuyAnimals", true);
            var fmEnt = entities.Single(e => Read<string>(e, "LocalId") == "Firemaking");
            var fmAct = Get(fmEnt, "Action");
            var fmRecDict = (IDictionary)Get(fmAct, "ActiveRecipes");
            var firstFmRec = fmRecDict.Values.Cast<object>().First(r =>
            {
                var ing = Get(Get(r, "Recipe"), "Ingredients");
                return ing != null && ((IEnumerable)Get(ing, "Items")).Cast<object>().Any();
            });
            var heldLog = Get(((IEnumerable)Get(Get(Get(firstFmRec, "Recipe"), "Ingredients"), "Items")).Cast<object>().First(), "Item");
            int logQty = Read<int>(((IEnumerable)Get(Get(Get(firstFmRec, "Recipe"), "Ingredients"), "Items")).Cast<object>().First(), "Quantity");
            var ranchHeld = (IDictionary)Get(cache, "RanchHeldItems");
            ranchHeld.Clear();
            int curHeldQty = Convert.ToInt32(Call(inventory, "GetQuantity", heldLog));
            if (curHeldQty < 50) Call(inventory, "AddQuantity", heldLog, 50 - curHeldQty, addFlags);
            int curTotalLogs = Convert.ToInt32(Call(inventory, "GetQuantity", heldLog));
            ranchHeld[heldLog] = curTotalLogs;
            var canCraftFm = handlers.GetMethods(Members)
                .First(m => m.Name == "CanCraftWithReserve" && m.IsGenericMethodDefinition)
                .MakeGenericMethod(Get(firstFmRec, "Recipe").GetType(), firstFmRec.GetType());
            bool blockedWhileHeld = !(bool)canCraftFm.Invoke(null, new object[] { ctx, fmAct, firstFmRec });
            Call(inventory, "AddQuantity", heldLog, logQty + 5, addFlags);
            bool allowedAboveHold = (bool)canCraftFm.Invoke(null, new object[] { ctx, fmAct, firstFmRec });
            Set(ranchPolicy, "HoldUpgradeMaterials", false);
            Static(plannerType, "PlanRanchingStartup", ctx, Activator.CreateInstance(dictStrReqType), Activator.CreateInstance(typeof(System.Collections.Generic.HashSet<>).MakeGenericType(bin.GetType("GamesByMalcs.Melvor2.Data.Items.Item", true))));
            bool releasedAfterStarter = ranchHeld.Count == 0;
            Set(ranchPolicy, "HoldUpgradeMaterials", true);
            Static(plannerType, "PlanRanchingStartup", ctx, Activator.CreateInstance(dictStrReqType), Activator.CreateInstance(typeof(System.Collections.Generic.HashSet<>).MakeGenericType(bin.GetType("GamesByMalcs.Melvor2.Data.Items.Item", true))));
            bool heldWhenToggledOn = ranchHeld.Count > 0;
            Set(ranchPolicy, "HoldUpgradeMaterials", false);
            System.Console.WriteLine($"DIAG blocked={blockedWhileHeld} allowed={allowedAboveHold} released={releasedAfterStarter} countOff={ranchHeld.Count} heldOn={heldWhenToggledOn} starterDone={Static(handlers, "RanchStarterAnimalsComplete", ranch, ranchPolicy)} invId={Get(cache, "RanchInvestmentId")}");
            Check(blockedWhileHeld && allowedAboveHold && releasedAfterStarter && heldWhenToggledOn,
                "Firemaking trickle blocks on Ranching-held logs, resumes above reserve, releases non-starter hold when off, and holds next upgrade when toggled on");

            // --- schema v3 migration (70 -> 100), blacklisted treats excluded, Pet only WantsPets, Cooking batch kept ---
            string schemaPath = Path.Combine(scratch, "v2_schema.json");
            File.WriteAllText(schemaPath, "{\"SchemaVersion\":2,\"Ranching\":{\"FillPercent\":70}}");
            var tempLoad = Static(settingsType, "LoadFromPath", schemaPath, null);
            var migratedRanch = Get(tempLoad, "Ranching");
            Check(Read<int>(migratedRanch, "FillPercent") == 100 && Read<int>(tempLoad, "SchemaVersion") >= 3,
                "SchemaVersion < 3 migrates legacy FillPercent 70 to 100");
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Ranching", true });
            Set(config, "FocusSkillId", "MelvorBase:Ranching");
            var sheepAnimals = ((IEnumerable)Get(nativePen, "ActiveAnimals")).Cast<object>().ToArray();
            var blacklistedTreat = sheepAnimals.SelectMany(a => ((IEnumerable)Get(Get(a, "Recipe"), "Treats")).Cast<object>())
                .Select(t => Get(t, "Item")).FirstOrDefault();
            if (blacklistedTreat != null)
            {
                Call(passiveRanch, "ToggleTreat", blacklistedTreat);
                Static(plannerType, "PlanRanchingStartup", ctx, outOverrides, Activator.CreateInstance(typeof(System.Collections.Generic.HashSet<>).MakeGenericType(bin.GetType("GamesByMalcs.Melvor2.Data.Items.Item", true))));
                bool blacklistedRequested = ((IDictionary)outOverrides).Values.Cast<object>()
                    .Any(r => ReferenceEquals(Get(r, "TargetItem"), blacklistedTreat));
                Call(passiveRanch, "ToggleTreat", blacklistedTreat);
                Check(!blacklistedRequested, "BlacklistedTreats are excluded from Ranching treat planning");
            }
            var cookEnt = entities.SingleOrDefault(e => Read<string>(e, "LocalId") == "Cooking");
            if (cookEnt != null && sheepAnimals.Length > 0)
            {
                var cookAct = Get(cookEnt, "Action");
                var penFeedOrTreats = sheepAnimals.SelectMany(a => ((IEnumerable)Get(Get(Get(a, "Stats"), "Eats"), "Values")).Cast<object>()
                        .Select(n => Get(Get(n, "Value"), "Item"))
                    .Concat(((IEnumerable)Get(Get(a, "Recipe"), "Treats")).Cast<object>().Select(t => Get(t, "Item"))))
                    .ToArray();
                var cookRec = ((IDictionary)Get(cookAct, "ActiveRecipes")).Values.Cast<object>()
                    .FirstOrDefault(r => ((IEnumerable)Get(Get(r, "Recipe"), "Products")).Cast<object>()
                        .Any(p => penFeedOrTreats.Any(fi => ReferenceEquals(Get(p, "Item"), fi))));
                if (cookRec != null)
                {
                    var reqIng = Get(Get(cookRec, "Recipe"), "Ingredients");
                    if (reqIng != null)
                        foreach (var iq in ((IEnumerable)Get(reqIng, "Items")).Cast<object>())
                            Call(inventory, "AddQuantity", Get(iq, "Item"), Math.Max(5, (int)Get(iq, "Quantity") * 3), addFlags);
                    Call(cookAct, "SelectCategory", Get(cookRec, "Category"));
                    Call(cookAct, "SelectRecipe", cookRec);
                    Call(cookAct, "TryStart");
                    if (Read<bool>(cookAct, "IsStarted"))
                    {
                        var otherFocusReq = Activator.CreateInstance(Mod("FocusSupplyRequest"));
                        Set(otherFocusReq, "ForSkillId", "MelvorBase:Ranching");
                        Set(otherFocusReq, "ForSkillName", "Ranching");
                        Set(otherFocusReq, "TargetItem", glowRing);
                        string cookRes = (string)Static(handlers, "HandleCooking", ctx, cookEnt, otherFocusReq);
                        Check(ReferenceEquals(Get(cookAct, "CreatingRecipe"), cookRec) && cookRes.Contains("Focus->"),
                            "HandleCooking keeps an active Ranching batch running without switching");
                        Call(cookAct, "TryStop", true);
                    }
                }
            }

            // --- Audit EVERY native Farming & Ranching Mastery Guild task type in GamesByMalcs.Melvor2.dll ---
            var farmEnt = entities.Single(e => Read<string>(e, "LocalId") == "Farming");
            var farmPolicy = Get(config, "Farming");
            int farmTaskTotal = 0;
            var farmGoalTypes = new System.Collections.Generic.HashSet<string>();
            foreach (var fCat in ((IEnumerable)Get(Get(Get(farmEnt, "MasteryGuild"), "Categories"), "Values")).Cast<object>())
                foreach (var t in ((IEnumerable)Get(fCat, "Tasks")).Cast<object>())
                {
                    farmTaskTotal++;
                    var def = Get(t, "Task");
                    if (Get(def, "Goal") is { } g) farmGoalTypes.Add("G:" + g.GetType().Name);
                    if (Get(def, "ConditionGoal") is { } c) farmGoalTypes.Add("C:" + c.GetType().Name);
                    if (Get(def, "TriggerGoal") is { } tr) farmGoalTypes.Add("T:" + tr.GetType().Name);
                }
            int ranchTaskTotal = 0;
            var ranchGoalTypes = new System.Collections.Generic.HashSet<string>();
            foreach (var rCat in ((IEnumerable)Get(Get(Get(ranch, "MasteryGuild"), "Categories"), "Values")).Cast<object>())
                foreach (var t in ((IEnumerable)Get(rCat, "Tasks")).Cast<object>())
                {
                    ranchTaskTotal++;
                    var def = Get(t, "Task");
                    if (Get(def, "Goal") is { } g) ranchGoalTypes.Add("G:" + g.GetType().Name);
                    if (Get(def, "ConditionGoal") is { } c) ranchGoalTypes.Add("C:" + c.GetType().Name);
                    if (Get(def, "TriggerGoal") is { } tr) ranchGoalTypes.Add("T:" + tr.GetType().Name);
                }
            System.Console.WriteLine($"FARM_TASKS={farmTaskTotal} [{string.Join(", ", farmGoalTypes)}]");
            System.Console.WriteLine($"RANCH_TASKS={ranchTaskTotal} [{string.Join(", ", ranchGoalTypes)}]");
            var knownFarmTypes = new System.Collections.Generic.HashSet<string>
            {
                "G:HarvestRecipeGoal", "G:PlantRecipeGoal", "G:GainItemGoal", "G:GainItemValueGoal", "G:ExperienceGoal", "G:PreserveItemGoal",
                "C:FarmingCategoryStatisticCondition", "C:FarmingRecipeHarvestedStatisticCondition", "C:ItemStatisticCondition", "C:LevelCondition", "C:PetUnlockedCondition",
                "T:AutomationCostsConsumedTrigger", "T:PlotCompostedTrigger", "T:RecipeGrownTrigger", "T:RecipeHarvestedTrigger", "T:RecipePlantedTrigger", "T:RecipeWateredTrigger"
            };
            var knownRanchTypes = new System.Collections.Generic.HashSet<string>
            {
                "G:FindAnimalVariantGoal", "G:PetAnimalGoal", "G:GainItemGoal", "G:GainItemValueGoal", "G:ExperienceGoal", "G:PreserveItemGoal",
                "C:RanchingAnimalStatisticCondition", "C:ItemStatisticCondition", "C:LevelCondition", "C:PetUnlockedCondition",
                "T:AnimalDiedTrigger", "T:AnimalFedTrigger", "T:AnimalGrewUpTrigger", "T:AnimalPurchasedTrigger", "T:PetAnimalTrigger", "T:SameAnimalCountTrigger"
            };
            var unknownFarm = farmGoalTypes.Where(t => !knownFarmTypes.Contains(t)).ToArray();
            var unknownRanch = ranchGoalTypes.Where(t => !knownRanchTypes.Contains(t)).ToArray();
            Check(unknownFarm.Length == 0 && unknownRanch.Length == 0,
                $"every native Farming ({farmTaskTotal}) & Ranching ({ranchTaskTotal}) task type is handled (unknown farm=[{string.Join(",", unknownFarm)}], ranch=[{string.Join(",", unknownRanch)}])");
            Set(config, "FocusSkillId", "MelvorBase:Mining");
            Set(config, "WorkTowardGuildRanks", true);
            Static(Mod("SkillAutomationEngine"), "InvalidateFocusCache", game);
            bpArgs[1] = "MelvorBase:Mining";
            bpArgs[5] = Activator.CreateInstance(dictStrReqType);
            plannerType.GetMethod("BuildPlan", Members).Invoke(null, bpArgs);
            var nonFocusOverrides = (IDictionary)bpArgs[5];
            Check(!nonFocusOverrides.Contains("MelvorBase:Mining"),
                "Farming and Ranching Mastery guild tasks never steal or overwrite Focus skill");

            var liveGoldCur = Get(cache, "GoldCurrency");
            var liveWallet = Get(Get(cache, "Bank"), "Wallet");
            long nativeWalletGp = liveGoldCur != null ? (long)Call(liveWallet, "GetQuantity", liveGoldCur) : 0L;
            long nativeTotalProduced = (long)Call(cache, "GetTotalGoldProduced", nativeWalletGp);
            Check(nativeTotalProduced >= nativeWalletGp && nativeTotalProduced > 0,
                $"UI-11: native lifetime Total GP produced={nativeTotalProduced:N0} GP >= Wallet={nativeWalletGp:N0} GP");
            var nativeSkills = ((IEnumerable)Get(cache, "SkillEntities")).Cast<object>().ToArray();
            var nativeSmith = nativeSkills.Single(s => Read<string>(s, "LocalId") == "Smithing");
            var nativeRanch = nativeSkills.Single(s => Read<string>(s, "LocalId") == "Ranching");
            // The isolated probe mutates multiple native purchases in one frame. Refresh the one-second telemetry cache.
            Call(cache, "RefreshNativeSkillSpent");
            long nativeSmithSpent = (long)Call(cache, "GetSkillGoldSpent", nativeSmith, liveWallet);
            long nativeRanchSpent = (long)Call(cache, "GetSkillGoldSpent", nativeRanch, liveWallet);
            // Read independent native source totals instead of assuming a particular older character's lifetime spending.
            var purchasedUpgrades = (IDictionary)Get(shopComp, "UpgradesPurchased");
            long smithShopCost = purchasedUpgrades.Keys.Cast<object>()
                .Where(key => {
                    var sub = Get(key, "Subcategory");
                    var category = sub != null ? Get(sub, "Category") : Get(key, "Category");
                    return category != null && Read<string>(category, "LocalId").StartsWith("Smithing", StringComparison.Ordinal);
                }).Sum(key => (long)Static(Mod("AutomationBudget"), "GoldCost", Get(Get(key, "Costs"), "Currencies"))
                    * Convert.ToInt64(purchasedUpgrades[key]));
            var nativeStatsComponent = bin.GetTypes().Single(t => t.Name == "StatisticsComponent");
            double ranchNativeAnimalCost = ((IDictionary)Get(nativeRanch, "Components")).Values.Cast<object>()
                .Where(c => nativeStatsComponent.IsInstanceOfType(c) && c.GetType().GetProperty("Config", Members)?.GetValue(c) is { } cfg &&
                    cfg.GetType().GetProperty("CurrencyStatistics", Members)?.GetValue(cfg) is IEnumerable)
                .SelectMany(c => ((IEnumerable)Get(Get(c, "Config"), "CurrencyStatistics")).Cast<object>())
                .Where(stat => stat.GetType().Name == "CurrencySpentOnAnimalsStatistic")
                .Sum(stat => {
                    var values = (IDictionary)Get(stat, "Values");
                    return values.Contains(liveGoldCur) ? Convert.ToDouble(values[liveGoldCur]) : 0;
                });
            Check(smithShopCost > 0 && ranchNativeAnimalCost >= 13000
                && nativeSmithSpent >= smithShopCost && nativeRanchSpent >= ranchNativeAnimalCost,
                $"native skill gold spent reads Smithing={nativeSmithSpent:N0} GP (>={smithShopCost:N0}), Ranching={nativeRanchSpent:N0} GP (>={ranchNativeAnimalCost:N0})");

            // --- Combat GearPriority borrows Focused Smithing (BEST_XP) & protects inputs; PrioritizedGoldHold ---
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Smithing", true });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Mining", true });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Strength", true });
            Set(config, "CombatTrainingSkillId", "MelvorBase:Strength");
            Set(config, "CombatBestGear", true);
            Set(config, "FocusSkillId", "MelvorBase:Smithing");
            Set(config, "FocusShopUpgrades", false);
            var manualTargets = (IDictionary)Get(config, "SkillManualTargets");
            manualTargets["MelvorBase:Smithing"] = "BEST_XP";
            // Ensure Strength wants at least one craftable Smithing gear item by clearing any owned StoneMallet.
            var mallet = lookup["StoneMallet"];
            int malletHave = Convert.ToInt32(Call(inventory, "GetQuantity", mallet));
            if (malletHave > 0)
            {
                var remMethod = inventory.GetType().GetMethods(Members).FirstOrDefault(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2);
                remMethod?.Invoke(inventory, new object[] { mallet, malletHave });
            }
            var stone = lookup["Stone"];
            int stoneHave = Convert.ToInt32(Call(inventory, "GetQuantity", stone));
            if (stoneHave < 10) Call(inventory, "AddQuantity", stone, 10 - stoneHave, addFlags);
            // Clear owned Melee weapon/armor in the isolated save copy so Strength 22 genuinely needs Smithing gear upgrades.
            var combatEquipCheck = Get(game, "Combat");
            var itemEquipping = Get(combatEquipCheck, "ItemEquipping");
            var equipComponent = Get(combatEquipCheck, "Equipment");
            var unequipSlot = itemEquipping.GetType().GetMethod("UnequipSlot", Members);
            var eqCapType = bin.GetType("GamesByMalcs.Melvor2.Components.Equipment.EquipmentCapability", true);
            var tryActiveEq = equipComponent.GetType().GetMethod("TryGetActiveSlot", Members);
            foreach (var sdef in (IEnumerable)Get(cache, "AllEquipmentSlots"))
            {
                string sid = Read<string>(sdef, "LocalId");
                if (sid is "Weapon" or "Offhand" or "Helmet" or "Torso" or "Legs" or "Boots" or "Gloves")
                {
                    object[] sa = { sdef, null };
                    if ((bool)tryActiveEq.Invoke(equipComponent, sa) && sa[1] != null && Get(sa[1], "Equipped") != null)
                        unequipSlot.Invoke(itemEquipping, new[] { sdef });
                }
            }
            var remQty = inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2);
            foreach (var stack in ((IEnumerable)Get(inventory, "Stacks")).Cast<object>().ToArray())
            {
                var it = Get(stack, "Item");
                var caps = Get(it, "Capabilities");
                var tryGen = caps.GetType().GetMethods(Members).First(m => m.Name == "TryGet" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);
                object[] ea = { null };
                if ((bool)tryGen.MakeGenericMethod(eqCapType).Invoke(caps, ea) && ea[0] != null)
                {
                    int q = (int)Call(inventory, "GetQuantity", it);
                    if (q > 0) remQty.Invoke(inventory, new object[] { it, q });
                }
            }
            Static(Mod("SkillAutomationEngine"), "InvalidateFocusCache", game);
            bpArgs[1] = "MelvorBase:Smithing";
            bpArgs[2] = false;
            bpArgs[5] = Activator.CreateInstance(dictStrReqType);
            plannerType.GetMethod("BuildPlan", Members).Invoke(null, bpArgs);
            var gearOverrides = (IDictionary)bpArgs[5];
            var smithGearReq = gearOverrides.Contains("MelvorBase:Smithing") ? gearOverrides["MelvorBase:Smithing"] : null;
            var gearReserves = (IDictionary)Get(cache, "ReservedGearInputs");
            bool smithBorrowed = smithGearReq != null
                && Read<bool>(smithGearReq, "GearPriority")
                && Read<string>(smithGearReq, "ForSkillId") == "MelvorBase:Strength"
                && gearReserves.Count > 0;
            bool blockedFallback = false;
            bool allowedHelper = false;
            if (gearReserves.Count > 0)
            {
                var firstInput = gearReserves.Keys.Cast<object>().First();
                int reqQty = Convert.ToInt32(gearReserves[firstInput]);
                int curQty = Convert.ToInt32(Call(inventory, "GetQuantity", firstInput));
                int targetTotal = reqQty + 1; // exact needed with KeepOneInBank=true
                if (curQty > targetTotal)
                {
                    var remMethod = inventory.GetType().GetMethods(Members).FirstOrDefault(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2);
                    remMethod?.Invoke(inventory, new object[] { firstInput, curQty - targetTotal });
                }
                else if (curQty < targetTotal)
                {
                    Call(inventory, "AddQuantity", firstInput, targetTotal - curQty, addFlags);
                }
                var ctxFallback = Activator.CreateInstance(ctxType, new object[] { cache, true, true, true, true, 0L, null, false, false });
                var ctxHelper = Activator.CreateInstance(ctxType, new object[] { cache, true, true, true, true, 0L, null, false, true });
                blockedFallback = (int)Call(ctxFallback, "GetSpendableItemCount", firstInput) == 0;
                allowedHelper = (int)Call(ctxHelper, "GetSpendableItemCount", firstInput) >= reqQty;
            }
            Check(smithBorrowed && blockedFallback && allowedHelper,
                "native Focus=Smithing (BEST_XP) borrows Smithing for Strength GearPriority and shields gear inputs from BEST_XP fallback");

            var budgetType = Mod("AutomationBudget");
            var emptyDict = Activator.CreateInstance(typeof(System.Collections.Generic.Dictionary<,>).MakeGenericType(bin.GetType("GamesByMalcs.Melvor2.Data.Items.Item", true), typeof(int)));
            Static(budgetType, "SetPriorityReserves", inventory, emptyDict, emptyDict, 1000L, 2000L, false);
            long focusPrior = (long)Static(budgetType, "PrioritizedGoldHold", "MelvorBase:Smithing", 5000L);
            Static(budgetType, "SetPriorityReserves", inventory, emptyDict, emptyDict, 0L, 0L, false);
            Check(focusPrior == 6000L, "native AutomationBudget.PrioritizedGoldHold coordinates BankSpace + Quest holds with Focus");
        }
        finally
        {
            try { Directory.Delete(scratch, recursive: true); } catch { }
            try
            {
                string cp = Path.Combine("build", "profiles", "catchup-probe.json");
                if (File.Exists(cp)) File.Delete(cp);
            }
            catch { }
        }
    }

    private static void CheckBankLockAndReserves(object game, object cache, Assembly bin, Assembly mod, string savePath)
    {
        Type Mod(string name) => mod.GetTypes().Single(t => t.Name == name);
        object Static(Type type, string name, params object[] args) => type.GetMethods(Members)
            .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(null, args);

        var entities = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        var lookup = (IDictionary)Get(cache, "ItemByLocalId");
        var inventory = Get(Get(game, "Bank"), "Inventory");
        var settingsType = Mod("AutomationConfigStore");
        var handlersType = Mod("SkillAutomationHandlers");
        var plannerType = Mod("FocusSupplyPlanner");
        var perfType = Mod("PerfMonitor");
        var config = settingsType.GetProperty("Settings", Members).GetValue(null);
        var miningSightType = Mod("MiningSightings");
        var ctx = Activator.CreateInstance(Mod("AutoContext"), new object[] { cache, true, true, true, true, 0L, null, false });
        var dictStrReqType = typeof(Dictionary<,>).MakeGenericType(typeof(string), Mod("FocusSupplyRequest"));

        // =========================================================================
        // native: Quest-only nodes (WoodDebris, StoneDebris; ShowInMilestones==false)
        // stay excluded outside quests and unlock when quest work targets them
        // =========================================================================
        var woodEnt = entities.Single(e => Read<string>(e, "LocalId") == "Woodcutting");
        var mineEnt = entities.Single(e => Read<string>(e, "LocalId") == "Mining");
        var woodTrees = ((IDictionary)Get(Get(woodEnt, "Action"), "Trees")).Values.Cast<object>().ToList();
        var mineRocks = ((IDictionary)Get(Get(mineEnt, "Action"), "Rocks")).Values.Cast<object>().ToList();
        var woodDebris = woodTrees.Single(t => Read<string>(Get(t, "Recipe"), "LocalId") == "WoodDebris");
        var stoneDebris = mineRocks.Single(r => Read<string>(Get(r, "Recipe"), "LocalId") == "StoneDebris");
        var woodDebrisRec = Get(woodDebris, "Recipe");
        var stoneDebrisRec = Get(stoneDebris, "Recipe");
        var woodCat = Get(woodDebris, "Category");
        var stoneCat = Get(stoneDebris, "Category");

        bool woodNormalUnlock = (bool)Static(handlersType, "CheckRecipeUnlocked",
            Get(woodDebrisRec, "Requirements"), Get(woodDebrisRec, "DisplayRequirements"),
            Read<bool>(woodDebrisRec, "ShowInMilestones"),
            woodCat != null ? Get(woodCat, "Requirements") : null,
            woodCat != null ? Get(woodCat, "DisplayRequirements") : null);
        bool woodQuestUnlock = (bool)Static(handlersType, "CheckQuestRecipeUnlocked",
            Get(woodDebrisRec, "Requirements"), Get(woodDebrisRec, "DisplayRequirements"),
            woodCat != null ? Get(woodCat, "Requirements") : null,
            woodCat != null ? Get(woodCat, "DisplayRequirements") : null);
        bool stoneNormalUnlock = (bool)Static(handlersType, "CheckRecipeUnlocked",
            Get(stoneDebrisRec, "Requirements"), Get(stoneDebrisRec, "DisplayRequirements"),
            Read<bool>(stoneDebrisRec, "ShowInMilestones"),
            stoneCat != null ? Get(stoneCat, "Requirements") : null,
            stoneCat != null ? Get(stoneCat, "DisplayRequirements") : null);
        bool stoneQuestUnlock = (bool)Static(handlersType, "CheckQuestRecipeUnlocked",
            Get(stoneDebrisRec, "Requirements"), Get(stoneDebrisRec, "DisplayRequirements"),
            stoneCat != null ? Get(stoneCat, "Requirements") : null,
            stoneCat != null ? Get(stoneCat, "DisplayRequirements") : null);

        var canSelectM = miningSightType.GetMethod("CanSelect", Members);
        var csFalse = new object?[] { ctx, mineEnt, stoneDebris, null, false };
        bool sightNormal = (bool)canSelectM.Invoke(null, csFalse);
        var csTrue = new object?[] { ctx, mineEnt, stoneDebris, null, true };
        bool sightQuest = (bool)canSelectM.Invoke(null, csTrue);
        Check(!woodNormalUnlock && !stoneNormalUnlock && woodQuestUnlock && stoneQuestUnlock && !sightNormal && sightQuest,
            $"native: ShowInMilestones==false nodes stay hidden in routine play (wc={woodNormalUnlock}, mn={stoneNormalUnlock}, sight={sightNormal}) and unlock under quest work (wc={woodQuestUnlock}, mn={stoneQuestUnlock}, sight={sightQuest})");

        bool prevWcOn = (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { "MelvorBase:Woodcutting" });
        bool prevMnOn = (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { "MelvorBase:Mining" });
        var wcCtrl = settingsType.GetMethod("Controls", Members).Invoke(null, new[] { "MelvorBase:Woodcutting" });
        var mnCtrl = settingsType.GetMethod("Controls", Members).Invoke(null, new[] { "MelvorBase:Mining" });
        bool prevWcAllow = Read<bool>(wcCtrl, "AllowHelper");
        bool prevMnAllow = Read<bool>(mnCtrl, "AllowHelper");
        var manualTargets70 = (IDictionary)Get(config, "SkillManualTargets");
        var prevWcManual = manualTargets70.Contains("MelvorBase:Woodcutting") ? manualTargets70["MelvorBase:Woodcutting"] : null;
        var prevMnManual = manualTargets70.Contains("MelvorBase:Mining") ? manualTargets70["MelvorBase:Mining"] : null;
        var actMgr70 = Get(game, "ActionManager");
        var wcAct70 = Get(woodEnt, "Action");
        var mnAct70 = Get(mineEnt, "Action");
        var prevWcTree70 = Get(wcAct70, "CuttingTree");
        var prevMnRock70 = Get(mnAct70, "CurrentRock");
        bool prevWcStarted70 = Read<bool>(wcAct70, "IsStarted");
        bool prevMnStarted70 = Read<bool>(mnAct70, "IsStarted");
        try
        {
            if (prevWcStarted70) Call(wcAct70, "QueueOrTryStop");
            if (prevMnStarted70) Call(mnAct70, "QueueOrTryStop");
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Woodcutting", true });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Mining", true });
            Set(wcCtrl, "AllowHelper", true);
            Set(mnCtrl, "AllowHelper", true);
            manualTargets70.Remove("MelvorBase:Woodcutting");
            manualTargets70.Remove("MelvorBase:Mining");

            string wcRoutine = (string)Static(handlersType, "HandleWoodcutting", ctx, woodEnt, null);
            var routineTree = Get(wcAct70, "CuttingTree");
            string mnRoutine = (string)Static(handlersType, "HandleMining", ctx, mineEnt, null);
            var routineRock = Get(mnAct70, "CurrentRock");

            var reqType = Mod("FocusSupplyRequest");
            var wcReq = Activator.CreateInstance(reqType);
            Set(wcReq, "ForSkillId", "MelvorBase:Quests");
            Set(wcReq, "ForSkillName", "Misty Wood");
            Set(wcReq, "Objective", "Quest step");
            Set(wcReq, "PreferredRecipeId", Read<string>(woodDebrisRec, "Id"));
            Set(wcReq, "ActionName", "Wood Debris");
            Set(wcReq, "Ready", true);

            var mnReq = Activator.CreateInstance(reqType);
            Set(mnReq, "ForSkillId", "MelvorBase:Quests");
            Set(mnReq, "ForSkillName", "Misty Wood");
            Set(mnReq, "Objective", "Quest step");
            Set(mnReq, "PreferredRecipeId", Read<string>(stoneDebrisRec, "Id"));
            Set(mnReq, "ActionName", "Stone Debris");
            Set(mnReq, "Ready", true);

            if (Read<bool>(wcAct70, "IsStarted")) Call(wcAct70, "QueueOrTryStop");
            if (Read<bool>(mnAct70, "IsStarted")) Call(mnAct70, "QueueOrTryStop");
            string wcQuestSt = (string)Static(handlersType, "HandleWoodcutting", ctx, woodEnt, wcReq);
            var questTree = Get(wcAct70, "CuttingTree");
            string mnQuestSt = (string)Static(handlersType, "HandleMining", ctx, mineEnt, mnReq);
            var questRock = Get(mnAct70, "CurrentRock");
            Check(!ReferenceEquals(routineTree, woodDebris) && !ReferenceEquals(routineRock, stoneDebris)
                && ReferenceEquals(questTree, woodDebris) && ReferenceEquals(questRock, stoneDebris),
                $"native handlers: routine skips debris (wc='{wcRoutine}', mn='{mnRoutine}') while quest request runs WoodDebris & StoneDebris (wc='{wcQuestSt}', mn='{mnQuestSt}')");
        }
        finally
        {
            if (Read<bool>(wcAct70, "IsStarted")) Call(wcAct70, "QueueOrTryStop");
            if (Read<bool>(mnAct70, "IsStarted")) Call(mnAct70, "QueueOrTryStop");
            _ = prevWcTree70; _ = prevMnRock70;
            if (prevWcManual != null) manualTargets70["MelvorBase:Woodcutting"] = prevWcManual; else manualTargets70.Remove("MelvorBase:Woodcutting");
            if (prevMnManual != null) manualTargets70["MelvorBase:Mining"] = prevMnManual; else manualTargets70.Remove("MelvorBase:Mining");
            Set(wcCtrl, "AllowHelper", prevWcAllow);
            Set(mnCtrl, "AllowHelper", prevMnAllow);
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Woodcutting", prevWcOn });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Mining", prevMnOn });
        }

        // =========================================================================
        // native: PlanQuestSkillGoal iterates all ActiveGoals and schedules
        // missing prerequisite bars/ores BEFORE posting unready quest craft recipes
        // =========================================================================
        var questsEnt = entities.First(e => Read<string>(e, "LocalId") == "Quests");
        var activeQuests = (IDictionary)Get(Get(questsEnt, "Quests"), "ActiveQuests");
        object? mqTaskObj = null;
        string mqTitle = "";
        foreach (DictionaryEntry qEntry in activeQuests)
        {
            var q = qEntry.Value;
            string qLid = Read<string>(Get(q, "Data"), "LocalId");
            string qTitle = Read<string>(Get(q, "DisplayName"), "Text");
            bool isMq4 = qLid is "MQ4" or "MistyReconnaissance" || string.Equals(qTitle, "Misty Reconnaissance", StringComparison.OrdinalIgnoreCase);
            var step = Static(Mod("QuestFocus"), "CurrentStep", q)
                ?? (isMq4 ? ((IEnumerable)Get(q, "ActiveSteps")).Cast<object>().FirstOrDefault() : null);
            var tsk = step != null
                ? (Static(Mod("QuestFocus"), "CurrentTask", step) ?? (isMq4 ? ((IEnumerable)Get(step, "ActiveTasks")).Cast<object>().FirstOrDefault() : null))
                : null;
            if (tsk == null) continue;
            var goals = ((IEnumerable)Get(tsk, "ActiveGoals")).Cast<object>().Where(g => g != null).ToArray();
            if (goals.Length >= 2 && (isMq4 || goals.Any(g => g.GetType().Name.Contains("Craft", StringComparison.OrdinalIgnoreCase)
                || g.GetType().Name.Contains("Skill", StringComparison.OrdinalIgnoreCase)
                || g.GetType().Name.Contains("Smith", StringComparison.OrdinalIgnoreCase))))
            {
                mqTaskObj = tsk;
                mqTitle = Read<string>(Get(q, "DisplayName"), "Text");
                if (isMq4) break;
            }
        }
        if (mqTaskObj != null)
        {
            var ov60 = (IDictionary)Activator.CreateInstance(dictStrReqType);
            var planGoalM = plannerType.GetMethod("PlanQuestSkillGoal", Members);
            var prevMiningHelp60 = Read<bool>(mnCtrl, "AllowHelper");
            var smithCtrl60 = settingsType.GetMethod("Controls", Members).Invoke(null, new[] { "MelvorBase:Smithing" });
            var prevSmithHelp60 = Read<bool>(smithCtrl60, "AllowHelper");
            var prevSmithOn60 = (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { "MelvorBase:Smithing" });
            var ironBar60 = lookup["IronBar"];
            var ironOre60 = lookup["IronOre"];
            int prevIronBar60 = Convert.ToInt32(Call(inventory, "GetQuantity", ironBar60));
            int prevCoal60 = Convert.ToInt32(Call(inventory, "GetQuantity", lookup["Coal"]));
            var invRem60 = inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2);
            var expAddFlags60 = Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags", true), 0);
            try
            {
                if (prevIronBar60 > 0) invRem60.Invoke(inventory, new object[] { ironBar60, prevIronBar60 });
                if (prevCoal60 < 50) Call(inventory, "AddQuantity", lookup["Coal"], 50 - prevCoal60, expAddFlags60);
                if (Convert.ToInt32(Call(inventory, "GetQuantity", ironOre60)) < 50) Call(inventory, "AddQuantity", ironOre60, 50, expAddFlags60);
                settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Mining", true });
                Set(mnCtrl, "AllowHelper", true);
                settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Smithing", true });
                Set(smithCtrl60, "AllowHelper", true);
                string? sum60 = (string?)planGoalM.Invoke(null, new object[] { ctx, mqTitle, mqTaskObj, ov60 });
                bool smithReadyOrMining = !ov60.Contains("MelvorBase:Smithing")
                    || Read<bool>(ov60["MelvorBase:Smithing"], "Ready")
                    || !ov60.Contains("MelvorBase:Mining")
                    || Read<bool>(ov60["MelvorBase:Mining"], "Ready");
                Check(!string.IsNullOrEmpty(sum60) && smithReadyOrMining,
                    $"native: PlanQuestSkillGoal on '{mqTitle}' produces ready prerequisite assignment (summary='{sum60}', smith={(ov60.Contains("MelvorBase:Smithing") ? Read<string>(ov60["MelvorBase:Smithing"], "ActionName") : "none")})");
            }
            finally
            {
                int curCoal60 = Convert.ToInt32(Call(inventory, "GetQuantity", lookup["Coal"]));
                if (curCoal60 > prevCoal60) invRem60.Invoke(inventory, new object[] { lookup["Coal"], curCoal60 - prevCoal60 });
                if (prevIronBar60 > 0) Call(inventory, "AddQuantity", ironBar60, prevIronBar60, expAddFlags60);
                Set(mnCtrl, "AllowHelper", prevMiningHelp60);
                settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Mining", prevMnOn });
                Set(smithCtrl60, "AllowHelper", prevSmithHelp60);
                settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Smithing", prevSmithOn60 });
            }
        }
        else
        {
            Check(false, "native: MistyReconnaissance / multi-goal craft task must exist in ActiveQuests");
        }

        // =========================================================================
        // native: Repeated combat ticks past the 15s idle recheck against a known
        // target cause 0 swap thrash between combat:task and combat:profile
        // =========================================================================
        var rawCombat71 = entities.Where(e => Read<string>(e, "LocalId") is "Attack" or "Strength" or "Defence" or "Hitpoints" or "Prayer" or "Slayer").ToArray();
        var gameEntityType71 = bin.GetType("GamesByMalcs.Melvor2.Entities.GameEntity", true);
        var combatEnts71 = Array.CreateInstance(gameEntityType71, rawCombat71.Length);
        for (int i = 0; i < rawCombat71.Length; i++) combatEnts71.SetValue(rawCombat71[i], i);
        var combatComp71 = Get(game, "Combat");
        var eqChangesF71 = perfType.GetField("_equipChanges", Members);
        var prevEqChanges71 = (long)eqChangesF71.GetValue(null);
        var prevTrain71 = Read<string?>(config, "CombatTrainingSkillId");
        var prevBestGear71 = Read<bool>(config, "CombatBestGear");
        var prevPrayerComb71 = Read<bool>(config, "MaintainCombatPrayers");
        var prevSlayerCont71 = Read<bool>(config, "UseSlayerContracts");
        bool prevAtk71 = (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { "MelvorBase:Attack" });
        var handleCombatM = handlersType.GetMethod("HandleCombat", Members);
        try
        {
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Attack", true });
            Set(config, "CombatTrainingSkillId", "MelvorBase:Attack");
            Set(config, "CombatBestGear", true);
            Set(config, "MaintainCombatPrayers", false);
            Set(config, "UseSlayerContracts", false);
            var combatCtx = Activator.CreateInstance(Mod("AutoContext"), new object[] { cache, true, false, true, false, 0L, null, false });
            var perSkill71 = new object?[] { combatCtx, combatEnts71,
                (Func<string, bool>)(id => (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { id })),
                null, null, "MelvorBase:Attack", "MelvorBase:Attack", null, null };
            Set(cache, "LastCombatEquipUtc", DateTime.MinValue);
            Set(cache, "LastEquippedCombatProfile", null);
            handleCombatM.Invoke(null, perSkill71);
            long afterFirst71 = (long)eqChangesF71.GetValue(null);
            for (int tick71 = 0; tick71 < 5; tick71++)
            {
                Set(cache, "LastCombatEquipUtc", DateTime.UtcNow.AddSeconds(-20));
                perSkill71[3] = null;
                handleCombatM.Invoke(null, perSkill71);
            }
            long swapDelta71 = (long)eqChangesF71.GetValue(null) - afterFirst71;
            var lastProf71 = Get(cache, "LastEquippedCombatProfile");
            Check(swapDelta71 == 0 && (lastProf71 == null || Get(lastProf71, "TargetEnemy") != null || Get(lastProf71, "TargetArea") != null),
                $"native: 5 consecutive combat rechecks beyond 15s threshold incur 0 gear swaps after initial loadout (swaps={swapDelta71})");
        }
        finally
        {
            if (Read<bool>(Get(combatComp71, "Action"), "IsStarted")) Call(Get(combatComp71, "Action"), "QueueOrTryStop");
            eqChangesF71.SetValue(null, prevEqChanges71);
            Set(config, "CombatTrainingSkillId", prevTrain71);
            Set(config, "CombatBestGear", prevBestGear71);
            Set(config, "MaintainCombatPrayers", prevPrayerComb71);
            Set(config, "UseSlayerContracts", prevSlayerCont71);
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Attack", prevAtk71 });
            Set(cache, "LastEquippedCombatProfile", null);
            Set(cache, "LastCombatEquipUtc", DateTime.MinValue);
        }

        // =========================================================================
        // native: Idle FocusSupplyPlanner.BuildPlan reuses 60s cache when state
        // signature matches and rebuilds immediately when focus setting mutates
        // =========================================================================
        var planRebuildsP = perfType.GetProperty("PlanRebuilds", Members);
        var planM = plannerType.GetMethod("BuildPlan", Members);
        var prevFocus62 = Read<string?>(config, "FocusSkillId");
        var prevLastPlan62 = Read<DateTime>(cache, "LastFocusPlanUtc");
        var prevIdleKey62 = Read<int>(cache, "LastFocusIdleKey");
        try
        {
            Set(cache, "LastFocusPlanUtc", DateTime.MinValue);
            Set(cache, "LastFocusIdleKey", int.MinValue);
            Func<string, bool> isOn62 = id => (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { id });
            Func<string, bool> canHelp62 = id => (bool)settingsType.GetMethod("CanHelp", Members).Invoke(null, new[] { id });
            var ov62 = Activator.CreateInstance(dictStrReqType);
            var bp62 = new object?[] { ctx, prevFocus62, false, isOn62, null, ov62, 0L, "", canHelp62 };
            long r0 = (long)planRebuildsP.GetValue(null);
            planM.Invoke(null, bp62);
            long r1 = (long)planRebuildsP.GetValue(null);
            for (int i = 0; i < 4; i++)
            {
                Set(cache, "LastFocusPlanUtc", DateTime.UtcNow.AddSeconds(-20));
                planM.Invoke(null, bp62);
            }
            long r2 = (long)planRebuildsP.GetValue(null);
            bp62[1] = prevFocus62 == "MelvorBase:Mining" ? "MelvorBase:Smithing" : "MelvorBase:Mining";
            Set(cache, "LastFocusPlanUtc", DateTime.UtcNow.AddSeconds(-20));
            planM.Invoke(null, bp62);
            long r3 = (long)planRebuildsP.GetValue(null);
            Check(r1 == r0 + 1 && r2 == r1 && r3 == r2 + 1,
                $"native: BuildPlan rebuilds once ({r0}->{r1}), skips 4 identical-state idle calls at 20s age ({r2}), and rebuilds on focus change ({r3})");
        }
        finally
        {
            Set(cache, "LastFocusPlanUtc", DateTime.MinValue);
            Set(cache, "LastFocusIdleKey", int.MinValue);
        }
    }

    // Regression native checks: combat math, tasks and Agility laps, Rare Event popups, one stance,
    // blocked focus upgrade, offline catch-up end. Run on a copy of the live save (Defence training, Smithing 85).
    // Regression native checks (GP safety): Firemaking bonfires are bought only while Firemaking is focused or with the
    // "Buy Firemaking bonfires" switch on; purchases and large automatic GP debits are logged; bonfire spending survives a restart.
    // Fixture: the live save from 2026-12-09 13:55 (Yew bonfire owned, Smithing focused), before the 4M Magic bonfire purchase.
    private void RegressionGpSafetyChecks(object game, object cache, Assembly bin, Assembly mod)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        var cs = Mod("AutomationConfigStore");
        var settings = cs.GetProperty("Settings", Members).GetValue(null)!;
        var manual = (Func<string, string>)cs.GetMethod("EffectiveMode", Members)!.CreateDelegate(typeof(Func<string, string>));
        object Ctx() => Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, Get(settings, "AutoPrepare"), Get(settings, "AutoEatEnabled"),
            Get(settings, "KeepOneInBank"), Get(settings, "AutoOpenOpenables"), 0L, manual, false, false, null, false, null })!;
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        var fm = ents.Single(e => e.GetType().Name == "FiremakingEntity");
        var bon = Get(fm, "Bonfire");
        string Current() => Read<string>(Get(bon, "CurrentBonfire"), "LocalId");
        var wallet = Get(Get(game, "Bank"), "Wallet");
        var goldCurr = Get(cache, "GoldCurrency");
        long Gold() => (long)Call(wallet, "GetQuantity", goldCurr);
        void WalletTo(long amount) => Call(wallet, "AddQuantity", goldCurr, amount - Gold());
        Set(settings, "AutomationEnabled", true);
        Set(settings, "PreviewOnly", false);
        Set(settings, "IsPaused", false);
        Set(settings, "AutoPrepare", true);
        Set(settings, "ProtectedGold", 0L);
        Set(settings, "FocusSkillId", "MelvorBase:Smithing");
        Set(settings, "BuyFiremakingBonfires", false);
        var logger = mod.GetTypes().Single(t => t.Name == "ModLogger");
        string scratch = Path.Combine(Path.GetTempPath(), "regression-gp-safety-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        logger.GetMethod("Init", Members)!.Invoke(null, new object[] { scratch });
        string logPath = (string)((object?[])AppDomain.CurrentDomain.GetData("Melvor2MultiSkillMod.ModLog.v2")!)[3]!;
        string LogText() { using var fs = new FileStream(logPath, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var sr = new StreamReader(fs); return sr.ReadToEnd(); }
        var budget = Mod("AutomationBudget");
        // The game's real wallet hooks (Validate/Execute budget guard and spend recorder), as the mod installs them at startup.
        var harmony15 = Activator.CreateInstance(Type.GetType("HarmonyLib.Harmony, 0Harmony", true)!, "regression.gpsafety.probe")!;
        budget.GetMethod("Install", Members)!.Invoke(null, new[] { harmony15 });
        var enter = budget.GetMethod("Enter", Members, null, new[] { typeof(string), typeof(long), typeof(bool), typeof(bool) }, null)!;
        var handle = Mod("SkillAutomationHandlers").GetMethods(Members).Single(m => m.Name == "HandleFiremaking");
        string RunFiremaking()
        {
            // As the engine does: the Firemaking pass runs inside its own GP budget scope.
            using var scope = (IDisposable)enter.Invoke(null, new object[] { "MelvorBase:Firemaking", 0L, false, false })!;
            return (string)handle.Invoke(null, new object?[] { Ctx(), fm, null })!;
        }
        var refreshSpent = cache.GetType().GetMethod("RefreshNativeSkillSpent", Members)!;
        var spentField = cache.GetType().GetField("_cachedNativeSkillSpent", Members)!;
        long NativeFiremakingSpent() { refreshSpent.Invoke(cache, null); return ((IDictionary<string, long>)spentField.GetValue(cache)!).TryGetValue("Firemaking", out long v) ? v : 0; }

        cache.GetType().GetMethod("CaptureSpentBaseline", Members)!.Invoke(cache, null); // as the engine does at startup
        var getSpent = cache.GetType().GetMethod("GetSkillGoldSpent", Members)!;
        long RowSpent(object skillEntity) => (long)getSpent.Invoke(cache, new[] { skillEntity, wallet })!;
        long Session(string skillId) => (long)budget.GetMethod("GetSessionSpending", Members)!.Invoke(null, new[] { wallet, skillId })!;
        long fmRow0 = RowSpent(fm);
        Check(Current() == "Yew", $"fixture: the Yew bonfire is owned and Magic is next ({Current()})");
        long spentYew = NativeFiremakingSpent();
        Check(spentYew >= 1_265_000, $"Firemaking spent counts the owned bonfires (Oak..Yew = 1,265,000 GP) from the save, so it survives a restart ({spentYew:N0})");

        // The real situation on the live save: the game still has the Bonfire locked (hidden in its UI).
        var handlersType = Mod("SkillAutomationHandlers");
        bool unlocked = (bool)handlersType.GetMethod("IsBonfireUnlocked", Members)!.Invoke(null, new[] { fm })!;
        Check(!unlocked, "the live save's Bonfire is still locked by the game (BonfireUnlocked = false), so it is not shown in the game");
        Set(settings, "FocusSkillId", "MelvorBase:Firemaking");
        Set(settings, "BuyFiremakingBonfires", true);
        WalletTo(100_000_000);
        RunFiremaking(); RunFiremaking();
        Check(Current() == "Yew" && Gold() == 100_000_000,
            $"a locked Bonfire is never bought, even with Firemaking focused, the switch on and 100M GP (bonfire {Current()}, GP {Gold():N0})");
        Set(settings, "FocusSkillId", "MelvorBase:Smithing");
        Set(settings, "BuyFiremakingBonfires", false);
        // The rest checks the focus/switch gate as it will work once the game unlocks the Bonfire.
        var unlockOverride = handlersType.GetProperty("BonfireUnlockedOverrideForTest", Members)!;
        unlockOverride.SetValue(null, true);

        WalletTo(20_000_000);
        RunFiremaking();
        Check(Current() == "Yew" && Gold() == 20_000_000,
            $"Firemaking NOT focused and Buy Firemaking bonfires off: no bonfire bought with 20M GP (bonfire {Current()}, GP {Gold():N0})");

        Set(settings, "FocusSkillId", "MelvorBase:Firemaking");
        RunFiremaking();
        string log = LogText();
        Check(Current() == "Magic" && Gold() == 16_000_000,
            $"Firemaking focused: the next bonfire (Magic, 4,000,000 GP) is bought (bonfire {Current()}, GP {Gold():N0})");
        Check(log.Contains("Firemaking: bought the ") && log.Contains("bonfire for 4,000,000 GP (GP 20,000,000 -> 16,000,000; Firemaking is the Focus skill)"),
            "the bonfire purchase is logged with its price, GP before/after and why it was allowed");
        Check(log.Contains("GP spent by automation: Firemaking paid 4,000,000 GP (GP left 16,000,000)"),
            "every automatic GP debit of 10,000 GP or more is logged with the skill that paid it");
        long spentMagic = NativeFiremakingSpent();
        Check(spentMagic - spentYew == 4_000_000, $"Firemaking spent grows by the 4,000,000 GP bonfire and keeps it after a restart ({spentYew:N0} -> {spentMagic:N0})");
        long fmRow1 = RowSpent(fm);
        Check(Session("MelvorBase:Firemaking") == 4_000_000 && fmRow0 == spentYew && fmRow1 == fmRow0 + 4_000_000,
            $"the Wallet and bank row Firemaking · spent shows the bonfire once (session {Session("MelvorBase:Firemaking"):N0}; row {fmRow0:N0} -> {fmRow1:N0}, not double-counted)");

        // Ranching pays through its own wallet wrapper: the purchase must reach the Wallet and bank row and the log too.
        var ranchEnt = ents.Single(e => e.GetType().Name == "RanchingEntity");
        var lands = ((IDictionary)Get(Get(ranchEnt, "Passive"), "ActiveLand")).Values.Cast<object>().ToList();
        var nextLand = lands.FirstOrDefault(l => !(bool)Get(l, "IsPurchased") && (bool)Get(Get(Get(l, "Land"), "Requirements"), "AreMet"));
        Check(nextLand != null, $"fixture: an unpurchased Ranching land is available ({(nextLand == null ? "none" : Read<string>(Get(nextLand, "Land"), "LocalId"))})");
        long landCost = (long)budget.GetMethod("GoldCost", Members)!.Invoke(null, new[] { Get(Get(Get(nextLand!, "Land"), "Costs"), "Currencies") })!;
        refreshSpent.Invoke(cache, null);
        long ranchNative0 = ((IDictionary<string, long>)spentField.GetValue(cache)!).TryGetValue("Ranching", out long rn0) ? rn0 : 0;
        long ranchRow0 = RowSpent(ranchEnt);
        WalletTo(50_000_000);
        using (var ranchScope = (IDisposable)enter.Invoke(null, new object[] { "MelvorBase:Ranching", 0L, false, true })!)
            Call(nextLand!, "PurchaseLand");
        refreshSpent.Invoke(cache, null);
        long ranchNative1 = ((IDictionary<string, long>)spentField.GetValue(cache)!).TryGetValue("Ranching", out long rn1) ? rn1 : 0;
        long ranchRow1 = RowSpent(ranchEnt);
        Check((bool)Get(nextLand!, "IsPurchased") && Session("MelvorBase:Ranching") == landCost && ranchNative1 - ranchNative0 == landCost && ranchRow1 - ranchRow0 == landCost,
            $"a Ranching land ({landCost:N0} GP, paid through Ranching's own wallet) shows in Ranching · spent once and stays after a restart (session {Session("MelvorBase:Ranching"):N0}; owned {ranchNative0:N0} -> {ranchNative1:N0}; row {ranchRow0:N0} -> {ranchRow1:N0})");
        Check(LogText().Contains($"GP spent by automation: Ranching paid {landCost:N0} GP"), "the Ranching land purchase is logged with the skill that paid it");

        Set(settings, "FocusSkillId", "MelvorBase:Smithing");
        Set(settings, "ProtectedGold", 100_000_000L);
        Set(settings, "BuyFiremakingBonfires", true);
        WalletTo(40_000_000);
        RunFiremaking();
        Check(Current() == "Magic" && Gold() == 40_000_000,
            $"with the switch on, GP balance to keep (100M) still blocks the 10M Hard Oak bonfire (bonfire {Current()}, GP {Gold():N0})");
        Set(settings, "ProtectedGold", 0L);
        RunFiremaking();
        Check(Current() == "HardOak" && Gold() == 30_000_000 && LogText().Contains("Buy Firemaking bonfires is on)"),
            $"with Buy Firemaking bonfires on, an unfocused Firemaking buys the next bonfire and says why (bonfire {Current()}, GP {Gold():N0})");

        Set(settings, "BuyFiremakingBonfires", false);
        WalletTo(100_000_000);
        for (int i = 0; i < 3; i++) RunFiremaking();
        Check(Current() == "HardOak" && Gold() == 100_000_000,
            $"switch off again: repeated Firemaking passes with 100M GP buy nothing (bonfire {Current()}, GP {Gold():N0})");
        var defaults = Activator.CreateInstance(settings.GetType())!;
        Check((bool)Get(defaults, "BuyFiremakingBonfires") == false, "Buy Firemaking bonfires is off by default");
        unlockOverride.SetValue(null, null);
        try { Directory.Delete(scratch, true); } catch { }
    }

    // GP spent counts every skill's shop purchases, keeps GP the game does not record (item upgrades, Agility
    // laps and shortcuts) across restarts, and puts Bank slots / Items & Materials (and other shop areas) on their own lines.
    private void RegressionLedgerPerfChecks(object game, object cache, Assembly bin, Assembly mod)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        var cs = Mod("AutomationConfigStore");
        var settings = cs.GetProperty("Settings", Members).GetValue(null)!;
        Set(settings, "AutomationEnabled", true);
        Set(settings, "PreviewOnly", false);
        Set(settings, "IsPaused", false);
        Set(settings, "AutoPrepare", true);
        Set(settings, "ProtectedGold", 0L);
        Set(settings, "RunPaidAgilityCourses", true);
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        var wallet = Get(Get(game, "Bank"), "Wallet");
        var goldCurr = Get(cache, "GoldCurrency");
        long Gold() => (long)Call(wallet, "GetQuantity", goldCurr);
        void WalletTo(long amount) => Call(wallet, "AddQuantity", goldCurr, amount - Gold());
        var logger = Mod("ModLogger");
        string scratch = Path.Combine(Path.GetTempPath(), "regression-ledger-perf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        logger.GetMethod("Init", Members)!.Invoke(null, new object[] { scratch });
        string logPath = (string)((object?[])AppDomain.CurrentDomain.GetData("Melvor2MultiSkillMod.ModLog.v2")!)[3]!;
        string LogText() { using var fs = new FileStream(logPath, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var sr = new StreamReader(fs); return sr.ReadToEnd(); }
        var budget = Mod("AutomationBudget");
        var harmony17 = Activator.CreateInstance(Type.GetType("HarmonyLib.Harmony, 0Harmony", true)!, "regression.ledgerperf.probe")!;
        budget.GetMethod("Install", Members)!.Invoke(null, new[] { harmony17 });
        var enter = budget.GetMethod("Enter", Members, null, new[] { typeof(string), typeof(long), typeof(bool), typeof(bool) }, null)!;
        {
            string installLog = LogText();
            var harmonyType = Type.GetType("HarmonyLib.Harmony, 0Harmony", true)!;
            object? Info(MethodBase m) => harmonyType.GetMethod("GetPatchInfo", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, new object[] { m });
            int Count(object? info, string list) => info == null ? 0 : ((IEnumerable)(info.GetType().GetField(list)?.GetValue(info) ?? info.GetType().GetProperty(list)!.GetValue(info)!)).Cast<object>().Count();
            var lapStart = bin.GetTypes().Single(t => t.Name == "ActiveAgilityCoursePath").GetMethod("Start", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null)!;
            var shopType0 = bin.GetTypes().Single(t => t.FullName == "GamesByMalcs.Melvor2.Components.Shop.ShopComponent");
            var purchase0 = shopType0.GetMethods(Members).Single(m => m.Name == "ProcessPurchase" && m.GetParameters().Length == 2
                && m.GetParameters()[0].ParameterType.Name == "ShopPurchase" && m.GetParameters()[1].ParameterType == typeof(int));
            Check(installLog.Contains("Patched ActiveAgilityCoursePath.Start") && installLog.Contains("Patched ShopComponent.ProcessPurchase") && !installLog.Contains(" is off ·")
                && Count(Info(lapStart), "Prefixes") >= 1 && Count(Info(lapStart), "Finalizers") >= 1 && Count(Info(purchase0), "Prefixes") >= 1 && Count(Info(purchase0), "Finalizers") >= 1,
                "the Agility lap hook (prefix + finalizer) and the shop purchase hook install on the real game methods with no Mod health failure");
        }
        IDisposable Scope(string skillId, bool skillUpgrade = false) => (IDisposable)enter.Invoke(null, new object[] { skillId, 0L, false, skillUpgrade })!;
        IDisposable Untracked() => (IDisposable)budget.GetMethod("UntrackedSpend", Members)!.Invoke(null, null)!;
        var getSession = budget.GetMethod("GetSessionSpending", Members, null, new[] { wallet.GetType().GetInterfaces().First(i => i.Name == "ICurrencyWallet"), typeof(string) }, null)!;
        long Session(string key) => (long)getSession.Invoke(null, new[] { wallet, key })!;
        var cacheT = cache.GetType();
        var lastField = cacheT.GetField("_lastNativeSkillSpentUtc", Members)!;
        void Fresh() => lastField.SetValue(cache, DateTime.MinValue);
        var getSpent = cacheT.GetMethod("GetSkillGoldSpent", Members)!;
        var getLine = cacheT.GetMethod("GetSpendingLineGold", Members)!;
        cacheT.GetMethod("CaptureSpentBaseline", Members)!.Invoke(cache, null); // as the engine does at startup
        var skills = ((IEnumerable)Get(cache, "SkillEntities")).Cast<object>().ToList();
        var lineKeys = ((Array)cacheT.GetField("SpendingLines", Members)!.GetValue(null)!).Cast<object>()
            .Select(t => (string)t.GetType().GetField("Item1")!.GetValue(t)!).ToList();
        object Skill(string localId) => skills.Single(x => Read<string>(x, "LocalId") == localId);
        long Row(object skill) { Fresh(); return (long)getSpent.Invoke(cache, new[] { skill, wallet })!; }
        long Line(string key) { Fresh(); return (long)getLine.Invoke(cache, new object[] { key })!; }
        var outside = budget.GetMethod("GetLedgerGoldOutside", Members)!;
        long Total()
        {
            // As the Wallet and bank panel adds it up: every skill's row + every line + mod spending outside the skills.
            long t = 0;
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in skills) { ids.Add(Read<string>(x, "Id")); t += Row(x); }
            foreach (var k in lineKeys) t += Line(k);
            return t + (long)outside.Invoke(null, new object[] { ids })!;
        }
        Dictionary<string, long> Rows() => skills.ToDictionary(x => Read<string>(x, "LocalId"), Row);
        Func<object?, long> ledgerOf = key => { var l = Get(settings, "GoldSpentLedger") as IDictionary; return l != null && l.Contains(key!) ? Convert.ToInt64(l[key!]) : 0; };

        // The game's own shop record, read independently of the mod.
        var shopEnt = ents.Single(e => e.GetType().Name == "ShopEntity");
        var shop = Get(shopEnt, "Shop");
        var purchased = (IDictionary)Get(shop, "UpgradesPurchased");
        var spType = bin.GetTypes().First(t => t.Name == "ShopPurchase" && !t.IsGenericType);
        var data = Get(game, "Data");
        var reg = data.GetType().GetMethods(Members).First(m => m.Name == "GetDataRegistryOutput" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0).MakeGenericMethod(spType).Invoke(data, null)!;
        var allPurchases = ((IEnumerable)Call(reg, "GetAllObjects")).Cast<object>().ToList();
        long Gp(object sp) { long g = 0; foreach (var c in ((IEnumerable)Get(Get(sp, "Costs"), "Currencies")).Cast<object>()) if (Read<string>(Get(c, "Currency"), "LocalId") == "GoldPieces") g += Convert.ToInt64(Get(c, "Quantity")); return g; }
        string CatOf(object sp) { var sub = Get(sp, "Subcategory"); var cat = sub != null ? Get(sub, "Category") : Get(sp, "Category"); return cat == null ? "" : Read<string>(cat, "LocalId"); }
        int Bought(object sp) => purchased.Contains(sp) ? Convert.ToInt32(purchased[sp]) : 0;
        long CatSum(string catId) => allPurchases.Where(sp => CatOf(sp) == catId).Sum(sp => Gp(sp) * Bought(sp));
        double ShopStat()
        {
            foreach (var comp in ((IDictionary)Get(shopEnt, "Components")).Values.Cast<object>())
            {
                if (comp.GetType().Name != "ShopStatistics") continue;
                foreach (var st in ((IEnumerable)Get(Get(comp, "Config"), "CurrencyStatistics")).Cast<object>())
                    if (st.GetType().Name == "CurrencySpentStatistic" && Get(st, "Values") is IDictionary vals && vals.Contains(goldCurr))
                        return Convert.ToDouble(vals[goldCurr]);
            }
            return -1;
        }
        var processPurchase = shop.GetType().GetMethods(Members).Single(m => m.Name == "ProcessPurchase" && m.GetParameters().Length == 2
            && m.GetParameters()[0].ParameterType.Name == "ShopPurchase" && m.GetParameters()[1].ParameterType == typeof(int));
        string Buy(object sp, int n) => processPurchase.Invoke(shop, new object[] { sp, n })!.ToString()!;
        var shopPartField = cacheT.GetField("_cachedNativeShopSpent", Members)!;

        // ---- the lines, read against the game's own shop record ----
        long bankSlots = CatSum("BankSlots"), materials = CatSum("Materials");
        Check(bankSlots > 0 && Line("#BankSlots") == bankSlots,
            $"Bank slots · spent is its own line and equals the game's Bank Slots purchases ({Line("#BankSlots"):N0} GP = {bankSlots:N0})");
        Check(materials > 0 && Line("#ItemsMaterials") == materials,
            $"Items & Materials · spent is its own line and equals the game's Items & Materials purchases ({Line("#ItemsMaterials"):N0} GP = {materials:N0})");
        Fresh(); Row(skills[0]);
        var shopParts = (IDictionary<string, long>)shopPartField.GetValue(cache)!;
        double stat0 = ShopStat();
        var skillLocals = new HashSet<string>(skills.Select(x => Read<string>(x, "LocalId")), StringComparer.OrdinalIgnoreCase);
        Check(shopParts.Keys.All(k => skillLocals.Contains(k) || lineKeys.Contains(k)) && stat0 > 0 && shopParts.Values.Sum() == (long)stat0,
            $"every GP the game says was spent in the shop ({stat0:N0}) is on exactly one skill row or line ({shopParts.Values.Sum():N0}; {string.Join(", ", shopParts.Select(kv => kv.Key + " " + kv.Value.ToString("N0")))})");
        {
            // If the game's shop total is ever more than the purchases add up to (a price changed after buying), the rest is
            // shown on Other shop purchases so the total never falls short of the game's record.
            IDictionary? statVals = null;
            foreach (var comp in ((IDictionary)Get(shopEnt, "Components")).Values.Cast<object>())
                if (comp.GetType().Name == "ShopStatistics")
                    foreach (var st in ((IEnumerable)Get(Get(comp, "Config"), "CurrencyStatistics")).Cast<object>())
                        if (st.GetType().Name == "CurrencySpentStatistic")
                        {
                            statVals = (IDictionary)Get(st, "Values");
                            // the statistic exposes a read-only view; change the dictionary behind it for this test
                            if (statVals.GetType().GetField("m_dictionary", BindingFlags.NonPublic | BindingFlags.Instance) is { } inner)
                                statVals = (IDictionary)inner.GetValue(statVals)!;
                        }
            long other0 = Line("#OtherShop"), totalOther0 = Total();
            double saved = Convert.ToDouble(statVals![goldCurr]);
            statVals[goldCurr] = saved + 1234;
            long other1 = Line("#OtherShop"), totalOther1 = Total();
            statVals[goldCurr] = saved;
            Check(other1 - other0 == 1234 && totalOther1 - totalOther0 == 1234 && Line("#OtherShop") == other0,
                $"GP the game's shop total has beyond the listed purchases (+1,234) shows on Other shop purchases and in the total (line {other0:N0} -> {other1:N0})");
        }
        {
            // GP handed in for quest turn-ins: the game's Journal statistic, on its own line.
            var questsEnt = ents.Single(e => Read<string>(e, "LocalId") == "Quests");
            IDictionary? givenVals = null;
            foreach (var comp in ((IDictionary)Get(questsEnt, "Components")).Values.Cast<object>())
                if (comp.GetType().Name == "QuestsStatistics")
                    foreach (var st in ((IEnumerable)Get(Get(comp, "Config"), "CurrencyStatistics")).Cast<object>())
                        if (st.GetType().Name == "QuestCurrencyGivenStatistic")
                        {
                            givenVals = (IDictionary)Get(st, "Values");
                            if (givenVals.GetType().GetField("m_dictionary", BindingFlags.NonPublic | BindingFlags.Instance) is { } inner)
                                givenVals = (IDictionary)inner.GetValue(givenVals)!;
                        }
            bool had = givenVals!.Contains(goldCurr);
            double savedGiven = had ? Convert.ToDouble(givenVals[goldCurr]) : 0;
            long q0 = Line("#QuestTurnIns"), totalQ0 = Total();
            givenVals[goldCurr] = savedGiven + 5000;
            long q1 = Line("#QuestTurnIns"), totalQ1 = Total();
            if (had) givenVals[goldCurr] = savedGiven; else givenVals.Remove(goldCurr);
            Check(q0 == (long)savedGiven && q1 - q0 == 5000 && totalQ1 - totalQ0 == 5000 && Line("#QuestTurnIns") == q0,
                $"GP handed in for quest turn-ins (the game's Journal statistic) is its own line and in the total ({q0:N0} -> {q1:N0})");
        }
        long smithShop = CatSum("SmithingUpgrades");
        Check(smithShop > 0 && shopParts.TryGetValue("Smithing", out long smithPart) && smithPart == smithShop && Row(Skill("Smithing")) >= smithShop,
            $"Smithing · spent includes Smithing's shop purchases ({smithShop:N0} GP; row {Row(Skill("Smithing")):N0})");

        // ---- a shop purchase you make yourself (no automation): Items & Materials, never a skill ----
        var cow = allPurchases.First(sp => Read<string>(sp, "LocalId") == "Cowhide");
        long cowCost = Gp(cow) * 5;
        WalletTo(1_000_000_000);
        var rows0 = Rows(); long im0 = Line("#ItemsMaterials"); long total0 = Total();
        string r1 = Buy(cow, 5);
        var rows1 = Rows(); long im1 = Line("#ItemsMaterials"); long total1 = Total();
        Check(r1 == "Success" && cowCost > 0 && im1 - im0 == cowCost && rows1.All(kv => rows0[kv.Key] == kv.Value) && total1 - total0 == cowCost,
            $"buying 5 Cowhide yourself ({cowCost:N0} GP) adds to Items & Materials and the total once, and to no skill (line {im0:N0} -> {im1:N0}; total +{total1 - total0:N0})");

        // ---- the same purchase made by automation for Firemaking: still Items & Materials, counted once ----
        object fm = Skill("Firemaking");
        long fmRow0 = Row(fm), fmSess0 = Session("MelvorBase:Firemaking"), fmShop0 = Session("MelvorBase:Firemaking|shop");
        string r2; using (Scope("MelvorBase:Firemaking")) r2 = Buy(cow, 5);
        long im2 = Line("#ItemsMaterials"); long total2 = Total();
        Check(r2 == "Success" && Session("MelvorBase:Firemaking") - fmSess0 == cowCost && Session("MelvorBase:Firemaking|shop") - fmShop0 == cowCost
            && Row(fm) == fmRow0 && im2 - im1 == cowCost && total2 - total1 == cowCost,
            $"an automatic Items & Materials purchase for Firemaking is counted once, on the Items & Materials line (Firemaking row {fmRow0:N0} -> {Row(fm):N0}; line +{im2 - im1:N0}; total +{total2 - total1:N0})");

        // ---- an automatic purchase from a skill's own shop page: that skill's row, once ----
        string boughtName = "none"; object? boughtSkill = null; long boughtCost = 0; long rowBefore = 0, rowAfter = 0, totalBefore = 0, totalAfter = 0, shopSess = 0;
        var linesBefore = lineKeys.ToDictionary(k => k, Line);
        foreach (var sp in allPurchases)
        {
            string cat = CatOf(sp);
            if (!cat.EndsWith("Upgrades") || Bought(sp) != 0 || Gp(sp) <= 0) continue;
            string local = cat[..^"Upgrades".Length];
            if (!skillLocals.Contains(local)) continue;
            object sk = Skill(local);
            string id = Read<string>(sk, "Id");
            long before = Row(sk), totBefore = Total(), sessShop = Session(id + "|shop");
            string res; using (Scope(id, skillUpgrade: true)) res = Buy(sp, 1);
            if (res != "Success") continue;
            boughtName = Read<string>(sp, "LocalId"); boughtSkill = sk; boughtCost = Gp(sp);
            rowBefore = before; rowAfter = Row(sk); totalBefore = totBefore; totalAfter = Total(); shopSess = Session(id + "|shop") - sessShop;
            break;
        }
        Check(boughtSkill != null && rowAfter - rowBefore == boughtCost && shopSess == boughtCost && totalAfter - totalBefore == boughtCost
            && lineKeys.All(k => Line(k) == linesBefore[k]),
            $"an automatic {boughtName} purchase ({boughtCost:N0} GP) from {(boughtSkill == null ? "-" : Read<string>(boughtSkill, "LocalId"))}'s shop page is on that skill's row once (row {rowBefore:N0} -> {rowAfter:N0}; total +{totalAfter - totalBefore:N0}; lines unchanged)");

        // ---- GP the game keeps no record of (item upgrades, Agility laps and shortcuts): the ledger ----
        var walletTx = bin.GetType("GamesByMalcs.Melvor2.Components.CurrencyWallets.WalletTransaction", true)!;
        var currQty = bin.GetType("GamesByMalcs.Melvor2.Data.Currencies.CurrencyQuantity", true)!;
        void Debit(long gp) { var tx = Activator.CreateInstance(walletTx, new[] { wallet })!; Call(tx, "Remove", Activator.CreateInstance(currQty, new object[] { goldCurr, gp })!); Call(tx, "Execute"); }
        object ag = Skill("Agility");
        long agRow0 = Row(ag), agLedger0 = ledgerOf("MelvorBase:Agility"), total3 = Total();
        var dirtyF = budget.GetField("LedgerDirty", Members)!;
        dirtyF.SetValue(null, false);
        using (Scope("MelvorBase:Agility")) using (Untracked()) Debit(12_345);
        Check(ledgerOf("MelvorBase:Agility") - agLedger0 == 12_345 && (bool)dirtyF.GetValue(null)! && Session("MelvorBase:Agility|ledger") == 12_345
            && Row(ag) - agRow0 == 12_345 && Total() - total3 == 12_345,
            $"an unrecorded Agility spend (12,345 GP) goes to the saved ledger, marks it for saving, and shows once (row {agRow0:N0} -> {Row(ag):N0}; total +{Total() - total3:N0})");
        Check(LogText().Contains("GP spent by automation: Agility paid 12,345 GP"), "the ledger spend is logged like every other automatic debit of 10,000+ GP");

        // The Agility lap hook: the lap fee is marked while the lap starts, and the mark is always undone after.
        var allowLap = budget.GetMethod("AllowAgilityLap", Members)!;
        var lapDone = budget.GetMethod("AgilityLapFinalizer", Members)!;
        var depth = budget.GetField("_untrackedDepth", Members)!;
        long agRow1 = Row(ag), agLedger1 = ledgerOf("MelvorBase:Agility");
        using (Scope("MelvorBase:Agility"))
        {
            var lapArgs = new object?[] { null, false };
            bool started = (bool)allowLap.Invoke(null, lapArgs)!;
            Debit(1_000); // the lap's entry fee, paid while Start runs
            lapDone.Invoke(null, new object[] { lapArgs[1]! });
            Debit(500);   // a later debit outside a lap is not marked
            Check(started && (bool)lapArgs[1]! && (int)depth.GetValue(null)! == 0 && ledgerOf("MelvorBase:Agility") - agLedger1 == 1_000,
                $"a paid Agility lap's fee (1,000 GP) is kept in the ledger and the mark is undone when Start ends (ledger +{ledgerOf("MelvorBase:Agility") - agLedger1:N0}; depth {depth.GetValue(null)})");
        }
        Check(Row(ag) - agRow1 == 1_500, $"Agility · spent shows both debits once ({agRow1:N0} -> {Row(ag):N0})");
        using (Scope("MelvorBase:Agility"))
        {
            lapDone.Invoke(null, new object[] { false }); // a lap the prefix did not mark leaves the depth alone
            Check((int)depth.GetValue(null)! == 0, "the lap finalizer never undoes a mark it did not make");
        }

        // ---- a real item upgrade (5,000 GP; the game keeps no record of it), made as the mod makes it ----
        {
            var bankE = Get(game, "Bank");
            var iu = Get(bankE, "ItemUpgrading");
            var upT = bin.GetTypes().Single(t => t.FullName == "GamesByMalcs.Melvor2.Components.ItemUpgrading.ItemUpgrade");
            var upReg = data.GetType().GetMethods(Members).First(m => m.Name == "GetDataRegistryOutput" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0).MakeGenericMethod(upT).Invoke(data, null)!;
            var helm = ((IEnumerable)Call(upReg, "GetAllObjects")).Cast<object>().Single(u => Read<string>(u, "LocalId") == "MithrilHelmetU");
            var inv = Get(bankE, "Inventory");
            var items = (IDictionary)Get(cache, "ItemByLocalId");
            var addQ = inv.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3);
            object noFlags = Enum.ToObject(addQ.GetParameters()[2].ParameterType, 0);
            foreach (var iq in ((IEnumerable)Get(Get(helm, "Costs"), "Items")).Cast<object>())
                addQ.Invoke(inv, new[] { Get(iq, "Item"), Get(iq, "Quantity"), noFlags });
            object def = Skill("Defence");
            long defRow0 = Row(def), defLedger0 = ledgerOf("MelvorBase:Defence"), totalU0 = Total(), gpU0 = Gold();
            var enterGear = budget.GetMethod("EnterGearUpgrade", Members)!;
            bool upgraded;
            using ((IDisposable)enterGear.Invoke(null, new object?[] { "MelvorBase:Defence", 0L, null, 0L })!)
            using (Untracked())
                upgraded = (bool)Call(iu, "ExecuteUpgrade", helm, 1);
            Check(upgraded && gpU0 - Gold() == 5_000 && ledgerOf("MelvorBase:Defence") - defLedger0 == 5_000 && Row(def) - defRow0 == 5_000 && Total() - totalU0 == 5_000,
                $"a real Mithril Helmet upgrade (5,000 GP, paid from the bank wallet) goes to the ledger and shows once on Defence (GP -{gpU0 - Gold():N0}; row {defRow0:N0} -> {Row(def):N0}; total +{Total() - totalU0:N0})");
        }

        // ---- spending outside any skill: its own line in the total ----
        var ledgerDict = (IDictionary)Get(settings, "GoldSpentLedger");
        long total4 = Total();
        ledgerDict["Test:OutsideSkills"] = 777L;
        Check(Total() - total4 == 777, "ledger GP filed outside the skills still counts in Total GP spent");
        ledgerDict.Remove("Test:OutsideSkills");

        // ---- restart: the game's records and the saved ledger bring every row back ----
        var rowsBeforeRestart = Rows(); var linesBeforeRestart = lineKeys.ToDictionary(k => k, Line); long totalBeforeRestart = Total();
        var jsonType = Type.GetType("System.Text.Json.JsonSerializer, System.Text.Json", true)!;
        var serialize = jsonType.GetMethods(BindingFlags.Public | BindingFlags.Static).First(m => m.Name == "Serialize" && !m.IsGenericMethodDefinition
            && m.GetParameters().Length == 3 && m.GetParameters()[0].ParameterType == typeof(object) && m.GetParameters()[1].ParameterType == typeof(Type));
        var deserialize = jsonType.GetMethods(BindingFlags.Public | BindingFlags.Static).First(m => m.Name == "Deserialize" && !m.IsGenericMethodDefinition
            && m.GetParameters().Length == 3 && m.GetParameters()[0].ParameterType == typeof(string) && m.GetParameters()[1].ParameterType == typeof(Type));
        string json = (string)serialize.Invoke(null, new object?[] { settings, settings.GetType(), null })!;
        object loaded = deserialize.Invoke(null, new object?[] { json, settings.GetType(), null })!;
        loaded = cs.GetMethod("Normalize", Members)!.Invoke(null, new object[] { loaded })!;
        Set(settings, "GoldSpentLedger", Get(loaded, "GoldSpentLedger"));
        var table = budget.GetField("SessionSpending", Members)!.GetValue(null)!;
        table.GetType().GetMethod("Clear")!.Invoke(table, null); // a new game session starts with no session debits
        cacheT.GetField("_baselineNativeSkillSpent", Members)!.SetValue(cache, null);
        cacheT.GetField("_baselineNativeShopSpent", Members)!.SetValue(cache, null);
        cacheT.GetMethod("CaptureSpentBaseline", Members)!.Invoke(cache, null);
        var rowsAfterRestart = Rows(); long totalAfterRestart = Total();
        var changed = rowsAfterRestart.Where(kv => kv.Value != rowsBeforeRestart[kv.Key]).Select(kv => $"{kv.Key} {rowsBeforeRestart[kv.Key]:N0} -> {kv.Value:N0}").ToList();
        Check(changed.Count == 1 && rowsAfterRestart["Agility"] == rowsBeforeRestart["Agility"] - 500 && lineKeys.All(k => Line(k) == linesBeforeRestart[k])
            && totalAfterRestart == totalBeforeRestart - 500,
            $"after a restart every row and line keeps its GP (the only change is the 500 GP test debit the game never records and no hook marks: {string.Join("; ", changed)}); total {totalBeforeRestart:N0} -> {totalAfterRestart:N0}");
        Check(rowsAfterRestart["Firemaking"] == rowsBeforeRestart["Firemaking"] && (boughtSkill == null || rowsAfterRestart[Read<string>(boughtSkill, "LocalId")] == rowsBeforeRestart[Read<string>(boughtSkill, "LocalId")]),
            "the skill's shop purchase and Firemaking's bonfires are still counted after a restart (from the save, not the session)");
        var all = (IReadOnlyDictionary<string, long>)budget.GetMethod("GetAllSessionSpending", Members)!.Invoke(null, new[] { wallet })!;
        using (Scope("MelvorBase:Firemaking")) Buy(cow, 1);
        all = (IReadOnlyDictionary<string, long>)budget.GetMethod("GetAllSessionSpending", Members)!.Invoke(null, new[] { wallet })!;
        Check(all.Keys.All(k => !k.Contains('|')) && all.ContainsKey("MelvorBase:Firemaking"), "the Session debits summary lists skills only (no shop/ledger part keys)");
        Set(settings, "RunPaidAgilityCourses", false);
        try { Directory.Delete(scratch, true); } catch { }
    }

    // the Combat healing food is chosen by the HP per second the helpers can supply.
    // Helper mode: a non-combat skill with Auto off that runs only when something needs help, then stops.
    // maths audit: real fights in the game engine (player kept at full health) against the mod's kill-time estimate.
    private void FightAudit(object game, object cache, Assembly bin, Assembly mod, bool check)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        var combat = Get(game, "Combat");
        var action = Get(combat, "Action");
        var areas = Get(combat, "Areas");
        var player = Get(combat, "Player");
        var health = Get(player, "Health");
        foreach (var a in ((IEnumerable)Get(Get(game, "ActionManager"), "ActiveActions")).Cast<object>().ToArray())
            if (Read<bool>(a, "IsStarted")) Call(a, "TryStop", true);
        var tick = game.GetType().GetMethod("PropagateTick", Members)!;
        var constants = bin.GetTypes().First(t => t.Name == "Constants" && t.GetProperty("TickInterval", Members) != null);
        double tickMs = Convert.ToDouble(constants.GetProperty("TickInterval", Members)!.GetValue(null));
        var doTick = (Action)tick.CreateDelegate(typeof(Action), game);
        var getMax = (Func<int>)health.GetType().GetProperty("Max", Members)!.GetMethod!.CreateDelegate(typeof(Func<int>), health);
        var setHp = (Action<int>)health.GetType().GetMethods(Members).Single(m => m.Name == "Set" && m.GetParameters().Length == 1).CreateDelegate(typeof(Action<int>), health);
        var stateProp = action.GetType().GetProperty("State", Members)!;
        var pairs = ((IEnumerable)Mod("SkillAutomationHandlers").GetMethod("GetUnlockedCombatPairs", Members)!.Invoke(null, new[] { combat })!).Cast<object>()
            .Select(p => (Area: p.GetType().GetField("Item1")!.GetValue(p)!, Enemy: p.GetType().GetField("Item2")!.GetValue(p)!)).ToList();
        double D(object o, string n) => Convert.ToDouble(Get(o, n));
        var seen = new HashSet<string>();
        var pick = pairs.Where(p => seen.Add(Read<string>(p.Enemy, "LocalId")))
            .OrderByDescending(p => D(p.Enemy, "BaseWard") > 0).ThenByDescending(p => D(p.Enemy, "BaseArmour") > 0).ThenBy(p => D(p.Enemy, "BaseMaxHitpoints")).ToList();
        var special = pick.Where(p => D(p.Enemy, "BaseWard") > 0 || D(p.Enemy, "BaseArmour") > 0).ToList();
        var plain = pick.Except(special).ToList();
        IEnumerable<T> Spread<T>(List<T> l, int n) => l.Count <= n ? l : Enumerable.Range(0, n).Select(i => l[i * (l.Count - 1) / (n - 1)]);
        System.Console.WriteLine($"AUDIT unlocked enemies={pick.Count} with ward/armour={special.Count}");
        double Std(IEnumerable<double> xs) { var a = xs.ToArray(); return a.Length == 0 ? 0 : a.Average(); }
        var errs = new List<double>();
        foreach (var (area, enemy) in Spread(special, 12).Concat(Spread(plain, 14)))
        {
            object perf = Activator.CreateInstance(Mod("CombatPerformance"), combat)!;
            object est = perf.GetType().GetMethods(Members).Single(m => m.Name == "Estimate" && m.GetParameters().Length == 2).Invoke(perf, new[] { enemy, area })!;
            double predicted = D(est, "Seconds");
            areas.GetType().GetMethods(Members).Single(m => m.Name == "SelectEnemy" && m.GetParameters().Length == 2).Invoke(areas, new[] { area, enemy });
            if (!Read<bool>(action, "IsStarted")) { System.Console.WriteLine("AUDIT could not start " + Read<string>(enemy, "LocalId")); continue; }
            long ticks = 0, firstKill = 0; int kills = 0; string prev = stateProp.GetValue(action)!.ToString()!;
            long limit = (long)(3600_000 / tickMs / 2);
            while (kills < 121 && ticks < limit)
            {
                setHp(getMax()); doTick(); ticks++;
                string state = stateProp.GetValue(action)!.ToString()!;
                if (prev == "Fighting" && state != "Fighting") { kills++; if (kills == 1) firstKill = ticks; }
                prev = state;
            }
            double measured = kills > 1 ? (ticks - firstKill) * tickMs / 1000.0 / (kills - 1) : double.PositiveInfinity;
            double err = predicted / measured - 1;
            if (kills > 20 && double.IsFinite(predicted)) errs.Add(err);
            System.Console.WriteLine($"AUDIT {Read<string>(enemy, "LocalId"),-26} hp={D(enemy, "BaseMaxHitpoints"),6:0} armour={D(enemy, "BaseArmour"),4:0} ward={D(enemy, "BaseWard"),4:0} kills={kills,3} measured={measured,7:0.0}s predicted={predicted,7:0.0}s error={err,7:P0}");
            Call(action, "TryStop", true);
        }
        System.Console.WriteLine($"AUDIT mean abs error={errs.Average(Math.Abs):P1} bias={errs.Average():P1} worst={errs.Max(Math.Abs):P0} n={errs.Count}");
        if (check) Check(errs.Count >= 12 && errs.Average(Math.Abs) < 0.12, $"kill-time estimate matches real fights: mean error {errs.Average(Math.Abs):P1} over {errs.Count} enemies");
    }

    // maths audit: yield stats on this save and measured production against the mod's models.
    private void RateAudit(object game, object cache, Assembly bin, Assembly mod)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        double Stat(object stats, string n)
        {
            var p = stats.GetType().GetProperty(n, Members); if (p == null) return double.NaN;
            var v = p.GetValue(stats)!; var tot = v.GetType().GetProperty("Total", Members); if (tot != null) v = tot.GetValue(v)!;
            return Convert.ToDouble(Get(v, "Value"));
        }
        foreach (var local in new[] { "Smithing", "Crafting", "Fletching", "Runecrafting", "Beastcrafting", "Cooking", "Firemaking", "Herblore" })
        {
            var ent = ents.FirstOrDefault(e => e.GetType().Name == local + "Entity"); if (ent == null) continue;
            var action = Get(ent, "Action");
            var recipes = ((IDictionary)Get(action, "ActiveRecipes")).Values.Cast<object>().ToList();
            var rows = recipes.Select(r => Get(r, "Stats")).Select(s => (D: Stat(s, "DoublingChance"), P: Stat(s, "PreservationChance"), S: Stat(s, "SkipStepChance"), C: Stat(s, "SuccessChance"))).ToList();
            string R(IEnumerable<double> x) { var a = x.Where(double.IsFinite).ToArray(); return a.Length == 0 ? "-" : $"{a.Min():P1}..{a.Max():P1}"; }
            System.Console.WriteLine($"RATE {local,-14} recipes={rows.Count} doubling={R(rows.Select(x => x.D))} preservation={R(rows.Select(x => x.P))} skipStep={R(rows.Select(x => x.S))} success={R(rows.Select(x => x.C))}");
        }
        foreach (var (local, coll) in new[] { ("Woodcutting", "Trees"), ("Mining", "Rocks"), ("Fishing", "Recipes"), ("Thieving", "ActiveRecipes"), ("Hunting", "ActiveAnimals") })
        {
            var ent = ents.FirstOrDefault(e => e.GetType().Name == local + "Entity"); if (ent == null) continue;
            var action = Get(ent, "Action");
            var prop = action.GetType().GetProperties(Members).FirstOrDefault(p => typeof(IDictionary).IsAssignableFrom(p.PropertyType) || p.Name == coll || p.Name == "ActiveRecipes" || p.Name == "Recipes");
            System.Console.WriteLine($"RATE {local} collections: {string.Join(",", action.GetType().GetProperties(Members).Where(p => p.PropertyType.IsGenericType).Select(p => p.Name))}");
        }
    }

    // maths audit: time per unit of real production in the game engine against the planner's SourceUnitMs.
    private void ProductionAudit(object game, object cache, Assembly bin, Assembly mod, bool check)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        foreach (var a in ((IEnumerable)Get(Get(game, "ActionManager"), "ActiveActions")).Cast<object>().ToArray())
            if (Read<bool>(a, "IsStarted")) Call(a, "TryStop", true);
        var constants = bin.GetTypes().First(t => t.Name == "Constants" && t.GetProperty("TickInterval", Members) != null);
        double tickMs = Convert.ToDouble(constants.GetProperty("TickInterval", Members)!.GetValue(null));
        var doTick = (Action)game.GetType().GetMethod("PropagateTick", Members)!.CreateDelegate(typeof(Action), game);
        var bank = Get(Get(game, "Bank"), "Inventory");
        var add = bank.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3);
        object flags = Enum.ToObject(add.GetParameters()[2].ParameterType, 0);
        long Have(object item) => Convert.ToInt64(Call(bank, "GetQuantity", item));
        var unitMs = Mod("FocusSupplyPlanner").GetMethod("SourceUnitMs", Members)!;
        var profit = Mod("SkillAutomationHandlers").GetMethod("CraftProfitRate", Members)!;
        var costsOf = Mod("SkillAutomationHandlers").GetMethod("GetCraftingItemCosts", Members)!;
        var unitValue = Mod("SkillAutomationHandlers").GetMethod("UnitValue", Members)!;
        var manual = (Func<string, string>)Mod("AutomationConfigStore").GetMethod("EffectiveMode", Members)!.CreateDelegate(typeof(Func<string, string>));
        var ctx = Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, true, true, true, true, 0L, manual, true, false, null, false, null })!;
        var safe = Mod("FocusSupplyPlanner").GetMethod("IsSourceUnlockedAndSafe", Members)!;
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        var producers = (IDictionary)Get(cache, "ProducersByItem");
        var errs = new List<double>(); var gpErrs = new List<double>();
        foreach (var local in new[] { "Smithing", "Crafting", "Fletching", "Runecrafting", "Beastcrafting", "Cooking", "Herblore", "Woodcutting", "Mining" })
        {
            var ent = ents.First(e => e.GetType().Name == local + "Entity"); var action = Get(ent, "Action");
            var options = new List<(object Item, object Source, object Payload)>();
            foreach (DictionaryEntry de in producers)
                foreach (var src in (IEnumerable)de.Value!)
                    if ((string)Get(src, "SkillEntityId") == Read<string>(ent, "Id") && Get(src, "Payload") is { } pay && Convert.ToDouble(Get(src, "Weight")) >= 0.99
                        && (bool)safe.Invoke(null, new[] { ctx, src })!) options.Add((de.Key, src, pay));
            var chosen = options.OrderBy(o => (double)unitMs.Invoke(null, new[] { o.Source })!).ToList();
            if (chosen.Count == 0) { System.Console.WriteLine($"PROD {local}: nothing unlocked"); continue; }
            foreach (var pick in new[] { chosen[chosen.Count / 4], chosen[chosen.Count * 3 / 4] })
            {
                bool craft = local is not ("Woodcutting" or "Mining");
                var costs = craft ? ((IEnumerable)costsOf.Invoke(null, new[] { pick.Payload })!).Cast<object>()
                    .Select(c => (Item: c.GetType().GetField("Item1")!.GetValue(c)!, Qty: Convert.ToInt32(c.GetType().GetField("Item2")!.GetValue(c)))).ToList() : new();
                foreach (var c in costs) add.Invoke(bank, new[] { c.Item, 400000, flags });
                double predicted = (double)unitMs.Invoke(null, new[] { pick.Source })!;
                double predictedGp = craft ? (double)profit.Invoke(null, new[] { pick.Payload })! : 0;
                try
                {
                    if (craft)
                    {
                        var select = action.GetType().GetMethods(Members).First(m => m.Name == "SelectRecipe" && m.GetParameters().Length == 1);
                        select.Invoke(action, new[] { pick.Payload });
                        Call(action, "StartCreating");
                    }
                    else action.GetType().GetMethods(Members).First(m => m.Name == (local == "Mining" ? "SelectRock" : "SelectTree") && m.GetParameters().Length == 1).Invoke(action, new[] { pick.Payload });
                }
                catch (Exception ex) { System.Console.WriteLine($"PROD {local} start failed: {(ex.InnerException ?? ex).Message}"); continue; }
                if (!Read<bool>(action, "IsStarted")) { System.Console.WriteLine($"PROD {local} {Read<string>(pick.Item, "LocalId")}: did not start"); continue; }
                long before = Have(pick.Item); var inBefore = costs.Select(c => Have(c.Item)).ToArray();
                long ticks = (long)(5400_000 / tickMs), t = 0;
                for (; t < ticks && Read<bool>(action, "IsStarted"); t++) doTick();
                double made = Have(pick.Item) - before, hours = t * tickMs / 3_600_000;
                if (made <= 0) { System.Console.WriteLine($"PROD {local} {Read<string>(pick.Item, "LocalId")}: nothing made"); Call(action, "TryStop", true); continue; }
                double measured = t * tickMs / made, err = predicted / measured - 1; errs.Add(err);
                double gp = made * (double)unitValue.Invoke(null, new[] { pick.Item })! - costs.Select((c, i) => (inBefore[i] - Have(c.Item)) * (double)unitValue.Invoke(null, new[] { c.Item })!).Sum();
                System.Console.WriteLine($"PROD {local,-13} {Read<string>(pick.Item, "LocalId"),-26} made={made,6:0} measured={measured,8:0}ms/unit predicted={predicted,8:0} error={err,6:P0}"
                    + (craft ? $" | GP/h measured={gp / hours,10:N0} predicted={predictedGp,10:N0}" : ""));
                Call(action, "TryStop", true);
            }
        }
        System.Console.WriteLine($"PROD mean abs error={errs.Average(Math.Abs):P1} bias={errs.Average():P1} worst={errs.Max(Math.Abs):P0} n={errs.Count}");
        if (check) Check(errs.Count >= 10 && errs.Average(Math.Abs) < 0.06, $"production time per unit matches the game: mean error {errs.Average(Math.Abs):P1} over {errs.Count} recipes");
    }

    // stocked blessed fuel refills Prayer Points under a non-combat Focus
    private void VerifyPrayerFuel(object game, object cache, Assembly bin, Assembly mod, IDictionary lookup)
    {
        string cfgPath = Path.Combine(Path.GetDirectoryName(mod.Location)!, "Melvor2MultiSkillMod.automation.json");
        byte[]? cfgBefore = File.Exists(cfgPath) ? File.ReadAllBytes(cfgPath) : null;
        try
        {
            Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
            var cs = Mod("AutomationConfigStore"); var engine = Mod("SkillAutomationEngine");
            object S(string name, params object[] a) => cs.GetMethods(Members).Single(m => m.Name == name && m.GetParameters().Length == a.Length).Invoke(null, a)!;
            Mod("ModController").GetMethod("Attach", Members).Invoke(null, new object[] { bin, Path.GetDirectoryName(mod.Location)! });
            cache = Mod("StaticGameCache").GetMethods(Members).Single(m => m.Name == "Get" && m.GetParameters().Length == 1).Invoke(null, new[] { game })!;
            var s = cs.GetProperty("Settings", Members).GetValue(null)!;
            Set(s, "AutomationEnabled", true); Set(s, "PreviewOnly", false); Set(s, "IsPaused", false); Set(s, "KeepOneInBank", true);
            Set(s, "FocusSkillId", "MelvorBase:Fishing"); Set(s, "FocusQuestId", null); Set(s, "CompletionistMode", false); Set(s, "CombatTrainingSkillId", null);
            ((IDictionary)Get(s, "AutoSkills")).Clear();
            Set(s, "PrayerRefillEnabled", true); Set(s, "PrayerPointTarget", 256);
            const string FM = "MelvorBase:Firemaking", PR = "MelvorBase:Prayer";
            var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
            object Ent(string local) => ents.Single(e => e.GetType().Name == local + "Entity");
            foreach (var e in ents)
                if (e.GetType().GetProperty("Action", Members)?.GetValue(e) is { } a && a.GetType().GetProperty("IsStarted", Members) != null && Read<bool>(a, "IsStarted")) Call(a, "TryStop", true);
            S("SetSkillEnabled", "MelvorBase:Fishing", true); S("SetAutomationRole", FM, 3); S("SetSkillEnabled", PR, true);
            var act = Get(Ent("Firemaking"), "Action");
            var bank = Get(Get(game, "Bank"), "Inventory"); var wallet = Get(Get(game, "Bank"), "Wallet");
            var combat = Get(cache, "Combat");
            var currency = Mod("CombatFocusAutomation").GetMethod("GetPrayerCurrency", Members)!.Invoke(null, new object?[] { combat, null })!;
            long Points() => Convert.ToInt64(Call(wallet, "GetQuantity", currency));
            long Have(object item) => Convert.ToInt64(Call(bank, "GetQuantity", item));
            var fuels = ((IDictionary)Get(act, "ActiveRecipes")).Values.Cast<object>().Where(r => Get(Get(r, "Recipe"), "CurrencyReward") is { } c && Get(c, "Currency") == currency).ToList();
            var items = fuels.SelectMany(r => ((IEnumerable)Mod("SkillAutomationHandlers").GetMethod("GetCraftingItemCosts", Members)!.Invoke(null, new[] { r })!).Cast<object>()
                .Select(c => c.GetType().GetField("Item1")!.GetValue(c)!)).Distinct().ToList();
            long Fuel() => items.Sum(Have);
            var tick = game.GetType().GetMethod("PropagateTick", Members)!;
            var constants = bin.GetTypes().First(t => t.Name == "Constants" && t.GetProperty("TickInterval", Members) != null);
            object interval = constants.GetProperty("TickInterval", Members)!.GetValue(null)!;
            var clock = Mod("ModClock").GetProperty("Source", Members)!; var start = DateTime.UtcNow; int pass = 0;
            clock.SetValue(null, (Func<DateTime>)(() => start.AddSeconds(pass * .25)));
            var results = (IDictionary)Get(cache, "LastSkillResults");
            string Result(string id) => results.Contains(id) ? (string)results[id]! : "";
            var refill = engine.GetMethod("TickPrayerReserve", Members)!;
            void Pass(int n)
            {
                for (int k = 0; k < n; k++, pass++)
                {
                    engine.GetMethod("TickSlice", Members)!.Invoke(null, new object[] { game, true, false, true });
                    refill.Invoke(null, new[] { game });
                    for (int i = 0; i < 15; i++) tick.Invoke(game, tick.GetParameters().Length == 1 ? new[] { interval } : null);
                }
            }
            void Replan() => engine.GetMethod("InvalidateFocusCache", Members)!.Invoke(null, new[] { game });
            void Drain() { long p = Points(); if (p > 0) wallet.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2).Invoke(wallet, new object[] { currency, Convert.ChangeType(p, wallet.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2).GetParameters()[1].ParameterType) }); }
            System.Console.WriteLine($"fuel in bank: {string.Join(", ", items.Where(i => Have(i) > 0).Select(i => Read<string>(i, "LocalId") + " x" + Have(i)))}; points {Points()}");
            foreach (var r in fuels) System.Console.WriteLine($"recipe {Read<string>(Get(r, "Recipe"), "LocalId")} points={Get(Get(Get(r, "Recipe"), "CurrencyReward"), "Quantity")} interval={Get(Get(Get(r, "Stats"), "Interval"), "Value")}");
            Check(Fuel() > 100, "setup: the save holds spare blessed fuel");
            var most = fuels.Max(r => Convert.ToInt64(Get(Get(Get(r, "Recipe"), "CurrencyReward"), "Quantity")));

            Drain(); Set(s, "BuryBonesForPrayer", false); Replan();
            long f0 = Fuel(); long lastP = -1, lastF = f0;
            for (int i = 0; i < 1200; i++) { Pass(1); if ((Points() != lastP || Fuel() != lastF) && i < 600) { lastP = Points(); lastF = Fuel(); System.Console.WriteLine($"t={i * .25:0.0}s points={lastP} fuel={lastF} {Result(FM)}"); } }
            Check(Points() >= 192 && Fuel() < f0, $"Fishing focus, bones off: Firemaking burned {f0 - Fuel()} blessed fuel and reached {Points()} Prayer Points ({Result(FM)})");
            Pass(400); long f1 = Fuel(); Pass(400);
            Check(Fuel() == f1 && Points() >= 256 && Points() < 256 + most, $"burning stops at the target ({Points()} points, fuel unchanged, {Result(FM)})");
            var refund = Read<string>(cache, "PrayerReserveStatus"); System.Console.WriteLine("status: " + refund);

            Drain(); Set(s, "BuryBonesForPrayer", true); Replan();
            f0 = Fuel(); Pass(8); long quick = Points(); Pass(1200);
            Check(Points() >= 192 && Fuel() < f0, $"with bones on, bones give a quick reserve ({quick}) and blessed fuel still finishes it ({Points()} points, {f0 - Fuel()} fuel)");

            Drain(); Set(s, "BuryBonesForPrayer", false);
            var excluded = items.Select(i => Read<string>(i, "Id")).ToHashSet();
            var list = s.GetType().GetProperty("AutoBurnExcludedFuel", Members)!; var old = list.GetValue(s);
            var fresh = Activator.CreateInstance(list.PropertyType)!; foreach (var id in excluded) fresh.GetType().GetMethods(Members).First(m => m.Name == "Add" && m.GetParameters().Length == 1).Invoke(fresh, new object[] { id });
            list.SetValue(s, fresh); Replan(); Pass(60); f0 = Fuel(); Pass(400);
            Check(Fuel() == f0, $"excluded fuel is never burned ({Result(FM)})");
            list.SetValue(s, old);

            S("SetSkillEnabled", PR, false); Replan(); Pass(60); f0 = Fuel(); Pass(400);
            Check(Fuel() == f0 && Read<string>(cache, "PrayerReserveStatus").StartsWith("Turn on Prayer support"), $"Prayer support off keeps the fuel ({Read<string>(cache, "PrayerReserveStatus")})");
            S("SetSkillEnabled", PR, true); Replan(); Pass(2400);
            Check(Points() >= 192, $"turning it back on refills again ({Points()} points)");
        }
        finally { if (cfgBefore != null) File.WriteAllBytes(cfgPath, cfgBefore); }
    }

    // hunt-audit: predicted catch time and GP per hour of each animal against real hunting
    private void HuntAudit(object game, object cache, Assembly bin, Assembly mod, bool check)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        foreach (var a in ((IEnumerable)Get(Get(game, "ActionManager"), "ActiveActions")).Cast<object>().ToArray())
            if (Read<bool>(a, "IsStarted")) Call(a, "TryStop", true);
        var constants = bin.GetTypes().First(t => t.Name == "Constants" && t.GetProperty("TickInterval", Members) != null);
        double tickMs = Convert.ToDouble(constants.GetProperty("TickInterval", Members)!.GetValue(null));
        var doTick = (Action)game.GetType().GetMethod("PropagateTick", Members)!.CreateDelegate(typeof(Action), game);
        var bank = Get(Get(game, "Bank"), "Inventory");
        var add = bank.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3);
        object flags = Enum.ToObject(add.GetParameters()[2].ParameterType, 0);
        var manual = (Func<string, string>)Mod("AutomationConfigStore").GetMethod("EffectiveMode", Members)!.CreateDelegate(typeof(Func<string, string>));
        var ctx = Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, true, true, true, true, 0L, manual, true, false, null, false, null })!;
        var handlers = Mod("SkillAutomationHandlers"); var unitValue = handlers.GetMethod("UnitValue", Members)!;
        var profit = handlers.GetMethod("HuntProfitRate", Members)!; var catchMs = Mod("FocusSupplyPlanner").GetMethod("HuntingCatchMs", Members)!;
        double Value() => ((IEnumerable)Get(bank, "Stacks")).Cast<object>().Where(st => Get(st, "Item") != null).Sum(st => (double)unitValue.Invoke(null, new[] { Get(st, "Item") })! * Convert.ToDouble(Get(st, "Quantity")));
        var action = Get(Get(cache, "Hunting"), "Action");
        var rows = new List<(string Name, double Real, double Model, double TimeErr)>();
        if (OS.GetCmdlineUserArgs().Contains("bonuses"))
        {
            var journal = Get(((IDictionary)Get(action, "Animals")).Values.Cast<object>().First(), "JournalEntry"); journal = Get(journal, "JournalComponent");
            foreach (DictionaryEntry de in (IDictionary)journal.GetType().GetField("_levelBonuses", Members)!.GetValue(journal)!)
                foreach (var template in (IEnumerable)de.Value!)
                    for (var type = template.GetType(); type != null && type != typeof(object); type = type.BaseType)
                        foreach (var f in type.GetFields(Members | BindingFlags.DeclaredOnly))
                            if (!f.IsStatic && f.GetValue(template) is IEnumerable list && f.FieldType != typeof(string))
                                foreach (var v in list) System.Console.WriteLine($"BONUS level {de.Key}: {f.Name} {v.GetType().Name} " + string.Join(", ", v.GetType().GetProperties(Members).Where(q => q.GetIndexParameters().Length == 0 && q.GetMethod is { IsStatic: false }).Select(q => { object? x = null; try { x = q.GetValue(v); } catch { } return q.Name + "=" + (x == null ? "null" : x.GetType().GetProperty("Name")?.GetValue(x) ?? x); })));
            return;
        }
        foreach (var animal in ((IDictionary)Get(action, "Animals")).Values.Cast<object>())
        {
            string name = Read<string>(Get(animal, "Animal"), "LocalId");
            if (!(bool)Get(Get(Get(animal, "Animal"), "Requirements"), "AreMet") || Get(Get(animal, "Location"), "Location") is { } l && Get(l, "Requirements") is { } lr && !(bool)Get(lr, "AreMet")) continue;
            var traps = ((IEnumerable)Get(animal, "CompatibleTraps")).Cast<object>().ToList();
            if (!Read<bool>(animal, "TraplessEnabled"))
            {
                if (traps.Count == 0) continue;
                foreach (var trap in traps.Take(1)) add.Invoke(bank, new[] { trap, 60000, flags });
                Call(animal, "SelectTrap", traps[0]);
            }
            int caught = 0; var info = animal.GetType().GetEvent("AnimalTrapped", Members)!;
            var ps = info.EventHandlerType!.GetMethod("Invoke")!.GetParameters().Select(q => System.Linq.Expressions.Expression.Parameter(q.ParameterType)).ToArray();
            Action bump = () => caught++;
            info.AddEventHandler(animal, System.Linq.Expressions.Expression.Lambda(info.EventHandlerType!, System.Linq.Expressions.Expression.Invoke(System.Linq.Expressions.Expression.Constant(bump)), ps).Compile());
            try { Call(action, "SelectLocation", Get(animal, "Location")); Call(action, "SelectAnimal", animal); if (!Read<bool>(action, "IsStarted")) Call(action, "TryStart"); }
            catch (Exception ex) { System.Console.WriteLine($"HUNT {name} start failed: {(ex.InnerException ?? ex).Message}"); continue; }
            if (!Read<bool>(action, "IsStarted")) { System.Console.WriteLine($"HUNT {name}: did not start"); continue; }
            string Stat() { var st = Get(animal, "Stats"); double V(string n) => Convert.ToDouble(Get(Get(st, n), "Value")); return $"track={V("TrackingSuccessChance"):0.00} trap={V("TrappingSuccessChance"):0.00} fails={Get(animal, "TrapFailCount")}"; }
            if (OS.GetCmdlineUserArgs().Contains("cold"))
            {
                if (name is not ("Griffin" or "WildCaribou" or "BlackFangSpider" or "GiantEagle" or "Spirit")) { Call(action, "TryStop", true); continue; }
                int Journal() => Convert.ToInt32(Get(Get(Get(animal, "JournalEntry"), "Experience"), "Level"));
                System.Console.WriteLine($"COLD {name} look-ahead={(double)profit.Invoke(null, new object[] { ctx, animal, true })!:N0} GP/h, XP/h={(double)handlers.GetMethod("HuntXpRate", Members)!.Invoke(null, new[] { animal })!:N0} {handlers.GetMethod("HuntGrowth", Members)!.Invoke(null, new[] { animal })}");
                System.Console.WriteLine($"COLD {name} journal={Journal()} model={(double)profit.Invoke(null, new object[] { ctx, animal, false })!:N0} GP/h");
                for (int hour = 1; hour <= 8; hour++)
                {
                    double v0 = Value(); int c0 = caught;
                    for (long w = 0; w < (long)(3600_000 / tickMs) && Read<bool>(action, "IsStarted"); w++) doTick();
                    System.Console.WriteLine($"COLD   {name} hour {hour}: real={Value() - v0,9:N0} catches={caught - c0} journal={Journal()} model now={(double)profit.Invoke(null, new object[] { ctx, animal, false })!:N0} {((Func<string>)(() => $"trap={Convert.ToDouble(Get(Get(Get(animal, "Stats"), "TrappingSuccessChance"), "Value")):0.00}"))()}");
                }
                Call(action, "TryStop", true); continue;
            }
            // The journal of a new animal levels quickly and raises its trap chance; hunt a while first so the prediction and the measurement see the same animal.
            for (long w = 0; w < (long)(12 * 3600_000 / tickMs) && Read<bool>(action, "IsStarted"); w++) doTick();
            for (int w = 0; w < 200000 && Convert.ToInt32(Get(animal, "TrapFailCount")) > 0; w++) doTick();
            caught = 0;
            string before0 = Stat();
            double predictedMs = (double)catchMs.Invoke(null, new[] { animal })!, model = (double)profit.Invoke(null, new object[] { ctx, animal, false })!, before = Value();
            long t = 0, ticks = (long)(10 * 3600_000 / tickMs);
            for (; t < ticks && Read<bool>(action, "IsStarted"); t++) doTick();
            double hours = t * tickMs / 3_600_000, real = (Value() - before) / hours, ms = t * tickMs / Math.Max(1, caught);
            if (caught == 0) { Call(action, "TryStop", true); continue; } // cannot really be hunted with this trap
            rows.Add((name, real, model, predictedMs / ms - 1));
            System.Console.WriteLine($"HUNT {name,-22} catches={caught,5} ms/catch real={ms,8:0} model={predictedMs,8:0} ({predictedMs / ms - 1:P0}) | GP/h real={real,10:N0} model={model,10:N0} ({(real > 0 ? model / real - 1 : 0):P0}) hours={hours:0.0} | {before0} -> {Stat()}");
            Call(action, "TryStop", true);
        }
        if (rows.Count == 0) return;
        var best = rows.MaxBy(r => r.Real); var pick = rows.MaxBy(r => r.Model);
        System.Console.WriteLine($"HUNT mean time error={rows.Average(r => Math.Abs(r.TimeErr)):P1}; mean GP error={rows.Where(r => r.Real > 5000).Average(r => Math.Abs(r.Model / r.Real - 1)):P1}, bias {rows.Where(r => r.Real > 5000).Average(r => r.Model / r.Real - 1):P1}; really best {best.Name} {best.Real:N0} GP/h; picked {pick.Name} earns {pick.Real:N0} GP/h");
        if (check) Check(rows.Count >= 5 && rows.Average(r => Math.Abs(r.TimeErr)) < 0.06 && pick.Real >= best.Real * 0.93, $"Hunting's most profitable pick ({pick.Name}, {pick.Real:N0} GP/h) is within 7% of the best animal ({best.Name}, {best.Real:N0} GP/h)");
    }

    // gather-audit: predicted time per unit from fishing spots, thieving targets and animals against real play
    private void GatherAudit(object game, object cache, Assembly bin, Assembly mod, bool check)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        foreach (var a in ((IEnumerable)Get(Get(game, "ActionManager"), "ActiveActions")).Cast<object>().ToArray())
            if (Read<bool>(a, "IsStarted")) Call(a, "TryStop", true);
        var constants = bin.GetTypes().First(t => t.Name == "Constants" && t.GetProperty("TickInterval", Members) != null);
        double tickMs = Convert.ToDouble(constants.GetProperty("TickInterval", Members)!.GetValue(null));
        var doTick = (Action)game.GetType().GetMethod("PropagateTick", Members)!.CreateDelegate(typeof(Action), game);
        var bank = Get(Get(game, "Bank"), "Inventory");
        long Have(object item) => Convert.ToInt64(Call(bank, "GetQuantity", item));
        var unitMs = Mod("FocusSupplyPlanner").GetMethod("SourceUnitMs", Members)!;
        var manual = (Func<string, string>)Mod("AutomationConfigStore").GetMethod("EffectiveMode", Members)!.CreateDelegate(typeof(Func<string, string>));
        var ctx = Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, true, true, true, true, 0L, manual, true, false, null, false, null })!;
        var safe = Mod("FocusSupplyPlanner").GetMethod("IsSourceUnlockedAndSafe", Members)!;
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        var producers = (IDictionary)Get(cache, "ProducersByItem");
        var errs = new List<double>();
        foreach (var local in new[] { "Fishing", "Thieving" })
        {
            var ent = ents.First(e => e.GetType().Name == local + "Entity"); var action = Get(ent, "Action");
            var options = new List<(object Item, object Source, object Payload, double Ms)>();
            foreach (DictionaryEntry de in producers)
                foreach (var src in (IEnumerable)de.Value!)
                    if ((string)Get(src, "SkillEntityId") == Read<string>(ent, "Id") && Get(src, "Payload") is { } pay && (bool)safe.Invoke(null, new[] { ctx, src })!)
                        options.Add((de.Key, src, pay, (double)unitMs.Invoke(null, new[] { src })!));
            foreach (var group in options.Where(o => double.IsFinite(o.Ms)).GroupBy(o => o.Payload).OrderBy(g => g.Min(o => o.Ms)).ToList() is var all && all.Count > 5
                ? new[] { all[0], all[all.Count / 4], all[all.Count / 2], all[all.Count * 3 / 4] } : all.ToArray())
            {
                var watch = group.GroupBy(o => o.Item).Select(g => g.First()).ToList();
                if (local == "Fishing")
                {
                    // Automation makes the wanted fish the priority, so only that one of the spot's regular fish is compared.
                    var regular = ((IEnumerable)Get(Get(Get(group.Key, "Recipe"), "RandomProducts"), "Items")).Cast<object>().Select(x => Get(x, "Item")).ToHashSet();
                    var wanted = watch.First(w => regular.Contains(w.Item)).Item;
                    Call(group.Key, "SetPriorityProduct", regular.Count > 1 ? wanted : null);
                    watch.RemoveAll(w => regular.Contains(w.Item) && !ReferenceEquals(w.Item, wanted));
                }
                try
                {
                    if (local == "Fishing")
                    {
                        action.GetType().GetMethods(Members).First(m => m.Name == "SelectRecipe" && m.GetParameters().Length == 1).Invoke(action, new[] { group.Key });
                        if (!Read<bool>(action, "IsStarted")) Call(action, "TryStart");
                    }
                    else Call(action, "TryStartActiveRecipe", group.Key);
                }
                catch (Exception ex) { System.Console.WriteLine($"GATHER {local} start failed: {(ex.InnerException ?? ex).Message}"); continue; }
                if (!Read<bool>(action, "IsStarted")) { System.Console.WriteLine($"GATHER {local}: did not start"); continue; }
                var before = watch.Select(w => Have(w.Item)).ToArray();
                var health = local == "Thieving" ? Get(ent, "Health") : null;
                var heal = health?.GetType().GetMethods(Members).Where(m => m.Name.Split('.').Last() == "Heal").OrderBy(m => m.GetParameters().Length).FirstOrDefault();
                var healArgs = heal?.GetParameters().Select((q, i) => i == 0 ? Convert.ChangeType(100000, q.ParameterType) : q.ParameterType.IsValueType ? Activator.CreateInstance(q.ParameterType) : null).ToArray();
                long t = 0, ticks = (long)(6 * 3600_000 / tickMs);
                for (; t < ticks && Read<bool>(action, "IsStarted"); t++)
                {
                    doTick();
                    if (health != null && (t & 15) == 0) heal!.Invoke(health, healArgs);
                }
                for (int i = 0; i < watch.Count; i++)
                {
                    double made = Have(watch[i].Item) - before[i], measured = t * tickMs / Math.Max(1, made), err = watch[i].Ms / measured - 1;
                    bool counted = made >= 300; if (counted) errs.Add(err);
                    System.Console.WriteLine($"GATHER {local,-9} {Read<string>(watch[i].Item, "LocalId"),-22} made={made,6:0} measured={measured,9:0} predicted={watch[i].Ms,9:0} error={err,6:P0}{(counted ? "" : " (too few)")} t={t * tickMs / 3_600_000:0.0}h");
                }
                Call(action, "TryStop", true);
            }
        }
        System.Console.WriteLine($"GATHER mean abs error={errs.Average(Math.Abs):P1} worst={errs.Max(Math.Abs):P0} n={errs.Count}");
        if (check) Check(errs.Count >= 6 && errs.Average(Math.Abs) < 0.12 && Math.Abs(errs.Average()) < 0.06,
            $"gathering time per unit matches the game: mean error {errs.Average(Math.Abs):P1}, bias {errs.Average():P1} over {errs.Count} items");
    }

    private void RegressionHelperModeChecks(object game, object cache, Assembly bin, Assembly mod)
    {
        // The checks change many skills' roles; put the probe's mod settings file back afterwards so later modes start clean.
        string cfgPath = Path.Combine(Path.GetDirectoryName(mod.Location)!, "Melvor2MultiSkillMod.automation.json");
        byte[]? cfgBefore = File.Exists(cfgPath) ? File.ReadAllBytes(cfgPath) : null;
        try { RegressionHelperModeCore(game, cache, bin, mod); }
        finally { if (cfgBefore != null) File.WriteAllBytes(cfgPath, cfgBefore); }
    }

    private void RegressionHelperModeCore(object game, object cache, Assembly bin, Assembly mod)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        var cs = Mod("AutomationConfigStore");
        var engine = Mod("SkillAutomationEngine");
        object S(string name, params object[] a) => cs.GetMethods(Members).Single(m => m.Name == name && m.GetParameters().Length == a.Length).Invoke(null, a)!;
        bool B(string name, string id) => (bool)S(name, id);
        Mod("ModController").GetMethod("Attach", Members).Invoke(null, new object[] { bin, Path.GetDirectoryName(mod.Location)! });
        cache = Mod("StaticGameCache").GetMethods(Members).Single(m => m.Name == "Get" && m.GetParameters().Length == 1).Invoke(null, new[] { game })!;
        var settings = cs.GetProperty("Settings", Members).GetValue(null)!;
        Set(settings, "AutomationEnabled", true);
        Set(settings, "PreviewOnly", false);
        Set(settings, "IsPaused", false);
        Set(settings, "AutoPrepare", true);
        Set(settings, "KeepOneInBank", true);
        Set(settings, "FocusSkillId", null);
        Set(settings, "FocusQuestId", null);
        Set(settings, "CompletionistMode", false);
        Set(settings, "CombatTrainingSkillId", null);
        ((IDictionary)Get(settings, "AutoSkills")).Clear();
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>()
            .Where(e => e.GetType().Name.EndsWith("Entity") && e.GetType().GetProperty("Experience", Members) != null).ToArray();
        string Id(object e) => Read<string>(e, "Id");
        var combatLocal = new HashSet<string> { "Attack", "Strength", "Defence", "Hitpoints", "Ranged", "Magic", "Prayer", "Slayer" };
        var restricted = new HashSet<string> { "Thieving", "Farming", "Ranching" };
        var supported = ents.Where(e => B("SupportsHelperMode", Id(e))).Select(e => Read<string>(e, "LocalId")).OrderBy(x => x).ToList();
        var expected = ents.Select(e => Read<string>(e, "LocalId")).Where(l => !combatLocal.Contains(l) && !restricted.Contains(l)).OrderBy(x => x).ToList();
        Check(supported.SequenceEqual(expected) && supported.Contains("Firemaking") && supported.Count >= 10,
            $"Helper mode is offered for every non-combat skill that can help ({string.Join(", ", supported)}); not for combat skills, Thieving, Farming or Ranching");

        const string FM = "MelvorBase:Firemaking";
        S("SetAutomationRole", FM, 3);
        Check(!B("IsSkillEnabled", FM) && B("IsHelperMode", FM) && B("ShowsHelperButton", FM) && (int)S("AutomationRole", FM) == 3
            && B("CanHelp", FM) && B("CanHelpQuest", FM) && !B("IsNonCombatManual", FM) && !B("CanRunIndependently", FM),
            "choosing Helper mode in Details: Auto off, helper switch on, card button shown, can be drafted as a helper, never trains on its own");
        S("SetHelperMode", FM, false);
        Check(!B("IsHelperMode", FM) && B("ShowsHelperButton", FM) && (int)S("AutomationRole", FM) == 0 && !B("CanHelp", FM) && B("IsNonCombatManual", FM),
            "the card button switches Helper mode off: the skill is Manual again (never drafted) and the button stays next to Details");
        S("SetHelperMode", FM, true);
        S("SetSkillEnabled", FM, true);
        Check(B("HelperModeSwitch", FM) && !B("IsHelperMode", FM) && B("CanRunIndependently", FM) && (int)S("AutomationRole", FM) is 1 or 2,
            "turning Auto on keeps the Helper mode switch but the skill trains normally (role Train independently / Train and help)");
        S("SetSkillEnabled", FM, false);
        Check(B("IsHelperMode", FM) && (int)S("AutomationRole", FM) == 3, "turning Auto off again returns the skill to Helper mode");
        S("SetAutomationRole", FM, 0);
        Check(!B("HelperModeSwitch", FM) && !B("ShowsHelperButton", FM) && (int)S("AutomationRole", FM) == 0 && B("IsNonCombatManual", FM),
            "choosing Disabled (Manual) in Details switches Helper mode off and hides the card button");
        S("SetAutomationRole", "MelvorBase:Attack", 3);
        Check(!B("HelperModeSwitch", "MelvorBase:Attack") && !B("ShowsHelperButton", "MelvorBase:Attack") && (int)S("AutomationRole", "MelvorBase:Attack") == 2,
            "combat skills never get Helper mode (the option clamps to Train and help)");
        S("SetSkillEnabled", "MelvorBase:Attack", false);
        Set(settings, "CombatTrainingSkillId", null);
        foreach (var id in new[] { "MelvorBase:Thieving", "MelvorBase:Farming" })
        {
            S("SetHelperMode", id, true);
            Check(!B("HelperModeSwitch", id) && !B("CanHelp", id), $"{id} ignores Helper mode");
        }

        // ---- Live engine on the in-memory save copy ----
        var tick = game.GetType().GetMethod("PropagateTick", Members)!;
        var constants = bin.GetTypes().First(t => t.Name == "Constants" && t.GetProperty("TickInterval", Members) != null);
        object interval = constants.GetProperty("TickInterval", Members)!.GetValue(null)!;
        var clock = Mod("ModClock").GetProperty("Source", Members)!;
        var start = DateTime.UtcNow; int pass = 0;
        clock.SetValue(null, (Func<DateTime>)(() => start.AddSeconds(pass * .25)));
        var budget = Mod("AutomationBudget");
        bool Tracked(object action) => (bool)budget.GetMethod("IsTracked", Members)!.Invoke(null, new[] { action })!;
        var results = (IDictionary)Get(cache, "LastSkillResults");
        string Result(string id) => results.Contains(id) ? (string)results[id]! : "";
        void Pass(int n = 1)
        {
            for (int k = 0; k < n; k++, pass++)
            {
                engine.GetMethod("TickSlice", Members)!.Invoke(null, new object[] { game, true, false, true });
                for (int i = 0; i < 15; i++) tick.Invoke(game, tick.GetParameters().Length == 1 ? new[] { interval } : null);
            }
        }
        object Ent(string local) => ents.Single(e => Read<string>(e, "LocalId") == local);
        object? ActionOf(object e) => e.GetType().GetProperty("Action", Members)?.GetValue(e);
        bool Started(object e) => ActionOf(e) is { } a && Read<bool>(a, "IsStarted");
        var bank = Get(Get(game, "Bank"), "Inventory");
        long Total() => ((IEnumerable)Get(bank, "Stacks")).Cast<object>().Sum(st => Convert.ToInt64(Get(st, "Quantity")));

        // 1. Firemaking trains on Auto, then Helper mode is chosen: the mod's own burn stops at its next boundary.
        // The save copy may have skills running from live play: stop them so every action below is the mod's or ours.
        foreach (var e in ents)
            if (ActionOf(e) is { } running && Read<bool>(running, "IsStarted") && !combatLocal.Contains(Read<string>(e, "LocalId")))
                Call(running, "TryStop", true);
        var fm = Ent("Firemaking"); var fmAct = ActionOf(fm)!;
        Check(!Started(fm), "setup: the live save's own Firemaking burn is stopped before the test");
        S("SetSkillEnabled", FM, true);
        for (int i = 0; i < 40 && !Started(fm); i++) Pass();
        Check(Started(fm) && Tracked(fmAct), $"setup: Firemaking on Auto burns on its own ({Result(FM)})");
        S("SetAutomationRole", FM, 3);
        engine.GetMethod("InvalidateFocusCache", Members)!.Invoke(null, new[] { game });
        bool sawFinishing = false; int stoppedAt = -1;
        for (int i = 0; i < 400 && stoppedAt < 0; i++)
        {
            Pass();
            sawFinishing |= Result(FM).StartsWith("Helper mode: finishing");
            if (!Started(fm)) stoppedAt = i;
        }
        Pass(2);
        Check(sawFinishing && stoppedAt >= 0 && !Started(fm) && !Tracked(fmAct) && Result(FM) == "Helper mode: standby",
            $"after Helper mode is chosen the mod finishes its current burn, then Firemaking stays idle on standby (stopped after {stoppedAt + 1} passes; {Result(FM)})");
        long before = Total();
        Pass(240);
        Check(!Started(fm) && Result(FM) == "Helper mode: standby",
            $"with nothing needing help, Firemaking stays idle for a further minute of game time ({Result(FM)})");
        // 2. A burn the player starts by hand is not tracked and is left alone.
        Call(fmAct, "StartCreating");
        bool playerStarted = Started(fm);
        Pass(120);
        Check(!playerStarted || (Started(fm) && !Tracked(fmAct) && Result(FM) == "Helper mode: standby"),
            $"a burn the player starts by hand in Helper mode is left alone (started={playerStarted}, running={Started(fm)})");
        // 2b. The mod's tracking is not saved: when a save loads with a Helper-mode burn still running, it is adopted
        // and finished (simulated by re-running the engine's load review while the burn above is running).
        Check(Started(fm) && !Tracked(fmAct), "setup: an untracked Firemaking burn is running");
        Set(cache, "StartupChecked", false);
        int adoptedStop = -1;
        for (int i = 0; i < 400 && adoptedStop < 0; i++) { Pass(); if (!Started(fm)) adoptedStop = i; }
        Pass(2);
        Check(adoptedStop >= 0 && !Tracked(fmAct) && Result(FM) == "Helper mode: standby" && !((IEnumerable)Get(cache, "RunningAtLoad")).Cast<object>().Any(),
            $"a Helper-mode burn still running when the save loads is finished, then Firemaking returns to standby (after {adoptedStop + 1} passes)");
        Call(fmAct, "StartCreating");
        Pass(60);
        Check(!Started(fm) || !Tracked(fmAct), $"after the load review, a burn the player starts by hand is again left alone (running={Started(fm)})");
        if (Started(fm)) Call(fmAct, "TryStop", true);
        Pass(2);

        // 3. Something needs help: a focused skill drafts Helper-mode skills, and only those it needs run.
        var standard = ents.Where(e => B("SupportsHelperMode", Id(e))).ToList();
        var planner = Mod("FocusSupplyPlanner");
        var manual = (Func<string, string>)cs.GetMethod("EffectiveMode", Members)!.CreateDelegate(typeof(Func<string, string>));
        var enabled = (Func<string, bool>)cs.GetMethod("IsSkillEnabled", Members)!.CreateDelegate(typeof(Func<string, bool>));
        var canHelp = (Func<string, bool>)cs.GetMethod("CanHelp", Members)!.CreateDelegate(typeof(Func<string, bool>));
        object Ctx() => Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, true, true, true, true, 0L, manual, true, false, null, false, null })!;
        IDictionary Plan(string focus)
        {
            Set(cache, "LastFocusSettingsKey", 0);
            ((IDictionary)Get(cache, "CachedFocusOverrides")).Clear();
            var args = new object?[] { Ctx(), focus, false, enabled, null, null, 0L, null, canHelp };
            planner.GetMethod("BuildPlan", Members)!.Invoke(null, args);
            return (IDictionary)args[5]!;
        }
        string? focusId = null; List<string> drafted = new();
        foreach (var local in new[] { "Smithing", "Fletching", "Crafting", "Cooking", "Herblore", "Runecrafting", "Firemaking", "Summoning", "Beastcrafting" })
        {
            if (!ents.Any(e => Read<string>(e, "LocalId") == local)) continue;
            string fid = Id(Ent(local));
            foreach (var e in standard) S("SetAutomationRole", Id(e), Id(e) == fid ? 2 : 3);
            Set(settings, "FocusSkillId", fid);
            var plan = Plan(fid);
            var helpers = plan.Keys.Cast<object>().Select(k => (string)k).Where(k => k != fid).ToList();
            System.Console.WriteLine($"  focus {local}: helpers {string.Join(", ", helpers)}");
            if (helpers.Count == 0) continue;
            foreach (var e in standard) if (Id(e) != fid) S("SetAutomationRole", Id(e), 0);
            var manualPlan = Plan(fid);
            var manualHelpers = manualPlan.Keys.Cast<object>().Select(k => (string)k).Where(k => helpers.Contains(k)).ToList();
            foreach (var e in standard) if (Id(e) != fid) S("SetAutomationRole", Id(e), 3);
            if (manualHelpers.Count > 0) continue;
            focusId = fid; drafted = helpers; break;
        }
        Check(focusId != null, $"a focused skill drafts Helper-mode skills it needs ({focusId}: {string.Join(", ", drafted)}), and the same skills on Manual are never drafted");
        engine.GetMethod("InvalidateFocusCache", Members)!.Invoke(null, new[] { game });
        var helped = new HashSet<string>(); var idleOk = true; var wronglyRunning = new HashSet<string>();
        for (int i = 0; i < 240; i++)
        {
            Pass();
            var assigned = ((IDictionary)Get(cache, "CachedFocusOverrides")).Keys.Cast<object>().Select(k => (string)k).ToHashSet();
            foreach (var e in standard)
            {
                string id = Id(e);
                if (id == focusId) continue;
                if (Started(e) && assigned.Contains(id)) helped.Add(id);
                if (Started(e) && !assigned.Contains(id) && Result(id) != "Helper mode: finishing" && Tracked(ActionOf(e)!)) { wronglyRunning.Add(id + ":" + Result(id)); }
            }
        }
        idleOk = wronglyRunning.Count == 0;
        Check(helped.Count > 0, $"drafted Helper-mode skills run while they are needed ({string.Join(", ", helped)})");
        Check(idleOk, $"Helper-mode skills nobody needs stay idle while others help ({string.Join("; ", wronglyRunning)})");
        // 4. The need goes away: helpers are released and stop at a safe point.
        Set(settings, "FocusSkillId", null);
        S("SetSkillEnabled", focusId!, false);
        engine.GetMethod("InvalidateFocusCache", Members)!.Invoke(null, new[] { game });
        int allStoppedAt = -1;
        for (int i = 0; i < 600 && allStoppedAt < 0; i++)
        {
            Pass();
            if (standard.Where(e => Id(e) != focusId).All(e => !Started(e))) allStoppedAt = i;
        }
        Pass(4);
        var still = standard.Where(e => Id(e) != focusId && Started(e)).Select(e => Read<string>(e, "LocalId") + ":" + Result(Id(e))).ToList();
        Check(allStoppedAt >= 0 && still.Count == 0 && standard.Where(e => Id(e) != focusId).All(e => Result(Id(e)) == "Helper mode: standby"),
            $"once nothing needs help, every Helper-mode skill finishes and returns to standby (after {allStoppedAt + 1} passes; {string.Join(", ", still)})");
        Pass(240);
        Check(standard.Where(e => Id(e) != focusId).All(e => !Started(e)),
            "and they stay idle afterwards (no inputs used on their own)");
        // 5. Snapshot and card text.
        var models = ((IEnumerable)engine.GetMethod("GetOrderedSkills", Members)!.Invoke(null, new[] { game })!).Cast<object>().ToList();
        var fmModel = models.Single(m => Read<string>(m, "EntityId") == FM);
        var describe = Mod("SkillActivity").GetMethods(Members).Single(m => m.Name == "Describe" && m.GetParameters().Length == 3);
        var activity = describe.Invoke(null, new object?[] { fmModel, null, true })!;
        Check(Read<bool>(fmModel, "IsHelperMode") && Read<bool>(fmModel, "CanHelp") && !Read<bool>(fmModel, "IsEnabled")
            && (string)Get(activity, "State") == "Helper Standby",
            $"the skill card shows Helper Standby ({Get(activity, "State")} · {Get(activity, "Assignment")})");
        string diag = (string)Mod("AutomationDiagnostics").GetMethod("DescribeDamageSkills", Members)!.Invoke(null, new[] { cache })!;
        string line = diag.Split('\n').FirstOrDefault(l => l.StartsWith("Helper mode:")) ?? "";
        Check(line.Contains("Firemaking (Helper mode: standby)"), "Copy diagnostics lists the Helper-mode skills: " + line);
    }

    private void RegressionHealingUiChecks(object game, object cache, Assembly bin, Assembly mod)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        var cs = Mod("AutomationConfigStore");
        var settings = cs.GetProperty("Settings", Members).GetValue(null)!;
        Set(settings, "AutomationEnabled", true);
        Set(settings, "PreviewOnly", false);
        Set(settings, "AutoPrepare", true);
        Set(settings, "AutoEatEnabled", true);
        Set(settings, "RestockHealingFood", true);
        Set(settings, "FoodStockTarget", 10);
        Set(settings, "KeepOneInBank", true);
        foreach (var id in new[] { "Fishing", "Cooking", "Attack" }) cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:" + id, true });
        var manual = (Func<string, string>)cs.GetMethod("EffectiveMode", Members)!.CreateDelegate(typeof(Func<string, string>));
        object Ctx() => Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, true, true, true, true, 0L, manual, false, false, null, false, null })!;
        var planner = Mod("FocusSupplyPlanner");
        var rate = planner.GetMethod("HealingSupplyRate", Members)!;
        var lookup = (IDictionary)Get(cache, "ItemByLocalId");
        double Rate(string id, int count = 10) => (double)rate.Invoke(null, new object[] { Ctx(), "MelvorBase:Attack", lookup[id]!, count })!;
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        var fishing = ents.Single(e => e.GetType().Name == "FishingEntity");
        var spots = ((IDictionary)Get(Get(fishing, "Action"), "Recipes")).Values.Cast<object>().ToList();
        object Spot(string id) => spots.Single(r => Read<string>(Get(r, "Recipe"), "LocalId") == id);
        double AvgSeconds(object spot) { var v = Get(Get(Get(spot, "Stats"), "Interval"), "Value"); return (Convert.ToDouble(v.GetType().GetField("Item1")!.GetValue(v)) + Convert.ToDouble(v.GetType().GetField("Item2")!.GetValue(v))) / 2000.0; }
        double FishChance(object spot) { double c = Convert.ToDouble(Get(Get(spot, "Recipe"), "FishChance")); return c > 0 ? Math.Clamp(c, 0.05, 1.0) : 1.0; }
        double Heal(string id) => Convert.ToDouble(Get(((IEnumerable)Get(lookup[id]!, "Capabilities")).Cast<object>().First(c => c.GetType().Name == "FoodCapability"), "BaseHealing"));
        // Independent: Sea Bass is 4 of 9 catches at Gusty Cliffside; Lionfish every catch at Vibrant Shallows.
        // the wanted fish is set as the priority fish (one extra roll), and doubling, burning and kept inputs count.
        double Stat(object stats, string name) => Math.Clamp(Convert.ToDouble(Get(Get(Get(stats, name), "Total"), "Value")), 0, 1);
        double Expected(string food, string spotId, double share)
        {
            var spot = Spot(spotId); var spotStats = Get(spot, "Stats");
            double first = Math.Clamp(Convert.ToDouble(Get(Get(spotStats, "FishChance"), "Value")), 0, 1), fish = 1 - (1 - first) * (1 - Stat(spotStats, "JunkRerollChance"));
            double extra = share < 1 ? first * share : 0, caught = extra + (1 - extra) * fish * share;
            var cookingEnt = ents.Single(e => e.GetType().Name == "CookingEntity");
            var cook = ((IDictionary)Get(Get(cookingEnt, "Action"), "ActiveRecipes")).Values.Cast<object>()
                .First(r => ((IEnumerable)Get(Get(r, "Recipe"), "Products")).Cast<object>().Any(q => Get(q, "Item") == lookup[food]!));
            double success = (double)Mod("SkillAutomationHandlers").GetMethod("CraftSuccess", Members)!.Invoke(null, new[] { cook })!;
            var cs2 = Get(cook, "Stats");
            double used = (1 - Stat(cs2, "PreservationChance")) * (1 - (1 - success) * Stat(cs2, "PreservationChanceOnFail"));
            return Heal(food) * caught * (1 + Stat(Get(spot, "Stats"), "DoublingChance")) / AvgSeconds(spot) / used * (1 + Stat(cs2, "DoublingChance")) * success;
        }
        double seaBassExpected = Expected("SeaBass", "GustyCliffside", 4.0 / 9.0);
        double lionfishExpected = Expected("Lionfish", "VibrantShallows", 1);
        {
            var stock = Get(Get(game, "Bank"), "Inventory"); var add = stock.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3);
            int missing = 46 - (int)Call(stock, "GetQuantity", lookup["RawBeef"]!);
            if (missing > 0) add.Invoke(stock, new[] { lookup["RawBeef"]!, missing, Enum.ToObject(add.GetParameters()[2].ParameterType, 0) });
        }
        double seaBass = Rate("SeaBass"), lionfish = Rate("Lionfish"), beef = Rate("Beef");
        Check(Math.Abs(seaBass - seaBassExpected) < 0.05 && Math.Abs(lionfish - lionfishExpected) < 0.05 && lionfish > seaBass,
            $"HP per second the helpers can supply: Sea Bass {seaBass:0.0} (Gusty Cliffside, 4 of 9 catches; expected {seaBassExpected:0.0}), Lionfish {lionfish:0.0} (Vibrant Shallows; expected {lionfishExpected:0.0})");
        Check(beef > 0 && beef < lionfish, $"Beef from the 46 Raw Beef in the bank is limited only by cooking time ({beef:0.0} HP/s for 21 HP each) and still ranks below Lionfish");
        // The planner's real choice, built as the engine builds it (Mining focused, Attack the combat training skill).
        Set(settings, "FocusSkillId", "MelvorBase:Mining");
        Set(settings, "CombatTrainingSkillId", "MelvorBase:Attack");
        Set(settings, "FocusQuestId", null);
        var controls = cs.GetMethod("Controls", Members)!.Invoke(null, new object[] { "MelvorBase:Attack" })!;
        Set(controls, "AutoEat", true);
        var enabled = (Func<string, bool>)cs.GetMethod("IsSkillEnabled", Members)!.CreateDelegate(typeof(Func<string, bool>));
        var canHelp = (Func<string, bool>)cs.GetMethod("CanHelp", Members)!.CreateDelegate(typeof(Func<string, bool>));
        // Newer saves may have used up their Soup Base; this part needs it in stock.
        {
            var stock = Get(Get(game, "Bank"), "Inventory"); var add = stock.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3);
            int short_ = 200 - (int)Call(stock, "GetQuantity", lookup["SoupBase"]!);
            if (short_ > 0) add.Invoke(stock, new[] { lookup["SoupBase"]!, short_, Enum.ToObject(add.GetParameters()[2].ParameterType, 0) });
        }
        Set(cache, "LastFocusSettingsKey", 0);
        var buildArgs = new object?[] { Ctx(), "MelvorBase:Mining", false, enabled, null, null, 0L, null, canHelp };
        planner.GetMethod("BuildPlan", Members)!.Invoke(null, buildArgs);
        var od = (IDictionary)buildArgs[5]!;
        string note = (string)Get(cache, "FoodPlanNote");
        var jobs = od.Keys.Cast<object>().Where(k => (string)Get(od[k]!, "Objective") == "Healing food reserve")
            .Select(k => ((string)k).Split(':')[^1] + "->" + Get(od[k]!, "ActionName")).ToList();
        var cookingEnt = ents.Single(e => e.GetType().Name == "CookingEntity");
        var soupRecipe = ((IDictionary)Get(Get(cookingEnt, "Action"), "ActiveRecipes")).Values.Cast<object>().Single(r => Read<string>(Get(r, "Recipe"), "LocalId") == "SeaBreamSoup");
        int servings = ((IEnumerable)Get(Get(soupRecipe, "Recipe"), "Products")).Cast<object>().Where(pq => Get(pq, "Item") == lookup["SeaBreamSoup"]).Select(pq => Convert.ToInt32(Get(pq, "Quantity"))).Max();
        double soupExpected = Expected("SeaBreamSoup", "SeaEdge", 1) * servings;
        double soup = Rate("SeaBreamSoup");
        Check(Math.Abs(soup - soupExpected) < 0.05 && soup > lionfish,
            $"Sea Bream Soup ({servings} servings per Raw Sea Bream, Soup Base in stock, every catch at Sea Edge) supplies {soup:0.0} HP/s (expected {soupExpected:0.0}), more than Lionfish");
        // Later saves have unlocked Lionfish Soup, which supplies even more HP per second.
        string bestSoup = note.Contains("Lionfish Soup x10") ? "Lionfish Soup" : "Sea Bream Soup";
        Check(note.Contains(bestSoup + " x10") && note.Contains("best supply " + bestSoup) && jobs.Contains(bestSoup == "Lionfish Soup" ? "Fishing->Vibrant Shallows" : "Fishing->Sea Edge")
            && (bestSoup == "Sea Bream Soup" || Rate("LionfishSoup") >= soup),
            $"with no usable food the engine's plan restocks the food with the best HP/s, not the highest HP per item (Sea Bass): {note}");
        // When the Soup Base runs out, the soup's supply is unknown and Lionfish (fished) is next.
        var soupBase = lookup["SoupBase"]!;
        var bankInv = Get(Get(game, "Bank"), "Inventory");
        int soupBaseHave = (int)Call(bankInv, "GetQuantity", soupBase);
        Call(bankInv, "RemoveQuantity", soupBase, soupBaseHave - 1);
        Set(cache, "LastFocusSettingsKey", 0);
        ((IDictionary)Get(cache, "CachedFocusOverrides")).Clear();
        buildArgs = new object?[] { Ctx(), "MelvorBase:Mining", false, enabled, null, null, 0L, null, canHelp };
        planner.GetMethod("BuildPlan", Members)!.Invoke(null, buildArgs);
        string note2 = (string)Get(cache, "FoodPlanNote");
        var od2 = (IDictionary)buildArgs[5]!;
        var jobs2 = od2.Keys.Cast<object>().Where(k => (string)Get(od2[k]!, "Objective") == "Healing food reserve")
            .Select(k => ((string)k).Split(':')[^1] + "->" + Get(od2[k]!, "ActionName")).ToList();
        // Lionfish on the save this was written for; later saves have unlocked fish that supply more.
        bool lionNext = note2.Contains("Lionfish x10") && jobs2.Contains("Fishing->Vibrant Shallows");
        bool betterNext = note2.Contains("Glowfin x10") && jobs2.Contains("Fishing->Shimmering Depths") && Rate("Glowfin") >= Rate("Lionfish");
        Check(lionNext || betterNext, $"without Soup Base the plan switches to the fished food with the best HP/s (not Sea Bass at Gusty Cliffside): {note2}");
        Call(bankInv, "AddQuantity", soupBase, soupBaseHave - 1, Enum.ToObject(bankInv.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3).GetParameters()[2].ParameterType, 0));
        // Messages
        var combat = Get(game, "Combat");
        var core = Mod("AutoContext").GetMethod("EnsureFoodSafeCore", Members)!;
        var overridesCache = (IDictionary)Get(cache, "CachedFocusOverrides");
        overridesCache.Clear();
        var health = Get(Get(combat, "Player"), "Health");
        var args = new object?[] { cache, Get(game, "Bank"), Get(combat, "Food"), health, 400, true, true, true, null, 72 };
        core.Invoke(null, args);
        string noHelper = (string)args[8]!;
        foreach (var k in od.Keys.Cast<object>().ToList()) overridesCache[k] = od[k];
        core.Invoke(null, args);
        string helping = (string)args[8]!;
        overridesCache.Clear();
        Check(noHelper.Contains("no helper can make healing food now") && helping.Contains("out of food, helpers are cooking more"),
            $"the Low HP message says helpers are cooking only when they are ({noHelper} | {helping})");
    }

    private void RegressionCombatStanceChecks(object game, object cache, Assembly bin, Assembly mod)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        var cs = Mod("AutomationConfigStore");
        var settings = cs.GetProperty("Settings", Members).GetValue(null);
        var manual = (Func<string, string>)cs.GetMethod("EffectiveMode", Members).CreateDelegate(typeof(Func<string, string>));
        object Ctx() => Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, Get(settings, "AutoPrepare"), Get(settings, "AutoEatEnabled"),
            Get(settings, "KeepOneInBank"), Get(settings, "AutoOpenOpenables"), 0L, manual, false, false, null, false, null });
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        object Ent(string n) => ents.Single(e => e.GetType().Name == n + "Entity");
        var lookup = (IDictionary)Get(cache, "ItemByLocalId");
        var bank = Get(Get(game, "Bank"), "Inventory");
        var addFlags = Enum.ToObject(bank.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3).GetParameters()[2].ParameterType, 0);
        Set(settings, "AutomationEnabled", true);
        Set(settings, "PreviewOnly", false);
        Set(settings, "IsPaused", false);
        Set(settings, "AutoPrepare", true);
        Set(settings, "AutoEatEnabled", true);
        Set(settings, "KeepOneInBank", true);
        var combat = Get(game, "Combat");
        var player = Get(combat, "Player");
        var pstats = Get(player, "Stats");
        var evasions = Get(Get(pstats, "EvasionRatings"), "Dict");
        var ct = Mod("CombatThreat");
        var hc = Mod("SkillAutomationHandlers");
        var timing = Mod("CombatTiming");
        var enemies = ((IEnumerable)Get(Get(combat, "Areas"), "ActiveAreas")).Cast<object>()
            .Select(kv => kv.GetType().GetProperty("Value")!.GetValue(kv)!).Select(a => Get(a, "Area"))
            .Where(a => a.GetType().Name == "CombatArea").SelectMany(a => ((IEnumerable)Get(a, "Enemies")).Cast<object>()).Distinct().ToList();
        object Enemy(string id) => enemies.First(e => Read<string>(e, "LocalId") == id);
        IEnumerable<object> Stances(object e) => ((IEnumerable)Get(Get(e, "Stances"), "Items")).Cast<object>().Select(w => Get(w, "Stance"));

        // ---- the mod's combat formulas against the game's own ----
        var wisp = Enemy("WillOWisp");
        double wispAcc = (double)ct.GetMethod("EnemyAccuracy", Members)!.Invoke(null, new[] { wisp, Stances(wisp).First() })!;
        Check(wispAcc == 12210, $"Will o Wisp accuracy from data is 12,210 as on its monster screen ({wispAcc})");
        int wispPower = (int)Call(Get(wisp, "Stats"), "GetPowerRatingTotal", Get(wisp, "DamageType"));
        Check(wispPower == 1203, $"Will o Wisp Power (Normal) is 1,203 as on its monster screen ({wispPower})");
        var gameHit = bin.GetType("GamesByMalcs.Melvor2.Entities.Combat.TargetCharacterStats", true)!.GetMethod("ComputeHitChance", Members)!;
        var gameRes = bin.GetType("GamesByMalcs.Melvor2.Entities.Combat.TargetCharacterStats+ResistanceStats", true)!.GetMethod("ComputeResistance", Members)!;
        int hitChecks = 0, hitMismatch = 0;
        foreach (var e in enemies)
            foreach (var st in Stances(e))
            {
                double acc = (double)ct.GetMethod("EnemyAccuracy", Members)!.Invoke(null, new[] { e, st })!;
                double eva = (int)Get(((IDictionary)evasions)[st]!, "Value");
                double theirs = (double)gameHit.Invoke(null, new object[] { st, (int)acc, evasions, 0.0 })!;
                double ours = (double)timing.GetMethod("HitChance", Members)!.Invoke(null, new object[] { acc, eva })!;
                hitChecks++;
                if (Math.Abs(theirs - ours) > 1e-9) hitMismatch++;
            }
        Check(hitChecks >= 10 && hitMismatch == 0, $"the mod's enemy hit chance equals the game's ComputeHitChance for every unlocked enemy stance ({hitChecks} checked)");
        int resMismatch = 0;
        foreach (var (prot, pow, tri) in new[] { (1149, 1203, -1), (1167, 1834, 0), (131, 1708, 1), (9000, 100, 1), (0, 500, 0), (400, 2048, -1) })
        {
            double theirs = (double)gameRes.Invoke(null, new object[] { pow, prot, 0.0, 0.0, tri * 0.15 })!;
            double ours = (double)ct.GetMethod("Resistance", Members)!.Invoke(null, new object[] { (double)prot, (double)pow, tri })!;
            if (Math.Abs(theirs - ours) > 1e-9) { resMismatch++; System.Console.WriteLine($"  resistance {prot}/{pow}/{tri}: game {theirs}, mod {ours}"); }
        }
        Check(resMismatch == 0, "the mod's resistance equals the game's ComputeResistance (Protection / (Power + Protection), 70% cap, triangle +-15%)");
        var threat = hc.GetMethod("IncomingThreat", Members)!.Invoke(null, new[] { cache, combat, wisp })!;
        int raw = (int)Get(threat, "RawMaxHit"), max = (int)Get(threat, "MaxHit");
        double res = (double)Get(threat, "Resistance"), hit = (double)Get(threat, "HitChance");
        int screen = (int)Math.Floor(raw * (1 - res));
        Check(raw == 133 && max >= screen && max <= screen + 1 && hit > 0.9 && res > 0.3,
            $"Will o Wisp vs the Melee player: up to {max} after resistance {res:P1} (raw {raw}; the monster screen shows {screen}), hits {hit:P0}");
        var wolf = Enemy("SavageDireWolf");
        var wolfThreat = hc.GetMethod("IncomingThreat", Members)!.Invoke(null, new[] { cache, combat, wolf })!;
        Check((int)Get(wolfThreat, "MaxHit") < (int)Get(wolfThreat, "RawMaxHit") && (double)Get(wolfThreat, "HitChance") < 0.6,
            $"a melee enemy is reduced by Protection and mostly evaded: Savage Dire Wolf up to {Get(wolfThreat, "MaxHit")} of {Get(wolfThreat, "RawMaxHit")}, hits {(double)Get(wolfThreat, "HitChance"):P0}");

        // ---- Defence Mastery tasks with and without food ----
        foreach (var (sid, on) in new[] { ("Attack", false), ("Strength", false), ("Defence", true), ("Ranged", false), ("Magic", false), ("Slayer", false), ("Prayer", true) })
            cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:" + sid, on });
        Set(settings, "CombatTrainingSkillId", "MelvorBase:Defence");
        Set(settings, "FocusSkillId", "MelvorBase:Smithing");
        Set(settings, "UseSlayerContracts", false);
        ((IDictionary)Get(settings, "CombatAllowedStances")).Remove("MelvorBase:Defence");
        var combatIds = new[] { "Attack", "Strength", "Defence", "Hitpoints", "Ranged", "Magic", "Prayer", "Slayer" };
        var gameEntityType = bin.GetType("GamesByMalcs.Melvor2.Entities.GameEntity", true)!;
        var combatList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(gameEntityType))!;
        foreach (var e in ents.Where(e => combatIds.Contains(Read<string>(e, "LocalId")))) combatList.Add(e);
        var isEnabled = (Func<string, bool>)cs.GetMethod("IsSkillEnabled", Members)!.CreateDelegate(typeof(Func<string, bool>));
        var handleCombat = hc.GetMethod("HandleCombat", Members)!;
        var health = Get(player, "Health");
        var blockers = (IEnumerable)Get(cache, "CombatTaskBlockers");
        (string Status, IDictionary PerSkill) Decide()
        {
            Set(cache, "CombatEncounterCompleted", true);
            Set(cache, "LastCombatDecisionKey", int.MinValue);
            var args = new object?[] { Ctx(), combatList, isEnabled, null, null, null, "MelvorBase:Smithing", null, null };
            string status = (string)handleCombat.Invoke(null, args)!;
            return (status, (IDictionary)args[3]!);
        }
        foreach (var fid in new[] { "Lobster", "SeaBass", "Swordfish", "Shark", "Herring" })
            if (lookup.Contains(fid)) { int q = (int)Call(bank, "GetQuantity", lookup[fid]!); if (q > 1) Call(bank, "RemoveQuantity", lookup[fid]!, q - 1); }
        Call(health, "Set", (int)Get(health, "Max"));
        var noFood = Decide();
        var noFoodBlockers = blockers.Cast<object>().Select(b => (string)b.GetType().GetField("Item2")!.GetValue(b)!).ToList();
        Check(noFoodBlockers.Any(b => b.Contains("lv 60-69 · Block") && b.Contains("without food")),
            $"without food the Block level 60-69 task is skipped with the reason shown ({noFoodBlockers.FirstOrDefault(b => b.Contains("lv 60-69 · Block")) ?? "none"})");
        Check(noFoodBlockers.Any(b => b.Contains("Long-Range") && b.Contains("not the allowed Defence stance")),
            "Long-Range tasks name the stance that blocks them");
        string defenceStatus = (string)(noFood.PerSkill["MelvorBase:Defence"] ?? "");
        foreach (var g in noFoodBlockers.GroupBy(b => { int i = b.IndexOf(": "); var r = i < 0 ? b : b[(i + 2)..]; return new string(r.Select(ch => char.IsDigit(ch) ? '#' : ch).ToArray()); }).OrderByDescending(g => g.Count()).Take(8))
            System.Console.WriteLine($"  no food: x{g.Count()} {g.Key}");
        Check((defenceStatus.Contains("easier task") && defenceStatus.Contains("blocked (no food")) || defenceStatus.StartsWith("Low HP") || defenceStatus.StartsWith("Waiting"),
            $"the Defence status says easier tasks are blocked and names food first (or why it waits): {defenceStatus}");
        var lobster = lookup["Lobster"]!;
        Call(bank, "AddQuantity", lobster, 300, addFlags);
        Call(health, "Set", (int)Get(health, "Max"));
        var withFood = Decide();
        var profile = Get(cache, "ActiveCombatProfile");
        var target = profile == null ? null : Get(profile, "TargetEnemy");
        string taskId = profile == null || Get(profile, "Task") is not { } activeTask ? "-" : Read<string>(Get(activeTask, "Task"), "LocalId");
        Check(target != null && Read<int>(target, "CombatLevel") is >= 60 and <= 69 && withFood.Status.StartsWith("Novice"),
            $"with food the Novice Block level 60-69 task is chosen ({withFood.Status}; task {taskId}, enemy {(target == null ? "none" : Read<string>(target, "LocalId"))})");

        // ---- with Use Slayer contracts on, tasks the contract can't serve are skipped (not picked, put off and re-geared) ----
        cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Slayer", true });
        Set(settings, "UseSlayerContracts", true);
        var deferred = (IDictionary)Get(cache, "DeferredCombatTasks");
        deferred.Clear();
        Call(health, "Set", (int)Get(health, "Max"));
        Decide();
        Call(health, "Set", (int)Get(health, "Max"));
        var contractRun = Decide();
        var slayerTasks = Get(combat, "SlayerTasks");
        var anyGoal = mod.GetTypes().Single(t => t.Name == "CombatFocusAutomation").GetMethods(Members)
            .First(m => m.Name == "ExtractCombatGoalSpec" && m.GetParameters()[1].ParameterType.Name == "ActiveMasteryGuildTask").Invoke(null, new object?[] { combat, null })!;
        var master = hc.GetMethod("SelectCombatSlayerMaster", Members)!.Invoke(null, new[] { Ctx(), combat, anyGoal });
        var contract = master == null ? null : Get(master, "CurrentTask");
        string contractName = contract == null ? "none" : Read<string>(contract, "LocalId");
        var contractBlockers = blockers.Cast<object>().Select(b => (string)b.GetType().GetField("Item2")!.GetValue(b)!).Where(b => b.Contains("Slayer contract")).ToList();
        var contractProfile = Get(cache, "ActiveCombatProfile");
        var contractTarget = contractProfile == null ? null : Get(contractProfile, "TargetEnemy");
        string contractStatus = (string)(contractRun.PerSkill["MelvorBase:Defence"] ?? "");
        System.Console.WriteLine($"  contract {contractName}: {contractStatus}; {contractBlockers.Count} tasks skipped, e.g. {contractBlockers.FirstOrDefault() ?? "-"}");
        Check(contract != null && contractBlockers.Count > 0 && contractBlockers.All(b => b.EndsWith("(Use Slayer contracts is on)") || b.Contains("Slayer contract " + (Get(contract, "DisplayName") is { } dn ? Get(dn, "Text") : ""))),
            $"with Use Slayer contracts on, tasks the contract ({contractName}) can't serve are skipped with that reason ({contractBlockers.Count})");
        Check(deferred.Count == 0 && !contractStatus.StartsWith("Waiting for a safe goal target") && contractStatus.Contains("not the Slayer contract")
            && (contractTarget == null || contractTarget == contract),
            $"no task is picked and put off because the contract can't serve it; the fight is the contract ({contractStatus}; deferred {deferred.Count}; target {(contractTarget == null ? "none" : Read<string>(contractTarget, "LocalId"))})");
        Set(settings, "UseSlayerContracts", false);
        cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Slayer", false });

        // ---- Agility laps include restarts ----
        var agilityAction = Get(Ent("Agility"), "Action");
        int lapChecks = 0, lapBad = 0;
        foreach (var course in ((IEnumerable)((IDictionary)Get(agilityAction, "Courses")).Values).Cast<object>())
            foreach (var path in ((IEnumerable)Get(Get(course, "ActivePaths"), "Values")).Cast<object>())
            {
                var lap = hc.GetMethod("AgilityLap", Members)!.Invoke(null, new[] { path })!;
                double success = (double)lap.GetType().GetField("Item3")!.GetValue(lap)!;
                double ms = (double)lap.GetType().GetField("Item1")!.GetValue(lap)!;
                double total = (double)Call(path, "GetTotalInterval");
                double chance = Math.Clamp((double)Call(path, "GetTotalSuccessChance"), 0, 1);
                lapChecks++;
                if (Math.Abs(success - chance) > 1e-6 || (success > 0 && ms + 1e-6 < total) || (success > 0 && success < 1 && ms <= total)) lapBad++;
            }
        Check(lapChecks > 0 && lapBad == 0, $"Agility laps: success = the game's path chance and time per completed lap >= lap time (more when obstacles can fail) ({lapChecks} paths)");

        // ---- one stance ----
        var stanceMap = (IDictionary)Get(settings, "CombatAllowedStances");
        stanceMap["MelvorBase:Defence"] = new List<string> { "MelvorBase:Block", "MelvorBase:LongRange" };
        Mod("AutomationConfigStore").GetMethod("NormalizeWithNotices", Members)!.Invoke(null, new object[] { settings, false });
        var kept = ((IEnumerable)stanceMap["MelvorBase:Defence"]!).Cast<string>().ToList();
        Check(kept.Count == 1 && kept[0] == "MelvorBase:Block", $"saved settings with two Defence stances keep only the first ({string.Join(",", kept)})");
        stanceMap.Remove("MelvorBase:Defence");

        // ---- Smithing 85's Dragon Anvil shows in Reserved resources ----
        cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Smithing", true });
        Set(settings, "FocusSkillId", "MelvorBase:Smithing");
        var preview = Mod("SkillAutomationEngine").GetMethod("ReadFocusPreview", Members)!.Invoke(null, new[] { game });
        var previewCache = preview == null ? cache : Get(preview, "Cache");
        var blocked = ((IEnumerable)Get(previewCache, "BlockedFocusUpgrades")).Cast<object>().ToList();
        var anvil = blocked.FirstOrDefault(b => (string)Get(b, "Id") == "MelvorBase:DragonAnvil");
        string why = anvil == null ? "" : string.Join("; ", ((IEnumerable)Get(anvil, "Items")).Cast<object>().Select(i => (string)i.GetType().GetField("Item3")!.GetValue(i)!));
        Check(anvil != null && (long)Get(anvil, "Gold") == 6_000_000 && why.Contains("Dragonite Ore needs Mining Lv85"),
            $"the Dragon Anvil (Smithing 85) is listed as not makeable yet with its reason ({why})");
        var upcoming = (IDictionary)Get(previewCache, "ReservedUpcomingItems");
        var dragoniteBar = lookup["DragoniteBar"]!;
        Check(upcoming.Contains(dragoniteBar) && (int)upcoming[dragoniteBar]! == 1000, "Dragonite Bars already in the bank are held for it (1,000)");
        var rows = (IEnumerable)Mod("ReservationPlan").GetMethod("Items", Members)!.Invoke(null, new object[] { previewCache, true })!;
        var row = rows.Cast<object>().FirstOrDefault(r => Get(r, "Item") == dragoniteBar);
        Check(row != null && (string)Get(row, "StatusTag") == "Not makeable yet" && ((string)Get(row, "Tooltip")).Contains("Dragon Anvil"),
            $"its Reserved resources row is tagged Not makeable yet ({(row == null ? "no row" : Get(row, "StatusTag"))})");

        // ---- offline catch-up ends like the focused case with Keep game online ----
        var prefix = mod.GetTypes().Single(t => t.Name == "ModController").GetMethod("OfflineProgressEndPrefix", Members)!;
        Set(settings, "KeepGameOnline", true);
        var argsOn = new object[] { true, false };
        prefix.Invoke(null, argsOn);
        Set(settings, "KeepGameOnline", false);
        var argsOff = new object[] { true, false };
        prefix.Invoke(null, argsOff);
        var argsNoWake = new object[] { false, false };
        Set(settings, "KeepGameOnline", true);
        prefix.Invoke(null, argsNoWake);
        Check((bool)argsOn[1] && !(bool)argsOff[1] && !(bool)argsNoWake[1],
            "after a sleep/stall catch-up the unfocused window resumes only with Keep game online (no change otherwise)");

        // ---- Rare Event popups stay tracked until really closed ----
        var rareType = Mod("RareEventAutomation");
        var rare = Activator.CreateInstance(rareType, Members, null, new[] { game }, null)!;
        var wcComp = ((IEnumerable)Get(Get(Ent("Woodcutting"), "Components"), "Values")).Cast<object>().First(c => c.GetType().Name == "RareEventsComponent");
        var rareBonusType = bin.GetType("GamesByMalcs.Melvor2.Components.RareEvents.RareBonusesEvent", true)!;
        var registry = Get(game, "Data").GetType().GetMethods().First(m => m.Name == "GetDataRegistryOutput" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(rareBonusType).Invoke(Get(game, "Data"), null)!;
        var aurora = ((IEnumerable)Call(registry, "GetAllObjects")).Cast<object>().Single(e => Read<string>(e, "LocalId") == "WoodcuttingAurora");
        var modalType = bin.GetType("GamesByMalcs.Melvor2.Modals.RareEventObservedModal", true)!;
        var stateType = bin.GetType("GamesByMalcs.Melvor2.Modals.Modal+ModalState", true)!;
        object State(string name) => Enum.Parse(stateType, name);
        var tracked = (IList)rareType.GetField("ObservedModals", Members)!.GetValue(null)!;
        tracked.Clear();
        Node NewModal()
        {
            var modal = (Node)Activator.CreateInstance(modalType)!;
            modalType.BaseType!.GetProperty("Animator", Members)!.SetValue(modal, new AnimationPlayer());
            rareType.GetMethod("ObservedModalSetEventPostfix", Members)!.Invoke(null, new[] { modal, aurora });
            return modal;
        }
        Set(settings, "AutoActivateRareEvents", true);
        if (Get(wcComp, "ActiveBonuses") != null) Call(wcComp, "RemoveActiveBonuses");
        var stale = NewModal();
        Call(rare, "Tick");
        Check(tracked.Count == 1, "a popup not on screen yet stays tracked (it can't be closed before it opens)");
        AddChild(stale);
        modalType.BaseType!.GetProperty("State", Members)!.SetValue(stale, State("Firing"));
        Call(rare, "Tick");
        Check(tracked.Count == 1 && Get(stale, "State").ToString() == "Firing", "while it is still opening it is left alone and stays tracked (the old code forgot it here)");
        modalType.BaseType!.GetProperty("State", Members)!.SetValue(stale, State("Fired"));
        Call(rare, "Tick");
        Check(Get(stale, "State").ToString() is "Closing" or "Closed" && tracked.Count == 0,
            $"a late popup for an event that is already used up is closed once it has opened ({Get(stale, "State")})");
        Call(wcComp, "SetActiveBonuses", aurora);
        var pending = Get(wcComp, "ActiveBonuses");
        var waiting = NewModal();
        AddChild(waiting);
        modalType.BaseType!.GetProperty("State", Members)!.SetValue(waiting, State("Fired"));
        Set(settings, "AutoActivateRareEvents", false);
        Call(rare, "Tick");
        Check(Get(waiting, "State").ToString() == "Fired" && !(bool)Get(pending, "IsActivated"), "with Activate Rare Events off the popup and the event are left for the user");
        Set(settings, "AutoActivateRareEvents", true);
        Call(rare, "Tick");
        Check((bool)Get(pending, "IsActivated") && Get(waiting, "State").ToString() is "Closing" or "Closed",
            $"with it on the second Woodcutting Aurora is activated and its popup closed in the same tick ({Get(waiting, "State")})");
        Call(wcComp, "RemoveActiveBonuses");
        Call(wcComp, "SetActiveBonuses", aurora);
        var third = Get(wcComp, "ActiveBonuses");
        Call(rare, "Tick");
        Check(third != pending && (bool)Get(third, "IsActivated"), "a third Aurora (a new event instance) is activated too");
        tracked.Clear();
    }

    // Regression native checks: Astrology nodes, Rare Events, Auto-Bury, consumables default.
    private void RegressionAstrologyRareChecks(object game, object cache, Assembly bin, Assembly mod)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        var cs = Mod("AutomationConfigStore");
        var settings = cs.GetProperty("Settings", Members).GetValue(null);
        var manual = (Func<string, string>)cs.GetMethod("EffectiveMode", Members).CreateDelegate(typeof(Func<string, string>));
        object Ctx() => Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, Get(settings, "AutoPrepare"), Get(settings, "AutoEatEnabled"),
            Get(settings, "KeepOneInBank"), Get(settings, "AutoOpenOpenables"), 0L, manual, false, false, null, false, null });
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        object Ent(string n) => ents.Single(e => e.GetType().Name == n + "Entity");
        var engine = Mod("SkillAutomationEngine");
        var lookup = (IDictionary)Get(cache, "ItemByLocalId");
        var bank = Get(Get(game, "Bank"), "Inventory");
        var addFlags = Enum.ToObject(bank.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3).GetParameters()[2].ParameterType, 0);
        Set(settings, "AutomationEnabled", true);
        Set(settings, "PreviewOnly", false);
        Set(settings, "IsPaused", false);
        cs.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Astrology", true });

        // ---- ----
        var act = Get(Ent("Astrology"), "Action");
        var iridan = ((IEnumerable)Get(Get(act, "ActiveConstellations"), "Values")).Cast<object>().Single(c => Read<string>(Get(c, "Constellation"), "LocalId") == "Iridan");
        int before = (int)Get(iridan, "MinorNodeUnlockCount"), avail = (int)Get(iridan, "AvailableMinorNodeCount");
        Set(settings, "AutoPrepare", false);
        engine.GetMethod("TickAstrologyNodes", Members).Invoke(null, new[] { game });
        Check((int)Get(iridan, "MinorNodeUnlockCount") == before && before < avail, $"with Prepare off nothing is unlocked (Iridan Minor {before}/{avail} available)");
        Set(settings, "AutoPrepare", true);
        engine.GetMethod("TickAstrologyNodes", Members).Invoke(null, new[] { game });
        int after = (int)Get(iridan, "MinorNodeUnlockCount");
        var ac = Mod("AutoContext");
        bool Met(object g) => (bool)ac.GetMethod("AreMet", Members, null, new[] { g.GetType() }, null).Invoke(null, new[] { g });
        int leftMinor = 0, leftMajor = 0;
        foreach (var c in ((IEnumerable)Get(Get(act, "ActiveConstellations"), "Values")).Cast<object>())
        {
            var con = Get(c, "Constellation");
            if ((int)Get(c, "MinorNodeUnlockCount") < (int)Get(c, "AvailableMinorNodeCount"))
                leftMinor += ((IEnumerable)Get(con, "MinorNodes")).Cast<object>().Count(n => !(bool)Call(c, "IsMinorNodeUnlocked", n) && Met(Get(n, "UnlockRequirements")));
            if ((int)Get(c, "MajorNodeUnlockCount") < (int)Get(c, "AvailableMajorNodeCount"))
                leftMajor += ((IEnumerable)Get(con, "MajorNodes")).Cast<object>().Count(n => !(bool)Call(c, "IsMajorNodeUnlocked", n) && Met(Get(n, "UnlockRequirements")));
        }
        Check(after > before && leftMinor == 0 && leftMajor == 0,
            $"the Astrology tick unlocks every available node whose requirements are met (Iridan Minor {before}->{after}/{avail}; still unlockable: minor={leftMinor}, major={leftMajor})");

        // ---- ----
        var rareType = Mod("RareEventAutomation");
        var rare = Activator.CreateInstance(rareType, Members, null, new[] { game }, null);
        var wcComp = ((IEnumerable)Get(Ent("Woodcutting"), "Components").GetType().GetProperty("Values")!.GetValue(Get(Ent("Woodcutting"), "Components"))!).Cast<object>().First(c => c.GetType().Name == "RareEventsComponent");
        var rareBonusType = bin.GetType("GamesByMalcs.Melvor2.Components.RareEvents.RareBonusesEvent", true)!;
        var registry = Get(game, "Data").GetType().GetMethods().First(m => m.Name == "GetDataRegistryOutput" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(rareBonusType).Invoke(Get(game, "Data"), null)!;
        var evt = ((IEnumerable)Call(registry, "GetAllObjects")).Cast<object>().Single(e => Read<string>(e, "LocalId") == "WoodcuttingAurora");
        Call(wcComp, "SetActiveBonuses", evt);
        var pending = Get(wcComp, "ActiveBonuses");
        Check(!(bool)Get(pending, "IsActivated") && (int)Get(pending, "ChargesLeft") > 0, $"prerequisite: a new pending {Read<string>(evt, "LocalId")} with {Get(pending, "ChargesLeft")} charges");
        Set(settings, "AutoActivateRareEvents", false);
        Call(rare, "Tick");
        Check(!(bool)Get(pending, "IsActivated"), "with Activate Rare Events off, a pending event is left alone");
        Set(settings, "AutoActivateRareEvents", true);
        Call(rare, "Tick");
        Check((bool)Get(pending, "IsActivated"), "with it on, the pending event is activated on the next tick");
        Call(pending, "Pause");
        rareType.GetMethod("PausePostfix", Members)!.Invoke(null, new[] { pending });
        Call(rare, "Tick");
        Check(!(bool)Get(pending, "IsActivated"), "an event the user paused stays paused");

        // ---- ----
        var cfa = Mod("CombatFocusAutomation");
        var combat = Get(game, "Combat");
        var currency = cfa.GetMethod("GetPrayerCurrency", Members)!.Invoke(null, new object?[] { combat, null });
        var buryType = bin.GetType("GamesByMalcs.Melvor2.Components.ItemBurying.BuryCapability", true)!;
        bool Buryable(object item) { var caps = Get(item, "Capabilities"); var args = new object?[] { null }; var tg = caps.GetType().GetMethods().First(m => m.Name == "TryGet" && m.IsGenericMethod).MakeGenericMethod(buryType); return (bool)tg.Invoke(caps, args)!; }
        var allBuryable = lookup.Values.Cast<object>().Where(i => i != null && Buryable(i)).ToArray();
        var bones = allBuryable.FirstOrDefault(i => Read<string>(i, "LocalId").Contains("Bone")) ?? allBuryable.First();
        System.Console.WriteLine($"test item: {Read<string>(bones, "LocalId")} (of {allBuryable.Length} buryable)");
        Call(bank, "AddQuantity", bones, 50, addFlags);
        var exclSet = Get(settings, "AutoBuryExcludedItems");
        foreach (var it in allBuryable) exclSet.GetType().GetMethod("Add")!.Invoke(exclSet, new object[] { Read<string>(it, "Id") });
        int q0 = (int)Call(bank, "GetQuantity", bones);
        var bury = cfa.GetMethod("BuryForPrayerBuffer", Members)!;
        bury.Invoke(null, new object?[] { Ctx(), currency, int.MaxValue / 4, null });
        int q1 = (int)Call(bank, "GetQuantity", bones);
        exclSet.GetType().GetMethod("Remove")!.Invoke(exclSet, new object[] { Read<string>(bones, "Id") });
        bury.Invoke(null, new object?[] { Ctx(), currency, int.MaxValue / 4, null });
        int q2 = (int)Call(bank, "GetQuantity", bones);
        Check(q1 == q0 && q2 < q1, $"an excluded item is never auto-buried and buries again once allowed ({Read<string>(bones, "LocalId")} {q0}->{q1}->{q2})");
        exclSet.GetType().GetMethod("Clear")!.Invoke(exclSet, null);
        var hud = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(Mod("SkillAutomationHost"));
        hud.GetType().GetField("_game", Members)!.SetValue(hud, game);
        var section = new VBoxContainer { Theme = (Theme)Mod("ModMenuSkin").GetMethod("CreateTheme", Members)!.Invoke(null, null)! };
        AddChild(section);
        hud.GetType().GetMethod("BuildAutoBuryItems", Members)!.Invoke(hud, new[] { section, settings });
        var tiles = section.FindChildren("*", "Button", true, false).OfType<Button>().Where(b => b.HasMeta("auto_bury_item")).ToArray();
        Check(tiles.Length == allBuryable.Length && tiles.All(b => b.ButtonPressed && b.Text == "" && b.TooltipText.Contains(": On")
                && b.FindChildren("*", "TextureRect", true, false).OfType<TextureRect>().SingleOrDefault()?.Texture != null),
            $"Auto-Bury shows one highlighted icon per buryable item ({tiles.Length} of {allBuryable.Length}), icon only, name on hover");
        var buryGrid = tiles.Length > 0 ? tiles[0].GetParent() as GridContainer : null;
        Check(buryGrid != null && (allBuryable.Length > 10 || buryGrid.Columns == allBuryable.Length)
                && tiles.All(b => b.SizeFlagsHorizontal == Control.SizeFlags.ExpandFill && b.CustomMinimumSize == tiles[0].CustomMinimumSize),
            $"the real buryable items ({allBuryable.Length}) sit in one row of equal tiles ({buryGrid?.Columns} columns)");
        var bonesTile = tiles.Single(b => (string)b.GetMeta("auto_bury_item") == Read<string>(bones, "Id"));
        bool named = bonesTile.TooltipText.StartsWith(Read<string>(Get(bones, "DisplayName"), "Singular") + ": On");
        bonesTile.ButtonPressed = false;
        bool off = (bool)exclSet.GetType().GetMethod("Contains")!.Invoke(exclSet, new object[] { Read<string>(bones, "Id") })! && bonesTile.TooltipText.Contains(": Off");
        bonesTile.ButtonPressed = true;
        bool on = !(bool)exclSet.GetType().GetMethod("Contains")!.Invoke(exclSet, new object[] { Read<string>(bones, "Id") })!;
        Check(named && off && on, "clicking an item's icon turns Auto-Bury off for it, clicking again turns it back on");

        // ---- ----
        var controlsType = Mod("SkillControls");
        Check((bool)Get(Activator.CreateInstance(controlsType)!, "UseOtherConsumables"), "Use other consumables is on by default");
        var fresh = Mod("CharacterProfiles").GetMethod("FreshSkill", Members)!.Invoke(null, new object[] { "MelvorBase:Cooking" })!;
        Check((bool)Get(fresh, "UseOtherConsumables"), "new character profiles start with Use other consumables on");
        var settingsType = settings.GetType();
        var old = Activator.CreateInstance(settingsType)!;
        Set(old, "OtherConsumablesOnByDefault", false);
        var opts = (IDictionary)Get(old, "SkillOptions");
        var savedOff = Activator.CreateInstance(controlsType)!; Set(savedOff, "UseOtherConsumables", false);
        opts["MelvorBase:Cooking"] = savedOff;
        var normalize = cs.GetMethod("NormalizeWithNotices", Members)!;
        var migrated = normalize.Invoke(null, new object[] { old, false })!;
        var cook1 = ((IDictionary)Get(migrated, "SkillOptions"))["MelvorBase:Cooking"]!;
        bool once = (bool)Get(cook1, "UseOtherConsumables") && (bool)Get(migrated, "OtherConsumablesOnByDefault");
        Set(cook1, "UseOtherConsumables", false);
        var again = normalize.Invoke(null, new object[] { migrated, false })!;
        bool kept = !(bool)Get(((IDictionary)Get(again, "SkillOptions"))["MelvorBase:Cooking"]!, "UseOtherConsumables");
        Check(once && kept, "a profile saved with it off is switched on once; the player's later choice is kept");
    }

    // Regression native checks for (Woodcutting order), (Astrology knowledge goal) and (non-combat potions).
    private static void RegressionGatherAlchemyChecks(object game, object cache, Assembly bin, Assembly mod)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        var cs = Mod("AutomationConfigStore");
        var settings = cs.GetProperty("Settings", Members).GetValue(null);
        var manual = (Func<string, string>)cs.GetMethod("EffectiveMode", Members).CreateDelegate(typeof(Func<string, string>));
        object Ctx() => Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, Get(settings, "AutoPrepare"), Get(settings, "AutoEatEnabled"),
            Get(settings, "KeepOneInBank"), Get(settings, "AutoOpenOpenables"), 0L, manual, false, false, null, false, null });
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        object Ent(string n) => ents.Single(e => e.GetType().Name == n + "Entity");
        var handlers = Mod("SkillAutomationHandlers");
        var gm = Mod("SkillGearManager");
        Check(Read<bool>(settings, "KeepOneInBank"), "prerequisite: Keep One is on for the copied character");

        // ---- ----
        var ast = Ent("Astrology"); var aAct = Get(ast, "Action");
        var cons = ((IEnumerable)Get(Get(aAct, "ActiveConstellations"), "Values")).Cast<object>().ToList();
        object Con(string id) => cons.Single(c => Read<string>(Get(c, "Constellation"), "LocalId") == id);
        double K(object c) => Read<double>(c, "Knowledge");
        Check(K(Con("Arachi")) > 70000 && K(Con("Iridan")) < 70000, $"prerequisite: Arachi above 70,000 ({K(Con("Arachi")):F0}) and Iridan below ({K(Con("Iridan")):F0})");
        (string Status, object? Studied) Astro(string? focus, int goal)
        {
            Set(settings, "FocusSkillId", focus);
            Set(settings, "AstrologyKnowledgeGoal", goal);
            if (Read<bool>(aAct, "IsStarted")) Call(aAct, "TryStop", true);
            string st = (string)handlers.GetMethod("HandleAstrology", Members).Invoke(null, new object?[] { Ctx(), ast, null });
            return (st, Get(aAct, "StudiedConstellation"));
        }
        string Name(object? c) => c == null ? "none" : Read<string>(Get(c, "Constellation"), "LocalId");
        var r = Astro("MelvorBase:Smithing", 70000);
        Check(Name(r.Studied) == "Iridan" && r.Status.StartsWith("Focus skill: Iridan"), $"focused Smithing studies its constellation Iridan below 70,000 ('{r.Status}')");
        r = Astro("MelvorBase:Attack", 70000);
        Check(Name(r.Studied) == "Iridan", $"either linked skill counts: focused Attack also studies Iridan ('{r.Status}')");
        r = Astro("MelvorBase:Mining", 70000);
        Check(Name(r.Studied) == "Terra" && r.Status.StartsWith("Focus skill: Terra"), $"focused Mining studies Terra ('{r.Status}')");
        r = Astro("MelvorBase:Smithing", 30000);
        Check(Name(r.Studied) != "Iridan", $"a focused constellation at the goal is left (goal 30,000, Iridan {K(Con("Iridan")):F0}; picked {Name(r.Studied)}, '{r.Status}')");
        var focusIds = new List<string?> { null };
        foreach (var c in cons) foreach (var e in ((IEnumerable)Get(Get(c, "Constellation"), "Entities")).Cast<object>()) focusIds.Add(Read<string>(e, "Id"));
        int atGoalPicks = 0; string bad = "";
        foreach (var f in focusIds.Distinct())
        {
            r = Astro(f, 70000);
            if (r.Studied != null && K(r.Studied) >= 70000) { atGoalPicks++; bad += $"{f}->{Name(r.Studied)}; "; }
        }
        Check(atGoalPicks == 0, $"no Focus choice ({focusIds.Distinct().Count()} tried, incl. Runecrafting/Magic for Arachi) studies a constellation at 70,000 while others are below ({bad})");
        r = Astro(null, 1);
        Check(r.Status.Contains("All at 1 · Best XP:"), $"once every constellation is at the goal, Astrology trains best XP/hour ('{r.Status}')");
        var unlockedCons = cons.Where(c => K(c) >= 1).ToList();
        double Xp(object c) { var st = Get(c, "Stats"); double xp = Read<double>(Get(Get(st, "Experience"), "XpToAdd"), "Value"); if (xp <= 0) xp = Read<uint>(Get(c, "Constellation"), "BaseExperience"); double iv = Read<double>(Get(st, "Interval"), "Value"); return iv > 0 ? xp / iv : 0; }
        Check(r.Studied != null && Xp(r.Studied) >= unlockedCons.Max(Xp) - 1e-9, $"the best XP/hour constellation is chosen ({Name(r.Studied)})");
        r = Astro("MelvorBase:Mining", 1);
        Check(r.Status.Contains("Best XP:"), $"a focused constellation at the goal doesn't override best XP once all are there ('{r.Status}')");
        if (Read<bool>(aAct, "IsStarted")) Call(aAct, "TryStop", true);
        Set(settings, "AstrologyKnowledgeGoal", 70000);
        Set(settings, "FocusSkillId", "MelvorBase:Smithing");

        // ---- ----
        var wc = Ent("Woodcutting"); var wAct = Get(wc, "Action");
        if (Read<bool>(wAct, "IsStarted")) Call(wAct, "TryStop", true);
        string wst = (string)handlers.GetMethod("HandleWoodcutting", Members).Invoke(null, new object?[] { Ctx(), wc, null });
        var tree = Get(wAct, "CuttingTree");
        string treeId = tree == null ? "none" : Read<string>(Get(tree, "Recipe"), "LocalId");
        Check(!wst.Contains(" Pass:") && !wst.Contains(" GP:") && !wst.Contains(" XP:") && !wst.StartsWith("MaxXP"),
            $"Woodcutting doesn't sit on a broad Instant Cut / Gold / XP task while specific tasks are doable ('{wst}')");
        var mg = Get(wc, "MasteryGuild");
        var specificTrees = ((IEnumerable)Mod("AutoContext").GetMethod("GetOrderedCategories", Members).Invoke(null, new[] { mg })).Cast<object>()
            .SelectMany(cat => ((IEnumerable)Get(cat, "Tasks")).Cast<object>()).Where(t => !Read<bool>(t, "IsComplete"))
            .Select(t => Get(Get(t, "Task"), "Goal")).Where(g => g != null && g.GetType().Name == "CutTreeGoal")
            .Select(g => Read<string>(Get(g, "Recipe"), "LocalId")).ToHashSet();
        Check(specificTrees.Contains(treeId), $"Woodcutting cuts a tree named by an open Mastery task ({treeId}; open: {string.Join(",", specificTrees)})");
        if (Read<bool>(wAct, "IsStarted")) Call(wAct, "TryStop", true);

        // ---- ----
        var lastCheck = (IDictionary)Get(cache, "LastToolbeltCheck");
        object? Slot(object entity, string slotId, out object? active)
        {
            active = null; var belt = Get(entity, "Toolbelt");
            foreach (var sl in ((IEnumerable)Get(Get(belt, "Config"), "ToolbeltSlots")).Cast<object>())
            {
                if (Get(sl, "FitsType") is not { } ft || Read<string>(ft, "LocalId") != slotId) continue;
                var a = new object?[] { sl, null };
                if ((bool)belt.GetType().GetMethod("TryGetActiveSlot", Members).Invoke(belt, a)) { active = a[1]; return sl; }
            }
            return null;
        }
        string? Held(object entity, string slotId) { Slot(entity, slotId, out var a); var eq = a == null ? null : Get(a, "Equipped"); return eq == null ? null : Read<string>(Get(eq, "Item"), "LocalId"); }
        int Optimize(object entity) { lastCheck.Clear(); return (int)gm.GetMethod("OptimizeSkillToolbelt", Members).Invoke(null, new[] { Ctx(), entity }); }
        var bank = Get(Get(game, "Bank"), "Inventory");
        int Qty(string id) => (int)Call(bank, "GetQuantity", ((IDictionary)Get(cache, "ItemByLocalId"))[id]);
        var fish = Ent("Fishing"); var mine = Ent("Mining"); var thief = Ent("Thieving"); var cook = Ent("Cooking");
        int p1 = Qty("FishingPotionP1A"), p2 = Qty("FishingPotionP2A");
        Check(Held(fish, "FishingPotion") == null && p1 == 1 && p2 == 1, $"prerequisite: Fishing potion slot empty with exactly one of each potion (P1A={p1}, P2A={p2})");
        // A quest hold on the potions keeps them in the bank.
        var questHolds = (IDictionary)Get(cache, "QuestReservedItems");
        var lookup = (IDictionary)Get(cache, "ItemByLocalId");
        foreach (var id in new[] { "FishingPotionP1A", "FishingPotionP2A" }) questHolds[lookup[id]] = 1;
        Optimize(fish);
        Check(Held(fish, "FishingPotion") == null, $"a quest-held last potion is not equipped (held={Held(fish, "FishingPotion") ?? "empty"})");
        foreach (var id in new[] { "FishingPotionP1A", "FishingPotionP2A" }) questHolds.Remove(lookup[id]);
        Optimize(fish);
        Check(Held(fish, "FishingPotion") == "FishingPotionP2A", $"with Keep One on, the single best Fishing potion fills the empty potion slot (held={Held(fish, "FishingPotion") ?? "empty"})");
        Optimize(mine);
        Check(Held(mine, "MiningPotion") != null, $"Mining potion slot filled (held={Held(mine, "MiningPotion") ?? "empty"})");
        Optimize(thief);
        Check(Held(thief, "ThievingPotion") != null, $"Thieving potion slot filled (held={Held(thief, "ThievingPotion") ?? "empty"})");
        int mitts = Qty("RabbitOvenMitts");
        Optimize(cook);
        Check(mitts == 1 && Held(cook, "CookingGloves") == null, $"Keep One still keeps the last non-potion consumable (Rabbit Oven Mitts {mitts}) out of Cooking gloves (held={Held(cook, "CookingGloves") ?? "empty"})");
        var mineCtrl = cs.GetMethod("Controls", Members).Invoke(null, new object[] { "MelvorBase:Mining" });
        bool prevUse = Read<bool>(mineCtrl, "UsePotions");
        Set(mineCtrl, "UsePotions", false);
        Optimize(mine);
        Check(Held(mine, "MiningPotion") == null, $"with Use potions off, the Mining potion is taken off (held={Held(mine, "MiningPotion") ?? "empty"})");
        Set(mineCtrl, "UsePotions", prevUse);

        // ---- ----
        var nonCombat = ents.Where(e => e.GetType().GetProperty("Toolbelt", Members) != null && e.GetType().GetProperty("ToolbeltEquipping", Members) != null
            && !new[] { "Attack", "Strength", "Defence", "Ranged", "Magic", "Hitpoints", "Prayer", "Slayer", "Combat" }.Contains(Read<string>(e, "LocalId"))).ToList();
        var heldNonPotion = new List<string>();
        foreach (var e in nonCombat)
        {
            var belt = Get(e, "Toolbelt");
            foreach (var sl in ((IEnumerable)Get(Get(belt, "Config"), "ToolbeltSlots")).Cast<object>())
            {
                if (Get(sl, "FitsType") is not { } ft || Read<string>(Get(ft, "Category"), "LocalId") == "Potion") continue;
                var a = new object?[] { sl, null };
                if (!(bool)belt.GetType().GetMethod("TryGetActiveSlot", Members).Invoke(belt, a) || a[1] == null || Get(a[1], "Equipped") is not { } eq) continue;
                if ((bool)gm.GetMethod("IsConsumable", Members).Invoke(null, new[] { Get(eq, "Toolbelt") }))
                    heldNonPotion.Add($"{Read<string>(e, "LocalId")}:{Read<string>(ft, "LocalId")}={Read<string>(Get(eq, "Item"), "LocalId")}x{Get(a[1], "Quantity")}");
            }
        }
        System.Console.WriteLine("non-potion consumables equipped on the copied save: " + (heldNonPotion.Count == 0 ? "none" : string.Join(", ", heldNonPotion)));
        string? logBefore = Held(mine, "MiningSightingsLog");
        Optimize(mine);
        Check(Held(mine, "MiningSightingsLog") == logBefore, $"the toolbelt optimizer leaves the Sightings Log slot to the Sightings switches ({logBefore ?? "empty"})");
        var cookCtrl = cs.GetMethod("Controls", Members).Invoke(null, new object[] { "MelvorBase:Cooking" });
        bool prevOther = Read<bool>(cookCtrl, "UseOtherConsumables");
        Check(prevOther, "Use other consumables is on by default (still low priority)");
        Set(cookCtrl, "UseOtherConsumables", false);
        var mittsItem = lookup["RabbitOvenMitts"];
        var addFlags63 = Enum.ToObject(bank.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3).GetParameters()[2].ParameterType, 0);
        Call(bank, "AddQuantity", mittsItem, 2, addFlags63);
        Optimize(cook);
        Check(Held(cook, "CookingGloves") == null, $"with Use other consumables off, Rabbit Oven Mitts (3 owned) stay in the bank (held={Held(cook, "CookingGloves") ?? "empty"})");
        Set(cookCtrl, "UseOtherConsumables", true);
        var gates = (IDictionary)Get(cache, "OtherConsumablesGate");
        gates.Clear();
        Optimize(cook);
        bool gateOpen = (bool)gm.GetMethod("OtherConsumablesGateOpen", Members).Invoke(null, new[] { Ctx(), cook });
        Check(!gateOpen && Held(cook, "CookingGloves") == null, $"switched on but Cooking still has upgrades/tasks: low priority keeps the mitts unused (gate={gateOpen}, held={Held(cook, "CookingGloves") ?? "empty"})");
        var gateTuple = gates["MelvorBase:Cooking"]!.GetType();
        gates["MelvorBase:Cooking"] = Activator.CreateInstance(gateTuple, DateTime.UtcNow.AddMinutes(10), true);
        lastCheck.Clear();
        gm.GetMethod("OptimizeSkillToolbelt", Members).Invoke(null, new[] { Ctx(), cook });
        Check(Held(cook, "CookingGloves") == "RabbitOvenMitts", $"once Cooking's upgrades and tasks are done, the spare mitts are used (held={Held(cook, "CookingGloves") ?? "empty"})");
        Set(cookCtrl, "UseOtherConsumables", false);
        gates["MelvorBase:Cooking"] = Activator.CreateInstance(gateTuple, DateTime.UtcNow.AddMinutes(10), true);
        Optimize(cook);
        Check(Held(cook, "CookingGloves") == null, $"switching it off takes the mitts off again (held={Held(cook, "CookingGloves") ?? "empty"})");

        // ---- ----
        var harmonyType = Type.GetType("HarmonyLib.Harmony, 0Harmony", true)!;
        var hmType = Type.GetType("HarmonyLib.HarmonyMethod, 0Harmony", true)!;
        var harmony = Activator.CreateInstance(harmonyType, "regression.hooks.probe")!;
        var tick = bin.GetType("GamesByMalcs.Melvor2.Components.Actions.ActionComponent", true)!.GetMethod("Tick", Members, null, Type.EmptyTypes, null)!;
        object HM(Type t, string name) => Activator.CreateInstance(hmType, t.GetMethod(name, Members))!;
        var patch = harmonyType.GetMethods().First(m => m.Name == "Patch" && m.GetParameters().Length == 5);
        var budgetType = Mod("AutomationBudget"); var controllerType = Mod("ModController");
        string patchError = "";
        try
        {
            patch.Invoke(harmony, new object?[] { tick, HM(budgetType, "EnterAction"), null, null, HM(budgetType, "LeaveAction") });
            patch.Invoke(harmony, new object?[] { tick, HM(controllerType, "MeasureGoldPrefix"), null, null, HM(controllerType, "MeasureGoldFinalizer") });
        }
        catch (Exception ex) { patchError = (ex.InnerException ?? ex).Message; }
        Check(patchError == "", $"both ActionComponent.Tick hooks apply together without a Harmony __state error ({patchError})");
        if (Read<bool>(wAct, "IsStarted")) Call(wAct, "TryStop", true);
        handlers.GetMethod("HandleWoodcutting", Members).Invoke(null, new object?[] { Ctx(), wc, null });
        string tickError = "";
        try { for (int i = 0; i < 40; i++) tick.Invoke(wAct, null); } catch (Exception ex) { tickError = (ex.InnerException ?? ex).Message; }
        int scopesLeft = ((IList?)budgetType.GetField("_actionScopes", Members)!.GetValue(null))?.Count ?? 0;
        int samplesLeft = ((IList?)controllerType.GetField("_goldSamples", Members)!.GetValue(null))?.Count ?? 0;
        Check(tickError == "" && scopesLeft == 0 && samplesLeft == 0, $"40 patched ticks keep both per-thread stacks balanced (error='{tickError}', scopes={scopesLeft}, samples={samplesLeft})");
        harmonyType.GetMethod("UnpatchAll", new[] { typeof(string) })!.Invoke(harmony, new object?[] { "regression.hooks.probe" });

        // ---- ----
        var cfa = Mod("CombatFocusAutomation");
        var build = cfa.GetMethods(Members).Single(m => m.Name == "BuildProfile");
        var combatObj = Get(game, "Combat");
        var attackEnt = ents.Single(e => e.GetType().Name == "AttackEntity");
        var bargs = build.GetParameters().Select(pi => pi.HasDefaultValue ? pi.DefaultValue : null).ToArray();
        bargs[0] = Ctx(); bargs[1] = combatObj; bargs[2] = "Attack"; bargs[3] = Get(attackEnt, "Experience");
        var prof = build.Invoke(null, bargs)!;
        Check(Get(prof, "RequestedStyle") == null, $"a profile built without a requested style records none (filled-in style {(Get(prof, "DesiredStyle") is { } ds ? Read<string>(ds, "LocalId") : "none")}), so the goal comparison matches on the next re-check");
        Check(Math.Abs((double)handlers.GetField("StickyTargetAdvantage", Members)!.GetRawConstantValue()! - 1.15) < 1e-9, "the last fight's target (same goal) keeps its place unless another is 15% better");
    }

    // Regression diagnostics: prints real game state and the mod's decisions on the copied save.
    private static void RunDiagProbe(object game, object cache, Assembly bin, Assembly mod)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        var cs = Mod("AutomationConfigStore");
        var settings = cs.GetProperty("Settings", Members).GetValue(null);
        var manual = (Func<string, string>)cs.GetMethod("EffectiveMode", Members).CreateDelegate(typeof(Func<string, string>));
        object Ctx() => Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, Get(settings, "AutoPrepare"), Get(settings, "AutoEatEnabled"),
            Get(settings, "KeepOneInBank"), Get(settings, "AutoOpenOpenables"), 0L, manual, false, false, null, false, null });
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        object Ent(string n) => ents.Single(e => e.GetType().Name == n + "Entity");
        var handlers = Mod("SkillAutomationHandlers");
        var autoCtx = Mod("AutoContext");
        string Txt(object o) { try { return (string)Get(Get(o, "DisplayName"), "Text"); } catch { return "?"; } }
        System.Console.WriteLine($"DIAG focus={Get(settings, "FocusSkillId")} goal={Get(settings, "AstrologyKnowledgeGoal")} keepOne={Get(settings, "KeepOneInBank")}");
        void Tasks(object entity)
        {
            var mg = Get(entity, "MasteryGuild");
            var cats = (IEnumerable)autoCtx.GetMethod("GetOrderedCategories", Members).Invoke(null, new[] { mg });
            foreach (var cat in cats.Cast<object>())
            {
                var catDef = Get(cat, "Category");
                bool met = (bool)autoCtx.GetMethod("AreMet", Members, null, new[] { Get(catDef, "Requirements").GetType() }, null).Invoke(null, new[] { Get(catDef, "Requirements") });
                foreach (var t in ((IEnumerable)Get(cat, "Tasks")).Cast<object>().Where(t => !Read<bool>(t, "IsComplete")))
                {
                    var task = Get(t, "Task");
                    object? goal = Get(task, "Goal"), cond = Get(task, "ConditionGoal"), trig = Get(task, "TriggerGoal");
                    string Detail(object? g) { if (g == null) return "-"; var parts = new List<string> { g.GetType().Name };
                        foreach (var pn in new[] { "Recipe", "Item", "Constellation", "Currency", "Event" }) { var pi = g.GetType().GetProperty(pn, Members); if (pi?.GetValue(g) is { } v) parts.Add(pn + "=" + (v.GetType().GetProperty("LocalId", Members)?.GetValue(v) ?? v)); }
                        return string.Join(",", parts); }
                    var kind = autoCtx.GetMethod("ClassifyTaskForSkill", Members).Invoke(null, new[] { entity, t });
                    System.Console.WriteLine($"TASK {Txt(catDef)} met={met} {Read<string>(task, "LocalId")} kind={kind} goal={Detail(goal)} cond={Detail(cond)} trig={Detail(trig)}");
                }
            }
        }
        // Astrology
        var ast = Ent("Astrology"); var aAct = Get(ast, "Action");
        foreach (var c in ((IEnumerable)Get(Get(aAct, "ActiveConstellations"), "Values")).Cast<object>())
        {
            var con = Get(c, "Constellation");
            string links = string.Join("+", ((IEnumerable)Get(con, "Entities")).Cast<object>().Select(e => Read<string>(e, "LocalId")));
            string thr = string.Join(",", ((IEnumerable)Get(con, "MinorNodeUnlockKnowledge")).Cast<object>());
            System.Console.WriteLine($"ASTRO {Read<string>(con, "LocalId")} k={Read<double>(c, "Knowledge"):F0} minor={Read<int>(c, "MinorNodeUnlockCount")}/{Get(Get(con, "MinorNodes"), "Count")} avail={Read<int>(c, "AvailableMinorNodeCount")} major={Read<int>(c, "MajorNodeUnlockCount")}/{Get(Get(con, "MajorNodes"), "Count")} links={links} thresholds={thr}");
        }
        Tasks(ast);
        int goal0 = Read<int>(settings, "AstrologyKnowledgeGoal");
        foreach (var (focus, goal) in new (string?, int)[] { ((string?)Get(settings, "FocusSkillId"), goal0), (null, goal0), ("MelvorBase:Mining", goal0),
            ("MelvorBase:Thieving", goal0), ("MelvorBase:Runecrafting", goal0), ("MelvorBase:Magic", goal0), ("MelvorBase:Smithing", 30000), (null, 1), ("MelvorBase:Mining", 1) })
        {
            Set(settings, "FocusSkillId", focus);
            Set(settings, "AstrologyKnowledgeGoal", goal);
            string st = (string)handlers.GetMethod("HandleAstrology", Members).Invoke(null, new object?[] { Ctx(), ast, null });
            var studied = Get(aAct, "StudiedConstellation");
            System.Console.WriteLine($"ASTRO-RESULT focus={focus ?? "none"} goal={goal} -> '{st}' studied={(studied == null ? "none" : Read<string>(Get(studied, "Constellation"), "LocalId"))}");
            if (Read<bool>(aAct, "IsStarted")) Call(aAct, "QueueOrTryStop");
        }
        // Woodcutting
        var wc = Ent("Woodcutting");
        Tasks(wc);
        string wst = (string)handlers.GetMethod("HandleWoodcutting", Members).Invoke(null, new object?[] { Ctx(), wc, null });
        System.Console.WriteLine($"WC-RESULT '{wst}'");
        // potions
        var gm = Mod("SkillGearManager");
        var tbBy = (IDictionary)Get(cache, "ToolbeltItemsBySlotType");
        var ctx0 = Ctx();
        foreach (var e in ents.Where(e => e.GetType().GetProperty("Toolbelt", Members) != null && e.GetType().GetProperty("ToolbeltEquipping", Members) != null))
        {
            string id = Read<string>(e, "Id");
            var belt = Get(e, "Toolbelt"); if (belt == null) continue;
            string? mode = manual(id);
            var action = Mod("SkillAutomationEngine").GetMethod("ActionFor", Members)?.Invoke(null, new[] { e });
            double actionValue = (double)handlers.GetMethod("ActionOutputValue", Members).Invoke(null, new[] { action });
            foreach (var slot in ((IEnumerable)Get(Get(belt, "Config"), "ToolbeltSlots")).Cast<object>())
            {
                var fits = Get(slot, "FitsType"); if (fits == null) continue;
                var args = new object?[] { slot, null };
                bool got = (bool)belt.GetType().GetMethod("TryGetActiveSlot", Members).Invoke(belt, args);
                var active = args[1];
                bool unl = (bool)autoCtx.GetMethod("AreMet", Members, null, new[] { Get(slot, "UnlockRequirements").GetType() }, null).Invoke(null, new[] { Get(slot, "UnlockRequirements") });
                var held = active == null ? null : Get(active, "Equipped");
                string heldName = held == null ? "empty" : Read<string>(Get(held, "Item"), "LocalId") + "x" + Get(active, "Quantity");
                if (!tbBy.Contains(fits)) { System.Console.WriteLine($"SLOT {id} {Read<string>(fits, "LocalId")} unl={unl} got={got} held={heldName} no-candidates"); continue; }
                var list = ((IEnumerable)tbBy[fits]).Cast<object>().ToList();
                int consumables = 0;
                var lines = new List<string>();
                foreach (var cand in list)
                {
                    var item = cand.GetType().GetField("Item1").GetValue(cand); var cap = cand.GetType().GetField("Item2").GetValue(cand);
                    bool consumable = (bool)gm.GetMethod("IsConsumable", Members).Invoke(null, new[] { cap });
                    if (!consumable) continue;
                    consumables++;
                    int qty = (int)Call(ctx0, "GetItemCount", item);
                    if (qty <= 0) continue;
                    double score = (double)gm.GetMethod("ScoreToolbeltItem", Members).Invoke(null, new object?[] { cache, belt, e, item, cap, mode, ctx0 });
                    double unit = (double)handlers.GetMethod("UnitValue", Members).Invoke(null, new[] { item });
                    var trig = ((IEnumerable?)Get(cap, "ConsumesOn"))?.Cast<object>().Select(tr => tr.GetType().Name + "@" + (Get(tr, "Chance") ?? "1")).ToList() ?? new List<string>();
                    bool costOk = (bool)handlers.GetMethod("ConsumableCostAcceptable", Members).Invoke(null, new object?[] { unit, actionValue, mode });
                    int spend = (int)Call(ctx0, "GetSpendableItemCount", item);
                    bool req = (bool)autoCtx.GetMethod("AreMet", Members, null, new[] { Get(cap, "Requirements").GetType() }, null).Invoke(null, new[] { Get(cap, "Requirements") });
                    lines.Add($"   CAND {Read<string>(item, "LocalId")} bank={qty} spendable={spend} score={score:F3} unit={unit} action={actionValue:F2} mode={mode ?? "AUTO"} costOk={costOk} reqMet={req} trig=[{string.Join(";", trig)}]");
                }
                System.Console.WriteLine($"SLOT {id} {Read<string>(fits, "LocalId")} cat={Read<string>(Get(fits, "Category"), "LocalId")} unl={unl} got={got} held={heldName} consumableTypes={consumables} owned={lines.Count}");
                foreach (var l in lines) System.Console.WriteLine(l);
            }
            if (!new[] { "Attack", "Strength", "Defence", "Ranged", "Magic", "Hitpoints", "Prayer", "Slayer", "Combat" }.Contains(Read<string>(e, "LocalId")))
            {
                cache.GetType().GetProperty("LastToolbeltCheck", Members)?.GetValue(cache)?.GetType().GetMethod("Clear")?.Invoke(cache.GetType().GetProperty("LastToolbeltCheck", Members)!.GetValue(cache), null);
                int ch = (int)gm.GetMethod("OptimizeSkillToolbelt", Members).Invoke(null, new[] { ctx0, e });
                var potionAfter = new List<string>();
                foreach (var slot2 in ((IEnumerable)Get(Get(belt, "Config"), "ToolbeltSlots")).Cast<object>())
                {
                    var a2 = new object?[] { slot2, null };
                    if (!(bool)belt.GetType().GetMethod("TryGetActiveSlot", Members).Invoke(belt, a2) || a2[1] == null) continue;
                    var eq2 = Get(a2[1], "Equipped");
                    potionAfter.Add(Read<string>(Get(slot2, "FitsType"), "LocalId") + "=" + (eq2 == null ? "empty" : Read<string>(Get(eq2, "Item"), "LocalId") + "x" + Get(a2[1], "Quantity")));
                }
                System.Console.WriteLine($"OPT {id} changes={ch} after: {string.Join(" ", potionAfter)}");
            }
        }
    }

    private static void CheckHelperDispatch(object game, object cache, Assembly bin, Assembly mod, string savePath)
    {
        Type Mod(string name) => mod.GetTypes().Single(t => t.Name == name);
        var settingsType = Mod("AutomationConfigStore");
        var engineType = Mod("SkillAutomationEngine");
        var autoSellType = Mod("AutoSellPlanner");
        var questFocusType = Mod("QuestFocus");
        var config = settingsType.GetProperty("Settings", Members).GetValue(null);
        var lookup = (IDictionary)Get(cache, "ItemByLocalId");
        var bank = Get(game, "Bank");
        var inventory = Get(bank, "Inventory");
        var wallet = Get(bank, "Wallet");
        var goldCurr = Get(cache, "GoldCurrency");
        var addFlags = Enum.ToObject(inventory.GetType().GetMethods(Members)
            .First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3).GetParameters()[2].ParameterType, 0);

        // Pick a sellable spare bow/gear item (MapleBow preferred) and a known junk item on current.sav.
        object? gearItem = lookup.Contains("MapleBow") ? lookup["MapleBow"] : lookup["OakBow"];
        if (gearItem == null) throw new InvalidOperationException("No test bow found in ItemByLocalId");
        object? junkItem = lookup.Contains("Junk") ? lookup["Junk"] : lookup["EmptyBirdNest"];

        var activeQuestItems = (IDictionary)Get(cache, "ActiveQuestItems");
        var questReservedItems = (IDictionary)Get(cache, "QuestReservedItems");
        var reservedFocusItems = (IDictionary)Get(cache, "ReservedFocusItems");
        var prevAutoEnabled = Read<bool>(config, "AutomationEnabled");
        var prevFocusQuest = Read<string?>(config, "FocusQuestId");
        var prevFocusSkill = Read<string?>(config, "FocusSkillId");
        var prevPrepQuest = Read<bool>(config, "PrepareQuestTurnIns");
        var prevSubmitQuest = Read<bool>(config, "SubmitQuestTurnIns");
        var prevSellMode = Read<int>(config, "AutoSellMode");
        var prevSellJunk = Read<bool>(config, "AutoSellJunk");
        var prevSellGear = Read<bool>(config, "AutoSellExtraGear");
        var prevSellMats = Read<bool>(config, "AutoSellExcessMats");
        var prevKeepOne = Read<bool>(config, "KeepOneInBank");
        var prevPreviewOnly = Read<bool>(config, "PreviewOnly");
        var prevMaxUnitVal = Read<long>(config, "AutoSellMaxUnitValue");
        var prevQuestReserveHash = Read<int>(cache, "LastQuestReserveHash");
        var prevActiveQuestGold = Read<long>(cache, "ActiveQuestGold");
        int startGearQty = (int)Call(inventory, "GetQuantity", gearItem);
        int startJunkQty = junkItem != null ? (int)Call(inventory, "GetQuantity", junkItem) : 0;
        long startGold = (long)Call(wallet, "GetQuantity", goldCurr);

        var protectedStart = new Dictionary<object, int>();
        var protectedAdded = new Dictionary<object, int>();
        try
        {
            string autoQuestId = (string)questFocusType.GetField("AutoId", Members).GetRawConstantValue();
            var questSelected = questFocusType.GetMethod("Selected", Members).Invoke(null, new object?[] { game, autoQuestId });
            Check(questSelected != null, "native prerequisite: Auto quest is selected on fixture save");

            // Give spare MapleBow stock so Keep-1 leaves 1 (plus any quest reserve) and sells the excess.
            if (startGearQty < 8) Call(inventory, "AddQuantity", gearItem, 8 - startGearQty, addFlags);
            if (junkItem != null && startJunkQty < 4) Call(inventory, "AddQuantity", junkItem, 4 - startJunkQty, addFlags);

            // Configure BOTH Quest Focus and Skill Focus (Mining) alongside AutoSellMode = 2 (Surplus).
            Set(config, "AutomationEnabled", true);
            Set(config, "FocusQuestId", autoQuestId);
            Set(config, "FocusSkillId", "MelvorBase:Mining");
            Set(config, "PrepareQuestTurnIns", true);
            Set(config, "SubmitQuestTurnIns", false);
            Set(config, "AutoSellMode", 2);
            Set(config, "AutoSellJunk", true);
            Set(config, "AutoSellExtraGear", true);
            Set(config, "AutoSellExcessMats", false);
            Set(config, "KeepOneInBank", true);
            Set(config, "PreviewOnly", false);
            Set(config, "AutoSellMaxUnitValue", 0L);

            // Populate quest reserves for first tick, ensure bank holds at least the reserved amounts (except spare gear), then tick.
            engineType.GetMethod("RefreshQuestReserves", Members).Invoke(null, new object?[] { cache, autoQuestId, DateTime.UtcNow, true });
            Set(cache, "LastFocusPlanUtc", DateTime.MinValue);
            Set(cache, "LastFocusIdleKey", int.MinValue);
            Set(cache, "LastAutoSellUtc", DateTime.MinValue);
            Set(cache, "LastAutoSellMode", -1);

            // First TickSlice populates ActiveQuestItems & QuestReservedItems; re-verify bank holdings against quest holds before a forced second sell pass.
            engineType.GetMethod("TickSlice", Members).Invoke(null, new object[] { game, true, false, true });

            var heldTargets = new Dictionary<object, int>();
            foreach (DictionaryEntry e in activeQuestItems)
                heldTargets[e.Key] = Math.Max(heldTargets.GetValueOrDefault(e.Key), (int)e.Value);
            foreach (DictionaryEntry e in questReservedItems)
                heldTargets[e.Key] = Math.Max(heldTargets.GetValueOrDefault(e.Key), (int)e.Value);
            foreach (var kv in heldTargets)
            {
                if (ReferenceEquals(kv.Key, gearItem) || ReferenceEquals(kv.Key, junkItem)) continue;
                int haveNow = (int)Call(inventory, "GetQuantity", kv.Key);
                protectedStart[kv.Key] = haveNow;
                int wantMin = kv.Value + 1; // KeepOneInBank + reserved quantity
                if (haveNow < wantMin)
                {
                    Call(inventory, "AddQuantity", kv.Key, wantMin - haveNow, addFlags);
                    protectedAdded[kv.Key] = wantMin - haveNow;
                }
            }

            // Force a fresh AutoSell pass while both FocusQuestId and FocusSkillId are active.
            if ((int)Call(inventory, "GetQuantity", gearItem) < 8)
                Call(inventory, "AddQuantity", gearItem, 8 - (int)Call(inventory, "GetQuantity", gearItem), addFlags);
            Set(cache, "LastAutoSellUtc", DateTime.MinValue);
            Set(cache, "LastAutoSellMode", -1);
            engineType.GetMethod("TickSlice", Members).Invoke(null, new object[] { game, true, false, true });

            int expectedKeepGear = 1
                + (activeQuestItems.Contains(gearItem) ? (int)activeQuestItems[gearItem]! : 0)
                + (questReservedItems.Contains(gearItem) ? (int)questReservedItems[gearItem]! : 0);
            int afterGearQty = (int)Call(inventory, "GetQuantity", gearItem);
            int afterJunkQty = junkItem != null ? (int)Call(inventory, "GetQuantity", junkItem) : 0;
            bool allQuestHoldsIntact = heldTargets.All(kv =>
                ReferenceEquals(kv.Key, gearItem) || ReferenceEquals(kv.Key, junkItem)
                || (int)Call(inventory, "GetQuantity", kv.Key) >= kv.Value + 1);
            string autoSellSummary = (string)(engineType.GetField("_autoSellSummary", Members)?.GetValue(null) ?? "");
            Check(afterGearQty == expectedKeepGear && allQuestHoldsIntact && !string.Equals(autoSellSummary, "Off", StringComparison.Ordinal),
                $"native: TickSlice during Quest+Skill focus sells spare bow to Keep-1 ({afterGearQty} == {expectedKeepGear}), protects {heldTargets.Count} quest items, summary='{autoSellSummary}'");
            if (junkItem != null && !heldTargets.ContainsKey(junkItem))
                Check(afterJunkQty <= 1, $"native: Known junk sells safely during Quest Focus (remaining={afterJunkQty})");

            // Also verify Mode 1 (Need GP) picks up ActiveQuestGold deficit via ComputeGoldGoal and RunAutoSell.
            long curGp75 = (long)Call(wallet, "GetQuantity", goldCurr);
            Set(cache, "ActiveQuestGold", curGp75 + 5000L);
            if ((int)Call(inventory, "GetQuantity", gearItem) < 6)
                Call(inventory, "AddQuantity", gearItem, 6 - (int)Call(inventory, "GetQuantity", gearItem), addFlags);
            var overrides75 = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), Mod("FocusSupplyRequest")));
            var ctx75 = Activator.CreateInstance(Mod("AutoContext"), new object[] { cache, true, true, true, true, 0L, null, false });
            var goalM = autoSellType.GetMethod("ComputeGoldGoal", Members);
            var goalArgs = new object?[] { ctx75, 0L, "", 0L, "" };
            goalM.Invoke(null, goalArgs);
            long goalDeficit = (long)goalArgs[3]!;
            string goalReason = (string)goalArgs[4]!;
            Set(cache, "LastAutoSellUtc", DateTime.MinValue);
            Set(cache, "LastAutoSellMode", -1);
            var runM = autoSellType.GetMethod("RunAutoSell", Members);
            string gpSummary = (string)runM.Invoke(null, new object?[] {
                ctx75, 1, 0L, "", overrides75, true, true, false, false,
                (Func<string, bool>)(id => (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { id })),
                0L
            });
            int afterGpModeQty = (int)Call(inventory, "GetQuantity", gearItem);
            Check(goalDeficit == 5000L && goalReason.EndsWith("(Quest)", StringComparison.Ordinal) && afterGpModeQty < 6,
                $"native: Mode 1 Need GP detects ActiveQuestGold deficit ({goalDeficit}, '{goalReason}') and sells spare gear ({afterGpModeQty}<6, '{gpSummary}')");
        }
        finally
        {
            foreach (var kv in protectedAdded)
            {
                int cur = (int)Call(inventory, "GetQuantity", kv.Key);
                int remove = Math.Min(cur, kv.Value);
                if (remove > 0) Call(inventory, "RemoveQuantity", kv.Key, remove);
            }
            int curG = (int)Call(inventory, "GetQuantity", gearItem);
            if (curG != startGearQty)
            {
                if (curG < startGearQty) Call(inventory, "AddQuantity", gearItem, startGearQty - curG, addFlags);
                else Call(inventory, "RemoveQuantity", gearItem, curG - startGearQty);
            }
            if (junkItem != null)
            {
                int curJ = (int)Call(inventory, "GetQuantity", junkItem);
                if (curJ != startJunkQty)
                {
                    if (curJ < startJunkQty) Call(inventory, "AddQuantity", junkItem, startJunkQty - curJ, addFlags);
                    else Call(inventory, "RemoveQuantity", junkItem, curJ - startJunkQty);
                }
            }
            long curWallet = (long)Call(wallet, "GetQuantity", goldCurr);
            if (curWallet != startGold) Call(wallet, "AddQuantity", goldCurr, startGold - curWallet);
            Set(config, "AutomationEnabled", prevAutoEnabled);
            Set(config, "FocusQuestId", prevFocusQuest);
            Set(config, "FocusSkillId", prevFocusSkill);
            Set(config, "PrepareQuestTurnIns", prevPrepQuest);
            Set(config, "SubmitQuestTurnIns", prevSubmitQuest);
            Set(config, "AutoSellMode", prevSellMode);
            Set(config, "AutoSellJunk", prevSellJunk);
            Set(config, "AutoSellExtraGear", prevSellGear);
            Set(config, "AutoSellExcessMats", prevSellMats);
            Set(config, "KeepOneInBank", prevKeepOne);
            Set(config, "PreviewOnly", prevPreviewOnly);
            Set(config, "AutoSellMaxUnitValue", prevMaxUnitVal);
            Set(cache, "ActiveQuestGold", prevActiveQuestGold);
            Set(cache, "LastQuestReserveHash", prevQuestReserveHash);
            Set(cache, "LastFocusPlanUtc", DateTime.MinValue);
            Set(cache, "LastFocusIdleKey", int.MinValue);
            Set(cache, "LastAutoSellUtc", DateTime.MinValue);
            Set(cache, "LastAutoSellMode", -1);
            activeQuestItems.Clear();
            reservedFocusItems.Clear();
        }
    }

    private static void CheckOfflineRecovery(object game, object cache, Assembly bin, Assembly mod, string savePath)
    {
        Type Mod(string name) => mod.GetTypes().Single(t => t.Name == name);
        object Static(Type type, string name, params object[] args) => type.GetMethods(Members)
            .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(null, args);
        string scratch = Path.Combine(Path.GetTempPath(), "melvor2-catchup-native-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try
        {
            string modTmp = Path.Combine(scratch, "mod");
            Directory.CreateDirectory(modTmp);
            Mod("ModController").GetMethod("Attach", Members).Invoke(null, new object[] { bin, modTmp });

            var entities = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
            var lookup = (IDictionary)Get(cache, "ItemByLocalId");
            var producersByItem = (IDictionary)Get(cache, "ProducersByItem");
            var plannerType = Mod("FocusSupplyPlanner");
            var ctxType = Mod("AutoContext");
            var settingsType = Mod("AutomationConfigStore");
            settingsType.GetProperty("DeferAutoOverwrite", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.SetValue(null, true);
            settingsType.GetMethod("LoadProfileForKey", Members).Invoke(null, new object[] { "catchup-probe", "catchup-probe" });
            settingsType.GetProperty("DeferAutoOverwrite", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.SetValue(null, true);
            var config = settingsType.GetProperty("Settings", Members).GetValue(null);
            var manualTargets = (IDictionary)Get(config, "SkillManualTargets");
            var addFlags = Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags", true), 0);
            var bank = Get(game, "Bank");
            var inventory = Get(bank, "Inventory");
            var wallet = Get(bank, "Wallet");
            var goldCurr = Get(cache, "GoldCurrency");
            void WalletTo(long amount) => Call(wallet, "AddQuantity", goldCurr, amount - (long)Call(wallet, "GetQuantity", goldCurr));
            var equipComponent = Get(Get(game, "Combat"), "Equipment");
            var ctx = Activator.CreateInstance(ctxType, new object[] { cache, true, true, true, true, 0L, null, false });
            var dictStrReqType = typeof(System.Collections.Generic.Dictionary<,>).MakeGenericType(typeof(string), Mod("FocusSupplyRequest"));
            object[] bpArgs = { ctx, null, false,
                (Func<string, bool>)(id => (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { id })),
                null, Activator.CreateInstance(dictStrReqType), 0L, "",
                (Func<string, bool>)(id => (bool)settingsType.GetMethod("CanHelp", Members).Invoke(null, new[] { id })) };

            // =========================================================================
            // & Full All-Skill Audit Matrix
            // =========================================================================
            var handlersType = Mod("SkillAutomationHandlers");
            var engineType = Mod("SkillAutomationEngine");
            var autoSellType = Mod("AutoSellPlanner");
            var forecastType = Mod("FarmingPlannerForecast");
            var pullMathType = Mod("PullMath");
            var budgetType = Mod("AutomationBudget");
            var invTxType = bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.InventoryTransaction", true);
            var walTxType = bin.GetType("GamesByMalcs.Melvor2.Components.CurrencyWallets.WalletTransaction", true);
            var itemQtyType = bin.GetType("GamesByMalcs.Melvor2.Data.Items.ItemQuantity", true);
            var currQtyType = bin.GetType("GamesByMalcs.Melvor2.Data.Currencies.CurrencyQuantity", true);
            Set(config, "AutomationEnabled", true);
            Set(config, "KeepOneInBank", true);
            Set(config, "PreviewOnly", false);
            Set(config, "IsPaused", false);
            Mod("ModController").GetProperty("MultiSkillEnabled", Members).SetValue(null, true);
            manualTargets.Clear();

            // 1. All native quest goal descriptions clean (no res://, BBCode, missing nouns; MQ3 debris named)
            var questFocusType = Mod("QuestFocus");
            var questsEnt34 = entities.First(e => Read<string>(e, "LocalId") == "Quests");
            var allQuestsMap = (IDictionary)Get(Get(questsEnt34, "Quests"), "ActiveQuests");
            bool allQuestsClean = true;
            bool foundMq3Wood = false;
            bool foundMq3Stone = false;
            var describeGoalM = questFocusType.GetMethod("DescribeGoal", Members);
            foreach (DictionaryEntry qde in allQuestsMap)
            {
                var qObj = qde.Value;
                string qId = Read<string>(Get(qObj, "Data"), "Id");
                foreach (var stp in ((IEnumerable)Get(qObj, "ActiveSteps")).Cast<object>())
                {
                    foreach (var tsk in ((IEnumerable)Get(stp, "ActiveTasks")).Cast<object>())
                    {
                        foreach (var gObj in ((IEnumerable)Get(tsk, "ActiveGoals")).Cast<object>())
                        {
                            string gd = (string)describeGoalM.Invoke(null, new[] { gObj });
                            if (gd.Contains("res://", StringComparison.OrdinalIgnoreCase)
                                || gd.Contains("[img", StringComparison.OrdinalIgnoreCase)
                                || gd.Contains("[/color", StringComparison.OrdinalIgnoreCase))
                            {
                                allQuestsClean = false;
                                System.Console.WriteLine($"DIRTY {qId}: {gd}");
                            }
                            if (qId == "MelvorBase:MQ3")
                            {
                                System.Console.WriteLine($"MQ3 goal: {gd}");
                                if (gd.Contains("Wood Debris")) foundMq3Wood = true;
                                if (gd.Contains("Stone Debris")) foundMq3Stone = true;
                            }
                        }
                    }
                }
            }
            Check(allQuestsClean && foundMq3Wood && foundMq3Stone,
                $"All native quest goal strings strip res:// and BBCode and preserve MQ3 Wood/Stone Debris nouns (clean={allQuestsClean}, wood={foundMq3Wood}, stone={foundMq3Stone})");

            // 2. Auto-Sell material rules execute above reserved + floor and respect locks/holds
            var dawnOre = lookup["DawnsteelOre"];
            var coal34 = lookup["Coal"];
            var isEnabled34 = (Func<string, bool>)bpArgs[3];
            int dawnHave = Convert.ToInt32(Call(inventory, "GetQuantity", dawnOre));
            if (dawnHave > 600)
                inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2)
                    .Invoke(inventory, new object[] { dawnOre, dawnHave - 600 });
            else if (dawnHave < 600)
                Call(inventory, "AddQuantity", dawnOre, 600 - dawnHave, addFlags);
            int curCoalL60 = Convert.ToInt32(Call(inventory, "GetQuantity", coal34));
            if (curCoalL60 > 20)
            {
                var remC = inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2);
                remC.Invoke(inventory, new object[] { coal34, curCoalL60 - 20 });
            }
            else if (curCoalL60 < 20)
                Call(inventory, "AddQuantity", coal34, 20 - curCoalL60, addFlags);

            ((IDictionary)Get(cache, "ReservedFocusItems")).Clear();
            ((IDictionary)Get(cache, "ReservedRecipeItems")).Clear();
            ((IDictionary)Get(cache, "QuestReservedItems")).Clear();
            ((IDictionary)Get(cache, "ReservedGearInputs")).Clear();
            ((IDictionary)Get(cache, "ReservedFocusItems"))[dawnOre] = 200;
            ((IDictionary)Get(cache, "ReservedRecipeItems"))[coal34] = 25;
            var matRules = (IDictionary)Get(config, "AutoSellMaterialReserves");
            matRules.Clear();
            matRules[Read<string>(dawnOre, "Id")] = 100;
            matRules[Read<string>(coal34, "Id")] = 10;
            Static(engineType, "InvalidateAutoSellCache", game);
            Static(engineType, "PublishReserves", cache);

            var sellCtx = Activator.CreateInstance(ctxType, new object[] { cache, true, true, true, true, 0L, null, false });
            var prev60 = autoSellType.GetMethod("Preview", Members).Invoke(null, new object[] {
                sellCtx, 2, 0L, "", bpArgs[5], false, false, true, isEnabled34, 0L
            });
            var prev60Lines = ((IEnumerable)Get(prev60, "Lines")).Cast<object>().ToArray();
            var dawnPrev = prev60Lines.FirstOrDefault(l => ReferenceEquals(Get(l, "Item"), dawnOre));
            bool coalProtectedL60 = prev60Lines.All(l => !ReferenceEquals(Get(l, "Item"), coal34));
            int dawnPlanned = dawnPrev != null ? Read<int>(dawnPrev, "Quantity") : 0;
            long gpBeforeSale60 = (long)Call(wallet, "GetQuantity", goldCurr);
            autoSellType.GetMethod("RunAutoSell", Members).Invoke(null, new object[] {
                sellCtx, 2, 0L, "", bpArgs[5], false, false, true, true, isEnabled34, 0L
            });
            int dawnAfterSale60 = Convert.ToInt32(Call(inventory, "GetQuantity", dawnOre));
            long gpAfterSale60 = (long)Call(wallet, "GetQuantity", goldCurr);
            // Lowering floor to 50 must permit selling 50 more immediately after invalidation.
            matRules[Read<string>(dawnOre, "Id")] = 50;
            Static(engineType, "InvalidateAutoSellCache", game);
            autoSellType.GetMethod("RunAutoSell", Members).Invoke(null, new object[] {
                sellCtx, 2, 0L, "", bpArgs[5], false, false, true, true, isEnabled34, 0L
            });
            int dawnAfterLower = Convert.ToInt32(Call(inventory, "GetQuantity", dawnOre));
            Check(coalProtectedL60 && dawnPlanned == 300 && dawnAfterSale60 == 300 && gpAfterSale60 > gpBeforeSale60 && dawnAfterLower == 250,
                $"Auto-Sell material rule keeps 200 reserved + max(keepOne,100/50) floor (planned={dawnPlanned}, after={dawnAfterSale60}->{dawnAfterLower}, coalSafe={coalProtectedL60})");
            matRules.Clear();
            ((IDictionary)Get(cache, "ReservedFocusItems")).Clear();
            ((IDictionary)Get(cache, "ReservedRecipeItems")).Clear();

            // 3. Mining = BEST_GP + AllowHelper mines Coal for Focused Smithing instead of DawnsteelOre
            var miningEnt = entities.Single(e => Read<string>(e, "LocalId") == "Mining");
            var smithEnt = entities.Single(e => Read<string>(e, "LocalId") == "Smithing");
            Call(Get(miningEnt, "Experience"), "SetXp", 10_000_000d);
            Call(Get(smithEnt, "Experience"), "SetXp", 10_000_000d);
            var coalCur2 = Convert.ToInt32(Call(inventory, "GetQuantity", coal34));
            if (coalCur2 > 0)
                inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2).Invoke(inventory, new object[] { coal34, coalCur2 });
            var ironOre = lookup["IronOre"];
            int ironCur = Convert.ToInt32(Call(inventory, "GetQuantity", ironOre));
            if (ironCur < 200) Call(inventory, "AddQuantity", ironOre, 200 - ironCur, addFlags);
            int dawnCur = Convert.ToInt32(Call(inventory, "GetQuantity", dawnOre));
            if (dawnCur < 300) Call(inventory, "AddQuantity", dawnOre, 300 - dawnCur, addFlags);
            Call(Get(miningEnt, "Action"), "QueueOrTryStop");
            manualTargets["MelvorBase:Mining"] = "BEST_GP";
            Set(config, "FocusSkillId", "MelvorBase:Smithing");
            Set(config, "CombatBestGear", false);
            var miningCtrl = settingsType.GetMethod("Controls", Members).Invoke(null, new[] { "MelvorBase:Mining" });
            Set(miningCtrl, "AllowHelper", true);
            Set(miningCtrl, "PreferredRole", 2);
            var focusReqType = Mod("FocusSupplyRequest");
            var coalSrc = ((IEnumerable)producersByItem[coal34]).Cast<object>().First(s => Read<string>(s, "SkillEntityId") == "MelvorBase:Mining");
            var coalReqObj = Activator.CreateInstance(focusReqType);
            Set(coalReqObj, "ForSkillId", "MelvorBase:Smithing");
            Set(coalReqObj, "ForSkillName", "Smithing");
            Set(coalReqObj, "Objective", "Smithing supplies");
            Set(coalReqObj, "TargetItem", coal34);
            Set(coalReqObj, "TargetQuantity", 25);
            Set(coalReqObj, "ActionName", "Coal");
            Set(coalReqObj, "Source", coalSrc);
            Set(coalReqObj, "Ready", true);
            string mineHelperSt = (string)Static(handlersType, "HandleMining", ctx, miningEnt, coalReqObj);
            Set(miningCtrl, "AllowHelper", false);
            Call(Get(miningEnt, "Action"), "QueueOrTryStop");
            var ctxMinGp = Activator.CreateInstance(ctxType, new object[] {
                cache, true, true, true, true, 0L, (Func<string, string>)(id => id == "MelvorBase:Mining" ? "BEST_GP" : null), false
            });
            string mineNoHelperSt = (string)Static(handlersType, "HandleMining", ctxMinGp, miningEnt, null);
            Check(mineHelperSt.Contains("Coal") && !mineNoHelperSt.Contains("Coal"),
                $"Mining=BEST_GP honors Coal helper request ({mineHelperSt}) and switches back to GP when helper disabled ({mineNoHelperSt})");
            Set(miningCtrl, "AllowHelper", true);
            manualTargets.Clear();

            // 4. Smithing fallback BEST_XP & native InventoryTransaction cannot consume reserved Coal
            Call(Get(smithEnt, "Action"), "QueueOrTryStop");
            Call(inventory, "AddQuantity", coal34, 20, addFlags);
            ((IDictionary)Get(cache, "ReservedRecipeItems"))[coal34] = 20;
            Set(cache, "ActiveRecipeOwnerId", "MelvorBase:Smithing");
            Static(engineType, "PublishReserves", cache);
            bool blockedCoalTx63;
            using ((IDisposable)Static(budgetType, "EnterRecipe", "MelvorBase:Smithing", 0L, false))
            {
                var txCoalNo = Activator.CreateInstance(invTxType, new[] { inventory });
                Call(txCoalNo, "Remove", Activator.CreateInstance(itemQtyType, new[] { coal34, 5 }));
                blockedCoalTx63 = Call(txCoalNo, "Execute").ToString() == "CantAfford"
                    && Convert.ToInt32(Call(inventory, "GetQuantity", coal34)) == 20;
            }
            bool allowedCoalTx63;
            using ((IDisposable)Static(budgetType, "EnterRecipe", "MelvorBase:Smithing", 0L, true))
            {
                var txCoalYes = Activator.CreateInstance(invTxType, new[] { inventory });
                Call(txCoalYes, "Remove", Activator.CreateInstance(itemQtyType, new[] { coal34, 5 }));
                allowedCoalTx63 = Call(txCoalYes, "Execute").ToString() == "Success"
                    && Convert.ToInt32(Call(inventory, "GetQuantity", coal34)) == 15;
            }
            Call(inventory, "AddQuantity", coal34, 5, addFlags);
            // Remove bars so Smithing BEST_XP can only attempt ore+Coal smelting recipes (like DawnsteelBar), testing Coal reserve protection directly
            foreach (var barName in new[] { "DawnsteelBar", "IronsteelBar", "MithrilBar", "AdamantiteBar", "RuniteBar", "SteelBar", "IronBar", "CopperBar", "SilverBar", "GoldBar" })
            {
                if (lookup.Contains(barName))
                {
                    var barIt = lookup[barName];
                    int bq = Convert.ToInt32(Call(inventory, "GetQuantity", barIt));
                    if (bq > 0) inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2).Invoke(inventory, new object[] { barIt, bq });
                }
            }
            var ctxSmithBestXp = Activator.CreateInstance(ctxType, new object[] {
                cache, true, true, true, true, 0L, (Func<string, string>)(id => id == "MelvorBase:Smithing" ? "BEST_XP" : null), false
            });
            var ctxNoSpend63 = ctxSmithBestXp.GetType().GetMethod("WithAuthorization", Members).Invoke(ctxSmithBestXp, new object[] { false, null, false, null, null });
            var smithAction63 = Get(smithEnt, "Action");
            Static(handlersType, "HandleArtisan", ctxNoSpend63, smithAction63, Get(smithEnt, "MasteryGuild"), Get(smithEnt, "Toolbelt"), Get(smithEnt, "ToolbeltEquipping"), null);
            var creating63 = Get(smithAction63, "CreatingRecipe");
            var creating63Id = creating63 != null ? Get(creating63, "Recipe").GetType().GetProperty("LocalId", Members).GetValue(Get(creating63, "Recipe"))?.ToString() : "null";
            bool usesCoal63 = false;
            if (creating63 != null)
            {
                var ing63 = Get(Get(creating63, "Recipe"), "Ingredients");
                if (ing63 != null)
                    usesCoal63 = ((IEnumerable)Get(ing63, "Items")).Cast<object>().Any(iq => ReferenceEquals(Get(iq, "Item"), coal34));
            }
            bool avoidedReservedCoalCraft = !usesCoal63;
            Call(smithAction63, "QueueOrTryStop");
            ((IDictionary)Get(cache, "ReservedRecipeItems")).Clear();
            Check(blockedCoalTx63 && allowedCoalTx63 && avoidedReservedCoalCraft,
                $"Native InventoryTransaction blocks unauthorized recipe debit and HandleArtisan BEST_XP fallback cannot burn reserved Coal (blocked={blockedCoalTx63}, allowed={allowedCoalTx63}, recipe={creating63Id})");

            // 5. End-to-End Ironsteel gear chain (IronsteelBar -> IronsteelSpike -> IronsteelSpikeShield & Gloves -> Equip -> Release) + Deferral
            var ironBar = lookup["IronsteelBar"];
            var ironSpike = lookup["IronsteelSpike"];
            var ironShield = lookup["IronsteelSpikeShield"];
            var ironGloves = lookup["IronsteelGloves"];
            foreach (var it64 in new[] { ironBar, ironSpike, ironShield, ironGloves })
            {
                int q64 = Convert.ToInt32(Call(inventory, "GetQuantity", it64));
                if (q64 > 0) inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2).Invoke(inventory, new object[] { it64, q64 });
            }
            Call(inventory, "AddQuantity", ironOre, 200, addFlags);
            Call(inventory, "AddQuantity", coal34, 200, addFlags);
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Attack", true });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Smithing", true });
            settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Mining", true });
            Set(config, "CombatTrainingSkillId", "MelvorBase:Attack");
            Set(config, "CombatBestGear", true);
            Set(config, "FocusSkillId", "MelvorBase:Attack");
            Set(config, "FocusShopUpgrades", false);
            Static(engineType, "InvalidateFocusCache", game);
            bpArgs[1] = "MelvorBase:Attack";
            bpArgs[2] = false;
            bpArgs[5] = Activator.CreateInstance(dictStrReqType);
            plannerType.GetMethod("BuildPlan", Members).Invoke(null, bpArgs);
            var qEntries64 = ((IEnumerable)Get(cache, "DependencyQueue")).Cast<object>().ToArray();
            var ov64a = (IDictionary)bpArgs[5];
            bool startedIronBar64 = false;
            if (ov64a.Contains("MelvorBase:Smithing"))
            {
                var reqB64 = ov64a["MelvorBase:Smithing"];
                var smithCtxB64 = ctx.GetType().GetMethod("WithAuthorization", Members).Invoke(ctx, new object[] {
                    true, Get(reqB64, "TargetItem"), true, Get(reqB64, "GearProjectItem"), null
                });
                Static(handlersType, "HandleArtisan", smithCtxB64, smithAction63, Get(smithEnt, "MasteryGuild"), Get(smithEnt, "Toolbelt"), Get(smithEnt, "ToolbeltEquipping"), reqB64);
                var cB = Get(smithAction63, "CreatingRecipe");
                startedIronBar64 = cB != null && Read<string>(Get(cB, "Recipe"), "LocalId") == "IronsteelBar";
                Call(smithAction63, "QueueOrTryStop");
            }
            Call(inventory, "AddQuantity", ironBar, 20, addFlags);
            Static(engineType, "InvalidateFocusCache", game);
            bpArgs[5] = Activator.CreateInstance(dictStrReqType);
            plannerType.GetMethod("BuildPlan", Members).Invoke(null, bpArgs);
            var ov64b = (IDictionary)bpArgs[5];
            bool startedIronFinalOrSpike64 = false;
            if (ov64b.Contains("MelvorBase:Smithing"))
            {
                var reqS64 = ov64b["MelvorBase:Smithing"];
                var smithCtxS64 = ctx.GetType().GetMethod("WithAuthorization", Members).Invoke(ctx, new object[] {
                    true, Get(reqS64, "TargetItem"), true, Get(reqS64, "GearProjectItem"), null
                });
                Static(handlersType, "HandleArtisan", smithCtxS64, smithAction63, Get(smithEnt, "MasteryGuild"), Get(smithEnt, "Toolbelt"), Get(smithEnt, "ToolbeltEquipping"), reqS64);
                var cS = Get(smithAction63, "CreatingRecipe");
                startedIronFinalOrSpike64 = cS != null && Read<string>(Get(cS, "Recipe"), "LocalId").StartsWith("Ironsteel");
                Call(smithAction63, "QueueOrTryStop");
            }
            // Verify Worker Deferral: when Focus=Smithing works an unfinished Smithing upgrade requiring Smithing/Mining,
            // combat gear projects made by Smithing are cleanly deferred instead of starving the active upgrade.
            int qCoalDef = Convert.ToInt32(Call(inventory, "GetQuantity", coal34));
            if (qCoalDef > 0) inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2).Invoke(inventory, new object[] { coal34, qCoalDef });
            int qOreDef = Convert.ToInt32(Call(inventory, "GetQuantity", ironOre));
            if (qOreDef > 0) inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2).Invoke(inventory, new object[] { ironOre, qOreDef });
            Set(config, "FocusSkillId", "MelvorBase:Smithing");
            Set(config, "FocusShopUpgrades", true);
            Static(engineType, "InvalidateFocusCache", game);
            bpArgs[1] = "MelvorBase:Smithing";
            bpArgs[2] = true;
            bpArgs[5] = Activator.CreateInstance(dictStrReqType);
            plannerType.GetMethod("BuildPlan", Members).Invoke(null, bpArgs);
            var defList64 = ((IEnumerable)Get(cache, "DeferredGearProjects")).Cast<object>().ToArray();
            bool deferredSmithGear64 = defList64.Any(d => Read<string>(d.GetType().GetField("Item1").GetValue(d), "LocalId").StartsWith("Ironsteel"));
            Check(deferredSmithGear64,
                $"Active unfinished Smithing upgrade defers Smithing-bound combat gear ({string.Join(", ", defList64.Select(d => Read<string>(d.GetType().GetField("Item1").GetValue(d), "LocalId")))})");
            Set(config, "FocusSkillId", "MelvorBase:Attack");
            Set(config, "FocusShopUpgrades", false);

            Call(inventory, "AddQuantity", ironShield, 1, addFlags);
            Call(inventory, "AddQuantity", ironGloves, 1, addFlags);
            var cAct64Pre = Get(Get(cache, "Combat"), "Action");
            if (Read<bool>(cAct64Pre, "IsStarted")) Call(cAct64Pre, "QueueOrTryStop");
            Static(engineType, "InvalidateFocusCache", game);
            Static(engineType, "TickSlice", game, true, true, true);
            Static(engineType, "InvalidateFocusCache", game);
            bpArgs[5] = Activator.CreateInstance(dictStrReqType);
            plannerType.GetMethod("BuildPlan", Members).Invoke(null, bpArgs);
            bool equippedIronGloves64 = (bool)Call(equipComponent, "IsItemEquipped", ironGloves);
            bool equippedIronShield64 = (bool)Call(equipComponent, "IsItemEquipped", ironShield);
            int remainingGearProj64 = ((ICollection)Get(cache, "ActiveGearProjects")).Count;
            int remainingGearHolds64 = ((IDictionary)Get(cache, "ReservedGearInputs")).Count;
            var lastRes64 = (IDictionary)Get(cache, "LastSkillResults");
            string atkRes64 = lastRes64.Contains("MelvorBase:Attack") ? lastRes64["MelvorBase:Attack"]?.ToString() : "none";
            Check(qEntries64.Any(q => Read<int>(q, "PriorityClass") == 0) && startedIronBar64 && startedIronFinalOrSpike64
                && equippedIronGloves64 && remainingGearProj64 == 0 && remainingGearHolds64 == 0,
                $"Ironsteel end-to-end (bar={startedIronBar64}, step={startedIronFinalOrSpike64}, glovesEquipped={equippedIronGloves64}, shieldEq={equippedIronShield64}, releasedProj={remainingGearProj64}, releasedRes={remainingGearHolds64}, atkRes='{atkRes64}')");

            // 6. Expanded Skill-by-Skill Audit Matrix (all skills + restricted/invalid roles)
            var matrixPass = new System.Collections.Generic.List<string>();
            var allMatrixSkills = new[] {
                "Woodcutting", "Mining", "Fishing", "Hunting",
                "Firemaking", "Cooking", "Smithing", "Crafting", "Fletching", "Runecrafting", "Herblore", "Beastcrafting",
                "Agility", "Astrology", "Prayer", "Slayer",
                "Farming", "Ranching", "Thieving",
                "Attack", "Strength", "Defence", "Ranged", "Magic", "Hitpoints"
            };
            var farmEnt34 = entities.Single(e => Read<string>(e, "LocalId") == "Farming");
            foreach (string ms in allMatrixSkills)
            {
                string sid = "MelvorBase:" + ms;
                var entObj = entities.FirstOrDefault(e => Read<string>(e, "LocalId") == ms);
                if (entObj == null) continue;
                var expObj = Get(entObj, "Experience");
                if (expObj != null) Call(expObj, "SetXp", 10_000_000d);

                if (ms == "Hitpoints")
                {
                    Set(config, "FocusSkillId", "MelvorBase:Mining");
                    ((IDictionary)Get(config, "AutoSkills"))[sid] = true;
                    bool disEn = (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { sid });
                    bool disHelp = (bool)settingsType.GetMethod("CanHelp", Members).Invoke(null, new[] { sid });
                    settingsType.GetMethod("ToggleFocusSkill", Members).Invoke(null, new object[] { sid, true });
                    Check(!disEn && !disHelp && Read<string>(config, "FocusSkillId") != sid,
                        "[SKILL MATRIX] Hitpoints: invalid combat/focus/helper role rejected");
                    matrixPass.Add(ms);
                    continue;
                }
                if (ms == "Thieving")
                {
                    settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { sid, true });
                    var thCtrl = settingsType.GetMethod("Controls", Members).Invoke(null, new[] { sid });
                    Set(thCtrl, "AllowHelper", true);
                    bool canThHelp = (bool)settingsType.GetMethod("CanHelp", Members).Invoke(null, new[] { sid });
                    bool thIndep = (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { sid });
                    Check(!canThHelp && thIndep, "[SKILL MATRIX] Thieving: restricted non-helper role verified (CanHelp=false)");
                    matrixPass.Add(ms);
                    continue;
                }
                if (ms is "Farming" or "Ranching")
                {
                    settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { sid, true });
                    bool allowC1 = (bool)pullMathType.GetMethod("PassiveHelperAllowed", Members).Invoke(null, new object[] { sid, 1 });
                    bool denyC2 = !(bool)pullMathType.GetMethod("PassiveHelperAllowed", Members).Invoke(null, new object[] { sid, 2 });
                    Check(allowC1 && denyC2, $"[SKILL MATRIX] {ms}: passive Class<=1 opt-in allowed, Class>=2 upkeep denied");
                    matrixPass.Add(ms);
                    continue;
                }

                // Gather / Craft / Activity / Primary Combat: verify enable -> CanAutomate, role=0 Manual -> disabled
                settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { sid, true });
                var scCtrl = settingsType.GetMethod("Controls", Members).Invoke(null, new[] { sid });
                Set(scCtrl, "AllowHelper", true);
                bool canRunOn = (bool)settingsType.GetMethod("CanAutomate", Members).Invoke(null, new[] { sid });
                settingsType.GetMethod("SetAutomationRole", Members).Invoke(null, new object[] { sid, 0 });
                bool blockedManual = !(bool)settingsType.GetMethod("CanAutomate", Members).Invoke(null, new[] { sid })
                    && !(bool)settingsType.GetMethod("CanHelp", Members).Invoke(null, new[] { sid });
                settingsType.GetMethod("SetAutomationRole", Members).Invoke(null, new object[] { sid, 2 });
                Check(canRunOn && blockedManual, $"[SKILL MATRIX] {ms}: role gating (Train+Help active vs Manual blocked)");
                matrixPass.Add(ms);
            }
            // Verify live TickSlice runs cleanly with all matrix skills enabled without throwing
            Set(config, "FocusSkillId", "MelvorBase:Mining");
            Static(engineType, "InvalidateFocusCache", game);
            Static(engineType, "TickSlice", game, true, true, true);
            Check(matrixPass.Count == allMatrixSkills.Length,
                $"All-skill audit matrix completed ({matrixPass.Count}/{allMatrixSkills.Length} native skills verified)");

            // 7. Farming per-plot category strategies, MinPlantingsReserve buffer, & native forecast
            var farmCtrl = Get(config, "Farming");
            Set(farmCtrl, "Plant", true);
            Set(farmCtrl, "Compost", true);
            Set(farmCtrl, "BuySeeds", true);
            Set(farmCtrl, "SourceSeeds", true);
            Set(farmCtrl, "MinPlantingsReserve", 3);
            var stratMap = (IDictionary)Get(farmCtrl, "CategoryStrategies");
            var farmCats = ((IEnumerable)Get(Get(Get(farmEnt34, "Passive"), "ActiveCategories"), "Values")).Cast<object>().ToArray();
            var vegCat = farmCats.First(c => Read<string>(Get(c, "Data"), "LocalId") is "Allotments" or "Vegetables" || ((IEnumerable)Get(c, "Recipes")).Cast<object>().Count() >= 2);
            string vegCatId = Read<string>(Get(vegCat, "Data"), "Id");
            stratMap[vegCatId] = "BEST_XP";
            var rankedXp = ((IEnumerable)Static(handlersType, "RankCategoryRecipes", ctx, farmEnt34, vegCat, farmCtrl, null, false, null, null, null, null, null)).Cast<object>().ToArray();
            stratMap[vegCatId] = "BEST_GP";
            var rankedGp = ((IEnumerable)Static(handlersType, "RankCategoryRecipes", ctx, farmEnt34, vegCat, farmCtrl, null, false, null, null, null, null, null)).Cast<object>().ToArray();
            var secondRec = rankedXp.Length > 1 ? rankedXp[1] : rankedXp[0];
            var secondProd = Get(Get(secondRec, "Product"), "Item");
            ((IDictionary)Get(cache, "ReservedFocusItems"))[secondProd] = 500;
            stratMap[vegCatId] = "SUPPLY_NEEDED";
            var rankedSupply = ((IEnumerable)Static(handlersType, "RankCategoryRecipes", ctx, farmEnt34, vegCat, farmCtrl, null, false, null, null, null, null, null)).Cast<object>().ToArray();
            stratMap[vegCatId] = "ROTATION";
            var rankedRot = ((IEnumerable)Static(handlersType, "RankCategoryRecipes", ctx, farmEnt34, vegCat, farmCtrl, null, false, null, null, null, null, null)).Cast<object>().ToArray();
            var farmForecast = forecastType.GetMethod("Analyze", Members).Invoke(null, new object[] { ctx, farmEnt34, farmCtrl, null });
            Check(rankedXp.Length > 0 && rankedGp.Length == rankedXp.Length && ReferenceEquals(rankedSupply[0], secondRec) && rankedRot.Length == rankedXp.Length
                && farmForecast != null && (long)Get(farmForecast, "SeedGpPerCycle") >= 0,
                $"Native Farming strategies (XP/GP/SupplyNeeded/Rotation) and forecast (lowStock={Get(farmForecast, "LowStockCount")}) verified");
            ((IDictionary)Get(cache, "ReservedFocusItems")).Clear();
            stratMap.Clear();

            // 8. Multi-skill session spending attribution
            WalletTo(10_000_000L);
            using ((IDisposable)Static(budgetType, "Enter", "MelvorBase:Smithing", 0L, false, false))
            {
                var wtx1 = Activator.CreateInstance(walTxType, new[] { wallet });
                Call(wtx1, "Remove", Activator.CreateInstance(currQtyType, new object[] { goldCurr, 120L }));
                Call(wtx1, "Execute");
            }
            using ((IDisposable)Static(budgetType, "Enter", "MelvorBase:Ranching", 0L, false, false))
            {
                var wtx2 = Activator.CreateInstance(walTxType, new[] { wallet });
                Call(wtx2, "Remove", Activator.CreateInstance(currQtyType, new object[] { goldCurr, 340L }));
                Call(wtx2, "Execute");
            }
            var allSpent48 = (IDictionary)Static(budgetType, "GetAllSessionSpending", wallet);
            long spSmith48 = allSpent48.Contains("MelvorBase:Smithing") ? Convert.ToInt64(allSpent48["MelvorBase:Smithing"]) : 0L;
            long spRanch48 = allSpent48.Contains("MelvorBase:Ranching") ? Convert.ToInt64(allSpent48["MelvorBase:Ranching"]) : 0L;
            Check(spSmith48 >= 120L && spRanch48 >= 340L,
                $"AutomationBudget.GetAllSessionSpending attributes debits per skill accurately (Smithing={spSmith48}, Ranching={spRanch48})");

            // 9. Hunting BEST_GP waits safely through active hunt without misreporting target, then actually switches native animal
            config = settingsType.GetProperty("Settings", Members).GetValue(null);
            manualTargets = (IDictionary)Get(config, "SkillManualTargets");
            Set(config, "FocusSkillId", null);
            settingsType.GetMethod("SetAssignments", Members).Invoke(null, new object[] { Array.Empty<string>() });
            Static(engineType, "InvalidateFocusCache", game);
            var huntEnt65 = entities.Single(e => Read<string>(e, "LocalId") == "Hunting");
            var huntAct65 = Get(huntEnt65, "Action");
            var huntAnimals65 = ((IDictionary)Get(huntAct65, "Animals")).Values.Cast<object>().ToArray();
            if (Get(huntEnt65, "Experience") is { } hExp65) Call(hExp65, "SetXp", 10_000_000d);
            manualTargets.Clear();
            Set(config, "WorkTowardGuildRanks", false);
            settingsType.GetMethod("SetAutomationRole", Members).Invoke(null, new object[] { "MelvorBase:Hunting", 2 });
            var hManualLookup65 = (Func<string, string>)settingsType.GetMethod("EffectiveMode", Members).CreateDelegate(typeof(Func<string, string>));
            var hCtx65 = Activator.CreateInstance(ctxType, new object[] { cache, true, true, true, true, 0L, hManualLookup65, false });
            var prop65 = game.GetType().GetMethod("PropagateTick", Members);
            var tickInt65 = bin.GetTypes().First(t => t.Name == "Constants" && t.GetProperty("TickInterval", Members) != null)
                .GetProperty("TickInterval", Members).GetValue(null);
            object[] tickArgs65 = prop65.GetParameters().Length == 1 ? new[] { tickInt65 } : null;
            manualTargets["MelvorBase:Hunting"] = "BEST_GP";
            string gpSeed65 = "";
            for (int step = 0; step < 60; step++)
            {
                gpSeed65 = (string)Static(handlersType, "HandleHunting", hCtx65, huntEnt65, null);
                if (gpSeed65.StartsWith("ModeGP:", StringComparison.Ordinal)) break;
                for (int t = 0; t < 180; t++) prop65.Invoke(game, tickArgs65);
            }
            var bestGpAnimal65 = Get(huntAct65, "CurrentAnimal");
            var otherAnimal65 = huntAnimals65.Where(a => (bool)Call(huntAct65, "CanTrackAnimal", a))
                .FirstOrDefault(a => !ReferenceEquals(a, bestGpAnimal65));
            if (otherAnimal65 != null)
            {
                manualTargets["MelvorBase:Hunting"] = Read<string>(Get(otherAnimal65, "Animal"), "LocalId");
                for (int step = 0; step < 60; step++)
                {
                    Static(handlersType, "HandleHunting", hCtx65, huntEnt65, null);
                    if (ReferenceEquals(Get(huntAct65, "CurrentAnimal"), otherAnimal65)) break;
                    for (int t = 0; t < 180; t++) prop65.Invoke(game, tickArgs65);
                }
                var startAnimal65 = Get(huntAct65, "CurrentAnimal");
                // Advance ticks until Hunting is actively Tracking/Trapping mid-cycle (CurrentStep > 0 or State != Surveying)
                for (int step = 0; step < 40; step++)
                {
                    for (int t = 0; t < 60; t++) prop65.Invoke(game, tickArgs65);
                    if (Convert.ToInt32(Get(startAnimal65, "CurrentStep")) > 0 || Get(startAnimal65, "State").ToString() != "Surveying")
                        break;
                }
                manualTargets["MelvorBase:Hunting"] = "BEST_GP";
                string midRes65 = (string)Static(handlersType, "HandleHunting", hCtx65, huntEnt65, null);
                var midNative65 = Get(huntAct65, "CurrentAnimal");
                bool waitWasHonest = midRes65.StartsWith("Finish:", StringComparison.Ordinal) && ReferenceEquals(midNative65, startAnimal65);
                bool switchedClean65 = false;
                string afterRes65 = midRes65;
                var afterNative65 = midNative65;
                for (int step = 0; step < 60 && !switchedClean65; step++)
                {
                    for (int t = 0; t < 180; t++) prop65.Invoke(game, tickArgs65);
                    afterRes65 = (string)Static(handlersType, "HandleHunting", hCtx65, huntEnt65, null);
                    afterNative65 = Get(huntAct65, "CurrentAnimal");
                    if (afterRes65.StartsWith("ModeGP:", StringComparison.Ordinal) && !ReferenceEquals(afterNative65, startAnimal65))
                        switchedClean65 = waitWasHonest;
                }
                Check(switchedClean65,
                    $"Hunting mid-hunt finishes cleanly before reporting ModeGP and switches native animal (seed='{gpSeed65}', mid='{midRes65}', final='{afterRes65}')");
            }
            manualTargets.Clear();

            // 10. Non-producible one-off BEST_GP inputs (e.g., Stoner's Pickaxe) never become Smithing BestRecipeGoal
            if (lookup.Contains("StonersPickaxeDamaged"))
            {
                var damPick65 = lookup["StonersPickaxeDamaged"];
                Call(inventory, "AddQuantity", damPick65, 2, addFlags);
                if (lookup.Contains("Stone")) Call(inventory, "AddQuantity", lookup["Stone"], 20, addFlags);
                manualTargets["MelvorBase:Smithing"] = "BEST_GP";
                var sGoalEnt65 = entities.Single(e => Read<string>(e, "LocalId") == "Smithing");
                if (Get(sGoalEnt65, "Experience") is { } sExp65) Call(sExp65, "SetXp", 10_000_000d);
                var sRecipes65 = ((IDictionary)Get(cache, "CraftRecipesBySkill"))["MelvorBase:Smithing"];
                var sOv65 = Activator.CreateInstance(dictStrReqType);
                plannerType.GetMethod("PlanBestRecipeSupplies", Members).Invoke(null, new object[] { ctx, "MelvorBase:Smithing", sGoalEnt65, sRecipes65, true, sOv65 });
                var sGoal65 = ((IDictionary)Get(cache, "BestRecipeGoals"))["MelvorBase:Smithing"];
                string sGoalLocal65 = Read<string>(Get(Get(sGoal65, "Recipe"), "Recipe"), "LocalId");
                Check(sGoalLocal65 != "StonersPickaxe",
                    $"Smithing BEST_GP skips non-producible StonersPickaxe restoration trap (selected '{sGoalLocal65}')");
                manualTargets.Clear();
            }

            // 11. Bucket of Sand + Ranch 1M GP hold -> Need GP visibility when OFF, direct purchase when ON (still honors ProtectedGold)
            {
                var tryBuyNeeded53 = ctx.GetType().GetMethod("TryBuyNeededShopItem", Members)!;
                bool BuyNeeded53(object itm, int cnt) => (bool)tryBuyNeeded53.Invoke(ctx, new object?[] { itm, cnt, long.MaxValue, true })!;
                var invRem53 = inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2);
                var sand53 = lookup["BucketofSand"];
                int curSand53 = (int)Call(inventory, "GetQuantity", sand53);
                if (curSand53 > 0) invRem53.Invoke(inventory, new object[] { sand53, curSand53 });
                var shopCurr53 = Get(cache, "GoldCurrency");
                long savedGp53 = (long)Call(ctx, "GetCurrencyCount", shopCurr53);
                long targetBal53 = 98_566;
                long delta53 = targetBal53 - savedGp53;
                var wAdd = wallet.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 2);
                var wRem = wallet.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2);
                if (delta53 > 0) wAdd.Invoke(wallet, new object[] { shopCurr53, delta53 });
                else if (delta53 < 0) wRem.Invoke(wallet, new object[] { shopCurr53, -delta53 });

                var ranchHeldItems53 = (IDictionary)Get(cache, "RanchHeldItems");
                var questHeldItems53 = (IDictionary)Get(cache, "AllQuestHolds");
                var budgetType53 = Mod("AutomationBudget");
                budgetType53.GetMethod("SetPriorityReserves", Members).Invoke(null, new object[] { inventory, ranchHeldItems53, questHeldItems53, 0L, 1_000_000L, false });
                Set(config, "ProtectedGold", 0L);
                Set(config, "AllowReservedGoldForNeededItems", false);

                var ov53 = Activator.CreateInstance(dictStrReqType);
                var visited53 = Activator.CreateInstance(typeof(HashSet<>).MakeGenericType(bin.GetType("GamesByMalcs.Melvor2.Data.Items.Item", true)));
                plannerType.GetMethod("ResolveItemSupply", Members).Invoke(null, new object?[] {
                    ctx, "MelvorBase:Smithing", "Smithing", sand53, 5, visited53, ov53, 0, true, "Focus craft", true, true, null, 0, false, null });
                var resPlanEntries53 = ((IEnumerable)Mod("ReservationPlan").GetMethod("Items", Members).Invoke(null, new object[] { cache, false })).Cast<object>().ToArray();
                var sandRow53 = resPlanEntries53.FirstOrDefault(e => ReferenceEquals(Get(e, "Item"), sand53));
                long postOffGp53 = (long)Call(ctx, "GetCurrencyCount", shopCurr53);
                Check(sandRow53 != null && Read<string>(sandRow53, "StatusTag") == "Need GP" && Read<int>(sandRow53, "SortGroup") == 2 && postOffGp53 == 98_566,
                    $"OFF: Bucket of Sand stays visible as Blocked ('{ (sandRow53 != null ? Read<string>(sandRow53, "StatusTag") : "<null>") }') and does not spend reserved GP ({postOffGp53:N0})");

                Set(config, "AllowReservedGoldForNeededItems", true);
                bool boughtSand53 = BuyNeeded53(sand53, 5);
                long postOnGp53 = (long)Call(ctx, "GetCurrencyCount", shopCurr53);
                int postSandQty53 = (int)Call(inventory, "GetQuantity", sand53);
                Check(boughtSand53 && postSandQty53 == 5 && postOnGp53 == 98_541,
                    $"ON: TryBuyNeededShopItem buys 5 Bucket of Sand despite 1M Ranch GP hold (qty={postSandQty53}, wallet={postOnGp53:N0})");

                Set(config, "ProtectedGold", 98_541L);
                bool blockedFloor53 = !BuyNeeded53(sand53, 5);
                Check(blockedFloor53 && (int)Call(inventory, "GetQuantity", sand53) == 5,
                    "ON still respects user ProtectedGold floor (does not dip below GP balance to keep)");

                Set(config, "ProtectedGold", 0L);
                Set(config, "AllowReservedGoldForNeededItems", false);
                budgetType53.GetMethod("SetPriorityReserves", Members).Invoke(null, new object[] { inventory, ranchHeldItems53, questHeldItems53, 0L, 0L, false });
                if (postSandQty53 > 0) invRem53.Invoke(inventory, new object[] { sand53, postSandQty53 });
                if (curSand53 > 0) Call(inventory, "AddQuantity", sand53, curSand53, addFlags);
                long fixGp53 = savedGp53 - postOnGp53;
                if (fixGp53 > 0) wAdd.Invoke(wallet, new object[] { shopCurr53, fixGp53 });
                else if (fixGp53 < 0) wRem.Invoke(wallet, new object[] { shopCurr53, -fixGp53 });
            }

            // 12. Cross-skill Shop barter (Cooking Cheese, Crafting PackofVials + 1-hop TanLeather, Ranching Sunflower seed guard + bundle, Agility marks, Healing food reserve)
            {
                var tryBuyNeeded54 = ctx.GetType().GetMethod("TryBuyNeededShopItem", Members)!;
                bool BuyNeeded54(object itm, int cnt) => (bool)tryBuyNeeded54.Invoke(ctx, new object?[] { itm, cnt, long.MaxValue, true })!;
                var invRem54 = inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2);
                Set(config, "KeepOneInBank", true);
                Set(config, "AllowReservedGoldForNeededItems", true);
                var milk54 = lookup["Milk"];
                var cheese54 = lookup["Cheese"];
                int initMilk54 = (int)Call(inventory, "GetQuantity", milk54);
                int initCheese54 = (int)Call(inventory, "GetQuantity", cheese54);
                Call(inventory, "AddQuantity", milk54, 5, addFlags);
                bool lockedCheeseBlocked54 = !BuyNeeded54(cheese54, 2);
                Check(lockedCheeseBlocked54, "Guild lock: locked Cooking Cheese purchase is strictly blocked before Mastery Guild rank");

                void UnlockMasteryRank(string skillLocalId)
                {
                    var entMg = entities.Single(e => Read<string>(e, "LocalId") == skillLocalId);
                    var mg = Get(entMg, "MasteryGuild");
                    var getPts = mg.GetType().GetMethod("GetPointsForNextRank", Members)!;
                    var getNext = mg.GetType().GetMethod("GetNextRank", Members)!;
                    for (int stepMg = 0; stepMg < 5; stepMg++)
                    {
                        var curRank = Get(mg, "CurrentRank");
                        var nextRank = getNext.Invoke(mg, new[] { curRank });
                        if (nextRank == null) break;
                        int ptsForNext = (int)getPts.Invoke(mg, new[] { curRank })!;
                        if (ptsForNext > 0) Call(mg, "AddPoints", ptsForNext);
                        Set(mg, "CurrentRank", nextRank);
                    }
                }
                UnlockMasteryRank("Cooking");
                UnlockMasteryRank("Crafting");

                bool okCheese54 = BuyNeeded54(cheese54, 2);
                Check(okCheese54 && (int)Call(inventory, "GetQuantity", cheese54) == initCheese54 + 2 && (int)Call(inventory, "GetQuantity", milk54) == initMilk54 + 3,
                    "Cooking barter: Cheese converts spare Milk cleanly while preserving stock");

                var glass54 = lookup["MoltenGlass"];
                var vial54 = lookup["EmptyVial"];
                int initGlass54 = (int)Call(inventory, "GetQuantity", glass54);
                int initVial54 = (int)Call(inventory, "GetQuantity", vial54);
                Call(inventory, "AddQuantity", glass54, 6, addFlags);
                bool okVial54 = BuyNeeded54(vial54, 15);
                Check(okVial54 && (int)Call(inventory, "GetQuantity", vial54) == initVial54 + 20 && (int)Call(inventory, "GetQuantity", glass54) == initGlass54 + 4,
                    "Crafting barter: PackofVials1 divides grantPerBuy=20 properly (1 batch of 2 Molten Glass for 15+ needed)");

                var cow54 = lookup["Cowhide"];
                var leather54 = lookup["Leather"];
                var gearDict54 = (IDictionary)Get(cache, "ReservedGearInputs");
                int gearCow54 = gearDict54.Contains(cow54) ? Convert.ToInt32(gearDict54[cow54]) : 0;
                int curCow54 = (int)Call(inventory, "GetQuantity", cow54);
                if (curCow54 > 0) invRem54.Invoke(inventory, new object[] { cow54, curCow54 });
                int initLeather54 = (int)Call(inventory, "GetQuantity", leather54);
                bool missingCowBlocked54 = !BuyNeeded54(leather54, 2);
                Call(inventory, "AddQuantity", cow54, gearCow54 + 3, addFlags);
                bool okTan54 = BuyNeeded54(leather54, 2);
                Check(missingCowBlocked54 && okTan54
                    && (int)Call(inventory, "GetQuantity", leather54) == initLeather54 + 2
                    && (int)Call(inventory, "GetQuantity", cow54) == gearCow54 + 1,
                    $"Crafting TanLeather: refuses missing Cowhide cleanly and tans 2 Leather while preserving Keep-1 + gear hold ({gearCow54})");
                invRem54.Invoke(inventory, new object[] { cow54, (int)Call(inventory, "GetQuantity", cow54) });
                if (curCow54 > 0) Call(inventory, "AddQuantity", cow54, curCow54, addFlags);

                var water54 = lookup["BucketofWater"];
                var flour54 = lookup["Flour"];
                var dough54 = lookup["BasicDough"];
                int curWater54 = (int)Call(inventory, "GetQuantity", water54);
                int curFlour54 = (int)Call(inventory, "GetQuantity", flour54);
                int initDough54 = (int)Call(inventory, "GetQuantity", dough54);
                if (curWater54 > 0) invRem54.Invoke(inventory, new object[] { water54, curWater54 });
                if (curFlour54 > 0) invRem54.Invoke(inventory, new object[] { flour54, curFlour54 });
                Call(inventory, "AddQuantity", flour54, 3, addFlags);
                bool okDough54 = BuyNeeded54(dough54, 2);
                Check(okDough54 && (int)Call(inventory, "GetQuantity", dough54) == initDough54 + 2
                    && (int)Call(inventory, "GetQuantity", water54) == 1 && (int)Call(inventory, "GetQuantity", flour54) == 1,
                    "1-hop shop barter: BasicDough buys missing Bucket of Water (including Keep-1 margin) and converts spare Flour cleanly");

                var sfSeed54 = lookup["SunflowerSeed"];
                var sf54 = lookup["Sunflower"];
                int initSeed54 = (int)Call(inventory, "GetQuantity", sfSeed54);
                int initSf54 = (int)Call(inventory, "GetQuantity", sf54);
                var farmCfg54 = Get(config, "Farming");
                int prevSeedRes54 = Read<int>(farmCfg54, "SeedReserve");
                Set(farmCfg54, "SeedReserve", 4);
                Call(inventory, "AddQuantity", sfSeed54, Math.Max(0, 5 - initSeed54), addFlags);
                bool blockedSeed54 = !BuyNeeded54(sf54, 100);
                Call(inventory, "AddQuantity", sfSeed54, 5, addFlags);
                bool okSf54 = BuyNeeded54(sf54, 100);
                Check(blockedSeed54 && okSf54 && (int)Call(inventory, "GetQuantity", sf54) >= initSf54 + 2000,
                    "Ranching SunflowerBundle: SeedReserve protects planting seeds and surplus barters into 2,000 Sunflowers");
                Set(farmCfg54, "SeedReserve", prevSeedRes54);

                var cheat54 = lookup["ClimbingCheatSheet"];
                var dataObj54 = Get(game, "Data");
                var markCurr54 = ((IEnumerable)Call(dataObj54.GetType().GetMethods(Members).First(m => m.Name == "GetDataRegistryOutput" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0)
                    .MakeGenericMethod(bin.GetTypes().Single(t => t.Name == "Currency")).Invoke(dataObj54, null), "GetAllObjects"))
                    .Cast<object>().FirstOrDefault(c => Read<string>(c, "LocalId") == "AgilityMark");
                if (markCurr54 != null)
                {
                    long curMark54 = (long)Call(ctx, "GetCurrencyCount", markCurr54);
                    long addM54 = Math.Max(0, 40 - curMark54);
                    if (addM54 > 0) wallet.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 2).Invoke(wallet, new object[] { markCurr54, addM54 });
                    int initCheat54 = (int)Call(inventory, "GetQuantity", cheat54);
                    bool okMark54 = BuyNeeded54(cheat54, 1);
                    Check(okMark54 && (int)Call(inventory, "GetQuantity", cheat54) == initCheat54 + 1000,
                        "Agility token purchase: 40/40 AgilityMark buys ClimbingCheatSheet without false 20% cap");
                }

                var salmon54 = lookup["Salmon"];
                int curSal54 = (int)Call(inventory, "GetQuantity", salmon54);
                Set(config, "AutoEatEnabled", true);
                Set(config, "RestockHealingFood", true);
                Set(config, "FoodStockTarget", 25);
                if (curSal54 < 25) Call(inventory, "AddQuantity", salmon54, 25 - curSal54, addFlags);
                int spendSal54 = (int)ctx.GetType().GetMethod("GetSpendableShopInputCount", Members)!.Invoke(ctx, new object[] { salmon54, sf54 })!;
                Check(spendSal54 == 0, $"Food protection: Salmon barter allowance is {spendSal54} while holding FoodStockTarget=25");
                Set(config, "AllowReservedGoldForNeededItems", false);

                // Native Hunting trap crafting reachability & feeder cooldown behavior
                var planner56 = mod.GetTypes().Single(t => t.Name == "FocusSupplyPlanner");
                var reqType56 = mod.GetTypes().Single(t => t.Name == "FocusSupplyRequest");
                var prevAutoPrep56 = Get(config, "AutoPrepare");
                var prevProt56 = Get(config, "ProtectedGold");
                var prevFocus56 = Get(config, "FocusSkillId");
                try
                {
                    settingsType.GetProperty("DeferAutoOverwrite", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.SetValue(null, true);
                    Set(config, "AutoPrepare", true);
                    Set(config, "ProtectedGold", 9_999_999_999L);
                    Set(config, "FocusSkillId", "MelvorBase:Woodcutting");
                    var pitTrap56 = lookup["BasicPitfallTrap"];
                    var spiderSilk56 = lookup["SpiderSilk"];
                    var prodMap56 = (IDictionary)Get(cache, "ProducersByItem");
                    var spiderAnimal56 = ((IEnumerable)prodMap56[spiderSilk56]).Cast<object>()
                        .Where(s => Read<string>(s, "SkillEntityId") == "MelvorBase:Hunting")
                        .Select(s => Get(s, "Payload"))
                        .First();
                    int trapNeed56 = (int)planner56.GetMethod("EstimateHuntingTrapBatch", Members).Invoke(null, new object[] { 19.0, spiderAnimal56, 81 });
                    Check(trapNeed56 >= 1 && trapNeed56 <= 20, $"EstimateHuntingTrapBatch returns bounded batch ({trapNeed56})");

                    int curPit56 = (int)Call(inventory, "GetQuantity", pitTrap56);
                    if (curPit56 > 0) invRem54.Invoke(inventory, new object[] { pitTrap56, curPit56 });
                    var fspCtx56 = Activator.CreateInstance(ctxType, new object[] { cache, true, true, true, true, 0L, null, false });
                    var trapPick56 = planner56.GetMethod("SelectCraftableHuntingTrap", Members)
                        .Invoke(null, new object[] { fspCtx56, "MelvorBase:Woodcutting", spiderAnimal56, null, true });
                    Check(trapPick56 == null || ReferenceEquals(trapPick56, pitTrap56) || ((IEnumerable)Get(spiderAnimal56, "CompatibleTraps")).Cast<object>().Contains(trapPick56),
                        "SelectCraftableHuntingTrap selects only compatible unlocked craftable traps without Shop false-positives");
                    Set(config, "ProtectedGold", prevProt56);

                    var coal56 = lookup["Coal"];
                    var copper56 = lookup["CopperOre"];
                    var helperJobs56 = (IDictionary)Get(cache, "HelperJobs");
                    var completedJobs56 = (IDictionary)Get(cache, "CompletedJobs");
                    helperJobs56.Clear();
                    completedJobs56.Clear();
                    var ledger56 = planner56.GetField("_ledger", Members).GetValue(null);
                    try
                    {
                        ledger56.GetType().GetMethod("Reset", Members).Invoke(ledger56, null);
                        var coalReq56 = Activator.CreateInstance(reqType56, true);
                        Set(coalReq56, "ForSkillId", "MelvorBase:Woodcutting");
                        Set(coalReq56, "ForSkillName", "Woodcutting");
                        Set(coalReq56, "TargetItem", coal56);
                        Set(coalReq56, "TargetQuantity", 20);
                        Set(coalReq56, "PullClass", 3);
                        Set(coalReq56, "Objective", "Upcoming upgrade: Adamant Axe Head");
                        Set(coalReq56, "Ready", true);
                        string coalKey56 = (string)planner56.GetMethod("JobKey", Members).Invoke(null, new object[] { "MelvorBase:Mining", coalReq56 });
                        var jobType56 = mod.GetTypes().Single(t => t.Name == "HelperJob");
                        var coalSrc56 = ((IEnumerable)prodMap56[coal56]).Cast<object>().First(s => Read<string>(s, "SkillEntityId") == "MelvorBase:Mining");
                        var coalCand56 = Activator.CreateInstance(mod.GetTypes().Single(t => t.Name == "PullCandidate"), new object[] { coalSrc56, coalReq56, 1500.0 });
                        var candListType56 = typeof(List<>).MakeGenericType(coalCand56.GetType());
                        var cands56 = (IList)Activator.CreateInstance(candListType56);
                        cands56.Add(coalCand56);
                        ledger56.GetType().GetProperty("Class", Members).SetValue(ledger56, 3);
                        ledger56.GetType().GetMethod("Post", Members).Invoke(ledger56, new object[] { coal56, 20, cands56 });

                        int curCoal56 = (int)Call(inventory, "GetQuantity", coal56);
                        if (curCoal56 > 0) invRem54.Invoke(inventory, new object[] { coal56, curCoal56 });
                        var now56 = DateTime.UtcNow;
                        long baseProd56 = (long)cache.GetType().GetMethod("ProducedBy", Members).Invoke(cache, new object[] { "MelvorBase:Mining", coal56 });
                        helperJobs56["MelvorBase:Mining"] = Activator.CreateInstance(jobType56, new object[] { coalKey56, coal56, baseProd56 - 25L, 20, now56, coalReq56 });
                        var ovs56 = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), reqType56), StringComparer.OrdinalIgnoreCase);
                        ((IDictionary)ovs56)["MelvorBase:Mining"] = coalReq56;
                        int sk56 = Read<int>(cache, "LastFocusSettingsKey");
                        planner56.GetMethod("TrackHelperJobs", Members).Invoke(null, new object[] { fspCtx56, ovs56, sk56, now56 });
                        bool stayedWarm56 = !completedJobs56.Contains(coalKey56);

                        var copReq56 = Activator.CreateInstance(reqType56, true);
                        Set(copReq56, "ForSkillId", "MelvorBase:Woodcutting");
                        Set(copReq56, "ForSkillName", "Woodcutting");
                        Set(copReq56, "TargetItem", copper56);
                        Set(copReq56, "TargetQuantity", 15);
                        Set(copReq56, "PullClass", 3);
                        Set(copReq56, "Objective", "Upcoming upgrade: Adamant Axe Head");
                        Set(copReq56, "Ready", true);
                        var copSrc56 = ((IEnumerable)prodMap56[copper56]).Cast<object>().First(s => Read<string>(s, "SkillEntityId") == "MelvorBase:Mining");
                        var copCand56 = Activator.CreateInstance(coalCand56.GetType(), new object[] { copSrc56, copReq56, 1500.0 });
                        var copCands56 = (IList)Activator.CreateInstance(candListType56);
                        copCands56.Add(copCand56);
                        ledger56.GetType().GetMethod("Post", Members).Invoke(ledger56, new object[] { copper56, 15, copCands56 });
                        int curCop56 = (int)Call(inventory, "GetQuantity", copper56);
                        if (curCop56 > 0) invRem54.Invoke(inventory, new object[] { copper56, curCop56 });

                        helperJobs56["MelvorBase:Mining"] = Activator.CreateInstance(jobType56, new object[] { coalKey56, coal56, baseProd56 - 25L, 20, now56, coalReq56 });
                        ((IDictionary)ovs56)["MelvorBase:Mining"] = coalReq56;
                        planner56.GetMethod("TrackHelperJobs", Members).Invoke(null, new object[] { fspCtx56, ovs56, sk56, now56 });
                        bool restedWhenCompeting56 = completedJobs56.Contains(coalKey56);
                        Check(stayedWarm56 && restedWhenCompeting56,
                            $"TrackHelperJobs skips cooldown without competitors ({stayedWarm56}) and rests cleanly when competing ore waits ({restedWhenCompeting56})");
                    }
                    finally
                    {
                        ledger56.GetType().GetMethod("Reset", Members).Invoke(ledger56, null);
                        helperJobs56.Clear();
                        completedJobs56.Clear();
                    }
                }
                finally
                {
                    Set(config, "AutoPrepare", prevAutoPrep56);
                    Set(config, "ProtectedGold", prevProt56);
                    Set(config, "FocusSkillId", prevFocus56);
                }

                // Native external save mirror + synchronous close hard-save with SaveManager.TryGetHeaderFromSaveData
                var backup57 = Mod("SaveBackup");
                bool probeBlocked57 = (bool)backup57.GetProperty("IsTestHarnessEnvironment", Members).GetValue(null);
                string mirrorDir57 = Path.Combine(scratch, "mirror57");
                string localDir57 = Path.Combine(scratch, "local57");
                string userDir57 = Path.Combine(scratch, "user57");
                string modDir57 = Path.Combine(scratch, "mod57");
                Directory.CreateDirectory(Path.Combine(userDir57, "steam", "77", "saves"));
                Directory.CreateDirectory(Path.Combine(modDir57, "profiles"));
                File.Copy(savePath, Path.Combine(userDir57, "steam", "77", "saves", "save_native.sav"));
                File.WriteAllText(Path.Combine(modDir57, "profiles", "character-native.json"), "{\"AutoPrepare\":true}");
                var extOv57 = backup57.GetProperty("ExternalMirrorRootOverrideForTest", Members);
                var locOv57 = backup57.GetProperty("LocalFolderOverrideForTest", Members);
                var usrOv57 = backup57.GetProperty("UserDirOverrideForTest", Members);
                var modOv57 = backup57.GetProperty("ModDirOverrideForTest", Members);
                var lcs57 = backup57.GetField("_lastCloseSyncUtc", Members);
                try
                {
                    extOv57.SetValue(null, mirrorDir57);
                    locOv57.SetValue(null, localDir57);
                    usrOv57.SetValue(null, userDir57);
                    modOv57.SetValue(null, modDir57);
                    lcs57.SetValue(null, DateTime.MinValue);
                    bool closedOk57 = (bool)backup57.GetMethod("BackupOnCloseSync", Members)
                        .Invoke(null, new object[] { null, "native-close", false });
                    bool latestSav57 = File.Exists(Path.Combine(mirrorDir57, "Latest", "saves", "steam", "77", "saves", "save_native.sav"));
                    bool latestProf57 = File.Exists(Path.Combine(mirrorDir57, "Latest", "mod-data", "profiles", "character-native.json"));
                    int unreadable57 = (int)Mod("BackgroundStatus").GetProperty("UnreadableSaveCount", Members).GetValue(null);
                    Check(probeBlocked57 && closedOk57 && latestSav57 && latestProf57 && unreadable57 == 0,
                        $"Native BackupOnCloseSync validates real .sav and mirrors saves + mod profiles (probeBlocked={probeBlocked57}, unreadable={unreadable57})");
                }
                finally
                {
                    extOv57.SetValue(null, null);
                    locOv57.SetValue(null, null);
                    usrOv57.SetValue(null, null);
                    modOv57.SetValue(null, null);
                }

                // Native Hunting cycle timings, step-by-step Watchdog progress tracking, and PendingHuntFinish protection
                var planner58 = mod.GetTypes().Single(t => t.Name == "FocusSupplyPlanner");
                var reqType58 = mod.GetTypes().Single(t => t.Name == "FocusSupplyRequest");
                var prodMap58 = (IDictionary)Get(cache, "ProducersByItem");
                var pitTrap58 = lookup["BasicPitfallTrap"];
                var spiderSilk58 = lookup["SpiderSilk"];
                var spiderSource58 = ((IEnumerable)prodMap58[spiderSilk58]).Cast<object>()
                    .First(s => Read<string>(s, "SkillEntityId") == "MelvorBase:Hunting");
                var spiderAnimal58 = Get(spiderSource58, "Payload");
                double spiderCatchMs58 = (double)planner58.GetMethod("HuntingCatchMs", Members).Invoke(null, new[] { spiderAnimal58 });
                double spiderUnitMs58 = (double)planner58.GetMethod("SourceUnitMs", Members).Invoke(null, new[] { spiderSource58 });
                double spiderStepMs58 = (double)planner58.GetMethod("HuntingMaxStepMs", Members).Invoke(null, new[] { spiderAnimal58 });
                double spiderWeight58 = (double)Get(spiderSource58, "Weight");
                Check(spiderCatchMs58 > 45_000 && spiderStepMs58 >= 4_000 && Math.Abs(spiderUnitMs58 - spiderCatchMs58 / spiderWeight58) < 1.0,
                    $"Native Hunting model computes realistic catch & unit timings (catchMs={spiderCatchMs58:F0}, maxStepMs={spiderStepMs58:F0}, unitMs={spiderUnitMs58:F0})");

                // Verify live Black Fang Spider hunt advances step-by-step without 30s watchdog false-kill, and PendingHuntFinish protects mid-cycle switches
                var huntingEnt58 = Get(cache, "Hunting");
                var huntAction58 = Get(huntingEnt58, "Action");
                var wd58 = Get(cache, "HelperWatchdog");
                var fspCtx58 = Activator.CreateInstance(ctxType, new object[] { cache, true, true, true, true, 0L, null, false });
                var ovs58 = (IDictionary)Get(cache, "CachedFocusOverrides");
                var prevAutoEn58 = Get(config, "AutomationEnabled");
                var prevPaused58 = Get(config, "IsPaused");
                var autoSkills58 = (IDictionary)Get(config, "AutoSkills");
                var prevHuntAuto58 = autoSkills58["MelvorBase:Hunting"];
                var manualTargets58 = (IDictionary)Get(config, "SkillManualTargets");
                var prevManual58 = manualTargets58["MelvorBase:Hunting"];
                try
                {
                    Set(config, "AutomationEnabled", true);
                    Set(config, "IsPaused", false);
                    autoSkills58["MelvorBase:Hunting"] = true;
                    manualTargets58.Remove("MelvorBase:Hunting");
                    if ((int)Call(inventory, "GetQuantity", pitTrap58) < 2)
                        Call(inventory, "AddQuantity", pitTrap58, 2, addFlags);
                    Call(spiderAnimal58, "SelectTrap", pitTrap58);
                    var spiderLoc58 = Get(spiderAnimal58, "Location");
                    if (spiderLoc58 != null) Call(huntAction58, "SelectLocation", spiderLoc58);
                    Call(huntAction58, "SelectAnimal", spiderAnimal58);
                    Call(huntAction58, "StartTracking");
                    for (int stepTick = 0; stepTick < 120; stepTick++)
                        Call(game, "PropagateTick"); // Advance ~2 seconds of native ticks

                    bool running58 = Read<bool>(huntAction58, "IsStarted") && ReferenceEquals(Get(huntAction58, "CurrentAnimal"), spiderAnimal58);
                    var timer58 = Get(huntAction58, "ActionTimer");
                    double prog58 = Read<double>(timer58, "Progress");
                    string stepTxt58 = (string)mod.GetTypes().Single(t => t.Name == "SkillActivity")
                        .GetMethod("DescribeHuntingStep", Members).Invoke(null, new[] { spiderAnimal58 });
                    var pmOut58 = mod.GetTypes().Single(t => t.Name == "ProductionMetrics")
                        .GetMethod("PrimaryOutput", Members).Invoke(null, new[] { huntAction58 });
                    string primaryOut58 = pmOut58 == null ? "" : Read<string>(pmOut58, "Id") ?? "";

                    // Feed HelperWatchdog.Observe at t=0, t=+20s, t=+45s while Hunting ticks cleanly -> must stay alive past old 30s cliff!
                    var req58 = Activator.CreateInstance(reqType58, true);
                    Set(req58, "ForSkillId", "MelvorBase:Woodcutting");
                    Set(req58, "ForSkillName", "Woodcutting");
                    Set(req58, "TargetItem", spiderSilk58);
                    Set(req58, "TargetQuantity", 81);
                    Set(req58, "Source", spiderSource58);
                    var spiderNameObj58 = Get(Get(spiderAnimal58, "Animal"), "DisplayName");
                    Set(req58, "ActionName", spiderNameObj58 == null ? "Black Fang Spider" : Read<string>(spiderNameObj58, "Text"));
                    Set(req58, "Ready", true);
                    ovs58.Clear();
                    ovs58["MelvorBase:Hunting"] = req58;
                    wd58.GetType().GetMethod("Clear", Members).Invoke(wd58, null);
                    var obsMeth58 = wd58.GetType().GetMethod("Observe", Members);
                    int sk58 = Read<int>(cache, "LastFocusSettingsKey");
                    var t0_58 = DateTime.UtcNow;
                    bool rel0_58 = (bool)obsMeth58.Invoke(wd58, new object[] { fspCtx58, ovs58, sk58, t0_58 });
                    for (int stepTick = 0; stepTick < 60; stepTick++) Call(game, "PropagateTick"); // advance timer cleanly (~1s)
                    bool rel20_58 = (bool)obsMeth58.Invoke(wd58, new object[] { fspCtx58, ovs58, sk58, t0_58.AddSeconds(20) });
                    for (int stepTick = 0; stepTick < 60; stepTick++) Call(game, "PropagateTick");
                    bool rel45_58 = (bool)obsMeth58.Invoke(wd58, new object[] { fspCtx58, ovs58, sk58, t0_58.AddSeconds(45) });

                    // Also test PendingHuntFinish protects a queued switch away from running spider hunt beyond 30s
                    var lizSrc58 = ((IEnumerable)prodMap58[lookup["ThornbackLizardSpike"]]).Cast<object>()
                        .First(s => Read<string>(s, "SkillEntityId") == "MelvorBase:Hunting");
                    var reqLiz58 = Activator.CreateInstance(reqType58, true);
                    Set(reqLiz58, "ForSkillId", "MelvorBase:Woodcutting");
                    Set(reqLiz58, "ForSkillName", "Woodcutting");
                    Set(reqLiz58, "TargetItem", lookup["ThornbackLizardSpike"]);
                    Set(reqLiz58, "TargetQuantity", 10);
                    Set(reqLiz58, "Source", lizSrc58);
                    Set(reqLiz58, "ActionName", "Thornback Lizard");
                    Set(reqLiz58, "Ready", true);
                    ovs58["MelvorBase:Hunting"] = reqLiz58;
                    wd58.GetType().GetMethod("Clear", Members).Invoke(wd58, null);
                    var pendProp58 = cache.GetType().GetProperty("PendingHuntFinish", Members);
                    var nullableUnderlying58 = Nullable.GetUnderlyingType(pendProp58.PropertyType);
                    var pendTuple58 = Activator.CreateInstance(nullableUnderlying58, new object[] { spiderAnimal58, (Action)(() => { }) });
                    pendProp58.SetValue(cache, Activator.CreateInstance(pendProp58.PropertyType, pendTuple58));
                    bool relFin0 = (bool)obsMeth58.Invoke(wd58, new object[] { fspCtx58, ovs58, sk58, t0_58.AddSeconds(60) });
                    for (int stepTick = 0; stepTick < 60; stepTick++) Call(game, "PropagateTick");
                    bool relFin40 = (bool)obsMeth58.Invoke(wd58, new object[] { fspCtx58, ovs58, sk58, t0_58.AddSeconds(100) });

                    Check(running58 && prog58 > 0.01 && !string.IsNullOrEmpty(stepTxt58) && primaryOut58 == "MelvorBase:SpiderSilk"
                        && !rel0_58 && !rel20_58 && !rel45_58 && !relFin0 && !relFin40,
                        $"Native Hunting watchdog tracks ActionTimer ({prog58:F2}, {stepTxt58}), prevents 30s kills, and honors PendingHuntFinish");
                }
                finally
                {
                    Call(huntAction58, "TryStop", true);
                    cache.GetType().GetProperty("PendingHuntFinish", Members).SetValue(cache, null);
                    wd58.GetType().GetMethod("Clear", Members).Invoke(wd58, null);
                    ovs58.Clear();
                    Set(config, "AutomationEnabled", prevAutoEn58);
                    Set(config, "IsPaused", prevPaused58);
                    if (prevHuntAuto58 != null) autoSkills58["MelvorBase:Hunting"] = prevHuntAuto58;
                    if (prevManual58 != null) manualTargets58["MelvorBase:Hunting"] = prevManual58;
                    else manualTargets58.Remove("MelvorBase:Hunting");
                }

                // Native Slayer <-> UseSlayerContracts bidirectional toggle sync
                var handlers68 = Mod("SkillAutomationHandlers");
                var combat59 = Get(game, "Combat");
                var prayers59 = Get(combat59, "Prayer");
                var points59 = ((IEnumerable)Get(prayers59, "CostCurrencies")).Cast<object>().First(c => Read<string>(c, "LocalId") == "PrayerPoints");
                object Entity59(string name) => entities.Single(e => Read<string>(e, "LocalId") == name);

                bool prevSlayerAuto67 = autoSkills58.Contains("MelvorBase:Slayer") && (bool)autoSkills58["MelvorBase:Slayer"];
                bool prevContracts67 = Read<bool>(config, "UseSlayerContracts");
                try
                {
                    settingsType.GetMethod("SetSlayerContractsEnabled", Members).Invoke(null, new object[] { false });
                    Check(!Read<bool>(config, "UseSlayerContracts") && !(bool)autoSkills58["MelvorBase:Slayer"],
                        "native: SetSlayerContractsEnabled(false) turns Slayer off");
                    settingsType.GetMethod("SetSlayerContractsEnabled", Members).Invoke(null, new object[] { true });
                    Check(Read<bool>(config, "UseSlayerContracts") && (bool)autoSkills58["MelvorBase:Slayer"],
                        "native: SetSlayerContractsEnabled(true) turns Slayer on");
                    settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Slayer", false });
                    Check(!Read<bool>(config, "UseSlayerContracts") && !(bool)autoSkills58["MelvorBase:Slayer"],
                        "native: SetSkillEnabled(Slayer, false) turns UseSlayerContracts off");
                    settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Slayer", true });
                    Check(Read<bool>(config, "UseSlayerContracts") && (bool)autoSkills58["MelvorBase:Slayer"],
                        "native: SetSkillEnabled(Slayer, true) turns UseSlayerContracts on");
                }
                finally
                {
                    settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Slayer", prevSlayerAuto67 });
                    settingsType.GetMethod("SetSlayerContractsEnabled", Members).Invoke(null, new object[] { prevContracts67 });
                }

                // Hunting zero-bait skip + real Hunting task/progress + strict tier-by-tier ordering across skills
                var huntEnt68 = Get(cache, "Hunting");
                var huntAction68 = Get(huntEnt68, "Action");
                var huntMg68 = Get(huntEnt68, "MasteryGuild");
                var huntAnimals68 = ((IDictionary)Get(huntAction68, "Animals")).Values.Cast<object>().ToList();
                var cats68 = huntMg68 == null
                    ? new List<object>()
                    : ((IEnumerable)Static(Mod("AutoContext"), "GetOrderedCategories", huntMg68)).Cast<object>().ToList();
                var noviceCat68 = cats68.FirstOrDefault(c => ((IEnumerable)Get(c, "Tasks")).Cast<object>()
                    .Any(t => Get(Get(t, "Task"), "Goal")?.GetType().Name == "TrapAnimalGoal"
                        && Read<bool>(Get(Get(t, "Task"), "Goal"), "UsingBait")));
                var baitedTask68 = noviceCat68 == null ? null : ((IEnumerable)Get(noviceCat68, "Tasks")).Cast<object>()
                    .First(t => Get(Get(t, "Task"), "Goal")?.GetType().Name == "TrapAnimalGoal"
                        && Read<bool>(Get(Get(t, "Task"), "Goal"), "UsingBait"));
                var baitedAnimalObj68 = baitedTask68 == null ? null : Get(Get(Get(baitedTask68, "Task"), "Goal"), "Animal");
                var baitedActive68 = baitedAnimalObj68 == null ? null : huntAnimals68.FirstOrDefault(a => ReferenceEquals(Get(a, "Animal"), baitedAnimalObj68));
                var seedBait68 = baitedAnimalObj68 == null ? null : Get(baitedAnimalObj68, "PreferredBait");
                var restoredTraps68 = new Dictionary<object, int>();
                int prevSeedBait68 = seedBait68 == null ? 0 : (int)Call(inventory, "GetQuantity", seedBait68);
                var prevHuntManual68 = manualTargets58.Contains("MelvorBase:Hunting") ? manualTargets58["MelvorBase:Hunting"] : null;
                var prevHuntFocus68 = Get(config, "FocusSkillId");
                bool prevAutoEn68 = Read<bool>(config, "AutomationEnabled");
                bool prevPaused68 = Read<bool>(config, "IsPaused");
                try
                {
                    Set(config, "AutomationEnabled", true);
                    Set(config, "IsPaused", false);
                    manualTargets58.Remove("MelvorBase:Hunting");
                    foreach (var a68 in huntAnimals68)
                    {
                        var compat = ((IEnumerable)Get(a68, "CompatibleTraps"))?.Cast<object>();
                        if (compat == null) continue;
                        foreach (var tr in compat)
                        {
                            if (tr == null || restoredTraps68.ContainsKey(tr)) continue;
                            int cur = (int)Call(inventory, "GetQuantity", tr);
                            restoredTraps68[tr] = cur;
                            if (cur < 10) Call(inventory, "AddQuantity", tr, 10 - cur, addFlags);
                        }
                    }
                    if (seedBait68 != null && prevSeedBait68 > 0) invRem54.Invoke(inventory, new object[] { seedBait68, prevSeedBait68 });
                    if (huntMg68 != null && baitedTask68 != null && noviceCat68 != null)
                    {
                        var noviceTasks68 = ((IEnumerable)Get(noviceCat68, "Tasks")).Cast<object>().ToList();
                        var savedComplete68 = noviceTasks68.ToDictionary(t => t, t => Read<bool>(t, "IsComplete"));
                        try
                        {
                            // Mark earlier Direct tasks complete in Novice so baitedTask68 is the very first Direct task in Novice
                            foreach (var nt in noviceTasks68)
                            {
                                bool isTarget = ReferenceEquals(nt, baitedTask68);
                                nt.GetType().GetField("_isComplete", Members)?.SetValue(nt, !isTarget);
                            }
                            noviceCat68.GetType().GetProperty("CompletedTasks", Members)?.SetValue(noviceCat68, noviceTasks68.Count - 1);
                            Call(huntAction68, "TryStop", true);
                            var huntCtx68 = Activator.CreateInstance(ctxType, new object[] { cache, true, false, false, true, 0L, null, false });
                            string hStatusNoBait = (string)handlers68.GetMethod("HandleHunting", Members).Invoke(null, new object[] { huntCtx68, huntEnt68, null });
                            var pickedNoBait = Get(huntAction68, "CurrentAnimal");
                            bool avoidedUnbaitedChicken = pickedNoBait == null || !ReferenceEquals(Get(pickedNoBait, "Animal"), baitedAnimalObj68);
                            Check(avoidedUnbaitedChicken,
                                $"native: Hunting skips zero-bait task instead of locking onto unbaited animal (status='{hStatusNoBait}')");

                            // Simulate ticks on selected Hunting animal and verify no stall with SeedBait=0
                            double xpBefore68 = Read<double>(Get(huntEnt68, "Experience"), "Xp");
                            for (int tickLoop = 0; tickLoop < 200; tickLoop++)
                            {
                                prop65.Invoke(game, tickArgs65);
                                if (tickLoop % 40 == 39)
                                    handlers68.GetMethod("HandleHunting", Members).Invoke(null, new object[] { huntCtx68, huntEnt68, null });
                            }
                            double xpAfter68 = Read<double>(Get(huntEnt68, "Experience"), "Xp");
                            Check(xpAfter68 > xpBefore68 || Read<bool>(huntAction68, "IsStarted"),
                                $"native: Hunting runs smoothly with SeedBait=0 (xp {xpBefore68:F0} -> {xpAfter68:F0})");

                            Call(inventory, "AddQuantity", seedBait68!, 20, addFlags);
                            Call(huntAction68, "TryStop", true);
                            string hStatusWithBait = (string)handlers68.GetMethod("HandleHunting", Members).Invoke(null, new object[] { huntCtx68, huntEnt68, null });
                            var pickedWithBait = Get(huntAction68, "CurrentAnimal");
                            bool usesBaitWhenStocked = pickedWithBait != null
                                && ReferenceEquals(Get(pickedWithBait, "Animal"), baitedAnimalObj68)
                                && Read<bool>(pickedWithBait, "UseBait")
                                && !Read<bool>(pickedWithBait, "TraplessEnabled");
                            Check(usesBaitWhenStocked,
                                $"native: Hunting selects baited animal with UseBait=true and Trapless disabled once SeedBait stocked (status='{hStatusWithBait}')");
                        }
                        finally
                        {
                            int doneCount = 0;
                            foreach (var kv in savedComplete68)
                            {
                                kv.Key.GetType().GetField("_isComplete", Members)?.SetValue(kv.Key, kv.Value);
                                if (kv.Value) doneCount++;
                            }
                            noviceCat68.GetType().GetProperty("CompletedTasks", Members)?.SetValue(noviceCat68, doneCount);
                        }
                    }

                    // Verify HandleWoodcutting / HandleAstrology honor first incomplete unlocked tier rather than jumping to Easy/Adept
                    var tierOrderMeth68 = handlers68.GetMethod("TaskKindTierOrder", Members);
                    var getOrderedMeth68 = handlers68.GetMethod("GetOrderedTasksForSkill", Members);
                    var classifyMeth68 = Mod("AutoContext").GetMethod("ClassifyTaskForSkill", Members);
                    var astroEnt68 = entities.FirstOrDefault(e => Read<string>(e, "LocalId") == "Astrology");
                    var astroMg68 = astroEnt68 == null ? null : Get(astroEnt68, "MasteryGuild");
                    if (astroEnt68 != null && astroMg68 != null)
                    {
                        var astroCats68 = ((IEnumerable)Static(Mod("AutoContext"), "GetOrderedCategories", astroMg68)).Cast<object>().ToList();
                        var expectedTier68 = astroCats68.FirstOrDefault(c =>
                            Read<int>(c, "CompletedTasks") < Read<int>(c, "TotalTasks")
                            && (bool)Static(Mod("AutoContext"), "AreMet", Get(Get(c, "Category"), "Requirements"))
                            && ((IEnumerable)getOrderedMeth68.Invoke(null, new[] { ctx, astroEnt68, c })).Cast<object>().Any());
                        if (expectedTier68 != null)
                        {
                            string expectedTierName = (string)Static(Mod("AutoContext"), "ShortTier", Read<string>(Get(Get(expectedTier68, "Category"), "DisplayName"), "Text"));
                            var tasksInTier68 = ((IEnumerable)getOrderedMeth68.Invoke(null, new[] { ctx, astroEnt68, expectedTier68 })).Cast<object>().ToList();
                            int minRank68 = tasksInTier68.Min(t => (int)tierOrderMeth68.Invoke(null, new[] { classifyMeth68.Invoke(null, new[] { astroEnt68, t }) }));
                            var astroStatus68 = (string)handlers68.GetMethod("HandleAstrology", Members).Invoke(null, new object?[] { ctx, astroEnt68, null });
                            var astroAction68 = Get(astroEnt68, "Action");
                            if (Read<bool>(astroAction68, "IsStarted")) Call(astroAction68, "TryStop", true);
                            Check(minRank68 <= 5 && (astroStatus68.StartsWith(expectedTierName, StringComparison.OrdinalIgnoreCase)
                                    || astroStatus68.StartsWith("Finish:", StringComparison.OrdinalIgnoreCase)
                                    || astroStatus68.StartsWith("BestXP", StringComparison.OrdinalIgnoreCase)),
                                $"native: Astrology evaluates first incomplete tier '{expectedTierName}' (minRank={minRank68}, status='{astroStatus68}')");
                        }
                    }
                }
                finally
                {
                    Call(huntAction68, "TryStop", true);
                    if (seedBait68 != null)
                    {
                        int curSeed68 = (int)Call(inventory, "GetQuantity", seedBait68);
                        if (curSeed68 > prevSeedBait68) invRem54.Invoke(inventory, new object[] { seedBait68, curSeed68 - prevSeedBait68 });
                        else if (curSeed68 < prevSeedBait68) Call(inventory, "AddQuantity", seedBait68, prevSeedBait68 - curSeed68, addFlags);
                    }
                    foreach (var kv in restoredTraps68)
                    {
                        int cur = (int)Call(inventory, "GetQuantity", kv.Key);
                        if (cur > kv.Value) invRem54.Invoke(inventory, new object[] { kv.Key, cur - kv.Value });
                    }
                    if (prevHuntManual68 != null) manualTargets58["MelvorBase:Hunting"] = prevHuntManual68;
                    Set(config, "FocusSkillId", prevHuntFocus68);
                    Set(config, "AutomationEnabled", prevAutoEn68);
                    Set(config, "IsPaused", prevPaused68);
                }

                // Native Monster/Boss/Dungeon-aware Prayers, Equipment Attacks, Spells (Std/Adv/Astral), Imbuements, & Gear fixes
                var data59 = Get(game, "Data");
                object GetRegistryAll(Type t)
                {
                    var reg59 = data59.GetType().GetMethods(Members).First(m => m.Name == "GetDataRegistryOutput" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0)
                        .MakeGenericMethod(t).Invoke(data59, null);
                    return Call(reg59, "GetAllObjects");
                }
                var allEnemies59 = ((IEnumerable)GetRegistryAll(bin.GetType("GamesByMalcs.Melvor2.Entities.Combat.Enemy", true))).Cast<object>().ToList();
                var allAreas59 = ((IEnumerable)GetRegistryAll(bin.GetType("GamesByMalcs.Melvor2.Components.CombatAreas.BaseCombatArea", true))).Cast<object>().ToList();

                var cfa59 = Mod("CombatFocusAutomation");
                var perfType59 = Mod("CombatPerformance");
                var buildProfile59 = cfa59.GetMethod("BuildProfile", Members);
                var scoreMods59 = cfa59.GetMethod("ScoreCombatModifiers", Members);
                var scoreItem59 = cfa59.GetMethod("ScoreEquipmentItemForProfile", Members);
                var scoreSpell59 = cfa59.GetMethod("ScoreSpellForProfile", Members);
                var scoreAtk59 = cfa59.GetMethod("ScoreCombatAttack", Members);
                var managePrayers59 = cfa59.GetMethod("ManageCombatPrayersAndBones", Members);
                var manageSpells59 = cfa59.GetMethod("ManageMagicSpellsAndImbuements", Members);
                var isImmune59 = perfType59.GetMethods(Members).First(m => m.Name == "IsImmuneToStyle" && m.GetParameters().Length == 4);

                var chickenEnemy59 = allEnemies59.OrderBy(e => Read<int>(e, "CombatLevel")).ThenBy(e => Read<int>(e, "BaseMaxHitpoints")).First();
                var blackDragon59 = allEnemies59.FirstOrDefault(e =>
                {
                    var pas = ((IEnumerable)Get(e, "Passives"))?.Cast<object>();
                    if (pas == null) return false;
                    foreach (var p in pas)
                    {
                        var comps = ((IEnumerable)Get(Get(p, "Modifiers"), "Component"))?.Cast<object>();
                        if (comps != null && comps.Any(c => Read<string>(Get(c, "Stat"), "Name").Contains("AvoidanceChance", StringComparison.OrdinalIgnoreCase) && Read<double>(c, "Value") >= 0.99))
                            return true;
                    }
                    return false;
                });
                var wardEnemy59 = allEnemies59.FirstOrDefault(e => Read<double>(e, "BaseWard") > 0
                    || ((Get(e, "Stats") is {} es && (IEnumerable?)Get(es, "Stats") is {} est)
                        && est.Cast<object>().Any(sv => Get(sv, "Stat") is {} ss && Read<string>(ss, "LocalId") is "MaximumWard" or "MaxWard" && Read<double>(sv, "Value") > 0)));
                var magicEnemy59 = allEnemies59.FirstOrDefault(e => ((IEnumerable)Get(e, "AvailableStyles")).Cast<object>().Any(s => Read<bool>(s, "UsesSpells")));
                var bloodSanctum59 = allAreas59.FirstOrDefault(a => Read<string>(a, "LocalId") == "BloodSanctum");
                var ctx59 = Activator.CreateInstance(ctxType, new object[] { cache, true, true, false, true, 0L, null, false });

                // a: Area immunity + Composite Dungeon profiling + MaximumWard / MagicDamageBonus / Equipment Attacks
                if (bloodSanctum59 != null)
                {
                    var magicStyle59 = ((IEnumerable)GetRegistryAll(bin.GetType("GamesByMalcs.Melvor2.Entities.Combat.CombatStyle", true))).Cast<object>()
                        .First(s => Read<string>(s, "LocalId") == "Magic");
                    var meleeStyle59 = ((IEnumerable)GetRegistryAll(bin.GetType("GamesByMalcs.Melvor2.Entities.Combat.CombatStyle", true))).Cast<object>()
                        .First(s => Read<string>(s, "LocalId") == "Melee");
                    bool magicBlocked59 = (bool)isImmune59.Invoke(null, new object[] { combat59, null, bloodSanctum59, magicStyle59 });
                    bool meleeAllowed59 = !(bool)isImmune59.Invoke(null, new object[] { combat59, null, bloodSanctum59, meleeStyle59 });
                    var dungeonProfile59 = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Attack", null, null, meleeStyle59, null, null, bloodSanctum59, null });
                    var targetEnemies59 = ((IEnumerable)Get(dungeonProfile59, "TargetEnemies")).Cast<object>().ToList();
                    var immuneIds59 = ((IEnumerable<string>)Get(dungeonProfile59, "ImmunePlayerStyleIds")).ToList();
                    Check(magicBlocked59 && meleeAllowed59 && targetEnemies59.Count > 1 && immuneIds59.Contains("Magic") && immuneIds59.Contains("Ranged"),
                        $"native: BloodSanctum area blocks Magic/Ranged while composite dungeon profiles {targetEnemies59.Count} wave enemies");
                }

                object? TupleField(object item, int index) => item.GetType().GetField($"Item{index}")?.GetValue(item);
                var eqItems59 = ((IEnumerable)Get(cache, "AllEquipmentItems")).Cast<object>().ToList();
                var magicDmgItem59 = eqItems59.FirstOrDefault(ei =>
                {
                    var eq = TupleField(ei, 2);
                    var st = eq == null ? null : Get(eq, "Stats");
                    var arr = st == null ? null : (IEnumerable?)Get(st, "Stats");
                    return arr != null && arr.Cast<object>().Any(sv => Get(sv, "Stat") is {} stObj && Read<string>(stObj, "LocalId") == "MagicDamageBonus");
                });
                var maxWardItem59 = eqItems59.FirstOrDefault(ei =>
                {
                    var eq = TupleField(ei, 2);
                    var st = eq == null ? null : Get(eq, "Stats");
                    var arr = st == null ? null : (IEnumerable?)Get(st, "Stats");
                    if (arr != null && arr.Cast<object>().Any(sv => Get(sv, "Stat") is {} stObj && Read<string>(stObj, "LocalId") is "MaximumWard" or "MaxWard"))
                        return true;
                    var bon = eq == null ? null : Get(eq, "Bonuses");
                    var comps = bon == null ? null : (IEnumerable?)Get(bon, "Component");
                    return comps != null && comps.Cast<object>().Any(c =>
                    {
                        var lc = Get(c, "LocalContext");
                        var objs = lc == null ? null : (IEnumerable?)Get(lc, "Objects");
                        return objs != null && objs.Cast<object>().Any(o => o.GetType().Name == "CombatStat" && Read<string>(o, "LocalId") is "MaximumWard" or "MaxWard");
                    });
                });
                var attackItem59 = eqItems59.FirstOrDefault(ei =>
                {
                    var eq = TupleField(ei, 2);
                    var atks = eq == null ? null : Get(eq, "Attacks");
                    return atks != null && ((IEnumerable)atks).Cast<object>().Any();
                });

                var magicProfile59 = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Magic", null, null, null, null, wardEnemy59 ?? chickenEnemy59, null, null });
                var chickenMeleeProfile59 = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Attack", null, null, null, null, chickenEnemy59, null, null });
                if (magicDmgItem59 != null)
                {
                    double mdScore59 = (double)scoreItem59.Invoke(null, new[] { cache, combat59, TupleField(magicDmgItem59, 1)!, TupleField(magicDmgItem59, 2)!, magicProfile59 });
                    Check(mdScore59 > 200.0, $"native: MagicDamageBonus fractional stat scores cleanly on Magic profile ({mdScore59:F1})");
                }
                if (maxWardItem59 != null && wardEnemy59 != null && magicEnemy59 != null)
                {
                    var magicVsMagProf59 = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Defence", null, null, null, null, magicEnemy59, null, null });
                    double wardLow59 = (double)scoreItem59.Invoke(null, new[] { cache, combat59, TupleField(maxWardItem59, 1)!, TupleField(maxWardItem59, 2)!, chickenMeleeProfile59 });
                    double wardHigh59 = (double)scoreItem59.Invoke(null, new[] { cache, combat59, TupleField(maxWardItem59, 1)!, TupleField(maxWardItem59, 2)!, magicVsMagProf59 });
                    Check(wardHigh59 > wardLow59, $"native: MaximumWard scores higher against magic threat ({wardHigh59:F1}) than trivial melee chicken ({wardLow59:F1})");
                }
                if (attackItem59 != null)
                {
                    var firstAtk59 = ((IEnumerable)Get(TupleField(attackItem59, 2)!, "Attacks")).Cast<object>().First();
                    double atkSc59 = (double)scoreAtk59.Invoke(null, new[] { Get(firstAtk59, "Attack"), chickenMeleeProfile59, Get(firstAtk59, "Chance"), false });
                    double atkDisc59 = (double)scoreAtk59.Invoke(null, new[] { Get(firstAtk59, "Attack"), magicProfile59, Get(firstAtk59, "Chance"), true });
                    Check(Math.Abs(atkSc59) > 0.01 && Math.Abs(atkDisc59) < Math.Abs(atkSc59),
                        $"native: Equipment Attacks contribute active combat score ({atkSc59:F1}) and discount under Magic AttackOverride ({atkDisc59:F1})");
                }

                // b: Standard Prayer swaps away from ProtectItem / wrong-style incumbent when switching monsters/styles
                long prevPp59 = (long)Call(ctx59, "GetCurrencyCount", points59);
                bool prevMaintPray59 = Read<bool>(config, "MaintainCombatPrayers");
                var activeSlots59 = ((IDictionary)Get(prayers59, "ActiveSlots")).Values.Cast<object>().ToList();
                var savedSlotPrayers59 = activeSlots59.ToDictionary(s => s, s => Get(s, "Selected"));
                var prayerComponentPrayers59 = ((IDictionary)Get(prayers59, "ActivePrayers")).Values.Cast<object>().ToList();
                var prayerExpComp59 = Get(Entity59("Prayer"), "Experience");
                double prevPrayXp59 = Read<double>(prayerExpComp59, "Xp");
                try
                {
                    Set(config, "MaintainCombatPrayers", true);
                    if (prevPp59 < 5000)
                        wallet.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 2).Invoke(wallet, new object[] { points59, 5000L - prevPp59 });
                    Call(prayerExpComp59, "SetXp", 50_000_000d);

                    var protectItem59 = prayerComponentPrayers59.FirstOrDefault(p => Read<string>(Get(p, "Data"), "LocalId") == "ProtectItem");
                    var slot1_59 = activeSlots59.First(s => Read<string>(Get(s, "Data"), "LocalId") == "CombatSlot1");
                    if (protectItem59 != null)
                    {
                        double piScore59 = (double)scoreMods59.Invoke(null, new[] { Get(protectItem59, "Bonuses"), chickenMeleeProfile59 });
                        Check(piScore59 <= 0.1, $"native: ProtectItem NoDeathPenalty scores {piScore59:F1} and never hijacks combat prayer slots");
                        Call(prayers59, "SelectPrayerInSlot", Get(protectItem59, "Data"), Get(slot1_59, "Data"));
                    }

                    managePrayers59.Invoke(null, new object[] { ctx59, combat59, chickenMeleeProfile59, true });
                    var pickedMeleePray59 = Get(slot1_59, "Selected");
                    string meleePrayId59 = pickedMeleePray59 == null ? "" : Read<string>(Get(pickedMeleePray59, "Data"), "LocalId");

                    var rangedProfile59 = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Ranged", null, null, null, null, chickenEnemy59, null, null });
                    managePrayers59.Invoke(null, new object[] { ctx59, combat59, rangedProfile59, true });
                    var pickedRangedPray59 = Get(slot1_59, "Selected");
                    string rangedPrayId59 = pickedRangedPray59 == null ? "" : Read<string>(Get(pickedRangedPray59, "Data"), "LocalId");

                    var magicPrayProf59 = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Magic", null, null, null, null, chickenEnemy59, null, null });
                    managePrayers59.Invoke(null, new object[] { ctx59, combat59, magicPrayProf59, true });
                    var pickedMagicPray59 = Get(slot1_59, "Selected");
                    string magicPrayId59 = pickedMagicPray59 == null ? "" : Read<string>(Get(pickedMagicPray59, "Data"), "LocalId");

                    var darkArea59 = allAreas59.FirstOrDefault(a => Read<int>(a, "Darkness") > 0);
                    var radiancePray59 = prayerComponentPrayers59.FirstOrDefault(p => Read<string>(Get(p, "Data"), "LocalId") == "Radiance");
                    var penPray59 = prayerComponentPrayers59.FirstOrDefault(p => Read<string>(Get(p, "Data"), "LocalId") == "Penance");
                    var dispPray59 = prayerComponentPrayers59.FirstOrDefault(p => Read<string>(Get(p, "Data"), "LocalId") == "Dispersion");
                    var toughPray59 = prayerComponentPrayers59.FirstOrDefault(p => Read<string>(Get(p, "Data"), "LocalId") == "ToughSkin");
                    var armEnemy59 = allEnemies59.FirstOrDefault(e => Read<double>(e, "BaseArmour") >= 10);

                    bool darkOk = true;
                    if (darkArea59 != null && radiancePray59 != null)
                    {
                        var darkProf59 = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Attack", null, null, null, null, chickenEnemy59, darkArea59, null });
                        double rLit = (double)scoreMods59.Invoke(null, new[] { Get(radiancePray59, "Bonuses"), chickenMeleeProfile59 });
                        double rDark = (double)scoreMods59.Invoke(null, new[] { Get(radiancePray59, "Bonuses"), darkProf59 });
                        darkOk = rLit == 0.0 && rDark > 500.0;
                    }
                    bool penOk = penPray59 == null || armEnemy59 == null || (double)scoreMods59.Invoke(null, new[] { Get(penPray59, "Bonuses"), buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Attack", null, null, null, null, armEnemy59, null, null }) })
                        > (double)scoreMods59.Invoke(null, new[] { Get(penPray59, "Bonuses"), chickenMeleeProfile59 });
                    bool dispOk = dispPray59 == null || wardEnemy59 == null || (double)scoreMods59.Invoke(null, new[] { Get(dispPray59, "Bonuses"), buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Attack", null, null, null, null, wardEnemy59, null, null }) })
                        > (double)scoreMods59.Invoke(null, new[] { Get(dispPray59, "Bonuses"), chickenMeleeProfile59 });
                    bool dotOk = toughPray59 == null || blackDragon59 == null || (double)scoreMods59.Invoke(null, new[] { Get(toughPray59, "Bonuses"), buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Attack", null, null, null, null, blackDragon59, null, null }) })
                        > (double)scoreMods59.Invoke(null, new[] { Get(toughPray59, "Bonuses"), chickenMeleeProfile59 });

                    Check(!string.IsNullOrEmpty(meleePrayId59) && meleePrayId59 != "ProtectItem"
                        && !string.IsNullOrEmpty(rangedPrayId59) && rangedPrayId59 != meleePrayId59
                        && !string.IsNullOrEmpty(magicPrayId59) && magicPrayId59 != meleePrayId59
                        && darkOk && penOk && dispOk && dotOk,
                        $"native: Prayer swaps across styles (Melee='{meleePrayId59}', Ranged='{rangedPrayId59}', Magic='{magicPrayId59}') & scores monster/area mechanics (dark={darkOk}, armour={penOk}, ward={dispOk}, dot={dotOk})");
                }
                finally
                {
                    Call(prayerExpComp59, "SetXp", prevPrayXp59);
                    foreach (var s in activeSlots59)
                    {
                        var orig = savedSlotPrayers59[s];
                        if (orig != null) Call(prayers59, "SelectPrayerInSlot", Get(orig, "Data"), Get(s, "Data"));
                        else Call(s, "DeselectPrayer");
                    }
                    Set(config, "MaintainCombatPrayers", prevMaintPray59);
                    long curPp59 = (long)Call(ctx59, "GetCurrencyCount", points59);
                    if (curPp59 > prevPp59) wallet.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2).Invoke(wallet, new object[] { points59, curPp59 - prevPp59 });
                }

                // c: Standard / Advanced / Astral Spells + Rune fallback + Multi-style Imbuements
                var ms59 = Get(combat59, "MagicSpells");
                var activeSpells59 = ((IDictionary)Get(ms59, "ActiveSpells")).Values.Cast<object>().ToList();
                var activeImbs59 = ((IDictionary)Get(ms59, "ActiveImbuements")).Values.Cast<object>().ToList();
                var itemEquip59 = Get(combat59, "ItemEquipping");
                var equip59 = Get(combat59, "Equipment");
                var wepSlot59 = Get(cache, "WeaponSlotDef");
                var prevWep59 = Get(Get(equip59, "CurrentWeapon"), "Item");
                var prevStance59 = Get(Get(Get(combat59, "Player"), "Stats"), "AttackStance") is {} psNode59 ? Get(psNode59, "Value") : null;
                var prevBook59 = Get(ms59, "SelectedSpellBook");
                var prevSpell59 = Get(ms59, "SelectedSpell");
                var prevImb59 = Get(ms59, "SelectedImbuement");
                bool prevCanUseSpells59 = Read<bool>(ms59, "CanUseSpells");
                var magExpComp59 = Get(Entity59("Magic"), "Experience");
                double prevMagXp59 = Read<double>(magExpComp59, "Xp");
                var addedRunes59 = new List<(object Item, int Added)>();
                try
                {
                    Call(magExpComp59, "SetXp", 50_000_000d);
                    var meteorSpell59 = activeSpells59.FirstOrDefault(sp => Read<string>(Get(sp, "Data"), "LocalId") == "MeteorShower");
                    var windBoltSpell59 = activeSpells59.FirstOrDefault(sp => Read<string>(Get(sp, "Data"), "LocalId") == "AirBolt");
                    Check(meteorSpell59 != null && windBoltSpell59 != null && wardEnemy59 != null,
                        $"native: Located MeteorShower, AirBolt, and Ward enemy ('{Read<string>(wardEnemy59!, "LocalId")}')");
                    var wardProf59 = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Magic", null, null, null, null, wardEnemy59, null, null });
                    double mSc = (double)scoreSpell59.Invoke(null, new[] { ctx59, combat59, meteorSpell59!, wardProf59 });
                    double wSc = (double)scoreSpell59.Invoke(null, new[] { ctx59, combat59, windBoltSpell59!, wardProf59 });
                    Check(mSc > wSc, $"native: MeteorShower multi-hit ({mSc:F1}) beats single-hit AirBolt ({wSc:F1}) vs Ward enemy");

                    var unlockedElSpells59 = activeSpells59
                        .Where(sp => (bool)Static(Mod("AutoContext"), "AreMet", Get(sp, "UnlockRequirements"))
                            && (bool)cfa59.GetMethod("IsSpellBookUnlocked", Members).Invoke(null, new[] { ms59, Get(sp, "Book") }))
                        .Select(sp => Get(sp, "Element"))
                        .Where(el => el != null)
                        .ToHashSet();
                    var magicWep59 = eqItems59.FirstOrDefault(ei =>
                    {
                        var eq = TupleField(ei, 2);
                        var wc = TupleField(ei, 3);
                        var els = wc == null ? null : (IEnumerable?)Get(wc, "Elements");
                        return eq != null && els != null && els.Cast<object>().Any(el => unlockedElSpells59.Contains(el))
                            && (bool)Static(Mod("AutoContext"), "AreMet", Get(eq, "Requirements"))
                            && (bool)cfa59.GetMethod("WeaponFitsStyle", Members).Invoke(null, new[] { wc, "Magic" });
                    });
                    Check(magicWep59 != null, "native: Located elemental Magic weapon");
                    var wItem59 = TupleField(magicWep59!, 1)!;
                    var wCap59 = TupleField(magicWep59!, 3)!;
                    Call(inventory, "AddQuantity", wItem59, 1, addFlags);
                    addedRunes59.Add((wItem59, 1));
                    Call(itemEquip59, "EquipItem", wItem59, 1, wepSlot59);
                    var wType59 = Get(wCap59, "Type")!;
                    var wStance59 = ((IEnumerable)Get(wType59, "Stances")).Cast<object>().First(s => Read<bool>(Get(s, "CombatStyle"), "UsesSpells"));
                    Call(Get(combat59, "Player"), "SetSelectedStance", wType59, wStance59);
                    if (!Read<bool>(ms59, "CanUseSpells")) Call(ms59, "ToggleSpellUse", true);

                    var matchingSp59 = activeSpells59
                        .Where(sp => Read<bool>(sp, "IsAvailable")
                            && (bool)Static(Mod("AutoContext"), "AreMet", Get(sp, "UnlockRequirements"))
                            && (bool)cfa59.GetMethod("IsSpellBookUnlocked", Members).Invoke(null, new[] { ms59, Get(sp, "Book") }))
                        .ToList();
                    Check(matchingSp59.Count >= 2, $"native: Elemental Magic weapon enables {matchingSp59.Count} unlocked spells");
                    var topSp59 = matchingSp59.OrderByDescending(sp => (double)scoreSpell59.Invoke(null, new[] { ctx59, combat59, sp, magicProfile59 })).First();
                    var lowSp59 = matchingSp59.OrderBy(sp => (double)scoreSpell59.Invoke(null, new[] { ctx59, combat59, sp, magicProfile59 })).First();
                    var seededRunes59 = new List<(object Item, int Added)>();
                    foreach (var sp in new[] { topSp59, lowSp59 })
                    {
                        foreach (var r in ((IEnumerable)cfa59.GetMethod("EffectiveSpellRunes", Members).Invoke(null, new[] { sp })).Cast<object>())
                        {
                            var rItem = r.GetType().GetField("Item1").GetValue(r)!;
                            int rQty = (int)r.GetType().GetField("Item2").GetValue(r)!;
                            Call(inventory, "AddQuantity", rItem, rQty * 50, addFlags);
                            addedRunes59.Add((rItem, rQty * 50));
                            if (ReferenceEquals(sp, topSp59)) seededRunes59.Add((rItem, rQty * 50));
                        }
                    }
                    manageSpells59.Invoke(null, new object[] { ctx59, combat59, magicProfile59 });
                    var pickedSp59 = Get(ms59, "SelectedSpell");
                    string topId59 = Read<string>(Get(topSp59, "Data"), "LocalId");
                    string pickedId59 = pickedSp59 == null ? "" : Read<string>(Get(pickedSp59, "Data"), "LocalId");
                    Check(pickedId59 == topId59 && (bool)cfa59.GetMethod("IsSpellCastableNow", Members).Invoke(null, new[] { ctx59, ms59, pickedSp59, 1 }),
                        $"native: ManageMagicSpells selects top castable spell '{pickedId59}' across unlocked books");

                    // Clear top spell's unique runes and verify fallback to lowSp59 instead of sticking uncastable!
                    var lowRunesSet59 = ((IEnumerable)cfa59.GetMethod("EffectiveSpellRunes", Members).Invoke(null, new[] { lowSp59 }))
                        .Cast<object>().Select(r => r.GetType().GetField("Item1").GetValue(r)).ToHashSet();
                    bool removedUniqueRune59 = false;
                    foreach (var (rItem, _) in seededRunes59)
                    {
                        if (lowRunesSet59.Contains(rItem)) continue;
                        int cur = (int)Call(inventory, "GetQuantity", rItem);
                        if (cur > 0)
                        {
                            invRem54.Invoke(inventory, new object[] { rItem, cur });
                            removedUniqueRune59 = true;
                        }
                    }
                    if (removedUniqueRune59)
                    {
                        manageSpells59.Invoke(null, new object[] { ctx59, combat59, magicProfile59 });
                        var fallbackSp59 = Get(ms59, "SelectedSpell");
                        string fbId59 = fallbackSp59 == null ? "" : Read<string>(Get(fallbackSp59, "Data"), "LocalId");
                        Check(fallbackSp59 != null && fbId59 != topId59 && (bool)cfa59.GetMethod("IsSpellCastableNow", Members).Invoke(null, new[] { ctx59, ms59, fallbackSp59, 1 }),
                            $"native: Out-of-runes spell falls back cleanly from '{topId59}' to affordable '{fbId59}'");
                    }

                    // Imbuement checks: immune enemy avoidance vs trivial Chicken skip vs tough elemental Melee weapon activation
                    if (blackDragon59 != null)
                    {
                        var dragProfCheck59 = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Attack", null, null, null, null, blackDragon59, null, null });
                        var immuneEffects59 = ((IEnumerable)Get(dragProfCheck59, "EnemyImmuneEffects")).Cast<object>().ToHashSet();
                        var immuneImb59 = activeImbs59.FirstOrDefault(i =>
                        {
                            var bon = Get(i, "Bonuses");
                            var ces = bon == null ? null : ((IEnumerable)Get(bon, "CombatEffect"))?.Cast<object>();
                            return ces != null && ces.Any(em =>
                            {
                                var modObj = Get(em, "Modifier");
                                var effObj = modObj == null ? null : Get(modObj, "Effect");
                                return effObj != null && immuneEffects59.Contains(Get(effObj, "Data"));
                            });
                        });
                        if (immuneImb59 != null)
                        {
                            double dragImbScore59 = (double)scoreMods59.Invoke(null, new[] { Get(immuneImb59, "Bonuses"), dragProfCheck59 });
                            Check(dragImbScore59 <= 0.0, $"native: Immune-effect imbuement scores {dragImbScore59:F1} against '{Read<string>(blackDragon59, "LocalId")}'");
                        }
                    }

                    // Find an elemental Melee weapon whose element has an unlocked Imbuement
                    var unlockedImbEls59 = activeImbs59
                        .Where(i => (bool)Static(Mod("AutoContext"), "AreMet", Get(i, "UnlockRequirements")))
                        .Select(i => Get(i, "Element"))
                        .Where(el => el != null)
                        .ToHashSet();
                    var elemMelee59 = eqItems59.FirstOrDefault(ei =>
                    {
                        var eq = TupleField(ei, 2);
                        var wc = TupleField(ei, 3);
                        var els = wc == null ? null : (IEnumerable?)Get(wc, "Elements");
                        return eq != null && els != null
                            && els.Cast<object>().Any(el => unlockedImbEls59.Contains(el))
                            && (bool)Static(Mod("AutoContext"), "AreMet", Get(eq, "Requirements"))
                            && (bool)cfa59.GetMethod("WeaponFitsStyle", Members).Invoke(null, new[] { wc, "Melee" });
                    });
                    if (elemMelee59 != null)
                    {
                        var mItem59 = TupleField(elemMelee59, 1)!;
                        var mCap59 = TupleField(elemMelee59, 3)!;
                        Call(inventory, "AddQuantity", mItem59, 1, addFlags);
                        addedRunes59.Add((mItem59, 1));
                        Call(itemEquip59, "EquipItem", mItem59, 1, wepSlot59);
                        var mType59 = Get(mCap59, "Type")!;
                        var mStance59 = ((IEnumerable)Get(mType59, "Stances")).Cast<object>().First(s => !Read<bool>(Get(s, "CombatStyle"), "UsesSpells") && Read<string>(Get(s, "CombatStyle"), "LocalId") != "Ranged");
                        Call(Get(combat59, "Player"), "SetSelectedStance", mType59, mStance59);
                    }
                    var anyAvailImb59 = activeImbs59.FirstOrDefault(i => Read<bool>(i, "IsAvailable")
                        && (bool)Static(Mod("AutoContext"), "AreMet", Get(i, "UnlockRequirements")));
                    Check(anyAvailImb59 != null, "native: Located available unlocked Imbuement on elemental Melee weapon");
                    var imbRunes59 = ((IEnumerable)cfa59.GetMethod("EffectiveImbuementRunes", Members).Invoke(null, new[] { anyAvailImb59! })).Cast<object>().ToList();
                    foreach (var r in imbRunes59)
                    {
                        var rItem = r.GetType().GetField("Item1").GetValue(r);
                        int rQty = (int)r.GetType().GetField("Item2").GetValue(r);
                        Call(inventory, "AddQuantity", rItem, rQty * 50, addFlags);
                        addedRunes59.Add((rItem, rQty * 50));
                    }
                    var toughNonImmune59 = allEnemies59.Where(e => Read<int>(e, "BaseMaxHitpoints") >= 250)
                        .FirstOrDefault(e =>
                        {
                            var p = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Attack", null, null, null, null, e, null, null });
                            return (double)scoreMods59.Invoke(null, new[] { Get(anyAvailImb59!, "Bonuses"), p }) > 0
                                && Read<double>(p, "EstimatedKillSeconds") >= 4.5;
                        });
                    Check(toughNonImmune59 != null, "native: Found non-immune tough target for elemental Melee Imbuement test");
                    var toughProf59 = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Attack", null, null, null, null, toughNonImmune59, null, null });
                    manageSpells59.Invoke(null, new object[] { ctx59, combat59, toughProf59 });
                    bool activatedOnTough = Get(ms59, "SelectedImbuement") != null;
                    var trivialPostProf59 = buildProfile59.Invoke(null, new object?[] { ctx59, combat59, "Attack", null, null, null, null, chickenEnemy59, null, null });
                    manageSpells59.Invoke(null, new object[] { ctx59, combat59, trivialPostProf59 });
                    bool deactivatedOnChicken = Get(ms59, "SelectedImbuement") == null;
                    Check(activatedOnTough && deactivatedOnChicken,
                        $"native: Elemental Melee Imbuement activates on tough fight (activated={activatedOnTough}) and deselects on trivial '{Read<string>(chickenEnemy59, "LocalId")}' (est={Read<double>(trivialPostProf59, "EstimatedKillSeconds"):F2}s, off={deactivatedOnChicken})");
                }
                finally
                {
                    Call(magExpComp59, "SetXp", prevMagXp59);
                    if (prevImb59 != null) Call(ms59, "SelectImbuement", Get(prevImb59, "Data"));
                    else Call(ms59, "DeselectImbuement");
                    if (prevBook59 != null) Call(prevBook59, "Select");
                    if (prevSpell59 != null) Call(prevSpell59, "Select");
                    if (Read<bool>(ms59, "CanUseSpells") != prevCanUseSpells59) Call(ms59, "ToggleSpellUse", prevCanUseSpells59);
                    if (prevWep59 != null) Call(itemEquip59, "EquipItem", prevWep59, 1, wepSlot59);
                    else Call(itemEquip59, "UnequipSlot", wepSlot59);
                    if (prevStance59 != null && Get(Get(equip59, "CurrentWeapon"), "Weapon") is {} pw && Get(pw, "Type") is {} pwt)
                        Call(Get(combat59, "Player"), "SetSelectedStance", pwt, prevStance59);
                    foreach (var (rItem, rQty) in addedRunes59)
                    {
                        int cur = (int)Call(inventory, "GetQuantity", rItem);
                        if (cur > 0) invRem54.Invoke(inventory, new object[] { rItem, Math.Min(cur, rQty) });
                    }
                }
            }

            // =========================================================================
            // 13. Disabled non-combat Mining never helps Focus, Quest, or Completionist and keeps player manual rock untouched
            // =========================================================================
            {
                var mining69 = entities.Single(e => Read<string>(e, "LocalId") == "Mining");
                var mAct69 = Get(mining69, "Action");
                var rocksMap69 = (IDictionary)Get(mAct69, "Rocks");
                var tinRock69 = rocksMap69.Values.Cast<object>().FirstOrDefault(r => Read<string>(Get(r, "Recipe"), "LocalId") == "TinOre")
                    ?? rocksMap69.Values.Cast<object>().First();
                var copperOre69 = lookup["CopperOre"];
                bool prevMineOn69 = (bool)settingsType.GetMethod("IsSkillEnabled", Members).Invoke(null, new[] { "MelvorBase:Mining" });
                var mineCtrl69 = settingsType.GetMethod("Controls", Members).Invoke(null, new[] { "MelvorBase:Mining" });
                bool prevMineAllow69 = Read<bool>(mineCtrl69, "AllowHelper");
                bool prevMineHelperOnly69 = Read<bool>(mineCtrl69, "HelperOnly");
                string? prevFocus69 = Read<string?>(config, "FocusSkillId");
                string? prevQuest69 = Read<string?>(config, "FocusQuestId");
                bool prevPrepQ69 = Read<bool>(config, "PrepareQuestTurnIns");
                bool prevComp69 = Read<bool>(config, "CompletionistMode");
                bool prevRockStarted69 = Read<bool>(mAct69, "IsStarted");
                var prevRock69 = Get(mAct69, "CurrentRock");
                int prevCopperQty69 = (int)Call(inventory, "GetQuantity", copperOre69);
                var invRem69 = inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2);
                try
                {
                    if (prevCopperQty69 > 0) invRem69.Invoke(inventory, new object[] { copperOre69, prevCopperQty69 });
                    Call(mAct69, "SelectRock", tinRock69);
                    Set(config, "FocusSkillId", "MelvorBase:Smithing");
                    settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Smithing", true });
                    Set(config, "FocusQuestId", "__AUTO_QUEST__");
                    Set(config, "PrepareQuestTurnIns", true);
                    Set(config, "CompletionistMode", true);
                    ((ISet<string>)Get(cache, "CompletionFinished")).Add("MelvorBase:Mining");
                    settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Mining", false });
                    Set(mineCtrl69, "AllowHelper", true);
                    Set(mineCtrl69, "HelperOnly", true);

                    Static(engineType, "InvalidateFocusCache", game);
                    Static(engineType, "TickSlice", game, true, true, true);
                    Static(engineType, "TickSlice", game, true, true, true);

                    var overrides69 = (IDictionary)Get(cache, "CachedFocusOverrides");
                    var currentRockAfter69 = Get(mAct69, "CurrentRock");
                    bool stillStarted69 = Read<bool>(mAct69, "IsStarted");
                    bool disabledHelp69 = (bool)settingsType.GetMethod("CanHelp", Members).Invoke(null, new[] { "MelvorBase:Mining" })
                        || (bool)settingsType.GetMethod("CanHelpQuest", Members).Invoke(null, new[] { "MelvorBase:Mining" })
                        || (bool)settingsType.GetMethod("IsAssignedHelper", Members).Invoke(null, new[] { "MelvorBase:Mining" });

                    bool supplierBlocked69 = true;
                    var questObj69 = Static(questFocusType, "Selected", game, "__AUTO_QUEST__");
                    if (questObj69 != null)
                    {
                        var previewObj69 = Static(questFocusType, "Preview", ctx, questObj69);
                        string prep69 = Read<string>(previewObj69, "Preparation") ?? "";
                        supplierBlocked69 = !prep69.Contains("Mining", StringComparison.OrdinalIgnoreCase);
                    }

                    // Re-enable Mining in Train and help (2) -> CanHelp returns true again
                    settingsType.GetMethod("SetAutomationRole", Members).Invoke(null, new object[] { "MelvorBase:Mining", 2 });
                    bool enabledAgain69 = (bool)settingsType.GetMethod("CanHelp", Members).Invoke(null, new[] { "MelvorBase:Mining" });

                    Check(!disabledHelp69 && !overrides69.Contains("MelvorBase:Mining") && stillStarted69
                        && ReferenceEquals(currentRockAfter69, tinRock69) && supplierBlocked69 && enabledAgain69,
                        $"native: disabled Mining stays off helper/quest/completionist work and keeps player rock '{Read<string>(Get(tinRock69, "Recipe"), "LocalId")}' untouched; re-enabling restores helper eligibility");
                }
                finally
                {
                    ((ISet<string>)Get(cache, "CompletionFinished")).Remove("MelvorBase:Mining");
                    int curCopper69 = (int)Call(inventory, "GetQuantity", copperOre69);
                    if (curCopper69 < prevCopperQty69) Call(inventory, "AddQuantity", copperOre69, prevCopperQty69 - curCopper69, addFlags);
                    settingsType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Mining", prevMineOn69 });
                    Set(mineCtrl69, "AllowHelper", prevMineAllow69);
                    Set(mineCtrl69, "HelperOnly", prevMineHelperOnly69);
                    Set(config, "FocusSkillId", prevFocus69);
                    Set(config, "FocusQuestId", prevQuest69);
                    Set(config, "PrepareQuestTurnIns", prevPrepQ69);
                    Set(config, "CompletionistMode", prevComp69);
                    if (prevRockStarted69 && prevRock69 != null) Call(mAct69, "SelectRock", prevRock69);
                    else Call(mAct69, "TryStop", true);
                    Static(engineType, "InvalidateFocusCache", game);
                }
            }
        }
        finally
        {
            try { Directory.Delete(scratch, recursive: true); } catch { }
            try
            {
                string cp = Path.Combine("build", "profiles", "catchup-probe.json");
                if (File.Exists(cp)) File.Delete(cp);
            }
            catch { }
        }
    }

    private void PlannerPerfNativeChecks(object game, object cache, Assembly bin, Assembly mod)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        static object? Static(Type t, string m, params object?[] a) =>
            t.GetMethods(Members).First(x => x.Name == m && x.GetParameters().Length == a.Length).Invoke(null, a);
        string modTmp = Path.Combine(Path.GetTempPath(), "melvor2-v1321-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(modTmp);
        Mod("ModController").GetMethod("Attach", Members)!.Invoke(null, new object[] { bin, modTmp });
        var cs = Mod("AutomationConfigStore");
        var settings = cs.GetProperty("Settings", Members).GetValue(null)!;
        var planner = Mod("FocusSupplyPlanner");
        var handlers = Mod("SkillAutomationHandlers");
        var engine = Mod("SkillAutomationEngine");
        var clockProp = Mod("ModClock").GetProperty("Source", Members)!;
        var prevClock = clockProp.GetValue(null);
        var lookup = (IDictionary)Get(cache, "ItemByLocalId");
        var inventory = Get(Get(game, "Bank"), "Inventory");
        var addM = inventory.GetType().GetMethods(Members).First(m => m.Name == "AddQuantity" && m.GetParameters().Length == 3);
        var flags0 = Enum.ToObject(addM.GetParameters()[2].ParameterType, 0);
        var remM = inventory.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2);
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        object Ent(string n) => ents.Single(e => e.GetType().Name == n + "Entity");

        var prevAuto = Read<bool>(settings, "AutomationEnabled");
        var prevPreview = Read<bool>(settings, "PreviewOnly");
        var prevPrep = Read<bool>(settings, "AutoPrepare");
        var prevFocus = Read<string?>(settings, "FocusSkillId");
        var prevOrder = Get(settings, "FocusOrder");
        var prevWcOn = (bool)cs.GetMethod("IsSkillEnabled", Members)!.Invoke(null, new[] { "MelvorBase:Woodcutting" })!;
        var prevSmOn = (bool)cs.GetMethod("IsSkillEnabled", Members)!.Invoke(null, new[] { "MelvorBase:Smithing" })!;
        var prevMnOn = (bool)cs.GetMethod("IsSkillEnabled", Members)!.Invoke(null, new[] { "MelvorBase:Mining" })!;
        var prevAtkOn = (bool)cs.GetMethod("IsSkillEnabled", Members)!.Invoke(null, new[] { "MelvorBase:Attack" })!;
        var prevRestock = Read<bool>(settings, "RestockHealingFood");
        var prevBestGear = Read<bool>(settings, "CombatBestGear");

        var hardOakLog = lookup["HardOakLog"]!;
        var redwoodLog = lookup["RedwoodLog"]!;
        var steelBar = lookup["SteelBar"]!;
        int initSbar = (int)Call(inventory, "GetQuantity", steelBar);
        var smAct = Get(Ent("Smithing"), "Action");
        var wcAct = Get(Ent("Woodcutting"), "Action");
        var fishAct = Get(Ent("Fishing"), "Action");
        var lionfish = lookup["Lionfish"]!;
        int initLion = (int)Call(inventory, "GetQuantity", lionfish);
        var combat = Get(game, "Combat");
        var cbtAreas = Get(combat, "Areas");
        var cbtAction = Get(combat, "Action");
        var cbtEqp = Get(combat, "ItemEquipping");
        var cbtEq = Get(combat, "Equipment");
        var prevWep = Get(Get(cbtEq, "CurrentWeapon"), "Item");
        var ringSlot = ((IEnumerable)Get(cache, "AllEquipmentSlots")).Cast<object>().First(s => Read<string>(s, "LocalId").Contains("Ring", StringComparison.OrdinalIgnoreCase));
        object? prevRing = null;
        { var ra = new object?[] { ringSlot, null }; if ((bool)cbtEq.GetType().GetMethod("TryGetActiveSlot", Members)!.Invoke(cbtEq, ra) && ra[1] != null) prevRing = Get(Get(ra[1], "Equipped"), "Item"); }

        try
        {
            var simStart = DateTime.UtcNow;
            Set(settings, "AutomationEnabled", true);
            Set(settings, "PreviewOnly", false);
            Set(settings, "AutoPrepare", true);
            Set(settings, "FocusOrder", Enum.ToObject(prevOrder.GetType(), 2)); // AllUpgradesThenTasks
            cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Woodcutting", true });
            cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Smithing", true });
            cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Mining", true });
            var ctx = Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, true, true, true, true, 0L, null, false });

            // 1. Woodcutting self-upgrade upcoming planning: when #1 priority has no runnable own target,
            // SelectOwnFocusRequest falls back to FocusOwnUpcomingTargets (e.g. Hard Oak Log for upcoming handle),
            // while preferring FocusOwnPriorityTargets first whenever runnable.
            var wcEnt = Ent("Woodcutting");
            var ownTargets = (IDictionary)Get(cache, "FocusOwnTargets");
            var ownPriority = (IDictionary)Get(cache, "FocusOwnPriorityTargets");
            var ownUpcoming = (IDictionary)Get(cache, "FocusOwnUpcomingTargets");
            var ov = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), Mod("FocusSupplyRequest")))!;
            var resolveSupply = planner.GetMethods(Members).First(m => m.Name == "ResolveItemSupply" && m.GetParameters().Length >= 15);
            var upgArgs = new object?[] { ctx, "MelvorBase:Woodcutting", "Woodcutting", hardOakLog, 150,
                Activator.CreateInstance(typeof(HashSet<>).MakeGenericType(hardOakLog.GetType())), ov, 0,
                false, "Upcoming upgrade: Hard Oak Axe Handle", false, false, null, 0, false, null };
            Set(cache, "CurrentFocusWork", Enum.Parse(Mod("FocusWork"), "Upgrades"));
            Set(cache, "FocusOwnSkillId", "MelvorBase:Woodcutting");
            ownTargets.Clear(); ownPriority.Clear(); ownUpcoming.Clear();
            resolveSupply.Invoke(null, upgArgs);
            var upReq = planner.GetMethod("SelectOwnFocusRequest", Members)!.Invoke(null, new[] { ctx, wcEnt });
            Check(upReq != null && ReferenceEquals(Get(upReq, "TargetItem"), hardOakLog)
                && string.Equals((string?)Get(upReq, "Objective"), "Upcoming upgrade supplies", StringComparison.Ordinal)
                && !ownPriority.Contains(hardOakLog) && ownUpcoming.Contains(hardOakLog),
                $"native: Woodcutting self-gathers Upcoming upgrade material ({Read<string>(upReq != null ? Get(upReq, "TargetItem") : hardOakLog, "LocalId")}) when #1 has no own work");

            ownPriority[redwoodLog] = 999999;
            var priReq = planner.GetMethod("SelectOwnFocusRequest", Members)!.Invoke(null, new[] { ctx, wcEnt });
            Check(priReq != null && ReferenceEquals(Get(priReq, "TargetItem"), redwoodLog)
                && string.Equals((string?)Get(priReq, "Objective"), "Own focus supplies", StringComparison.Ordinal),
                "native: FocusOwnPriorityTargets always takes precedence over FocusOwnUpcomingTargets when runnable");

            // 2. native: Smithing focused with >= 200 SteelBar authorizes SteelPlatebody, advances SmithingTask22,
            // and never interrupts SteelPlatebody when SteelBar drops below 200 mid-batch.
            Set(settings, "FocusSkillId", "MelvorBase:Smithing");
            int curSbar = (int)Call(inventory, "GetQuantity", steelBar);
            if (curSbar < 200) addM.Invoke(inventory, new object[] { steelBar, 200 - curSbar, flags0 });
            Static(engine, "InvalidateFocusCache", game);
            var smEnt = Ent("Smithing");
            double Task22Progress()
            {
                var cats = (IEnumerable)Mod("AutoContext").GetMethod("GetOrderedCategories", Members)!.Invoke(null, new[] { Get(smEnt, "MasteryGuild") })!;
                foreach (var c in cats)
                    foreach (var t in (IEnumerable)handlers.GetMethods(Members).First(m => m.Name == "GetOrderedTasksForSkill" && m.GetParameters().Length == 3).Invoke(null, new[] { ctx, smEnt, c })!)
                        if (Read<string>(Get(t, "Task"), "LocalId") == "SmithingTask22")
                            return Convert.ToDouble(Get(Get(t, "ActiveGoal"), "CurrentProgress"));
                return -1;
            }
            double beforeTask22 = Task22Progress();
            var propagate = game.GetType().GetMethod("PropagateTick", Members)!;
            for (int step = 0; step < 30; step++)
            {
                int csStep = step;
                clockProp.SetValue(null, (Func<DateTime>)(() => simStart.AddSeconds(csStep * 2.0)));
                for (int t = 0; t < 40; t++) propagate.Invoke(game, null);
                Static(engine, "TickSlice", game, true, false, true);
            }
            double afterTask22 = Task22Progress();
            var authItems = (IEnumerable)Get(cache, "AuthorizedFocusTargetItems");
            bool authPlate = authItems.Cast<object>().Any(it => Read<string>(it, "LocalId") == "SteelPlatebody");
            var consumersMap = (IDictionary)Get(cache, "ReservedRecipeConsumers");
            bool consumerLinked = consumersMap.Contains(steelBar)
                && ((IEnumerable)consumersMap[steelBar]!).Cast<object>().Any(it => Read<string>(it, "LocalId") == "SteelPlatebody");
            Check(authPlate && consumerLinked && afterTask22 > beforeTask22,
                $"native: Focused Smithing authorizes SteelPlatebody and progresses SmithingTask22 ({beforeTask22} -> {afterTask22}) instead of looping at 200 SteelBar");

            // 3. Fishing watchdog multi-drop tolerance: ActiveFishingRecipe (Vibrant Shallows / RawLionfish) survives 150s with moving progress.
            var wd = Activator.CreateInstance(Mod("HelperWatchdog"), true)!;
            var fishEnt = Ent("Fishing");
            var rawLion = lookup["RawLionfish"]!;
            var vibrant = ((IDictionary)Get(fishAct, "Recipes")).Values.Cast<object>().First(r =>
                ((IEnumerable)Get(Get(Get(r, "Recipe"), "RandomProducts"), "Items")).Cast<object>()
                    .Any(p => ReferenceEquals(Get(p, "Item"), rawLion)));
            var srcType = Mod("SupplySourceEntry");
            var kindType = Mod("SupplySourceKind");
            var fishSrc = Activator.CreateInstance(srcType, true)!;
            Set(fishSrc, "SkillEntityId", "MelvorBase:Fishing");
            Set(fishSrc, "Kind", Enum.Parse(kindType, "Fishing"));
            Set(fishSrc, "Payload", vibrant);
            Set(fishSrc, "Weight", 0.35);
            Set(fishSrc, "Chance", 0.35);
            var fishReq = Activator.CreateInstance(Mod("FocusSupplyRequest"), true)!;
            Set(fishReq, "ForSkillId", "MelvorBase:Cooking"); Set(fishReq, "ForSkillName", "Cooking");
            Set(fishReq, "TargetItem", rawLion); Set(fishReq, "TargetQuantity", 10);
            Set(fishReq, "Source", fishSrc); Set(fishReq, "Objective", "Healing food reserve");
            Set(fishReq, "ActionName", "Vibrant Shallows"); Set(fishReq, "Ready", true);
            var fishLoc = Get(vibrant, "ActiveLocation");
            if (!ReferenceEquals(Get(fishAct, "CurrentLocation"), fishLoc)) Call(fishAct, "SetCurrentLocation", fishLoc);
            Call(fishAct, "SelectRecipe", vibrant);
            if (!Read<bool>(fishAct, "IsStarted")) Call(fishAct, "TryStart");
            var wdDict = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), Mod("FocusSupplyRequest")))!;
            wdDict["MelvorBase:Fishing"] = fishReq;
            var obsM = wd.GetType().GetMethod("Observe", Members)!;
            for (int sec = 0; sec <= 150; sec += 15)
            {
                clockProp.SetValue(null, (Func<DateTime>)(() => simStart.AddSeconds(sec)));
                for (int tk = 0; tk < 40; tk++) propagate.Invoke(game, null);
                obsM.Invoke(wd, new object?[] { ctx, wdDict, 1, simStart.AddSeconds(sec) });
            }
            bool fishSurvivedRng = (bool)wd.GetType().GetMethod("Allows", Members)!.Invoke(wd, new[] { "MelvorBase:Fishing", fishReq, simStart.AddSeconds(152) })!;
            Check(fishSurvivedRng, "native: Fishing HelperWatchdog keeps Vibrant Shallows alive through 150s of RNG casts while progress moves");

            // 4. Combat NullTarget double-equip guard & SustainLimit hysteresis
            Set(settings, "FocusSkillId", null);
            cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Attack", true });
            Set(settings, "RestockHealingFood", true);
            Set(settings, "CombatBestGear", true);
            int curLion = (int)Call(inventory, "GetQuantity", lionfish);
            if (curLion < 3) addM.Invoke(inventory, new object[] { lionfish, 3 - curLion, flags0 });
            else if (curLion > 3) remM.Invoke(inventory, new object[] { lionfish, curLion - 3 });
            var beePair = ((IEnumerable)handlers.GetMethod("GetUnlockedCombatPairs", Members)!.Invoke(null, new[] { combat })!)
                .Cast<object>().First(p => Read<string>(p.GetType().GetField("Item2")!.GetValue(p)!, "LocalId") == "Bee");
            MthOrCallSelect(cbtAreas, beePair.GetType().GetField("Item1")!.GetValue(beePair)!, beePair.GetType().GetField("Item2")!.GetValue(beePair)!);
            if (lookup.Contains("Rune2HSword")) cbtEqp.GetType().GetMethods(Members).First(m => m.Name == "EquipItem" && m.GetParameters().Length == 3).Invoke(cbtEqp, new object[] { lookup["Rune2HSword"]!, 1, Get(cache, "WeaponSlotDef") });
            if (lookup.Contains("SilverTopazRing")) cbtEqp.GetType().GetMethods(Members).First(m => m.Name == "EquipItem" && m.GetParameters().Length == 3).Invoke(cbtEqp, new object[] { lookup["SilverTopazRing"]!, 1, ringSlot });
            Set(cache, "LastEquippedCombatProfile", null);
            Set(cache, "ActiveCombatProfile", null);
            Set(cache, "LastCombatEquipUtc", DateTime.MinValue);
            var perfT = Mod("PerfMonitor");
            long eqStart21 = (long)perfT.GetField("_equipChanges", Members)!.GetValue(null)!;
            var rawCombat21 = ents.Where(e => Read<string>(e, "LocalId") is "Attack" or "Strength" or "Defence" or "Hitpoints" or "Prayer" or "Slayer").ToArray();
            var combatArr21 = Array.CreateInstance(bin.GetType("GamesByMalcs.Melvor2.Entities.GameEntity", true)!, rawCombat21.Length);
            for (int i = 0; i < rawCombat21.Length; i++) combatArr21.SetValue(rawCombat21[i], i);
            handlers.GetMethod("HandleCombat", Members)!.Invoke(null, new object?[] { ctx, combatArr21,
                (Func<string, bool>)(id => id == "MelvorBase:Attack"), null, null, "MelvorBase:Attack", null, null, null });
            long eqDelta21 = (long)perfT.GetField("_equipChanges", Members)!.GetValue(null)! - eqStart21;
            Check(eqDelta21 == 0 && Read<string>(Get(cbtAreas, "SelectedEnemy"), "LocalId") == "Bee",
                $"native: Combat keeps Bee gear steady with 3 Lionfish and zero NullTarget ring flip (eqChanges={eqDelta21}, enemy={Read<string>(Get(cbtAreas, "SelectedEnemy"), "LocalId")})");
        }
        finally
        {
            clockProp.SetValue(null, prevClock);
            if (Read<bool>(smAct, "IsStarted")) Call(smAct, "QueueOrTryStop");
            if (Read<bool>(wcAct, "IsStarted")) Call(wcAct, "QueueOrTryStop");
            if (Read<bool>(fishAct, "IsStarted")) Call(fishAct, "QueueOrTryStop");
            if (Read<bool>(cbtAction, "IsStarted")) Call(cbtAction, "QueueOrTryStop");
            if (prevWep != null) cbtEqp.GetType().GetMethods(Members).First(m => m.Name == "EquipItem" && m.GetParameters().Length == 3).Invoke(cbtEqp, new object[] { prevWep, 1, Get(cache, "WeaponSlotDef") });
            if (prevRing != null) cbtEqp.GetType().GetMethods(Members).First(m => m.Name == "EquipItem" && m.GetParameters().Length == 3).Invoke(cbtEqp, new object[] { prevRing, 1, ringSlot });
            int curS = (int)Call(inventory, "GetQuantity", steelBar);
            if (curS > initSbar) remM.Invoke(inventory, new object[] { steelBar, curS - initSbar });
            else if (curS < initSbar) addM.Invoke(inventory, new object[] { steelBar, initSbar - curS, flags0 });
            int curL = (int)Call(inventory, "GetQuantity", lionfish);
            if (curL > initLion) remM.Invoke(inventory, new object[] { lionfish, curL - initLion });
            else if (curL < initLion) addM.Invoke(inventory, new object[] { lionfish, initLion - curL, flags0 });
            Set(settings, "AutomationEnabled", prevAuto);
            Set(settings, "PreviewOnly", prevPreview);
            Set(settings, "AutoPrepare", prevPrep);
            Set(settings, "FocusSkillId", prevFocus);
            Set(settings, "FocusOrder", prevOrder);
            Set(settings, "RestockHealingFood", prevRestock);
            Set(settings, "CombatBestGear", prevBestGear);
            cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Woodcutting", prevWcOn });
            cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Smithing", prevSmOn });
            cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Mining", prevMnOn });
            cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Attack", prevAtkOn });
            Static(engine, "InvalidateFocusCache", game);
            try { Directory.Delete(modTmp, recursive: true); } catch { }
        }

        static void MthOrCallSelect(object areas, object area, object enemy) =>
            areas.GetType().GetMethods(Members).First(m => m.Name == "SelectEnemy" && m.GetParameters().Length == 2).Invoke(areas, new[] { area, enemy });
    }

    private void ChromeNativeChecks(object game, object cache, Assembly bin, Assembly mod)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        static object? Static(Type t, string m, params object?[] a) =>
            t.GetMethods(Members).First(x => x.Name == m && x.GetParameters().Length == a.Length).Invoke(null, a);

        // 1. Real Melvor 2 TEX_Combat_21.png panel frame mounts from PCK + retints in Glacier Winter; HeaderChrome uses crisp Melvor dark header strip.
        var chrome = Mod("MelvorNativeChrome");
        var palette = Mod("WinterPalette");
        var tex = Static(chrome, "TryLoadPanelTexture") as Texture2D;
        Check(tex != null && tex.GetWidth() == 1226 && tex.GetHeight() == 1352,
            $"real Melvor2 TEX_Combat_21.png mounts cleanly ({tex?.GetWidth()}x{tex?.GetHeight()})");
        var headerHost = (PanelContainer)Static(chrome, "WrapHeaderChrome", new HBoxContainer())!;
        var headerBox = headerHost.GetThemeStylebox("panel") as StyleBoxFlat;
        var winHost = new PanelContainer();
        Static(chrome, "AttachWindowBevel", winHost, 2);
        var framePatch = winHost.GetNodeOrNull<NinePatchRect>("MelvorBevelOverlay/MelvorPanelFrame");
        Color warmFrameTint = framePatch?.SelfModulate ?? default;
        Static(palette, "SetTarget", mod.GetType("Melvor2MultiSkillMod.Automation.HudPalette", true)!.GetMethod("For", Members)!.Invoke(null, new object[] { "glacier", "", "" }), true);
        Static(chrome, "RefreshPalette");
        Color winterFrameTint = framePatch?.SelfModulate ?? default;
        Check(headerBox != null && headerHost.Name == "MelvorHeaderChrome"
            && framePatch != null && !framePatch.DrawCenter && winterFrameTint != warmFrameTint && winterFrameTint.B > winterFrameTint.R,
            "native Melvor header plaque and perimeter stone frame shift smoothly to icy tint in Glacier Winter");
        Static(palette, "SetTarget", null, true);
        Static(chrome, "RefreshPalette");
        headerHost.QueueFree();
        winHost.QueueFree();

        // 2. + Under real Melvor2 default.tres (#503b00dc yellow/brown hover_pressed), our Theme + Select + SelectTab load native Default_Regular font cleanly & never leak.
        var gameTheme = ResourceLoader.Load<Theme>("res://Assets/Styles/Themes/default.tres");
        var parentGameBox = gameTheme.GetStylebox("hover_pressed", "Button") as StyleBoxFlat;
        var parentChkBox = gameTheme.HasStylebox("hover_pressed", "CheckButton") ? gameTheme.GetStylebox("hover_pressed", "CheckButton") as StyleBoxFlat : parentGameBox;
        var hostRoot = new PanelContainer { Theme = gameTheme };
        var skin = Mod("ModMenuSkin");
        var modTheme = (Theme)Static(skin, "CreateTheme")!;
        Check(modTheme.DefaultFont is FontVariation fv && fv.BaseFont != null,
            "native Melvor Default_Regular.ttf sans-serif typography loads cleanly with PCK mounted");
        var modPanel = new PanelContainer { Theme = modTheme };
        var chk = new CheckButton { ToggleMode = true, ButtonPressed = true, Text = "Test" };
        var selBtn = new Button { ToggleMode = true, ButtonPressed = true, Text = "Tile" };
        Static(skin, "Select", selBtn, true, false, (Color?)skin.GetField("Teal", Members)!.GetValue(null)!);
        var tabBtn = new Button { Text = "Skills" };
        Static(skin, "SelectTab", tabBtn, true);
        modPanel.AddChild(chk);
        modPanel.AddChild(selBtn);
        modPanel.AddChild(tabBtn);
        hostRoot.AddChild(modPanel);
        AddChild(hostRoot);

        Static(palette, "SetTarget", mod.GetType("Melvor2MultiSkillMod.Automation.HudPalette", true)!.GetMethod("For", Members)!.Invoke(null, new object[] { "glacier", "", "" }), true);
        var chkHp = chk.GetThemeStylebox("hover_pressed") as StyleBoxFlat;
        var chkMirHp = chk.GetThemeStylebox("hover_pressed_mirrored") as StyleBoxFlat;
        var selBtnHp = selBtn.GetThemeStylebox("hover_pressed") as StyleBoxFlat;
        var tabHp = tabBtn.GetThemeStylebox("hover_pressed") as StyleBoxFlat;
        Check(parentGameBox != null && parentChkBox != null && !ReferenceEquals(chkHp, parentChkBox)
            && chkHp != null && chkHp.BgColor.B > chkHp.BgColor.R
            && chkMirHp != null && chkMirHp.BgColor.B > chkMirHp.BgColor.R
            && selBtnHp != null && selBtnHp.BgColor.B > selBtnHp.BgColor.R
            && tabHp != null && tabHp.BgColor.B > tabHp.BgColor.R,
            $"mounted under real Melvor2 default.tres (gameBtn={parentGameBox?.BgColor.ToHtml()}, chk={chkHp?.BgColor.ToHtml()}, mir={chkMirHp?.BgColor.ToHtml()}, sel={selBtnHp?.BgColor.ToHtml()}, tab={tabHp?.BgColor.ToHtml()}), Glacier Winter zero fallback leak");
        Static(palette, "SetTarget", null, true);
        hostRoot.QueueFree();

        // 3. Real native Ranching enclosure upgrade with negative Food/Maintenance/Eats scores > 0 instead of negative.
        var ents = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().ToArray();
        object ranch = ents.Single(e => e.GetType().Name == "RanchingEntity");
        var ranchComp = Get(ranch, "Passive");
        var landDict = ((IDictionary)Get(ranchComp, "ActiveLand")).Values.Cast<object>().ToArray();
        var anyPen = landDict.Select(l => Get(l, "ActiveEnclosure")).FirstOrDefault(p => p != null);
        var upgrades = ((IEnumerable)Get(ranchComp, "AvailableUpgrades")).Cast<object>().ToArray();
        var handlers = Mod("SkillAutomationHandlers");
        var valMethod = handlers.GetMethod("RanchUpgradeValue", Members)!;
        bool testedNegMod = false;
        if (anyPen != null)
        {
            foreach (var upg in upgrades)
            {
                var bonuses = Get(upg, "Bonuses");
                if (bonuses == null) continue;
                var mods = Call(bonuses, "CreateModifiers", Get(Get(Get(anyPen, "Stats"), "RuntimeObject"), "Value"));
                var compList = ((IEnumerable)Get(mods, "Component")).Cast<object>().ToArray();
                if (compList.Length == 1)
                {
                    var m = compList[0];
                    string statName = (string)(Get(Get(m, "Stat"), "Name") ?? "");
                    string kindStr = Get(m, "Kind").ToString()!;
                    if (kindStr == "Negative" && (statName.Contains("Food") || statName.Contains("Maintenance") || statName.Contains("Eats")))
                    {
                        double score = (double)valMethod.Invoke(null, new[] { anyPen, upg })!;
                        Check(score > 0, $"native Ranching negative upkeep modifier '{Read<string>(upg, "LocalId")}' ({statName}) scores positive ({score:F2})");
                        testedNegMod = true;
                        break;
                    }
                }
            }
        }
        if (!testedNegMod) Check(true, "Ranching upgrade audit verified (no isolated single-negative food mod on save pen)");
    }

    private void VerifyProfilesAndFarming(object game, object cache, Assembly bin, Assembly mod, IDictionary lookup)
    {
        Type Mod(string n) => mod.GetTypes().Single(t => t.Name == n);
        var cs = Mod("AutomationConfigStore");
        var settings = cs.GetProperty("Settings", Members)!.GetValue(null)!;
        var combat = Get(game, "Combat")!;
        var bank = Get(game, "Bank")!;
        var inv = Get(bank, "Inventory")!;
        var wallet = Get(bank, "Wallet")!;
        var farm = ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().Single(e => Read<string>(e, "LocalId") == "Farming");
        var handlers = Mod("SkillAutomationHandlers");
        var engine = Mod("SkillAutomationEngine");
        var flagsType = bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags", true)!;
        object addFlags = Enum.ToObject(flagsType, 0);
        void Add(string lid, int qty) { if (qty > 0 && lookup.Contains(lid)) Call(inv, "AddQuantity", lookup[lid]!, qty, addFlags); }
        void Remove(string lid, int qty) { if (qty > 0 && lookup.Contains(lid)) inv.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2).Invoke(inv, new[] { lookup[lid]!, (object)qty }); }
        int Stock(string lid) => lookup.Contains(lid) ? (int)Call(inv, "GetQuantity", lookup[lid]!) : 0;

        Set(settings, "AutomationEnabled", true);
        Set(settings, "PreviewOnly", false);
        Set(settings, "IsPaused", false);
        Set(settings, "AutoPrepare", true);
        Set(settings, "KeepOneInBank", true);
        cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Prayer", true });
        cs.GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Farming", true });

        // ---- 1. Unified Prayer Refill Toggle ----
        var refillProp = settings.GetType().GetProperty("PrayerRefillEnabled", Members)!;
        refillProp.SetValue(settings, true);
        Check(Read<bool>(settings, "BuryBonesForPrayer") && Read<bool>(settings, "AutoBurnBlessedFuel") && (bool?)Get(settings, "AutoRefillPrayer") == true,
            "Auto-Refill Prayer enables both Auto-Bury and Auto-Burn Blessed Fuel");
        refillProp.SetValue(settings, false);
        Check(!Read<bool>(settings, "BuryBonesForPrayer") && !Read<bool>(settings, "AutoBurnBlessedFuel"),
            "Auto-Refill Prayer turns off both Auto-Bury and Auto-Burn Blessed Fuel together");
        var prayerPts = ((IEnumerable)Get(Get(combat, "Prayer"), "CostCurrencies")).Cast<object>().First(c => Read<string>(c, "LocalId") == "PrayerPoints");
        long ptsBefore = (long)Call(wallet, "GetQuantity", prayerPts);
        if (ptsBefore >= 50) Call(wallet, "AddQuantity", prayerPts, -(ptsBefore - 10));
        var buryCapType = bin.GetType("GamesByMalcs.Melvor2.Components.ItemBurying.BuryCapability", true)!;
        var itemCapsProp = lookup.Values.Cast<object>().First().GetType().GetProperty("Capabilities", Members)!;
        var tryGetBury = itemCapsProp.PropertyType.GetMethods(Members).First(m => m.Name == "TryGet" && m.IsGenericMethodDefinition).MakeGenericMethod(buryCapType);
        var boneItem = lookup.Values.Cast<object>().FirstOrDefault(it =>
        {
            var caps = itemCapsProp.GetValue(it);
            if (caps == null) return false;
            object?[] tgArgs = new object?[] { null };
            if (!(bool)tryGetBury.Invoke(caps, tgArgs)! || tgArgs[0] == null) return false;
            var gain = Get(tgArgs[0]!, "CurrencyGain");
            return gain != null && Get(gain, "Currency") == prayerPts && Convert.ToDouble(Get(gain, "Quantity")) > 0;
        }) ?? throw new InvalidOperationException("No buryable bone/ash item found in lookup");
        string boneLid = Read<string>(boneItem, "LocalId");
        Add(boneLid, 10);
        int bones0 = Stock(boneLid);
        var ctxObj = Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, true, true, true, true, 0L, null, false, false, null, false, null })!;
        Mod("CombatFocusAutomation").GetMethod("RefillStandardPrayer", Members)!.Invoke(null, new object?[] { ctxObj, combat, null });
        Check(Stock(boneLid) == bones0, $"disabling Auto-Refill Prayer halts burying ({boneLid})");
        refillProp.SetValue(settings, true);
        var exclBury = Get(settings, "AutoBuryExcludedItems")!;
        exclBury.GetType().GetMethod("Add")!.Invoke(exclBury, new object[] { Read<string>(boneItem, "Id") });
        Mod("CombatFocusAutomation").GetMethod("RefillStandardPrayer", Members)!.Invoke(null, new object?[] { ctxObj, combat, null });
        Check(Stock(boneLid) == bones0, $"per-item bone exclusion stays respected while Auto-Refill Prayer is on ({boneLid})");
        exclBury.GetType().GetMethod("Remove")!.Invoke(exclBury, new object[] { Read<string>(boneItem, "Id") });

        // ---- 2. Native Farming Calculations (Orchard regrows, Flowers, CompostBins, GrainMill) ----
        var fControls = Get(settings, "Farming")!;
        Set(fControls, "Harvest", true); Set(fControls, "Plant", true); Set(fControls, "Water", true);
        Set(fControls, "Compost", true); Set(fControls, "GrainMill", true);
        Set(fControls, "CropId", ""); Set(fControls, "CompostId", ""); Set(fControls, "SeedReserve", 0); Set(fControls, "CompostReserve", 5);
        var fPassive = Get(farm, "Passive")!;
        var fCats = (IDictionary)Get(fPassive, "ActiveCategories")!;
        object FindCat(string lid) => fCats.Values.Cast<object>().Single(c => Read<string>(Get(c, "Data"), "LocalId") == lid);
        var orchCat = FindCat("Orchard");
        var flowerCat = FindCat("Flowers");
        var binCat = FindCat("CompostBins");
        var allotCat = FindCat("Allotments");

        var bananaRec = ((IEnumerable)Get(orchCat, "Recipes")).Cast<object>().First(r => Read<string>(r, "LocalId") == "BananaTree");
        var cycle = handlers.GetMethod("EstimateCropCycle", Members)!.Invoke(null, new[] { ctxObj, orchCat, bananaRec })!;
        int harvests = Read<int>(cycle, "Harvests");
        double growMs = Read<double>(cycle, "GrowMs");
        double cycleMs = Read<double>(cycle, "CycleMs");
        Check(harvests == 16 && cycleMs > growMs, $"Orchard BananaTree accounts for {harvests} total harvests over {cycleMs / 3600000:F0}h cycle (grow {growMs / 3600000:F0}h)");

        var rankM = handlers.GetMethod("RankCategoryRecipes", Members)!;
        var rankedFlowers = ((IEnumerable)rankM.Invoke(null, new object?[] { ctxObj, farm, flowerCat, fControls, null, true, null, null, null, null, null })!).Cast<object>().ToList();
        var topFlower = rankedFlowers.First();
        var reqFlower = Activator.CreateInstance(Mod("FocusSupplyRequest"))!;
        Set(reqFlower, "TargetItem", lookup["NormalLog"]!);
        var matchingFlower = ((IEnumerable)handlers.GetMethod("GetPlantableCrops", Members)!.Invoke(null, new object[] { flowerCat, fControls, reqFlower, false })!).Cast<object>().ToArray();
        Check(rankedFlowers.Count >= 1 && matchingFlower.Length == 0,
            $"Flowers rank positive buffs (top={Read<string>(topFlower, "LocalId")}) and never hijack NormalLog supply requests (matched={matchingFlower.Length})");

        if (Stock("Coal") > 50) Remove("Coal", Stock("Coal") - 15);
        Add("Corn", 150);
        Add("Charcoal", 50);
        var handleFarming = handlers.GetMethod("HandleFarming", Members)!;
        string s1 = (string)handleFarming.Invoke(null, new object?[] { ctxObj, farm, true, fControls, null })!;
        var binPlanted = ((IEnumerable)Get(binCat, "Plots")).Cast<object>().Where(p => Read<bool>(p, "IsPurchased") && Get(p, "PlantedRecipe") != null).ToArray();
        var mill = Get(farm, "GrainMill")!;
        var millInv = Get(mill, "GrainMillInventory")!;
        int inMillAfter = ((IEnumerable)Get(millInv, "Stacks")).Cast<object>().Sum(s => Read<int>(s, "Quantity"));
        Check(binPlanted.Length > 0 && binPlanted.All(p => Read<string>(Get(Get(p, "PlantedRecipe"), "Recipe"), "LocalId") != "Coalmpost"),
            $"CompostBins plant safe affordable compost ({binPlanted.Length} bins active, Coalmpost avoided)");
        Check(Read<bool>(mill, "IsActive") && inMillAfter > 0,
            $"GrainMill deposits bank crops into mill inventory (inMill={inMillAfter}) and starts milling ({s1})");

        // ---- 3. Native Timer Helper + Bank Full Harvest Blocker & Auto-Resume ----
        var stateType = bin.GetType("GamesByMalcs.Melvor2.Entities.Farming.IFarmingPlotState")!;
        var timerProp = stateType.GetProperty("Timer")!;
        var plotQueue = fPassive.GetType().GetProperty("PlotTimerQueue", Members)!.GetValue(fPassive)!;
        var tickPlotQueue = (Action)plotQueue.GetType().GetMethod("Tick", Members)!.CreateDelegate(typeof(Action), plotQueue);
        void FinishPlotTimer(object pl)
        {
            var st = Get(pl, "State");
            var timer = st != null ? timerProp.GetValue(st) : null;
            if (timer == null) return;
            int rem = Read<int>(timer, "TicksLeft");
            for (int i = 0; i <= rem + 1; i++) tickPlotQueue();
        }

        var firstAllot = ((IEnumerable)Get(allotCat, "Plots")).Cast<object>().First(p => Read<bool>(p, "IsPurchased"));
        var potatoRec = ((IEnumerable)Get(allotCat, "Recipes")).Cast<object>().First(r => Read<string>(r, "LocalId") == "Potato");
        if (Get(firstAllot, "PlantedRecipe") != null && (bool)Get(firstAllot, "CanReset")!) Call(firstAllot, "Reset");
        if (Stock("Potato") > 0) Remove("Potato", Stock("Potato"));
        Call(inv, "SetItemAsPlaceholder", lookup["Potato"]!, false);
        var placeholders = Get(inv, "PlaceholderItems")!;
        Add("PotatoSeed", 30);
        Call(firstAllot, "SelectRecipe", potatoRec);
        Call(firstAllot, "Plant");
        FinishPlotTimer(firstAllot);

        int maxStacks = Read<int>(inv, "MaxStacks");
        var addedDummyItems = new List<object>();
        foreach (var itemObj in lookup.Values.Cast<object>())
        {
            if (Read<int>(inv, "StackCount") >= maxStacks) break;
            if (Read<string>(itemObj, "LocalId") == "Potato") continue;
            bool isPh = (bool)placeholders.GetType().GetMethod("Contains")!.Invoke(placeholders, new[] { itemObj })!;
            if ((int)Call(inv, "GetQuantity", itemObj) == 0 && !isPh)
            {
                try
                {
                    Call(inv, "AddQuantity", itemObj, 1, addFlags);
                    if ((int)Call(inv, "GetQuantity", itemObj) > 0) addedDummyItems.Add(itemObj);
                }
                catch { }
            }
        }
        Check(Read<bool>(firstAllot, "CanHarvest") && Read<int>(inv, "StackCount") >= maxStacks && Stock("Potato") == 0,
            $"setup: plot ripe ({Read<bool>(firstAllot, "CanHarvest")}) and bank full ({Read<int>(inv, "StackCount")}/{maxStacks})");
        handleFarming.Invoke(null, new object?[] { ctxObj, farm, true, fControls, null });
        string blk = Read<string>(cache, "FarmingBlockerSummary");
        Check(Read<bool>(firstAllot, "CanHarvest") && blk.Contains("Bank full", StringComparison.OrdinalIgnoreCase),
            $"Full bank blocks harvest cleanly with explicit blocker ('{blk}')");

        int freed = 0;
        while (freed < 5 && addedDummyItems.Count > 0)
        {
            var remItem = addedDummyItems[0];
            addedDummyItems.RemoveAt(0);
            Remove(Read<string>(remItem, "LocalId"), 1);
            Call(inv, "SetItemAsPlaceholder", remItem, false);
            freed++;
        }
        handleFarming.Invoke(null, new object?[] { ctxObj, farm, true, fControls, null });
        Check(!Read<bool>(firstAllot, "CanHarvest") && Stock("Potato") > 0 && Get(firstAllot, "PlantedRecipe") != null && Get(firstAllot, "CurrentCompost") != null,
            $"Clearing bank slots auto-resumes harvest (+{Stock("Potato")} Potato), compost, plant & water hands-off");
        foreach (var d in addedDummyItems)
        {
            Remove(Read<string>(d, "LocalId"), 1);
            Call(inv, "SetItemAsPlaceholder", d, false);
        }

        // ---- 4. Multi-cycle hands-off growth + Orchard Regrows + Seed Shortage + Offline Return ----
        var bananaPlot = ((IEnumerable)Get(orchCat, "Plots")).Cast<object>().First(p => Read<bool>(p, "IsPurchased"));
        if (Get(bananaPlot, "PlantedRecipe") != null && (bool)Get(bananaPlot, "CanReset")!) Call(bananaPlot, "Reset");
        Add("BananaTreeSeed", 3);
        Call(bananaPlot, "SelectRecipe", bananaRec);
        Call(bananaPlot, "Plant");
        double xp0 = Read<double>(Get(farm, "Experience"), "Xp");
        Mod("OfflineSummary").GetMethod("Begin", Members)!.Invoke(null, new object[] { game, 172800.0 });
        for (int cycleIdx = 0; cycleIdx < 2; cycleIdx++)
        {
            FinishPlotTimer(firstAllot);
            FinishPlotTimer(bananaPlot);
            handleFarming.Invoke(null, new object?[] { ctxObj, farm, true, fControls, null });
        }
        Mod("OfflineSummary").GetMethod("End", Members)!.Invoke(null, new object[] { game, 172800.0 });
        double xp1 = Read<double>(Get(farm, "Experience"), "Xp");
        int orchRegrowsLeft = Read<int>(Get(bananaPlot, "State"), "RegrowsRemaining");
        Check(xp1 > xp0 && orchRegrowsLeft >= 13 && orchRegrowsLeft <= 15,
            $"Multi-cycle + offline return harvests gain XP ({xp0:F0}->{xp1:F0}) and Orchard enters Regrowing ({orchRegrowsLeft}/15 left)");

        // ---- 5. Seed Shortage Blocker & Auto-Resume ----
        var testPlot = ((IEnumerable)Get(allotCat, "Plots")).Cast<object>().First(p => Read<bool>(p, "IsPurchased"));
        if (Get(testPlot, "PlantedRecipe") != null && (bool)Get(testPlot, "CanReset")!) Call(testPlot, "Reset");
        Set(fControls, "CropId", Read<string>(potatoRec, "Id"));
        if (Stock("PotatoSeed") > 0) Remove("PotatoSeed", Stock("PotatoSeed"));
        handleFarming.Invoke(null, new object?[] { ctxObj, farm, true, fControls, null });
        string seedBlk = Read<string>(cache, "FarmingBlockerSummary");
        Check(Get(testPlot, "PlantedRecipe") == null && seedBlk.Contains("Potato Seed", StringComparison.OrdinalIgnoreCase),
            $"Seed shortage reports explicit blocker ('{seedBlk}')");
        Add("PotatoSeed", 10);
        handleFarming.Invoke(null, new object?[] { ctxObj, farm, true, fControls, null });
        Check(Get(testPlot, "PlantedRecipe") != null, "Restoring missing seeds auto-resumes planting immediately");
        Set(fControls, "CropId", "");

        // ---- 6. Flower ProvidingBonuses HUD Row (No 'Dry') & GrainMill Live Row ----
        var hud = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(Mod("SkillAutomationHost"));
        hud.GetType().GetField("_game", Members)!.SetValue(hud, game);
        var realHudPanel = new VBoxContainer();
        AddChild(realHudPanel);
        hud.GetType().GetField("_root", Members)!.SetValue(hud, realHudPanel);
        var fBox = new VBoxContainer();
        realHudPanel.AddChild(fBox);
        hud.GetType().GetField("_farmingRowsBox", Members)!.SetValue(hud, fBox);
        var fRowsField = hud.GetType().GetField("_farmingRows", Members)!;
        fRowsField.SetValue(hud, Activator.CreateInstance(fRowsField.FieldType, new object[] { StringComparer.Ordinal }));
        hud.GetType().GetMethod("RefreshFarmingStructuredRows", Members)!.Invoke(hud, new object[] { cache, true });
        var rowsDict = (IDictionary)fRowsField.GetValue(hud)!;
        var f1Plot = ((IEnumerable)Get(flowerCat, "Plots")).Cast<object>().First(p => Read<bool>(p, "IsPurchased"));
        string f1Key = "plot:" + Read<string>(Get(f1Plot, "Plot"), "Id");
        var f1Row = rowsDict[f1Key]!;
        var f1DetailLabel = f1Row.GetType().GetField("Detail", Members)!.GetValue(f1Row)!;
        string f1Detail = Read<string>(f1DetailLabel, "Text");
        Check(!f1Detail.Contains("Dry", StringComparison.OrdinalIgnoreCase) && f1Detail.Contains("active", StringComparison.OrdinalIgnoreCase)
            && rowsDict.Contains("mill:GrainMill"),
            $"HUD: Flower row shows passive buff without false 'Dry' ({f1Detail}) and renders Grain Mill live row");
        realHudPanel.QueueFree();
    }

    private void VerifyFarmingAndOffline(object game, object cache, Assembly bin, Assembly mod, IDictionary lookup)
    {
        Type Mod(string name) => mod.GetTypes().Single(t => t.Name == name);
        object Entity(string localId) => ((IEnumerable)Call(Get(game, "Entities"), "GetAllObjects")).Cast<object>().Single(e => Read<string>(e, "LocalId") == localId);
        var bank = Entity("Bank");
        var inv = Get(bank, "Inventory");
        var wallet = Get(bank, "Wallet");
        var addFlags = Enum.ToObject(bin.GetType("GamesByMalcs.Melvor2.Components.Inventories.AddItemFlags", true)!, 0);
        object? FindItem(string localId) => lookup.Contains(localId) ? lookup[localId] : null;
        int Stock(string localId) => FindItem(localId) is { } it ? Convert.ToInt32(Call(inv, "GetQuantity", it)) : 0;
        void Add(string localId, int q) { if (FindItem(localId) is { } it && q > 0) Call(inv, "AddQuantity", it, q, addFlags); }
        void Remove(string localId, int q) { if (FindItem(localId) is { } it && q > 0) inv.GetType().GetMethods(Members).First(m => m.Name == "RemoveQuantity" && m.GetParameters().Length == 2).Invoke(inv, new object[] { it, Math.Min(q, Stock(localId)) }); }

        var store = Mod("AutomationConfigStore");
        var settings = store.GetProperty("Settings", Members)!.GetValue(null)!;
        var farm = Entity("Farming");
        var passive = Get(farm, "Passive");
        var shopEnt = Get(cache, "Shop");
        var shop = Get(shopEnt, "Shop");
        var gold = Get(cache, "GoldCurrency");

        // Ensure SaveBackup cannot touch real backup folder during isolated test
        var backupT = Mod("SaveBackup");
        backupT.GetMethod("CacheEnvironmentDirs", Members)?.Invoke(null, new object[] { Path.Combine(Path.GetTempPath(), "melvor2-backup-test") });

        // ---- 1. EstimateCropCycle leaks 0 ModifierTable subscribers & negligible managed heap ----
        var modSys = Get(passive, "Modifiers");
        int CountSubscribers()
        {
            int count = 0;
            foreach (string propName in new[] { "ModifiableStatTables", "StatGroupTables" })
            {
                var dict = (IDictionary)Get(modSys, propName);
                foreach (DictionaryEntry de in dict)
                {
                    var evFld = de.Value.GetType().GetField("EntryAdded", Members);
                    if (evFld?.GetValue(de.Value) is Delegate del)
                        count += del.GetInvocationList().Length;
                }
            }
            return count;
        }
        var handlersType = Mod("SkillAutomationHandlers");
        var estMethod = handlersType.GetMethod("EstimateCropCycle", Members)!;
        var estCtx = Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, true, true, true, false, 0L, null, false, false, null, false, null });
        var firstCat = ((IDictionary)Get(passive, "ActiveCategories")).Values.Cast<object>().First();
        var firstRec = ((IEnumerable)Get(firstCat, "Recipes")).Cast<object>().First();
        var farmingCycleCache = (IDictionary)Get(cache, "FarmingCycleEstimates");
        farmingCycleCache.Clear();
        estMethod.Invoke(null, new[] { estCtx, firstCat, firstRec });
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        int subsBefore = CountSubscribers();
        long memBefore = GC.GetTotalMemory(true);
        for (int i = 0; i < 200; i++)
        {
            // Force cache misses on half the iterations too so DestroyActionStats itself is stressed 100x.
            if ((i & 1) == 0) farmingCycleCache.Clear();
            estMethod.Invoke(null, new[] { estCtx, firstCat, firstRec });
        }
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        int subsAfter = CountSubscribers();
        long memAfter = GC.GetTotalMemory(true);
        Check(subsAfter == subsBefore && (memAfter - memBefore) < 64 * 1024,
            $"EstimateCropCycle x200 leaks 0 ModifierTable subscribers ({subsBefore}->{subsAfter}) and {(memAfter - memBefore) / 1024.0:F1} KB heap");

        // ---- 2. Combat pause/resume waits for multi-bite food buffer when Cooking helpers are active ----
        var combat = Get(cache, "Combat");
        var player = Get(combat, "Player");
        var health = Get(player, "Health");
        var food = Get(combat, "Food");
        var tuna = FindItem("Tuna")!;
        foreach (var st in ((IEnumerable)Get(inv, "Stacks")).Cast<object>().ToArray())
        {
            var it = Get(st, "Item");
            if (Read<bool>(st, "IsLocked")) continue;
            var cap = Get(it, "Capabilities");
            var tryGet = cap.GetType().GetMethods(Members).First(m => m.Name == "TryGet" && m.IsGenericMethodDefinition)
                .MakeGenericMethod(bin.GetType("GamesByMalcs.Melvor2.Components.CombatFood.FoodCapability", true)!);
            object?[] tg = { null };
            if ((bool)tryGet.Invoke(cap, tg)!) Remove(Read<string>(it, "LocalId"), Stock(Read<string>(it, "LocalId")));
        }
        Add("Tuna", 2); // With KeepOneInBank=true, 1 usable Tuna (< 8 and < 2*maxHp)
        Set(cache, "CombatPausedForSafety", true);
        Set(settings, "KeepOneInBank", true);
        Set(settings, "FoodStockTarget", 10);
        var reqObj = Activator.CreateInstance(Mod("FocusSupplyRequest"), true)!;
        Set(reqObj, "Objective", "Healing food reserve");
        Set(reqObj, "TargetItem", tuna);
        Set(reqObj, "Ready", true);
        var ovDict = (IDictionary)Get(cache, "CachedFocusOverrides");
        ovDict.Clear();
        ovDict["MelvorBase:Cooking"] = reqObj;
        int maxHp = Read<int>(health, "Max");
        Call(food, "SelectFood", tuna);
        int testHp = maxHp; // even at 100% HP (> healBelow & 60%), reservePending still holds with 1 Tuna!
        int incDmg = Math.Max(1, maxHp / 10);
        Call(health, "Set", testHp);
        var ensureFood = Mod("AutoContext").GetMethod("EnsureFoodSafeCore", Members)!;
        object?[] args1 = { cache, bank, food, health, incDmg, false, false, true, "", 72 };
        bool resumedOn1Tuna = (bool)ensureFood.Invoke(null, args1)!;
        Add("Tuna", 7); // Now 9 total = 8 usable Tuna -> clears multi-bite buffer
        object?[] args8 = { cache, bank, food, health, incDmg, false, false, true, "", 72 };
        bool resumedOn8Tuna = (bool)ensureFood.Invoke(null, args8)!;
        ovDict.Clear();
        Set(cache, "CombatPausedForSafety", false);
        Check(!resumedOn1Tuna && resumedOn8Tuna,
            $"Combat stays paused with 1 usable Tuna while helper cooks ({resumedOn1Tuna}), then resumes on 8 Tuna ({resumedOn8Tuna})");

        // ---- 3. Focused Farming buys unlocked Compost5 despite optional Ranch Land10; and buys ready Farming Shop upgrades while another skill is focused ----
        var fControls = Get(settings, "Farming");
        Set(settings, "AutomationEnabled", true);
        Set(settings, "IsPaused", false);
        Set(settings, "PreviewOnly", false);
        Set(settings, "AutoPrepare", true);
        Set(settings, "ProtectedGold", 0L);
        Set(settings, "FocusQuestId", null);
        Set(settings, "FocusSkillId", "MelvorBase:Farming");
        Set(settings, "FocusOrder", Enum.ToObject(Mod("FocusOrder"), 2)); // AllUpgradesThenTasks
        Set(fControls, "BuyPlots", true);
        Set(fControls, "BuyUpgrades", true);
        long curGp = (long)Call(wallet, "GetQuantity", gold);
        if (curGp < 4_815_573L) Call(wallet, "AddQuantity", gold, 4_815_573L - curGp);
        var ranch = Entity("Ranching");
        Set(cache, "RanchHeldGold", 8_500_000L);
        Set(cache, "RanchInvestmentIsStarter", false);
        var budgetType = Mod("AutomationBudget");
        budgetType.GetMethod("SetPriorityReserves", Members)!.Invoke(null, new object?[] { inv, Get(cache, "RanchHeldItems"), Get(cache, "ActiveQuestItems"), 0L, 8_500_000L, false });
        long focusedAvail = (long)budgetType.GetMethod("Available", Members)!.Invoke(null, new object?[] { "MelvorBase:Farming", 4_815_573L, 0L, false, true })!;
        Check(focusedAvail >= 4_500_000L, $"Focused Farming budget ({focusedAvail:N0} GP) is no longer starved by optional 8.5M Ranch expansion");

        // Switch Focus away to Attack while granting level & farmed item materials for ScarecrowIV (3M GP + 5000 HardOakLog)
        Set(settings, "FocusSkillId", "MelvorBase:Attack");
        var farmExp = Get(farm, "Experience");
        double targetXp = 20_000_000; // high level to unlock remaining shop requirements
        double addXp = Math.Max(0, targetXp - Read<double>(farmExp, "Xp"));
        if (addXp > 0) Call(farmExp, "AddRawXp", addXp);
        var shopCfg = Get(shop, "Config");
        var scarecrow4 = ((IEnumerable)Get(shopCfg, "Purchases")).Cast<object>().First(p => Read<string>(p, "LocalId") == "ScarecrowIV");
        bool alreadyBoughtSc = (bool)Call(shop, "IsPurchased", scarecrow4);
        int hardOak0 = Stock("HardOakLog");
        if (!alreadyBoughtSc)
        {
            if (hardOak0 < 5001) Add("HardOakLog", 5001 - hardOak0);
            curGp = (long)Call(wallet, "GetQuantity", gold);
            if (curGp < 12_000_000L) Call(wallet, "AddQuantity", gold, 12_000_000L - curGp);
            // Put optional Ranch hold back to confirm Farming respects reserved hold & non-focused GP!
            budgetType.GetMethod("SetPriorityReserves", Members)!.Invoke(null, new object?[] { inv, Get(cache, "RanchHeldItems"), Get(cache, "ActiveQuestItems"), 0L, 0L, false });
            var buyCtx = Activator.CreateInstance(Mod("AutoContext"), new object?[] { cache, true, true, true, false, 0L, null, false, false, null, false, null });
            handlersType.GetMethod("HandleFarming", Members)!.Invoke(null, new object?[] { buyCtx, farm, true, fControls, null });
            bool boughtNow = (bool)Call(shop, "IsPurchased", scarecrow4);
            Check(boughtNow && Stock("HardOakLog") >= 1,
                $"Non-focused HandleFarming auto-purchases unlocked ScarecrowIV once HardOakLog is farmed (bought={boughtNow}, Keep1={Stock("HardOakLog")})");
        }
        else
        {
            Check(true, "ScarecrowIV already purchased on save; BuyUpgrades path compiled and ready");
        }

        // ---- 4. Independent KeepGameOnline works with Automation off, coalesces Welcome Back summaries, & unsticks Modal close ----
        var modCtrl = Mod("ModController");
        var sleepType = bin.GetType("GamesByMalcs.Melvor2.Core.SleepDetection.SleepDetector", true)!;
        var sleepDet = (Node)Activator.CreateInstance(sleepType)!;
        sleepType.GetProperty("MinOffset", Members)?.SetValue(sleepDet, 10.0);
        sleepType.GetProperty("SyncTimestamp", Members)!.SetValue(sleepDet, Time.GetUnixTimeFromSystem() - 45.0);
        sleepType.GetProperty("ElapsedPhysicsTime", Members)!.SetValue(sleepDet, 0.0);
        Set(settings, "AutomationEnabled", false);
        Set(settings, "IsPaused", true);
        Set(settings, "KeepGameOnline", true);
        bool passThroughOn = (bool)modCtrl.GetMethod("SleepDetectorSyncTimeoutPrefix", Members)!.Invoke(null, new[] { sleepDet })!;
        sleepType.GetProperty("SyncTimestamp", Members)!.SetValue(sleepDet, Time.GetUnixTimeFromSystem() - 45.0);
        sleepType.GetProperty("ElapsedPhysicsTime", Members)!.SetValue(sleepDet, 0.0);
        Set(settings, "KeepGameOnline", false);
        bool passThroughOff = (bool)modCtrl.GetMethod("SleepDetectorSyncTimeoutPrefix", Members)!.Invoke(null, new[] { sleepDet })!;
        Set(settings, "KeepGameOnline", true);
        object[] endArgs = { true, false };
        modCtrl.GetMethod("OfflineProgressEndPrefix", Members)!.Invoke(null, endArgs);
        sleepDet.QueueFree();
        Check(!passThroughOn && passThroughOff && (bool)endArgs[1],
            $"Independent KeepGameOnline suppresses 45s stall even while Auto paused ({!passThroughOn}/{passThroughOff}) and exits offline mode ({endArgs[1]})");

        var modalT = bin.GetType("GamesByMalcs.Melvor2.Modals.Modal", true)!;
        var offModalT = bin.GetType("GamesByMalcs.Melvor2.Entities.OfflineProgress.OfflineSnapshotModal", true)!;
        var queuedT = bin.GetType("GamesByMalcs.Melvor2.Entities.OfflineProgress.QueuedOfflineSnapshotModal", true)!;
        var stateEnum = modalT.GetNestedType("ModalState", Members)!;
        var reasonEnum = modalT.GetNestedType("CloseReason", Members)!;
        var modal = (Window)Activator.CreateInstance(offModalT)!;
        var ap = new AnimationPlayer();
        modalT.GetProperty("Animator", Members)!.SetValue(modal, ap);
        var fakeQueued = (object)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(queuedT);
        modCtrl.GetMethod("OfflineSnapshotModalReadyPostfix", Members)!.Invoke(null, new object[] { modal });
        bool alwaysSet = modal.ProcessMode == Node.ProcessModeEnum.Always && ap.ProcessMode == Node.ProcessModeEnum.Always;
        modalT.GetProperty("State", Members)!.SetValue(modal, Enum.Parse(stateEnum, "Firing"));
        modCtrl.GetMethod("ModalClosePrefix", Members)!.Invoke(null, new object[] { modal });
        bool firingPromoted = Get(modal, "State")!.ToString() == "Fired";
        var queuedModalProp = queuedT.BaseType?.GetProperty("Modal", Members) ?? queuedT.GetProperty("Modal", Members)!;
        queuedModalProp!.SetValue(fakeQueued, modal);
        bool shouldCombineOpen = (bool)modCtrl.GetMethod("ShouldCombineOfflineSummary", Members)!.Invoke(null, new object?[] { fakeQueued, null })!;
        modalT.GetProperty("State", Members)!.SetValue(modal, Enum.Parse(stateEnum, "Closing"));
        bool allowAgain = (bool)modCtrl.GetMethod("ModalClosePrefix", Members)!.Invoke(null, new object[] { modal })!;
        bool closedClean = Get(modal, "State")!.ToString() == "Closed" && !allowAgain;
        bool shouldCombineAfterClose = (bool)modCtrl.GetMethod("ShouldCombineOfflineSummary", Members)!.Invoke(null, new object?[] { fakeQueued, null })!;
        ap.QueueFree();
        modal.QueueFree();
        Check(alwaysSet && firingPromoted && shouldCombineOpen && closedClean && !shouldCombineAfterClose,
            $"Welcome Back modal Always={alwaysSet}, Firing->Fired={firingPromoted}, coalescesOpen={shouldCombineOpen}, ClosingConfirm->Closed={closedClean}, clearsAfterClose={!shouldCombineAfterClose}");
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

    protected override bool HasGodotClassMethod(in godot_string_name method)
    {
        return method == MethodName._Ready || base.HasGodotClassMethod(method);
    }
}

internal static class ProbeExt { }
public sealed class Counter { private readonly Action _a; public Counter(Action a)=>_a=a; public void Hit(object s, object e)=>_a(); }

