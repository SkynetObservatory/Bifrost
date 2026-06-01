using System.IO.MemoryMappedFiles;

namespace Bifrost.Gaia;

/// <summary>
/// Memory-mapped reader for the HEALPix-indexed Gaia DR3 cache produced
/// by the cache-builder script:
///
///   gaia_dr3_g15.bif    structured array sorted by HEALPix pixel,
///                       dtype = [('ra','&lt;f4'),('dec','&lt;f4'),
///                                ('gmag','&lt;f4')] — 12 bytes / row
///   healpix_index.bif   int64[Npix+1] cumulative row offsets
///
/// The .bif files use the standard NumPy <c>.npy</c> binary format
/// internally; only the suffix differs from the NumPy default.
///
/// The data file is memory-mapped read-only so RAM stays low even with
/// a multi-hundred-megabyte catalog.
/// </summary>
internal sealed class GaiaCatalog : IDisposable
{
    private const int RowSize         = 12;
    private const int FieldOffsetRa   = 0;
    private const int FieldOffsetDec  = 4;
    private const int FieldOffsetGmag = 8;

    private readonly MemoryMappedFile          _mmf;
    private readonly MemoryMappedViewAccessor  _accessor;
    private readonly long[]                    _index;
    private readonly long                      _dataOffset;
    private readonly long                      _rowCount;
    private readonly HealPix                   _hp;

    public int RowCount => (int)_rowCount;
    public int Nside    => _hp.Nside;

    public GaiaCatalog(string cacheDir, int nside = 64)
    {
        string dataPath  = Path.Combine(cacheDir, "gaia_dr3_g15.bif");
        string indexPath = Path.Combine(cacheDir, "healpix_index.bif");

        if (!File.Exists(dataPath))
            throw new FileNotFoundException(
                $"Gaia data cache not found at {dataPath}. Run build_gaia_cache.py first.", dataPath);
        if (!File.Exists(indexPath))
            throw new FileNotFoundException(
                $"Gaia healpix index not found at {indexPath}.", indexPath);

        var info = NpyReader.ReadHeader(dataPath);
        _dataOffset = info.DataOffset;
        _rowCount   = info.Shape[0];

        _mmf      = MemoryMappedFile.CreateFromFile(
                       dataPath, FileMode.Open, mapName: null,
                       capacity: 0, MemoryMappedFileAccess.Read);
        _accessor = _mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);

        _index = NpyReader.ReadInt64Array(indexPath);
        _hp    = new HealPix(nside);

        if (_index.Length != _hp.Npix + 1)
            throw new InvalidDataException(
                $"healpix_index has {_index.Length} entries; expected {_hp.Npix + 1} for NSIDE={nside}.");
    }

    /// <summary>
    /// Cone search around (<paramref name="centerRaDeg"/>,
    /// <paramref name="centerDecDeg"/>). Returns up to
    /// <paramref name="limit"/> sources within
    /// <paramref name="radiusDeg"/>, sorted ascending by G magnitude.
    /// </summary>
    public GaiaStar[] Query(double centerRaDeg, double centerDecDeg, double radiusDeg, int limit)
    {
        // Step 1: HEALPix shortlist of candidate pixels.
        int[] pixels = _hp.ConeSearch(centerRaDeg, centerDecDeg, radiusDeg);

        // Step 2: exact-cone test on the rows in those pixels.
        // Compare via dot-product of unit vectors; cheaper than
        // recomputing angular distance per row.
        double raRad  = centerRaDeg  * Math.PI / 180.0;
        double decRad = centerDecDeg * Math.PI / 180.0;
        double cosD = Math.Cos(decRad);
        double cx = cosD * Math.Cos(raRad);
        double cy = cosD * Math.Sin(raRad);
        double cz = Math.Sin(decRad);
        double cosRadius = Math.Cos(radiusDeg * Math.PI / 180.0);

        var stars = new List<GaiaStar>(256);

        foreach (int p in pixels)
        {
            long rowStart = _index[p];
            long rowEnd   = _index[p + 1];
            for (long row = rowStart; row < rowEnd; row++)
            {
                long off = _dataOffset + row * RowSize;
                double ra  = _accessor.ReadSingle(off + FieldOffsetRa);
                double dec = _accessor.ReadSingle(off + FieldOffsetDec);

                double dRaRad  = ra  * Math.PI / 180.0;
                double dDecRad = dec * Math.PI / 180.0;
                double cD2 = Math.Cos(dDecRad);
                double vx = cD2 * Math.Cos(dRaRad);
                double vy = cD2 * Math.Sin(dRaRad);
                double vz = Math.Sin(dDecRad);
                double dot = cx * vx + cy * vy + cz * vz;
                if (dot < cosRadius) continue;

                float gmag = _accessor.ReadSingle(off + FieldOffsetGmag);
                stars.Add(new GaiaStar(ra, dec, gmag));
            }
        }

        stars.Sort((a, b) => a.GMag.CompareTo(b.GMag));
        if (stars.Count > limit) stars.RemoveRange(limit, stars.Count - limit);
        return stars.ToArray();
    }

    public void Dispose()
    {
        _accessor.Dispose();
        _mmf.Dispose();
    }
}
