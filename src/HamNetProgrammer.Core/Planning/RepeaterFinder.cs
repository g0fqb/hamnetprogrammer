using System.Globalization;
using HamNetProgrammer.Core.Radios.AnyTone;
using HamNetProgrammer.Core.Radios.Ferrite;
using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Core.Planning;

/// <summary>A repeater or voice gateway from ukrepeater.net. RxHz is what the radio listens on. ColorCode is set for DMR only.
/// One that does both analogue and DMR is listed once for each.</summary>
public sealed record NearbyRepeater(string Callsign, string ChannelName, string Place, long RxHz, long TxHz, double? ToneHz, int? ColorCode, double Km, string? Note)
{
    public string FrequencyMHz => (RxHz / 1e6).ToString("F4", CultureInfo.InvariantCulture);
    public bool IsDmr => ColorCode is not null;
    public string Tone => ColorCode is { } cc ? $"CC{cc}" : ToneHz is { } t ? t.ToString("F1", CultureInfo.InvariantCulture) : "-";
    public string Distance => $"{Km:0} km";
    public string Details => Note is null ? Place : $"{Place} ({Note})";
}

/// <summary>
/// Finds analogue and DMR 2 m and 70 cm repeaters near a place in ukrepeater.net's voice list (csvcreate8.php) and adds
/// them to a zone as ordinary channels. The list doesn't give talkgroups, so each DMR one
/// gets a single channel on talkgroup 9 slot 2, the usual one for local calls; others can be added by hand.
/// </summary>
public static class RepeaterFinder
{
    private const int LocalTalkgroup = 9, LocalSlot = 2;

    public static List<NearbyRepeater> Find(string listPath, double latitude, double longitude, double radiusKm, bool analogue = true, bool dmr = true)
    {
        var (header, rows) = FrequencyListReader.ReadCsv(listPath);
        int Col(string name) => Array.FindIndex(header, h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
        int call = Col("callsign"), band = Col("band"), tx = Col("TX MHz"), rx = Col("RX MHz"), modes = Col("modes"),
            where = Col("where"), ctcss = Col("ctcss"), colour = Col("dmrcc"), lat = Col("lat"), lon = Col("lon"), status = Col("status");
        if (new[] { call, band, tx, rx, modes, where, ctcss, colour, lat, lon, status }.Any(i => i < 0))
            throw new InvalidOperationException("This isn't the ukrepeater.net voice list.");

        var found = new List<NearbyRepeater>();
        foreach (var row in rows)
        {
            string Get(int i) => i < row.Length ? row[i].Trim() : "";
            double? Number(int i) => double.TryParse(Get(i), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

            if (Get(band).ToUpperInvariant() is not ("2M" or "70CM")) continue;
            bool addAnalogue = analogue && Get(modes).Contains('A'), addDmr = dmr && Get(modes).Contains('M');
            if (!addAnalogue && !addDmr) continue;
            if (Number(lat) is not { } la || Number(lon) is not { } lo || Number(tx) is not > 0) continue;
            var km = FrequencyListReader.DistanceKm(latitude, longitude, la, lo);
            if (km > radiusKm) continue;
            var state = Get(status).ToUpperInvariant();
            if (state.StartsWith("NOT")) continue;

            // The list gives the repeater's own transmit and receive, so they swap over for the radio.
            var listen = (long)Math.Round(Number(tx)!.Value * 1e6);
            var send = Number(rx) is > 0 and { } r ? (long)Math.Round(r * 1e6) : listen;

            var place = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Get(where).ToLowerInvariant());
            string? stateNote = state.StartsWith("REDUCED") ? "reduced output" : state.Length == 0 ? "status not listed" : null;
            void Add(double? toneHz, int? colorCode, string? note)
            {
                var all = string.Join(", ", new[] { note, stateNote }.Where(n => n is not null));
                found.Add(new NearbyRepeater(Get(call), "", place, listen, send, toneHz, colorCode, km, all.Length == 0 ? null : all));
            }

            if (addDmr)
            {
                var known = int.TryParse(Get(colour), out var cc) && cc is >= 0 and <= 15;
                Add(null, known ? cc : 1, known ? null : "colour code not listed, set to 1");
            }
            if (!addAnalogue) continue;

            string? toneNote = null;
            double? tone = Number(ctcss) is > 0 and { } t ? t : null;
            if (tone is null) toneNote = Get(ctcss).Length == 0 ? "no access tone listed" : $"needs {Get(ctcss)}, which isn't set";
            else if (CtcssTones.IndexForTone(tone) == CtcssTones.CustomIndex)
            {
                toneNote = $"unusual tone {Get(ctcss)}, not set";
                tone = null;
            }
            Add(tone, null, toneNote);
        }

        // A callsign can be on both bands from one site; its two channels need different names.
        var onBothBands = found.GroupBy(f => f.Callsign).Where(g => g.Select(f => f.RxHz).Distinct().Count() > 1).Select(g => g.Key).ToHashSet();
        return found.OrderBy(f => f.Km).ThenBy(f => f.RxHz).ThenBy(f => f.IsDmr)
            .Select(f => f with { ChannelName = MakeName(f, onBothBands.Contains(f.Callsign)) }).ToList();
    }

    // The radio shows 16 characters: the callsign, then as many whole words of the place as fit.
    private static string MakeName(NearbyRepeater repeater, bool withBand)
    {
        var name = repeater.Callsign + (repeater.IsDmr ? " DMR" : "") + (withBand ? repeater.RxHz < 200_000_000 ? " 2m" : " 70cm" : "");
        foreach (var word in repeater.Place.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (name.Length + 1 + word.Length > 16) break;
            name += " " + word;
        }
        return name.Length > 16 ? name[..16] : name;
    }

    /// <summary>Repeaters whose channel is in this zone already.</summary>
    public static HashSet<NearbyRepeater> AlreadyInZone(SqliteConnection db, long zoneId, IEnumerable<NearbyRepeater> repeaters)
    {
        var result = new HashSet<NearbyRepeater>();
        foreach (var repeater in repeaters)
            if (FindChannel(db, repeater, zoneId) is not null) result.Add(repeater);
        return result;
    }

    /// <summary>Adds the repeaters to the end of the zone, all or none. One that already has a channel is reused.</summary>
    /// <returns>How many channels were created, and how many existing ones were used.</returns>
    public static (int Created, int Reused) AddToZone(SqliteConnection db, long zoneId, IEnumerable<NearbyRepeater> repeaters)
    {
        using var tx = db.BeginTransaction();
        int created = 0, reused = 0;
        long? talkgroupId = null, radioIdId = null;
        foreach (var repeater in repeaters)
        {
            if (FindChannel(db, repeater, zoneId) is not null) continue;
            var channelId = FindChannel(db, repeater, null);
            if (channelId is null)
            {
                if (repeater.IsDmr)
                {
                    talkgroupId ??= GetOrCreateLocalTalkgroup(db);
                    radioIdId ??= Scalar(db, "SELECT Id FROM RadioIds ORDER BY Id LIMIT 1;");
                }
                using var insert = db.CreateCommand();
                insert.CommandText = """
                    INSERT INTO Channels (ChannelNumber, Name, Mode, RxFrequencyHz, TxFrequencyHz, Bandwidth, Power, ToneMode, CtcssHz,
                                          ColorCode, TimeSlot, ContactId, RadioIdId, ExtraAttributesJson)
                    VALUES ((SELECT COALESCE(MAX(ChannelNumber), 0) + 1 FROM Channels), $name, $type, $rx, $tx, '12.5 kHz', 'High', $mode, $tone,
                            $colour, $slot, $contact, $radioId, $extra);
                    SELECT last_insert_rowid();
                    """;
                insert.Parameters.AddWithValue("$name", repeater.ChannelName);
                insert.Parameters.AddWithValue("$rx", repeater.RxHz);
                insert.Parameters.AddWithValue("$tx", repeater.TxHz);
                insert.Parameters.AddWithValue("$type", repeater.IsDmr ? "Digital" : "Analog");
                insert.Parameters.AddWithValue("$colour", (object?)repeater.ColorCode ?? DBNull.Value);
                insert.Parameters.AddWithValue("$slot", repeater.IsDmr ? LocalSlot : DBNull.Value);
                insert.Parameters.AddWithValue("$contact", repeater.IsDmr ? (object?)talkgroupId ?? DBNull.Value : DBNull.Value);
                insert.Parameters.AddWithValue("$radioId", repeater.IsDmr ? (object?)radioIdId ?? DBNull.Value : DBNull.Value);
                // A gateway on one frequency needs the radio's simplex mode, as a hotspot does.
                insert.Parameters.AddWithValue("$extra", repeater.IsDmr && repeater.RxHz == repeater.TxHz ? """{"DMR Mode":"DMO Simplex"}""" : DBNull.Value);
                insert.Parameters.AddWithValue("$mode", repeater.ToneHz is null ? "Off" : "CTCSS");
                insert.Parameters.AddWithValue("$tone", (object?)repeater.ToneHz ?? DBNull.Value);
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

    private static long? Scalar(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar() as long?;
    }

    private static long GetOrCreateLocalTalkgroup(SqliteConnection db) =>
        Scalar(db, $"SELECT Id FROM Contacts WHERE DmrId = {LocalTalkgroup} AND CallType = 'Group' ORDER BY Network IS NOT NULL, Id LIMIT 1;")
        ?? Scalar(db, $"INSERT INTO Contacts (Name, CallType, DmrId) VALUES ('TG9 Local', 'Group', {LocalTalkgroup}); SELECT last_insert_rowid();")!.Value;

    // The same repeater: same type and frequencies, name starting with its callsign, and the same tone,
    // or for DMR the same colour code on the local talkgroup and slot.
    private static long? FindChannel(SqliteConnection db, NearbyRepeater repeater, long? inZone)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT c.Id FROM Channels c
            WHERE c.RxFrequencyHz = $rx AND c.TxFrequencyHz = $tx AND c.Name LIKE $call || '%'
              AND CASE WHEN $colour IS NULL
                    THEN c.Mode = 'Analog' AND (CASE WHEN c.ToneMode = 'CTCSS' THEN COALESCE(c.CtcssHz, 0) ELSE 0 END) = $tone
                    ELSE c.Mode = 'Digital' AND c.ColorCode = $colour AND c.TimeSlot = $slot
                         AND EXISTS (SELECT 1 FROM Contacts k WHERE k.Id = c.ContactId AND k.DmrId = $talkgroup AND k.CallType = 'Group') END
              AND ($zone IS NULL OR EXISTS (SELECT 1 FROM ZoneChannels zc WHERE zc.ZoneId = $zone AND zc.ChannelId = c.Id))
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$rx", repeater.RxHz);
        cmd.Parameters.AddWithValue("$tx", repeater.TxHz);
        cmd.Parameters.AddWithValue("$call", repeater.Callsign);
        cmd.Parameters.AddWithValue("$tone", repeater.ToneHz ?? 0);
        cmd.Parameters.AddWithValue("$colour", (object?)repeater.ColorCode ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$slot", LocalSlot);
        cmd.Parameters.AddWithValue("$talkgroup", LocalTalkgroup);
        cmd.Parameters.AddWithValue("$zone", (object?)inZone ?? DBNull.Value);
        return cmd.ExecuteScalar() as long?;
    }
}
