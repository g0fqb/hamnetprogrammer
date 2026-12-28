using System.Globalization;
using System.Text;

namespace HamNetProgrammer.Core.Radios.Ferrite;

/// <summary>
/// Reads the frequency lists the user downloads into receive-only scanner channels, recognising each by its header:
/// <list type="bullet">
/// <item>UKAFG scanner export: <c>Frequency RAW,Modulation,Name/Alpha Tag</c> (RAW in 100 Hz units)</item>
/// <item>UKAFG Active Mil: <c>Freq (MHz),Freq (Hz),User,Full Name,Mode</c></item>
/// <item>UKAFG Common: <c>User,Description,Short Name,Frequency (MHz),Frequency (Hz),Mode</c></item>
/// <item>UKAFG Squawker: <c>Airport,Service,Short Name,Full Name,Frequency (MHz),Frequency (Hz),Channel,Distance</c>
/// (no mode column: AM inside the airbands, NFM elsewhere)</item>
/// </list>
/// and the ukrepeater.net voice list with status (csvcreate8.php) into 2 m / 70 cm analogue repeater channels.
/// </summary>
public static class FrequencyListReader
{
    public sealed record ReadResult(List<FerriteChannel> Channels, List<string> Notes);

    public sealed record RepeaterOptions(double Latitude, double Longitude, double RadiusKm, bool IncludeReducedOutput = true);

    public static ReadResult ReadScannerList(string path)
    {
        var (header, rows) = ReadCsv(path);
        var notes = new List<string>();
        var channels = new List<FerriteChannel>();
        int Col(params string[] names) => names.Select(n => Array.FindIndex(header, h => h.Equals(n, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(i => i >= 0, -1);

        int freqHz = Col("Freq (Hz)", "Frequency (Hz)"), freqRaw = Col("Frequency RAW");
        int name = Col("User", "Short Name", "Name/Alpha Tag", "Company");
        // Active Mil's "User" is the short tag; Common's "User" is an organisation, so prefer Short Name there.
        if (Col("Short Name") >= 0) name = Col("Short Name");
        int mode = Col("Mode", "Modulation");
        int distance = Col("Distance"), full = Col("Full Name", "Description");
        if ((freqHz < 0 && freqRaw < 0) || name < 0)
            throw new InvalidOperationException($"{Path.GetFileName(path)}: not a frequency list this reader knows (header: {string.Join(",", header)})");

        var seen = new HashSet<(long, string)>();
        foreach (var r in rows)
        {
            string Get(int i) => i >= 0 && i < r.Length ? r[i].Trim() : "";
            long hz;
            if (freqHz >= 0 && long.TryParse(Get(freqHz), NumberStyles.Integer, CultureInfo.InvariantCulture, out var h)) hz = h;
            else if (freqRaw >= 0 && long.TryParse(Get(freqRaw), NumberStyles.Integer, CultureInfo.InvariantCulture, out var raw)) hz = raw * 100;
            else { notes.Add($"no frequency: '{string.Join(",", r)}' skipped"); continue; }
            hz = (long)Math.Round(hz / 10.0) * 10; // radio resolution 10 Hz

            if (!InRadioRange(hz)) { notes.Add($"{hz / 1e6:0.0000} MHz {Get(name)}: outside the radio's channel range, skipped"); continue; }
            var m = ParseMode(Get(mode), hz);
            if (m is null) { notes.Add($"{hz / 1e6:0.0000} MHz {Get(name)}: mode '{Get(mode)}' not supported, skipped"); continue; }

            var label = Get(name);
            if (label.Length == 0) label = Get(full);
            if (!seen.Add((hz, label))) continue;

            var comment = distance >= 0 && Get(distance).Length > 0 ? $"{Get(full)} ({Get(distance)} mi)" : Get(full);
            channels.Add(new FerriteChannel(label, hz, m.Value) { RxOnly = true, Comment = comment });
        }
        return new ReadResult(channels, notes);
    }

    /// <summary>
    /// ukrepeater.net voice list (csvcreate8.php): analogue ("A" in modes) 2 m and 70 cm repeaters within the radius,
    /// nearest first, NOT OPERATIONAL left out. TX tone = the repeater's CTCSS; receive is open (no tone squelch).
    /// </summary>
    public static ReadResult ReadRepeaters(string path, RepeaterOptions opt)
    {
        var (header, rows) = ReadCsv(path);
        var notes = new List<string>();
        int Col(string n) => Array.FindIndex(header, h => h.Equals(n, StringComparison.OrdinalIgnoreCase));
        int call = Col("callsign"), band = Col("band"), tx = Col("TX MHz"), rx = Col("RX MHz"), modes = Col("modes"),
            where = Col("where"), ctcss = Col("ctcss"), lat = Col("lat"), lon = Col("lon"), status = Col("status");
        if (new[] { call, band, tx, rx, modes, ctcss, lat, lon }.Any(i => i < 0))
            throw new InvalidOperationException($"{Path.GetFileName(path)}: not the ukrepeater.net voice list (csvcreate8.php)");

        var found = new List<(double Km, FerriteChannel Ch)>();
        foreach (var r in rows)
        {
            string Get(int i) => i >= 0 && i < r.Length ? r[i].Trim() : "";
            var b = Get(band).ToUpperInvariant();
            if (b is not ("2M" or "70CM") || !Get(modes).Contains('A')) continue;
            if (!double.TryParse(Get(lat), NumberStyles.Float, CultureInfo.InvariantCulture, out var la) ||
                !double.TryParse(Get(lon), NumberStyles.Float, CultureInfo.InvariantCulture, out var lo)) continue;
            var km = DistanceKm(opt.Latitude, opt.Longitude, la, lo);
            if (km > opt.RadiusKm) continue;
            var st = Get(status).ToUpperInvariant();
            if (st.StartsWith("NOT")) { notes.Add($"{Get(call)}: {st.ToLowerInvariant()}, left out"); continue; }
            if (st.StartsWith("REDUCED") && !opt.IncludeReducedOutput) continue;

            if (!TryMhz(Get(tx), out var outHz) || !TryMhz(Get(rx), out var inHz) || outHz == 0)
            { notes.Add($"{Get(call)}: frequencies '{Get(tx)}'/'{Get(rx)}' unreadable, left out"); continue; }
            if (inHz == 0) inHz = outHz;
            double? tone = double.TryParse(Get(ctcss), NumberStyles.Float, CultureInfo.InvariantCulture, out var t) && t > 0 ? t : null;

            var name = $"{Get(call)} {TitleCase(Get(where))}";
            var comment = $"{Get(call)} {Get(where)} {km:0} km{(st.StartsWith("REDUCED") ? " (reduced output)" : "")}";
            found.Add((km, new FerriteChannel(name, outHz, FerriteMode.Fm)
            {
                TxHz = inHz,
                TxCtcssHz = tone,
                Power = FerritePower.High,
                Latitude = la,
                Longitude = lo,
                Comment = comment,
            }));
        }
        return new ReadResult(found.OrderBy(f => f.Km).Select(f => f.Ch).ToList(), notes);
    }

    /// <summary>
    /// The VHF/UHF channel range Ferrite accepts: 64-630 and 756-1300 MHz (ferrite-app chfield.rs). Below 64 MHz is
    /// its HF receiver, which the FM/NFM utility channels in these lists don't suit, so those are skipped.
    /// </summary>
    public static bool InRadioRange(long hz) => hz is >= 64_000_000 and <= 630_000_000 or >= 756_000_000 and <= 1_300_000_000;

    private static FerriteMode? ParseMode(string s, long hz) => s.Trim().ToUpperInvariant() switch
    {
        "AM" => FerriteMode.Am,
        "NFM" or "AUTO" => FerriteMode.Nfm,
        "FM" => FerriteMode.Fm,
        "" => IsAirband(hz) ? FerriteMode.Am : FerriteMode.Nfm,
        _ => null,
    };

    internal static bool IsAirband(long hz) => hz is >= 108_000_000 and < 137_000_000 or >= 225_000_000 and <= 400_000_000;

    private static bool TryMhz(string s, out long hz)
    {
        hz = 0;
        if (!decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var mhz)) return false;
        hz = (long)Math.Round(mhz * 1_000_000m);
        return true;
    }

    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        double R(double d) => d * Math.PI / 180;
        var a = Math.Pow(Math.Sin(R(lat2 - lat1) / 2), 2) + Math.Cos(R(lat1)) * Math.Cos(R(lat2)) * Math.Pow(Math.Sin(R(lon2 - lon1) / 2), 2);
        return 6371 * 2 * Math.Asin(Math.Sqrt(a));
    }

    private static string TitleCase(string s) =>
        CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.Trim().ToLowerInvariant());

    internal static (string[] Header, List<string[]> Rows) ReadCsv(string path)
    {
        if (Import.ExcelRows.IsExcel(path))
        {
            var sheet = Import.ExcelRows.Read(path);
            if (sheet.Count == 0) throw new InvalidOperationException($"{Path.GetFileName(path)} is empty");
            return (sheet[0].Select(h => h.Trim()).ToArray(), sheet.Skip(1).Where(r => r.Any(c => c.Trim().Length > 0)).ToList());
        }
        string text;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            text = sr.ReadToEnd();
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count == 0) throw new InvalidOperationException($"{Path.GetFileName(path)} is empty");
        var header = Split(lines[0].TrimStart('﻿')).Select(h => h.Trim()).ToArray();
        return (header, lines.Skip(1).Select(Split).ToList());
    }

    private static string[] Split(string line)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else sb.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { fields.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        fields.Add(sb.ToString());
        return fields.ToArray();
    }
}
