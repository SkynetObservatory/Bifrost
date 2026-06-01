namespace BifrostCli;

/// <summary>Single JSON payload written to stdout / output file.</summary>
internal sealed class CliResult
{
    public bool        Success         { get; set; }
    public string?     Error           { get; set; }
    public string?     InputPath       { get; set; }
    public string      Mode            { get; set; } = "";
    public DateTime    StartedUtc      { get; set; }
    public long        TotalElapsedMs  { get; set; }
    public ImageInfo?  Image           { get; set; }
    public DetectionInfo? Detection    { get; set; }
    public GaiaInfo?   Gaia            { get; set; }
    public SolveInfo?  Solve           { get; set; }
    public TimingsInfo Timings         { get; set; } = new();
}

internal sealed class ImageInfo
{
    public int     Width             { get; set; }
    public int     Height            { get; set; }
    public double  HeaderRaDeg       { get; set; }
    public double  HeaderDecDeg      { get; set; }
    public double? FocalLengthMm     { get; set; }
    public double? PixelSizeMicrons  { get; set; }
    public double  PixelScaleArcsec  { get; set; }
    public double  FieldOfViewDeg    { get; set; }
}

internal sealed class DetectionInfo
{
    public int       Count     { get; set; }
    public StarInfo? Brightest { get; set; }
}

internal sealed class StarInfo
{
    public double X    { get; set; }
    public double Y    { get; set; }
    public double Flux { get; set; }
}

internal sealed class GaiaInfo
{
    public int     QueriedCount    { get; set; }
    public int     SparsifiedCount { get; set; }
    public int     UsedCount       { get; set; }
    public double  CenterRaDeg     { get; set; }
    public double  CenterDecDeg    { get; set; }
    public double  RadiusDeg       { get; set; }
    public string  Source          { get; set; } = "local";  // "local" or "online"
}

internal sealed class SolveInfo
{
    public bool      Success         { get; set; }
    public int       InitialMatches  { get; set; }
    public int       FinalMatches    { get; set; }
    public WcsInfo?  Wcs             { get; set; }
    public GridInfo? Grid            { get; set; }   // populated only in grid mode
}

internal sealed class WcsInfo
{
    public double   Crval1            { get; set; }
    public double   Crval2            { get; set; }
    public double   Crpix1            { get; set; }
    public double   Crpix2            { get; set; }
    public double   Cd1_1             { get; set; }
    public double   Cd1_2             { get; set; }
    public double   Cd2_1             { get; set; }
    public double   Cd2_2             { get; set; }
    public double   PixelScaleArcsec  { get; set; }
    public string   Ctype1            { get; set; } = "RA---TAN";
    public string   Ctype2            { get; set; } = "DEC--TAN";
    public string   Radesys           { get; set; } = "ICRS";
    public SkyAt?   ImageCenter       { get; set; }
}

internal sealed class SkyAt
{
    public double X      { get; set; }
    public double Y      { get; set; }
    public double RaDeg  { get; set; }
    public double DecDeg { get; set; }
}

internal sealed class GridInfo
{
    public double CenterRaDeg   { get; set; }
    public double CenterDecDeg  { get; set; }
    public int    CellsTried    { get; set; }
    public int    CellsTotal    { get; set; }
}

internal sealed class TimingsInfo
{
    public long LoadMs        { get; set; }
    public long DetectMs      { get; set; }
    public long GaiaQueryMs   { get; set; }
    public long SparsifyMs    { get; set; }
    public long SolveMs       { get; set; }
}
