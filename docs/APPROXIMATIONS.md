# RM2000/2003 battle: approximations to check against real games

Everything below is a deliberate approximation, not measured against the original. Check each one when a legal real
game is available. Field ids, defaults and enums are not in this list: they come from liblcf (MIT) and the pinned
TestGame databases (see `EASYRPG_PROVENANCE.md`). Code: `project/src/rm2k/simulation/Rm2kBattleController*.cs`,
`Rm2kExpCurve.cs`, `Rm2kPartyFatigue.cs`, `project/src/rm2k/interpreter/Rm2kTroopPageCondition.cs`.

| # | Area | What is used | What to compare |
|---|---|---|---|
| 1 | Basic attack | `attack/2 - defense/4`, 20% spread | damage numbers in a first fight |
| 2 | Skill damage | `power + attack*physical/20 + spirit*magical/40`, minus defence and spirit shares, skill variance | damage of a known skill |
| 3 | Hit chance | skills use their `hit` value; basic attacks always hit; no critical hits, no evasion | miss rate |
| 4 | Defend | halves damage taken until the hero's next turn | damage while defending |
| 5 | Turn order (traditional) | all actions sorted by agility, heroes first on ties, no random spread | order of actions |
| 6 | Escape | chance `150 - 100*enemyAgility/partyAgility` percent, clamped 0..100 | how often escape works |
| 7 | Rewards | each living hero gets the full EXP; one drop with its probability | EXP split |
| 8 | EXP curve | quadratic form from a forum post: `total(L) = (L-1)(base+correction) + inflation*L(L-1)/2` | EXP needed per level (`Rm2kExpCurve`, one place to replace) |
| 9 | Enemy action choice | weighted random by rating among actions whose condition holds | how often each action is used |
| 10 | Enemy action conditions | actors = actor in party and alive, hp = own HP percent between parameters, party level = average level at least parameter 1, fatigue = party fatigue between parameters; SP condition never chosen | meaning of parameters |
| 11 | Enemy SP | enemy skills cost nothing | SP use of enemies |
| 12 | Troop page rule | a page runs once per battle, a turn page once per matching turn | repeated pages |
| 13 | Troop page own-turn | enemy and actor own-turn conditions use the battle turn while the battler lives | `turn_enemy`, `turn_actor` pages |
| 14 | Fatigue | average share of lost HP of the living party | fatigue conditions |
| 15 | Command condition | true once the actor chose a command of the same type (liblcf command type) this turn | `command_actor` pages |
| 16 | State chance | the state's rank rate; heroes use the actor's (2003: class's) rank list, rank C without one | infliction rate |
| 17 | State release | after the hold turns, release chance per turn | duration |
| 18 | State HP/SP change | `val` percent of the maximum, limited to `max` points; a hero stays above 0 HP; heroes only for SP | poison damage |
| 19 | State persistence | states stay after a battle (the persistence flag is not applied) | states after a fight |
| 20 | Elements | highest rate among the skill's elements against the enemy's rank; heroes take no element changes; weapons have no elements | element damage |
| 21 | Equipment | base plus equipped item points for attack, defence, spirit, agility | stats with gear |
| 22 | Gauge battle | bars fill by `10 + agility` per frame up to 3000, bars wait while a menu is open, a turn is one action per living hero, actions pause 24 frames | pace and wait/active mode |
| 23 | Gauge detection | battle type 2 in the 2003 battle command settings | games that switch at run time |
| 24 | Battler pictures | not drawn; blocks with names are shown | looks |

## Battle pictures, hero figures and animations (M5)

- Backdrop (`Backdrop/<name>`), enemy pictures (`Monster/<battler_name>`) and, in the gauge battle, hero figures are drawn from the game's own files. A missing file falls back to a labelled block (heroes: map charset first).
- Enemy position is taken as the picture's bottom centre; the 320x240 field is scaled to the view. Not verified against a real game.
- Hero figures: actor battler animation (LDB chunk 0x20, now kept raw by the parser and decoded in `Rm2kBattleAnimations`) and battle position (actor fields 0x3B/0x3C, default 220/120; heroes sharing a spot are staggered by slot). Pose numbers follow liblcf's enum (idle, attack, skill, dead, damage, defend, victory, item). Shown: idle loop, attack, skill, item, damage, defend, dead, victory.
- APPROXIMATIONS: `BattleCharSet/<name>` figures are 48x48 with three frames across and the pose's `battler_index` as the row; idle loop order 0-1-2-1 every 10 frames; poses are held 30 frames. Poses whose type is "battle animation" instead of a figure are not drawn (fallback charset).
- Battle animations (`Battle/`, or `Battle2/` when "large"): played on the target of an action, with the skill's, item's or weapon's `animation_id` (weapon = first equipped weapon that names one). APPROXIMATIONS: cells are 96x96 (128x128 for Battle2), five per row, cell ids from 0; one animation frame lasts 3 engine frames; the animation's "position" moves it to the target's top, middle or bottom (monsters 40 high, heroes 32); "all targets" plays once per target; flashes and screen shake are not drawn.
- Animation sounds (timing rows) go through the normal sound effect channel at their frame. A repeated identical effect now restarts, and WAV files are loaded with Godot's WAV importer.
- Tested with generated pictures (probe `tests/BattleViewProbe.cs`) on the pinned fixtures' real animation and battler data; not with real game art.
