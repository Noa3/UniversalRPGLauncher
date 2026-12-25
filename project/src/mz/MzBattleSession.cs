using System;
using System.Collections.Generic;
using System.Linq;
using Jint;
using UniversalRPG.Web;

namespace UniversalRPG.Mz;

/// <summary>
/// A small, playable turn based battle for MV and MZ projects: the party picks
/// Attack, Guard or Escape each round, the enemies strike back, and the fight
/// ends in a win, an escape or a defeat. Damage comes from the project's own
/// skill formula, evaluated in a throwaway sandbox.
/// </summary>
/// <remarks>
/// <para>
/// <strong>What it does not do yet</strong>, and says so: items, skills other
/// than Attack, states, elements, critical hits, hit/evade rolls, enemy skill
/// conditions, experience and level ups, drops, and the troop's battle event
/// pages. A project that relies on them still plays, but those parts of its
/// battles are missing.
/// </para>
/// <para>
/// The session holds no Godot types and reads no files; the runtime builds its
/// units from the project's data and paints it.
/// </para>
/// </remarks>
public sealed class MzBattleSession : IMzBattle
{
    /// <summary>Where in a round the session is.</summary>
    public enum PhaseKind
    {
        /// <summary>The acting party member picks a command.</summary>
        Command,

        /// <summary>The acting party member picks an enemy.</summary>
        Target,

        /// <summary>The round's result is shown and waits for a key.</summary>
        Log,

        /// <summary>The battle is over and the result was acknowledged.</summary>
        Done,
    }

    /// <summary>One fighter.</summary>
    public sealed class Unit
    {
        /// <summary>The database id (actor or enemy).</summary>
        public int Id { get; init; }

        /// <summary>The name shown to the player.</summary>
        public string Name { get; init; } = "";

        /// <summary>Whether this is a party member.</summary>
        public bool IsActor { get; init; }

        /// <summary>mhp, mmp, atk, def, mat, mdf, agi, luk.</summary>
        public int[] Params { get; init; } = new int[8];

        /// <summary>The level (enemies use 1).</summary>
        public int Level { get; init; } = 1;

        /// <summary>Current hit points.</summary>
        public int Hp { get; set; }

        /// <summary>Current magic points.</summary>
        public int Mp { get; set; }

        /// <summary>The skill an Attack uses.</summary>
        public int AttackSkillId { get; init; } = 1;

        /// <summary>Gold an enemy drops.</summary>
        public int Gold { get; init; }

        /// <summary>Battler picture name (enemies).</summary>
        public string Image { get; init; } = "";

        /// <summary>Screen position of an enemy (bottom centre).</summary>
        public int X { get; init; }

        /// <summary>Screen position of an enemy (bottom centre).</summary>
        public int Y { get; init; }

        /// <summary>Whether it still stands.</summary>
        public bool Alive => Hp > 0;

        /// <summary>Whether it guards this round.</summary>
        public bool Guarding { get; set; }

        /// <summary>Maximum hit points.</summary>
        public int Mhp => Params[0];

        /// <summary>Maximum magic points.</summary>
        public int Mmp => Params[1];
    }

    private readonly Random _random;
    private readonly Func<int, (string Formula, int Variance)> _skill;
    private readonly List<(Unit Actor, int Action, Unit? Target)> _chosen = new();
    private readonly List<string> _log = new();
    private int _actingIndex;
    private double _escapeRatio;

    /// <summary>Builds a battle.</summary>
    /// <param name="pActors">The party members (their Hp is kept between battles by the caller).</param>
    /// <param name="pEnemies">The troop.</param>
    /// <param name="pCanEscape">Whether Escape is offered.</param>
    /// <param name="pSkill">Looks up a skill's damage formula and variance.</param>
    /// <param name="pRandom">The random source.</param>
    public MzBattleSession(
        IReadOnlyList<Unit> pActors,
        IReadOnlyList<Unit> pEnemies,
        bool pCanEscape,
        Func<int, (string Formula, int Variance)> pSkill,
        Random pRandom)
    {
        Actors = pActors;
        Enemies = pEnemies;
        CanEscape = pCanEscape;
        _skill = pSkill;
        _random = pRandom;
        _escapeRatio = 0.5 * Math.Max(1, pActors.Sum(a => a.Params[6]) / Math.Max(1, pActors.Count))
            / Math.Max(1, pEnemies.Count == 0 ? 1 : pEnemies.Sum(e => e.Params[6]) / pEnemies.Count);
        _log.Add(pEnemies.Count > 0 ? $"{pEnemies[0].Name} emerged!" : "A battle begins!");
        Phase = PhaseKind.Log;
        _afterLog = PhaseKind.Command;
        NextActor(true);
    }

    private PhaseKind _afterLog;

    /// <summary>The party.</summary>
    public IReadOnlyList<Unit> Actors { get; }

    /// <summary>The troop.</summary>
    public IReadOnlyList<Unit> Enemies { get; }

    /// <summary>Whether Escape is offered.</summary>
    public bool CanEscape { get; }

    /// <summary>The current phase.</summary>
    public PhaseKind Phase { get; private set; }

    /// <summary>How it ended, once it did.</summary>
    public MzBattleResult? Result { get; private set; }

    /// <summary>Gold won.</summary>
    public int GoldWon { get; private set; }

    /// <summary>The cursor inside <see cref="Commands"/>.</summary>
    public int Index { get; private set; }

    /// <summary>The party member who is choosing, or null.</summary>
    public Unit? Acting => _actingIndex >= 0 && _actingIndex < Actors.Count
        ? Actors[_actingIndex] : null;

    /// <summary>The selectable lines of the current phase.</summary>
    public IReadOnlyList<string> Commands => Phase switch
    {
        PhaseKind.Command => CanEscape
            ? new[] { "Attack", "Guard", "Escape" }
            : new[] { "Attack", "Guard" },
        PhaseKind.Target => Enemies.Where(e => e.Alive).Select(e => e.Name).ToList(),
        _ => Array.Empty<string>(),
    };

    /// <summary>Status lines, and the round's log while it is shown.</summary>
    public string Text
    {
        get
        {
            var lines = new List<string>();
            if (Phase == PhaseKind.Log)
            {
                lines.AddRange(_log);
            }
            else
            {
                lines.AddRange(Enemies.Select(e =>
                    $"{e.Name}  HP {Math.Max(0, e.Hp)}/{e.Mhp}" + (e.Alive ? "" : "  (down)")));
                lines.AddRange(Actors.Select(a =>
                    $"{a.Name}  HP {Math.Max(0, a.Hp)}/{a.Mhp}  MP {a.Mp}/{a.Mmp}"));
            }

            return string.Join("\n", lines);
        }
    }

    /// <inheritdoc />
    public string Problem => "";

    /// <inheritdoc />
    public IReadOnlyList<MzBattleEffect> Effects => Array.Empty<MzBattleEffect>();

    /// <inheritdoc />
    IReadOnlyList<MzBattleSprite> IMzBattle.Sprites =>
        Enemies.Where(e => e.Alive).Select(e => new MzBattleSprite(e.Image, e.X, e.Y)).ToList();

    /// <inheritdoc />
    public void Commit(MzBranchFacts pFacts)
    {
        foreach (var unit in Actors)
        {
            var actor = pFacts.Actors.Actor(unit.Id);
            if (actor != null)
            {
                actor.Hp = Result == MzBattleResult.Lose && !unit.Alive ? 1 : unit.Hp;
                actor.Mp = unit.Mp;
            }
        }

        pFacts.Gold += GoldWon;
    }

    /// <summary>Moves the cursor.</summary>
    public bool MoveCursor(int pStep)
    {
        var n = Commands.Count;
        if (n == 0)
        {
            return false;
        }

        Index = ((Index + pStep) % n + n) % n;
        return true;
    }

    /// <summary>Chooses the line under the cursor, or acknowledges the log.</summary>
    public bool Confirm()
    {
        switch (Phase)
        {
            case PhaseKind.Command:
            {
                var acting = Acting!;
                var name = Commands[Index];
                if (name == "Attack")
                {
                    Phase = PhaseKind.Target;
                    Index = 0;
                    return true;
                }

                _chosen.Add((acting, name == "Guard" ? 1 : 2, null));
                AdvanceChoice();
                return true;
            }

            case PhaseKind.Target:
            {
                var alive = Enemies.Where(e => e.Alive).ToList();
                if (alive.Count == 0)
                {
                    return false;
                }

                _chosen.Add((Acting!, 0, alive[Math.Min(Index, alive.Count - 1)]));
                AdvanceChoice();
                return true;
            }

            case PhaseKind.Log:
                Phase = Result != null ? PhaseKind.Done : _afterLog;
                Index = 0;
                return true;

            default:
                return false;
        }
    }

    /// <summary>Backs out of the target choice.</summary>
    public bool Cancel()
    {
        if (Phase != PhaseKind.Target)
        {
            return false;
        }

        Phase = PhaseKind.Command;
        Index = 0;
        return true;
    }

    private void AdvanceChoice()
    {
        Index = 0;
        if (NextActor(false))
        {
            Phase = PhaseKind.Command;
            return;
        }

        ResolveRound();
    }

    private bool NextActor(bool pFirst)
    {
        if (pFirst)
        {
            _actingIndex = -1;
            _chosen.Clear();
            foreach (var a in Actors)
            {
                a.Guarding = false;
            }
        }

        while (++_actingIndex < Actors.Count)
        {
            if (Actors[_actingIndex].Alive)
            {
                return true;
            }
        }

        return false;
    }

    private void ResolveRound()
    {
        _log.Clear();
        var escaping = _chosen.Any(c => c.Action == 2);
        if (escaping)
        {
            if (_random.NextDouble() < _escapeRatio)
            {
                _log.Add($"{Actors[0].Name} has started to escape!");
                Finish(MzBattleResult.Escape);
                return;
            }

            _log.Add("However, it was unable to escape!");
            _escapeRatio += 0.1;
        }

        var order = new List<(Unit Who, int Action, Unit? Target)>();
        foreach (var c in _chosen)
        {
            if (c.Action == 2) continue;
            order.Add((c.Actor, c.Action, c.Target));
        }

        foreach (var e in Enemies.Where(e => e.Alive))
        {
            order.Add((e, 0, null));
        }

        foreach (var entry in order
            .OrderByDescending(o => o.Who.Params[6] + _random.Next(0, 5)))
        {
            var who = entry.Who;
            if (!who.Alive) continue;
            if (who.IsActor && entry.Action == 1)
            {
                who.Guarding = true;
                _log.Add($"{who.Name} guards.");
                continue;
            }

            Unit? target = entry.Target;
            if (who.IsActor)
            {
                if (target == null || !target.Alive)
                {
                    target = Enemies.FirstOrDefault(e => e.Alive);
                }
            }
            else
            {
                var living = Actors.Where(a => a.Alive).ToList();
                target = living.Count == 0 ? null : living[_random.Next(living.Count)];
            }

            if (target == null) continue;
            Strike(who, target);
            if (Enemies.All(e => !e.Alive) || Actors.All(a => !a.Alive))
            {
                break;
            }
        }

        if (Enemies.All(e => !e.Alive))
        {
            GoldWon = Enemies.Sum(e => e.Gold);
            _log.Add($"{Actors[0].Name}'s party was victorious!");
            if (GoldWon > 0) _log.Add($"{GoldWon}G found!");
            Finish(MzBattleResult.Win);
            return;
        }

        if (Actors.All(a => !a.Alive))
        {
            _log.Add($"{Actors[0].Name}'s party was defeated.");
            Finish(MzBattleResult.Lose);
            return;
        }

        Phase = PhaseKind.Log;
        _afterLog = PhaseKind.Command;
        _chosen.Clear();
        foreach (var a in Actors) a.Guarding = false;
        _actingIndex = -1;
        NextActor(false);
        Index = 0;
    }

    private void Finish(MzBattleResult pResult)
    {
        Result = pResult;
        Phase = PhaseKind.Log;
        Index = 0;
    }

    private void Strike(Unit pAttacker, Unit pTarget)
    {
        var (formula, variance) = _skill(pAttacker.AttackSkillId);
        var damage = EvaluateDamage(formula, pAttacker, pTarget);
        if (damage > 0 && variance > 0)
        {
            var amp = (int)Math.Floor(Math.Max(Math.Abs(damage) * variance / 100.0, 0));
            damage += _random.Next(amp + 1) + _random.Next(amp + 1) - amp;
        }

        if (pTarget.Guarding && damage > 0)
        {
            damage /= 2;
        }

        damage = Math.Max(0, damage);
        pTarget.Hp = Math.Max(0, pTarget.Hp - damage);
        _log.Add($"{pAttacker.Name} attacks!");
        _log.Add(damage == 0
            ? $"{pTarget.Name} took no damage!"
            : pTarget.IsActor
                ? $"{pTarget.Name} took {damage} damage!"
                : $"{pAttacker.Name} did {damage} damage!");
        if (!pTarget.Alive)
        {
            _log.Add($"{pTarget.Name} is slain!");
        }
    }

    /// <summary>
    /// Evaluates a damage formula such as <c>a.atk * 4 - b.def * 2</c> in a fresh
    /// sandbox that has numbers for a and b and nothing else. A formula that
    /// fails or runs away does zero damage.
    /// </summary>
    public static int EvaluateDamage(string pFormula, Unit pA, Unit pB)
    {
        if (string.IsNullOrWhiteSpace(pFormula) || pFormula.Length > 500)
        {
            return 0;
        }

        try
        {
            var engine = new Engine(o => o
                .TimeoutInterval(TimeSpan.FromMilliseconds(200))
                .LimitMemory(4 * 1024 * 1024)
                .MaxStatements(20_000)
                .LimitRecursion(50));
            engine.Execute("var a = " + Describe(pA) + "; var b = " + Describe(pB)
                + "; var v = new Array(100).fill(0);");
            var value = engine.Evaluate("Math.max((" + pFormula + "), 0)").AsNumber();
            return double.IsNaN(value) || double.IsInfinity(value)
                ? 0
                : (int)Math.Min(Math.Floor(value), 9_999_999);
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static string Describe(Unit pUnit) =>
        "({hp:" + pUnit.Hp + ",mp:" + pUnit.Mp + ",mhp:" + pUnit.Params[0]
        + ",mmp:" + pUnit.Params[1] + ",atk:" + pUnit.Params[2]
        + ",def:" + pUnit.Params[3] + ",mat:" + pUnit.Params[4]
        + ",mdf:" + pUnit.Params[5] + ",agi:" + pUnit.Params[6]
        + ",luk:" + pUnit.Params[7] + ",level:" + pUnit.Level + ",tp:0})";
}
