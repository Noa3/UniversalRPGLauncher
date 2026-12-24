# Tests removed with the old Ruby interpreter (integration PR, 2026-12-24)

The old line-by-line Ruby interpreter (`src/ruby`), the XP/VX/VX Ace runtimes built on it (`Xp/Vx/VxAceEngineRuntime`, `RgssScriptRunner`,
`RgssLaufzeit`, `RgssDatenHost`, `RgssGrafikHost` ...) and the Ruby source snippets that served them were deleted because
`RgssVmRuntime` (managed Ruby VM, `src/rubyvm`, `src/rgssvm`) replaced them and nothing referenced them any more.
108 test files with about 780 tests went with them. What they covered and where it lives now:

| Removed | Tests | Now covered by |
|---|---|---|
| `test_ruby_*` (language semantics of the old interpreter, lexer, parser, values) | ~620 | `TestRubyVm`: every case in `tests/rubyvm_cases` is compared line by line with real Ruby 3.3 output; the old interpreter deviated from Ruby in about 116 of 200 idioms, so its expectations were partly wrong |
| `test_ruby_script_limits` (endless loop, recursion, string doubling, many objects) | 6 | `TestRubyVm` limit tests (same cases, plus Proc/method_missing recursion, huge arrays, host access, cancellation) |
| `test_rgss_data_paths` (sibling-prefix traversal, malformed paths, directory links, extensions) | 4 | **ported** to `TestRgssFilesSafety` (new) and `Test_GameCannotReadOutsideItsFolder` |
| `test_rgss_png_decoding`, `test_rgss_bitmap_files` (PNG filters, indexed depths, broken PNGs, size/cancellation limits) | 7 | **ported** to `TestRgssBitmapFiles` (new, direct on `RgssPngImage`); loader/cache tests belonged to the deleted bitmap store |
| `test_mz_rgba_pixels` | 2 | restored unchanged (it only borrowed the PNG helper) |
| `test_rgss_input`, `test_rgss_frame_*`, `test_rgss_resumable_scene`, `test_rgss_sprite_*`, `test_rgss_world`, `test_rgss_game_map_world`, `test_rgss_vx_*`, `test_rgss_setup_*`, `test_rgss_runtime_*` (old runtime, frames, scenes, sprites, map worlds) | ~100 | `TestRgssVmRuntime` (all three generations: input, frames, script errors, endless loop, save/continue, save container), `TestRgssVmLayer` (bitmap, window, tilemap, plane, z-order, transitions, fonts), plus the end-to-end run in `scripts/engine_flow.sh` |
| `test_real_xp_*`, `test_real_vx*_engine_scripts`, `test_rgss_vx_scripts` | ~20 | These needed real games and were skipped on this machine anyway. **No longer present:** running real XP/VX scripts. This stays unverified until real games are available |
| `RgssViewRenderSmoke` acceptance scene | 1 | `scripts/engine_flow.sh` |

Not lost: save format and Marshal reading (`test_marshal_reader`, `test_real_xp_data`), archive reading (`TestRgssArchive`), audio (`TestRgssAudio`).
