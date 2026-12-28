using HamNetProgrammer.Core.Import;
using HamNetProgrammer.Core.Radios.Ferrite;
using HamNetProgrammer.Core.Radios.Uniden;
using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Core.Planning;

/// <summary>
/// Puts the user's own frequencies (kept in the scanner library) on the other radios, always receive-only:
/// they are for listening, and mostly belong to services nobody else may transmit to.
/// </summary>
public static class MyFrequencyZones
{
    public const string UngroupedZoneName = "My Frequencies";

    /// <summary>What an AT-D878UV can tune and hear: 2 m and 70 cm sides, FM only.</summary>
    public static bool SuitsAnyTone(MyFrequency f) =>
        f.Modulation != Bc125Modulation.Am
        && f.FrequencyHz is (>= 136_000_000 and <= 174_000_000) or (>= 400_000_000 and <= 480_000_000);

    public static HashSet<MyFrequency> AlreadyInZone(SqliteConnection db, long zoneId, IEnumerable<MyFrequency> frequencies) =>
        frequencies.Where(f => FindChannel(db, f, zoneId) is not null).ToHashSet();

    /// <summary>Adds them to the end of the zone as receive-only analogue channels, all or none. One that already
    /// has a receive-only channel is reused.</summary>
    public static (int Created, int Reused) AddToZone(SqliteConnection db, long zoneId, IEnumerable<MyFrequency> frequencies)
    {
        using var tx = db.BeginTransaction();
        int created = 0, reused = 0;
        foreach (var f in frequencies)
        {
            if (!SuitsAnyTone(f)) throw new ArgumentException($"{f.Name} is outside what this radio can receive.", nameof(frequencies));
            if (FindChannel(db, f, zoneId) is not null) continue;
            var channelId = FindChannel(db, f, null);
            if (channelId is null)
            {
                using var insert = db.CreateCommand();
                insert.CommandText = """
                    INSERT INTO Channels (ChannelNumber, Name, Mode, RxFrequencyHz, TxFrequencyHz, Bandwidth, Power, ToneMode, RxOnly)
                    VALUES ((SELECT COALESCE(MAX(ChannelNumber), 0) + 1 FROM Channels), $name, 'Analog', $hz, $hz, $width, 'Low', 'Off', 1);
                    SELECT last_insert_rowid();
                    """;
                insert.Parameters.AddWithValue("$name", f.Name);
                insert.Parameters.AddWithValue("$hz", RadioHz(f));
                insert.Parameters.AddWithValue("$width", f.Modulation == Bc125Modulation.Fm ? "25 kHz" : "12.5 kHz");
                channelId = (long)insert.ExecuteScalar()!;
                created++;
            }
            else reused++;

            using var member = db.CreateCommand();
            member.CommandText = """
                INSERT INTO ZoneChannels (ZoneId, ChannelId, Position)
                VALUES ($zone, $channel, (SELECT COALESCE(MAX(Position) + 1, 0) FROM ZoneChannels WHERE ZoneId = $zone));
                """;
            member.Parameters.AddWithValue("$zone", zoneId);
            member.Parameters.AddWithValue("$channel", channelId.Value);
            member.ExecuteNonQuery();
        }
        tx.Commit();
        return (created, reused);
    }

    /// <summary>One RT-950 Pro zone per group, in name order.</summary>
    public static (List<FerriteZone> Zones, List<string> Notes) ToFerriteZones(IEnumerable<MyFrequency> frequencies)
    {
        var notes = new List<string>();
        var zones = new List<FerriteZone>();
        foreach (var group in frequencies.GroupBy(f => f.Group.Trim(), StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var zoneName = group.Key.Length > 0 ? group.Key : UngroupedZoneName;
            var channels = new List<FerriteChannel>();
            foreach (var f in group.OrderBy(f => f.FrequencyHz).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (!FrequencyListReader.InRadioRange(f.FrequencyHz))
                {
                    notes.Add($"{zoneName}: {f.FrequencyHz / 1e6:0.0000} MHz {f.Name}: outside the radio's channel range, skipped");
                    continue;
                }
                var mode = f.Modulation switch
                {
                    Bc125Modulation.Am => FerriteMode.Am,
                    Bc125Modulation.Fm => FerriteMode.Fm,
                    Bc125Modulation.Auto when FrequencyListReader.IsAirband(f.FrequencyHz) => FerriteMode.Am,
                    _ => FerriteMode.Nfm,
                };
                channels.Add(new FerriteChannel(f.Name, RadioHz(f), mode) { RxOnly = true, Comment = f.Notes });
            }
            zones.Add(new FerriteZone(zoneName, channels));
        }
        return (zones, notes);
    }

    // The scanner keeps 100 Hz steps, so 446.00625 is held as 446.0062. These radios can have the exact 6.25 kHz channel.
    private static long RadioHz(MyFrequency f)
    {
        var channel = (long)Math.Round(f.FrequencyHz / 6250.0) * 6250;
        return Math.Abs(channel - f.FrequencyHz) <= 50 ? channel : f.FrequencyHz;
    }

    private static long? FindChannel(SqliteConnection db, MyFrequency f, long? inZone)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT c.Id FROM Channels c
            WHERE c.RxOnly = 1 AND c.Mode = 'Analog' AND c.RxFrequencyHz = $hz AND c.Name = $name
              AND ($zone IS NULL OR EXISTS (SELECT 1 FROM ZoneChannels zc WHERE zc.ZoneId = $zone AND zc.ChannelId = c.Id))
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$hz", RadioHz(f));
        cmd.Parameters.AddWithValue("$name", f.Name);
        cmd.Parameters.AddWithValue("$zone", (object?)inZone ?? DBNull.Value);
        return cmd.ExecuteScalar() as long?;
    }
}
