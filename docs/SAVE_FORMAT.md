# Shared save format (`UniversalRPG.Core.GameSaveStore`)

One container for every engine (RM2000/2003, XP, VX, VX Ace, MV, MZ). Engine threads build on this; they do not invent their own file format or location.

## Where and what
- File: `{GameLibrary.SaveRoot}/{gameId}/slot{N}.urpgsave`, N = 1..99. App-owned directory; imported game directories are never written.
- `gameId = GameSaveStore.GameIdFor(engineId, title, identityKey)`: sanitized title + 12 hex chars of SHA-256(engine, identityKey). Use a content-based identity key (hash of the game's main data file) so a moved folder keeps its saves.
- Content: bounded (16 MiB), checksum-verified zlib stream (same primitives as `MzSaveStore.Zip/Unzip`) holding UTF-8 JSON:

```json
{"format":"urpg-save","envelope":1,"engine":"rm2k","schema":1,"title":"Chapter 1",
 "slot":3,"savedUtc":"2026-12-24T12:00:00.0000000Z","playSeconds":3600,"payload":{ ... }}
```

## Engine contract
1. **Save:** serialize *all* durable state into `payload` (a JSON object you own) and call `GameSaveStore.Save(saveRoot, gameId, new SaveEnvelope(engineId, schema, title, slot, DateTime.UtcNow, playSeconds, payloadJson), out problem)`. Engine ids: `rm2k`, `rgss-xp`, `rgss-vx`, `rgss-vxace`, `mv`, `mz`.
2. **Load:** `GameSaveStore.TryLoad(..., expectedEngineId, out envelope, out problem)` validates the container only. Your engine must then validate the payload (schema number, ranges, target map exists) **before** mutating live state, and refuse unknown/newer schemas with a message. A refused load leaves the running game untouched.
3. **Menus:** `GameSaveStore.List(saveRoot, gameId)` returns slot number, title, time and play time without payloads; show Continue only when a slot loads.
4. **Schema changes:** bump your `schema`, keep a reader for older ones, never reuse a number.

## Safety guarantees (tested in `TestGameSaveStore`)
Portable names only, no links, size bounds, atomic replace via unique temp file (a failed write keeps the previous save), junk/foreign/newer/corrupt files are refused with a reason, wrong-engine saves are refused.

## MV / MZ: engine-native files by design
MV and MZ keep the engine's own files (`file{N}.rmmzsave` / `.rvdata2`, zlib JSON, handled by the hardened `MzSaveStore`) inside the app-owned per-game directory `{SaveRoot}/{gameId}/`, because the game's own JavaScript (`StorageManager`) and original saves expect that shape. They are bounded, atomic and link-safe like the shared container, but are not `urpg-save` envelopes. The launcher treats both kinds uniformly through the per-game directory (`GameSaveStore.GameIdFor("mz"|"mv"|"rm2k", title, pathKey)`).

**Backup of MV/MZ saves:** `SaveBackup.ExportNative(saveDirectory, "MV"|"MZ", zip, out problem)` and `SaveBackup.ImportNative(zip, saveDirectory, generation, overwrite, out problem)`. Import validates every file (bounded zlib JSON, right generation, names `file1..file20` and `global` only) before writing, keeps existing files unless `overwrite`, and never replaces an existing `global` info file.

## Not part of this format
Original RPG Maker save files (`.lsd`, `.rvdata2`, `.rmmzsave`) are not read or written here. Importing them is a separate, explicit feature.
