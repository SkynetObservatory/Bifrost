namespace Bifrost.Gaia;

/// <summary>
/// HEALPix in the RING numbering scheme — pixel ↔ direction conversion
/// and brute-force cone search.
///
/// At construction time the unit vector of every pixel center is
/// precomputed (1.2 MB at NSIDE=64). Cone search is then a single
/// dot-product per pixel — fast enough that an analytical
/// neighbour-walk isn't worth the complexity, and an exact cone test
/// on the catalog rows downstream removes any false positives.
/// </summary>
internal sealed class HealPix
{
    public int Nside { get; }
    public int Npix  { get; }

    private readonly double[] _vx;
    private readonly double[] _vy;
    private readonly double[] _vz;

    // Generous margin added to the requested cone radius. A pixel whose
    // center sits just outside the cone but whose interior touches it
    // must still be admitted; the exact filter on catalog rows trims
    // any extras. ≈ 1.05° is the worst-case pixel diagonal at NSIDE=64.
    private const double ConeMarginDeg = 1.5;

    public HealPix(int nside)
    {
        Nside = nside;
        Npix  = 12 * nside * nside;
        _vx = new double[Npix];
        _vy = new double[Npix];
        _vz = new double[Npix];

        for (int p = 0; p < Npix; p++)
        {
            var (z, phi) = Pix2ZPhi(p);
            double sinTheta = Math.Sqrt(1.0 - z * z);
            _vx[p] = sinTheta * Math.Cos(phi);
            _vy[p] = sinTheta * Math.Sin(phi);
            _vz[p] = z;
        }
    }

    /// <summary>Center of a pixel as (longitude, latitude) in degrees.</summary>
    public (double LonDeg, double LatDeg) Pix2LonLat(int pix)
    {
        var (z, phi) = Pix2ZPhi(pix);
        return (phi * 180.0 / Math.PI, Math.Asin(z) * 180.0 / Math.PI);
    }

    /// <summary>
    /// Indices of all pixels whose centers lie within
    /// <paramref name="radiusDeg"/> + margin of the given direction.
    /// </summary>
    public int[] ConeSearch(double centerLonDeg, double centerLatDeg, double radiusDeg)
    {
        double raRad  = centerLonDeg * Math.PI / 180.0;
        double decRad = centerLatDeg * Math.PI / 180.0;
        double cosD = Math.Cos(decRad);
        double cx = cosD * Math.Cos(raRad);
        double cy = cosD * Math.Sin(raRad);
        double cz = Math.Sin(decRad);

        double effectiveRad = (radiusDeg + ConeMarginDeg) * Math.PI / 180.0;
        double cosThresh = Math.Cos(Math.Min(Math.PI, effectiveRad));

        var hits = new List<int>(32);
        for (int p = 0; p < Npix; p++)
        {
            double dot = cx * _vx[p] + cy * _vy[p] + cz * _vz[p];
            if (dot >= cosThresh) hits.Add(p);
        }
        return hits.ToArray();
    }

    // -----------------------------------------------------------------
    // pix2ang for the RING scheme. Closed-form formulas across three
    // regions: north polar cap, equatorial belt, south polar cap.
    // -----------------------------------------------------------------
    private (double Z, double Phi) Pix2ZPhi(int pix)
    {
        int nside = Nside;
        int npix  = Npix;
        int ncap  = 2 * nside * (nside - 1);
        double fact2 = 4.0 / npix;

        double z, phi;
        if (pix < ncap)
        {
            // North polar cap.
            long sq = IntegerSqrt(1L + 2L * pix);
            int iring = (int)((1L + sq) / 2L);
            int iphi  = pix + 1 - 2 * iring * (iring - 1);
            z = 1.0 - (double)iring * iring * fact2;
            phi = (iphi - 0.5) * Math.PI / (2.0 * iring);
        }
        else if (pix < npix - ncap)
        {
            // Equatorial belt.
            int ip = pix - ncap;
            int iring = ip / (4 * nside) + nside;
            int iphi  = ip % (4 * nside) + 1;
            double fodd = 0.5 * (1 + ((iring + nside) % 2));
            z = (2 * nside - iring) * (2.0 / (3.0 * nside));
            phi = (iphi - fodd) * Math.PI / (2.0 * nside);
        }
        else
        {
            // South polar cap.
            int ip = npix - pix;
            long sq = IntegerSqrt(2L * ip - 1);
            int iring = (int)((1L + sq) / 2L);
            int iphi  = 4 * iring + 1 - (ip - 2 * iring * (iring - 1));
            z = -1.0 + (double)iring * iring * fact2;
            phi = (iphi - 0.5) * Math.PI / (2.0 * iring);
        }
        return (z, phi);
    }

    // Math.Sqrt + correction loop — handles IEEE-754 rounding near
    // perfect squares without relying on a checked-math intrinsic.
    private static long IntegerSqrt(long n)
    {
        if (n <= 0) return 0;
        long s = (long)Math.Sqrt((double)n);
        while ((s + 1) * (s + 1) <= n) s++;
        while (s * s > n) s--;
        return s;
    }
}
