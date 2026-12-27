#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ItemBurying;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Components.ToolbeltEquipping;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities;
using Melvor2MultiSkillMod.Automation;

namespace Melvor2MultiSkill
{
    /// <summary>icon tiles for skill Details and Auto-Bury, and the settings strip on skill cards.</summary>
    internal sealed partial class SkillAutomationHost
    {
        private static readonly Color DimIcon = new(1, 1, 1, 0.38f);

        /// <summary>A toggle tile: native icon (+ short title unless iconOnly), highlighted when on, dimmed icon when off.
        /// The tooltip always says the setting's name and whether it is on.</summary>
        private Button IconToggle(Container parent, Texture2D? icon, string title, bool value, Action<bool> apply, string info,
            bool iconOnly = false)
        {
            var button = new Button
            {
                ToggleMode = true,
                ButtonPressed = value,
                Icon = icon,
                Text = iconOnly && icon != null ? string.Empty : title,
                AccessibilityName = title,
                ExpandIcon = false,
                Alignment = HorizontalAlignment.Left,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                CustomMinimumSize = iconOnly ? new Vector2(44, 44) : new Vector2(0, 44),
                SizeFlagsHorizontal = iconOnly ? Control.SizeFlags.ShrinkBegin : Control.SizeFlags.ExpandFill,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand
            };
            if (iconOnly) button.IconAlignment = HorizontalAlignment.Center;
            button.AddThemeConstantOverride("icon_max_width", iconOnly ? 28 : 22);
            button.AddThemeFontSizeOverride("font_size", 13);
            void Paint(bool on)
            {
                ModMenuSkin.Select(button, on, accent: ModMenuSkin.Teal);
                var tint = on ? Colors.White : DimIcon;
                foreach (var name in new[] { "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color", "icon_focus_color" })
                    button.AddThemeColorOverride(name, tint);
                HudTooltip.Set(button, $"{title}: {(on ? "On" : "Off")}\n{info}");
            }
            Paint(value);
            button.Toggled += on => { apply(on); Paint(on); Commit(); };
            parent.AddChild(button);
            return button;
        }

        /// <summary>Two-column grid of IconToggle tiles.</summary>
        private static GridContainer TileGrid(VBoxContainer section, int columns = 2)
        {
            var grid = new GridContainer { Columns = columns, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 6);
            grid.AddThemeConstantOverride("v_separation", 6);
            section.AddChild(grid);
            return grid;
        }

        /// <summary>A small whole-number box (same rules as Number) for one-line rows of several values.</summary>
        private LineEdit CompactNumber(Container parent, Texture2D? icon, string title, long initial, long min, long max, Action<long> apply)
        {
            if (icon != null)
            {
                var image = ModMenuSkin.Icon(icon, 20);
                image.TooltipText = title;
                image.MouseFilter = Control.MouseFilterEnum.Pass;
                parent.AddChild(image);
            }
            var input = new LineEdit
            {
                Text = initial.ToString(CultureInfo.InvariantCulture),
                CustomMinimumSize = new Vector2(78, 32),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                Alignment = HorizontalAlignment.Right,
                AccessibilityName = title,
                TooltipText = $"{title} ({min:N0}-{max:N0})"
            };
            long saved = initial;
            void Submit()
            {
                if (long.TryParse(input.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
                {
                    value = Math.Clamp(value, min, max);
                    if (value != saved)
                    {
                        saved = value;
                        apply(value);
                        Commit();
                    }
                }
                input.Text = saved.ToString(CultureInfo.InvariantCulture);
            }
            input.TextSubmitted += _ => Submit();
            input.FocusExited += Submit;
            parent.AddChild(input);
            return input;
        }

        private Texture2D? ItemIcon(string localId) =>
            StaticGameCache.Get(_game).ItemByLocalId is { } items && items.TryGetValue(localId, out var item) ? item?.Icon : null;

        private Texture2D? SkillIconTexture(string id) =>
            StaticGameCache.Get(_game).SkillById is { } skills && skills.TryGetValue(id, out var entity) ? entity?.Icon : null;

        /// <summary>Icon of the first item that fits one of the skill's toolbelt slots matching <paramref name="slot"/>.</summary>
        private Texture2D? SlotIcon(GameEntity? entity, Func<ToolbeltSlotType, bool> slot, bool consumableOnly = false)
        {
            if (entity is not IToolbeltEntity { Toolbelt: { } belt } || belt.Config?.ToolbeltSlots == null) return null;
            var cache = StaticGameCache.Get(_game);
            if (cache.ToolbeltItemsBySlotType == null) return null;
            foreach (var definition in belt.Config.ToolbeltSlots)
            {
                if (definition.FitsType is not { } type || !slot(type) || !cache.ToolbeltItemsBySlotType.TryGetValue(type, out var items)) continue;
                foreach (var (item, cap) in items)
                    if ((!consumableOnly || SkillGearManager.IsConsumable(cap)) && item.Icon != null) return item.Icon;
            }
            return null;
        }

        private static bool IsCategory(ToolbeltSlotType type, string category) => type.Category?.LocalId == category;

        internal sealed record CardFlag(TextureRect Image, string Name, Func<bool> IsOn, Func<bool, string> Describe);

        private readonly Dictionary<string, List<CardFlag>> _cardFlags = new(StringComparer.Ordinal);

        /// <summary>the loadout settings a skill card shows as small icons (lit = on, dimmed = off).</summary>
        private List<(Texture2D Icon, string Name, Func<bool> IsOn, Func<bool, string> Describe)> CardFlagDefinitions(string id, GameEntity? entity)
        {
            var list = new List<(Texture2D, string, Func<bool>, Func<bool, string>)>();
            var fallback = HudIcons.Get(HudIcon.Spark, ModMenuSkin.Teal);
            SkillControls C() => AutomationConfigStore.Controls(id);
            string OnOff(bool on) => on ? "On" : "Off";
            list.Add((SlotIcon(entity, type => IsCategory(type, "Tool")) ?? entity?.Icon ?? fallback, "Equip best skill gear",
                () => C().AutoLoadout, on => OnOff(on)));
            list.Add((SlotIcon(entity, type => IsCategory(type, "Potion")) ?? fallback, "Use potions",
                () => C().UsePotions, on => OnOff(on)));
            // Same set as the Details tiles (cards are built only for standard non-combat skills); fallback icons when the
            // item art is not available yet.
            list.Add((SlotIcon(entity, type => !IsCategory(type, "Potion"), consumableOnly: true) ?? HudIcons.Get(HudIcon.Coin, ModMenuSkin.Amber),
                "Use other consumables", () => C().UseOtherConsumables,
                on => on ? "On (after this skill's upgrades and Mastery tasks)" : "Off"));
            if (id != "MelvorBase:Herblore")
                list.Add((SkillIconTexture("MelvorBase:Herblore") ?? fallback, "Brew potions while focused", () => C().BrewFocusPotions, on => OnOff(on)));
            if (id == "MelvorBase:Mining")
                list.Add((ItemIcon("StarfallSightingsLog") ?? fallback, "Auto-equip Sightings Logs", () => C().AutoSightingsLogs, on => OnOff(on)));
            if (id is "MelvorBase:Agility" or "MelvorBase:Thieving")
                list.Add((HudIcons.Get(HudIcon.Heart, ModMenuSkin.Red), "Auto-eat for this skill", () => C().AutoEat,
                    on => on ? $"On (below {C().EatBelowPercent}%)" : "Off"));
            return list;
        }

        /// <summary>Builds the icon strip for a standard non-combat skill card (fixed 16 px icons, never resizes the card).</summary>
        private HBoxContainer BuildCardFlags(string id, GameEntity? entity)
        {
            var strip = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            strip.AddThemeConstantOverride("separation", 4);
            var flags = new List<CardFlag>();
            foreach (var (icon, name, isOn, describe) in CardFlagDefinitions(id, entity))
            {
                var image = new TextureRect
                {
                    Texture = icon,
                    CustomMinimumSize = new Vector2(16, 16),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    MouseFilter = Control.MouseFilterEnum.Pass
                };
                strip.AddChild(image);
                flags.Add(new CardFlag(image, name, isOn, describe));
            }
            _cardFlags[id] = flags;
            RefreshCardFlags(id);
            return strip;
        }

        private void RefreshCardFlags(string id)
        {
            if (!_cardFlags.TryGetValue(id, out var flags)) return;
            foreach (var flag in flags)
            {
                if (!GodotObject.IsInstanceValid(flag.Image)) continue;
                bool on = flag.IsOn();
                var tint = on ? Colors.White : DimIcon;
                if (flag.Image.Modulate != tint) flag.Image.Modulate = tint;
                string tip = $"{flag.Name}: {flag.Describe(on)}";
                if (flag.Image.TooltipText != tip) flag.Image.TooltipText = tip;
            }
        }

        /// <summary>one-line summary at the top of a skill's Loadout.</summary>
        private static string LoadoutSummary(string id, bool combat)
        {
            var c = AutomationConfigStore.Controls(id);
            var parts = new List<string> { $"Gear {(c.AutoLoadout ? "on" : "off")}", $"Potions {(c.UsePotions ? "on" : "off")}" };
            if (!combat)
            {
                parts.Add(c.UseOtherConsumables ? "Consumables later" : "Consumables off");
                if (id != "MelvorBase:Herblore") parts.Add($"Brew {(c.BrewFocusPotions ? "on" : "off")}");
            }
            if (id == "MelvorBase:Mining") parts.Add($"Logs {(c.AutoSightingsLogs ? "on" : "off")}");
            if (id is "MelvorBase:Agility" or "MelvorBase:Thieving") parts.Add(c.AutoEat ? $"Eat below {c.EatBelowPercent}%" : "Eat off");
            return string.Join(" · ", parts);
        }

        /// <summary>one icon per item that can be buried for Prayer points; highlighted = allowed (default),
        /// dimmed = never auto-buried. Hover shows the item name.</summary>
        private void BuildAutoBuryItems(VBoxContainer section, AutomationSettings settings)
        {
            // Straight from the game's item registry (the cache may not be built yet when the menu is created).
            var buryable = _game.Data.GetDataRegistryOutput<Item>().GetAllObjects()
                .Where(item => item?.Capabilities != null && item.Capabilities.TryGet<BuryCapability>(out var bury) && bury.CurrencyGain.Quantity > 0)
                .OrderBy(item => item.Capabilities.Get<BuryCapability>()!.CurrencyGain.Quantity)
                .ThenBy(item => item.DisplayName?.Singular ?? item.LocalId, StringComparer.Ordinal)
                .ToArray();
            if (buryable.Length == 0) return;
            settings.AutoBuryExcludedItems ??= new HashSet<string>(StringComparer.Ordinal);
            // one even row (up to 10 items, otherwise two even rows): equal tiles that share the panel width, each icon
            // scaled into the same box. Before, each item's art was drawn at its own size, so tiles differed and one wrapped.
            var grid = new GridContainer
            {
                Columns = AutoBuryColumns(buryable.Length),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            grid.AddThemeConstantOverride("h_separation", 6);
            grid.AddThemeConstantOverride("v_separation", 6);
            section.AddChild(grid);
            foreach (var item in buryable)
            {
                string name = item.DisplayName?.Singular ?? item.LocalId;
                long points = item.Capabilities.Get<BuryCapability>()!.CurrencyGain.Quantity;
                string itemId = item.Id;
                var tile = BoxedIconToggle(grid, item.Icon, name, !settings.AutoBuryExcludedItems.Contains(itemId), allowed =>
                {
                    var excluded = AutomationConfigStore.Settings.AutoBuryExcludedItems ??= new HashSet<string>(StringComparer.Ordinal);
                    if (allowed) excluded.Remove(itemId); else excluded.Add(itemId);
                }, $"{points:N0} Prayer points each. Highlighted: buried automatically. Dimmed: never auto-buried.");
                tile.SetMeta("auto_bury_item", itemId);
            }
        }

        /// <summary>all Auto-Bury items on one row (the game has 8); more than 10 use two even rows.</summary>
        internal static int AutoBuryColumns(int count) => count <= 10 ? Math.Max(1, count) : (count + 1) / 2;

        private void BuildPrayerFuelItems(VBoxContainer section, AutomationSettings settings, StaticGameCache cache)
        {
            if (cache.Firemaking is not { } firemaking) return;
            var fuels = firemaking.Action.ActiveRecipes.Values
                .Where(recipe => recipe.Recipe.CurrencyReward is { Quantity: > 0 } reward
                    && reward.Currency.LocalId == "PrayerPoints")
                .SelectMany(recipe => SkillAutomationHandlers.GetCraftingItemCosts(recipe)
                    .Select(cost => (cost.Item, Points: recipe.Recipe.CurrencyReward!.Quantity)))
                .OrderBy(fuel => fuel.Points).DistinctBy(fuel => fuel.Item.Id).ToArray();
            if (fuels.Length == 0) return;
            var grid = new GridContainer { Columns = AutoBuryColumns(fuels.Length), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 6);
            grid.AddThemeConstantOverride("v_separation", 6);
            section.AddChild(grid);
            var excluded = settings.AutoBurnExcludedFuel ??= new HashSet<string>(StringComparer.Ordinal);
            foreach (var (item, points) in fuels)
            {
                string name = item.DisplayName?.Singular ?? item.LocalId;
                var tile = BoxedIconToggle(grid, item.Icon, name, !excluded.Contains(item.Id), allowed =>
                {
                    if (allowed) excluded.Remove(item.Id); else excluded.Add(item.Id);
                }, $"{points:N0} base Prayer Points per burn. Requires Auto-Refill Prayer and an unlocked Firemaking recipe.");
                tile.SetMeta("auto_burn_fuel", item.Id);
            }
        }

        internal const int BoxedTileHeight = 40;
        internal const int BoxedIconSize = 24;

        /// <summary>an icon-only toggle tile of fixed height that stretches to an equal share of its row; the icon is drawn
        /// in a fixed square (aspect kept, centred), so items with differently sized art give identical tiles.</summary>
        private Button BoxedIconToggle(Container parent, Texture2D? icon, string title, bool value, Action<bool> apply, string info)
        {
            var button = new Button
            {
                ToggleMode = true,
                ButtonPressed = value,
                Text = icon == null ? title : string.Empty,
                AccessibilityName = title,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                CustomMinimumSize = new Vector2(BoxedIconSize + 12, BoxedTileHeight),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand
            };
            button.AddThemeFontSizeOverride("font_size", 12);
            TextureRect? image = null;
            if (icon != null)
            {
                var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                image = new TextureRect
                {
                    Texture = icon,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    CustomMinimumSize = new Vector2(BoxedIconSize, BoxedIconSize),
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                center.AddChild(image);
                button.AddChild(center);
            }
            Tween? iconTween = null;
            void Paint(bool on, bool animate)
            {
                ModMenuSkin.Select(button, on, accent: ModMenuSkin.Teal);
                if (image != null)
                {
                    var target = on ? Colors.White : DimIcon;
                    if (iconTween != null && GodotObject.IsInstanceValid(iconTween)) iconTween.Kill();
                    iconTween = null;
                    if (animate && button.IsVisibleInTree() && !AutomationConfigStore.Settings.ReducedMotion)
                    {
                        iconTween = image.CreateTween();
                        iconTween.TweenProperty(image, "modulate", target, 0.14)
                            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                    }
                    else
                    {
                        image.Modulate = target;
                    }
                }
                HudTooltip.Set(button, $"{title}: {(on ? "On" : "Off")}\n{info}");
            }
            Paint(value, animate: false);
            button.Toggled += on => { apply(on); Paint(on, animate: true); Commit(); };
            parent.AddChild(button);
            return button;
        }
    }
}
