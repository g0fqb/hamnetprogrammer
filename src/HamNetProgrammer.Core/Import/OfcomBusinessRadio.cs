using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HamNetProgrammer.Core.Radios.Ferrite;

namespace HamNetProgrammer.Core.Import;

/// <summary>One frequency a local business is licensed to transmit on.</summary>
public sealed record OfcomBusiness(string Name, string Company, long FrequencyHz, double Latitude, double Longitude, double Miles);

/// <summary>
/// Business radio near a place, from Ofcom's Wireless Telegraphy Register: public, free, and refreshed nightly. The
/// whole register is about 54 MB, so it is filtered as it arrives rather than kept. Distances are worked out here;
/// the location is never sent anywhere.
/// </summary>
public static class OfcomBusinessRadio
{
    public const string RegisterUrl = "https://static.ofcom.org.uk/static/radiolicensing/html/register/WTR.csv";
    private const double KmPerMile = 1.609344;

    // F3E and G3E are analogue speech. The rest is data or digital speech, which these radios can't simply listen to.
    private static readonly Regex AnalogueSpeech = new("[FG]3E", RegexOptions.CultureInvariant);
    private static readonly Regex CompanySuffix = new(@"\s*(\(.*|\b(limited|ltd|plc|llp)\b.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <param name="progress">Percentage downloaded.</param>
    public static async Task<List<OfcomBusiness>> DownloadNearbyAsync(double latitude, double longitude, double miles, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; // the caller can cancel; slow lines need minutes
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HamNetProgrammer");
        using var response = await http.GetAsync(RegisterUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await ReadNearbyAsync(stream, latitude, longitude, miles, response.Content.Headers.ContentLength, progress, ct);
    }

    /// <summary>Nearest first. A company with several sites on one frequency is listed once, at the nearest.</summary>
    public static async Task<List<OfcomBusiness>> ReadNearbyAsync(Stream register, double latitude, double longitude, double miles, long? length = null, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        using var reader = new StreamReader(register, Encoding.UTF8);
        var header = Split(await reader.ReadLineAsync(ct) ?? "").Select(h => h.Trim()).ToList();
        int Column(string name) => header.IndexOf(name) is >= 0 and var i ? i
            : throw new InvalidOperationException("Ofcom's register isn't laid out the way this app expects, so it wasn't used.");
        int frequency = Column("Frequency (Hz)"), type = Column("Station Type"), emission = Column("Emission Code"), company = Column("Licencee Company"),
            status = Column("Status"), product = Column("Product Description"), lat = Column("Latitude(Deg)"), lon = Column("Longitude(Deg)");

        var nearest = new Dictionary<(string, long), OfcomBusiness>();
        long read = 0;
        var percent = 0;
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            read += line.Length + 1;
            if (length > 0 && (int)Math.Min(100, read * 100 / length.Value) is var now && now > percent) progress?.Report(percent = now);

            if (!line.Contains("BR Tech Assigned", StringComparison.Ordinal)) continue; // most lines; saves splitting them
            var f = Split(line);
            if (f.Count != header.Count || f[type] != "T" || f[status] != "Live" || !f[product].StartsWith("BR Tech", StringComparison.Ordinal) || !AnalogueSpeech.IsMatch(f[emission])) continue;
            if (!double.TryParse(f[frequency], NumberStyles.Float, CultureInfo.InvariantCulture, out var hz) || hz is < 25e6 or > 1300e6) continue;
            if (!double.TryParse(f[lat], NumberStyles.Float, CultureInfo.InvariantCulture, out var la) || !double.TryParse(f[lon], NumberStyles.Float, CultureInfo.InvariantCulture, out var lo)) continue;
            var away = FrequencyListReader.DistanceKm(latitude, longitude, la, lo) / KmPerMile;
            if (away > miles) continue;

            // A licence held by a person has no company. Their name isn't shown.
            var who = f[company].Trim() is { Length: > 1 } c ? c : "Private licence";
            var name = ShortName(who);
            var rounded = (long)Math.Round(hz / 100) * 100; // the library keeps the scanner's 100 Hz steps
            if (!nearest.TryGetValue((name, rounded), out var have) || away < have.Miles)
                nearest[(name, rounded)] = new OfcomBusiness(name, who, rounded, la, lo, away);
        }
        return nearest.Values.OrderBy(b => b.Miles).ThenBy(b => b.FrequencyHz).ToList();
    }

    private static string ShortName(string company)
    {
        var plain = new string(company.Where(ch => ch is >= ' ' and <= '~').ToArray());
        var name = CompanySuffix.Replace(plain, "").Trim();
        if (name.StartsWith("The ", StringComparison.OrdinalIgnoreCase)) name = name[4..];
        if (name.Length == 0) name = "Business";
        return name.Length > MyFrequencyParser.MaxNameLength ? name[..MyFrequencyParser.MaxNameLength].TrimEnd() : name;
    }

    private static List<string> Split(string line)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (ch == ',' && !quoted) { fields.Add(field.ToString()); field.Clear(); }
            else field.Append(ch);
        }
        fields.Add(field.ToString());
        return fields;
    }
}
