# UniversalRPG — Production Plan (draft for owner review)

> Drafted 2026-12-24. Scope: everything still missing before UniversalRPG can be called production ready.
> Owner guidance: no strict priorities; the release bar is **safe to run** and **usable by players**.
> This plan does not replace `KANBAN.md` (work queue) or `execplan/production-readiness.md` (acceptance gates). It groups them into milestones.

## 0. Where the project stands (from README, ROADMAP, PROJECT_STATUS, execplan)

- Godot **.NET** project in `project/`, pinned to Godot 4.7.2 / `net8.0`. Large automated suite (~3000 tests, headless runner, `scripts/validate.sh`).
- Working: game library and folder scan, bounded ZIP inspection, engine detection (RM95, 2000/2003, XP, VX, VX Ace, MV, MZ, WOLF, Unite), persistence, 7 UI languages, hardened save store.
- Partial: RM2000/2003 runtime (LCF parsing, events, rendering slices), RGSS (XP/VX/VX Ace) host with Ruby layer, MV/MZ runtime with Jint.
- **Not playable end to end yet for any engine.** Save UI, battles, menus, audio and plugin/script coverage are incomplete (see `execplan/production-readiness.md`).
- Release gaps not tracked as milestones elsewhere: Godot 4.8 / .NET 10 migration, Android storage import, signed packages, crash reporting, CI beyond one Linux job, no top-level `LICENSE` file, no release-tested exports.

## Milestones

Each milestone ends with: build + canonical `scripts/validate.sh` green, new tests observed RED then GREEN, README/PROJECT_STATUS claims updated to match reality (never advertise unsupported behaviour).

### M1 — Toolchain: Godot 4.8 + .NET 10
Godot 4.8 stable shipped 2026-12-10 and requires .NET 10 for C#.
- `Godot.NET.Sdk/4.8.x`, `TargetFramework net10.0` (project and `tools/save-store-concurrency`), update `scripts/*.sh`, `tools/godot/README.md` (new SHA-256 values), `.github/workflows/validate.yml`, `AGENTS.md` pin, docs.
- Re-run full suite; fix API changes and the existing 148 build warnings (treat new warnings as errors afterwards).
- Re-validate export templates for all five platforms.
- Exit: suite green on Windows and Linux CI, rendered OpenGL probes unchanged.
- **Measured 2026-12-24 (Linux, headless):** build 0 errors / 148 warnings; 393 suites run. The same 64 suites fail on 4.7.2 + net8.0 (baseline `origin/main`) and on 4.8 + net10.0, so the upgrade introduces no regression. The 64 failures need real games at hard-coded Windows paths (`E:/RPGMakerGames`, `D:/Itch/...`) and are tracked in M2 (make the suite hermetic with redistributable fixtures, or skip with an explicit named reason instead of failing).

### M2 — Engineering baseline (CI, quality, legal)
- CI matrix: Linux + Windows validation, build artifacts per PR, cached Godot/.NET.
- Add a root `LICENSE` and finish `THIRD_PARTY_LICENSES.md` (Jint, fonts, fixtures); confirm no Enterbrain/Kadokawa code or assets are bundled.
- **Done (PR 2):** `scripts/validate.sh` is hermetic. 162 suites that read local commercial games (`E:/`, `D:/`) carry `[RequiresExternalPaths]` and are reported as `SKIPPED <suite>: needs <path>` when the game is absent; repository sources are read via `TestBase.ProjectDir`. Result on Linux: 2559 tests pass, exit 0. Follow-up: replace skipped suites with legal fixtures (EasyRPG TestGame, redistributable demos) so CI covers them.
- **Done (PR 2):** two real Linux/Android bugs found this way: RTP assets were not found when the file-name case differed (case-sensitive file systems), and the RTP checker had no search location outside Windows (now also `<LocalAppData>/UniversalRPG/RTP/<name>`).
- Still open: Windows CI job (needs the Godot Windows .NET editor) and the EasyRPG provenance review: `LICENSE` (MIT + AI use restriction, owner's choice) is added, but it is only valid if no GPL-3.0 EasyRPG Player code was taken over (240 reference comments found, none marks verbatim copying; needs a human comparison).
- Fuzz harnesses for every binary parser (LCF, PNG, archives) with copyright-free corpora, run in CI.
- **Done (PR 2):** Godot file logging enabled on desktop and mobile (`user://logs/`, 5 files kept) so players can attach a log. Still open: a visible "copy report" action in the UI.
- Crash/diagnostic log in app-owned storage with a player-visible "copy report" action; no telemetry without explicit opt-in.

### M3 — Security closure (imported games are untrusted)
Close the open items in `docs/IMPORT_SECURITY.md` and PROJECT_STATUS risks:
- Safe archive import: staging directory, path/collision/expansion limits, atomic registration.
- **Done (PR 2):** `SafeArchiveExtractor` plus launcher "Import ZIP" button (localized, app-owned import directory, cleanup on failure).
- **Done (PR 2):** Jint sandbox recursion limit (500). Before, a plugin with runaway recursion crashed the whole app by native stack overflow (reproduced). New hermetic suite `TestMzSandboxLimits` (no host APIs reachable, inert browser stubs, recursion stopped, normal depth 300 still works). - **Done (PR 2):** Ruby (RGSS) interpreter: runaway recursion through methods, procs and other paths overflowed the native stack and killed the app (reproduced); `Evaluate` now checks `TryEnsureSufficientExecutionStack` and calls are capped at 400 levels, both raising Ruby `SystemStackError`. New suite `TestRubyScriptLimits`. The existing 2M step limit already stops endless loops. **Measured (2026-12-24, Linux):** Ruby string doubling previously grew past 3 GiB RSS until killed; now `NoMemoryError` after ~0.1 s (32 MiB string cap) and a managed-heap check every 4096 steps (1.5 GiB). A runaway Ruby array loop stops at the 2M-step limit after ~3 s at ~760 MiB. Jint: array growth stops in <1 s at ~700 MiB (768 MiB limit), string doubling in ~14 ms. Both covered by tests. Still not measured: the wall-clock cost of the full 50M-statement Jint budget on slow Android hardware.
- Script sandboxes (Ruby layer, Jint): capability policy, instruction/memory/recursion limits, watchdog, no host file/network/process access; documented per-game opt-ins.
- Race-free file confinement (hard links, concurrent replacement) beyond static path checks.
- Independent security review of the import path and VMs before M9.

### M4 — Persistence and player-facing save/load
**Status:** shared container `GameSaveStore`, `SaveBackup` (export/import), RM2K payload on the container, per-game save directories via `GameIdFor` (docs/SAVE_FORMAT.md). MV/MZ intentionally keep engine-native save files. Note: MZ already writes all ten engine entries (screen, timer, actors, party included), so the older execplan wording about four missing entries is stale. Open: complete RM2K durable state (see K-PROD-SAVE-STATE, in the M5 thread), RGSS payloads (XP/VX/VX Ace thread), launcher UI to list/export/import saves per game (launcher thread), content-hash identity key.
(`K-PROD-SAVE-STATE`, `K-PROD-SAVE-UI`)
- Complete durable state (screen, timers, actors, party, pictures, vehicles) with refusal of malformed saves before touching live state.
- Managed per-game save directory; original saves never overwritten; Continue only for loadable slots.
- Save backup/export/import and conflict-safe device transfer.

### M5 — RM2000/2003 playable end to end
(`K-PROD-RM2K-RUNTIME`)
LMT/LDB/LMU full decoding, map and character rendering, event interpreter parity, messages and windows, menus, inventory, battles, audio, transitions, save/load. Acceptance: two or more legally redistributable real games played start to finish, with golden-image and event-trace tests.

### M6 — RGSS: XP, VX, VX Ace (three separate targets)
(`K-PROD-XP-RUNTIME`, `K-PROD-VX-RUNTIME`, `K-PROD-VXACE-RUNTIME`; see `execplan/rgss-frame-presentation.md`)
Continuous frame scheduling, rendered pixels, input, audio and saves; the standard scripts and Win32API surface that games actually use. Each engine has its own acceptance game and boundary list.

**Status (24.12.2026):** implemented on a new managed Ruby VM with its own RGSS layer, see `docs/RGSS_VM.md` (mruby decision, limits, saves in the shared container). Own fixture games run title, map, save and continue on XP, VX and VX Ace. **Open:** verification against real games (Window/Tilemap layouts are from memory), real font text, audio output, removal of the old interpreter and runtimes after the switchover.

### M7 — MV / MZ
(`K-PROD-MVMZ-RUNTIME`)
Rendering, audio, battle, plugin API surface inside the Jint sandbox, plugin compatibility profiles, durable state and save UI. Document unsupported plugins instead of silently failing.

### M8 — Player experience (usable and accessible)
(`K-PROD-GUI`)
- Launcher: finish search/sort/cover/favorites/play time, first-run guidance, clear errors with next steps, localized in all 7 languages.
- In-game UI: keyboard, mouse, controller and touch navigation; configurable virtual gamepad; scaling modes; pause/settings overlay; audio volume.
- Accessibility: focus visibility, text scaling, contrast, remappable input.
- Performance budgets on low-end Android (frame time, memory, load time).

### M9 — Platform release engineering
- **Android:** Storage Access Framework import (scoped storage), permissions review, keystore signing, AAB/APK, target SDK compliance, device test matrix (low/mid/high, phone and tablet).
- **Windows / Linux / macOS:** installers or archives, code signing/notarization, update story, first-run test on clean machines.
- **iOS:** document-picker import, signing and provisioning; decide whether iOS ships in 1.0 (App Store policy on script engines needs review).
- Release candidate checklist, versioning, changelog, privacy statement.

### M10 — Compatibility hardening and launch
- Compatibility database from real-game testing; known-issue list shown to players.
- Beta with external testers; triage; regression suite growth.
- 1.0 criteria: every claimed engine has a verified complete-gameplay path, all M3 items closed, signed artifacts on every claimed platform.

## Owner decisions (2026-12-24)
- **iOS is out of scope** (not a priority, not required). The iOS export preset stays untouched; M9 covers Android, Windows, Linux, macOS.
- **No mandatory engines.** Everything achievable is welcome; the bar is "runs safely and is usable". Milestone order M5 -> M6 -> M7 stays, and any engine that does not meet its acceptance game is shipped as "detection only" and labelled as such.
- **Distribution is GitHub only:** GitHub Releases (signed/checksummed artifacts, release notes from the changelog) and, optionally, a **GitHub Pages** site (project page, download links, compatibility list, docs). Add this as M9b: release workflow on tags, Pages deployment from `docs/`, no store submissions.
- **No test games on hand.** Candidates to research for legal use as fixtures (license must be verified per title before anything is committed):
  - EasyRPG TestGame (already pinned as fixture for RM2000/2003).
  - Official sample games published by RPG Maker Web (check their terms: usually allowed for testing, not for redistribution in the repo; download in CI/at test time instead of committing).
  - itch.io games tagged RPG Maker with MIT/CC licences.
  Rule: never commit third-party game assets unless the licence explicitly allows redistribution; otherwise tests download on demand and skip with a named reason when absent.

- **Pages:** documentation, downloads and compatibility list only; no web demo.
- **Android (recommendation accepted):** arm64-v8a only, minimum API 24 (Android 7.0, Godot's floor), target the current stable API level, signed APK attached to GitHub Releases, import through the Storage Access Framework. Test matrix: one low-end and one current phone plus one tablet.

## Remaining open questions
None blocking. Next step on approval: M2 (hermetic tests, CI matrix, LICENSE).
