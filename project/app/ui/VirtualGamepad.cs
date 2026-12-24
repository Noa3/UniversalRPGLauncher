using System;
using System.Collections.Generic;
using Godot;
using UniversalRPG.Rm2k.Input;

namespace UniversalRPG.App.Ui;

/// <summary>What a finger can be on while using the on-screen gamepad.</summary>
public enum GamepadTarget
{
    None, Up, Down, Left, Right, Confirm, Cancel, Menu, Pause,
}

/// <summary>
/// Pure geometry of the on-screen gamepad, kept free of nodes so it can be
/// unit-tested. Everything scales with the shorter screen edge so the controls
/// stay thumb-sized on phones and tablets in both orientations.
/// </summary>
public static class VirtualGamepadLayout
{
    public static float Unit(Vector2 pSize, float pScale) =>
        Math.Clamp(Math.Min(pSize.X, pSize.Y) * 0.11f, 40f, 100f) * pScale;

    public static float Margin(Vector2 pSize, float pScale) => Unit(pSize, pScale) * 0.35f;

    public static Vector2 DpadCenter(Vector2 pSize, float pScale, bool pMirrored)
    {
        var u = Unit(pSize, pScale);
        var x = Margin(pSize, pScale) + u * 1.5f;
        return new Vector2(pMirrored ? pSize.X - x : x, pSize.Y - Margin(pSize, pScale) - u * 1.5f);
    }

    public static float DpadRadius(Vector2 pSize, float pScale) => Unit(pSize, pScale) * 1.5f;
    public static float ButtonRadius(Vector2 pSize, float pScale) => Unit(pSize, pScale) * 0.72f;

    public static Vector2 ButtonCenter(GamepadTarget pTarget, Vector2 pSize, float pScale, bool pMirrored)
    {
        var u = Unit(pSize, pScale);
        var m = Margin(pSize, pScale);
        float fromEdge, fromBottom;
        switch (pTarget)
        {
            case GamepadTarget.Confirm: fromEdge = m + u * 0.75f; fromBottom = m + u * 2.0f; break;
            case GamepadTarget.Cancel: fromEdge = m + u * 2.2f; fromBottom = m + u * 0.8f; break;
            // Small buttons sit in the top corner, away from the thumbs' resting area on any screen size.
            case GamepadTarget.Pause: return new Vector2(pSize.X - m - u * 0.45f, m + u * 0.45f);
            case GamepadTarget.Menu: return new Vector2(pSize.X - m - u * 1.5f, m + u * 0.45f);
            default: return Vector2.Zero;
        }
        return new Vector2(pMirrored ? fromEdge : pSize.X - fromEdge, pSize.Y - fromBottom);
    }

    public static float SmallButtonHalf(Vector2 pSize, float pScale) => Unit(pSize, pScale) * 0.45f;

    /// <summary>Resolves a touch position to a target; a slightly generous hit area helps thumbs.</summary>
    public static GamepadTarget HitTest(Vector2 pPoint, Vector2 pSize, float pScale, bool pMirrored)
    {
        foreach (var target in new[] { GamepadTarget.Confirm, GamepadTarget.Cancel })
        {
            if (pPoint.DistanceTo(ButtonCenter(target, pSize, pScale, pMirrored)) <= ButtonRadius(pSize, pScale) * 1.15f)
                return target;
        }
        var half = SmallButtonHalf(pSize, pScale) * 1.2f;
        foreach (var target in new[] { GamepadTarget.Pause, GamepadTarget.Menu })
        {
            var c = ButtonCenter(target, pSize, pScale, pMirrored);
            if (Math.Abs(pPoint.X - c.X) <= half && Math.Abs(pPoint.Y - c.Y) <= half) return target;
        }
        return DpadDirection(pPoint, pSize, pScale, pMirrored);
    }

    /// <summary>Direction under a point on the pad; the centre dead zone and the far outside give None.</summary>
    public static GamepadTarget DpadDirection(Vector2 pPoint, Vector2 pSize, float pScale, bool pMirrored)
    {
        var offset = pPoint - DpadCenter(pSize, pScale, pMirrored);
        var radius = DpadRadius(pSize, pScale);
        var length = offset.Length();
        if (length < radius * 0.2f || length > radius * 1.3f) return GamepadTarget.None;
        return Math.Abs(offset.X) > Math.Abs(offset.Y)
            ? (offset.X < 0 ? GamepadTarget.Left : GamepadTarget.Right)
            : (offset.Y < 0 ? GamepadTarget.Up : GamepadTarget.Down);
    }

    public static Rm2kInputAction ToAction(GamepadTarget pTarget) => pTarget switch
    {
        GamepadTarget.Up => Rm2kInputAction.MoveUp,
        GamepadTarget.Down => Rm2kInputAction.MoveDown,
        GamepadTarget.Left => Rm2kInputAction.MoveLeft,
        GamepadTarget.Right => Rm2kInputAction.MoveRight,
        GamepadTarget.Confirm => Rm2kInputAction.Confirm,
        GamepadTarget.Cancel => Rm2kInputAction.Cancel,
        GamepadTarget.Menu => Rm2kInputAction.Menu,
        _ => Rm2kInputAction.None,
    };
}

/// <summary>
/// Touch gamepad: a direction pad, confirm and cancel, a menu button and a pause
/// button. It supports several fingers at once, lets a finger slide between
/// directions, and reports presses as engine-neutral actions.
/// </summary>
public partial class VirtualGamepad : Control
{
    private const int MousePointer = -100;
    private const double RepeatDelay = 0.30, RepeatInterval = 0.12;

    private readonly Dictionary<int, GamepadTarget> _pointers = new();
    private readonly Dictionary<GamepadTarget, double> _repeat = new();
    private float _scale = 1f;
    private bool _mirrored;
    private float _opacity = 0.8f;
    private bool _highContrast;

    /// <summary>Raised when an action goes down (true) or up (false).</summary>
    public event Action<Rm2kInputAction, bool>? ActionChanged;

    /// <summary>Raised when the pause button is tapped.</summary>
    public event Action? PauseRequested;

    /// <summary>When it returns true the pad ignores input (for example while a pause menu is open).</summary>
    public Func<bool>? Suppressed { get; set; }

    public VirtualGamepad()
    {
        Name = "VirtualGamepad";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public void Apply(PlayerSettings pSettings)
    {
        _scale = pSettings.GamepadScale;
        _mirrored = pSettings.GamepadMirrored;
        _opacity = pSettings.GamepadOpacity;
        _highContrast = pSettings.HighContrast;
        QueueRedraw();
    }

    public bool IsHeld(GamepadTarget pTarget)
    {
        foreach (var target in _pointers.Values) if (target == pTarget) return true;
        return false;
    }

    public override void _Notification(int pWhat)
    {
        if (pWhat == NotificationVisibilityChanged && !Visible) ReleaseAll();
        if (pWhat == NotificationResized) QueueRedraw();
    }

    public override void _Input(InputEvent pEvent)
    {
        if (!IsVisibleInTree()) return;
        if (Suppressed?.Invoke() == true)
        {
            ReleaseAll();
            return;
        }
        switch (pEvent)
        {
            case InputEventScreenTouch touch:
                if (touch.Pressed) Press(touch.Index, touch.Position);
                else Release(touch.Index);
                if (_pointers.ContainsKey(touch.Index) || !touch.Pressed) GetViewport().SetInputAsHandled();
                break;
            case InputEventScreenDrag drag:
                if (_pointers.ContainsKey(drag.Index))
                {
                    Move(drag.Index, drag.Position);
                    GetViewport().SetInputAsHandled();
                }
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                if (button.Device == InputEvent.DeviceIdEmulation)
                {
                    if (button.Pressed && VirtualGamepadLayout.HitTest(button.Position, Size, _scale, _mirrored) != GamepadTarget.None)
                        GetViewport().SetInputAsHandled();
                    break;
                }
                if (button.Pressed) Press(MousePointer, button.Position);
                else Release(MousePointer);
                if (_pointers.ContainsKey(MousePointer) || !button.Pressed) GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseMotion motion when motion.Device != InputEvent.DeviceIdEmulation:
                if (_pointers.ContainsKey(MousePointer)) Move(MousePointer, motion.Position);
                break;
        }
    }

    public override void _Process(double pDelta)
    {
        Modulate = Suppressed?.Invoke() == true ? new Color(1, 1, 1, 0) : Colors.White;
        foreach (var target in new List<GamepadTarget>(_repeat.Keys))
        {
            if (!IsHeld(target)) { _repeat.Remove(target); continue; }
            _repeat[target] -= pDelta;
            if (_repeat[target] > 0) continue;
            _repeat[target] = RepeatInterval;
            // Held directions repeat as fresh presses so menus keep scrolling.
            ActionChanged?.Invoke(VirtualGamepadLayout.ToAction(target), true);
        }
    }

    private void Press(int pPointer, Vector2 pPosition)
    {
        var target = VirtualGamepadLayout.HitTest(pPosition, Size, _scale, _mirrored);
        if (target == GamepadTarget.None) return;
        _pointers[pPointer] = target;
        Activate(target);
        QueueRedraw();
    }

    private void Move(int pPointer, Vector2 pPosition)
    {
        var old = _pointers[pPointer];
        // Sliding is only meaningful on the direction pad; buttons keep their finger.
        if (old is not (GamepadTarget.Up or GamepadTarget.Down or GamepadTarget.Left or GamepadTarget.Right or GamepadTarget.None)) return;
        var next = VirtualGamepadLayout.DpadDirection(pPosition, Size, _scale, _mirrored);
        if (next == old) return;
        _pointers.Remove(pPointer);
        Deactivate(old);
        if (next != GamepadTarget.None)
        {
            _pointers[pPointer] = next;
            Activate(next);
        }
        else
        {
            // Keep tracking the finger so it can slide back onto the pad.
            _pointers[pPointer] = GamepadTarget.None;
        }
        QueueRedraw();
    }

    private void Release(int pPointer)
    {
        if (!_pointers.Remove(pPointer, out var target)) return;
        Deactivate(target);
        QueueRedraw();
    }

    private void ReleaseAll()
    {
        foreach (var pointer in new List<int>(_pointers.Keys)) Release(pointer);
    }

    private void Activate(GamepadTarget pTarget)
    {
        if (pTarget == GamepadTarget.Pause) { PauseRequested?.Invoke(); return; }
        var action = VirtualGamepadLayout.ToAction(pTarget);
        if (action == Rm2kInputAction.None) return;
        ActionChanged?.Invoke(action, true);
        if (pTarget is GamepadTarget.Up or GamepadTarget.Down or GamepadTarget.Left or GamepadTarget.Right)
            _repeat[pTarget] = RepeatDelay;
    }

    private void Deactivate(GamepadTarget pTarget)
    {
        var action = VirtualGamepadLayout.ToAction(pTarget);
        if (action == Rm2kInputAction.None) return;
        if (IsHeld(pTarget)) return; // another finger still holds it
        _repeat.Remove(pTarget);
        ActionChanged?.Invoke(action, false);
    }

    public override void _Draw()
    {
        var size = Size;
        var fill = _highContrast ? new Color(0f, 0f, 0f, Math.Max(_opacity, 0.85f)) : new Color(0.12f, 0.13f, 0.30f, _opacity * 0.75f);
        var line = _highContrast ? Colors.White : new Color(0.62f, 0.66f, 0.85f, Math.Min(1f, _opacity + 0.15f));
        var pressedFill = _highContrast ? new Color(1f, 0.85f, 0.2f, 1f) : new Color(0.35f, 0.4f, 0.75f, _opacity);
        var width = _highContrast ? 3f : 2f;

        var center = VirtualGamepadLayout.DpadCenter(size, _scale, _mirrored);
        var radius = VirtualGamepadLayout.DpadRadius(size, _scale);
        var arm = radius * 0.62f;
        DrawRect(new Rect2(center - new Vector2(radius, arm / 2f), new Vector2(radius * 2f, arm)), fill);
        DrawRect(new Rect2(center - new Vector2(arm / 2f, radius), new Vector2(arm, radius * 2f)), fill);
        DrawRect(new Rect2(center - new Vector2(radius, arm / 2f), new Vector2(radius * 2f, arm)), line, false, width);
        DrawRect(new Rect2(center - new Vector2(arm / 2f, radius), new Vector2(arm, radius * 2f)), line, false, width);
        foreach (var (target, direction) in new[]
        {
            (GamepadTarget.Up, Vector2.Up), (GamepadTarget.Down, Vector2.Down),
            (GamepadTarget.Left, Vector2.Left), (GamepadTarget.Right, Vector2.Right),
        })
        {
            var tip = center + direction * radius * 0.72f;
            var side = new Vector2(-direction.Y, direction.X);
            var head = radius * 0.2f;
            var color = IsHeld(target) ? pressedFill : line;
            DrawColoredPolygon(new[] { tip + direction * head * 0.5f, tip - direction * head * 0.9f + side * head, tip - direction * head * 0.9f - side * head }, color);
        }

        var buttonRadius = VirtualGamepadLayout.ButtonRadius(size, _scale);
        foreach (var target in new[] { GamepadTarget.Confirm, GamepadTarget.Cancel })
        {
            var c = VirtualGamepadLayout.ButtonCenter(target, size, _scale, _mirrored);
            DrawCircle(c, buttonRadius, IsHeld(target) ? pressedFill : fill);
            DrawArc(c, buttonRadius, 0, Mathf.Tau, 48, line, width, true);
            var g = buttonRadius * 0.4f;
            var glyph = IsHeld(target) && _highContrast ? Colors.Black : line;
            if (target == GamepadTarget.Confirm)
                DrawPolyline(new[] { c + new Vector2(-g, 0), c + new Vector2(-g * 0.3f, g * 0.7f), c + new Vector2(g, -g * 0.7f) }, glyph, width + 1.5f, true);
            else
            {
                DrawLine(c + new Vector2(-g, -g), c + new Vector2(g, g), glyph, width + 1.5f, true);
                DrawLine(c + new Vector2(-g, g), c + new Vector2(g, -g), glyph, width + 1.5f, true);
            }
        }

        var half = VirtualGamepadLayout.SmallButtonHalf(size, _scale);
        foreach (var target in new[] { GamepadTarget.Pause, GamepadTarget.Menu })
        {
            var c = VirtualGamepadLayout.ButtonCenter(target, size, _scale, _mirrored);
            var rect = new Rect2(c - new Vector2(half, half), new Vector2(half * 2f, half * 2f));
            DrawRect(rect, IsHeld(target) ? pressedFill : fill);
            DrawRect(rect, line, false, width);
            var g = half * 0.5f;
            if (target == GamepadTarget.Pause)
            {
                DrawRect(new Rect2(c + new Vector2(-g, -g), new Vector2(g * 0.6f, g * 2f)), line);
                DrawRect(new Rect2(c + new Vector2(g * 0.4f, -g), new Vector2(g * 0.6f, g * 2f)), line);
            }
            else
            {
                for (var i = -1; i <= 1; i++)
                    DrawLine(c + new Vector2(-g, i * g * 0.7f), c + new Vector2(g, i * g * 0.7f), line, width + 1f);
            }
        }
    }
}
