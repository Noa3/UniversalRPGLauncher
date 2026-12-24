# Local Godot Editors

Godot 4.8 stable .NET editor package metadata is recorded here. Editor binaries themselves are intentionally excluded from repository/ZIP artifacts.

| Platform | Package | SHA-256 |
|---|---|---|
| Linux x86-64 | `Godot_v4.8-stable_mono_linux_x86_64.zip` | `f470bda737ca82c46049b8a94886f56242652b3d65e3dae40606a34a53d60324` |
| Windows x86-64 | `Godot_v4.8-stable_mono_win64.zip` | `b541d52f0da14d4e568d1bea2a60f3d3d35fd3598d9ccf18c831ba5b276dadf6` (computed from the download on 2026-12-24; verify against the official release page) |

Expected optional local paths:

```text
tools/godot/editors/4.8/linux-x86_64/
tools/godot/editors/4.8/windows-x86_64/
```

Editor binaries are ignored by Git. Download sources:

- <https://github.com/godotengine/godot-builds/releases/tag/4.8-stable>
- <https://godotengine.org/download/archive/4.8-stable/>

The .NET editor requires a separate 64-bit **.NET 10** SDK. The canonical application/runtime is pure C#/.NET. Use the .NET editor for import, runtime, and headless test validation.
