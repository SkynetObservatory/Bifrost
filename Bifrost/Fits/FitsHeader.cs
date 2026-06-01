using System.Globalization;

namespace Bifrost.Fits;

/// <summary>
/// FITS header of a single HDU. Keyword lookup is case-insensitive.
/// Values are stored as raw strings and parsed on demand by the typed
/// accessors.
/// </summary>
public sealed class FitsHeader
{
    private readonly Dictionary<string, string> _values;
    private readonly List<HeaderRecord> _records;

    internal FitsHeader(List<HeaderRecord> records)
    {
        _records = records;
        _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in records)
        {
            if (r.Value is not null && !_values.ContainsKey(r.Key))
                _values[r.Key] = r.Value;
        }
    }

    /// <summary>Raw (unparsed) value for the given keyword, or null if absent.</summary>
    public string? this[string key]
        => _values.TryGetValue(key, out var v) ? v : null;

    public bool ContainsKey(string key) => _values.ContainsKey(key);

    public IEnumerable<string> Keys => _values.Keys;

    public IReadOnlyList<HeaderRecord> Records => _records;

    public bool TryGetDouble(string key, out double value)
    {
        if (_values.TryGetValue(key, out var s) &&
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            return true;
        value = default;
        return false;
    }

    public bool TryGetInt(string key, out int value)
    {
        if (_values.TryGetValue(key, out var s) &&
            int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            return true;
        value = default;
        return false;
    }

    public bool TryGetString(string key, out string? value)
    {
        if (_values.TryGetValue(key, out var s))
        {
            value = s;
            return true;
        }
        value = null;
        return false;
    }

    public double GetDouble(string key)
        => TryGetDouble(key, out var v)
            ? v
            : throw new KeyNotFoundException($"FITS header keyword '{key}' is missing or not a number.");

    public int GetInt(string key)
        => TryGetInt(key, out var v)
            ? v
            : throw new KeyNotFoundException($"FITS header keyword '{key}' is missing or not an integer.");

    public string GetString(string key)
        => TryGetString(key, out var v)
            ? v!
            : throw new KeyNotFoundException($"FITS header keyword '{key}' is missing.");
}

/// <summary>A single key/value/comment line as parsed from the header.</summary>
public readonly record struct HeaderRecord(string Key, string? Value, string? Comment);
