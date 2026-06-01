using Bifrost.Geometry;

namespace Bifrost.Matching;

/// <summary>
/// Asterism-hash matching between two 2D point sets. Builds hashes for
/// each set, finds hash pairs within a tolerance, fits an affine for
/// each candidate pair, and returns the transform that aligns the most
/// points within a pixel tolerance.
/// </summary>
internal static class Matcher
{
    public enum AsterismKind { Triangle = 3, Quad = 4 }

    public sealed record FindTransformResult(
        double[,] Transform,
        int BestMatchCount,
        int HashPairsConsidered,
        int CandidatesEvaluated);

    /// <summary>
    /// Precomputed hashes and asterism point sets for a fixed input.
    /// Pass to <see cref="FindTransform"/> when the "to" (pixel) set is
    /// the same across many calls but "from" (catalog) varies — e.g. in
    /// a grid search over candidate sky centers.
    /// </summary>
    public sealed record AsterismCache(
        double[][] Hashes,
        (double X, double Y)[][] Asterisms);

    public static AsterismCache ComputeAsterismCache(
        (double X, double Y)[] points,
        AsterismKind asterism = AsterismKind.Quad)
    {
        var (h, a) = ComputeHashes(points, asterism);
        return new AsterismCache(h, a);
    }

    public static FindTransformResult? FindTransform(
        (double X, double Y)[] from,
        (double X, double Y)[] to,
        AsterismKind asterism = AsterismKind.Quad,
        double quadsTolerance = 0.02,
        double tolerance = 12.0,
        double minMatch = 0.7,
        AsterismCache? cachedToAsterisms = null)
    {
        // "from" side is always recomputed (catalog can change per call).
        (double[][] hashesFrom, (double X, double Y)[][] astFrom) = ComputeHashes(from, asterism);

        // "to" side reuses a cache when supplied.
        double[][] hashesTo;
        (double X, double Y)[][] astTo;
        if (cachedToAsterisms is not null)
        {
            hashesTo = cachedToAsterisms.Hashes;
            astTo    = cachedToAsterisms.Asterisms;
        }
        else
        {
            (hashesTo, astTo) = ComputeHashes(to, asterism);
        }

        if (hashesFrom.Length == 0 || hashesTo.Length == 0) return null;

        int hashDim = hashesFrom[0].Length;
        double tol2 = quadsTolerance * quadsTolerance;

        // Brute-force all hash-to-hash pairs within tolerance. For our
        // typical 10²-10⁴ asterism counts this is faster than building
        // and querying a k-d tree.
        var pairs = new List<(int i, int j)>(capacity: 64);
        for (int i = 0; i < hashesTo.Length; i++)
        {
            var hi = hashesTo[i];
            for (int j = 0; j < hashesFrom.Length; j++)
            {
                var hj = hashesFrom[j];
                double s = 0;
                for (int k = 0; k < hashDim; k++)
                {
                    double d = hi[k] - hj[k];
                    s += d * d;
                    if (s > tol2) break;
                }
                if (s <= tol2) pairs.Add((i, j));
            }
        }

        if (pairs.Count == 0) return null;

        // Evaluate candidate pairs: fit the affine implied by the
        // matched asterism, apply it to all "from" points, and count
        // cross-matches. Early-exit once the running best reaches the
        // minMatch fraction.
        int targetMatches = (int)Math.Ceiling(minMatch * to.Length);
        int bestCount = -1;
        (int i, int j) bestPair = pairs[0];
        int considered = 0;

        foreach (var (i, j) in pairs)
        {
            considered++;
            double[,] M;
            try
            {
                M = AffineMatrix.LeastSquaresFit(astFrom[j], astTo[i]);
            }
            catch (InvalidOperationException)
            {
                continue; // degenerate (collinear) asterism
            }

            var test = AffineMatrix.Apply(M, from);
            int match = CountCrossMatch(to, test, tolerance);

            if (match > bestCount)
            {
                bestCount = match;
                bestPair = (i, j);
                if (match >= targetMatches) break;
            }
        }

        if (bestCount < 0) return null;

        var bestM = AffineMatrix.LeastSquaresFit(astFrom[bestPair.j], astTo[bestPair.i]);
        return new FindTransformResult(bestM, bestCount, pairs.Count, considered);
    }

    private static (double[][] Hashes, (double X, double Y)[][] Asterisms) ComputeHashes(
        (double X, double Y)[] points, AsterismKind kind)
    {
        switch (kind)
        {
            case AsterismKind.Quad:
                var qr = Quads.ComputeHashes(points);
                return (qr.Hashes, qr.Asterisms);
            case AsterismKind.Triangle:
                var tr = Triangles.ComputeHashes(points);
                return (tr.Hashes, tr.Asterisms);
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    /// <summary>
    /// For each point in <paramref name="coords1"/>, find the closest
    /// point in <paramref name="coords2"/>; return the pairs whose
    /// distance is below <paramref name="tolerance"/>.
    /// </summary>
    public static (int I, int J)[] CrossMatch(
        (double X, double Y)[] coords1, (double X, double Y)[] coords2,
        double tolerance = 10.0)
    {
        var result = new List<(int, int)>(coords1.Length);
        double tol2 = tolerance * tolerance;
        for (int i = 0; i < coords1.Length; i++)
        {
            int best = -1;
            double bestD2 = double.MaxValue;
            for (int k = 0; k < coords2.Length; k++)
            {
                double dx = coords1[i].X - coords2[k].X;
                double dy = coords1[i].Y - coords2[k].Y;
                double d2 = dx * dx + dy * dy;
                if (d2 < bestD2) { bestD2 = d2; best = k; }
            }
            if (best >= 0 && bestD2 < tol2) result.Add((i, best));
        }
        return result.ToArray();
    }

    /// <summary>
    /// Count points in <paramref name="coords2"/> whose nearest neighbour
    /// in <paramref name="coords1"/> is within <paramref name="tolerance"/>.
    /// </summary>
    public static int CountCrossMatch(
        (double X, double Y)[] coords1, (double X, double Y)[] coords2,
        double tolerance)
    {
        double tol2 = tolerance * tolerance;
        int count = 0;
        for (int k = 0; k < coords2.Length; k++)
        {
            double bestD2 = double.MaxValue;
            for (int i = 0; i < coords1.Length; i++)
            {
                double dx = coords1[i].X - coords2[k].X;
                double dy = coords1[i].Y - coords2[k].Y;
                double d2 = dx * dx + dy * dy;
                if (d2 < bestD2) bestD2 = d2;
            }
            if (bestD2 < tol2) count++;
        }
        return count;
    }
}
