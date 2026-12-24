# Compatibility list (state of the integrated build, 2026-12-24)

This list says what was actually checked, how, and what was not. **No commercial or third-party game has been run in the
real app yet.** "Checked" below always means: our own generated or pinned test data, in the real launcher window under
Xvfb (software OpenGL) on Linux, with the screenshots looked at. Please read "Not checked" as "unknown, may be broken".

How the checks were done: `scripts/engine_flow.sh` (probe `project/tests/EngineFlowProbe.cs`) imports a game folder, picks the
engine, launches it, sends keys, takes screenshots, stops, launches again and continues from the save. Games:
XP/VX/VX Ace = `tools/testgame/build_rgss_testgame.rb` (own script `project/tests/rgss_fixtures/mini_game.rb`),
MV = `scripts/build_mv_testgame.sh` ("Fixture Quest" on the MIT MV corescript), RM2000 = the pinned EasyRPG TestGame data.

## Engines

| Engine | Status | Checked in the real app | Only unit tests or approximated | Not checked / missing |
|---|---|---|---|---|
| RPG Maker MV | **Playable** | Title, map, events, dialogue, choices, map change, battle (attack, magic, guard, item, win/lose, loot), main menu, **save, quit, Continue** | Plugin sandbox (Jint) with synthetic plugins; battle formulas are the built-in turn battle (PR 4 notes list the gaps) | Any real MV game; real plugins; side-view battle; Node/NW.js APIs (never offered) |
| RPG Maker MZ | **Runs through the MV code path, unverified** | Nothing: no playable MZ test game exists (no MIT MZ engine; the pinned MZ data has no scripts) | Data parsing of a real game's database and maps; unit tests | A full MZ game; MZ plugin commands; `.ogg_` audio |
| RPG Maker VX Ace | **Playable (own game)** | Title, map, windows, sprites, Tilemap, **save, quit, Continue** on the managed Ruby VM | Ruby VM compared with real Ruby 3.3 on 200 idioms; many RGSS classes by unit test | Real games and the default RTP scripts; Win32API, DLLs; exact windowskin/autotile tables (see `RGSS_APPROXIMATIONS.md`) |
| RPG Maker VX | **Playable (own game)** | same as VX Ace | same | same; VX windowskin and tile tables entered from memory |
| RPG Maker XP | **Playable (own game)** | same as VX Ace | same; XP windowskin layout is a guess | same; Ruby 1.8 behaviour only partly emulated |
| RPG Maker 2000 / 2003 | **Partly playable** | Map rendering from real TestGame data (tiles, charsets, events). MIDI music through the SoundFont synthesizer (play, keep, stop) | Battle (traditional and 2003 gauge) with many approximations, see `APPROXIMATIONS.md`; save codec; event interpreter | Title, menu, **save and Continue were not run in the app**: the pinned TestGame data has no System graphics and no title; any real game; side-view battle, stat-changing states, items/weapons with states or elements, exact EXP curve |
| WOLF RPG | **Experimental** | Nothing | Bounded plain-data runtime slice, unit tests | No test game at all; treat as not working |
| RPG Maker 95, Dante 98, Unite | **Detection only** | Detection of the folder | - | No runtime |

## Platforms

| Platform | Package built | Started | Notes |
|---|---|---|---|
| Linux x86_64 | yes (`.tar.gz`) | yes, starts and quits cleanly under Xvfb; all game checks above ran from the editor build on Linux | Audio device not available in the container (dummy driver), so **actual sound output was never heard**; the MIDI check proves the synthesizer path plays, not how it sounds |
| Windows x86_64 | yes (`.zip`, unsigned) | **no** | SmartScreen warns about unsigned apps |
| macOS universal | yes (`.zip`, unsigned) | **no** | Gatekeeper blocks unsigned apps; right-click open |
| Android arm64 | yes (`.apk`, signed with an automatically generated one-time key) | **no**; no device or emulator | Updates need an uninstall first (no permanent key, owner decision). Touch gamepad and layouts are only seen as screenshots of the launcher |
| iOS | - | - | out of scope |

## Known gaps worth knowing first
- Everything that needs a real game: please test with legally owned games and report with the compatibility report export.
- MV battle: the last screenshots of the integration run show the battle command window again after the victory message on the test game's map; PR 4's author is still working on battle, this is to be re-checked when PR 4 is final.
- Test suite: 1920 tests run locally; 126 suites are skipped because they need external games that are not on the machine. About 780 tests of the removed old Ruby interpreter and the old XP/VX/VX Ace runtimes were deleted with them (the Ruby VM has its own comparison suite against real Ruby).
- CI could not run (no Actions minutes). Packaging was run locally with `scripts/package.sh`.

## Update: RM2000/2003 title, menu and save (integration PR)
The player could not reach the RM2000/2003 title, main menu or save menu in the app at all (the runtime had the logic, the window did not call it).
Now wired: a game with a title picture starts at its title (New Game, Continue when a save exists, Options does nothing yet), Cancel on the idle map opens the main menu
(Item, Skill, Equip, Save, Quit; a database without its own list gets that default), and the save menu (choose a slot, then "Save") writes a slot;
Continue loads the newest slot and shows the saved map position. Checked with `tools/testgame/build_rm2k_testgame.py` (TestGame data + generated title picture):
title, map, walk, menu, save, quit, relaunch, Continue, hero at the saved place. Also checked the same way: the Item menu (list by category, use a medicine on a hero, count goes down), the Skill menu (hero, skill, target; HP-restoring skills cost SP), the Equip menu (slot, candidates from the inventory, swap, "remove") and Load from the save menu.
Approximations: skill healing = power + spirit share (not measured), no class restriction when equipping, Optimize does nothing, Status/Formation/Options menus are still empty shells, only HP/SP-restoring medicine and skills work on the field (no revive/cure of states), no stat preview when equipping. Not checked: game over to title, real games.
