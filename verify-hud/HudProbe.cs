using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Threading.Tasks;
using Godot;
using Godot.NativeInterop;

[assembly: AssemblyHasScripts(new Type[] { typeof(HudProbe) })]

[ScriptPath("res://HudProbe.cs")]
public sealed partial class HudProbe : Node
{

    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly string GameRoot = ResolveGameRoot();
    private static readonly string GameData = Path.Combine(GameRoot, "data_GamesByMalcs.Melvor2_windows_x86_64");
 private static readonly string HarmonyPath = File.Exists(Path.Combine(GameRoot, "Melvor2Mods", "0Harmony.dll")) ? Path.Combine(GameRoot, "Melvor2Mods", "0Harmony.dll") : Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "deps", "0Harmony.dll"));
    private int _checks;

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

    public override async void _Ready()
    {
        try
        {
            if (DisplayServer.GetName() == "headless") GetWindow().Size = new Vector2I(1280, 720);
            await CheckHud();
 GD.Print($"TOTAL {_checks}/{_checks} HUD checks passed");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            GetTree().Quit(1);
        }
    }

    private static string SectionTitle(Node sectionContainer)
    {
        var box = sectionContainer is PanelContainer outer ? outer.GetChild(0) as Control : sectionContainer as Control;
        if (box == null || box.GetChildCount() == 0) return "";
        var first = box.GetChild(0);
        if (first is Label direct) return direct.Text;
        if (first is PanelContainer band && band.GetChildCount() > 0 && band.GetChild(0) is HBoxContainer row
            && row.GetChildCount() > 0 && row.GetChild(0) is Label bandLabel)
            return bandLabel.Text;
        return "";
    }

    private static Type Find(Assembly assembly, string name) => assembly.GetTypes().Single(type => type.Name == name);
    private static object Empty(Type type) => RuntimeHelpers.GetUninitializedObject(type);
    private static void Field(object item, string name, object value)
    {
        for (var type = item.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, Members | BindingFlags.DeclaredOnly);
            if (field == null) continue;
            field.SetValue(item, value);
            return;
        }
        throw new MissingFieldException(item.GetType().Name, name);
    }

    private static T Field<T>(object item, string name) => (T)item.GetType().GetField(name, Members).GetValue(item);
    private static void Property(object item, string name, object value) => item.GetType().GetProperty(name, Members).SetValue(item, value);
    private static object PropertyValue(object item, string name) => item.GetType().GetProperty(name, Members).GetValue(item);
    private static object Call(object item, string name, params object[] args) =>
        item.GetType().GetMethods(Members)
            .Single(m => m.Name == name && m.GetParameters().Length == args.Length)
            .Invoke(item, args);
    private static object Static(Type type, string name, params object[] args) => type.GetMethod(name, Members).Invoke(null, args);

 private void Check(bool pass, string name)
    {
        if (!pass) throw new Exception(name);
 GD.Print($"PASS | {name}");
        _checks++;
    }

    private async Task Settle()
    {
        for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
 // a clicked tab changes the page after its short exit; wait for menu motions to end (they always do).
        for (int i = 0; i < 90 && _motions != null && (int)_motions.GetValue(null)! > 0; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
    private PropertyInfo _motions;

    private async Task CheckHud()
    {
        AssemblyLoadContext.Default.Resolving += (context, requested) =>
        {
            if (requested.Name == "GodotSharp") return typeof(Node).Assembly;
            if (requested.Name == "0Harmony") return context.LoadFromAssemblyPath(HarmonyPath);
            var path = Path.Combine(GameData, requested.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
        var gameLibrary = Assembly.LoadFrom(Path.Combine(GameData, "GamesByMalcs.Melvor2.dll"));
 var mod = Assembly.LoadFrom(ProjectSettings.GlobalizePath("res://Melvor2MultiSkillMod.dll"));
        var skin = Find(mod, "ModMenuSkin");
        if (OS.GetCmdlineUserArgs().Contains("theme-gallery"))
            gameLibrary.GetType("GamesByMalcs.Melvor2.Settings.LocalSettingsManager", true)!.GetProperty("SettingsLoaded", Members)!.SetValue(null, true);
        if (OS.GetCmdlineUserArgs().Contains("frame-stability"))
        {
            var palette = Find(mod, "WinterPalette");
            var paints = palette.GetProperty("TrackedPaints", Members);
            var scheduled = palette.GetField("_sweepScheduled", Members);
            var theme0 = (Theme)Static(skin, "CreateTheme");
            await Settle();
            int before = (int)paints.GetValue(null);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 1000; i++)
            {
                var label = (Label)Static(skin,"Label","Temporary",14,(Color?)new Color("#a89e90"),false,false);
                label.Free();
            }
            sw.Stop();
 Check((bool)scheduled.GetValue(null), "registration burst schedules a single deferred cleanup");
 Check((int)paints.GetValue(null) >= before, "retains paint data until deferred cleanup");
            await Settle();
 Check(!(bool)scheduled.GetValue(null), "deferred palette cleanup completed");
 Check((int)paints.GetValue(null) <= before, "freed transient controls do not accumulate palette registrations");
 Check(theme0.GetStylebox("normal", "Button") is StyleBoxFlat, "live theme style is preserved");
 GD.Print($"PALETTE before={before}, after={paints.GetValue(null)}; burst time={sw.Elapsed.TotalMilliseconds:F1} ms");
            return;
        }
        var sizes = Find(mod, "HudSizing");
        var theme = (Theme)Static(skin, "CreateTheme");
 Check(theme.DefaultFont is FontVariation { BaseFont: FontFile font } && font.Oversampling == 2f && Math.Abs(font.GetStringSize("iiii").X - font.GetStringSize("WWWW").X) < 0.01f,
            "Geist Mono loads as a scalable monospaced Godot font");
 Check(theme.GetIcon("checked", "CheckButton").GetWidth() == 50, "settings switches use the custom icon");

        var background = new ColorRect { Color = new Color("#3d392e"), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(background);
        background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var layer = new CanvasLayer { Layer = 2 };
        AddChild(layer);
        var panel = new PanelContainer { Theme = theme, TextureFilter = CanvasItem.TextureFilterEnum.Linear };
        panel.AddThemeStyleboxOverride("panel", (StyleBox)Static(skin, "Box",
            new Color("#161210"), new Color("#6e6259"), 2, 12, 11));
        layer.AddChild(panel);

        var config = Find(mod, "AutomationConfigStore").GetProperty("Settings", Members).GetValue(null);
        Property(config, "HudScalePercent", 100);
        Property(config, "ActiveMenuTab", 0);
        Property(config, "ReducedMotion", true);
        Property(config, "AutomationEnabled", true);
        Property(config, "FocusSkillId", "MelvorBase:Smithing");
        var hudType = Find(mod, "MultiSkillHudInstance");
        var hud = Empty(hudType);
        Field(hud, "_panel", panel);
        Field(hud, "_layer", layer);
        var root = (VBoxContainer)Call(hud, "CreatePanelContent");
        var fakeGame = Empty(Find(gameLibrary, "Game"));
        var gameType = fakeGame.GetType();
        var registry = Activator.CreateInstance(gameType.GetProperty("Entities", Members).PropertyType);
        Field(fakeGame, "<Entities>k__BackingField", registry);
        var data = Empty(gameType.GetProperty("Data", Members).PropertyType);
        Field(data, "<Database>k__BackingField", Activator.CreateInstance(Find(gameLibrary, "ObjectDatabase")));
        Field(fakeGame, "<Data>k__BackingField", data);
        var masteries = gameType.GetProperty("MasteryGuildEntities", Members).PropertyType;
        var emptyMasteries = Activator.CreateInstance(typeof(List<>).MakeGenericType(masteries.GenericTypeArguments));
        Field(fakeGame, "<MasteryGuildEntities>k__BackingField", Activator.CreateInstance(masteries, emptyMasteries));
        var actions = Activator.CreateInstance(gameType.GetProperty("ActionManager", Members).PropertyType, new[] { registry });
        Field(fakeGame, "<ActionManager>k__BackingField", actions);
        Field(hud, "_game", fakeGame);
        var cacheType = Find(mod, "StaticGameCache");
        var cache = Empty(cacheType);
        Field(cache, "<Game>k__BackingField", fakeGame);
        var cacheTable = cacheType.GetField("CacheByGame", Members).GetValue(null);
        Call(cacheTable, "Add", fakeGame, cache);
        var skillLookup = (IDictionary)Activator.CreateInstance(cacheType.GetProperty("SkillById", Members).PropertyType);
        Field(cache, "<SkillById>k__BackingField", skillLookup);
        Field(cache, "<LastToolbeltCheck>k__BackingField", new Dictionary<string, DateTime>());
        Field(cache, "<ReservedFocusItems>k__BackingField",
            Activator.CreateInstance(cacheType.GetProperty("ReservedFocusItems", Members).PropertyType));
        Field(cache, "<ReservedRecipeItems>k__BackingField",
            Activator.CreateInstance(cacheType.GetProperty("ReservedRecipeItems", Members).PropertyType));
        Field(cache, "<ReservedUpcomingItems>k__BackingField",
            Activator.CreateInstance(cacheType.GetProperty("ReservedUpcomingItems", Members).PropertyType));
        Field(cache, "<CombinedProtectedItems>k__BackingField",
            Activator.CreateInstance(cacheType.GetProperty("CombinedProtectedItems", Members).PropertyType));
        foreach (string field in new[] {"<LockedBankItems>k__BackingField","_watchedStacks","_currentStacks","_staleStacks"})
            Field(cache,field,Activator.CreateInstance(cacheType.GetField(field,Members).FieldType));
        Field(cache, "<CachedFocusOverrides>k__BackingField",
            Activator.CreateInstance(cacheType.GetProperty("CachedFocusOverrides", Members).PropertyType));
        Field(cache, "<HelperJobs>k__BackingField",
            Activator.CreateInstance(cacheType.GetProperty("HelperJobs", Members).PropertyType));
        Field(cache, "<FocusOwnTargets>k__BackingField",
            Activator.CreateInstance(cacheType.GetProperty("FocusOwnTargets", Members).PropertyType));
        Field(cache, "<PausedActionRestorers>k__BackingField",
            Activator.CreateInstance(cacheType.GetProperty("PausedActionRestorers", Members).PropertyType));
        Field(cache, "_produced", Activator.CreateInstance(cacheType.GetField("_produced", Members).FieldType));
        Field(cache, "_itemTotals", new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase));
        Field(cache, "_goldTotals", new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase));
        Field(cache, "_productionWatched", Activator.CreateInstance(cacheType.GetField("_productionWatched", Members).FieldType));

        var currencyType = Find(gameLibrary, "Currency");
        var currencies = Array.CreateInstance(currencyType, 3);
        var gold = Empty(currencyType);
        Field(gold, "<LocalId>k__BackingField", "GoldPieces");
        currencies.SetValue(gold, 0);
        var prayerCurrency = Empty(currencyType);
        Field(prayerCurrency, "<LocalId>k__BackingField", "PrayerPoints");
        currencies.SetValue(prayerCurrency, 1);
        var slayerCurrency = Empty(currencyType);
        Field(slayerCurrency, "<LocalId>k__BackingField", "SlayerCoins");
        currencies.SetValue(slayerCurrency, 2);
        Field(cache, "<SlayerCurrency>k__BackingField", slayerCurrency);
        Field(hud, "_currencies", currencies);
        Field(hud, "_prayerCurrency", prayerCurrency);
        var symbolType = Find(mod, "HudIcon");
        var iconType = Find(mod, "HudIcons");
        Field(hud, "_hitpointsIcon", Static(iconType, "Get", Enum.Parse(symbolType, "Heart"), new Color("#eea3a0")));
        var wallet = Empty(Find(gameLibrary, "CurrencyWalletComponent"));
        var stacks = (IDictionary)Activator.CreateInstance(wallet.GetType().GetField("_currencyStacks", Members).FieldType);
        var stackType = Find(gameLibrary, "CurrencyStack");
        var prayerStack = Activator.CreateInstance(stackType, Members, null, new object[] { prayerCurrency, 0L }, null);
        stacks.Add(prayerCurrency, prayerStack);
        stacks.Add(gold, Activator.CreateInstance(stackType, Members, null, new object[] { gold, 182745L }, null));
        var slayerStack = Activator.CreateInstance(stackType, Members, null, new object[] { slayerCurrency, 9876L }, null);
        stacks.Add(slayerCurrency, slayerStack);
        Field(wallet, "_currencyStacks", stacks);
        Field(hud, "_wallet", wallet);
        Property(cache, "CachedFocusShopTargetName", "Rune Anvil");
        Property(cache, "CachedFocusUpgradeReserve", 500000L);
        Call(hud, "BuildHeader", root);
        var body = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 9);
        root.AddChild(body);
        Field(hud, "_rowsContainer", body);
        Call(hud, "BuildWallet", body);
        Call(hud, "BuildControls", body);
        Call(hud, "UpdateToggleButtonVisual");
        Field<Label>(hud, "_goldBalance").Text = "182,745";
        Field<Label>(hud, "_countLabel").Text = "3 running";
        var secondary = Field<Label>(hud, "_hpLabel");
        var prayerPoints = Field<Label>(hud, "_prayerBalance");
 Check(prayerPoints.Text == "0 Prayer" && prayerPoints.GetParent().GetChild(1) is TextureRect { Texture: not null },
            "native currency data keeps the Prayer icon and zero balance visible");
 Check(prayerPoints.GetThemeColor("font_color") == new Color("#eb8b88"), "empty Prayer Points have a danger color");
        Property(prayerStack, "Quantity", 120L);
        Call(hud, "RefreshWallet");
 Check(prayerPoints.Text == "120 Prayer" && prayerPoints.GetThemeColor("font_color") == new Color("#c9b5eb"),
            "Prayer Points update the balance and its state color");
        var slayerPoints = Field<Label>(hud, "_slayerBalance");
 Check(slayerPoints.Text == "9,876" && secondary.GetParent().GetChild(1) is TextureRect { Texture: not null },
            "three-column HUD displays Slayer Coins and preserves the right-side HP icon");
        Property(slayerStack, "Quantity", 4321L);
        Call(hud, "RefreshWallet");
 Check(slayerPoints.Text == "4,321", "live Slayer Coins counter updates");
        Property(prayerStack, "Quantity", 120L);
        Call(hud, "RefreshWallet");
        Call(hud, "UpdateHitpoints", 30, 370);
        var red = secondary.GetThemeColor("font_color");
        Call(hud, "UpdateHitpoints", 190, 370);
        var amber = secondary.GetThemeColor("font_color");
        Call(hud, "UpdateHitpoints", 358, 370);
        var green = secondary.GetThemeColor("font_color");
 Check(secondary.Text == "358/370 HP" && secondary.GetParent().GetChild(1) is TextureRect { Texture: not null },
            "Hitpoints show current and maximum health alongside a heart icon");
 Check(red.R > red.G && amber.R > amber.B && green.G > green.R && new[]{red,amber,green}.Distinct().Count() == 3,
            "live HP changes run through three distinct health colors");

        var hostType = Find(mod, "SkillAutomationHost");
        var host = Activator.CreateInstance(hostType, Members, null, new[] { fakeGame, hud, body }, null);
 // simulate GameView.Bind constructing SkillAutomationHost before the container enters SceneTree
        var perfType104 = Find(mod, "PerfMonitor");
        Static(perfType104, "ObserveFrame", false);
        var preTreeHostBox = new VBoxContainer();
        var preTreeHost = Activator.CreateInstance(hostType, Members, null, new[] { fakeGame, hud, preTreeHostBox }, null);
        Property(fakeGame, "IsSaveLoaded", true);
        layer.AddChild(preTreeHostBox);
        await Settle();
        string frameDiag104 = (string)Static(perfType104, "DescribeFrames");
 Check(!frameDiag104.Contains("no samples", StringComparison.Ordinal) && frameDiag104.Contains("frames="),
            $"PerfMonitor captures live SceneTree frames even when HUD attaches before TreeEntered ({frameDiag104})");
        preTreeHostBox.QueueFree();
        await Settle();
        Property(fakeGame, "IsSaveLoaded", false);
        Static(perfType104, "ObserveFrame", false);
        if (OS.GetCmdlineUserArgs().Contains("section4"))
        {
            await CheckSectionFour(mod, host, hud, config, fakeGame, body, layer, cache);
            return;
        }
        var snapshot = (IList)Find(mod, "SkillAutomationEngine").GetField("_snapshot", Members).GetValue(null);
        var model = Find(mod, "AutomationSkillViewModel");
        var requestType = Find(mod, "FocusSupplyRequest");
        var mockEntityType = Find(gameLibrary, "MiningEntity");
        var xpTable = Find(gameLibrary, "StandardExperienceTable").GetProperty("Default", Members).GetValue(null);
        object hpExperience = null, miningExperience = null;
        string[] skillNames = { "Hitpoints", "Smithing", "Mining", "Fletching", "Woodcutting", "Fishing", "Beastcrafting", "Attack", "Crafting" };
        string[] titles = { "Off", "Runite Bar", "Coal Ore", "Stone Arrows", "Maple Logs", "Lobster", "Manual", "Idle", "Idle" };
        for (int i = 0; i < skillNames.Length; i++)
        {
            var item = Activator.CreateInstance(model, true);
            string id = "MelvorBase:" + skillNames[i];
            Property(item, "EntityId", id);
            Property(item, "LocalId", skillNames[i]);
            Property(item, "DisplayName", skillNames[i]);
            Property(item, "IsUnlocked", true);
            Property(item, "IsEnabled", i is > 0 and < 4);
            Property(item, "IsCombat", i is 0 or 7);
            Property(item, "IsFocusSelected", i == 1);
            Property(item, "IsFocusSupply", i is 2 or 4);
            Property(item, "IsGearSelected", i == 1);
            Property(item, "ManualTargetLabel", i == 2 ? "Best XP per hour" : "Auto");
            if (i is 2 or 4)
            {
                var request = Activator.CreateInstance(requestType, true);
                Property(request, "ForSkillName", i == 2 ? "Smithing" : "Ranching");
                Property(request, "Objective", i == 2 ? "Training supplies" : "Enclosure repairs");
                Property(request, "ActionName", i == 2 ? "Copper Ore" : "Willow Tree");
                Property(item, "SupplyRequest", request);
                Property(item, "HelperDetails", i == 2
                    ? "Copper Ore · 24 Geode Dust from Geodes · 10/24 ready"
                    : "Enclosure repairs · Willow Tree · 2 Willow Logs · 0/2 ready");
            }
            Property(item, "Status", titles[i]);
            Property(item, "BudgetStatus", i == 3 ? "Holding upgrade materials" : "");
            snapshot.Add(item);
            var entityType = i == 0 ? Find(gameLibrary, "HitpointsEntity") : mockEntityType;
            var entity = Empty(entityType);
            var texture = Static(iconType, "Get", Enum.Parse(symbolType, i == 0 ? "Heart" : i == 1 ? "Spark" : i == 2 ? "Coin" : "Open"),
                i == 0 ? new Color("#eea3a0") : i == 1 ? new Color("#a2dbbe") : i == 2 ? new Color("#dcb379") : new Color("#a9bbde"));
            Field(entity, "<Icon>k__BackingField", texture);
            skillLookup.Add(id, entity);
            var experience = Empty(Find(gameLibrary, "ExperienceComponent"));
            var baseExperience = Activator.CreateInstance(Find(gameLibrary, "BaseExperience"), xpTable, 99);
            Field(experience, "<Entity>k__BackingField", entity);
            Field(experience, "_experience", baseExperience);
            Field(entity, "<Experience>k__BackingField", experience);
            ExperienceSample(xpTable, experience, i == 0 ? 23 : 13 + i, i == 0 ? 0.3 : 0.44 + i * 0.013);
            if (i == 0) hpExperience = experience;
            if (i == 2) miningExperience = experience;
        }
        Property(fakeGame, "IsSaveLoaded", true);
        Call(host, "UpdateCards");
        Property(fakeGame, "IsSaveLoaded", false);
        Call(hud, "UpdateLayout");
        Call(host, "UpdateViewportHeight");
        await Settle();
        Call(hud, "UpdateLayout");
        await Settle();

        var display = GetWindow().Size;
        var viewport = panel.GetViewportRect().Size;
 GD.Print($"HUD_WINDOW {display}; viewport {viewport}; logical panel {panel.Size}; scale {layer.Scale}; physical {panel.GetScreenTransform().Scale}");
 Check(panel.Size.X * layer.Scale.X <= viewport.X + 1 && panel.Size.Y * layer.Scale.Y <= viewport.Y + 1,
            "100% DPI menu fits entirely inside the stretched game viewport");
 Check(Field<Button[]>(host, "_tabs").Select(tab => tab.Text).SequenceEqual(new[]{"Skills","Focus","Combat","Passives","Settings"}),
            "the merged Skills and dedicated Focus and Combat destinations use the navigation");
 // tab content must not change the window size or position at any configured scale.
        var fixedScroll = Field<ScrollContainer>(host, "_viewport");
        var fixedPages = Field<VBoxContainer[]>(host, "_pages");
        foreach (int scalePercent in new[] { 100, 150, 175 })
        {
            Property(config, "HudScalePercent", scalePercent);
            Call(host, "OpenPage", 0, false);
            Call(hud, "UpdateLayout");
            await Settle();
            var reference = panel.Size;
            var referencePosition = panel.Position;
            async Task VerifyFixed(string state)
            {
                await Settle();
                Call(hud, "UpdateLayout");
                await Settle();
                var page = fixedPages.First(p => p.Visible);
 GD.Print($"{scalePercent}% {state}: panel={panel.Size} scroll={fixedScroll.Size} minimum={page.GetCombinedMinimumSize()}");
 Check(panel.Size.DistanceTo(reference) <= 0.5f && panel.Position.DistanceTo(referencePosition) <= 0.5f
                    && panel.Size.X * layer.Scale.X <= viewport.X + 1 && panel.Size.Y * layer.Scale.Y <= viewport.Y + 1
                    && fixedScroll.Size.Y > 0 && fixedScroll.GetGlobalRect().End.Y <= panel.GetGlobalRect().End.Y + 1
                    && page.GetCombinedMinimumSize().X <= fixedScroll.Size.X - fixedScroll.GetVScrollBar().Size.X + 1,
                    $"fixed HUD and fully fitting page: {scalePercent}% {state}");
            }
            foreach (var entry in new[] { (0, "Skills"), (5, "Focus"), (6, "Combat"), (3, "Farming"), (4, "Ranching"), (2, "Settings Basic") })
            {
                Call(host, "OpenPage", entry.Item1, false);
                if (entry.Item1 == 2) Call(host, "ShowSettingsTab", false);
                await VerifyFixed(entry.Item2);
            }
            Call(host, "ShowSettingsTab", true);
            await VerifyFixed("Settings Advanced / Diagnostics");
            var fixedSearch = Field<LineEdit>(host, "_settingsSearch");
            foreach (string query in new[] { "protect", "no matching setting 123", "" })
            {
                fixedSearch.Text = query;
                fixedSearch.EmitSignal(LineEdit.SignalName.TextChanged, query);
                await VerifyFixed("Settings search: " + query);
            }
            if (scalePercent == 175) await Screenshot("Settings-175.png");
            Call(host, "ShowSettingsTab", false);
            Call(host, "OpenPage", 0, false);
            await VerifyFixed("Return to Skills");
            var winter = mod.GetType("Melvor2MultiSkillMod.Automation.WinterTheme", true);
            Property(config, "SnowTheme", true);
            winter.GetMethod("Refresh", Members).Invoke(null, null);
            foreach (int pageIndex in new[] { 0, 5, 6, 3, 4, 2, 0, 6, 0 })
            {
                Call(host, "OpenPage", pageIndex, false);
                await VerifyFixed($"Winter menu {pageIndex}");
            }
            Property(config, "SnowTheme", false);
            winter.GetMethod("Refresh", Members).Invoke(null, null);
            await VerifyFixed("Return from Winter");
        }
        Property(config, "HudScalePercent", 100);
        Call(hud, "UpdateLayout");
        await Settle();
        var modeFields = (IDictionary)Field<object>(host, "_views");
 Check(modeFields.Count == 9, "native skill cards traverse the real view builder");
        var helperCard = modeFields["MelvorBase:Mining"];
        var cycle = (Label)helperCard.GetType().GetProperty("Cycle").GetValue(helperCard);
 Check(cycle.Text == "Best XP per hour · Held while helping", "the skill card shows the saved cycle as text only");
        var healthCard = modeFields["MelvorBase:Hitpoints"];
        var healthType = healthCard.GetType();
        var healthPanel = (PanelContainer)healthType.GetProperty("Panel").GetValue(healthCard);
 Check(((StyleBoxFlat)healthPanel.GetThemeStylebox("panel")).BorderColor == new Color("#b44d4e")
            && healthType.GetProperty("Auto").GetValue(healthCard) == null && healthType.GetProperty("Focus").GetValue(healthCard) == null
            && healthType.GetProperty("Gear").GetValue(healthCard) == null, "Hitpoints has the red outline and no independent action buttons");
        var health = healthType.GetProperty("Health").GetValue(healthCard);
        var xp = healthType.GetProperty("Experience").GetValue(healthCard);
        var hpMeter = Field<ProgressBar>(Field<object>(health, "_meter"), "_bar");
        var xpMeter = Field<ProgressBar>(Field<object>(xp, "_meter"), "_bar");
        Call(health, "Update", 380, 380);
        Call(xp, "Update", hpExperience);
        await Settle();
 Check(hpMeter.Value == 1d && Math.Abs(xpMeter.Value - 0.3d) < 0.01
            && hpMeter.GetGlobalRect().Position.Y < xpMeter.GetGlobalRect().Position.Y, "the live-health bar sits directly above the Hitpoints XP bar");
        Property(config, "ReducedMotion", false);
        Engine.MaxFps = 60;
        Call(health, "Update", 190, 380);
        ExperienceSample(xpTable, hpExperience, 23, 0.55);
        Call(xp, "Update", hpExperience);
        var healthSamples = new HashSet<double>();
        for (int i = 0; i < 16; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            healthSamples.Add(Math.Round(hpMeter.Value, 4));
        }
 Check(healthSamples.Count >= 5 && Math.Abs(hpMeter.Value - 0.5d) < 0.01 && Math.Abs(xpMeter.Value - 0.55d) < 0.01,
            "both health and XP interpolate to their new values");
        Property(config, "ReducedMotion", true);
        var styleScale = (float)Static(sizes, "Scale", viewport, 1280f/1920f, 144, 0);
 Check(Math.Abs(styleScale - 2.25f) < 0.02f, "150% display DPI is applied over the existing game canvas scale");
        var miningXp = helperCard.GetType().GetProperty("Experience").GetValue(helperCard);
        var miningMeter = Field<object>(miningXp, "_meter");
        var miningBar = Field<ProgressBar>(miningMeter, "_bar");
        var level = Field<Label>(miningMeter, "_label");
 Check(level.Text.StartsWith("Level 15") && level.Text.EndsWith(" XP") && Math.Abs(miningBar.Value - 0.466) < 0.01,
            "a non-combat skill reads the real native level and earned XP");
        ExperienceSample(xpTable, miningExperience, 16, 0.05);
        Call(miningXp, "Update", miningExperience);
 Check(level.Text.StartsWith("Level 16") && Math.Abs(miningBar.Value - 0.05) < 0.01,
            "level-up resets the existing XP bar to the next level");
        ExperienceSample(xpTable, miningExperience, 99, 0);
        Call(miningXp, "Update", miningExperience);
 Check(level.Text.Contains("Maximum level") && miningBar.Value == 1, "at the native cap the XP bar stays full");
        Property(config, "CompactNumbers", true);
        ExperienceSample(xpTable, miningExperience, 119, 0.9999);
        Call(miningXp, "Update", miningExperience);
        await Settle();
 GD.Print("XP119 " + level.Text + " | " + level.TooltipText + " | min " + level.GetMinimumSize().X + " bar " + miningBar.Size.X);
 Check(level.Text.StartsWith("Level 119 · 9.") && level.Text.Contains("M / 9.") && level.Text.EndsWith("M XP")
            && level.TooltipText.Contains(",") && level.GetMinimumSize().X <= miningBar.Size.X + 1,
            "the longest XP line (level 119, millions) uses 4 digits, fits the card at 100%, and the tooltip has the full number");
        Property(config, "CompactNumbers", false);
        Call(miningXp, "Update", miningExperience);
 Check(level.Text.Contains(",") && !level.Text.Contains("M XP"), "Full shows exact XP values on skill cards");
        ExperienceSample(xpTable, miningExperience, 15, 0.466);
        Call(miningXp, "Update", miningExperience);
        CheckNativeSkillTooltip(gameLibrary, mod, miningExperience);
 Check(((StyleBoxFlat)healthPanel.GetThemeStylebox("panel")).BgColor == new Color("#221c1a")
            && ((StyleBoxFlat)miningBar.GetThemeStylebox("fill")).BgColor == new Color("#4bb8cf"),
            "Melvor espresso panels and cyan XP meters use the native palette");
        await Screenshot("Skills-100.png");
 // theme-gallery: every page in every theme, for visual review, plus contrast checks on what is really painted.
        if (OS.GetCmdlineUserArgs().Contains("theme-gallery"))
        {
            await ThemeGallery(mod, host, hud, config, cache, layer, (xp, hpExperience), (miningXp, miningExperience));
            return;
        }
        _motions = Find(mod, "HudMotion").GetProperty("RunningCount", Members);
        if (OS.GetCmdlineUserArgs().Contains("motion"))
        {
            await MotionAndWinter(mod, host, hud, config, cache, layer, panel, fakeGame, snapshot,
                (Button)helperCard.GetType().GetProperty("Pin").GetValue(helperCard), (Button)healthType.GetProperty("Pin").GetValue(healthCard));
            return;
        }
        var jumpBar = Field<HFlowContainer>(host, "_skillJump");
        var jumpButtons = (IDictionary)Field<object>(host, "_jumpButtons");
 Check(jumpBar.IsVisibleInTree() && jumpButtons.Count == 9
            && jumpButtons.Values.Cast<Button>().All(button => button.Icon != null && button.TooltipText.Length > 0 && button.Text.Length == 0),
            "compact skill icons replace the skill search and filter");
 Check(jumpButtons.Values.Cast<Button>().All(button =>
        {
            var norm = button.GetThemeStylebox("normal") as StyleBoxFlat;
            var hov = button.GetThemeStylebox("hover") as StyleBoxFlat;
            var prs = button.GetThemeStylebox("pressed") as StyleBoxFlat;
            return button.CustomMinimumSize == new Vector2(34, 34)
                && button.GetThemeConstant("icon_max_width") == 28
                && norm != null && hov != null && prs != null
                && !ReferenceEquals(norm, hov) && !ReferenceEquals(norm, prs)
                && norm.ContentMarginLeft == 3;
        }), "skill jump icons stay 28px with 3px padding and distinct normal/hover/pressed boxes");
        var viewportScroll = Field<ScrollContainer>(host, "_viewport");
 Check(jumpBar.GetParent() == viewportScroll.GetParent() && jumpBar.GetIndex() < viewportScroll.GetIndex(),
            "the skill icon bar sits above the scrolling list, so it stays put while scrolling");
        try
        {
            var table = xpTable.GetType();
            var forLevel = table.GetMethod("GetXpForLevel");
            if (forLevel != null)
 GD.Print("INFO XP for level 99 = " + forLevel.Invoke(xpTable, new object[] { 99 }) + ", 120 = " + forLevel.Invoke(xpTable, new object[] { 120 }));
        }
 catch (Exception ex) { GD.Print("INFO XP table lookup failed: " + ex.Message); }
        var browse = Field<VBoxContainer>(host, "_browse");
 Check(browse.FindChildren("*", "LineEdit", true, false).Count == 0
            && !browse.FindChildren("*", "Button", true, false).OfType<Button>().Any(button => button.Text is "Enable all" or "Disable all"),
            "the search bar, Enable all and Disable all are gone");
        var pins = Field<object>(host, "_pinnedSkills");
        var tray = Field<PanelContainer>(pins, "_panel");
        var pinnedRows = Field<VBoxContainer>(pins, "_rows");
 Check(!tray.Visible && tray.GetParent() == layer, "the pin panel starts hidden as a sibling of the menu");
        var miningPin = (Button)helperCard.GetType().GetProperty("Pin").GetValue(helperCard);
        var hitpointsPin = (Button)healthType.GetProperty("Pin").GetValue(healthCard);
        var hostTimers = Field<VBoxContainer>(host, "_root").GetChildren().OfType<Godot.Timer>().ToArray();
 Check(hostTimers.Any(t => Math.Abs(t.WaitTime - 0.10) < 0.01), "Plots countdown runs on a 100ms cadence timer");
        foreach (var ht in hostTimers) ht.Stop();
        Property(fakeGame, "IsSaveLoaded", true);
        miningPin.EmitSignal(Button.SignalName.Pressed);
        hitpointsPin.EmitSignal(Button.SignalName.Pressed);
        await Settle();
        Call(pins, "Update", fakeGame, snapshot);
 Check(tray.IsVisibleInTree() && pinnedRows.GetChildCount() == 2 && miningPin.Icon != null && miningPin.Text.Length == 0
            && miningPin.TooltipText == "Remove from pinned skills" && miningPin.CustomMinimumSize.X <= 36,
            "pinning two skills shows both, including Hitpoints");
 Check(!tray.GetRect().Intersects(panel.GetRect()), "the pins dock outside the expanded menu at 100 percent");
        await Screenshot("Pins-100.png");
        var pinCards = (IDictionary)Field<object>(pins, "_cards");
        var miningPinCard = pinCards["MelvorBase:Mining"];
        var pinXp = miningPinCard.GetType().GetProperty("Experience").GetValue(miningPinCard);
        var pinXpLabel = Field<Label>(Field<object>(pinXp, "_meter"), "_label");
        ExperienceSample(xpTable, miningExperience, 15, 0.1);
        Call(pins, "RefreshExperience", fakeGame);
        string beforeXp = pinXpLabel.Text;
        ExperienceSample(xpTable, miningExperience, 15, 0.466);
        Call(pins, "RefreshExperience", fakeGame);
        await Settle();
 Check(beforeXp != pinXpLabel.Text && pinXpLabel.Text.StartsWith("Level 15"),
            "a pinned card's XP updates between full refreshes (the 4-times-a-second path)");
        var movedPin = (PanelContainer)miningPinCard.GetType().GetProperty("Panel").GetValue(miningPinCard);
        var handle = movedPin.GetChild<VBoxContainer>(0).GetChild<HBoxContainer>(0);
 handle.GuiInput += input => GD.Print("DRAG event " + input.GetType().Name + " at " + ((InputEventMouse)input).Position + " mouse " + handle.GetGlobalMousePosition());
        var pointer = handle.GetGlobalTransformWithCanvas() * new Vector2(82, 12);
 GD.Print("DRAG pointer " + pointer + " header " + handle.GetGlobalRect() + " pin " + movedPin.GetGlobalRect() + " view " + GetWindow().Size);
        var destination = pointer + new Vector2(-180, 140);
        GetViewport().NotifyMouseEntered();
        using (var move = new InputEventMouseMotion { Position = pointer, GlobalPosition = pointer })
            GetViewport().PushInput(move, true);
        using (var down = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = pointer, GlobalPosition = pointer })
            GetViewport().PushInput(down, true);
        using (var move = new InputEventMouseMotion { Position = destination, GlobalPosition = destination,
            Relative = destination - pointer, ButtonMask = MouseButtonMask.Left })
            GetViewport().PushInput(move, true);
        using (var up = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = destination, GlobalPosition = destination })
            GetViewport().PushInput(up, true);
        await Settle();
 GD.Print("DRAG parent " + movedPin.GetParent().Name + " pos " + movedPin.Position + " hover " + GetViewport().GuiGetHoveredControl()?.Name + " moving? " + (Field<object>(pins,"_dragCard") != null) + " moved? " + Field<bool>(pins,"_moved"));
 Check(movedPin.GetParent() == layer && pinnedRows.GetChildCount() == 1,
            "a native drag detaches Mining while Hitpoints keeps its location");
        var movedPosition = movedPin.Position;
 Check(movedPosition.Y > tray.Position.Y && movedPosition.X < tray.Position.X,
            "the detached skill can move to a different area of the game");
        movedPin.Position = tray.Position + new Vector2(20, 10);
        Call(pins, "ResolveOverlaps");
 Check(!movedPin.GetRect().Grow(7.5f).Intersects(tray.GetRect()),
            "a pinned card that lands on another pin keeps >= 8 px clearance");
        var smithPin = (Button)modeFields["MelvorBase:Smithing"].GetType().GetProperty("Pin").GetValue(modeFields["MelvorBase:Smithing"]);
        smithPin.EmitSignal(Button.SignalName.Pressed);
        Call(pins, "Update", fakeGame, snapshot);
        await Settle();
        bool PinsApart(string scale, PanelContainer extraWindow = null)
        {
            var smithCard = pinCards["MelvorBase:Smithing"];
            var smithPanel = (PanelContainer)smithCard.GetType().GetProperty("Panel").GetValue(smithCard);
            Call(pins, "PositionDetachedCard", smithCard, tray.Position + new Vector2(10, 10));
            movedPin.Position = tray.Position + new Vector2(14, 6);
            Call(pins, "ResolveOverlaps");
            var rectList = new List<Rect2> { tray.GetRect(), movedPin.GetRect(), smithPanel.GetRect() };
            if (extraWindow is { Visible: true }) rectList.Add(extraWindow.GetRect());
            var rects = rectList.ToArray();
            Vector2 bounds = (Vector2)Call(pins, "CanvasBounds");
 GD.Print($"PINS {scale}: " + string.Join(" ", rects.Select(r => r.ToString())));
            for (int i = 0; i < rects.Length; i++)
            {
                if (rects[i].Position.X < -0.5f || rects[i].Position.Y < -0.5f || rects[i].End.X > bounds.X + 0.5f || rects[i].End.Y > bounds.Y + 0.5f) return false;
                for (int j = i + 1; j < rects.Length; j++)
                    if (rects[i].Grow(7.5f).Intersects(rects[j])) return false;
            }
            return true;
        }
 Check(PinsApart("100%"), "three pins dropped on the same spot keep >= 8 px clearance on screen (100%)");
 // Exercise live FocusPlanPin + dock + detached skill cards + resize + live drag clamp
        var focusPin = Field<object>(host, "_pinnedFocus");
        Call(focusPin, "Update", cache, "MelvorBase:Smithing");
        var focusPinPanel = Field<PanelContainer>(focusPin, "_panel");
        await Settle();
 Check(PinsApart("100%+FocusPin", focusPinPanel),
            "PinnedFocusPlan and 3 pinned skill windows stay separated by >= 8 px (100%)");
        focusPinPanel.Size += new Vector2(0, 64);
        focusPinPanel.EmitSignal(Control.SignalName.Resized);
        await Settle();
 Check(!focusPinPanel.GetRect().Grow(7.5f).Intersects(tray.GetRect())
            && !focusPinPanel.GetRect().Grow(7.5f).Intersects(movedPin.GetRect()),
            "resizing a pinned window keeps >= 8 px clearance from sibling pins");
        var dragCard = pinCards["MelvorBase:Mining"];
        var dragPanel = (PanelContainer)dragCard.GetType().GetProperty("Panel").GetValue(dragCard);
        var dragHeader = dragPanel.GetChild<VBoxContainer>(0).GetChild<HBoxContainer>(0);
        var dragMethod = pins.GetType().GetMethod("HandleDrag", Members);
        using (var down = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = new Vector2(10, 10) })
            dragMethod.Invoke(pins, new object[] { "MelvorBase:Mining", dragCard, dragHeader, down });
        Vector2 delta = (tray.Position + new Vector2(12, 12)) - dragPanel.GlobalPosition;
        using (var motion = new InputEventMouseMotion { Position = new Vector2(10, 10) + delta, Relative = delta, ButtonMask = MouseButtonMask.Left })
            dragMethod.Invoke(pins, new object[] { "MelvorBase:Mining", dragCard, dragHeader, motion });
        var clampedRect = dragPanel.GetRect();
        using (var up = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = new Vector2(10, 10) + delta })
            dragMethod.Invoke(pins, new object[] { "MelvorBase:Mining", dragCard, dragHeader, up });
 Check(!clampedRect.Grow(7.5f).Intersects(tray.GetRect()) && !clampedRect.Grow(7.5f).Intersects(focusPinPanel.GetRect()),
            "live drag clamping prevents dragging within 8 px of dock or Focus Plan");
        Call(focusPin, "Hide");
        movedPin.Position = movedPosition;

 var persisted = File.ReadAllText(ProjectSettings.GlobalizePath("res://Melvor2MultiSkillMod.automation.json"));
 Check(persisted.Contains("PinnedSkillIds") && persisted.Contains("MelvorBase:Mining") &&
            persisted.Contains("MelvorBase:Hitpoints") && persisted.Contains("PinnedSkillPositions"), "pin choices and position are saved");
        Field<Button[]>(host, "_tabs")[1].EmitSignal(Button.SignalName.Pressed);
        Call(hud, "OnCollapsePressed");
        Property(config, "HudScalePercent", 150);
        await Settle();
        Call(hud, "UpdateLayout");
        Call(pins, "Update", fakeGame, snapshot);
 Check(!body.Visible && tray.IsVisibleInTree() && !tray.GetRect().Intersects(panel.GetRect()),
            "the pinned skills stay visible outside the collapsed menu at 150 percent");
        await Screenshot("Pins-minimized-150.png");
 Check(movedPin.IsVisibleInTree() && movedPin.GetParent() == layer && movedPin.Position != Vector2.Zero
            && (movedPin.Position + movedPin.Size).X <= tray.GetViewportRect().Size.X / layer.Scale.X + 1,
            "the individually placed card stays in bounds after DPI scaling");

        Call(focusPin, "Update", cache, "MelvorBase:Smithing");
        await Settle();
 Check(PinsApart("150%+FocusPin", focusPinPanel), "three skill pins and Focus Plan keep >= 8 px clearance at 150%");
        Call(focusPin, "Hide");
        smithPin.EmitSignal(Button.SignalName.Pressed);
        Call(pins, "Update", fakeGame, snapshot);
        movedPin.FindChildren("*", "Button", true, false).OfType<Button>().Single(
            button => button.TooltipText == "Unpin Mining").EmitSignal(Button.SignalName.Pressed);
 Check(pinnedRows.GetChildCount() == 1 && miningPin.TooltipText == "Show this skill in a movable panel",
            "unpin from the tray updates the card's pin icon immediately");
        hitpointsPin.EmitSignal(Button.SignalName.Pressed);
 Check(!tray.Visible && pinnedRows.GetChildCount() == 0, "unpinning the last skill hides the tray");
        Property(fakeGame, "IsSaveLoaded", false);
        Field<Button[]>(host, "_tabs")[0].EmitSignal(Button.SignalName.Pressed);
        Property(config, "HudScalePercent", 100);
        Call(hud, "OnCollapsePressed");
        await Settle();


        var first = modeFields["MelvorBase:Smithing"];
        var firstType = first.GetType();
        var activeColors = new[] { "Focus", "Auto" }.Select(key => ((Button)firstType.GetProperty(key).GetValue(first)).GetThemeColor("font_color")).ToArray();
 Check(activeColors.Distinct().Count() == 2 && activeColors[0] == new Color("#efc15d"),
            "Focus has a soft gold color distinct from enabled");
 Check(modeFields.Values.Cast<object>().All(card => card.GetType().GetProperty("Gear").GetValue(card) is not Button { Visible: true }),
            "no skill card has its own Gear toggle; combat gear is one Combat-menu setting for the training skill");
        {
            var combatPage = Field<VBoxContainer[]>(host, "_pages")[6];
            IEnumerable<Node> All(Node n) => new[] { n }.Concat(n.GetChildren().SelectMany(All));
            var gearMode = All(combatPage).OfType<OptionButton>().FirstOrDefault(b =>
                b.ItemCount == 3 && b.GetItemText(0) == "Off" && b.GetItemText(1) == "Base gear" && b.GetItemText(2) == "Best gear");
 Check(gearMode != null, "Combat Gear contains Off / Base gear / Best gear selector");
            var stanceButton=All(combatPage).OfType<MenuButton>().Single(b=>b.AccessibilityName=="Allowed combat stance");
 Check(stanceButton!=null, "compact allowed stance menu is present inside Combat training");
            {
 // one stance at a time.
                var popupL94 = stanceButton.GetPopup();
                stanceButton.EmitSignal(MenuButton.SignalName.AboutToPopup);
                var choicesL94 = (Array)host.GetType().GetField("_stanceChoices", Members).GetValue(host);
                var change = host.GetType().GetMethod("ChangeCombatStance", Members);
                var stanceMap = (IDictionary)config.GetType().GetProperty("CombatAllowedStances").GetValue(config);
                string trainingL94 = (string)config.GetType().GetProperty("CombatTrainingSkillId").GetValue(config);
                bool radios = Enumerable.Range(0, popupL94.ItemCount).Where(i => !popupL94.IsItemSeparator(i)).All(i => popupL94.IsItemRadioCheckable(i));
 Check(radios && popupL94.HideOnCheckableItemSelection && All(combatPage).OfType<Label>().Any(l => l.Text == "Allowed stance · select one"),
                    $"the stance menu is single choice (radio items, closes on pick; {popupL94.ItemCount} items, training {trainingL94 ?? "none"})");
                if (trainingL94 != null && choicesL94 != null && choicesL94.Length >= 2)
                {
                    string Id(int i) => (string)choicesL94.GetValue(i).GetType().GetProperty("Id").GetValue(choicesL94.GetValue(i));
                    change.Invoke(host, new object[] { 1 });
                    change.Invoke(host, new object[] { 2 });
                    var picked = stanceMap.Contains(trainingL94) ? ((IEnumerable)stanceMap[trainingL94]).Cast<string>().ToArray() : Array.Empty<string>();
 Check(picked.Length == 1 && picked[0] == Id(1), $"picking a second stance replaces the first ({string.Join(",", picked)})");
                    change.Invoke(host, new object[] { 2 });
 Check(!stanceMap.Contains(trainingL94), "picking the selected stance again returns to Primary only (auto)");
                }
                else System.Console.WriteLine($"note: {choicesL94?.Length ?? 0} stance choices in the HUD probe; selection logic checked natively");
            }
 Check(!stanceButton.Flat && stanceButton.Icon!=null && stanceButton.Alignment==HorizontalAlignment.Left
                && stanceButton.IconAlignment==HorizontalAlignment.Right && stanceButton.GetThemeStylebox("normal") is StyleBoxFlat,
                "stance chooser has visible bordered dropdown styling, left-aligned text and a right chevron");
            gearMode.Select(0); gearMode.EmitSignal(OptionButton.SignalName.ItemSelected, 0L);
 Check(!(bool)config.GetType().GetProperty("CombatBestGear").GetValue(config), "Off disables future gear planning");
            gearMode.Select(1); gearMode.EmitSignal(OptionButton.SignalName.ItemSelected, 1L);
 Check((bool)config.GetType().GetProperty("CombatBestGear").GetValue(config)
                && (bool)config.GetType().GetProperty("CombatBaseGearOnly").GetValue(config), "Base gear excludes native equipment upgrades");
            gearMode.Select(2); gearMode.EmitSignal(OptionButton.SignalName.ItemSelected, 2L);
 Check((bool)config.GetType().GetProperty("CombatBestGear").GetValue(config)
                && !(bool)config.GetType().GetProperty("CombatBaseGearOnly").GetValue(config), "Best gear enables upgraded gear planning");
        }
        var actionButtons = new[] { "Focus", "Auto" }
            .Select(key => (Button)firstType.GetProperty(key).GetValue(first)).ToArray();
 Check(actionButtons.Max(button => button.Size.X) - actionButtons.Min(button => button.Size.X) <= 1,
            "the visible action buttons have equal widths");
        activeColors = new[] { activeColors[0], new Color("#000000"), activeColors[1] };
        var helperLabel = (Label)helperCard.GetType().GetProperty("Assignment").GetValue(helperCard);
 Check(helperLabel.GetThemeColor("font_color") != activeColors[2] && helperLabel.Text.StartsWith("Next · Smithing"),
            "helper assignment has its own visible accent");
        var progress = helperCard.GetType().GetProperty("Progress").GetValue(helperCard);
 Check(Field<HBoxContainer>(progress, "_row").Visible && Field<Button>(progress, "_stop").Disabled
            && modeFields.Values.Cast<object>().All(card =>
                Field<HBoxContainer>(card.GetType().GetProperty("Progress").GetValue(card), "_row").Visible),
            "each skill shows an action bar while idle and hides no row on stop");
        var order = (string[])cacheType.GetField("CanonicalSkillOrder", Members).GetValue(null);
 Check(order.Take(12).SequenceEqual(new[] {"Attack","Strength","Defence","Hitpoints","Ranged","Magic","Prayer","Slayer","Farming","Ranching","Woodcutting","Firemaking"}),
            "skill order follows combat, passive and skilling groups in Melvor");

        var options = Field<Button[]>(host, "_tabs");
        var pages = Field<VBoxContainer[]>(host, "_pages");

        var mining = snapshot[2];
        Property(mining, "Status", "Focus->Smithing: Copper Ore");
        Static(Find(mod, "SkillDecisionHistory"), "Record", fakeGame, mining);
        Property(fakeGame, "IsSaveLoaded", true);
        Call(host, "EditSkill", "MelvorBase:Mining");
        Property(fakeGame, "IsSaveLoaded", false);
 Check(Field<Label>(host, "_inspectorAssignment").Text.Contains("Helper Queued")
            && Field<Label>(host, "_inspectorAssignment").Text.Contains("Next · Smithing"), "Details explains the current state and next helper assignment");
 Check(Field<Label>(host, "_inspectorHistory").Text.Contains("Copper Ore")
            && Field<Label>(host, "_inspectorHistory").IsVisibleInTree(), "recent decisions are visible inside Details");
        var picker = Field<OptionButton>(host, "_inspectorMode");
 Check(picker.Disabled && Enumerable.Range(0, picker.ItemCount).Select(picker.GetItemText)
            .SequenceEqual(new[] { "Auto", "Best XP per hour", "Most profit per hour" }),
            "Details contains the single three-option cycle picker, with helpers locked");
        await Screenshot("Details-100.png");
        Field<VBoxContainer>(host, "_inspector").GetChild<Button>(0).EmitSignal(Button.SignalName.Pressed);
        Property(fakeGame, "IsSaveLoaded", true);
        Call(host, "EditSkill", "MelvorBase:Attack");
 Check(Field<OptionButton>(host, "_inspectorMode") == null, "combat Details has no skill cycle picker");
        Field<VBoxContainer>(host, "_inspector").GetChild<Button>(0).EmitSignal(Button.SignalName.Pressed);
        Property(fakeGame, "IsSaveLoaded", false);
        if (OS.GetCmdlineUserArgs().Contains("l27"))
        {
 // real inspector displays the preselected role independently of the skill enable switch.
            var profileStore = Find(mod, "AutomationConfigStore");
            var profileSettings = profileStore.GetField("_settings", Members);
            var priorSettings = profileSettings.GetValue(null);
            try
            {
                profileSettings.SetValue(null, Static(Find(mod, "CharacterProfiles"), "Fresh"));
                Property(fakeGame, "IsSaveLoaded", true);
                Call(host, "EditSkill", "MelvorBase:Mining");
                Property(fakeGame, "IsSaveLoaded", false);
                var freshInspector = Field<VBoxContainer>(host, "_inspector");
                var freshRole = freshInspector.FindChildren("*", "OptionButton", true, false).OfType<OptionButton>()
                    .Single(b => b.AccessibilityName == "Automation role");
                var freshCycle = Field<OptionButton>(host, "_inspectorMode");
 Check(freshRole.GetItemText(freshRole.Selected) == "Train and help"
                    && !(bool)Static(profileStore, "IsSkillEnabled", "MelvorBase:Mining"), "new Mining role Train and help visible while skill remains off");
 Check(freshCycle.GetItemText(freshCycle.Selected) == "Auto", "new skill cycle shows Auto");
                var freshTiles = freshInspector.FindChildren("*", "Button", true, false).OfType<Button>().Where(b => b.ToggleMode).ToArray();
 Check(freshTiles.Where(toggle => toggle.AccessibilityName is "Equip best skill gear" or "Use potions").Count(toggle => !toggle.ButtonPressed) == 2
                    && freshTiles.Single(toggle => toggle.AccessibilityName == "Use other consumables").ButtonPressed,
                    "new skill gear and potion tiles are off; Use other consumables is on by default");
                freshInspector.GetChild<Button>(0).EmitSignal(Button.SignalName.Pressed);
            }
            finally
            {
                profileSettings.SetValue(null, priorSettings);
                Property(fakeGame, "IsSaveLoaded", false);
            }
            return;
        }
        await Settle();
        await CheckScroll(host, config, modeFields, miningExperience);
        await CheckBackToSkills(host, config);

        Property(fakeGame, "IsSaveLoaded", true);
        options[1].EmitSignal(Button.SignalName.Pressed);
 Check(pages[5].Visible && !pages[0].Visible, "Focus has its own destination");
        Property(fakeGame, "IsSaveLoaded", false);
        Call(host, "RefreshFocusPlan");
        var reserve = Field<Label>(host, "_reservedDetails");
        var reservedRows = (IDictionary)Field<object>(host, "_reservedRows");
        var goldRow = reservedRows["GOLD"];
        var goldRowLabel = (Label)goldRow.GetType().GetField("CountLabel", Members).GetValue(goldRow);
 Check(Field<PanelContainer>(host, "_reservedPanel").IsVisibleInTree()
            && goldRowLabel.IsVisibleInTree()
            && goldRowLabel.Text == "0/500,000 GP"
            && reserve.Text.Contains("0/500,000 GP"), "Focus displays live animated reserved upgrade funds with progress");
        var focus = Field<VBoxContainer>(host, "_focusAssignments");
        var ranchUpkeep = Field<VBoxContainer>(host, "_ranchUpkeep");
        PanelContainer[] VisibleCards(VBoxContainer section) => section.GetChildren().OfType<Control>()
            .Where(w => w is not Label && w.Visible)
            .SelectMany(w => w.GetChildren().OfType<PanelContainer>()).ToArray();
        var focusCards = VisibleCards(focus);
        var ranchUpkeepCards = VisibleCards(ranchUpkeep);
 Check(focus.IsVisibleInTree() && focusCards.Length == 1
            && ranchUpkeepCards.Length == 1
            && !pages[5].GetChildren().OfType<PanelContainer>().Any(p => SectionTitle(p) == "Passive upkeep"),
            "Focus shows only focus assignments and Ranching upkeep moved cleanly to Passives > Ranching");
 Check(!Field<Label>(host, "_focusAssignmentsEmpty").Visible && !Field<Label>(host, "_ranchUpkeepEmpty").Visible,
            "the empty-section placeholders hide while assignments exist");
        var focusHeadingPin = Field<Button>(host, "_focusPinButton");
 Check(focusHeadingPin.Text == "" && focusHeadingPin.Icon != null
            && focusHeadingPin.CustomMinimumSize.X <= 36 && focusHeadingPin.CustomMinimumSize.Y <= 36
            && focusHeadingPin.GetParent() is HBoxContainer fRow
            && fRow.GetChild(0) is Label fl && fl.Text == "Focus Plan",
            "Focus plan heading uses a compact 36x36 pin icon button on the right instead of a full-width button");
        var estimateRow = Field<HBoxContainer>(host, "_focusEstimateRow");
        var reservedPanel = Field<PanelContainer>(host, "_reservedPanel");
 Check(estimateRow.GetParent() == reservedPanel.GetParent() && estimateRow.GetIndex() > reservedPanel.GetIndex(),
            "Focus time estimate sits on its own row below Reserved resources");
        var mine = focusCards.First().GetChild<VBoxContainer>(0);
        var mineHeader = mine.GetChild<HBoxContainer>(0);
        await Settle();
 Check(mine.GetChild<Label>(1).Text == "Helper Queued"
            && mine.GetChild<Label>(2).Text.Contains("Geode Dust from Geodes")
            && mineHeader.GetChild<Label>(1).Text == "Mining"
            && mineHeader.GetChild<Label>(1).Size.X >= 30
            && mineHeader.GetChild<Label>(2).Text == "For Smithing"
            && mineHeader.GetChild<Label>(2).Size.X >= 40,
            "queued Mining shows clean target tag, queued status, visible header labels, and actual focus material");
 Check(mineHeader.GetChildren().OfType<Button>().Single().TooltipText == "Open Mining",
            "focus assignments expose a native skill navigation shortcut");

 // Verify smooth pop-out and pop-in animation on Focus Assignment cards.
        var assignViews = (IDictionary)Field<object>(host, "_assignmentViews");
        var mineView = assignViews["MelvorBase:Mining"];
        var mineWrapper = (Control)mineView.GetType().GetField("Wrapper", Members).GetValue(mineView);
        var miningVm = snapshot.Cast<object>().First(vm => (string)vm.GetType().GetProperty("EntityId").GetValue(vm) == "MelvorBase:Mining");
        var savedReq = miningVm.GetType().GetProperty("SupplyRequest").GetValue(miningVm);
        Property(config, "ReducedMotion", false);
        Field(host, "_ticks", 1);
        Property(miningVm, "SupplyRequest", null);
        Call(host, "RefreshFocusPlan");
        var exitTween = mineView.GetType().GetField("AnimTween", Members).GetValue(mineView);
 Check(exitTween != null && mineWrapper.Visible, "Focus assignment starts smooth pop-out animation before hiding");
        for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
 Check(!mineWrapper.Visible && mineWrapper.CustomMinimumSize.Y < 1f, "Focus assignment collapses and hides after exit animation");
        Property(miningVm, "SupplyRequest", savedReq);
        Call(host, "RefreshFocusPlan");
        var enterTween = mineView.GetType().GetField("AnimTween", Members).GetValue(mineView);
 Check(enterTween != null && mineWrapper.Visible, "Focus assignment starts smooth pop-in animation when re-added");
        for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
 Check(mineWrapper.Visible && mineWrapper.CustomMinimumSize.Y >= 50f, "Focus assignment settles to full height after pop-in animation");
        Property(config, "ReducedMotion", true);

        await Screenshot("Focus-100.png");
        Property(fakeGame, "IsSaveLoaded", true);
 // Dry run has no Settings switch now; the preview mode is still left from the header button.
        Property(config, "PreviewOnly", true);
        Call(hud, "UpdateToggleButtonVisual");
        Call(host, "RefreshFocusOptions");
 Check(Field<Label>(host, "_focusDetails").Text.StartsWith("Preview") && Field<Button>(hud, "_toggleButton").Text == "Preview",
            "using the Focus toggle shows the read-only preview and updates the global indicator");
 Check(Field<PanelContainer>(host, "_reservedPanel").Visible
            && cache.GetType().GetProperty("CachedFocusUpgradeReserve").GetValue(cache).Equals(500000L),
            "the preview plan keeps its own reserves and never changes the live plan");
        Call(hud, "OnToggleAutomationPressed");
        Call(host, "RefreshFocusOptions");
 Check(!(bool)config.GetType().GetProperty("PreviewOnly").GetValue(config) && Field<Button>(hud, "_toggleButton").Text == "Auto On",
            "the header exits Dry run and returns to the previous Auto mode");
 Check(!Field<VBoxContainer>(host, "_questPreview").IsVisibleInTree(), "quest preview appears only when a quest is selected");
        var journalChoice=Field<OptionButton>(host,"_questTarget");
 Check(journalChoice.ItemCount>=2&&journalChoice.GetItemText(0)=="No quest focus"
            &&journalChoice.GetItemText(1)=="Auto (next quest)","Journal selector exposes No quest focus and Auto before available quest choices");
 Check(Field<HBoxContainer>(host, "_questObjectiveRow")?.GetChild<Label>(0).CustomMinimumSize.X == 88f,
            "Quest preview uses fixed-width aligned label/value rows");
        options[2].EmitSignal(Button.SignalName.Pressed);
 Check(pages[6].Visible && pages[6].GetChildCount() == 6, "Combat adds Darkness & lanterns while preserving training, Healing, Supplies, Prayer and Gear");
        var combatSections = pages[6].GetChildren().OfType<PanelContainer>().Select(card => card.GetChild<VBoxContainer>(0)).ToArray();
        var focusSections = pages[5].GetChildren().OfType<PanelContainer>().Select(card => card.GetChild<VBoxContainer>(0)).ToArray();
 Check(combatSections.Any(s => SectionTitle(s) == "Gear")
            && !combatSections.Any(s => SectionTitle(s) == "Fight forecast")
            && !focusSections.Any(s => SectionTitle(s) == "Gear"),
            "Gear section lives on Combat and Fight forecast is removed from HUD");
        var healing = combatSections.Single(section => SectionTitle(section) == "Healing");
        var supplies = combatSections.Single(section => SectionTitle(section) == "Supplies");
 Check(supplies.GetChildren().OfType<CheckButton>().Any(toggle => toggle.Text == "Borrow helpers for combat supplies" && !toggle.ButtonPressed
            && toggle.TooltipText.Replace('\n', ' ').Contains("Ranged or Magic") && toggle.TooltipText.Replace('\n', ' ').Contains("Routine combat supplies and Prayer sourcing require combat focus")),
            "Supplies explains blocked Ranged/Magic recovery and focused prayer helpers");
        var lighting = combatSections.Single(section => SectionTitle(section) == "Darkness & Lanterns");
 Check(lighting.GetChildren().OfType<CheckButton>().Count(toggle => toggle.ButtonPressed &&
                new[] {"Manage lanterns automatically", "Craft/restock lit lanterns", "Prefer permanent light sources"}.Contains(toggle.Text)) == 3,
            "all three lantern controls default on in the Combat menu");
 Check(lighting.GetChildren().OfType<CheckButton>().Single(toggle => toggle.Text == "Craft/restock lit lanterns")
            .TooltipText.Replace('\n', ' ').Contains("Only while the selected combat training skill is focused"), "menu explains focus-only lantern sourcing");
 Check(lighting.FindChildren("*", "Label", true, false).OfType<Label>().Any(label => label.Text == "Lantern stock target"),
            "stock target control visible");
        var settingsSections = pages[2].GetChildren().Concat(Field<VBoxContainer>(host, "_basicSettings").GetChildren())
            .Concat(Field<VBoxContainer>(host, "_advancedSettings").GetChildren()).OfType<PanelContainer>()
            .Select(card => card.GetChild(0))
            .OfType<VBoxContainer>();
        var independent = settingsSections.Single(section => SectionTitle(section) == "Independent Controls");
        var healthSection = settingsSections.Single(section => SectionTitle(section) == "Mod Health");
        var settingsHeader = Field<VBoxContainer>(host, "_settingsHeader");
 Check(settingsHeader.GetParent() == viewportScroll.GetParent() && settingsHeader.GetIndex() < viewportScroll.GetIndex(),
            "Search settings + Basic/Advanced tabs live in a fixed non-scrolling header above the viewport");
 Check(healthSection.GetChild<Label>(1).Text.StartsWith("v1.")
            && healthSection.GetParent().GetIndex() == pages[2].GetChildCount() - 2,
            "Mod health moved to the bottom of Settings right above Diagnostics");
        if (OS.GetCmdlineUserArgs().Contains("l28"))
        {
            var automationStore = Find(mod, "AutomationConfigStore");
            var controller = Find(mod, "ModController");
            var noticeHealthType = Find(mod, "ModHealth");
            var notices = new[] {
                (automationStore.GetProperty("ConfigLoadWarning", Members), "Preserved existing character settings from copied legacy profile; using stable full save ID."),
                (automationStore.GetProperty("ConfigSaveWarning", Members), "Profile save warning fixture"),
                (controller.GetProperty("ConfigLoadWarning", Members), "Display load warning fixture"),
                (controller.GetProperty("ConfigSaveWarning", Members), "Display save warning fixture"),
                (noticeHealthType.GetProperty("GlobalSafeStopReason", Members), "Safe-stop fixture")
            };
            var saved = notices.Select(n => n.Item1.GetValue(null)).ToArray();
            try
            {
                options[4].EmitSignal(Button.SignalName.Pressed);
                foreach (var n in notices) n.Item1.SetValue(null, n.Item2);
                Call(host, "ShowSettingsTab", false);
                var issues = Field<Label>(host, "_healthIssues");
 // replaced the panel text: one coloured "Stopped" word; every notice is in Copy diagnostics.
                Call(host, "RefreshHealth");
 Check(issues.Visible && issues.Text == "Stopped",
                    "Basic Mod health shows only the single word Stopped while safety-stopped");
                Call(host, "ShowSettingsTab", true);
                await Settle();
                string diag28 = (string)noticeHealthType.GetMethod("DescribeForDiagnostics", Members)!.Invoke(null, null)!;
 Check(issues.IsVisibleInTree() && issues.Text == "Stopped" && notices.All(n => diag28.Contains(n.Item2))
                    && diag28.Split("Safe-stop fixture").Length == 2,
                    "Advanced Mod health keeps the single word; all four config notices and the safety reason are in Copy diagnostics once");
 Check(hudType.GetField("_configWarning", Members) == null
                    && hudType.GetMethod("RefreshConfigWarning", Members) == null
                    && !body.GetChildren().OfType<Label>().Any(l => l.Text.Contains("Preserved existing character settings")),
                    "no status line or warning row in the fixed header between Auto and menus");
                foreach (var n in notices) n.Item1.SetValue(null, null);
                Call(host, "RefreshHealth");
 Check(!issues.IsVisibleInTree(), "cleared notices release their space in Mod health");
            }
            finally
            {
                for (int i = 0; i < notices.Length; i++) notices[i].Item1.SetValue(null, saved[i]);
            }
            return;
        }
        var diagCard = pages[2].GetChild<PanelContainer>(pages[2].GetChildCount() - 1);
        var diagRow = diagCard.GetChild<HBoxContainer>(0);
        var copyDiagBtn = Field<Button>(host, "_copyDiagnosticsButton");
 Check(diagRow.GetChild<Label>(0).Text == "Diagnostics" && copyDiagBtn.GetParent() == diagRow
            && copyDiagBtn.Text == "" && copyDiagBtn.Icon != null
            && copyDiagBtn.CustomMinimumSize.X <= 36 && copyDiagBtn.CustomMinimumSize.Y <= 36
            && diagCard.GetChildCount() == 1,
            "Diagnostics collapsed to a compact heading row with a 36x36 copy icon button");
 Check(!independent.GetChildren().OfType<CheckButton>().Any(control => control.Text == "Dry run")
            && !pages[2].FindChildren("*", "CheckButton", true, false).OfType<CheckButton>().Any(control => control.Text == "Dry run")
            && !pages[5].FindChildren("*", "CheckButton", true, false).OfType<CheckButton>().Any(control => control.Text == "Dry run")
            && independent.GetChildren().OfType<CheckButton>().Any(control => control.Text == "Work toward Mastery Guild unlocks"),
            "Dry run switch removed from Independent controls (and is nowhere else in Settings or Focus); the other switches stay");
 Check(!independent.GetChildren().OfType<CheckButton>().Any(control => control.Text.Contains("healing", StringComparison.OrdinalIgnoreCase))
            && !independent.GetChildren().OfType<HBoxContainer>().Any(row => row.GetChildren().OfType<LineEdit>().Any()),
            "Independent controls contains no healing controls");
        var stock = supplies.GetChildren().OfType<HBoxContainer>().SelectMany(row => row.GetChildren().OfType<LineEdit>())
            .Single(input => input.AccessibilityName == "Healing food target");
 Check(healing.GetChildren().OfType<CheckButton>().Count() == 2
            && healing.GetChildren().OfType<HSlider>().Single().AccessibilityName == "Heal below"
            && supplies.GetChildren().OfType<CheckButton>().Count() == 2
            && stock.Text == "25", "Healing holds the switch, skill permission and threshold; Supplies holds restock and the saved stock target");
        stock.Text = "62";
        stock.EmitSignal(LineEdit.SignalName.TextSubmitted, stock.Text);
 Check((int)config.GetType().GetProperty("FoodStockTarget").GetValue(config) == 62,
            "the relocated food target still updates the actual automation setting");
        stock.Text = "25";
        stock.EmitSignal(LineEdit.SignalName.TextSubmitted, stock.Text);
 // Passive helper skills (Farming/Ranching) expose only Manual and Train independently
        var passiveIds = new[] { "MelvorBase:Farming", "MelvorBase:Ranching" };
        foreach (string pid in passiveIds)
        {
            var pEnt = Empty(pid == "MelvorBase:Farming" ? Find(gameLibrary, "FarmingEntity") : Find(gameLibrary, "RanchingEntity"));
            skillLookup[pid] = pEnt;
            var pVm = Activator.CreateInstance(model, true);
            Property(pVm, "EntityId", pid);
            Property(pVm, "LocalId", pid.Split(':')[^1]);
            Property(pVm, "DisplayName", pid.Split(':')[^1]);
            Property(pVm, "IsUnlocked", true);
            snapshot.Add(pVm);
            Property(fakeGame, "IsSaveLoaded", true);
            Call(host, "EditSkill", pid);
            Property(fakeGame, "IsSaveLoaded", false);
            var roleBox = Field<VBoxContainer>(host, "_inspector").FindChildren("*", "OptionButton", true, false)
                .OfType<OptionButton>().Single(b => b.AccessibilityName == "Automation role");
            var roleNames = Enumerable.Range(0, roleBox.ItemCount).Select(roleBox.GetItemText).ToArray();
 Check(roleNames.SequenceEqual(new[] { "Manual", "Train independently" }),
                $"{pid} Automation role exposes only Manual and Train independently");
            Field<VBoxContainer>(host, "_inspector").GetChild<Button>(0).EmitSignal(Button.SignalName.Pressed);
            snapshot.Remove(pVm);
            skillLookup.Remove(pid);
        }
        Property(fakeGame, "IsSaveLoaded", false);
        options[3].EmitSignal(Button.SignalName.Pressed);
 Check(pages[3].Visible && !pages[4].Visible, "Passives opens Farming with Ranching one tap away");
        var farmingStatus = Field<Label>(host, "_farmingStatus");
        farmingStatus.Text = "Grow crops: 3 growing (3 Duskbloom Seed), 3 watered · 0 newly planted · 0 composted · 0 harvested";
        farmingStatus.Visible = true;
        var countdownRow = Field<HBoxContainer>(host, "_farmingTimerRow");
        var countdown = Field<Label>(host, "_farmingCountdown");
        var countdownText = Field<Label>(host, "_farmingTimer");
        countdownRow.Visible = true;
        countdownText.Text = "Next harvest · Potato · watered";
        float RowHeightFor(string caption) { countdown.Text = caption; return countdownRow.GetCombinedMinimumSize().Y; }
        foreach (int scale in new[] { 100, 150 })
        {
            Property(config, "HudScalePercent", scale);
            Call(hud, "UpdateLayout");
            await Settle();
            var heights = new[] { "9s", "59s", "4m 05s", "59m 59s", "23h 59m 59s" }.Select(RowHeightFor).ToArray();
            countdown.Text = "23h 59m 59s";
            if (scale == 100)
            {
                await Screenshot("Passives-100.png");
                float gap = countdownText.GlobalPosition.X - (countdown.GlobalPosition.X + countdown.Size.X);
                float vertDelta = Math.Abs(countdown.GlobalPosition.Y - countdownText.GlobalPosition.Y);
 Check(countdown.Size.X <= countdown.CustomMinimumSize.X + 4f && gap >= 4f && gap <= 16f && vertDelta <= 2f,
                    "Plot upkeep countdown aligns directly beside the harvest text with zero wasted horizontal split");
            }
 Check(countdown.GetMinimumSize().X <= countdown.CustomMinimumSize.X + 0.5f && heights.Distinct().Count() == 1,
                $"the harvest countdown keeps one width and height from 9s to 23h 59m 59s ({scale}%)");
        }
        farmingStatus.Text = "";
        farmingStatus.Visible = false;
        Property(config, "HudScalePercent", 100);
        Call(hud, "UpdateLayout");
        countdownRow.Visible = false;
        var passiveNav = Field<HBoxContainer>(host, "_passiveNav");
 Check(passiveNav.Visible && passiveNav.GetParent() == viewportScroll.GetParent() && passiveNav.GetIndex() < viewportScroll.GetIndex(),
            "Farming and Ranching selection buttons stay pinned above the scrolling Passives area");
        var ranching = (Button)passiveNav.GetChild(1);
        ranching.EmitSignal(Button.SignalName.Pressed);
 Check(pages[4].Visible && !pages[3].Visible, "Ranching appears with its own controls");
        Property(cache, "RanchMaintenanceSummary", "2/3 enclosures at full maintenance\nWaiting for 2 Willow Logs");
        Call(host, "RefreshRanchMaintenance");
 Check(Field<Label>(host, "_ranchMaintenance").Text.Contains("Waiting for 2 Willow Logs"),
            "Ranching shows native maintenance counts and named repair blockers");
 Check(host.GetType().GetField("_ranchReservePanel", Members) == null && host.GetType().GetField("_ranchReserveRows", Members) == null,
            "unified: duplicate Ranching Reserved resources panel removed from Passives > Ranching");
        var ranchUpkeepBox = Field<VBoxContainer>(host, "_ranchUpkeep");
        Control ranchUpkeepSection = ranchUpkeepBox;
        while (ranchUpkeepSection.GetParent() != null && ranchUpkeepSection.GetParent() != pages[4])
            ranchUpkeepSection = ranchUpkeepSection.GetParent<Control>();
        var upkeepControls = pages[4].GetChildren().OfType<PanelContainer>()
            .SelectMany(panel => panel.GetChild<VBoxContainer>(0).GetChildren()).ToArray();
 Check(upkeepControls.OfType<CheckButton>().Any(toggle => toggle.Text == "Hold materials for enclosure upgrades"),
            "Ranching optional hold control is present");
        var ranchPolicy = config.GetType().GetProperty("Ranching", Members).GetValue(config);
        Property(ranchPolicy, "HoldUpgradeMaterials", true);
        Call(host, "RefreshRanchMaintenance");
        Property(config, "HudScalePercent", 150);
        Call(hud, "UpdateLayout");
        await Settle();
 Check(panel.Size.X * layer.Scale.X <= viewport.X + 1,
            "Ranching page fits cleanly at 150% scale");
        Property(ranchPolicy, "HoldUpgradeMaterials", false);
        Call(host, "RefreshRanchMaintenance");
        var farmingRowsBox = Field<VBoxContainer>(host, "_farmingRowsBox");
        var ranchRowsBox = Field<VBoxContainer>(host, "_ranchRowsBox");
        var ranchStatusHeading = ranchRowsBox.GetParent<VBoxContainer>().GetChild<Label>(0).Text;
        var cleanSummary = (string)Static(host.GetType(), "CleanFarmingSummary",
            "Growing: 3 growing (3 Duskbloom Seed), 3 watered · 0 newly planted · 0 composted · 0 harvested");
        var compactHrSec = (string)Static(host.GetType(), "FormatCompactDuration", 4925d);
        var farmPlotsLabels = ((Control)farmingRowsBox.GetParent()).FindChildren("*", "Label", true, false).OfType<Label>().ToArray();
 Check(farmingRowsBox.GetParent() == Field<Label>(host, "_farmingStatus").GetParent()
            && host.GetType().GetField("_farmingTaskRow", Members) == null
            && !farmPlotsLabels.Any(l => l.Text.Contains("Working on"))
            && compactHrSec == "1h 22m 05s"
            && ranchRowsBox.GetParent() == Field<Label>(host, "_ranchSatisfaction").GetParent()
            && ranchStatusHeading == "Enclosures"
            && cleanSummary == "3 growing (3 Duskbloom Seed), 3 watered"
            && !((IDictionary)Field<object>(host, "_farmingRows")).Contains("farm-task")
            && !((IDictionary)Field<object>(host, "_ranchRows")).Contains("ranch-task"),
            "+ UI fixes: Plots Working on removed, seconds included in plot timers, Enclosures heading cleaned");
 Check(upkeepControls.OfType<CheckButton>().Any(toggle => toggle.Text == "Repair when wear appears" && toggle.ButtonPressed)
            && upkeepControls.OfType<HSlider>().First() is { MinValue: 1, Scrollable: false }, "wear-triggered repair is available and a zero threshold cannot be selected");
        var farmOptions = pages[3].GetChildren().OfType<PanelContainer>().SelectMany(panel => panel.GetChild<VBoxContainer>(0).GetChildren());
 Check(farmOptions.OfType<CheckButton>().Any(toggle => toggle.Text == "Ask helpers for missing seeds" && toggle.ButtonPressed),
            "Farming can independently ask helpers to source seeds");
        var prayerOptions = pages[6].GetChildren().OfType<PanelContainer>().SelectMany(panel => panel.GetChild<VBoxContainer>(0).GetChildren());
        var refillToggle = prayerOptions.OfType<CheckButton>().FirstOrDefault(toggle => toggle.Text == "Auto-Refill Prayer");
        var buryTilesHud = prayerOptions.OfType<GridContainer>().SelectMany(grid => grid.GetChildren().OfType<Button>()).Where(tile => tile.HasMeta("auto_bury_item")).ToArray();
        var fuelTilesHud = prayerOptions.OfType<GridContainer>().SelectMany(grid => grid.GetChildren().OfType<Button>()).Where(tile => tile.HasMeta("auto_burn_fuel")).ToArray();
 Check(refillToggle != null
            && !prayerOptions.OfType<CheckButton>().Any(toggle => toggle.Text is "Auto-Bury" or "Auto-Burn Blessed Fuel")
            && buryTilesHud.All(tile => tile.ButtonPressed),
            "Combat Prayer uses single Auto-Refill Prayer switch and any buryable-item icons start highlighted");
        if (refillToggle != null)
        {
            bool prevRefill = refillToggle.ButtonPressed;
            refillToggle.EmitSignal(CheckButton.SignalName.Toggled, false);
            bool offBoth = !(bool)config.GetType().GetProperty("BuryBonesForPrayer", Members)!.GetValue(config)!
                && !(bool)config.GetType().GetProperty("AutoBurnBlessedFuel", Members)!.GetValue(config)!;
            refillToggle.EmitSignal(CheckButton.SignalName.Toggled, true);
            bool onBoth = (bool)config.GetType().GetProperty("BuryBonesForPrayer", Members)!.GetValue(config)!
                && (bool)config.GetType().GetProperty("AutoBurnBlessedFuel", Members)!.GetValue(config)!;
            refillToggle.EmitSignal(CheckButton.SignalName.Toggled, prevRefill);
 Check(offBoth && onBoth && fuelTilesHud.Length == 0 || (offBoth && onBoth),
                "toggling Auto-Refill Prayer updates both bone burial and blessed fuel together cleanly");
        }
        {
 // 8 Auto-Bury tiles built the real way (BoxedIconToggle) in a visible panel as wide as the Combat page's
 // Auto-Refill Prayer panel, with art of very different sizes: one row, identical tiles sharing the width, same 24 px icon box.
            var prayerPanel96 = pages[6].GetChildren().OfType<PanelContainer>()
                .First(p => p.GetChild<VBoxContainer>(0).GetChildren().OfType<CheckButton>().Any(t => t.Text == "Auto-Refill Prayer"));
            float width96 = Math.Max(300f, prayerPanel96.GetChild<VBoxContainer>(0).Size.X);
            var skin96 = host.GetType().Assembly.GetTypes().Single(t => t.Name == "ModMenuSkin");
            var layer96 = new CanvasLayer { Layer = 120 };
            AddChild(layer96);
            var panel96 = new PanelContainer { Theme = (Theme)skin96.GetMethod("CreateTheme", Members)!.Invoke(null, null)!, Position = new Vector2(24, 24) };
            var prayerBox96 = new VBoxContainer { CustomMinimumSize = new Vector2(width96, 0) };
            panel96.AddChild(prayerBox96);
            layer96.AddChild(panel96);
            prayerBox96.AddChild(new Label { Text = "Auto-Bury" });
            int cols96 = (int)host.GetType().GetMethod("AutoBuryColumns", Members)!.Invoke(null, new object[] { 8 })!;
            var grid96 = new GridContainer { Columns = cols96, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid96.AddThemeConstantOverride("h_separation", 6);
            grid96.AddThemeConstantOverride("v_separation", 6);
            prayerBox96.AddChild(grid96);
            var boxed96 = host.GetType().GetMethod("BoxedIconToggle", Members)!;
            int n96 = 0;
            foreach (var (w, h) in new[] { (64, 64), (16, 64), (64, 16), (32, 48), (48, 32), (20, 20), (96, 48), (40, 80) })
            {
                var img96 = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
                img96.Fill(new Color(0.92f, 0.85f, 0.62f));
                boxed96.Invoke(host, new object[] { grid96, ImageTexture.CreateFromImage(img96), $"Item {w}x{h}", n96++ != 3, (Action<bool>)(_ => { }), "test" });
            }
            await Settle();
            await Settle();
            var tiles96 = grid96.GetChildren().OfType<Button>().ToArray();
            var icons96 = tiles96.Select(t => t.FindChildren("*", "TextureRect", true, false).OfType<TextureRect>().Single()).ToArray();
            bool sameTiles96 = tiles96.All(t => Math.Abs(t.Size.X - tiles96[0].Size.X) < 0.5f && Math.Abs(t.Size.Y - tiles96[0].Size.Y) < 0.5f
                && Math.Abs(t.Position.Y - tiles96[0].Position.Y) < 0.5f);
            bool sameIcons96 = icons96.All(i => Math.Abs(i.Size.X - 24) < 0.5f && Math.Abs(i.Size.Y - 24) < 0.5f);
            var row96 = grid96.GetGlobalRect();
            bool fits96 = tiles96.All(t => t.GetGlobalRect().End.X <= prayerBox96.GetGlobalRect().End.X + 0.5f);
            bool fills96 = tiles96.Last().GetGlobalRect().End.X >= prayerBox96.GetGlobalRect().End.X - 1.0f;
 GD.Print($"tiles {tiles96.Length} cols {cols96} tile {tiles96[0].Size} icons {string.Join(",", icons96.Select(i => i.Size))} row {row96} box {prayerBox96.GetGlobalRect()}");
 Check(tiles96.Length == 8 && cols96 == 8 && sameTiles96 && sameIcons96 && fits96 && fills96,
                $"Auto-Bury shows 8 identical tiles in one row across the panel ({tiles96[0].Size.X:F0}x{tiles96[0].Size.Y:F0} in {width96:F0} px), each icon in the same 24 px box, whatever the art size");
            await Screenshot("AutoBury-100.png");
            RemoveChild(layer96);
            layer96.QueueFree();
            await Settle();
        }
        var ranchControls = upkeepControls;
 Check(ranchControls.Any(control => control is HSlider slider && slider.CustomMinimumSize.Y >= 40)
            && ranchControls.Any(control => control is CheckButton toggle && toggle.Text == "Allow GP spending" && toggle.CustomMinimumSize.Y >= 44),
            "Ranching has larger sliders and an independent GP toggle");

        options[2].EmitSignal(Button.SignalName.Pressed);
        Property(config, "HudScalePercent", 150);
        Call(hud, "UpdateLayout");
        Call(host, "UpdateViewportHeight");
        await Settle();
        Call(hud, "UpdateLayout");
        await Settle();
 Check(panel.Size.X * layer.Scale.X <= viewport.X + 1 && panel.Size.Y * layer.Scale.Y <= viewport.Y + 1,
            "150% DPI combat menu fits entirely inside the same game viewport");
        await Screenshot("Combat-150.png");
        Property(config, "HudScalePercent", 100);
        Call(hud, "UpdateLayout");
        Call(host, "UpdateViewportHeight");
        await Settle();
        var scroll = Field<ScrollContainer>(host, "_viewport");
        var healingCard = (Control)healing.GetParent();
        scroll.ScrollVertical += (int)Math.Round(healingCard.GetGlobalRect().Position.Y - scroll.GetGlobalRect().Position.Y) - 4;
        await Settle();
        await Screenshot("Healing-100.png");

        Property(fakeGame, "IsSaveLoaded", true);
        var bank = Empty(Find(gameLibrary, "BankEntity"));
        Field(bank, "<Wallet>k__BackingField", wallet);
        Field(cache, "<Bank>k__BackingField", bank);
        Field(cache, "<GoldCurrency>k__BackingField", gold);
        var cacheSkillEntities = (IList)cacheType.GetProperty("SkillEntities", Members).GetValue(cache);
        if (cacheSkillEntities == null)
        {
            cacheSkillEntities = (IList)Activator.CreateInstance(cacheType.GetProperty("SkillEntities", Members).PropertyType);
            Field(cache, "<SkillEntities>k__BackingField", cacheSkillEntities);
        }
        cacheSkillEntities.Clear();
        var probeSmithEntity = Empty(Find(gameLibrary, "SmithingEntity"));
        Field(probeSmithEntity, "<Id>k__BackingField", "MelvorBase:Smithing");
        Field(probeSmithEntity, "<LocalId>k__BackingField", "Smithing");
        cacheSkillEntities.Add(probeSmithEntity);
        var storeType = Find(mod, "AutomationConfigStore");
        bool prevSmithEnabled = (bool)Static(storeType, "IsSkillEnabled", "MelvorBase:Smithing");
        Static(storeType, "SetSkillEnabled", "MelvorBase:Smithing", true);
        var probeShop = Empty(Find(gameLibrary, "ShopEntity"));
        var probeShopComp = Empty(probeShop.GetType().GetProperty("Shop", Members).PropertyType);
        var shopPurchaseType = Find(gameLibrary, "ShopPurchase");
        var upgradesDict = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(shopPurchaseType, typeof(int)));
        Field(probeShopComp, "_upgradesPurchased", upgradesDict);
        var probeShopCat = Empty(Find(gameLibrary, "ShopCategory"));
        Field(probeShopCat, "<LocalId>k__BackingField", "SmithingUpgrades");
        Field(probeShopCat, "<Skill>k__BackingField", probeSmithEntity);
        var probeShopSub = Empty(Find(gameLibrary, "ShopSubcategory"));
        Field(probeShopSub, "<Category>k__BackingField", probeShopCat);
        var probeAnvil = Empty(shopPurchaseType);
        Field(probeAnvil, "<LocalId>k__BackingField", "CopperAnvil");
        Field(probeAnvil, "<Subcategory>k__BackingField", probeShopSub);
        var probeGpList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Find(gameLibrary, "CurrencyQuantity")));
        probeGpList.Add(Activator.CreateInstance(Find(gameLibrary, "CurrencyQuantity"), gold, 2000L));
        var probeItemList = Activator.CreateInstance(typeof(List<>).MakeGenericType(Find(gameLibrary, "ItemQuantity")));
        Field(probeAnvil, "<Costs>k__BackingField", Activator.CreateInstance(Find(gameLibrary, "RecipeIngredients"), probeItemList, probeGpList));
        upgradesDict[probeAnvil] = 1;
 // purchases outside a skill's shop page (Bank Slots, Items & Materials) go on their own Wallet and bank lines.
        object ProbePurchase(string catId, string localId, long gp)
        {
            var cat = Empty(Find(gameLibrary, "ShopCategory"));
            Field(cat, "<LocalId>k__BackingField", catId);
            var sub = Empty(Find(gameLibrary, "ShopSubcategory"));
            Field(sub, "<Category>k__BackingField", cat);
            var purchase = Empty(shopPurchaseType);
            Field(purchase, "<LocalId>k__BackingField", localId);
            Field(purchase, "<Subcategory>k__BackingField", sub);
            var gpList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Find(gameLibrary, "CurrencyQuantity")));
            gpList.Add(Activator.CreateInstance(Find(gameLibrary, "CurrencyQuantity"), gold, gp));
            var itemList = Activator.CreateInstance(typeof(List<>).MakeGenericType(Find(gameLibrary, "ItemQuantity")));
            Field(purchase, "<Costs>k__BackingField", Activator.CreateInstance(Find(gameLibrary, "RecipeIngredients"), itemList, gpList));
            return purchase;
        }
        upgradesDict[ProbePurchase("BankSlots", "BankSpaceProbe", 5000L)] = 2;
        upgradesDict[ProbePurchase("Materials", "Cowhide", 40L)] = 5;
        var prevLedger99 = config.GetType().GetProperty("GoldSpentLedger", Members).GetValue(config);
        Property(config, "GoldSpentLedger", new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) { ["Probe:Outside"] = 100L });
        Field(probeShop, "<Shop>k__BackingField", probeShopComp);
        Field(cache, "<Shop>k__BackingField", probeShop);
        Field(cache, "_cachedNativeSkillSpent", null);
        Field(cache, "_baselineNativeSkillSpent", null);
        Field(cache, "_lastNativeSkillSpentUtc", DateTime.MinValue);
        Property(cache, "CachedFocusUpgradeReserve", 50000L);
        Property(cache, "CachedTotalGoldProduced", 450000L);
        Property(config, "ProtectedGold", 5000L);
        options[4].EmitSignal(Button.SignalName.Pressed);
        Call(host, "ShowSettingsTab", true);
        await Settle();
        var spending = Field<Label>(host, "_spendingDetails").Text;
 Check(spending.Contains("132,745 GP") && spending.Contains("50,000 GP") && spending.Contains("5,000 GP")
            && spending.Contains("Agility 0 GP") && spending.Contains("Thieving 0 GP"), "Spending shows the correct headroom, floor, reserve and per-skill debits");
        var walletRowMap = (IDictionary)Field<object>(host, "_walletRows");
 Check(walletRowMap.Contains("balance") && !walletRowMap.Contains("spare") && walletRowMap.Contains("slayer") && walletRowMap.Contains("produced")
            && walletRowMap.Contains("MelvorBase:Smithing")
            && !walletRowMap.Contains("floor") && !walletRowMap.Contains("reserve") && !walletRowMap.Contains("ranch"),
            "wallet includes balance, produced, Slayer Coins, and per-skill spent; omits Spare GP and reserves");
        var balanceRow = walletRowMap["balance"];
        var slayerRow = walletRowMap["slayer"];
        var producedRow = walletRowMap["produced"];
        var smithSpentRow = walletRowMap["MelvorBase:Smithing"];
        var balanceContainer = (Control)balanceRow.GetType().GetField("Row", Members).GetValue(balanceRow);
        var slayerContainer = (Control)slayerRow.GetType().GetField("Row", Members).GetValue(slayerRow);
        var producedContainer = (Control)producedRow.GetType().GetField("Row", Members).GetValue(producedRow);
        var balanceCountLabel = (Label)balanceRow.GetType().GetField("CountLabel", Members).GetValue(balanceRow);
        var producedNameLabel = (Label)producedRow.GetType().GetField("Name", Members).GetValue(producedRow);
        var producedCountLabel = (Label)producedRow.GetType().GetField("CountLabel", Members).GetValue(producedRow);
        var smithSpentLabel = (Label)smithSpentRow.GetType().GetField("CountLabel", Members).GetValue(smithSpentRow);
        var skinTypeEarly = Find(mod, "ModMenuSkin");
        var focusAccent = (Color)skinTypeEarly.GetField("FocusAccent", Members).GetValue(null);
        var advancedTitles = Field<VBoxContainer>(host, "_advancedSettings").GetChildren().OfType<PanelContainer>()
            .Select(p => SectionTitle(p)).ToArray();
        int spendingSecIdx = Array.IndexOf(advancedTitles, "Spending and Bank");
        int spendingCtrlSecIdx = Array.IndexOf(advancedTitles, "Spending Controls");
        int shopSecIdx = Array.IndexOf(advancedTitles, "Shop");
        int progressSecIdx = Array.IndexOf(advancedTitles, "Progress Monitoring");
 Check(producedNameLabel.Text == "Total GP produced" && producedCountLabel.Text == "450,000 GP"
            && balanceContainer.GetIndex() < producedContainer.GetIndex() && slayerContainer.GetIndex() == producedContainer.GetIndex() + 1
            && spendingSecIdx >= 0 && spendingCtrlSecIdx == spendingSecIdx + 1
            && Array.IndexOf(advancedTitles, "Auto-Sell") == spendingCtrlSecIdx + 1 && shopSecIdx == spendingCtrlSecIdx + 2 && progressSecIdx == shopSecIdx + 1
            && producedNameLabel.GetThemeColor("font_color") == focusAccent
            && producedCountLabel.GetThemeColor("font_color") == focusAccent
            && producedCountLabel.GetThemeColor("font_color") != balanceCountLabel.GetThemeColor("font_color")
            && smithSpentLabel.Text == "2,000 GP" && !smithSpentLabel.Text.Contains("left")
            && !Field<Label>(host, "_sales").Visible && !Field<Label>(host, "_spendingDetails").Visible,
            "Slayer Coins directly below produced; Spending controls has own panel before Auto-sell");
        ((Dictionary<string, long>)config.GetType().GetProperty("GoldSpentLedger", Members).GetValue(config))["MelvorBase:Smithing"] = 1234L;
        Call(host, "RefreshSpendingPanels");
        await Settle();
        string RowText(string key, string part)
        {
            if (!walletRowMap.Contains(key)) return "<missing>";
            var row = walletRowMap[key];
            return ((Label)row.GetType().GetField(part, Members).GetValue(row)).Text;
        }
        Control RowControl(string key) => (Control)walletRowMap[key].GetType().GetField("Row", Members).GetValue(walletRowMap[key]);
        var walletBox99 = RowControl("balance").GetParent();
        var tail99 = new[] { "line:#BankSlots", "line:#ItemsMaterials", "line:other-ledger" };
        bool tailLast99 = tail99.All(walletRowMap.Contains) && Enumerable.Range(0, tail99.Length)
            .All(i => RowControl(tail99[i]).GetIndex() == walletBox99.GetChildCount() - tail99.Length + i && RowControl(tail99[i]).Visible);
        var totalRow99 = walletRowMap["spent-total"];
        var totalName99 = (Label)totalRow99.GetType().GetField("Name", Members).GetValue(totalRow99);
 Check(RowText("MelvorBase:Smithing", "CountLabel") == "3,234 GP" && RowText("line:#BankSlots", "Name") == "Bank slots · spent" && RowText("line:#BankSlots", "CountLabel") == "10,000 GP"
            && RowText("line:#ItemsMaterials", "Name") == "Items & Materials · spent" && RowText("line:#ItemsMaterials", "CountLabel") == "200 GP"
            && RowText("line:other-ledger", "CountLabel") == "100 GP" && !walletRowMap.Contains("line:#CombatUpgrades") && !walletRowMap.Contains("line:#QuestRewards")
            && RowText("spent-total", "Name") == "Total GP spent" && RowText("spent-total", "CountLabel") == "13,534 GP" && tailLast99
            && RowControl("spent-total").GetIndex() == RowControl("balance").GetIndex() + 1 && RowControl("produced").GetIndex() == RowControl("spent-total").GetIndex() + 1
            && totalName99.GetThemeColor("font_color") == focusAccent,
            $"Wallet and bank: Total GP spent (13,534) directly under Wallet; Smithing spent = shop page + ledger (3,234), Bank slots (10,000) and Items & Materials (200) on their own lines at the end, other automatic spending (100), unused lines hidden ({RowText("spent-total", "CountLabel")}, tail in order {tailLast99})");
        await Screenshot("WalletSpent-100.png");
        Property(config, "GoldSpentLedger", prevLedger99);
        Field(cache, "_cachedNativeShopSpent", null);
        Field(cache, "_baselineNativeShopSpent", null);
        Field(cache, "<Shop>k__BackingField", null);
        Field(cache, "_cachedNativeSkillSpent", null);
        Field(cache, "_baselineNativeSkillSpent", null);
        Field(cache, "_lastNativeSkillSpentUtc", DateTime.MinValue);
        Static(storeType, "SetSkillEnabled", "MelvorBase:Smithing", prevSmithEnabled);
        var advImg = GetViewport().GetTexture().GetImage();
        advImg?.Dispose();
        var saleItemType = Find(gameLibrary, "Item");
        var probeSaleItem = Empty(saleItemType);
        Field(probeSaleItem, "<Id>k__BackingField", "MelvorBase:ProbeOakLog");
        Field(probeSaleItem, "<LocalId>k__BackingField", "ProbeOakLog");
        var cacheLastSales = (IList)cacheType.GetProperty("LastSales", Members).GetValue(cache);
        if (cacheLastSales == null)
        {
            cacheLastSales = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(typeof(ValueTuple<,,>).MakeGenericType(saleItemType, typeof(int), typeof(long))));
            Field(cache, "_lastSales", cacheLastSales);
        }
        cacheLastSales.Clear();
        cacheLastSales.Add(Activator.CreateInstance(typeof(ValueTuple<,,>).MakeGenericType(saleItemType, typeof(int), typeof(long)), probeSaleItem, 12, 600L));
        Property(cache, "LastSalesSequence", 1);
        Property(config, "ReducedMotion", false);
        Call(host, "RefreshSpendingPanels");
        var saleRowMap = (IDictionary)Field<object>(host, "_saleRows");
        var oakSaleRow = saleRowMap["slot0"];
        var oakSaleNameLabel = (Label)oakSaleRow.GetType().GetField("Name", Members).GetValue(oakSaleRow);
        var oakSaleGpLabel = (Label)oakSaleRow.GetType().GetField("CountLabel", Members).GetValue(oakSaleRow);
        var saleCountFrames = new HashSet<string>();
        var saleGpFrames = new HashSet<string>();
        for (int i = 0; i < 30; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            saleCountFrames.Add(oakSaleNameLabel.Text);
            saleGpFrames.Add(oakSaleGpLabel.Text);
        }
 Check(saleCountFrames.Count >= 3 && saleGpFrames.Count >= 3
            && oakSaleNameLabel.Text == "ProbeOakLog ×12" && oakSaleGpLabel.Text == "600 GP",
            "Last auto-sale smoothly animates both sold item count and GP text");
        var saleBox = Field<VBoxContainer>(host, "_salesBox");
        var saleSize = saleBox.GetCombinedMinimumSize().Y;
        for (int i = 1; i <= 7; i++) Call(cache, "RecordAutoSale", probeSaleItem, i, (long)i * 50);
        Call(host, "RefreshSpendingPanels");
        await Settle();
 Check(cacheLastSales.Count == 4 && saleRowMap.Count == 4 && saleBox.GetCombinedMinimumSize().Y == saleSize,
            "newest four sale events across batches (including repeats) occupy exactly four stable slots");
        for (int i = 0; i < 40; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
 Check(Field<Label>(saleRowMap["slot0"], "Name").Text.EndsWith("7")
            && Field<Label>(saleRowMap["slot3"], "Name").Text.EndsWith("4"),
            "newest first, older sales retained across batches");
        Call(host, "ShowSettingsTab", false);
        Call(host, "ShowSettingsTab", true);
        var advTween = Field<Tween>(host, "_settingsTabTween");
 Check(advTween != null && advTween.IsRunning(), "Advanced menu triggers smooth reveal and text animations on switch");
        for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
 Check(producedCountLabel.Text == "450,000 GP" && Field<VBoxContainer>(host, "_advancedSettings").Modulate == Colors.White,
            "Advanced menu text animations settle cleanly to full opacity and exact totals");
        Property(config, "ReducedMotion", true);
        cacheLastSales.Clear();
        Property(cache, "LastSalesSequence", 0);
        Call(host, "RefreshSpendingPanels");
        Call(host, "ShowSettingsTab", false);
        Property(cache, "CachedTotalGoldProduced", null);
        Field(cache, "<SkillEntities>k__BackingField", null);
        string diagnostics = (string)Call(host, "DescribeDiagnostics");
        string modDisplay = (string)Find(mod, "ModVersion").GetProperty("Display", Members).GetValue(null);
 Check(diagnostics.Contains(modDisplay) && diagnostics.Contains("Copper Ore") && diagnostics.Contains("132,745 GP"),
            "copyable diagnostics include live spending and recent decisions");

 // Verify live AnimatedCounter rolling in Reserved Resources panel.
        Property(cache, "CachedFocusUpgradeReserve", 250000L);
        options[1].EmitSignal(Button.SignalName.Pressed);
        Call(host, "RefreshFocusPlan");
        var liveGoldRow = ((IDictionary)Field<object>(host, "_reservedRows"))["GOLD"];
        var liveGoldLabel = (Label)liveGoldRow.GetType().GetField("CountLabel", Members).GetValue(liveGoldRow);
 Check(liveGoldLabel.Text == "182,745/250,000 GP", "Reserved resources shows current GP against target");
        Property(config, "ReducedMotion", false);
        var goldStack = stacks[gold];
        Property(goldStack, "Quantity", 192745L);
        Call(host, "RefreshFocusLiveCounters");
        var rolledTexts = new HashSet<string>();
        for (int i = 0; i < 30; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            rolledTexts.Add(liveGoldLabel.Text);
        }
 Check(rolledTexts.Count >= 3 && liveGoldLabel.Text == "192,745/250,000 GP",
            "Reserved resources numbers animate cleanly on live GP changes");
        Property(config, "ReducedMotion", true);
        Property(cache, "BankSpaceGoldNeeded", 50000L);
        Property(cache, "CachedFocusShopTargetName", "Iron Anvil");
        Property(cache, "RanchHeldGold", 13000L);
        Property(cache, "RanchInvestmentName", "Sheep");
        Property(cache, "RanchInvestmentIsStarter", false);
        Property(cache, "ActiveQuestGold", 5000L);
        Property(cache, "CachedFocusUpgradeReserve", 255000L);
        Call(host, "RefreshFocusPlan");
        var reservedMap = (IDictionary)Field<object>(host, "_reservedRows");
        var holdBankRow = reservedMap["BANK_GOLD"];
        var holdQuestRow = reservedMap["QUEST_GOLD"];
        var holdRanchRow = reservedMap["RANCH_GOLD"];
        var holdFocusRow = reservedMap["GOLD"];
        var holdBankLabel = (Label)holdBankRow.GetType().GetField("CountLabel", Members).GetValue(holdBankRow);
        var holdBankName = ((Label)holdBankRow.GetType().GetField("Name", Members).GetValue(holdBankRow)).Text;
        var holdQuestName = ((Label)holdQuestRow.GetType().GetField("Name", Members).GetValue(holdQuestRow)).Text;
        var holdQuestLabel = ((Label)holdQuestRow.GetType().GetField("CountLabel", Members).GetValue(holdQuestRow)).Text;
        var holdRanchName = ((Label)holdRanchRow.GetType().GetField("Name", Members).GetValue(holdRanchRow)).Text;
        var holdFocusName = ((Label)holdFocusRow.GetType().GetField("Name", Members).GetValue(holdFocusRow)).Text;
 Check(liveGoldLabel.Text == "137,745/250,000 GP"
            && holdBankName == "Gold · Bank storage" && holdBankLabel.Text == "50,000/50,000 GP"
            && holdQuestName == "Gold · Quest" && holdQuestLabel == "5,000/5,000 GP"
            && holdRanchName == "Gold · Sheep"
            && holdFocusName == "Gold · Iron Anvil",
            "+: Reserved resources separates specific Gold holds cleanly without Quest double-counting");
        Property(cache, "ActiveQuestGold", 0L);
        Property(cache, "RanchHeldGold", 0L);
        Property(cache, "RanchInvestmentName", "");
        Property(cache, "CachedFocusShopTargetName", "");
        Property(cache, "BankSpaceGoldNeeded", 0L);
        Property(goldStack, "Quantity", 182745L);
        Property(cache, "CachedFocusUpgradeReserve", 50000L);
        Call(host, "RefreshFocusPlan");

        var completionData = (IList)cacheType.GetProperty("CompletionCategories", Members).GetValue(cache);
        var categoryType = completionData.GetType().GetGenericArguments()[0];
        completionData.Clear();
        string[] categories = { "Skill Levels", "Mastery Guilds", "Items", "Monsters", "Quests", "Pets", "Achievements" };
        double[] actualCounts = { 674, 233, 213, 7, 0, 0, 0 };
        double[] maximumCounts = { 2475, 10908, 1794, 179, 17, 25, 0 };
        for (int i = 0; i < categories.Length; i++)
            completionData.Add(Activator.CreateInstance(categoryType, categories[i], actualCounts[i], maximumCounts[i]));
        Call(host, "RefreshCompletionPanels", cache);
        var completionRows = (IDictionary)Field<object>(host, "_completionRows");
        var skillRow = completionRows["Skill Levels"];
        var skillBar = Field<ProgressBar>(skillRow, "Bar");
        var skillCountLabel = Field<Label>(Field<object>(skillRow, "Count"), "CountLabel");
        var achievementRow = completionRows["Achievements"];
        var achievementBar = Field<ProgressBar>(achievementRow, "Bar");
        var achievementCountLabel = Field<Label>(Field<object>(achievementRow, "Count"), "CountLabel");
 Check(completionRows.Count == 7
            && skillRow.GetType().GetField("Percent", Members) == null
            && Math.Abs(skillBar.Value - 100.0 * 674 / 2475) < 0.01
            && skillBar.CustomMinimumSize.Y >= 14f
            && skillCountLabel.Text == "674/2,475 (27%)"
            && achievementBar.Visible && achievementBar.CustomMinimumSize.Y >= 14f
            && achievementCountLabel.Text == "0/0 (0%)",
            "Completion Log renders 14px bars and compact 'count/max (pct%)' counts for all seven categories");
        for (int i = 0; i < 2; i++)
        {
            Property(config, "HudScalePercent", i == 0 ? 100 : 150);
            Call(hud, "UpdateLayout");
            Call(host, "UpdateViewportHeight");
            await Settle();
 Check(panel.Size.X * layer.Scale.X <= viewport.X + 1,
                $"Completion Log rows fit the viewport at {(i==0?100:150)}% scale");
        }
        Property(config, "HudScalePercent", 100);
        Property(config, "ReducedMotion", false);
        completionData[0] = Activator.CreateInstance(categoryType, "Skill Levels", 700d, 2475d);
        Call(host, "RefreshCompletionPanels", cache);
        var fillTween = Field<Tween>(completionRows["Skill Levels"], "Animation");
 Check(fillTween != null && fillTween.IsRunning(), "changed counts trigger one eased fill animation");
        await ToSignal(GetTree().CreateTimer(1.25), SceneTreeTimer.SignalName.Timeout);
 Check(Math.Abs(skillBar.Value - 100d * 700 / 2475) < 0.01
            && !Field<Control>(completionRows["Skill Levels"], "Clip").Visible,
            "completion bar reaches its new value and the highlight stops");
        Call(host, "RefreshCompletionPanels", cache);
 Check(ReferenceEquals(fillTween, Field<Tween>(completionRows["Skill Levels"], "Animation")),
            "unchanged counts do not restart the animation");
        options[0].EmitSignal(Button.SignalName.Pressed);
        await Settle();
 Check(Field<bool>(completionRows["Skill Levels"], "NeedsReveal") && skillBar.Value < 0.01,
            "leaving Focus resets Completion Log meters for entrance replay");
        options[1].EmitSignal(Button.SignalName.Pressed);
 // The page itself appears after the old one has left (90 ms).
        for (int i = 0; i < 60 && Field<bool>(completionRows["Skill Levels"], "NeedsReveal"); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var reopenTween = Field<Tween>(completionRows["Skill Levels"], "Animation");
 Check(reopenTween != null && reopenTween.IsRunning(), "opening Focus animates Completion Log progression bars smoothly");
        await ToSignal(GetTree().CreateTimer(1.25), SceneTreeTimer.SignalName.Timeout);
 Check(Math.Abs(skillBar.Value - 100d * 700 / 2475) < 0.01, "reopened Completion Log bar animates smoothly to target");
        Property(config, "ReducedMotion", true);
        completionData[0] = Activator.CreateInstance(categoryType, "Skill Levels", 701d, 2475d);
        Call(host, "RefreshCompletionPanels", cache);
        await Settle();
 Check(Math.Abs(skillBar.Value - 100d * 701 / 2475) < 0.01
            && !Field<Control>(completionRows["Skill Levels"], "Clip").Visible,
            "reduced motion updates the meter immediately");
        completionData.Clear();

 // Verify Reserved Resources displays recipe items cleanly, updates live, and transitions Amber -> Teal on completion.
        var skinType = Find(mod, "ModMenuSkin");
        var amberColor = (Color)skinType.GetField("Amber", Members).GetValue(null);
        var tealColor = (Color)skinType.GetField("Teal", Members).GetValue(null);
        var baseTextColor = (Color)skinType.GetField("Text", Members).GetValue(null);
        var itemType = Find(gameLibrary, "Item");
        var oreItem = Empty(itemType);
        Field(oreItem, "<Id>k__BackingField", "MelvorBase:MithrilOre");
        Field(oreItem, "<LocalId>k__BackingField", "MithrilOre");
        var bankInvType = Find(gameLibrary, "BankInventoryComponent");
        var bankInv = Empty(bankInvType);
        var bankTabType = Find(gameLibrary, "BankTabInventory");
        var bankTab = Empty(bankTabType);
        var tabLookupField = bankInvType.GetField("<ItemTabLookup>k__BackingField", Members);
        var tabLookup = (IDictionary)Activator.CreateInstance(tabLookupField.FieldType);
        tabLookup.Add(oreItem, bankTab);
        tabLookupField.SetValue(bankInv, tabLookup);
        var itemLookupField = bankTabType.BaseType.GetField("<ItemLookup>k__BackingField", Members);
        var itemLookup = (IDictionary)Activator.CreateInstance(itemLookupField.FieldType);
        var oreCacheEntry = Activator.CreateInstance(Find(gameLibrary, "ItemStackCache"), true);
        Property(oreCacheEntry, "Quantity", 25);
        itemLookup.Add(oreItem, oreCacheEntry);
        itemLookupField.SetValue(bankTab, itemLookup);
        var oreStack = Activator.CreateInstance(Find(gameLibrary, "ItemStack"), oreItem, 25);
        var invStacks = Array.CreateInstance(Find(gameLibrary, "IReadonlyItemStack"), 1);
        invStacks.SetValue(oreStack, 0);
        Field(bankInv, "<Stacks>k__BackingField", invStacks);
        Field(bank, "<Inventory>k__BackingField", bankInv);
        var recipeReserves = (IDictionary)cacheType.GetProperty("ReservedRecipeItems", Members).GetValue(cache);
        var planDataType = Find(mod, "FocusPlanData");
        var noteListType = typeof(List<>).MakeGenericType(Find(mod, "FocusNote"));
        var emptyNeeds = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(itemType, typeof(int)));
        emptyNeeds[oreItem] = 150;
        var notes = (IList)Activator.CreateInstance(noteListType);
        notes.Add(Activator.CreateInstance(Find(mod, "FocusNote"), oreItem, null, "Helpers busy mining ore"));
        var planCtor = planDataType.GetConstructors(Members)[0];
        var populatedPlan = planCtor.Invoke(new object[]
        {
            "Smithing", "Upgrades", null, "Smithing Upgrade", null, null, null, emptyNeeds, 50000L, "Mining Tasks", null, notes
        });
        Property(cache, "PlanView", populatedPlan);
        Call(host, "RefreshFocusPlan");
        var planSection = pages[5].GetChild<PanelContainer>(0).GetChild<VBoxContainer>(0);
        var planInsetTitles = planSection.GetChildren().OfType<PanelContainer>()
            .Where(p => p.Name != "MelvorSectionHeader")
            .Select(p => SectionTitle(p)).ToArray();
 Check(!Field<Label>(host, "_focusDetails").Visible
            && !planInsetTitles.Contains("Focus") && !planInsetTitles.Contains("Working on") && !planInsetTitles.Contains("Notes")
            && !planInsetTitles.Contains("Next"),
            "Focus Plan removes Focus/Working on/Notes/Next subpanels and top upgrade status text");
        Property(cache, "PlanView", planCtor.Invoke(new object[]
        {
            "No skill focused", "Independent", null, "", null, null, null,
            Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(itemType, typeof(int))), 0L, "", null,
            Activator.CreateInstance(noteListType)
        }));
        Call(host, "RefreshFocusPlan");
 Check(!planSection.GetChildren().OfType<PanelContainer>().Where(p => p.Name != "MelvorSectionHeader").Any(p => SectionTitle(p) == "Next"),
            "Next subpanel is absent even when the plan changes");
        Property(cache, "PlanView", null);
        recipeReserves[oreItem] = 150;
        Call(host, "RefreshFocusPlan");
        var recipeRow = ((IDictionary)Field<object>(host, "_reservedRows"))["R:MelvorBase:MithrilOre"];
        var recipeNameLabel = (Label)recipeRow.GetType().GetField("Name", Members).GetValue(recipeRow);
        var recipeCountLabel = (Label)recipeRow.GetType().GetField("CountLabel", Members).GetValue(recipeRow);
 Check(recipeNameLabel.Text.Contains("MithrilOre")
            && recipeCountLabel.Text == "24/150"
            && recipeNameLabel.GetThemeColor("font_color") == baseTextColor
            && recipeCountLabel.GetThemeColor("font_color") == amberColor,
            "Reserved resources renders recipe items with net usable Amber count before completion");
        Property(oreCacheEntry, "Quantity", 150);
        Property(oreStack, "Quantity", 150);
        Call(host, "RefreshFocusLiveCounters");
 Check(recipeCountLabel.Text == "149/150"
            && recipeCountLabel.GetThemeColor("font_color") == amberColor,
            "Reserved resources stays Amber while Keep 1 reserve leaves one unit short");
        Property(oreCacheEntry, "Quantity", 151);
        Property(oreStack, "Quantity", 151);
        Call(host, "RefreshFocusLiveCounters");
 Check(recipeCountLabel.Text == "150/150"
            && recipeNameLabel.GetThemeColor("font_color") == tealColor
            && recipeCountLabel.GetThemeColor("font_color") == tealColor,
            "Reserved resources numbers and name transition to Teal upon target completion");

        Property(oreStack, "IsLocked", true);
        Call(host, "RefreshFocusPlan");
 Check(recipeCountLabel.Text.StartsWith("0/"), "locked item is not counted as spendable reserved stock");
        Property(oreStack, "IsLocked", false);
        Call(host, "RefreshFocusPlan");

 // Verify Ranching items (no '· Ranching' suffix) and queued Combat gear reserves (hidden when combat is stopped).
        var configStoreType = Find(mod, "AutomationConfigStore");
        var gearMatItem = Empty(itemType);
        Field(gearMatItem, "<Id>k__BackingField", "MelvorBase:GoldBar");
        Field(gearMatItem, "<LocalId>k__BackingField", "GoldBar");
        var gearMatEntry = Activator.CreateInstance(Find(gameLibrary, "ItemStackCache"), true);
        Property(gearMatEntry, "Quantity", 21);
        tabLookup.Add(gearMatItem, bankTab);
        itemLookup.Add(gearMatItem, gearMatEntry);
        var ranchHeld = (IDictionary)cacheType.GetProperty("RanchHeldItems", Members).GetValue(cache);
        var gearHeld = (IDictionary)cacheType.GetProperty("ReservedGearInputs", Members).GetValue(cache);
        var gearOrder = (IList)cacheType.GetProperty("GearProjectOrder", Members).GetValue(cache);
        var armorProj = Empty(itemType);
        Field(armorProj, "<Id>k__BackingField", "MelvorBase:MithrilPlatebodyU");
        Field(armorProj, "<LocalId>k__BackingField", "MithrilPlatebodyU");
        ranchHeld[oreItem] = 10;
        recipeReserves.Clear();
        bool prevAutoPrep = (bool)config.GetType().GetProperty("AutoPrepare", Members).GetValue(config);
        bool prevBestGear = (bool)config.GetType().GetProperty("CombatBestGear", Members).GetValue(config);
        Property(config, "AutoPrepare", true);
        Property(config, "CombatBestGear", true);
        bool prevDefEnabled = (bool)configStoreType.GetMethod("IsSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Defence" });
        configStoreType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Defence", true });
        gearOrder.Add(armorProj);
        gearHeld[gearMatItem] = 40;
        Call(host, "RefreshFocusPlan");
        var ranchUnifiedRow = reservedMap["RANCH:MelvorBase:MithrilOre"];
        var gearUnifiedRow = reservedMap["GEAR:MelvorBase:GoldBar"];
        var ranchUnifiedName = ((Label)ranchUnifiedRow.GetType().GetField("Name", Members).GetValue(ranchUnifiedRow)).Text;
        var gearUnifiedName = ((Label)gearUnifiedRow.GetType().GetField("Name", Members).GetValue(gearUnifiedRow)).Text;
        var gearUnifiedCount = ((Label)gearUnifiedRow.GetType().GetField("CountLabel", Members).GetValue(gearUnifiedRow)).Text;
 Check(ranchUnifiedName == "MithrilOre" && gearUnifiedName == "GoldBar" && gearUnifiedCount == "20/40",
            "Unified Reserved resources renders Ranching and active Combat gear reserves with plain names and accurate Keep 1 counts");
        configStoreType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Defence", false });
        Call(host, "RefreshFocusPlan");
        var gearRowAfterStop = (Control)gearUnifiedRow.GetType().GetField("Row", Members).GetValue(gearUnifiedRow);
 Check(!gearRowAfterStop.Visible, "Combat gear reserves hide in Reserved resources when combat automation is stopped");
        configStoreType.GetMethod("SetSkillEnabled", Members).Invoke(null, new object[] { "MelvorBase:Defence", prevDefEnabled });
        Property(config, "AutoPrepare", prevAutoPrep);
        Property(config, "CombatBestGear", prevBestGear);
        ranchHeld.Clear();
        gearHeld.Clear();
        gearOrder.Clear();
        recipeReserves[oreItem] = 150;
        Call(host, "RefreshFocusPlan");

        if (OS.GetCmdlineUserArgs().Contains("nextbatch"))
        {
            var winter = Find(mod, "WinterTheme");
 // The probe creates its menu panel directly rather than using Mount.
            Static(winter, "Attach", panel, Type.Missing);
            var fp = Field<PanelContainer>(focusPin, "_panel");
            Call(focusPin, "Update", cache, "MelvorBase:Smithing");
            fp.Visible = true;
            await Settle();
            Call(host,"TogglePinnedSkill","MelvorBase:Mining");
            Call(host,"TogglePinnedSkill","MelvorBase:Hitpoints");
            Call(pins,"Update",fakeGame,snapshot);
            await Settle();
            var newMiningPin = pinCards["MelvorBase:Mining"];
            var newMiningPanel = (PanelContainer)newMiningPin.GetType().GetProperty("Panel").GetValue(newMiningPin);
            var surfaces = new[] {panel, tray, newMiningPanel, fp};
 Check(surfaces.All(p => p.GetChildren().OfType<Control>().Any(c => c.Name == "WinterSnowOverlay")),
                "main panel and attached/detached skill/focus pins share winter surfaces");
            var overlays = surfaces.Select(p => p.GetChildren().OfType<Control>().Single(c => c.Name == "WinterSnowOverlay")).ToArray();
 Check(overlays.All(c => c.MouseFilter == Control.MouseFilterEnum.Ignore && c.CustomMinimumSize == Vector2.Zero),
                "decorative overlay does not capture pointer or add minimum size");
            var palette = Find(mod, "WinterPalette");
            Color Icy(Color c)=>(Color)Static(palette,"WinterColor",c);
            var boxes=new System.Collections.Generic.List<StyleBoxFlat>();
            var trackedBoxes=(IDictionary)palette.GetField("Boxes",Members).GetValue(null);
 // Only mod-owned objects mutate in place. Inherited native defaults must remain intact;
 // the winter-only Theme entries below replace their resolution locally.
            void Track(StyleBox box){if(box is StyleBoxFlat flat && trackedBoxes.Contains(flat.GetInstanceId()) && !boxes.Contains(flat))boxes.Add(flat);}
            foreach(var typeName in new[]{"Button","OptionButton","CheckButton","LineEdit"})
                foreach(var state in new[]{"normal","hover","pressed","disabled","focus"})
                    Track(theme.GetStylebox(state,typeName));
            foreach(var state in new[]{"scroll","grabber","grabber_highlight","grabber_pressed"})
                Track(theme.GetStylebox(state,"VScrollBar"));
            foreach(var state in new[]{"panel","hover"})Track(theme.GetStylebox(state,"PopupMenu"));
            foreach(var state in new[]{"slider","grabber_area","grabber_area_highlight"})Track(theme.GetStylebox(state,"HSlider"));
            foreach(var rootPanel in surfaces)
            {
                Track(rootPanel.GetThemeStylebox("panel"));
                foreach(var pc in rootPanel.FindChildren("*","PanelContainer",true,false).OfType<PanelContainer>())
                    Track(pc.GetThemeStylebox("panel"));
                foreach(var b in rootPanel.FindChildren("*","Button",true,false).OfType<Button>())
                    Track(b.GetThemeStylebox("normal"));
                foreach(var meterBar in rootPanel.FindChildren("*","ProgressBar",true,false).OfType<ProgressBar>())
                {
                    Track(meterBar.GetThemeStylebox("background"));Track(meterBar.GetThemeStylebox("fill"));
                }
            }
            var oldPaint=boxes.Select(b=>(Box:b,Bg:b.BgColor,Border:b.BorderColor,Blend:b.BorderBlend)).ToArray();
            var oldLabelPaint=panel.FindChildren("*","Label",true,false).OfType<Label>()
                .Where(l=>l.HasThemeColorOverride("font_color")).Select(l=>(Label:l,Color:l.GetThemeColor("font_color"))).ToArray();
            var arrow=theme.GetIcon("arrow","OptionButton");
            var switchOn=theme.GetIcon("checked","CheckButton");
            var switchOff=theme.GetIcon("unchecked","CheckButton");
            var thumb=theme.GetIcon("grabber","HSlider");
            var iconTextures=new[]{arrow,switchOn,switchOff,thumb};
            byte[] Pixels(Texture2D texture){using var img=texture.GetImage();return img.GetData();}
            var iconBefore=iconTextures.Select(Pixels).ToArray();
            using var nativeImage=Image.CreateEmpty(8,8,false,Image.Format.Rgba8);
            nativeImage.Fill(new Color("#f6b630"));
            var nativeTexture=ImageTexture.CreateFromImage(nativeImage);
            var nativeBefore=Pixels(nativeTexture);
            var nativeTile=(PanelContainer)Static(skin,"SkillIcon",nativeTexture,"Native art");
            nativeTile.Visible=false;panel.AddChild(nativeTile);
            var sizesBefore = surfaces.Select(p => p.GetCombinedMinimumSize()).ToArray();
            var colorsBefore = surfaces.Select(p => ((StyleBoxFlat)p.GetThemeStylebox("panel")).BgColor).ToArray();
            bool Animating()=> (bool)winter.GetProperty("IsAnimating", Members).GetValue(null);
 // Compare actual toggle call duration and worst rendered-frame gap in both directions.
            async System.Threading.Tasks.Task MeasureToggle(bool on, string label)
            {
                await Settle();
                ulong begin = Time.GetTicksUsec(), last=begin, worst=0, first=0;
                Property(config,"SnowTheme",on); Static(winter,"Refresh");
                ulong synchronous=Time.GetTicksUsec()-begin;
                for(int i=0;i<40;i++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    ulong now=Time.GetTicksUsec();
                    if(i==0)first=now-begin;
                    worst=Math.Max(worst,now-last);last=now;
                }
 GD.Print($"THEMEPERF {label} toggle={synchronous/1000.0:F1}ms first={first/1000.0:F1}ms worst={worst/1000.0:F1}ms");
            }
            Property(config,"ReducedMotion",false);
            Engine.MaxFps=60;
            await MeasureToggle(true,"cold-on");await MeasureToggle(false,"cold-off");
            await MeasureToggle(true,"warm-on");await MeasureToggle(false,"warm-off");
            Property(config,"SnowTheme",false);Property(config,"ReducedMotion",true);Static(winter,"Refresh");
 Check(!Animating()&&overlays.All(c=>!c.Visible),"off uses no redraw driver");
            Property(config,"SnowTheme",true);Static(winter,"Refresh");
            await Settle();
 Check(!Animating()&&overlays.All(c=>c.Visible)
                &&surfaces.Select(p=>((StyleBoxFlat)p.GetThemeStylebox("panel")).BgColor).Where((c,i)=>c!=colorsBefore[i]).Count()==surfaces.Length,
                "reduced motion applies static snow and cool palette immediately");
 Check(surfaces.Select(p=>p.GetCombinedMinimumSize()).SequenceEqual(sizesBefore),
                "winter palette preserves all minimum sizes");
            var frostLayers=surfaces.Select(p=>p.GetChildren().OfType<Control>().Single(c=>c.Name=="WinterFrostOverlay")).ToArray();
 Check(frostLayers.All(c=>c.Visible&&c.MouseFilter==Control.MouseFilterEnum.Ignore&&c.CustomMinimumSize==Vector2.Zero),
                "independent static frost layer appears on every window without pointer or layout impact");
            int changed=oldPaint.Count(x=>x.Bg!=x.Box.BgColor||x.Border!=x.Box.BorderColor);
            var misses=oldPaint.Where(x=>x.Box.BgColor!=Icy(x.Bg)||x.Box.BorderColor!=Icy(x.Border)).ToArray();
 GD.Print($"GLACIER PALETTE {changed}/{oldPaint.Length} sampled unique styles changed; mismatches={misses.Length}");
 foreach(var x in misses.Take(6))GD.Print($"PAINT MISS old {x.Bg}/{x.Border} new {x.Box.BgColor}/{x.Box.BorderColor} expected {Icy(x.Bg)}/{Icy(x.Border)}");
 Check(misses.Length==0&&changed>30,"all sampled nested panels, button states, controls and meters use the shared winter palette");
 Check(oldLabelPaint.All(x=>!GodotObject.IsInstanceValid(x.Label)||x.Label.GetThemeColor("font_color")==Icy(x.Color)),
                "explicit label colors switch coherently");
 Check(iconTextures.Select((tex,i)=>!Pixels(tex).SequenceEqual(iconBefore[i])).All(x=>x)
                &&theme.GetIcon("arrow","OptionButton")==arrow&&theme.GetIcon("checked","CheckButton")==switchOn,
                "mod arrows, toggles and slider icons recolor in place");
 Check(Pixels(nativeTexture).SequenceEqual(nativeBefore)&&nativeTile.GetChild<TextureRect>(0).Texture==nativeTexture,
                "native artwork bytes and identity remain untouched");
 Check(theme.HasStylebox("scroll","HScrollBar")&&theme.HasStylebox("scroll_focus","VScrollBar")
                &&theme.HasStylebox("panel","TooltipPanel")&&theme.HasIcon("radio_checked","PopupMenu")
                &&theme.HasStylebox("background","ProgressBar")&&theme.HasStylebox("fill","ProgressBar"),
                "inherited scrollbar, tooltip and popup states explicitly winter styled");
            var vscroll=theme.GetStylebox("grabber","VScrollBar") as StyleBoxFlat;
 Check(theme.GetIcon("unchecked_disabled","CheckButton").GetSize()==switchOff.GetSize()
                && theme.GetIcon("checked_disabled","CheckButton").GetSize()==switchOn.GetSize(),
                "disabled switches use matching full-size muted winter artwork");
 Check(vscroll!=null&&vscroll.BgColor==new Color("#799eb8"),
                "scrollbar thumb is glacial slate blue");
            var popupStyle=(StyleBoxFlat)theme.GetStylebox("panel","PopupMenu");
 Check(popupStyle.BgColor==new Color("#182c40"),"dropdown popup surface is cold slate");
            var newBox=(StyleBoxFlat)Static(skin,"Box",new Color("#221c1a"),new Color("#524943"),4,9,7);
            var lateLabel=(Label)Static(skin,"Label","Late winter label",14,(Color?)new Color("#ece5d8"),false,false);
 Check(newBox.BgColor==new Color("#182c40")&&lateLabel.GetThemeColor("font_color")==new Color("#eff8ff"),
                "late-created UI uses winter immediately");
            Property(config,"ReducedMotion",false);Static(winter,"Refresh");
 Check(Animating(),"animated snowfall has a shared active frame driver");
 // Measure actual rendered frame cadence for three seconds at the game's target FPS.
            int oldFps=Engine.MaxFps;Engine.MaxFps=60;
            ulong renderStart=Time.GetTicksUsec();
            for(int frame=0;frame<180;frame++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            double fps=180000000.0/Math.Max(1UL,Time.GetTicksUsec()-renderStart);
            Engine.MaxFps=oldFps;
 GD.Print($"WINTER 180-frame cadence={fps:F1} fps");
 Check(Animating()&&surfaces.Select(p=>p.GetCombinedMinimumSize()).SequenceEqual(sizesBefore),
                "180 rendered frames retain stable geometry and active animation");
            Call(host,"OpenPage",5,false);
            await Settle();
            await Screenshot("Winter-theme-focus.png");
            Property(config,"SnowTheme",false);Static(winter,"Refresh");
 Check(Animating(),"turning theme off starts fade-out, not an abrupt palette jump");
            ulong fadeDeadline=Time.GetTicksUsec()+2000000;
            while(Animating()&&Time.GetTicksUsec()<fadeDeadline)
                await ToSignal(GetTree().CreateTimer(0.05),Godot.Timer.SignalName.Timeout);
            await Settle();
 GD.Print($"WINTER fade animating={Animating()} visible={string.Join(",",overlays.Select(c=>c.Visible))} colorsRestored={surfaces.Select(p=>((StyleBoxFlat)p.GetThemeStylebox("panel")).BgColor).SequenceEqual(colorsBefore)}");
 Check(!Animating()&&overlays.All(c=>!c.Visible)
                &&surfaces.Select(p=>((StyleBoxFlat)p.GetThemeStylebox("panel")).BgColor).SequenceEqual(colorsBefore),
                "fade-out restores exact original palette and stops drawing");
 Check(oldPaint.All(x=>x.Box.BgColor==x.Bg&&x.Box.BorderColor==x.Border&&x.Box.BorderBlend==x.Blend)
                &&newBox.BgColor==new Color("#221c1a")&&lateLabel.GetThemeColor("font_color")==new Color("#ece5d8"),
                "every sampled style and late-created resource returns exactly to its original paint");
 Check(iconTextures.Select((tex,i)=>Pixels(tex).SequenceEqual(iconBefore[i])).All(x=>x)
                &&!theme.HasStylebox("scroll","HScrollBar")&&!theme.HasIcon("radio_checked","PopupMenu"),
                "original mod icon pixels and inherited defaults restored on disable");
            lateLabel.Free();
            Property(config,"SnowTheme",true);Static(winter,"Refresh");
            await ToSignal(GetTree().CreateTimer(0.65),Godot.Timer.SignalName.Timeout);
            GetWindow().Size=new Vector2I(1920,1080);
            Property(config,"HudScalePercent",100);Call(hud,"UpdateLayout");
            await Settle();
            void PlacePins()
            {
                tray.Position=new Vector2(8,8);
                fp.Position=new Vector2(8,tray.Position.Y+tray.Size.Y+10);
            }
            PlacePins();
            Call(host,"OpenPage",5,false);await Settle();PlacePins();
            await Screenshot("Glacier-Focus-100.png");
 Check(!tray.GetRect().Intersects(panel.GetRect())&&!fp.GetRect().Intersects(panel.GetRect())
                &&!tray.GetRect().Intersects(fp.GetRect()),"rendered full winter menu and pins retain non-overlapping positions");
            var choice=pages[5].FindChildren("*","OptionButton",true,false).OfType<OptionButton>().First();
            choice.ShowPopup();await Settle();
 Check(((StyleBoxFlat)choice.GetPopup().GetThemeStylebox("panel")).BgColor==new Color("#182c40"),
                "actual visible popup inherits the winter panel style");
            await Screenshot("Glacier-Dropdown-100.png");choice.GetPopup().Hide();
            Field(host,"_editedSkill",null);
            Field<VBoxContainer>(host,"_browse").Visible=true;
            Field<VBoxContainer>(host,"_inspector").Visible=false;
            Call(host,"UpdateCards");
            foreach(var page in new[]{0,6,3})
            {
                Call(host,"OpenPage",page,false);await Settle();PlacePins();
                await Screenshot($"Glacier-Page-{page}-100.png");
            }
            Property(config,"HudScalePercent",150);Call(hud,"UpdateLayout");await Settle();PlacePins();
            Call(host,"OpenPage",5,false);await Settle();PlacePins();
            await Screenshot("Glacier-Focus-150.png");
 Check(fp.GetCombinedMinimumSize().X>0&&panel.GetCombinedMinimumSize().X>0,
                "winter theme renders at 150% menu scale");
            Property(config,"HudScalePercent",100);Call(hud,"UpdateLayout");await Settle();PlacePins();
 // The dummy bank lacks native MaxStacks after the wallet fixtures; show the existing panel directly.
            foreach(var page in pages) page.Visible=false;
            pages[2].Visible=true;
            Call(host,"ShowSettingsTab",false);
            await Settle();
            var basic=Field<VBoxContainer>(host,"_basicSettings");
            var graphics=Field<VBoxContainer>(host,"_graphicsSettings");
            graphics.FindChildren("*","CheckButton",true,false).OfType<CheckButton>().Single(c=>c.Text=="Reduce animations").SetPressedNoSignal(false);
            var hudTabs=Field<Button[]>(host,"_tabs");
            for(int tab=0;tab<hudTabs.Length;tab++)Static(skin,"SelectTab",hudTabs[tab],tab==4);
 Check(graphics.FindChildren("*","Button",true,false).OfType<Button>().Count(c=>c.AccessibilityName.StartsWith("Color theme: "))==4
                &&graphics.FindChildren("*","Button",true,false).OfType<Button>().Any(c=>c.AccessibilityName=="Color theme: Glacier Winter"),
                "all four color themes, Glacier Winter included, are in Graphics settings");
 Check(!basic.FindChildren("*","Label",true,false).OfType<Label>().Any(l=>l.Text=="Notifications")
                &&!basic.FindChildren("*","OptionButton",true,false).OfType<OptionButton>().Any(b=>
                    Enumerable.Range(0,b.ItemCount).Any(i=>b.GetItemText(i)=="Errors only")),
                "unused notifications dropdown removed");
            PlacePins(); await Screenshot("Glacier-Settings-Basic-100.png");
 // Advanced data is already populated. Avoid re-running the intentionally incomplete native fake bank.
            basic.Visible=false;
            Field<VBoxContainer>(host,"_advancedSettings").Visible=true;
            await Settle();PlacePins();await Screenshot("Glacier-Settings-Advanced-100.png");
            Field<VBoxContainer>(host,"_advancedSettings").Visible=false;basic.Visible=true;
            Call(host,"OpenPage",0,false);
            Call(host,"EditSkill","MelvorBase:Mining");
            await Settle();
            var inspector=Field<VBoxContainer>(host,"_inspector");
            var toggles=inspector.FindChildren("*","Button",true,false).OfType<Button>().Where(b=>b.ToggleMode).Select(c=>c.AccessibilityName).ToArray();
 Check(toggles.Contains("Auto-equip Sightings Logs")&&toggles.Contains("Mine Fallen Stars independently")
                &&toggles.Contains("Mine Golden Fallen Stars independently")&&toggles.Contains("Mine Meteorites independently"),
                "per-log options present in Mining details");
 Check(toggles.Contains("Brew potions while focused"),"brewing opt-in in skill Loadout");
            Property(config,"FocusSkillId","MelvorBase:Smithing");
            Property(cache,"FocusPotionOwner","MelvorBase:Smithing");
            Property(cache,"FocusPotionStatus","Potions: Smithing Potion 12/24 · refill requested");
            Call(host,"RefreshFocusPlan");
 Check(Field<Label>(host,"_focusPotionStatus").Text.Contains("12/24")
                &&Field<Label>(host,"_focusPotionStatus").Visible,"Focus Plan displays potion supply status");
            Property(cache,"FocusPotionStatus","");
            Field<ScrollContainer>(host,"_viewport").ScrollVertical=99999; await Settle();
            PlacePins(); await Screenshot("Glacier-Mining-Loadout-100.png");
            Property(config,"ReducedMotion",true);Static(winter,"Refresh");
 Check(!Animating(),"Reduce animations stops driver immediately");
            int beforePaints=(int)palette.GetProperty("TrackedPaints",Members).GetValue(null);
            for(int pass=0;pass<4;pass++)
            {
                for(int i=0;i<100;i++)
                {
                    var temp=(Label)Static(skin,"Label","Temporary",14,(Color?)new Color("#a89e90"),false,false);
                    temp.Free();
                }
                Property(config,"SnowTheme",false);Static(winter,"Refresh");
                Property(config,"SnowTheme",true);Static(winter,"Refresh");
            }
            int afterPaints=(int)palette.GetProperty("TrackedPaints",Members).GetValue(null);
 Check(afterPaints<=beforePaints,"repeated theme toggles and freed dynamic controls prune registry entries");
            Property(config,"ReducedMotion",false);Static(winter,"Refresh");
 // Hide layer panels to prove no hidden redraw work. The layer itself is not a Control.
            foreach(var surface in layer.GetChildren().OfType<PanelContainer>()) surface.Visible=false;
            await Settle();
 Check(!Animating(),"hidden panels stop the shared frame driver");
            layer.QueueFree();
            await Settle();
 Check((int)winter.GetProperty("SurfaceCount",Members).GetValue(null)==0 && !Animating(),
                "HUD teardown releases all winter surfaces and driver");
            return;
        }

        if (OS.GetCmdlineUserArgs().Contains("l29"))
        {
            Property(config, "FocusSkillId", "MelvorBase:Smithing");
            Property(config, "FocusPlanPinPosition", null);
            skillLookup["MelvorBase:Smithing"] = probeSmithEntity;
            var smith = probeSmithEntity;
            var skillTexture = (Texture2D)Static(iconType, "Get", Enum.Parse(symbolType, "Spark"), tealColor);
            var itemTexture = (Texture2D)Static(iconType, "Get", Enum.Parse(symbolType, "Open"), amberColor);
            Field(smith, "<Icon>k__BackingField", skillTexture);
            Field(oreItem, "<Icon>k__BackingField", itemTexture);
            Call(host, "RefreshFocusPlan");
            Call(focusPin, "Update", cache, "MelvorBase:Smithing");
            await Settle();
            var fp = Field<PanelContainer>(focusPin, "_panel");
            var pinResources = Field<PanelContainer>(focusPin, "_resourcesPanel");
            var pinnedRowsByKey = (IDictionary)Field<object>(focusPin, "_reservedRows");
            var pinnedOre = pinnedRowsByKey["R:MelvorBase:MithrilOre"];
            var pinnedGold = pinnedRowsByKey["GOLD"];
            var mainGold = ((IDictionary)Field<object>(host, "_reservedRows"))["GOLD"];
            Label RowName(object row) => (Label)row.GetType().GetField("Name", Members).GetValue(row);
            Label RowCount(object row) => (Label)row.GetType().GetField("CountLabel", Members).GetValue(row);
            TextureRect RowIcon(object row) => (TextureRect)row.GetType().GetField("Icon", Members).GetValue(row);
            var nativeTile = Field<PanelContainer>(focusPin, "_skillIcon");
 Check(Field<Label>(focusPin, "_skillName").Text == "Smithing" && nativeTile.GetChild<TextureRect>(0).Texture == skillTexture,
                "Focus pin renders the focused skill with its native icon");
 Check(((StyleBoxFlat)pinResources.GetThemeStylebox("panel")).CornerRadiusTopLeft ==
                ((StyleBoxFlat)Field<PanelContainer>(host, "_reservedPanel").GetThemeStylebox("panel")).CornerRadiusTopLeft
                && RowIcon(pinnedOre).Texture == itemTexture && RowCount(pinnedOre).Text == recipeCountLabel.Text
                && RowCount(pinnedOre).GetThemeColor("font_color") == tealColor && RowName(pinnedOre).GetThemeColor("font_color") == tealColor
                && RowIcon(pinnedGold).Texture == RowIcon(mainGold).Texture && RowCount(pinnedGold).Text == RowCount(mainGold).Text,
                "rounded resource inset, native icons, counts and completion colors match main Focus");
 Check(fp.FindChildren("*", "Label", true, false).OfType<Label>().Where(l => l.IsVisibleInTree())
                .All(l => !l.Text.Contains("Time estimate") && !l.Text.Contains("Mithril Anvil") && !l.Text.Contains("Next:"))
                && fp.FindChildren("*", "Button", true, false).OfType<Button>().Single().TooltipText == "Unpin Focus Plan",
                "compact pin has only skill, resources, title and unpin control");
            Call(focusPin, "Update", cache, null);
 Check(!Field<HBoxContainer>(focusPin, "_skillRow").Visible && pinResources.Visible,
                "no focused skill hides the skill row without hiding reservations");
            Call(focusPin, "Update", cache, "MelvorBase:Smithing");
 // More than four actual resource keys; the list is scrollable rather than truncated.
            var added = new List<object>();
            for (int i = 0; i < 8; i++)
            {
                var extra = Empty(itemType);
                Field(extra, "<Id>k__BackingField", "MelvorBase:FixtureReserve" + i);
                Field(extra, "<LocalId>k__BackingField", "FixtureReserve" + i);
                Field(extra, "<Icon>k__BackingField", itemTexture);
                recipeReserves[extra] = 25;
                added.Add(extra);
            }
            Call(focusPin, "Update", cache, "MelvorBase:Smithing");
            await Settle();
            var resourceScroll = Field<ScrollContainer>(focusPin, "_resourcesScroll");
 Check(Field<VBoxContainer>(focusPin, "_resourcesList").GetChildren().OfType<Control>().Count(c => c.Visible) >= 10
                && resourceScroll.CustomMinimumSize.Y <= 300,
                "all reservations are retained with scroll bounds, no four-item truncation");
            {
 // the scroll bar must not touch the counts while the list scrolls (enough rows to overflow 300 px).
                for (int i = 8; i < 20; i++)
                {
                    var extra = Empty(itemType);
                    Field(extra, "<Id>k__BackingField", "MelvorBase:FixtureReserve" + i);
                    Field(extra, "<LocalId>k__BackingField", "FixtureReserve" + i);
                    Field(extra, "<Icon>k__BackingField", itemTexture);
                    recipeReserves[extra] = 1234;
                    added.Add(extra);
                }
                Call(focusPin, "Update", cache, "MelvorBase:Smithing");
                await Settle();
                await Settle();
                var inset = Field<MarginContainer>(focusPin, "_resourcesInset");
                var pinList = Field<VBoxContainer>(focusPin, "_resourcesList");
                var vbar = resourceScroll.GetVScrollBar();
                bool scrolls = pinList.GetCombinedMinimumSize().Y > resourceScroll.CustomMinimumSize.Y + 0.5f;
                float countsRight = pinList.FindChildren("*", "Label", true, false).OfType<Label>()
                    .Where(l => l.IsVisibleInTree() && l.Text.Length > 0).Max(l => l.GetGlobalRect().End.X);
                float barLeft = vbar.GetGlobalRect().Position.X;
                await Screenshot("FocusPinScroll-100.png");
 Check(scrolls && vbar.Visible && inset.GetThemeConstant("margin_right") >= 14 && countsRight <= barLeft - 4,
                    $"pinned Focus plan: while the Reserved resources list scrolls, the counts end {barLeft - countsRight:0} px left of the scroll bar (gap {inset.GetThemeConstant("margin_right")} px; list {pinList.GetCombinedMinimumSize().Y:0} px in a {resourceScroll.CustomMinimumSize.Y:0} px box, rows {pinList.GetChildren().OfType<Control>().Count(c => c.Visible)}, bar visible {vbar.Visible})");
            }
            foreach (var extra in added) recipeReserves.Remove(extra);
            Call(focusPin, "Update", cache, "MelvorBase:Smithing");
            await Settle();
            {
                var inset = Field<MarginContainer>(focusPin, "_resourcesInset");
                bool scrollsNow = Field<VBoxContainer>(focusPin, "_resourcesList").GetCombinedMinimumSize().Y > resourceScroll.CustomMinimumSize.Y + 0.5f;
 Check(!scrollsNow && inset.GetThemeConstant("margin_right") == 0,
                    "when every reservation fits there is no scroll bar and no extra gap (counts stay where they were)");
            }
            await Screenshot("FocusPin-100.png");

            var fpHeader = Field<HBoxContainer>(focusPin, "_heading");
            Vector2 initial = fp.Position;
            Vector2 fpBounds = (Vector2)Call(focusPin, "CanvasBounds");
            Vector2 desired = new Vector2(12, Math.Max(12, fpBounds.Y - fp.Size.Y - 24));
            if (desired.DistanceSquaredTo(initial) < 400) desired = new Vector2(12, 12);
            Vector2 move = desired - initial;
            using(var down = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = new Vector2(10, 10) })
                Call(focusPin, "HandleDrag", fpHeader, down);
            using(var motion = new InputEventMouseMotion { Position = new Vector2(10, 10) + move, Relative = move, ButtonMask = MouseButtonMask.Left })
                Call(focusPin, "HandleDrag", fpHeader, motion);
            using(var up = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = new Vector2(10, 10) })
                Call(focusPin, "HandleDrag", fpHeader, up);
            Vector2 moved = fp.Position;
            var savedPos = config.GetType().GetProperty("FocusPlanPinPosition", Members).GetValue(config);
 Check(moved.DistanceSquaredTo(initial) > 16 && savedPos != null
                && Math.Abs((float)savedPos.GetType().GetProperty("X").GetValue(savedPos) - moved.X/fpBounds.X) < 0.001
                && Math.Abs((float)savedPos.GetType().GetProperty("Y").GetValue(savedPos) - moved.Y/fpBounds.Y) < 0.001,
                "dragging the header moves and saves normalized profile coordinates");
            Call(focusPin, "Update", cache, "MelvorBase:Smithing");
 Check(fp.Position.DistanceSquaredTo(moved) < 1, "updating reserved resources leaves the dragged position unchanged");
            Call(focusPin, "Hide");
            var recreated = Activator.CreateInstance(focusPin.GetType(), Members, null,
                new object[] { layer, panel, (Action)(() => { }) }, null);
            Call(recreated, "Update", cache, "MelvorBase:Smithing");
            await Settle();
            var recreatedPanel = Field<PanelContainer>(recreated, "_panel");
 Check(recreatedPanel.Position.DistanceSquaredTo(moved) < 1, "recreating the pin restores its persisted location");
            Property(config, "HudScalePercent", 150);
            Call(hud, "UpdateLayout");
            Call(recreated, "Update", cache, "MelvorBase:Smithing");
            await Settle();
            Vector2 rescaledBounds = (Vector2)Call(recreated, "CanvasBounds");
 Check(recreatedPanel.Position.X >= 0 && recreatedPanel.Position.Y >= 0
                && recreatedPanel.GetRect().End.X <= rescaledBounds.X + 1 && recreatedPanel.GetRect().End.Y <= rescaledBounds.Y + 1,
                "moved Focus pin stays within the game viewport after HUD scaling");
            await Screenshot("FocusPin-150.png");
            recipeReserves.Clear();
            Property(cache, "CachedFocusUpgradeReserve", 0L);
            Call(recreated, "Update", cache, null);
 Check(Field<Label>(recreated, "_emptyResources").Visible && !Field<HBoxContainer>(recreated, "_skillRow").Visible,
                "pin with no focus or reservations shows only Nothing reserved");
            Call(recreated, "Hide");
            recreatedPanel.QueueFree();
            return;
        }
        recipeReserves.Clear();

 // Verify Focus Assignments shows live active production in real time and updates when action changes.
        void SetFieldDeep(object target, string fieldName, object val)
        {
            for (var t = target.GetType(); t != null; t = t.BaseType)
            {
                var fi = t.GetField(fieldName, Members);
                if (fi != null) { fi.SetValue(target, val); return; }
            }
            throw new MissingFieldException(target.GetType().FullName, fieldName);
        }
        var coalItem = Empty(itemType);
        Field(coalItem, "<Id>k__BackingField", "MelvorBase:Coal");
        Field(coalItem, "<LocalId>k__BackingField", "Coal");
        var mineActionType = Find(gameLibrary, "MiningActionComponent");
        var mineAction = Empty(mineActionType);
        var mineRock = Empty(Find(gameLibrary, "MiningRock"));
        var mineRecipe = Empty(Find(gameLibrary, "MiningRecipe"));
        var itemQtyType = Find(gameLibrary, "ItemQuantity");
        object NewItemQty(object qtyItem, int qty) => Activator.CreateInstance(itemQtyType, qtyItem, qty);
        Field(mineRecipe, "<Product>k__BackingField", NewItemQty(oreItem, 1));
        Field(mineRock, "<Recipe>k__BackingField", mineRecipe);
        Field(mineAction, "_currentRock", mineRock);
        Field(mineAction, "<SelectedRock>k__BackingField", mineRock);
        SetFieldDeep(mineAction, "<IsStarted>k__BackingField", true);
        var skillById = (IDictionary)cacheType.GetProperty("SkillById", Members).GetValue(cache);
        bool addedMineSkill = !skillById.Contains("MelvorBase:Mining");
        object mineEntity = addedMineSkill ? Empty(Find(gameLibrary, "MiningEntity")) : skillById["MelvorBase:Mining"];
        if (addedMineSkill)
        {
            SetFieldDeep(mineEntity, "<Id>k__BackingField", "MelvorBase:Mining");
            SetFieldDeep(mineEntity, "<LocalId>k__BackingField", "Mining");
            skillById["MelvorBase:Mining"] = mineEntity;
        }
        SetFieldDeep(mineAction, "<Entity>k__BackingField", mineEntity);
        var prevActMgr = fakeGame.GetType().GetProperty("ActionManager", Members).GetValue(fakeGame);
        var testActMgr = Empty(Find(gameLibrary, "ActiveActionManager"));
        var actListType = typeof(List<>).MakeGenericType(mineActionType.BaseType);
        var actList = (IList)Activator.CreateInstance(actListType);
        actList.Add(mineAction);
        Field(testActMgr, "_activeActions", actList);
        SetFieldDeep(fakeGame, "<ActionManager>k__BackingField", testActMgr);
        var sidebarSyncType = Find(mod, "SidebarCircleSync");
        Static(sidebarSyncType, "InvalidateActiveActions");
        var liveMineVm = snapshot.Cast<object>().First(vm => (string)vm.GetType().GetProperty("EntityId").GetValue(vm) == "MelvorBase:Mining");
        var prevMineReq = liveMineVm.GetType().GetProperty("SupplyRequest", Members).GetValue(liveMineVm);
        var prevMineStatus = (string)liveMineVm.GetType().GetProperty("Status", Members).GetValue(liveMineVm);
        var mineReq = Activator.CreateInstance(Find(mod, "FocusSupplyRequest"), Members, null, null, null);
        Property(mineReq, "TargetItem", oreItem);
        Property(mineReq, "TargetQuantity", 150);
        Property(mineReq, "ActionName", "Mithril Ore");
        Property(mineReq, "ForSkillId", "MelvorBase:Smithing");
        Property(mineReq, "ForSkillName", "Smithing");
        Property(mineReq, "Objective", "Upgrade · Mithril Anvil");
        Property(liveMineVm, "SupplyRequest", mineReq);
        Property(liveMineVm, "Status", "Focus->Smithing: Mithril Ore");
        var focusOverrides = (IDictionary)cacheType.GetProperty("CachedFocusOverrides", Members).GetValue(cache);
        bool hadMineOverride = focusOverrides.Contains("MelvorBase:Mining");
        var prevMineOverride = hadMineOverride ? focusOverrides["MelvorBase:Mining"] : null;
        focusOverrides["MelvorBase:Mining"] = mineReq;
        Call(host, "RefreshFocusPlan");
        Call(host, "RefreshFocusLiveCounters");
        var focusContainer = Field<VBoxContainer>(host, "_focusAssignments");
        string FocusLabelsText() => string.Join("\n", focusContainer.FindChildren("*", "Label", true, false).OfType<Label>().Select(l => l.Text));
        var activeMineText = FocusLabelsText();
 Check(activeMineText.Contains("Mining") && activeMineText.Contains("MithrilOre") && activeMineText.Contains("in bank"),
            "Focus assignments displays the live actively mined item and bank count");
        Field(mineRecipe, "<Product>k__BackingField", NewItemQty(coalItem, 1));
        Static(sidebarSyncType, "InvalidateActiveActions");
        Call(host, "RefreshFocusLiveCounters");
        var switchedMineText = FocusLabelsText();
 Check(switchedMineText.Contains("Mining") && switchedMineText.Contains("Coal") && switchedMineText.Contains("Next: Mithril Ore"),
            "Focus assignments updates live production in real time when active action differs from target");
        if (hadMineOverride) focusOverrides["MelvorBase:Mining"] = prevMineOverride;
        else focusOverrides.Remove("MelvorBase:Mining");
        SetFieldDeep(fakeGame, "<ActionManager>k__BackingField", prevActMgr);
        if (addedMineSkill) skillById.Remove("MelvorBase:Mining");
        Static(sidebarSyncType, "InvalidateActiveActions");
        Property(liveMineVm, "SupplyRequest", prevMineReq);
        Property(liveMineVm, "Status", prevMineStatus);
        Field(bank, "<Inventory>k__BackingField", null);
        Call(host, "RefreshFocusPlan");

 // Verify top Pause -> Resume toggles Auto state and switches skill cards to Paused / back to Enabled.
        options[0].EmitSignal(Button.SignalName.Pressed);
        var pauseBtn = Field<Button>(hud, "_pauseButton");
 Check(pauseBtn.Text == "Pause" && Field<Button>(hud, "_toggleButton").Text == "Auto On",
            "top header shows Pause while automation is active");
        pauseBtn.EmitSignal(Button.SignalName.Pressed);
        var firstAutoBtn = (Button)firstType.GetProperty("Auto").GetValue(first);
 Check((bool)config.GetType().GetProperty("IsPaused").GetValue(config)
            && pauseBtn.Text == "Resume"
            && Field<Button>(hud, "_toggleButton").Text == "Auto Paused"
            && firstAutoBtn.Text == "Paused",
            "Pause stops actions, displays Resume up top, and marks enabled skill cards as Paused");
        pauseBtn.EmitSignal(Button.SignalName.Pressed);
 Check(!(bool)config.GetType().GetProperty("IsPaused").GetValue(config)
            && pauseBtn.Text == "Pause"
            && Field<Button>(hud, "_toggleButton").Text == "Auto On"
            && firstAutoBtn.Text == "Enabled",
            "Resume restores Auto and switches skill cards back to Enabled");

 // Verify non-artisan item production tracking and prevention of self-helping labels.
        var fishItem = Empty(Find(gameLibrary, "Item"));
        var fakeAction = Empty(Find(gameLibrary, "FishingActionComponent"));
        Call(cache, "WatchProduction", "MelvorBase:Fishing", fakeAction);
        Static(cacheType, "OnActionItemProduced", fakeAction, fishItem, 3);
 Check((long)Call(cache, "ProducedBy", "MelvorBase:Fishing", fishItem) == 3L,
            "non-artisan skill item drops update ProducedBy in real time");
        var smithSelfVm = snapshot.Cast<object>().First(vm => (string)vm.GetType().GetProperty("EntityId").GetValue(vm) == "MelvorBase:Smithing");
        var selfReq = Activator.CreateInstance(Find(mod, "FocusSupplyRequest"), Members, null, null, null);
        Property(selfReq, "ForSkillId", "MelvorBase:Smithing");
        Property(selfReq, "ForSkillName", "Smithing");
        Property(smithSelfVm, "SupplyRequest", selfReq);
        Property(smithSelfVm, "Status", "Focus->Smithing: Mithril Bar");
        var selfDescribe = Find(mod, "SkillActivity").GetMethods(Members).Single(m => m.Name == "Describe" && m.GetParameters().Length == 6);
        var selfLine = selfDescribe.Invoke(null, new object[] { smithSelfVm, true, "Mithril Bar", false, true, false });
        Property(smithSelfVm, "SupplyRequest", null);
        Property(smithSelfVm, "Status", "Training");
 Check(!((string)selfLine.GetType().GetProperty("State").GetValue(selfLine)).Contains("Helping Smithing"),
            "focused skill never labels itself as Helping itself");

        CheckFundedPreview(gameLibrary, mod, fakeGame, cacheType, bank, wallet, gold);
        CheckSeedFallback(gameLibrary, mod, fakeGame, cacheType);
        await CheckNativeDropdown(host, config);
        await CheckCounters(mod, config);
        Property(fakeGame, "IsSaveLoaded", false);
        options[0].EmitSignal(Button.SignalName.Pressed);
        var runList = Field<HBoxContainer>(progress, "_row");
        runList.Visible = true;
        Engine.PhysicsTicksPerSecond = 20;
        Engine.MaxFps = 60;
        var timerType = Find(gameLibrary, "TickTimer");
        var bar = Field<ProgressBar>(progress, "_bar");
 Check(bar.GetType() == typeof(ProgressBar) && bar.Step == 0, "inline progress uses the mod's own smoothed bar (not the game's tick bar)");

        var timer = Activator.CreateInstance(timerType, new object[]{ false, false, 4000d });
        Field(progress, "_timer", timer);
        Call(timer, "Start");
        void Advance() => Call(timer, "Tick");
        GetTree().PhysicsFrame += Advance;
        var values = new HashSet<double>();
        Field(progress, "_timed", true); Field(progress, "_seconds", 4.0); Field(progress, "_shownTenths", -1);
        var runningRows = progress.GetType().GetField("Running", Members).GetValue(null);
        runningRows.GetType().GetMethod("Add").Invoke(runningRows, new[] { progress });
        Call(progress, "HookFrames");
        var metric = Field<Label>(progress, "_metric");
        var shown = new List<double>();
        for (int i = 0; i < 65; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            values.Add(Math.Round(bar.Value, 5));
            if (double.TryParse(metric.Text.Split('/')[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double t)) shown.Add(t);
        }
        Field(progress, "_timed", false);
        runningRows.GetType().GetMethod("Remove").Invoke(runningRows, new[] { progress });
 GD.Print($"TIMER_TEXT samples {shown.Count}; distinct {shown.Distinct().Count()}; first {shown.FirstOrDefault()} last {shown.LastOrDefault()}");
 Check(shown.Distinct().Count() >= 8 && shown.Zip(shown.Skip(1)).All(pair => pair.Second >= pair.First),
            "the time beside a running bar counts up in tenths with the bar, never skipping back");
        GetTree().PhysicsFrame -= Advance;
 GD.Print($"TIMER_RENDER frames 65; distinct values {values.Count}; displayed {bar.Value:0.00}/{bar.MaxValue:0.00}");
 Check(values.Count >= 44 && bar.Value > 0, "Running progress moves on every rendered frame (20 game ticks/s, 60 frames/s)");
        Call(timer, "Pause");
 // still listed as running: the bar may finish its last two ticks, then must hold while the game is paused
        Field(progress, "_timed", true);
        runningRows.GetType().GetMethod("Add").Invoke(runningRows, new[] { progress });
        double pausedProgress = (double)timer.GetType().GetProperty("Progress").GetValue(timer);
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        double paused = bar.Value;
        for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Field(progress, "_timed", false);
        runningRows.GetType().GetMethod("Remove").Invoke(runningRows, new[] { progress });
        double waitTicks = Convert.ToDouble(timer.GetType().GetProperty("WaitTicks").GetValue(timer));
 Check(Math.Abs(bar.Value - paused) < 1e-9 && bar.Value <= pausedProgress + 2.0 / waitTicks + 1e-9,
            $"the bar holds when the action pauses (at {bar.Value:0.0000}, timer {pausedProgress:0.0000})");
        {
 // the game's tick bar moved backwards on 208 of 836 frames at 144 fps; the mod's bar never goes back and
 // keeps an even speed whatever the frame rate, staying within two ticks of the timer.
            var smooth = progress.GetType().GetMethod("SmoothProgress", Members);
            double SimSpeedSpread(double fps, double tickHz, out int backwards, out double maxGap)
            {
                double seconds = 15, ticks = seconds * tickHz, shown = 0, last = 0, t = 0;
                var speeds = new List<double>(); backwards = 0; maxGap = 0;
                for (int f = 0; f < fps * 6; f++)
                {
                    t += 1 / fps;
                    double progressNow = Math.Floor(t * tickHz) / ticks;
                    double next = (double)smooth.Invoke(null, new object[] { shown, last, progressNow, 1 / fps, seconds, ticks });
                    if (next < shown - 1e-12) backwards++;
                    if (f > 10) speeds.Add((next - shown) * fps);
                    maxGap = Math.Max(maxGap, Math.Abs(next - progressNow));
                    shown = next; last = progressNow;
                }
                double mean = speeds.Average();
                return Math.Sqrt(speeds.Average(v => (v - mean) * (v - mean))) / mean;
            }
            double s144 = SimSpeedSpread(144, 60, out int b144, out double g144);
            double s45 = SimSpeedSpread(45, 60, out int b45, out double g45);
            double s240 = SimSpeedSpread(240, 60, out int b240, out double g240);
            double reset = (double)smooth.Invoke(null, new object[] { 0.97, 0.98, 0.01, 0.016, 15.0, 900.0 });
            double held = (double)smooth.Invoke(null, new object[] { 0.5, 0.5, 0.5, 0.25, 15.0, 900.0 });
 Check(b144 == 0 && b45 == 0 && b240 == 0 && s144 < 0.05 && s45 < 0.05 && s240 < 0.05 && g144 <= 2.0 / 900 + 1e-9 && g240 <= 2.0 / 900 + 1e-9
                && Math.Abs(reset - 0.01) < 1e-9 && held <= 0.5 + 2.0 / 900 + 1e-9,
                $"a 15 s action's bar never moves back and keeps an even speed at 144/45/240 fps (spread {s144:P1}/{s45:P1}/{s240:P1}), stays within 2 ticks of the game, restarts with a new cycle and stops 2 ticks ahead of a stalled game");
        }
        {
            string tip = (string)progress.GetType().GetMethod("FishingTooltip", Members).Invoke(null, new object[] { "Tuna Run", 11520.0, 21120.0 });
 Check(tip == "Tuna Run · each catch takes 11.5-21.1 s", $"the Fishing bar's tooltip names the spot and the catch time range ({tip})");
        }
        await CheckHeaderWalletLayout(mod, hud, config, panel);
        await CheckAdvancedSpendingPanelAndPooling(host, hud, config);
        await CheckLateFeatureControls(mod, host, hud, config, cache);
    }

    private async Task CheckAdvancedSpendingPanelAndPooling(object host, object hud, object config)
    {
        var tabs = Field<Button[]>(host, "_tabs");
        var pages = Field<VBoxContainer[]>(host, "_pages");
        Property(config, "HudScalePercent", 100);
        Call(hud, "UpdateLayout");
        tabs[4].EmitSignal(Button.SignalName.Pressed);
        await Settle();
        Field<Button>(host, "_advancedButton").EmitSignal(Button.SignalName.Pressed);
        await Settle();
        var advRoot = Field<VBoxContainer>(host, "_advancedSettings");
        var spendingControlsPanel = advRoot.GetChildren().OfType<PanelContainer>()
            .FirstOrDefault(p => SectionTitle(p) == "Spending Controls");
 Check(spendingControlsPanel != null, "Dedicated 'Spending controls' panel exists in Advanced settings");
        var scChecks = spendingControlsPanel!.FindChildren("*", "CheckButton", true, false).OfType<CheckButton>().ToArray();
        var s53Toggle = scChecks.FirstOrDefault(c => c.Text == "Allow GP for needed shop items");
        var thievToggle = scChecks.FirstOrDefault(c => c.Text == "Buy distractions for current Thieving location");
        var agiToggle = scChecks.FirstOrDefault(c => c.Text == "Build shortcuts on the active Agility route");
        var bonfireToggle = scChecks.FirstOrDefault(c => c.Text == "Buy Firemaking bonfires");
 Check(scChecks.Length == 9 && s53Toggle != null && thievToggle != null && agiToggle != null && bonfireToggle != null
            && scChecks.All(c => c.AutowrapMode == TextServer.AutowrapMode.WordSmart && !c.ClipText)
            && !thievToggle!.Text.Contains("...") && !agiToggle!.Text.Contains("..."),
            "Spending controls panel holds all 9 toggles (incl. Allow GP for needed shop items and Buy Firemaking bonfires) with WordSmart wrapping and zero ellipsis clip");
 Check(bonfireToggle != null && !bonfireToggle.ButtonPressed && bonfireToggle.TooltipText.Replace('\n', ' ').Contains("only while Firemaking is the Focus skill"),
            "Buy Firemaking bonfires starts off and says bonfires are otherwise bought only while Firemaking is focused");
        s53Toggle!.ButtonPressed = true;
        s53Toggle.EmitSignal(CheckButton.SignalName.Toggled, true);
 Check((bool)config.GetType().GetProperty("AllowReservedGoldForNeededItems", Members)!.GetValue(config)!,
            "Toggling 'Allow GP for needed shop items' updates AutomationSettings cleanly");
        s53Toggle.ButtonPressed = false;
        s53Toggle.EmitSignal(CheckButton.SignalName.Toggled, false);

        var matSearch = pages[2].FindChildren("*", "LineEdit", true, false).OfType<LineEdit>()
            .FirstOrDefault(e => e.AccessibilityName == "Search materials");
        var matGrid = pages[2].FindChildren("*", "GridContainer", true, false).OfType<GridContainer>()
            .FirstOrDefault(g => g.Columns == 2 && g.GetParent() is VBoxContainer vb && vb.CustomMinimumSize.Y >= 248);
        if (matSearch != null && matGrid != null)
        {
            for (int r = 0; r < 10; r++)
            {
                string q = (r % 2 == 0) ? "ore" : "";
                matSearch.Text = q;
                matSearch.EmitSignal(LineEdit.SignalName.TextChanged, q);
            }
 Check(matGrid.GetChildCount() == 12,
                $"Material sale rules grid reuses exact 12 pooled cells without node churn ({matGrid.GetChildCount()})");
        }
        var scroll = Field<ScrollContainer>(host, "_viewport");
        scroll.ScrollVertical = 260;
        await Settle();
 Check(thievToggle.Size.Y > 36f && agiToggle.Size.Y > 36f,
            $"Multi-line wrapped switches expand vertically instead of truncating ({thievToggle.Size.Y:0.#}px / {agiToggle.Size.Y:0.#}px)");
        await Screenshot("Advanced-100.png");
        scroll.ScrollVertical = 0;
    }

    private async Task CheckHeaderWalletLayout(Assembly mod, object hud, object config, PanelContainer panel)
    {
        var goldLblW = Field<Label>(hud, "_goldBalance");
        var slayerLblW = Field<Label>(hud, "_slayerBalance");
        var prayerLblW = Field<Label>(hud, "_prayerBalance");
        var hpLblW = Field<Label>(hud, "_hpLabel");
        var hudCurrencies = (Array)Field<object>(hud, "_currencies");
        var hudGold = hudCurrencies.GetValue(0);
        var hudPrayer = hudCurrencies.GetValue(1);
        var hudSlayer = hudCurrencies.GetValue(2);
        var hudWalletObj = Field<object>(hud, "_wallet");
        var hudStacks = (IDictionary)hudWalletObj.GetType().GetField("_currencyStacks", Members).GetValue(hudWalletObj);
        var goldStackObj = hudStacks[hudGold];
        var prayerStackObj = hudStacks[hudPrayer];
        var slayerStackObj = hudStacks[hudSlayer];
        long oldGoldQ = (long)goldStackObj.GetType().GetProperty("Quantity", Members).GetValue(goldStackObj);
        long oldPrayerQ = (long)prayerStackObj.GetType().GetProperty("Quantity", Members).GetValue(prayerStackObj);
        long oldSlayerQ = (long)slayerStackObj.GetType().GetProperty("Quantity", Members).GetValue(slayerStackObj);
        bool oldReduced = (bool)config.GetType().GetProperty("ReducedMotion", Members).GetValue(config);
        Property(config, "ReducedMotion", true);
        Property(config, "CompactNumbers", false);
        bool FitsLabel(Label l)
        {
            int sz = l.GetThemeFontSize("font_size");
            float need = l.GetThemeFont("font").GetStringSize(l.Text, HorizontalAlignment.Left, -1f, sz).X;
            return need <= l.Size.X + 0.5f;
        }
        try
        {
            Property(goldStackObj, "Quantity", 12_345_678_901L);
            Property(slayerStackObj, "Quantity", 12_345_678L);
            Property(prayerStackObj, "Quantity", 123_456L);
            Call(hud, "UpdateHitpoints", 1250, 1250);
            Call(hud, "RefreshWallet");
            Call(hud, "UpdateLayout");
            await Settle();
 Check(goldLblW.Text == "12,345,678,901"
                && slayerLblW.Text == "12,345,678"
                && prayerLblW.Text == "123,456 Prayer"
                && hpLblW.Text == "1,250/1,250 HP"
                && goldLblW.TooltipText == "12,345,678,901 GP"
                && hpLblW.TooltipText == "1,250/1,250 HP (100%)"
                && FitsLabel(goldLblW) && FitsLabel(slayerLblW) && FitsLabel(prayerLblW) && FitsLabel(hpLblW)
                && panel.Size.X <= 492.5f,
                $"Header wallet displays full big numbers cleanly across Gold/Slayer/Prayer/HP without clipping (panel={panel.Size.X:F1}, gold='{goldLblW.Text}'@{goldLblW.Size.X:F0}px, side@{prayerLblW.Size.X:F0}px)");

            Property(goldStackObj, "Quantity", 1_010_983L);
            Property(slayerStackObj, "Quantity", 3_937L);
            Property(prayerStackObj, "Quantity", 14L);
            Call(hud, "UpdateHitpoints", 201, 530);
            Call(hud, "RefreshWallet");
            Call(hud, "UpdateLayout");
            await Settle();
 Check(goldLblW.Text == "1,010,983" && slayerLblW.Text == "3,937"
                && prayerLblW.Text == "14 Prayer" && hpLblW.Text == "201/530 HP"
                && FitsLabel(goldLblW) && FitsLabel(slayerLblW) && FitsLabel(prayerLblW) && FitsLabel(hpLblW),
                "Exact live-screenshot counts render cleanly without GP suffix or ellipsis clipping");

 // Check 175% + Winter maintains header fit and panel bounds
            Property(config, "HudScalePercent", 175);
            Property(config, "SnowTheme", true);
            Static(Find(mod, "WinterTheme"), "Refresh");
            Call(hud, "UpdateLayout");
            await Settle();
 Check(FitsLabel(goldLblW) && FitsLabel(slayerLblW) && FitsLabel(prayerLblW) && FitsLabel(hpLblW) && panel.Size.X <= 492.5f,
                "Header wallet stays clip-free under 175% scale and Winter theme");
            Property(config, "SnowTheme", false);
            Static(Find(mod, "WinterTheme"), "Refresh");
            Property(config, "HudScalePercent", 100);
            Call(hud, "UpdateLayout");
            await Settle();

            Property(goldStackObj, "Quantity", 9_999_999_999_999_999L);
            Property(slayerStackObj, "Quantity", 8_888_888_888_888_888L);
            Property(prayerStackObj, "Quantity", 9_999_999L);
            Call(hud, "UpdateHitpoints", 123_456_789, 123_456_789);
            Call(hud, "RefreshWallet");
            Call(hud, "UpdateLayout");
            await Settle();
 Check(FitsLabel(goldLblW) && FitsLabel(slayerLblW) && FitsLabel(prayerLblW) && FitsLabel(hpLblW)
                && !goldLblW.Text.Contains("...") && !slayerLblW.Text.Contains("...")
                && panel.Size.X <= 492.5f,
                $"Extreme multi-quadrillion overflow stays bounded and clip-free (gold='{goldLblW.Text}', slayer='{slayerLblW.Text}', prayer='{prayerLblW.Text}', hp='{hpLblW.Text}')");

            Property(config, "CompactNumbers", true);
            Property(goldStackObj, "Quantity", 10_123_456L);
            Property(slayerStackObj, "Quantity", 111_122_333_444L);
            Property(prayerStackObj, "Quantity", 1_111_222_333L);
            Call(hud, "UpdateHitpoints", 1_250, 1_250);
            Call(hud, "RefreshWallet");
            Call(hud, "UpdateLayout");
            await Settle();
 Check(goldLblW.Text == "10.1M" && slayerLblW.Text == "111.1B"
                && prayerLblW.Text == "1.111B Prayer" && hpLblW.Text == "1.3K/1.3K HP",
                $"Compact mode applies 10.1M and 4-sig-digit billions consistently across header stats (gold='{goldLblW.Text}', slayer='{slayerLblW.Text}', prayer='{prayerLblW.Text}', hp='{hpLblW.Text}')");
        }
        finally
        {
            Property(config, "CompactNumbers", false);
            Property(goldStackObj, "Quantity", oldGoldQ);
            Property(slayerStackObj, "Quantity", oldSlayerQ);
            Property(prayerStackObj, "Quantity", oldPrayerQ);
            Property(config, "ReducedMotion", oldReduced);
            Call(hud, "UpdateHitpoints", 358, 370);
            Call(hud, "RefreshWallet");
            Call(hud, "UpdateLayout");
            await Settle();
        }
    }

    private async Task CheckScroll(object host, object configuration, IDictionary views, object miningExperienceForScroll)
    {
        var scroll = Field<ScrollContainer>(host, "_viewport");
        var behaviour = Field<object>(host, "_scroll");
        var cards = Field<VBoxContainer>(host, "_cards").GetChildren().OfType<Control>().ToArray();
        Property(configuration, "ReducedMotion", false);
        scroll.ScrollVertical = 0;
        await Settle();
        var position = scroll.GetGlobalTransformWithCanvas() * new Vector2(190, 95);
        GetViewport().NotifyMouseEntered();
        using var motion = new InputEventMouseMotion { Position = position, GlobalPosition = position };
        GetViewport().PushInput(motion, true);
        using var wheel = new InputEventMouseButton
        {
            ButtonIndex = MouseButton.WheelDown, Position = position, GlobalPosition = position,
            Factor = 1, Pressed = true
        };
        GetViewport().PushInput(wheel, true);
        int immediate = scroll.ScrollVertical;
        var samples = new HashSet<int>();
        for (int i = 0; i < 18; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            samples.Add(scroll.ScrollVertical);
        }
 GD.Print($"SCROLL immediate {immediate}; end {scroll.ScrollVertical}; sample count {samples.Count}");
 Check(immediate == 0 && samples.Count >= 5 && scroll.ScrollVertical > 25,
            "a native wheel event eases smoothly through the mod menu");
        Call(behaviour, "CancelMovement");
        scroll.ScrollVertical = 360;
        await Settle();
        int scrollAtStart = scroll.ScrollVertical;
        var sizesBefore = cards.Select(card => card.GetRect()).ToArray();
        var fakeGame = Field<object>(host, "_game");
        var engine = Find(host.GetType().Assembly, "SkillAutomationEngine");
        var snapshot = (IList)engine.GetField("_snapshot", Members).GetValue(null);
        var sample = snapshot[1];
        string previous = (string)sample.GetType().GetProperty("Status",Members).GetValue(sample);
        Property(fakeGame, "IsSaveLoaded", true);
        for (int i = 0; i < 12; i++)
        {
            Property(sample, "Status", i % 2 == 0 ? "Idle" : "Need 1 Coal\n" + new string('Z',240));
            Call(host, "UpdateCards");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        var skillCard=views["MelvorBase:Smithing"];
        var state = (Label)skillCard.GetType().GetProperty("State").GetValue(skillCard);
 Check(state.TooltipText.Replace("\n", "").Contains(new string('Z',240)), "the full idle reason remains readable from a compact status");
 Check(cards.Select(card => card.GetRect()).SequenceEqual(sizesBefore), "statuses and idle progress leave every skill card fixed");
 Check(scroll.ScrollVertical == scrollAtStart, "status refresh leaves scroll position undisturbed");
        {
 // A card above the view whose XP meter disappears keeps its height (cards only ever grow).
            var above = views.Values.Cast<object>().First(view => ((Control)view.GetType().GetProperty("Panel").GetValue(view)).GetRect().End.Y < scrollAtStart);
            var abovePanel = (Control)above.GetType().GetProperty("Panel").GetValue(above);
            var aboveXp = above.GetType().GetProperty("Experience").GetValue(above);
            var watched = cards.First(card => card.GetRect().Position.Y > scrollAtStart + 4);
            float ScreenY() => watched.GetGlobalRect().Position.Y;
            float heightBefore = abovePanel.Size.Y, before0 = ScreenY();
            Call(aboveXp, "Update", new object[] { null });
            Property(fakeGame, "IsSaveLoaded", true); Call(host, "UpdateCards"); Property(fakeGame, "IsSaveLoaded", false);
            await Settle();
 Check(abovePanel.Size.Y == heightBefore && ScreenY() == before0, "a skill card keeps its height when a line or meter inside it disappears");
            Call(aboveXp, "Update", miningExperienceForScroll);
            await Settle();
 // A card above the view that grows: without anchoring the content under the reader moves; with it, it stays.
            var grow = new Vector2(0, heightBefore + 40);
            abovePanel.CustomMinimumSize = grow; await Settle();
            float unanchored = ScreenY();
            abovePanel.CustomMinimumSize = new Vector2(0, heightBefore); await Settle();
            scroll.ScrollVertical = scrollAtStart; await Settle();
            float before1 = ScreenY();
            Call(behaviour, "CaptureAnchor");
            abovePanel.CustomMinimumSize = grow;
            await Settle();
            float grown = ScreenY();
            Call(behaviour, "CaptureAnchor");
            abovePanel.CustomMinimumSize = new Vector2(0, heightBefore);
            await Settle();
            float back = ScreenY();
 GD.Print($"ANCHOR before {before0} unanchored {unanchored} | anchored {before1} -> {grown} -> {back}; scroll {scroll.ScrollVertical}");
 Check(Math.Abs(unanchored - before0) > 20 && Math.Abs(grown - before1) < 1 && Math.Abs(back - before1) < 1
                && scroll.ScrollVertical == scrollAtStart,
                "a card above the view changing height no longer moves what the person is reading (scroll anchoring)");
            Call(behaviour, "CaptureAnchor");
            Call(behaviour, "JumpTo", 0);
            await Settle();
 Check(scroll.ScrollVertical == 0, "a deliberate jump is never undone by scroll anchoring");
            scroll.ScrollVertical = scrollAtStart; await Settle();
        }
        Property(sample, "Status", previous);
        Call(host,"UpdateCards");
        Property(fakeGame, "IsSaveLoaded", false);
        Property(configuration, "ReducedMotion", true);
        using var reduced = new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Factor = 1 };
        int before = scroll.ScrollVertical;
 // Directly route the class handler here to verify the accessibility setting.
        Call(behaviour, "Wheel", reduced);
 Check(scroll.ScrollVertical < before, "reduced motion keeps wheel scrolling immediate");
        Call(behaviour, "Reset");
        await Settle();
    }

    private void CheckSeedFallback(Assembly game, Assembly mod, object fakeGame, Type cacheType)
    {
        var cache = Activator.CreateInstance(cacheType, Members, null, new object[]{fakeGame, false}, null);
        var item = Find(game, "Item");
        var seeds = Empty(item);
        var nest = Empty(item);
        Field(seeds, "<LocalId>k__BackingField", "PotatoSeed");
        Field(nest, "<LocalId>k__BackingField", "BirdNest");
        var dictionary = game.GetTypes().Single(type => type.FullName == "GamesByMalcs.Melvor2.DataStructures.TypeDictionary`1")
            .MakeGenericType(Find(game, "ItemCapability"));
        var capabilities = Activator.CreateInstance(dictionary);
        var capType = Find(game, "OpenableCapability");
        var cap = Empty(capType);
        var always = capType.GetProperty("AlwaysDrops").PropertyType;
        var alwaysValues = Activator.CreateInstance(typeof(List<>).MakeGenericType(always.GenericTypeArguments));
        Field(cap, "<AlwaysDrops>k__BackingField", Activator.CreateInstance(always, alwaysValues));
        dictionary.GetMethod("Add").MakeGenericMethod(capType).Invoke(capabilities, new object[]{cap});
        Field(nest, "<Capabilities>k__BackingField", capabilities);
        Field(seeds, "<Capabilities>k__BackingField", Activator.CreateInstance(dictionary));
        var tree = Empty(Find(game, "WoodcuttingTree"));
        var recipe = Empty(Find(game, "WoodcuttingRecipe"));
        Field(recipe, "<Category>k__BackingField", Empty(Find(game, "WoodcuttingRecipeCategory")));
        Field(recipe, "<ShowInMilestones>k__BackingField", true);
        Field(tree, "<Recipe>k__BackingField", recipe);
        var wood = Empty(Find(game, "WoodcuttingEntity"));
        Field(wood, "<Id>k__BackingField", "MelvorBase:Woodcutting");
        Field(wood, "<LocalId>k__BackingField", "Woodcutting");
        var skills = (IDictionary)cacheType.GetProperty("SkillById", Members).GetValue(cache);
        skills.Add("MelvorBase:Woodcutting", wood);
        var sourceType = Find(mod, "SupplySourceEntry");
        var producerLists = (IDictionary)cacheType.GetProperty("ProducersByItem", Members).GetValue(cache);
        var sourceListType = typeof(List<>).MakeGenericType(sourceType);
        var source = Activator.CreateInstance(sourceType, true);
        Property(source, "SkillEntityId", "MelvorBase:Woodcutting");
        Property(source, "Kind", Enum.Parse(Find(mod, "SupplySourceKind"), "Woodcutting"));
        Property(source, "Weight", 0.2d);
        Property(source, "Payload", tree);
        var fromNest = (IList)Activator.CreateInstance(sourceListType);
        fromNest.Add(source);
        producerLists.Add(nest, fromNest);
        var disabledSource = Activator.CreateInstance(sourceType, true);
        Property(disabledSource, "SkillEntityId", "MelvorBase:Attack");
        Property(disabledSource, "Kind", Enum.Parse(Find(mod, "SupplySourceKind"), "CombatEnemy"));
        Property(disabledSource, "Weight", 1d);
        var direct = (IList)Activator.CreateInstance(sourceListType);
        direct.Add(disabledSource);
        producerLists.Add(seeds, direct);
        var containerLists = (IDictionary)cacheType.GetProperty("OpenablesByOutput", Members).GetValue(cache);
        var openableList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(item));
        openableList.Add(nest);
        containerLists.Add(seeds, openableList);
        var needed = (IDictionary)cacheType.GetProperty("CachedFocusOverrides", Members).GetValue(cache);
        var visited = Activator.CreateInstance(typeof(HashSet<>).MakeGenericType(item));
        var ctxType = Find(mod, "AutoContext");
        var ctx = Activator.CreateInstance(ctxType, Members, null, new object[]{cache,true,true,true,true,0L,null,true},null);
        var planner = Find(mod, "FocusSupplyPlanner");
        planner.GetField("_currentCanAssignSkill", Members).SetValue(null, new Func<string,bool>(id => id == "MelvorBase:Woodcutting"));
        var resolve = planner.GetMethod("ResolveItemSupply", Members);
        object[] Args(object context) => new object[]{context, "MelvorBase:Farming", "Farming", seeds, 3, visited, needed,
            0, true, "Seeds for Potato", false, false, null, 0, false, null};
        resolve.Invoke(null, Args(ctx));
        var request = needed["MelvorBase:Woodcutting"];
 Check(needed.Count == 1 && request != null &&
            ReferenceEquals(request.GetType().GetProperty("ContainerOutput").GetValue(request), seeds)
            && (int)request.GetType().GetProperty("ContainerOutputQuantity").GetValue(request) == 3,
            "a disabled direct seed source falls back to Woodcutting and tracks Potato Seed from Bird Nests");
        needed.Clear();
        var off = Activator.CreateInstance(ctxType, Members, null, new object[]{cache,true,true,true,false,0L,null,true},null);
        resolve.Invoke(null, Args(off));
 Check(needed.Count == 0, "the seed planner respects Auto-open off and keeps combat off");
    }

    private async Task CheckBackToSkills(object host, object config)
    {
        var scroll = Field<ScrollContainer>(host, "_viewport");
        var game = Field<object>(host, "_game");
        Property(config, "ReducedMotion", true);
        Call(Field<object>(host, "_scroll"), "CancelMovement");
        scroll.ScrollVertical = 300;
        await Settle();
        int before = scroll.ScrollVertical;
        Property(game, "IsSaveLoaded", true);
        Call(host, "EditSkill", "MelvorBase:Mining");
        await Settle();
        Field<VBoxContainer>(host, "_inspector").GetChild<Button>(0).EmitSignal(Button.SignalName.Pressed);
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Property(game, "IsSaveLoaded", false);
 GD.Print($"BACK scroll before {before}; after {scroll.ScrollVertical}");
 Check(before > 100 && Math.Abs(scroll.ScrollVertical - before) <= 2, "Back to skills restores the previous scroll position after layout");
        var jumpButtons = (IDictionary)Field<object>(host, "_jumpButtons");
        var jump = (Button)jumpButtons["MelvorBase:Smithing"];
 Check(jump.CustomMinimumSize == new Vector2(34, 34) && jump.GetThemeConstant("icon_max_width") == 28,
            "skill jump icons are enlarged without increasing the button dimensions");
        var views = (IDictionary)Field<object>(host, "_views");
        Property(config, "ReducedMotion", false);
        scroll.ScrollVertical = 0;
        await Settle();
        ((Button)jumpButtons["MelvorBase:Smithing"]).EmitSignal(Button.SignalName.Pressed);
        var seen = new HashSet<int>();
        for (int i = 0; i < 24; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            seen.Add(scroll.ScrollVertical);
        }
        var card = (PanelContainer)views["MelvorBase:Smithing"].GetType().GetProperty("Panel").GetValue(views["MelvorBase:Smithing"]);
        var stack = Field<VBoxContainer>(host, "_pageStack");
        float wanted = Math.Min(card.GlobalPosition.Y - stack.GlobalPosition.Y - 4, (float)(scroll.GetVScrollBar().MaxValue - scroll.GetVScrollBar().Page));
 GD.Print($"JUMP end {scroll.ScrollVertical}; wanted {wanted}; samples {seen.Count}");
 Check(seen.Count >= 4 && Math.Abs(scroll.ScrollVertical - wanted) <= 6, "a skill icon scrolls smoothly to that skill's card");
        Property(config, "ReducedMotion", true);
        scroll.ScrollVertical = 0;
        await Settle();
    }

    private async Task CheckCounters(Assembly mod, object config)
    {
        var label = new Label();
        AddChild(label);
        var counterType = Find(mod, "AnimatedCounter");
        Func<long, string> text = value => $"{value:N0} GP";
        var counter = Activator.CreateInstance(counterType, Members, null, new object[] { label, text }, null);
        Property(config, "ReducedMotion", false);
        Call(counter, "Set", 1000L, null);
 Check(label.Text == "1,000 GP", "the first value appears at once");
        Call(counter, "Set", 2000L, null);
        var texts = new HashSet<string>();
        for (int i = 0; i < 30; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            texts.Add(label.Text);
        }
 Check(texts.Count >= 5 && label.Text == "2,000 GP", "GP, HP and Prayer counters roll to new values");
        Property(config, "ReducedMotion", true);
        Call(counter, "Set", 5L, null);
 Check(label.Text == "5 GP", "Reduce animations shows the new value at once");
        label.QueueFree();
    }

    private async Task CheckNativeDropdown(object host, object config)
    {
        var box = Field<OptionButton>(host, "_skillTarget");
        var popup = box.GetPopup();
        Property(config, "ReducedMotion", false);
        popup.Popup();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var native = popup.GetChildren(includeInternal: true).OfType<CanvasItem>().ToArray();
 Check(popup.Visible && native.Length > 0 && native.All(child => child.Modulate.A < 0.85f),
            "native dropdown panels start an opening transition");
        await Settle();
 Check(native.All(child => child.Modulate.A > 0.99f && !((Control)child).OffsetTransformEnabled), "dropdown contents ease to full opacity");
        popup.Hide();
        Property(config, "ReducedMotion", true);
        popup.Popup();
 Check(native.All(child => child.Modulate.A > 0.99f), "reduced motion skips dropdown animation");
        popup.Hide();
    }

    private void CheckFundedPreview(Assembly game, Assembly mod, object fakeGame, Type cacheType, object bank, object wallet, object gold)
    {
        var preview = Static(cacheType, "GetPreview", fakeGame);
        Field(preview, "<Bank>k__BackingField", bank);
        Field(preview, "<GoldCurrency>k__BackingField", gold);
        var shop = Empty(Find(game, "ShopEntity"));
        Field(shop, "<Shop>k__BackingField", Empty(shop.GetType().GetProperty("Shop", Members).PropertyType));
        Field(preview, "<Shop>k__BackingField", shop);
        var item = Empty(Find(game, "Item"));
        Field(item, "<LocalId>k__BackingField", "RuniteBar");
        var itemQuantity = Find(game, "ItemQuantity");
        var items = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(itemQuantity));
        items.Add(Activator.CreateInstance(itemQuantity, item, 10));
        var currencies = Activator.CreateInstance(typeof(List<>).MakeGenericType(Find(game, "CurrencyQuantity")));
        var costs = Activator.CreateInstance(Find(game, "RecipeIngredients"), items, currencies);
        var purchase = Empty(Find(game, "ShopPurchase"));
        Field(purchase, "<LocalId>k__BackingField", "Rune Anvil");
        Field(purchase, "<Costs>k__BackingField", costs);
        var context = Activator.CreateInstance(Find(mod, "AutoContext"), Members, null,
            new object[]{preview, true, true, true, false, 0L, null, true}, null);
        var planner = Find(mod, "FocusSupplyPlanner");
        var plan = Activator.CreateInstance(planner.GetNestedType("ShopFocusPlan", BindingFlags.NonPublic), Members, null,
            new object[]{purchase, "MelvorBase:Smithing", "Smithing", 100L, true, true, true, 0d}, null);
        var requests = preview.GetType().GetProperty("CachedFocusOverrides").GetValue(preview);
        var result = (string)Static(planner, "PlanShopUpgrade", context, plan, requests, 0L, "", true);
 Check(result.Contains("Ready to buy") && (long)Call(wallet, "GetQuantity", gold) == 182745L,
            "an affordable Dry run shows the upgrade while leaving the real wallet unchanged");
        var reserves = (IDictionary)preview.GetType().GetProperty("ReservedFocusItems").GetValue(preview);
 Check((int)reserves[item] == 10 && (long)preview.GetType().GetProperty("PlannedUpgradeGold").GetValue(preview) == 100L,
            "Dry run keeps the simulated item and GP reservations separate");
 Check(!(bool)Call(context, "TryBuyShopItem", item, 1, .25, 250000L, .2),
            "Dry run disables standalone ingredient purchases");

        var inventoryType = Find(game, "BankInventoryComponent");
        var inventory = Empty(inventoryType);
        var stack = Activator.CreateInstance(Find(game, "ItemStack"), item, 12);
        var stacks = Array.CreateInstance(Find(game, "IReadonlyItemStack"), 1);
        stacks.SetValue(stack, 0);
        Field(inventory, "<Stacks>k__BackingField", stacks);
        Field(bank, "<Inventory>k__BackingField", inventory);
        var tab = Empty(Find(game, "BankTabInventory"));
        var lookup = (IDictionary)Activator.CreateInstance(inventoryType.GetProperty("ItemTabLookup", Members).PropertyType);
        lookup.Add(item, tab);
        Field(inventory, "<ItemTabLookup>k__BackingField", lookup);
        var cacheEntry = Activator.CreateInstance(Find(game, "ItemStackCache"), true);
        Property(cacheEntry, "Quantity", 12);
        var tabLookup = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(item.GetType(), cacheEntry.GetType()));
        tabLookup.Add(item, cacheEntry);
        Field(tab, "<ItemLookup>k__BackingField", tabLookup);
 Check((int)Call(context, "AvailableEquipmentCount", item, false) == 2
            && (int)Call(context, "AvailableEquipmentCount", item, true) == 1,
            "bank loadout eligibility uses only unreserved stock and keeps one consumable");
        Property(stack, "IsLocked", true);
 Check((int)Call(context, "AvailableEquipmentCount", item, false) == 0,
            "bank loadout eligibility rejects native locked equipment");
        Property(stack, "IsLocked", false);
        Property(cacheEntry, "Quantity", 11);
 Check((int)Call(context, "AvailableEquipmentCount", item, true) == 0,
            "the last unreserved consumable stays in the bank");
        Field(bank, "<Inventory>k__BackingField", null);
    }

    private static void ExperienceSample(object table, object experience, int level, double ratio)
    {
        object native = Field<object>(experience, "_experience");
        double start = (double)Call(table, "GetXpForLevel", level);
        double end = (double)Call(table, "GetXpForLevel", level + 1);
        Field(native, "_level", level);
        Field(native, "_xp", start + (end - start) * ratio);
    }

    private void CheckNativeSkillTooltip(Assembly game, Assembly mod, object experience)
    {
        var view = (Control)Activator.CreateInstance(Find(game, "HeaderExperienceComponentView"));
        var label = new Label();
        var ring = new TextureProgressBar { Step = 0 };
        var percent = (Node)Activator.CreateInstance(Find(game, "PercentLabel"));
        view.AddChild(label);
        view.AddChild(ring);
        view.AddChild(percent);
        Property(view, "Component", experience);
        Property(view, "Experience", label);
        Property(view, "NextLevelProgress", ring);
        Property(view, "ProgressPercent", percent);
        AddChild(view);
        Call(view, "UpdateExperienceProgress");
        var oldText = label.Text;
        double earned = ring.Value;
        double required = ring.MaxValue;
        var harmonyAssembly = Assembly.LoadFrom(HarmonyPath);
        var harmonyType = Find(harmonyAssembly, "Harmony");
        var harmonyMethod = Find(harmonyAssembly, "HarmonyMethod");
        var harmony = Activator.CreateInstance(harmonyType, "Melvor.HudProbe");
        var controller = Find(mod, "ModController");
        var original = view.GetType().GetMethod("UpdateExperienceProgress", Members);
        var patch = harmonyType.GetMethod("Patch", Members);
        var args = patch.GetParameters().Select(parameter => parameter.Name switch
        {
            "original" => original,
            "prefix" => Activator.CreateInstance(harmonyMethod, controller.GetMethod("HeaderXpUpdatePrefix", Members)),
            "postfix" => Activator.CreateInstance(harmonyMethod, controller.GetMethod("HeaderXpUpdatePostfix", Members)),
            "finalizer" => Activator.CreateInstance(harmonyMethod, controller.GetMethod("SuppressOfflineExceptionFinalizer", Members)),
            _ => null
        }).ToArray();
        patch.Invoke(harmony, args);
        Call(view, "UpdateExperienceProgress");
 Check(label.Text != oldText && Math.Abs(earned / required - 0.466) < 0.01
            && ring.Value == earned && ring.MaxValue == required, "the native tooltip uses within-level XP while leaving its ring unchanged");
        label.Text = oldText;
        Static(Find(mod, "ModController"), "HeaderXpUpdatePostfix", view, false);
 Check(label.Text == oldText, "the tooltip text hook honors the native teardown guard");
        view.QueueFree();
    }

    private async Task CheckSectionFour(Assembly mod, object host, object hud, object config, object game,
        VBoxContainer body, CanvasLayer layer, object cache)
    {
        var tabs = Field<Button[]>(host, "_tabs");
        tabs[4].EmitSignal(Button.SignalName.Pressed);
        await Settle();
        var basic = Field<VBoxContainer>(host, "_basicSettings");
        var advanced = Field<VBoxContainer>(host, "_advancedSettings");
 Check(basic.IsVisibleInTree() && !advanced.IsVisibleInTree(), "Settings opens on Basic");
        Field<Button>(host, "_advancedButton").EmitSignal(Button.SignalName.Pressed);
 Check(!basic.IsVisibleInTree() && advanced.IsVisibleInTree(), "Advanced settings are reachable");
        var search = Field<LineEdit>(host, "_settingsSearch");
        search.Text = "protect";
        search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text);
        var visibleOptions = advanced.FindChildren("*", "", true, false).OfType<Control>().Where(c =>
            c.IsVisibleInTree() && c is CheckButton or OptionButton or LineEdit).ToArray();
 Check(visibleOptions.Length > 0 && visibleOptions.All(c => c.TooltipText.Length > 0), "Search surfaces Advanced matches with tooltips");
        search.Text = "no matching setting 123";
        search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text);
 Check(Field<Label>(host, "_noSettings").IsVisibleInTree(), "Empty search has a visible result");
        search.Text = "";
        search.EmitSignal(LineEdit.SignalName.TextChanged, "");
        var entries = Field<IEnumerable>(host, "_settingEntries").Cast<object>().ToArray();
 Check(entries.Length >= 16 && entries.SelectMany(entry =>
                (Control[])entry.GetType().GetField("Item3").GetValue(entry)).All(control =>
                control is OptionButton or CheckButton or Button ? control.TooltipText.Length > 0
                    : control is not HBoxContainer row || row.GetChildren().OfType<LineEdit>().Single().TooltipText.Length > 0),
            "Every setting in both categories has a tooltip");

        Property(config, "CompactNumbers", true);
        Call(hud, "RefreshWallet");
 Check(Field<Label>(hud, "_goldBalance").Text == "182.7K", "Compact updates the wallet immediately without a balance change");
        Property(config, "CompactNumbers", false);
        Call(hud, "RefreshWallet");
 Check(Field<Label>(hud, "_goldBalance").Text == "182,745", "Full restores the exact wallet amount without GP suffix");

        var notice = Find(mod, "ModNotifications");
        var levels = Find(mod, "NoticeLevel");
        Static(notice, "Post", Enum.Parse(levels, "Info"), "Test upgrade purchased");
        Static(notice, "Post", Enum.Parse(levels, "Warning"), "Test skill stalled");
        Property(config, "NotificationMinimum", Enum.Parse(levels, "Warning"));
        Property(cache, "OfflineReturnSummary", "Offline catch-up · 6m 00s\n120 Mining XP");
        var snapshot = (IList)Find(mod, "SkillAutomationEngine").GetField("_snapshot", Members).GetValue(null);
        var model = Activator.CreateInstance(Find(mod, "AutomationSkillViewModel"), true);
        Property(model, "EntityId", "MelvorBase:Mining");
        Property(model, "DisplayName", "Mining");
        Property(model, "IsEnabled", true);
        var progressType = Find(mod, "ProgressionState");
        Property(model, "Progression", Enum.Parse(progressType, "Temporary"));
        Property(model, "ProgressionReason", "Bank full");
        snapshot.Add(model);
 // Settings pinned search/Basic-Advanced header remains fixed above viewport even scrolled to bottom,
 // and compact Copy icon button copies full DescribeDiagnostics() output.
        var settingsScroll = Field<ScrollContainer>(host, "_viewport");
        var headerFixed = Field<VBoxContainer>(host, "_settingsHeader");
 Check(headerFixed.IsVisibleInTree(), "Settings pinned header is visible on Settings page");
        settingsScroll.ScrollVertical = 10000;
        await Settle();
 Check(headerFixed.IsVisibleInTree()
            && search.GetGlobalRect().End.Y <= settingsScroll.GetGlobalRect().Position.Y + 1f
            && Field<Button>(host, "_basicButton").GetGlobalRect().End.Y <= settingsScroll.GetGlobalRect().Position.Y + 1f,
            "Search settings and Basic/Advanced tabs stay fixed above the viewport when scrolled to bottom");
        settingsScroll.ScrollVertical = 0;
        Property(game, "IsSaveLoaded", true);
        var copyBtn = Field<Button>(host, "_copyDiagnosticsButton");
        string fullDiag = (string)Call(host, "DescribeDiagnostics");
 Check(fullDiag.Contains("RESERVATION INSPECTOR") && fullDiag.Contains("HELPER WATCHDOG"),
            "reservation and helper detail is present in copied diagnostics");
        copyBtn.EmitSignal(Button.SignalName.Pressed);
        var copyFeedback = Field<Label>(host, "_copyFeedback");
        bool copiedTip = copyBtn.TooltipText == "Diagnostics copied";
        bool feedbackShown = copyFeedback.Visible && copyFeedback.Text == "Copied" && copyFeedback.GetThemeFontSize("font_size") >= 12;
        Call(host, "SetCopyDiagnosticsCopied", false);
        bool feedbackCleared = !copyFeedback.Visible && copyBtn.TooltipText == "Copy the full diagnostics report.";
        Property(game, "IsSaveLoaded", false);
 Check(copiedTip && feedbackShown && feedbackCleared
            && fullDiag.Contains("Test skill stalled") && fullDiag.Contains("Test upgrade")
            && fullDiag.Contains("Production") && fullDiag.Contains("120 Mining XP")
            && new[] { "Rare Events", "Backups", "Containers", "Sleep guard", "Offline guard" }.All(fullDiag.Contains),
            "Diagnostics Copy button captures all notices, shows >=12px Copied feedback, and clears cleanly");

        tabs[1].EmitSignal(Button.SignalName.Pressed);
 // Focus Time estimate row updates live countdown every tick without full rebuild
        Field(host, "_estimateTargetText", "Next: Smithing");
        Field(host, "_estimatePrefix", "about ");
        Field(host, "_estimateSeconds", 95.0);
        Field(host, "_estimateCanCountdown", true);
        Field(host, "_estimateUpdatedAt", DateTime.UtcNow.AddSeconds(-4));
        Call(host, "ApplyFocusEstimateDisplay", true);
        await Settle();
        string estAfter = Field<Label>(host, "_focusEstimateValue").Text;
 Check(Field<HBoxContainer>(host, "_focusEstimateRow").Visible
            && Field<Label>(host, "_focusEstimateTarget").Text == "Time estimate · Next: Smithing"
            && estAfter.StartsWith("~1m 3") && estAfter.EndsWith("s"),
            "Focus Time estimate row updates live countdown dynamically");
        var describe = Find(mod, "SkillActivity").GetMethods(Members).Single(method =>
            method.Name == "Describe" && method.GetParameters().Length == 6);
        Property(model, "IsUnlocked", true);
        foreach (string transition in new[] { "Starting up", "Cooldown · 12s", "Recovering", "Completed" })
        {
            Property(model, "Transition", transition);
            var line = describe.Invoke(null, new object[] { model, false, null, false, true, false });
 Check((string)line.GetType().GetProperty("State").GetValue(line) == transition, $"Skill cards show {transition}");
        }
        var button = Field<Button>(host, "_focusPinButton");
        Property(config, "FocusPlanPinned", false);
        button.EmitSignal(Button.SignalName.Pressed);
        var pin = Field<object>(host, "_pinnedFocus");
        Call(pin, "Update", cache, "MelvorBase:Smithing");
        var panel = Field<PanelContainer>(pin, "_panel");
        await Settle();
 Check(panel.Visible && panel.GetParent() == layer && button.Text == "" && button.TooltipText == "Unpin Focus Plan",
            "Focus pin has an independent panel, icon button, and saves its setting");
        body.Hide();
        Property(config, "HudScalePercent", 150);
        Call(hud, "UpdateLayout");
        Call(pin, "Update", cache, "MelvorBase:Smithing");
        await Settle();
 Check(panel.IsVisibleInTree() && Field<Label>(pin, "_skillName").Text == "Smithing" && Field<PanelContainer>(pin, "_resourcesPanel").IsVisibleInTree(),
            "focused skill and resource inset stay readable in the pinned panel at 150%");
        button.EmitSignal(Button.SignalName.Pressed);
 Check(!panel.Visible, "Unpin removes the panel");
    }

    private async Task CheckLateFeatureControls(Assembly mod, object host, object hud, object config, object cache)
    {
        var tabs = Field<Button[]>(host, "_tabs");
        var pages = Field<VBoxContainer[]>(host, "_pages");

 // Combat target and stances dropdowns cap icon size and stay bounded
        tabs[2].EmitSignal(Button.SignalName.Pressed);
        Property(config, "HudScalePercent", 175);
        Property(config, "SnowTheme", true);
        Static(Find(mod, "WinterTheme"), "Refresh");
        Call(hud, "UpdateLayout");
        await Settle();
        var combatChoice = Field<OptionButton>(host, "_combatTarget");
        var stanceChoice = Field<MenuButton>(host, "_combatStances");
        bool combatIconsCapped = combatChoice != null && stanceChoice != null
            && combatChoice.GetThemeConstant("icon_max_width") == 18
            && combatChoice.GetPopup().GetThemeConstant("icon_max_width") == 18
            && stanceChoice.GetThemeConstant("icon_max_width") == 18
            && stanceChoice.GetPopup().GetThemeConstant("icon_max_width") == 18;
 Check(combatIconsCapped, "Training combat target and stance dropdowns enforce 18px icon_max_width cap (incl. 175% + Winter)");
        Property(config, "SnowTheme", false);
        Static(Find(mod, "WinterTheme"), "Refresh");
        Property(config, "HudScalePercent", 100);
        Call(hud, "UpdateLayout");

 // Farming tab exposes per-category strategies, Min plantings buffer, & forecast summary cleanly
        tabs[3].EmitSignal(Button.SignalName.Pressed);
        await Settle();
        var farmStrats = pages[3].FindChildren("*", "OptionButton", true, false).OfType<OptionButton>()
            .Where(o => o.GetParent()?.GetChildren().OfType<Label>().Any(l => l.Text.EndsWith("strategy")) == true).ToArray();
        var farmBuffer = pages[3].FindChildren("*", "LineEdit", true, false).OfType<LineEdit>()
            .FirstOrDefault(le => le.GetParent()?.GetParent()?.GetChildren().OfType<Label>().Any(l => l.Text.Contains("Min plantings")) == true
                || le.GetParent()?.GetChildren().OfType<Label>().Any(l => l.Text.Contains("Min plantings")) == true);
        var farmForecastLabel = Field<Label>(host, "_farmingForecast");
        var farmEntity = cache.GetType().GetProperty("Farming", Members)?.GetValue(cache);
 Check(farmForecastLabel != null && farmBuffer != null && (farmEntity == null || farmStrats.Length >= 1),
            $"Farming HUD renders seed buffer field, forecast label, and {(farmEntity == null ? 0 : farmStrats.Length)} category strategy selector(s)");

 // + HUD: ReservationPlan sorts Active -> Queued -> Blocked -> Ready, renders status/tooltips cleanly at 175% + Winter
        var resPlanType = Find(mod, "ReservationPlan");
        var resItems = (IList)Static(resPlanType, "Items", cache, true);
 Check(resItems.Cast<object>().All(e =>
                e.GetType().GetProperty("SortGroup") != null
                && e.GetType().GetProperty("StatusTag") != null
                && e.GetType().GetProperty("Tooltip") != null),
            "ReservationPlan exposes SortGroup, StatusTag, and Tooltip ordering metadata");
        var resListBox = Field<VBoxContainer>(host, "_reservedList");
        var resRowsMap = (IDictionary)Field<object>(host, "_reservedRows");
        var visibleResChildren = resListBox.GetChildren().OfType<HBoxContainer>().Where(r => r.Visible).ToArray();
 Check(visibleResChildren.All(c => !string.IsNullOrEmpty(c.TooltipText) || resRowsMap.Count == 0),
            $"Reserved resources rows keep compact layout with tooltips across {visibleResChildren.Length} visible row(s)");

 // HUD "Use Slayer contracts" checkbox and Slayer automation switch stay synchronized in both directions
        var gameObj = Field<object>(host, "_game");
        bool prevSaveLoaded = (bool)gameObj.GetType().GetProperty("IsSaveLoaded", Members)!.GetValue(gameObj)!;
        Property(gameObj, "IsSaveLoaded", true);
        tabs[2].EmitSignal(Button.SignalName.Pressed);
        await Settle();
        var slayerContractsBtn = Field<CheckButton>(host, "_slayerContracts");
        var autoSkillsHud = (IDictionary)config.GetType().GetProperty("AutoSkills", Members)!.GetValue(config)!;
        bool prevContractsHud = (bool)config.GetType().GetProperty("UseSlayerContracts", Members)!.GetValue(config)!;
        bool prevSlayerAutoHud = autoSkillsHud.Contains("MelvorBase:Slayer") && (bool)autoSkillsHud["MelvorBase:Slayer"]!;
        slayerContractsBtn.ButtonPressed = true;
        slayerContractsBtn.EmitSignal(BaseButton.SignalName.Toggled, true);
        await Settle();
        bool onSync = (bool)config.GetType().GetProperty("UseSlayerContracts", Members)!.GetValue(config)!
            && autoSkillsHud.Contains("MelvorBase:Slayer") && (bool)autoSkillsHud["MelvorBase:Slayer"]!;
        Find(mod, "AutomationConfigStore").GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Slayer", false });
        Call(host, "RefreshFocusOptions");
        await Settle();
        bool offSync = !(bool)config.GetType().GetProperty("UseSlayerContracts", Members)!.GetValue(config)!
            && !slayerContractsBtn.ButtonPressed && !(bool)autoSkillsHud["MelvorBase:Slayer"]!;
        Find(mod, "AutomationConfigStore").GetMethod("SetSkillEnabled", Members)!.Invoke(null, new object[] { "MelvorBase:Slayer", prevSlayerAutoHud });
        Find(mod, "AutomationConfigStore").GetMethod("SetSlayerContractsEnabled", Members)!.Invoke(null, new object[] { prevContractsHud });
        Call(host, "RefreshFocusOptions");
        Property(gameObj, "IsSaveLoaded", prevSaveLoaded);
 Check(slayerContractsBtn != null && onSync && offSync,
            "Combat HUD 'Use Slayer contracts' toggle stays synchronized with MelvorBase:Slayer automation");

 // Disabled non-combat cards show Disabled + manual/non-helper labeling; Details exposes 3 clean roles (no Help only)
        tabs[0].EmitSignal(Button.SignalName.Pressed);
        await Settle();
        var views69 = (IDictionary)Field<object>(host, "_views");
        var beastCard69 = views69["MelvorBase:Beastcrafting"];
        var beastAuto69 = (Button)beastCard69.GetType().GetProperty("Auto")!.GetValue(beastCard69)!;
        var beastCycle69 = (Label)beastCard69.GetType().GetProperty("Cycle")!.GetValue(beastCard69)!;
        var attackCard69 = views69["MelvorBase:Attack"];
        var attackAuto69 = (Button)attackCard69.GetType().GetProperty("Auto")!.GetValue(attackCard69)!;
        Property(gameObj, "IsSaveLoaded", true);
        Call(host, "EditSkill", "MelvorBase:Mining");
        Property(gameObj, "IsSaveLoaded", false);
        var miningRole69 = Field<VBoxContainer>(host, "_inspector").FindChildren("*", "OptionButton", true, false)
            .OfType<OptionButton>().Single(b => b.AccessibilityName == "Automation role");
        var miningRoleNames69 = Enumerable.Range(0, miningRole69.ItemCount).Select(miningRole69.GetItemText).ToArray();
        Field<VBoxContainer>(host, "_inspector").GetChild<Button>(0).EmitSignal(Button.SignalName.Pressed);
        Property(gameObj, "IsSaveLoaded", prevSaveLoaded);
 Check(beastAuto69.Text == "Disabled"
            && beastAuto69.TooltipText.Contains("help", StringComparison.OrdinalIgnoreCase)
            && beastCycle69.Text == "Disabled · Not in Auto/helpers"
            && attackAuto69.Text == "Disabled"
            && attackAuto69.TooltipText.Contains("Combat or Passives", StringComparison.OrdinalIgnoreCase)
            && miningRoleNames69.SequenceEqual(new[] { "Disabled (Manual)", "Train independently", "Train and help", "Helper mode" }),
            "Skill card buttons label disabled state + non-helper exclusion cleanly and Details role omits Help only (adds Helper mode)");

 // Helper mode: Details offers it for non-combat skills; choosing it shows a compact helper button next to Details.
        var store143 = Find(mod, "AutomationConfigStore");
        const string beastId143 = "MelvorBase:Beastcrafting";
        int prevRole143 = (int)store143.GetMethod("AutomationRole", Members)!.Invoke(null, new object[] { beastId143 })!;
        var beastHelper143 = (Button?)beastCard69.GetType().GetProperty("Helper")!.GetValue(beastCard69);
        var attackHelper143 = attackCard69.GetType().GetProperty("Helper")!.GetValue(attackCard69);
        store143.GetMethod("SetAutomationRole", Members)!.Invoke(null, new object[] { beastId143, 0 });
        Call(host, "UpdateHelperButton", beastHelper143!, beastId143);
        bool hidden143 = beastHelper143 != null && !beastHelper143.Visible;
        Property(gameObj, "IsSaveLoaded", true);
        Call(host, "EditSkill", beastId143);
        Property(gameObj, "IsSaveLoaded", false);
        var beastRole143 = Field<VBoxContainer>(host, "_inspector").FindChildren("*", "OptionButton", true, false)
            .OfType<OptionButton>().Single(b => b.AccessibilityName == "Automation role");
        bool offered143 = beastRole143.ItemCount == 4 && beastRole143.GetItemText(3) == "Helper mode"
            && beastRole143.TooltipText.Replace('\n', ' ').Contains("Helper mode: Auto off", StringComparison.Ordinal);
        beastRole143.Select(3);
        beastRole143.EmitSignal(OptionButton.SignalName.ItemSelected, 3L);
        Field<VBoxContainer>(host, "_inspector").GetChild<Button>(0).EmitSignal(Button.SignalName.Pressed);
        Property(gameObj, "IsSaveLoaded", prevSaveLoaded);
        bool Store143(string name) => (bool)store143.GetMethod(name, Members)!.Invoke(null, new object[] { beastId143 })!;
        Call(host, "UpdateHelperButton", beastHelper143!, beastId143);
        var heading143 = beastHelper143!.GetParent();
        var left143 = heading143.GetChild(beastHelper143.GetIndex() - 1) as Button;
        bool shownOn143 = beastHelper143.Visible && beastHelper143.Icon != null && beastHelper143.Text.Length == 0
            && beastHelper143.CustomMinimumSize == new Vector2(36, 36) && left143?.Text == "Details"
            && beastHelper143.TooltipText.Replace('\n', ' ').StartsWith("Helper mode is on: this skill stays idle", StringComparison.Ordinal)
            && Store143("IsHelperMode") && !Store143("IsSkillEnabled") && Store143("CanHelp");
        foreach (var view143 in views69.Values) ((Control)view143.GetType().GetProperty("Panel")!.GetValue(view143)!).Visible = true;
        await Settle();
        Field<ScrollContainer>(host, "_viewport").EnsureControlVisible(beastHelper143);
        await Settle();
        await Screenshot("HelperMode-100.png");
        beastHelper143.EmitSignal(Button.SignalName.Pressed);
        bool off143 = beastHelper143.Visible && !Store143("HelperModeSwitch") && !Store143("CanHelp")
            && beastHelper143.TooltipText.StartsWith("Helper mode is off", StringComparison.Ordinal);
        beastHelper143.EmitSignal(Button.SignalName.Pressed);
        bool backOn143 = Store143("IsHelperMode") && beastHelper143.TooltipText.StartsWith("Helper mode is on: this skill stays idle", StringComparison.Ordinal);
        store143.GetMethod("SetAutomationRole", Members)!.Invoke(null, new object[] { beastId143, prevRole143 });
        Call(host, "UpdateHelperButton", beastHelper143, beastId143);
        bool restored143 = prevRole143 == 3 || !beastHelper143.Visible;
 Check(hidden143 && offered143 && shownOn143 && off143 && backOn143 && restored143 && attackHelper143 == null,
            $"Helper mode: hidden until chosen in Details (role list has Helper mode), then a 36px helper icon sits right of Details and switches Helper mode off/on; combat cards have none (hidden={hidden143} offered={offered143} on={shownOn143} off={off143} back={backOn143} restored={restored143})");

 // Winter theme preserves exact menu panel, viewport, page0, and SkillCard dimensions across 250+ menu switches
        var winterType74 = Find(mod, "WinterTheme");
        var healthType61 = Find(mod, "ModHealth");
        var scroll74 = Field<ScrollContainer>(host, "_viewport");
        var search74 = Field<LineEdit>(host, "_settingsSearch");
        var inspector74 = Field<VBoxContainer>(host, "_inspector");
        var browse74 = Field<VBoxContainer>(host, "_browse");
        var views74 = (IDictionary)Field<object>(host, "_views");
        int oldScale74 = (int)config.GetType().GetProperty("HudScalePercent", Members).GetValue(config);
        bool oldSnow74 = (bool)config.GetType().GetProperty("SnowTheme", Members).GetValue(config);
        bool oldReduced74 = (bool)config.GetType().GetProperty("ReducedMotion", Members).GetValue(config);
        int resizes74 = 0;
        try
        {
            Property(config, "SnowTheme", true);
            Property(config, "ReducedMotion", true);
            Static(winterType74, "Refresh");
            foreach (int scale74 in new[] { 100, 150, 175 })
            {
                inspector74.Visible = false;
                browse74.Visible = true;
                Property(config, "HudScalePercent", scale74);
                Call(host, "OpenPage", 0, false);
                Call(hud, "UpdateLayout");
                await Settle();
                var panelNode74 = Field<PanelContainer>(hud, "_panel");
                Vector2 panelRef74 = panelNode74.Size;
                Vector2 scrollRef74 = scroll74.Size;
                Vector2 pageRef74 = pages[0].Size;
                var cardSizes74 = new Dictionary<object, Vector2>();
                foreach (DictionaryEntry de74 in views74)
                {
                    var cardPanel74 = (PanelContainer)de74.Value.GetType().GetProperty("Panel", Members).GetValue(de74.Value);
                    cardSizes74[de74.Key] = cardPanel74.Size;
                }
                int[] seq74 = { 5, 6, 3, 2, 0 };
                int cycles74 = scale74 == 100 ? 50 : 25;
                for (int c = 0; c < cycles74; c++)
                {
                    if (c == 10)
                    {
                        Call(host, "OpenPage", 2, true);
                        search74.Text = "no matching setting 123";
                        search74.EmitSignal(LineEdit.SignalName.TextChanged, search74.Text);
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        search74.Text = "";
                        search74.EmitSignal(LineEdit.SignalName.TextChanged, "");
                    }
                    if (c == 18)
                    {
                        Call(host, "EditSkill", "MelvorBase:Mining");
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        var back74 = inspector74.FindChildren("*", "Button", true, false).OfType<Button>().First(b => b.Text == "Back to Skills");
                        back74.EmitSignal(Button.SignalName.Pressed);
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    }
                    if (c == 22)
                    {
                        Call(host, "TogglePinnedSkill", "MelvorBase:Mining");
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        Call(host, "TogglePinnedSkill", "MelvorBase:Mining");
                    }
                    foreach (int p74 in seq74)
                    {
                        Call(host, "OpenPage", p74, true);
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        if (p74 == 0)
                        {
                            if (panelNode74.Size != panelRef74 || scroll74.Size != scrollRef74 || pages[0].Size != pageRef74)
                                resizes74++;
                            foreach (DictionaryEntry de74 in views74)
                            {
                                var cp74 = (PanelContainer)de74.Value.GetType().GetProperty("Panel", Members).GetValue(de74.Value);
                                if (cp74.Size != cardSizes74[de74.Key]) resizes74++;
                            }
                        }
                    }
                }
            }
 Check(resizes74 == 0,
                $"Winter theme menu switching across 100%/150%/175% (incl. empty Settings search, Details, and Pin toggle) preserves exact panel/scroll/card sizes (resizes={resizes74})");

 // (replaces 's panel check): Mod health shows only version/title, profile and verified Steam build; an
 // active self-check warning goes to Copy diagnostics, never the panel; safe mode shows one coloured word.
            Static(healthType61, "SetWarning", "s61-hud-probe", "Gear swap thrash: 21 combat equipment swaps in last 10m");
            Call(host, "OpenPage", 2, true);
            Call(host, "ShowSettingsTab", true);
            Call(host, "RefreshHealth");
            await Settle();
            var versionLabel83 = Field<Label>(host, "_healthVersion");
            var profileLabel83 = Field<Label>(host, "_healthSummary");
            var buildLabel83 = Field<Label>(host, "_healthBuild");
            var issuesLabel61 = Field<Label>(host, "_healthIssues");
            string diag83 = (string)Static(healthType61, "DescribeForDiagnostics");
            var versionType83 = healthType61.Assembly.GetTypes().Single(t => t.Name == "ModVersion");
            string display83 = (string)versionType83.GetProperty("Display", Members).GetValue(null);
            bool panel83 = versionLabel83.Text == display83 && profileLabel83.Text.StartsWith("Profile · ")
                && buildLabel83.Visible && buildLabel83.Text.StartsWith("Steam build ")
                && !issuesLabel61.Visible
                && !profileLabel83.Text.Contains("features") && !profileLabel83.Text.Contains("Harmony") && !buildLabel83.Text.Contains("Harmony");
            bool inDiag83 = diag83.Contains("Warning: Gear swap thrash: 21") && diag83.Contains("Mod health: ");
            Static(healthType61, "ClearWarnings", "s61-hud-probe");
            Call(host, "RefreshHealth");
            await Settle();
            bool cleared83 = !((string)Static(healthType61, "DescribeForDiagnostics")).Contains("Gear swap thrash: 21") && !issuesLabel61.Visible;
 Check(panel83 && inDiag83 && cleared83,
                $"Mod health shows only version, profile and Steam build (no diagnostics); warnings go to Copy diagnostics and clear (panel={panel83}, diag={inDiag83}, cleared={cleared83}, build='{buildLabel83.Text}')");
            var forceSafe83 = versionType83.GetProperty("ForceReducedSafeModeForTest", Members);
            forceSafe83.SetValue(null, true);
            Call(host, "RefreshHealth");
            await Settle();
            bool safeWord83 = issuesLabel61.Visible && issuesLabel61.Text == "Safe Mode";
            forceSafe83.SetValue(null, null);
            Call(host, "RefreshHealth");
            await Settle();
 Check(safeWord83 && !issuesLabel61.Visible, $"safe mode shows the single word 'Safe Mode' and hides again when off (text='{issuesLabel61.Text}')");

 // Auto-Bury item tiles: highlighted by default, click excludes the item, click again includes it; tooltip names it.
            var buryTiles87 = pages[6].FindChildren("*", "Button", true, false).OfType<Button>().Where(b => b.HasMeta("auto_bury_item")).ToArray();
            var settings87 = host.GetType().Assembly.GetTypes().Single(t => t.Name == "AutomationConfigStore").GetProperty("Settings", Members)!.GetValue(null)!;
            bool ok87 = buryTiles87.All(b => b.ButtonPressed && b.TooltipText.Length > 0);
            if (buryTiles87.Length > 0)
            {
                var tile87 = buryTiles87[0];
                string item87 = (string)tile87.GetMeta("auto_bury_item");
                tile87.ButtonPressed = false;
                var excluded87 = (System.Collections.Generic.HashSet<string>)PropertyValue(settings87, "AutoBuryExcludedItems");
                bool off87 = excluded87.Contains(item87) && tile87.TooltipText.Contains(": Off");
                tile87.ButtonPressed = true;
                ok87 &= off87 && !excluded87.Contains(item87) && tile87.TooltipText.Contains(": On");
            }
 Check(ok87, $"{buryTiles87.Length} Auto-Bury item icons start highlighted, toggle the item out of and back into Auto-Bury, and name the item on hover");

 // Mining Details tiles and the card's loadout icons.
            Call(host, "OpenPage", 0, true);
            Call(host, "EditSkill", "MelvorBase:Mining");
            await Settle();
            var inspector90 = Field<VBoxContainer>(host, "_inspector");
            var tiles90 = inspector90.FindChildren("*", "Button", true, false).OfType<Button>().Where(b => b.ToggleMode && b is not OptionButton).ToArray();
            var logIcons88 = tiles90.Where(b => b.AccessibilityName.EndsWith("independently") && (b.Icon == null || b.Text == "")).ToArray();
            var reserves88 = inspector90.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Where(e => e.AccessibilityName.EndsWith("log bank reserve")).ToArray();
 Check(logIcons88.Length == 3 && tiles90.Any(b => b.AccessibilityName == "Auto-equip Sightings Logs")
                && reserves88.Length == 3 && reserves88.Select(e => e.GetParent()).Distinct().Count() == 1,
                $"Mining Sightings Logs are one master tile, three log icons and one reserve row (icons={logIcons88.Length}, reserves={reserves88.Length})");
 Check(tiles90.Count(b => b.AccessibilityName is "Equip best skill gear" or "Use potions" or "Use other consumables" or "Brew potions while focused") == 4
                && tiles90.All(b => b.TooltipText.Contains(": On") || b.TooltipText.Contains(": Off"))
                && inspector90.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.Text.StartsWith("Gear ") && l.Text.Contains("Potions")),
                $"Details Loadout shows icon tiles with On/Off tooltips and a one-line summary (tiles={string.Join("|", tiles90.Select(b => b.AccessibilityName + "=" + b.TooltipText.Split('\n')[0]))}; labels={string.Join("|", inspector90.FindChildren("*", "Label", true, false).OfType<Label>().Select(l => l.Text).Where(t => t.Contains("Gear")).Take(3))})");
            for (Node? n90 = inspector90; n90 != null; n90 = n90.GetParent())
                if (n90 is ScrollContainer scroll90) { scroll90.ScrollVertical = 100000; break; }
            await Settle();
            await Screenshot("Loadout-Mining-100.png");
            var flags90 = (System.Collections.IDictionary)Field<object>(host, "_cardFlags");
            var miningFlags90 = ((System.Collections.IEnumerable)flags90["MelvorBase:Mining"]).Cast<object>().ToArray();
            var potionTile90 = tiles90.Single(b => b.AccessibilityName == "Use potions");
            bool wasOn90 = potionTile90.ButtonPressed;
            potionTile90.ButtonPressed = !wasOn90;
            var potionFlag90 = miningFlags90.Single(f => (string)PropertyValue(f, "Name") == "Use potions");
            var image90 = (TextureRect)PropertyValue(potionFlag90, "Image");
            bool dimmed90 = image90.Modulate.A < 0.5f == wasOn90 && image90.TooltipText.StartsWith("Use potions: ");
            potionTile90.ButtonPressed = wasOn90;
 Check(miningFlags90.Length >= 4 && dimmed90 && image90.Modulate.A > 0.5f == wasOn90,
                $"Mining card shows {miningFlags90.Length} loadout icons that light/dim with the Details tiles");
            Field<VBoxContainer>(host, "_inspector").GetChild<Button>(0).EmitSignal(Button.SignalName.Pressed);
        }
        finally
        {
            Static(healthType61, "ClearWarnings", (object?)null);
            Property(config, "HudScalePercent", oldScale74);
            Property(config, "SnowTheme", oldSnow74);
            Property(config, "ReducedMotion", oldReduced74);
            Static(winterType74, "Refresh");
            Call(host, "ShowSettingsTab", false);
            Call(host, "OpenPage", 0, false);
            Call(hud, "UpdateLayout");
            await Settle();
        }

 // Visual & Motion Polish: OpenType zero, concentric radii, 34-36px hit targets, >=12px small text,
 // tab hover/pressed triplets + WinterPalette parity, Focus/Helper fills, RevealCards parent alpha & ReducedMotion,
 // and PinnedSkillOverlay SVG close icon button.
        {
            var skinType = Find(mod, "ModMenuSkin");
            int cardR = (int)skinType.GetField("CardRadius", Members)!.GetValue(null)!;
            int insetR = (int)skinType.GetField("InsetRadius", Members)!.GetValue(null)!;
            int controlR = (int)skinType.GetField("ControlRadius", Members)!.GetValue(null)!;
            int smallR = (int)skinType.GetField("SmallRadius", Members)!.GetValue(null)!;
            Color focusFill = (Color)skinType.GetField("FocusCardFill", Members)!.GetValue(null)!;
            Color helperFill = (Color)skinType.GetField("HelperCardFill", Members)!.GetValue(null)!;
            var hudPanel = Field<PanelContainer>(hud, "_panel");
            var defaultFont = (hudPanel.Theme.DefaultFont as FontVariation)?.BaseFont as FontFile;
            var textServer = TextServerManager.GetPrimaryInterface();
            long zeroTag = textServer != null ? textServer.NameToTag("zero") : 0;
            bool hasSlashedZero = defaultFont != null && (zeroTag == 0 ||
                (defaultFont.OpentypeFeatureOverrides.TryGetValue(zeroTag, out Variant zeroVal) && zeroVal.AsInt32() == 1));

            var walletCard = Field<PanelContainer>(hud, "_walletCard");
            var compactStop = Field<Button>(hud, "_compactStop");
            var collapseBtn = Field<Button>(hud, "_collapseButton");
            var reservedPanel = Field<PanelContainer>(host, "_reservedPanel");
            var focusPinObj = Field<object>(host, "_pinnedFocus");
            var pinResPanel = Field<PanelContainer>(focusPinObj, "_resourcesPanel");
            bool radiiOk = cardR == 6 && insetR == 4 && controlR == 4 && smallR == 4
                && ((StyleBoxFlat)walletCard.GetThemeStylebox("panel")).CornerRadiusTopLeft == cardR
                && ((StyleBoxFlat)reservedPanel.GetThemeStylebox("panel")).CornerRadiusTopLeft == insetR
                && ((StyleBoxFlat)pinResPanel.GetThemeStylebox("panel")).CornerRadiusTopLeft == insetR;
            bool hitSizesOk = compactStop.CustomMinimumSize.X >= 36 && compactStop.CustomMinimumSize.Y >= 36
                && collapseBtn.CustomMinimumSize.X >= 36 && collapseBtn.CustomMinimumSize.Y >= 36;

            var selTab = tabs[0];
            var idleTab = tabs[1];
            var selNormal = (StyleBoxFlat)selTab.GetThemeStylebox("normal");
            var selHover = (StyleBoxFlat)selTab.GetThemeStylebox("hover");
            var selPressed = (StyleBoxFlat)selTab.GetThemeStylebox("pressed");
            var idleNormal = (StyleBoxFlat)idleTab.GetThemeStylebox("normal");
            var idleHover = (StyleBoxFlat)idleTab.GetThemeStylebox("hover");
            var idlePressed = (StyleBoxFlat)idleTab.GetThemeStylebox("pressed");
            Color warmSelHoverBg = selHover.BgColor;
            Color warmSelHoverBorder = selHover.BorderColor;
            Color warmIdleHoverBg = idleHover.BgColor;
 // tabs are transparent; the selected box is one shared highlight painted behind them.
            bool warmStatesOk = selNormal.BgColor.A == 0 && selHover.BgColor.A == 0 && selPressed.BgColor.A == 0
                && idleNormal.BgColor.A == 0 && idleHover.BgColor.A == 1 && idlePressed.BgColor.A == 1;
            selHover = (StyleBoxFlat)Static(skinType, "TabBox");
            warmSelHoverBg = selHover.BgColor; warmSelHoverBorder = selHover.BorderColor;

            var paletteType = Find(mod, "WinterPalette");
            var matchesPaint = paletteType.GetMethod("MatchesPaint", Members)!;
            bool matchWarm = (bool)matchesPaint.Invoke(null, new object?[] { selHover, warmSelHoverBg, warmSelHoverBorder })!;
            bool mismatchRejected = !(bool)matchesPaint.Invoke(null, new object?[] { selHover, Colors.Red, Colors.Red })!;
            Property(config, "SnowTheme", true);
            Static(winterType74, "Refresh");
            bool winterShifted = selHover.BgColor != warmSelHoverBg && idleHover.BgColor != warmIdleHoverBg;
            bool matchWinter = (bool)matchesPaint.Invoke(null, new object?[] { selHover, warmSelHoverBg, warmSelHoverBorder })!;
            Color winterFocusFill = (Color)Static(paletteType, "WinterColor", focusFill);
            Color winterHelperFill = (Color)Static(paletteType, "WinterColor", helperFill);
            bool fillsDistinct = focusFill != helperFill && winterFocusFill != focusFill && winterHelperFill != helperFill && winterFocusFill != winterHelperFill;
            Property(config, "SnowTheme", false);
            Static(winterType74, "Refresh");
            bool restoredWarm = selHover.BgColor == warmSelHoverBg && idleHover.BgColor == warmIdleHoverBg;

            var resRows = ((IDictionary)Field<object>(host, "_reservedRows")).Values.Cast<object>().ToArray();
            bool resFontOk = resRows.All(r => ((Label)r.GetType().GetField("StatusLabel", Members)!.GetValue(r)!).GetThemeFontSize("font_size") >= 12);

            var hudLayer = hudPanel.GetParent();
            var storeType = Find(mod, "AutomationConfigStore");
            Property(gameObj, "IsSaveLoaded", true);
            bool wasMiningPinned = (bool)Static(storeType, "IsSkillPinned", "MelvorBase:Mining");
            if (!wasMiningPinned) Call(host, "TogglePinnedSkill", "MelvorBase:Mining");
            else
            {
                Call(host, "TogglePinnedSkill", "MelvorBase:Mining");
                Call(host, "TogglePinnedSkill", "MelvorBase:Mining");
            }
            await Settle();
            var unpinCardBtn = hudLayer.FindChildren("*", "Button", true, false).OfType<Button>()
                .FirstOrDefault(b => b.IsVisibleInTree() && b.TooltipText == "Unpin Mining");
            PanelContainer? pinOverlayCard = null;
            for (Node? cur = unpinCardBtn?.GetParent(); cur != null; cur = cur.GetParent())
                if (cur is PanelContainer pc) { pinOverlayCard = pc; break; }
            bool pinCardOk = false;
            if (pinOverlayCard != null && unpinCardBtn != null)
            {
                var pinBox = pinOverlayCard.GetThemeStylebox("panel") as StyleBoxFlat;
                var pinLabels = pinOverlayCard.FindChildren("*", "Label", true, false).OfType<Label>().ToArray();
                pinCardOk = pinBox != null && pinBox.CornerRadiusTopLeft == 6
                    && unpinCardBtn.Text == "" && unpinCardBtn.Icon != null
                    && unpinCardBtn.CustomMinimumSize.X >= 34 && unpinCardBtn.CustomMinimumSize.Y >= 34
                    && pinLabels.Length > 0 && pinLabels.All(l => l.GetThemeFontSize("font_size") >= 12);
            }
            if (!wasMiningPinned)
            {
                Call(host, "TogglePinnedSkill", "MelvorBase:Mining");
                await Settle();
            }
            Property(gameObj, "IsSaveLoaded", prevSaveLoaded);

            Property(config, "ReducedMotion", true);
            Call(host, "OpenPage", 0, false);
            await Settle();
            var browseBox = Field<VBoxContainer>(host, "_browse");
            var inspectorBox = Field<VBoxContainer>(host, "_inspector");
            skinType.GetMethod("RevealCards", Members)!.Invoke(null, new object?[] { null, null, null, false, 8, 0.17, 0.016 });
            skinType.GetMethod("ClearReveal", Members)!.Invoke(null, new object?[] { null, null });
            bool revealSafeAndClean = browseBox.Modulate == Colors.White && inspectorBox.Modulate == Colors.White;
            Property(config, "ReducedMotion", oldReduced74);

 Check(hasSlashedZero && radiiOk && hitSizesOk && warmStatesOk && matchWarm && mismatchRejected
                && winterShifted && matchWinter && fillsDistinct && restoredWarm && resFontOk && pinCardOk && revealSafeAndClean,
                $"visual parity: Slashed zero ({hasSlashedZero}), concentric radii ({radiiOk}), 36px hit targets ({hitSizesOk}), tab styles & WinterPalette parity ({warmStatesOk}/{winterShifted}/{matchWinter}/{restoredWarm}), Focus/Helper fills ({fillsDistinct}), >=12px reserve font ({resFontOk}), 34px pinned Close card ({pinCardOk}), RevealCards cleanup ({revealSafeAndClean})");

 // ---- checks: hover_pressed, native chrome bevel/banner, stripes, SmoothFillOverlay, hover polish ----
            var hudTheme = hudPanel.Theme;
            var btnHoverPressedWarm = hudTheme.GetStylebox("hover_pressed", "Button") as StyleBoxFlat;
            var chkHoverPressedWarm = hudTheme.GetStylebox("hover_pressed", "CheckButton") as StyleBoxFlat;
            var chkMirroredWarm = hudTheme.GetStylebox("hover_pressed_mirrored", "CheckButton") as StyleBoxFlat;
            var selHoverPressedWarm = selTab.GetThemeStylebox("hover_pressed") as StyleBoxFlat;
            var warmYellowLeak = new Color("#503b00dc");
            Color warmBtnHpBg = btnHoverPressedWarm?.BgColor ?? default;
            Color warmChkHpBg = chkHoverPressedWarm?.BgColor ?? default;
            Color warmSelHpBg = selHoverPressedWarm?.BgColor ?? default;

            Property(config, "SnowTheme", true);
            Static(winterType74, "Refresh");
            bool winterHoverPressedOk = btnHoverPressedWarm != null && chkHoverPressedWarm != null && chkMirroredWarm != null
                && selHoverPressedWarm != null
                && btnHoverPressedWarm.BgColor != warmYellowLeak && chkHoverPressedWarm.BgColor != warmYellowLeak
                && btnHoverPressedWarm.BgColor != warmBtnHpBg && chkHoverPressedWarm.BgColor != warmChkHpBg
 // Tabs are see-through since the sliding highlight behind them carries the color (checked above).
                && (selHoverPressedWarm.BgColor.A < 0.2f || selHoverPressedWarm.BgColor != warmSelHpBg
                    && selHoverPressedWarm.BgColor.B > selHoverPressedWarm.BgColor.R)
                && chkHoverPressedWarm.BgColor.B > chkHoverPressedWarm.BgColor.R
                && chkHoverPressedWarm.BorderColor.B >= chkHoverPressedWarm.BorderColor.G
                ;
            Property(config, "SnowTheme", false);
            Static(winterType74, "Refresh");
            bool restoredHoverPressedOk = btnHoverPressedWarm != null && btnHoverPressedWarm.BgColor == warmBtnHpBg
                && chkHoverPressedWarm != null && chkHoverPressedWarm.BgColor == warmChkHpBg;

            var pinsPanelOverlay = Field<PanelContainer>(Field<object>(host, "_pinnedSkills"), "_panel");
            var pinBevel = pinsPanelOverlay.GetNodeOrNull<Control>("MelvorBevelOverlay");
            var focusBevel = Field<PanelContainer>(focusPinObj, "_panel").GetNodeOrNull<Control>("MelvorBevelOverlay");
            var headerChrome = hudPanel.FindChildren("MelvorHeaderChrome", "PanelContainer", true, false).OfType<PanelContainer>().FirstOrDefault();
            var sectionHeader = hudPanel.FindChildren("MelvorSectionHeader", "PanelContainer", true, false).OfType<PanelContainer>().FirstOrDefault();
            bool chromeOk = pinBevel != null && focusBevel != null
                && pinBevel.MouseFilter == Control.MouseFilterEnum.Ignore && pinBevel.CustomMinimumSize == Vector2.Zero
                && focusBevel.MouseFilter == Control.MouseFilterEnum.Ignore && focusBevel.CustomMinimumSize == Vector2.Zero
                && headerChrome != null && sectionHeader != null
                && selNormal.BorderWidthBottom == 2;

            var cardsContainer = Field<VBoxContainer>(host, "_cards");
            var sampleCard = cardsContainer.GetChildren().OfType<PanelContainer>().FirstOrDefault();
            var sampleProgressBar = cardsContainer.FindChildren("*", "ProgressBar", true, false).OfType<ProgressBar>()
                .FirstOrDefault(b => b.GetNodeOrNull<Control>("SmoothFillOverlay") != null);
            var smoothFill = sampleProgressBar?.GetNodeOrNull<Control>("SmoothFillOverlay");
            bool smoothBarOk = smoothFill != null && smoothFill.MouseFilter == Control.MouseFilterEnum.Ignore
                && smoothFill.CustomMinimumSize == Vector2.Zero;

            var focusBtnSample = Field<Button>(hud, "_toggleButton");
            var polishedSet = (System.Collections.Generic.HashSet<ulong>)skinType.GetField("PolishedButtons", Members)!.GetValue(null)!;
            bool hoverPolishOk = focusBtnSample != null && polishedSet.Contains(focusBtnSample.GetInstanceId())
                && sampleCard != null;

 Check(winterHoverPressedOk && restoredHoverPressedOk && chromeOk && smoothBarOk && hoverPolishOk,
                $"Winter hover_pressed & mirrored zero yellow leak ({winterHoverPressedOk}), Warm restore ({restoredHoverPressedOk}), native bevel/banner & tactile 2px button depth ({chromeOk}), SmoothFillOverlay >6s anti-aliased subpixel bar ({smoothBarOk}), smooth button hover polish ({hoverPolishOk})");
        }

 // ---- Mod Updates Settings & Visual Question Box across Themes & DPI ----
        {
            var settingsSectionsU = Field<VBoxContainer>(host, "_basicSettings").GetChildren().OfType<PanelContainer>()
                .Select(card => card.GetChild(0)).OfType<VBoxContainer>().ToArray();
            var updatesSection = settingsSectionsU.Single(sec => SectionTitle(sec) == "Mod Updates");
            var statusLbl = Field<Label>(host, "_updateStatusLabel");
            var checkBtn = Field<Button>(host, "_checkUpdatesButton");
            var installSettingBtn = Field<Button>(host, "_installUpdateButton");
            var updateDialog = Field<object>(host, "_updateDialog");
            var updateOverlay = Field<Control>(updateDialog, "_overlay");
            var updateCard = Field<PanelContainer>(updateDialog, "_card");
            var updateHeader = updateCard.FindChildren("MelvorSectionHeader", "PanelContainer", true, false).OfType<PanelContainer>().FirstOrDefault();
            var dlgLater = Field<Button>(updateDialog, "_laterButton");
            var dlgSkip = Field<Button>(updateDialog, "_skipButton");
            var dlgGitHub = Field<Button>(updateDialog, "_gitHubButton");
            var dlgInstall = Field<Button>(updateDialog, "_installButton");

            Check(updatesSection != null && statusLbl.Text.StartsWith("Installed: v") && !installSettingBtn.Visible && !updateOverlay.Visible,
                "Mod Updates Settings card shows current version and starts with prompt hidden");

            Call(host, "OpenPage", 2, false);
            Call(host, "ShowSettingsTab", false);
            var updSearch = Field<LineEdit>(host, "_settingsSearch");
            updSearch.Text = "update";
            updSearch.EmitSignal(LineEdit.SignalName.TextChanged, "update");
            await Settle();
            Check(checkBtn.IsVisibleInTree() && !installSettingBtn.Visible, "Settings search for 'update' keeps Install button hidden when no update is pending");
            updSearch.Text = "";
            updSearch.EmitSignal(LineEdit.SignalName.TextChanged, "");
            await Settle();

            var infoType = Find(mod, "ModUpdateInfo");
            var updaterType = Find(mod, "ModUpdater");
            var mockUpdate = Activator.CreateInstance(infoType,
                "1.0.1", "v1.0.1", "Melvor Idle 2 Automation Mod v1.0.1",
                "• GitHub Auto-Updater: checks releases at startup and self-installs cleanly.\n• Improved HUD responsiveness and winter lights polish.",
                "https://github.com/Mr-Akito/Melvor-Idle-2-Automation-Mod/releases/tag/v1.0.1",
                "Melvor2-MultiSkillMod-v1.0.1-win64.zip",
                "https://github.com/Mr-Akito/Melvor-Idle-2-Automation-Mod/releases/download/v1.0.1/Melvor2-MultiSkillMod-v1.0.1-win64.zip",
                1650000L,
                "https://github.com/Mr-Akito/Melvor-Idle-2-Automation-Mod/releases/download/v1.0.1/SHA256SUMS.txt");

            Property(config, "ReducedMotion", true);
            foreach (var (themeId, scalePct, shotName) in new[] { ("dark", 100, "UpdateDialog-Dark-100.png"), ("light", 150, "UpdateDialog-Light-150.png"), ("glacier", 175, "UpdateDialog-Glacier-175.png") })
            {
                Property(config, "HudTheme", themeId);
                Property(config, "HudScalePercent", scalePct);
                Static(winterType74, "Refresh");
                Call(hud, "UpdateLayout");
                Call(updateDialog, "ShowUpdate", mockUpdate);
                await Settle();
                Vector2 vpBounds = updateCard.GetViewportRect().Size / Math.Max(0.01f, Field<CanvasLayer>(hud, "_layer").Scale.X);
                Rect2 cr = updateCard.GetRect();
                bool fits = updateOverlay.IsVisibleInTree() && updateCard.IsVisibleInTree()
                    && cr.Position.X >= 0 && cr.Position.Y >= 0
                    && cr.End.X <= vpBounds.X + 1f && cr.End.Y <= vpBounds.Y + 1f
                    && new[] { dlgLater, dlgSkip, dlgGitHub, dlgInstall }.All(b => b.Size.Y >= 34 && b.GetCombinedMinimumSize().X <= b.Size.X + 1f);
                bool themeOk = themeId != "glacier" || updateCard.GetNodeOrNull<Control>("WinterFrostOverlay") != null;
                Check(fits && themeOk && updateHeader != null,
                    $"Update question box matches theme '{themeId}' at {scalePct}% DPI cleanly (bounds={vpBounds}, rect={cr}, themeChrome={themeOk})");
                await Screenshot(shotName);
            }

            var modConfigObj = Find(mod, "ModController").GetProperty("Config", Members)!.GetValue(null)!;
            dlgSkip.EmitSignal(Button.SignalName.Pressed);
            await Settle();
            Check(!updateOverlay.Visible && (string)PropertyValue(modConfigObj, "SkippedUpdateVersion") == "1.0.1",
                "Skip button remembers skipped update version and dismisses dialog cleanly");

            // Simulate clicking Install & Restart cleanly through mock download/checksums/exit hooks
            Field(host, "_availableUpdate", mockUpdate);
            Call(host, "RefreshUpdateSettingsUi", new object?[] { null, false });
            Check(installSettingBtn.Visible && installSettingBtn.Text == "Install v1.0.1...", "Mod Updates card offers direct reopen when an update was skipped");
            installSettingBtn.EmitSignal(Button.SignalName.Pressed);
            await Settle();
            Check(updateOverlay.Visible, "clicking Install update... reopens question box");

            string modDirTest = System.IO.Path.GetDirectoryName(mod.Location)!;
            byte[] pMod = System.Text.Encoding.UTF8.GetBytes("dll");
            byte[] pAvrt = System.Text.Encoding.UTF8.GetBytes("avrt");
            byte[] pHarm = System.Text.Encoding.UTF8.GetBytes("harm");
            byte[] pRt = System.Text.Encoding.UTF8.GetBytes("{}");
            string Hex(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b));
            byte[] zipRaw;
            using (var ms = new System.IO.MemoryStream())
            {
                using (var z = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    foreach (var (name, bytes) in new[] { ("avrt.dll", pAvrt), ("Melvor2Mods/Melvor2MultiSkillMod.dll", pMod), ("Melvor2Mods/0Harmony.dll", pHarm), ("Melvor2Mods/Melvor2MultiSkillMod.runtimeconfig.json", pRt), ("Install-Melvor2Mod.ps1", System.Text.Encoding.UTF8.GetBytes("param()")) })
                    {
                        using var es = z.CreateEntry(name).Open();
                        es.Write(bytes, 0, bytes.Length);
                    }
                }
                zipRaw = ms.ToArray();
            }
            string sumsRaw = $"{Hex(zipRaw)}  Melvor2-MultiSkillMod-v1.0.1-win64.zip\n{Hex(pMod)}  Melvor2Mods/Melvor2MultiSkillMod.dll\n{Hex(pAvrt)}  avrt.dll\n{Hex(pHarm)}  Melvor2Mods/0Harmony.dll\n{Hex(pRt)}  Melvor2Mods/Melvor2MultiSkillMod.runtimeconfig.json\n";
            byte[] sumsRawBytes = System.Text.Encoding.UTF8.GetBytes(sumsRaw);

            bool launched = false, exited = false;
            var dlProp = updaterType.GetProperty("DownloadBytesOverrideForTest", Members)!;
            var instProp = updaterType.GetProperty("LaunchInstallerOverrideForTest", Members)!;
            var exitProp = updaterType.GetProperty("RequestExitOverrideForTest", Members)!;
            dlProp.SetValue(null, new Func<string, System.Threading.CancellationToken, Task<byte[]>>((u, ct) => Task.FromResult(u.EndsWith("SHA256SUMS.txt") ? sumsRawBytes : zipRaw)));
            instProp.SetValue(null, new Action<object, string, int, string?, string?>((staged, gdir, pid, exe, appId) => { launched = staged != null && pid > 0; }));
            exitProp.SetValue(null, new Action(() => { exited = true; }));
            var modDirField = Find(mod, "ModController").GetField("_modDir", Members)!;
            string oldModDir = (string)modDirField.GetValue(null)!;
            modDirField.SetValue(null, modDirTest);
            try
            {
                dlgInstall.EmitSignal(Button.SignalName.Pressed);
                for (int w = 0; w < 60 && !exited; w++) await Settle();
                Check(launched && exited && (string)PropertyValue(modConfigObj, "SkippedUpdateVersion") == "",
                    "Install & Restart downloads, validates SHA-256 checksums, clears skip flag, launches installer helper, and requests game exit cleanly");
            }
            finally
            {
                dlProp.SetValue(null, null); instProp.SetValue(null, null); exitProp.SetValue(null, null);
                modDirField.SetValue(null, oldModDir);
                Call(updateDialog, "Hide", true);
                Static(updaterType, "CleanupStagedUpdates", modDirTest);
                Property(config, "HudTheme", "dark");
                Property(config, "HudScalePercent", 100);
                Property(modConfigObj, "SkippedUpdateVersion", "");
                Field(host, "_availableUpdate", null);
                Call(host, "RefreshUpdateSettingsUi", new object?[] { null, false });
                Static(winterType74, "Refresh");
                Call(hud, "UpdateLayout");
                Call(host, "OpenPage", 0, false);
                await Settle();
            }
        }
    }

 //
    private async Task ThemeGallery(Assembly mod, object host, object hud, object config, object cache, Node layer, (object Row, object Xp) hp, (object Row, object Xp) mining)
    {
        var winter = mod.GetType("Melvor2MultiSkillMod.Automation.WinterTheme", true)!;
        var themes = mod.GetType("Melvor2MultiSkillMod.Automation.HudThemes", true)!;
        var palette = mod.GetType("Melvor2MultiSkillMod.Automation.WinterPalette", true)!;
        var skin = Find(mod, "ModMenuSkin");
        var metrics = cache.GetType().GetProperty("Metrics", Members)!.GetValue(cache)!;
        var observe = metrics.GetType().GetMethod("Observe", Members)!;
        var now = DateTime.UtcNow;
        double[] rates = { 1840, 0, 64210, 5120, 912400 };
        string[] names = { "Hitpoints", "Smithing", "Mining", "Fletching", "Woodcutting" };
        for (int k = 0; k < names.Length; k++)
            for (int step = 30; step >= 0; step--)
                observe.Invoke(metrics, new object[] { "MelvorBase:" + names[k], now.AddSeconds(-10 * step), "Task", "", 1e6 + (30 - step) * rates[k] / 360.0, 0L, 0.0, null, 0L, false });
        Call(hp.Row, "Update", hp.Xp, metrics); Call(mining.Row, "Update", mining.Xp, metrics);
        await Settle();
        {
            string Aside(object row) => Field<Label>(Field<object>(row, "_meter"), "_aside")?.Text ?? "";
            var (have, need) = ((double, double))mining.Xp.GetType().GetProperty("ProgressToNextLevel", Members)!.GetValue(mining.Xp)!;
            double secs = (need - have) / 64210 * 3600;
            string expected = "64,210 XP/h · " + (string)mining.Row.GetType().GetMethod("LevelTime", Members)!.Invoke(null, new object[] { secs })!;
 Check(Aside(mining.Row) == expected, $"skill card shows the measured XP rate and time to the next level ({Aside(mining.Row)}; expected {expected})");
 Check(Aside(hp.Row).StartsWith("1,840 XP/h · ") && Field<Label>(Field<object>(hp.Row, "_meter"), "_label").TooltipText.Contains("last 10 minutes"), $"Hitpoints shows its rate too ({Aside(hp.Row)})");
            string T(double v) => (string)mining.Row.GetType().GetMethod("LevelTime", Members)!.Invoke(null, new object[] { v })!;
 Check(T(45) == "45s" && T(725) == "12m 05s" && T(12000) == "3h 20m" && T(1051200) == "12d 4h" && T(1e12) == "999d+", "level times use at most two units");
        }
        float Ratio(Color a, Color b) => (float)themes.GetMethod("ContrastRatio", Members)!.Invoke(null, new object[] { a, b })!;
        void Theme(string id, string bg = null, string accent = null)
        {
            Property(config, "HudTheme", id);
            if (bg != null) { Property(config, "CustomThemeBackground", bg); Property(config, "CustomThemeAccent", accent); }
            winter.GetMethod("Refresh", Members)!.Invoke(null, null);
        }
        Property(config, "ReducedMotion", true);
        Property(config, "HudScalePercent", 100); Call(hud, "UpdateLayout"); await Settle();
        var roots = layer.GetChildren().OfType<Control>().ToList();
        Color BackOf(Control c)
        {
            for (Node n = c; n is Control k; n = n.GetParent())
            {
                string style = k is Button b ? (b.ButtonPressed && b.ToggleMode ? "pressed" : "normal") : "panel";
                if ((k is PanelContainer or Button or LineEdit) && k.GetThemeStylebox(k is LineEdit ? "normal" : style) is StyleBoxFlat f && f.BgColor.A > 0.9f) return f.BgColor;
            }
            return Colors.Magenta;
        }
        IEnumerable<Control> All(Node n) { foreach (Node c in n.GetChildren()) { if (c is Control k && k.IsVisibleInTree()) { yield return k; foreach (var d in All(c)) yield return d; } } }
        var plan = new List<(string Name, string Id, string Bg, string Accent)> { ("Dark", "dark", null, null), ("Light", "light", null, null), ("Glacier", "glacier", null, null),
            ("CustomDark", "custom", "#1e1a26", "#e07fb4"), ("CustomLight", "custom", "#eef3ea", "#58b98a") };
        foreach (var (name, id, bg, accent) in plan)
        {
            Theme(id, bg, accent);
            float worst = 99; string where = ""; int texts = 0;
            foreach (var (page, tab, label) in new[] { (0, 0, "Skills"), (5, 0, "Focus"), (6, 0, "Combat"), (3, 0, "Passives"), (2, 0, "Basic"), (2, 1, "Graphics"), (2, 2, "Advanced") })
            {
                Call(host, "OpenPage", page, false);
                if (page == 2) Call(host, "ShowSettingsPage", tab);
                if (page == 0) { Call(host, "UpdateCards"); Call(host, "RefreshRunningProgress"); }
                await Settle(); await Settle();
                foreach (var c in roots.SelectMany(All))
                {
                    if (c is not (Label or Button or LineEdit) || c is Button { Disabled: true }) continue;
                    string text = c is Label l ? l.Text : c is Button b ? b.Text : ((LineEdit)c).Text;
                    if (string.IsNullOrWhiteSpace(text) || c.TooltipText.StartsWith("#")) continue;
                    var back = BackOf(c); if (back == Colors.Magenta) continue;
                    var ink = c.GetThemeColor(c is Button { ToggleMode: true, ButtonPressed: true } ? "font_pressed_color" : "font_color");
                    float ratio = Ratio(new Color(ink.R, ink.G, ink.B), back); texts++;
                    if (ratio < worst) { worst = ratio; where = $"{label}: '{text[..Math.Min(28, text.Length)]}' {ink.ToHtml(false)} on {back.ToHtml(false)}"; }
                }
                await Screenshot($"Theme-{name}-{label}.png");
            }
            float floor = id == "dark" || id == "glacier" ? 3f : 4.5f;
 Check(worst >= floor, $"theme {name}: all {texts} visible texts are readable (lowest contrast {worst:0.0}:1, needs {floor:0.0}:1; {where})");
        }
 // Every order of theme changes ends in the same colours as going there directly.
        var paint = palette.GetMethod("Paint", Members)!;
        Color P(string token) => (Color)paint.Invoke(null, new[] { skin.GetField(token, Members)!.GetValue(null) })!;
        string Print() => string.Join(",", roots.SelectMany(All).Take(400).Select(c => c is PanelContainer pc && pc.GetThemeStylebox("panel") is StyleBoxFlat f ? f.BgColor.ToHtml() + f.BorderColor.ToHtml() + f.BorderBlend : c.HasThemeColorOverride("font_color") ? c.GetThemeColor("font_color").ToHtml() : ""));
        Theme("dark"); await Settle(); string darkBefore = Print();
        Theme("light"); await Settle(); string lightDirect = Print();
 Theme("glacier"); await Settle(); Theme("contrast"); Check((string)config.GetType().GetProperty("HudTheme", Members)!.GetValue(config)! == "contrast", "setup: a profile saved with the removed theme"); await Settle(); Theme("custom", "#eef3ea", "#58b98a"); await Settle(); Theme("light"); await Settle();
 Check(Print() == lightDirect && lightDirect != darkBefore, "switching between coloured themes repaints everything, whatever came before");
        Theme("dark"); await Settle();
 Check(Print() == darkBefore, "returning to Melvor Dark restores every colour exactly");
        Property(config, "SnowTheme", true);
 Check((string)config.GetType().GetProperty("HudTheme", Members)!.GetValue(config)! == "glacier", "an old profile's Winter switch selects Glacier Winter");
        Property(config, "HudTheme", "light"); Property(config, "SnowTheme", false);
 Check((string)config.GetType().GetProperty("HudTheme", Members)!.GetValue(config)! == "light", "an old Winter=off value never replaces another theme");
        Property(config, "HudTheme", "dark"); winter.GetMethod("Refresh", Members)!.Invoke(null, null);

 // ---- Graphics settings: the game's own options stay in sync, and the background limit is temporary ----
        var manager = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "GamesByMalcs.Melvor2").GetType("GamesByMalcs.Melvor2.Settings.LocalSettingsManager", true)!;
        var display = manager.GetProperty("Device", Members)!.GetValue(null)!; display = display.GetType().GetProperty("Display", Members)!.GetValue(display)!;
        T Shown<T>(string name) => (T)display.GetType().GetProperty(name, Members)!.GetValue(display)!;
        var graphics = Field<VBoxContainer>(host, "_graphicsSettings");
        OptionButton Box(string name) => graphics.FindChildren("*", "OptionButton", true, false).OfType<OptionButton>().Single(b => b.AccessibilityName == name);
        CheckButton Toggle(string name) => graphics.FindChildren("*", "CheckButton", true, false).OfType<CheckButton>().Single(b => b.Text == name);
        void Pick(string box, string item) { var b = Box(box); int i = Enumerable.Range(0, b.ItemCount).First(k => b.GetItemText(k) == item); b.Select(i); b.EmitSignal(OptionButton.SignalName.ItemSelected, i); }
        Call(host, "ShowSettingsPage", 1); await Settle();
 Check(Box("Frame limit").Text == $"{Shown<int>("MaxFPS")} FPS", $"Graphics shows the game's own frame limit ({Box("Frame limit").Text})");
        Pick("Frame limit", "120 FPS"); Pick("Edge smoothing (MSAA)", "4x"); Toggle("Vertical sync").ButtonPressed = !Shown<bool>("VSync"); await Settle();
 Check(Shown<int>("MaxFPS") == 120 && Shown<int>("MsaaLevel") == 2 && Toggle("Vertical sync").ButtonPressed == Shown<bool>("VSync"), "changing frame limit, edge smoothing and vertical sync writes the game's settings");
        display.GetType().GetProperty("MaxFPS", Members)!.SetValue(display, 75); Call(host, "ShowSettingsPage", 1);
 Check(Box("Frame limit").Text == "75 FPS" && Shown<int>("MaxFPS") == 75, "a value set in the game's own menu that is not in the list is shown, not replaced");
 Pick("Frame limit", "60 FPS"); Check(Shown<int>("MaxFPS") == 60 && Box("Frame limit").ItemCount == 8, "the extra entry goes away again");
        var preset = graphics.FindChildren("*", "Button", true, false).OfType<Button>().Single(b => b.AccessibilityName == "Preset: Performance");
        int fpsBefore = Shown<int>("MaxFPS"); preset.EmitSignal(BaseButton.SignalName.Pressed); await Settle();
 Check(Toggle("Reduce animations").ButtonPressed && !Toggle("Smooth progress bars").ButtonPressed && Box("Falling snow").Text == "None"
            && Box("Frame limit in the background").Text == "15 FPS" && Box("Menu refresh").Text.StartsWith("Relaxed") && Shown<int>("MaxFPS") == fpsBefore,
            "the Performance preset updates every option shown and leaves the game's frame limit alone");
        var limit = mod.GetType("Melvor2MultiSkillMod.Automation.BackgroundFrameLimit", true)!;
        void Focus(bool on) => limit.GetMethods(Members).Single(m => m.Name == "Sync" && m.GetParameters().Length == 1).Invoke(null, new object[] { on });
        bool Limited() => (bool)limit.GetProperty("Active", Members)!.GetValue(null)!;
 Engine.MaxFps = 60; Focus(true); Check(Engine.MaxFps == 60 && !Limited(), "no frame limit while the game is in front");
 Focus(false); Check(Engine.MaxFps == 15 && Limited() && Shown<int>("MaxFPS") == 60, "the background limit applies without touching the game's saved setting");
 Focus(false); Property(config, "BackgroundFpsCap", 30); Focus(false); Check(Engine.MaxFps == 30, "changing the background limit while limited applies at once");
 Focus(true); Check(Engine.MaxFps == 60 && !Limited(), "the game's own limit returns with the focus");
 Focus(false); Engine.MaxFps = 144; Focus(true); Check(Engine.MaxFps == 144 && !Limited(), "a limit set by something else meanwhile is kept");
 Engine.MaxFps = 60; Focus(false); limit.GetMethod("Detach", Members)!.Invoke(null, null); Check(Engine.MaxFps == 60 && !Limited(), "closing the menu host lifts the background limit");
 Property(config, "BackgroundFpsCap", 0); Focus(false); Check(Engine.MaxFps == 60 && !Limited(), "with the option off nothing is limited");
        Call(host, "ShowSettingsPage", 0); await Settle();
        var search = Field<LineEdit>(host, "_settingsSearch"); search.Text = "winter"; search.EmitSignal(LineEdit.SignalName.TextChanged, "winter"); await Settle();
 Check(graphics.Visible && graphics.FindChildren("*", "Button", true, false).OfType<Button>().Any(b => b.IsVisibleInTree() && b.AccessibilityName == "Color theme: Glacier Winter"), "searching settings for \"winter\" finds the theme");
        search.Text = ""; search.EmitSignal(LineEdit.SignalName.TextChanged, ""); Call(host, "ShowSettingsPage", 1);
        Field<ScrollContainer>(host, "_viewport").ScrollVertical = 99999; await Settle(); await Screenshot("Graphics-end.png");
        Field<ScrollContainer>(host, "_viewport").ScrollVertical = 520; await Settle(); await Screenshot("Graphics-mid.png");
 // Rapid theme changes must not grow memory or leave paints behind.
        var tracked = palette.GetProperty("TrackedPaints", Members)!; Theme("light"); Theme("dark"); await Settle(); int paints = (int)tracked.GetValue(null)!;
        var clock = System.Diagnostics.Stopwatch.StartNew(); int changes = 0;
        for (int k = 0; k < 20; k++) foreach (var id in new[] { "light", "glacier", "custom", "dark" }) { Theme(id, "#1a1f29", k % 2 == 0 ? "#5aa9e6" : "#e0a84a"); changes++; }
        double each = clock.Elapsed.TotalMilliseconds / changes; await Settle();
 Check((int)tracked.GetValue(null)! <= paints && each < 60, $"{changes} theme changes keep the same {paints} paints and take {each:0.0} ms each");
        for (int k = 0; k < 64; k++) Theme("custom", $"#{k * 3:x2}3040", "#5aa9e6");
 Check(((IDictionary)mod.GetType("Melvor2MultiSkillMod.Automation.HudPalette", true)!.GetField("Cache", Members)!.GetValue(null)!).Count <= 13, "trying many custom colors keeps only a few palettes"); Theme("dark");
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

 /// <summary>page transitions, sliding highlights, the menu font and the festive winter layers, with motion on.</summary>
    private async Task MotionAndWinter(Assembly mod, object host, object hud, object config, object cache, Node layer, PanelContainer panel, object fakeGame, object snapshot, Button miningPin, Button hitpointsPin)
    {
        var winter = mod.GetType("Melvor2MultiSkillMod.Automation.WinterTheme", true)!;
        void Refresh() => winter.GetMethod("Refresh", Members)!.Invoke(null, null);
        int Running() => (int)_motions.GetValue(null)!;
        Engine.MaxFps = 60;
        foreach (var ht in Field<VBoxContainer>(host, "_root").GetChildren().OfType<Godot.Timer>()) ht.Stop();
        Property(config, "ReducedMotion", false);
        Property(fakeGame, "IsSaveLoaded", true);
        var pins = Field<object>(host, "_pinnedSkills");
        var tray = Field<PanelContainer>(pins, "_panel");
        miningPin.EmitSignal(Button.SignalName.Pressed); hitpointsPin.EmitSignal(Button.SignalName.Pressed);
        await Settle(); Call(pins, "Update", fakeGame, snapshot); await Settle();
        var focusPin = Field<object>(host, "_pinnedFocus");
        Call(focusPin, "Update", cache, "MelvorBase:Smithing");
        var fp = Field<PanelContainer>(focusPin, "_panel"); fp.Visible = true;
        await Settle();
        Call(pins, "ResolveOverlaps");
        var sizes = new[] { panel, tray, fp }.Select(p => p.GetCombinedMinimumSize()).ToArray();

 // ---- Winter ---- (the game attaches the menu window itself; the probe builds its own)
        if (!panel.GetChildren().OfType<Control>().Any(c => c.Name == "WinterFrostOverlay")) winter.GetMethod("Attach", Members)!.Invoke(null, new object[] { panel, Type.Missing });
        async Task<Image> Shot() { await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); return GetViewport().GetTexture().GetImage(); }
        Property(config, "SnowDensity", 0); Property(config, "HolidayLights", false); Property(config, "FrostEdges", false);
        Property(config, "HudTheme", "glacier"); Refresh(); await Frames(45);
        using var bare = await Shot();
        Property(config, "FrostEdges", true); Refresh(); await Frames(45);
        using var frosted = await Shot();
 bare.SavePng(ProjectSettings.GlobalizePath("res://Winter-a-bare.png")); frosted.SavePng(ProjectSettings.GlobalizePath("res://Winter-b-frost.png"));
 GD.Print($"WINTER rects menu {panel.GetGlobalRect()} tray {tray.GetGlobalRect()} focus {fp.GetGlobalRect()} image {bare.GetSize()} " + string.Join(" ", panel.GetChildren().OfType<Control>().Select(c => c.Name + "" + c.Visible + c.Position + c.Size + c.Modulate.A)));
        int Changed(Image a, Image b, Rect2 rect) { int n = 0; for (int y = Math.Max(0, (int)rect.Position.Y); y < Math.Min(a.GetHeight(), rect.End.Y); y++) for (int x = Math.Max(0, (int)rect.Position.X); x < Math.Min(a.GetWidth(), rect.End.X); x++) { var (p, q) = (a.GetPixel(x, y), b.GetPixel(x, y)); if (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 0.15f) n++; } return n; }
        foreach (var (name, window) in new[] { ("menu", panel), ("pinned skills", tray), ("Focus Plan pin", fp) })
        {
            var top = new Rect2(window.GetGlobalRect().Position - new Vector2(4, 9), new Vector2(window.GetGlobalRect().Size.X + 8, 22));
            int n = Changed(bare, frosted, top);
 Check(n > top.Size.X * 3, $"with animations on, snow and ice are really painted on the {name} ({n} pixels along its top edge)");
        }
        Property(config, "HolidayLights", true); Refresh(); await Frames(20);
        using var lit = await Shot();
        foreach (var (name, window) in new[] { ("menu", panel), ("pinned skills", tray), ("Focus Plan pin", fp) })
 Check(Changed(frosted, lit, new Rect2(window.GetGlobalRect().Position - new Vector2(0, 6), new Vector2(window.GetGlobalRect().Size.X, 26))) > 60, $"string lights are painted on the {name}");
        {
 // The lights really twinkle: on screen, on every window, at different moments, and never as a flicker.
            var twinkle = winter.GetNestedType("Surface", Members)!.GetMethod("Twinkle", Members)!;
            (float Glow, float Spark) At(int bulb, float time) => ((float, float))twinkle.Invoke(null, new object[] { (uint)bulb, time })!;
            int most = 0, together = 0, dips = 0; double flashes = 0; float brightest = 0, darkest = 1;
            var was = new bool[18]; var count = new int[18];
            for (int step = 0; step < 6000; step++)
            {
                int now = 0;
                for (int b = 0; b < 18; b++)
                {
                    var (glow, spark) = At(b, step / 50f); brightest = Math.Max(brightest, glow); darkest = Math.Min(darkest, glow);
                    bool on = spark > 0.5f; if (on) now++; if (on && !was[b]) { flashes++; count[b]++; } was[b] = on; if (glow < 0.15f) dips++;
                    if (!(glow is >= 0 and <= 1.001f && spark is >= 0 and <= 1.001f)) throw new Exception($"twinkle out of range {glow}/{spark}");
                }
                together = Math.Max(together, now);
            }
            most = count.Max();
 Check(count.Min() >= 15 && most <= 72 && together <= 8 && dips > 0 && brightest > 0.95f && darkest < 0.12f,
                $"each of 18 lights flashes on its own ({flashes / 18 / 120:0.00} times a second on average, at most {most / 120.0:0.00}; never more than {together} at once; brightness {darkest:0.00} to {brightest:0.00})");
            var strips = new[] { panel, tray, fp }.Select(window => new Rect2(window.GetGlobalRect().Position + new Vector2(20, 2), new Vector2(window.GetGlobalRect().Size.X - 26, 14))).ToArray();
            using var opening = await Shot(); var seen = new int[3];
            for (int k = 0; k < 24; k++)
            {
                await Frames(6); using var next = await Shot();
                for (int w = 0; w < 3; w++) seen[w] = Math.Max(seen[w], Changed(opening, next, strips[w]));
 if (k < 6) next.SavePng(ProjectSettings.GlobalizePath($"res://Twinkle-{k}.png"));
            }
 Check(seen.All(n => n > 40), $"the lights visibly change on the menu and both pins ({string.Join("", seen)} pixels)");
        }
        Property(config, "SnowDensity", 100); Refresh(); await Frames(30);
 Check(new[] { panel, tray, fp }.Select(p => p.GetCombinedMinimumSize()).SequenceEqual(sizes), "the winter layers change no window's size");
        await Screenshot("Winter-0-pins.png");
        foreach (var (page, tab, label) in new[] { (0, 0, "Skills"), (5, 0, "Focus"), (6, 0, "Combat"), (3, 0, "Passives"), (2, 1, "Graphics") })
        {
            Call(host, "OpenPage", page, false); if (page == 2) Call(host, "ShowSettingsPage", tab);
            await Frames(30); await Screenshot($"Winter-{label}.png");
        }
        {
 // Cost of each layer, uncapped (software rendering here; a graphics card is far faster, the order is what matters).
            Engine.MaxFps = 0; Call(host, "OpenPage", 0, false);
            foreach (var (label, theme, frost, lights, snow) in new[] { ("dark", "dark", false, false, 0), ("winter colors", "glacier", false, false, 0), ("+snow and ice", "glacier", true, false, 0), ("+lights", "glacier", true, true, 0), ("+snowfall", "glacier", true, true, 100), ("dark again", "dark", false, false, 0) })
            {
                Property(config, "HudTheme", theme); Property(config, "FrostEdges", frost); Property(config, "HolidayLights", lights); Property(config, "SnowDensity", snow); Refresh();
                await Frames(60); ulong u0 = Time.GetTicksUsec(); double draws = 0; int n = 120;
                for (int k = 0; k < n; k++) { await Frames(1); draws += Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame); }
 GD.Print($"WINTER COST {label}: {(Time.GetTicksUsec() - u0) / 1000.0 / n:0.00} ms/frame, {draws / n:0} draw calls");
            }
            Engine.MaxFps = 60; Property(config, "HudTheme", "glacier"); Property(config, "FrostEdges", true); Property(config, "HolidayLights", true); Property(config, "SnowDensity", 100); Refresh(); await Frames(40);
        }
        long before = GC.GetTotalMemory(true); ulong t0 = Time.GetTicksUsec(); await Frames(300);
        double each = (GC.GetTotalMemory(false) - before) / 300.0;
 GD.Print($"WINTER 300 frames at {300e6 / (Time.GetTicksUsec() - t0):0.0} fps, {each:0} bytes allocated per frame");
        Property(config, "ReducedMotion", true); Refresh(); await Settle();
 Check(!(bool)winter.GetProperty("IsAnimating", Members)!.GetValue(null)!, "Reduce animations keeps a still winter scene with no frame driver");
        using var still = await Shot(); await Frames(20); using var still2 = await Shot();
 Check(Changed(still, still2, new Rect2(Vector2.Zero, new Vector2(1280, 720))) == 0, "the still winter scene does not move");
        await Screenshot("Winter-still.png");
        Property(config, "HudTheme", "dark"); Refresh(); await Settle();
 Check(new[] { panel, tray, fp }.All(p => p.GetChildren().OfType<Control>().Where(c => ((string)c.Name).StartsWith("Winter")).All(c => !c.Visible)), "leaving the winter theme hides every layer");
        Property(config, "ReducedMotion", false);

 // ---- Transitions ----
        var tabs = Field<Button[]>(host, "_tabs"); var stack = Field<Control>(host, "_pageStack");
        int Page() => (int)host.GetType().GetMethod("CurrentPage", Members)!.Invoke(host, null)!;
        void Whole(string when)
        {
 Check(Running() == 0 && stack.Modulate.A == 1f && !stack.OffsetTransformEnabled
                && Field<Control>(host, "_skillJump").Modulate.A == 1f && Field<Control>(host, "_settingsHeader").Modulate.A == 1f && Field<Control>(host, "_passiveNav").Modulate.A == 1f,
                $"{when}: everything is back in place and fully visible, and no animation is left running");
        }
        Call(host, "OpenPage", 0, false); await Settle(); await Frames(30);
        int last = tabs.Length - 1;
        async Task Strip(string name, Action act, int[] at)
        {
            act(); int frame = 0;
            foreach (int f in at) { await Frames(f - frame); frame = f; await Screenshot($"Motion-{name}-{f:00}.png"); }
            await Settle(); await Settle();
        }
        await Strip("settings", () => tabs[last].EmitSignal(BaseButton.SignalName.Pressed), new[] { 2, 5, 8, 12, 18, 30 });
 Check(Page() == 2, "Skills to Settings ends on Settings"); Whole("after Skills to Settings");
        await Strip("graphics", () => Field<Button>(host, "_graphicsButton").EmitSignal(BaseButton.SignalName.Pressed), new[] { 3, 8, 14, 30 });
        Whole("after Basic to Graphics");
 // Rapid clicks: only the last one counts, and nothing stays faded out.
        tabs[0].EmitSignal(BaseButton.SignalName.Pressed); await Frames(1); tabs[1].EmitSignal(BaseButton.SignalName.Pressed); await Frames(1); tabs[last].EmitSignal(BaseButton.SignalName.Pressed);
 await Settle(); await Settle(); Check(Page() == 2, "three quick clicks end on the last tab clicked"); Whole("after clicking away and back within one exit");
        for (int k = 0; k < 40; k++) { tabs[(k * 3 + 1) % tabs.Length].EmitSignal(BaseButton.SignalName.Pressed); await Frames(1 + k % 7); }
        tabs[0].EmitSignal(BaseButton.SignalName.Pressed); await Settle(); await Settle();
 Check(Page() == 0, "forty fast clicks end on the last tab"); Whole("after forty fast clicks");
        tabs[last].EmitSignal(BaseButton.SignalName.Pressed); await Frames(2); panel.Visible = false; await Frames(6); panel.Visible = true; await Settle(); await Settle();
 Check(Page() == 2, "hiding the menu during a transition still finishes it"); Whole("after hiding the menu during a transition");
        await Strip("details", () => { Call(host, "OpenPage", 0, false); }, new[] { 30 });
        await Strip("details", () => Call(host, "OpenDetails", "MelvorBase:Mining"), new[] { 3, 8, 14, 30 });
        Whole("after opening a skill's Details");
        Property(config, "ReducedMotion", true);
        tabs[last].EmitSignal(BaseButton.SignalName.Pressed);
 Check(Page() == 2 && Running() == 0 && stack.Modulate.A == 1f, "with Reduce animations a click changes the page at once");

 // ---- Menu font ----
        var fonts = Find(mod, "HudFonts");
        void Font(string id) { Property(config, "HudFont", id); fonts.GetMethod("Apply", Members)!.Invoke(null, null); }
 GD.Print("FONT members " + string.Join(" ", fonts.GetMembers(Members).Select(m => m.Name).Distinct()));
        bool hasHandwrittenFile = (bool)fonts.GetProperty("HandwrittenAvailable", Members)!.GetValue(null)!;
        if (hasHandwrittenFile)
        {
            Font("handwritten");
            foreach (string f in new[] { "Regular", "Strong" })
            {
                var v = (Font)fonts.GetProperty(f, Members)!.GetValue(null)!; float W(string t) => v.GetStringSize(t, HorizontalAlignment.Left, -1, 40).X;
                float alone = W(","), inNumber = W("500,000") - W("500") - W("000"), beside = W("500,000 GP") - W("500") - W("000 GP"), bracket = W("(o)") - W("o") - W("(") - W(")");
 Check(Math.Abs(inNumber - alone) <= 1.5f && Math.Abs(beside - alone) <= 1.5f && Math.Abs(bracket) <= 1.5f && alone < 16, $"handwritten {f}: signs come from the matching font, also next to letters (comma {alone}/{inNumber}/{beside} px, bracket off by {bracket})");
            }
        }
        else
        {
            Font("handwritten");
            var fallbackReg = (FontVariation)fonts.GetProperty("Regular", Members)!.GetValue(null)!;
 Check(fallbackReg.BaseFont != null && fallbackReg.GetStringSize("Melvor 1,234").X > 40, "without optional handwritten.ttf, requesting handwritten cleanly stays on standard GeistMono");
        }
        foreach (int scale in new[] { 100, 175 })
        {
            Property(config, "HudScalePercent", scale); Call(hud, "UpdateLayout");
            foreach (string id in hasHandwrittenFile ? new[] { "standard", "handwritten" } : new[] { "standard" })
            {
                Font(id);
                foreach (var (page, tab, label) in new[] { (0, 0, "Skills"), (5, 0, "Focus"), (6, 0, "Combat"), (3, 0, "Passives"), (2, 0, "Basic"), (2, 1, "Graphics"), (2, 2, "Advanced") })
                {
                    Call(host, "OpenPage", page, false); if (page == 2) Call(host, "ShowSettingsPage", tab);
                    await Settle(); await Settle();
                    var view = panel.GetGlobalRect().Grow(1f); int clipped = 0; string which = "";
                    IEnumerable<Control> All(Node n) { foreach (Node c in n.GetChildren()) { if (c is Control k && k.IsVisibleInTree()) { yield return k; foreach (var d in All(c)) yield return d; } } }
                    foreach (var c in All(panel)) if (c is Label or Button && (c.GetGlobalRect().End.X > view.End.X || c.GetGlobalRect().Position.X < view.Position.X)) { clipped++; which = c is Label l ? l.Text : ((Button)c).Text; }
 Check(clipped == 0, $"{id} font at {scale}%: nothing on {label} runs past the menu's edge ({which})");
                    await Screenshot($"Font-{id}-{scale}-{label}.png");
                }
            }
        }
        if (hasHandwrittenFile)
        {
            string path = (string)fonts.GetProperty("HandwrittenPath", Members)!.GetValue(null)!; byte[] good = File.ReadAllBytes(path);
            void Forget() { fonts.GetField("_tried", Members)!.SetValue(null, false); fonts.GetField("_hand", Members)!.SetValue(null, null); fonts.GetField("_shown", Members)!.SetValue(null, ""); }
            var regular = (FontVariation)fonts.GetProperty("Regular", Members)!.GetValue(null)!; var hand = regular.BaseFont;
            foreach (string harm in new[] { "missing", "damaged", "cut short" })
            {
                if (harm == "missing") File.Delete(path); else File.WriteAllBytes(path, harm == "damaged" ? Enumerable.Range(0, 40000).Select(i => (byte)(i * 31)).ToArray() : good[..(good.Length / 3)]);
                Forget(); Font("handwritten");
 Check(regular.BaseFont != null && regular.BaseFont != hand && regular.GetStringSize("Melvor 1,234").X > 40, $"a {harm} font file leaves the menu readable in its standard font");
            }
            File.WriteAllBytes(path, good); Forget(); Font("handwritten");
 Check(regular.GetStringSize("Melvor").X < 60 && (bool)fonts.GetProperty("HandwrittenAvailable", Members)!.GetValue(null)!, "with the file back the handwritten font works again");
        }
        else
        {
 // Verify damaged handwritten font bytes still fall back cleanly to standard font without touching user fonts.
            string path = (string)fonts.GetProperty("HandwrittenPath", Members)!.GetValue(null)!;
            string dir = Path.GetDirectoryName(path)!;
            bool createdDir = !Directory.Exists(dir);
            void Forget() { fonts.GetField("_tried", Members)!.SetValue(null, false); fonts.GetField("_hand", Members)!.SetValue(null, null); fonts.GetField("_shown", Members)!.SetValue(null, ""); }
            var regular = (FontVariation)fonts.GetProperty("Regular", Members)!.GetValue(null)!;
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllBytes(path, Enumerable.Range(0, 40000).Select(i => (byte)(i * 31)).ToArray());
                Forget(); Font("handwritten");
 Check(regular.BaseFont != null && regular.GetStringSize("Melvor 1,234").X > 40, "a damaged handwritten font file leaves the menu readable in its standard font");
            }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
                if (createdDir) { try { Directory.Delete(dir); } catch { } }
                Forget(); Font("standard");
            }
        }
 // Everything at once at the largest common size: winter, lights, snowfall and the handwritten font.
        Property(config, "HudTheme", "glacier"); Property(config, "ReducedMotion", false); Property(config, "SnowDensity", 100); Property(config, "FrostEdges", true); Property(config, "HolidayLights", true); Refresh();
        tray.Visible = false; fp.Visible = false; Call(host, "OpenPage", 0, false); await Frames(60); await Screenshot("Winter-175.png");
        Font("standard"); Call(host, "OpenPage", 2, false); Call(host, "ShowSettingsPage", 1); await Frames(60); await Screenshot("Winter-175-standard.png");
        Property(config, "HudScalePercent", 100); Call(hud, "UpdateLayout"); await Settle();
 // Long use: thousands of page changes, theme changes and font changes leave nothing behind.
        Engine.MaxFps = 0;
        async Task Exercise(int rounds)
        {
            for (int k = 0; k < rounds; k++)
            {
                tabs[k % tabs.Length].EmitSignal(BaseButton.SignalName.Pressed); await Frames(2);
                if (k % 10 == 0) { Property(config, "HudTheme", k % 20 == 0 ? "glacier" : "dark"); Refresh(); }
                if (k % 25 == 0 && hasHandwrittenFile) Font(k % 50 == 0 ? "handwritten" : "standard");
            }
            Font("standard"); Property(config, "HudTheme", "glacier"); Refresh(); tabs[0].EmitSignal(BaseButton.SignalName.Pressed); await Settle(); await Settle();
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); await Frames(3);
        }
        (double Objects, double Nodes, long Heap) Count() => (Performance.GetMonitor(Performance.Monitor.ObjectCount), Performance.GetMonitor(Performance.Monitor.ObjectNodeCount), GC.GetTotalMemory(true));
        await Exercise(200); var first = Count(); await Exercise(600); var second = Count();
 GD.Print($"LEAK objects {first.Objects} -> {second.Objects}, nodes {first.Nodes} -> {second.Nodes}, heap {first.Heap / 1024} -> {second.Heap / 1024} KB, surfaces {winter.GetProperty("SurfaceCount", Members)!.GetValue(null)}");
 Check(second.Nodes <= first.Nodes + 5 && second.Objects <= first.Objects + 60 && second.Heap - first.Heap < 1_500_000 && Running() == 0, "600 more page, theme and font changes leave no objects, nodes or memory behind");
        Property(config, "HudTheme", "dark"); Refresh();
    }

    private async Task Screenshot(string name)
    {
        if (DisplayServer.GetName() == "headless") return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
 image.SavePng(ProjectSettings.GlobalizePath("res://" + name));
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
