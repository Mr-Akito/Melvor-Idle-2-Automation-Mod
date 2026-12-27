#nullable enable
using System;
using Godot;
using Melvor2MultiSkillMod.Automation;

namespace Melvor2MultiSkill
{
    internal sealed partial class SkillAutomationHost
    {
        // moving between pages. The old content leaves (90 ms), the page changes while nothing shows, and the new
        // content arrives from the side the person moved towards. OpenPage, ShowSettingsPage and EditSkill stay immediate.
        private bool _navigating;
        private Action? _pendingNavigation;
        private Control? _leavingHeader;

        private static int TabOrder(int page) => page switch { 0 => 0, 5 => 1, 6 => 2, 3 => 3, 4 => 4, _ => 5 };
        private int CurrentPage() => Array.FindIndex(_pages, page => page.Visible);
        private Control? HeaderFor(int page) => page switch { 0 => _browse.Visible ? _skillJump : null, 3 or 4 => _passiveNav, 2 => _settingsHeader, _ => null };

        private void NavigateTo(int page)
        {
            int from = CurrentPage();
            // The highlight answers the click at once; the content follows.
            for (int i = 0; i < _tabs.Length; i++)
                ModMenuSkin.SelectTab(_tabs[i], TabPages[i] == (page == 4 ? 3 : page));
            if (page is 3 or 4 && from is 3 or 4)
            {
                ModMenuSkin.SelectTab(_passiveButtons[0], page == 3);
                ModMenuSkin.SelectTab(_passiveButtons[1], page == 4);
            }
            if (from == page && _pendingNavigation == null) { OpenPage(page, true); return; }
            float side = Math.Sign(TabOrder(page) - TabOrder(from)) * HudMotion.PageShift;
            Control? old = HeaderFor(from), next = HeaderFor(page);
            Transition(() => OpenPage(page, true), new Vector2(side, 0), 1f, 1f, old == next ? null : old, old == next ? null : next);
        }

        private void NavigateSettings(int tab)
        {
            int from = _settingsTab;
            ModMenuSkin.SelectTab(_basicButton!, tab == 0);
            ModMenuSkin.SelectTab(_graphicsButton!, tab == 1);
            ModMenuSkin.SelectTab(_advancedButton!, tab == 2);
            bool filtering = _settingsSearch?.Text.Length > 0;
            if (from == tab && !filtering && _pendingNavigation == null) return;
            Transition(() => { ShowSettingsPage(tab); _scroll.Reset(); }, new Vector2(Math.Sign(tab - from) * HudMotion.PageShift, 0), 1f, 1f, null, null);
        }

        /// <param name="shift">Direction and distance the new content travels; the old content moves the same way, less far.</param>
        private void Transition(Action change, Vector2 shift, float exitScale, float enterScale, Control? oldHeader, Control? newHeader)
        {
            // A second click while the old content is still leaving only changes where to go.
            bool leaving = _pendingNavigation != null;
            _pendingNavigation = () =>
            {
                _navigating = true;
                // Whatever happens in the page change, the content must come back into view.
                try { change(); }
                catch (Exception ex) { ModLogger.Error($"Menu navigation: {ex.Message}"); }
                finally { _navigating = false; }
                // The header that left with the first click, even if a second click then went somewhere else.
                if (_leavingHeader is { } left) { _leavingHeader = null; HudMotion.Restore(left); }
                HudMotion.Enter(_pageStack, shift, enterScale);
                if (newHeader is { Visible: true }) HudMotion.Enter(newHeader, shift);
            };
            if (leaving) return;
            _leavingHeader = oldHeader is { Visible: true } ? oldHeader : null;
            if (oldHeader is { Visible: true }) HudMotion.Exit(oldHeader, shift * -0.35f, 1f, () => { });
            HudMotion.Exit(_pageStack, shift * -0.35f, exitScale, () =>
            {
                var pending = _pendingNavigation;
                _pendingNavigation = null;
                pending?.Invoke();
            });
        }
    }
}
