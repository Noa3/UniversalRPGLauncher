using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UniversalRPG.Web;

namespace UniversalRPG.Mz;

/// <summary>What the runtime and the screen need from a battle, whoever runs its rules.</summary>
public interface IMzBattle
{
    /// <summary>Where the battle is.</summary>
    MzBattleSession.PhaseKind Phase { get; }

    /// <summary>The result, once the battle is over.</summary>
    MzBattleResult? Result { get; }

    /// <summary>The selectable lines.</summary>
    IReadOnlyList<string> Commands { get; }

    /// <summary>The cursor in <see cref="Commands"/>.</summary>
    int Index { get; }

    /// <summary>Status lines, or the log of the round.</summary>
    string Text { get; }

    /// <summary>The enemies that are standing, for drawing.</summary>
    IReadOnlyList<MzBattleSprite> Sprites { get; }

    /// <summary>Effects the last step produced (hit blink, collapse fade, shake).</summary>
    IReadOnlyList<MzBattleEffect> Effects { get; }

    /// <summary>Moves the cursor.</summary>
    bool MoveCursor(int pStep);

    /// <summary>Chooses the line under the cursor, or acknowledges the log.</summary>
    bool Confirm();

    /// <summary>Goes one menu back.</summary>
    bool Cancel();

    /// <summary>Writes the outcome (health, experience, gold, items) into the game's facts.</summary>
    void Commit(MzBranchFacts pFacts);

    /// <summary>The reason the battle broke off, or an empty string.</summary>
    string Problem { get; }
}

/// <summary>One enemy picture.</summary>
/// <param name="Image">The file name in img/enemies.</param>
/// <param name="X">Centre x.</param>
/// <param name="Y">Bottom y.</param>
public sealed record MzBattleSprite(string Image, int X, int Y, bool Alive = true, int Id = 0);

/// <summary>A visual effect to play: hit, collapse or shake.</summary>
/// <param name="Kind">hit, collapse or shake.</param>
/// <param name="Id">The enemy index.</param>
public sealed record MzBattleEffect(string Kind, int Id);

/// <summary>
/// A battle whose rules are the game's own scripts.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Why scripts.</strong> The engine files in the sandbox already contain
/// <c>Game_Action</c>, <c>Game_Battler</c>, <c>Game_Troop</c> and the rest of the rules:
/// damage formulas, skill costs, states, experience curves, drops. Running them gives the
/// game's own results, and a plugin that patches those classes (a changed damage formula, a
/// new state rule, a different experience curve) takes effect. Writing the same rules again
/// in C# could only ever approximate them.
/// </para>
/// <para>
/// <strong>What stays ours.</strong> The menu flow and the text. The scenes, windows and the
/// <c>BattleManager</c> are made for a screen this host does not have, so the round loop is
/// driven here (see <see cref="Script"/>). Patches to <c>BattleManager</c>, the battle scenes
/// and windows are therefore not seen. Not supported: troop event pages, counter attacks and
/// magic reflection, substitutes, preemptive and surprise starts, animations.
/// </para>
/// </remarks>
public sealed class MzScriptBattle : IMzBattle
{
    private readonly MzPluginHost _host;
    private View _view = new();

    private MzScriptBattle(MzPluginHost pHost)
    {
        _host = pHost;
    }

    /// <inheritdoc />
    public string Problem { get; private set; } = "";

    /// <inheritdoc />
    public int Index { get; private set; }

    /// <inheritdoc />
    public MzBattleSession.PhaseKind Phase => _view.Phase switch
    {
        "log" => MzBattleSession.PhaseKind.Log,
        "done" => MzBattleSession.PhaseKind.Done,
        _ => MzBattleSession.PhaseKind.Command,
    };

    /// <inheritdoc />
    public MzBattleResult? Result => _view.Result switch
    {
        "win" => MzBattleResult.Win,
        "lose" => MzBattleResult.Lose,
        "escape" => MzBattleResult.Escape,
        _ => null,
    };

    /// <inheritdoc />
    public IReadOnlyList<string> Commands => _view.Lines;

    /// <inheritdoc />
    public string Text => _view.Text;

    /// <inheritdoc />
    public IReadOnlyList<MzBattleSprite> Sprites => _view.Sprites;

    /// <inheritdoc />
    public IReadOnlyList<MzBattleEffect> Effects => _view.Effects;

    /// <summary>Starts a battle, or says why not.</summary>
    /// <param name="pHost">The sandbox with the game's engine.</param>
    /// <param name="pFacts">The game's state, copied into the scripts.</param>
    /// <param name="pActorData">Basic actor info from Actors.json per id (unused entries allowed).</param>
    /// <param name="pTroopId">The troop.</param>
    /// <param name="pCanEscape">Whether Escape is offered.</param>
    /// <param name="pMz">Whether the project is MZ (message formats differ).</param>
    /// <param name="pError">The reason, when it returns null.</param>
    /// <returns>The battle, or null.</returns>
    public static MzScriptBattle? TryStart(
        MzPluginHost pHost, MzBranchFacts pFacts, int pTroopId, bool pCanEscape, bool pMz,
        out string pError)
    {
        var battle = new MzScriptBattle(pHost);
        var sync = BuildSync(pFacts);
        var answer = pHost.Run(
            $"URPG.begin({sync}, {pTroopId}, {(pCanEscape ? "true" : "false")}, {(pMz ? "true" : "false")})",
            out pError);
        if (answer == null)
        {
            pError = "the battle scripts failed: " + pError + " / host: " + pHost.Problem;
            return null;
        }

        if (!battle.Take(answer))
        {
            pError = battle.Problem;
            return null;
        }

        pError = "";
        return battle;
    }

    /// <inheritdoc />
    public bool MoveCursor(int pStep)
    {
        var n = _view.Lines.Count;
        if (n == 0)
        {
            return false;
        }

        Index = ((Index + pStep) % n + n) % n;
        return true;
    }

    /// <inheritdoc />
    public bool Confirm()
    {
        if (Phase == MzBattleSession.PhaseKind.Done)
        {
            return false;
        }

        if (Phase == MzBattleSession.PhaseKind.Command
            && (Index >= _view.Enabled.Count || !_view.Enabled[Index]))
        {
            return false;
        }

        return Step($"URPG.confirm({Index})");
    }

    /// <inheritdoc />
    public bool Cancel() => Phase == MzBattleSession.PhaseKind.Command && Step("URPG.cancel()");

    /// <inheritdoc />
    public void Commit(MzBranchFacts pFacts)
    {
        var answer = _host.Run("URPG.finish()", out var error);
        if (answer == null)
        {
            Problem = "the battle scripts failed: " + error;
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(answer);
            var root = doc.RootElement;
            pFacts.Gold = root.GetProperty("gold").GetInt32();
            ReplaceBag(pFacts.Items, root.GetProperty("items"));
            ReplaceBag(pFacts.Weapons, root.GetProperty("weapons"));
            ReplaceBag(pFacts.Armors, root.GetProperty("armors"));
            foreach (var sw in root.GetProperty("switches").EnumerateArray())
            {
                var id = sw.GetProperty("id").GetInt32();
                if (sw.GetProperty("on").GetBoolean())
                {
                    pFacts.Switches[id] = true;
                }
                else
                {
                    pFacts.Switches.Remove(id);
                }
            }

            foreach (var v in root.GetProperty("variables").EnumerateArray())
            {
                pFacts.Variables[v.GetProperty("id").GetInt32()] = v.GetProperty("v").GetInt32();
            }

            foreach (var entry in root.GetProperty("actors").EnumerateArray())
            {
                var actor = pFacts.Actors.Actor(entry.GetProperty("id").GetInt32());
                if (actor == null)
                {
                    continue;
                }

                var lost = Result == MzBattleResult.Lose;
                var hp = entry.GetProperty("hp").GetInt32();
                actor.Hp = lost && hp <= 0 ? 1 : hp;
                actor.Mp = entry.GetProperty("mp").GetInt32();
                actor.Level = entry.GetProperty("level").GetInt32();
                actor.Exp.Clear();
                actor.Exp.Add(entry.GetProperty("exp").GetInt64());
                actor.SetSkills(entry.GetProperty("skills").EnumerateArray().Select(e => e.GetInt32()));
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Problem = "the battle outcome could not be read: " + ex.Message;
        }
    }

    private static void ReplaceBag(Dictionary<int, int> pTarget, JsonElement pBag)
    {
        pTarget.Clear();
        foreach (var item in pBag.EnumerateObject())
        {
            var count = item.Value.GetInt32();
            if (count > 0 && int.TryParse(item.Name, out var id))
            {
                pTarget[id] = count;
            }
        }
    }

    private bool Step(string pCall)
    {
        var answer = _host.Run(pCall, out var error);
        if (answer == null)
        {
            Problem = "the battle scripts failed: " + error;
            _view = new View { Phase = "done", Result = "escape" };
            return true;
        }

        Index = 0;
        return Take(answer);
    }

    private bool Take(string pJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(pJson);
            var r = doc.RootElement;
            var view = new View
            {
                Phase = r.GetProperty("phase").GetString() ?? "menu",
                Text = r.GetProperty("text").GetString() ?? "",
                Result = r.TryGetProperty("result", out var res) && res.ValueKind == JsonValueKind.String
                    ? res.GetString() : null,
            };
            foreach (var l in r.GetProperty("lines").EnumerateArray())
            {
                view.Lines.Add(l.GetString() ?? "");
            }

            foreach (var e in r.GetProperty("enabled").EnumerateArray())
            {
                view.Enabled.Add(e.GetBoolean());
            }

            foreach (var s in r.GetProperty("sprites").EnumerateArray())
            {
                view.Sprites.Add(new MzBattleSprite(
                    s.GetProperty("image").GetString() ?? "",
                    s.GetProperty("x").GetInt32(), s.GetProperty("y").GetInt32(),
                    s.GetProperty("alive").GetBoolean(), s.GetProperty("id").GetInt32()));
            }

            foreach (var f in r.GetProperty("fx").EnumerateArray())
            {
                view.Effects.Add(new MzBattleEffect(f.GetProperty("k").GetString() ?? "", f.GetProperty("i").GetInt32()));
            }

            _view = view;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Problem = "the battle view could not be read: " + ex.Message;
            return false;
        }
    }

    private static string BuildSync(MzBranchFacts pFacts)
    {
        using var stream = new System.IO.MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteNumber("gold", pFacts.Gold);
            w.WriteStartObject("items");
            foreach (var item in pFacts.Items)
            {
                w.WriteNumber(item.Key.ToString(), item.Value);
            }

            w.WriteEndObject();
            w.WriteStartObject("weapons");
            foreach (var item in pFacts.Weapons)
            {
                w.WriteNumber(item.Key.ToString(), item.Value);
            }

            w.WriteEndObject();
            w.WriteStartObject("armors");
            foreach (var item in pFacts.Armors)
            {
                w.WriteNumber(item.Key.ToString(), item.Value);
            }

            w.WriteEndObject();
            w.WriteStartArray("switches");
            foreach (var s in pFacts.Switches.Where(s => s.Value))
            {
                w.WriteNumberValue(s.Key);
            }

            w.WriteEndArray();
            w.WriteStartObject("variables");
            foreach (var v in pFacts.Variables)
            {
                w.WriteNumber(v.Key.ToString(), v.Value);
            }

            w.WriteEndObject();
            w.WriteStartArray("party");
            foreach (var id in pFacts.PartyMembers.OrderBy(i => i))
            {
                w.WriteNumberValue(id);
            }

            w.WriteEndArray();
            w.WriteStartObject("actors");
            foreach (var id in pFacts.PartyMembers.OrderBy(i => i))
            {
                var a = pFacts.Actors.Actor(id);
                if (a == null)
                {
                    continue;
                }

                w.WriteStartObject(id.ToString());
                w.WriteString("name", a.Name);
                w.WriteString("nickname", a.Nickname);
                w.WriteNumber("classId", a.ClassId);
                w.WriteNumber("level", Math.Max(1, a.Level));
                w.WriteNumber("exp", a.Exp.Count > 0 ? a.Exp[0] : -1);
                w.WriteNumber("hp", a.Hp);
                w.WriteNumber("mp", a.Mp);
                w.WriteStartArray("skills");
                foreach (var s in a.Skills)
                {
                    w.WriteNumberValue(s);
                }

                w.WriteEndArray();
                w.WriteStartArray("equips");
                foreach (var e in a.Equips())
                {
                    w.WriteNumberValue(e?.Id ?? 0);
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            w.WriteEndObject();
            w.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private sealed class View
    {
        public string Phase { get; set; } = "menu";
        public string Text { get; set; } = "";
        public string? Result { get; set; }
        public List<string> Lines { get; } = new();
        public List<bool> Enabled { get; } = new();
        public List<MzBattleSprite> Sprites { get; } = new();
        public List<MzBattleEffect> Effects { get; } = new();
    }

    /// <summary>
    /// The round loop, written against the engine's own classes. It is the part of
    /// <c>BattleManager</c> that decides who acts when, with the window code left out.
    /// </summary>
    public const string Script = """
var URPG = (function () {
    var S = null, S0 = null;
    function Msg() { return $dataSystem.terms.messages; }
    function Term(n) { return $dataSystem.terms.commands[n]; }
    function fmt(text) {
        var a = Array.prototype.slice.call(arguments, 1);
        return String(text).replace(/%([0-9]+)/g, function (m, n) {
            var v = a[Number(n) - 1]; return v === undefined ? m : v;
        }).replace(/\\G/g, $dataSystem.currencyUnit);
    }
    // Messages written for MV start with a space and follow the name ("is slain"), MZ ones carry %1.
    function named(name, text) {
        if (!text) { return null; }
        return String(text).indexOf('%1') >= 0 ? fmt(text, name) : name + text;
    }
    function party() { return $gameParty.members(); }
    function foes() { return $gameTroop.members().filter(function (e) { return e.isAppeared(); }); }
    function liveFoes() { return foes().filter(function (e) { return e.isAlive(); }); }
    function partyDead() { return party().every(function (a) { return !a.isAlive(); }); }
    function foesDead() { return liveFoes().length === 0; }
    function all() { return party().concat(foes()); }
    function status() {
        var lines = foes().map(function (e) {
            return e.name() + '  HP ' + e.hp + '/' + e.mhp + (e.isAlive() ? '' : '  (down)');
        });
        party().forEach(function (a) {
            var st = a.states().filter(function (s) { return s.id !== a.deathStateId(); })
                .map(function (s) { return s.name; });
            lines.push(a.name() + '  HP ' + a.hp + '/' + a.mhp + '  MP ' + a.mp + '/' + a.mmp
                + (st.length ? '  [' + st.join(', ') + ']' : ''));
        });
        return lines.join('\n');
    }
    function view() {
        var lines = [], enabled = [], text;
        if (S.phase === 'log' || S.phase === 'done') { text = S.log.slice(S.page * 3, S.page * 3 + 3).join('\n'); }
        else {
            text = status();
            S.menu.items.forEach(function (it) { lines.push(it.t); enabled.push(it.enabled !== false); });
        }
        return JSON.stringify({
            phase: S.phase, text: text, lines: lines, enabled: enabled, result: S.result,
            sprites: foes().map(function (e) {
                return { image: e.battlerName(), x: Math.round(e.screenX()), y: Math.round(e.screenY()),
                         alive: e.isAlive(), id: $gameTroop.members().indexOf(e) };
            }),
            fx: S.fx.splice(0, S.fx.length)
        });
    }
    function say(line) { if (line) { S.log.push(line); } }
    function showLog(after) { S.phase = 'log'; S.after = after; S.page = 0; if (S.log.length === 0) { advance(); } }
    function advance() {
        if ((S.page + 1) * 3 < S.log.length) { S.page++; return; }
        if (S.after === 'done') { S.phase = 'done'; }
        else if (S.after === 'input') { startInput(); }
        else if (S.after === 'pump') { afterMessage(); }
    }

    // No sound device in the sandbox: everything the engine asks of its audio managers is a no-op.
    [typeof SoundManager !== 'undefined' ? SoundManager : null,
     typeof AudioManager !== 'undefined' ? AudioManager : null].forEach(function (m) {
        if (!m) { return; }
        Object.keys(m).forEach(function (k) {
            if (typeof m[k] === 'function' && /^(play|stop|fade|replay|save|static|load|preload|check|update)/i.test(k)) {
                m[k] = function () { return null; };
            }
        });
    });

    function applySync(o) {
        DataManager.createGameObjects();
        $gameParty._weapons = {};
        $gameParty._armors = {};
        Object.keys(o.weapons).forEach(function (k) { if (o.weapons[k] > 0) { $gameParty._weapons[k] = o.weapons[k]; } });
        Object.keys(o.armors).forEach(function (k) { if (o.armors[k] > 0) { $gameParty._armors[k] = o.armors[k]; } });
        S0 = { switches: o.switches.slice(), variables: Object.keys(o.variables) };
        $gameParty._gold = o.gold;
        $gameParty._items = {};
        Object.keys(o.items).forEach(function (k) { if (o.items[k] > 0) { $gameParty._items[k] = o.items[k]; } });
        o.switches.forEach(function (id) { $gameSwitches.setValue(id, true); });
        Object.keys(o.variables).forEach(function (k) { $gameVariables.setValue(Number(k), o.variables[k]); });
        $gameParty._actors = o.party.slice();
        Object.keys(o.actors).forEach(function (k) {
            var d = o.actors[k], a = $gameActors.actor(Number(k));
            if (!a) { return; }
            if (d.name) { a._name = d.name; }
            if (d.nickname) { a._nickname = d.nickname; }
            if (d.classId > 0) { a._classId = d.classId; }
            a._level = d.level;
            a._exp = a._exp || {};
            a._exp[a._classId] = d.exp >= 0 ? d.exp : a.expForLevel(d.level);
            a._skills = [];
            if (d.skills.length === 0) { a.initSkills(); }
            else { d.skills.forEach(function (s) { a.learnSkill(s); }); }
            for (var i = 0; i < d.equips.length && i < a._equips.length; i++) {
                a._equips[i].setEquip(a.equipSlots()[i] === 1, d.equips[i]);
            }
            a._hp = d.hp >= 0 ? d.hp : 99999;
            a._mp = d.mp >= 0 ? d.mp : 99999;
            a.refresh();
        });
    }

    function begin(sync, troopId, canEscape, mz) {
        applySync(sync);
        $gameTroop.setup(troopId);
        BattleManager._actionBattlers = [];
        BattleManager._actionForcedBattler = null;
        BattleManager._phase = 'start';
        $gameParty.onBattleStart();
        $gameTroop.onBattleStart();
        S = { phase: 'log', after: 'input', fx: [], log: [], menu: null, actorIndex: -1, result: null,
              canEscape: canEscape, mz: mz, ratio: 0 };
        S.ratio = $gameTroop.agility() > 0 ? 0.5 * $gameParty.agility() / $gameTroop.agility() : 1;
        $gameTroop.enemyNames().forEach(function (n) { say(fmt(Msg().emerge, n)); });
        events(function () { if (!checkAbort()) { showLog('input'); } });
        return view();
    }

    function startInput() {
        S.log = [];
        BattleManager._phase = 'input';
        S.phase = 'menu';
        S.actorIndex = -1;
        party().forEach(function (a) { a.makeActions(); });
        nextActor();
    }
    function inputable(a) { return a.isAlive() && a.canInput(); }
    function nextActor() {
        var ps = party();
        for (var i = S.actorIndex + 1; i < ps.length; i++) {
            if (inputable(ps[i])) { S.actorIndex = i; openCommand(); return; }
        }
        resolveRound();
    }
    function previousActor() {
        var ps = party();
        for (var i = S.actorIndex - 1; i >= 0; i--) {
            if (inputable(ps[i])) { ps[i].makeActions(); S.actorIndex = i; openCommand(); return; }
        }
        openCommand();
    }
    function openCommand() {
        var a = party()[S.actorIndex], items = [];
        a.currentAction() || a.makeActions();
        items.push({ t: Term(2), k: 'attack', enabled: typeof a.canAttack === 'function' ? !!a.canAttack() : true });
        a.addedSkillTypes().forEach(function (id) { items.push({ t: $dataSystem.skillTypes[id], k: 'skill', v: id }); });
        items.push({ t: Term(3), k: 'guard', enabled: typeof a.canGuard === 'function' ? !!a.canGuard() : true });
        items.push({ t: Term(4), k: 'item' });
        if (S.canEscape) { items.push({ t: Term(1), k: 'escape' }); }
        S.phase = 'menu';
        S.menu = { kind: 'command', items: items };
    }
    function openSkills(stype) {
        var a = party()[S.actorIndex];
        var list = a.skills().filter(function (s) { return s.stypeId === stype; }).map(function (s) {
            var mp = a.skillMpCost(s), tp = a.skillTpCost(s);
            return { t: s.name + (mp > 0 ? '  ' + $dataSystem.terms.basic[5] + ' ' + mp : '')
                + (tp > 0 ? '  ' + $dataSystem.terms.basic[7] + ' ' + tp : ''),
                k: 'skill', v: s.id, enabled: a.canUse(s) };
        });
        if (list.length === 0) { list.push({ t: '-', k: 'none', enabled: false }); }
        S.menu = { kind: 'skill', items: list };
    }
    function openItems() {
        var a = party()[S.actorIndex];
        var list = $gameParty.items().filter(function (i) {
            return i.itypeId === 1 && (i.occasion === 0 || i.occasion === 1);
        }).map(function (i) {
            return { t: i.name + '  x' + $gameParty.numItems(i), k: 'item', v: i.id, enabled: a.canUse(i) };
        });
        if (list.length === 0) { list.push({ t: '-', k: 'none', enabled: false }); }
        S.menu = { kind: 'item', items: list };
    }
    function selectTarget() {
        var act = party()[S.actorIndex].currentAction(), list;
        if (act.isForOpponent()) {
            list = [];
            $gameTroop.members().forEach(function (e, i) {
                if (e.isAppeared() && e.isAlive()) { list.push({ t: e.name(), k: 'target', v: i }); }
            });
        } else {
            list = party().map(function (m, i) { return { t: m.name(), k: 'target', v: i }; });
            if (!act.isForDeadFriend()) { list = list.filter(function (it) { return party()[it.v].isAlive(); }); }
            else { list = list.filter(function (it) { return !party()[it.v].isAlive(); }); }
        }
        if (list.length === 0) { list.push({ t: '-', k: 'none', enabled: false }); }
        S.menu = { kind: 'target', items: list };
    }
    function afterPick() {
        var act = party()[S.actorIndex].currentAction();
        if (act.needsSelection()) { selectTarget(); } else { nextActor(); }
    }

    function confirm(i) {
        if (S.phase === 'log') { advance(); return view(); }
        if (S.phase !== 'menu') { return view(); }
        var it = S.menu.items[i];
        if (!it || it.enabled === false || it.k === 'none') { return view(); }
        if (S.menu.kind === 'choice') {
            $gameMessage.onChoice(it.v);
            $gameMessage.clear();
            S.log = [];
            pump();
            return view();
        }
        var act = party()[S.actorIndex].currentAction();
        if (S.menu.kind === 'command') {
            if (it.k === 'attack') { act.setAttack(); selectTarget(); }
            else if (it.k === 'guard') { act.setGuard(); nextActor(); }
            else if (it.k === 'skill') { openSkills(it.v); }
            else if (it.k === 'item') { openItems(); }
            else if (it.k === 'escape') { tryEscape(); }
        } else if (S.menu.kind === 'skill') { act.setSkill(it.v); afterPick(); }
        else if (S.menu.kind === 'item') { act.setItem(it.v); afterPick(); }
        else if (S.menu.kind === 'target') { act.setTarget(it.v); nextActor(); }
        return view();
    }
    function cancel() {
        if (S.phase !== 'menu' || S.menu.kind === 'choice') { return view(); }
        if (S.menu.kind === 'command') { previousActor(); } else { openCommand(); }
        return view();
    }

    function tryEscape() {
        S.log = [];
        say(fmt(Msg().escapeStart, $gameParty.name()));
        if (Math.random() < S.ratio) {
            S.result = 'escape';
            finishBattle();
            showLog('done');
        } else {
            S.ratio += 0.1;
            say(Msg().escapeFailure);
            party().forEach(function (a) { a.clearActions(); });
            resolveRound();
        }
    }

    function actionText(s, item) {
        if (DataManager.isSkill(item)) {
            if (item.message1) {
                say(S.mz ? fmt(item.message1, s.name(), item.name) : s.name() + fmt(item.message1, item.name));
            }
            if (item.message2) { say(fmt(item.message2, item.name)); }
        } else {
            say(fmt(Msg().useItem, s.name(), item.name));
        }
    }
    function hpText(t) {
        var r = t.result(), n = r.hpDamage, a = t.isActor(), M = Msg();
        if (n > 0 && r.drain) { return fmt(a ? M.actorDrain : M.enemyDrain, t.name(), $dataSystem.terms.basic[2], n); }
        if (n > 0) { return fmt(a ? M.actorDamage : M.enemyDamage, t.name(), n); }
        if (n < 0) { return fmt(a ? M.actorRecovery : M.enemyRecovery, t.name(), $dataSystem.terms.basic[2], -n); }
        return fmt(a ? M.actorNoDamage : M.enemyNoDamage, t.name());
    }
    function mpText(t) {
        var r = t.result(), n = r.mpDamage, a = t.isActor(), M = Msg();
        if (n > 0) { return fmt(a ? M.actorLoss : M.enemyLoss, t.name(), $dataSystem.terms.basic[4], n); }
        if (n < 0) { return fmt(a ? M.actorGain : M.enemyGain, t.name(), $dataSystem.terms.basic[4], -n); }
        return null;
    }
    function stateText(t) {
        var r = t.result();
        r.addedStateObjects().forEach(function (st) {
            say(named(t.name(), t.isActor() ? st.message1 : st.message2));
        });
        r.removedStateObjects().forEach(function (st) { say(named(t.name(), st.message4)); });
    }
    function resultText(t) {
        var r = t.result(), M = Msg();
        if (!r.used) { return; }
        if (!t.isActor()) {
            var idx = $gameTroop.members().indexOf(t);
            if (r.hpDamage > 0 && !r.missed && !r.evaded) { S.fx.push({ k: t.isAlive() ? 'hit' : 'collapse', i: idx }); }
        } else if (r.hpDamage > 0 && !r.missed && !r.evaded) { S.fx.push({ k: 'shake', i: 0 }); }
        if (r.critical) { say(t.isActor() ? M.criticalToActor : M.criticalToEnemy); }
        if (r.missed) {
            say(r.physical ? fmt(t.isActor() ? M.actorNoHit : M.enemyNoHit, t.name()) : fmt(M.actionFailure, t.name()));
        } else if (r.evaded) {
            say(fmt(r.physical ? M.evasion : M.magicEvasion, t.name()));
        } else {
            if (r.hpAffected) { say(hpText(t)); }
            if (t.isAlive() && r.mpDamage !== 0) { say(mpText(t)); }
            stateText(t);
            if (r.isHit() && !r.success) { say(fmt(M.actionFailure, t.name())); }
        }
    }
    function doAction(s, act) {
        var item = act.item();
        actionText(s, item);
        s.useItem(item);
        act.applyGlobal();
        act.makeTargets().forEach(function (target) {
            for (var n = 0; n < act.numRepeats(); n++) {
                var t = target;
                if (t.isDying() && !act.isCertainHit() && t.friendsUnit().substituteBattler) {
                    var sub = t.friendsUnit().substituteBattler();
                    if (sub && sub !== t) { say(fmt(Msg().substitute, sub.name(), t.name())); t = sub; }
                }
                if (Math.random() < act.itemCnt(t)) {
                    var back = new Game_Action(t);
                    back.setAttack();
                    say(fmt(Msg().counterAttack, t.name()));
                    back.apply(s);
                    resultText(s);
                    s.refresh();
                } else if (Math.random() < act.itemMrf(t)) {
                    say(fmt(Msg().magicReflection, t.name()));
                    act.apply(s);
                    resultText(s);
                    s.refresh();
                } else {
                    act.apply(t);
                    resultText(t);
                    t.refresh();
                }
            }
        });
    }
    function over() { return partyDead() || foesDead(); }

    function resolveRound() {
        liveFoes().forEach(function (e) { e.makeActions(); });
        S.subjects = all();
        S.subjects.forEach(function (b) { b.makeSpeed(); });
        S.subjects.sort(function (a, b) { return b.speed() - a.speed(); });
        S.qi = 0;
        BattleManager._phase = 'turn';
        events(roundStep);
    }
    function roundStep() {
        if (checkAbort()) { return; }
        while (S.qi < S.subjects.length && !over()) {
            var s = S.subjects[S.qi++];
            if (!s.isAlive()) { continue; }
            var guard = 0;
            while (s.currentAction() && guard++ < 10) {
                var act = s.currentAction();
                act.prepare();
                if (act.isValid()) { doAction(s, act); }
                s.removeCurrentAction();
                if (over() || !s.isAlive()) { break; }
            }
            s.clearActions();
            s.onAllActionsEnd();
            stateText(s);
            events(roundStep);
            return;
        }
        endRound();
    }
    function endRound() {
        if (!over()) {
            all().forEach(function (b) {
                if (!b.isAlive()) { return; }
                b.onTurnEnd();
                var r = b.result();
                if (r.hpAffected && r.hpDamage !== 0) { say(hpText(b)); }
                stateText(b);
            });
            $gameTroop.increaseTurn();
            BattleManager._phase = 'turnEnd';
            events(settle);
        } else { settle(); }
    }
    function settle() {
        if (checkAbort()) { return; }
        if (foesDead()) { victory(); }
        else if (partyDead()) {
            S.result = 'lose';
            say(fmt(Msg().defeat, $gameParty.name()));
            finishBattle();
        }
        showLog(S.result ? 'done' : 'input');
    }
    function checkAbort() {
        if (BattleManager.isAborting && BattleManager.isAborting()) {
            S.result = 'escape';
            finishBattle();
            showLog('done');
            return true;
        }
        return false;
    }

    // ---- troop event pages: the engine's own interpreter, between the actions
    function plain(text) {
        var t = Window_Base.prototype.convertEscapeCharacters.call(Window_Base.prototype, String(text));
        return t.replace(/\u001b[A-Za-z]+\[\d*\]/g, '').replace(/\u001b[.|!<>^{}$]/g, '');
    }
    function events(next) {
        S.next = next;
        pump();
    }
    function pump() {
        var setups = 0;
        for (var guard = 0; guard < 6000; guard++) {
            if ($gameMessage.isBusy()) { presentMessage(); return; }
            $gameTroop.updateInterpreter();
            if (BattleManager._actionForcedBattler) { runForced(); continue; }
            if (BattleManager.isAborting && BattleManager.isAborting()) { break; }
            if ($gameTroop.isEventRunning()) { continue; }
            if (setups < 8) { setups++; if ($gameTroop.setupBattleEvent() || $gameTroop.isEventRunning()) { continue; } }
            break;
        }
        var n = S.next; S.next = null;
        if (n) { n(); }
    }
    function runForced() {
        var s = BattleManager._actionForcedBattler;
        BattleManager._actionForcedBattler = null;
        var act = s.currentAction();
        if (act && s.isAlive()) {
            act.prepare();
            if (act.isValid()) { doAction(s, act); }
            s.removeCurrentAction();
        }
    }
    function presentMessage() {
        if ($gameMessage.hasText()) {
            plain($gameMessage.allText()).split('\n').forEach(function (l) { say(l); });
        }
        S.phase = 'log';
        S.after = 'pump';
        S.page = 0;
        if (S.log.length === 0) { afterMessage(); }
    }
    function afterMessage() {
        if ($gameMessage.isChoice()) {
            S.phase = 'menu';
            S.menu = { kind: 'choice', items: $gameMessage.choices().map(function (c, i) {
                return { t: plain(c), k: 'choice', v: i };
            }) };
            return;
        }
        if ($gameMessage.isNumberInput()) { $gameVariables.setValue($gameMessage.numInputVariableId(), 0); }
        else if ($gameMessage.isItemChoice()) { $gameVariables.setValue($gameMessage.itemChoiceVariableId(), 0); }
        $gameMessage.clear();
        S.log = [];
        pump();
    }

    function victory() {
        S.result = 'win';
        var M = Msg();
        say(fmt(M.victory, $gameParty.name()));
        var exp = $gameTroop.expTotal(), gold = $gameTroop.goldTotal(), drops = $gameTroop.makeDropItems();
        if (exp > 0) { say(fmt(M.obtainExp, exp, $dataSystem.terms.basic[8])); }
        if (gold > 0) { say(fmt(M.obtainGold, gold)); }
        drops.forEach(function (d) { say(fmt(M.obtainItem, d.name)); });
        $gameParty.gainGold(gold);
        drops.forEach(function (d) { $gameParty.gainItem(d, 1); });
        $gameParty.allMembers().forEach(function (a) {
            var level = a.level, known = a.skills().map(function (k) { return k.id; });
            a.gainExp(exp);
            if (a.level > level) {
                say(fmt(M.levelUp, a.name(), $dataSystem.terms.basic[0], a.level));
                a.skills().forEach(function (k) {
                    if (known.indexOf(k.id) < 0) { say(fmt(M.obtainSkill, k.name)); }
                });
            }
        });
        $gameMessage.clear();
        finishBattle();
    }
    function finishBattle() {
        $gameParty.onBattleEnd();
        $gameTroop.onBattleEnd();
    }
    function finish() {
        return JSON.stringify({
            gold: $gameParty.gold(),
            items: $gameParty._items,
            weapons: $gameParty._weapons,
            armors: $gameParty._armors,
            switches: (S0 ? S0.switches : []).concat($gameSwitches._data.map(function (v, i) { return v ? i : 0; })
                .filter(function (i) { return i > 0; })).filter(function (v, i, a) { return a.indexOf(v) === i; })
                .map(function (id) { return { id: id, on: !!$gameSwitches.value(id) }; }),
            variables: $gameVariables._data.map(function (v, i) { return { id: i, v: v }; })
                .filter(function (e) { return e.id > 0 && typeof e.v === 'number'; }),
            actors: $gameParty.allMembers().map(function (a) {
                return { id: a.actorId(), hp: a.hp, mp: a.mp, level: a.level, exp: a.currentExp(),
                         skills: a._skills.slice() };
            })
        });
    }
    return { begin: begin, confirm: confirm, cancel: cancel, finish: finish };
})();
""";
}
