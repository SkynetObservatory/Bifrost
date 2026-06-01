using System.Diagnostics;
using BifrostAstap;

// Wrap so any unexpected exception still produces a sensible exit code.
try
{
    return Run(args);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"BifrostAstap: unexpected error: {ex.Message}");
    return (int)ExitCode.NoSolution;
}

static int Run(string[] argv)
{
    Args opts;
    try { opts = Args.Parse(argv); }
    catch (ArgumentException ex)
    {
        Console.Error.WriteLine($"BifrostAstap: {ex.Message}");
        return (int)ExitCode.NoSolution;
    }

    if (string.IsNullOrEmpty(opts.InputPath))
    {
        Console.Error.WriteLine("BifrostAstap: -f <fits-path> is required.");
        return (int)ExitCode.ErrorReadingImage;
    }

    if (!File.Exists(opts.InputPath))
    {
        Console.Error.WriteLine($"BifrostAstap: input file not found: {opts.InputPath}");
        return (int)ExitCode.ErrorReadingImage;
    }

    string outputBase = opts.OutputBase ?? Path.Combine(
        Path.GetDirectoryName(opts.InputPath) ?? ".",
        Path.GetFileNameWithoutExtension(opts.InputPath));

    var config = Config.LoadFromExeFolder();

    using var b = new Bifrost.Bifrost();
    string? gaiaCachePath = config.ResolveGaiaCachePath();
    if (gaiaCachePath is not null) b.gaia_local_path = gaiaCachePath;

    try
    {
        b.LoadFits(opts.InputPath);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"BifrostAstap: cannot read FITS image: {ex.Message}");
        return (int)ExitCode.ErrorReadingImage;
    }

    // Star detection gate. Bifrost.Solve also enforces this internally,
    // but checking here gives us a clean "not enough stars" exit code.
    int detectedCount = b.DetectStars().Length;
    if (detectedCount < 4)
    {
        Console.Error.WriteLine($"BifrostAstap: not enough stars ({detectedCount}).");
        return (int)ExitCode.NotEnoughStars;
    }

    var sw = Stopwatch.StartNew();
    Bifrost.Bifrost.SolveResult? solved;
    try
    {
        if (config.UseGridSolve)
        {
            var grid = b.SolveGrid(
                searchRadiusDeg: opts.SearchRadiusDeg ?? 2.0,
                centerRaHint:    opts.CenterRaDeg,
                centerDecHint:   opts.CenterDecDeg);
            solved = grid?.Result;
        }
        else
        {
            solved = b.Solve(
                searchCenterRa:  opts.CenterRaDeg,
                searchCenterDec: opts.CenterDecDeg);
        }
    }
    catch (FileNotFoundException)
    {
        Console.Error.WriteLine("BifrostAstap: Gaia star database not found.");
        return (int)ExitCode.NoStarDatabase;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"BifrostAstap: solver error: {ex.Message}");
        return (int)ExitCode.NoSolution;
    }
    sw.Stop();

    if (solved is null)
    {
        Console.Error.WriteLine("BifrostAstap: no solution found.");
        return (int)ExitCode.NoSolution;
    }

    var astapWcs = WcsConversion.Reanchor(solved.Wcs, b.Width, b.Height);
    string commandLine = BuildCmdLine(argv);

    try
    {
        IniWriter.Write($"{outputBase}.ini", astapWcs, b.Width, b.Height, commandLine);
        WcsWriter.WriteSidecar($"{outputBase}.wcs", opts.InputPath!,
                               astapWcs, b.Width, b.Height,
                               commandLine, sw.ElapsedMilliseconds);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"BifrostAstap: failed to write output: {ex.Message}");
        return (int)ExitCode.NoSolution;
    }

    if (opts.UpdateInPlace)
    {
        try
        {
            WcsWriter.UpdateInPlace(opts.InputPath!, astapWcs,
                                    commandLine, sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"BifrostAstap: failed to update input file: {ex.Message}");
            return (int)ExitCode.ErrorUpdatingInputFile;
        }
    }

    Console.WriteLine($"Solved in {sw.ElapsedMilliseconds / 1000.0:F1} sec. " +
                      $"Matched {solved.FinalMatches} stars " +
                      $"({(config.UseGridSolve ? "grid" : "direct")}).");
    return (int)ExitCode.Success;
}

// Build the CMDLINE string ASTAP-style: the launcher .exe path
// (quoted if it contains spaces) followed by the original argv tokens
// (each quoted if it contains spaces). Process.MainModule.FileName
// gives us the real .exe, not the .NET runtime's view of the .dll.
static string BuildCmdLine(string[] argv)
{
    string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName
                 ?? "BifrostAstap.exe";
    var sb = new System.Text.StringBuilder();
    sb.Append(Quote(exe));
    foreach (var a in argv)
    {
        sb.Append(' ');
        sb.Append(Quote(a));
    }
    return sb.ToString();
}

static string Quote(string s) => s.Contains(' ') ? $"\"{s}\"" : s;
