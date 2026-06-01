using Bifrost.Geometry;

namespace Bifrost;

/// <summary>
/// World Coordinate System for an astronomical image, restricted to the
/// gnomonic (TAN) projection.
///
/// Field names follow the FITS WCS standard. <c>Crpix1</c> / <c>Crpix2</c>
/// are stored 1-indexed (FITS convention) so the header round-trip is
/// lossless; <see cref="PixelToWorld"/> and <see cref="WorldToPixel"/>
/// accept and return 0-indexed pixel coordinates, directly compatible
/// with the centroids produced by <see cref="Bifrost.DetectStars"/>.
/// </summary>
public sealed class Wcs
{
    /// <summary>RA at the reference pixel, degrees.</summary>
    public double Crval1 { get; }

    /// <summary>Dec at the reference pixel, degrees.</summary>
    public double Crval2 { get; }

    /// <summary>X of the reference pixel, 1-indexed.</summary>
    public double Crpix1 { get; }

    /// <summary>Y of the reference pixel, 1-indexed.</summary>
    public double Crpix2 { get; }

    public double Cd1_1 { get; }
    public double Cd1_2 { get; }
    public double Cd2_1 { get; }
    public double Cd2_2 { get; }

    public string Ctype1  => "RA---TAN";
    public string Ctype2  => "DEC--TAN";
    public string Radesys => "ICRS";

    public Wcs(double crval1, double crval2,
               double crpix1, double crpix2,
               double cd11,   double cd12,
               double cd21,   double cd22)
    {
        Crval1 = crval1; Crval2 = crval2;
        Crpix1 = crpix1; Crpix2 = crpix2;
        Cd1_1 = cd11; Cd1_2 = cd12;
        Cd2_1 = cd21; Cd2_2 = cd22;
    }

    /// <summary>Mean pixel scale in arcseconds per pixel.</summary>
    public double PixelScaleArcsec
        => Math.Sqrt(Math.Abs(Cd1_1 * Cd2_2 - Cd1_2 * Cd2_1)) * 3600.0;

    /// <summary>Sky direction for the given 0-indexed pixel.</summary>
    public (double Ra, double Dec) PixelToWorld(double x, double y)
    {
        double dx = x - (Crpix1 - 1.0);
        double dy = y - (Crpix2 - 1.0);
        double xi  = Cd1_1 * dx + Cd1_2 * dy;
        double eta = Cd2_1 * dx + Cd2_2 * dy;
        return Spherical.TanInverse(xi, eta, Crval1, Crval2);
    }

    /// <summary>0-indexed pixel that maps to the given sky direction.</summary>
    public (double X, double Y) WorldToPixel(double ra, double dec)
    {
        var (xi, eta) = Spherical.TanForward(ra, dec, Crval1, Crval2);

        // Inverse of 2×2 CD matrix.
        double det = Cd1_1 * Cd2_2 - Cd1_2 * Cd2_1;
        double inv00 =  Cd2_2 / det;
        double inv01 = -Cd1_2 / det;
        double inv10 = -Cd2_1 / det;
        double inv11 =  Cd1_1 / det;
        double dx = inv00 * xi + inv01 * eta;
        double dy = inv10 * xi + inv11 * eta;
        return (dx + (Crpix1 - 1.0), dy + (Crpix2 - 1.0));
    }

    /// <summary>
    /// 80-character FITS header card list covering CTYPE, CRVAL, CRPIX,
    /// CD, and RADESYS — enough to round-trip the WCS through a
    /// FITS-compatible reader.
    /// </summary>
    public string[] ToFitsHeaderCards()
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string Card(string key, string val)
        {
            string line = $"{key,-8}= {val,20} ";
            return line.Length >= 80 ? line[..80] : line.PadRight(80);
        }
        return new[]
        {
            Card("CTYPE1",  $"'{Ctype1}'"),
            Card("CTYPE2",  $"'{Ctype2}'"),
            Card("CRVAL1",  Crval1.ToString("G17", inv)),
            Card("CRVAL2",  Crval2.ToString("G17", inv)),
            Card("CRPIX1",  Crpix1.ToString("G17", inv)),
            Card("CRPIX2",  Crpix2.ToString("G17", inv)),
            Card("CD1_1",   Cd1_1 .ToString("G17", inv)),
            Card("CD1_2",   Cd1_2 .ToString("G17", inv)),
            Card("CD2_1",   Cd2_1 .ToString("G17", inv)),
            Card("CD2_2",   Cd2_2 .ToString("G17", inv)),
            Card("RADESYS", $"'{Radesys}'"),
        };
    }

    public override string ToString()
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return $"WCS TAN  CRVAL=({Crval1.ToString("F6", inv)}, {Crval2.ToString("F6", inv)})  " +
               $"CRPIX=({Crpix1.ToString("F2", inv)}, {Crpix2.ToString("F2", inv)})  " +
               $"scale={PixelScaleArcsec.ToString("F4", inv)} arcsec/pix";
    }
}
