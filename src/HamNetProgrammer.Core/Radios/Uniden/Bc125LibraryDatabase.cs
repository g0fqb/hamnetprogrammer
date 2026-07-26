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
public sealed record Bc125LibraryChannel(long Id, string Name, long FrequencyHz, Bc125Modulation Modulation);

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
        return db;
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
        var import = UkafgChannelCsvImporter.Import(csvPath, startIndex: 1, maxIndex: 500);

        using var transaction = db.BeginTransaction();
        var inserted = 0;
        var duplicates = 0;
        foreach (var channel in import.Channels)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                INSERT OR IGNORE INTO LibraryChannels (Name, FrequencyHz, Modulation, SourceFile, ImportedAt)
                VALUES ($name, $freq, $mod, $source, $importedAt);
                """;
            cmd.Parameters.AddWithValue("$name", channel.Name);
            cmd.Parameters.AddWithValue("$freq", channel.FrequencyHz);
            cmd.Parameters.AddWithValue("$mod", channel.Modulation.ToString());
            cmd.Parameters.AddWithValue("$source", Path.GetFileName(csvPath));
            cmd.Parameters.AddWithValue("$importedAt", DateTime.UtcNow.ToString("O"));
            var rows = cmd.ExecuteNonQuery();
            if (rows > 0) inserted++; else duplicates++;
        }
        transaction.Commit();

        return (inserted, duplicates, import.Warnings);
    }

    /// <summary>Empty/null nameContains and both frequency bounds null returns the whole library
    /// (up to limit) - used both for an explicit search and for "just show me everything" browsing,
    /// which is the default view of the library panel.</summary>
    public static List<Bc125LibraryChannel> Search(SqliteConnection db, string? nameContains, long? minFrequencyHz, long? maxFrequencyHz, int limit = 5000)
    {
        var conditions = new List<string>();
        using var cmd = db.CreateCommand();
        if (!string.IsNullOrWhiteSpace(nameContains))
        {
            conditions.Add("Name LIKE $name");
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

        var where = conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : "";
        cmd.CommandText = $"SELECT Id, Name, FrequencyHz, Modulation FROM LibraryChannels {where} ORDER BY FrequencyHz LIMIT $limit;";
        cmd.Parameters.AddWithValue("$limit", limit);

        var results = new List<Bc125LibraryChannel>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var modText = reader.GetString(3);
            var modulation = Enum.TryParse<Bc125Modulation>(modText, out var m) ? m : Bc125Modulation.Auto;
            results.Add(new Bc125LibraryChannel(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2), modulation));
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
