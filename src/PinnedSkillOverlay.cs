#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Farming;
using GamesByMalcs.Melvor2.Entities.Ranching;
using Godot;
using Melvor2MultiSkillMod.Automation;

namespace Melvor2MultiSkill
{
    internal static class PinWindowLayout
    {
        internal const float MinGap = 8f;

        internal static bool IsClear(IReadOnlyList<Rect2> placed, Rect2 candidate, float gap = MinGap)
        {
            var clearance = candidate.Grow(gap - 0.1f);
            for (int i = 0; i < placed.Count; i++)
                if (clearance.Intersects(placed[i])) return false;
            return true;
        }

        internal static Vector2 FindClearPosition(IReadOnlyList<Rect2> placed, Vector2 desired, Vector2 size,
            Vector2 bounds, List<Vector2> candidates, float gap = MinGap)
        {
            Vector2 clampedDesired = HudSizing.ClampPosition(desired, bounds, size);
            if (IsClear(placed, new Rect2(clampedDesired, size), gap)) return clampedDesired;

            candidates.Clear();
            for (int i = 0; i < placed.Count; i++)
            {
                var o = placed[i];
                candidates.Add(new Vector2(clampedDesired.X, o.End.Y + gap));
                candidates.Add(new Vector2(clampedDesired.X, o.Position.Y - size.Y - gap));
                candidates.Add(new Vector2(o.End.X + gap, clampedDesired.Y));
                candidates.Add(new Vector2(o.Position.X - size.X - gap, clampedDesired.Y));
            }
            int firstRing = candidates.Count;
            for (int i = 0; i < firstRing; i++)
            {
                for (int j = 0; j < placed.Count; j++)
                {
                    var o = placed[j];
                    candidates.Add(new Vector2(candidates[i].X, o.End.Y + gap));
                    candidates.Add(new Vector2(candidates[i].X, o.Position.Y - size.Y - gap));
                    candidates.Add(new Vector2(o.End.X + gap, candidates[i].Y));
                    candidates.Add(new Vector2(o.Position.X - size.X - gap, candidates[i].Y));
                }
            }
            Vector2 best = clampedDesired;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                Vector2 clamped = HudSizing.ClampPosition(candidates[i], bounds, size);
                float distance = clamped.DistanceSquaredTo(clampedDesired);
                if (distance >= bestDistance || !IsClear(placed, new Rect2(clamped, size), gap)) continue;
                best = clamped;
                bestDistance = distance;
            }
            return best;
        }
    }

    internal sealed class PinnedSkillOverlay
    {
        private readonly CanvasLayer _layer;
        private readonly PanelContainer _menu;
        private readonly PanelContainer _panel;
        private readonly ScrollContainer _scroll;
        private readonly VBoxContainer _rows = ModMenuSkin.Column(5);
        private readonly Action<string> _unpin;
        private readonly Dictionary<string, PinCard> _cards = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<PinCard> _hookedResize = new();
        private readonly List<Rect2> _dragObstacles = new();
        private Control? _focusPinPanel;
        private PinCard? _dragCard;
        private Vector2 _startPointer;
        private Vector2 _startCardPosition;
        private bool _moved;
        private bool _resolving;
        private const float PinWidth = 244;

        private sealed record PinCard(PanelContainer Panel, Label Status, SkillProgressRow Progress,
            SkillExperienceProgress Experience, HitpointsProgress? Health);

        internal PinnedSkillOverlay(CanvasLayer layer, PanelContainer menu, Action<string> unpin)
        {
            _layer = layer;
            _menu = menu;
            _unpin = unpin;
            _panel = new PanelContainer
            {
                Name = "PinnedSkills",
                Theme = menu.Theme,
                Visible = false,
                CustomMinimumSize = new Vector2(PinWidth, 0)
            };
            _panel.AddThemeStyleboxOverride("panel", ModMenuSkin.Box(ModMenuSkin.Background, ModMenuSkin.OuterBorder,
                radius: ModMenuSkin.ShellRadius, horizontal: 9, vertical: 8));
            var body = ModMenuSkin.Column(6);
            body.AddChild(MelvorNativeChrome.MakeSectionHeaderBand("Pinned Skills", window: true));
            _scroll = new ScrollContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            _scroll.AddChild(_rows);
            body.AddChild(_scroll);
            _panel.AddChild(body);
            WinterTheme.Attach(_panel);
            MelvorNativeChrome.AttachWindowBevel(_panel, ModMenuSkin.ShellRadius);
            _panel.Resized += OnWindowResized;
            layer.AddChild(_panel);
        }

        internal void SetFocusPinWindow(Control? focusPinPanel)
        {
            _focusPinPanel = focusPinPanel;
            if (_focusPinPanel != null)
                _focusPinPanel.Resized += OnWindowResized;
        }

        private void OnWindowResized()
        {
            if (_resolving || _dragCard != null || !GodotObject.IsInstanceValid(_panel)) return;
            ResolveOverlaps(last: null);
        }

        /// <summary>Between full refreshes, keep pinned XP readouts current (four times a second).</summary>
        internal void RefreshExperience(Game game)
        {
            if (_cards.Count == 0 || !game.IsSaveLoaded || !_panel.Visible) return;
            var cache = StaticGameCache.Get(game);
            foreach (var (id, card) in _cards)
                if (cache.SkillById.TryGetValue(id, out var entity))
                    card.Experience.Update((entity as ILeveledEntity<ExperienceComponent>)?.Experience, cache.Metrics);
        }

        internal void Update(Game game, IReadOnlyList<AutomationSkillViewModel> skills)
        {
            var pins = AutomationConfigStore.Settings.PinnedSkillIds;
            foreach (var id in _cards.Keys.Where(id => !AutomationConfigStore.IsSkillPinned(id)).ToArray())
            {
                var card = _cards[id];
                if (_dragCard == card) _dragCard = null;
                card.Panel.GetParent()?.RemoveChild(card.Panel);
                card.Panel.QueueFree();
                _cards.Remove(id);
            }

            if (pins.Count == 0 || !game.IsSaveLoaded)
            {
                _panel.Hide();
                return;
            }

            var savedPositions = AutomationConfigStore.Settings.PinnedSkillPositions;
            var cache = StaticGameCache.Get(game);
            var actions = SidebarCircleSync.GetActiveSkillActions(game);
            foreach (string id in pins)
            {
                var skill = skills.FirstOrDefault(skill => string.Equals(skill.EntityId, id, StringComparison.OrdinalIgnoreCase));
                if (skill == null || !cache.SkillById.TryGetValue(id, out var entity)) continue;
                if (!_cards.TryGetValue(id, out var card))
                {
                    _cards[id] = card = CreateCard(skill, entity.Icon);
                    HudMotion.Enter(card.Panel, new Vector2(0, 10), 0.92f);
                }
                actions.TryGetValue(entity, out var action);
                var status = SkillActivity.Describe(skill, action, AutomationConfigStore.AutomationRunning);
                string text = SkillAutomationHost.ActivityText(status);
                ModMenuSkin.SetText(card.Status, text);
                card.Status.TooltipText = text;
                SkillAutomationHost.SetActivityColor(card.Status, status.Kind);
                if (entity is FarmingEntity farm)
                {
                    var progress = FarmingProgress.Read(farm);
                    card.Progress.UpdatePassive(progress.Fraction, progress.Caption);
                }
                else if (entity is RanchingEntity)
                    card.Progress.UpdateIdle("Upkeep");
                else
                    card.Progress.Update(action);
                card.Experience.Update((entity as ILeveledEntity<ExperienceComponent>)?.Experience, cache.Metrics);
                if (card.Health != null)
                {
                    var hp = cache.Combat?.Player?.Health;
                    card.Health.Update(hp?.Current ?? 0, hp?.Max ?? 0);
                }

                if (_dragCard != card && savedPositions.TryGetValue(id, out var saved))
                    PositionDetachedCard(card, CanvasBounds() * new Vector2(saved.X, saved.Y));
            }

            // Pinned cards keep the largest size they have needed, so a changing status or meter can't make them
            // resize (and push each other around) on every refresh.
            foreach (var card in _cards.Values)
            {
                Vector2 needed = card.Panel.GetCombinedMinimumSize();
                Vector2 held = card.Panel.CustomMinimumSize;
                if (needed.X > held.X + 0.5f || needed.Y > held.Y + 0.5f)
                    card.Panel.CustomMinimumSize = new Vector2(Math.Max(held.X, needed.X), Math.Max(held.Y, needed.Y));
            }
            _panel.Visible = _rows.GetChildCount() > 0;
            if (_panel.Visible) Layout();
            ResolveOverlaps(last: null);
        }

        /// <summary>
        /// Keeps all pinned windows (docked stack, detached skill cards, and the pinned Focus Plan) separated by a
        /// visible gap so they never overlap or touch. <paramref name="last"/> is placed after settled windows.
        /// </summary>
        internal void ResolveOverlaps() => ResolveOverlaps(last: null);

        private void ResolveOverlaps(PinCard? last)
        {
            if (_resolving) return;
            Vector2 bounds = CanvasBounds();
            if (bounds.X <= 0 || bounds.Y <= 0) return;
            _resolving = true;
            try
            {
                _placed.Clear();
                if (_panel.Visible) _placed.Add(new Rect2(_panel.Position, _panel.Size));
                bool focusExternal = _focusPinPanel != null && GodotObject.IsInstanceValid(_focusPinPanel)
                    && _focusPinPanel.Visible && _focusPinPanel.GetParent() == _layer;
                // When dropping a skill card onto the screen, keep settled Focus Plan fixed so the dropped card dodges it.
                if (last != null && focusExternal)
                    _placed.Add(new Rect2(_focusPinPanel!.Position, _focusPinPanel.Size));

                foreach (string id in AutomationConfigStore.Settings.PinnedSkillIds)
                {
                    if (!_cards.TryGetValue(id, out var card) || card == last || card == _dragCard) continue;
                    Place(card, bounds);
                }
                if (last != null && _cards.ContainsValue(last)) Place(last, bounds);

                if (last == null && focusExternal)
                {
                    Vector2 focusSize = _focusPinPanel!.Size;
                    if (!PinWindowLayout.IsClear(_placed, new Rect2(_focusPinPanel.Position, focusSize)))
                    {
                        _focusPinPanel.Position = PinWindowLayout.FindClearPosition(
                            _placed, _focusPinPanel.Position, focusSize, bounds, _candidates);
                    }
                    _placed.Add(new Rect2(_focusPinPanel.Position, focusSize));
                }
            }
            finally
            {
                _resolving = false;
            }
        }

        private readonly List<Rect2> _placed = new();
        private readonly List<Vector2> _candidates = new();

        private void Place(PinCard card, Vector2 bounds)
        {
            if (card.Panel.GetParent() != _layer || !card.Panel.Visible) return;
            Vector2 size = card.Panel.Size;
            Vector2 start = card.Panel.Position;
            Vector2 best = PinWindowLayout.FindClearPosition(_placed, start, size, bounds, _candidates);
            if (best != start) card.Panel.Position = best;
            _placed.Add(new Rect2(card.Panel.Position, size));
        }

        private PinCard CreateCard(AutomationSkillViewModel skill, Texture2D? icon)
        {
            var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            card.AddThemeStyleboxOverride("panel", ModMenuSkin.SharedBox(ModMenuSkin.Surface, ModMenuSkin.Border,
                radius: ModMenuSkin.CardRadius, horizontal: 8, vertical: 7));
            var body = ModMenuSkin.Column(4);
            var heading = ModMenuSkin.Row(6);
            heading.MouseFilter = Control.MouseFilterEnum.Stop;
            heading.MouseDefaultCursorShape = Control.CursorShape.Drag;
            heading.TooltipText = "Drag " + skill.DisplayName;
            var tile = ModMenuSkin.SkillIcon(icon, skill.DisplayName);
            tile.MouseFilter = Control.MouseFilterEnum.Ignore;
            heading.AddChild(tile);
            var title = ModMenuSkin.Column(2);
            title.MouseFilter = Control.MouseFilterEnum.Pass;
            var name = ModMenuSkin.Label(skill.DisplayName, 13, strong: true);
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            title.AddChild(name);
            var status = ModMenuSkin.Label("", 12, ModMenuSkin.Muted);
            status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            status.MouseFilter = Control.MouseFilterEnum.Pass;
            title.AddChild(status);
            heading.AddChild(title);
            var unpin = ModMenuSkin.Button("", () => _unpin(skill.EntityId), "Unpin " + skill.DisplayName);
            unpin.AccessibilityName = unpin.TooltipText;
            unpin.Icon = HudIcons.Get(HudIcon.Close, ModMenuSkin.Muted);
            unpin.IconAlignment = HorizontalAlignment.Center;
            unpin.CustomMinimumSize = new Vector2(34, 34);
            unpin.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            heading.AddChild(unpin);
            body.AddChild(heading);
            var health = skill.LocalId == "Hitpoints" ? new HitpointsProgress(body) : null;
            var experience = new SkillExperienceProgress(body, skill.DisplayName, skill.EntityId, timeOnly: true);
            var progress = new SkillProgressRow(body, skill.DisplayName, false, MultiSkillHudInstance.StopSingleAction);
            card.AddChild(body);
            WinterTheme.Attach(card, WinterSurface.Card);
            _rows.AddChild(card);
            var pinned = new PinCard(card, status, progress, experience, health);
            heading.GuiInput += input => HandleDrag(skill.EntityId, pinned, heading, input);
            return pinned;
        }

        private Vector2 CanvasBounds() => _panel.GetViewportRect().Size / Math.Max(0.01f, _layer.Scale.X);

        private void HandleDrag(string skillId, PinCard card, Control heading, InputEvent input)
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse)
            {
                if (mouse.Pressed)
                {
                    _dragCard = card;
                    _moved = false;
                    _startPointer = heading.GetGlobalTransform() * mouse.Position;
                    _startCardPosition = card.Panel.GlobalPosition;
                }
                else if (_dragCard == card)
                {
                    _dragCard = null;
                    if (_moved)
                    {
                        PositionDetachedCard(card, card.Panel.GlobalPosition);
                        _panel.Visible = _rows.GetChildCount() > 0;
                        if (_panel.Visible) Layout();
                        // A dropped card that lands on another pin slides to the nearest clear spot.
                        ResolveOverlaps(last: card);
                        SavePosition(skillId, card, card.Panel.Position);
                    }
                }
                heading.AcceptEvent();
            }
            else if (input is InputEventMouseMotion motion && _dragCard == card)
            {
                Vector2 offset = heading.GetGlobalTransform() * motion.Position - _startPointer;
                if (!_moved && offset.LengthSquared() < 16) return;
                _moved = true;
                // Keep mouse capture until button release while the card leaves its container layout.
                if (card.Panel.GetParent() == _rows) card.Panel.TopLevel = true;
                Vector2 bounds = CanvasBounds();
                _dragObstacles.Clear();
                if (_panel.Visible && _rows.GetChildren().Cast<Control>().Any(child => child != card.Panel && child.Visible))
                    _dragObstacles.Add(new Rect2(_panel.Position, _panel.Size));
                foreach (var other in _cards.Values)
                {
                    if (other == card || other.Panel.GetParent() != _layer || !other.Panel.Visible) continue;
                    _dragObstacles.Add(new Rect2(other.Panel.Position, other.Panel.Size));
                }
                if (_focusPinPanel != null && GodotObject.IsInstanceValid(_focusPinPanel) && _focusPinPanel.Visible)
                    _dragObstacles.Add(new Rect2(_focusPinPanel.Position, _focusPinPanel.Size));
                Vector2 desired = HudSizing.ClampPosition(_startCardPosition + offset, bounds, card.Panel.Size);
                card.Panel.GlobalPosition = PinWindowLayout.FindClearPosition(_dragObstacles, desired, card.Panel.Size, bounds, _candidates);
                heading.AcceptEvent();
            }
        }

        private void SavePosition(string skillId, PinCard card, Vector2 position)
        {
            Vector2 bounds = CanvasBounds();
            if (bounds.X <= 0 || bounds.Y <= 0) return;
            PositionDetachedCard(card, position);
            Vector2 normalized = card.Panel.Position / bounds;
            AutomationConfigStore.Settings.PinnedSkillPositions[skillId] = new(normalized.X, normalized.Y);
            AutomationConfigStore.Save();
        }

        private void PositionDetachedCard(PinCard card, Vector2 position)
        {
            if (card.Panel.GetParent() != _layer)
            {
                card.Panel.Theme = _panel.Theme;
                card.Panel.Reparent(_layer, keepGlobalTransform: false);
                card.Panel.TopLevel = false;
                card.Panel.CustomMinimumSize = new Vector2(PinWidth, 0);
                if (_hookedResize.Add(card))
                    card.Panel.Resized += OnWindowResized;
            }
            Vector2 size = card.Panel.GetCombinedMinimumSize();
            if (card.Panel.Size.DistanceSquaredTo(size) > 0.25f)
                card.Panel.Size = size;
            card.Panel.Position = HudSizing.ClampPosition(position, CanvasBounds(), size);
        }

        private void Layout()
        {
            Vector2 bounds = CanvasBounds();
            Rect2 menu = new(_menu.Position, _menu.Size);
            const float gap = 10f;
            float width = _panel.CustomMinimumSize.X;
            bool roomLeft = menu.Position.X >= width + gap;
            bool roomRight = bounds.X - menu.End.X >= width + gap;
            float widthWithMargin = width + gap;
            bool side = roomLeft || roomRight;
            float verticalSpace = side ? bounds.Y - 76 : Math.Max(bounds.Y - menu.End.Y, menu.Position.Y);
            _scroll.CustomMinimumSize = new Vector2(0,
                Math.Min(_rows.GetCombinedMinimumSize().Y, Math.Max(62, verticalSpace - 40)));
            Vector2 size = _panel.GetCombinedMinimumSize();
            if (_panel.Size.DistanceSquaredTo(size) > 0.25f) _panel.Size = size;

            Vector2 preferred = side
                ? new Vector2(roomLeft ? menu.Position.X - widthWithMargin : menu.End.X + gap, Math.Max(40, menu.Position.Y))
                : new Vector2(menu.End.X - size.X,
                    bounds.Y - menu.End.Y >= size.Y + gap ? menu.End.Y + gap : menu.Position.Y - size.Y - gap);
            _panel.Position = HudSizing.ClampPosition(preferred, bounds, size);
        }
    }
}
