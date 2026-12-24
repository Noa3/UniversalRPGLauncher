#!/usr/bin/env bash
# End-to-end check of one engine in the real launcher window under Xvfb:
#   scripts/engine_flow.sh GAME_DIR PLUGIN_ID OUT_DIR "step,step,..."   (steps: see project/tests/EngineFlowProbe.cs)
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
: "${GODOT_BIN:?set GODOT_BIN}"
export URPG_FLOW_GAME="$1" URPG_FLOW_ENGINE="$2" URPG_FLOW_OUTPUT="$3" URPG_FLOW_STEPS="$4"
rm -rf "$URPG_FLOW_OUTPUT"; mkdir -p "$URPG_FLOW_OUTPUT"
cd "$ROOT/project"
xvfb-run -a -s "-screen 0 1280x900x24" "$GODOT_BIN" --path . --rendering-driver opengl3 res://tests/engine_flow_probe.tscn
