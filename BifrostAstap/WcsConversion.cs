namespace BifrostAstap;

/// <summary>
/// Helpers to re-express a Bifrost.Wcs in the conventions ASTAP writes:
/// CRPIX at image center, plus CDELT and CROTA derived from the CD matrix.
/// </summary>
internal sealed record AstapWcs(
    double Crpix1, double Crpix2,
    double Crval1, double Crval2,
    double Cdelt1, double Cdelt2,
    double Crota1, double Crota2,
    double Cd1_1,  double Cd1_2,
    double Cd2_1,  double Cd2_2);

internal static class WcsConversion
{
    public static AstapWcs Reanchor(Bifrost.Wcs wcs, int width, int height)
    {
        // ASTAP convention: CRPIX = image center, 1-indexed.
        double crpix1 = (width  + 1) / 2.0;
        double crpix2 = (height + 1) / 2.0;

        // Bifrost.PixelToWorld takes 0-indexed pixels.
        var (crval1, crval2) = wcs.PixelToWorld(crpix1 - 1.0, crpix2 - 1.0);

        double cd11 = wcs.Cd1_1, cd12 = wcs.Cd1_2;
        double cd21 = wcs.Cd2_1, cd22 = wcs.Cd2_2;

        // CD matrix is invariant under a CRPIX/CRVAL re-anchor, so it
        // copies through directly.
        // CDELT and CROTA are the rotated-and-scaled decomposition of CD:
        //   CDELTi  = column magnitude (signed by det parity)
        //   CROTAj  = rotation of column j (degrees)
        double det = cd11 * cd22 - cd12 * cd21;
        double parity = det < 0 ? -1.0 : 1.0;

        double cdelt1 = parity * Math.Sqrt(cd11 * cd11 + cd21 * cd21);
        double cdelt2 =          Math.Sqrt(cd12 * cd12 + cd22 * cd22);

        double crota1 = Math.Atan2(-cd12, cd22) * 180.0 / Math.PI;
        double crota2 = Math.Atan2( cd21, cd11) * 180.0 / Math.PI;

        return new AstapWcs(
            crpix1, crpix2, crval1, crval2,
            cdelt1, cdelt2, crota1, crota2,
            cd11, cd12, cd21, cd22);
    }
}
