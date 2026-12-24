using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using HamNetProgrammer.Core.Online;

namespace HamNetProgrammer.Desktop.Utils;

/// Lets a user say which DMR network a zone's hotspot or repeater is on (see NetworkDirectory).
public static class ZoneNetworkDialog
{
    private const string NotSet = "Not set (offer every network)";

    /// <returns>The network's name, "" for not set, or null if cancelled.</returns>
    public static async Task<string?> ShowAsync(XamlRoot xamlRoot, IReadOnlyList<string> networks, string zoneName, string? current)
    {
        // A drop-down, not radio buttons: those can get selected just by taking focus when the dialog
        // opens, so an untouched OK sometimes cleared the zone's setting.
        var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var choice in networks.Prepend(NotSet)) combo.Items.Add(choice);
        combo.SelectedIndex = Math.Max(0, combo.Items.IndexOf(current ?? NotSet));

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(combo);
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
        return combo.SelectedItem is not string chosen ? null : chosen == NotSet ? "" : chosen;
    }
}
