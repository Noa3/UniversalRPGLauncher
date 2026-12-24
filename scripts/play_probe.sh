#!/usr/bin/env bash
# Plays the generated MV test game through the real launcher window under Xvfb and
# writes screenshots to $URPG_FIXTURES/play (default /tmp/urpg-fixtures/play).
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
FIX="${URPG_FIXTURES:-/tmp/urpg-fixtures}"
: "${GODOT_BIN:?set GODOT_BIN}"
export URPG_PLAY_GAME="$FIX/fixture-quest" URPG_PLAY_OUTPUT="$FIX/play"
rm -rf "$URPG_PLAY_OUTPUT"
cd "$ROOT/project"
xvfb-run -a -s "-screen 0 1280x900x24" "$GODOT_BIN" --path . --rendering-driver opengl3 res://tests/mv_play_probe.tscn
