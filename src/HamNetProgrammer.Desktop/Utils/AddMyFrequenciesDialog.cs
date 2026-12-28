using System.Globalization;
using HamNetProgrammer.Core.Import;
using HamNetProgrammer.Core.Planning;
using HamNetProgrammer.Core.Radios.AnyTone.Codecs;
using HamNetProgrammer.Core.Radios.Ferrite;
using HamNetProgrammer.Core.Radios.Uniden;
using Microsoft.Data.Sqlite;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Picks from the frequencies kept on the Scanner page to add to a zone, receive-only.</summary>
public static class AddMyFrequenciesDialog
{
    private const int MaxInScanList = 50;
    private const string AllGroups = "All groups";

    private sealed record Row(MyFrequency Frequency)
    {
        public string Name => Frequency.Name;
        public string FrequencyMHz => (Frequency.FrequencyHz / 1e6).ToString("F4", CultureInfo.InvariantCulture);
        public string Details => Frequency.Notes.Length > 0 ? Frequency.Notes : Frequency.Group;
    }

    /// <returns>The frequencies to add, or null if cancelled.</returns>
    public static async Task<IReadOnlyList<MyFrequency>?> ShowAsync(XamlRoot xamlRoot, SqliteConnection db, long zoneId, string zoneName)
    {
        // The user's own, imported ones they've put in a group, and local businesses, nearest first.
        List<MyFrequency> mine;
        using (var library = Bc125LibraryDatabase.OpenOrCreate(AppPaths.Bc125LibraryDbPath))
        {
            var here1 = FerriteExport.LocatorToLatLon(AddRepeatersDialog.SavedLocator());
            double Away(Bc125LibraryChannel c) => here1 is { } h && c.Latitude is { } la && c.Longitude is { } lo ? FrequencyListReader.DistanceKm(h.Lat, h.Lon, la, lo) : 0;
            mine = Bc125LibraryDatabase.Search(library, null, null, null)
                .Where(c => c.Mine || c.Group.Length > 0 || c.Latitude is not null)
                .OrderBy(c => c.Latitude is null ? 0 : 1).ThenBy(Away)
                .Select(c => new MyFrequency(c.Name, c.FrequencyHz, c.Modulation, c.Group.Length > 0 || c.Mine ? c.Group : ScannerSuggestion.BusinessSection, c.Notes)).ToList();
        }
        var here = MyFrequencyZones.AlreadyInZone(db, zoneId, mine);
        var suitable = mine.Where(f => MyFrequencyZones.SuitsAnyTone(f) && !here.Contains(f)).ToList();
        if (suitable.Count == 0)
        {
            await new ContentDialog
            {
                Title = "Add from Library",
                Content = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = mine.Count == 0 ? "The library is empty. On the Scanner page, press Get Local Business List, or add your own with Add a Frequency or Paste a List. If Scanner isn't in the menu, turn it on under My radios in Settings."
                        : here.Count > 0 ? "All of them that this radio can receive are in this zone already."
                        : "None of them are on frequencies this radio can receive (136 to 174 and 400 to 480 MHz, FM).",
                },
                CloseButtonText = "OK",
                XamlRoot = xamlRoot,
            }.ShowAsync();
            return null;
        }

        var grey = new SolidColorBrush(ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));
        var orange = new SolidColorBrush(ColorHelper.FromArgb(255, 0xe0, 0x92, 0x4a));
        var channelsInZone = ZoneChannelFit.CountChannels(db, zoneId);
        var room = ZoneRecordCodec.MaxMembers - channelsInZone;
        var leftOut = mine.Count(f => !MyFrequencyZones.SuitsAnyTone(f));

        var intro = new TextBlock
        {
            Text = "Local businesses and your own frequencies, from the Scanner page's library. They are added as receive-only channels."
                + (leftOut > 0 ? $" {leftOut} not listed: this radio receives FM on 136 to 174 and 400 to 480 MHz." : ""),
            FontSize = 12, Foreground = grey, TextWrapping = TextWrapping.Wrap,
        };
        var groups = suitable.Select(f => f.Group).Where(g => g.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(g => g, StringComparer.OrdinalIgnoreCase);
        var groupBox = new ComboBox { Header = "Group", ItemsSource = new[] { AllGroups }.Concat(groups).ToList(), SelectedIndex = 0, Width = 180 };
        var searchBox = new TextBox { Header = "Find", PlaceholderText = "Name or notes contain...", Width = 300 };
        var filterRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        filterRow.Children.Add(groupBox);
        filterRow.Children.Add(searchBox);

        var selectAll = new Button { Content = "Select All" };
        var selectNone = new Button { Content = "Select None" };
        var countText = new TextBlock { FontSize = 12, Foreground = grey, VerticalAlignment = VerticalAlignment.Center };
        var selectRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var element in new FrameworkElement[] { selectAll, selectNone, countText }) selectRow.Children.Add(element);
        var listView = new ListView { Height = 300, SelectionMode = ListViewSelectionMode.Multiple, ItemTemplate = BuildItemTemplate() };
        var advice = new TextBlock { FontSize = 12, Foreground = orange, TextWrapping = TextWrapping.Wrap, MinHeight = 32 };

        var panel = new StackPanel { Spacing = 8, Width = 500 };
        foreach (var element in new UIElement[] { intro, filterRow, selectRow, listView, advice }) panel.Children.Add(element);
        var dialog = new ContentDialog
        {
            Title = $"Add from Library - {zoneName}",
            Content = panel,
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false,
            XamlRoot = xamlRoot,
        };

        void ShowSelection()
        {
            var ticked = listView.SelectedItems.Count;
            countText.Text = $"{listView.Items.Count} listed, {ticked} ticked";
            dialog.PrimaryButtonText = ticked > 1 ? $"Add {ticked}" : "Add";
            dialog.IsPrimaryButtonEnabled = ticked > 0 && ticked <= room;
            advice.Text = ticked > room ? $"A zone holds up to {ZoneRecordCodec.MaxMembers} channels, and this one has room for {room} more. Untick {ticked - room}."
                : ticked > 0 && channelsInZone + ticked > MaxInScanList
                    ? $"The zone will have {channelsInZone + ticked} channels. Scanning covers its first {MaxInScanList}, which is the radio's limit."
                : "";
        }
        void Refresh()
        {
            var group = groupBox.SelectedItem as string;
            var find = searchBox.Text.Trim();
            // Only what's listed can be ticked, so nothing out of sight gets added.
            var ticked = listView.SelectedItems.OfType<Row>().ToHashSet();
            var rows = suitable
                .Where(f => groupBox.SelectedIndex <= 0 || f.Group.Equals(group, StringComparison.OrdinalIgnoreCase))
                .Where(f => find.Length == 0 || f.Name.Contains(find, StringComparison.OrdinalIgnoreCase) || f.Notes.Contains(find, StringComparison.OrdinalIgnoreCase))
                .Select(f => new Row(f)).ToList();
            listView.ItemsSource = rows;
            foreach (var row in rows.Where(ticked.Contains)) listView.SelectedItems.Add(row);
            ShowSelection();
        }
        listView.SelectionChanged += (_, _) => ShowSelection();
        selectAll.Click += (_, _) => listView.SelectAll();
        selectNone.Click += (_, _) => listView.SelectedItems.Clear();
        groupBox.SelectionChanged += (_, _) => Refresh();
        searchBox.TextChanged += (_, _) => Refresh();
        Refresh();

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return null;
        var picked = listView.SelectedItems.OfType<Row>().ToHashSet();
        return listView.Items.OfType<Row>().Where(picked.Contains).Select(r => r.Frequency).ToList(); // in the order listed
    }

    private static DataTemplate BuildItemTemplate() => (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
            <Grid Padding="6,4">
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="135" />
                    <ColumnDefinition Width="80" />
                    <ColumnDefinition Width="*" />
                </Grid.ColumnDefinitions>
                <TextBlock Grid.Column="0" Text="{Binding Name}" FontSize="12" TextTrimming="CharacterEllipsis" />
                <TextBlock Grid.Column="1" Text="{Binding FrequencyMHz}" FontFamily="Consolas" FontSize="12" />
                <TextBlock Grid.Column="2" Text="{Binding Details}" FontSize="11" Foreground="#8896a0"
                           TextTrimming="CharacterEllipsis" ToolTipService.ToolTip="{Binding Details}" />
            </Grid>
        </DataTemplate>
        """);
}
