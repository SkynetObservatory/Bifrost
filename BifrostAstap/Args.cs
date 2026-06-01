using System.Globalization;

namespace BifrostAstap;

internal sealed class Args
{
    public string? InputPath        { get; set; }
    public string? OutputBase       { get; set; }
    public double? FovDeg           { get; set; }   // -fov, currently informational only
    public double? CenterRaDeg      { get; set; }   // converted from -ra hours
    public double? CenterDecDeg     { get; set; }   // converted from -spd degrees
    public double? SearchRadiusDeg  { get; set; }
    public bool    UpdateInPlace    { get; set; }   // -update

    public static Args Parse(string[] argv)
    {
        var a = new Args();
        for (int i = 0; i < argv.Length; i++)
        {
            switch (argv[i].ToLowerInvariant())
            {
                case "-f":      a.InputPath       = NextStr(argv, ref i, "-f"); break;
                case "-o":      a.OutputBase      = NextStr(argv, ref i, "-o"); break;
                case "-fov":    a.FovDeg          = NextDouble(argv, ref i, "-fov"); break;
                case "-ra":     a.CenterRaDeg     = NextDouble(argv, ref i, "-ra") * 15.0; break;
                case "-spd":    a.CenterDecDeg    = NextDouble(argv, ref i, "-spd") - 90.0; break;
                case "-r":      a.SearchRadiusDeg = NextDouble(argv, ref i, "-r"); break;
                case "-update": a.UpdateInPlace   = true; break;

                // Accept-and-ignore: spec-defined flags that don't affect a
                // Bifrost-backed solve.
                case "-wcs":
                case "-log":
                    break;
                case "-d":
                case "-d ":
                    NextStr(argv, ref i, argv[i]);
                    break;

                default:
                    // Unknown switch: swallow the next token too if it looks
                    // like a value, so we stay aligned.
                    if (argv[i].StartsWith('-') && i + 1 < argv.Length && !argv[i + 1].StartsWith('-'))
                        i++;
                    break;
            }
        }
        return a;
    }

    private static string NextStr(string[] argv, ref int i, string flag)
    {
        if (i + 1 >= argv.Length)
            throw new ArgumentException($"{flag} requires a value");
        return argv[++i];
    }

    private static double NextDouble(string[] argv, ref int i, string flag)
    {
        string s = NextStr(argv, ref i, flag);
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            throw new ArgumentException($"{flag} requires a numeric value (got '{s}')");
        return v;
    }
}

/// <summary>Exit codes mapped to the convention documented for ASTAP.</summary>
internal enum ExitCode
{
    Success                  = 0,
    NoSolution               = 1,
    NotEnoughStars           = 2,
    ErrorReadingImage        = 16,
    NoStarDatabase           = 32,
    ErrorReadingStarDatabase = 33,
    ErrorUpdatingInputFile   = 34,
}
