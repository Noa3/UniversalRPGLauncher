# Compatibility list (state of the integrated build, 2026-12-24)

This list says what was actually checked, how, and what was not. Six third-party games were played a short way
(see "Real games" at the end); everything else is our own generated or pinned test data. "Checked" below always means: in the real launcher
window under Xvfb (software OpenGL) on Linux, with the screenshots looked at. Please read "Not checked" as "unknown, may be broken".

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
Now wired: a game with a title picture starts at its title (New Game, Continue when a save exists, Exit Game), Cancel on the idle map opens the main menu
(Item, Skill, Equip, Status, Formation, Save, Quit; a database without its own list gets that default), and the save menu (choose a slot, then "Save") writes a slot;
Continue loads the newest slot and shows the saved map position. Checked with `tools/testgame/build_rm2k_testgame.py` (TestGame data + generated title picture):
title, map, walk, menu, save, quit, relaunch, Continue, hero at the saved place. Also checked the same way: the Item menu (list by category, use a medicine on a hero, count goes down), the Skill menu (hero, skill, target; HP-restoring skills cost SP), the Equip menu (slot, candidates from the inventory, swap, "remove") and Load from the save menu.
Menu now complete (checked in the app, screenshots viewed): Status (level, HP/SP, stats incl. equipment, conditions, equipment), Formation (swap two heroes; with the one-hero test game only the list is shown), Equip with class/actor restriction and stat change (A/D/S/G) per candidate, Optimize (picked the club for an empty weapon slot), Clear, revive by item (Phoenix Down on a KO hero, KO state removed) and cure/revive by skill and item from the database fields. The title now offers "Exit Game" instead of "Options" (RPG Maker 2000/2003 has no options scene) and returns to the launcher.
Touch gamepad only (checked in the app, `pad` + touch taps, no keyboard): RM2000/2003 title, walk, menu via the Menu button, submenus, Cancel, save, Exit Game; MV title, walk, choice, battle commands/target/log; XP title, walk, Cancel-to-menu/save, relaunch, Continue. Not checked by touch: RM2000/2003 battle, VX/VX Ace (same input path as XP), Wolf RPG, MZ. The D-pad overlaps the bottom message window and save slot list a little.
Approximations: skill healing = power + spirit share (not measured), Optimize = highest sum of the four stat points among items the hero may use, revive HP and state cures follow the raw database fields (not compared with the original). Not checked: game over to title, real games.

## Real games (24.12.2026, local test only; no game files or screenshots are in this repository)
Played by script through the real launcher (keys and touch pad), a few minutes each, on Linux under Xvfb. "How far" is the honest limit of that session, not a verdict on the whole game.

| Game | Engine | How far it got | What stopped it |
|---|---|---|---|
| Battle on Map demo (itch.io demo) | MZ | Title, intro cutscene (scripted camera, moving events), first battle started and won, event gone afterwards | Post-battle map, main menu, save/load and touch-only play not checked. Plugins `BgMap` and `ImprovedMenuTouchControl` need browser features this player does not emulate. The battle screen is the plain text style |
| Dragon Destiny | RM2000/2003 | The game's own title menu (picture based, key input) renders and moves, "Confirm" leads to its text pages | The first real map is black: the game needs the RM2000/2003 RTP (charsets such as `Future1`), which is not shipped with the game and not with this launcher |
| MicroQuest - Beneath Brimestone | XP | Title (JPEG picture), New Game starts the scripts | `Graphics/Windowskins/001-Blue01` is missing: needs the XP RTP, which is not bundled. Nothing further seen |
| LegalTruck | MV (`www/` layout, encrypted images) | Title with picture stack and tween, choice "Start", map change, parallax background, HUD pictures | Gameplay is mouse and plugin driven (`GALV_EventSpawner` fails on `overrideMimeType`), so nothing happens by keyboard after the first scene. Not played further |
| The Princess and the Rose Knight | VX (unencrypted) | Title, intro text, first map, the game's own pause menu (Items, Weapon Arts, Equipment, Options), walking | Battle, save and the rest of the story not played |
| Dreaming Mary | VX Ace (`Game.rgss3a`) | Archive read, title, intro dialogue (about twenty pages), first map, walking | Nothing further played. The game's text effects look wavy; unknown whether that is intended |

Defects found by these games and fixed in the integrated build (each is a general bug, not game specific):
RM2000/2003: event page conditions were never decoded; Show/Move Picture were not drawn (position, magnify, transparency); Key Input Processing never received keys and re-opened after delivery; Tint/Erase/Show Screen with wait never advanced.
MV/MZ: `www/` project layout not found; Control Variables script operands (`$gameMap.displayX()` etc.) and Get Game Data for characters; Set Event Location on other events; the autorun of a map reached by an event transfer never started; the screen was not lightened after a faded transfer; picture moves only ticked while no page ran; a message holding a choice swallowed the confirm key and never ran the chosen branch; parallax pictures were not painted; screen state changes (pictures, tone, fades) did not repaint.
XP/VX/VX Ace: built-in `RPG` module missing (all three), `Fiber` missing (VX Ace event interpreter), `Game.ini` library path with a backslash rejected, missing `rgss*.dll` aborted the launch, JPEG pictures, Marshal of binary data tagged as UTF-8 and of floats with mantissa bytes, `x = G.new if cond` and `a && b = c` parsing, windows start with a contents bitmap (VX/Ace), classes reopened with another superclass no longer abort the game.
Second round (rc.6, no RTP needed):
- MZ demo: the main menu opens, Save and Load write and restore slot 1 (party, gold, variables, pictures), and the on-screen pad confirms messages and drives the menu cursor, so touch-only play works. The menu is not tappable item by item; the pad moves the cursor.
- LegalTruck: `GALV_EventSpawner` now loads (the XHR stand-in has `overrideMimeType`/`setRequestHeader`). Its tap gameplay still does not work: the game reads `TouchInput.isPressed()`, `TouchInput.x/y` and `_hoverX/_hoverY` in script conditions and script lines, which the script reader does not know. Needs a real pointer state in the script facts.
- VX/VX Ace save and load: `Marshal.load(file)` read the whole rest of the file and decoded it as text, so a save with several `Marshal.dump(obj, file)` parts could never be loaded; `Dir.glob("Save*.rvdata2")` found nothing in the game folder, so the title never offered Continue. Both fixed (Rose Knight and Dreaming Mary save and load the whole game state through the games' own code). Rose Knight battle was not reached.
- Missing RTP: RM2000/2003 games without `FullPackageFlag=1` and XP/VX/Ace games with an RTP entry in `Game.ini` now ask for the RTP before starting; the runtimes read the unpacked RTP folder (`user://rtp/<key>`); starting without it shows a hint in the status line.

Third round (rc.7, tapping and the first RTP games):
- MV/MZ pointer: mouse and touch now reach the runtime. `TouchInput.x/y/_hoverX/_hoverY/isPressed()/isTriggered()/isCancelled()` read by Control Variables, conditions and script lines of the reader (not by the Jint plugin host); a script list such as `[TouchInput.x,TouchInput.y]` fills a variable that `$gameVariables.value(n)[i]` indexes. Title, menu and battle command lists are tappable per row, choices are buttons, a right click cancels, and a tap on the map walks the hero there by the shortest passable path (held pointer keeps walking). Checked: LegalTruck title tapped to start the game; map tap not checked on a free map.
- Parallel Process pages (trigger 4) were never run in a live game, only in tests. They run now, each with its own interpreter. LegalTruck's tutorial and its hover and click scripts run; the game itself (spawner, drag and drop of ingredients) was not played through.
- XP with the RTP (MicroQuest, xp_rtp104e.exe unpacked locally, not shipped): intro, town, throne room, mine, menu, save screen, saving and loading through the game's own screens work. Fixes: `File#mtime`, `Enumerable#grep`, RGSS text sized by cell height and measured without extra pixel per character (lines overflowed their windows), Arial-width Latin face (Liberation Sans, OFL).
- RTP folder `user://rtp/<key>` now counts as installed (it never did, so the dialog would have come back on every start).
- RM2000 RTP (`RTPE.EXE` as uploaded) is cut off: 416 of 524 files cannot be read, only Sound is whole. Dragon Destiny was therefore played without its RTP: title, intro pages and the pause menu work, maps that need RTP graphics stay black. Battle not reached.
- The "Download and unpack" path needs the network; here the proxy refused the host (403), and the dialog showed that as an error. The three Inno Setup RTPs (2000, XP, VX Ace) need `tools/innoextract`, which is not shipped, so that download cannot work on a user's device yet; the ZIP RTPs (2003, VX) can.

Known limit: games that need an RTP only run as far as their own files go; the RTPs are not bundled (licence).

## RTP import (rc.8)

Where an RTP cannot be downloaded on the device (the Inno Setup ones: RPG Maker 2000, XP, VX Ace need a tool that is not shipped), the dialog no longer offers a download. It offers "Import RTP folder or ZIP": pick an installed RTP folder, an unpacked installer, or a ZIP of it. The launcher looks up to five levels deep for the RTP folders (CharSet/ChipSet/Music/System, or Graphics/Audio) and copies them into the app's own data. Checked with the XP RTP as a folder and as a ZIP (MicroQuest starts and plays with it). In the app, tapping a spot on a free MZ map walks the player there (checked on the MZ demo); tapping menu rows, choices and battle commands is covered by unit tests only.

## RPG Maker 2000: common events and block ends (rc.10)

With the full official RPG Maker 2000 RTP (downloaded from the maker's own site, unpacked only, kept out of the repo and the packages) Dragon Destiny was played further and showed two core gaps, both fixed:

- Common events of the database were never read. Now they are: Call Common Event works, and automatic (trigger 3) and parallel (trigger 4) common events with their switch run in the scheduler.
- A block-end command (code 10) inside a branch ended the whole event. It now only closes the block; at the top level it still ends the event.

## RPG Maker 2000: Dragon Destiny plays from the title (rc.11)

The black screen after "Play the Regular Game" had four causes, all fixed in the core and none needing a forced switch:

- An event that teleports the hero went on running only if it stayed on the old map. Like RPG_RT, it now carries on after the map change (that is what turned switch 4 on).
- Move Event (11330) was not connected in the live runtime. Route commands with arguments (switch on/off, change graphic, sound) were read as separate commands; they now read their BER numbers.
- A message window was opened again every frame while an event waited on it, so it never closed.
- A parallel page waiting for a key could take the key away from an open message.

Played with the full RTP: title, intro on map 6, the first rooms, walking, the field menu, save and load (position restored), and a battle (attack, win, back to the map). The battle was started by the test probe, not by a random encounter, because the start room has none. Sound and the longer story were not played.
