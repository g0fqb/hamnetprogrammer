using System.Globalization;
using System.Text.Json;
using HamNetProgrammer.Core.Planning;
using HamNetProgrammer.Core.Radios.AnyTone.Codecs;
using HamNetProgrammer.Core.Radios.Ferrite;
using Microsoft.Data.Sqlite;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Lists the analogue and DMR repeaters near the user, from ukrepeater.net, to tick and add to a zone.</summary>
public static class AddRepeatersDialog
{
    private const int MaxInScanList = 50;
    private const int ListMaxAgeDays = 7;

    private sealed record Saved(string Locator, double RadiusKm);

    /// <returns>The repeaters to add, or null if cancelled.</returns>
    public static async Task<IReadOnlyList<NearbyRepeater>?> ShowAsync(XamlRoot xamlRoot, SqliteConnection db, long zoneId, string zoneName)
    {
        var grey = new SolidColorBrush(ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));
        var orange = new SolidColorBrush(ColorHelper.FromArgb(255, 0xe0, 0x92, 0x4a));
        var channelsInZone = ZoneChannelFit.CountChannels(db, zoneId);
        var room = ZoneRecordCodec.MaxMembers - channelsInZone;
        var saved = LoadSaved();

        var intro = new TextBlock
        {
            Text = "2 m and 70 cm repeaters and gateways from ukrepeater.net, nearest first, with the tone or colour code set. Any that are off the air are left out. DMR ones are set to talkgroup 9 on slot 2, the usual one for local calls.",
            FontSize = 12, Foreground = grey, TextWrapping = TextWrapping.Wrap,
        };
        var locatorBox = new TextBox { Header = "Your locator", PlaceholderText = "e.g. IO91WM", Text = saved.Locator, CharacterCasing = CharacterCasing.Upper, Width = 150, MaxLength = 6 };
        var radiusBox = new NumberBox { Header = "Within (km)", Minimum = 5, Maximum = 200, Value = saved.RadiusKm, SmallChange = 5, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, Width = 150 };
        var whereRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        whereRow.Children.Add(locatorBox);
        whereRow.Children.Add(radiusBox);
        var analogueBox = new CheckBox { Content = "Analogue", IsChecked = true, MinWidth = 0, VerticalAlignment = VerticalAlignment.Bottom };
        var dmrBox = new CheckBox { Content = "DMR", IsChecked = true, MinWidth = 0, VerticalAlignment = VerticalAlignment.Bottom };
        whereRow.Children.Add(analogueBox);
        whereRow.Children.Add(dmrBox);

        var selectAll = new Button { Content = "Select All" };
        var selectNone = new Button { Content = "Select None" };
        var countText = new TextBlock { FontSize = 12, Foreground = grey, VerticalAlignment = VerticalAlignment.Center };
        var selectRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var element in new FrameworkElement[] { selectAll, selectNone, countText }) selectRow.Children.Add(element);

        var listView = new ListView { Height = 280, SelectionMode = ListViewSelectionMode.Multiple, ItemTemplate = BuildItemTemplate() };
        var advice = new TextBlock { FontSize = 12, Foreground = orange, TextWrapping = TextWrapping.Wrap, MinHeight = 32 };
        var listDate = new TextBlock { FontSize = 12, Foreground = grey, TextWrapping = TextWrapping.Wrap };

        var panel = new StackPanel { Spacing = 8, Width = 500 };
        foreach (var element in new UIElement[] { intro, whereRow, selectRow, listView, advice, listDate }) panel.Children.Add(element);

        var dialog = new ContentDialog
        {
            Title = $"Add Repeaters - {zoneName}",
            Content = panel,
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false,
            XamlRoot = xamlRoot,
        };

        string? listPath = NewestList();
        var problem = "";

        void ShowSelection()
        {
            var ticked = listView.SelectedItems.Count;
            countText.Text = $"{listView.Items.Count} listed, {ticked} ticked";
            dialog.PrimaryButtonText = ticked > 1 ? $"Add {ticked} Repeaters" : "Add";
            dialog.IsPrimaryButtonEnabled = ticked > 0 && ticked <= room;
            advice.Text = problem.Length > 0 ? problem
                : ticked > room ? $"A zone holds up to {ZoneRecordCodec.MaxMembers} channels, and this one has room for {room} more. Untick {ticked - room}."
                : ticked > 0 && channelsInZone + ticked > MaxInScanList
                    ? $"The zone will have {channelsInZone + ticked} channels. Scanning covers its first {MaxInScanList}, which is the radio's limit."
                : "";
        }

        void Refresh()
        {
            problem = "";
            var listed = new List<NearbyRepeater>();
            var ticked = listView.SelectedItems.OfType<NearbyRepeater>().ToHashSet();
            var where = FerriteExport.LocatorToLatLon(locatorBox.Text);
            if (where is null) problem = "Type your locator, such as IO91WM, to see the repeaters near you.";
            else if (analogueBox.IsChecked != true && dmrBox.IsChecked != true) problem = "Tick Analogue, DMR or both.";
            else if (listPath is not null)
            {
                try
                {
                    var radius = double.IsNaN(radiusBox.Value) ? saved.RadiusKm : radiusBox.Value;
                    var near = RepeaterFinder.Find(listPath, where.Value.Lat, where.Value.Lon, radius, analogueBox.IsChecked == true, dmrBox.IsChecked == true);
                    var here = RepeaterFinder.AlreadyInZone(db, zoneId, near);
                    listed = near.Where(r => !here.Contains(r)).ToList();
                    if (listed.Count == 0)
                        problem = here.Count > 0 ? "All the repeaters within this distance are in this zone already." : "No repeaters within this distance. Try a bigger one.";
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
                {
                    problem = $"Could not read the repeater list: {ex.Message}";
                }
            }
            listView.ItemsSource = listed;
            foreach (var repeater in listed.Where(ticked.Contains)) listView.SelectedItems.Add(repeater);
            ShowSelection();
        }

        void ShowListDate(string? trouble = null) => listDate.Text = listPath is null
            ? trouble ?? "Downloading the repeater list..."
            : $"List downloaded {File.GetLastWriteTime(listPath).ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}." + (trouble is null ? "" : $" {trouble}");

        listView.SelectionChanged += (_, _) => ShowSelection();
        selectAll.Click += (_, _) => listView.SelectAll();
        selectNone.Click += (_, _) => listView.SelectedItems.Clear();
        locatorBox.TextChanged += (_, _) => Refresh();
        radiusBox.ValueChanged += (_, _) => Refresh();
        analogueBox.Click += (_, _) => Refresh();
        dmrBox.Click += (_, _) => Refresh();
        Refresh();
        ShowListDate();

        async Task DownloadIfOldAsync()
        {
            if (listPath is not null && DateTime.Now - File.GetLastWriteTime(listPath) < TimeSpan.FromDays(ListMaxAgeDays)) return;
            var dest = Path.Combine(AppPaths.FerriteDownloadsDirectory, $"ukrepeater_{DateTime.Now:yyyy-MM-dd}.csv");
            try
            {
                await FerriteExport.DownloadRepeaterListAsync(dest);
                listPath = dest;
                ShowListDate();
                // Someone already ticking an older list keeps it; the new one is there next time.
                if (listView.SelectedItems.Count == 0) Refresh();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                ShowListDate(listPath is null ? "Could not download the repeater list. Check your internet connection and try again." : "A newer one could not be downloaded.");
            }
        }
        _ = DownloadIfOldAsync();

        var result = await dialog.ShowAsync();
        if (FerriteExport.LocatorToLatLon(locatorBox.Text) is not null)
            Save(new Saved(locatorBox.Text.Trim(), double.IsNaN(radiusBox.Value) ? saved.RadiusKm : radiusBox.Value));
        if (result != ContentDialogResult.Primary) return null;
        var picked = listView.SelectedItems.OfType<NearbyRepeater>().ToHashSet();
        return listView.Items.OfType<NearbyRepeater>().Where(picked.Contains).ToList(); // nearest first
    }

    private static string? NewestList() =>
        Directory.GetFiles(AppPaths.FerriteDownloadsDirectory, "ukrepeater_*.csv").OrderByDescending(File.GetLastWriteTime).FirstOrDefault();

    // Starts from the RT-950 Pro page's locator, if that has been filled in.
    private static Saved LoadSaved()
    {
        try
        {
            if (File.Exists(AppPaths.RepeaterSearchPath) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(AppPaths.RepeaterSearchPath)) is { Locator: not null } saved)
                return saved;
            return new Saved(FerriteExportOptions.Load(AppPaths.FerriteSettingsPath).Locator, 45);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new Saved("", 45); }
    }

    public static string SavedLocator() => LoadSaved().Locator;

    /// <summary>Remembers the locator given on the welcome screen or in Suggest for Me. Ignored if it isn't one.</summary>
    public static void RememberLocator(string locator)
    {
        if (FerriteExport.LocatorToLatLon(locator) is not null) Save(LoadSaved() with { Locator = locator.Trim() });
    }

    private static void Save(Saved saved)
    {
        try { File.WriteAllText(AppPaths.RepeaterSearchPath, JsonSerializer.Serialize(saved)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // only a convenience for next time
    }

    private static DataTemplate BuildItemTemplate()
    {
        const string xaml = """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                <Grid Padding="6,4">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="135" />
                        <ColumnDefinition Width="76" />
                        <ColumnDefinition Width="50" />
                        <ColumnDefinition Width="52" />
                        <ColumnDefinition Width="*" />
                    </Grid.ColumnDefinitions>
                    <TextBlock Grid.Column="0" Text="{Binding ChannelName}" FontSize="12" TextTrimming="CharacterEllipsis" />
                    <TextBlock Grid.Column="1" Text="{Binding FrequencyMHz}" FontFamily="Consolas" FontSize="12" />
                    <TextBlock Grid.Column="2" Text="{Binding Tone}" FontFamily="Consolas" FontSize="12" Foreground="#8896a0" />
                    <TextBlock Grid.Column="3" Text="{Binding Distance}" FontSize="12" />
                    <TextBlock Grid.Column="4" Text="{Binding Details}" FontSize="11" Foreground="#8896a0"
                               TextTrimming="CharacterEllipsis" ToolTipService.ToolTip="{Binding Details}" />
                </Grid>
            </DataTemplate>
            """;
        return (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(xaml);
    }
}
