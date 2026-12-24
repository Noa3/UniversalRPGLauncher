#!/usr/bin/env python3
"""Builds "Fixture Quest", a tiny original RPG Maker MV project, for end-to-end tests.

Everything here is generated: all data is written from scratch, all pictures are drawn
by this script (Pillow) and the sound is synthesised with ffmpeg. The engine scripts
(js/rpg_*.js) come from the MIT-licensed rpgtkoolmv/corescript via
scripts/build_mv_corescript_fixture.sh. Nothing from any commercial game is used,
so the output may be redistributed under the repository licence.

usage: build_mv_testgame.py <output-dir> <corescript-fixture-dir>
"""
import json, os, random, shutil, subprocess, sys

from PIL import Image, ImageDraw

out, core = sys.argv[1], sys.argv[2]
random.seed(7)
shutil.rmtree(out, ignore_errors=True)
for d in ("data", "js/plugins", "img/tilesets", "img/characters", "img/titles1", "img/system",
          "img/faces", "img/battlebacks1", "img/battlebacks2", "img/enemies", "audio/bgm", "audio/se"):
    os.makedirs(f"{out}/{d}")
for f in os.listdir(f"{core}/js"):
    if f.startswith("rpg_"):
        shutil.copy(f"{core}/js/{f}", f"{out}/js/{f}")
open(f"{out}/js/plugins.js", "w").write("var $plugins = [];\n")
open(f"{out}/package.json", "w").write(json.dumps({"name": "fixture-quest", "main": "index.html",
                                                    "window": {"title": "Fixture Quest"}}))
open(f"{out}/index.html", "w").write("<!DOCTYPE html><html><head><title>Fixture Quest</title></head><body></body></html>")

def J(name, obj):
    with open(f"{out}/data/{name}.json", "w") as f:
        json.dump(obj, f, separators=(",", ":"))

# ---------------------------------------------------------------- pictures
T = 48
def tile_sheet(path, w, h, painters):
    im = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    for (col, row), fn in painters.items():
        fn(d, col * T, row * T)
    im.save(path)

def noise(d, x, y, base, spread=12):
    for yy in range(0, T, 4):
        for xx in range(0, T, 4):
            k = random.randint(-spread, spread)
            d.rectangle([x + xx, y + yy, x + xx + 3, y + yy + 3],
                        fill=tuple(max(0, min(255, c + k)) for c in base) + (255,))
def grass(d, x, y): noise(d, x, y, (70, 150, 60))
def path_(d, x, y): noise(d, x, y, (170, 150, 110), 8)
def wall(d, x, y):
    noise(d, x, y, (120, 70, 50), 6)
    for r in range(0, T, 12):
        d.line([x, y + r, x + T, y + r], fill=(60, 30, 20), width=2)
    for r, off in ((0, 0), (12, 24), (24, 0), (36, 24)):
        for xx in range(off, T, 48):
            d.line([x + xx, y + r, x + xx, y + r + 12], fill=(60, 30, 20), width=2)
def water(d, x, y): noise(d, x, y, (50, 100, 200), 10)
def floor_(d, x, y): noise(d, x, y, (190, 150, 90), 6)
tile_sheet(f"{out}/img/tilesets/Fixture_A5.png", 8 * T, 16 * T,
           {(0, 0): grass, (1, 0): path_, (2, 0): wall, (3, 0): water, (4, 0): floor_})
def tree(d, x, y):
    d.rectangle([x + 20, y + 28, x + 28, y + 46], fill=(100, 60, 30, 255))
    d.ellipse([x + 4, y + 2, x + 44, y + 36], fill=(30, 110, 40, 255))
def flower(d, x, y):
    for cx, cy in ((12, 14), (30, 22), (20, 36)):
        d.ellipse([x + cx, y + cy, x + cx + 8, y + cy + 8], fill=(230, 60, 90, 255))
tile_sheet(f"{out}/img/tilesets/Fixture_B.png", 16 * T, 16 * T, {(0, 0): lambda d, x, y: None,
                                                                 (1, 0): tree, (2, 0): flower})
def hero(path, body):
    im = Image.new("RGBA", (3 * T * 1, 4 * T), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    for row in range(4):
        for col in range(3):
            x, y = col * T, row * T
            d.ellipse([x + 14, y + 4, x + 34, y + 24], fill=(240, 205, 170, 255))
            d.rectangle([x + 12, y + 24, x + 36, y + 42], fill=body + (255,))
            step = (col - 1) * 4
            d.rectangle([x + 14 + step, y + 42, x + 22 + step, y + 47], fill=(50, 50, 80, 255))
            d.rectangle([x + 26 - step, y + 42, x + 34 - step, y + 47], fill=(50, 50, 80, 255))
            ex = {0: (19, 27), 1: (15, 20), 2: (28, 33), 3: (0, 0)}[row]
            if row != 3:
                d.rectangle([x + ex[0], y + 12, x + ex[0] + 2, y + 15], fill=(0, 0, 0, 255))
                d.rectangle([x + ex[1], y + 12, x + ex[1] + 2, y + 15], fill=(0, 0, 0, 255))
    im.save(path)
hero(f"{out}/img/characters/$Hero.png", (40, 80, 200))
hero(f"{out}/img/characters/$Elder.png", (160, 60, 60))
im = Image.new("RGB", (816, 624)); d = ImageDraw.Draw(im)
for y in range(624):
    d.line([0, y, 816, y], fill=(20, 30 + y // 8, 80 + y // 6))
d.rectangle([180, 200, 636, 300], outline=(255, 230, 120), width=4)
d.text((330, 240), "FIXTURE QUEST", fill=(255, 240, 160))
im.save(f"{out}/img/titles1/Title.png")
win = Image.new("RGBA", (192, 192), (0, 0, 0, 0)); d = ImageDraw.Draw(win)
d.rectangle([0, 0, 95, 95], fill=(20, 30, 90, 235))
d.rectangle([0, 0, 95, 95], outline=(230, 230, 255, 255), width=2)
d.rectangle([96, 0, 191, 95], fill=(0, 0, 0, 0))
win.save(f"{out}/img/system/Window.png")
bb = Image.new("RGB", (816, 624), (90, 140, 90)); bb.save(f"{out}/img/battlebacks1/Grassland.png")
bb = Image.new("RGBA", (816, 624), (0, 0, 0, 0)); bb.save(f"{out}/img/battlebacks2/Grassland.png")
sl = Image.new("RGBA", (96, 80), (0, 0, 0, 0)); d = ImageDraw.Draw(sl)
d.ellipse([4, 8, 92, 78], fill=(80, 200, 90, 255)); d.ellipse([28, 30, 40, 42], fill=(0, 0, 0, 255))
d.ellipse([56, 30, 68, 42], fill=(0, 0, 0, 255)); sl.save(f"{out}/img/enemies/Slime.png")

# ---------------------------------------------------------------- sound (synthesised)
def tone(path, freqs, seconds):
    expr = "+".join(f"sin(2*PI*{f}*t)" for f in freqs)
    subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-f", "lavfi", "-i",
                    f"aevalsrc=0.25*({expr})/{len(freqs)}:s=22050:d={seconds}",
                    "-c:a", "libvorbis", path], check=True)
tone(f"{out}/audio/bgm/Theme.ogg", (262, 330, 392), 4)
tone(f"{out}/audio/se/Cursor.ogg", (880,), 0.1)

# ---------------------------------------------------------------- database
def audio(name="", v=90): return {"name": name, "pan": 0, "pitch": 100, "volume": v}
terms = {
    "basic": ["Level", "Lv", "HP", "HP", "MP", "MP", "TP", "TP", "EXP", "EXP"],
    "commands": ["Fight", "Escape", "Attack", "Guard", "Item", "Skill", "Equip", "Status", "Formation",
                 "Save", "Game End", "Options", "Weapon", "Armor", "Key Item", "Equip", "Optimize", "Clear",
                 "New Game", "Continue", None, "To Title", "Cancel", None, "Buy", "Sell"],
    "params": ["Max HP", "Max MP", "Attack", "Defense", "M.Attack", "M.Defense", "Agility", "Luck", "Hit", "Evasion"],
    "messages": {
        "alwaysDash": "Always Dash", "commandRemember": "Command Remember", "bgmVolume": "BGM Volume",
        "bgsVolume": "BGS Volume", "meVolume": "ME Volume", "seVolume": "SE Volume",
        "possession": "Possession", "expTotal": "Current %1", "expNext": "To Next %1",
        "saveMessage": "Save to which file?", "loadMessage": "Load which file?", "file": "File",
        "partyName": "%1's Party", "emerge": "%1 emerged!", "preemptive": "%1 got the upper hand!",
        "surprise": "%1 was surprised!", "escapeStart": "%1 has started to escape!",
        "escapeFailure": "However, it was unable to escape!", "victory": "%1 was victorious!",
        "defeat": "%1 was defeated.", "obtainExp": "%1 EXP received!", "obtainGold": "%1\\G found!",
        "obtainItem": "%1 found!", "levelUp": "%1 is now %2 %3!", "obtainSkill": "%1 learned!",
        "useItem": "%1 uses %2!", "criticalToEnemy": "An excellent hit!!", "criticalToActor": "A painful blow!!",
        "actorDamage": "%1 took %2 damage!", "actorRecovery": "%1 recovered %2 %3!",
        "actorGain": "%1 gained %2 %3!", "actorLoss": "%1 lost %2 %3!", "actorDrain": "%1 was drained of %2 %3!",
        "actorNoDamage": "%1 took no damage!", "actorNoHit": "Miss! %1 evaded the attack!",
        "enemyDamage": "%1 did %2 damage!", "enemyRecovery": "%1 recovered %2 %3!",
        "enemyGain": "%1 gained %2 %3!", "enemyLoss": "%1 lost %2 %3!", "enemyDrain": "%1 was drained of %2 %3!",
        "enemyNoDamage": "%1 took no damage!", "enemyNoHit": "Miss! %1 evaded the attack!",
        "evasion": "%1 evaded the attack!", "magicEvasion": "%1 nullified the magic!",
        "magicReflection": "%1 reflected the magic!", "counterAttack": "%1 counterattacked!",
        "substitute": "%1 protected %2!", "buffAdd": "%1's %2 went up!", "debuffAdd": "%1's %2 went down!",
        "buffRemove": "%1's %2 returned to normal!", "actionFailure": "There was no effect on %1!"}}
sounds = [audio("Cursor", 90)] + [audio("", 90)] * 23
system = {
    "airship": {"bgm": audio(), "characterIndex": 0, "characterName": "", "startMapId": 0, "startX": 0, "startY": 0},
    "armorTypes": ["", "General Armor"], "attackMotions": [{"type": 0, "weaponImageId": 0}],
    "battleBgm": audio(), "battleback1Name": "Grassland", "battleback2Name": "Grassland", "battlerHue": 0,
    "boat": {"bgm": audio(), "characterIndex": 0, "characterName": "", "startMapId": 0, "startX": 0, "startY": 0},
    "currencyUnit": "G", "defeatMe": audio(), "editMapId": 1, "elements": ["", "Physical"],
    "equipTypes": ["", "Weapon", "Shield", "Head", "Body", "Accessory"], "gameTitle": "Fixture Quest",
    "gameoverMe": audio(), "locale": "en_US", "magicSkills": [1],
    "menuCommands": [True, True, True, True, True, True], "optDisplayTp": True, "optDrawTitle": True,
    "optExtraExp": False, "optFloorDeath": False, "optFollowers": True, "optSideView": False,
    "optSlipDeath": False, "optTransparent": False, "partyMembers": [1],
    "ship": {"bgm": audio(), "characterIndex": 0, "characterName": "", "startMapId": 0, "startX": 0, "startY": 0},
    "skillTypes": ["", "Magic"], "sounds": sounds, "startMapId": 1, "startX": 8, "startY": 8,
    "switches": ["", "Talked to elder", "Won battle", "Braced", "Charged"], "terms": terms, "testBattlers": [], "testTroopId": 1,
    "title1Name": "Title", "title2Name": "", "titleBgm": audio("Theme"), "variables": ["", "Talk count"],
    "versionId": 123456789, "victoryMe": audio(), "weaponTypes": ["", "Sword"],
    "windowTone": [0, 0, 0, 0], "hasEncryptedImages": False, "hasEncryptedAudio": False}
J("System", system)
J("MapInfos", [None] + [{"id": i, "expanded": False, "name": n, "order": i, "parentId": 0,
                         "scrollX": 0, "scrollY": 0} for i, n in ((1, "Village"), (2, "Cave"))])
flags = [0] * 8192
for n in range(8192):
    if 1536 + 2 <= n < 1536 + 4 and n in (1538, 1539):
        pass
flags[1536 + 2] = 0x0F      # wall
flags[1536 + 3] = 0x0F      # water
flags[1 + 0] = 0x0F         # B: tree (id 1) blocks
J("Tilesets", [None, {"id": 1, "flags": flags, "mode": 1, "name": "Fixture", "note": "",
                      "tilesetNames": ["", "", "", "", "Fixture_A5", "Fixture_B", "", "", ""]}])
params = [[0] * 100 for _ in range(8)]
for lv in range(1, 100):
    params[0][lv] = 100 + 20 * lv; params[1][lv] = 20 + 5 * lv
    params[2][lv] = 12 + 3 * lv; params[3][lv] = 8 + 2 * lv; params[4][lv] = 10 + 2 * lv
    params[5][lv] = 8 + 2 * lv; params[6][lv] = 10 + lv; params[7][lv] = 10 + lv
J("Classes", [None, {"id": 1, "expParams": [30, 20, 30, 30], "traits": [
    {"code": 23, "dataId": 0, "value": 1}, {"code": 22, "dataId": 0, "value": 0.95},
    {"code": 22, "dataId": 1, "value": 0}, {"code": 41, "dataId": 1, "value": 0},
    {"code": 51, "dataId": 1, "value": 0}, {"code": 52, "dataId": 1, "value": 0},
    {"code": 51, "dataId": 2, "value": 0}, {"code": 51, "dataId": 3, "value": 0},
    {"code": 51, "dataId": 4, "value": 0}, {"code": 52, "dataId": 2, "value": 0}],
    "learnings": [{"level": 1, "note": "", "skillId": 3}, {"level": 2, "note": "", "skillId": 4}],
    "name": "Hero", "note": "", "params": params}])
J("Actors", [None, {"id": 1, "battlerName": "", "characterIndex": 0, "characterName": "$Hero", "classId": 1,
                    "equips": [1, 0, 0, 0, 0], "faceIndex": 0, "faceName": "", "traits": [],
                    "initialLevel": 1, "maxLevel": 99, "name": "Aria", "nickname": "", "note": "",
                    "profile": "A test hero."}])
def skill(i, name, formula, scope=1):
    return {"id": i, "animationId": -1, "damage": {"critical": True, "elementId": -1, "formula": formula,
            "type": 1, "variance": 20}, "description": "", "effects": [{"code": 21, "dataId": 0, "value1": 1, "value2": 0}],
            "hitType": 1, "iconIndex": 0, "message1": " attacks!", "message2": "", "mpCost": 0,
            "name": name, "note": "", "occasion": 1, "repeats": 1, "requiredWtypeId1": 0,
            "requiredWtypeId2": 0, "scope": scope, "speed": 0, "stypeId": 0, "successRate": 100,
            "tpCost": 0, "tpGain": 10}
def magic(i, name, formula, mp, scope, dtype, effects, msg):
    k = skill(i, name, formula, scope)
    k.update({"stypeId": 1, "mpCost": mp, "message1": msg, "hitType": 2, "effects": effects})
    k["damage"].update({"type": dtype, "critical": False})
    return k
def novar(k):
    k["damage"]["variance"] = 0
    return k
fire = novar(magic(3, "Fire Ball", "a.mat * 3 - b.mdf * 2 + 10", 5, 1, 1, [], " casts %1!"))
heal = magic(4, "Heal", "-(30 + a.mat)", 4, 7, 3, [], " casts %1!")
sting = skill(5, "Poison Sting", "b.mhp * 0.1", 1)
sting["effects"] = [{"code": 21, "dataId": 2, "value1": 1, "value2": 0}]
sting["message1"] = " stings!"
J("Skills", [None, skill(1, "Attack", "a.atk * 4 - b.def * 2"), skill(2, "Guard", "0"), fire, heal, sting])
J("Items", [None, {"id": 1, "animationId": 0, "consumable": True, "damage": {"critical": False, "elementId": 0,
    "formula": "0", "type": 3, "variance": 20}, "description": "Restores 50 HP.", "effects": [
    {"code": 11, "dataId": 0, "value1": 0, "value2": 50}], "hitType": 0, "iconIndex": 0, "itypeId": 1,
    "name": "Potion", "note": "", "occasion": 0, "price": 20, "repeats": 1, "scope": 7, "speed": 0,
    "successRate": 100, "tpGain": 0}])
J("Weapons", [None, {"id": 1, "animationId": 1, "description": "", "etypeId": 1, "traits": [
    {"code": 31, "dataId": 1, "value": 0}, {"code": 22, "dataId": 0, "value": 0}], "iconIndex": 0,
    "name": "Wooden Sword", "note": "", "params": [0, 0, 8, 0, 0, 0, 0, 0], "price": 10, "wtypeId": 1}])
J("Armors", [None])
J("Enemies", [None, {"id": 1, "actions": [{"conditionParam1": 0, "conditionParam2": 0, "conditionType": 0,
    "rating": 5, "skillId": 1}, {"conditionParam1": 0, "conditionParam2": 0, "conditionType": 0,
    "rating": 5, "skillId": 5}], "battlerHue": 0, "battlerName": "Slime", "dropItems": [
    {"dataId": 1, "denominator": 1, "kind": 1}, {"dataId": 1, "denominator": 1, "kind": 0},
    {"dataId": 1, "denominator": 1, "kind": 0}], "exp": 80, "traits": [
    {"code": 22, "dataId": 0, "value": 0.95}, {"code": 22, "dataId": 1, "value": 0},
    {"code": 31, "dataId": 1, "value": 0}], "gold": 15, "name": "Slime", "note": "",
    "params": [30, 0, 14, 4, 10, 4, 8, 10]}])
cond = {"actorHp": 50, "actorId": 1, "actorValid": False, "enemyHp": 50, "enemyIndex": 0, "enemyValid": False,
        "switchId": 0, "switchValid": False, "turnA": 0, "turnB": 0, "turnEnding": False, "turnValid": False}
def tc(code, params=None, indent=0): return {"code": code, "indent": indent, "parameters": params or []}
def cond_(**kw):
    c = dict(cond); c.update(kw); return c
start_page = {"conditions": cond_(turnValid=True, turnA=0, turnB=0), "span": 1, "list": [
    tc(101, ["", 0, 0, 2]), tc(401, ["The slime wobbles angrily."]), tc(0)]}
wave_page = {"conditions": cond_(turnValid=True, turnA=1, turnB=0), "span": 1, "list": [
    tc(101, ["", 0, 0, 2]), tc(401, ["The slime splits in two!"]),
    tc(102, [["Brace", "Charge"], 0, 0, 2, 0]),
    tc(402, [0, "Brace"]), tc(121, [3, 3, 0], 1),
    tc(402, [1, "Charge"]), tc(121, [4, 4, 0], 1),
    tc(404), tc(0)]}
J("Troops", [None, {"id": 1, "members": [{"enemyId": 1, "x": 408, "y": 330, "hidden": False}], "name": "Slime",
    "pages": [start_page, wave_page]}])
J("States", [None, {"id": 1, "autoRemovalTiming": 0, "chanceByDamage": 100, "description": "", "iconIndex": 1,
    "maxTurns": 1, "message1": " is slain!", "message2": " is slain!", "message3": "", "message4": " is revived!",
    "minTurns": 1, "motion": 3, "name": "Death", "note": "", "overlay": 0, "priority": 100,
    "releaseByDamage": False, "removeAtBattleEnd": False, "removeByDamage": False, "removeByRestriction": False,
    "removeByWalking": False, "restriction": 4, "stepsToRemove": 100, "traits": [{"code": 23, "dataId": 9, "value": 0}]},
    {"id": 2, "autoRemovalTiming": 2, "chanceByDamage": 100, "description": "", "iconIndex": 2,
    "maxTurns": 3, "message1": " is poisoned!", "message2": " is poisoned!", "message3": "", "message4": " is cured!",
    "minTurns": 3, "motion": 0, "name": "Poison", "note": "", "overlay": 0, "priority": 50,
    "releaseByDamage": False, "removeAtBattleEnd": True, "removeByDamage": False, "removeByRestriction": False,
    "removeByWalking": False, "restriction": 0, "stepsToRemove": 100, "traits": [{"code": 22, "dataId": 7, "value": -0.1}]}])
J("Animations", [None, {"id": 1, "animation1Hue": 0, "animation1Name": "", "animation2Hue": 0,
    "animation2Name": "", "frames": [], "name": "None", "position": 1, "timings": []}])
J("CommonEvents", [None])
J("Armors", [None]); J("MapInfos", json.load(open(f"{out}/data/MapInfos.json")))

# ---------------------------------------------------------------- maps
def cmd(code, params=None, indent=0): return {"code": code, "indent": indent, "parameters": params or []}
def text(s, indent=0): return [cmd(101, ["", 0, 0, 2], indent), cmd(401, [s], indent)]
def page(image, lst, trigger=0, cond_switch=None):
    c = {"actorId": 1, "actorValid": False, "itemId": 1, "itemValid": False, "selfSwitchCh": "A",
         "selfSwitchValid": False, "switch1Id": 1, "switch1Valid": False, "switch2Id": 1,
         "switch2Valid": False, "variableId": 1, "variableValid": False, "variableValue": 0}
    return {"conditions": c, "directionFix": False, "image": image, "list": lst + [cmd(0)], "moveFrequency": 3,
            "moveRoute": {"list": [cmd(0)], "repeat": True, "skippable": False, "wait": False},
            "moveSpeed": 3, "moveType": 0, "priorityType": 1, "stepAnime": False, "through": False,
            "trigger": trigger, "walkAnime": True}
def img(name): return {"characterIndex": 0, "characterName": name, "direction": 2, "pattern": 1, "tileId": 0}
def event(i, name, x, y, pages): return {"id": i, "name": name, "note": "", "pages": pages, "x": x, "y": y}
def make_map(w, h, ground, deco, events, bgm="Theme"):
    data = [0] * (w * h * 6)
    for y in range(h):
        for x in range(w):
            data[(0 * h + y) * w + x] = 1536 + ground(x, y)
            data[(2 * h + y) * w + x] = deco(x, y)
    return {"autoplayBgm": bool(bgm), "autoplayBgs": False, "battleback1Name": "", "battleback2Name": "",
            "bgm": audio(bgm), "bgs": audio(), "disableDashing": False, "displayName": "", "encounterList": [],
            "encounterStep": 30, "height": h, "note": "", "parallaxLoopX": False, "parallaxLoopY": False,
            "parallaxName": "", "parallaxShow": True, "parallaxSx": 0, "parallaxSy": 0, "scrollType": 0,
            "specifyBattleback": False, "tilesetId": 1, "width": w, "data": data, "events": [None] + events}
W, H = 17, 13
def g1(x, y):
    if x in (0, W - 1) or y in (0, H - 1): return 2
    if 6 <= x <= 10 and 3 <= y <= 9: return 1
    if (x, y) in ((2, 10), (3, 10), (2, 11), (3, 11)): return 3
    return 0
def d1(x, y):
    if (x, y) in ((3, 3), (13, 4), (14, 8), (5, 9)): return 1
    if (x, y) in ((12, 10), (4, 6)): return 2
    return 0
elder = event(1, "Elder", 8, 5, [
    page(img("$Elder"), text("Welcome to Fixture Quest, brave Aria!") + [
        cmd(122, [1, 1, 0, 0, 1]),            # talk count += 1
        cmd(121, [1, 1, 0]),                  # switch 1 ON
        cmd(102, [["Fight a slime", "Visit the cave", "Just talk"], 2, 0, 2, 0]),
        cmd(402, [0, "Fight a slime"]), cmd(301, [0, 1, False, False], 1),
        cmd(121, [2, 2, 0], 1), cmd(0, [], 1),
        cmd(402, [1, "Visit the cave"]), cmd(201, [0, 2, 8, 10, 8, 0], 1), cmd(0, [], 1),
        cmd(402, [2, "Just talk"]), cmd(0, [], 1),
        cmd(404)] + text("Come back any time.") + [cmd(241, [audio("Theme")])], trigger=0)])
exit_ev = event(2, "Exit", 8, 12, [page(img(""), [cmd(201, [0, 1, 8, 7, 2, 0])], trigger=1)])
J("Map001", make_map(W, H, g1, d1, [elder, event(3, "Gate", 8, 0, [page(img(""), text("The gate is sealed."), trigger=1)])]))
J("Map002", make_map(W, H, lambda x, y: 2 if x in (0, W - 1) or y in (0, H - 1) else 4,
                     lambda x, y: 0, [exit_ev,
        event(3, "Cave NPC", 8, 4, [page(img("$Elder"), text("The cave is quiet.") + [cmd(352)], trigger=0)])]))
print("built", out)
