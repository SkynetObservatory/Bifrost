using Bifrost.Geometry;

namespace Bifrost.Matching;

/// <summary>
/// 4-point asterism hashing. For every C(N, 4) quad of input points:
///
/// <list type="number">
///   <item><c>Reorder</c>: identify the diameter AB (the longest pairwise
///     distance) and order the remaining vertices C, D by descending
///     distance from A.</item>
///   <item><c>IsGood</c>: keep only quads where all four vertices lie
///     inside the circle whose diameter is AB.</item>
///   <item><c>QuadHash</c>: project C and D onto a basis aligned with AB
///     and rotated by ±45°, normalised by |AB|. The result is a 4-D
///     [cx, dx, cy, dy] descriptor.</item>
///   <item>Sort by descending |AB| so large, scale-distinctive quads
///     appear first.</item>
/// </list>
/// </summary>
internal static class Quads
{
    private const double DefaultCircleTolerance = 0.01;

    public sealed record Result(double[][] Hashes, (double X, double Y)[][] Asterisms);

    public static Result ComputeHashes((double X, double Y)[] points,
                                       double circleTolerance = DefaultCircleTolerance,
                                       bool oriented = true)
    {
        int n = points.Length;
        if (n < 4) return new Result(Array.Empty<double[]>(), Array.Empty<(double, double)[]>());

        var orderedQuads = new List<(double, double)[]>(capacity: 128);
        var abLengths    = new List<double>(capacity: 128);

        foreach (var idx in Combinations.Indices(n, 4))
        {
            var q = new[]
            {
                points[idx[0]], points[idx[1]], points[idx[2]], points[idx[3]],
            };

            var ordered = Reorder(q);
            if (!IsGood(ordered, circleTolerance)) continue;

            orderedQuads.Add(ordered);
            abLengths.Add(Distance(ordered[0], ordered[1]));
        }

        var hashes = new double[orderedQuads.Count][];
        for (int i = 0; i < orderedQuads.Count; i++)
            hashes[i] = QuadHash(orderedQuads[i], oriented);

        // Sort by descending |AB|.
        var order = Enumerable.Range(0, orderedQuads.Count)
            .OrderByDescending(i => abLengths[i])
            .ToArray();

        var sortedHashes    = new double[order.Length][];
        var sortedAsterisms = new (double, double)[order.Length][];
        for (int i = 0; i < order.Length; i++)
        {
            sortedHashes[i]    = hashes[order[i]];
            sortedAsterisms[i] = orderedQuads[order[i]];
        }
        return new Result(sortedHashes, sortedAsterisms);
    }

    // Canonicalise the four vertices: A is the point whose maximum
    // distance to anyone else is largest, then the other three are
    // sorted by descending distance from A → [A, B, C, D].
    private static (double X, double Y)[] Reorder((double X, double Y)[] q)
    {
        var d = new double[4, 4];
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
                d[i, j] = Distance(q[i], q[j]);

        int aIdx = 0;
        double best = -1;
        for (int j = 0; j < 4; j++)
        {
            double m = 0;
            for (int i = 0; i < 4; i++) if (d[i, j] > m) m = d[i, j];
            if (m > best) { best = m; aIdx = j; }
        }

        var rest = new int[3];
        int r = 0;
        for (int i = 0; i < 4; i++) if (i != aIdx) rest[r++] = i;

        var distFromA = new[] { d[aIdx, rest[0]], d[aIdx, rest[1]], d[aIdx, rest[2]] };
        Array.Sort(distFromA, rest);  // ascending
        Array.Reverse(rest);          // → descending

        return new[] { q[aIdx], q[rest[0]], q[rest[1]], q[rest[2]] };
    }

    // A "good" quad has all four vertices within the AB-diameter circle
    // (with a small radius tolerance). This filters out elongated quads
    // whose interior points are off-axis.
    private static bool IsGood((double X, double Y)[] ordered, double tol)
    {
        var a = ordered[0];
        var b = ordered[1];
        double cx = 0.5 * (a.X + b.X);
        double cy = 0.5 * (a.Y + b.Y);
        double r  = 0.5 * Distance(a, b) * (1.0 + tol);
        double r2 = r * r;
        for (int i = 0; i < 4; i++)
        {
            double dx = ordered[i].X - cx;
            double dy = ordered[i].Y - cy;
            if (dx * dx + dy * dy > r2) return false;
        }
        return true;
    }

    // Hash = projections of C and D onto a basis aligned with the AB
    // direction, rotated by ±45° and normalised by |AB|. For oriented
    // hashes (matching mirror reflections), u1 and u2 are swapped when
    // the quad's chirality is "left-handed".
    private static double[] QuadHash((double X, double Y)[] q, bool oriented)
    {
        var a = q[0]; var b = q[1]; var c = q[2]; var d = q[3];

        double abx = b.X - a.X;
        double aby = b.Y - a.Y;
        double abLen = Math.Sqrt(abx * abx + aby * aby);

        // R(±π/4) applied to (B-A). sin(π/4) = cos(π/4) = √2 / 2.
        const double s = 0.70710678118654752440;
        double u1x =  s * abx + s * aby;
        double u1y = -s * abx + s * aby;
        double u2x =  s * abx - s * aby;
        double u2y =  s * abx + s * aby;

        if (oriented)
        {
            double bcx = b.X - c.X;
            double bcy = b.Y - c.Y;
            double cross = abx * bcy - aby * bcx;
            if (cross >= 0)
            {
                (u1x, u2x) = (u2x, u1x);
                (u1y, u2y) = (u2y, u1y);
            }
        }

        double u1ux = u1x / abLen, u1uy = u1y / abLen;
        double u2ux = u2x / abLen, u2uy = u2y / abLen;

        // (p - a) · unit_axis  → scalar projection; divide by |AB| again
        // to make it dimensionless.
        double Project((double X, double Y) p, double ux, double uy)
            => ((p.X - a.X) * ux + (p.Y - a.Y) * uy) / abLen;

        return new[]
        {
            Project(c, u1ux, u1uy),
            Project(d, u1ux, u1uy),
            Project(c, u2ux, u2uy),
            Project(d, u2ux, u2uy),
        };
    }

    private static double Distance((double X, double Y) a, (double X, double Y) b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
