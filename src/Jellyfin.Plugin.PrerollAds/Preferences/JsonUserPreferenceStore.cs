using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.PrerollAds.Preferences;

/// <summary>
/// Stores preferences in a dedicated JSON file, separate from the plugin configuration so
/// that an admin saving the config page never overwrites a choice a user just made.
/// </summary>
public sealed class JsonUserPreferenceStore : IUserPreferenceStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

    private readonly string _filePath;
    private readonly ILogger<JsonUserPreferenceStore> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();
    private Dictionary<Guid, UserAdPreference>? _cache;

    public JsonUserPreferenceStore(string filePath, ILogger<JsonUserPreferenceStore> logger, TimeProvider timeProvider)
    {
        _filePath = filePath;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public UserAdPreference? Get(Guid userId)
    {
        lock (_lock)
        {
            return Load().GetValueOrDefault(userId);
        }
    }

    /// <inheritdoc />
    public UserAdPreference Set(Guid userId, bool adsEnabled)
    {
        var preference = new UserAdPreference(adsEnabled, _timeProvider.GetUtcNow());
        lock (_lock)
        {
            var map = Load();
            map[userId] = preference;
            Save(map);
        }

        return preference;
    }

    /// <inheritdoc />
    public void Remove(Guid userId)
    {
        lock (_lock)
        {
            var map = Load();
            if (map.Remove(userId))
            {
                Save(map);
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<Guid, UserAdPreference> GetAll()
    {
        lock (_lock)
        {
            return new Dictionary<Guid, UserAdPreference>(Load());
        }
    }

    private Dictionary<Guid, UserAdPreference> Load()
    {
        if (_cache is not null)
        {
            return _cache;
        }

        _cache = [];
        if (!File.Exists(_filePath))
        {
            return _cache;
        }

        try
        {
            using var stream = File.OpenRead(_filePath);
            _cache = JsonSerializer.Deserialize<Dictionary<Guid, UserAdPreference>>(stream, SerializerOptions) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // Do not lose the file: keep a copy and start fresh. Users fall back to the admin default.
            _logger.LogError(ex, "Could not read ad preferences from {Path}; a backup is kept and preferences are reset", _filePath);
            TryBackup();
        }

        return _cache;
    }

    private void Save(Dictionary<Guid, UserAdPreference> map)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Write to a temp file then move, so a crash never leaves a half-written file.
        var tempPath = _filePath + ".tmp";
        using (var stream = File.Create(tempPath))
        {
            JsonSerializer.Serialize(stream, map, SerializerOptions);
        }

        File.Move(tempPath, _filePath, overwrite: true);
    }

    private void TryBackup()
    {
        try
        {
            File.Copy(_filePath, _filePath + ".corrupt-" + _timeProvider.GetUtcNow().ToUnixTimeSeconds(), overwrite: true);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Could not back up {Path}", _filePath);
        }
    }
}
