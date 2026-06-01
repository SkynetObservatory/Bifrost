using System.Globalization;

namespace BifrostCli;

/// <summary>
/// Command-line argument set. Every option mirrors a parameter of the
/// underlying Bifrost library; unset fields fall through to the
/// library's own defaults.
/// </summary>
internal sealed class Args
{
    public string? FitsPath              { get; set; }
    public int?    HduIndex              { get; set; }
    public string? CachePath             { get; set; }
    public bool    UseOnlineFallback     { get; set; }
    public string  SolveMode             { get; set; } = "grid";  // "grid" | "solve"
    public string? OutputPath            { get; set; }
    public bool    Pretty                { get; set; } = true;

    // Star detection
    public double? ThresholdSigma        { get; set; }

    // Solve & SolveGrid shared parameters
    public int?    DetectionLimit        { get; set; }
    public int?    GaiaLimit             { get; set; }
    public double? SparsifyRadiusDeg     { get; set; }
    public double? FovMultiplier         { get; set; }
    public double? Tolerance             { get; set; }
    public double? QuadsTolerance        { get; set; }
    public string? Asterism              { get; set; }  // "quad" | "triangle"
    public double? MinMatch              { get; set; }
    public double? SearchCenterRa        { get; set; }
    public double? SearchCenterDec       { get; set; }

    // SolveGrid only
    public double? SearchRadiusDeg       { get; set; }
    public int?    GridSteps             { get; set; }
    public int?    EarlyExitMatchCount   { get; set; }
    public int?    MaxParallelism        { get; set; }

    public bool ShowHelp { get; set; }

    public static Args Parse(string[] argv)
    {
        var a = new Args();
        for (int i = 0; i < argv.Length; i++)
        {
            switch (argv[i].ToLowerInvariant())
            {
                case "-h": case "--help":              a.ShowHelp = true; break;
                case "-f": case "--fits":              a.FitsPath = NextStr(argv, ref i); break;
                case "--hdu":                          a.HduIndex = NextInt(argv, ref i); break;
                case "-c": case "--cache":             a.CachePath = NextStr(argv, ref i); break;
                case "--online-fallback":              a.UseOnlineFallback = true; break;
                case "-m": case "--mode":              a.SolveMode = NextStr(argv, ref i); break;
                case "-o": case "--output":            a.OutputPath = NextStr(argv, ref i); break;
                case "--compact":                      a.Pretty = false; break;

                case "--threshold-sigma":              a.ThresholdSigma = NextDouble(argv, ref i); break;
                case "--detection-limit":              a.DetectionLimit = NextInt(argv, ref i); break;
                case "--gaia-limit":                   a.GaiaLimit = NextInt(argv, ref i); break;
                case "--sparsify-radius":              a.SparsifyRadiusDeg = NextDouble(argv, ref i); break;
                case "--fov-multiplier":               a.FovMultiplier = NextDouble(argv, ref i); break;
                case "--tolerance":                    a.Tolerance = NextDouble(argv, ref i); break;
                case "--quads-tolerance":              a.QuadsTolerance = NextDouble(argv, ref i); break;
                case "--asterism":                     a.Asterism = NextStr(argv, ref i); break;
                case "--min-match":                    a.MinMatch = NextDouble(argv, ref i); break;
                case "--search-center-ra":             a.SearchCenterRa = NextDouble(argv, ref i); break;
                case "--search-center-dec":            a.SearchCenterDec = NextDouble(argv, ref i); break;

                case "--search-radius":                a.SearchRadiusDeg = NextDouble(argv, ref i); break;
                case "--grid-steps":                   a.GridSteps = NextInt(argv, ref i); break;
                case "--early-exit-match-count":       a.EarlyExitMatchCount = NextInt(argv, ref i); break;
                case "--max-parallelism":              a.MaxParallelism = NextInt(argv, ref i); break;

                default:
                    if (argv[i].StartsWith('-'))
                        throw new ArgumentException($"unknown option '{argv[i]}'");
                    if (a.FitsPath is null)
                        a.FitsPath = argv[i];     // bare positional = fits path
                    break;
            }
        }
        return a;
    }

    private static string NextStr(string[] argv, ref int i)
    {
        if (i + 1 >= argv.Length) throw new ArgumentException($"{argv[i]} requires a value");
        return argv[++i];
    }

    private static double NextDouble(string[] argv, ref int i)
    {
        string s = NextStr(argv, ref i);
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            throw new ArgumentException($"{argv[i - 1]} expects a number (got '{s}')");
        return v;
    }

    private static int NextInt(string[] argv, ref int i)
    {
        string s = NextStr(argv, ref i);
        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
            throw new ArgumentException($"{argv[i - 1]} expects an integer (got '{s}')");
        return v;
    }

    public static string HelpText() => string.Join(Environment.NewLine, new[]
    {
        "BifrostCli — plate-solve a FITS image and emit a JSON result.",
        "",
        "Usage:",
        "  BifrostCli.exe [options] -f <fits>",
        "",
        "Input:",
        "  -f, --fits <path>             FITS image to solve (required)",
        "      --hdu <n>                 HDU index (default 0 = primary)",
        "",
        "Catalog:",
        "  -c, --cache <path>            Gaia cache folder (overrides library default)",
        "      --online-fallback         Fall back to ESA Gaia TAP if cache is missing",
        "",
        "Solver:",
        "  -m, --mode <grid|solve>       Solve strategy (default: grid)",
        "      --asterism <quad|triangle>",
        "      --threshold-sigma <σ>",
        "      --detection-limit <n>     Top-N detected stars",
        "      --gaia-limit <n>          Top-N catalog stars after sparsify",
        "      --sparsify-radius <deg>",
        "      --fov-multiplier <x>",
        "      --tolerance <px>          Cross-match tolerance (pixels)",
        "      --quads-tolerance <ε>     Asterism hash tolerance",
        "      --min-match <0..1>        Early-exit fraction inside find_transform",
        "      --search-center-ra <deg>  Override RA hint (degrees)",
        "      --search-center-dec <deg> Override Dec hint (degrees)",
        "",
        "Grid solve only:",
        "      --search-radius <deg>     Half-side of the grid search square",
        "      --grid-steps <n>          0 = auto-size",
        "      --early-exit-match-count <n>",
        "      --max-parallelism <n>     0 = use ProcessorCount",
        "",
        "Output:",
        "  -o, --output <path>           Write JSON to file (default: stdout)",
        "      --compact                 Single-line JSON (default: pretty-printed)",
        "  -h, --help                    Show this help",
        "",
        "Exit codes:  0 success · 1 no solution · 2 not enough stars",
        "             16 bad image · 32 no Gaia cache · 64 bad args",
    });
}
