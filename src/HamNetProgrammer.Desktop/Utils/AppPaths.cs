namespace HamNetProgrammer.Desktop.Utils;

public static class AppPaths
{
    // Dev/debug runs live 5 levels below the repo root (src/HamNetProgrammer.Desktop/bin/Debug/
    // <tfm>/) - if that structure is actually present (the .sln sits there), use the repo directly
    // so an existing dev database isn't orphaned. The installed app has no such nesting at all -
    // installer/HamNetProgrammer.iss publishes flat, with the exe directly in the install folder -
    // so walking "up 5 levels" from there lands in an arbitrary, likely-unwritable parent
    // directory (confirmed: resolves outside the install tree entirely). Fall back to a real
    // per-user data directory in that case instead.
    private static readonly string DataRoot = ResolveDataRoot();

    private static string ResolveDataRoot()
    {
        var devRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        if (File.Exists(Path.Combine(devRoot, "HamNetProgrammer.sln")))
            return devRoot;

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HamNetProgrammer");
    }

    public static string CodeplugDbPath => EnsureParent(Path.Combine(DataRoot, "data", "codeplug.db"));
    public static string Bc125LibraryDbPath => EnsureParent(Path.Combine(DataRoot, "data", "bc125_library.db"));
    public static string DumpsDirectory => EnsureDirectory(Path.Combine(DataRoot, "dumps"));
    public static string DiagnosticsDirectory => EnsureDirectory(Path.Combine(DataRoot, "diagnostics"));

    // Matches the CLI's lookup-dmrid convention (7-day cache of radioid.net's ~17MB user CSV).
    public static string RadioIdCachePath => EnsureParent(Path.Combine(DataRoot, "data", "radioid_users.csv"));

    // Per-radio-profile SHA-256 of the last region successfully written and committed - see
    // LastWrittenRegionCache. Lives next to the codeplug DB, not inside diagnostics/ (which is one
    // timestamped folder per write session) since this needs to persist and be looked up ACROSS
    // sessions, not scoped to any single one.
    public static string LastWrittenRegionsCachePath => EnsureParent(Path.Combine(DataRoot, "data", "last_write_regions.json"));

    /// <summary>The AnyTone model that last answered - see AnyToneUsb.</summary>
    public static string KnownAnyTonePath => EnsureParent(Path.Combine(DataRoot, "data", "known_anytone.txt"));

    /// <summary>This file existing means "Show details" was left ticked on the AnyTone page.</summary>
    public static string ShowLogTickedPath => EnsureParent(Path.Combine(DataRoot, "data", "show_log_ticked"));

    /// <summary>Which extra radios' pages are in the menu - see MyRadios.</summary>
    public static string MyRadiosPath => EnsureParent(Path.Combine(DataRoot, "data", "my_radios.txt"));

    /// <summary>Remembers which callsigns "Sync Reference Data" sends.</summary>
    public static string CallsignAreaPath => EnsureParent(Path.Combine(DataRoot, "data", "callsign_area.txt"));

    /// <summary>The locator and distance last used in Add Repeaters.</summary>
    public static string RepeaterSearchPath => EnsureParent(Path.Combine(DataRoot, "data", "repeater_search.json"));

    // RT-950 Pro (Ferrite) page: its saved choices, and where "Download Latest List" keeps ukrepeater.net's CSV.
    public static string FerriteSettingsPath => EnsureParent(Path.Combine(DataRoot, "data", "ferrite_export.json"));
    public static string FerriteDownloadsDirectory => EnsureDirectory(Path.Combine(DataRoot, "data", "ferrite"));

    /// <summary>Start-up pictures taken off the radio before a new one is sent, where the user can find them.</summary>
    public static string StartupPicturesDirectory => EnsureDirectory(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "HamNetProgrammer", "Start-up pictures"));

    // Default export folder: somewhere the user will find it, not the app's data folder.
    public static string FerriteDefaultOutputDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "HamNetProgrammer", "RT-950 Pro");

    // The dev tree already has these folders (git-ignored but present); an installed copy starts
    // with none of them, and SQLite/File APIs don't create missing parent directories themselves -
    // ensuring here, on every access, is cheap (Directory.CreateDirectory is a no-op if it already
    // exists) and means every call site gets a guaranteed-usable path with no separate setup step.
    private static string EnsureDirectory(string path)
    {
        Directory.CreateDirectory(path);
        return path;
    }

    private static string EnsureParent(string filePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        return filePath;
    }
}
