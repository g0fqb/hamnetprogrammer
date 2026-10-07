using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Core.Data;

/// <summary>
/// CRUD over the RadioProfiles table (see CodeplugDatabase's schema remarks). Rename/Delete both
/// cascade into Zones.TargetRadios, which stores profile Names as plain comma-separated text (not
/// a foreign key) - without the cascade, renaming "AnyTone" to "878-Shack" would silently orphan
/// every zone already tagged "AnyTone", making them look untagged (matches every radio) instead of
/// keeping their original meaning.
/// </summary>
public static class RadioProfiles
{
    public sealed record Profile(long Id, string Name, string Family);

    public static List<Profile> GetAll(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, Family FROM RadioProfiles ORDER BY Family, Name;";
        using var reader = cmd.ExecuteReader();
        var profiles = new List<Profile>();
        while (reader.Read())
            profiles.Add(new Profile(reader.GetInt64(0), reader.GetString(1), reader.GetString(2)));
        return profiles;
    }

    public static List<Profile> GetByFamily(SqliteConnection db, string family) =>
        GetAll(db).Where(p => string.Equals(p.Family, family, StringComparison.OrdinalIgnoreCase)).ToList();

    public static Profile Add(SqliteConnection db, string name, string family)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT INTO RadioProfiles (Name, Family) VALUES ($name, $family); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$family", family);
        var id = (long)cmd.ExecuteScalar()!;
        return new Profile(id, name, family);
    }

    public static void Rename(SqliteConnection db, long id, string newName)
    {
        using var tx = db.BeginTransaction();

        string oldName;
        using (var readCmd = db.CreateCommand())
        {
            readCmd.Transaction = tx;
            readCmd.CommandText = "SELECT Name FROM RadioProfiles WHERE Id = $id;";
            readCmd.Parameters.AddWithValue("$id", id);
            oldName = (string)readCmd.ExecuteScalar()!;
        }

        using (var renameCmd = db.CreateCommand())
        {
            renameCmd.Transaction = tx;
            renameCmd.CommandText = "UPDATE RadioProfiles SET Name = $newName WHERE Id = $id;";
            renameCmd.Parameters.AddWithValue("$newName", newName);
            renameCmd.Parameters.AddWithValue("$id", id);
            renameCmd.ExecuteNonQuery();
        }

        RewriteZoneTags(db, tx, oldName, newName);
        tx.Commit();
    }

    public static void Delete(SqliteConnection db, long id)
    {
        using var tx = db.BeginTransaction();

        string name;
        using (var readCmd = db.CreateCommand())
        {
            readCmd.Transaction = tx;
            readCmd.CommandText = "SELECT Name FROM RadioProfiles WHERE Id = $id;";
            readCmd.Parameters.AddWithValue("$id", id);
            name = (string)readCmd.ExecuteScalar()!;
        }

        using (var deleteCmd = db.CreateCommand())
        {
            deleteCmd.Transaction = tx;
            deleteCmd.CommandText = "DELETE FROM RadioProfiles WHERE Id = $id;";
            deleteCmd.Parameters.AddWithValue("$id", id);
            deleteCmd.ExecuteNonQuery();
        }

        RewriteZoneTags(db, tx, name, null);
        tx.Commit();
    }

    // Renaming or removing a profile means every Zones.TargetRadios value containing its old name
    // needs the same token swapped or dropped - done in C# via ZoneRadioTargets' own Parse/Format
    // rather than a SQL string REPLACE, so multi-tag values ("878-Shack,MD380") and ordering/
    // dedup stay consistent with how the app reads/writes that column everywhere else.
    private static void RewriteZoneTags(SqliteConnection db, SqliteTransaction tx, string oldName, string? newName)
    {
        using var selectCmd = db.CreateCommand();
        selectCmd.Transaction = tx;
        selectCmd.CommandText = "SELECT Id, TargetRadios FROM Zones WHERE TargetRadios LIKE $pattern;";
        selectCmd.Parameters.AddWithValue("$pattern", $"%{oldName}%");
        var toUpdate = new List<(long Id, string? NewValue)>();
        using (var reader = selectCmd.ExecuteReader())
        {
            while (reader.Read())
            {
                var zoneId = reader.GetInt64(0);
                var raw = reader.IsDBNull(1) ? null : reader.GetString(1);
                var tags = ZoneRadioTargets.Parse(raw);
                if (!tags.Remove(oldName)) continue; // LIKE match was a false positive (substring, not exact tag)
                if (newName is not null) tags.Add(newName);
                var formatted = ZoneRadioTargets.Format(tags);
                toUpdate.Add((zoneId, formatted.Length > 0 ? formatted : null));
            }
        }

        foreach (var (zoneId, newValue) in toUpdate)
        {
            using var updateCmd = db.CreateCommand();
            updateCmd.Transaction = tx;
            updateCmd.CommandText = "UPDATE Zones SET TargetRadios = $value WHERE Id = $id;";
            updateCmd.Parameters.AddWithValue("$value", (object?)newValue ?? DBNull.Value);
            updateCmd.Parameters.AddWithValue("$id", zoneId);
            updateCmd.ExecuteNonQuery();
        }
    }
}
