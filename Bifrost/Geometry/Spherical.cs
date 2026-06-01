namespace Bifrost.Geometry;

/// <summary>
/// Spherical-coordinate utilities used by the WCS fit.
///
/// <para><see cref="SkyOffsetProject"/> is a pure 3-D rotation that
/// re-expresses (RA, Dec) in a frame whose origin sits at a chosen
/// (centerRa, centerDec). It is *not* a planar projection — angular
/// distances are preserved — and is used as the seed coordinate system
/// for asterism matching.</para>
///
/// <para><see cref="TanForward"/> and <see cref="TanInverse"/> are the
/// gnomonic (TAN) projection used by the FITS WCS standard for the
/// final fit.</para>
/// </summary>
internal static class Spherical
{
    private const double Deg2Rad = Math.PI / 180.0;
    private const double Rad2Deg = 180.0 / Math.PI;

    /// <summary>
    /// Rotate (ra, dec) into a frame centered on (centerRa, centerDec).
    /// Returns the point's (lon, lat) in that frame, in degrees.
    /// </summary>
    public static (double Lon, double Lat) SkyOffsetProject(
        double centerRa, double centerDec, double ra, double dec)
    {
        double cr = centerRa  * Deg2Rad;
        double cd = centerDec * Deg2Rad;
        double r  = ra        * Deg2Rad;
        double d  = dec       * Deg2Rad;

        // Unit-sphere Cartesian for the input point.
        double cosD = Math.Cos(d);
        double x = cosD * Math.Cos(r);
        double y = cosD * Math.Sin(r);
        double z = Math.Sin(d);

        // Two rotations bring the origin onto the +X axis: first about
        // the z-axis by -centerRa, then about the y-axis by +centerDec.
        double cosCr = Math.Cos(cr), sinCr = Math.Sin(cr);
        double x1 =  x * cosCr + y * sinCr;
        double y1 = -x * sinCr + y * cosCr;
        double z1 =  z;

        double cosCd = Math.Cos(cd), sinCd = Math.Sin(cd);
        double x2 =  x1 * cosCd + z1 * sinCd;
        double y2 =  y1;
        double z2 = -x1 * sinCd + z1 * cosCd;

        double lonRad = Math.Atan2(y2, x2);
        double latRad = Math.Asin(Math.Clamp(z2, -1.0, 1.0));
        return (lonRad * Rad2Deg, latRad * Rad2Deg);
    }

    /// <summary>
    /// Gnomonic (TAN) projection of (ra, dec) onto the tangent plane at
    /// (ra0, dec0). Returns (ξ, η) in degrees.
    /// </summary>
    public static (double Xi, double Eta) TanForward(
        double ra, double dec, double ra0, double dec0)
    {
        double r0 = ra0 * Deg2Rad, d0 = dec0 * Deg2Rad;
        double r  = ra  * Deg2Rad, d  = dec  * Deg2Rad;

        double cosD = Math.Cos(d);
        double cosD0 = Math.Cos(d0);
        double sinD = Math.Sin(d);
        double sinD0 = Math.Sin(d0);
        double cosDRA = Math.Cos(r - r0);
        double sinDRA = Math.Sin(r - r0);

        double cosC = sinD0 * sinD + cosD0 * cosD * cosDRA;

        double xi  =  cosD * sinDRA / cosC;
        double eta = (cosD0 * sinD - sinD0 * cosD * cosDRA) / cosC;

        return (xi * Rad2Deg, eta * Rad2Deg);
    }

    /// <summary>
    /// Inverse gnomonic projection: tangent-plane (ξ, η) at tangent
    /// point (ra0, dec0) → sky (ra, dec), all in degrees.
    /// </summary>
    public static (double Ra, double Dec) TanInverse(
        double xiDeg, double etaDeg, double ra0, double dec0)
    {
        double r0  = ra0 * Deg2Rad, d0 = dec0 * Deg2Rad;
        double xi  = xiDeg * Deg2Rad;
        double eta = etaDeg * Deg2Rad;

        double rho = Math.Sqrt(xi * xi + eta * eta);
        if (rho == 0.0) return (ra0, dec0);

        double c    = Math.Atan(rho);
        double cosC = Math.Cos(c);
        double sinC = Math.Sin(c);

        double sinD0 = Math.Sin(d0);
        double cosD0 = Math.Cos(d0);

        double sinDec = cosC * sinD0 + eta * sinC * cosD0 / rho;
        double dec    = Math.Asin(Math.Clamp(sinDec, -1.0, 1.0));

        double num = xi * sinC;
        double den = rho * cosC * cosD0 - eta * sinC * sinD0;
        double ra  = r0 + Math.Atan2(num, den);

        // Wrap RA into [0, 360).
        double raDeg = ra * Rad2Deg;
        raDeg = ((raDeg % 360.0) + 360.0) % 360.0;
        return (raDeg, dec * Rad2Deg);
    }
}
