using Bifrost.Geometry;

namespace Bifrost.Matching;

/// <summary>
/// 3-point asterism hashing. For every C(N, 3) triple:
///
/// <list type="number">
///   <item><c>OrderByCentroid</c>: vertices are sorted by ascending
///     distance from the centroid (canonical order).</item>
///   <item>Interior angles are computed via the law of cosines.</item>
///   <item>Triangles with any angle below <c>minAngleRad</c> (default 30°)
///     are discarded as too elongated to discriminate reliably.</item>
///   <item>The hash is the two smallest angles, ascending — a 2-D
///     descriptor (cheaper to match than the 4-D quad descriptor).</item>
/// </list>
/// </summary>
internal static class Triangles
{
    private static readonly double DefaultMinAngleRad = 30.0 * Math.PI / 180.0;

    public sealed record Result(double[][] Hashes, (double X, double Y)[][] Asterisms);

    public static Result ComputeHashes((double X, double Y)[] points,
                                       double minAngleRad = double.NaN)
    {
        if (double.IsNaN(minAngleRad)) minAngleRad = DefaultMinAngleRad;

        int n = points.Length;
        if (n < 3) return new Result(Array.Empty<double[]>(), Array.Empty<(double, double)[]>());

        var keptHashes    = new List<double[]>(capacity: 128);
        var keptAsterisms = new List<(double, double)[]>(capacity: 128);

        foreach (var idx in Combinations.Indices(n, 3))
        {
            var t = new[]
            {
                points[idx[0]], points[idx[1]], points[idx[2]],
            };
            var ordered = OrderByCentroid(t);

            // Edge lengths labelled to match the angle opposite each edge:
            //   c = |P0 P1|, a = |P1 P2|, b = |P2 P0|.
            var v1x = ordered[1].X - ordered[0].X; var v1y = ordered[1].Y - ordered[0].Y;
            var v2x = ordered[2].X - ordered[1].X; var v2y = ordered[2].Y - ordered[1].Y;
            var v3x = ordered[0].X - ordered[2].X; var v3y = ordered[0].Y - ordered[2].Y;

            double c = Math.Sqrt(v1x * v1x + v1y * v1y);
            double a = Math.Sqrt(v2x * v2x + v2y * v2y);
            double b = Math.Sqrt(v3x * v3x + v3y * v3y);

            double angleA = Math.Acos(Clamp((b * b + c * c - a * a) / (2 * b * c)));
            double angleB = Math.Acos(Clamp((c * c + a * a - b * b) / (2 * c * a)));
            double angleC = Math.Acos(Clamp((a * a + b * b - c * c) / (2 * a * b)));

            // Skip skinny triangles — their hashes cluster near the corners
            // of the angle space and match poorly.
            if (Math.Abs(angleA) <= minAngleRad ||
                Math.Abs(angleB) <= minAngleRad ||
                Math.Abs(angleC) <= minAngleRad) continue;

            // Hash = two smallest angles, ascending.
            double a0 = angleA, a1 = angleB, a2 = angleC;
            if (a0 > a1) (a0, a1) = (a1, a0);
            if (a1 > a2) (a1, a2) = (a2, a1);
            if (a0 > a1) (a0, a1) = (a1, a0);

            keptHashes.Add(new[] { a0, a1 });
            keptAsterisms.Add(ordered);
        }

        return new Result(keptHashes.ToArray(), keptAsterisms.ToArray());
    }

    private static (double X, double Y)[] OrderByCentroid((double X, double Y)[] t)
    {
        double cx = (t[0].X + t[1].X + t[2].X) / 3.0;
        double cy = (t[0].Y + t[1].Y + t[2].Y) / 3.0;

        var idx = new[] { 0, 1, 2 };
        var d2 = new double[3];
        for (int i = 0; i < 3; i++)
        {
            double dx = t[i].X - cx;
            double dy = t[i].Y - cy;
            d2[i] = dx * dx + dy * dy;
        }
        Array.Sort(idx, (a, b) => d2[a].CompareTo(d2[b]));
        return new[] { t[idx[0]], t[idx[1]], t[idx[2]] };
    }

    private static double Clamp(double v) => v < -1.0 ? -1.0 : (v > 1.0 ? 1.0 : v);
}
