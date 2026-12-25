# RGSS (XP, VX, VX Ace): open approximations

What the RGSS layer does differently from, or without checking against, the original engines. Kept separate from the RM2000/2003 list. Update this file whenever one of these is fixed or a new one appears.

## Checked against public descriptions (24.12.2026)
Sources: [RPG Maker Web "What makes up a windowskin" / rpgmaker.net "Window skins dissected"](https://www.rpgmaker.net/articles/2751), [rpgmaker.net "Slip into Ruby, part 15"](https://www.rpgmaker.net/articles/1363), the [RGSS reference manual (Window, Tilemap, Audio)](https://enls.gitbook.io/rgss-reference-manual/).
- VX/VX Ace windowskin (128x128): four 64x64 quarters. Background top left (stretched), tiled overlay bottom left, frame top right, cursor at the top left of the bottom right quarter (2 px edges), pause sign (four frames) at the top right of that quarter, 8x4 text colour squares of 8x8 at (64,96). Margin 2 px, padding 12 (Ace) / 16 (VX). **Matches the code.**
- Arrows lie in the centre of the frame section. **Fixed:** up and down were 8 px too far left; they now come from (88,16) and (88,40), left and right from (80,24) and (104,24). Covered by a test.
- Tilemap z-order for XP (priority 0 at z 0, priority 1 at the top row z 64, +32 per priority and per row): **matches the code.**
- Audio: `bgm_play/bgs_play/me_play/se_play(name, volume, pitch)`, extension optional, RTP search, `*_fade(ms)`, repeated identical SE are not filtered here.

## Still unverified or approximate
- **XP windowskin layout.** The code uses the VX frame/cursor offsets for XP too, with the whole 128x128 skin as the background. No public description of the XP skin regions could be found; real XP skins may be drawn wrongly (frame, cursor and pause positions).
- **Autotile tables.** The XP 48-pattern table and the VX/Ace floor, wall and waterfall tables are the widely circulated ones, entered from memory; no public page with the table could be reached to compare line by line. A wrong entry draws one tile variant wrongly.
- **Window details:** cursor pulse timing, pause frame rate (8 frames per image), opening animation (VX/Ace `openness`) and the exact tint maths are approximations.
- **Text.** Real fonts through Godot's text server, from the game's `Fonts` folder (file name = font name) else the bundled Noto Sans CJK SC (SIL OFL 1.1, Latin with umlauts and Japanese; Korean and some rare glyphs fall back to a gap). Windows system fonts such as MS Gothic are not read, so glyph shapes and metrics differ from the original; text is squeezed horizontally to fit like the original but kerning and exact line height are not identical.
- **Audio.** OGG, WAV (8/16 bit PCM) and MP3 play with volume, pitch, loop, fade and BGM pausing during ME. **MIDI** plays through the shared MeltySynth player (`src/audio/MidiSynthHost.cs`, `app/ui/MidiVoice.cs`) but through a bundled reduced FluidR3 SoundFont (MIT, about 31 MB, mono, 8-12 kHz so it sounds duller than the full font); a `.sf2` in `user://soundfonts` or `URPG_SOUNDFONT` replaces it. MIDI timbre differs from the original Windows synthesizer. Only the standard drum kit is included; other kits and bank variations fall back to bank 0. **WMA is not supported** and stays silent. BGM loop points stored in tags are ignored (the whole file loops). No SE de-duplication; at most 8 SEs at once. Pitch changes speed as well (as in the original).
- **Ruby 1.8 behaviour** for XP is only partly emulated (constants, version string).
- **Scripts** are decoded as UTF-8 (Shift-JIS scripts would show wrong characters in strings).
- **Not run against any real game.** Only own fixture games and unit tests.
