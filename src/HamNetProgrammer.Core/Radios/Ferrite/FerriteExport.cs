using System.Globalization;
using System.Text.Json;

namespace HamNetProgrammer.Core.Radios.Ferrite;

/// <summary>One frequency list file and the zone it becomes.</summary>
public sealed record FerriteListSource(string ZoneName, string Path);

/// <summary>
/// Everything the Ferrite export needs, saved between runs (the desktop page keeps it as JSON). Location is a
/// Maidenhead locator; the repeater list is ukrepeater.net's voice list with status (csvcreate8.php).
/// </summary>
public sealed record FerriteExportOptions
{
    public string Callsign { get; init; } = "";
    public string Locator { get; init; } = "";
    public double RadiusKm { get; init; } = 45;
    public string? RepeaterListPath { get; init; }
    public bool IncludeSimplex { get; init; } = true;
    public bool IncludePmr446 { get; init; } = true;
    /// <summary>The frequencies saved on the Scanner page, one receive-only zone per group.</summary>
    public bool IncludeMine { get; init; } = true;
    /// <summary>Airfields, aircraft and local businesses picked from the Scanner page's library, as receive-only zones.</summary>
    public bool IncludeSuggested { get; init; }
    public double SuggestedAirfieldMiles { get; init; } = 60;
    public List<FerriteListSource> Lists { get; init; } = [];
    public string? OutputDirectory { get; init; }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static FerriteExportOptions Load(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<FerriteExportOptions>(File.ReadAllText(path)) ?? new() : new(); }
        catch (JsonException) { return new(); }
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
}

public sealed record FerriteExportPlan(IReadOnlyList<FerriteZone> Zones, IReadOnlyList<string> Notes)
{
    public int ChannelCount => Zones.Sum(z => z.Channels.Count);
}

public sealed record FerriteExportResult(string FerritePath, string ChirpDirectory, FerriteExportPlan Plan);

/// <summary>
/// Builds the RT-950 Pro (Ferrite) channel set - local repeaters, simplex, PMR446 and the user's frequency lists -
/// and writes it as a .ferrite codeplug for Ferrite Console plus one CHIRP CSV per zone. Shared by the CLI's
/// ferrite-export command and the desktop Ferrite page.
/// </summary>
public static class FerriteExport
{
    public const string RepeaterListUrl = "https://ukrepeater.net/csvcreate8.php";

    public static FerriteExportPlan BuildPlan(FerriteExportOptions o, IReadOnlyList<Import.MyFrequency>? mine = null,
        IReadOnlyList<Uniden.Bc125LibraryChannel>? library = null)
    {
        var zones = new List<FerriteZone>();
        var notes = new List<string>();

        if (!string.IsNullOrWhiteSpace(o.RepeaterListPath))
        {
            var where = LocatorToLatLon(o.Locator)
                ?? throw new InvalidOperationException($"'{o.Locator}' isn't a Maidenhead locator (e.g. IO93FD) - needed to pick nearby repeaters.");
            var r = FrequencyListReader.ReadRepeaters(o.RepeaterListPath,
                new FrequencyListReader.RepeaterOptions(where.Lat, where.Lon, o.RadiusKm));
            notes.AddRange(r.Notes.Select(n => $"Repeaters: {n}"));
            zones.Add(new("2m Repeaters", r.Channels.Where(c => c.RxHz < 200_000_000).ToList()));
            zones.Add(new("70cm Repeaters", r.Channels.Where(c => c.RxHz >= 400_000_000).ToList()));
        }

        if (o.IncludeSimplex) zones.Add(SimplexZone());
        if (o.IncludePmr446) zones.Add(Pmr446Zone());

        // The user's own lists come before the picked zones: only the first ten zones have a scan key.
        foreach (var list in o.Lists)
        {
            var r = FrequencyListReader.ReadScannerList(list.Path);
            notes.AddRange(r.Notes.Select(n => $"{list.ZoneName}: {n}"));
            zones.Add(new(list.ZoneName, r.Channels));
        }

        if (o.IncludeMine && mine is { Count: > 0 })
        {
            var own = Planning.MyFrequencyZones.ToFerriteZones(mine);
            notes.AddRange(own.Notes);
            zones.AddRange(own.Zones);
        }

        if (o.IncludeSuggested && library is not null)
        {
            var here = LocatorToLatLon(o.Locator)
                ?? throw new InvalidOperationException("Type your locator (e.g. IO93FD) so the app can work out what's near you.");
            var options = new Uniden.ScannerSuggestion.Options(here.Lat, here.Lon, o.SuggestedAirfieldMiles, new HashSet<string>());
            var sections = Uniden.ScannerSuggestion.Sections(library, options);
            if (sections.Count == 0) notes.Add("Suggested: nothing in the Scanner page's library to pick from yet");
            foreach (var section in sections)
            {
                var suggested = Planning.MyFrequencyZones.ToFerriteZones(section.Channels.Select(c => new Import.MyFrequency(c.Name, c.FrequencyHz, c.Modulation, section.Name, c.Notes)));
                notes.AddRange(suggested.Notes);
                zones.AddRange(suggested.Zones);
            }
        }

        var plan = FerriteCodeplug.Plan(zones);
        return new FerriteExportPlan(plan.Zones, notes.Concat(plan.Notes).ToList());
    }

    /// <summary>Writes &lt;CALL&gt;-yyyyMMdd-HHmm.ferrite and chirp\&lt;zone&gt;.csv into outDir.</summary>
    public static FerriteExportResult Write(FerriteExportPlan plan, string callsign, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
        var who = string.IsNullOrWhiteSpace(callsign) ? "radio" : callsign.Trim().ToUpperInvariant();
        var ferritePath = Path.Combine(outDir, $"{who}-{stamp}.ferrite");
        FerriteCodeplug.Write(ferritePath, plan.Zones, callsign, "HamNetProgrammer");

        var chirpDir = Path.Combine(outDir, $"chirp-{stamp}");
        Directory.CreateDirectory(chirpDir);
        var location = 1;
        for (var i = 0; i < plan.Zones.Count; i++)
        {
            var z = plan.Zones[i];
            var file = string.Concat(z.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            ChirpCsvWriter.Write(Path.Combine(chirpDir, $"{i + 1:00} {file}.csv"), z, location);
            location += z.Channels.Count;
        }
        return new FerriteExportResult(ferritePath, chirpDir, plan);
    }

    /// <summary>Downloads ukrepeater.net's current voice repeater list (with status) to destPath.</summary>
    public static async Task DownloadRepeaterListAsync(string destPath, CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HamNetProgrammer");
        var text = await http.GetStringAsync(RepeaterListUrl, ct);
        if (!text.TrimStart().StartsWith("\"id\",\"callsign\"", StringComparison.Ordinal))
            throw new InvalidOperationException("ukrepeater.net didn't return the repeater list (unexpected content).");
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        await File.WriteAllTextAsync(destPath, text, ct);
    }

    /// <summary>A sensible zone name from a downloaded file's name, e.g. "UKAFG Active Mil - 23-11-2026 - Today" -> "Active Mil".</summary>
    public static string SuggestZoneName(string path)
    {
        var n = Path.GetFileNameWithoutExtension(path).Replace('_', ' ');
        n = System.Text.RegularExpressions.Regex.Replace(n, @"\(\d+\)", "");
        n = System.Text.RegularExpressions.Regex.Replace(n, @"\b\d{4}-\d{2}-\d{2}\b|\b\d{2}-\d{2}-\d{4}\b", "");
        n = n.Replace("UKAFG", "", StringComparison.OrdinalIgnoreCase).Replace(" - ", " ").Replace("-", " ");
        n = System.Text.RegularExpressions.Regex.Replace(n, @"\s+", " ").Trim();
        return FerriteCodeplug.MapName(n.Length == 0 ? "List" : n);
    }

    /// <summary>The centre of a 4- or 6-character Maidenhead locator, or null if it isn't one.</summary>
    public static (double Lat, double Lon)? LocatorToLatLon(string? locator)
    {
        var l = (locator ?? "").Trim().ToUpperInvariant();
        if (l.Length is not (4 or 6) || l[0] is < 'A' or > 'R' || l[1] is < 'A' or > 'R' || !char.IsDigit(l[2]) || !char.IsDigit(l[3]))
            return null;
        double lon = (l[0] - 'A') * 20 - 180 + (l[2] - '0') * 2;
        double lat = (l[1] - 'A') * 10 - 90 + (l[3] - '0');
        if (l.Length == 6)
        {
            if (l[4] is < 'A' or > 'X' || l[5] is < 'A' or > 'X') return null;
            lon += (l[4] - 'A') * (2.0 / 24) + 1.0 / 24;
            lat += (l[5] - 'A') * (1.0 / 24) + 0.5 / 24;
        }
        else { lon += 1; lat += 0.5; }
        return (lat, lon);
    }

    private static FerriteChannel Fm(string name, double mhz) => new(name, (long)Math.Round(mhz * 1e6), FerriteMode.Fm);

    private static FerriteZone SimplexZone() => new("Simplex",
    [
        Fm("S20 2m Call", 145.500), Fm("S21", 145.525), Fm("S22", 145.550), Fm("S23", 145.575),
        Fm("SU20 70cm Call", 433.500), Fm("SU21", 433.525), Fm("SU22", 433.550), Fm("SU23", 433.575),
        Fm("ISS Voice", 145.800) with { RxOnly = true },
        Fm("APRS 144.800", 144.800) with { RxOnly = true, Mode = FerriteMode.Nfm },
    ]);

    /// <summary>PMR446 receive-only: a ham radio isn't type-approved for PMR446 transmit.</summary>
    private static FerriteZone Pmr446Zone() => new("PMR446", Enumerable.Range(0, 16)
        .Select(n => new FerriteChannel($"PMR {n + 1}", 446_006_250 + n * 12_500L, FerriteMode.Nfm) { RxOnly = true })
        .ToList()) { ScanAll = false };
}
