using Godot;
using UniversalRPG.Rm2k.Simulation;
using System;

namespace UniversalRPG.App;

/// <summary>
/// And the battle, drawn from the state and not from a screen of its
/// own.
/// </summary>
/// <remarks>
/// <para>
/// <strong>And this exists because the launcher drew the map and the
/// message and nothing else.</strong> --
/// <strong><c>IsBattleActive</c> appeared in no file under
/// <c>app/ui</c></strong>, -- <strong>and a battle that happens but
/// cannot be seen is indistinguishable from a battle that did
/// not happen.</strong>
/// </para>
/// <para>
/// <strong>And it draws the truth</strong>: one figure per living
/// member, its name and its hit points, -- <strong>and the numbers
/// come from the state's members</strong>, -- <strong>which are the
/// game's own numbers out of <c>RPG_RT.ldb</c>.</strong>
/// </para>
/// <para>
/// <strong>And a dead member is not drawn at all</strong>, --
/// <strong>because a figure standing there with no health is a
/// figure the game never put there.</strong>
/// </para>
/// </remarks>
public partial class Rm2kBattleView : Control
{
    private const int ZeilenHoehe = 22;

    private GameSimulationState? _zustand;

    /// <summary>And it takes the state.</summary>
    public void SetzeZustand(GameSimulationState? pZustand)
    {
        _zustand = pZustand;
    }

    /// <summary>And whether the battle is running at all.</summary>
    /// <remarks>
    /// <strong>And this is the one question a caller should have to
    /// ask.</strong>
    /// </remarks>
    public bool LaeuftEinKampf()
    {
        return _zustand != null && _zustand.IsBattleActive;
    }

    /// <summary>
    /// And how many members are still standing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And it counts through <c>CanMonsterAct</c></strong>,
    /// -- <strong>because that is the question the interpreter
    /// asks</strong>, -- <strong>and a view that counted members
    /// would show a fallen enemy as alive.</strong>
    /// </para>
    /// </remarks>
    public int LebendeGegner()
    {
        if (_zustand == null)
        {
            return 0;
        }

        var anzahl = 0;
        for (var i = 0; i < _zustand.TroopMembers.Count; i++)
        {
            if (_zustand.CanMonsterAct(i))
            {
                anzahl++;
            }
        }

        return anzahl;
    }

    public override void _Draw()
    {
        if (_zustand == null || !_zustand.IsBattleActive)
        {
            return;
        }

        if (_zustand.ActiveBattle is { Gauge: true } gauge)
        {
            DrawGaugeBattle(gauge);
            return;
        }

        var y = 24;
        // **Und  die  Beschriftung  ist  englisch  und  nicht
        //  uebersetzt** -- **und  das  ist  die  Konvention  der
        //  Nachbarvorschau** (`No parsed RM2K map`), --
        // **und  ein  deutsches  Wort  hier  waere  eine
        //  Inkonsistenz  und  keine  Verbesserung.**
        DrawString(ThemeDB.FallbackFont, new Vector2(12, y), "Battle",
            HorizontalAlignment.Left, -1, 18, new Color("f5f0ff"));
        y += ZeilenHoehe + 6;

        for (var i = 0; i < _zustand.TroopMembers.Count; i++)
        {
            var gegner = _zustand.TroopMembers[i];
            var lebendig = _zustand.CanMonsterAct(i);
            var hp = _zustand.MonsterHp(i);
            var maxHp = _zustand.MonsterMaxHp(i);
            var name = gegner.ContainsKey("name")
                ? gegner["name"].AsString() : "(ohne Namen)";

            var farbe = lebendig
                ? new Color("f5f0ff") : new Color("8f8a99");
            DrawString(ThemeDB.FallbackFont, new Vector2(20, y),
                $"{i + 1}. {name}   {hp}/{maxHp}",
                HorizontalAlignment.Left, -1, 14, farbe);
            y += ZeilenHoehe;
        }

        if (_zustand.TroopMembers.Count == 0)
        {
            // **Und  das  ist  der  Fall,  der  nie  eintreten
            //  darf** -- **und  wenn  er  es  doch  tut,  steht  hier,
            //  warum**, -- **und  nicht  eine  leere  Box.**
            DrawString(ThemeDB.FallbackFont, new Vector2(20, y),
                "no monster in this encounter",
                HorizontalAlignment.Left, -1, 14,
                new Color("e8a24a"));
            y += ZeilenHoehe;
        }

        // **Und  der  Zug  gehoert  in  die  Anzeige** -- **denn  ein
        //  Kampf,  der  nicht  zeigt,  wessen  Zug  es  ist,  ist
        //  ein  Kampf,  in  dem  der  Spieler  nicht  eingreifen
        //  kann.**
        DrawController(y + ZeilenHoehe + 14);
        var dran = Rm2kZugfolge.Naechster(_zustand);
        var wer = dran >= 0 && dran < _zustand.TroopMembers.Count
            ? _zustand.TroopMembers[dran]["name"].AsString()
            : "(niemand)";
        DrawString(ThemeDB.FallbackFont, new Vector2(20, y + 6),
            $"Turn {_zustand.BattleTurn}   "
            + $"Troop {_zustand.ActiveTroopId}   "
            + $"Outcome {_zustand.BattleSubcommand}   "
            + $"Acting: {wer}",
            HorizontalAlignment.Left, -1, 13,
            new Color("b6b0c2"));
    }

    private static string CommandLabel(Rm2kBattleController.Command pCommand) => pCommand switch
    {
        Rm2kBattleController.Command.Attack => "Attack",
        Rm2kBattleController.Command.Skill => "Skill",
        Rm2kBattleController.Command.Item => "Item",
        Rm2kBattleController.Command.Defend => "Defend",
        _ => "Escape",
    };

    private string DbName(string pTable, int pId)
    {
        if (_zustand != null && _zustand.DatabaseData.ContainsKey(pTable))
        {
            foreach (var raw in _zustand.DatabaseData[pTable].AsGodotArray())
            {
                var e = raw.AsGodotDictionary();
                if (e.ContainsKey("id") && e["id"].AsInt32() == pId && e.ContainsKey("name"))
                {
                    return e["name"].AsString();
                }
            }
        }

        return pTable + " " + pId;
    }

    /// <summary>Party rows, the active menu and the last log lines.</summary>
    private void DrawController(int pY)
    {
        var c = _zustand?.ActiveBattle;
        if (c == null || _zustand == null)
        {
            return;
        }

        var font = ThemeDB.FallbackFont;
        var y = pY;
        for (var i = 0; i < _zustand.PartyMemberIds.Count; i++)
        {
            var id = _zustand.PartyMemberIds[i];
            var name = _zustand.GetActorName(id);
            var v = _zustand.GetOrCreateActorValues(id);
            var mark = i == c.HeroSlot && c.CurrentStage != Rm2kBattleController.Stage.Acting ? "> " : "  ";
            DrawString(font, new Vector2(20, y),
                $"{mark}{(name.Length > 0 ? name : "Hero " + id)}  HP {_zustand.GetActorCurrentHp(id)}/{v.BaseMaxHp}  SP {_zustand.GetActorCurrentSp(id)}/{v.BaseMaxSp}",
                HorizontalAlignment.Left, -1, 14, new Color("d8f0ff"));
            y += ZeilenHoehe;
        }

        y += 6;
        var options = new System.Collections.Generic.List<string>();
        switch (c.CurrentStage)
        {
            case Rm2kBattleController.Stage.Command:
                foreach (var m in c.Menu) options.Add(CommandLabel(m));
                break;
            case Rm2kBattleController.Stage.SkillList:
                foreach (var id in c.ListIds) options.Add(DbName("skills", id));
                break;
            case Rm2kBattleController.Stage.ItemList:
                foreach (var id in c.ListIds)
                {
                    _zustand.ItemCounts.TryGetValue(id, out var n);
                    options.Add(DbName("items", id) + " x" + n);
                }
                break;
            case Rm2kBattleController.Stage.Target:
                foreach (var t in c.Targets)
                {
                    options.Add(c.TargetsAreHeroes
                        ? _zustand.GetActorName(_zustand.PartyMemberIds[t])
                        : _zustand.TroopMembers[t]["name"].AsString());
                }
                break;
        }

        if (c.CurrentStage != Rm2kBattleController.Stage.Acting
            && options.Count == 0 && c.CurrentStage != Rm2kBattleController.Stage.Ended)
        {
            options.Add("(nothing to choose)");
        }

        for (var i = 0; i < options.Count; i++)
        {
            var selected = i == c.Cursor;
            DrawString(font, new Vector2(40, y),
                (selected ? "> " : "  ") + options[i],
                HorizontalAlignment.Left, -1, 15,
                selected ? new Color("ffe08a") : new Color("f5f0ff"));
            y += ZeilenHoehe;
        }

        y += 6;
        var log = c.Log;
        for (var i = System.Math.Max(0, log.Count - 4); i < log.Count; i++)
        {
            DrawString(font, new Vector2(20, y), log[i],
                HorizontalAlignment.Left, -1, 13, new Color("b6b0c2"));
            y += ZeilenHoehe - 2;
        }
    }

    /// <summary>
    /// The side-view gauge battle: enemies on the left, the party on the right
    /// with their time bars, the command window and the message log below.
    /// Battler graphics are not drawn yet; every battler is a labelled block.
    /// </summary>
    private void DrawGaugeBattle(Rm2kBattleController pBattle)
    {
        var st = _zustand!;
        var font = ThemeDB.FallbackFont;
        var w = Size.X;
        var h = Size.Y;
        DrawRect(new Rect2(0, 0, w, h), new Color(0.06f, 0.07f, 0.16f, 0.92f));
        var top = 12f;
        var rowH = Math.Max(34f, (h - 150f) / Math.Max(4, st.TroopMembers.Count));
        for (var i = 0; i < st.TroopMembers.Count; i++)
        {
            var y = top + i * rowH;
            var alive = st.CanMonsterAct(i);
            DrawRect(new Rect2(16, y, 90, rowH - 6), alive ? new Color("7a3b3b") : new Color("3b3b3b"));
            DrawString(font, new Vector2(22, y + 18), st.TroopMembers[i]["name"].AsString(),
                HorizontalAlignment.Left, 80, 13, Colors.White);
            DrawString(font, new Vector2(22, y + 34), $"{st.MonsterHp(i)}/{st.MonsterMaxHp(i)}",
                HorizontalAlignment.Left, 80, 12, new Color("ffd0d0"));
            DrawBar(new Rect2(112, y + 8, 60, 6), pBattle.GaugeOf(false, i), Rm2kBattleController.GaugeFull, new Color("e0a040"));
        }

        for (var i = 0; i < st.PartyMemberIds.Count; i++)
        {
            var id = st.PartyMemberIds[i];
            var y = top + i * 54f;
            var x = w - 190f;
            var choosing = pBattle.CurrentStage is Rm2kBattleController.Stage.Command
                or Rm2kBattleController.Stage.SkillList or Rm2kBattleController.Stage.ItemList
                or Rm2kBattleController.Stage.Target;
            DrawRect(new Rect2(x, y, 176, 48), choosing && i == pBattle.HeroSlot ? new Color("4a7aa8") : new Color("2c3a52"));
            var v = st.GetOrCreateActorValues(id);
            var name = st.GetActorName(id);
            DrawString(font, new Vector2(x + 6, y + 15), name.Length > 0 ? name : "Hero " + id,
                HorizontalAlignment.Left, 80, 13, Colors.White);
            DrawString(font, new Vector2(x + 6, y + 31), $"HP {st.GetActorCurrentHp(id)}/{v.BaseMaxHp}",
                HorizontalAlignment.Left, 100, 12, new Color("d8f0ff"));
            DrawString(font, new Vector2(x + 90, y + 31), $"SP {st.GetActorCurrentSp(id)}/{v.BaseMaxSp}",
                HorizontalAlignment.Left, 80, 12, new Color("b8d8ff"));
            DrawBar(new Rect2(x + 6, y + 38, 164, 6), pBattle.GaugeOf(true, i), Rm2kBattleController.GaugeFull, new Color("60c0ff"));
        }

        var menuTop = h - 118f;
        DrawRect(new Rect2(8, menuTop, 150, 110), new Color(0.1f, 0.12f, 0.3f, 0.95f));
        var options = new System.Collections.Generic.List<string>();
        switch (pBattle.CurrentStage)
        {
            case Rm2kBattleController.Stage.Command:
                foreach (var m in pBattle.Menu) options.Add(m.ToString());
                break;
            case Rm2kBattleController.Stage.SkillList:
                foreach (var id in pBattle.ListIds) options.Add(DbName("skills", id));
                break;
            case Rm2kBattleController.Stage.ItemList:
                foreach (var id in pBattle.ListIds) options.Add(DbName("items", id));
                break;
            case Rm2kBattleController.Stage.Target:
                foreach (var t in pBattle.Targets)
                    options.Add(pBattle.TargetsAreHeroes ? st.GetActorName(st.PartyMemberIds[t]) : st.TroopMembers[t]["name"].AsString());
                break;
        }

        for (var i = 0; i < options.Count && i < 5; i++)
        {
            DrawString(font, new Vector2(16, menuTop + 20 + i * 20),
                (i == pBattle.Cursor ? "> " : "  ") + options[i], HorizontalAlignment.Left, 136, 14,
                i == pBattle.Cursor ? new Color("ffe08a") : Colors.White);
        }

        var log = pBattle.Log;
        for (var i = Math.Max(0, log.Count - 4); i < log.Count; i++)
        {
            DrawString(font, new Vector2(170, menuTop + 20 + (i - Math.Max(0, log.Count - 4)) * 20), log[i],
                HorizontalAlignment.Left, w - 180, 13, new Color("d0d0e0"));
        }
    }

    private void DrawBar(Rect2 pRect, int pValue, int pMax, Color pColor)
    {
        DrawRect(pRect, new Color(0, 0, 0, 0.6f));
        DrawRect(new Rect2(pRect.Position, new Vector2(pRect.Size.X * Math.Clamp(pValue / (float)pMax, 0f, 1f), pRect.Size.Y)), pColor);
    }
}
