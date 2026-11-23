using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HamNetProgrammer.Core.Radios.Ferrite;

/// <summary>Ferrite channel modes (record byte 24). FM is 25 kHz wide, NFM 12.5 kHz, AM receive only.</summary>
public enum FerriteMode : byte { Fm = 0, Nfm = 1, Am = 2 }

public enum FerritePower : byte { Low = 0, Mid = 1, High = 2 }

/// <summary>
/// One channel for a radio running Ferrite firmware (Radtel RT-950 Pro). Frequencies in Hz; TxHz null = simplex.
/// CTCSS tones in Hz (null = none). Comment is carried into the CHIRP CSV only.
/// </summary>
public sealed record FerriteChannel(string Name, long RxHz, FerriteMode Mode)
{
    public long? TxHz { get; init; }
    public double? TxCtcssHz { get; init; }
    public double? RxCtcssHz { get; init; }
    public FerritePower Power { get; init; } = FerritePower.High;
    public bool RxOnly { get; init; }
    public bool Skip { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public string? Comment { get; init; }
}

public sealed record FerriteZone(string Name, IReadOnlyList<FerriteChannel> Channels)
{
    /// <summary>Include the zone in the radio's "scan all" set.</summary>
    public bool ScanAll { get; init; } = true;
}

/// <summary>
/// Writes Ferrite Console's <c>.ferrite</c> codeplug (format version 2, channels part version 2), documented at
/// https://ferritefw.dev/dev/codeplug/ and cross-checked against Console's own fixture
/// (console/core/tests/fixtures/codeplug/channels.json): a ZIP holding manifest.json and channels.json, each
/// channel and zone carried as the radio's own record bytes in lowercase hex, little-endian.
///
/// Console opens the file as unwritten changes and runs the radio's own checks on every record before it writes
/// anything, so a record this class gets wrong is refused by Console rather than written to the radio.
/// </summary>
public static class FerriteCodeplug
{
    public const int MaxChannels = 4000;
    public const int MaxZones = 512;
    /// <summary>CHAN-35: a zone holds at most 256 channels.</summary>
    public const int ZoneCapacity = 256;
    public const int ChannelRecordLength = 41;
    public const int ZoneRecordLength = 26;
    private const ushort NoZone = 0xFFFF;
    private const ushort NoPriority = 0xFFFF;

    /// <summary>Step table (record byte 35), in Hz. 8.33 kHz is stored as 8330.</summary>
    private static readonly int[] StepsHz = [10, 50, 100, 500, 1000, 2500, 5000, 6250, 8330, 10000, 12500, 25000, 50000, 100000];

    /// <summary>CHAN-31 name set: A-Z, a-z, 0-9, space and these; anything else becomes '-'.</summary>
    private const string NameSymbols = "-./_#+&()'!";

    public sealed record BuildResult(IReadOnlyList<FerriteZone> Zones, IReadOnlyList<string> Notes);

    /// <summary>
    /// Splits zones over 256 channels into "Name 2", "Name 3" ... (as Console itself does on open) and enforces the
    /// radio's totals. Returns the zones as they will be written.
    /// </summary>
    public static BuildResult Plan(IEnumerable<FerriteZone> zones)
    {
        var notes = new List<string>();
        var result = new List<FerriteZone>();
        var total = 0;
        foreach (var zone in zones)
        {
            if (zone.Channels.Count == 0) { notes.Add($"zone '{zone.Name}': empty, left out"); continue; }
            var parts = zone.Channels.Chunk(ZoneCapacity).ToList();
            for (var i = 0; i < parts.Count; i++)
            {
                var name = i == 0 ? zone.Name : SuffixName(zone.Name, $" {i + 1}");
                var chans = parts[i].ToList();
                if (total + chans.Count > MaxChannels)
                {
                    chans = chans.Take(MaxChannels - total).ToList();
                    notes.Add($"zone '{name}': radio holds {MaxChannels} channels, {parts[i].Length - chans.Count} dropped");
                }
                if (result.Count == MaxZones) { notes.Add($"zone '{name}': radio holds {MaxZones} zones, dropped"); continue; }
                if (chans.Count == 0) continue;
                result.Add(zone with { Name = name, Channels = chans });
                total += chans.Count;
            }
            if (parts.Count > 1)
                notes.Add($"zone '{zone.Name}': {zone.Channels.Count} channels split over {parts.Count} zones of up to {ZoneCapacity}");
        }
        return new BuildResult(result, notes);
    }

    /// <summary>Writes the .ferrite file. Channels are numbered 1.. in zone order.</summary>
    public static void Write(string path, IReadOnlyList<FerriteZone> plannedZones, string? callsign, string writerVersion)
    {
        var now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        var radio = new JsonObject();
        if (!string.IsNullOrWhiteSpace(callsign)) radio["callsign"] = callsign.Trim().ToUpperInvariant();

        var manifest = new JsonObject
        {
            ["format"] = "ferrite-codeplug",
            ["version"] = 2,
            ["created"] = now,
            ["console"] = writerVersion,
            ["radio"] = radio.DeepClone(),
            ["parts"] = new JsonArray("channels"),
        };

        var zonesJson = new JsonArray();
        var channelsJson = new JsonArray();
        var number = 1;
        for (var z = 0; z < plannedZones.Count; z++)
        {
            var zone = plannedZones[z];
            zonesJson.Add(new JsonObject
            {
                ["number"] = z + 1,
                ["name"] = MapName(zone.Name),
                ["record"] = Convert.ToHexStringLower(EncodeZone(zone)),
            });
            foreach (var ch in zone.Channels)
            {
                var entry = new JsonObject
                {
                    ["number"] = number,
                    ["name"] = MapName(ch.Name),
                    ["record"] = Convert.ToHexStringLower(EncodeChannel(number, (ushort)z, ch)),
                };
                if (ch.Latitude is double lat && ch.Longitude is double lon && (lat != 0 || lon != 0))
                    entry["pos"] = new JsonArray(Math.Round(lat, 7), Math.Round(lon, 7));
                channelsJson.Add(entry);
                number++;
            }
        }

        var channelsPart = new JsonObject
        {
            ["format"] = "ferrite-console-channels",
            ["version"] = 2,
            ["saved"] = now,
            ["radio"] = radio.DeepClone(),
            ["zones"] = zonesJson,
            ["channels"] = channelsJson,
        };

        var options = new JsonSerializerOptions { WriteIndented = true };
        using var file = File.Create(path);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        WriteEntry(zip, "manifest.json", manifest.ToJsonString(options));
        WriteEntry(zip, "channels.json", channelsPart.ToJsonString(options));
    }

    private static void WriteEntry(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var s = entry.Open();
        var bytes = new UTF8Encoding(false).GetBytes(text);
        s.Write(bytes);
    }

    /// <summary>The 41-byte channel record (link protocol 3).</summary>
    public static byte[] EncodeChannel(int number, ushort zoneIndex, FerriteChannel ch)
    {
        if (number is < 1 or > MaxChannels) throw new ArgumentOutOfRangeException(nameof(number));
        var b = new byte[ChannelRecordLength];
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(0), (ushort)(number - 1));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), zoneIndex);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), checked((uint)Ten(ch.RxHz)));
        Encoding.ASCII.GetBytes(MapName(ch.Name)).CopyTo(b, 8);
        b[24] = (byte)ch.Mode;
        b[25] = ch.Mode == FerriteMode.Nfm ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(26), Ctcss(ch.RxCtcssHz));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(28), Ctcss(ch.TxCtcssHz));

        byte revSplit = 0;
        var offset = 0;
        if (ch.TxHz is long tx && tx != ch.RxHz)
        {
            var diff = Ten(tx) - Ten(ch.RxHz);
            if (Math.Abs(diff) <= 1_000_000) offset = (int)diff;   // shift up to 10 MHz
            else { offset = checked((int)Ten(tx)); revSplit = 0b10; } // split: offset holds the TX frequency
        }
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(30), offset);
        b[34] = (byte)ch.Power;
        b[35] = StepIndex(ch.RxHz, ch.TxHz);
        b[36] = 10; // squelch: Global
        b[37] = 0;  // busy lockout off
        b[38] = revSplit;
        byte flags = 0;
        if (ch.Skip) flags |= 0x01;
        if (ch.RxOnly) flags |= 0x04;
        b[39] = flags;
        b[40] = 0;  // end tone + tail: Global
        return b;
    }

    /// <summary>The 26-byte zone record: shown, scan-all as asked, radio's resume/dwell, no priority channels.</summary>
    public static byte[] EncodeZone(FerriteZone zone)
    {
        var b = new byte[ZoneRecordLength];
        var name = MapName(zone.Name);
        if (name.Length == 0) name = "Zone";
        Encoding.ASCII.GetBytes(name).CopyTo(b, 0);
        b[16] = zone.ScanAll ? (byte)1 : (byte)0;
        b[17] = 1;   // shown
        b[18] = 0;   // by distance
        b[19] = 0;   // resume: radio's rule
        b[20] = 255; // dwell: radio's
        b[21] = 0;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(22), NoPriority);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(24), NoPriority);
        return b;
    }

    /// <summary>A name in the radio's set (CHAN-31), at most 16 characters, trailing spaces trimmed.</summary>
    public static string MapName(string name)
    {
        var sb = new StringBuilder(16);
        foreach (var c in name.Trim())
        {
            if (sb.Length == 16) break;
            sb.Append(c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or ' ' || NameSymbols.Contains(c) ? c : '-');
        }
        return sb.ToString().TrimEnd();
    }

    private static string SuffixName(string name, string suffix)
    {
        var mapped = MapName(name);
        return (mapped.Length + suffix.Length > 16 ? mapped[..(16 - suffix.Length)].TrimEnd() : mapped) + suffix;
    }

    /// <summary>
    /// The channel's tuning step: the first of the usual channel steps (12.5, 25, 6.25, 5, 10 kHz ...) that both
    /// frequencies sit on, so the channel is on its grid and the dial moves in a sensible step from it. 8.33 kHz
    /// is not an exact Hz grid, so it is never chosen.
    /// </summary>
    public static byte StepIndex(long rxHz, long? txHz = null)
    {
        int[] preferred = [12500, 25000, 6250, 5000, 10000, 2500, 1000, 500, 100, 50, 10];
        foreach (var step in preferred)
            if (rxHz % step == 0 && (txHz is not long t || t % step == 0))
                return (byte)Array.IndexOf(StepsHz, step);
        return 0;
    }

    public static long StepHz(byte index) => StepsHz[index];

    private static long Ten(long hz)
    {
        if (hz % 10 != 0) throw new ArgumentException($"{hz} Hz is finer than the radio's 10 Hz resolution");
        return hz / 10;
    }

    private static ushort Ctcss(double? hz)
    {
        if (hz is not double f || f <= 0) return 0;
        var t = (int)Math.Round(f * 10);
        if (t is < 600 or > 2600) throw new ArgumentOutOfRangeException(nameof(hz), f, "CTCSS must be 60.0-260.0 Hz");
        return (ushort)t;
    }
}
