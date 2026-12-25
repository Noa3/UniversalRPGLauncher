using System;
using Godot;

namespace UniversalRPG.App.Library;

/// <summary>
/// Per-game player data that belongs to the person, not to detection: favorites,
/// play time and the last time a game was played. Kept in its own file so a
/// library rescan or a changed detection result can never lose it.
/// </summary>
public sealed class GameUserData
{
    public const string DefaultPath = "user://game_user_data.cfg";
    private const long MaxSeconds = 100L * 365 * 24 * 3600;
    private readonly ConfigFile _config = new();
    private readonly string _path;

    public GameUserData(string? pPath = null)
    {
        _path = string.IsNullOrWhiteSpace(pPath) ? DefaultPath : pPath;
        _config.Load(_path); // missing or unreadable file simply means no data yet
    }

    public bool IsFavorite(string pGameId) => ReadLong(pGameId, "favorite") == 1;

    public void SetFavorite(string pGameId, bool pFavorite)
    {
        _config.SetValue(pGameId, "favorite", pFavorite ? 1L : 0L);
        Save();
    }

    /// <summary>Total play time in whole seconds.</summary>
    public long PlaySeconds(string pGameId) => Math.Clamp(ReadLong(pGameId, "play_seconds"), 0, MaxSeconds);

    /// <summary>Unix time of the last play session, or 0 when never played.</summary>
    public long LastPlayedUnix(string pGameId) => Math.Max(0, ReadLong(pGameId, "last_played"));

    /// <summary>Adds a finished stretch of play time; negative or absurd values are ignored.</summary>
    public void AddPlayTime(string pGameId, double pSeconds, long? pNowUnix = null)
    {
        if (double.IsNaN(pSeconds) || pSeconds < 1 || pSeconds > 24 * 3600) return;
        _config.SetValue(pGameId, "play_seconds", Math.Min(MaxSeconds, PlaySeconds(pGameId) + (long)pSeconds));
        _config.SetValue(pGameId, "last_played", pNowUnix ?? (long)Time.GetUnixTimeFromSystem());
        Save();
    }

    public static string FormatPlayTime(long pSeconds)
    {
        var minutes = pSeconds / 60;
        return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60:00} min";
    }

    private long ReadLong(string pGameId, string pKey)
    {
        var value = _config.GetValue(pGameId, pKey, 0L);
        return value.VariantType == Variant.Type.Int ? value.AsInt64() : 0;
    }

    private void Save()
    {
        var error = _config.Save(_path);
        if (error != Error.Ok) GD.PushWarning($"Could not save player data to {_path}: {error}");
    }
}
