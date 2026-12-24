using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniversalRPG.Mz;
using UniversalRPG.Rm2k.Rendering;
using UniversalRPG.Web;

namespace UniversalRPG.Plugins;

/// <summary>
/// The playable battle of an MV or MZ game: building it from the project's data,
/// feeding it keys, painting it, and handing its result back to the page that
/// started it with command 301.
/// </summary>
public sealed partial class MzEngineRuntime
{
    private IMzBattle? _battle;

    /// <summary>Whether a battle is on screen.</summary>
    public bool BattleActive => _battle != null;

    /// <summary>The selectable lines of the battle (commands or targets).</summary>
    public IReadOnlyList<string> BattleCommands =>
        _battle?.Commands ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <summary>The cursor inside <see cref="BattleCommands"/>.</summary>
    public int BattleIndex => _battle?.Index ?? 0;

    /// <summary>The status lines, or the round's log.</summary>
    public string BattleText => _battle?.Text ?? "";

    /// <summary>Whether the battle shows a log that waits for a key.</summary>
    public bool BattleShowsLog => _battle?.Phase == MzBattleSession.PhaseKind.Log;

    /// <summary>The window the battle's command list is drawn in.</summary>
    public Window BattleWindow =>
        new(24, ScreenHeight - 36 * 6 - 24 - 200, 300, 36 * 6 + 24);

    /// <summary>
    /// <c>$gameParty.setupStartingMembers()</c>: the members System.json names
    /// join the party, with full health. Without it a new game had an empty
    /// party, and nobody could fight or appear in the menu.
    /// </summary>
    private void SetupStartingParty()
    {
        ResetVitals();
        _battle = null;
        var path = DataPfad("System.json");
        if (path.Length == 0 || Facts.PartyMembers.Count > 0)
        {
            return;
        }

        try
        {
            var system = MzDataFile.Read("data/System.json", File.ReadAllBytes(path));
            foreach (var id in system.Root.Member("partyMembers")?.Items ?? new List<MzValue>())
            {
                var actor = id.IntOr(0);
                if (actor > 0) Facts.PartyMembers.Add(actor);
            }
        }
        catch (MzDataException)
        {
        }
    }

    private void ResetVitals()
    {
        foreach (var id in Facts.PartyMembers)
        {
            var actor = Facts.Actors.Actor(id);
            if (actor != null)
            {
                actor.Hp = -1;
                actor.Mp = -1;
            }
        }
    }

    // ---- simple battle effects: a hit blinks the enemy, a defeat fades it, a hit on the party shakes the picture
    private readonly List<(string Kind, int Id, int Age)> _fx = new();
    private const int FxFrames = 30;

    private void TakeEffects()
    {
        if (_battle == null) return;
        foreach (var effect in _battle.Effects)
        {
            _fx.Add((effect.Kind, effect.Id, 0));
        }
    }

    private bool AdvanceEffects()
    {
        if (_fx.Count == 0) return false;
        for (var i = _fx.Count - 1; i >= 0; i--)
        {
            var e = _fx[i];
            e.Age++;
            if (e.Age > FxFrames) _fx.RemoveAt(i); else _fx[i] = e;
        }

        return true;
    }

    private void RunBattleFrame()
    {
        if (_battle == null)
        {
            if (!StartBattleSession())
            {
                // Never leave the player in a battle that cannot be fought.
                Facts.Kampf.Endet((int)MzBattleResult.Win);
                Facts.EndBattle(false);
                return;
            }

            TakeEffects();
            PaintBattle();
            return;
        }

        if (AdvanceEffects() && _battle.Phase != MzBattleSession.PhaseKind.Done)
        {
            PaintBattle();
        }

        if (_battle.Phase == MzBattleSession.PhaseKind.Done)
        {
            FinishBattle();
        }
    }

    private bool SubmitBattleInput(UniversalRPG.Rm2k.Input.Rm2kInputAction pAction)
    {
        var battle = _battle!;
        var handled = pAction switch
        {
            UniversalRPG.Rm2k.Input.Rm2kInputAction.MoveUp
                or UniversalRPG.Rm2k.Input.Rm2kInputAction.MoveLeft => battle.MoveCursor(-1),
            UniversalRPG.Rm2k.Input.Rm2kInputAction.MoveDown
                or UniversalRPG.Rm2k.Input.Rm2kInputAction.MoveRight => battle.MoveCursor(1),
            UniversalRPG.Rm2k.Input.Rm2kInputAction.Confirm => battle.Confirm(),
            UniversalRPG.Rm2k.Input.Rm2kInputAction.Cancel => battle.Cancel(),
            _ => false,
        };
        if (battle.Problem.Length > 0)
        {
            BattleProblem = battle.Problem;
        }

        if (handled)
        {
            if (battle.Phase == MzBattleSession.PhaseKind.Done)
            {
                FinishBattle();
            }
            else
            {
                TakeEffects();
                PaintBattle();
            }
        }

        return handled;
    }

    private void FinishBattle()
    {
        var battle = _battle!;
        var result = battle.Result ?? MzBattleResult.Win;
        battle.Commit(Facts);
        if (battle.Problem.Length > 0)
        {
            BattleProblem = battle.Problem;
        }

        Facts.Kampf.Endet((int)result);
        var lost = result == MzBattleResult.Lose;
        var canLose = Facts.BattleCanLose;
        Facts.EndBattle(lost);
        _battle = null;
        if (lost && !canLose)
        {
            // Game over: back to the title screen.
            ResetVitals();

            Laeufer.Clear();
            if (TitleImageName.Length > 0 && PaintTitle())
            {
                return;
            }
        }

        Repaint();
    }

    private bool StartBattleSession()
    {
        // The game's own scripts decide the rules when the sandbox holds the engine.
        if (PluginHost is { Problem.Length: 0 } host && host.IsDefined("URPG"))
        {
            var scripted = MzScriptBattle.TryStart(
                host, Facts, Facts.BattleTroop, Facts.BattleCanEscape,
                _generation.Contains("mz", StringComparison.OrdinalIgnoreCase), out var scriptProblem);
            if (scripted != null)
            {
                _battle = scripted;
                BattleProblem = "";
                return true;
            }

            // Fall back to the built-in rules, and keep the reason where a report can show it.
            BattleProblem = scriptProblem;
        }

        try
        {
            var troops = ReadData("Troops.json");
            var enemies = ReadData("Enemies.json");
            var actors = ReadData("Actors.json");
            var classes = ReadData("Classes.json");
            if (troops == null || enemies == null || actors == null || classes == null)
            {
                BattleProblem = "the project lacks Troops, Enemies, Actors or Classes data";
                return false;
            }

            var troop = troops.Root.Items.FirstOrDefault(t =>
                t.Member("id")?.IntOr(-1) == Facts.BattleTroop);
            if (troop == null)
            {
                BattleProblem = $"troop {Facts.BattleTroop} does not exist";
                return false;
            }

            var enemyUnits = new List<MzBattleSession.Unit>();
            foreach (var member in troop.Member("members")?.Items ?? new List<MzValue>())
            {
                if (member.Member("hidden")?.Kind == MzKind.Bool && member.Member("hidden")!.Boolean)
                {
                    continue;
                }

                var id = member.Member("enemyId")?.IntOr(0) ?? 0;
                var data = enemies.Root.Items.FirstOrDefault(e => e.Member("id")?.IntOr(-1) == id);
                if (data == null) continue;
                var p = Params(data.Member("params"));
                enemyUnits.Add(new MzBattleSession.Unit
                {
                    Id = id,
                    Name = data.Member("name")?.StringOr("") ?? "",
                    Params = p,
                    Hp = p[0],
                    Mp = p[1],
                    Gold = data.Member("gold")?.IntOr(0) ?? 0,
                    Image = data.Member("battlerName")?.StringOr("") ?? "",
                    X = member.Member("x")?.IntOr(0) ?? 0,
                    Y = member.Member("y")?.IntOr(0) ?? 0,
                });
            }

            // Names that repeat get letters, as the engine does.
            foreach (var group in enemyUnits.GroupBy(u => u.Name).Where(g => g.Count() > 1))
            {
                var letter = 'A';
                var renamed = new Dictionary<MzBattleSession.Unit, string>();
                foreach (var unit in group)
                {
                    renamed[unit] = unit.Name + " " + letter++;
                }

                for (var i = 0; i < enemyUnits.Count; i++)
                {
                    if (renamed.TryGetValue(enemyUnits[i], out var n))
                    {
                        var u = enemyUnits[i];
                        enemyUnits[i] = new MzBattleSession.Unit
                        {
                            Id = u.Id, Name = n, Params = u.Params, Hp = u.Hp, Mp = u.Mp,
                            Gold = u.Gold, Image = u.Image, X = u.X, Y = u.Y,
                        };
                    }
                }
            }

            var weapons = ReadData("Weapons.json");
            var armors = ReadData("Armors.json");
            var actorUnits = new List<MzBattleSession.Unit>();
            foreach (var id in Facts.PartyMembers.OrderBy(i => i))
            {
                var data = actors.Root.Items.FirstOrDefault(a => a.Member("id")?.IntOr(-1) == id);
                if (data == null) continue;
                var state = Facts.Actors.Actor(id);
                var level = Math.Max(1, state?.Level ?? data.Member("initialLevel")?.IntOr(1) ?? 1);
                var klass = classes.Root.Items.FirstOrDefault(c =>
                    c.Member("id")?.IntOr(-1) == (state?.ClassId ?? data.Member("classId")?.IntOr(0)));
                var p = new int[8];
                var table = klass?.Member("params")?.Items;
                for (var i = 0; i < 8 && table != null && i < table.Count; i++)
                {
                    var row = table[i].Items;
                    p[i] = row != null && level < row.Count ? row[level].IntOr(0) : 0;
                }

                var equipIds = state != null
                    ? state.Equips().Select(e => e?.Id ?? 0).ToList()
                    : (data.Member("equips")?.Items.Select(e => e.IntOr(0)).ToList() ?? new List<int>());
                for (var slot = 0; slot < equipIds.Count; slot++)
                {
                    if (equipIds[slot] <= 0) continue;
                    var source = slot == 0 ? weapons : armors;
                    var item = source?.Root.Items.FirstOrDefault(e => e.Member("id")?.IntOr(-1) == equipIds[slot]);
                    var bonus = Params(item?.Member("params"));
                    for (var i = 0; i < 8; i++) p[i] += bonus[i];
                }

                actorUnits.Add(new MzBattleSession.Unit
                {
                    Id = id,
                    Name = state?.Name ?? data.Member("name")?.StringOr("") ?? "",
                    IsActor = true,
                    Params = p,
                    Level = level,
                    Hp = state != null && state.Hp >= 0 ? Math.Min(state.Hp, p[0]) : p[0],
                    Mp = state != null && state.Mp >= 0 ? Math.Min(state.Mp, p[1]) : p[1],
                });
            }

            if (actorUnits.Count == 0 || enemyUnits.Count == 0)
            {
                BattleProblem = actorUnits.Count == 0
                    ? "the party is empty, so nobody can fight"
                    : "the troop has no enemies";
                return false;
            }

            var skills = ReadData("Skills.json");
            (string, int) Skill(int pId)
            {
                var s = skills?.Root.Items.FirstOrDefault(x => x.Member("id")?.IntOr(-1) == pId);
                var d = s?.Member("damage");
                return (d?.Member("formula")?.StringOr("") is { Length: > 0 } f ? f : "a.atk * 4 - b.def * 2",
                    d?.Member("variance")?.IntOr(20) ?? 20);
            }

            _battle = new MzBattleSession(
                actorUnits, enemyUnits, Facts.BattleCanEscape, Skill, new Random());
            return true;
        }
        catch (MzDataException ex)
        {
            BattleProblem = "battle data could not be read: " + ex.Message;
            return false;
        }
    }

    private MzDataFile? ReadData(string pFile)
    {
        var path = DataPfad(pFile);
        return path.Length == 0
            ? null
            : MzDataFile.Read("data/" + pFile, File.ReadAllBytes(path));
    }

    private static int[] Params(MzValue? pArray)
    {
        var p = new int[8];
        var items = pArray?.Items;
        for (var i = 0; i < 8 && items != null && i < items.Count; i++)
        {
            p[i] = items[i].IntOr(0);
        }

        return p;
    }

    private void PaintBattle()
    {
        var buffer = new Rm2kPixelBuffer(ScreenWidth, ScreenHeight);
        var key = EncryptionKey();
        var sys = ReadData("System.json");
        var back1 = sys?.Root.Member("battleback1Name")?.StringOr("") ?? "";
        var back2 = sys?.Root.Member("battleback2Name")?.StringOr("") ?? "";
        DrawStretched(LoadRgba("battlebacks1", back1, key), buffer);
        DrawStretched(LoadRgba("battlebacks2", back2, key), buffer);
        var shake = _fx.Any(f => f.Kind == "shake") ? (_fx.First(f => f.Kind == "shake").Age % 4 < 2 ? 6 : -6) : 0;
        foreach (var enemy in _battle!.Sprites)
        {
            var hit = _fx.FirstOrDefault(f => f.Kind == "hit" && f.Id == enemy.Id);
            var gone = _fx.FirstOrDefault(f => f.Kind == "collapse" && f.Id == enemy.Id);
            var alpha = 255;
            if (!enemy.Alive)
            {
                if (gone.Kind == null) continue;
                alpha = 255 - 255 * gone.Age / FxFrames;
            }
            else if (hit.Kind != null && hit.Age / 3 % 2 == 1)
            {
                continue;
            }

            var picture = LoadRgba(
                Facts.Spiel != null && _generation.Contains("mz", StringComparison.OrdinalIgnoreCase)
                    ? "enemies" : "enemies", enemy.Image, key);
            if (picture == null) continue;
            DrawAt(picture, buffer, enemy.X - picture.Width / 2 + shake, enemy.Y - picture.Height, alpha);
        }

        PaintedMap = buffer;
        Frames++;
    }

    private MzRgbaImage? LoadRgba(string pFolder, string pName, string pKey)
    {
        if (pName.Length == 0) return null;
        foreach (var file in MzMapRenderer.TilesetFileNames(pName))
        {
            var path = Path.Combine(_game.GameDirectory, "img", pFolder, file);
            if (!File.Exists(path))
            {
                path = Path.Combine(_game.GameDirectory, "www", "img", pFolder, file);
                if (!File.Exists(path)) continue;
            }

            var bytes = MzImageReader.Read(File.ReadAllBytes(path), pKey, out var _);
            if (bytes != null && MzRgbaImage.TryParse(bytes, out var image, out var _))
            {
                return image;
            }
        }

        return null;
    }

    private static void DrawStretched(MzRgbaImage? pImage, Rm2kPixelBuffer pTarget)
    {
        if (pImage == null || pImage.Width == 0 || pImage.Height == 0) return;
        for (var y = 0; y < pTarget.Height; y++)
        {
            var sy = y * pImage.Height / pTarget.Height;
            for (var x = 0; x < pTarget.Width; x++)
            {
                Blend(pImage, x * pImage.Width / pTarget.Width, sy, pTarget, x, y);
            }
        }
    }

    private static void DrawAt(MzRgbaImage pImage, Rm2kPixelBuffer pTarget, int pX, int pY, int pAlpha = 255)
    {
        for (var y = 0; y < pImage.Height; y++)
        {
            for (var x = 0; x < pImage.Width; x++)
            {
                Blend(pImage, x, y, pTarget, pX + x, pY + y, pAlpha);
            }
        }
    }

    private static void Blend(MzRgbaImage pSrc, int pSx, int pSy, Rm2kPixelBuffer pDst, int pX, int pY, int pAlpha = 255)
    {
        if (pX < 0 || pY < 0 || pX >= pDst.Width || pY >= pDst.Height) return;
        var s = (pSy * pSrc.Width + pSx) * 4;
        var a = pSrc.Pixels[s + 3] * pAlpha / 255;
        if (a == 0) return;
        var d = (pY * pDst.Width + pX) * 4;
        var inv = 255 - a;
        for (var c = 0; c < 3; c++)
        {
            pDst.Pixels[d + c] = (byte)((pSrc.Pixels[s + c] * a + pDst.Pixels[d + c] * inv) / 255);
        }

        pDst.Pixels[d + 3] = 255;
    }
}
