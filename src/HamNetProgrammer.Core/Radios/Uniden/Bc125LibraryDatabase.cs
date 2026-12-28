using Microsoft.Data.Sqlite;
using HamNetProgrammer.Core.Import;

namespace HamNetProgrammer.Core.Radios.Uniden;

/// <summary>
/// A persistent library of scanner channels (name/frequency/modulation - no channel index, unlike
/// Bc125Channel) that outlives a single import/write session, so a UKAFG export covering a wide
/// area can be imported once and searched down to just what's relevant wherever you actually are,
/// then routed to specific banks - see UkafgChannelCsvImporter's remarks for why a raw import is
/// mostly out-of-range noise for any one location.
/// </summary>
public sealed record Bc125LibraryChannel(long Id, string Name, long FrequencyHz, Bc125Modulation Modulation,
    bool Mine = false, string Group = "", string Notes = "", bool Heard = false,
    double? Latitude = null, double? Longitude = null);

/// <summary>One list in the library: an imported file, or a group of the user's own frequencies.</summary>
public sealed record LibraryList(string Name, bool Imported, int Count, int Heard);

/// <summary>A saved full-bank configuration (e.g. "Coningsby") - a named set of up to 50 channels
/// keyed by their offset within a bank (0-49), not by an absolute channel index, so the same preset
/// can be loaded into any bank later.</summary>
public sealed record Bc125BankPreset(long Id, string Name, int ChannelCount, DateTime CreatedAt);

public static class Bc125LibraryDatabase
{
    public static SqliteConnection OpenOrCreate(string path)
    {
        var db = new SqliteConnection($"Data Source={path}");
        db.Open();
        using (var pragma = db.CreateCommand())
        {
            pragma.CommandText = "PRAGMA foreign_keys = ON;";
            pragma.ExecuteNonQuery();
        }
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS LibraryChannels (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL,
                FrequencyHz INTEGER NOT NULL,
                Modulation TEXT NOT NULL,
                SourceFile TEXT,
                ImportedAt TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_LibraryChannels_NameFreq ON LibraryChannels(Name, FrequencyHz);

            CREATE TABLE IF NOT EXISTS BankPresets (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL UNIQUE,
                CreatedAt TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS BankPresetChannels (
                PresetId INTEGER NOT NULL REFERENCES BankPresets(Id) ON DELETE CASCADE,
                SlotOffset INTEGER NOT NULL,
                Name TEXT NOT NULL,
                FrequencyHz INTEGER NOT NULL,
                Modulation TEXT NOT NULL,
                ToneCode INTEGER NOT NULL,
                DelaySeconds INTEGER NOT NULL,
                LockedOut INTEGER NOT NULL,
                Priority INTEGER NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();
        AddColumnIfMissing(db, "Mine", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(db, "GroupName", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(db, "Notes", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(db, "Heard", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(db, "Latitude", "REAL");
        AddColumnIfMissing(db, "Longitude", "REAL");
        return db;
    }

    // Libraries made before 0.4.8 don't have these. Older versions of the app ignore them.
    private static void AddColumnIfMissing(SqliteConnection db, string column, string definition)
    {
        using var check = db.CreateCommand();
        check.CommandText = "SELECT COUNT(*) FROM pragma_table_info('LibraryChannels') WHERE name = $name;";
        check.Parameters.AddWithValue("$name", column);
        if (Convert.ToInt32(check.ExecuteScalar()) > 0) return;
        using var alter = db.CreateCommand();
        alter.CommandText = $"ALTER TABLE LibraryChannels ADD COLUMN {column} {definition};";
        alter.ExecuteNonQuery();
    }

    /// <summary>Adds the user's own frequencies. One already in the library under the same name and frequency is
    /// updated and marked as theirs rather than duplicated. Returns every row's Id, in the order given.</summary>
    public static List<long> AddMine(SqliteConnection db, IEnumerable<MyFrequency> frequencies)
    {
        var ids = new List<long>();
        using var transaction = db.BeginTransaction();
        foreach (var f in frequencies)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                INSERT INTO LibraryChannels (Name, FrequencyHz, Modulation, ImportedAt, Mine, GroupName, Notes)
                VALUES ($name, $freq, $mod, $at, 1, $group, $notes)
                ON CONFLICT(Name, FrequencyHz) DO UPDATE SET
                    Mine = 1, Modulation = excluded.Modulation,
                    GroupName = CASE WHEN excluded.GroupName = '' THEN GroupName ELSE excluded.GroupName END,
                    Notes = CASE WHEN excluded.Notes = '' THEN Notes ELSE excluded.Notes END
                RETURNING Id;
                """;
            BindMine(cmd, f);
            cmd.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("O"));
            ids.Add((long)cmd.ExecuteScalar()!);
        }
        transaction.Commit();
        return ids;
    }

    /// <summary>All the user's own frequencies, lowest first.</summary>
    public static List<MyFrequency> LoadMine(SqliteConnection db) =>
        Search(db, null, null, null, limit: int.MaxValue, mineOnly: true)
            .Select(c => new MyFrequency(c.Name, c.FrequencyHz, c.Modulation, c.Group, c.Notes)).ToList();

    /// <summary>False if another row already has this name and frequency.</summary>
    public static bool UpdateMine(SqliteConnection db, long id, MyFrequency f)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            UPDATE OR IGNORE LibraryChannels
            SET Name = $name, FrequencyHz = $freq, Modulation = $mod, GroupName = $group, Notes = $notes
            WHERE Id = $id AND Mine = 1;
            """;
        BindMine(cmd, f);
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    public static void DeleteMine(SqliteConnection db, IEnumerable<long> ids)
    {
        using var transaction = db.BeginTransaction();
        foreach (var id in ids)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = "DELETE FROM LibraryChannels WHERE Id = $id AND Mine = 1;";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    /// <summary>The list name that local business frequencies from Ofcom are kept under.</summary>
    public const string OfcomListName = "Ofcom local business";

    /// <summary>Replaces the local business list. Ones marked as heard or put in a group are kept even if they have gone from Ofcom's register.</summary>
    /// <returns>How many are in the list now.</returns>
    public static int ReplaceOfcom(SqliteConnection db, IReadOnlyList<OfcomBusiness> businesses)
    {
        using var transaction = db.BeginTransaction();
        using (var clear = db.CreateCommand())
        {
            clear.CommandText = "DELETE FROM LibraryChannels WHERE Mine = 0 AND SourceFile = $source AND Heard = 0 AND GroupName = '';";
            clear.Parameters.AddWithValue("$source", OfcomListName);
            clear.ExecuteNonQuery();
        }
        foreach (var b in businesses)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                INSERT INTO LibraryChannels (Name, FrequencyHz, Modulation, SourceFile, ImportedAt, Notes, Latitude, Longitude)
                VALUES ($name, $freq, 'Auto', $source, $at, $notes, $lat, $lon)
                ON CONFLICT(Name, FrequencyHz) DO UPDATE SET SourceFile = excluded.SourceFile, Notes = excluded.Notes,
                    Latitude = excluded.Latitude, Longitude = excluded.Longitude
                WHERE Mine = 0;
                """;
            cmd.Parameters.AddWithValue("$name", b.Name);
            cmd.Parameters.AddWithValue("$freq", b.FrequencyHz);
            cmd.Parameters.AddWithValue("$source", OfcomListName);
            cmd.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$notes", $"{b.Company}, {b.Miles.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} miles");
            cmd.Parameters.AddWithValue("$lat", b.Latitude);
            cmd.Parameters.AddWithValue("$lon", b.Longitude);
            cmd.ExecuteNonQuery();
        }
        using var count = db.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM LibraryChannels WHERE Mine = 0 AND SourceFile = $source;";
        count.Parameters.AddWithValue("$source", OfcomListName);
        var total = Convert.ToInt32(count.ExecuteScalar());
        transaction.Commit();
        return total;
    }

    /// <summary>Puts frequencies in a group, or takes them out of one if it's empty. Works on imported ones too.</summary>
    public static void SetGroup(SqliteConnection db, IEnumerable<long> ids, string group)
    {
        using var transaction = db.BeginTransaction();
        foreach (var id in ids)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE LibraryChannels SET GroupName = $group WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$group", group);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    /// <summary>The user's own by group, then each imported file.</summary>
    public static List<LibraryList> ListLists(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT CASE WHEN Mine = 1 THEN GroupName ELSE IFNULL(SourceFile, '') END AS List, Mine, COUNT(*), SUM(Heard)
            FROM LibraryChannels GROUP BY List, Mine ORDER BY Mine DESC, List;
            """;
        var lists = new List<LibraryList>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var name = reader.GetString(0);
            lists.Add(new LibraryList(name.Length > 0 ? name : NoName, reader.GetInt64(1) == 0, reader.GetInt32(2), reader.GetInt32(3)));
        }
        return lists;
    }

    private const string NoName = "No group";

    /// <returns>How many were removed.</returns>
    public static int RemoveList(SqliteConnection db, LibraryList list)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = list.Imported
            ? "DELETE FROM LibraryChannels WHERE Mine = 0 AND IFNULL(SourceFile, '') = $name;"
            : "DELETE FROM LibraryChannels WHERE Mine = 1 AND GroupName = $name;";
        cmd.Parameters.AddWithValue("$name", list.Name == NoName ? "" : list.Name);
        return cmd.ExecuteNonQuery();
    }

    /// <summary>Marks frequencies as heard here, or not. Works on imported ones too.</summary>
    public static void SetHeard(SqliteConnection db, IEnumerable<long> ids, bool heard)
    {
        using var transaction = db.BeginTransaction();
        foreach (var id in ids)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE LibraryChannels SET Heard = $heard WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$heard", heard ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    private static void BindMine(SqliteCommand cmd, MyFrequency f)
    {
        cmd.Parameters.AddWithValue("$name", f.Name);
        cmd.Parameters.AddWithValue("$freq", f.FrequencyHz);
        cmd.Parameters.AddWithValue("$mod", f.Modulation.ToString());
        cmd.Parameters.AddWithValue("$group", f.Group);
        cmd.Parameters.AddWithValue("$notes", f.Notes);
    }

    /// <summary>Saves (or overwrites, if the name already exists) a named preset from a specific
    /// bank's current channels. Slot position within the bank is preserved via SlotOffset so the
    /// preset can be replayed into any bank later, not just the one it was captured from.</summary>
    public static void SaveBankPreset(SqliteConnection db, string name, int bankFirstIndex, IReadOnlyList<Bc125Channel> channelsInBank)
    {
        using var transaction = db.BeginTransaction();

        using (var deleteCmd = db.CreateCommand())
        {
            deleteCmd.CommandText = "DELETE FROM BankPresets WHERE Name = $name;";
            deleteCmd.Parameters.AddWithValue("$name", name);
            deleteCmd.ExecuteNonQuery(); // cascades to BankPresetChannels via the FK
        }

        long presetId;
        using (var insertCmd = db.CreateCommand())
        {
            insertCmd.CommandText = "INSERT INTO BankPresets (Name, CreatedAt) VALUES ($name, $createdAt); SELECT last_insert_rowid();";
            insertCmd.Parameters.AddWithValue("$name", name);
            insertCmd.Parameters.AddWithValue("$createdAt", DateTime.UtcNow.ToString("O"));
            presetId = (long)insertCmd.ExecuteScalar()!;
        }

        foreach (var channel in channelsInBank)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                INSERT INTO BankPresetChannels
                    (PresetId, SlotOffset, Name, FrequencyHz, Modulation, ToneCode, DelaySeconds, LockedOut, Priority)
                VALUES
                    ($presetId, $slot, $name, $freq, $mod, $tone, $delay, $locked, $priority);
                """;
            cmd.Parameters.AddWithValue("$presetId", presetId);
            cmd.Parameters.AddWithValue("$slot", channel.Index - bankFirstIndex);
            cmd.Parameters.AddWithValue("$name", channel.Name);
            cmd.Parameters.AddWithValue("$freq", channel.FrequencyHz);
            cmd.Parameters.AddWithValue("$mod", channel.Modulation.ToString());
            cmd.Parameters.AddWithValue("$tone", channel.ToneCode);
            cmd.Parameters.AddWithValue("$delay", channel.DelaySeconds);
            cmd.Parameters.AddWithValue("$locked", channel.LockedOut ? 1 : 0);
            cmd.Parameters.AddWithValue("$priority", channel.Priority ? 1 : 0);
            cmd.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public static List<Bc125BankPreset> ListBankPresets(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT p.Id, p.Name, p.CreatedAt, COUNT(c.PresetId)
            FROM BankPresets p LEFT JOIN BankPresetChannels c ON c.PresetId = p.Id
            GROUP BY p.Id ORDER BY p.Name;
            """;
        var results = new List<Bc125BankPreset>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            results.Add(new Bc125BankPreset(reader.GetInt64(0), reader.GetString(1), reader.GetInt32(3), DateTime.Parse(reader.GetString(2))));
        return results;
    }

    /// <summary>Rehydrates a preset's channels at the given bank's absolute indices (SlotOffset + bankFirstIndex).</summary>
    public static List<Bc125Channel> LoadBankPreset(SqliteConnection db, long presetId, int bankFirstIndex)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT SlotOffset, Name, FrequencyHz, Modulation, ToneCode, DelaySeconds, LockedOut, Priority
            FROM BankPresetChannels WHERE PresetId = $presetId ORDER BY SlotOffset;
            """;
        cmd.Parameters.AddWithValue("$presetId", presetId);

        var results = new List<Bc125Channel>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var modulation = Enum.TryParse<Bc125Modulation>(reader.GetString(3), out var m) ? m : Bc125Modulation.Auto;
            results.Add(new Bc125Channel
            {
                Index = bankFirstIndex + reader.GetInt32(0),
                Name = reader.GetString(1),
                FrequencyHz = reader.GetInt64(2),
                Modulation = modulation,
                ToneCode = reader.GetInt32(4),
                DelaySeconds = reader.GetInt32(5),
                LockedOut = reader.GetInt32(6) != 0,
                Priority = reader.GetInt32(7) != 0,
            });
        }
        return results;
    }

    public static void DeleteBankPreset(SqliteConnection db, long presetId)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM BankPresets WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", presetId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Imports a UKAFG CSV into the library (deduplicated on Name+Frequency, so re-importing an
    /// overlapping export doesn't bloat the table). Reuses UkafgChannelCsvImporter's parsing - the
    /// assigned channel Index is discarded, since library rows aren't tied to a channel slot until
    /// routed to a bank.
    /// </summary>
    public static (int Inserted, int Duplicates, IReadOnlyList<string> Warnings) ImportCsv(SqliteConnection db, string csvPath)
    {
        var import = UkafgChannelCsvImporter.Import(csvPath, forLibrary: true);

        using var transaction = db.BeginTransaction();
        var inserted = 0;
        var duplicates = 0;
        for (var i = 0; i < import.Channels.Count; i++)
        {
            var channel = import.Channels[i];
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                INSERT OR IGNORE INTO LibraryChannels (Name, FrequencyHz, Modulation, SourceFile, ImportedAt, Notes)
                VALUES ($name, $freq, $mod, $source, $importedAt, $notes);
                """;
            cmd.Parameters.AddWithValue("$name", channel.Name);
            cmd.Parameters.AddWithValue("$freq", channel.FrequencyHz);
            cmd.Parameters.AddWithValue("$mod", channel.Modulation.ToString());
            cmd.Parameters.AddWithValue("$source", Path.GetFileName(csvPath));
            cmd.Parameters.AddWithValue("$importedAt", DateTime.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$notes", import.Details[i]);
            if (cmd.ExecuteNonQuery() > 0) { inserted++; continue; }
            duplicates++;

            // Already there. It now belongs to this newer list, so removing the old one leaves it alone. It may also
            // have come from a scanner export that didn't say where it is.
            using var fill = db.CreateCommand();
            fill.CommandText = "UPDATE LibraryChannels SET SourceFile = $source, Notes = CASE WHEN $notes = '' THEN Notes ELSE $notes END WHERE Name = $name AND FrequencyHz = $freq AND Mine = 0;";
            fill.Parameters.AddWithValue("$notes", import.Details[i]);
            fill.Parameters.AddWithValue("$source", Path.GetFileName(csvPath));
            fill.Parameters.AddWithValue("$name", channel.Name);
            fill.Parameters.AddWithValue("$freq", channel.FrequencyHz);
            fill.ExecuteNonQuery();
        }
        transaction.Commit();

        return (inserted, duplicates, import.Warnings);
    }

    /// <summary>Empty/null nameContains and both frequency bounds null returns the whole library
    /// (up to limit) - used both for an explicit search and for "just show me everything" browsing,
    /// which is the default view of the library panel.</summary>
    public static List<Bc125LibraryChannel> Search(SqliteConnection db, string? nameContains, long? minFrequencyHz, long? maxFrequencyHz, int limit = 100_000, bool mineOnly = false)
    {
        var conditions = new List<string>();
        using var cmd = db.CreateCommand();
        if (!string.IsNullOrWhiteSpace(nameContains))
        {
            conditions.Add("(Name LIKE $name OR GroupName LIKE $name OR Notes LIKE $name)");
            cmd.Parameters.AddWithValue("$name", $"%{nameContains}%");
        }
        if (minFrequencyHz is not null)
        {
            conditions.Add("FrequencyHz >= $min");
            cmd.Parameters.AddWithValue("$min", minFrequencyHz.Value);
        }
        if (maxFrequencyHz is not null)
        {
            conditions.Add("FrequencyHz <= $max");
            cmd.Parameters.AddWithValue("$max", maxFrequencyHz.Value);
        }

        if (mineOnly) conditions.Add("Mine = 1");

        var where = conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : "";
        cmd.CommandText = $"SELECT Id, Name, FrequencyHz, Modulation, Mine, GroupName, Notes, Heard, Latitude, Longitude FROM LibraryChannels {where} ORDER BY FrequencyHz, Name LIMIT $limit;";
        cmd.Parameters.AddWithValue("$limit", limit);

        var results = new List<Bc125LibraryChannel>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var modText = reader.GetString(3);
            var modulation = Enum.TryParse<Bc125Modulation>(modText, out var m) ? m : Bc125Modulation.Auto;
            results.Add(new Bc125LibraryChannel(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2), modulation,
                reader.GetInt64(4) != 0, reader.GetString(5), reader.GetString(6), reader.GetInt64(7) != 0,
                reader.IsDBNull(8) ? null : reader.GetDouble(8), reader.IsDBNull(9) ? null : reader.GetDouble(9)));
        }
        return results;
    }

    public static int Count(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM LibraryChannels;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }
}
