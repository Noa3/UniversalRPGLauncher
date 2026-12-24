# UniversalRPG — Compatibility Guide

> **Last Updated:** 2026-08-17

> **What is actually verified per engine and platform: see [COMPATIBILITY_LIST.md](COMPATIBILITY_LIST.md).**

## Compatibility Philosophy

The priority order is:

1. **Correct game behavior** — Original behavior takes absolute priority
2. **Compatibility** — Support as many games as possible
3. **Stability** — Never crash on malformed input
4. **Security** — Treat imported games as untrusted
5. **Performance** — Run efficiently on mobile hardware
6. **Enhancements** — Graphics/UI improvements are secondary

## Compatibility Modes

### Faithful Mode

Default mode for all games. Reproduces original RPG Maker behavior as accurately as practical.

- Disables potentially incompatible improvements
- Uses original timing where possible
- Preserves original rendering behavior
- No enhanced scaling by default
- No shader effects by default

### Enhanced Mode

Optional mode that adds modern improvements without altering gameplay semantics.

- Integer scaling
- High-resolution presentation
- Shader effects (CRT, scanlines, etc.)
- Modern controller support
- Touch controls (Android)
- Fast-forward/slow-motion
- Save states
- Asset overrides

Every enhancement is individually disableable.

## RPG Maker MV and MZ: what is checked and what is not

MV and MZ run through the same C# runtime (`MzEngineRuntime`); scripts run in the Jint sandbox, and unsupported plugins are listed in the plugin report instead of failing silently.

**Checked end to end in the real app** (generated test game `scripts/build_mv_testgame.sh` on the MIT-licensed MV corescript, screenshots under Xvfb with `scripts/play_probe.sh`; `URPG_PLAY_BATTLE=1` plays the battle): title with music, map with events and a map change, dialogue, choices, battle (attack, guard, escape, win, lose), main menu, save screen, save and load with Continue.

**Battle.** The rules run on the game's own engine scripts in the sandbox (`Game_Action`, `Game_Battler`, `Game_Troop`, `Game_Interpreter`, via `MzScriptBattle`): attack, guard, skills by skill type with MP/TP cost, items, escape, states with their messages and turn counting, damage formulas with the game's variance, critical, hit and evasion, counter attacks, magic reflection, substitutes, experience, level-ups and learned skills, gold, drops (items, weapons, armors), equipment parameters, and the troop's event pages (messages, choices, switches, variables, forced actions, abort battle, enemy commands) between the actions. A plugin that patches those classes takes effect. The menu flow, the text and the round loop are ours, so patches to `BattleManager`, the battle scenes and windows are not seen. Effects are simple: a hit blinks the enemy, a defeat fades it, a hit on the party shakes the picture; the game's battle animations are not played. Not supported: side-view, preemptive/surprise starts, sound and music commands inside troop events, number input and item choice inside troop events (answered with 0). Without the engine scripts in the sandbox, a small built-in turn battle (attack, guard, escape, gold) takes over. Actor HP/MP and the party's items, weapons and armors are saved with the game.

**MZ** shares the runtime and the data layout, but no MIT-licensed MZ engine exists to build a test game on, so MZ is not verified with a real game. Open items for MZ: `.ogg_` audio, the `rmmz_*` engine files in the sandbox and MZ plugin commands have unit tests only.

## Compatibility Database

The compatibility database is data-driven. Game-specific behavior uses centralized flags:

```json
{
  "id": "game.title",
  "sha256": "hash_of_game_files",
  "engine": "RPGMaker2003",
  "type": "game_profile",
  "compatibility": "full",
  "flags": [
    {"name": "PreserveLegacyPictureTiming", "type": "BOOLEAN", "value": true},
    {"name": "LegacyTextEncoding", "type": "STRING", "value": "CP932"},
    {"name": "DisableEnhancedRenderer", "type": "BOOLEAN", "value": true}
  ],
  "notes": "Known quirks and workarounds"
}
```

### Compatibility Flags

| Flag | Type | Description |
|------|------|-------------|
| PreserveLegacyPictureTiming | BOOLEAN | Keep original picture update timing |
| LegacyTextEncoding | STRING | Force legacy encoding (CP932, Shift_JIS, etc.) |
| DisableEnhancedRenderer | BOOLEAN | Disable enhanced rendering for this game |
| AlternateBattleAnimationTiming | BOOLEAN | Fix battle animation timing quirks |
| MaxMapCount | INTEGER | Override maximum map count |
| ForceWindowedMode | BOOLEAN | Force windowed mode |
| DisableFastForward | BOOLEAN | Prevent fast-forward for this game |

## Common Compatibility Issues

### RM2000/2003

**Battle (M5, partial; every approximation is listed in `docs/APPROXIMATIONS.md`):** the 2003 gauge (ATB) battle is playable in a simple form too (battle type from the database). playable round flow with Attack, Skill, Item, Defend and Escape, victory/escape/defeat endings, EXP, gold and one drop. Enemies follow their action list (basic actions and skills; conditions always, switch and turn; chosen by rating). Skill hit chance and equipment points count. Troop event pages decode as a page array and run when their condition holds (switches, variable, turn, enemy HP, actor HP), once per battle (turn pages once per matching turn). Skills inflict states (chance from the state's rank rates; restrictions cannot-act and attack-ally; release after the hold turns by the release chance) and scale by element (enemy attribute ranks; highest rate of the skill's attributes). **Not yet:** stat-changing states, states and elements of items and weapons, enemy action conditions SP and party fatigue (never chosen, logged; actors, HP and party level follow my reading of the fields and are approximations), status conditions, elements, basic-attack hit/critical chances, an exact EXP curve (level-ups use a clearly marked approximation in `Rm2kExpCurve`, replaceable in one place; stats and learned skills per level come from the database), , the 2003 side-view battle and battle commands. Once-per-battle page rule, rating weighting and escape chance are approximations, not measured against the original.

- **Text encoding**: CP932/Shift_JIS handling
- **Picture timing**: Original games update pictures on specific frames
- **Battle transitions**: Some games use custom transition timing
- **Random number generation**: Not all games use standard RNG

### RMXP/VX/VXAce (RGSS)

- **Ruby version differences**: Each RGSS version targets different Ruby
- **Win32API calls**: Some games call Windows APIs directly
- **DLL dependencies**: Some games use native DLLs
- **Script errors**: RGSS script errors must be captured and reported

### RMV/MZ

- **JavaScript engine**: Different games may expect different JS features
- **Plugin compatibility**: Plugins may use unsupported browser APIs
- **Node.js dependencies**: Some games rely on Node-specific APIs
- **Canvas/WebGL**: Rendering compatibility varies by game

**Plugin report (implemented):** `MzPluginCompatibility` lists every plugin of
`js/plugins.js` with a status: `Executed`, `Disabled`, `FileMissing`,
`NeedsHostApi` (Node.js/NW.js/file/network, never offered to imported games),
`NeedsUnsupportedFeature` (browser or engine feature not emulated),
`StoppedByLimit` (time, memory, statement or recursion limit) or `Failed`,
with the engine message and advice. A plugin that does not run never fails
silently; `MzEngineRuntime.PluginReport` exposes the list and
`MzPluginCompatibility.RenderText` produces a copyable summary without game
content. MV projects (`rpg_*.js`, with or without a `www/` folder) use the
same sandbox as MZ. This is verified with synthetic projects only; no real
MV game has been run through it yet (no test games available).

## Diagnostic Mode

Built-in debugging overlays show:

- FPS / simulation FPS
- Frame time
- Current map and event
- Switch/variable changes
- Script errors
- Missing assets
- Audio state
- Draw calls
- Memory usage
- Runtime warnings

## Compatibility Reports

Users can export compatibility reports without distributing copyrighted files:

```
Runtime version: 0.2.0
Platform: Windows x86_64
Game hash: abc123...
Engine: RPG Maker VX Ace
Plugin hashes: [def456..., ghi789...]
DLL metadata: RGSS302A.dll v3.02
Script errors: [list]
Unsupported APIs: [list]
Missing assets: [list]
Runtime warnings: [list]
Crash information: [if applicable]
```

## Reporting Compatibility Issues

When reporting issues, include:

1. Game name and version
2. Engine type (auto-detected or manual)
3. Compatibility mode (Faithful/Enhanced)
4. Exported compatibility report
5. Reproduction steps
6. Expected vs. actual behavior

## Adding New Compatibility Entries

1. Test the game in Faithful Mode
2. Document quirks and workarounds
3. Create a compatibility profile entry
4. Add regression tests if possible
5. Update this document

## Legal Notes

- Never bundle proprietary RPG Maker code or RTP assets
- Implement behavior independently
- Document all third-party components
- Respect game licenses and redistribution rights
