using System.Globalization;
using System.Text;

namespace BifrostAstap;

/// <summary>
/// Writes the plain key=value ".ini" companion file in the format
/// observed from ASTAP solves.
/// </summary>
internal static class IniWriter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static void Write(string path, AstapWcs w, int width, int height, string commandLine)
    {
        var sb = new StringBuilder();
        sb.Append("PLTSOLVD=T\r\n");
        sb.Append("CRPIX1=").Append(Num(w.Crpix1)).Append("\r\n");
        sb.Append("CRPIX2=").Append(Num(w.Crpix2)).Append("\r\n");
        sb.Append("CRVAL1=").Append(Num(w.Crval1)).Append("\r\n");
        sb.Append("CRVAL2=").Append(Num(w.Crval2)).Append("\r\n");
        sb.Append("CDELT1=").Append(Num(w.Cdelt1)).Append("\r\n");
        sb.Append("CDELT2=").Append(Num(w.Cdelt2)).Append("\r\n");
        sb.Append("CROTA1=").Append(Num(w.Crota1)).Append("\r\n");
        sb.Append("CROTA2=").Append(Num(w.Crota2)).Append("\r\n");
        sb.Append("CD1_1=").Append(Num(w.Cd1_1)).Append("\r\n");
        sb.Append("CD1_2=").Append(Num(w.Cd1_2)).Append("\r\n");
        sb.Append("CD2_1=").Append(Num(w.Cd2_1)).Append("\r\n");
        sb.Append("CD2_2=").Append(Num(w.Cd2_2)).Append("\r\n");
        sb.Append("CMDLINE=").Append(commandLine).Append("\r\n");
        sb.Append("DIMENSIONS=").Append(width).Append(" x ").Append(height).Append("\r\n");

        File.WriteAllText(path, sb.ToString(), Encoding.ASCII);
    }

    // 16 significant digits, scientific notation, leading space for
    // positives so columns align with negatives' minus sign.
    private static string Num(double v)
    {
        string s = v.ToString("0.0000000000000000E+000", Inv);
        return v >= 0 ? " " + s : s;
    }
}
