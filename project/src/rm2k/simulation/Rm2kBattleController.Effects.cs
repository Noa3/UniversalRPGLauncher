using System;
using System.Collections.Generic;

namespace UniversalRPG.Rm2k.Simulation;

/// <summary>
/// Battle animations and hero poses. Both are transient presentation: they
/// are never saved, and the fight's result does not depend on them.
/// </summary>
public sealed partial class Rm2kBattleController
{
    /// <summary>An animation running on a target.</summary>
    public sealed record Effect(Rm2kBattleAnimation Animation, bool OnHero, int Index, int StartTick);

    /// <summary>The 2003 poses, in the order of liblcf's BattlerAnimation_Pose enum (the pose is the position in the list).</summary>
    public const int PoseIdle = 0, PoseAttackRight = 1, PoseSkill = 3, PoseDead = 4, PoseDamage = 5,
        PoseDefend = 7, PoseVictory = 10, PoseItem = 11;

    /// <summary>APPROXIMATION: how long an action or damage pose is held, in frames.</summary>
    public const int PoseFrames = 30;

    private readonly List<Effect> _effects = new();
    private readonly Dictionary<int, (int Pose, int Until)> _poses = new();
    private Dictionary<int, Rm2kBattleAnimation>? _animations;
    private Dictionary<int, List<Rm2kBattlerPose>>? _battlers;
    private int _tick;
    private int _animationForHit;

    /// <summary>The controller's frame counter, for presentation.</summary>
    public int Tick => _tick;

    /// <summary>Animations that are playing now.</summary>
    public IReadOnlyList<Effect> Effects => _effects;

    /// <summary>The database's battle animations by id.</summary>
    public Dictionary<int, Rm2kBattleAnimation> Animations =>
        _animations ??= Rm2kBattleAnimations.LoadAnimations(_state.DatabaseData);

    /// <summary>The database's battler animations (2003) by id.</summary>
    public Dictionary<int, List<Rm2kBattlerPose>> Battlers =>
        _battlers ??= Rm2kBattleAnimations.LoadBattlers(_state.DatabaseData);

    /// <summary>The pose of the hero in this party slot right now.</summary>
    public int PoseOf(int pSlot)
    {
        if (_state.GetActorCurrentHp(_state.PartyMemberIds[pSlot]) <= 0)
        {
            return PoseDead;
        }

        if (_poses.TryGetValue(pSlot, out var held) && held.Until > _tick)
        {
            return held.Pose;
        }

        if (_defending.Contains(_state.PartyMemberIds[pSlot]))
        {
            return PoseDefend;
        }

        return Outcome == Result.Victory ? PoseVictory : PoseIdle;
    }

    /// <summary>The frame of the animation the effect shows now, or -1 when it is over.</summary>
    public int FrameOf(Effect pEffect)
    {
        var frame = (_tick - pEffect.StartTick) / Rm2kBattleAnimation.EngineFramesPerFrame;
        return frame < pEffect.Animation.Frames.Count ? frame : -1;
    }

    private void TickEffects()
    {
        _tick++;
        for (var i = _effects.Count - 1; i >= 0; i--)
        {
            var effect = _effects[i];
            var age = _tick - effect.StartTick;
            if (age % Rm2kBattleAnimation.EngineFramesPerFrame == 0)
            {
                PlaySounds(effect, age / Rm2kBattleAnimation.EngineFramesPerFrame + 1);
            }

            if (FrameOf(effect) < 0)
            {
                _effects.RemoveAt(i);
            }
        }
    }

    private void PlaySounds(Effect pEffect, int pFrame)
    {
        foreach (var sound in pEffect.Animation.Sounds)
        {
            if (sound.Frame == pFrame)
            {
                _state.Audio.Play(Rm2kChannel.SoundEffect, sound.Name,
                    Math.Clamp(sound.Volume, 0, 100), Math.Clamp(sound.Tempo, 50, 200),
                    Math.Clamp(sound.Balance, 0, 100), 0);
            }
        }
    }

    private void Start(Rm2kBattleAnimation pAnimation, bool pOnHero, int pIndex)
    {
        var effect = new Effect(pAnimation, pOnHero, pIndex, _tick);
        _effects.Add(effect);
        PlaySounds(effect, 1);
    }

    /// <summary>Plays an animation on a target (also for event commands and tests).</summary>
    public bool ShowAnimation(int pAnimationId, bool pOnHero, int pIndex)
    {
        if (!Animations.TryGetValue(pAnimationId, out var animation))
        {
            return false;
        }

        Start(animation, pOnHero, pIndex);
        return true;
    }

    private void PlayAnimation(bool pOnHero, int pIndex)
    {
        if (_animationForHit > 0 && Animations.TryGetValue(_animationForHit, out var animation))
        {
            Start(animation, pOnHero, pIndex);
        }
    }

    private void HoldPose(int pSlot, int pPose) => _poses[pSlot] = (pPose, _tick + PoseFrames);

    /// <summary>
    /// APPROXIMATION: the animation of a plain attack is the one of the first
    /// equipped weapon that names one.
    /// </summary>
    private int WeaponAnimation(int pHeroId)
    {
        if (_state.ActorEquipment.TryGetValue(pHeroId, out var slots))
        {
            foreach (var itemId in slots.Values)
            {
                var item = FindItem(itemId);
                if (item != null && Field(item, "type", 0) == 1 && Field(item, "animation_id", 0) > 0)
                {
                    return Field(item, "animation_id", 0);
                }
            }
        }

        return 0;
    }
}
