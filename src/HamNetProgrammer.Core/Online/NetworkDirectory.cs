using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Core.Online;

/// <summary>A channel whose talkgroup will not work on its zone's network, and why.</summary>
public sealed record ZoneNetworkProblem(long ChannelId, string ChannelName, string Reason);

/// <summary>
/// Knows which talkgroups exist on which DMR network. A zone normally stands for one hotspot, and a
/// hotspot is on one network at a time, so a zone's Network decides which talkgroups are offered for
/// it and which of its existing channels get flagged.
///
/// The radio itself has no notion of a network: a talkgroup is just a number there. So this never
/// changes what is written, only what the app offers and warns about.
/// </summary>
public static class NetworkDirectory
{
    public const string Brandmeister = "Brandmeister";
    public const string FreeDmr = "FreeDMR";
    public const string Tgif = "TGIF";

    public static readonly IReadOnlyList<string> Networks = [Brandmeister, FreeDmr, Tgif];

    /// <summary>The networks a zone can be set to: the known ones, plus any the server has since
    /// started supplying a list for.</summary>
    public static List<string> GetNetworks(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT Network FROM NetworkTalkGroups ORDER BY Network;";
        using var reader = cmd.ExecuteReader();
        var stored = new List<string>();
        while (reader.Read()) stored.Add(reader.GetString(0));
        return Networks.Union(stored).ToList();
    }

    /// <summary>Numbers with a job of their own that the networks do not reliably list: 1-9 are
    /// local to the hotspot or repeater, 4000 unlinks, 9990 is the echo test.</summary>
    private static bool IsSpecialNumber(long dmrId) => dmrId is (>= 1 and <= 9) or 4000 or 9990;

    /// <summary>Replaces the stored list of each network present in <paramref name="fetched"/>. A
    /// network that is absent (its site was down) keeps the list it already had.</summary>
    public static void Save(SqliteConnection db, IReadOnlyList<NetworkTalkGroup> fetched)
    {
        using var tx = db.BeginTransaction();
        foreach (var group in fetched.GroupBy(t => t.Network))
        {
            using (var delete = db.CreateCommand())
            {
                delete.Transaction = tx;
                delete.CommandText = "DELETE FROM NetworkTalkGroups WHERE Network = $network;";
                delete.Parameters.AddWithValue("$network", group.Key);
                delete.ExecuteNonQuery();
            }
            using var insert = db.CreateCommand();
            insert.Transaction = tx;
            insert.CommandText = "INSERT OR IGNORE INTO NetworkTalkGroups (Network, DmrId, Name) VALUES ($network, $dmrId, $name);";
            insert.Parameters.AddWithValue("$network", group.Key);
            var dmrId = insert.Parameters.Add("$dmrId", SqliteType.Integer);
            var name = insert.Parameters.Add("$name", SqliteType.Text);
            foreach (var tg in group)
            {
                dmrId.Value = tg.DmrId;
                name.Value = tg.Name;
                insert.ExecuteNonQuery();
            }
        }
        tx.Commit();
    }

    /// <param name="network">One network, or null for all of them.</param>
    public static List<NetworkTalkGroup> Load(SqliteConnection db, string? network = null)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT DmrId, Name, Network FROM NetworkTalkGroups WHERE $network IS NULL OR Network = $network ORDER BY DmrId;";
        cmd.Parameters.AddWithValue("$network", (object?)network ?? DBNull.Value);
        using var reader = cmd.ExecuteReader();
        var result = new List<NetworkTalkGroup>();
        while (reader.Read()) result.Add(new NetworkTalkGroup(reader.GetInt64(0), reader.GetString(1), reader.GetString(2)));
        return result;
    }

    public static string? GetZoneNetwork(SqliteConnection db, long zoneId)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Network FROM Zones WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", zoneId);
        return cmd.ExecuteScalar() as string;
    }

    /// <summary>The network to use when editing a channel: the one its zones agree on, or null if
    /// none is set or they differ.</summary>
    public static string? GetChannelNetwork(SqliteConnection db, long channelId)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT MIN(z.Network) FROM ZoneChannels zc JOIN Zones z ON z.Id = zc.ZoneId
            WHERE zc.ChannelId = $id AND z.Network IS NOT NULL HAVING COUNT(DISTINCT z.Network) = 1;
            """;
        cmd.Parameters.AddWithValue("$id", channelId);
        return cmd.ExecuteScalar() as string;
    }

    /// <summary>Channels whose talkgroup will not work on <paramref name="network"/>.</summary>
    /// <param name="zoneId">Limit to one zone, or null for every channel in the codeplug.</param>
    public static List<ZoneNetworkProblem> FindProblems(SqliteConnection db, string network, long? zoneId = null)
    {
        var known = Load(db, network).Select(t => t.DmrId).ToHashSet();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT c.Id, c.Name, ct.Name, ct.DmrId
            FROM Channels c JOIN Contacts ct ON ct.Id = c.ContactId
            WHERE c.Mode = 'Digital' AND ct.CallType = 'Group'
              AND ($zoneId IS NULL OR c.Id IN (SELECT ChannelId FROM ZoneChannels WHERE ZoneId = $zoneId))
            ORDER BY c.ChannelNumber;
            """;
        cmd.Parameters.AddWithValue("$zoneId", (object?)zoneId ?? DBNull.Value);
        using var reader = cmd.ExecuteReader();
        var problems = new List<ZoneNetworkProblem>();
        while (reader.Read())
        {
            string reason;
            if (reader.IsDBNull(3)) reason = "no talkgroup number";
            // Without the network's list there is nothing to judge a number against.
            else if (known.Count == 0 || known.Contains(reader.GetInt64(3)) || IsSpecialNumber(reader.GetInt64(3))) continue;
            else reason = $"not listed on {network}";
            problems.Add(new ZoneNetworkProblem(reader.GetInt64(0), reader.GetString(1), reason));
        }
        return problems;
    }
}
