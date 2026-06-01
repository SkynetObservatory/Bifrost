using System.Text;
using System.Text.RegularExpressions;

namespace Bifrost.Gaia;

/// <summary>
/// Minimal reader for the NumPy <c>.npy</c> binary array format. Just
/// enough to parse the header (shape, dtype, data offset) so the cache
/// file can be memory-mapped, and to bulk-load a 1D int64 array for the
/// HEALPix offset table.
/// </summary>
internal static class NpyReader
{
    private static readonly byte[] Magic = { 0x93, (byte)'N', (byte)'U', (byte)'M', (byte)'P', (byte)'Y' };

    internal sealed record Info(long DataOffset, long[] Shape, string DescrText, bool FortranOrder);

    public static Info ReadHeader(string path)
    {
        using var fs = File.OpenRead(path);
        return ReadHeader(fs);
    }

    public static Info ReadHeader(Stream s)
    {
        Span<byte> magicBuf = stackalloc byte[6];
        s.ReadExactly(magicBuf);
        if (!magicBuf.SequenceEqual(Magic))
            throw new InvalidDataException("Not a NumPy .npy file (bad magic).");

        int major = s.ReadByte();
        int minor = s.ReadByte();
        if (major < 0 || minor < 0) throw new EndOfStreamException();

        // Header length is little-endian, 2 bytes in v1.x and 4 bytes in v2+.
        int headerLen;
        if (major == 1)
        {
            Span<byte> lenBuf = stackalloc byte[2];
            s.ReadExactly(lenBuf);
            headerLen = lenBuf[0] | (lenBuf[1] << 8);
        }
        else
        {
            Span<byte> lenBuf = stackalloc byte[4];
            s.ReadExactly(lenBuf);
            headerLen = lenBuf[0] | (lenBuf[1] << 8) | (lenBuf[2] << 16) | (lenBuf[3] << 24);
        }

        var headerBytes = new byte[headerLen];
        s.ReadExactly(headerBytes);
        string header = Encoding.ASCII.GetString(headerBytes).TrimEnd();

        long[] shape = ParseShape(header);
        string descr = ParseDescr(header);
        bool fortran = ParseFortranOrder(header);

        return new Info(s.Position, shape, descr, fortran);
    }

    /// <summary>Read a 1D little-endian int64 array fully into memory.</summary>
    public static long[] ReadInt64Array(string path)
    {
        using var fs = File.OpenRead(path);
        var info = ReadHeader(fs);
        if (info.Shape.Length != 1)
            throw new InvalidDataException("Expected a 1D array.");

        long n = info.Shape[0];
        if (n > int.MaxValue)
            throw new NotSupportedException("Array too large to read in one shot.");

        var bytes = new byte[n * 8];
        fs.ReadExactly(bytes);
        var arr = new long[n];
        // On a little-endian host this is a straight memcpy.
        Buffer.BlockCopy(bytes, 0, arr, 0, bytes.Length);
        return arr;
    }

    // The .npy header is a Python-dict literal; the keys we care about
    // are 'shape', 'descr', and 'fortran_order'. Lightweight regex
    // extraction is enough since we don't need general-purpose parsing.
    private static long[] ParseShape(string header)
    {
        var m = Regex.Match(header, @"'shape'\s*:\s*\(([^)]*)\)");
        if (!m.Success) throw new InvalidDataException("Missing 'shape' in .npy header.");
        return m.Groups[1].Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => long.Parse(t, System.Globalization.CultureInfo.InvariantCulture))
            .ToArray();
    }

    private static string ParseDescr(string header)
    {
        var m = Regex.Match(header, @"'descr'\s*:\s*(.+?),\s*'fortran_order'", RegexOptions.Singleline);
        if (!m.Success) throw new InvalidDataException("Missing 'descr' in .npy header.");
        return m.Groups[1].Value.Trim();
    }

    private static bool ParseFortranOrder(string header)
    {
        var m = Regex.Match(header, @"'fortran_order'\s*:\s*(True|False)");
        return m.Success && m.Groups[1].Value == "True";
    }
}
