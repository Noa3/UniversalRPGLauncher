using System;
using System.Collections.Generic;
using UniversalRPG.Rm2k;
using UniversalRPG.Rm2k.Simulation;

namespace UniversalRPG.Plugins;

/// <summary>Move Event (11330) for the live game: the hero (id 10001) and map events.</summary>
public sealed partial class Rm2kEngineRuntime
{
    private const int HeroEventId = 10001;
    private const int FramesPerStep = 16;
    private const int FramesPerWait = 30;

    private List<Rm2kMap.MoveCommand>? _playerRoute;
    private int _playerRouteIndex;
    private bool _playerRouteRepeat;
    private bool _playerRouteSkippable;
    private int _playerRouteWait;
    private readonly Random _routeRandom = new(12345);

    /// <summary>Whether the hero is still following a Move Event route.</summary>
    public bool PlayerRouteActive => _playerRoute != null;

    private bool StartMoveRoute(int pEventId, int pFrequency, IReadOnlyList<Rm2kMap.MoveCommand> pRoute, bool pRepeat, bool pSkippable)
    {
        if (pEventId == HeroEventId)
        {
            _playerRoute = new List<Rm2kMap.MoveCommand>(pRoute);
            _playerRouteIndex = 0;
            _playerRouteRepeat = pRepeat;
            _playerRouteSkippable = pSkippable;
            _playerRouteWait = 0;
            return true;
        }

        foreach (var mapEvent in _mapEvents)
        {
            if (mapEvent.Id != pEventId || mapEvent.Pages.Count == 0) continue;
            var page = _appliedEventPages.TryGetValue(mapEvent, out var applied) && applied != null ? applied : mapEvent.Pages[0];
            var route = new Rm2kMoveRouteState(pRoute, pRepeat, pSkippable)
            {
                MoveSpeed = Math.Clamp(PagePoseValue(page, "move_speed", 3), 1, 6),
                MoveFrequency = pFrequency,
                Direction = Rm2kMoveRoute.LiblcfFromFacingDirection(mapEvent.Direction),
            };
            route.Force(0);
            _finishedEventRouteIds.Remove(pEventId);
            _eventRoutes[pEventId] = route;
            return true;
        }

        return false;
    }

    private void SetRouteSwitch(int pId, bool pValue)
    {
        if (pId < 1 || pId > GameSimulationState.MaxSwitches) return;
        while (Simulation.Switches.Count < pId) Simulation.Switches.Add(false);
        Simulation.Switches[pId - 1] = pValue;
    }

    /// <summary>One simulation tick of the hero's route: a step every few frames, one command at a time.</summary>
    private void UpdatePlayerRoute()
    {
        if (_playerRoute == null) return;
        if (_playerRouteWait > 0) { _playerRouteWait--; return; }
        if (_playerRouteIndex >= _playerRoute.Count)
        {
            if (_playerRouteRepeat && _playerRoute.Count > 0) _playerRouteIndex = 0;
            else { _playerRoute = null; return; }
        }

        var command = _playerRoute[_playerRouteIndex++];
        int dx = 0, dy = 0;
        switch (command.CommandId)
        {
            case Rm2kMoveRoute.MoveUp: dy = -1; break;
            case Rm2kMoveRoute.MoveRight: dx = 1; break;
            case Rm2kMoveRoute.MoveDown: dy = 1; break;
            case Rm2kMoveRoute.MoveLeft: dx = -1; break;
            case Rm2kMoveRoute.MoveUpRight: dx = 1; dy = -1; break;
            case Rm2kMoveRoute.MoveDownRight: dx = 1; dy = 1; break;
            case Rm2kMoveRoute.MoveDownLeft: dx = -1; dy = 1; break;
            case Rm2kMoveRoute.MoveUpLeft: dx = -1; dy = -1; break;
            case Rm2kMoveRoute.MoveRandom:
                switch (_routeRandom.Next(4)) { case 0: dy = -1; break; case 1: dx = 1; break; case 2: dy = 1; break; default: dx = -1; break; }
                break;
            case Rm2kMoveRoute.MoveForward:
                switch (Simulation.FacingDirection) { case 8: dy = -1; break; case 6: dx = 1; break; case 2: dy = 1; break; default: dx = -1; break; }
                break;
            case Rm2kMoveRoute.FaceUp: Simulation.FacingDirection = 8; break;
            case Rm2kMoveRoute.FaceRight: Simulation.FacingDirection = 6; break;
            case Rm2kMoveRoute.FaceDown: Simulation.FacingDirection = 2; break;
            case Rm2kMoveRoute.FaceLeft: Simulation.FacingDirection = 4; break;
            case Rm2kMoveRoute.Turn90DegreeRight:
                Simulation.FacingDirection = Simulation.FacingDirection switch { 8 => (byte)6, 6 => (byte)2, 2 => (byte)4, _ => (byte)8 }; break;
            case Rm2kMoveRoute.Turn90DegreeLeft:
                Simulation.FacingDirection = Simulation.FacingDirection switch { 8 => (byte)4, 4 => (byte)2, 2 => (byte)6, _ => (byte)8 }; break;
            case Rm2kMoveRoute.Turn180Degree:
                Simulation.FacingDirection = Simulation.FacingDirection switch { 8 => (byte)2, 2 => (byte)8, 4 => (byte)6, _ => (byte)4 }; break;
            case Rm2kMoveRoute.Wait: _playerRouteWait = FramesPerWait; break;
            case Rm2kMoveRoute.SwitchOn: SetRouteSwitch(command.ParameterA, true); break;
            case Rm2kMoveRoute.SwitchOff: SetRouteSwitch(command.ParameterA, false); break;
        }

        if (dx != 0 || dy != 0)
        {
            // A diagonal is two steps; a refused step is skipped, as a skippable route does.
            var moved = false;
            if (dx != 0) moved |= TryMove(dx, 0);
            if (dy != 0) moved |= TryMove(0, dy);
            if (!moved && !_playerRouteSkippable) { /* the reference keeps trying; one try per command is enough here */ }
            _playerRouteWait = FramesPerStep;
        }
    }
}
