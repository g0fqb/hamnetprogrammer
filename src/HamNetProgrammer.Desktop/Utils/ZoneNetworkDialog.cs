using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using HamNetProgrammer.Core.Online;

namespace HamNetProgrammer.Desktop.Utils;

/// Lets a user say which DMR network a zone's hotspot or repeater is on (see NetworkDirectory).
public static class ZoneNetworkDialog
{
    private const string NotSet = "Not set (offer every network)";

    /// <returns>The network's name, "" for not set, or null if cancelled.</returns>
    public static async Task<string?> ShowAsync(XamlRoot xamlRoot, string zoneName, string? current)
    {
        // Plain RadioButtons rather than the grouped RadioButtons control, which opened with nothing
        // selected here - OK would then have cleared the zone's setting.
        var buttons = NetworkDirectory.Networks.Prepend(NotSet)
            .Select(n => new RadioButton { Content = n, GroupName = "ZoneNetwork", IsChecked = n == (current ?? NotSet) })
            .ToList();

        var panel = new StackPanel { Spacing = 8 };
        foreach (var button in buttons) panel.Children.Add(button);
        panel.Children.Add(new TextBlock
        {
            Text = "Pick the network this zone's hotspot is connected to. Only that network's talkgroups are then offered, "
                + "and any channel that won't work on it is marked. Choose Not set for analogue zones, or a hotspot "
                + "that runs more than one network at once.",
            FontSize = 11,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0)),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 320,
        });

        var dialog = new ContentDialog
        {
            Title = $"Network - {zoneName}",
            Content = panel,
            PrimaryButtonText = "OK",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return null;
        var chosen = buttons.FirstOrDefault(b => b.IsChecked == true)?.Content as string;
        return chosen is null ? null : chosen == NotSet ? "" : chosen;
    }
}
