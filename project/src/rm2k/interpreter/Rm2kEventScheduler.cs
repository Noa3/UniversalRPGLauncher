using System;
using System.Collections.Generic;
using System.Linq;
using UniversalRPG.Rm2k.Presentation;
using UniversalRPG.Rm2k.Simulation;

namespace UniversalRPG.Rm2k.Interpreter;

/// <summary>Layer rule the Player applies when looking for a triggering event.</summary>
public enum Rm2kTriggerLayerRule
{
    /// <summary>Event in front of the player: it must share the player's layer.</summary>
    MustBeSame,
    /// <summary>Event on the player's own tile: it must not share the player's layer.</summary>
    MustNotBeSame,
}

/// <summary>
/// Owns bounded interpreters for the current RM2K map. Imported commands are
/// still data; only the native EventInterpreter receives them. Autorun pages
/// are started once, parallel pages may be restarted after completion, and
/// action/touch pages require an explicit trigger call from the host.
/// </summary>
public sealed class Rm2kEventScheduler
{
    public const int MaxEvents = 1000;

    /// <summary>liblcf rpg::EventPage::Layers: below = 0, same = 1, above = 2.</summary>
    public const int LayerBelow = 0;
    public const int LayerSame = 1;
    public const int LayerAbove = 2;

    /// <summary>RPG_RT allows a maximum of 3 counter tiles in an action chain.</summary>
    public const int MaxCounterTiles = 3;

    private readonly GameSimulationState _state;
    private readonly List<Rm2kMap.Event> _events = new();
    private readonly Dictionary<int, EventInterpreter> _active = new();
    private readonly HashSet<int> _autorunStarted = new();
    private readonly HashSet<int> _parallelStarted = new();
    private PresentationState? _presentation;
    private readonly List<Parser.Rm2kCommonEvent> _commonEvents = new();

    /// <summary>The database's common events. Calls use the negative id as a key; automatic and parallel ones run here.</summary>
    public void SetCommonEvents(IEnumerable<Parser.Rm2kCommonEvent> pEvents)
    {
        _commonEvents.Clear();
        _commonEvents.AddRange(pEvents);
        foreach (var key in _active.Keys.Where(k => k < 0 && k > -1_000_000).ToList()) _active.Remove(key);
    }

    public Rm2kEventScheduler(GameSimulationState pState, PresentationState? pPresentation = null)
    {
        _state = pState ?? throw new ArgumentNullException(nameof(pState));
        _presentation = pPresentation;
    }

    public int ActiveInterpreterCount => _active.Count;
    public int AutoStartedCount => _autorunStarted.Count;
    public string DescribeEvents() => string.Join(";", _events.Select(e => $"ev{e.Id}@{e.X},{e.Y} pages={e.Pages.Count} sel={(Rm2kEventPageSelector.Select(e, _state, Rm2kEventTrigger.AutoStart) != null)} active={(Rm2kEventPageSelector.SelectActive(e, _state) is { } ap ? e.Pages.IndexOf(ap) + ":trig" + ap.Trigger : "none")} sw1883={(_state.Switches.Count > 1882 ? _state.Switches[1882] : false)} swCount={_state.Switches.Count} cond=[{string.Join(",", e.Pages.Select(pg => pg.Conditions == null ? "null" : string.Join("/", pg.Conditions.Select(kv => kv.Key + "=" + kv.Value))))}]"));
    public int EventCount => _events.Count;
    public bool HasBlockingInterpreter => _active.Values.Any(interpreter => interpreter.IsRunning && !interpreter.IsParallel);
    public bool IsMessageActive => _presentation?.MessageVisible == true
        || _state.WaitingFor == GameSimulationState.WaitReason.MessageOpen;
    public bool HasDecisionWait => _active.Values.Any(interpreter => interpreter.IsWaitingForDecision);

    public bool SubmitDecision()
    {
        var accepted = false;
        foreach (var interpreter in _active.Values)
        {
            accepted |= interpreter.SubmitDecision();
        }
        return accepted;
    }

    public void SetEvents(IEnumerable<Rm2kMap.Event> pEvents)
    {
        if (pEvents == null) throw new ArgumentNullException(nameof(pEvents));
        _events.Clear();
        var inspected = 0;
        var inputExceeded = false;
        foreach (var eventData in pEvents)
        {
            inspected++;
            if (inspected > MaxEvents)
            {
                inputExceeded = true;
                break;
            }

            if (eventData != null)
            {
                _events.Add(eventData);
            }
        }

        if (inputExceeded)
        {
            _state.AddDiagnostic($"RM2K event limit reached; input inspection stopped after {MaxEvents} entries.");
        }
        EventInterpreter? carried = null;
        if (_transferOwner is { } owner && _active.TryGetValue(owner, out var running) && running.IsRunning)
        {
            carried = running;
        }
        _transferOwner = null;
        _active.Clear();
        if (carried != null)
        {
            // Keyed apart from the new map's own event ids (and from common events).
            _active[-1_000_000 - carried.EventId] = carried;
        }
        _autorunStarted.Clear();
        _parallelStarted.Clear();
    }

    public void Clear()
    {
        _events.Clear();
        _active.Clear();
        _autorunStarted.Clear();
        _parallelStarted.Clear();
    }

    public void SetPresentation(PresentationState? pPresentation) => _presentation = pPresentation;

    /// <summary>
    /// Supplies the nested CallEvent resolver. Map events are already owned by
    /// this scheduler, so the default resolver answers from its own event list.
    /// </summary>
    public Func<int, int, IReadOnlyList<Rm2kMap.EventCommand>?>? EventCommandResolver { get; set; }

    /// <summary>Starts a Move Event route on a character (an event id, or 10001 for the hero).</summary>
    public Func<int, int, IReadOnlyList<Rm2kMap.MoveCommand>, bool, bool, bool>? MoveRouteStarter { get; set; }

    /// <summary>Moves a map event; returns false when the id is unknown.</summary>
    public Func<int, int, int, int, bool>? EventLocationSetter { get; set; }

    /// <summary>Deactivates a map event and stops its interpreter.</summary>
    public Func<int, bool>? EventDeactivator { get; set; }

    private bool ApplyEventLocation(int pEventId, int pX, int pY, int pDirection)
    {
        if (EventLocationSetter != null)
        {
            return EventLocationSetter(pEventId, pX, pY, pDirection);
        }
        foreach (var eventData in _events)
        {
            if (eventData.Id != pEventId)
            {
                continue;
            }
            eventData.X = pX;
            eventData.Y = pY;
            return true;
        }
        return false;
    }

    private bool DeactivateEvent(int pEventId)
    {
        if (EventDeactivator != null)
        {
            return EventDeactivator(pEventId);
        }
        var found = false;
        foreach (var eventData in _events)
        {
            if (eventData.Id == pEventId)
            {
                found = true;
            }
        }
        if (!found)
        {
            return false;
        }
        _active.Remove(pEventId);
        _autorunStarted.Add(pEventId);
        _parallelStarted.Add(pEventId);
        return true;
    }

    private IReadOnlyList<Rm2kMap.EventCommand>? ResolveCommands(int pEventId, int pPageIndex)
    {
        if (pEventId < 0)
        {
            return _commonEvents.FirstOrDefault(c => c.Id == -pEventId)?.Commands;
        }
        if (EventCommandResolver != null)
        {
            return EventCommandResolver(pEventId, pPageIndex);
        }
        foreach (var eventData in _events)
        {
            if (eventData.Id != pEventId || eventData.Pages.Count == 0)
            {
                continue;
            }
            var pageNumber = pPageIndex <= 0 ? 0 : pPageIndex - 1;
            return pageNumber < eventData.Pages.Count ? eventData.Pages[pageNumber].Commands : null;
        }
        return null;
    }

    public void ExecuteFrame()
    {
        StartAutomaticPages(Rm2kEventTrigger.AutoStart, _autorunStarted, restartWhenFinished: false);
        StartAutomaticPages(Rm2kEventTrigger.Parallel, _parallelStarted, restartWhenFinished: true);
        StartCommonEvents();
        var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        ExecuteActive();
        if (System.Environment.GetEnvironmentVariable("URPG_RM2K_PERF") == "1")
            Godot.GD.Print($"RM2K PERF active={_active.Count} ms={System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds:F1}");
    }

    private void StartCommonEvents()
    {
        foreach (var common in _commonEvents)
        {
            if (common.Trigger != Parser.Rm2kCommonEvent.TriggerAutomatic && common.Trigger != Parser.Rm2kCommonEvent.TriggerParallel) continue;
            var key = -common.Id;
            if (_active.ContainsKey(key)) continue;
            if (common.UsesSwitch && !(common.SwitchId >= 1 && common.SwitchId <= _state.Switches.Count && _state.Switches[common.SwitchId - 1])) continue;
            if (common.Commands.Count == 0) continue;
            if (common.Trigger == Parser.Rm2kCommonEvent.TriggerAutomatic && HasBlockingInterpreter) continue;
            _active[key] = new EventInterpreter(_state, key, common.Commands, _presentation,
                ResolveCommands, ApplyEventLocation, DeactivateEvent, null, MoveRouteStarter)
            {
                IsParallel = common.Trigger == Parser.Rm2kCommonEvent.TriggerParallel
            };
        }
    }

    /// <summary>Hands pressed key names to every interpreter waiting in a Key Input Processing command.</summary>
    public bool PressKeys(IReadOnlyList<string> pPressed)
    {
        if (_presentation?.PendingKeyInputVariableId == null) return false;
        foreach (var interpreter in _active.Values.ToList())
        {
            interpreter.PressKeys(pPressed);
            if (_presentation.PendingKeyInputVariableId == null) return true;
        }
        return _presentation.PendingKeyInputVariableId == null;
    }

    public bool TriggerAction(int pEventId) => Trigger(pEventId, Rm2kEventTrigger.Action);

    public bool TriggerAt(int pX, int pY, Rm2kEventTrigger pTrigger)
    {
        var eventData = _events.FirstOrDefault(pEvent => pEvent.X == pX && pEvent.Y == pY);
        return eventData != null && Trigger(eventData.Id, pTrigger);
    }

    public bool TriggerTouch(int pEventId) => Trigger(pEventId, Rm2kEventTrigger.Touched);

    /// <summary>
    /// Verified Game_Player::CheckEventTriggerThere. The action trigger is
    /// searched on the tile in front of the player, and when that tile is a
    /// counter tile the search continues over at most three counter tiles in the
    /// facing direction. RPG_RT allows a maximum of three counter tiles, and the
    /// loop stops as soon as an action event was found.
    /// </summary>
    public bool TriggerActionFacing()
    {
        var (frontX, frontY) = _state.FrontTile(_state.MapX, _state.MapY, _state.FacingDirection);
        // The Player checks the tile in front first, then steps over a counter
        // tile before checking the next one, at most three times.
        var gotAction = TriggerAt(frontX, frontY, Rm2kEventTrigger.Action, Rm2kTriggerLayerRule.MustBeSame);
        for (var step = 0; !gotAction && step < MaxCounterTiles; step++)
        {
            if (!_state.IsCounterAt(frontX, frontY))
            {
                break;
            }
            (frontX, frontY) = _state.FrontTile(frontX, frontY, _state.FacingDirection);
            gotAction |= TriggerAt(frontX, frontY, Rm2kEventTrigger.Action, Rm2kTriggerLayerRule.MustBeSame);
        }
        return gotAction;
    }

    /// <summary>
    /// Verified Game_Player::CheckEventTriggerHere: action pages on the player's
    /// own tile count when they are not on the same layer.
    /// </summary>
    public bool TriggerActionHere()
    {
        return TriggerAt(_state.MapX, _state.MapY, Rm2kEventTrigger.Action, Rm2kTriggerLayerRule.MustNotBeSame);
    }

    /// <summary>
    /// Verified Game_Player::CheckEventTriggerThere for the walking case: only
    /// touched and collision pages on the tile in front are evaluated, with no
    /// counter tile walk.
    /// </summary>
    public bool TriggerTouchOrCollisionFacing()
    {
        var (frontX, frontY) = _state.FrontTile(_state.MapX, _state.MapY, _state.FacingDirection);
        return TriggerAt(frontX, frontY, Rm2kEventTrigger.Touched, Rm2kTriggerLayerRule.MustBeSame)
            || TriggerAt(frontX, frontY, Rm2kEventTrigger.Collision, Rm2kTriggerLayerRule.MustBeSame);
    }

    /// <summary>
    /// Verified Game_Player::UpdateMovement: after a successful step, when the
    /// player comes to a stop, touched and collision pages are evaluated on the
    /// player's own tile, so they must not share the player's layer.
    /// </summary>
    public bool TriggerTouchOrCollisionHere()
    {
        return TriggerAt(_state.MapX, _state.MapY, Rm2kEventTrigger.Touched, Rm2kTriggerLayerRule.MustNotBeSame)
            || TriggerAt(_state.MapX, _state.MapY, Rm2kEventTrigger.Collision, Rm2kTriggerLayerRule.MustNotBeSame);
    }

    /// <summary>
    /// Verified Game_Player::CheckActionEvent: the decision key first evaluates
    /// touched and collision pages in front of the player, then action pages on
    /// the player's own tile, then the action page in front, which continues
    /// over at most three counter tiles. The result is the union of all cases.
    /// </summary>
    public bool CheckActionEvent()
    {
        var (frontX, frontY) = _state.FrontTile(_state.MapX, _state.MapY, _state.FacingDirection);
        var result = TriggerAt(frontX, frontY, Rm2kEventTrigger.Touched, Rm2kTriggerLayerRule.MustBeSame)
            || TriggerAt(frontX, frontY, Rm2kEventTrigger.Collision, Rm2kTriggerLayerRule.MustBeSame);
        result |= TriggerAt(_state.MapX, _state.MapY, Rm2kEventTrigger.Action, Rm2kTriggerLayerRule.MustNotBeSame);

        var gotAction = TriggerAt(frontX, frontY, Rm2kEventTrigger.Action, Rm2kTriggerLayerRule.MustBeSame);
        for (var step = 0; !gotAction && step < MaxCounterTiles; step++)
        {
            if (!_state.IsCounterAt(frontX, frontY))
            {
                break;
            }
            (frontX, frontY) = _state.FrontTile(frontX, frontY, _state.FacingDirection);
            gotAction |= TriggerAt(frontX, frontY, Rm2kEventTrigger.Action, Rm2kTriggerLayerRule.MustBeSame);
        }
        return result || gotAction;
    }

    /// <summary>
    /// Starts the first matching page at the given tile. The Player keeps the
    /// layer rule explicit: events in front of the player must share its layer,
    /// events on the player's own tile must not.
    /// </summary>
    private bool TriggerAt(int pX, int pY, Rm2kEventTrigger pTrigger, Rm2kTriggerLayerRule pRule)
    {
        var triggered = false;
        foreach (var eventData in _events)
        {
            if (eventData.X != pX || eventData.Y != pY)
            {
                continue;
            }
            var page = Rm2kEventPageSelector.Select(eventData, _state, pTrigger);
            if (page == null)
            {
                continue;
            }
            var isSameLayer = page.Layer == LayerSame;
            if (pRule == Rm2kTriggerLayerRule.MustBeSame ? !isSameLayer : isSameLayer)
            {
                continue;
            }
            triggered |= Trigger(eventData.Id, pTrigger);
        }
        return triggered;
    }

    private bool Trigger(int pEventId, Rm2kEventTrigger pTrigger)
    {
        if (_active.ContainsKey(pEventId)) return false;
        var eventData = _events.FirstOrDefault(pEvent => pEvent.Id == pEventId);
        var page = eventData == null ? null : Rm2kEventPageSelector.Select(eventData, _state, pTrigger);
        if (page == null) return false;
        _active[pEventId] = new EventInterpreter(_state, pEventId, page.Commands, _presentation, ResolveCommands, ApplyEventLocation, DeactivateEvent, null, MoveRouteStarter);
        return true;
    }

    private void StartAutomaticPages(Rm2kEventTrigger pTrigger, HashSet<int> pStarted, bool restartWhenFinished)
    {
        foreach (var eventData in _events)
        {
            if (_active.ContainsKey(eventData.Id)) continue;
            var page = Rm2kEventPageSelector.Select(eventData, _state, pTrigger);
            if (page == null) continue;
            if (!restartWhenFinished && pStarted.Contains(eventData.Id)) continue;
            _active[eventData.Id] = new EventInterpreter(_state, eventData.Id, page.Commands, _presentation,
                ResolveCommands, ApplyEventLocation, DeactivateEvent, null, MoveRouteStarter)
            {
                IsParallel = pTrigger == Rm2kEventTrigger.Parallel
            };
            pStarted.Add(eventData.Id);
        }
    }

    /// <summary>
    /// And it tells every running page that the battle is over.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this is the second half of the encounter's
    /// rule.</strong> --
    /// <strong>The page holds on an encounter and the arms behind it
    /// run when the battle ends</strong>, -- <strong>and the scheduler
    /// is what knows about the pages.</strong>
    /// </para>
    /// <para>
    /// <strong>And it says nothing about the outcome</strong>, --
    /// <strong>because the outcome is in the state and the state is
    /// the interpreter's to read.</strong>
    /// </para>
    /// </remarks>
    /// <summary>
    /// And it puts one page under way, and it is what a test and a
    /// host both need.
    /// </summary>
    /// <param name="pInterpreter">The page.</param>
    /// <remarks>
    /// <para>
    /// <strong>And this exists because the battle needs a page to be
    /// told.</strong> -- <strong>The scheduler owns the interpreters
    /// and only the map path created them</strong>, --
    /// <strong>and a host that starts an encounter needs to hand one
    /// in.</strong>
    /// </para>
    /// <para>
    /// <strong>And it is a narrow door on purpose</strong>, --
    /// <strong>because a reader that let anyone register any
    /// interpreter could register one for a different state and the
    /// battle would end in a page nobody sees.</strong>
    /// </para>
    /// </remarks>
    public void SeiteStarten(EventInterpreter pInterpreter)
    {
        if (pInterpreter == null)
        {
            return;
        }

        _active[pInterpreter.EventId] = pInterpreter;
    }

    public void KampfBeendet()
    {
        foreach (var entry in _active.ToArray())
        {
            entry.Value.KampfBeendet();
        }
    }

    /// <summary>
    /// And it tells every running page that its line was read.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this is the third time the same shape appears</strong>,
    /// -- <strong>and it is the shape of the reference's rule and not a
    /// coincidence.</strong>
    /// </para>
    /// </remarks>
    public void DialogGelesen()
    {
        foreach (var entry in _active.ToArray())
        {
            entry.Value.DialogGelesen();
        }
    }

    /// <summary>Key names pressed since the last frame; read by non-waiting Key Input Processing commands.</summary>
    public IReadOnlyList<string> RecentKeys { get; set; } = Array.Empty<string>();

    private int? _transferOwner;

    private void ExecuteActive()
    {
        foreach (var entry in _active.ToArray())
        {
            entry.Value.RecentKeys = RecentKeys;
            if (!entry.Value.ExecuteFrame())
            {
                _active.Remove(entry.Key);
            }
            else if (_state.IsTransferPending && _transferOwner == null)
            {
                // The event that teleports goes on running after the map change, as in RPG_RT.
                _transferOwner = entry.Key;
            }
        }
    }
}
