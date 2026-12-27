namespace HamNetProgrammer.Desktop.Utils;

/// <summary>
/// Which of the extra radios' pages are in the menu. The AnyTone 878 page is always there - the app is
/// built around it. Hiding a page only takes it out of the menu; anything saved for that radio stays.
/// </summary>
public static class MyRadios
{
    /// <summary>Tag is the page's menu tag in AppShell, and what's stored in the file. Status says what the
    /// app can do with that radio.</summary>
    public sealed record ExtraRadio(string Tag, string Name, string Status);

    public static readonly ExtraRadio[] All =
    [
        new("scanner", "Uniden BC125AT / UBC125XLT scanner", "Reads and writes its channel memories."),
        new("md380", "TYT MD-380 / MD-390", "Read only. Brings its codeplug into the app, but can't write to the radio."),
        new("atsmini", "ATS-Mini receiver", "Reads and writes its memories. Needs H.J. Berndt's firmware."),
        new("ferrite", "Radtel RT-950 Pro", "Makes a file for Ferrite Console to load. Needs Ferrite firmware."),
    ];

    /// <summary>True for the rest of this run if this is the first time the app has been opened.</summary>
    public static bool IsFirstRun { get; private set; }

    /// <summary>Tags of the pages to show. With nothing saved yet, someone who already uses the app keeps
    /// every page, so an update never takes one away; a new user starts with just the 878.</summary>
    public static HashSet<string> Load()
    {
        try
        {
            if (File.Exists(AppPaths.MyRadiosPath))
                return File.ReadAllLines(AppPaths.MyRadiosPath)
                    .Select(l => l.Trim()).Where(l => All.Any(r => r.Tag == l)).ToHashSet();
        }
        catch (IOException) { return AllTags(); }
        catch (UnauthorizedAccessException) { return AllTags(); }

        IsFirstRun = !File.Exists(AppPaths.CodeplugDbPath);
        var shown = IsFirstRun ? [] : AllTags();
        // Saved straight away: by the next start the database exists, and a new user would look like an old one.
        TrySave(shown);
        return shown;
    }

    public static bool TrySave(IEnumerable<string> tags)
    {
        try { File.WriteAllLines(AppPaths.MyRadiosPath, tags); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static HashSet<string> AllTags() => All.Select(r => r.Tag).ToHashSet();
}
