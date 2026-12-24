using System;
using System.IO;
using System.Linq;
using Godot;
using UniversalRPG.App.Library;
using UniversalRPG.Core;

namespace UniversalRPG.App.Ui;

/// <summary>List, export and import the saves of the selected game.</summary>
public partial class Main
{
    private Button _savesButton = null!;
    private AcceptDialog? _savesDialog;
    private ItemList _savesList = null!;
    private Label _savesMessage = null!;
    private Button _savesExport = null!;
    private Button _savesImport = null!;
    private CheckBox _savesOverwrite = null!;
    private FileDialog _saveExportDialog = null!;
    private FileDialog _saveImportDialog = null!;
    private string _saveEngineId = "";
    private string _saveGameId = "";

    internal string SaveRootPath { get; set; } = GameLibrary.SaveRoot;

    private void BuildSavesControls(VBoxContainer pDetails)
    {
        _savesButton = new Button
        {
            Name = "SavesButton", Text = Tr("SAVES_BUTTON"), Visible = false, CustomMinimumSize = new Vector2(0, 44),
        };
        _savesButton.Pressed += OpenSavesDialog;
        pDetails.AddChild(_savesButton);
    }

    private void UpdateSavesButton()
    {
        _savesButton.Visible = _selectedGame != null
            && GameSavesView.SaveEngineId(_selectedGame.SelectedPluginId) != null;
    }

    private bool ResolveSaveTarget()
    {
        if (_selectedGame == null) return false;
        var engine = GameSavesView.SaveEngineId(_selectedGame.SelectedPluginId);
        if (engine == null) return false;
        _saveEngineId = engine;
        _saveGameId = GameSaveStore.GameIdFor(engine, _selectedGame.Title, _selectedGame.Path);
        return true;
    }

    private string NativeSaveDirectory() => Path.Combine(SaveRootPath, _saveGameId);

    private string NativeGeneration() =>
        _selectedGame?.SelectedPluginId == UniversalRPG.Plugins.EnginePluginIds.RpgMakerMv ? "MV" : "MZ";

    private void OpenSavesDialog()
    {
        if (!ResolveSaveTarget()) return;
        if (_savesDialog == null) BuildSavesDialog();
        _savesDialog!.Title = Tr("SAVES_TITLE").Replace("{game}", _selectedGame!.Title);
        RefreshSaves();
        _savesDialog.PopupCentered(new Vector2I(520, 480));
    }

    private void BuildSavesDialog()
    {
        _savesDialog = new AcceptDialog { Name = "SavesDialog" };
        var column = new VBoxContainer();
        _savesDialog.AddChild(column);
        _savesList = new ItemList { Name = "SavesList", CustomMinimumSize = new Vector2(440, 200), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        column.AddChild(_savesList);
        _savesMessage = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(440, 0) };
        column.AddChild(_savesMessage);
        _savesOverwrite = new CheckBox { Name = "SavesOverwrite", Text = Tr("SAVES_OVERWRITE") };
        column.AddChild(_savesOverwrite);
        var row = new HBoxContainer();
        column.AddChild(row);
        _savesExport = new Button { Name = "SavesExport", Text = Tr("SAVES_EXPORT"), CustomMinimumSize = new Vector2(0, 44), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _savesExport.Pressed += () => _saveExportDialog.PopupCentered(new Vector2I(700, 480));
        row.AddChild(_savesExport);
        _savesImport = new Button { Name = "SavesImport", Text = Tr("SAVES_IMPORT"), CustomMinimumSize = new Vector2(0, 44), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _savesImport.Pressed += () => _saveImportDialog.PopupCentered(new Vector2I(700, 480));
        row.AddChild(_savesImport);
        AddChild(_savesDialog);

        _saveExportDialog = new FileDialog
        {
            Title = Tr("SAVES_EXPORT"), FileMode = FileDialog.FileModeEnum.SaveFile,
            Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true,
        };
        _saveExportDialog.AddFilter("*.zip", "ZIP");
        _saveExportDialog.FileSelected += ExportSaves;
        AddChild(_saveExportDialog);
        _saveImportDialog = new FileDialog
        {
            Title = Tr("SAVES_IMPORT"), FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true,
        };
        _saveImportDialog.AddFilter("*.zip", "ZIP");
        _saveImportDialog.FileSelected += ImportSaves;
        AddChild(_saveImportDialog);
    }

    private void RefreshSaves()
    {
        _savesList.Clear();
        var rows = GameSavesView.Describe(SaveRootPath, _saveEngineId, _saveGameId);
        foreach (var row in rows)
        {
            var time = row.SavedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            if (row.Native)
            {
                _savesList.AddItem($"{row.Label}  ·  {time}");
                continue;
            }
            var parts = row.Label.Split('|', 2);
            _savesList.AddItem(Tr("SAVES_ROW").Replace("{slot}", parts[0]).Replace("{title}", parts[1])
                .Replace("{time}", time).Replace("{play}", GameUserData.FormatPlayTime(row.PlaySeconds)));
        }
        var native = GameSavesView.UsesNativeFiles(_saveEngineId);
        _savesExport.Disabled = rows.Count == 0;
        _savesMessage.Text = rows.Count == 0 ? Tr("SAVES_NONE") : "";
    }

    private void ExportSaves(string pPath)
    {
        if (!pPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) pPath += ".zip";
        var problem = "";
        var ok = GameSavesView.UsesNativeFiles(_saveEngineId)
            ? SaveBackup.ExportNative(NativeSaveDirectory(), NativeGeneration(), pPath, out problem)
            : SaveBackup.Export(SaveRootPath, _saveGameId, pPath, out problem);
        _savesMessage.Text = ok ? Tr("SAVES_EXPORTED") : problem;
    }

    private void ImportSaves(string pPath)
    {
        string problem;
        int count;
        if (GameSavesView.UsesNativeFiles(_saveEngineId))
        {
            Directory.CreateDirectory(NativeSaveDirectory());
            count = SaveBackup.ImportNative(pPath, NativeSaveDirectory(), NativeGeneration(), _savesOverwrite.ButtonPressed, out problem).Count;
        }
        else
        {
            count = SaveBackup.Import(pPath, SaveRootPath, _saveGameId, _saveEngineId, _savesOverwrite.ButtonPressed, out problem).Count;
        }
        RefreshSaves();
        _savesMessage.Text = problem.Length > 0 ? problem : Tr("SAVES_IMPORTED").Replace("{count}", count.ToString());
    }
}
