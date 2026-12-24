using System.Collections.Generic;
using Godot;
using UniversalRPG.Rm2k.Input;

namespace UniversalRPG.App.Ui;

/// <summary>Dialog to remap the keyboard controls of the game.</summary>
public partial class Main
{
    private static readonly Rm2kInputAction[] RemappableActions =
    {
        Rm2kInputAction.MoveUp, Rm2kInputAction.MoveDown, Rm2kInputAction.MoveLeft, Rm2kInputAction.MoveRight,
        Rm2kInputAction.Confirm, Rm2kInputAction.Cancel, Rm2kInputAction.Menu,
    };

    private readonly Dictionary<Rm2kInputAction, Button> _bindingButtons = new();
    private AcceptDialog? _controlsDialog;
    private Label? _controlsMessage;
    private Rm2kInputAction _capturing = Rm2kInputAction.None;

    /// <summary>Rebuilds the mapper from defaults plus the saved remaps.</summary>
    private void ApplyKeyBindings()
    {
        _inputMapper.ResetDefaults();
        foreach (var (action, key) in _playerSettings.KeyBindings)
            _inputMapper.BindKey(action, key);
    }

    private static string ActionLabelKey(Rm2kInputAction pAction) => "CONTROLS_ACTION_" + pAction.ToString().ToUpperInvariant();

    private void OpenControlsDialog()
    {
        if (_controlsDialog == null) BuildControlsDialog();
        _capturing = Rm2kInputAction.None;
        _controlsMessage!.Text = Tr("CONTROLS_HINT");
        RefreshBindingButtons();
        _controlsDialog!.PopupCentered(new Vector2I(460, 520));
    }

    private void BuildControlsDialog()
    {
        _controlsDialog = new AcceptDialog { Title = Tr("PREF_CONTROLS"), Name = "ControlsDialog" };
        var column = new VBoxContainer();
        _controlsDialog.AddChild(column);
        _controlsMessage = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(380, 0) };
        column.AddChild(_controlsMessage);
        foreach (var action in RemappableActions)
        {
            var row = new HBoxContainer();
            row.AddChild(new Label { Text = Tr(ActionLabelKey(action)), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            var button = new Button { Name = "Bind" + action, CustomMinimumSize = new Vector2(150, 44), ToggleMode = false };
            var captured = action;
            button.Pressed += () => BeginCapture(captured);
            _bindingButtons[action] = button;
            row.AddChild(button);
            column.AddChild(row);
        }
        var reset = new Button { Name = "ResetBindings", Text = Tr("CONTROLS_RESET"), CustomMinimumSize = new Vector2(0, 44) };
        reset.Pressed += () =>
        {
            _playerSettings.KeyBindings.Clear();
            SavePlayerSettings();
            ApplyKeyBindings();
            _capturing = Rm2kInputAction.None;
            _controlsMessage!.Text = Tr("CONTROLS_HINT");
            RefreshBindingButtons();
        };
        column.AddChild(reset);
        _controlsDialog.WindowInput += OnControlsInput;
        AddChild(_controlsDialog);
    }

    private void BeginCapture(Rm2kInputAction pAction)
    {
        _capturing = pAction;
        _controlsMessage!.Text = Tr("CONTROLS_PRESS_KEY").Replace("{action}", Tr(ActionLabelKey(pAction)));
        RefreshBindingButtons();
    }

    private void RefreshBindingButtons()
    {
        foreach (var (action, button) in _bindingButtons)
        {
            button.Text = _capturing == action ? Tr("CONTROLS_WAITING") : _inputMapper.GetKey(action).ToString();
            button.ReleaseFocus();
        }
    }

    private void OnControlsInput(InputEvent pEvent)
    {
        if (_capturing == Rm2kInputAction.None || pEvent is not InputEventKey { Pressed: true, Echo: false } key) return;
        _controlsDialog!.SetInputAsHandled();
        var code = key.Keycode == Key.None ? key.PhysicalKeycode : key.Keycode;
        if (code == Key.Escape)
        {
            _capturing = Rm2kInputAction.None;
            _controlsMessage!.Text = Tr("CONTROLS_HINT");
        }
        else if (!PlayerSettings.IsBindable(code))
        {
            _controlsMessage!.Text = Tr("CONTROLS_NOT_ALLOWED").Replace("{key}", OS.GetKeycodeString(code));
        }
        else if (_inputMapper.GetAction(code) is var owner && owner != Rm2kInputAction.None && owner != _capturing)
        {
            _controlsMessage!.Text = Tr("CONTROLS_IN_USE").Replace("{key}", OS.GetKeycodeString(code))
                .Replace("{action}", Tr(ActionLabelKey(owner)));
        }
        else if (_inputMapper.BindKey(_capturing, code))
        {
            _playerSettings.KeyBindings[_capturing] = code;
            SavePlayerSettings();
            _capturing = Rm2kInputAction.None;
            _controlsMessage!.Text = Tr("CONTROLS_HINT");
        }
        RefreshBindingButtons();
    }
}
