namespace HamNetProgrammer.Desktop.Utils;

/// <summary>
/// Which radio is being read or written, app-wide. Two radios may be connected at once, but only one is worked on at a
/// time: the others' connect, read and write buttons are disabled until it finishes. Editing stays available.
/// </summary>
public static class RadioActivity
{
    /// <summary>The radio being worked on, or null.</summary>
    public static string? Current { get; private set; }

    public static event Action? Changed;

    public static void Set(string radio, bool busy)
    {
        if (busy == (Current == radio) || (!busy && Current is not null && Current != radio)) return;
        Current = busy ? radio : null;
        Changed?.Invoke();
    }

    public static bool IsOther(string radio) => Current is not null && Current != radio;

    public static string WaitingText => $"Waiting for the {Current} to finish. One radio is read or written at a time.";
}
