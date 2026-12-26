using HamNetProgrammer.Core.Online;
using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Core.Planning;

/// <summary>One talkgroup the source zone has and a similar zone doesn't. <paramref name="Warning"/> is
/// a reason it may not be wanted there, or null.</summary>
public sealed record ZoneMatchProposal(long TargetZoneId, string TargetZoneName, long SourceChannelId, string SourceChannelName,
    string TalkGroup, string? Warning);

/// <summary><paramref name="Extras"/> are talkgroups only the similar zones have. They are reported,
/// never removed: matching only ever adds channels.</summary>
public sealed record ZoneMatchPlan(IReadOnlyList<string> SimilarZones, IReadOnlyList<ZoneMatchProposal> Proposals, IReadOnlyList<string> Extras);

/// <summary>
/// Keeps zones that carry the same talkgroups on different hotspots in step. Which zones belong
/// together is worked out from what they already share (at least half their talkgroups), so there is
/// no separate grouping to set up and forget.
/// </summary>
public static class ZoneMatcher
{
    private sealed record Member(long ChannelId, string Name, string TalkGroup, (string CallType, long Number) Key);

    /// <param name="onlyChannelId">Set to consider just one of the source zone's channels.</param>
    public static ZoneMatchPlan Plan(SqliteConnection db, long sourceZoneId, long? onlyChannelId = null)
    {
        var similar = new List<string>();
        var proposals = new List<ZoneMatchProposal>();
        var extras = new List<string>();
        var source = LoadMembers(db, sourceZoneId);
        var sourceKeys = source.Select(m => m.Key).ToHashSet();
        if (sourceKeys.Count == 0 || !ZoneChannelFit.HasDigitalSettings(db, sourceZoneId)) return new(similar, proposals, extras);

        foreach (var (zoneId, zoneName, network) in LoadZones(db).Where(z => z.Id != sourceZoneId))
        {
            var target = LoadMembers(db, zoneId);
            var targetKeys = target.Select(m => m.Key).ToHashSet();
            if (targetKeys.Count(sourceKeys.Contains) * 2 < Math.Max(sourceKeys.Count, targetKeys.Count)) continue;
            if (!ZoneChannelFit.HasDigitalSettings(db, zoneId)) continue;
            similar.Add(zoneName);

            var problems = network is null ? [] : NetworkDirectory.FindProblems(db, network, sourceZoneId).ToDictionary(p => p.ChannelId, p => p.Reason);
            var listed = network is null ? [] : NetworkDirectory.Load(db, network).GroupBy(t => (long)t.DmrId).ToDictionary(g => g.Key, g => g.First().Name);
            foreach (var missing in source.Where(m => !targetKeys.Contains(m.Key)).DistinctBy(m => m.Key))
                if (onlyChannelId is null || missing.ChannelId == onlyChannelId)
                    proposals.Add(new(zoneId, zoneName, missing.ChannelId, missing.Name, missing.TalkGroup,
                        problems.GetValueOrDefault(missing.ChannelId) ?? NameClash(missing, listed, network)));
            if (onlyChannelId is null)
                extras.AddRange(target.Where(m => !sourceKeys.Contains(m.Key)).DistinctBy(m => m.Key).Select(m => $"{m.Name} ({m.TalkGroup})"));
        }
        return new(similar, proposals, extras);
    }

    /// <summary>Adds the chosen channels, all or none, and returns their names. Each goes after the
    /// same talkgroup it follows in the source zone, so the zones keep the same order.</summary>
    public static List<string> Apply(SqliteConnection db, long sourceZoneId, IEnumerable<ZoneMatchProposal> chosen)
    {
        var source = LoadMembers(db, sourceZoneId);
        var names = new List<string>();
        using var tx = db.BeginTransaction();
        foreach (var p in chosen.OrderBy(p => p.TargetZoneId).ThenBy(p => source.FindIndex(m => m.ChannelId == p.SourceChannelId)))
        {
            var (newId, name) = ZoneChannelFit.CopyChannel(db, p.TargetZoneId, p.SourceChannelId);
            var order = LoadOrder(db, p.TargetZoneId);
            order.Remove(newId);

            var target = LoadMembers(db, p.TargetZoneId).Where(m => m.ChannelId != newId).ToList();
            var insertAt = 0; // nothing before it in the source zone: goes first
            for (var i = source.FindIndex(m => m.ChannelId == p.SourceChannelId) - 1; i >= 0; i--)
                if (target.FirstOrDefault(m => m.Key == source[i].Key) is { } before)
                {
                    insertAt = order.IndexOf(before.ChannelId) + 1;
                    break;
                }
            order.Insert(insertAt, newId);
            SaveOrder(db, p.TargetZoneId, order);
            names.Add(name);
        }
        tx.Commit();
        return names;
    }

    // One number can be a different talkgroup on another network: 2354 is Chat 4 on FreeDMR and Ireland on
    // Brandmeister. The networks also word the same one differently, so only names with nothing in common count.
    private static string? NameClash(Member member, Dictionary<long, string> listed, string? network) =>
        member.Key.CallType == "Group" && listed.TryGetValue(member.Key.Number, out var name) && !NamesOverlap(member.TalkGroup, name)
            ? $"this number is {name} on {network}" : null;

    private static bool NamesOverlap(string a, string b)
    {
        static string Squash(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        static HashSet<string> Words(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var (x, y) = (Squash(a), Squash(b));
        return x.Contains(y) || y.Contains(x) || Words(a).Overlaps(Words(b));
    }

    // A hotspot on two networks reaches FreeDMR's 2348 as 8002348, so the two count as the same talkgroup.
    private static long PlainNumber(long number) => number is > 8_000_000 and < 9_000_000 ? number - 8_000_000 : number;

    private static List<(long Id, string Name, string? Network)> LoadZones(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, Network FROM Zones ORDER BY Name COLLATE NOCASE;";
        using var reader = cmd.ExecuteReader();
        var zones = new List<(long, string, string?)>();
        while (reader.Read()) zones.Add((reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        return zones;
    }

    private static List<Member> LoadMembers(SqliteConnection db, long zoneId)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT c.Id, c.Name, ct.Name, ct.CallType, ct.DmrId
            FROM ZoneChannels zc JOIN Channels c ON c.Id = zc.ChannelId JOIN Contacts ct ON ct.Id = c.ContactId
            WHERE zc.ZoneId = $zone AND c.Mode = 'Digital' AND ct.DmrId IS NOT NULL ORDER BY zc.Position;
            """;
        cmd.Parameters.AddWithValue("$zone", zoneId);
        using var reader = cmd.ExecuteReader();
        var members = new List<Member>();
        while (reader.Read())
            members.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), (reader.GetString(3), PlainNumber(reader.GetInt64(4)))));
        return members;
    }

    private static List<long> LoadOrder(SqliteConnection db, long zoneId)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT ChannelId FROM ZoneChannels WHERE ZoneId = $zone ORDER BY Position;";
        cmd.Parameters.AddWithValue("$zone", zoneId);
        using var reader = cmd.ExecuteReader();
        var ids = new List<long>();
        while (reader.Read()) ids.Add(reader.GetInt64(0));
        return ids;
    }

    private static void SaveOrder(SqliteConnection db, long zoneId, List<long> channelIds)
    {
        using var clear = db.CreateCommand();
        clear.CommandText = "SELECT MIN(Position) FROM ZoneChannels WHERE ZoneId = $zone;";
        clear.Parameters.AddWithValue("$zone", zoneId);
        var first = (long)clear.ExecuteScalar()!;
        clear.CommandText = "DELETE FROM ZoneChannels WHERE ZoneId = $zone;";
        clear.ExecuteNonQuery();
        for (var i = 0; i < channelIds.Count; i++)
        {
            using var insert = db.CreateCommand();
            insert.CommandText = "INSERT INTO ZoneChannels (ZoneId, ChannelId, Position) VALUES ($zone, $channel, $position);";
            insert.Parameters.AddWithValue("$zone", zoneId);
            insert.Parameters.AddWithValue("$channel", channelIds[i]);
            insert.Parameters.AddWithValue("$position", first + i);
            insert.ExecuteNonQuery();
        }
    }
}
