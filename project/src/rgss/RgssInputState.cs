using System;
using System.Collections.Generic;

namespace UniversalRPG.Rgss;

/// <summary>Physical keys the host reports. The mapping to RGSS buttons lives in <see cref="RgssInputState"/>.</summary>
public enum RgssKey
{
    Up, Down, Left, Right,
    Space, Enter, Escape, Shift, Ctrl, Alt, PageUp, PageDown,
    Num0, Num2, Num4, Num6, Num8,
    F5, F6, F7, F8, F9,
    A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
}

/// <summary>Where a host (for example the Godot window) reports physical keys.</summary>
public interface IRgssInputSink
{
    void SetKey(RgssKey key, bool down);
    void ReleaseAllKeys();
}

/// <summary>
/// The RGSS <c>Input</c> module's state. The UI thread writes physical key levels
/// through <see cref="SetKey"/>; the Ruby worker samples them once per
/// <c>Input.update</c>, exactly like the original engine, so a key pressed and
/// released between two updates is not lost and trigger/repeat counting is per frame.
/// </summary>
public sealed class RgssInputState : IRgssInputSink
{
    public const int Down = 2, Left = 4, Right = 6, Up = 8;
    public const int A = 11, B = 12, C = 13, X = 14, Y = 15, Z = 16, L = 17, R = 18;
    public const int Shift = 21, Ctrl = 22, Alt = 23;
    public const int F5 = 25, F6 = 26, F7 = 27, F8 = 28, F9 = 29;

    /// <summary>Frames a button is held before <c>repeat?</c> starts firing again.</summary>
    public const int RepeatDelay = 24;
    /// <summary>Frames between repeats once the delay is over.</summary>
    public const int RepeatInterval = 6;

    private readonly object _gate = new();
    private readonly HashSet<RgssKey> _keys = new();
    private readonly Dictionary<int, int> _held = new();
    private readonly Dictionary<int, bool> _released = new();
    private readonly Dictionary<RgssKey, int[]> _map;

    /// <param name="generation">"xp", "vx" or "vx-ace"; the three differ in a few default keys.</param>
    public RgssInputState(string generation)
    {
        var ace = generation == "vx-ace";
        var xp = generation == "xp";
        _map = new Dictionary<RgssKey, int[]>
        {
            [RgssKey.Down] = new[] { Down }, [RgssKey.Num2] = new[] { Down },
            [RgssKey.Left] = new[] { Left }, [RgssKey.Num4] = new[] { Left },
            [RgssKey.Right] = new[] { Right }, [RgssKey.Num6] = new[] { Right },
            [RgssKey.Up] = new[] { Up }, [RgssKey.Num8] = new[] { Up },
            [RgssKey.Shift] = ace ? new[] { A, Shift } : new[] { A },
            [RgssKey.Escape] = new[] { B }, [RgssKey.X] = new[] { B }, [RgssKey.Num0] = new[] { B },
            [RgssKey.Space] = new[] { C }, [RgssKey.Enter] = new[] { C },
            [RgssKey.C] = xp ? new[] { C } : Array.Empty<int>(),
            [RgssKey.Z] = xp ? Array.Empty<int>() : new[] { C },
            [RgssKey.A] = new[] { X }, [RgssKey.S] = new[] { Y }, [RgssKey.D] = new[] { Z },
            [RgssKey.Q] = new[] { L }, [RgssKey.PageUp] = new[] { L },
            [RgssKey.W] = new[] { R }, [RgssKey.PageDown] = new[] { R },
            [RgssKey.Ctrl] = ace ? new[] { Ctrl } : Array.Empty<int>(),
            [RgssKey.Alt] = ace ? new[] { Alt } : Array.Empty<int>(),
            [RgssKey.F5] = new[] { F5 }, [RgssKey.F6] = new[] { F6 }, [RgssKey.F7] = new[] { F7 },
            [RgssKey.F8] = new[] { F8 }, [RgssKey.F9] = new[] { F9 },
        };
    }

    public void SetKey(RgssKey key, bool down)
    {
        lock (_gate)
        {
            if (down) _keys.Add(key); else _keys.Remove(key);
        }
    }

    public void ReleaseAllKeys()
    {
        lock (_gate) _keys.Clear();
    }

    /// <summary>Samples the keys; called by <c>Input.update</c> on the Ruby worker.</summary>
    public void Update()
    {
        HashSet<int> down = new();
        lock (_gate)
        {
            foreach (var key in _keys)
                if (_map.TryGetValue(key, out var buttons))
                    foreach (var button in buttons) down.Add(button);
        }
        _released.Clear();
        foreach (var button in new List<int>(_held.Keys))
        {
            if (!down.Contains(button))
            {
                _held.Remove(button);
                _released[button] = true;
            }
        }
        foreach (var button in down)
            _held[button] = _held.TryGetValue(button, out var count) ? count + 1 : 1;
    }

    public bool Press(int button) => _held.ContainsKey(button);
    public bool Trigger(int button) => _held.TryGetValue(button, out var count) && count == 1;

    public bool Repeat(int button)
    {
        if (!_held.TryGetValue(button, out var count)) return false;
        return count == 1 || (count >= RepeatDelay && (count - RepeatDelay) % RepeatInterval == 0);
    }

    public bool Release(int button) => _released.ContainsKey(button);

    /// <summary>
    /// Four-way direction: opposite directions cancel, otherwise the most recently
    /// pressed direction wins.
    /// </summary>
    public int Dir4()
    {
        var vertical = Axis(Up, Down);
        var horizontal = Axis(Left, Right);
        if (vertical == 0 && horizontal == 0) return 0;
        if (vertical != 0 && horizontal != 0)
            return _held[vertical] <= _held[horizontal] ? vertical : horizontal;
        return vertical != 0 ? vertical : horizontal;
    }

    /// <summary>Eight-way direction using the numeric keypad layout (1,2,3,4,6,7,8,9).</summary>
    public int Dir8()
    {
        var vertical = Axis(Up, Down);
        var horizontal = Axis(Left, Right);
        return (vertical, horizontal) switch
        {
            (0, 0) => 0,
            (Up, Left) => 7, (Up, Right) => 9, (Down, Left) => 1, (Down, Right) => 3,
            (0, _) => horizontal,
            _ => vertical,
        };
    }

    private int Axis(int first, int second)
    {
        var a = _held.ContainsKey(first);
        var b = _held.ContainsKey(second);
        if (a == b) return 0;
        return a ? first : second;
    }
}
