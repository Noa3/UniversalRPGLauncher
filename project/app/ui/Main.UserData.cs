using Godot;
using UniversalRPG.App.Library;

namespace UniversalRPG.App.Ui;

/// <summary>Favorites and play time in the launcher.</summary>
public partial class Main
{
    private const double PlayTimeFlushSeconds = 30;
    private GameUserData _userData = new();
    private Button _favoriteButton = null!;
    private Label _playTimeLabel = null!;
    private GameLibrary.GameEntry? _playingGame;
    private double _unsavedPlaySeconds;

    internal string UserDataPath { get; set; } = GameUserData.DefaultPath;

    private void BuildUserDataControls(VBoxContainer pDetails)
    {
        _userData = new GameUserData(UserDataPath);
        _favoriteButton = new Button
        {
            Name = "FavoriteButton", ToggleMode = true, Visible = false,
            CustomMinimumSize = new Vector2(0, 44), TooltipText = Tr("ACTION_FAVORITE"),
        };
        _favoriteButton.Toggled += pOn =>
        {
            if (_selectedGame == null) return;
            _userData.SetFavorite(_selectedGame.Id, pOn);
            _favoriteButton.Text = Tr(pOn ? "ACTION_UNFAVORITE" : "ACTION_FAVORITE");
            RefreshLibraryView();
        };
        pDetails.AddChild(_favoriteButton);
        _playTimeLabel = new Label { Name = "PlayTimeLabel" };
        _playTimeLabel.AddThemeColorOverride("font_color", ColorMuted);
        pDetails.AddChild(_playTimeLabel);
    }

    private void ShowUserData()
    {
        _favoriteButton.Visible = _selectedGame != null;
        if (_selectedGame == null)
        {
            _playTimeLabel.Text = "";
            return;
        }
        var favorite = _userData.IsFavorite(_selectedGame.Id);
        _favoriteButton.SetPressedNoSignal(favorite);
        _favoriteButton.Text = Tr(favorite ? "ACTION_UNFAVORITE" : "ACTION_FAVORITE");
        var seconds = _userData.PlaySeconds(_selectedGame.Id);
        _playTimeLabel.Text = seconds < 60
            ? Tr("DETAIL_NEVER_PLAYED")
            : Tr("DETAIL_PLAY_TIME").Replace("{time}", GameUserData.FormatPlayTime(seconds));
    }

    private void BeginPlaySession(GameLibrary.GameEntry pGame)
    {
        FlushPlayTime();
        _playingGame = pGame;
        _unsavedPlaySeconds = 0;
    }

    private void TrackPlayTime(double pDelta)
    {
        if (_playingGame == null) return;
        if (_launcher.ActiveRuntimeState != UniversalRPG.Plugins.PluginRuntimeState.Running)
        {
            EndPlaySession();
            return;
        }
        // Time with the pause menu open is not play time.
        if (_gameScreen.IsPauseOpen) return;
        _unsavedPlaySeconds += pDelta;
        if (_unsavedPlaySeconds >= PlayTimeFlushSeconds) FlushPlayTime();
    }

    private void FlushPlayTime()
    {
        if (_playingGame != null && _unsavedPlaySeconds >= 1)
        {
            _userData.AddPlayTime(_playingGame.Id, _unsavedPlaySeconds);
            _unsavedPlaySeconds = 0;
        }
    }

    private void EndPlaySession()
    {
        FlushPlayTime();
        _playingGame = null;
        if (_selectedGame != null) ShowUserData();
    }
}
