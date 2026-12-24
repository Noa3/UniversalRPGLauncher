using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using UniversalRPG.Core;
using UniversalRPG.GameDetectorNs;
using UniversalRPG.Plugins;

namespace UniversalRPG.App.Library;

public partial class GameLibrary : RefCounted
{
	public const string SettingsPath = "user://library.cfg";
	public const int MaxScanDepth = 4;
	public const int MaxScanDirectories = 4096;

	public enum GameCompatibilityStatus
	{
		Unknown,
		Ambiguous,
		Malformed,
		DetectionOnly,
		Supported,
		RegistryFailure,
	}

	public class GameEntry
	{
		public string Id;
		public string Title;
		public string Path;
		public GameDetector.DetectionResult Detection;
		public string SelectedPluginId { get; internal set; } = "";
		public string ExplicitPluginId { get; internal set; } = "";
		public GameCompatibilityStatus CompatibilityStatus { get; internal set; }
		public bool LoadedFromPersistence { get; internal set; }
		public IReadOnlyList<EngineDetectionCandidate> Candidates => Detection.Candidates;
		public IReadOnlyList<PluginDiagnostic> Diagnostics => Detection.Diagnostics;
		public int DetectionScore => Candidates.Count == 0 ? 0 : Candidates[0].Score;
		public double DetectionConfidence => Candidates.Count == 0 ? 0 : Candidates[0].Confidence;

		public GameEntry(
			string pPath,
			GameDetector.DetectionResult pDetection,
			string pSelectedPluginId = "",
			GameCompatibilityStatus pCompatibilityStatus = GameCompatibilityStatus.Unknown
		)
		{
			Path = pPath;
			Detection = pDetection;
			Id = pPath.Sha256Text();
			Title = string.IsNullOrEmpty(pDetection.Title) ? System.IO.Path.GetFileName(pPath) : pDetection.Title;
			SelectedPluginId = pSelectedPluginId;
			CompatibilityStatus = pCompatibilityStatus;
		}
	}

	public string RootPath { get; private set; } = "";

	/// <summary>
	/// Where the launcher stores per-game saves, isolated from the original
	/// game directories. This is the launcher's own data folder.
	/// </summary>
	public static string SaveRoot => ProjectSettings.GlobalizePath("user://saves");

	public List<GameEntry> Games { get; } = new();

	private readonly GameDetector _detector;
	private readonly EnginePluginRegistry _runtimeRegistry;
	private readonly string _settingsPath;
	private readonly Dictionary<string, StoredGameRecord> _persistedRecords = new(StringComparer.Ordinal);
	private bool _persistedRecordsLoaded;
	private long _scanGeneration;
	private readonly int _ownerThreadId = System.Environment.CurrentManagedThreadId;


	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
	};

	public GameLibrary(
		GameDetector? pDetector = null,
		EnginePluginRegistry? pRuntimeRegistry = null,
		string? pSettingsPath = null
	)
	{
		_detector = pDetector ?? new GameDetector();
		_runtimeRegistry = pRuntimeRegistry ?? BuiltInEnginePluginCatalog.CreateRuntimeRegistry();
		_settingsPath = string.IsNullOrWhiteSpace(pSettingsPath) ? SettingsPath : pSettingsPath;
	}

	public void LoadSettings()
	{
		var defaultPath = ProjectSettings.GlobalizePath("user://games");
		var config = new ConfigFile();
		if (config.Load(_settingsPath) == Error.Ok)
		{
			RootPath = config.GetValue("library", "games_directory", defaultPath).AsString();
			LoadPersistedRecords(config);
		}
		else
		{
			RootPath = defaultPath;
			_persistedRecords.Clear();
			_persistedRecordsLoaded = true;
		}
		SetRootPath(RootPath, false);
	}

	public Error SetRootPath(string pPath, bool pPersist = true)
	{
		var normalized = pPath.StripEdges().Replace("\\", "/").SimplifyPath();
		if (string.IsNullOrEmpty(normalized))
		{
			return Error.InvalidParameter;
		}
		if (normalized.StartsWith("user://") || normalized.StartsWith("res://"))
		{
			normalized = ProjectSettings.GlobalizePath(normalized);
		}
		var error = DirAccess.MakeDirRecursiveAbsolute(normalized);
		if (error != Error.Ok && error != Error.AlreadyExists)
		{
			return error;
		}
		RootPath = normalized;
		_scanGeneration++;
		if (pPersist)
		{
			SaveSettings();
		}
		return Error.Ok;
	}

	public List<GameEntry> Scan()
	{
		using var scan = BeginScan();
		scan.Completion.GetAwaiter().GetResult();
		ApplyScan(scan);
		return Games;
	}

	/// <summary>Snapshots user choices before starting isolated background inspection.</summary>
	public GameLibraryScan BeginScan()
	{
		EnsurePersistedRecordsLoaded();
		var records = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var record in _persistedRecords.Values) records.TryAdd(record.Path, record.ExplicitPluginId);
		return new GameLibraryScan(RootPath, ++_scanGeneration, path =>
		{
			var restored = records.TryGetValue(path, out var choice);
			var playableChoice = !string.IsNullOrEmpty(choice)
				&& _runtimeRegistry.TryGet(choice, out var plugin) && plugin != null
				&& (plugin.Metadata.Capabilities & PluginCapability.Runtime) != 0;
			// One fresh inspection applies the saved choice; do not read the same game twice.
			var detection = _detector.Analyze(path, playableChoice ? choice : null);
			var entry = new GameEntry(path, detection, detection.Report.SelectedCandidate?.PluginId ?? "",
				DetermineCompatibility(detection)) { LoadedFromPersistence = restored };
			if (playableChoice && !detection.Report.IsMalformed && !detection.Report.IsAmbiguous
				&& detection.Report.SelectedCandidate?.PluginId == choice) entry.ExplicitPluginId = choice!;
			return entry;
		});
	}

	/// <summary>Commits a completed snapshot only on the owning/UI thread.</summary>
	public bool ApplyScan(GameLibraryScan pScan)
	{
		if (pScan == null) throw new ArgumentNullException(nameof(pScan));
		if (System.Environment.CurrentManagedThreadId != _ownerThreadId)
			throw new InvalidOperationException("Scan results must be committed on the library's owning thread.");
		if (pScan.IsCancellationRequested || !pScan.Completion.IsCompletedSuccessfully
			|| pScan.Generation != _scanGeneration
			|| !RootPath.Equals(pScan.RootPath, StringComparison.OrdinalIgnoreCase)) return false;
		Games.Clear();
		Games.AddRange(pScan.Completion.Result);
		PersistEntries();
		return true;
	}

	/// <summary>
	/// Imports one explicit folder or supported archive and persists its complete
	/// detection snapshot. Unknown and ambiguous sources are retained so the UI
	/// can explain why launch is unavailable instead of silently dropping them.
	/// </summary>
	public GameEntry? Import(string pPath, bool pPersist = true)
	{
		EnsurePersistedRecordsLoaded();
		var normalized = NormalizeSourcePath(pPath);
		if (string.IsNullOrEmpty(normalized)
			|| (!Directory.Exists(normalized) && !File.Exists(normalized)))
		{
			return null;
		}

		var entry = ImportInternal(normalized);
		UpsertEntry(entry);
		if (pPersist)
		{
			PersistEntry(entry);
		}
		return entry;
	}

	/// <summary>App-owned directory that receives extracted archives; never the user's game folders.</summary>
	public static string ImportedGamesRoot => ProjectSettings.GlobalizePath("user://imported_games");

	/// <summary>
	/// Imports a game from a ZIP: safe extraction into a new staging directory, then an atomic
	/// move into the app-owned imported-games directory, then normal detection. The archive and
	/// the user's own folders are never modified. On failure nothing stays on disk.
	/// </summary>
	public GameEntry? ImportArchive(string pArchivePath, out string pError, string? pImportRoot = null)
	{
		pError = "";
		var importRoot = pImportRoot ?? ImportedGamesRoot;
		var baseName = Path.GetFileNameWithoutExtension(pArchivePath);
		var cleanName = new string(baseName.Select(pChar => char.IsLetterOrDigit(pChar) || pChar == '-' || pChar == '_' ? pChar : '_').ToArray());
		if (string.IsNullOrEmpty(cleanName))
		{
			cleanName = "game";
		}
		cleanName = cleanName.Length > 48 ? cleanName[..48] : cleanName;
		var id = Guid.NewGuid().ToString("N")[..8];
		var staging = Path.Combine(importRoot, ".staging-" + id);
		var final = Path.Combine(importRoot, cleanName + "-" + id);
		try
		{
			Directory.CreateDirectory(importRoot);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			pError = "The import directory could not be created.";
			return null;
		}

		var result = SafeArchiveExtractor.Extract(pArchivePath, staging);
		if (!result.Success)
		{
			pError = result.Reason;
			return null;
		}

		try
		{
			Directory.Move(staging, final);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			try { Directory.Delete(staging, true); } catch (Exception) { }
			pError = "The extracted game could not be moved into place.";
			return null;
		}

		// A ZIP often wraps the game in one folder: descend into it when the top level is only that.
		var gameRoot = final;
		var entries = Directory.GetFileSystemEntries(final);
		if (entries.Length == 1 && Directory.Exists(entries[0]))
		{
			gameRoot = entries[0];
		}
		var entry = LooksLikeGameRoot(gameRoot) ? Import(gameRoot) : null;
		if (entry == null)
		{
			try { Directory.Delete(final, true); } catch (Exception) { }
			pError = "The extracted folder is not a recognizable game.";
		}
		return entry;
	}

	private static readonly HashSet<string> GameRootMarkers = new(StringComparer.OrdinalIgnoreCase)
	{
		"RPG_RT.ldb", "RPG_RT.lmt", "RPG_RT.ini", "Game.ini", "Game.exe", "index.html",
		"package.json", "Game.dat", "BasicData", "Data", "www", "Scripts"
	};

	internal static bool LooksLikeGameRoot(string pPath)
	{
		try
		{
			foreach (var entry in new DirectoryInfo(pPath).EnumerateFileSystemInfos())
			{
				if (!entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && GameRootMarkers.Contains(entry.Name))
				{
					return true;
				}
			}
			return false;
		}
		catch
		{
			return false;
		}
	}

	internal static bool ShouldSkipDirectory(string pName)
	{
		return pName.StartsWith(".", StringComparison.Ordinal)
			|| pName.Equals("node_modules", StringComparison.OrdinalIgnoreCase)
			|| pName.Equals("locales", StringComparison.OrdinalIgnoreCase)
			|| pName.Equals("pnacl", StringComparison.OrdinalIgnoreCase)
			|| pName.Equals("swiftshader", StringComparison.OrdinalIgnoreCase)
			|| pName.Equals("img", StringComparison.OrdinalIgnoreCase)
			|| pName.Equals("audio", StringComparison.OrdinalIgnoreCase)
			|| pName.Equals("fonts", StringComparison.OrdinalIgnoreCase)
			|| pName.Equals("effects", StringComparison.OrdinalIgnoreCase);
	}

	private void SaveSettings()
	{
		var config = new ConfigFile();
		config.Load(_settingsPath);
		config.SetValue("library", "games_directory", RootPath);
		foreach (var record in _persistedRecords.Values)
		{
			config.SetValue("games", record.Id, JsonSerializer.Serialize(record, JsonOptions));
		}
		config.Save(_settingsPath);
	}

	private GameEntry ImportInternal(string pPath)
	{
		var detection = _detector.Analyze(pPath);
		var selected = detection.Report.SelectedCandidate;
		var entry = new GameEntry(
			pPath,
			detection,
			selected?.PluginId ?? "",
			DetermineCompatibility(detection)
		);
		var persisted = FindPersistedRecord(entry);
		if (persisted != null)
		{
			entry.LoadedFromPersistence = true;
			// Automatic historical selections are not user overrides. Revalidate an
			// explicit choice against the current files, not the persisted candidate list.
			if (!string.IsNullOrEmpty(persisted.ExplicitPluginId))
				TrySelectEngine(entry, persisted.ExplicitPluginId, out _, false);
		}
		return entry;
	}

	public bool TrySelectEngine(GameEntry pEntry, string pPluginId, out string pError, bool pPersist = true)
	{
		pError = "";
		if (pEntry == null || pPluginId == null)
		{
			pError = "A game and engine choice are required.";
			return false;
		}
		var detection = _detector.Analyze(pEntry.Path, pPluginId);
		if (!string.IsNullOrEmpty(pPluginId)
			&& (detection.Report.IsMalformed || detection.Report.IsUnknown
				|| detection.Report.IsAmbiguous
				|| detection.Report.SelectedCandidate?.PluginId != pPluginId
				|| !_runtimeRegistry.TryGet(pPluginId, out var plugin) || plugin == null
				|| (plugin.Metadata.Capabilities & PluginCapability.Runtime) == 0))
		{
			pError = "The chosen engine is not a currently detected playable candidate.";
			return false;
		}
		pEntry.Detection = detection;
		pEntry.SelectedPluginId = detection.Report.SelectedCandidate?.PluginId ?? "";
		pEntry.ExplicitPluginId = pPluginId;
		pEntry.CompatibilityStatus = DetermineCompatibility(detection);
		if (pPersist) PersistEntry(pEntry);
		return true;
	}

	private void UpsertEntry(GameEntry pEntry)
	{
		for (var index = Games.Count - 1; index >= 0; index -= 1)
		{
			if (Games[index].Id.Equals(pEntry.Id, StringComparison.Ordinal))
			{
				Games.RemoveAt(index);
			}
		}
		Games.Add(pEntry);
		Games.Sort((pLeft, pRight) => string.Compare(pLeft.Title, pRight.Title, StringComparison.OrdinalIgnoreCase));
	}

	internal static bool IsRecognized(GameDetector.DetectionResult pDetection)
	{
		return pDetection.Engine != GameDetector.EngineType.Unknown || pDetection.Candidates.Count > 0;
	}

	private GameCompatibilityStatus DetermineCompatibility(GameDetector.DetectionResult pDetection)
	{
		var report = pDetection.Report;
		if (report.IsMalformed || report.SelectedCandidate?.Status == EngineDetectionStatus.Malformed)
		{
			return GameCompatibilityStatus.Malformed;
		}
		if (report.IsAmbiguous)
		{
			return GameCompatibilityStatus.Ambiguous;
		}
		var candidate = report.SelectedCandidate;
		if (report.IsUnknown || candidate == null)
		{
			return GameCompatibilityStatus.Unknown;
		}
		if (!_runtimeRegistry.TryGet(candidate.PluginId, out var plugin) || plugin == null)
		{
			return GameCompatibilityStatus.RegistryFailure;
		}
		if (candidate.Status != EngineDetectionStatus.Supported
			|| (plugin.Metadata.Capabilities & PluginCapability.Runtime) == 0)
		{
			return GameCompatibilityStatus.DetectionOnly;
		}
		return GameCompatibilityStatus.Supported;
	}

	private void PersistEntries()
	{
		foreach (var entry in Games)
		{
			_persistedRecords[entry.Id] = CreateRecord(entry);
		}
		SaveSettings();
	}

	private void PersistEntry(GameEntry pEntry)
	{
		_persistedRecords[pEntry.Id] = CreateRecord(pEntry);
		SaveSettings();
	}

	private StoredGameRecord CreateRecord(GameEntry pEntry)
	{
		var report = pEntry.Detection.Report;
		return new StoredGameRecord
		{
			SchemaVersion = 1,
			Id = pEntry.Id,
			Path = pEntry.Path,
			Title = pEntry.Title,
			SelectedPluginId = pEntry.SelectedPluginId,
			ExplicitPluginId = pEntry.ExplicitPluginId,
			CompatibilityStatus = pEntry.CompatibilityStatus.ToString(),
			Confidence = pEntry.Detection.Confidence.ToString(),
			DetectionScore = pEntry.DetectionScore,
			EngineId = report.SelectedCandidate?.EngineId ?? "",
			Evidence = pEntry.Detection.Evidence.ToList(),
			Candidates = report.Candidates.Select(CreateCandidateRecord).ToList(),
			Diagnostics = pEntry.Diagnostics.Select(pDiagnostic => new StoredDiagnostic
			{
				Severity = pDiagnostic.Severity.ToString(),
				Code = pDiagnostic.Code,
				Message = pDiagnostic.Message,
			}).ToList(),
		};
	}

	private static StoredCandidate CreateCandidateRecord(EngineDetectionCandidate pCandidate)
	{
		return new StoredCandidate
		{
			PluginId = pCandidate.PluginId,
			EngineId = pCandidate.EngineId,
			DisplayName = pCandidate.DisplayName,
			Generation = pCandidate.Generation,
			Version = pCandidate.EngineVersion?.ToString() ?? "",
			Score = pCandidate.Score,
			Status = pCandidate.Status.ToString(),
			Reason = pCandidate.Reason,
			Evidence = pCandidate.Evidence.ToList(),
		};
	}

	private StoredGameRecord? FindPersistedRecord(GameEntry pEntry)
	{
		if (_persistedRecords.TryGetValue(pEntry.Id, out var byId))
		{
			return byId;
		}
		return _persistedRecords.Values.FirstOrDefault(pRecord =>
			pRecord.Path.Equals(pEntry.Path, StringComparison.OrdinalIgnoreCase));
	}

	private void EnsurePersistedRecordsLoaded()
	{
		if (_persistedRecordsLoaded)
		{
			return;
		}
		var config = new ConfigFile();
		if (config.Load(_settingsPath) == Error.Ok)
		{
			LoadPersistedRecords(config);
		}
		else
		{
			_persistedRecordsLoaded = true;
		}
	}

	private void LoadPersistedRecords(ConfigFile pConfig)
	{
		_persistedRecords.Clear();
		if (!pConfig.HasSection("games"))
		{
			_persistedRecordsLoaded = true;
			return;
		}
		foreach (var key in pConfig.GetSectionKeys("games"))
		{
			var json = pConfig.GetValue("games", key, "").AsString();
			if (string.IsNullOrEmpty(json))
			{
				continue;
			}
			try
			{
				var record = JsonSerializer.Deserialize<StoredGameRecord>(json, JsonOptions);
				if (record != null && !string.IsNullOrEmpty(record.Id) && !string.IsNullOrEmpty(record.Path))
				{
					_persistedRecords[record.Id] = record;
				}
			}
			catch (JsonException)
			{
				// A damaged optional record must not prevent the legacy library setting
				// or the remaining game records from loading.
			}
		}
		_persistedRecordsLoaded = true;
	}

	private static string NormalizeSourcePath(string pPath)
	{
		if (string.IsNullOrWhiteSpace(pPath))
		{
			return "";
		}
		var normalized = pPath.StripEdges().Replace("\\", "/").SimplifyPath();
		if (normalized.StartsWith("user://") || normalized.StartsWith("res://"))
		{
			normalized = ProjectSettings.GlobalizePath(normalized);
		}
		try
		{
			return Path.GetFullPath(normalized).Replace("\\", "/").TrimEnd('/');
		}
		catch
		{
			return "";
		}
	}

	private sealed class StoredGameRecord
	{
		public int SchemaVersion { get; set; }
		public string Id { get; set; } = "";
		public string Path { get; set; } = "";
		public string Title { get; set; } = "";
		public string SelectedPluginId { get; set; } = "";
		public string ExplicitPluginId { get; set; } = "";
		public string CompatibilityStatus { get; set; } = "";
		public string Confidence { get; set; } = "";
		public int DetectionScore { get; set; }
		public string EngineId { get; set; } = "";
		public List<string> Evidence { get; set; } = new();
		public List<StoredCandidate> Candidates { get; set; } = new();
		public List<StoredDiagnostic> Diagnostics { get; set; } = new();
	}

	private sealed class StoredCandidate
	{
		public string PluginId { get; set; } = "";
		public string EngineId { get; set; } = "";
		public string DisplayName { get; set; } = "";
		public string Generation { get; set; } = "";
		public string Version { get; set; } = "";
		public int Score { get; set; }
		public string Status { get; set; } = "";
		public string Reason { get; set; } = "";
		public List<string> Evidence { get; set; } = new();
	}

	private sealed class StoredDiagnostic
	{
		public string Severity { get; set; } = "";
		public string Code { get; set; } = "";
		public string Message { get; set; } = "";
	}
}
