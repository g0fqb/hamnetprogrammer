using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Core.Planning;

/// <summary>
/// Tells the scan and group lists the app makes from zones (same name as the zone, remade on every
/// write by <see cref="ZoneScanListBuilder"/> and <see cref="ZoneGroupListBuilder"/>) from the ones
/// the user looks after. The rules here must match what those builders do.
/// </summary>
public static class ZoneMadeLists
{
    public static bool SyncIsOn(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT SyncListsWithZones FROM RadioSettings WHERE Id = 1;";
        return Convert.ToInt64(cmd.ExecuteScalar() ?? 1L) != 0;
    }

    public static HashSet<string> ScanListNames(SqliteConnection db) => Names(db, """
        SELECT z.Name FROM Zones z WHERE z.MakeScanList = 1
          AND EXISTS (SELECT 1 FROM ZoneChannels zc WHERE zc.ZoneId = z.Id);
        """);

    public static HashSet<string> GroupListNames(SqliteConnection db) => Names(db, """
        SELECT z.Name FROM Zones z WHERE EXISTS (
            SELECT 1 FROM ZoneChannels zc
            JOIN Channels c ON c.Id = zc.ChannelId
            JOIN Contacts ct ON ct.Id = c.ContactId AND ct.CallType = 'Group'
            WHERE zc.ZoneId = z.Id);
        """);

    private static HashSet<string> Names(SqliteConnection db, string sql)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (!SyncIsOn(db)) return names;
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) names.Add(reader.GetString(0));
        return names;
    }

    /// <summary>Turns a zone's scan list on or off, and makes or removes the list straight away.</summary>
    public static void SetMakeScanList(SqliteConnection db, string zoneName, bool make)
    {
        var wasMade = ScanListNames(db).Contains(zoneName);
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "UPDATE Zones SET MakeScanList = $make WHERE Name = $name;";
            cmd.Parameters.AddWithValue("$make", make ? 1 : 0);
            cmd.Parameters.AddWithValue("$name", zoneName);
            cmd.ExecuteNonQuery();
        }
        if (!SyncIsOn(db)) return;
        if (!make && wasMade) DeleteScanList(db, zoneName);
        // Also when turning off: a channel that is in another zone too goes back to that zone's list.
        ZoneScanListBuilder.BuildFromZones(db);
    }

    /// <summary>Renames the lists made from a zone along with it, so the old ones aren't left behind.
    /// Call before renaming the zone.</summary>
    public static void RenameWithZone(SqliteConnection db, string oldName, string newName)
    {
        if (ScanListNames(db).Contains(oldName)) Rename("ScanLists");
        if (GroupListNames(db).Contains(oldName)) Rename("GroupLists");

        void Rename(string table)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = $"""
                UPDATE {table} SET Name = $new WHERE Name = $old
                  AND NOT EXISTS (SELECT 1 FROM {table} WHERE Name = $new);
                """;
            cmd.Parameters.AddWithValue("$new", newName);
            cmd.Parameters.AddWithValue("$old", oldName);
            cmd.ExecuteNonQuery();
        }
    }

    public static void DeleteScanList(SqliteConnection db, string name) => Delete(db, "ScanLists", "ScanListId", name);
    public static void DeleteGroupList(SqliteConnection db, string name) => Delete(db, "GroupLists", "GroupListId", name);

    // Channels point at their list, so the database refuses the delete until they're cleared.
    private static void Delete(SqliteConnection db, string table, string channelColumn, string name)
    {
        using var tx = db.BeginTransaction();
        foreach (var sql in new[]
                 {
                     $"UPDATE Channels SET {channelColumn} = NULL WHERE {channelColumn} IN (SELECT Id FROM {table} WHERE Name = $name);",
                     $"DELETE FROM {table} WHERE Name = $name;",
                 })
        {
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$name", name);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }
}
