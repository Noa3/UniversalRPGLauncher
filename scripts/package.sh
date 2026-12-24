#!/usr/bin/env bash
# Baut die Release-Pakete lokal (ohne CI):
#   scripts/package.sh [linux] [windows] [macos] [android] [all]
# Ergebnis: build/dist/UniversalRPG-<version>-<plattform>.<zip|tar.gz|apk>
# plus build/dist/SHA256SUMS.txt. Details: docs/RELEASING.md.
#
# Umgebung:
#   GODOT_BIN        Godot-4.8-.NET-Editor (sonst tools/godot/editors/4.8/...)
#   VERSION          z. B. 0.2.0 (sonst Datei VERSION, sonst git describe)
#   SKIP_VALIDATE=1  scripts/validate.sh nicht vorher laufen lassen
#   Android: ANDROID_HOME (SDK) und JAVA_HOME; Signierung nur ueber
#     GODOT_ANDROID_KEYSTORE_RELEASE_PATH / _USER / _PASSWORD.
#     Ohne diese Variablen wird ein Einmal-Schluessel erzeugt.
#     Schluessel liegen NIE im Repository.
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT_DIR="$ROOT_DIR/project"
BUILD_DIR="$ROOT_DIR/build"
DIST_DIR="$BUILD_DIR/dist"
PRESETS="$PROJECT_DIR/export_presets.cfg"

targets=("$@")
[[ ${#targets[@]} -eq 0 || " ${targets[*]} " == *" all "* ]] && targets=(linux windows macos android)
for t in "${targets[@]}"; do
  case "$t" in linux|windows|macos|android) ;; *) echo "Unbekanntes Ziel: $t" >&2; exit 2;; esac
done

if [[ -z "${VERSION:-}" ]]; then
  if [[ -f "$ROOT_DIR/VERSION" ]]; then VERSION="$(tr -d '[:space:]' < "$ROOT_DIR/VERSION")"
  else VERSION="$(git -C "$ROOT_DIR" describe --tags --always 2>/dev/null || echo 0.0.0)"; fi
fi
VERSION="${VERSION#v}"
if [[ ! "$VERSION" =~ ^[0-9A-Za-z._+-]+$ ]]; then echo "Ungueltige Version: $VERSION" >&2; exit 2; fi
# Numerische Teile fuer Windows (a.b.c.d) und Android versionCode.
IFS=. read -r V_MAJ V_MIN V_PAT _ <<<"${VERSION%%[-+]*}"
V_MAJ=${V_MAJ//[!0-9]/}; V_MIN=${V_MIN//[!0-9]/}; V_PAT=${V_PAT//[!0-9]/}
V_MAJ=${V_MAJ:-0}; V_MIN=${V_MIN:-0}; V_PAT=${V_PAT:-0}
CORE="$V_MAJ.$V_MIN.$V_PAT"
VERSION_CODE=$(( V_MAJ * 1000000 + V_MIN * 1000 + V_PAT ))

if [[ -z "${GODOT_BIN:-}" ]]; then
  for c in "$ROOT_DIR"/tools/godot/editors/4.8/linux-x86_64/*/Godot_v4.8-stable_mono_linux.x86_64 \
           "$ROOT_DIR"/tools/godot/editors/4.8/linux-x86_64/Godot_v4.8-stable_mono_linux.x86_64; do
    [[ -x "$c" ]] && { GODOT_BIN="$c"; break; }
  done
fi
if [[ -z "${GODOT_BIN:-}" || ! -x "$GODOT_BIN" ]]; then
  echo 'GODOT_BIN auf den Godot-4.8-.NET-Editor setzen (siehe tools/godot/README.md).' >&2; exit 2
fi
TEMPLATES="${XDG_DATA_HOME:-$HOME/.local/share}/godot/export_templates/4.8.stable.mono"
if [[ ! -f "$TEMPLATES/version.txt" ]]; then
  echo "Export-Templates fehlen: $TEMPLATES (Godot_v4.8-stable_mono_export_templates.tpz entpacken, siehe docs/RELEASING.md)." >&2; exit 2
fi

if [[ "${SKIP_VALIDATE:-0}" != 1 ]]; then bash "$ROOT_DIR/scripts/validate.sh"; fi

# Versionen nur voruebergehend in die Presets schreiben; Original wird wiederhergestellt.
cp "$PRESETS" "$PRESETS.orig"
trap 'mv -f "$PRESETS.orig" "$PRESETS"' EXIT
sed -i \
  -e "s|^application/file_version=.*|application/file_version=\"$CORE.0\"|" \
  -e "s|^application/product_version=.*|application/product_version=\"$CORE.0\"|" \
  -e "s|^application/short_version=.*|application/short_version=\"$CORE\"|" \
  -e "s|^application/version=.*|application/version=\"$CORE\"|" \
  -e "s|^version/code=.*|version/code=$VERSION_CODE|" \
  -e "s|^version/name=.*|version/name=\"$VERSION\"|" "$PRESETS"

rm -rf "$BUILD_DIR/stage" "$DIST_DIR"; mkdir -p "$BUILD_DIR/stage" "$DIST_DIR"
cd "$PROJECT_DIR"
dotnet build -c Release >/dev/null
"$GODOT_BIN" --headless --path . --import >/dev/null 2>&1 || true

export_preset() { # <preset> <ziel-datei>
  mkdir -p "$(dirname "$2")"
  "$GODOT_BIN" --headless --path . --export-release "$1" "$2" > "$BUILD_DIR/stage/export-$3.log" 2>&1 || {
    cat "$BUILD_DIR/stage/export-$3.log" >&2; echo "Export $1 fehlgeschlagen" >&2; exit 3; }
}
need() { for f in "$@"; do [[ -s "$f" ]] || { echo "Export unvollstaendig, fehlt: $f" >&2; exit 3; }; done; }
NAME="UniversalRPG-$VERSION"

for t in "${targets[@]}"; do
  echo "== $t =="
  case "$t" in
  linux)
    d="$BUILD_DIR/stage/$NAME-linux-x86_64"
    export_preset Linux "$d/UniversalRPG.x86_64" linux
    need "$d/UniversalRPG.x86_64" "$d/UniversalRPG.pck" "$d"/data_UniversalRPG_linuxbsd_x86_64/UniversalRPG.dll
    # Rauchtest: Start, 60 Frames, sauberer Exit.
    (cd "$d" && timeout 120 ./UniversalRPG.x86_64 --headless --quit-after 60 >/dev/null 2>&1) \
      || { echo "Linux-Rauchtest fehlgeschlagen" >&2; exit 4; }
    cp "$ROOT_DIR/LICENSE" "$ROOT_DIR/THIRD_PARTY_LICENSES.md" "$d/"
    tar -C "$BUILD_DIR/stage" --owner=0 --group=0 -czf "$DIST_DIR/$NAME-linux-x86_64.tar.gz" "$(basename "$d")" ;;
  windows)
    d="$BUILD_DIR/stage/$NAME-windows-x86_64"
    export_preset "Windows Desktop" "$d/UniversalRPG.exe" windows
    need "$d/UniversalRPG.exe" "$d/UniversalRPG.pck" "$d"/data_UniversalRPG_windows_x86_64/UniversalRPG.dll
    cp "$ROOT_DIR/LICENSE" "$ROOT_DIR/THIRD_PARTY_LICENSES.md" "$d/"
    (cd "$BUILD_DIR/stage" && zip -qr "$DIST_DIR/$NAME-windows-x86_64.zip" "$(basename "$d")") ;;
  macos)
    export_preset macOS "$BUILD_DIR/stage/macos/UniversalRPG.zip" macos
    need "$BUILD_DIR/stage/macos/UniversalRPG.zip"
    cp "$BUILD_DIR/stage/macos/UniversalRPG.zip" "$DIST_DIR/$NAME-macos-universal.zip" ;;
  android)
    if [[ -z "${ANDROID_HOME:-}" || ! -d "$ANDROID_HOME" ]]; then echo 'ANDROID_HOME (Android SDK) fehlt, siehe docs/RELEASING.md.' >&2; exit 2; fi
    if [[ -z "${GODOT_ANDROID_KEYSTORE_RELEASE_PATH:-}" ]]; then
      # Kein eigener Schluessel: Wegwerf-Schluessel nur fuer diesen Build (liegt in build/, nie im Repo).
      # Ein APK braucht eine Signatur, sonst laesst es sich nicht installieren. Jeder Build mit
      # neuem Schluessel kann nicht als Update ueber eine aeltere Version installiert werden.
      echo 'WARNUNG: kein Android-Schluessel gesetzt, signiere mit einem automatisch erzeugten Einmal-Schluessel.' >&2
      GODOT_ANDROID_KEYSTORE_RELEASE_PATH="$BUILD_DIR/stage/ephemeral.keystore"
      GODOT_ANDROID_KEYSTORE_RELEASE_USER=universalrpg
      GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD="$(head -c 24 /dev/urandom | base64 | tr -dc 'A-Za-z0-9')"
      keytool -genkeypair -keystore "$GODOT_ANDROID_KEYSTORE_RELEASE_PATH" -alias universalrpg \
        -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=UniversalRPG one-time build key" \
        -storepass "$GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD" -keypass "$GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD" >/dev/null 2>&1
      export GODOT_ANDROID_KEYSTORE_RELEASE_PATH
    fi
    export GODOT_ANDROID_KEYSTORE_RELEASE_USER GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD
    # Godot liest SDK/JDK nur aus den Editor-Einstellungen: ggf. anlegen und setzen.
    ES="${XDG_CONFIG_HOME:-$HOME/.config}/godot/editor_settings-4.8.tres"
    if [[ ! -f "$ES" ]]; then "$GODOT_BIN" --headless --quit >/dev/null 2>&1 || true; fi
    [[ -f "$ES" ]] || { echo "Editor-Einstellungen nicht gefunden: $ES" >&2; exit 2; }
    JAVA_DIR="${JAVA_HOME:-$(dirname "$(dirname "$(readlink -f "$(command -v java)")")")}"
    for kv in "export/android/android_sdk_path|$ANDROID_HOME" "export/android/java_sdk_path|$JAVA_DIR"; do
      key="${kv%%|*}"; val="${kv#*|}"
      if grep -q "^$key = " "$ES"; then sed -i "s|^$key = .*|$key = \"$val\"|" "$ES"
      else echo "$key = \"$val\"" >> "$ES"; fi
    done
    export_preset Android "$BUILD_DIR/stage/android/UniversalRPG.apk" android
    need "$BUILD_DIR/stage/android/UniversalRPG.apk"
    cp "$BUILD_DIR/stage/android/UniversalRPG.apk" "$DIST_DIR/$NAME-android-arm64.apk" ;;
  esac
done

(cd "$DIST_DIR" && sha256sum -- * > SHA256SUMS.txt && cat SHA256SUMS.txt)
echo "Pakete: $DIST_DIR"
