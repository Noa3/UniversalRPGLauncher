# RGSS on the managed Ruby VM (XP, VX, VX Ace)

Status: implemented and tested with **own synthetic games**; **not yet verified against real commercial or demo games** (none were available, see "Not verified").

## Why a new Ruby core, and why not mruby
The earlier interpreter (`src/ruby/RubyInterpreter.cs`, removed in the integration of M5-M8) deviated from real Ruby in roughly 116 of 200 measured idioms and could not carry real RGSS scripts. A new managed Ruby VM lives in `src/rubyvm` (namespace `UniversalRPG.RubyVm`). It was written for this project; no GPL code (EasyRPG Player, mkxp) was used.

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

## Not verified
See [RGSS_APPROXIMATIONS.md](RGSS_APPROXIMATIONS.md) for the maintained list (windowskin and autotile checks against public descriptions, XP skin layout, fonts, audio formats, MIDI not supported). No third-party game could be run; the fixture game (`tests/rgss_fixtures/mini_game.rb`) is own code covering title, map with tilemap, hero sprite, save and continue on all three generations.

## Text and audio
- Text: `app/ui/RgssGodotText.cs` rasterises through Godot's text server (game `Fonts` folder first, bundled Noto Sans CJK SC otherwise); `BuiltinTextRenderer` is the fallback without a text server.
- Audio: `RgssAudioMixer` (file lookup, format detection, volume/pitch/loop/fade/ME ducking) drives `RgssAudioOutput` (Godot players); the window attaches it with `RgssVmRuntime.AttachAudio`.
