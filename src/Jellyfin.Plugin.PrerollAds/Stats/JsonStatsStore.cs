using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.PrerollAds.Stats;

/// <summary>
/// Stores daily stats in a JSON file. Keeps one year.
/// </summary>
public sealed class JsonStatsStore : IStatsStore
{
    private const int RetentionDays = 366;
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

    private readonly string _filePath;
    private readonly ILogger<JsonStatsStore> _logger;
    private readonly Lock _lock = new();
    private SortedDictionary<DateOnly, DailyStats>? _cache;

    public JsonStatsStore(string filePath, ILogger<JsonStatsStore> logger)
    {
        _filePath = filePath;
        _logger = logger;
    }

    /// <inheritdoc />
    public void Record(DateOnly day, AdEventType type, string? tagId, AdErrorReason? reason = null)
    {
        lock (_lock)
        {
            var stats = GetOrAdd(day);
            stats.Increment(type);
            if (type == AdEventType.Error)
            {
                var key = (reason ?? AdErrorReason.Other).ToString();
                stats.ErrorReasons[key] = stats.ErrorReasons.GetValueOrDefault(key) + 1;
            }

            if (!string.IsNullOrEmpty(tagId))
            {
                if (!stats.ByTag.TryGetValue(tagId, out var counters))
                {
                    counters = new AdCounters();
                    stats.ByTag[tagId] = counters;
                }

                counters.Increment(type);
            }

            Save(day);
        }
    }

    /// <inheritdoc />
    public void SetOptedOutUsers(DateOnly day, int count)
    {
        lock (_lock)
        {
            var stats = GetOrAdd(day);
            if (stats.OptedOutUsers != count)
            {
                stats.OptedOutUsers = count;
                Save(day);
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<KeyValuePair<DateOnly, DailyStats>> GetRange(DateOnly today, int days)
    {
        days = Math.Clamp(days, 1, RetentionDays);
        lock (_lock)
        {
            var map = Load();
            var result = new List<KeyValuePair<DateOnly, DailyStats>>(days);
            int? lastOptedOut = map.LastOrDefault(kv => kv.Key < today.AddDays(1 - days) && kv.Value.OptedOutUsers is not null).Value?.OptedOutUsers;
            for (var d = today.AddDays(1 - days); d <= today; d = d.AddDays(1))
            {
                var stats = map.TryGetValue(d, out var s) ? Clone(s) : new DailyStats();

                // The opted-out count is only written when it changes: carry it forward.
                stats.OptedOutUsers ??= lastOptedOut;
                lastOptedOut = stats.OptedOutUsers;
                result.Add(new(d, stats));
            }

            return result;
        }
    }

    private static DailyStats Clone(DailyStats s) =>
        JsonSerializer.Deserialize<DailyStats>(JsonSerializer.Serialize(s))!;

    private DailyStats GetOrAdd(DateOnly day)
    {
        var map = Load();
        if (!map.TryGetValue(day, out var stats))
        {
            stats = new DailyStats();
            map[day] = stats;
        }

        return stats;
    }

    private SortedDictionary<DateOnly, DailyStats> Load()
    {
        if (_cache is not null)
        {
            return _cache;
        }

        _cache = [];
        if (File.Exists(_filePath))
        {
            try
            {
                using var stream = File.OpenRead(_filePath);
                var data = JsonSerializer.Deserialize<Dictionary<DateOnly, DailyStats>>(stream, SerializerOptions);
                _cache = new SortedDictionary<DateOnly, DailyStats>(data ?? []);
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                _logger.LogError(ex, "Could not read ad stats from {Path}; starting from empty stats", _filePath);
            }
        }

        return _cache;
    }

    private void Save(DateOnly today)
    {
        var map = Load();
        foreach (var old in map.Keys.Where(k => k < today.AddDays(-RetentionDays)).ToList())
        {
            map.Remove(old);
        }

        try
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = _filePath + ".tmp";
            using (var stream = File.Create(tempPath))
            {
                JsonSerializer.Serialize(stream, map, SerializerOptions);
            }

            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch (IOException ex)
        {
            // Stats are best effort and must never break the API.
            _logger.LogWarning(ex, "Could not write ad stats to {Path}", _filePath);
        }
    }
}
