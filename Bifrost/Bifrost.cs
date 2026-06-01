using Bifrost.Detection;
using Bifrost.Fits;
using Bifrost.Gaia;
using Bifrost.Matching;
using Bifrost.Solving;

namespace Bifrost;

/// <summary>
/// Astrometric plate-solving library. Loads a FITS image, detects stars,
/// queries a Gaia reference catalog, and fits a World Coordinate System.
/// </summary>
public class Bifrost : IDisposable
{
    private FitsHeader?  _header;
    private double[,]?   _data;
    private string?      _sourcePath;
    private GaiaCatalog? _gaiaCatalog;
    private string?      _gaiaCachePath;

    // -----------------------------------------------------------------
    // FITS loading
    // -----------------------------------------------------------------

    /// <summary>Load the primary HDU of a FITS file.</summary>
    public void LoadFits(string path) => LoadFits(path, hduIndex: 0);

    /// <summary>Load image data and header from a specific HDU index.</summary>
    public void LoadFits(string path, int hduIndex)
    {
        var (header, data) = FitsReader.Read(path, hduIndex);
        _header     = header;
        _data       = data;
        _sourcePath = path;
    }

    public bool HasData => _data is not null;
    public string? SourcePath => _sourcePath;

    public FitsHeader Header => _header ?? throw NotLoaded();

    /// <summary>2D pixel data, indexed as <c>Data[y, x]</c>.</summary>
    public double[,] Data => _data ?? throw NotLoaded();

    public int Width  => Header.GetInt("NAXIS1");
    public int Height => Header.GetInt("NAXIS2");

    // -----------------------------------------------------------------
    // Pointing / scale convenience properties
    // -----------------------------------------------------------------

    /// <summary>Center RA in degrees from RA / OBJCTRA / CRVAL1 / RA_OBJ. NaN if absent.</summary>
    public double Ra => GetFirstDouble(_RaKeys);

    /// <summary>Center Dec in degrees from DEC / OBJCTDEC / CRVAL2 / DEC_OBJ. NaN if absent.</summary>
    public double Dec => GetFirstDouble(_DecKeys);

    /// <summary>Focal length in mm (FOCALLEN), or null.</summary>
    public double? FocalLengthMm
        => Header.TryGetDouble("FOCALLEN", out var v) ? v : null;

    /// <summary>Pixel pitch in microns (XPIXSZ), or null.</summary>
    public double? PixelSizeMicrons
        => Header.TryGetDouble("XPIXSZ", out var v) ? v : null;

    /// <summary>
    /// Pixel scale in arcsec/pixel. Tries (in order):
    /// PIXSCALE / PIXSCAL1 / SECPIX / SECPIX1 → CDELT1 → CD matrix →
    /// FOCALLEN + XPIXSZ. NaN if none are present.
    /// </summary>
    public double PixelScaleArcsec => ComputePixelScale();

    /// <summary>Field of view in degrees along the longest image axis.</summary>
    public double FieldOfViewDeg
    {
        get
        {
            double scale = PixelScaleArcsec;
            if (double.IsNaN(scale)) return double.NaN;
            return Math.Max(Width, Height) * scale / 3600.0;
        }
    }

    // -----------------------------------------------------------------
    // Star detection
    // -----------------------------------------------------------------

    /// <summary>
    /// Detect stars in the loaded image using a sigma-clipped threshold
    /// (<c>thresholdSigma × std + median</c>) followed by 8-connected
    /// component labelling. Returns flux-weighted centroids ordered by
    /// descending flux.
    /// </summary>
    public Star[] DetectStars(double thresholdSigma = 2.0)
        => StarDetector.FindPeaks(Data, thresholdSigma);

    // -----------------------------------------------------------------
    // Gaia catalog access
    // -----------------------------------------------------------------

    /// <summary>
    /// Folder containing the HEALPix-indexed Gaia cache files
    /// (<c>gaia_dr3_g15.bif</c>, <c>healpix_index.bif</c>).
    /// Defaults to a <c>_gaiaCache</c> subdirectory of the folder
    /// containing <c>Bifrost.dll</c>.
    /// </summary>
    public string gaia_local_path
    {
        get => _gaiaCachePath ?? DefaultGaiaLocalPath();
        set
        {
            if (_gaiaCachePath == value) return;
            _gaiaCatalog?.Dispose();
            _gaiaCatalog = null;
            _gaiaCachePath = value;
        }
    }

    /// <summary>
    /// If true, <see cref="QueryGaia"/> falls back to the ESA Gaia TAP
    /// service when the local cache files cannot be found. Requires an
    /// internet connection.
    /// </summary>
    public bool UseOnlineGaiaFallback { get; set; } = false;

    /// <summary>
    /// Cone-search the local Gaia cache for the brightest sources within
    /// <paramref name="fovDeg"/> / 2 of the given center. Results are
    /// ordered ascending by G magnitude.
    /// </summary>
    public GaiaStar[] QueryGaia(double centerRaDeg, double centerDecDeg,
                                double fovDeg, int limit = 10000)
    {
        double radiusDeg = fovDeg / 2.0;
        try
        {
            EnsureGaiaCatalog();
            return _gaiaCatalog!.Query(centerRaDeg, centerDecDeg, radiusDeg, limit);
        }
        catch (FileNotFoundException) when (UseOnlineGaiaFallback)
        {
            return GaiaOnline.Query(centerRaDeg, centerDecDeg, radiusDeg, limit);
        }
    }

    /// <summary>
    /// Always-online Gaia query against the ESA TAP service. Ignores
    /// the local cache and <see cref="UseOnlineGaiaFallback"/>.
    /// </summary>
    public static GaiaStar[] QueryGaiaOnline(
        double centerRaDeg, double centerDecDeg, double fovDeg, int limit = 10000)
        => GaiaOnline.Query(centerRaDeg, centerDecDeg, fovDeg / 2.0, limit);

    /// <summary>
    /// Query Gaia around the loaded image's header pointing, scaled by
    /// <paramref name="fovMultiplier"/>. Requires <see cref="LoadFits(string)"/>
    /// to have been called first.
    /// </summary>
    public GaiaStar[] QueryGaiaForLoadedImage(double fovMultiplier = 1.2,
                                              int limit = 10000)
        => QueryGaia(Ra, Dec, fovMultiplier * FieldOfViewDeg, limit);

    /// <summary>
    /// Greedy 2D thinning. Keeps the first point in order and drops any
    /// subsequent point whose Euclidean (RA, Dec) distance to a kept
    /// point is below <paramref name="radiusDeg"/>.
    /// </summary>
    public static GaiaStar[] Sparsify(GaiaStar[] stars, double radiusDeg)
        => global::Bifrost.Geometry.Sparsify.Apply(stars, radiusDeg);

    // -----------------------------------------------------------------
    // Asterism matching
    // -----------------------------------------------------------------

    /// <summary>Affine fit result plus per-call diagnostics.</summary>
    public sealed record TransformResult(
        double[,] Matrix,
        int BestMatchCount,
        int HashPairsConsidered,
        int CandidatesEvaluated);

    /// <summary>
    /// Asterism family. <c>Quad</c> hashes are 4-D and more discriminating
    /// at the cost of more candidates. <c>Triangle</c> hashes are 2-D
    /// (the two smallest interior angles) and substantially faster.
    /// </summary>
    public enum Asterism { Triangle = 3, Quad = 4 }

    /// <summary>
    /// Affine match: returns the 3×3 matrix that maps
    /// <paramref name="catalogPoints"/> onto <paramref name="pixelPoints"/>,
    /// found by matching asterism hashes between the two sets.
    /// </summary>
    public TransformResult? FindTransform(
        (double X, double Y)[] catalogPoints,
        (double X, double Y)[] pixelPoints,
        Asterism asterism = Asterism.Quad,
        double quadsTolerance = 0.02,
        double tolerance = 12.0,
        double minMatch = 0.7)
    {
        var r = Matcher.FindTransform(
            catalogPoints, pixelPoints,
            (Matcher.AsterismKind)asterism,
            quadsTolerance, tolerance, minMatch);
        return r == null
            ? null
            : new TransformResult(r.Transform, r.BestMatchCount, r.HashPairsConsidered, r.CandidatesEvaluated);
    }

    /// <summary>
    /// For each point in <paramref name="coords1"/>, return the index of
    /// the closest point in <paramref name="coords2"/> when that distance
    /// is below <paramref name="tolerance"/>.
    /// </summary>
    public static (int I, int J)[] CrossMatch(
        (double X, double Y)[] coords1, (double X, double Y)[] coords2,
        double tolerance = 10.0)
        => Matcher.CrossMatch(coords1, coords2, tolerance);

    // -----------------------------------------------------------------
    // WCS solve
    // -----------------------------------------------------------------

    /// <summary>Full WCS result plus initial / final cross-match counts.</summary>
    public sealed record SolveResult(Wcs Wcs, int InitialMatches, int FinalMatches);

    /// <summary>
    /// Given matched pixel coords and Gaia (ra, dec), runs the asterism
    /// match → iterative refit → tangent-plane WCS fit. Returns null if
    /// no transform produces enough cross-matches.
    /// </summary>
    public SolveResult? ComputeWcs(
        (double X, double Y)[] pixelCoords,
        (double Ra, double Dec)[] radecs,
        double tolerance = 5.0,
        double quadsTolerance = 0.1,
        Asterism asterism = Asterism.Quad,
        double minMatch = 0.8)
    {
        var r = PlateSolver.ComputeWcs(
            pixelCoords, radecs, tolerance, quadsTolerance,
            (Matcher.AsterismKind)asterism, minMatch);
        return r == null ? null : new SolveResult(r.Wcs, r.InitialMatches, r.FinalMatches);
    }

    /// <summary>
    /// End-to-end plate solve on the loaded FITS image: detect the
    /// brightest stars, query Gaia at the header pointing (or the
    /// override), sparsify, then fit a WCS.
    /// </summary>
    public SolveResult? Solve(
        int detectionLimit = 20,
        int gaiaLimit = 30,
        double sparsifyRadiusDeg = 0.01,
        double fovMultiplier = 1.2,
        double tolerance = 10.0,
        double quadsTolerance = 0.1,
        Asterism asterism = Asterism.Quad,
        double minMatch = 0.8,
        double? searchCenterRa = null,
        double? searchCenterDec = null)
    {
        if (!HasData)
            throw new InvalidOperationException("Load a FITS image first.");

        var detected = DetectStars();
        var pixelCoords = detected.Take(detectionLimit)
                                  .Select(s => (s.X, s.Y))
                                  .ToArray();

        return SolveAtCenter(
            pixelCoords,
            searchCenterRa  ?? Ra,
            searchCenterDec ?? Dec,
            fovMultiplier   * FieldOfViewDeg / 2.0,
            gaiaLimit, sparsifyRadiusDeg,
            tolerance, quadsTolerance, asterism, minMatch);
    }

    /// <summary>Grid-search result plus per-call diagnostics.</summary>
    public sealed record GridSolveResult(
        SolveResult Result,
        double CenterRa,
        double CenterDec,
        int CellsTried,
        int CellsTotal);

    /// <summary>
    /// Robust plate solve that tolerates an unreliable header pointing.
    /// Walks a square grid of candidate sky centers around the hint and
    /// runs the normal pipeline at each cell. Cells are visited in
    /// increasing distance from the hint; the loop early-exits as soon
    /// as one cell yields <paramref name="earlyExitMatchCount"/> matches.
    /// </summary>
    public GridSolveResult? SolveGrid(
        double searchRadiusDeg = 2.0,
        int gridSteps = 0,
        double? centerRaHint = null,
        double? centerDecHint = null,
        int detectionLimit = 20,
        int gaiaLimit = 30,
        double sparsifyRadiusDeg = 0.01,
        double fovMultiplier = 1.5,
        double tolerance = 10.0,
        double quadsTolerance = 0.1,
        Asterism asterism = Asterism.Triangle,
        double minMatch = 0.8,
        int earlyExitMatchCount = 12,
        int maxParallelism = 0,
        IProgress<(int Tried, int Total, int BestMatches)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!HasData)
            throw new InvalidOperationException("Load a FITS image first.");

        double cellRadius = fovMultiplier * FieldOfViewDeg / 2.0;

        // Auto-size the grid so cells diagonally cover the search square
        // (step ≤ cellRadius·√2). Clamped to [3, 21] (≤ 441 cells).
        if (gridSteps <= 0)
        {
            double maxStep = cellRadius * Math.Sqrt(2);
            gridSteps = (int)Math.Ceiling(2.0 * searchRadiusDeg / maxStep) + 1;
            gridSteps = Math.Clamp(gridSteps, 3, 21);
        }

        // Detect once — dominant cost on large images.
        var detected = DetectStars();
        var pixelCoords = detected.Take(detectionLimit)
                                  .Select(s => (s.X, s.Y))
                                  .ToArray();

        // Pixel asterism hashes don't change between cells — compute once.
        var pixelAsterismCache = Matcher.ComputeAsterismCache(
            pixelCoords, (Matcher.AsterismKind)asterism);

        double ra0  = centerRaHint  ?? Ra;
        double dec0 = centerDecHint ?? Dec;
        double cosDec = Math.Cos(dec0 * Math.PI / 180.0);
        if (cosDec < 0.01) cosDec = 0.01;

        // Lay out candidate centers and sort by distance from the hint.
        double step = (gridSteps > 1) ? (2.0 * searchRadiusDeg) / (gridSteps - 1) : 0;
        int half = (gridSteps - 1) / 2;
        var cells = new List<(double Ra, double Dec, double Dist2)>(gridSteps * gridSteps);
        for (int i = -half; i <= gridSteps - 1 - half; i++)
        {
            for (int j = -half; j <= gridSteps - 1 - half; j++)
            {
                double dRa  = i * step / cosDec;
                double dDec = j * step;
                double ra  = ra0  + dRa;
                double dec = dec0 + dDec;
                double dist2 = dRa * dRa * cosDec * cosDec + dDec * dDec;
                cells.Add((ra, dec, dist2));
            }
        }
        cells.Sort((a, b) => a.Dist2.CompareTo(b.Dist2));

        // Parallel cell evaluation. Best result + tried counter share a lock.
        int parallelism = maxParallelism > 0 ? maxParallelism : Environment.ProcessorCount;

        var bestLock = new object();
        SolveResult? best = null;
        (double Ra, double Dec) bestCenter = (ra0, dec0);
        int tried = 0;
        bool stopAccepting = false;

        try
        {
            Parallel.ForEach(
                cells,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = parallelism,
                    CancellationToken = cancellationToken,
                },
                (c, state) =>
                {
                    if (stopAccepting) { state.Break(); return; }
                    cancellationToken.ThrowIfCancellationRequested();

                    SolveResult? attempt = null;
                    try
                    {
                        attempt = SolveAtCenter(
                            pixelCoords, c.Ra, c.Dec, cellRadius,
                            gaiaLimit, sparsifyRadiusDeg,
                            tolerance, quadsTolerance, asterism, minMatch,
                            cachedPixelAsterisms: pixelAsterismCache);
                    }
                    catch (FileNotFoundException) { throw; }
                    catch (OperationCanceledException) { throw; }
                    catch { /* per-cell failures are tolerated */ }

                    int currentTried;
                    int bestMatches;
                    bool isNewBest = false;

                    lock (bestLock)
                    {
                        currentTried = ++tried;
                        if (attempt != null &&
                            (best == null || attempt.FinalMatches > best.FinalMatches))
                        {
                            best = attempt;
                            bestCenter = (c.Ra, c.Dec);
                            isNewBest = true;
                            if (attempt.FinalMatches >= earlyExitMatchCount)
                            {
                                stopAccepting = true;
                                state.Break();
                            }
                        }
                        bestMatches = best?.FinalMatches ?? 0;
                    }

                    if (isNewBest || currentTried % 10 == 0)
                        progress?.Report((currentTried, cells.Count, bestMatches));
                });
        }
        catch (AggregateException ae)
            when (ae.InnerException is OperationCanceledException oce)
        {
            throw oce;
        }

        return best is null
            ? null
            : new GridSolveResult(best, bestCenter.Ra, bestCenter.Dec, tried, cells.Count);
    }

    // Calls PlateSolver directly so the cached pixel asterisms can be
    // forwarded — the public ComputeWcs wrapper deliberately doesn't
    // expose that parameter.
    private SolveResult? SolveAtCenter(
        (double X, double Y)[] pixelCoords,
        double centerRaDeg,
        double centerDecDeg,
        double radiusDeg,
        int gaiaLimit,
        double sparsifyRadiusDeg,
        double tolerance,
        double quadsTolerance,
        Asterism asterism,
        double minMatch,
        Matcher.AsterismCache? cachedPixelAsterisms = null)
    {
        var gaia = QueryGaia(centerRaDeg, centerDecDeg, radiusDeg * 2.0);
        var sparseGaia = Sparsify(gaia, sparsifyRadiusDeg);
        var radecs = sparseGaia.Take(gaiaLimit)
                               .Select(g => (g.Ra, g.Dec))
                               .ToArray();
        if (radecs.Length < 4) return null;

        var r = PlateSolver.ComputeWcs(
            pixelCoords, radecs,
            tolerance, quadsTolerance,
            (Matcher.AsterismKind)asterism, minMatch,
            cachedPixelAsterisms: cachedPixelAsterisms);
        return r == null
            ? null
            : new SolveResult(r.Wcs, r.InitialMatches, r.FinalMatches);
    }

    private void EnsureGaiaCatalog()
        => _gaiaCatalog ??= new GaiaCatalog(gaia_local_path);

    // Default cache folder = "_gaiaCache" next to Bifrost.dll. Falls back
    // to AppContext.BaseDirectory if Assembly.Location is unavailable
    // (e.g. single-file publish).
    private static string DefaultGaiaLocalPath()
    {
        string? asmDir = null;
        try
        {
            string loc = typeof(Bifrost).Assembly.Location;
            if (!string.IsNullOrEmpty(loc))
                asmDir = Path.GetDirectoryName(loc);
        }
        catch { /* ignored */ }
        asmDir ??= AppContext.BaseDirectory;
        return Path.Combine(asmDir, "_gaiaCache");
    }

    public void Dispose()
    {
        _gaiaCatalog?.Dispose();
        _gaiaCatalog = null;
        GC.SuppressFinalize(this);
    }

    // -----------------------------------------------------------------
    // Header resolution helpers
    // -----------------------------------------------------------------

    private static readonly string[] _RaKeys        = { "RA",  "OBJCTRA",  "CRVAL1", "RA_OBJ"  };
    private static readonly string[] _DecKeys       = { "DEC", "OBJCTDEC", "CRVAL2", "DEC_OBJ" };
    private static readonly string[] _PixscaleKeys  = { "PIXSCALE", "PIXSCAL1", "SECPIX", "SECPIX1" };

    private double GetFirstDouble(string[] keys)
    {
        foreach (var k in keys)
            if (Header.TryGetDouble(k, out var v))
                return v;
        return double.NaN;
    }

    private double ComputePixelScale()
    {
        foreach (var k in _PixscaleKeys)
            if (Header.TryGetDouble(k, out var v))
                return v;

        if (Header.TryGetDouble("CDELT1", out var cdelt1))
            return Math.Abs(cdelt1) * 3600.0;

        if (Header.TryGetDouble("CD1_1", out var cd11))
        {
            double cd12 = Header.TryGetDouble("CD1_2", out var c12) ? c12 : 0.0;
            return Math.Sqrt(cd11 * cd11 + cd12 * cd12) * 3600.0;
        }

        if (Header.TryGetDouble("FOCALLEN", out var fl) && fl > 0 &&
            Header.TryGetDouble("XPIXSZ",   out var px))
        {
            return 206264.806 * (px * 1e-3) / fl;
        }

        return double.NaN;
    }

    private static InvalidOperationException NotLoaded()
        => new("No FITS image is loaded. Call Bifrost.LoadFits(path) first.");
}
