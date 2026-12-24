# RGSS on the managed Ruby VM (XP, VX, VX Ace)

Status: implemented and tested with **own synthetic games**; **not yet verified against real commercial or demo games** (none were available, see "Not verified").

## Why a new Ruby core, and why not mruby
The earlier interpreter (`src/ruby/RubyInterpreter.cs`) deviated from real Ruby in roughly 116 of 200 measured idioms and could not carry real RGSS scripts. A new managed Ruby VM lives in `src/rubyvm` (namespace `UniversalRPG.RubyVm`). It was written for this project; no GPL code (EasyRPG Player, mkxp) was used.

**mruby was considered and rejected:**
- It needs a native build per platform (Windows, Linux, macOS, Android arm64) loaded through GDExtension, which adds a native binary to every release artifact.
- It has no `Marshal`, and RGSS save files and the whole `Data/*.rxdata|rvdata|rvdata2` set are Ruby Marshal 4.8.
- Its `Regexp` is limited, and sandboxing (memory, steps, host access) is harder than in managed code.

The managed VM needs no native binary, ships with the .NET build, and enforces limits in-process.

## Safety limits (same guarantees as the M3 interpreter limits)
- Step limit per frame (`RgssVmRuntime.StepsPerFrame`) stops endless loops; cancellation on stop.
- Recursion depth plus a native stack check end infinite recursion as `SystemStackError`.
- Strings are capped at 32 Mi chars and the managed heap is checked regularly; both end as `NoMemoryError`.
- Backtick, `system`, `open` raise `SecurityError`; `load` raises `LoadError`. A native crash inside a built-in is turned into a Ruby error.
- Scripts reach files only through `RgssFileSystem`: case-insensitive, no absolute paths, no `..`, no symlinks. Reads see save store, game folder, `.rgssad/.rgss2a/.rgss3a` archive and optional RTP folders. **Writes only reach the save store.**
- Tests: `TestRubyVm` (cases compared line by line with real Ruby 3.3.6 output in `tests/rubyvm_cases`, plus the limits), `TestRgssVmRuntime`, `TestRgssVmLayer`.

## Layout
- `src/rubyvm`: lexer, parser, tree interpreter, core/numeric/string/collection/misc libraries, Marshal 4.8 reader/writer (including `_dump`/`marshal_dump`), Time, Set, Enumerator.
- `src/rgssvm`: `RgssBinder` defines Color, Tone, Rect, Table, Font, Bitmap, Viewport, Sprite, Plane, Window, Tilemap, Graphics, Input, Audio, `File`/`Dir`/`FileTest`, `load_data`/`save_data`, `rgss_main`, `Win32API` stub. `RgssCompositor` draws a frame in z order; `RgssWorld` holds one game's state.
- `src/plugins/RgssVmRuntime.cs`: runs the game's scripts on a worker thread with a large stack; each `Update` lets the game run to its next `Graphics.update`. XP runs at 40 fps, VX/Ace at 60.
- Generation differences: screen size (XP 640x480, VX/Ace 544x416), default fonts, Window and Tilemap layout and autotile tables, `Fixnum`/`Bignum`, `RUBY_VERSION` (1.8.1 vs 1.9.2), `RGSS_VERSION`, `Graphics.resize_screen` (Ace), `Hangup` (XP) vs `RGSSReset`.

## Saves (M4 container)
Everything a game writes (its own `Save1.rxdata`, `Save1.rvdata2`, ...) is stored in the shared `GameSaveStore` container: engine ids `rgss-xp`, `rgss-vx`, `rgss-vxace`, payload schema 1, `{"files":{"Save1.rxdata":"<base64>"}}`, container slot 1 per game, game id from title plus a hash of the game's script file. The game keeps managing its own slots exactly as in its folder. Limits: 256 files, 4 MiB per file, 8 MiB total. A corrupt or newer container is reported (`RgssVmRuntime.SaveProblem`) and the game starts with no saved files. Importing original save files is not part of this.

## Not verified (read before claiming "XP/VX/VX Ace work")
- **Window and Tilemap pixel layouts** (skin regions, cursor, arrows, pause icon, autotile pattern tables) were implemented from memory of the formats and are **not verified against a real game**. A wrong layout would look wrong, not crash.
- **Text** uses a built-in 5x8 pixel font behind `IRgssTextRenderer`; wide characters are drawn as boxes. A renderer with real fonts (Godot TextServer) is the next step for readable text.
- **Audio** is forwarded to `IRgssAudio`; the default is a null sink. No sound plays yet.
- **Ruby 1.8 specifics for XP** are only partly covered (`Fixnum`, `RUBY_VERSION`); behaviour differences such as `String#[]` returning an integer are not emulated.
- Scripts are decoded as UTF-8; Shift-JIS script sources would need a code page.
- No third-party demo game could be run (the sandbox blocks the usual download sites and no licence-clear demo was at hand). The fixture game (`tests/rgss_fixtures/mini_game.rb`) is own code: title, map with tilemap, hero sprite, save, continue, on all three generations.
