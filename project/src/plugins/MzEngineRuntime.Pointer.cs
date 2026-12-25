using System;
using System.Collections.Generic;
using UniversalRPG.Mz;
using UniversalRPG.Rm2k.Input;
using UniversalRPG.Web;

namespace UniversalRPG.Plugins;

/// <summary>
/// Mouse and touch for an MV or MZ game: what <c>TouchInput</c> reports to scripts, a tap on a
/// command list, and a tap on the map that walks the hero there, as the original engine does.
/// </summary>
public sealed partial class MzEngineRuntime
{
    private readonly List<int> _walkPath = new();
    private int _walkDelay;
    private int _walkTargetX = -1, _walkTargetY = -1;

    /// <summary>The pointer as <c>TouchInput</c> reports it.</summary>
    public MzPointer Pointer => Facts.Pointer;

    /// <summary>
    /// A pointer event in game pixels. <paramref name="pPressed"/> is the button state after the event;
    /// a change from up to down is a trigger, and a trigger with nothing else to answer it starts a walk.
    /// </summary>
    public void PointerEvent(int pX, int pY, bool pPressed, bool pMotion)
    {
        var p = Facts.Pointer;
        p.HoverX = pX; p.HoverY = pY;
        if (pMotion && !pPressed) return;
        p.X = pX; p.Y = pY;
        if (pPressed && !p.Pressed)
        {
            p.Triggered = true;
            _triggerWalk = true;
        }
        p.Pressed = pPressed;
    }

    /// <summary>The cancel tap: right button, or a two-finger tap.</summary>
    public void PointerCancel()
    {
        Facts.Pointer.Cancelled = true;
        SubmitInput(Rm2kInputAction.Cancel);
    }

    private bool _triggerWalk;

    /// <summary>Whether a tap at this row of the visible command list can be answered now.</summary>
    public bool CommandListActive => TitleVisible || MenuVisible || (BattleActive && BattleCommands.Count > 0);

    /// <summary>Moves the cursor of the visible command list to <paramref name="pRow"/> and runs it.</summary>
    public bool TapCommand(int pRow)
    {
        if (TitleVisible)
        {
            var n = TitleCommands.Count;
            if (pRow < 0 || pRow >= n) return false;
            while (TitleIndex < pRow) { if (!MoveTitleCursor(1)) break; }
            while (TitleIndex > pRow) { if (!MoveTitleCursor(-1)) break; }
            return TitleIndex == pRow && ChooseTitleCommand();
        }
        if (MenuVisible)
        {
            var n = CurrentMenuCommands.Count;
            if (pRow < 0 || pRow >= n) return false;
            var guard = 0;
            while (CurrentMenuIndex < pRow && guard++ < 64) MoveMenuCursor(1);
            while (CurrentMenuIndex > pRow && guard++ < 64) MoveMenuCursor(-1);
            return CurrentMenuIndex == pRow && ChooseMenuCommand();
        }
        if (BattleActive)
        {
            var guard = 0;
            while (BattleIndex < pRow && guard++ < 64) SubmitInput(Rm2kInputAction.MoveDown);
            while (BattleIndex > pRow && guard++ < 64) SubmitInput(Rm2kInputAction.MoveUp);
            return BattleIndex == pRow && SubmitInput(Rm2kInputAction.Confirm);
        }
        return false;
    }

    /// <summary>Taps a choice of a Show Choices command.</summary>
    public bool TapChoice(int pIndex)
    {
        if (!ChoicePending || pIndex < 0 || pIndex >= ChoiceOptions.Count) return false;
        ChoiceIndex = pIndex;
        return AnswerChoice(pIndex);
    }

    /// <summary>Called once per frame: starts a walk for a tap, takes the next step, clears the one-frame triggers.</summary>
    private void PointerFrame()
    {
        var p = Facts.Pointer;
        if (_triggerWalk)
        {
            _triggerWalk = false;
            if (CanWalkNow()) WalkToPixel(p.X, p.Y);
            else if (MessageVisible && !ChoicePending) CloseMessage();
        }
        else if (p.Pressed && _walkPath.Count == 0 && CanWalkNow() && Frames % 8 == 0)
        {
            // Holding the pointer keeps walking toward it, as the engine's destination does.
            WalkToPixel(p.X, p.Y);
        }

        if (_walkPath.Count > 0)
        {
            if (!CanWalkNow()) { _walkPath.Clear(); }
            else if (--_walkDelay <= 0)
            {
                _walkDelay = 6;
                var action = _walkPath[0] switch
                {
                    MzKachelDurchgang.Unten => Rm2kInputAction.MoveDown,
                    MzKachelDurchgang.Links => Rm2kInputAction.MoveLeft,
                    MzKachelDurchgang.Rechts => Rm2kInputAction.MoveRight,
                    _ => Rm2kInputAction.MoveUp,
                };
                _walkPath.RemoveAt(0);
                if (!SubmitInput(action)) _walkPath.Clear();
            }
        }

        p.Triggered = false;
        p.Cancelled = false;
    }

    private bool CanWalkNow() =>
        State == PluginRuntimeState.Running && !TitleVisible && !BattleActive && !MenuVisible
        && !MessageHoldsPlayer && !EventRunning;

    /// <summary>Walks the hero to the map cell under a game pixel, by the shortest passable path.</summary>
    public bool WalkToPixel(int pX, int pY)
    {
        var rollen = Facts.Rollen;
        var tx = (int)Math.Floor(rollen.DisplayX(PlayerX) + pX / 48.0);
        var ty = (int)Math.Floor(rollen.DisplayY(PlayerY) + pY / 48.0);
        return WalkTo(tx, ty);
    }

    /// <summary>Walks the hero to a map cell, and says whether a way exists.</summary>
    public bool WalkTo(int pX, int pY)
    {
        _walkPath.Clear();
        _walkTargetX = pX; _walkTargetY = pY;
        if (!Maps.TryGetValue(CurrentMapId, out var karte)) return false;
        var w = karte.Root.Member("width")?.IntOr(0) ?? 0;
        var h = karte.Root.Member("height")?.IntOr(0) ?? 0;
        if (w <= 0 || h <= 0 || pX < 0 || pY < 0 || pX >= w || pY >= h) return false;
        if (pX == PlayerX && pY == PlayerY) return false;
        var prev = new int[w * h];
        Array.Fill(prev, -2);
        var start = PlayerY * w + PlayerX;
        prev[start] = -1;
        var queue = new Queue<int>();
        queue.Enqueue(start);
        var dirs = new[] { MzKachelDurchgang.Unten, MzKachelDurchgang.Links, MzKachelDurchgang.Rechts, MzKachelDurchgang.Oben };
        var best = start; var bestDist = Math.Abs(pX - PlayerX) + Math.Abs(pY - PlayerY);
        var visited = 0;
        while (queue.Count > 0 && visited++ < 20000)
        {
            var cur = queue.Dequeue();
            var cx = cur % w; var cy = cur / w;
            if (cx == pX && cy == pY) { best = cur; break; }
            var d = Math.Abs(pX - cx) + Math.Abs(pY - cy);
            if (d < bestDist) { bestDist = d; best = cur; }
            foreach (var dir in dirs)
            {
                var (dx, dy) = MzSpielerZug.Versatz(dir);
                var nx = cx + dx; var ny = cy + dy;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h || prev[ny * w + nx] != -2) continue;
                if (!CanStep(karte, w, h, cx, cy, dir)) continue;
                prev[ny * w + nx] = cur * 4 + Array.IndexOf(dirs, dir);
                queue.Enqueue(ny * w + nx);
            }
        }
        if (best == start) return false;
        var path = new List<int>();
        for (var c = best; prev[c] >= 0; c = prev[c] / 4) path.Add(dirs[prev[c] % 4]);
        path.Reverse();
        _walkPath.AddRange(path);
        _walkDelay = 0;
        return true;
    }

    private bool CanStep(MzDataFile pMap, int pW, int pH, int pX, int pY, int pDir)
    {
        var data = pMap.Root.Member("data")?.Items;
        var flags = TilesetFlags(pMap.Root.Member("tilesetId")?.IntOr(0) ?? 0);
        if (data == null || flags == null) return false;
        var (dx, dy) = MzSpielerZug.Versatz(pDir);
        var tx = pX + dx; var ty = pY + dy;
        if (!MzSpielerZug.IstGueltig(tx, ty, pW, pH) || NormalPriorityEventAt(tx, ty)) return false;
        var layers = new List<int>();
        for (var z = 3; z >= 0; z--)
        {
            var i = z * pW * pH + ty * pW + tx;
            if (i >= 0 && i < data.Count) layers.Add(data[i].IntOr(0));
        }
        return MzSpielerZug.Schritt(pX, pY, pDir, pW, pH, flags, layers);
    }
}
