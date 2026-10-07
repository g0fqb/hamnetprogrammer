using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using HamNetProgrammer.Core.Data;
using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Desktop.Utils;

/// Lets a user pick which radio(s) a zone belongs to (see ZoneRadioTargets) - one checkbox per
/// RadioProfiles row. Unchecking everything is allowed and means "untagged" (matches every radio,
/// same as a zone that's never been tagged at all).
public static class RadioTargetDialog
{
    public static async Task<string?> ShowAsync(XamlRoot xamlRoot, SqliteConnection db, string zoneName, string? currentTargets)
    {
        var current = ZoneRadioTargets.Parse(currentTargets);
        var profiles = RadioProfiles.GetAll(db);
        var panel = new StackPanel { Spacing = 8 };
        var checkboxes = new List<(CheckBox Box, string Name)>();
        foreach (var profile in profiles)
        {
            // Only show the Family suffix when it's not already obvious from the name itself
            // (the seeded default profile IS named after its family, e.g. "AnyTone") - avoids
            // "AnyTone (AnyTone)" while still disambiguating a custom-named profile like "878-Shack (AnyTone)".
            var label = string.Equals(profile.Name, profile.Family, StringComparison.OrdinalIgnoreCase)
                ? profile.Name
                : $"{profile.Name} ({profile.Family})";
            var checkBox = new CheckBox { Content = label, IsChecked = current.Contains(profile.Name) };
            checkboxes.Add((checkBox, profile.Name));
            panel.Children.Add(checkBox);
        }
        panel.Children.Add(new TextBlock
        {
            Text = "Leaving all unchecked means this zone is written to every radio (same as never tagging it).",
            FontSize = 11,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0)),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 260,
        });

        var dialog = new ContentDialog
        {
            Title = $"Target Radios - {zoneName}",
            Content = panel,
            PrimaryButtonText = "OK",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return null;

        var selected = checkboxes.Where(c => c.Box.IsChecked == true).Select(c => c.Name);
        return ZoneRadioTargets.Format(selected);
    }
}
