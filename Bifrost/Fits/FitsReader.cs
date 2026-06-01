using System.Buffers.Binary;
using System.Text;

namespace Bifrost.Fits;

/// <summary>
/// Minimal FITS reader: parses the header of a single HDU and the
/// associated 2D image data into a <c>double[,]</c>. Supports
/// BITPIX values 8 / 16 / 32 / 64 / -32 / -64 with big-endian byte
/// order (the FITS standard) and applies BZERO/BSCALE when present.
/// </summary>
internal static class FitsReader
{
    private const int BlockSize  = 2880;
    private const int RecordSize = 80;

    public static (FitsHeader Header, double[,] Data) Read(string path, int hduIndex)
    {
        using var fs = File.OpenRead(path);

        FitsHeader? header = null;
        double[,]? data = null;

        for (int i = 0; i <= hduIndex; i++)
        {
            header = ReadHeader(fs);
            int naxis = header.GetInt("NAXIS");

            long dataBytes;
            if (naxis == 0)
            {
                dataBytes = 0;
            }
            else
            {
                int bitpix = header.GetInt("BITPIX");
                long pixels = 1;
                for (int a = 1; a <= naxis; a++)
                    pixels *= header.GetInt($"NAXIS{a}");
                dataBytes = pixels * (Math.Abs(bitpix) / 8);
            }

            if (i == hduIndex)
            {
                if (naxis == 0)
                    throw new InvalidOperationException(
                        $"HDU {hduIndex} contains no image data (NAXIS=0).");
                data = ReadImage(fs, header, dataBytes);
                break;
            }

            // Skip data for HDUs before the one we want; FITS pads each
            // block to a 2880-byte boundary.
            long padded = ((dataBytes + BlockSize - 1) / BlockSize) * BlockSize;
            fs.Seek(padded, SeekOrigin.Current);
        }

        return (header!, data!);
    }

    // Headers are a sequence of 2880-byte blocks of 36 × 80-character
    // ASCII records, terminated by the END keyword.
    private static FitsHeader ReadHeader(Stream fs)
    {
        var records = new List<HeaderRecord>();
        var block = new byte[BlockSize];
        bool endSeen = false;

        while (!endSeen)
        {
            ReadExactly(fs, block);
            for (int r = 0; r < BlockSize / RecordSize; r++)
            {
                string line = Encoding.ASCII.GetString(block, r * RecordSize, RecordSize);
                if (line.StartsWith("END", StringComparison.Ordinal) &&
                    (line.Length == 3 || string.IsNullOrWhiteSpace(line.Substring(3))))
                {
                    endSeen = true;
                    break;
                }
                if (string.IsNullOrWhiteSpace(line)) continue;
                ParseRecord(line, records);
            }
        }

        return new FitsHeader(records);
    }

    private static void ParseRecord(string line, List<HeaderRecord> records)
    {
        if (line.Length < 8) return;

        string key = line.Substring(0, 8).TrimEnd();
        if (key.Length == 0) return;

        // Value indicator is "= " in columns 9-10. Without it, the line is
        // a commentary keyword (COMMENT, HISTORY, blank, etc.).
        if (line.Length < 10 || line[8] != '=' || line[9] != ' ')
        {
            string commentText = line.Length > 8 ? line.Substring(8).TrimEnd() : "";
            records.Add(new HeaderRecord(key, null, commentText));
            return;
        }

        string rest = line.Substring(10);
        int commentSlash = FindCommentSlash(rest);
        string valuePart = (commentSlash >= 0 ? rest.Substring(0, commentSlash) : rest).Trim();
        string? comment = commentSlash >= 0 ? rest.Substring(commentSlash + 1).Trim() : null;

        string? value;
        if (valuePart.Length == 0)
        {
            value = null;
        }
        else if (valuePart[0] == '\'')
        {
            // FITS string literal — embedded single quotes are doubled.
            int end = valuePart.LastIndexOf('\'');
            value = end > 0
                ? valuePart.Substring(1, end - 1).Replace("''", "'").TrimEnd()
                : valuePart.Substring(1);
        }
        else
        {
            value = valuePart; // numeric or T/F, parsed on demand by the typed accessors
        }

        records.Add(new HeaderRecord(key, value, comment));
    }

    // The "/" inside a string literal does not start a comment.
    private static int FindCommentSlash(string s)
    {
        bool inString = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\'') inString = !inString;
            else if (c == '/' && !inString) return i;
        }
        return -1;
    }

    private static double[,] ReadImage(Stream fs, FitsHeader header, long dataBytes)
    {
        int naxis = header.GetInt("NAXIS");
        if (naxis != 2)
            throw new NotSupportedException(
                $"Only 2D image HDUs are supported (got NAXIS={naxis}).");

        int width  = header.GetInt("NAXIS1");
        int height = header.GetInt("NAXIS2");
        int bitpix = header.GetInt("BITPIX");

        double bzero  = header.TryGetDouble("BZERO",  out var z) ? z : 0.0;
        double bscale = header.TryGetDouble("BSCALE", out var s) ? s : 1.0;

        if (dataBytes > int.MaxValue)
            throw new NotSupportedException(
                $"Image too large for the current reader ({dataBytes} bytes).");

        var raw = new byte[(int)dataBytes];
        ReadExactly(fs, raw);

        var img = new double[height, width];
        int bpp = Math.Abs(bitpix) / 8;
        Span<byte> span = raw;
        int idx = 0;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double v = bitpix switch
                {
                    8   => raw[idx],
                    16  => BinaryPrimitives.ReadInt16BigEndian(span.Slice(idx, 2)),
                    32  => BinaryPrimitives.ReadInt32BigEndian(span.Slice(idx, 4)),
                    64  => BinaryPrimitives.ReadInt64BigEndian(span.Slice(idx, 8)),
                    -32 => BinaryPrimitives.ReadSingleBigEndian(span.Slice(idx, 4)),
                    -64 => BinaryPrimitives.ReadDoubleBigEndian(span.Slice(idx, 8)),
                    _   => throw new NotSupportedException($"Unsupported BITPIX={bitpix}"),
                };
                img[y, x] = bzero + bscale * v;
                idx += bpp;
            }
        }

        // Consume trailing padding so the stream sits at the next HDU.
        long padding = (BlockSize - (dataBytes % BlockSize)) % BlockSize;
        if (padding > 0) fs.Seek(padding, SeekOrigin.Current);

        return img;
    }

    private static void ReadExactly(Stream s, byte[] buf)
    {
        int total = 0;
        while (total < buf.Length)
        {
            int n = s.Read(buf, total, buf.Length - total);
            if (n == 0)
                throw new EndOfStreamException("Unexpected end of FITS file.");
            total += n;
        }
    }
}
