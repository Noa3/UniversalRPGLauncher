using System;
using System.Collections.Generic;
using System.Linq;
using UniversalRPG.Rm2k.Parser;

namespace UniversalRPG.Rm2k.Simulation;

/// <summary>
/// The RPG Maker 2003 gauge (ATB) battle: every battler has a time bar that
/// fills with its agility; whoever is full acts. This is a simple, playable
/// form. <strong>Approximations</strong> (listed in docs/APPROXIMATIONS.md):
/// the fill speed, the wait behaviour (bars stop while a menu is open), the
/// meaning of a "turn" (one action by each living hero), and that actions
/// are resolved instantly and then pause a fixed time.
/// </summary>
public sealed partial class Rm2kBattleController
{
    /// <summary>Value at which a time bar is full.</summary>
    public const int GaugeFull = 3000;

    private readonly Dictionary<(bool Hero, int Slot), int> _gauge = new();
    private int _heroActionsThisTurn;

    /// <summary>Whether this battle uses the gauge system.</summary>
    public bool Gauge { get; }

    /// <summary>A battler's bar, 0..<see cref="GaugeFull"/>.</summary>
    public int GaugeOf(bool pHero, int pSlot)
        => _gauge.TryGetValue((pHero, pSlot), out var v) ? v : 0;

    private void UpdateGauge()
    {
        switch (CurrentStage)
        {
            case Stage.Acting:
                if (_delay > 0)
                {
                    _delay--;
                    return;
                }

                if (_planPos >= _plan.Count)
                {
                    FinishGaugeAction();
                    return;
                }

                Execute(_plan[_planPos++]);
                _delay = ActionDelayFrames;
                CheckEnd();
                return;
            case Stage.Filling:
                FillBars();
                return;
            default:
                return; // a hero is choosing: the bars wait
        }
    }

    private void FillBars()
    {
        var ready = new List<(bool Hero, int Slot)>();
        foreach (var slot in LivingHeroSlots())
        {
            var id = _state.PartyMemberIds[slot];
            var v = Math.Min(GaugeFull, GaugeOf(true, slot) + 10 + Stat(id, Rm2kActorValues.ParameterAgility));
            _gauge[(true, slot)] = v;
            if (v >= GaugeFull)
            {
                ready.Add((true, slot));
            }
        }

        foreach (var i in LivingEnemies())
        {
            var v = Math.Min(GaugeFull, GaugeOf(false, i) + 10 + EnemyStat(i, "agility"));
            _gauge[(false, i)] = v;
            if (v >= GaugeFull)
            {
                ready.Add((false, i));
            }
        }

        if (ready.Count == 0)
        {
            return;
        }

        var first = ready.OrderByDescending(r => r.Hero).First();
        if (first.Hero)
        {
            HeroSlot = first.Slot;
            _defending.Remove(CurrentHeroId);
            RebuildMenu();
            return;
        }

        var enemy = _state.TroopMembers[first.Slot];
        var heroes = LivingHeroSlots();
        _plan.Clear();
        _plan.Add(new PlannedAction(
            false, first.Slot, Command.Attack, 0, 0,
            heroes[_random.Next(heroes.Count)], true, 0, ChooseEnemyAction(first.Slot)));
        _planPos = 0;
        _delay = 0;
        _gauge[first] = 0;
        CurrentStage = Stage.Acting;
    }

    private void StartGaugeAction()
    {
        var slot = HeroSlot;
        _gauge[(true, slot)] = 0;
        _planPos = 0;
        _delay = 0;
        _heroActionsThisTurn++;
        CurrentStage = Stage.Acting;
    }

    private void FinishGaugeAction()
    {
        _plan.RemoveAll(_ => true);
        _planPos = 0;
        if (_heroActionsThisTurn >= Math.Max(1, LivingHeroSlots().Count))
        {
            _heroActionsThisTurn = 0;
            _lastCommand.Clear();
            ApplyStateTurnEffects();
            TickStates();
            _state.BattleTurn++;
        }

        if (CurrentStage != Stage.Ended)
        {
            CurrentStage = Stage.Filling;
        }
    }
}
