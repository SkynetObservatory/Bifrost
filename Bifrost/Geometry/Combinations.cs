namespace Bifrost.Geometry;

/// <summary>
/// C(n, k) index combinations in lexicographic order.
/// </summary>
internal static class Combinations
{
    public static IEnumerable<int[]> Indices(int n, int k)
    {
        if (k < 0 || k > n) yield break;

        var ind = new int[k];
        for (int i = 0; i < k; i++) ind[i] = i;
        yield return (int[])ind.Clone();

        while (true)
        {
            // Walk from the right to find the first index that can still grow.
            int i;
            for (i = k - 1; i >= 0 && ind[i] == i + n - k; i--) { }
            if (i < 0) yield break;

            ind[i]++;
            for (int j = i + 1; j < k; j++) ind[j] = ind[j - 1] + 1;
            yield return (int[])ind.Clone();
        }
    }

    public static long Count(int n, int k)
    {
        if (k < 0 || k > n) return 0;
        if (k == 0 || k == n) return 1;
        if (k > n - k) k = n - k;
        long r = 1;
        for (int i = 0; i < k; i++) r = r * (n - i) / (i + 1);
        return r;
    }
}
