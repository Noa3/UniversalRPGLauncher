# Third Party Licenses

> **Last Updated:** 2026-08-20

This document tracks all third-party components used in UniversalRPG.

## Current Third-Party Components

### Noto Sans CJK SC

- **Component:** `assets/fonts/NotoSansCJKsc-Regular.otf`
- **Also used for:** text drawn by RPG Maker XP/VX/VX Ace games when the game ships no font of its own (`app/ui/RgssGodotText.cs`).
- **Purpose:** Bundled Latin, Japanese, Korean, and Simplified Chinese UI glyph coverage
- **Source:** [notofonts/noto-cjk](https://github.com/notofonts/noto-cjk)
- **License:** SIL Open Font License 1.1
- **License text:** [`assets/fonts/OFL.txt`](assets/fonts/OFL.txt)

## Planned Third-Party Components

The following components are **planned** but not yet included:

### Ruby VM (for RGSS support)

- **Component:** own managed Ruby VM in `project/src/rubyvm` (no third-party Ruby code; mruby was evaluated and rejected, see `docs/RGSS_VM.md`).
- **License:** the project's own license.

### MeltySynth (MIDI synthesizer)

- **Component:** NuGet package `MeltySynth` 2.4.1, used by `project/src/audio/MidiSynthHost.cs` to play MIDI files for every engine.
- **Author:** Nobuaki Tanaka
- **Source:** [github.com/sinshu/meltysynth](https://github.com/sinshu/meltysynth)
- **License:** MIT (the package's `LICENSE.txt` also carries the MIT notice of the C# Synth project it builds on, Copyright (C) 2014 Alex Veltsistas, and of the SoundFont code it used)

### FluidR3 GM SoundFont (reduced)

- **Component:** `assets/soundfonts/FluidR3_GM_reduced.sf2` (about 31 MB), the instrument sounds for MIDI playback.
- **Author:** Frank Wen (Fluid R3, Copyright 2000-2002, 2008)
- **Source:** Debian/Ubuntu package `fluid-soundfont-gm` 3.1-5.3 (upstream: musescore.org fluid-soundfont)
- **License:** MIT, released by the author ("I hereby release Fluid under the MIT license"); text in [`assets/soundfonts/LICENSE-FluidR3.txt`](project/assets/soundfonts/LICENSE-FluidR3.txt)
- **Modified:** only General MIDI bank 0 and the standard drum kit, stereo pairs merged to mono, resampled to 8-12 kHz, unlooped tails shortened. A SoundFont the player puts into `user://soundfonts` (or `URPG_SOUNDFONT`) is used instead.

### JavaScript Engine (for MV/MZ support)

**Candidates:**
- **QuickJS** — MIT License
  - Small footprint (~300KB)
  - Good ES2020 support
  - [https://bellard.org/quickjs/](https://bellard.org/quickjs/)

- **Duktape** — MIT License
  - Very small footprint
  - Good embeddability
  - [https://duktape.org/](https://duktape.org/)

- **V8** — BSD-style
  - Full Chrome V8 engine
  - Largest footprint, best compatibility
  - [https://v8.dev/](https://v8.dev/)

**Decision pending:** Will be evaluated based on MV/MZ compatibility requirements.

### PE Parser (for native DLL inspection)

**Candidates:**
- **libpe-parse** — MIT License
  - C++ PE format parser
  - [https://github.com/avast/libpe-parse](https://github.com/avast/libpe-parse)

- **pe-parse** — BSD License
  - C++ PE parser with Python bindings
  - [https://github.com/avast/pe-parse](https://github.com/avast/pe-parse)

**Decision pending:** Will be evaluated based on Win32 API compatibility requirements.

## Licensing Principles

1. **Prefer MIT/Apache 2.0/BSD** licensed libraries
2. **Avoid copyleft licenses** (GPL, AGPL) unless absolutely necessary
3. **Never bundle** proprietary RPG Maker code or RTP assets
4. **Document** all third-party components with license text
5. **Attribute** all third-party contributors

## Adding New Dependencies

Before adding any third-party dependency:

1. Evaluate license compatibility
2. Assess footprint impact
3. Consider self-implementation alternatives
4. Document in this file
5. Include license text in repository

## RPG Maker Engine & RTP

**Not included.** UniversalRPG implements RPG Maker behavior independently.

- No proprietary RPG Maker engine code
- No original runtime binaries
- No RTP assets
- Users must provide their own legally obtained games and RTP

## liblcf (data format descriptions)

Field ids, defaults and enum values of the RPG Maker 2000/2003 formats come from the liblcf CSV descriptions
(<https://github.com/EasyRPG/liblcf>, commit 2df84eb9dc9ce239dc0627763f7e4c92e9a2aabb). See `docs/EASYRPG_PROVENANCE.md`.

> Copyright (c) 2014-2026 liblcf authors
>
> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
> documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
> rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
> persons to whom the Software is furnished to do so, subject to the following conditions: The above copyright notice
> and this permission notice shall be included in all copies or substantial portions of the Software.
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
> WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
> COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
> OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
