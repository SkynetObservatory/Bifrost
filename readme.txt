Bifrost - .NET astrometric plate-solving library
=================================================

What it is
----------
Bifrost loads a FITS image, detects stars, queries a Gaia reference
catalog, and fits a World Coordinate System. One ~64 KB DLL, zero
external NuGet dependencies, targets .NET 8.0+.


Setup
-----
1. Add Bifrost.dll to your project (Add Reference > Browse, or via
   <Reference Include="..\path\to\Bifrost.dll"/> in your .csproj/.vbproj).

2. Provide the local Gaia cache. By default Bifrost looks for a
   "_gaiaCache" folder next to Bifrost.dll, containing:

     gaia_dr3_g15.bif    (~432 MB) sorted Gaia DR3 source catalog
     healpix_index.bif   (~400 KB) HEALPix pixel index

   Generate them once with tools/build_gaia_cache.py.

   If your cache lives elsewhere, set the gaia_local_path property
   explicitly.

3. (Optional) Enable online fallback so calls succeed even if the cache
   is unavailable. Bifrost will then hit the ESA Gaia TAP service:

       solver.UseOnlineGaiaFallback = true;


==================================================================
C# usage
==================================================================

Minimum plate-solve:

    using Bifrost;

    using var solver = new Bifrost.Bifrost();
    solver.LoadFits(@"C:\path\to\image.fits");

    var result = solver.Solve();
    if (result is not null)
    {
        var wcs = result.Wcs;
        var (ra, dec) = wcs.PixelToWorld(solver.Width / 2.0,
                                         solver.Height / 2.0);
        Console.WriteLine($"Image center: RA={ra:F6}  Dec={dec:F6}");
        Console.WriteLine($"Pixel scale : {wcs.PixelScaleArcsec:F4} arcsec/px");
    }

Robust solve when the FITS header pointing might be unreliable
(e.g., guide-camera images where the recorded RA/Dec is the imaging
scope's pointing, offset by flexure or scope geometry):

    var grid = solver.SolveGrid(searchRadiusDeg: 2.0);
    if (grid is not null)
    {
        Console.WriteLine(
            $"Solved at hint ({grid.CenterRa:F4}, {grid.CenterDec:F4}) " +
            $"after {grid.CellsTried} of {grid.CellsTotal} cells.");
    }

Pixel <-> sky conversion:

    var (ra, dec) = wcs.PixelToWorld(x: 640, y: 480);
    var (x, y)   = wcs.WorldToPixel(ra: 312.4, dec: 31.6);

Configuration overrides:

    solver.gaia_local_path       = @"D:\catalogs\bifrost\_gaiaCache";
    solver.UseOnlineGaiaFallback = true;


==================================================================
VB.NET usage
==================================================================

Minimum plate-solve:

    Imports Bifrost

    Using solver As New Bifrost.Bifrost()
        solver.LoadFits("C:\path\to\image.fits")

        Dim result = solver.Solve()
        If result IsNot Nothing Then
            Dim wcs = result.Wcs
            Dim sky = wcs.PixelToWorld(solver.Width / 2.0,
                                       solver.Height / 2.0)
            Console.WriteLine($"Image center: RA={sky.Ra:F6}  Dec={sky.Dec:F6}")
            Console.WriteLine($"Pixel scale : {wcs.PixelScaleArcsec:F4} arcsec/px")
        End If
    End Using

Robust solve when the FITS header pointing might be unreliable:

    Dim grid = solver.SolveGrid(searchRadiusDeg:=2.0)
    If grid IsNot Nothing Then
        Console.WriteLine(
            $"Solved at hint ({grid.CenterRa:F4}, {grid.CenterDec:F4}) " &
            $"after {grid.CellsTried} of {grid.CellsTotal} cells.")
    End If

Pixel <-> sky conversion:

    Dim sky = wcs.PixelToWorld(x:=640, y:=480)
    Dim pix = wcs.WorldToPixel(ra:=312.4, dec:=31.6)
    Console.WriteLine($"x={pix.X}  y={pix.Y}")

Configuration overrides:

    solver.gaia_local_path       = "D:\catalogs\bifrost\_gaiaCache"
    solver.UseOnlineGaiaFallback = True


==================================================================
Public API quick reference
==================================================================

Bifrost.Bifrost (class, IDisposable)
  Methods:
    LoadFits(path)                  Load primary HDU of a FITS file.
    DetectStars()                   Return Star[] sorted by descending flux.
    QueryGaia(ra, dec, fov)         Cone search the local catalog.
    QueryGaiaOnline(...)            Always-online query (static).
    Sparsify(stars, radius)         Greedy 2D thinning (static).
    FindTransform(...)              Affine match between two point sets.
    CrossMatch(...)                 Brute-force nearest-neighbour pairs.
    ComputeWcs(pixels, radecs, ...) Fit a WCS from matched pairs.
    Solve(...)                      End-to-end solve at header pointing.
    SolveGrid(...)                  Robust grid-search solve.
    hello_world()                   Sanity-check entry point.

  Properties:
    Width, Height                   Image dimensions in pixels.
    Ra, Dec                         Header pointing in degrees.
    PixelScaleArcsec                Arcsec per pixel.
    FieldOfViewDeg                  Degrees along longest image axis.
    FocalLengthMm, PixelSizeMicrons Optical info from header.
    Header                          FITS header (indexer + typed getters).
    Data                            double[,] of pixel values, [y, x].
    HasData, SourcePath             Loading state.
    gaia_local_path                 Cache folder (default: next to dll).
    UseOnlineGaiaFallback           Falls back to the ESA TAP service.

Bifrost.Wcs (class)
  Properties:
    Crval1, Crval2                  Reference sky position, degrees.
    Crpix1, Crpix2                  Reference pixel, 1-indexed (FITS).
    Cd1_1, Cd1_2, Cd2_1, Cd2_2      Linear transform matrix.
    PixelScaleArcsec                Mean pixel scale.
    Ctype1, Ctype2, Radesys         Always "RA---TAN", "DEC--TAN", "ICRS".

  Methods:
    PixelToWorld(x, y)              0-indexed pixel -> (Ra, Dec).
    WorldToPixel(ra, dec)           (Ra, Dec) -> 0-indexed pixel.
    ToFitsHeaderCards()             80-char FITS WCS header cards.

Result types:
    Bifrost.SolveResult        (Wcs, InitialMatches, FinalMatches)
    Bifrost.GridSolveResult    (Result, CenterRa, CenterDec,
                                CellsTried, CellsTotal)
    Bifrost.Star               (X, Y, Flux)
    Bifrost.GaiaStar           (Ra, Dec, GMag)


==================================================================
Notes
==================================================================

* All pixel coordinates exposed by Bifrost are 0-indexed (consistent
  with array indexing). The CRPIX values stored on Wcs are 1-indexed
  to match the FITS standard for header round-trips.

* Bifrost.Bifrost implements IDisposable to release the memory-mapped
  cache file. Use a "using" block (C#) or "Using" block (VB.NET) or
  call Dispose() explicitly.

* Solve() is fastest when the FITS header points roughly at the
  target. SolveGrid() is slower but tolerates header errors of a few
  degrees. Both can be configured via optional parameters; see the
  XML doc comments on each method for details.

* For dense star fields, SolveGrid's default Asterism.Triangle
  asterism may admit more false positives. Pass
  asterism: Bifrost.Asterism.Quad to fall back to 4-point hashing.


==================================================================
Specifications
==================================================================

Naming convention used below
    param (Type, default = value) [valid range or notes]


------------------------------------------------------------------
Bifrost.Asterism (enum)
------------------------------------------------------------------
    Triangle = 3    2-D hash (two smallest interior angles).
                    Faster per cell; default for SolveGrid.
    Quad     = 4    4-D hash (Lang-style 4-point asterism).
                    More discriminating; default for Solve and
                    direct FindTransform calls.


------------------------------------------------------------------
Bifrost.Bifrost   (class, implements IDisposable)
------------------------------------------------------------------

Properties (read-only unless marked):

    HasData                  : bool       True after LoadFits succeeded.
    SourcePath               : string?    Path of the most-recent FITS,
                                          or null if none loaded.
    Header                   : FitsHeader Parsed header of the loaded HDU.
                                          Throws if no FITS is loaded.
    Data                     : double[,]  Pixel values indexed [y, x].
                                          Throws if no FITS is loaded.
    Width                    : int        NAXIS1 in pixels.
    Height                   : int        NAXIS2 in pixels.
    Ra                       : double     Center RA in degrees from
                                          RA / OBJCTRA / CRVAL1 / RA_OBJ.
                                          NaN if no matching keyword.
    Dec                      : double     Center Dec in degrees from
                                          DEC / OBJCTDEC / CRVAL2 / DEC_OBJ.
                                          NaN if absent.
    FocalLengthMm            : double?    From FOCALLEN; null if absent.
    PixelSizeMicrons         : double?    From XPIXSZ; null if absent.
    PixelScaleArcsec         : double     Resolved in order:
                                            PIXSCALE / PIXSCAL1 /
                                            SECPIX / SECPIX1
                                            -> CDELT1 -> CD matrix
                                            -> FOCALLEN + XPIXSZ.
                                          NaN if none of those resolve.
    FieldOfViewDeg           : double     max(Width, Height) * scale / 3600.
                                          NaN if scale is NaN.
    gaia_local_path          : string     (get/set) Cache folder.
                                          Default = "_gaiaCache" next to
                                          Bifrost.dll. Setting it disposes
                                          the currently-open catalog.
    UseOnlineGaiaFallback    : bool       (get/set) If true, QueryGaia
                                          falls back to ESA Gaia TAP when
                                          the cache file is missing.
                                          Default false.


LoadFits(path : string)
LoadFits(path : string, hduIndex : int)
    Load FITS data and header from the given HDU.
        path     (string)     Absolute or relative file path.
        hduIndex (int, = 0)   0 = primary HDU.
    Throws InvalidOperationException if the selected HDU has no image
    data, NotSupportedException for non-2D HDUs.


DetectStars(thresholdSigma : double = 2.0) : Star[]
    Sigma-clipped detection + 8-connected flood-fill labelling.
        thresholdSigma (double, = 2.0)
            Detection threshold expressed as multiples of the image
            standard deviation: threshold = sigma * std + median.
            Typical range 2.0 .. 5.0. Higher = fewer, brighter peaks.
    Returns Star[] ordered by descending flux.


QueryGaia(centerRaDeg, centerDecDeg, fovDeg, limit = 10000) : GaiaStar[]
    Cone search the local Gaia cache.
        centerRaDeg  (double)         RA of cone center, 0 .. 360.
        centerDecDeg (double)         Dec of cone center, -90 .. +90.
        fovDeg       (double)         Diameter of cone in degrees;
                                      radius used internally is fovDeg/2.
        limit        (int, = 10000)   Maximum sources to return; results
                                      are sorted ascending by G magnitude
                                      before truncation. >= 1.
    If gaia_local_path doesn't exist:
        - throws FileNotFoundException, OR
        - falls back to GaiaOnline if UseOnlineGaiaFallback = true.


QueryGaiaOnline(centerRaDeg, centerDecDeg, fovDeg, limit = 10000)
    : GaiaStar[]                                          [static]
    Always hits the ESA Gaia TAP service (Gaia DR2); ignores the local
    cache. Parameter semantics match QueryGaia.


QueryGaiaForLoadedImage(fovMultiplier = 1.2, limit = 10000) : GaiaStar[]
    Shortcut: QueryGaia(Ra, Dec, fovMultiplier * FieldOfViewDeg, limit).
        fovMultiplier (double, = 1.2)  Scales the loaded image's FOV.
                                       Typical 1.0 .. 2.0.


Sparsify(stars : GaiaStar[], radiusDeg : double) : GaiaStar[]   [static]
    Greedy 2D thinning. Drops any subsequent point closer than
    radiusDeg (Euclidean, on (Ra, Dec)) to a kept point.
        radiusDeg  (double)  Typical 0.005 .. 0.05. Smaller = denser.


FindTransform(
    catalogPoints  : (double X, double Y)[],
    pixelPoints    : (double X, double Y)[],
    asterism       : Asterism  = Asterism.Quad,
    quadsTolerance : double    = 0.02,
    tolerance      : double    = 12.0,
    minMatch       : double    = 0.7) : TransformResult?

    Asterism-hash affine match catalog -> pixels.
        asterism       Asterism.Triangle | Asterism.Quad.
        quadsTolerance Hash-space tolerance for considering a pair
                       (Euclidean). Typical 0.02 .. 0.1.
        tolerance      Pixel tolerance for cross-match while
                       evaluating candidates. Typical 5 .. 15.
        minMatch       Fraction of pixelPoints that, if matched by
                       a candidate, ends the candidate loop early.
                       0.0 .. 1.0.
    Returns null if no hash pair is below quadsTolerance.


CrossMatch(
    coords1   : (double X, double Y)[],
    coords2   : (double X, double Y)[],
    tolerance : double = 10.0) : (int I, int J)[]              [static]

    For each coords1[i], finds the closest coords2[j]; emits the pair
    if distance < tolerance.
        tolerance  Same units as the input coords (typically pixels).


ComputeWcs(
    pixelCoords    : (double X, double Y)[],
    radecs         : (double Ra, double Dec)[],
    tolerance      : double   = 5.0,
    quadsTolerance : double   = 0.1,
    asterism       : Asterism = Asterism.Quad,
    minMatch       : double   = 0.8) : SolveResult?

    Asterism match -> refit -> TAN WCS fit on already-matched pairs.
    Both arrays must align element-wise. Returns null if matching
    fails to produce >= 6 cross-matches after the refit.


Solve(
    detectionLimit     : int      = 20,
    gaiaLimit          : int      = 30,
    sparsifyRadiusDeg  : double   = 0.01,
    fovMultiplier      : double   = 1.2,
    tolerance          : double   = 10.0,
    quadsTolerance     : double   = 0.1,
    asterism           : Asterism = Asterism.Quad,
    minMatch           : double   = 0.8,
    searchCenterRa     : double?  = null,
    searchCenterDec    : double?  = null) : SolveResult?

    End-to-end plate solve at the FITS header pointing (or the
    overrides). All parameters optional.
        detectionLimit     Top-N detected stars to use. >= 4.
        gaiaLimit          Top-N catalog stars after sparsify. >= 4.
        sparsifyRadiusDeg  Sparsify radius in deg. Typical 0.005 .. 0.05.
        fovMultiplier      Gaia cone radius = mult * FOV / 2.
        tolerance          Pixel match tolerance.
        quadsTolerance     Asterism hash tolerance.
        asterism           Asterism.Triangle | Asterism.Quad.
        minMatch           Early-exit fraction (0 .. 1).
        searchCenterRa     If provided, overrides header RA.
        searchCenterDec    If provided, overrides header Dec.
    Returns null on no solve.


SolveGrid(
    searchRadiusDeg     : double               = 2.0,
    gridSteps           : int                  = 0,
    centerRaHint        : double?              = null,
    centerDecHint       : double?              = null,
    detectionLimit      : int                  = 20,
    gaiaLimit           : int                  = 30,
    sparsifyRadiusDeg   : double               = 0.01,
    fovMultiplier       : double               = 1.5,
    tolerance           : double               = 10.0,
    quadsTolerance      : double               = 0.1,
    asterism            : Asterism             = Asterism.Triangle,
    minMatch            : double               = 0.8,
    earlyExitMatchCount : int                  = 12,
    maxParallelism      : int                  = 0,
    progress            : IProgress<(int Tried, int Total,
                                     int BestMatches)>? = null,
    cancellationToken   : CancellationToken    = default
        ) : GridSolveResult?

    Robust solve: scans a square grid of candidate centers around the
    hint and runs Solve at each cell. Returns the best.
        searchRadiusDeg     Half-side of the search square in degrees.
                            Typical 1 .. 5.
        gridSteps           Cells per side (so total = gridSteps^2).
                            0 = auto-size from FOV, clamped to [3, 21].
        centerRaHint /Dec   Override the FITS header pointing.
        ... (other params same as Solve)
        earlyExitMatchCount When any cell yields >= this many final
                            cross-matches, the loop stops dispatching.
                            Typical 10 .. 20.
        maxParallelism      0 = use Environment.ProcessorCount.
        progress            Optional callback every 10 cells (or on a
                            new best). Dispatched on the captured
                            synchronisation context.
        cancellationToken   Polled between cells.
    Returns null on no solve.


Dispose() : void
    Releases the memory-mapped Gaia cache file.


------------------------------------------------------------------
Bifrost.Wcs   (class)
------------------------------------------------------------------

Wcs(crval1, crval2, crpix1, crpix2,
    cd11,   cd12,   cd21,   cd22)
    All parameters are doubles. CRPIX values are 1-indexed (FITS).


Properties (read-only):

    Crval1, Crval2          : double  Reference RA, Dec in degrees.
    Crpix1, Crpix2          : double  Reference pixel, 1-indexed (FITS).
    Cd1_1, Cd1_2,
    Cd2_1, Cd2_2            : double  Linear deg/pixel transform.
    Ctype1                  : string  "RA---TAN"
    Ctype2                  : string  "DEC--TAN"
    Radesys                 : string  "ICRS"
    PixelScaleArcsec        : double  sqrt(|det(CD)|) * 3600.


PixelToWorld(x : double, y : double) : (double Ra, double Dec)
    Pixels are 0-indexed.

WorldToPixel(ra : double, dec : double) : (double X, double Y)
    Output pixels are 0-indexed.

ToFitsHeaderCards() : string[]
    Returns 11 lines (CTYPE1, CTYPE2, CRVAL1, CRVAL2, CRPIX1, CRPIX2,
    CD1_1, CD1_2, CD2_1, CD2_2, RADESYS), each exactly 80 characters.


------------------------------------------------------------------
Bifrost.Star   (readonly record struct)
------------------------------------------------------------------
    X    : double   Flux-weighted centroid X, 0-indexed pixels.
    Y    : double   Flux-weighted centroid Y, 0-indexed pixels.
    Flux : double   Sum of pixel values in the connected region.


------------------------------------------------------------------
Bifrost.GaiaStar   (readonly record struct)
------------------------------------------------------------------
    Ra   : double   ICRS right ascension in degrees (J2016.0 epoch).
    Dec  : double   ICRS declination in degrees.
    GMag : float    Gaia G-band mean magnitude.


------------------------------------------------------------------
Bifrost.SolveResult   (sealed record)
------------------------------------------------------------------
    Wcs            : Wcs   The fitted WCS.
    InitialMatches : int   Cross-matches after the first transform.
    FinalMatches   : int   Cross-matches after the refit.


------------------------------------------------------------------
Bifrost.GridSolveResult   (sealed record)
------------------------------------------------------------------
    Result      : SolveResult  The winning cell's solve result.
    CenterRa    : double       Winning cell's RA hint (degrees).
    CenterDec   : double       Winning cell's Dec hint (degrees).
    CellsTried  : int          Cells evaluated before the loop ended.
    CellsTotal  : int          Total cells in the grid (gridSteps^2).


------------------------------------------------------------------
Bifrost.TransformResult   (sealed record)
------------------------------------------------------------------
    Matrix              : double[3, 3]  Affine matrix catalog -> pixel.
    BestMatchCount      : int           Cross-matches under the chosen
                                        candidate.
    HashPairsConsidered : int           Hash pairs within tolerance.
    CandidatesEvaluated : int           Candidates actually fit.


------------------------------------------------------------------
Bifrost.Fits.FitsHeader   (sealed class)
------------------------------------------------------------------

Indexer:
    this[key : string] : string?
        Raw string value of the keyword, or null if absent.
        Lookup is case-insensitive.

Members:
    ContainsKey(key)             : bool
    Keys                         : IEnumerable<string>
    Records                      : IReadOnlyList<HeaderRecord>
    TryGetDouble(key, out value) : bool
    TryGetInt(key,    out value) : bool
    TryGetString(key, out value) : bool
    GetDouble(key)               : double           [throws if missing]
    GetInt(key)                  : int              [throws if missing]
    GetString(key)               : string           [throws if missing]


Bifrost.Fits.HeaderRecord (readonly record struct)
    Key     : string
    Value   : string?
    Comment : string?

