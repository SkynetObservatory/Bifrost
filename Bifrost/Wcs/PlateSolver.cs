using Bifrost.Geometry;
using Bifrost.Matching;

namespace Bifrost.Solving;

/// <summary>
/// End-to-end plate solve: glues asterism matching together with the
/// WCS fit.
///
/// <list type="number">
///   <item>Sky-offset-project the catalog radecs to a 2-D frame centered
///     at their mean.</item>
///   <item>Asterism match to seed an affine alignment.</item>
///   <item>Apply the seed transform, cross-match transformed radecs to
///     detected pixels.</item>
///   <item>Refit the affine using all matched pairs (more constraints →
///     tighter fit), re-apply, re-cross-match.</item>
///   <item>Fit the final TAN WCS on the surviving matched pairs, using
///     the original (un-projected) ra/dec values.</item>
/// </list>
/// </summary>
internal static class PlateSolver
{
    public sealed record Result(
        global::Bifrost.Wcs Wcs,
        int InitialMatches,
        int FinalMatches);

    public static Result? ComputeWcs(
        (double X, double Y)[] pixelCoords,
        (double Ra, double Dec)[] radecs,
        double tolerance = 5.0,
        double quadsTolerance = 0.1,
        Matcher.AsterismKind asterism = Matcher.AsterismKind.Quad,
        double minMatch = 0.8,
        Matcher.AsterismCache? cachedPixelAsterisms = null)
    {
        int n = radecs.Length;
        if (n < 4 || pixelCoords.Length < 4) return null;

        // Tangent center: simple mean of the catalog (ra, dec).
        double centerRa = 0, centerDec = 0;
        for (int i = 0; i < n; i++) { centerRa += radecs[i].Ra; centerDec += radecs[i].Dec; }
        centerRa /= n; centerDec /= n;

        // Project radecs into the rotated frame.
        var projected = new (double X, double Y)[n];
        for (int i = 0; i < n; i++)
        {
            var (lon, lat) = Spherical.SkyOffsetProject(
                centerRa, centerDec, radecs[i].Ra, radecs[i].Dec);
            projected[i] = (lon, lat);
        }

        // Seed alignment via asterism matching.
        var seed = Matcher.FindTransform(
            projected, pixelCoords,
            asterism, quadsTolerance, tolerance, minMatch,
            cachedToAsterisms: cachedPixelAsterisms);
        if (seed == null) return null;
        var M = seed.Transform;

        // Refine once: apply seed → cross-match → refit on the matched
        // pairs → re-apply → cross-match again.
        var transformed = AffineMatrix.Apply(M, projected);
        var matches = Matcher.CrossMatch(pixelCoords, transformed, tolerance);
        if (matches.Length < 4) return null;
        int initialMatches = matches.Length;

        var matchedFrom1 = new (double X, double Y)[matches.Length];
        var matchedTo1   = new (double X, double Y)[matches.Length];
        for (int k = 0; k < matches.Length; k++)
        {
            matchedFrom1[k] = projected[matches[k].J];
            matchedTo1[k]   = pixelCoords[matches[k].I];
        }
        M = AffineMatrix.LeastSquaresFit(matchedFrom1, matchedTo1);

        transformed = AffineMatrix.Apply(M, projected);
        matches = Matcher.CrossMatch(pixelCoords, transformed, tolerance);
        if (matches.Length < 6) return null;
        int finalMatches = matches.Length;

        // Final WCS fit uses the original (un-projected) sky coords.
        var fitPixels = new (double X, double Y)[matches.Length];
        var fitWorld  = new (double Ra, double Dec)[matches.Length];
        for (int k = 0; k < matches.Length; k++)
        {
            fitPixels[k] = pixelCoords[matches[k].I];
            fitWorld[k]  = radecs[matches[k].J];
        }

        var wcs = WcsFitter.Fit(fitPixels, fitWorld);
        return new Result(wcs, initialMatches, finalMatches);
    }
}
