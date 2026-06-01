using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace BifrostDemo;

public partial class Form1 : Form
{
    private readonly Settings _settings = Settings.Load();
    private readonly Bifrost.Bifrost _bifrost = new();
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public Form1()
    {
        InitializeComponent();

        // Resolve the Gaia cache folder: saved setting > walk-up from
        // the running binary (dev convenience) > library default.
        string initialPath = _settings.GaiaCachePath ?? FindCacheByWalkUp() ?? string.Empty;
        if (!string.IsNullOrEmpty(initialPath))
        {
            _bifrost.gaia_local_path = initialPath;
        }
        gaiaCacheTextBox.Text = initialPath;
        gaiaCacheTextBox.TextChanged += GaiaCacheTextBox_TextChanged;
    }

    // Walk up from the running binary looking for either the current
    // ("_gaiaCache") or legacy ("_gaia/cache") layout. Used only as a
    // first-run fallback when no path is saved yet.
    private static string? FindCacheByWalkUp()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            foreach (var rel in new[] { "_gaiaCache", Path.Combine("_gaia", "cache") })
            {
                string candidate = Path.Combine(dir.FullName, rel);
                if (Directory.Exists(candidate)) return candidate;
            }
            dir = dir.Parent;
        }
        return null;
    }

    // Browse button for the Gaia cache row.
    private void gaiaCacheBrowseButton_Click(object? sender, EventArgs e)
    {
        if (!string.IsNullOrEmpty(gaiaCacheTextBox.Text) && Directory.Exists(gaiaCacheTextBox.Text))
            gaiaCacheFolderDialog.SelectedPath = gaiaCacheTextBox.Text;

        if (gaiaCacheFolderDialog.ShowDialog(this) == DialogResult.OK)
        {
            // Setting Text triggers GaiaCacheTextBox_TextChanged, which
            // persists the value and updates the Bifrost instance.
            gaiaCacheTextBox.Text = gaiaCacheFolderDialog.SelectedPath;
        }
    }

    private void GaiaCacheTextBox_TextChanged(object? sender, EventArgs e)
    {
        string path = gaiaCacheTextBox.Text;
        _settings.GaiaCachePath = path;
        _settings.Save();
        _bifrost.gaia_local_path = path;
    }

    // Apply the system dark-mode chrome to the form's title bar on
    // Windows 10 1903+ / Windows 11. Silently ignored on older builds.
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TryEnableDarkTitleBar(Handle);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private static void TryEnableDarkTitleBar(IntPtr hwnd)
    {
        // DWMWA_USE_IMMERSIVE_DARK_MODE = 20 on newer builds, 19 on older.
        int useImmersiveDarkMode = 1;
        try
        {
            if (DwmSetWindowAttribute(hwnd, 20, ref useImmersiveDarkMode, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref useImmersiveDarkMode, sizeof(int));
        }
        catch
        {
            // dwmapi unavailable — silently fall through.
        }
    }

    // -----------------------------------------------------------------
    // Top-level pipeline: file picker → load → detect → Gaia → asterisms
    // → header solve → grid solve, with each step timed and reported.
    // -----------------------------------------------------------------
    private async void browseButton_Click(object? sender, EventArgs e)
    {
        if (openFileDialog.ShowDialog(this) != DialogResult.OK) return;

        string path = openFileDialog.FileName;
        inputTextBox.Text = path;
        infoLabel.Text = $"Selected: {Path.GetFileName(path)}";
        Log($"selected {path}");

        ResetMetrics();
        browseButton.Enabled = false;

        try
        {
            UseWaitCursor = true;

            var sw = Stopwatch.StartNew();
            _bifrost.LoadFits(path);
            sw.Stop();
            Log($"loaded {_bifrost.Width}×{_bifrost.Height} in {sw.ElapsedMilliseconds} ms");
            UpdateFitsMetrics();

            sw.Restart();
            var stars = _bifrost.DetectStars();
            sw.Stop();
            Log($"detected {stars.Length} stars in {sw.ElapsedMilliseconds} ms");
            UpdateDetectionMetrics(stars);

            // Captured across both solve paths so the summary row can
            // report timings even if one of the two paths fails.
            long directSolveMs = -1;
            long gridSolveMs   = -1;
            bool foundSolution = false;

            try
            {
                sw.Restart();
                var gaia = _bifrost.QueryGaiaForLoadedImage();
                sw.Stop();
                Log($"queried gaia: {gaia.Length} stars in 1.2 × FOV ({sw.ElapsedMilliseconds} ms)");

                sw.Restart();
                var sparse = Bifrost.Bifrost.Sparsify(gaia, 0.01);
                sw.Stop();
                Log($"sparsified: {sparse.Length} (0.01° spacing, {sw.ElapsedMilliseconds} ms)");

                UpdateGaiaMetrics(gaia, sparse);

                sw.Restart();
                UpdateAsterismMetrics(stars, sparse);
                sw.Stop();
                Log($"computed asterism hashes in {sw.ElapsedMilliseconds} ms");

                // Direct solve at the header pointing.
                sw.Restart();
                var solved = _bifrost.Solve(tolerance: 10.0);
                sw.Stop();
                directSolveMs = sw.ElapsedMilliseconds;
                if (solved == null)
                {
                    Log($"WCS solve FAILED ({directSolveMs} ms)");
                    SetValue(val_WcsMatches, "no solution");
                    SetValue(val_WcsCenter,  "—");
                    SetValue(val_WcsCenterPix, "—");
                    SetValue(val_WcsScale,   "—");
                    SetValue(val_WcsAtImageCtr, "—");
                }
                else
                {
                    foundSolution = true;
                    Log($"WCS solved: {solved.FinalMatches} matched stars ({directSolveMs} ms)");
                    UpdateWcsMetrics(solved);
                }

                // Grid solve runs on a background thread so the UI stays
                // responsive; per-cell progress is marshalled back to the
                // log via Progress<T>.
                Log("starting grid solve...");
                var progress = new Progress<(int Tried, int Total, int BestMatches)>(p =>
                    Log($"grid {p.Tried}/{p.Total} (best so far: {p.BestMatches})"));

                sw.Restart();
                var grid = await Task.Run(() =>
                    _bifrost.SolveGrid(
                        searchRadiusDeg: 2.0,
                        tolerance: 10.0,
                        minMatch: 0.5,
                        progress: progress));
                sw.Stop();
                gridSolveMs = sw.ElapsedMilliseconds;

                if (grid == null)
                {
                    Log($"SolveGrid FAILED ({gridSolveMs} ms)");
                    SetValue(val_GridCells, "no solution");
                    SetValue(val_GridWinner, "—");
                    SetValue(val_GridMatches, "—");
                    SetValue(val_GridAtImageCtr, "—");
                }
                else
                {
                    foundSolution = true;
                    Log($"SolveGrid won at cell {grid.CellsTried}/{grid.CellsTotal}, " +
                        $"{grid.Result.FinalMatches} matches ({gridSolveMs} ms)");
                    UpdateGridMetrics(grid);
                }
            }
            catch (FileNotFoundException fnf)
            {
                Log($"gaia cache not found: {fnf.Message}");
                SetValue(val_GaiaStars, "(cache missing)");
                SetValue(val_GaiaSparsified, "(cache missing)");
            }

            UpdateSummary(foundSolution, directSolveMs, gridSolveMs);
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            UseWaitCursor = false;
            browseButton.Enabled = true;
        }
    }

    // -----------------------------------------------------------------
    // Per-step dashboard updates
    // -----------------------------------------------------------------

    private void UpdateFitsMetrics()
    {
        SetValue(val_Dimensions,  $"{_bifrost.Width} × {_bifrost.Height}");
        SetValue(val_Ra,          FormatDouble(_bifrost.Ra,  6));
        SetValue(val_Dec,         FormatDouble(_bifrost.Dec, 6));
        SetValue(val_FocalLength, _bifrost.FocalLengthMm?.ToString("F2", Inv) ?? "—");
        SetValue(val_PixelSize,   _bifrost.PixelSizeMicrons?.ToString("F2", Inv) ?? "—");
        SetValue(val_PixelScale,  FormatDouble(_bifrost.PixelScaleArcsec, 4));
        SetValue(val_Fov,         FormatDouble(_bifrost.FieldOfViewDeg,   4));
    }

    private void UpdateDetectionMetrics(Bifrost.Star[] stars)
    {
        SetValue(val_DetectedStars, stars.Length.ToString(Inv));
        if (stars.Length > 0)
        {
            var b = stars[0];
            SetValue(val_BrightestStar,
                $"x={b.X.ToString("F4", Inv)}  y={b.Y.ToString("F4", Inv)}  flux={b.Flux.ToString("G6", Inv)}");
        }
    }

    private void UpdateGaiaMetrics(Bifrost.GaiaStar[] gaia, Bifrost.GaiaStar[] sparse)
    {
        SetValue(val_GaiaStars,      gaia.Length.ToString(Inv));
        SetValue(val_GaiaSparsified, sparse.Length.ToString(Inv));
    }

    private void UpdateWcsMetrics(Bifrost.Bifrost.SolveResult result)
    {
        var w = result.Wcs;
        SetValue(val_WcsMatches,
            $"{result.InitialMatches} → {result.FinalMatches}");
        SetValue(val_WcsCenter,
            $"{w.Crval1.ToString("F6", Inv)}, {w.Crval2.ToString("F6", Inv)}");
        SetValue(val_WcsCenterPix,
            $"{w.Crpix1.ToString("F2", Inv)}, {w.Crpix2.ToString("F2", Inv)}");
        SetValue(val_WcsScale, w.PixelScaleArcsec.ToString("F4", Inv));

        double cx = _bifrost.Width  / 2.0;
        double cy = _bifrost.Height / 2.0;
        var (ra, dec) = w.PixelToWorld(cx, cy);
        SetValue(val_WcsAtImageCtr,
            $"({cx:F1}, {cy:F1}) → {ra.ToString("F6", Inv)}, {dec.ToString("F6", Inv)}");
    }

    // Multi-line "Result" row at the bottom of the metrics panel.
    private void UpdateSummary(bool found, long directMs, long gridMs)
    {
        string headline = found ? "Solution Found" : "Solution Not Found";
        string FormatMs(long ms) => ms >= 0 ? $"{ms} ms" : "—";
        SetValue(val_Summary,
            $"{headline}{Environment.NewLine}" +
            $"Direct Solve: {FormatMs(directMs)}{Environment.NewLine}" +
            $"Grid Solve: {FormatMs(gridMs)}");
    }

    private void UpdateGridMetrics(Bifrost.Bifrost.GridSolveResult grid)
    {
        SetValue(val_GridCells,
            $"{grid.CellsTried} / {grid.CellsTotal}");
        SetValue(val_GridWinner,
            $"{grid.CenterRa.ToString("F4", Inv)}, {grid.CenterDec.ToString("F4", Inv)}");
        SetValue(val_GridMatches,
            $"{grid.Result.InitialMatches} → {grid.Result.FinalMatches}");

        double cx = _bifrost.Width  / 2.0;
        double cy = _bifrost.Height / 2.0;
        var (ra, dec) = grid.Result.Wcs.PixelToWorld(cx, cy);
        SetValue(val_GridAtImageCtr,
            $"({cx:F1}, {cy:F1}) → {ra.ToString("F6", Inv)}, {dec.ToString("F6", Inv)}");
    }

    // Asterism counts and matching-hash pair counts are diagnostic only.
    // The internal Quads.ComputeHashes type is reached via reflection
    // because the library doesn't expose asterism enumeration publicly.
    private void UpdateAsterismMetrics(Bifrost.Star[] stars, Bifrost.GaiaStar[] sparseGaia)
    {
        var pixelPts = stars.Take(20).Select(s => (s.X, s.Y)).ToArray();
        var gaiaPts  = sparseGaia.Take(30).Select(g => (g.Ra, g.Dec)).ToArray();

        var quadsType = typeof(Bifrost.Bifrost).Assembly.GetType("Bifrost.Matching.Quads")!;
        var compute   = quadsType.GetMethod("ComputeHashes")!;

        var pxResult = compute.Invoke(null, new object[] { pixelPts, 0.01, true })!;
        var gxResult = compute.Invoke(null, new object[] { gaiaPts,  0.01, true })!;
        var pxHashes = (double[][])pxResult.GetType().GetProperty("Hashes")!.GetValue(pxResult)!;
        var gxHashes = (double[][])gxResult.GetType().GetProperty("Hashes")!.GetValue(gxResult)!;

        SetValue(val_PixelQuads, pxHashes.Length.ToString(Inv));
        SetValue(val_GaiaQuads,  gxHashes.Length.ToString(Inv));

        const double tol = 0.1;
        double tol2 = tol * tol;
        int pairs = 0;
        for (int i = 0; i < pxHashes.Length; i++)
        {
            for (int j = 0; j < gxHashes.Length; j++)
            {
                double s = 0;
                for (int k = 0; k < 4; k++)
                {
                    double d = pxHashes[i][k] - gxHashes[j][k];
                    s += d * d;
                    if (s > tol2) break;
                }
                if (s <= tol2) pairs++;
            }
        }
        SetValue(val_HashPairs, pairs.ToString(Inv));
    }

    // -----------------------------------------------------------------
    // Display helpers
    // -----------------------------------------------------------------

    private void ResetMetrics()
    {
        foreach (var lbl in new[]
        {
            val_Dimensions, val_Ra, val_Dec, val_FocalLength, val_PixelSize,
            val_PixelScale, val_Fov, val_DetectedStars, val_BrightestStar,
            val_GaiaStars, val_GaiaSparsified,
            val_PixelQuads, val_GaiaQuads, val_HashPairs,
            val_WcsMatches, val_WcsCenter, val_WcsCenterPix, val_WcsScale, val_WcsAtImageCtr,
            val_GridCells, val_GridWinner, val_GridMatches, val_GridAtImageCtr,
            val_Summary,
        })
        {
            lbl.Text = "—";
            lbl.ForeColor = Theme.TextSecondary;
        }
    }

    private static void SetValue(Label lbl, string text)
    {
        lbl.Text = text;
        lbl.ForeColor = Theme.Accent;
    }

    private static string FormatDouble(double v, int decimals)
        => double.IsNaN(v) ? "—" : v.ToString("F" + decimals, Inv);

    private void Log(string msg)
        => outputTextBox.AppendText($"{DateTime.Now:HH:mm:ss}  {msg}{Environment.NewLine}");
}
