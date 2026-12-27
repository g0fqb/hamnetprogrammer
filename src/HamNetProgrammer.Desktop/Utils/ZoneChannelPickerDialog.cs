using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using HamNetProgrammer.Core.Planning;
using HamNetProgrammer.Core.Radios.AnyTone.Codecs;

namespace HamNetProgrammer.Desktop.Utils;

/// Picks one or more existing channels for a zone. Only channels that will work there are listed to begin
/// with; the rest can be shown, each with the reason it won't work, and copied to suit the zone.
public static class ZoneChannelPickerDialog
{
    // The scan list made from a zone takes its first 50 channels (ZoneScanListBuilder).
    private const int MaxInScanList = 50;

    public sealed record Choice(IReadOnlyList<ZoneCandidate> Channels, bool MakeCopies);

    public static async Task<Choice?> ShowAsync(XamlRoot xamlRoot, string zoneName, string? zoneSettings, int channelsInZone,
        IReadOnlyList<ZoneCandidate> candidates)
    {
        var working = candidates.Where(c => c.Problem is null).ToList();
        var grey = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));
        var orange = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0xe0, 0x92, 0x4a));

        var intro = new TextBlock
        {
            Text = channelsInZone == 0 ? "This zone is empty, so any channel can go in it."
                : zoneSettings is null
                ? "This zone's channels don't share one frequency, so the app can't tell which channels suit it."
                : $"{zoneName} is set up for {zoneSettings}.",
            FontSize = 12, Foreground = grey, TextWrapping = TextWrapping.Wrap,
        };
        var searchBox = new TextBox { PlaceholderText = "Search by name or channel number..." };
        var showAll = new CheckBox { Content = $"Show {candidates.Count - working.Count} channels that won't work here, or are here already" };
        if (working.Count == candidates.Count) showAll.Visibility = Visibility.Collapsed;
        var listView = new ListView { Height = 300, SelectionMode = ListViewSelectionMode.Multiple, ItemTemplate = BuildItemTemplate() };
        var advice = new TextBlock { FontSize = 12, Foreground = orange, TextWrapping = TextWrapping.Wrap, MinHeight = 48 };

        var analogueBox = new CheckBox { Content = "Analogue", IsChecked = true, MinWidth = 0 };
        var digitalBox = new CheckBox { Content = "Digital", IsChecked = true, MinWidth = 0 };
        var unusedBox = new CheckBox { Content = "Only channels not in any zone", MinWidth = 0 };
        var filters = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20 };
        foreach (var box in new[] { analogueBox, digitalBox, unusedBox }) filters.Children.Add(box);

        var selectAll = new Button { Content = "Select All" };
        var selectNone = new Button { Content = "Select None" };
        var countText = new TextBlock { FontSize = 12, Foreground = grey, VerticalAlignment = VerticalAlignment.Center };
        var selectRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var element in new FrameworkElement[] { selectAll, selectNone, countText }) selectRow.Children.Add(element);

        var panel = new StackPanel { Spacing = 8, Width = 500 };
        foreach (var element in new UIElement[] { intro, searchBox, filters, showAll, selectRow, listView, advice }) panel.Children.Add(element);

        var dialog = new ContentDialog
        {
            Title = $"Add Channels - {zoneName}",
            Content = panel,
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false,
            XamlRoot = xamlRoot,
        };

        // Ticks are kept here, not just in the list, so searching or filtering doesn't lose them.
        var ticked = new HashSet<ZoneCandidate>();
        var refreshing = false;
        var room = ZoneRecordCodec.MaxMembers - channelsInZone;

        void ShowSelection()
        {
            var unsuitable = ticked.Where(c => c.Problem is not null).ToList();
            var fits = ticked.Count <= room;
            var allCopyable = unsuitable.All(c => c.CanCopy);
            var hidden = ticked.Count - listView.SelectedItems.Count;
            countText.Text = $"{listView.Items.Count} listed, {ticked.Count} ticked" + (hidden > 0 ? $" ({hidden} not showing)" : "");

            // A channel that won't work can still be added, but only with the button that says so.
            dialog.PrimaryButtonText = unsuitable.Count > 0 ? (ticked.Count == 1 ? "Make a Copy" : "Make Copies")
                : ticked.Count > 1 ? $"Add {ticked.Count} Channels" : "Add";
            dialog.IsPrimaryButtonEnabled = ticked.Count > 0 && fits && allCopyable;
            dialog.SecondaryButtonText = unsuitable.Count > 0 ? "Add Anyway" : "";
            dialog.IsSecondaryButtonEnabled = fits;

            advice.Text = !fits ? $"A zone holds up to {ZoneRecordCodec.MaxMembers} channels, and this one has room for {room} more. Untick {ticked.Count - room}."
                : ticked.Count == 0
                    ? listView.Items.Count == 0 && candidates.Count > 0
                        ? "No channels match. Change the ticks or the search above" + (showAll.Visibility == Visibility.Visible && showAll.IsChecked != true ? ", or show the ones that won't work here to copy one." : ".")
                        : ""
                : unsuitable.Count == 1 && ticked.Count == 1
                    ? $"{unsuitable[0].Name} doesn't suit {zoneName}: {unsuitable[0].Problem}."
                        + (allCopyable ? $" Make a Copy adds the same talkgroup using {zoneName}'s own settings, and leaves the original alone." : "")
                : unsuitable.Count > 0
                    ? $"{unsuitable.Count} of these won't work in {zoneName}. " + (allCopyable
                        ? $"Make Copies adds each of their talkgroups once, using {zoneName}'s own settings. The rest go in as they are."
                        : "Untick them, or use Add Anyway.")
                : channelsInZone + ticked.Count > MaxInScanList
                    ? $"The zone will have {channelsInZone + ticked.Count} channels. Scanning covers its first {MaxInScanList}, which is the radio's limit."
                : "";
        }

        void Refresh()
        {
            var query = searchBox.Text.Trim();
            var listed = (showAll.IsChecked == true ? candidates : working)
                .Where(c => (c.IsDigital ? digitalBox : analogueBox).IsChecked == true)
                .Where(c => unusedBox.IsChecked != true || !c.InAnyZone)
                .Where(c => query.Length == 0 || c.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || c.ChannelNumber.ToString().Contains(query))
                .OrderBy(c => c.Problem is null ? 0 : c.CanCopy ? 1 : 2)
                .ToList();
            refreshing = true;
            listView.ItemsSource = listed;
            foreach (var channel in listed.Where(ticked.Contains)) listView.SelectedItems.Add(channel);
            refreshing = false;
            ShowSelection();
        }

        listView.SelectionChanged += (_, e) =>
        {
            if (refreshing) return;
            foreach (var channel in e.AddedItems.OfType<ZoneCandidate>()) ticked.Add(channel);
            foreach (var channel in e.RemovedItems.OfType<ZoneCandidate>()) ticked.Remove(channel);
            ShowSelection();
        };
        selectAll.Click += (_, _) => { ticked.UnionWith(listView.Items.OfType<ZoneCandidate>()); Refresh(); };
        selectNone.Click += (_, _) => { ticked.Clear(); Refresh(); };
        searchBox.TextChanged += (_, _) => Refresh();
        foreach (var box in new[] { showAll, analogueBox, digitalBox, unusedBox }) box.Click += (_, _) => Refresh();
        Refresh();

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.None || ticked.Count == 0) return null;
        return new Choice(candidates.Where(ticked.Contains).ToList(), // in channel number order
            MakeCopies: result == ContentDialogResult.Primary && ticked.Any(c => c.Problem is not null));
    }

    private static DataTemplate BuildItemTemplate()
    {
        const string xaml = """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <Grid Padding="6,4">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="44" />
                        <ColumnDefinition Width="130" />
                        <ColumnDefinition Width="76" />
                        <ColumnDefinition Width="64" />
                        <ColumnDefinition Width="*" />
                    </Grid.ColumnDefinitions>
                    <TextBlock Grid.Column="0" Text="{Binding ChannelNumber}" FontFamily="Consolas" FontSize="12" />
                    <TextBlock Grid.Column="1" Text="{Binding Name}" FontSize="12" TextTrimming="CharacterEllipsis" />
                    <TextBlock Grid.Column="2" Text="{Binding FrequencyMHz}" FontFamily="Consolas" FontSize="12" />
                    <TextBlock Grid.Column="3" Text="{Binding Type}" FontSize="11" Foreground="#8896a0" VerticalAlignment="Center" />
                    <TextBlock Grid.Column="4" Text="{Binding Problem}" FontSize="11" Foreground="#e0924a"
                               TextTrimming="CharacterEllipsis" ToolTipService.ToolTip="{Binding Problem}" />
                </Grid>
            </DataTemplate>
            """;
        return (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(xaml);
    }
}
