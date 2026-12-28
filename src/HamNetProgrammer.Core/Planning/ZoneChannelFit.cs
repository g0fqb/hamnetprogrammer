using System.Globalization;
using HamNetProgrammer.Core.Online;
using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Core.Planning;

/// <summary>A channel that could be added to a zone. <paramref name="Problem"/> is null if it will
/// work there and isn't there already. <paramref name="CanCopy"/> means a copy using the zone's own settings would work.</summary>
public sealed record ZoneCandidate(long ChannelId, int ChannelNumber, string Name, string FrequencyMHz, string? Problem, bool CanCopy,
    bool IsDigital, bool InAnyZone, long? ContactId)
{
    public string Type => IsDigital ? "Digital" : "Analogue";
}

/// <summary>
/// Works out whether a channel suits a zone. A zone normally stands for one hotspot or repeater, so
/// its channels share one frequency pair and colour code and differ only by talkgroup. That shared
/// setting is read from the channels already there rather than asked for as a separate profile,
/// which would be one more thing to fill in and get out of step.
///
/// A zone with no clear majority setting (PMR channels, a list of repeaters) is mixed on purpose, so
/// nothing is judged against it. Timeslot is never judged: a repeater zone rightly uses both.
/// </summary>
public static class ZoneChannelFit
{
    private sealed record Settings(string Mode, long RxHz, long TxHz, int? ColorCode);

    private sealed record Row(long Id, int Number, string Name, Settings Settings, int? TimeSlot, long? ContactId, bool InZone, bool InAnyZone);

    private static bool IsDigital(Settings s) => s.Mode == "Digital";

    public static List<ZoneCandidate> GetCandidates(SqliteConnection db, long zoneId)
    {
        var rows = LoadRows(db, zoneId);
        var members = rows.Where(r => r.InZone).ToList();
        var main = FindMainSettings(members);
        var accepted = members.Select(m => m.Settings).ToHashSet();
        var talkGroupsInZone = members.Where(m => m.ContactId is not null && IsDigital(m.Settings)).ToLookup(m => m.ContactId!.Value);

        var network = NetworkDirectory.GetZoneNetwork(db, zoneId);
        var networkProblems = network is null ? []
            : NetworkDirectory.FindProblems(db, network).ToDictionary(p => p.ChannelId, p => p.Reason);

        var result = new List<ZoneCandidate>();
        foreach (var row in rows.Where(r => !r.InZone))
        {
            var settingsProblem = main is null || accepted.Contains(row.Settings) ? null : Describe(row.Settings, main);
            networkProblems.TryGetValue(row.Id, out var networkProblem);
            string? duplicate = null;
            // A channel that fits is only a duplicate on the same timeslot: a repeater zone can
            // rightly carry one talkgroup on both.
            if (row.ContactId is { } id && IsDigital(row.Settings)
                && talkGroupsInZone[id].FirstOrDefault(m => settingsProblem is not null || m.TimeSlot == row.TimeSlot) is { } existing)
                duplicate = $"talkgroup already here as {existing.Name}";

            var noTalkGroup = main is not null && IsDigital(row.Settings) && row.ContactId is null ? "no talkgroup set" : null;
            var problems = new[] { settingsProblem, networkProblem, duplicate, noTalkGroup }.Where(p => p is not null).ToList();
            result.Add(new ZoneCandidate(row.Id, row.Number, row.Name, Mhz(row.Settings.RxHz),
                problems.Count == 0 ? null : string.Join("; ", problems),
                CanCopy: settingsProblem is not null && networkProblem is null && duplicate is null
                    && IsDigital(main!) && IsDigital(row.Settings) && row.ContactId is not null,
                IsDigital(row.Settings), row.InAnyZone, row.ContactId));
        }
        return result;
    }

    /// <summary>What the zone is set up for, for showing to the user, or null if it is mixed or empty.</summary>
    public static string? DescribeZone(SqliteConnection db, long zoneId) =>
        FindMainSettings(LoadRows(db, zoneId).Where(r => r.InZone).ToList()) is not { } main ? null
            : main.RxHz == main.TxHz ? $"{Mhz(main.RxHz)} MHz{ColorCodeText(main)}"
            : $"{Mhz(main.RxHz)} MHz (transmit {Mhz(main.TxHz)}){ColorCodeText(main)}";

    public static int CountChannels(SqliteConnection db, long zoneId)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM ZoneChannels WHERE ZoneId = $zone;";
        cmd.Parameters.AddWithValue("$zone", zoneId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>Adds several channels to the end of the zone, in the order given, all or none. With
    /// <paramref name="copyUnsuitable"/> the ones that won't work there are copied using the zone's own settings
    /// instead - once per talkgroup, since those copies would all be the same.</summary>
    /// <returns>How many were added as they are, and how many were copied.</returns>
    public static (int Added, int Copied) AddChannels(SqliteConnection db, long zoneId, IReadOnlyList<ZoneCandidate> channels, bool copyUnsuitable)
    {
        using var tx = db.BeginTransaction();
        int added = 0, copied = 0;
        var copiedTalkGroups = new HashSet<long>();
        foreach (var channel in channels)
        {
            if (copyUnsuitable && channel.Problem is not null)
            {
                if (!channel.CanCopy || !copiedTalkGroups.Add(channel.ContactId!.Value)) continue;
                CopyChannel(db, zoneId, channel.ChannelId);
                copied++;
                continue;
            }
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO ZoneChannels (ZoneId, ChannelId, Position)
                VALUES ($zone, $channel, (SELECT COALESCE(MAX(Position) + 1, 0) FROM ZoneChannels WHERE ZoneId = $zone));
                """;
            cmd.Parameters.AddWithValue("$zone", zoneId);
            cmd.Parameters.AddWithValue("$channel", channel.ChannelId);
            cmd.ExecuteNonQuery();
            added++;
        }
        tx.Commit();
        return (added, copied);
    }

    /// <summary>Creates a new channel in the zone for the source channel's talkgroup, taking
    /// everything else from the zone's own channels. The source is left alone.</summary>
    public static string CopyIntoZone(SqliteConnection db, long zoneId, long sourceChannelId)
    {
        using var tx = db.BeginTransaction();
        var (_, name) = CopyChannel(db, zoneId, sourceChannelId);
        tx.Commit();
        return name;
    }

    /// <summary>True if the zone's channels mostly share one digital setting, so a copy has something to follow.</summary>
    internal static bool HasDigitalSettings(SqliteConnection db, long zoneId) =>
        FindMainSettings(LoadRows(db, zoneId).Where(r => r.InZone).ToList()) is { } main && IsDigital(main);

    /// <summary><see cref="CopyIntoZone"/> inside the caller's transaction.</summary>
    internal static (long Id, string Name) CopyChannel(SqliteConnection db, long zoneId, long sourceChannelId)
    {
        var rows = LoadRows(db, zoneId);
        var members = rows.Where(r => r.InZone).ToList();
        var main = FindMainSettings(members) ?? throw new InvalidOperationException("This zone's channels don't share one setting to copy.");
        var pattern = members.First(m => m.Settings == main);
        var source = rows.First(r => r.Id == sourceChannelId);

        string Text(string sql, params (string, object)[] parameters)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (key, value) in parameters) cmd.Parameters.AddWithValue(key, value);
            return Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
        }

        // "Home-UK" copied into shark4 becomes "shark4-UK".
        var zoneName = Text("SELECT Name FROM Zones WHERE Id = $id;", ("$id", zoneId));
        var sourceZone = Text("""
            SELECT z.Name FROM ZoneChannels zc JOIN Zones z ON z.Id = zc.ZoneId
            WHERE zc.ChannelId = $id AND $name LIKE z.Name || '-%' ORDER BY LENGTH(z.Name) DESC LIMIT 1;
            """, ("$id", sourceChannelId), ("$name", source.Name));
        var suffix = sourceZone.Length > 0 ? source.Name[(sourceZone.Length + 1)..] : source.Name;
        var name = $"{zoneName}-{suffix}";
        if (name.Length > 16) name = name[..16];

        var newId = Text("""
            INSERT INTO Channels
                (ChannelNumber, Name, Mode, RxFrequencyHz, TxFrequencyHz, Bandwidth, Power, AdmitCriteria, ColorCode, TimeSlot,
                 ContactId, RadioIdId, ScanListId, GroupListId, ToneMode, CtcssHz, RxCtcssHz, DcsCode, RxDcsCode, RxOnly)
            SELECT (SELECT MAX(ChannelNumber) + 1 FROM Channels), $name, Mode, RxFrequencyHz, TxFrequencyHz, Bandwidth, Power,
                 AdmitCriteria, ColorCode, TimeSlot, $contactId, RadioIdId, ScanListId, GroupListId, ToneMode, CtcssHz, RxCtcssHz,
                 DcsCode, RxDcsCode, RxOnly
            FROM Channels WHERE Id = $pattern;
            SELECT last_insert_rowid();
            """, ("$name", name), ("$contactId", source.ContactId!.Value), ("$pattern", pattern.Id));
        Text("""
            INSERT INTO ZoneChannels (ZoneId, ChannelId, Position)
            VALUES ($zone, $channel, (SELECT COALESCE(MAX(Position) + 1, 0) FROM ZoneChannels WHERE ZoneId = $zone));
            """, ("$zone", zoneId), ("$channel", long.Parse(newId, CultureInfo.InvariantCulture)));
        return (long.Parse(newId, CultureInfo.InvariantCulture), name);
    }

    // Shared by more than half the zone's channels, or the zone counts as mixed.
    private static Settings? FindMainSettings(List<Row> members)
    {
        var largest = members.GroupBy(m => m.Settings).OrderByDescending(g => g.Count()).FirstOrDefault();
        return largest is not null && largest.Count() * 2 > members.Count ? largest.Key : null;
    }

    private static string Describe(Settings channel, Settings zone)
    {
        if (channel.Mode != zone.Mode) return IsDigital(channel) ? "digital, this zone is analogue" : "analogue, this zone is digital";
        if (channel.RxHz != zone.RxHz) return $"on {Mhz(channel.RxHz)}, this zone is on {Mhz(zone.RxHz)}";
        if (channel.TxHz != zone.TxHz) return $"transmits on {Mhz(channel.TxHz)}, this zone uses {Mhz(zone.TxHz)}";
        return $"colour code {channel.ColorCode}, this zone uses {zone.ColorCode}";
    }

    private static string ColorCodeText(Settings s) => IsDigital(s) && s.ColorCode is { } cc ? $", colour code {cc}" : "";

    private static string Mhz(long hz) => (hz / 1_000_000.0).ToString("F4", CultureInfo.InvariantCulture);

    private static List<Row> LoadRows(SqliteConnection db, long zoneId)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT c.Id, c.ChannelNumber, c.Name, c.Mode, c.RxFrequencyHz, c.TxFrequencyHz, c.ColorCode, c.TimeSlot, c.ContactId,
                   EXISTS (SELECT 1 FROM ZoneChannels zc WHERE zc.ZoneId = $zone AND zc.ChannelId = c.Id),
                   EXISTS (SELECT 1 FROM ZoneChannels zc WHERE zc.ChannelId = c.Id)
            FROM Channels c ORDER BY c.ChannelNumber;
            """;
        cmd.Parameters.AddWithValue("$zone", zoneId);
        using var reader = cmd.ExecuteReader();
        var rows = new List<Row>();
        while (reader.Read())
        {
            var mode = reader.GetString(3);
            // Colour code means nothing on an analogue channel.
            int? colorCode = mode == "Digital" && !reader.IsDBNull(6) ? reader.GetInt32(6) : null;
            rows.Add(new Row(reader.GetInt64(0), reader.GetInt32(1), reader.GetString(2),
                new Settings(mode, reader.GetInt64(4), reader.GetInt64(5), colorCode),
                reader.IsDBNull(7) ? null : reader.GetInt32(7), reader.IsDBNull(8) ? null : reader.GetInt64(8), reader.GetInt64(9) != 0, reader.GetInt64(10) != 0));
        }
        return rows;
    }
}
