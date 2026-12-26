using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Saves a copy of the codeplug next to it, before something that deletes a lot at once.</summary>
public static class CodeplugCopy
{
    /// <param name="before">What is about to happen, for the file name, such as "zone_delete".</param>
    /// <returns>The copy's file name.</returns>
    public static string Save(SqliteConnection db, string before)
    {
        var path = Path.Combine(Path.GetDirectoryName(AppPaths.CodeplugDbPath)!, $"codeplug_before_{before}_{DateTime.Now:yyyyMMdd_HHmmss}.db");
        using var copy = new SqliteConnection($"Data Source={path};Pooling=False");
        copy.Open();
        db.BackupDatabase(copy);
        return Path.GetFileName(path);
    }
}
