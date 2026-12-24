#!/usr/bin/env bash
# Builds a minimal RPG Maker MV project directory from the MIT-licensed
# rpgtkoolmv/corescript sources (KADOKAWA, MIT). Nothing is committed to this
# repository; the result lives in $URPG_FIXTURES (default /tmp/urpg-fixtures).
# Used by TestMvCorescriptSandbox, which skips itself when this is absent.
set -euo pipefail
OUT="${URPG_FIXTURES:-/tmp/urpg-fixtures}/mv-corescript"
SRC="${1:-$(mktemp -d)/corescript}"
[[ -d "$SRC/.git" ]] || GIT_LFS_SKIP_SMUDGE=1 git clone -q --depth 1 https://github.com/rpgtkoolmv/corescript "$SRC"
rm -rf "$OUT"; mkdir -p "$OUT/js/plugins" "$OUT/data"
cd "$SRC"
for m in core managers objects scenes sprites windows; do
  python3 - "$m" "$OUT" <<'PY'
import json, sys
m, out = sys.argv[1:3]
with open(f"{out}/js/rpg_{m}.js", "w", encoding="utf-8") as o:
    for f in json.load(open(f"rpg_{m}.json")):
        o.write(open(f, encoding="utf-8").read() + "\n")
PY
done
cp plugins/Community_Basic.js "$OUT/js/plugins/"
cat > "$OUT/js/plugins.js" <<'JS'
var $plugins = [
{"name":"Community_Basic","status":true,"description":"","parameters":{"name":"Game","screenWidth":"816","screenHeight":"624","changeWindowWidthTo":"","changeWindowHeightTo":"","renderingMode":"auto","alwaysDash":"off"}}
];
JS
# Self-written minimal database (terms only), no game content.
python3 - "$OUT" <<'PY'
import json, sys
terms = {"basic": ["Level","Lv","HP","HP","MP","MP","TP","TP","EXP","EXP"],
         "params": ["Max HP","Max MP","Attack","Defense","M.Attack","M.Defense","Agility","Luck","Hit","Evasion"],
         "commands": ["Fight","Escape","Attack","Guard","Item","Skill","Equip","Status","Formation","Save","Game End","Options","Weapon","Armor","Key Item","Equip","Optimize","Clear","New Game","Continue","","To Title","Cancel","","Buy","Sell"],
         "messages": {}}
json.dump({"gameTitle":"Fixture","terms":terms,"currencyUnit":"G","optDisplayTp":True},
          open(sys.argv[1] + "/data/System.json", "w"))
PY
echo "built $OUT"
