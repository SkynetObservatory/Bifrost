using System.Globalization;
using System.Xml.Linq;

namespace Bifrost.Gaia;

/// <summary>
/// Online Gaia cone-search fallback: posts an ADQL query to the ESA
/// Gaia TAP service and parses the resulting VOTable. Used when the
/// local cache cannot be found and the caller has enabled online
/// fallback. Returns sources from Gaia DR2.
/// </summary>
internal static class GaiaOnline
{
    private const string TapEndpoint = "https://gea.esac.esa.int/tap-server/tap/sync";
    private const string GaiaTable   = "gaiadr2.gaia_source";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static GaiaStar[] Query(
        double centerRaDeg,
        double centerDecDeg,
        double radiusDeg,
        int    limit)
    {
        string adql =
            $"SELECT TOP {limit.ToString(Inv)} gaia.ra, gaia.dec, gaia.phot_g_mean_mag\n" +
            $"FROM {GaiaTable} AS gaia\n" +
            $"WHERE 1=CONTAINS(POINT('ICRS', {centerRaDeg.ToString("G17", Inv)}, {centerDecDeg.ToString("G17", Inv)}),\n" +
            $"                 CIRCLE('ICRS', gaia.ra, gaia.dec, {radiusDeg.ToString("G17", Inv)}))\n" +
            $"ORDER BY gaia.phot_g_mean_mag";

        string xml = PostQuery(adql);
        return ParseVotable(xml);
    }

    private static string PostQuery(string adql)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["REQUEST"] = "doQuery",
            ["LANG"]    = "ADQL",
            ["FORMAT"]  = "votable_plain",
            ["QUERY"]   = adql,
        });
        using var response = http.PostAsync(TapEndpoint, form).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
    }

    // VOTable is XML with a TABLEDATA section: rows are <TR>, fields are
    // <TD>. We expect three TDs per row: ra, dec, gmag.
    private static GaiaStar[] ParseVotable(string xml)
    {
        var doc = XDocument.Parse(xml);
        if (doc.Root is null) return Array.Empty<GaiaStar>();
        XNamespace ns = doc.Root.Name.Namespace;

        var stars = new List<GaiaStar>();
        foreach (var tr in doc.Descendants(ns + "TR"))
        {
            var tds = tr.Elements(ns + "TD").ToArray();
            if (tds.Length < 3) continue;
            if (!double.TryParse(tds[0].Value, NumberStyles.Float, Inv, out double ra))  continue;
            if (!double.TryParse(tds[1].Value, NumberStyles.Float, Inv, out double dec)) continue;
            if (!float .TryParse(tds[2].Value, NumberStyles.Float, Inv, out float gmag)) gmag = float.NaN;
            stars.Add(new GaiaStar(ra, dec, gmag));
        }
        return stars.ToArray();
    }
}
