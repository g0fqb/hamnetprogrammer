using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Core.Data;

/// <summary>Channels that are the same in every setting. <paramref name="Kept"/> and
/// <paramref name="Spare"/> are channel numbers; <paramref name="SpareIds"/> are the rows to delete.</summary>
public sealed record DuplicateChannelGroup(string Name, IReadOnlyList<int> Kept, IReadOnlyList<int> Spare, IReadOnlyList<long> SpareIds);

/// <summary>
/// Finds and removes spare copies of a channel, as left behind by repeater lists that hold the same
/// repeater several times. Only a copy that nothing uses is ever a spare: not in a zone, scan list or
/// roaming list, not a priority channel and not the APRS report channel. At least one is always kept.
/// </summary>
public static class DuplicateChannelCleaner
{
    public static IReadOnlyList<DuplicateChannelGroup> Find(SqliteConnection db)
    {
        var used = new HashSet<long>();
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
                SELECT ChannelId FROM ZoneChannels
                UNION SELECT ChannelId FROM ScanListChannels
                UNION SELECT ChannelId FROM RoamingZoneChannels
                UNION SELECT PriorityChannel1Id FROM ScanLists WHERE PriorityChannel1Id IS NOT NULL
                UNION SELECT PriorityChannel2Id FROM ScanLists WHERE PriorityChannel2Id IS NOT NULL
                UNION SELECT AprsReportChannelId FROM RadioSettings WHERE AprsReportChannelId IS NOT NULL;
                """;
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) used.Add(reader.GetInt64(0));
        }

        // Every column except the two that are always different, so a setting added later counts too.
        var groups = new Dictionary<string, List<(long Id, int Number, string Name)>>();
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT * FROM Channels ORDER BY ChannelNumber;";
            using var reader = cmd.ExecuteReader();
            int id = reader.GetOrdinal("Id"), number = reader.GetOrdinal("ChannelNumber"), name = reader.GetOrdinal("Name");
            var compared = Enumerable.Range(0, reader.FieldCount).Where(i => i != id && i != number).ToList();
            while (reader.Read())
            {
                var key = System.Text.Json.JsonSerializer.Serialize(compared.Select(i => reader.IsDBNull(i) ? null : reader.GetValue(i)));
                if (!groups.TryGetValue(key, out var members)) groups[key] = members = [];
                members.Add((reader.GetInt64(id), reader.GetInt32(number), reader.GetString(name)));
            }
        }

        var result = new List<DuplicateChannelGroup>();
        foreach (var members in groups.Values.Where(m => m.Count > 1))
        {
            var kept = members.Where(m => used.Contains(m.Id)).ToList();
            if (kept.Count == 0) kept.Add(members[0]);
            var spare = members.Except(kept).ToList();
            if (spare.Count > 0)
                result.Add(new DuplicateChannelGroup(members[0].Name, kept.Select(m => m.Number).ToList(),
                    spare.Select(m => m.Number).ToList(), spare.Select(m => m.Id).ToList()));
        }
        return result;
    }

    /// <summary>Works out the spares afresh and deletes them. Returns how many went.</summary>
    public static int RemoveSpares(SqliteConnection db)
    {
        var ids = Find(db).SelectMany(g => g.SpareIds).ToList();
        if (ids.Count == 0) return 0;
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"DELETE FROM Channels WHERE Id IN ({string.Join(",", ids)});";
        var removed = cmd.ExecuteNonQuery();
        tx.Commit();
        return removed;
    }
}
