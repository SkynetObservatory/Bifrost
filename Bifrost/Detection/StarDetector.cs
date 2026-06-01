namespace Bifrost.Detection;

/// <summary>
/// Detect stars by sigma-clipped thresholding followed by 8-connected
/// flood-fill labelling. Each connected region above
/// <c>thresholdSigma × std + median</c> becomes a flux-weighted
/// centroid; results are returned ordered by descending flux.
/// </summary>
internal static class StarDetector
{
    public static Star[] FindPeaks(double[,] data, double thresholdSigma)
    {
        int height = data.GetLength(0);
        int width  = data.GetLength(1);

        double median = NanMedian(data);
        double std    = NanStd(data);
        double thresh = thresholdSigma * std + median;

        var visited = new bool[height, width];
        var stars   = new List<Star>(capacity: 256);
        var queue   = new Queue<(int X, int Y)>();

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (visited[y, x]) continue;

                double v = data[y, x];
                if (double.IsNaN(v) || v <= thresh)
                {
                    visited[y, x] = true;
                    continue;
                }

                // BFS flood-fill the region above threshold, accumulating
                // weighted-centroid and total-flux statistics.
                queue.Clear();
                queue.Enqueue((x, y));
                visited[y, x] = true;

                double sumI  = 0.0;
                double sumXI = 0.0;
                double sumYI = 0.0;

                while (queue.Count > 0)
                {
                    var (cx, cy) = queue.Dequeue();
                    double pi = data[cy, cx];
                    sumI  += pi;
                    sumXI += cx * pi;
                    sumYI += cy * pi;

                    // 8-connected neighbours.
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int ny = cy + dy;
                        if ((uint)ny >= (uint)height) continue;

                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = cx + dx;
                            if ((uint)nx >= (uint)width) continue;
                            if (visited[ny, nx]) continue;

                            double np = data[ny, nx];
                            if (double.IsNaN(np) || np <= thresh)
                            {
                                visited[ny, nx] = true;
                                continue;
                            }
                            visited[ny, nx] = true;
                            queue.Enqueue((nx, ny));
                        }
                    }
                }

                if (sumI > 0)
                    stars.Add(new Star(sumXI / sumI, sumYI / sumI, sumI));
            }
        }

        var arr = stars.ToArray();
        Array.Sort(arr, (a, b) => b.Flux.CompareTo(a.Flux));
        return arr;
    }

    // Sort-based median, NaN-skipping. Adequate for one-shot detection;
    // could be swapped for quickselect if profiling demanded it.
    private static double NanMedian(double[,] data)
    {
        int h = data.GetLength(0);
        int w = data.GetLength(1);

        var buf = new double[h * w];
        int n = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double v = data[y, x];
                if (!double.IsNaN(v)) buf[n++] = v;
            }

        if (n == 0) return 0.0;
        Array.Sort(buf, 0, n);
        return (n % 2 == 1)
            ? buf[n / 2]
            : 0.5 * (buf[n / 2 - 1] + buf[n / 2]);
    }

    // Two-pass (mean, then variance) population standard deviation,
    // NaN-skipping. Numerically stable enough for image pixel values.
    private static double NanStd(double[,] data)
    {
        int h = data.GetLength(0);
        int w = data.GetLength(1);

        long count = 0;
        double mean = 0.0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double v = data[y, x];
                if (!double.IsNaN(v)) { mean += v; count++; }
            }
        if (count == 0) return 0.0;
        mean /= count;

        double sumSq = 0.0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double v = data[y, x];
                if (!double.IsNaN(v)) { double d = v - mean; sumSq += d * d; }
            }

        return Math.Sqrt(sumSq / count);
    }
}
