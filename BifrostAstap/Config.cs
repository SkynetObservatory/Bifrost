using System.Text.Json;
using System.Text.Json.Serialization;

namespace BifrostAstap;

/// <summary>
/// Optional configuration file (BifrostAstap.config.json) sitting next
/// to the executable. Missing or unreadable file falls back to defaults.
/// </summary>
internal sealed class Config
{
    /// <summary>
    /// "grid"   — robust grid-search solve (default; tolerates a bad
    ///            FITS header pointing).
    /// "direct" — single-shot solve at the header pointing (faster, but
    ///            fails if the mount was more than ~1 FOV off).
    /// </summary>
    [JsonPropertyName("solveMode")]
    public string SolveMode { get; set; } = "grid";

    /// <summary>
    /// Optional override for the Gaia cache folder. Empty/null falls
    /// through to the library default (a <c>_gaiaCache</c> subfolder
    /// next to <c>Bifrost.dll</c>). Accepts an absolute path or a
    /// path relative to the executable folder. Environment variables
    /// (e.g. %USERPROFILE%) are expanded.
    /// </summary>
    [JsonPropertyName("gaiaCachePath")]
    public string? GaiaCachePath { get; set; }

    public bool UseGridSolve
        => !SolveMode.Equals("direct", StringComparison.OrdinalIgnoreCase)
        && !SolveMode.Equals("solve",  StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Resolve <see cref="GaiaCachePath"/> to an absolute path, or
    /// return null if the user didn't configure one (caller should
    /// then let the library pick its default).
    /// </summary>
    public string? ResolveGaiaCachePath()
    {
        if (string.IsNullOrWhiteSpace(GaiaCachePath)) return null;
        string expanded = Environment.ExpandEnvironmentVariables(GaiaCachePath);
        if (Path.IsPathRooted(expanded)) return expanded;
        return Path.GetFullPath(Path.Combine(GetExeDirectory(), expanded));
    }

    /// <summary>Load from disk; missing/invalid file → defaults.</summary>
    public static Config LoadFromExeFolder()
    {
        string dir = GetExeDirectory();
        string path = Path.Combine(dir, "BifrostAstap.config.json");
        if (!File.Exists(path)) return new Config();

        try
        {
            string json = File.ReadAllText(path);
            var opts = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };
            return JsonSerializer.Deserialize<Config>(json, opts) ?? new Config();
        }
        catch
        {
            // Bad JSON, no permission, etc. — quietly use defaults.
            return new Config();
        }
    }

    internal static string GetExeDirectory()
    {
        // MainModule.FileName resolves to the real .exe even when .NET
        // launches via a wrapper; AppContext.BaseDirectory is the safe
        // fallback (e.g. single-file publish).
        string? exePath = null;
        try { exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName; }
        catch { /* ignored */ }
        string dir = exePath is null ? AppContext.BaseDirectory
                                     : (Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory);
        return dir;
    }
}
