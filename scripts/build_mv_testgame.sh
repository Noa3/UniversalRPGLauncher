#!/usr/bin/env bash
# Builds the generated MV test game "Fixture Quest" into $URPG_FIXTURES (default /tmp/urpg-fixtures).
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
FIX="${URPG_FIXTURES:-/tmp/urpg-fixtures}"
[[ -d "$FIX/mv-corescript/js" ]] || "$HERE/build_mv_corescript_fixture.sh" "${1:-}"
python3 "$HERE/../tools/testgame/build_mv_testgame.py" "$FIX/fixture-quest" "$FIX/mv-corescript"
