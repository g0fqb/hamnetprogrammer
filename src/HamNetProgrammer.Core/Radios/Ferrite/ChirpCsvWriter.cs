using System.Globalization;
using System.Text;

namespace HamNetProgrammer.Core.Radios.Ferrite;

/// <summary>
/// Writes CHIRP's generic CSV (the column set CHIRP itself exports). Ferrite Console imports it via
/// File > Import CHIRP, and puts a row in an existing zone whose name matches the Comment column - so the zone
/// name goes in Comment. The same file opens in CHIRP for other radios.
/// </summary>
public static class ChirpCsvWriter
{
    private static readonly string[] Columns =
    [
        "Location", "Name", "Frequency", "Duplex", "Offset", "Tone", "rToneFreq", "cToneFreq", "DtcsCode",
        "DtcsPolarity", "RxDtcsCode", "CrossMode", "Mode", "TStep", "Skip", "Power", "Comment",
        "URCALL", "RPT1CALL", "RPT2CALL", "DVCODE",
    ];

    public static void Write(string path, FerriteZone zone, int firstLocation = 1)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(",", Columns)).Append("\r\n");
        var loc = firstLocation;
        foreach (var ch in zone.Channels)
        {
            var (duplex, offset) = Duplex(ch);
            var (tone, rTone, cTone) = Tones(ch);
            var step = FerriteCodeplug.StepHz(FerriteCodeplug.StepIndex(ch.RxHz, ch.TxHz)) / 1000.0;
            string[] row =
            [
                loc.ToString(CultureInfo.InvariantCulture),
                FerriteCodeplug.MapName(ch.Name),
                Mhz(ch.RxHz),
                duplex,
                offset,
                tone,
                rTone.ToString("0.0", CultureInfo.InvariantCulture),
                cTone.ToString("0.0", CultureInfo.InvariantCulture),
                "023", "NN", "023", "Tone->Tone",
                ch.Mode switch { FerriteMode.Am => "AM", FerriteMode.Nfm => "NFM", _ => "FM" },
                step.ToString("0.00", CultureInfo.InvariantCulture),
                ch.Skip ? "S" : "",
                ch.Power switch { FerritePower.High => "5.0W", FerritePower.Mid => "2.0W", _ => "1.0W" },
                zone.Name,
                "", "", "", "",
            ];
            sb.Append(string.Join(",", row.Select(Quote))).Append("\r\n");
            loc++;
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    private static (string Duplex, string Offset) Duplex(FerriteChannel ch)
    {
        if (ch.RxOnly) return ("off", "0.000000");
        if (ch.TxHz is not long tx || tx == ch.RxHz) return ("", "0.000000");
        var diff = tx - ch.RxHz;
        if (Math.Abs(diff) > 10_000_000) return ("split", Mhz(tx));
        return (diff > 0 ? "+" : "-", Mhz(Math.Abs(diff)));
    }

    private static (string Mode, double RTone, double CTone) Tones(FerriteChannel ch)
    {
        const double def = 88.5;
        return (ch.TxCtcssHz, ch.RxCtcssHz) switch
        {
            (double t, double r) when Math.Abs(t - r) < 0.05 => ("TSQL", t, t),
            (double t, null) => ("Tone", t, def),
            (double t, double r) => ("Cross", t, r),
            _ => ("", def, def),
        };
    }

    private static string Mhz(long hz) => (hz / 1_000_000.0).ToString("0.000000", CultureInfo.InvariantCulture);

    private static string Quote(string s) => s.Contains(',') || s.Contains('"') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
}
