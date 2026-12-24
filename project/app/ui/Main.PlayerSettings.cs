using Godot;
using UniversalRPG.App.Library;
using UniversalRPG.Rm2k.Input;

namespace UniversalRPG.App.Ui;

/// <summary>Accessibility and touch-control preferences of the launcher window.</summary>
public partial class Main
{
    private PlayerSettings _playerSettings = new();
    private VirtualGamepad? _gamepad;

    /// <summary>Where player preferences live; tests point this at a scratch file.</summary>
    internal string PlayerSettingsPath { get; set; } = GameLibrary.SettingsPath;

    private void LoadPlayerSettings()
    {
        _playerSettings = PlayerSettings.Load(PlayerSettingsPath);
        ApplyPalette(_playerSettings.HighContrast);
        ApplyKeyBindings();
    }

    private static void ApplyPalette(bool pHighContrast)
    {
        if (pHighContrast)
        {
            ColorBackground = new Color("000000");
            ColorPanel = new Color("0b0b0b");
            ColorPanelLight = new Color("171717");
            ColorText = new Color("ffffff");
            ColorMuted = new Color("e0e0e0");
            ColorAccent = new Color("ffd84a");
            ColorBorder = new Color("ffffff");
        }
        else
        {
            ColorBackground = new Color("101015");
            ColorPanel = new Color("1a1a23");
            ColorPanelLight = new Color("232330");
            ColorText = new Color("f2efe7");
            ColorMuted = new Color("aaa7b5");
            ColorAccent = new Color("e8a24a");
            ColorBorder = new Color("343443");
        }
    }

    private void SavePlayerSettings() => _playerSettings.Save(PlayerSettingsPath);

    /// <summary>Applies text size to the window and refreshes the gamepad and touch handling.</summary>
    private void ApplyPlayerSettings()
    {
        if (IsInsideTree() && GetWindow() is { } window)
        {
            var factor = _playerSettings.TextScale;
            if (OS.HasFeature("mobile"))
            {
                // Phones have no fixed 1100x700 design space: size the UI from the screen density.
                window.ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
                window.ContentScaleSize = Vector2I.Zero;
                factor *= Mathf.Clamp(DisplayServer.ScreenGetDpi() / 160f, 1f, 3f);
            }
            window.ContentScaleFactor = factor;
        }
        _gamepad?.Apply(_playerSettings);
        ApplyMasterVolume();
        UpdateGamepadVisibility();
        UpdateTouchEdgeInput();
    }

    private void ApplyMasterVolume()
    {
        var volume = _playerSettings.MasterVolume;
        AudioServer.SetBusVolumeDb(0, volume <= 0.001f ? -80f : Mathf.LinearToDb(volume));
        AudioServer.SetBusMute(0, volume <= 0.001f);
        _gameScreen?.SetVolume(volume);
    }

    private bool GamepadEnabled => _playerSettings.ShouldShowGamepad(DisplayServer.IsTouchscreenAvailable());

    private void BuildGamepad()
    {
        _gamepad = new VirtualGamepad { Visible = false, Suppressed = () => _gameScreen.IsPauseOpen };
        _gamepad.ActionChanged += InjectGamepadAction;
        _gamepad.PauseRequested += () => _gameScreen.TogglePause();
        AddChild(_gamepad);
        _gameScreen.VisibilityChanged += UpdateGamepadVisibility;
        _gameScreen.VolumeRequested += pVolume =>
        {
            _playerSettings.MasterVolume = pVolume;
            ApplyMasterVolume();
            SavePlayerSettings();
        };
    }

    private void UpdateGamepadVisibility()
    {
        if (_gamepad == null) return;
        _gamepad.Visible = _gameScreen.Visible && GamepadEnabled;
        UpdateTouchEdgeInput();
    }

    /// <summary>The old "tap the screen edge" input is only the fallback when no gamepad is shown.</summary>
    private void UpdateTouchEdgeInput()
    {
        _inputMapper.SetTouchViewport(GamepadEnabled ? Vector2.Zero : GetViewportRect().Size);
    }

    private void InjectGamepadAction(Rm2kInputAction pAction, bool pPressed)
    {
        var key = _inputMapper.GetKey(pAction);
        if (key == Key.None) return;
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pPressed });
    }

    private void AddPlayerPreferenceGroups(HFlowContainer pFlow)
    {
        VBoxContainer Group(string pKey)
        {
            var column = new VBoxContainer { CustomMinimumSize = new Vector2(180, 0) };
            pFlow.AddChild(column);
            column.AddChild(new Label { Text = Tr(pKey), AutowrapMode = TextServer.AutowrapMode.WordSmart });
            return column;
        }

        HSlider Slider(string pName, float pMin, float pMax, float pValue)
        {
            var slider = new HSlider
            {
                Name = pName, MinValue = pMin, MaxValue = pMax, Step = 0.1, Value = pValue,
                CustomMinimumSize = new Vector2(160, 32), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                TooltipText = Tr(pName == "TextScaleSlider" ? "PREF_TEXT_SIZE" : "PREF_GAMEPAD_SIZE"),
            };
            return slider;
        }

        // Dragging changes the window scale, which moves the slider under the finger; apply on release.
        var text = Slider("TextScaleSlider", PlayerSettings.MinTextScale, PlayerSettings.MaxTextScale, _playerSettings.TextScale);
        void CommitText()
        {
            _playerSettings.TextScale = (float)text.Value;
            SavePlayerSettings();
            ApplyPlayerSettings();
        }
        text.DragEnded += changed => { if (changed) CommitText(); };
        // Keyboard and controller changes never emit DragEnded.
        text.ValueChanged += _ => { if (!text.HasFocus() || !Input.IsMouseButtonPressed(MouseButton.Left)) CommitText(); };
        Group("PREF_TEXT_SIZE").AddChild(text);

        var contrast = new CheckButton
        {
            Name = "HighContrastToggle", ButtonPressed = _playerSettings.HighContrast,
            TooltipText = Tr("PREF_HIGH_CONTRAST"),
        };
        contrast.Toggled += pOn =>
        {
            _playerSettings.HighContrast = pOn;
            SavePlayerSettings();
            GetTree().ReloadCurrentScene();
        };
        Group("PREF_HIGH_CONTRAST").AddChild(contrast);

        var mode = new OptionButton { Name = "GamepadModeMenu", TooltipText = Tr("PREF_GAMEPAD") };
        mode.AddItem(Tr("PREF_GAMEPAD_AUTO"));
        mode.AddItem(Tr("PREF_GAMEPAD_ALWAYS"));
        mode.AddItem(Tr("PREF_GAMEPAD_NEVER"));
        mode.Select((int)_playerSettings.Gamepad);
        mode.ItemSelected += pIndex =>
        {
            _playerSettings.Gamepad = (GamepadMode)(int)pIndex;
            SavePlayerSettings();
            ApplyPlayerSettings();
        };
        Group("PREF_GAMEPAD").AddChild(mode);

        var size = Slider("GamepadScaleSlider", PlayerSettings.MinGamepadScale, PlayerSettings.MaxGamepadScale, _playerSettings.GamepadScale);
        size.ValueChanged += pValue =>
        {
            _playerSettings.GamepadScale = (float)pValue;
            SavePlayerSettings();
            _gamepad?.Apply(_playerSettings);
        };
        Group("PREF_GAMEPAD_SIZE").AddChild(size);

        var left = new CheckButton
        {
            Name = "GamepadMirrorToggle", ButtonPressed = _playerSettings.GamepadMirrored,
            TooltipText = Tr("PREF_GAMEPAD_LEFT_HANDED"),
        };
        left.Toggled += pOn =>
        {
            _playerSettings.GamepadMirrored = pOn;
            SavePlayerSettings();
            _gamepad?.Apply(_playerSettings);
        };
        Group("PREF_GAMEPAD_LEFT_HANDED").AddChild(left);

        var controls = new Button { Name = "ControlsButton", Text = Tr("PREF_CONTROLS_OPEN"), CustomMinimumSize = new Vector2(0, 44) };
        controls.Pressed += OpenControlsDialog;
        Group("PREF_CONTROLS").AddChild(controls);
    }
}
