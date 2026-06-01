using Bifrost.Geometry;

namespace Bifrost.Solving;

/// <summary>
/// Fit a TAN WCS to a set of matched pixel ↔ sky pairs.
///
/// The procedure is:
/// <list type="number">
///   <item>Choose CRVAL = mean of the world coordinates.</item>
///   <item>Gnomonic-project the world coords onto the tangent plane at
///     CRVAL, producing (ξ, η) in degrees.</item>
///   <item>Least-squares fit an affine pixel → (ξ, η).</item>
///   <item>The 2×2 leading block of the fit is the CD matrix; CRPIX is
///     the pixel that the fit sends to (ξ, η) = (0, 0).</item>
/// </list>
/// </summary>
internal static class WcsFitter
{
    public static global::Bifrost.Wcs Fit(
        (double X, double Y)[] pixelCoords,
        (double Ra, double Dec)[] worldCoords)
    {
        int n = pixelCoords.Length;
        if (n < 6)
            throw new ArgumentException("WCS fit needs at least 6 matched pairs.");

        // 1. CRVAL = simple mean of (ra, dec).
        double crval1 = 0, crval2 = 0;
        for (int i = 0; i < n; i++) { crval1 += worldCoords[i].Ra; crval2 += worldCoords[i].Dec; }
        crval1 /= n; crval2 /= n;

        // 2. Project world coords onto the tangent plane at CRVAL.
        var tan = new (double X, double Y)[n];
        for (int i = 0; i < n; i++)
        {
            var (xi, eta) = Spherical.TanForward(
                worldCoords[i].Ra, worldCoords[i].Dec, crval1, crval2);
            tan[i] = (xi, eta);
        }

        // 3. Affine fit pixel → (ξ, η). The first two rows of the
        //    returned matrix carry the linear coefficients we need.
        var M = AffineMatrix.LeastSquaresFit(pixelCoords, tan);
        double a = M[0, 0], b = M[0, 1], c = M[0, 2];
        double d = M[1, 0], e = M[1, 1], f = M[1, 2];

        // 4. CRPIX (0-indexed) solves [a b; d e] · CRPIX = [-c; -f] so
        //    that (ξ, η) is zero at the reference pixel; +1 puts it
        //    into the 1-indexed FITS convention used by the Wcs class.
        double det = a * e - b * d;
        if (Math.Abs(det) < 1e-30)
            throw new InvalidOperationException("Degenerate CD matrix in WCS fit.");
        double cpx = (-c * e + b * f) / det;
        double cpy = ( c * d - a * f) / det;

        return new global::Bifrost.Wcs(
            crval1: crval1, crval2: crval2,
            crpix1: cpx + 1.0, crpix2: cpy + 1.0,
            cd11: a, cd12: b,
            cd21: d, cd22: e);
    }
}
