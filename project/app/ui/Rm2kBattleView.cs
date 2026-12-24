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
    private Rm2kBattleArt? _art;
    private string? _artRoot;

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

        DrawField(_zustand, Size.X, Size.Y);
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
        DrawField(st, w, h);
        var top = 8f;
        for (var i = 0; i < st.TroopMembers.Count; i++)
        {
            var y = top + i * 30f;
            var alive = st.CanMonsterAct(i);
            DrawRect(new Rect2(6, y, 118, 26), new Color(0f, 0f, 0.1f, 0.7f));
            DrawString(font, new Vector2(10, y + 12), st.TroopMembers[i]["name"].AsString(),
                HorizontalAlignment.Left, 108, 12, alive ? Colors.White : new Color("808080"));
            DrawString(font, new Vector2(10, y + 24), $"{st.MonsterHp(i)}/{st.MonsterMaxHp(i)}",
                HorizontalAlignment.Left, 60, 11, new Color("ffd0d0"));
            DrawBar(new Rect2(66, y + 17, 52, 5), pBattle.GaugeOf(false, i), Rm2kBattleController.GaugeFull, new Color("e0a040"));
        }

        for (var i = 0; i < st.PartyMemberIds.Count; i++)
        {
            var id = st.PartyMemberIds[i];
            var rowH = 44f;
            var y = h - 14f - (st.PartyMemberIds.Count - i) * rowH;
            var x = w - 186f;
            var choosing = pBattle.CurrentStage is Rm2kBattleController.Stage.Command
                or Rm2kBattleController.Stage.SkillList or Rm2kBattleController.Stage.ItemList
                or Rm2kBattleController.Stage.Target;
            DrawRect(new Rect2(x, y, 178, rowH - 4), choosing && i == pBattle.HeroSlot ? new Color("4a7aa8") : new Color(0.1f, 0.14f, 0.3f, 0.85f));
            var v = st.GetOrCreateActorValues(id);
            var name = st.GetActorName(id);
            DrawString(font, new Vector2(x + 6, y + 13), name.Length > 0 ? name : "Hero " + id,
                HorizontalAlignment.Left, 80, 12, Colors.White);
            DrawString(font, new Vector2(x + 6, y + 27), $"HP {st.GetActorCurrentHp(id)}/{v.BaseMaxHp}",
                HorizontalAlignment.Left, 100, 11, new Color("d8f0ff"));
            DrawString(font, new Vector2(x + 92, y + 27), $"SP {st.GetActorCurrentSp(id)}/{v.BaseMaxSp}",
                HorizontalAlignment.Left, 80, 11, new Color("b8d8ff"));
            DrawBar(new Rect2(x + 6, y + 32, 164, 5), pBattle.GaugeOf(true, i), Rm2kBattleController.GaugeFull, new Color("60c0ff"));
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
        var first = Math.Max(0, log.Count - 4);
        DrawRect(new Rect2(164, menuTop, Math.Max(40f, w - 360f), 110), new Color(0f, 0f, 0.1f, 0.6f));
        for (var i = first; i < log.Count; i++)
        {
            DrawString(font, new Vector2(170, menuTop + 20 + (i - first) * 20), log[i],
                HorizontalAlignment.Left, Math.Max(40f, w - 370f), 12, new Color("d0d0e0"));
        }
    }

    /// <summary>
    /// The battlefield: backdrop, enemy pictures at their troop positions and,
    /// for the gauge battle, the heroes at their battle positions. The field is
    /// 320x240 and scaled to the view. A missing picture is a labelled block.
    /// </summary>
    private void DrawField(GameSimulationState pState, float pW, float pH)
    {
        if (_artRoot != pState.GameRoot)
        {
            _artRoot = pState.GameRoot;
            _art = string.IsNullOrEmpty(_artRoot) ? null : new Rm2kBattleArt(_artRoot);
        }

        var scale = Math.Min(pW / 320f, pH / 240f);
        var font = ThemeDB.FallbackFont;
        var back = _art?.Backdrop(pState.BattleBackground);
        if (back != null)
        {
            DrawTextureRect(back, new Rect2(0, 0, 320 * scale, 240 * scale), false);
        }

        for (var i = 0; i < pState.TroopMembers.Count; i++)
        {
            var m = pState.TroopMembers[i];
            if (m.ContainsKey("invisible") && (bool)m["invisible"])
            {
                continue;
            }

            var x = m.ContainsKey("x") ? m["x"].AsInt32() : 60;
            var y = m.ContainsKey("y") ? m["y"].AsInt32() : 80 + i * 30;
            var tex = _art?.Monster(m.ContainsKey("battler_name") ? m["battler_name"].AsString() : "");
            var alive = pState.CanMonsterAct(i);
            if (tex != null)
            {
                // Troop positions are the picture's bottom centre.
                var size = tex.GetSize() * scale;
                DrawTextureRect(tex, new Rect2(x * scale - size.X / 2, y * scale - size.Y, size.X, size.Y), false,
                    alive ? Colors.White : new Color(1, 1, 1, 0.25f));
            }
            else
            {
                var r = new Rect2(x * scale - 24 * scale, y * scale - 40 * scale, 48 * scale, 40 * scale);
                DrawRect(r, alive ? new Color("7a3b3b") : new Color("3b3b3b"));
                DrawString(font, r.Position + new Vector2(2, 14), m["name"].AsString(),
                    HorizontalAlignment.Left, r.Size.X - 4, 11, Colors.White);
            }
        }

        var battle = pState.ActiveBattle;
        if (battle is { Gauge: true })
        {
            DrawHeroes(pState, battle, scale);
        }

        if (battle != null)
        {
            DrawEffects(pState, battle, scale);
        }
    }

    /// <summary>
    /// Where a hero stands on the 320x240 field. APPROXIMATION: actor
    /// battle_x/battle_y; heroes that share a spot are staggered by slot.
    /// </summary>
    private Vector2 HeroSpot(GameSimulationState pState, int pSlot)
    {
        var (_, x, y) = Rm2kBattleAnimations.ActorBattleInfo(pState.DatabaseData, pState.PartyMemberIds[pSlot]);
        for (var i = 0; i < pSlot; i++)
        {
            var (_, ox, oy) = Rm2kBattleAnimations.ActorBattleInfo(pState.DatabaseData, pState.PartyMemberIds[i]);
            if (ox == x && oy == y)
            {
                y += 28 * pSlot;
                x += 12 * pSlot;
                break;
            }
        }

        return new Vector2(x, y);
    }

    private void DrawHeroes(GameSimulationState pState, Rm2kBattleController pBattle, float pScale)
    {
        for (var i = 0; i < pState.PartyMemberIds.Count; i++)
        {
            var id = pState.PartyMemberIds[i];
            var spot = HeroSpot(pState, i);
            var dead = pState.GetActorCurrentHp(id) <= 0;
            var tint = dead ? new Color(1, 1, 1, 0.5f) : Colors.White;
            var pose = pBattle.PoseOf(i);
            var (animId, _, _) = Rm2kBattleAnimations.ActorBattleInfo(pState.DatabaseData, id);
            Texture2D? figure = null;
            var size = new Vector2(24, 32);
            if (animId > 0 && pBattle.Battlers.TryGetValue(animId, out var poses) && pose < poses.Count
                && poses[pose].AnimationType == 0)
            {
                // APPROXIMATION: 48x48 figures, three frames across, the pose's index picks the row.
                var sheet = _art?.BattleChar(poses[pose].Sheet);
                if (sheet != null)
                {
                    var column = pose == Rm2kBattleController.PoseIdle ? new[] { 0, 1, 2, 1 }[pBattle.Tick / 10 % 4]
                        : Math.Min(2, (pBattle.Tick % Rm2kBattleController.PoseFrames) / 10);
                    figure = new AtlasTexture
                    {
                        Atlas = sheet,
                        Region = new Rect2(column * 48, poses[pose].Index * 48, 48, 48),
                    };
                    size = new Vector2(48, 48);
                }
            }

            if (figure == null)
            {
                // Fallback: the map charset, facing left.
                var values = pState.GetOrCreateActorValues(id);
                figure = _art?.CharFrame(values.SpriteName, values.SpriteIndex, 1);
            }

            var rect = new Rect2((spot.X - size.X / 2) * pScale, (spot.Y - size.Y) * pScale, size.X * pScale, size.Y * pScale);
            if (figure != null)
            {
                DrawTextureRect(figure, rect, false, tint);
            }
            else
            {
                DrawRect(rect, new Color("3b5a7a"));
            }
        }
    }

    private void DrawEffects(GameSimulationState pState, Rm2kBattleController pBattle, float pScale)
    {
        foreach (var effect in pBattle.Effects)
        {
            var frame = pBattle.FrameOf(effect);
            var animation = effect.Animation;
            if (frame < 0 || frame >= animation.Frames.Count)
            {
                continue;
            }

            var sheet = _art?.Animation(animation.Sheet, animation.Large);
            if (sheet == null)
            {
                continue;
            }

            // The target's point: the picture's bottom centre, moved by the animation's position
            // (0 top, 1 middle, 2 bottom). APPROXIMATION: monsters are 40 high, heroes 32.
            Vector2 foot;
            float height;
            if (effect.OnHero)
            {
                foot = HeroSpot(pState, effect.Index);
                height = 32;
            }
            else
            {
                var m = pState.TroopMembers[effect.Index];
                foot = new Vector2(m.ContainsKey("x") ? m["x"].AsInt32() : 60, m.ContainsKey("y") ? m["y"].AsInt32() : 80);
                height = 40;
            }

            var center = foot + new Vector2(0, animation.Position switch { 0 => -height, 1 => -height / 2, _ => 0 });
            var cell = animation.CellSize;
            // APPROXIMATION: five cells per row, cell ids counted from 0.
            foreach (var c in animation.Frames[frame])
            {
                var col = c.CellId % 5;
                var row = c.CellId / 5;
                if ((row + 1) * cell > sheet.GetHeight())
                {
                    continue;
                }

                var zoom = c.Zoom / 100f;
                var size = cell * zoom * pScale;
                var at = (center + new Vector2(c.X, c.Y)) * pScale - new Vector2(size / 2, size / 2);
                var alpha = 1f - Math.Clamp(c.Transparency, 0, 100) / 100f;
                DrawTextureRectRegion(sheet, new Rect2(at, new Vector2(size, size)),
                    new Rect2(col * cell, row * cell, cell, cell), new Color(1, 1, 1, alpha));
            }
        }
    }

    private void DrawBar(Rect2 pRect, int pValue, int pMax, Color pColor)
    {
        DrawRect(pRect, new Color(0, 0, 0, 0.6f));
        DrawRect(new Rect2(pRect.Position, new Vector2(pRect.Size.X * Math.Clamp(pValue / (float)pMax, 0f, 1f), pRect.Size.Y)), pColor);
    }
}
