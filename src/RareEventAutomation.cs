using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.RareEvents;
using GamesByMalcs.Melvor2.Modals;
using HarmonyLib;
using Melvor2MultiSkill;

namespace Melvor2MultiSkillMod.Automation
{
    internal sealed class RareEventAutomation
    {
        private static readonly ConditionalWeakTable<ActiveRareBonusesEvent, object> Handled = new();
        private static readonly object Marker = new();
        // failed activations are retried a few times instead of being given up after one try.
        private static readonly ConditionalWeakTable<ActiveRareBonusesEvent, StrongBox<int>> Attempts = new();
        // Events the user paused from the Rare Events panel (the only caller of ActiveRareBonusesEvent.Pause).
        private static readonly ConditionalWeakTable<ActiveRareBonusesEvent, object> UserPaused = new();
        private const int MaxActivationAttempts = 3;
        // "Rare Event Observed" popups seen on screen; closed (like "Decide Later") once the mod has activated the event,
        // so a popup asking to activate an event that is already running doesn't stay open.
        // the game queues these popups (ModalRequestor/ModalManager) and can show one long after its event was
        // activated and used up. Modal.Close only works once the popup has finished opening (State == Fired); a Cancel during
        // the opening animation was ignored and the popup was then forgotten, so it stayed on screen. Popups now stay tracked
        // until they are really closed, and each one remembers its own event.
        private static readonly List<WeakReference<RareEventObservedModal>> ObservedModals = new();
        private static readonly ConditionalWeakTable<RareEventObservedModal, RareBonusesEvent> ModalEvents = new();
        private readonly Game _game;
        private readonly RareEventsComponent[] _components;
        internal (DateTime At, string Name) LastActivation { get; private set; }

        internal RareEventAutomation(Game game)
        {
            _game = game;
            _components = game.Entities.GetAllObjects()
                .SelectMany(entity => entity.Components.Values)
                .OfType<RareEventsComponent>()
                .Distinct()
                .ToArray();
        }

        internal static void Install(Harmony harmony)
        {
            ModHealth.TryPatch(harmony, "Rare Events",
                AccessTools.Method(typeof(ActiveRareBonusesEvent), nameof(ActiveRareBonusesEvent.Pause)),
                postfix: typeof(RareEventAutomation).GetMethod(nameof(PausePostfix),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static),
                targetName: "ActiveRareBonusesEvent.Pause");
            ModHealth.TryPatch(harmony, "Rare Events",
                AccessTools.Method(typeof(RareEventObservedModal), "_Ready"),
                postfix: typeof(RareEventAutomation).GetMethod(nameof(ObservedModalReadyPostfix),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static),
                targetName: "RareEventObservedModal._Ready");
            ModHealth.TryPatch(harmony, "Rare Events",
                AccessTools.Method(typeof(RareEventObservedModal), nameof(RareEventObservedModal.SetRareEvent)),
                postfix: typeof(RareEventAutomation).GetMethod(nameof(ObservedModalSetEventPostfix),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static),
                targetName: "RareEventObservedModal.SetRareEvent");
        }

        private static void ObservedModalReadyPostfix(RareEventObservedModal __instance) => TrackModal(__instance);

        private static void ObservedModalSetEventPostfix(RareEventObservedModal __instance, RareBonusesEvent __0)
        {
            if (__0 == null) return;
            ModalEvents.AddOrUpdate(__instance, __0);
            TrackModal(__instance);
        }

        private static void TrackModal(RareEventObservedModal modal)
        {
            ObservedModals.RemoveAll(reference => !reference.TryGetTarget(out var tracked) || !Godot.GodotObject.IsInstanceValid(tracked)
                || ReferenceEquals(tracked, modal));
            ObservedModals.Add(new WeakReference<RareEventObservedModal>(modal));
        }

        private static void PausePostfix(ActiveRareBonusesEvent __instance)
        {
            Handled.GetValue(__instance, _ => Marker);
            UserPaused.GetValue(__instance, _ => Marker);
        }

        internal void Tick()
        {
            if (!_game.IsSaveLoaded) return;
            StaticGameCache.TryGetExisting(_game, out var cache);
            if (AutomationConfigStore.Settings.AutoActivateRareEvents)
            {
                foreach (var component in _components)
                    if (TryActivatePending(component.ActiveBonuses))
                    {
                        string name = component.Entity?.DisplayName?.Text ?? component.Entity?.LocalId ?? "Rare Event";
                        LastActivation = (DateTime.Now, name);
                        ModNotifications.Post(NoticeLevel.Info, $"Rare Event activated for {name}.");
                        ModLogger.Info($"Rare Event activated automatically: {component.ActiveBonuses?.Event?.LocalId} for {name}");
                    }
                // Close the popups whose event is no longer waiting to be activated (a paused event stays the user's choice).
                if (ObservedModals.Count > 0) CloseResolvedModals();
            }
            // skills whose rare-event boost is active with charges left; an idle one starts its fallback at once.
            if (cache == null) return;
            var boosted = cache.RareBoostedSkills;
            boosted.Clear();
            foreach (var component in _components)
                if (component.ActiveBonuses is { IsActivated: true, ChargesLeft: > 0 } && component.Entity?.Id is { } owner)
                    boosted.Add(owner);
        }

        internal long ActiveCharges()
        {
            long charges = 0;
            foreach (var component in _components)
                if (component.ActiveBonuses is { IsActivated: true } active) charges += active.ChargesLeft;
            return charges;
        }

        /// <summary>A pending event the mod should still activate (not running, has charges, not paused by the user).</summary>
        private static bool IsWaiting(ActiveRareBonusesEvent? pending) =>
            pending != null && !pending.IsActivated && pending.ChargesLeft > 0 && !Handled.TryGetValue(pending, out _);

        /// <summary>True while some skill still has this event (or, when the popup's event is unknown, any event) pending:
        /// not activated and not paused by the user. Such a popup is left for the user (or for activation first).</summary>
        private bool HasWaitingEvent(RareBonusesEvent? rareEvent) => _components.Any(component =>
            component.ActiveBonuses is { } bonuses && !bonuses.IsActivated && !UserPaused.TryGetValue(bonuses, out _)
            && (rareEvent == null || ReferenceEquals(bonuses.Event, rareEvent)));

        private void CloseResolvedModals()
        {
            for (int i = ObservedModals.Count - 1; i >= 0; i--)
            {
                if (!ObservedModals[i].TryGetTarget(out var modal) || !Godot.GodotObject.IsInstanceValid(modal)
                    || modal.State is Modal.ModalState.Closing or Modal.ModalState.Closed)
                {
                    ObservedModals.RemoveAt(i);
                    continue;
                }
                // Still opening (or not on screen yet): Close is ignored by the game until it has opened, so try again later.
                if (!modal.IsInsideTree() || modal.State != Modal.ModalState.Fired) continue;
                ModalEvents.TryGetValue(modal, out var rareEvent);
                if (HasWaitingEvent(rareEvent)) continue;
                try
                {
                    modal.Cancel();
                    if (modal.State is Modal.ModalState.Closing or Modal.ModalState.Closed)
                    {
                        ObservedModals.RemoveAt(i);
                        ModLogger.Info($"Rare Event popup closed: {rareEvent?.LocalId ?? "event"} is already active or finished.");
                    }
                }
                catch (Exception ex)
                {
                    ModLogger.Warn($"Rare Event popup close: {ex.Message}");
                    ObservedModals.RemoveAt(i);
                }
            }
        }

        internal static bool TryActivatePending(ActiveRareBonusesEvent? pending)
        {
            if (!IsWaiting(pending)) return false;
            var tries = Attempts.GetValue(pending!, _ => new StrongBox<int>(0));
            if (tries.Value >= MaxActivationAttempts) return false;
            tries.Value++;
            // Record the instance before calling the native API, which can dispatch callbacks synchronously.
            Handled.GetValue(pending!, _ => Marker);
            try
            {
                pending!.Activate();
                if (pending.IsActivated) return true;
                ModLogger.Warn($"Rare Event {pending.Event?.Id} did not activate (try {tries.Value}/{MaxActivationAttempts}).");
            }
            catch (Exception ex)
            {
                ModLogger.Error($"Rare Event activation for {pending!.Event?.Id} (try {tries.Value}/{MaxActivationAttempts}): {ex.Message}");
            }
            // Not activated: allow another try on a later tick, up to MaxActivationAttempts.
            if (tries.Value < MaxActivationAttempts) Handled.Remove(pending);
            return false;
        }
    }
}
