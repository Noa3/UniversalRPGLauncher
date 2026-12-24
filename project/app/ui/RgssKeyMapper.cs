using Godot;
using UniversalRPG.Rgss;

namespace UniversalRPG.App.Ui;

/// <summary>Maps Godot key codes to the host-neutral <see cref="RgssKey"/>.</summary>
public static class RgssKeyMapper
{
	public static bool TryMap(Key key, out RgssKey result)
	{
		result = key switch
		{
			Key.Up => RgssKey.Up, Key.Down => RgssKey.Down, Key.Left => RgssKey.Left, Key.Right => RgssKey.Right,
			Key.Space => RgssKey.Space, Key.Enter or Key.KpEnter => RgssKey.Enter, Key.Escape => RgssKey.Escape,
			Key.Shift => RgssKey.Shift, Key.Ctrl => RgssKey.Ctrl, Key.Alt => RgssKey.Alt,
			Key.Pageup => RgssKey.PageUp, Key.Pagedown => RgssKey.PageDown,
			Key.Kp0 => RgssKey.Num0, Key.Kp2 => RgssKey.Num2, Key.Kp4 => RgssKey.Num4,
			Key.Kp6 => RgssKey.Num6, Key.Kp8 => RgssKey.Num8,
			Key.F5 => RgssKey.F5, Key.F6 => RgssKey.F6, Key.F7 => RgssKey.F7, Key.F8 => RgssKey.F8, Key.F9 => RgssKey.F9,
			>= Key.A and <= Key.Z => (RgssKey)((int)RgssKey.A + (int)(key - Key.A)),
			_ => (RgssKey)(-1),
		};
		return (int)result >= 0;
	}
}
