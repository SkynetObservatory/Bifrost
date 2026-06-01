namespace Bifrost.Geometry;

/// <summary>
/// 3×3 affine matrix utilities for the matching pipeline: least-squares
/// fit between two point sets and application of a matrix to a list of
/// points. Uses the normal-equations form of least squares — sufficient
/// because our matched-point pairs correspond exactly, so the system is
/// well-conditioned.
/// </summary>
internal static class AffineMatrix
{
    /// <summary>
    /// Fit a 3×3 affine that maps <paramref name="from"/> onto
    /// <paramref name="to"/> in the least-squares sense. The returned
    /// matrix <c>M</c> satisfies <c>to[i] = M · [from[i].X, from[i].Y, 1]</c>
    /// (taking the first two output components).
    /// </summary>
    public static double[,] LeastSquaresFit((double X, double Y)[] from, (double X, double Y)[] to)
    {
        if (from.Length != to.Length)
            throw new ArgumentException("Point arrays must have the same length.");
        int n = from.Length;
        if (n < 3) throw new ArgumentException("Need at least 3 point pairs.");

        // Accumulate Aᵀ·A and Aᵀ·B, where A is the padded "from" matrix
        // and B is the padded "to" matrix. Each is 3×3, stored row-major.
        Span<double> ATA = stackalloc double[9];
        Span<double> ATB = stackalloc double[9];

        for (int k = 0; k < n; k++)
        {
            double ax = from[k].X, ay = from[k].Y;
            double bx = to[k].X,   by = to[k].Y;

            ATA[0] += ax * ax;  ATA[1] += ax * ay;  ATA[2] += ax;
            ATA[3] += ay * ax;  ATA[4] += ay * ay;  ATA[5] += ay;
            ATA[6] += ax;       ATA[7] += ay;       ATA[8] += 1.0;

            ATB[0] += ax * bx;  ATB[1] += ax * by;  ATB[2] += ax;
            ATB[3] += ay * bx;  ATB[4] += ay * by;  ATB[5] += ay;
            ATB[6] += bx;       ATB[7] += by;       ATB[8] += 1.0;
        }

        Span<double> ATAinv = stackalloc double[9];
        Invert3x3(ATA, ATAinv);

        // M = (AᵀA)⁻¹ · AᵀB
        Span<double> M = stackalloc double[9];
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
            {
                double s = 0;
                for (int k = 0; k < 3; k++) s += ATAinv[i * 3 + k] * ATB[k * 3 + j];
                M[i * 3 + j] = s;
            }

        // The matching/WCS code expects to apply the matrix as M · [x; y; 1]
        // (column vectors). Return the transposed form.
        var MT = new double[3, 3];
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                MT[i, j] = M[j * 3 + i];
        return MT;
    }

    /// <summary>Apply a 3×3 affine matrix to each point in the list.</summary>
    public static (double X, double Y)[] Apply(double[,] M, (double X, double Y)[] points)
    {
        double m00 = M[0, 0], m01 = M[0, 1], m02 = M[0, 2];
        double m10 = M[1, 0], m11 = M[1, 1], m12 = M[1, 2];

        var result = new (double, double)[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            double x = points[i].X, y = points[i].Y;
            result[i] = (m00 * x + m01 * y + m02,
                         m10 * x + m11 * y + m12);
        }
        return result;
    }

    // Closed-form 3×3 inverse via cofactor expansion.
    private static void Invert3x3(ReadOnlySpan<double> m, Span<double> inv)
    {
        double a = m[0], b = m[1], c = m[2];
        double d = m[3], e = m[4], f = m[5];
        double g = m[6], h = m[7], i = m[8];

        double A =  (e * i - f * h);
        double B = -(d * i - f * g);
        double C =  (d * h - e * g);
        double D = -(b * i - c * h);
        double E =  (a * i - c * g);
        double F = -(a * h - b * g);
        double G =  (b * f - c * e);
        double H = -(a * f - c * d);
        double I =  (a * e - b * d);

        double det = a * A + b * B + c * C;
        if (Math.Abs(det) < 1e-15)
            throw new InvalidOperationException("Singular matrix in affine least-squares fit.");
        double invDet = 1.0 / det;

        inv[0] = A * invDet; inv[1] = D * invDet; inv[2] = G * invDet;
        inv[3] = B * invDet; inv[4] = E * invDet; inv[5] = H * invDet;
        inv[6] = C * invDet; inv[7] = F * invDet; inv[8] = I * invDet;
    }
}
