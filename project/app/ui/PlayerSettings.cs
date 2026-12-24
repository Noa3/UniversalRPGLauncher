using System;
using System.Collections.Generic;
using UniversalRPG.Rm2k.Input;
using Godot;

namespace UniversalRPG.App.Ui;

/// <summary>How the on-screen gamepad is shown.</summary>
public enum GamepadMode
{
    /// <summary>Shown when the device has a touch screen.</summary>
    Auto,
    Always,
    Never,
}

/// <summary>
/// Accessibility and touch-control preferences. Values are clamped on load and
/// on assignment, so a hand-edited or corrupt settings file can never produce an
/// unusable interface (zero-size buttons, invisible controls, huge text).
/// </summary>
public sealed class PlayerSettings
{
    public const string Section = "player";
    public const float MinTextScale = 0.8f, MaxTextScale = 2.0f;
    public const float MinGamepadScale = 0.7f, MaxGamepadScale = 1.5f;
    public const float MinGamepadOpacity = 0.3f, MaxGamepadOpacity = 1.0f;

    private float _textScale = 1f;
    private float _gamepadScale = 1f;
    private float _gamepadOpacity = 0.8f;
    private float _masterVolume = 1f;

    /// <summary>Interface text size factor, 0.8 to 2.0.</summary>
    public float TextScale { get => _textScale; set => _textScale = Clamp(value, MinTextScale, MaxTextScale, 1f); }

    /// <summary>Master volume, 0 to 1.</summary>
    public float MasterVolume { get => _masterVolume; set => _masterVolume = Clamp(value, 0f, 1f, 1f); }

    /// <summary>Remapped keys, one per action. Absent actions keep their defaults.</summary>
    public Dictionary<Rm2kInputAction, Key> KeyBindings { get; } = new();

    /// <summary>Keys the launcher itself needs; they cannot be assigned to a game action.</summary>
    public static bool IsBindable(Key pKey) =>
        pKey != Key.None && pKey != Key.Escape && pKey != Key.F4 && pKey != Key.Unknown
        && pKey is not (Key.Shift or Key.Ctrl or Key.Alt or Key.Meta or Key.Capslock);

    public bool HighContrast { get; set; }
    public GamepadMode Gamepad { get; set; } = GamepadMode.Auto;

    /// <summary>Gamepad button size factor, 0.7 to 1.5.</summary>
    public float GamepadScale { get => _gamepadScale; set => _gamepadScale = Clamp(value, MinGamepadScale, MaxGamepadScale, 1f); }

    /// <summary>Gamepad opacity, 0.3 to 1.0.</summary>
    public float GamepadOpacity { get => _gamepadOpacity; set => _gamepadOpacity = Clamp(value, MinGamepadOpacity, MaxGamepadOpacity, 0.8f); }

    /// <summary>Left-handed layout: the direction pad moves to the right side.</summary>
    public bool GamepadMirrored { get; set; }

    public bool ShouldShowGamepad(bool pTouchscreen) => Gamepad switch
    {
        GamepadMode.Always => true,
        GamepadMode.Never => false,
        _ => pTouchscreen,
    };

    public static PlayerSettings Load(string pPath)
    {
        var settings = new PlayerSettings();
        var config = new ConfigFile();
        if (config.Load(pPath) != Error.Ok) return settings;
        settings.TextScale = ReadFloat(config, "text_scale", 1f);
        settings.HighContrast = config.GetValue(Section, "high_contrast", false).VariantType == Variant.Type.Bool
            && config.GetValue(Section, "high_contrast", false).AsBool();
        var mode = config.GetValue(Section, "gamepad", "auto").AsString();
        settings.Gamepad = Enum.TryParse<GamepadMode>(mode, true, out var parsed) && Enum.IsDefined(parsed) ? parsed : GamepadMode.Auto;
        settings.GamepadScale = ReadFloat(config, "gamepad_scale", 1f);
        settings.GamepadOpacity = ReadFloat(config, "gamepad_opacity", 0.8f);
        settings.MasterVolume = ReadFloat(config, "master_volume", 1f);
        var mirrored = config.GetValue(Section, "gamepad_mirrored", false);
        settings.GamepadMirrored = mirrored.VariantType == Variant.Type.Bool && mirrored.AsBool();
        foreach (var action in Enum.GetValues<Rm2kInputAction>())
        {
            if (action == Rm2kInputAction.None) continue;
            var raw = config.GetValue("keys", action.ToString(), 0L);
            if (raw.VariantType != Variant.Type.Int) continue;
            var key = (Key)raw.AsInt64();
            if (Enum.IsDefined(key) && IsBindable(key) && !settings.KeyBindings.ContainsValue(key))
                settings.KeyBindings[action] = key;
        }
        return settings;
    }

    /// <summary>Writes only this section, keeping every other setting in the file.</summary>
    public Error Save(string pPath)
    {
        var config = new ConfigFile();
        config.Load(pPath);
        config.SetValue(Section, "text_scale", TextScale);
        config.SetValue(Section, "high_contrast", HighContrast);
        config.SetValue(Section, "gamepad", Gamepad.ToString().ToLowerInvariant());
        config.SetValue(Section, "gamepad_scale", GamepadScale);
        config.SetValue(Section, "gamepad_opacity", GamepadOpacity);
        config.SetValue(Section, "gamepad_mirrored", GamepadMirrored);
        config.SetValue(Section, "master_volume", MasterVolume);
        if (config.HasSection("keys")) config.EraseSection("keys");
        foreach (var (action, key) in KeyBindings) config.SetValue("keys", action.ToString(), (long)key);
        return config.Save(pPath);
    }

    private static float ReadFloat(ConfigFile pConfig, string pKey, float pDefault)
    {
        var value = pConfig.GetValue(Section, pKey, pDefault);
        return value.VariantType is Variant.Type.Float or Variant.Type.Int ? (float)value.AsDouble() : pDefault;
    }

    private static float Clamp(float pValue, float pMin, float pMax, float pDefault) =>
        float.IsNaN(pValue) || float.IsInfinity(pValue) ? pDefault : Math.Clamp(pValue, pMin, pMax);
}
