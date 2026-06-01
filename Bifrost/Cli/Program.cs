using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using BifrostCli;

const int ExitOk             = 0;
const int ExitNoSolution     = 1;
const int ExitNotEnoughStars = 2;
const int ExitBadImage       = 16;
const int ExitNoGaia         = 32;
const int ExitBadArgs        = 64;

return Run(args);

static int Run(string[] argv)
{
    Args opts;
    try { opts = Args.Parse(argv); }
    catch (ArgumentException ex)
    {
        Console.Error.WriteLine($"BifrostCli: {ex.Message}");
        Console.Error.WriteLine("Run with --help for usage.");
        return ExitBadArgs;
    }

    if (opts.ShowHelp)
    {
        Console.WriteLine(Args.HelpText());
        return ExitOk;
    }

    if (string.IsNullOrEmpty(opts.FitsPath))
    {
        Console.Error.WriteLine("BifrostCli: -f <fits> is required. Run with --help for usage.");
        return ExitBadArgs;
    }
    if (!File.Exists(opts.FitsPath))
    {
        Console.Error.WriteLine($"BifrostCli: input file not found: {opts.FitsPath}");
        return ExitBadImage;
    }

    var result = new CliResult
    {
        InputPath  = opts.FitsPath,
        Mode       = opts.SolveMode.ToLowerInvariant(),
        StartedUtc = DateTime.UtcNow,
    };
    var swTotal = Stopwatch.StartNew();
    int exit = ExitOk;

    try
    {
        exit = SolveAndCollect(opts, result);
    }
    catch (Exception ex)
    {
        result.Success = false;
        result.Error   = $"{ex.GetType().Name}: {ex.Message}";
        exit = ExitNoSolution;
    }

    swTotal.Stop();
    result.TotalElapsedMs = swTotal.ElapsedMilliseconds;

    EmitJson(result, opts);
    return exit;
}

static int SolveAndCollect(Args opts, CliResult result)
{
    using var b = new Bifrost.Bifrost();
    if (!string.IsNullOrEmpty(opts.CachePath))
        b.gaia_local_path = opts.CachePath;
    b.UseOnlineGaiaFallback = opts.UseOnlineFallback;

    var sw = Stopwatch.StartNew();
    try
    {
        b.LoadFits(opts.FitsPath!, opts.HduIndex ?? 0);
    }
    catch (Exception ex)
    {
        result.Error = $"FITS read failed: {ex.Message}";
        return ExitBadImage;
    }
    sw.Stop();
    result.Timings.LoadMs = sw.ElapsedMilliseconds;

    result.Image = new ImageInfo
    {
        Width            = b.Width,
        Height           = b.Height,
        HeaderRaDeg      = b.Ra,
        HeaderDecDeg     = b.Dec,
        FocalLengthMm    = b.FocalLengthMm,
        PixelSizeMicrons = b.PixelSizeMicrons,
        PixelScaleArcsec = b.PixelScaleArcsec,
        FieldOfViewDeg   = b.FieldOfViewDeg,
    };

    // -- Detection --
    sw.Restart();
    var stars = opts.ThresholdSigma.HasValue
        ? b.DetectStars(opts.ThresholdSigma.Value)
        : b.DetectStars();
    sw.Stop();
    result.Timings.DetectMs = sw.ElapsedMilliseconds;

    int detectionLimit = opts.DetectionLimit ?? 20;
    int gaiaLimit      = opts.GaiaLimit      ?? 30;

    result.Detection = new DetectionInfo
    {
        Count     = stars.Length,
        Brightest = stars.Length > 0
            ? new StarInfo { X = stars[0].X, Y = stars[0].Y, Flux = stars[0].Flux }
            : null,
    };
    if (stars.Length < 4)
    {
        result.Error = $"Not enough stars detected ({stars.Length}).";
        return ExitNotEnoughStars;
    }

    // -- Gaia query + sparsify (for diagnostic reporting only; the
    //    solver internally does its own query). --
    double fovMult = opts.FovMultiplier ?? 1.2;
    sw.Restart();
    Bifrost.GaiaStar[] gaia;
    try
    {
        gaia = b.QueryGaiaForLoadedImage(fovMult);
    }
    catch (FileNotFoundException ex)
    {
        result.Error = $"Gaia cache not found: {ex.Message}";
        return ExitNoGaia;
    }
    sw.Stop();
    result.Timings.GaiaQueryMs = sw.ElapsedMilliseconds;

    sw.Restart();
    double sparsifyRadius = opts.SparsifyRadiusDeg ?? 0.01;
    var sparse = Bifrost.Bifrost.Sparsify(gaia, sparsifyRadius);
    sw.Stop();
    result.Timings.SparsifyMs = sw.ElapsedMilliseconds;

    result.Gaia = new GaiaInfo
    {
        QueriedCount    = gaia.Length,
        SparsifiedCount = sparse.Length,
        UsedCount       = Math.Min(gaiaLimit, sparse.Length),
        CenterRaDeg     = opts.SearchCenterRa ?? b.Ra,
        CenterDecDeg    = opts.SearchCenterDec ?? b.Dec,
        RadiusDeg       = fovMult * b.FieldOfViewDeg / 2.0,
        Source          = (b.UseOnlineGaiaFallback ? "local-or-online" : "local"),
    };

    // -- Solve --
    Bifrost.Bifrost.Asterism asterism = ParseAsterism(opts.Asterism);

    sw.Restart();
    Bifrost.Bifrost.SolveResult? solved;
    Bifrost.Bifrost.GridSolveResult? grid = null;
    string mode = opts.SolveMode.ToLowerInvariant();
    try
    {
        if (mode == "solve" || mode == "direct")
        {
            solved = b.Solve(
                detectionLimit:    detectionLimit,
                gaiaLimit:         gaiaLimit,
                sparsifyRadiusDeg: sparsifyRadius,
                fovMultiplier:     fovMult,
                tolerance:         opts.Tolerance      ?? 10.0,
                quadsTolerance:    opts.QuadsTolerance ?? 0.1,
                asterism:          asterism,
                minMatch:          opts.MinMatch       ?? 0.8,
                searchCenterRa:    opts.SearchCenterRa,
                searchCenterDec:   opts.SearchCenterDec);
        }
        else
        {
            grid = b.SolveGrid(
                searchRadiusDeg:       opts.SearchRadiusDeg     ?? 2.0,
                gridSteps:             opts.GridSteps           ?? 0,
                centerRaHint:          opts.SearchCenterRa,
                centerDecHint:         opts.SearchCenterDec,
                detectionLimit:        detectionLimit,
                gaiaLimit:             gaiaLimit,
                sparsifyRadiusDeg:     sparsifyRadius,
                fovMultiplier:         opts.FovMultiplier ?? 1.5,
                tolerance:             opts.Tolerance      ?? 10.0,
                quadsTolerance:        opts.QuadsTolerance ?? 0.1,
                asterism:              asterism,
                minMatch:              opts.MinMatch       ?? 0.8,
                earlyExitMatchCount:   opts.EarlyExitMatchCount ?? 12,
                maxParallelism:        opts.MaxParallelism      ?? 0);
            solved = grid?.Result;
        }
    }
    catch (FileNotFoundException ex)
    {
        result.Error = $"Gaia cache not found: {ex.Message}";
        return ExitNoGaia;
    }
    sw.Stop();
    result.Timings.SolveMs = sw.ElapsedMilliseconds;

    if (solved is null)
    {
        result.Success = false;
        result.Error   = "No solution.";
        return ExitNoSolution;
    }

    var w = solved.Wcs;
    var (centerRa, centerDec) = w.PixelToWorld(b.Width / 2.0, b.Height / 2.0);

    result.Solve = new SolveInfo
    {
        Success        = true,
        InitialMatches = solved.InitialMatches,
        FinalMatches   = solved.FinalMatches,
        Wcs = new WcsInfo
        {
            Crval1 = w.Crval1, Crval2 = w.Crval2,
            Crpix1 = w.Crpix1, Crpix2 = w.Crpix2,
            Cd1_1 = w.Cd1_1, Cd1_2 = w.Cd1_2,
            Cd2_1 = w.Cd2_1, Cd2_2 = w.Cd2_2,
            PixelScaleArcsec = w.PixelScaleArcsec,
            Ctype1 = w.Ctype1, Ctype2 = w.Ctype2, Radesys = w.Radesys,
            ImageCenter = new SkyAt
            {
                X = b.Width / 2.0, Y = b.Height / 2.0,
                RaDeg = centerRa, DecDeg = centerDec,
            },
        },
        Grid = grid is null ? null : new GridInfo
        {
            CenterRaDeg  = grid.CenterRa,
            CenterDecDeg = grid.CenterDec,
            CellsTried   = grid.CellsTried,
            CellsTotal   = grid.CellsTotal,
        },
    };

    result.Success = true;
    return ExitOk;
}

static Bifrost.Bifrost.Asterism ParseAsterism(string? s)
    => (s?.ToLowerInvariant()) switch
    {
        "quad"     or "4" => Bifrost.Bifrost.Asterism.Quad,
        "triangle" or "3" => Bifrost.Bifrost.Asterism.Triangle,
        null              => Bifrost.Bifrost.Asterism.Triangle,    // matches SolveGrid default
        _                 => throw new ArgumentException($"--asterism must be 'quad' or 'triangle' (got '{s}')"),
    };

static void EmitJson(CliResult result, Args opts)
{
    var options = new JsonSerializerOptions
    {
        WriteIndented = opts.Pretty,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    string json = JsonSerializer.Serialize(result, options);

    if (string.IsNullOrEmpty(opts.OutputPath))
        Console.WriteLine(json);
    else
        File.WriteAllText(opts.OutputPath, json);
}
