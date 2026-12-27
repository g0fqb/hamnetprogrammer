using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Says why a list made from a zone can't be renamed or deleted, and what to do instead.</summary>
public static class ZoneMadeListDialog
{
    public static Task ShowForScanListAsync(XamlRoot root, string name) => ShowAsync(root, "This list is made from a zone",
        $"The app makes this scan list from the zone '{name}' and updates it each time you write to the radio.\n\n" +
        $"To remove it, go to Zones, pick '{name}' and untick \"Make a scan list\". To rename it, rename the zone.");

    public static Task ShowForGroupListAsync(XamlRoot root, string name) => ShowAsync(root, "This list is made from a zone",
        $"The app makes this group list from the zone '{name}' and updates it each time you write to the radio. " +
        "It's what lets you hear that zone's talkgroups.\n\n" +
        "To rename it, rename the zone. If you delete the zone, you can then delete this list.");

    public static Task ShowNoneOfYourOwnAsync(XamlRoot root) => ShowAsync(root, "Nothing to delete",
        "All of these lists are made from your zones. Only lists marked \"Your own list\" can be deleted here.");

    private static async Task ShowAsync(XamlRoot root, string title, string text) => await new ContentDialog
    {
        Title = title,
        Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
        CloseButtonText = "OK",
        DefaultButton = ContentDialogButton.Close,
        XamlRoot = root,
    }.ShowAsync();
}
