using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using HamNetProgrammer.Core.Planning;

namespace HamNetProgrammer.Desktop.Utils;

/// Picks an existing channel for a zone. Only channels that will work there are listed to begin
/// with; the rest can be shown, each with the reason it won't work, and copied to suit the zone.
public static class ZoneChannelPickerDialog
{
    public sealed record Choice(ZoneCandidate Channel, bool MakeCopy);

    public static async Task<Choice?> ShowAsync(XamlRoot xamlRoot, string zoneName, string? zoneSettings, IReadOnlyList<ZoneCandidate> candidates)
    {
        var working = candidates.Where(c => c.Problem is null).ToList();
        var grey = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));
        var orange = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0xe0, 0x92, 0x4a));

        var intro = new TextBlock
        {
            Text = zoneSettings is null
                ? "This zone's channels don't share one frequency, so the app can't tell which channels suit it."
                : $"{zoneName} is set up for {zoneSettings}.",
            FontSize = 12, Foreground = grey, TextWrapping = TextWrapping.Wrap,
        };
        var searchBox = new TextBox { PlaceholderText = "Search by name or channel number..." };
        var showAll = new CheckBox { Content = $"Show {candidates.Count - working.Count} channels that won't work here, or are here already" };
        if (working.Count == candidates.Count) showAll.Visibility = Visibility.Collapsed;
        var listView = new ListView { Height = 300, SelectionMode = ListViewSelectionMode.Single, ItemTemplate = BuildItemTemplate() };
        var advice = new TextBlock { FontSize = 12, Foreground = orange, TextWrapping = TextWrapping.Wrap, MinHeight = 48 };

        var panel = new StackPanel { Spacing = 8, Width = 500 };
        foreach (var element in new UIElement[] { intro, searchBox, showAll, listView, advice }) panel.Children.Add(element);

        var dialog = new ContentDialog
        {
            Title = $"Add Channel - {zoneName}",
            Content = panel,
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false,
            XamlRoot = xamlRoot,
        };

        void ShowSelection()
        {
            var channel = listView.SelectedItem as ZoneCandidate;
            var problem = channel?.Problem;
            // A channel that won't work can still be added, but only with the button that says so.
            dialog.PrimaryButtonText = problem is null ? "Add" : "Make a Copy";
            dialog.IsPrimaryButtonEnabled = channel is not null && (problem is null || channel.CanCopy);
            dialog.SecondaryButtonText = problem is null ? "" : "Add Anyway";
            advice.Text = channel is null
                ? listView.Items.Count == 0 && searchBox.Text.Trim().Length == 0
                    ? "No spare channels are set up for this zone. Tick the box above to copy one from elsewhere, or use New Channel."
                    : ""
                : problem is null ? ""
                : $"{channel.Name} doesn't suit {zoneName}: {problem}."
                    + (channel.CanCopy ? $" Make a Copy adds the same talkgroup using {zoneName}'s own settings, and leaves the original alone." : "");
        }

        void Refresh()
        {
            var query = searchBox.Text.Trim();
            listView.ItemsSource = (showAll.IsChecked == true ? candidates : working)
                .Where(c => query.Length == 0 || c.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || c.ChannelNumber.ToString().Contains(query))
                .OrderBy(c => c.Problem is null ? 0 : c.CanCopy ? 1 : 2)
                .ToList();
            ShowSelection();
        }

        listView.SelectionChanged += (_, _) => ShowSelection();
        searchBox.TextChanged += (_, _) => Refresh();
        showAll.Click += (_, _) => Refresh();
        Refresh();

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.None || listView.SelectedItem is not ZoneCandidate picked) return null;
        return new Choice(picked, MakeCopy: result == ContentDialogResult.Primary && picked.Problem is not null);
    }

    private static DataTemplate BuildItemTemplate()
    {
        const string xaml = """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <Grid Padding="6,4">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="44" />
                        <ColumnDefinition Width="140" />
                        <ColumnDefinition Width="76" />
                        <ColumnDefinition Width="*" />
                    </Grid.ColumnDefinitions>
                    <TextBlock Grid.Column="0" Text="{Binding ChannelNumber}" FontFamily="Consolas" FontSize="12" />
                    <TextBlock Grid.Column="1" Text="{Binding Name}" FontSize="12" TextTrimming="CharacterEllipsis" />
                    <TextBlock Grid.Column="2" Text="{Binding FrequencyMHz}" FontFamily="Consolas" FontSize="12" />
                    <TextBlock Grid.Column="3" Text="{Binding Problem}" FontSize="11" Foreground="#e0924a"
                               TextTrimming="CharacterEllipsis" ToolTipService.ToolTip="{Binding Problem}" />
                </Grid>
            </DataTemplate>
            """;
        return (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(xaml);
    }
}
