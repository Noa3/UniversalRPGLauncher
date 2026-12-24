using System;
using System.Collections.Generic;
using System.Linq;
using UniversalRPG.Rm2k.Input;
using UniversalRPG.Rm2k.Parser;

namespace UniversalRPG.Rm2k.Simulation;

/// <summary>
/// The playable part of an RM2000/2003 battle: command menus, target choice,
/// one round of actions, and the victory, escape and defeat endings.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Scope.</strong> The controller owns turn flow only. The battle
/// event pages (troop pages) are run by <c>Rm2kBattleRunner</c>, and the
/// runtime pauses this controller while such a page is running. The controller
/// never touches the save format: a battle is not saved mid-way, and its own
/// state is dropped when the battle ends.
/// </para>
/// <para>
/// <strong>What is implemented.</strong> Attack, Skill (single and all
/// enemy targets, single ally, self, party; HP damage or HP recovery), Item
/// (HP medicine), Defend (halves damage taken that round) and Escape. Enemies
/// attack with their basic attack. Rewards are experience, gold and one
/// optional drop.
/// </para>
/// <para>
/// <strong>What is not.</strong> Enemy action lists, status conditions,
/// elements, hit and critical chances, equipment bonuses in battle, level-ups
/// from experience, 2003 battle commands and the 2003 side-view battle. The
/// view should name these gaps instead of faking them, and
/// <c>docs/COMPATIBILITY.md</c> lists them.
/// </para>
/// <para>
/// <strong>Formulas.</strong> A basic attack is <c>attack/2 - defense/4</c>
/// with a 20 percent spread, the skill formula is
/// <c>power + attack*physical/20 + spirit*magical/40</c> minus the target's
/// defense and spirit shares, using the shared
/// <see cref="Rm2kSimulatedAttack"/> divisors. They are written from the
/// public RPG Maker 2000 mechanics, not copied from any other player.
/// </para>
/// </remarks>
public sealed partial class Rm2kBattleController
{
    /// <summary>Where the controller is in a round.</summary>
    public enum Stage
    {
        /// <summary>A hero chooses a command.</summary>
        Command,
        /// <summary>A hero chooses a skill.</summary>
        SkillList,
        /// <summary>A hero chooses an item.</summary>
        ItemList,
        /// <summary>A target is chosen.</summary>
        Target,
        /// <summary>The round's actions play out, one every few frames.</summary>
        Acting,
        /// <summary>Gauge mode: the time bars fill and nobody has a turn yet.</summary>
        Filling,
        /// <summary>The battle is over; see <see cref="Outcome"/>.</summary>
        Ended,
    }

    /// <summary>How a battle ended.</summary>
    public enum Result { None, Victory, Escape, Defeat }

    /// <summary>A command in the hero's menu.</summary>
    public enum Command { Attack, Skill, Item, Defend, Escape }

    /// <summary>Frames between two actions, so the log can be read.</summary>
    public const int ActionDelayFrames = 24;

    /// <summary>Highest stack of one item.</summary>
    public const int MaxItemStack = 99;

    private const int ItemTypeMedicine = 6;

    private readonly GameSimulationState _state;
    private readonly Rm2kDamageRandom _random;
    private readonly List<PlannedAction> _plan = new();
    private readonly HashSet<int> _defending = new();
    private readonly Dictionary<int, Command> _lastCommand = new();
    private readonly List<string> _log = new();
    private int _delay;
    private int _planPos;
    private Command _pendingCommand;
    private int _pendingSkillId;
    private int _pendingItemId;
    private List<int> _targets = new();
    private bool _targetsAreHeroes;

    private sealed record PlannedAction(
        bool IsHero, int Slot, Command Kind, int SkillId, int ItemId,
        int TargetIndex, bool TargetIsHero, int Speed, Rm2kEnemyAction? EnemyAction = null);

    /// <summary>Starts a controller on a state whose battle is active.</summary>
    public Rm2kBattleController(GameSimulationState pState, int pSeed = 1, bool? pGauge = null)
    {
        _state = pState ?? throw new ArgumentNullException(nameof(pState));
        _random = new Rm2kDamageRandom();
        _random.Seed(pSeed);
        Gauge = pGauge ?? Rm2kBattleCommands.IsGauge(_state.DatabaseData);
        HeroSlot = NextLivingHero(0);
        if (HeroSlot < 0)
        {
            CurrentStage = Stage.Command;
            Finish(Result.Defeat);
        }
        else if (Gauge)
        {
            CurrentStage = Stage.Filling;
        }
        else
        {
            RebuildMenu();
        }
    }

    /// <summary>The stage.</summary>
    public Stage CurrentStage { get; private set; }

    /// <summary>The ending, or <see cref="Result.None"/> while it runs.</summary>
    public Result Outcome { get; private set; } = Result.None;

    /// <summary>The index in the party of the hero who chooses.</summary>
    public int HeroSlot { get; private set; }

    /// <summary>The commands of the hero who chooses.</summary>
    public List<Command> Menu { get; private set; } = new();

    /// <summary>The cursor inside the current menu, list or target list.</summary>
    public int Cursor { get; private set; }

    /// <summary>The skills or items offered while a list is open.</summary>
    public List<int> ListIds { get; private set; } = new();

    /// <summary>The candidates of the target stage.</summary>
    public IReadOnlyList<int> Targets => _targets;

    /// <summary>Whether the target stage chooses among heroes.</summary>
    public bool TargetsAreHeroes => _targetsAreHeroes;

    /// <summary>Lines describing what just happened, newest last.</summary>
    public IReadOnlyList<string> Log => _log;

    /// <summary>Experience earned, after a victory.</summary>
    public int RewardExp { get; private set; }

    /// <summary>Gold earned, after a victory.</summary>
    public int RewardGold { get; private set; }

    /// <summary>Item dropped, after a victory, or 0.</summary>
    public int RewardItemId { get; private set; }

    /// <summary>The id of the hero who chooses, or -1.</summary>
    public int CurrentHeroId =>
        HeroSlot >= 0 && HeroSlot < _state.PartyMemberIds.Count
            ? _state.PartyMemberIds[HeroSlot] : -1;

    /// <summary>One frame: plays the round's actions when it is time.</summary>
    public void Update()
    {
        TickEffects();
        if (Gauge)
        {
            UpdateGauge();
            return;
        }

        if (CurrentStage != Stage.Acting)
        {
            return;
        }

        if (_delay > 0)
        {
            _delay--;
            return;
        }

        if (_planPos >= _plan.Count)
        {
            EndRound();
            return;
        }

        var action = _plan[_planPos++];
        Execute(action);
        _delay = ActionDelayFrames;
        CheckEnd();
    }

    private void CheckEnd()
    {
        if (CurrentStage != Stage.Ended && !AnyEnemyAlive())
        {
            Victory();
        }
        else if (CurrentStage != Stage.Ended && !AnyHeroAlive())
        {
            Finish(Result.Defeat);
        }
    }

    /// <summary>Applies one input action; returns whether it was used.</summary>
    public bool Submit(Rm2kInputAction pAction)
    {
        switch (CurrentStage)
        {
            case Stage.Command:
                return SubmitCommand(pAction);
            case Stage.SkillList:
            case Stage.ItemList:
                return SubmitList(pAction);
            case Stage.Target:
                return SubmitTarget(pAction);
            case Stage.Filling:
            case Stage.Acting:
                // Swallow input while the round plays, so a held key does not
                // fall through to the map.
                return true;
            default:
                return false;
        }
    }

    // ---- menus -----------------------------------------------------------

    private bool SubmitCommand(Rm2kInputAction pAction)
    {
        switch (pAction)
        {
            case Rm2kInputAction.MoveUp:
                Cursor = (Cursor + Menu.Count - 1) % Menu.Count;
                return true;
            case Rm2kInputAction.MoveDown:
                Cursor = (Cursor + 1) % Menu.Count;
                return true;
            case Rm2kInputAction.Cancel:
                // Cancel steps back to the previous living hero, as the
                // original does.
                var back = PreviousLivingHero(HeroSlot);
                if (!Gauge && back >= 0 && _plan.Count > 0)
                {
                    _plan.RemoveAt(_plan.Count - 1);
                    HeroSlot = back;
                    RebuildMenu();
                }
                return true;
            case Rm2kInputAction.Confirm:
                Choose(Menu[Cursor]);
                return true;
            default:
                return true;
        }
    }

    private void Choose(Command pCommand)
    {
        _pendingCommand = pCommand;
        switch (pCommand)
        {
            case Command.Attack:
                OpenTargets(false);
                break;
            case Command.Defend:
                Plan(-1, false, 0, 0);
                break;
            case Command.Escape:
                Plan(-1, false, 0, 0);
                break;
            case Command.Skill:
                ListIds = UsableSkills(CurrentHeroId);
                Cursor = 0;
                CurrentStage = Stage.SkillList;
                break;
            case Command.Item:
                ListIds = UsableItems();
                Cursor = 0;
                CurrentStage = Stage.ItemList;
                break;
        }
    }

    private bool SubmitList(Rm2kInputAction pAction)
    {
        if (ListIds.Count == 0)
        {
            if (pAction == Rm2kInputAction.Cancel)
            {
                RebuildMenu();
            }
            return true;
        }

        switch (pAction)
        {
            case Rm2kInputAction.MoveUp:
                Cursor = (Cursor + ListIds.Count - 1) % ListIds.Count;
                return true;
            case Rm2kInputAction.MoveDown:
                Cursor = (Cursor + 1) % ListIds.Count;
                return true;
            case Rm2kInputAction.Cancel:
                RebuildMenu();
                return true;
            case Rm2kInputAction.Confirm:
                var id = ListIds[Cursor];
                if (CurrentStage == Stage.SkillList)
                {
                    _pendingSkillId = id;
                    var scope = Field(FindSkill(id), "scope", 0);
                    if (scope == Rm2kFertigkeitZiel.ScopeEnemies
                        || scope == Rm2kFertigkeitZiel.ScopeParty)
                    {
                        Plan(-1, scope == Rm2kFertigkeitZiel.ScopeParty, 0, 0);
                    }
                    else if (scope == Rm2kFertigkeitZiel.ScopeSelf)
                    {
                        Plan(HeroSlot, true, 0, 0);
                    }
                    else
                    {
                        OpenTargets(scope == Rm2kFertigkeitZiel.ScopeAlly);
                    }
                }
                else
                {
                    _pendingItemId = id;
                    OpenTargets(true);
                }
                return true;
            default:
                return true;
        }
    }

    private void OpenTargets(bool pHeroes)
    {
        _targetsAreHeroes = pHeroes;
        _targets = new List<int>();
        if (pHeroes)
        {
            for (var i = 0; i < _state.PartyMemberIds.Count; i++)
            {
                _targets.Add(i);
            }
        }
        else
        {
            for (var i = 0; i < _state.TroopMembers.Count; i++)
            {
                if (_state.CanMonsterAct(i))
                {
                    _targets.Add(i);
                }
            }
        }

        Cursor = 0;
        CurrentStage = Stage.Target;
    }

    private bool SubmitTarget(Rm2kInputAction pAction)
    {
        if (_targets.Count == 0)
        {
            return true;
        }

        switch (pAction)
        {
            case Rm2kInputAction.MoveUp:
            case Rm2kInputAction.MoveLeft:
                Cursor = (Cursor + _targets.Count - 1) % _targets.Count;
                return true;
            case Rm2kInputAction.MoveDown:
            case Rm2kInputAction.MoveRight:
                Cursor = (Cursor + 1) % _targets.Count;
                return true;
            case Rm2kInputAction.Cancel:
                RebuildMenu();
                return true;
            case Rm2kInputAction.Confirm:
                Plan(_targets[Cursor], _targetsAreHeroes, 0, 0);
                return true;
            default:
                return true;
        }
    }

    private void Plan(int pTarget, bool pTargetIsHero, int pA, int pB)
    {
        var heroId = CurrentHeroId;
        var speed = Stat(heroId, Rm2kActorValues.ParameterAgility);
        _plan.Add(new PlannedAction(
            true, HeroSlot, _pendingCommand,
            _pendingCommand == Command.Skill ? _pendingSkillId : 0,
            _pendingCommand == Command.Item ? _pendingItemId : 0,
            pTarget, pTargetIsHero, speed));
        _lastCommand[heroId] = _pendingCommand;
        if (Gauge)
        {
            StartGaugeAction();
            return;
        }

        var next = NextLivingHero(HeroSlot + 1);
        if (next >= 0)
        {
            HeroSlot = next;
            RebuildMenu();
            return;
        }

        PlanEnemies();
        _plan.Sort((a, b) => b.Speed.CompareTo(a.Speed));
        _planPos = 0;
        _delay = 0;
        CurrentStage = Stage.Acting;
    }

    private void RebuildMenu()
    {
        Menu = new List<Command> { Command.Attack };
        if (UsableSkills(CurrentHeroId).Count > 0)
        {
            Menu.Add(Command.Skill);
        }

        Menu.Add(Command.Defend);
        if (UsableItems().Count > 0)
        {
            Menu.Add(Command.Item);
        }

        if (Rm2kBefehlswahl.FluchtErlaubt(_state))
        {
            Menu.Add(Command.Escape);
        }

        Cursor = 0;
        CurrentStage = Stage.Command;
    }

    private void PlanEnemies()
    {
        for (var i = 0; i < _state.TroopMembers.Count; i++)
        {
            if (!_state.CanMonsterAct(i))
            {
                continue;
            }

            var heroes = LivingHeroSlots();
            if (heroes.Count == 0)
            {
                break;
            }

            var target = heroes[_random.Next(heroes.Count)];
            var agility = Int(_state.TroopMembers[i], "agility");
            _plan.Add(new PlannedAction(
                false, i, Command.Attack, 0, 0, target, true, agility,
                ChooseEnemyAction(i)));
        }
    }

    // ---- actions ---------------------------------------------------------

    private void Execute(PlannedAction pAction)
    {
        if (pAction.IsHero)
        {
            ExecuteHero(pAction);
        }
        else
        {
            ExecuteEnemy(pAction);
        }
    }

    private void ExecuteHero(PlannedAction pAction)
    {
        _animationForHit = 0;
        var heroId = _state.PartyMemberIds[pAction.Slot];
        if (_state.GetActorCurrentHp(heroId) <= 0)
        {
            return;
        }

        var name = HeroName(heroId);
        var values = _state.GetOrCreateActorValues(heroId);
        var heroRestriction = HeroRestriction(heroId);
        if (heroRestriction == Rm2kStateRestriction.DoNothing)
        {
            Say(name + " cannot act.");
            return;
        }

        if (heroRestriction != Rm2kStateRestriction.None && pAction.Kind != Command.Escape)
        {
            // Confused or berserk: a plain attack on a forced side.
            var forced = heroRestriction == Rm2kStateRestriction.AttackAlly
                ? LivingHeroSlots().Where(x => x != pAction.Slot).ToList()
                : new List<int>();
            if (forced.Count > 0)
            {
                var victimId = _state.PartyMemberIds[forced[_random.Next(forced.Count)]];
                HurtHero(victimId, Rm2kSimulatedAttack.Compute(
                    Stat(heroId, Rm2kActorValues.ParameterAttack) / 2,
                    Stat(victimId, Rm2kActorValues.ParameterDefense), 100, 0, 0, 4, _random),
                    name + " attacks " + HeroName(victimId));
                return;
            }

            pAction = pAction with { Kind = Command.Attack, TargetIndex = -1 };
        }

        switch (pAction.Kind)
        {
            case Command.Defend:
                _defending.Add(heroId);
                Say(name + " defends.");
                break;
            case Command.Escape:
                TryEscape();
                break;
            case Command.Attack:
            {
                var target = FirstLivingEnemyFrom(pAction.TargetIndex);
                if (target < 0)
                {
                    return;
                }

                HoldPose(pAction.Slot, PoseAttackRight);
                _animationForHit = WeaponAnimation(heroId);

                var damage = Rm2kSimulatedAttack.Compute(
                    Stat(heroId, Rm2kActorValues.ParameterAttack) / 2, EnemyStat(target, "defense"), 100,
                    0, 0, 4, _random);
                HurtEnemy(target, damage, name);
                break;
            }
            case Command.Skill:
                ExecuteSkill(pAction, heroId, name, values);
                break;
            case Command.Item:
                ExecuteItem(pAction, name);
                break;
        }
    }

    private void ExecuteSkill(
        PlannedAction pAction, int pHeroId, string pName,
        Rm2kActorValues pValues)
    {
        var skill = FindSkill(pAction.SkillId);
        if (skill == null)
        {
            return;
        }

        var cost = Rm2kFertigkeitKosten.Kosten(skill, pValues.BaseMaxSp);
        var sp = _state.GetActorCurrentSp(pHeroId);
        if (cost > sp)
        {
            Say(pName + " has too little SP.");
            return;
        }

        _state.CurrentSp[pHeroId] = sp - cost;
        var skillName = skill.ContainsKey("name") ? skill["name"].AsString() : "skill";
        var scope = Field(skill, "scope", 0);
        var variance = Field(skill, "variance", 4);
        var power = Field(skill, "power", 0);
        var physical = Field(skill, "physical_rate", 0);
        var magical = Field(skill, "magical_rate", 3);
        var baseValue = power
            + Stat(pHeroId, Rm2kActorValues.ParameterAttack) * physical / 20
            + Stat(pHeroId, Rm2kActorValues.ParameterSpirit) * magical / 40;
        Say(pName + " uses " + skillName + ".");
        HoldPose(pAction.Slot, PoseSkill);
        _animationForHit = Field(skill, "animation_id", 0);
        if (Field(skill, "affect_hp", 0) == 0)
        {
            Say("Nothing happens.");
            return;
        }

        if (Rm2kFertigkeitZiel.ZieltAufGegner(scope))
        {
            var victims = scope == Rm2kFertigkeitZiel.ScopeEnemies
                ? LivingEnemies()
                : new List<int> { FirstLivingEnemyFrom(pAction.TargetIndex) };
            foreach (var victim in victims.Where(v => v >= 0))
            {
                if (!Hits(skill))
                {
                    Say(_state.TroopMembers[victim]["name"].AsString() + " dodges.");
                    continue;
                }

                var damage = Rm2kSimulatedAttack.Compute(
                    baseValue, EnemyStat(victim, "defense"), physical,
                    EnemyStat(victim, "spirit"), magical, variance, _random);
                damage = damage * ElementRateForEnemy(skill, victim) / 100;
                HurtEnemy(victim, damage, null);
                InflictOnEnemy(skill, victim);
            }

            return;
        }

        var allies = scope == Rm2kFertigkeitZiel.ScopeParty
            ? Enumerable.Range(0, _state.PartyMemberIds.Count).ToList()
            : new List<int> { pAction.TargetIndex };
        foreach (var slot in allies)
        {
            var heal = Rm2kSimulatedAttack.VarianceAdjustEffect(
                Math.Max(0, baseValue), variance, _random);
            HealHero(slot, heal);
        }
    }

    private void ExecuteItem(PlannedAction pAction, string pName)
    {
        var item = FindItem(pAction.ItemId);
        if (item == null
            || !_state.ItemCounts.TryGetValue(pAction.ItemId, out var count)
            || count <= 0)
        {
            return;
        }

        _state.ItemCounts[pAction.ItemId] = count - 1;
        HoldPose(pAction.Slot, PoseItem);
        _animationForHit = Field(item, "animation_id", 0);
        var heroId = _state.PartyMemberIds[pAction.TargetIndex];
        var maxHp = _state.GetOrCreateActorValues(heroId).BaseMaxHp;
        var heal = Field(item, "recover_hp", 0)
            + maxHp * Field(item, "recover_hp_rate", 0) / 100;
        var itemName = item.ContainsKey("name") ? item["name"].AsString() : "item";
        Say(pName + " uses " + itemName + ".");
        HealHero(pAction.TargetIndex, heal);
    }

    /// <summary>
    /// Picks one of the enemy's listed actions whose condition holds, weighted
    /// by rating; with no list or no eligible entry it uses the basic attack.
    /// Condition types other than always, switch and turn are not judged yet,
    /// so such entries are never chosen (and say so once).
    /// </summary>
    private Rm2kEnemyAction? ChooseEnemyAction(int pIndex)
    {
        var enemy = FindEnemy(Int(_state.TroopMembers[pIndex], "enemy_id"));
        var eligible = new List<Rm2kEnemyAction>();
        foreach (var a in Rm2kEnemyActions.OfEntry(enemy))
        {
            switch (a.ConditionType)
            {
                case Rm2kEnemyAction.ConditionAlways:
                    eligible.Add(a);
                    break;
                case Rm2kEnemyAction.ConditionSwitch:
                    if (a.SwitchId >= 1 && a.SwitchId <= _state.Switches.Count
                        && _state.Switches[a.SwitchId - 1])
                    {
                        eligible.Add(a);
                    }
                    break;
                case Rm2kEnemyAction.ConditionTurn:
                    var turn = _state.BattleTurn;
                    if (a.Param2 <= 0 ? turn == a.Param1
                        : turn >= a.Param1 && (turn - a.Param1) % a.Param2 == 0)
                    {
                        eligible.Add(a);
                    }
                    break;
                case Rm2kEnemyAction.ConditionActors:
                    // Parameter 1 names an actor who must be in the party and alive.
                    if (_state.PartyMemberIds.Contains(a.Param1)
                        && _state.GetActorCurrentHp(a.Param1) > 0)
                    {
                        eligible.Add(a);
                    }
                    break;
                case Rm2kEnemyAction.ConditionHp:
                    // This enemy's HP percentage lies between the parameters.
                    var pct = _state.MonsterHp(pIndex) * 100 / Math.Max(1, _state.MonsterMaxHp(pIndex));
                    if (pct >= a.Param1 && pct <= a.Param2)
                    {
                        eligible.Add(a);
                    }
                    break;
                case Rm2kEnemyAction.ConditionPartyLevel:
                    // The party's average level reaches parameter 1.
                    if (_state.PartyMemberIds.Count > 0
                        && _state.PartyMemberIds.Average(id => _state.GetActorLevel(id)) >= a.Param1)
                    {
                        eligible.Add(a);
                    }
                    break;
                case Rm2kEnemyAction.ConditionPartyFatigue:
                    var fatigue = Rm2kPartyFatigue.Of(_state);
                    if (fatigue >= a.Param1 && fatigue <= a.Param2)
                    {
                        eligible.Add(a);
                    }
                    break;
                default:
                    if (_unjudged.Add(a.ConditionType))
                    {
                        _state.AddDiagnostic("[Battle] enemy action condition type "
                            + a.ConditionType + " is not judged yet; such actions are never chosen");
                    }
                    break;
            }
        }

        var total = eligible.Sum(a => Math.Max(1, a.Rating));
        if (total <= 0)
        {
            return null;
        }

        var roll = _random.Next(total);
        foreach (var a in eligible)
        {
            roll -= Math.Max(1, a.Rating);
            if (roll < 0)
            {
                return a;
            }
        }

        return eligible[^1];
    }

    private readonly HashSet<int> _unjudged = new();

    /// <summary>A skill's own hit chance (percent, default 100).</summary>
    private bool Hits(Godot.Collections.Dictionary pSkill)
        => _random.Next(100) < Field(pSkill, "hit", 100);

    private void ExecuteEnemy(PlannedAction pAction)
    {
        _animationForHit = 0;
        if (!_state.CanMonsterAct(pAction.Slot))
        {
            return;
        }

        var heroes = LivingHeroSlots();
        if (heroes.Count == 0)
        {
            return;
        }

        var enemy = _state.TroopMembers[pAction.Slot];
        var enemyName = enemy["name"].AsString();
        var enemyRestriction = EnemyRestriction(pAction.Slot);
        if (enemyRestriction == Rm2kStateRestriction.DoNothing)
        {
            Say(enemyName + " cannot act.");
            return;
        }

        if (enemyRestriction == Rm2kStateRestriction.AttackAlly)
        {
            var mates = LivingEnemies().Where(x => x != pAction.Slot).ToList();
            if (mates.Count > 0)
            {
                var m = mates[_random.Next(mates.Count)];
                HurtEnemy(m, Rm2kSimulatedAttack.Compute(
                    Int(enemy, "attack") / 2, EnemyStat(m, "defense"), 100, 0, 0, 4, _random), enemyName);
                return;
            }
        }

        var action = pAction.EnemyAction;
        if (action != null && action.Kind == Rm2kEnemyAction.KindSkill)
        {
            ExecuteEnemySkill(pAction, action.SkillId, enemy, enemyName, heroes);
            return;
        }

        var basic = action?.Basic ?? Rm2kEnemyAction.BasicAttack;
        switch (basic)
        {
            case Rm2kEnemyAction.BasicAttack:
                EnemyStrike(pAction, enemy, enemyName, heroes);
                break;
            case Rm2kEnemyAction.BasicDualAttack:
                EnemyStrike(pAction, enemy, enemyName, heroes);
                heroes = LivingHeroSlots();
                if (heroes.Count > 0)
                {
                    EnemyStrike(pAction with { TargetIndex = -1 }, enemy, enemyName, heroes);
                }
                break;
            case Rm2kEnemyAction.BasicDefend:
                Say(enemyName + " defends.");
                break;
            case Rm2kEnemyAction.BasicObserve:
                Say(enemyName + " watches.");
                break;
            case Rm2kEnemyAction.BasicCharge:
                Say(enemyName + " gathers power.");
                break;
            case Rm2kEnemyAction.BasicEscape:
                enemy["hidden"] = true;
                Say(enemyName + " flees.");
                break;
            case Rm2kEnemyAction.BasicSelfDestruct:
                _state.SetMonsterHp(pAction.Slot, 0);
                Say(enemyName + " blows itself up.");
                break;
            default:
                Say(enemyName + " does nothing.");
                break;
        }
    }

    private void EnemyStrike(
        PlannedAction pAction, Godot.Collections.Dictionary pEnemy,
        string pEnemyName, List<int> pHeroes)
    {
        var slot = pHeroes.Contains(pAction.TargetIndex)
            ? pAction.TargetIndex : pHeroes[_random.Next(pHeroes.Count)];
        var heroId = _state.PartyMemberIds[slot];
        var values = _state.GetOrCreateActorValues(heroId);
        var damage = Rm2kSimulatedAttack.Compute(
            Int(pEnemy, "attack") / 2, Stat(heroId, Rm2kActorValues.ParameterDefense), 100, 0, 0, 4, _random);
        HurtHero(heroId, damage, pEnemyName + " attacks " + HeroName(heroId));
    }

    private void ExecuteEnemySkill(
        PlannedAction pAction, int pSkillId, Godot.Collections.Dictionary pEnemy,
        string pEnemyName, List<int> pHeroes)
    {
        var skill = FindSkill(pSkillId);
        if (skill == null || Field(skill, "affect_hp", 0) == 0)
        {
            Say(pEnemyName + " does nothing.");
            return;
        }

        var skillName = skill.ContainsKey("name") ? skill["name"].AsString() : "a skill";
        var scope = Field(skill, "scope", 0);
        var physical = Field(skill, "physical_rate", 0);
        var magical = Field(skill, "magical_rate", 3);
        var variance = Field(skill, "variance", 4);
        var baseValue = Field(skill, "power", 0)
            + Int(pEnemy, "attack") * physical / 20
            + Int(pEnemy, "spirit") * magical / 40;
        Say(pEnemyName + " uses " + skillName + ".");
        _animationForHit = Field(skill, "animation_id", 0);
        if (Rm2kFertigkeitZiel.ZieltAufGegner(scope))
        {
            // From the enemy's side "enemy" means the party.
            var victims = scope == Rm2kFertigkeitZiel.ScopeEnemies
                ? pHeroes
                : new List<int> { pHeroes[_random.Next(pHeroes.Count)] };
            foreach (var slot in victims)
            {
                var heroId = _state.PartyMemberIds[slot];
                if (!Hits(skill))
                {
                    Say(HeroName(heroId) + " dodges.");
                    continue;
                }

                var v = _state.GetOrCreateActorValues(heroId);
                var damage = Rm2kSimulatedAttack.Compute(
                    baseValue, Stat(heroId, Rm2kActorValues.ParameterDefense), physical, Stat(heroId, Rm2kActorValues.ParameterSpirit), magical, variance, _random);
                HurtHero(heroId, damage, HeroName(heroId));
                InflictOnHero(skill, heroId);
            }

            return;
        }

        // Healing skills: the enemy's own side.
        var allies = scope == Rm2kFertigkeitZiel.ScopeParty
            ? LivingEnemies()
            : new List<int> { scope == Rm2kFertigkeitZiel.ScopeSelf
                ? pAction.Slot : LivingEnemies()[_random.Next(LivingEnemies().Count)] };
        foreach (var e in allies)
        {
            var heal = Rm2kSimulatedAttack.VarianceAdjustEffect(Math.Max(0, baseValue), variance, _random);
            _state.SetMonsterHp(e, Math.Min(_state.MonsterMaxHp(e), _state.MonsterHp(e) + heal));
            Say(_state.TroopMembers[e]["name"].AsString() + " recovers " + heal + " HP.");
        }
    }

    private void HurtHero(int pHeroId, int pDamage, string pPrefix)
    {
        if (_defending.Contains(pHeroId))
        {
            pDamage /= 2;
        }

        var hp = Math.Max(0, _state.GetActorCurrentHp(pHeroId) - pDamage);
        _state.CurrentHp[pHeroId] = hp;
        var slot = _state.PartyMemberIds.IndexOf(pHeroId);
        if (slot >= 0)
        {
            HoldPose(slot, PoseDamage);
            PlayAnimation(true, slot);
        }

        Say(pPrefix + " for " + pDamage + (hp == 0 ? ", defeating them." : "."));
    }

    private void TryEscape()
    {
        // The chance follows the usual rule of thumb: faster parties escape
        // more easily. It is an approximation, flagged in the class summary.
        var party = LivingHeroSlots()
            .Select(s => Stat(_state.PartyMemberIds[s], Rm2kActorValues.ParameterAgility))
            .DefaultIfEmpty(1).Average();
        var enemies = LivingEnemies()
            .Select(e => EnemyStat(e, "agility"))
            .DefaultIfEmpty(1).Average();
        var chance = (int)Math.Clamp(
            150 - 100 * enemies / Math.Max(1.0, party), 0, 100);
        if (_random.Next(100) < chance)
        {
            Say("The party escapes.");
            Finish(Result.Escape);
        }
        else
        {
            Say("The party could not escape.");
        }
    }

    private void HurtEnemy(int pIndex, int pDamage, string? pActorName)
    {
        var enemy = _state.TroopMembers[pIndex];
        _state.SetMonsterHp(pIndex, _state.MonsterHp(pIndex) - pDamage);
        PlayAnimation(false, pIndex);
        var target = enemy["name"].AsString();
        var line = (pActorName != null ? pActorName + " attacks " : "")
            + target + " for " + pDamage
            + (_state.MonsterHp(pIndex) == 0 ? ", defeating it." : ".");
        Say(line);
    }

    private void HealHero(int pSlot, int pAmount)
    {
        if (pSlot < 0 || pSlot >= _state.PartyMemberIds.Count)
        {
            return;
        }

        var heroId = _state.PartyMemberIds[pSlot];
        var max = _state.GetOrCreateActorValues(heroId).BaseMaxHp;
        var hp = _state.GetActorCurrentHp(heroId);
        var healed = Math.Clamp(hp + Math.Max(0, pAmount), hp, Math.Max(hp, max));
        _state.CurrentHp[heroId] = healed;
        PlayAnimation(true, pSlot);
        Say(HeroName(heroId) + " recovers " + (healed - hp) + " HP.");
    }

    // ---- round and ending ------------------------------------------------

    private void EndRound()
    {
        _plan.Clear();
        _defending.Clear();
        _lastCommand.Clear();
        ApplyStateTurnEffects();
        TickStates();
        _state.BattleTurn++;
        HeroSlot = NextLivingHero(0);
        if (HeroSlot < 0)
        {
            Finish(Result.Defeat);
            return;
        }

        RebuildMenu();
    }

    private void Victory()
    {
        var exp = 0;
        var gold = 0;
        var troop = _state.TroopMembers;
        for (var i = 0; i < troop.Count; i++)
        {
            var enemyId = Int(troop[i], "enemy_id");
            var data = FindEnemy(enemyId);
            exp += Field(data, "exp", 0);
            gold += Field(data, "gold", 0);
            var dropId = Field(data, "drop_id", 0);
            var prob = Field(data, "drop_prob", 100);
            if (dropId > 0 && _random.Next(100) < prob && RewardItemId == 0)
            {
                RewardItemId = dropId;
            }
        }

        RewardExp = exp;
        RewardGold = gold;
        _state.Gold = Math.Min(999999, _state.Gold + gold);
        foreach (var slot in LivingHeroSlots())
        {
            var heroId = _state.PartyMemberIds[slot];
            _state.SetActorExp(heroId, _state.GetActorExp(heroId) + exp);
            LevelUp(heroId);
        }

        if (RewardItemId > 0)
        {
            _state.ItemCounts.TryGetValue(RewardItemId, out var have);
            _state.ItemCounts[RewardItemId] = Math.Min(MaxItemStack, have + 1);
        }

        Say("Victory! " + exp + " EXP, " + gold + " gold.");
        Finish(Result.Victory);
    }

    /// <summary>Raises a hero's level for its experience and applies the new level's data.</summary>
    private void LevelUp(int pHeroId)
    {
        var actor = Find("actors", pHeroId);
        if (actor == null)
        {
            return;
        }

        var old = _state.GetActorLevel(pHeroId);
        var level = Rm2kExpCurve.LevelFor(
            _state.GetActorExp(pHeroId),
            Field(actor, "exp_base", Rm2kExpCurve.DefaultBase),
            Field(actor, "exp_inflation", Rm2kExpCurve.DefaultInflation),
            Field(actor, "exp_correction", Rm2kExpCurve.DefaultCorrection),
            old, Math.Clamp(Field(actor, "final_level", 50), 1, GameSimulationState.MaxActorLevel));
        if (level <= old)
        {
            return;
        }

        _state.SetActorLevel(pHeroId, level);
        var values = _state.GetOrCreateActorValues(pHeroId);
        var names = new[] { "maxhp", "maxsp", "attack", "defense", "spirit", "agility" };
        if (actor.ContainsKey("parameters")
            && actor["parameters"].VariantType == Godot.Variant.Type.Dictionary)
        {
            var parameters = actor["parameters"].AsGodotDictionary();
            for (var i = 0; i < names.Length; i++)
            {
                if (parameters.TryGetValue(names[i], out var raw)
                    && raw.VariantType == Godot.Variant.Type.Array
                    && level - 1 < raw.AsGodotArray().Count)
                {
                    values.SetBaseParameter(i, raw.AsGodotArray()[level - 1].AsInt32());
                }
            }
        }

        Say(HeroName(pHeroId) + " reaches level " + level + ".");
        if (actor.ContainsKey("unknown_fields"))
        {
            foreach (var raw in actor["unknown_fields"].AsGodotArray())
            {
                var f = raw.AsGodotDictionary();
                if (f["id"].AsInt32() == 0x3F
                    && Rm2kLearningDecoder.TryDecode((byte[])f["data"], out var entries, out _))
                {
                    foreach (var e in entries)
                    {
                        var at = e["level"].AsInt32();
                        if (at > old && at <= level
                            && _state.SkillsOf(pHeroId).Add(e["skill_id"].AsInt32()))
                        {
                            var skill = FindSkill(e["skill_id"].AsInt32());
                            Say(HeroName(pHeroId) + " learns "
                                + (skill != null && skill.ContainsKey("name") ? skill["name"].AsString() : "a skill") + ".");
                        }
                    }
                }
            }
        }
    }

    private void Finish(Result pResult)
    {
        Outcome = pResult;
        CurrentStage = Stage.Ended;
        if (pResult == Result.Defeat)
        {
            Say("The party is defeated.");
        }
    }

    // ---- lookups ---------------------------------------------------------

    /// <summary>
    /// A hero's battle value: the base plus the points of every equipped item.
    /// </summary>
    public int Stat(int pHeroId, int pParameter)
    {
        var total = _state.GetOrCreateActorValues(pHeroId).GetParameter(pParameter);
        var key = pParameter switch
        {
            Rm2kActorValues.ParameterAttack => "atk_points1",
            Rm2kActorValues.ParameterDefense => "def_points1",
            Rm2kActorValues.ParameterSpirit => "spi_points1",
            Rm2kActorValues.ParameterAgility => "agi_points1",
            _ => null,
        };
        if (key != null && _state.ActorEquipment.TryGetValue(pHeroId, out var slots))
        {
            foreach (var itemId in slots.Values)
            {
                total += Field(FindItem(itemId), key, 0);
            }
        }

        return Math.Clamp(total, 0, Rm2kActorValues.MaxStat);
    }

    private List<int> UsableSkills(int pHeroId)
    {
        var result = new List<int>();
        if (pHeroId < 0)
        {
            return result;
        }

        var sp = _state.GetActorCurrentSp(pHeroId);
        var max = _state.GetOrCreateActorValues(pHeroId).BaseMaxSp;
        foreach (var id in _state.SkillsOf(pHeroId).OrderBy(i => i))
        {
            var skill = FindSkill(id);
            if (skill != null && Field(skill, "type", 0) == 0
                && Field(skill, "affect_hp", 0) != 0
                && Rm2kFertigkeitKosten.Kosten(skill, max) <= sp)
            {
                result.Add(id);
            }
        }

        return result;
    }

    private List<int> UsableItems()
    {
        var result = new List<int>();
        foreach (var entry in _state.ItemCounts.OrderBy(e => e.Key))
        {
            var item = FindItem(entry.Key);
            if (entry.Value > 0 && item != null
                && Field(item, "type", 0) == ItemTypeMedicine
                && (Field(item, "recover_hp", 0) > 0
                    || Field(item, "recover_hp_rate", 0) > 0))
            {
                result.Add(entry.Key);
            }
        }

        return result;
    }

    private Godot.Collections.Dictionary? FindSkill(int pId) => Find("skills", pId);
    private Godot.Collections.Dictionary? FindItem(int pId) => Find("items", pId);
    private Godot.Collections.Dictionary? FindEnemy(int pId) => Find("enemies", pId);

    private Godot.Collections.Dictionary? Find(string pTable, int pId)
    {
        if (!_state.DatabaseData.ContainsKey(pTable))
        {
            return null;
        }

        foreach (var raw in _state.DatabaseData[pTable].AsGodotArray())
        {
            var entry = raw.AsGodotDictionary();
            if (entry.ContainsKey("id") && entry["id"].AsInt32() == pId)
            {
                return entry;
            }
        }

        return null;
    }

    private static int Field(Godot.Collections.Dictionary? pEntry, string pName, int pDefault)
        => pEntry != null && pEntry.ContainsKey(pName)
            ? pEntry[pName].AsInt32() : pDefault;

    private static int Int(Godot.Collections.Dictionary pEntry, string pName)
        => Field(pEntry, pName, 0);

    private int EnemyStat(int pIndex, string pName)
        => Int(_state.TroopMembers[pIndex], pName);

    private string HeroName(int pHeroId)
    {
        var name = _state.GetActorName(pHeroId);
        return string.IsNullOrEmpty(name) ? "Hero " + pHeroId : name;
    }

    private List<int> LivingEnemies()
    {
        var list = new List<int>();
        for (var i = 0; i < _state.TroopMembers.Count; i++)
        {
            if (_state.CanMonsterAct(i))
            {
                list.Add(i);
            }
        }

        return list;
    }

    private bool AnyEnemyAlive() => LivingEnemies().Count > 0;

    private int FirstLivingEnemyFrom(int pIndex)
    {
        if (pIndex >= 0 && _state.CanMonsterAct(pIndex))
        {
            return pIndex;
        }

        var living = LivingEnemies();
        return living.Count > 0 ? living[0] : -1;
    }

    private List<int> LivingHeroSlots()
    {
        var list = new List<int>();
        for (var i = 0; i < _state.PartyMemberIds.Count; i++)
        {
            if (_state.GetActorCurrentHp(_state.PartyMemberIds[i]) > 0)
            {
                list.Add(i);
            }
        }

        return list;
    }

    private bool AnyHeroAlive() => LivingHeroSlots().Count > 0;

    private int NextLivingHero(int pFrom)
    {
        for (var i = Math.Max(0, pFrom); i < _state.PartyMemberIds.Count; i++)
        {
            if (_state.GetActorCurrentHp(_state.PartyMemberIds[i]) > 0)
            {
                return i;
            }
        }

        return -1;
    }

    private int PreviousLivingHero(int pFrom)
    {
        for (var i = pFrom - 1; i >= 0; i--)
        {
            if (_state.GetActorCurrentHp(_state.PartyMemberIds[i]) > 0)
            {
                return i;
            }
        }

        return -1;
    }

    private void Say(string pLine)
    {
        _log.Add(pLine);
        if (_log.Count > 32)
        {
            _log.RemoveAt(0);
        }
    }
}
