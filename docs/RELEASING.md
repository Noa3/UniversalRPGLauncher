# Releasing UniversalRPG

Distribution is GitHub only: Releases (archives + `SHA256SUMS.txt`) and a GitHub Pages site (`site/`). iOS is out of scope. Actions minutes may be unavailable, so everything can be built locally.

## Platforms and artifacts

| Platform | Artifact | Notes |
|---|---|---|
| Windows x86-64 | `UniversalRPG-<v>-windows-x86_64.zip` | exe + pck + `data_*` folder. Not code-signed: SmartScreen warns once ("More info" -> "Run anyway"). |
| Linux x86-64 | `UniversalRPG-<v>-linux-x86_64.tar.gz` | self-contained .NET; script runs a headless smoke test. |
| macOS | `UniversalRPG-<v>-macos-universal.zip` | not notarized: after unzipping run `xattr -dr com.apple.quarantine UniversalRPG.app` or right-click -> Open. |
| Android | `UniversalRPG-<v>-android-arm64.apk` | arm64-v8a, minSdk 24, targetSdk 36, signed (own key if provided, otherwise a one-time key, see below), no permissions. |

Code signing for Windows and notarization for macOS need paid certificates and are intentionally not part of 1.0. Integrity is covered by `SHA256SUMS.txt` and, for CI builds, GitHub build-provenance attestations (`gh attestation verify <file> -R Noa3/UniversalRPGLauncher`).

## Local build (no CI)

One-time setup on Linux:

1. .NET 10 SDK, JDK 17+, `zip`.
2. Godot 4.8 .NET editor into `tools/godot/editors/4.8/linux-x86_64/` and the mono export templates into `~/.local/share/godot/export_templates/4.8.stable.mono/` (SHA-512 from `SHA512-SUMS.txt` of the 4.8-stable release; the editor SHA-256 is in `tools/godot/README.md`).
3. Android only: SDK with `platform-tools`, `build-tools;36.1.0`, `platforms;android-36` (`sdkmanager`), `export ANDROID_HOME=...`.
4. Android signing key (**optional**; without it the script signs with a one-time key, see "Android signing"). To use your own, create it once and **keep it outside the repository** (back it up; losing it means users cannot update):
   ```bash
   keytool -genkeypair -keystore ~/universalrpg-release.keystore -alias universalrpg \
     -keyalg RSA -keysize 4096 -validity 10000
   export GODOT_ANDROID_KEYSTORE_RELEASE_PATH=~/universalrpg-release.keystore
   export GODOT_ANDROID_KEYSTORE_RELEASE_USER=universalrpg
   export GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD=...   # never commit
   ```

Build:

```bash
VERSION=0.2.0 scripts/package.sh all          # or: linux windows macos android
SKIP_VALIDATE=1 scripts/package.sh linux      # skip the validation suite
```

Output is in `build/dist/`. `scripts/package.sh` temporarily writes the version into `export_presets.cfg` and restores the file afterwards.

## Release checklist

1. All claimed engines meet their acceptance game; otherwise `README.md` / `docs/PROJECT_STATUS.md` / the site label them "detection only".
2. Update `VERSION` (semantic versioning: `MAJOR.MINOR.PATCH`; pre-releases `-rc.1`) and the compatibility list; Android `versionCode` is derived (`MAJOR*1000000 + MINOR*1000 + PATCH`).
3. `scripts/validate.sh` green.
4. `scripts/package.sh all`; check `SHA256SUMS.txt`.
5. Test on clean machines: unzip, start, import a game, quit (Windows, Linux, macOS, one low-end Android phone, one tablet). Not yet done: needs real devices.
6. Tag `vX.Y.Z` and push. The `Release` workflow builds and creates a **draft** release; locally, `gh release create vX.Y.Z build/dist/* --draft --generate-notes`. Review the draft, then publish by hand.
7. Pages: enable once under Settings -> Pages -> Source "GitHub Actions"; the `Pages` workflow deploys `site/` on changes to `main`.

## Android signing

An APK must be signed to be installable. The project has no permanent key (owner decision 2026-12-24), so `scripts/package.sh android` and the Release workflow generate a **one-time key** for every build when no key is configured. Consequences:

- A build signed with a different key cannot be installed over an older one. Users must **uninstall the old version first, which deletes the app's data**: export saves (backup/export feature) before updating. This is stated in the release notes (`docs/RELEASE_NOTES_FOOTER.md`).
- Signature identity says nothing about the publisher; verify downloads with `SHA256SUMS.txt` / attestations.
- To get seamless updates later, create a permanent key as in step 4 and set the secrets below; all later releases must then use that same key.

## Repository secrets for the Release workflow (optional)

`ANDROID_KEYSTORE_BASE64` (`base64 -w0 keystore`), `ANDROID_KEY_ALIAS`, `ANDROID_KEYSTORE_PASSWORD`. The key and key alias password must be equal to the store password (the Godot variables take one password).

## Known limits

- Godot's C#/.NET Android export is marked experimental by Godot.
- `export_presets.cfg` still contains the untouched iOS preset; it is not built.
- CI packaging is written but unrun until Actions minutes are available.
