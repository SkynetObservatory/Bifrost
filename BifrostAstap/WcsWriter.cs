using System.Globalization;
using System.Text;

namespace BifrostAstap;

/// <summary>
/// Writes the FITS-formatted ".wcs" sidecar (header-only) and the
/// in-place "-update" header rewrite. Both share the FITS card
/// construction code below.
/// </summary>
internal static class WcsWriter
{
    private const int BlockSize  = 2880;
    private const int CardSize   = 80;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Card keys we replace when writing the solved WCS. Any existing
    // copies in the source header are dropped before the fresh set is
    // appended.
    private static readonly HashSet<string> WcsKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "CTYPE1","CTYPE2","CUNIT1","CUNIT2",
        "CRPIX1","CRPIX2","CRVAL1","CRVAL2",
        "CDELT1","CDELT2","CROTA1","CROTA2",
        "CD1_1","CD1_2","CD2_1","CD2_2",
        "PLTSOLVD","END",
    };

    /// <summary>
    /// Write a header-only FITS file (NAXIS=0) carrying the original
    /// metadata plus the solved WCS cards.
    /// </summary>
    public static void WriteSidecar(
        string outputPath,
        string sourceFitsPath,
        AstapWcs w,
        int sourceWidth,
        int sourceHeight,
        string commandLine,
        long solveMillis)
    {
        var cards = ReadHeaderCards(sourceFitsPath);

        // Drop any pre-existing WCS-related cards and the image-data
        // descriptors (this is a header-only file).
        cards.RemoveAll(c =>
        {
            string k = KeyOf(c);
            return WcsKeys.Contains(k) ||
                   k.Equals("NAXIS1", StringComparison.OrdinalIgnoreCase) ||
                   k.Equals("NAXIS2", StringComparison.OrdinalIgnoreCase);
        });

        // Force NAXIS=0 (drop original, then add).
        cards.RemoveAll(c => KeyOf(c).Equals("NAXIS", StringComparison.OrdinalIgnoreCase));
        // Insert NAXIS=0 right after BITPIX if present, otherwise prepend.
        int bitpixIdx = cards.FindIndex(c => KeyOf(c).Equals("BITPIX", StringComparison.OrdinalIgnoreCase));
        cards.Insert(bitpixIdx + 1, CardInt("NAXIS", 0, "Minimal header"));

        AppendWcsCards(cards, w, commandLine, solveMillis);

        WriteHeaderOnlyFile(outputPath, cards);
    }

    /// <summary>
    /// Rewrite the input FITS in place, replacing any existing WCS cards
    /// with the solved ones and preserving the image data section.
    /// </summary>
    public static void UpdateInPlace(
        string fitsPath,
        AstapWcs w,
        string commandLine,
        long solveMillis)
    {
        // Snapshot: original cards + everything past the original
        // header pad (i.e. the data + any further extensions).
        var (cards, dataBytes) = ReadHeaderAndData(fitsPath);

        cards.RemoveAll(c => WcsKeys.Contains(KeyOf(c)));
        AppendWcsCards(cards, w, commandLine, solveMillis);

        // Compose: new header padded to 2880 boundary, followed by the
        // original data bytes verbatim.
        byte[] header = SerializeHeader(cards);
        using var fs = new FileStream(fitsPath, FileMode.Create, FileAccess.Write);
        fs.Write(header, 0, header.Length);
        fs.Write(dataBytes, 0, dataBytes.Length);
    }

    // ---- header card building ---------------------------------------

    private static void AppendWcsCards(
        List<string> cards, AstapWcs w, string commandLine, long solveMillis)
    {
        cards.Add(CardStr("CTYPE1", "RA---TAN", "first parameter RA,    projection TANgential"));
        cards.Add(CardStr("CTYPE2", "DEC--TAN", "second parameter DEC,  projection TANgential"));
        cards.Add(CardStr("CUNIT1", "deg     ", "Unit of coordinates"));
        cards.Add(CardNum("CRPIX1", w.Crpix1, "X of reference pixel"));
        cards.Add(CardNum("CRPIX2", w.Crpix2, "Y of reference pixel"));
        cards.Add(CardNum("CRVAL1", w.Crval1, "RA of reference pixel (deg)"));
        cards.Add(CardNum("CRVAL2", w.Crval2, "DEC of reference pixel (deg)"));
        cards.Add(CardNum("CDELT1", w.Cdelt1, "X pixel size (deg)"));
        cards.Add(CardNum("CDELT2", w.Cdelt2, "Y pixel size (deg)"));
        cards.Add(CardNum("CROTA1", w.Crota1, "Image twist X axis (deg)"));
        cards.Add(CardNum("CROTA2", w.Crota2, "Image twist Y axis (deg) E of N if not flipped."));
        cards.Add(CardNum("CD1_1",  w.Cd1_1,  "CD matrix to convert (x,y) to (Ra, Dec)"));
        cards.Add(CardNum("CD1_2",  w.Cd1_2,  "CD matrix to convert (x,y) to (Ra, Dec)"));
        cards.Add(CardNum("CD2_1",  w.Cd2_1,  "CD matrix to convert (x,y) to (Ra, Dec)"));
        cards.Add(CardNum("CD2_2",  w.Cd2_2,  "CD matrix to convert (x,y) to (Ra, Dec)"));
        cards.Add(CardBool("PLTSOLVD", true,  "Astrometric solved by BifrostAstap"));
        cards.Add(Comment($"Solved in {(solveMillis / 1000.0):F1} sec."));
        cards.Add(Comment($"cmdline:{commandLine}"));
        cards.Add(EndCard());
    }

    private static string KeyOf(string card)
        => card.Length >= 8 ? card.Substring(0, 8).TrimEnd() : card.TrimEnd();

    // ---- low-level card formatters ----------------------------------

    private static string CardNum(string key, double value, string comment)
    {
        string v = FormatNumber(value);                          // 20 chars
        string head = $"{key,-8}= {v}";                          // 30 chars
        return WithComment(head, comment);
    }

    private static string CardInt(string key, int value, string comment)
    {
        string v = value.ToString(Inv).PadLeft(20);              // 20 chars
        string head = $"{key,-8}= {v}";                          // 30 chars
        return WithComment(head, comment);
    }

    private static string CardBool(string key, bool value, string comment)
    {
        string v = (value ? "T" : "F").PadLeft(20);              // 20 chars
        string head = $"{key,-8}= {v}";                          // 30 chars
        return WithComment(head, comment);
    }

    private static string CardStr(string key, string value, string comment)
    {
        // FITS string literals are single-quoted and padded to at least 8 chars.
        string body = value.Length < 8 ? value.PadRight(8) : value;
        string v = $"'{body}'";                                  // variable width
        string head = $"{key,-8}= {v,-20}";                      // pad value to 20-ish
        return WithComment(head, comment);
    }

    private static string Comment(string text)
    {
        string body = "COMMENT " + text;
        if (body.Length > CardSize) body = body[..CardSize];
        return body.PadRight(CardSize);
    }

    private static string EndCard() => "END".PadRight(CardSize);

    private static string WithComment(string head, string comment)
    {
        string s = head + " / " + comment;
        if (s.Length > CardSize) s = s[..CardSize];
        return s.PadRight(CardSize);
    }

    // 12 significant digits, scientific notation, leading space for
    // positives — matches the format the source samples used.
    private static string FormatNumber(double v)
    {
        string s = v.ToString("0.000000000000E+000", Inv);
        string body = v >= 0 ? " " + s : s;
        return body.PadLeft(20);
    }

    // ---- raw FITS header IO -----------------------------------------

    private static List<string> ReadHeaderCards(string path)
    {
        var cards = new List<string>();
        using var fs = File.OpenRead(path);
        var buf = new byte[BlockSize];
        bool endSeen = false;

        while (!endSeen)
        {
            int read = ReadExact(fs, buf);
            if (read < BlockSize) break;
            for (int i = 0; i < BlockSize; i += CardSize)
            {
                string card = Encoding.ASCII.GetString(buf, i, CardSize);
                if (card.StartsWith("END") &&
                    (card.Length == 3 || string.IsNullOrWhiteSpace(card[3..])))
                {
                    endSeen = true;
                    break;
                }
                cards.Add(card);
            }
        }
        return cards;
    }

    private static (List<string> Cards, byte[] Data) ReadHeaderAndData(string path)
    {
        var cards = new List<string>();
        using var fs = File.OpenRead(path);
        var buf = new byte[BlockSize];
        bool endSeen = false;
        long headerBlocks = 0;

        while (!endSeen)
        {
            int read = ReadExact(fs, buf);
            if (read < BlockSize)
                throw new EndOfStreamException("Unexpected end of FITS header.");
            headerBlocks++;
            for (int i = 0; i < BlockSize; i += CardSize)
            {
                string card = Encoding.ASCII.GetString(buf, i, CardSize);
                if (card.StartsWith("END") &&
                    (card.Length == 3 || string.IsNullOrWhiteSpace(card[3..])))
                {
                    endSeen = true;
                    break;
                }
                cards.Add(card);
            }
        }
        long headerBytes = headerBlocks * BlockSize;
        long fileLen = fs.Length;
        long dataLen = fileLen - headerBytes;
        var data = new byte[dataLen];
        ReadExact(fs, data);
        return (cards, data);
    }

    private static int ReadExact(Stream s, byte[] buf)
    {
        int total = 0;
        while (total < buf.Length)
        {
            int n = s.Read(buf, total, buf.Length - total);
            if (n == 0) break;
            total += n;
        }
        return total;
    }

    private static void WriteHeaderOnlyFile(string path, List<string> cards)
    {
        byte[] header = SerializeHeader(cards);
        File.WriteAllBytes(path, header);
    }

    private static byte[] SerializeHeader(List<string> cards)
    {
        // Make sure the last card is END.
        if (cards.Count == 0 || !cards[^1].StartsWith("END"))
            cards.Add(EndCard());

        int totalChars = cards.Count * CardSize;
        int padded = ((totalChars + BlockSize - 1) / BlockSize) * BlockSize;
        var bytes = new byte[padded];
        // Cards are ASCII; ASCII space (0x20) is the fill character for
        // unused space within the final block.
        for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)' ';
        int off = 0;
        foreach (var c in cards)
        {
            string p = c.Length == CardSize ? c : c.PadRight(CardSize)[..CardSize];
            Encoding.ASCII.GetBytes(p, 0, CardSize, bytes, off);
            off += CardSize;
        }
        return bytes;
    }
}
