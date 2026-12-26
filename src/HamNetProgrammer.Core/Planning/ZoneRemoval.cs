using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Core.Planning;

/// <summary>What goes when a zone is deleted along with everything that only it used.
/// <paramref name="Kept"/> says, in words for the user, which of its channels stay and why.</summary>
public sealed record ZoneRemovalPlan(long ZoneId, IReadOnlyList<long> Channels, IReadOnlyList<long> ScanLists,
    IReadOnlyList<long> GroupLists, IReadOnlyList<long> RoamingZones, int RoamingEntries, int OtherScanListEntries, IReadOnlyList<string> Kept);

/// <summary>
/// Deletes a zone together with its channels, scan list, receive group list and roaming entries, for
/// when a hotspot is gone for good. A channel stays if another zone has it, if APRS reports go out on it,
/// or if it's a priority channel of a scan list that stays. A list only goes if nothing left uses it.
/// </summary>
public static class ZoneRemoval
{
    public static ZoneRemovalPlan Plan(SqliteConnection db, long zoneId)
    {
        HashSet<long> Ids(string sql)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$zone", zoneId);
            using var reader = cmd.ExecuteReader();
            var ids = new HashSet<long>();
            while (reader.Read()) ids.Add(reader.GetInt64(0));
            return ids;
        }

        var kept = new List<string>();
        var going = Ids("SELECT ChannelId FROM ZoneChannels WHERE ZoneId = $zone;");

        void Keep(HashSet<long> channels, string why)
        {
            foreach (var id in going.Where(channels.Contains).ToList())
            {
                using var cmd = db.CreateCommand();
                cmd.CommandText = "SELECT Name FROM Channels WHERE Id = $id;";
                cmd.Parameters.AddWithValue("$id", id);
                kept.Add($"{cmd.ExecuteScalar()} ({why})");
                going.Remove(id);
            }
        }

        Keep(Ids("SELECT ChannelId FROM ZoneChannels WHERE ZoneId <> $zone;"), "also in another zone");
        Keep(Ids("SELECT AprsReportChannelId FROM RadioSettings WHERE AprsReportChannelId IS NOT NULL;"), "used for APRS reports");

        // Keeping a priority channel can mean its own list has to stay too, so go round until it settles.
        HashSet<long> scanLists;
        while (true)
        {
            scanLists = UnusedOnceGone("ScanLists", "ScanListId", "ScanListChannels");
            var before = going.Count;
            Keep(Ids($"""
                SELECT PriorityChannel1Id FROM ScanLists WHERE PriorityChannel1Id IS NOT NULL AND Id NOT IN ({List(scanLists)})
                UNION SELECT PriorityChannel2Id FROM ScanLists WHERE PriorityChannel2Id IS NOT NULL AND Id NOT IN ({List(scanLists)});
                """), "priority channel of another scan list");
            if (going.Count == before) break;
        }
        var groupLists = UnusedOnceGone("GroupLists", "GroupListId", null);
        var roamingZones = Ids($"""
            SELECT RoamingZoneId FROM RoamingZoneChannels GROUP BY RoamingZoneId
            HAVING SUM(ChannelId NOT IN ({List(going)})) = 0;
            """);

        return new ZoneRemovalPlan(zoneId, going.ToList(), scanLists.ToList(), groupLists.ToList(), roamingZones.ToList(),
            Count($"SELECT COUNT(*) FROM RoamingZoneChannels WHERE ChannelId IN ({List(going)});"),
            Count($"SELECT COUNT(*) FROM ScanListChannels WHERE ChannelId IN ({List(going)}) AND ScanListId NOT IN ({List(scanLists)});"),
            kept);

        // Lists used by a channel that's going, and by nothing that's staying.
        HashSet<long> UnusedOnceGone(string table, string channelColumn, string? members) => Ids($"""
            SELECT l.Id FROM {table} l
            WHERE EXISTS (SELECT 1 FROM Channels c WHERE c.{channelColumn} = l.Id AND c.Id IN ({List(going)}))
              AND NOT EXISTS (SELECT 1 FROM Channels c WHERE c.{channelColumn} = l.Id AND c.Id NOT IN ({List(going)}))
              {(members is null ? "" : $"AND NOT EXISTS (SELECT 1 FROM {members} m WHERE m.{channelColumn} = l.Id AND m.ChannelId NOT IN ({List(going)}))")};
            """);

        int Count(string sql)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
    }

    public static void Apply(SqliteConnection db, ZoneRemovalPlan plan)
    {
        using var tx = db.BeginTransaction();
        void Run(string sql)
        {
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        // Channels and scan lists can point at each other, so that link goes first.
        Run($"UPDATE ScanLists SET PriorityChannel1Id = NULL, PriorityChannel2Id = NULL WHERE Id IN ({List(plan.ScanLists)});");
        Run($"DELETE FROM Channels WHERE Id IN ({List(plan.Channels)});"); // takes its places in every list with it
        Run($"DELETE FROM ScanLists WHERE Id IN ({List(plan.ScanLists)});");
        Run($"DELETE FROM GroupLists WHERE Id IN ({List(plan.GroupLists)});");
        Run($"DELETE FROM RoamingZones WHERE Id IN ({List(plan.RoamingZones)});");
        Run($"DELETE FROM Zones WHERE Id = {plan.ZoneId};");
        tx.Commit();
    }

    private static string List(IEnumerable<long> ids) => string.Join(",", ids);
}
