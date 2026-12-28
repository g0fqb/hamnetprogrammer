using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using HamNetProgrammer.Core.Data;
using HamNetProgrammer.Core.Online;
using HamNetProgrammer.Core.Planning;
using HamNetProgrammer.Desktop.Utils;
using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Desktop.Views;

public sealed partial class ZonesPage : Page
{
    public sealed record ChannelRow(long ChannelId, int Position, string Name, string FrequencyMHz, string Shift, string Type, string TalkGroup, string ColorCodeSlot, Brush TalkGroupBrush);
    public sealed record ZoneRow(string Name, bool IsActive, string? TargetRadios, string TargetRadiosLabel, string? Network, bool MakeScanList);

    public ZonesPage()
    {
        this.InitializeComponent();
        LoadZones();
    }

    private string? SelectedZoneName => (ZoneListView.SelectedItem as ZoneRow)?.Name;

    private void LoadZones(string? selectZoneName = null)
    {
        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT Name, IsActive, TargetRadios, Network, MakeScanList FROM Zones ORDER BY Name;";
            using var reader = cmd.ExecuteReader();

            var rows = new List<ZoneRow>();
            while (reader.Read())
            {
                var targetRadios = reader.IsDBNull(2) ? null : reader.GetString(2);
                var label = ZoneRadioTargets.Parse(targetRadios) is { Count: > 0 } tags
                    ? string.Join("+", tags)
                    : "all radios";
                var network = reader.IsDBNull(3) ? null : reader.GetString(3);
                if (network is not null) label += $" - {network}";
                rows.Add(new ZoneRow(reader.GetString(0), reader.GetInt64(1) != 0, targetRadios, label, network, reader.GetInt64(4) != 0));
            }

            _syncIsOn = ZoneMadeLists.SyncIsOn(db);
            ZoneListView.ItemsSource = rows;

            using var countCmd = db.CreateCommand();
            countCmd.CommandText = "SELECT COUNT(*) FROM Channels;";
            var totalChannels = Convert.ToInt32(countCmd.ExecuteScalar());
            var activeCount = rows.Count(r => r.IsActive);
            SummaryText.Text = $"{rows.Count} zones ({activeCount} active), {totalChannels} channels ({AppPaths.CodeplugDbPath})";

            if (rows.Count > 0)
            {
                var indexToSelect = selectZoneName is not null ? rows.FindIndex(r => r.Name == selectZoneName) : 0;
                ZoneListView.SelectedIndex = indexToSelect >= 0 ? indexToSelect : 0;
            }
            else
            {
                ChannelListView.ItemsSource = null;
            }
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not open codeplug database: {ex.Message}";
        }
    }

    private void OnZoneActiveToggled(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: string zoneName } checkBox) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE Zones SET IsActive = $active WHERE Name = $name;";
            cmd.Parameters.Add(new SqliteParameter("$active", checkBox.IsChecked == true ? 1 : 0));
            cmd.Parameters.Add(new SqliteParameter("$name", zoneName));
            cmd.ExecuteNonQuery();

            LoadZones(zoneName);
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not update zone: {ex.Message}";
        }
    }

    private bool _syncIsOn;

    private void OnMakeScanListClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedZoneName is not { } zoneName) return;
        var make = MakeScanListBox.IsChecked == true;
        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            ZoneMadeLists.SetMakeScanList(db, zoneName, make);
            LoadZones(zoneName);
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not change the scan list: {ex.Message}";
        }
    }

    private void OnCheckAllClicked(object sender, RoutedEventArgs e) => SetAllZonesActive(true);
    private void OnUncheckAllClicked(object sender, RoutedEventArgs e) => SetAllZonesActive(false);

    private void SetAllZonesActive(bool active)
    {
        var selected = SelectedZoneName;
        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE Zones SET IsActive = $active;";
            cmd.Parameters.Add(new SqliteParameter("$active", active ? 1 : 0));
            var changed = cmd.ExecuteNonQuery();

            LoadZones(selected);
            SummaryText.Text = $"{(active ? "Checked" : "Unchecked")} all {changed} zone(s). " + SummaryText.Text;
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not update zones: {ex.Message}";
        }
    }

    private void OnZoneSelectionChanged(object sender, SelectionChangedEventArgs e) => LoadChannels();

    /// <param name="actionResult">A just-completed action's description (e.g. "Removed
    /// 'Home-UK'.") to show alongside the fresh count - without this, add/remove/reorder gave no
    /// visible confirmation beyond the list silently redrawing, easy to miss and no way to tell
    /// whether it actually worked short of counting rows by eye.</param>
    private void LoadChannels(string? actionResult = null)
    {
        // Lists are only made from zones while Sync Lists is on, so the tick means nothing without it.
        MakeScanListBox.Visibility = _syncIsOn && SelectedZoneName is not null ? Visibility.Visible : Visibility.Collapsed;
        MakeScanListBox.IsChecked = (ZoneListView.SelectedItem as ZoneRow)?.MakeScanList;
        if (SelectedZoneName is not { } zoneName)
        {
            ChannelListView.ItemsSource = null;
            ChannelHintText.Text = "Select a zone, then add/reorder/remove its channels.";
            return;
        }

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            var network = (ZoneListView.SelectedItem as ZoneRow)?.Network;
            var problems = network is null ? []
                : NetworkDirectory.FindProblems(db, network, GetZoneId(db, zoneName)).ToDictionary(p => p.ChannelId, p => p.Reason);
            var normalBrush = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0xdc, 0xe6, 0xea));
            var problemBrush = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0xe0, 0x92, 0x4a));

            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                SELECT zc.Position, c.Id, c.Name, c.RxFrequencyHz, ct.Name AS TalkGroup, c.ColorCode, c.TimeSlot, c.TxFrequencyHz, c.Mode, c.RxOnly
                FROM Zones z
                JOIN ZoneChannels zc ON zc.ZoneId = z.Id
                JOIN Channels c ON c.Id = zc.ChannelId
                LEFT JOIN Contacts ct ON ct.Id = c.ContactId
                WHERE z.Name = $name
                ORDER BY zc.Position;
                """;
            cmd.Parameters.Add(new SqliteParameter("$name", zoneName));
            using var reader = cmd.ExecuteReader();

            var rows = new List<ChannelRow>();
            while (reader.Read())
            {
                var position = reader.GetInt32(0);
                var channelId = reader.GetInt64(1);
                var name = reader.GetString(2);
                var rxHz = reader.GetInt64(3);
                var talkGroup = reader.IsDBNull(4) ? "-" : reader.GetString(4);
                var colorCode = reader.IsDBNull(5) ? "-" : reader.GetInt32(5).ToString();
                var timeSlot = reader.IsDBNull(6) ? "-" : reader.GetInt32(6).ToString();

                var hasProblem = problems.TryGetValue(channelId, out var reason);
                if (hasProblem) talkGroup += $" ({reason})";
                var isDigital = reader.GetString(8) == "Digital";
                rows.Add(new ChannelRow(channelId, position, name, (rxHz / 1_000_000.0).ToString("F5"),
                    reader.GetInt64(9) != 0 ? "Rx only" : ChannelTypeFields.Shift(rxHz / 1e6, reader.GetInt64(7) / 1e6) ?? "-", isDigital ? "Digital" : "Analogue",
                    isDigital ? talkGroup : "-", isDigital ? $"{colorCode}/{timeSlot}" : "-", hasProblem ? problemBrush : normalBrush));
            }

            ChannelListView.ItemsSource = rows;
            ChannelHintText.Text = actionResult is not null
                ? $"{actionResult} Zone now has {rows.Count} channel(s)."
                : $"{rows.Count} channel(s) in this zone.";
            if (problems.Count > 0) ChannelHintText.Text += $" {problems.Count} won't work on {network}.";
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not load zone '{zoneName}': {ex.Message}";
        }
    }

    private static long GetZoneId(SqliteConnection db, string zoneName)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Id FROM Zones WHERE Name = $name;";
        cmd.Parameters.Add(new SqliteParameter("$name", zoneName));
        return (long)cmd.ExecuteScalar()!;
    }

    private async void OnNewZoneClicked(object sender, RoutedEventArgs e)
    {
        var name = await TextInputDialog.ShowAsync(this.XamlRoot, "New Zone", "Zone name", "");
        if (string.IsNullOrWhiteSpace(name)) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            using var cmd = db.CreateCommand();
            cmd.CommandText = "INSERT INTO Zones (Name) VALUES ($name);";
            cmd.Parameters.Add(new SqliteParameter("$name", name.Trim()));
            cmd.ExecuteNonQuery();

            LoadZones(name.Trim());
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not create zone: {ex.Message}";
        }
    }

    private async void OnRenameZoneClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedZoneName is not { } zoneName) return;

        var newName = await TextInputDialog.ShowAsync(this.XamlRoot, "Rename Zone", "Zone name", zoneName);
        if (string.IsNullOrWhiteSpace(newName) || newName.Trim() == zoneName) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            ZoneMadeLists.RenameWithZone(db, zoneName, newName.Trim());
            using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE Zones SET Name = $newName WHERE Name = $oldName;";
            cmd.Parameters.Add(new SqliteParameter("$newName", newName.Trim()));
            cmd.Parameters.Add(new SqliteParameter("$oldName", zoneName));
            cmd.ExecuteNonQuery();

            LoadZones(newName.Trim());
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not rename zone: {ex.Message}";
        }
    }

    private async void OnTargetRadiosClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedZoneName is not { } zoneName) return;
        var currentTargets = (ZoneListView.SelectedItem as ZoneRow)?.TargetRadios;

        using var pickerDb = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
        var newTargets = await RadioTargetDialog.ShowAsync(this.XamlRoot, pickerDb, zoneName, currentTargets);
        if (newTargets is null) return; // cancelled

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            using var cmd = db.CreateCommand();
            // Empty string (nothing checked) stores as NULL, not "" - keeps ZoneRadioTargets'
            // "untagged means all radios" semantics working the same way whether a zone was never
            // tagged at all, or was explicitly cleared back to no tags.
            cmd.CommandText = "UPDATE Zones SET TargetRadios = $targets WHERE Name = $name;";
            cmd.Parameters.Add(new SqliteParameter("$targets", newTargets.Length > 0 ? newTargets : (object)DBNull.Value));
            cmd.Parameters.Add(new SqliteParameter("$name", zoneName));
            cmd.ExecuteNonQuery();

            LoadZones(zoneName);
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not update target radios: {ex.Message}";
        }
    }

    private async void OnZoneNetworkClicked(object sender, RoutedEventArgs e)
    {
        if (ZoneListView.SelectedItem is not ZoneRow zone) return;

        List<string> networks;
        using (var listDb = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath))
            networks = NetworkDirectory.GetNetworks(listDb);
        var network = await ZoneNetworkDialog.ShowAsync(this.XamlRoot, networks, zone.Name, zone.Network);
        if (network is null) return; // cancelled

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE Zones SET Network = $network WHERE Name = $name;";
            cmd.Parameters.Add(new SqliteParameter("$network", network.Length > 0 ? network : (object)DBNull.Value));
            cmd.Parameters.Add(new SqliteParameter("$name", zone.Name));
            cmd.ExecuteNonQuery();

            LoadZones(zone.Name);
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not set the zone's network: {ex.Message}";
        }
    }

    private async void OnManageRadiosClicked(object sender, RoutedEventArgs e)
    {
        var selected = SelectedZoneName;
        using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
        await RadioProfileManagerDialog.ShowAsync(this.XamlRoot, db);
        LoadZones(selected); // labels reflect any rename; deleted profiles may have untagged zones
    }

    private async void OnDeleteZoneClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedZoneName is not { } zoneName) return;

        ZoneRemovalPlan plan;
        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            plan = ZoneRemoval.Plan(db, GetZoneId(db, zoneName));
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not check what the zone uses: {ex.Message}";
            return;
        }

        static string Many(int count, string one) => count == 1 ? $"1 {one}" : $"{count} {one}s";
        var going = new List<string>();
        if (plan.Channels.Count > 0) going.Add(Many(plan.Channels.Count, "channel"));
        if (plan.ScanLists.Count > 0) going.Add(Many(plan.ScanLists.Count, "scan list"));
        if (plan.GroupLists.Count > 0) going.Add(Many(plan.GroupLists.Count, "receive group list"));
        if (plan.RoamingZones.Count > 0) going.Add(Many(plan.RoamingZones.Count, "roaming list") + " left empty");
        var entries = plan.RoamingEntries + plan.OtherScanListEntries;
        var details = $"This deletes {string.Join(", ", going)}"
            + (entries > 0 ? $", and {(entries == 1 ? "1 entry" : $"{entries} entries")} for those channels in roaming lists and other scan lists" : "")
            + ". Your talkgroups and contacts stay. A copy of your codeplug is saved first.";
        if (plan.Kept.Count > 0)
            details += $"\n\nStaying, because something else uses them: {string.Join(", ", plan.Kept.Take(8))}"
                + (plan.Kept.Count > 8 ? $" and {plan.Kept.Count - 8} more" : "") + ".";

        var alsoBox = new CheckBox { Content = "Also delete its channels and lists", IsEnabled = plan.Channels.Count > 0 };
        var detailsText = new TextBlock { Text = details, FontSize = 12, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        alsoBox.Checked += (_, _) => detailsText.Visibility = Visibility.Visible;
        alsoBox.Unchecked += (_, _) => detailsText.Visibility = Visibility.Collapsed;
        var content = new StackPanel { Spacing = 10, MaxWidth = 460 };
        content.Children.Add(new TextBlock
        {
            Text = $"Delete the zone '{zoneName}'? Its channels and lists stay in your codeplug, and are still sent to the radio, unless you tick the box.",
            TextWrapping = TextWrapping.Wrap,
        });
        content.Children.Add(alsoBox);
        content.Children.Add(detailsText);

        var dialog = new ContentDialog
        {
            Title = "Delete Zone",
            Content = new ScrollViewer { Content = content },
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = this.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            if (alsoBox.IsChecked == true)
            {
                var copyName = CodeplugCopy.Save(db, "zone_delete");
                ZoneRemoval.Apply(db, plan);
                LoadZones();
                SummaryText.Text = $"Deleted '{zoneName}' with {string.Join(", ", going)}. The codeplug as it was is saved as {copyName}. " + SummaryText.Text;
                return;
            }

            using var cmd = db.CreateCommand();
            cmd.CommandText = "DELETE FROM Zones WHERE Name = $name;";
            cmd.Parameters.Add(new SqliteParameter("$name", zoneName));
            cmd.ExecuteNonQuery();

            LoadZones();
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not delete zone: {ex.Message}";
        }
    }

    private async void OnDeleteMultipleClicked(object sender, RoutedEventArgs e)
    {
        var allNames = (ZoneListView.ItemsSource as IEnumerable<ZoneRow>)?.Select(r => r.Name).ToList() ?? [];
        if (allNames.Count == 0) return;

        if (await BulkDeleteDialog.ShowAsync(this.XamlRoot, "Delete Multiple Zones", allNames,
                "Also delete their channels and lists",
                "Anything still used by a zone you're keeping stays, and so do your talkgroups and contacts. A copy of your codeplug is saved first.")
            is not var (toDelete, alsoChannels)) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            if (alsoChannels)
            {
                var copyName = CodeplugCopy.Save(db, "zone_delete");
                var channels = 0;
                // Planned one at a time, so a channel shared by two of these zones goes with the second.
                foreach (var name in toDelete)
                {
                    var plan = ZoneRemoval.Plan(db, GetZoneId(db, name));
                    ZoneRemoval.Apply(db, plan);
                    channels += plan.Channels.Count;
                }
                LoadZones();
                SummaryText.Text = $"Deleted {toDelete.Count} zone(s) and {channels} channel(s). The codeplug as it was is saved as {copyName}. " + SummaryText.Text;
                return;
            }

            using var tx = db.BeginTransaction();
            foreach (var name in toDelete)
            {
                using var cmd = db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "DELETE FROM Zones WHERE Name = $name;";
                cmd.Parameters.Add(new SqliteParameter("$name", name));
                cmd.ExecuteNonQuery();
            }
            tx.Commit();

            LoadZones();
            SummaryText.Text = $"Deleted {toDelete.Count} zone(s). " + SummaryText.Text;
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not delete zones: {ex.Message}";
        }
    }

    private async void OnNewChannelClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedZoneName is not { } zoneName) return;

        using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
        var zoneId = GetZoneId(db, zoneName);

        var created = await NewChannelDialog.ShowAsync(this.XamlRoot, db, zoneId, zoneName);
        if (created)
        {
            // LoadZones first, not after - it reselects the zone in ZoneListView, which re-fires
            // OnZoneSelectionChanged -> LoadChannels() with no action message, silently clobbering
            // the confirmation below if this ran the other way around.
            LoadZones(zoneName);
            LoadChannels("Created new channel.");
            await MatchOtherZonesAsync(db, zoneId, zoneName, NewestChannelId(db, zoneId));
        }
    }

    private async void OnAddChannelClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedZoneName is not { } zoneName) return;

        using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
        var zoneId = GetZoneId(db, zoneName);

        var choice = await ZoneChannelPickerDialog.ShowAsync(this.XamlRoot, zoneName,
            ZoneChannelFit.DescribeZone(db, zoneId), ZoneChannelFit.CountChannels(db, zoneId), ZoneChannelFit.GetCandidates(db, zoneId));
        if (choice is null) return;

        try
        {
            var (added, copied) = ZoneChannelFit.AddChannels(db, zoneId, choice.Channels, choice.MakeCopies);
            LoadZones(zoneName);
            LoadChannels(choice.Channels.Count == 1
                ? copied == 1 ? $"Added a copy of '{choice.Channels[0].Name}'." : $"Added '{choice.Channels[0].Name}'."
                : $"Added {added + copied} channels" + (copied > 0 ? $", {copied} of them copies." : "."));

            // Only for a single channel: after adding a batch, Match Other Zones is there if it's wanted.
            if (choice.Channels.Count == 1)
                await MatchOtherZonesAsync(db, zoneId, zoneName, copied == 1 ? NewestChannelId(db, zoneId) : choice.Channels[0].ChannelId);
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not add channel: {ex.Message}";
        }
    }

    private async void OnAddRepeatersClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedZoneName is not { } zoneName) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            var zoneId = GetZoneId(db, zoneName);
            var picked = await AddRepeatersDialog.ShowAsync(this.XamlRoot, db, zoneId, zoneName);
            if (picked is null || picked.Count == 0) return;

            var (created, reused) = RepeaterFinder.AddToZone(db, zoneId, picked);
            LoadZones(zoneName);
            LoadChannels($"Added {created + reused} repeater(s)" + (reused > 0 ? $", {reused} of them already in your channel list." : "."));
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not add repeaters: {ex.Message}";
        }
    }

    private async void OnAddMyFrequenciesClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedZoneName is not { } zoneName) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            var zoneId = GetZoneId(db, zoneName);
            var picked = await AddMyFrequenciesDialog.ShowAsync(this.XamlRoot, db, zoneId, zoneName);
            if (picked is null || picked.Count == 0) return;

            var (created, reused) = MyFrequencyZones.AddToZone(db, zoneId, picked);
            LoadZones(zoneName);
            LoadChannels($"Added {created + reused} receive-only channel(s)" + (reused > 0 ? $", {reused} of them already in your channel list." : "."));
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not add your frequencies: {ex.Message}";
        }
    }

    private async void OnMatchZonesClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedZoneName is not { } zoneName) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            await MatchOtherZonesAsync(db, GetZoneId(db, zoneName), zoneName);
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not match zones: {ex.Message}";
        }
    }

    /// <summary>Offers to add this zone's talkgroups to similar zones. With <paramref name="onlyChannelId"/>
    /// (just after adding a channel) it covers that channel only, and stays quiet if there is nothing to offer.</summary>
    private async Task MatchOtherZonesAsync(SqliteConnection db, long zoneId, string zoneName, long? onlyChannelId = null)
    {
        try
        {
            var plan = ZoneMatcher.Plan(db, zoneId, onlyChannelId);
            if (onlyChannelId is not null && plan.Proposals.Count == 0) return;

            var chosen = await ZoneMatchDialog.ShowAsync(this.XamlRoot, zoneName, plan);
            if (chosen is null || chosen.Count == 0) return;

            var added = ZoneMatcher.Apply(db, zoneId, chosen);
            LoadZones(zoneName);
            LoadChannels($"Added {added.Count} channel(s) to other zones: {string.Join(", ", added)}.");
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not match zones: {ex.Message}";
        }
    }

    private static long NewestChannelId(SqliteConnection db, long zoneId)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT MAX(ChannelId) FROM ZoneChannels WHERE ZoneId = $zoneId;";
        cmd.Parameters.Add(new SqliteParameter("$zoneId", zoneId));
        return (long)cmd.ExecuteScalar()!;
    }

    private async void OnEditChannelClicked(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not long channelId) return;

        var saved = await ChannelEditDialog.ShowAsync(this.XamlRoot, channelId);
        if (saved) LoadChannels();
    }

    private void OnRemoveChannelClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedZoneName is not { } zoneName) return;
        if ((sender as Button)?.Tag is not int position) return;

        var removedName = (ChannelListView.ItemsSource as IEnumerable<ChannelRow>)
            ?.FirstOrDefault(r => r.Position == position)?.Name ?? "channel";

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            using var tx = db.BeginTransaction();
            var zoneId = GetZoneId(db, zoneName);

            using (var deleteCmd = db.CreateCommand())
            {
                deleteCmd.Transaction = tx;
                deleteCmd.CommandText = "DELETE FROM ZoneChannels WHERE ZoneId = $zoneId AND Position = $position;";
                deleteCmd.Parameters.Add(new SqliteParameter("$zoneId", zoneId));
                deleteCmd.Parameters.Add(new SqliteParameter("$position", position));
                deleteCmd.ExecuteNonQuery();
            }

            using (var shiftCmd = db.CreateCommand())
            {
                shiftCmd.Transaction = tx;
                shiftCmd.CommandText = "UPDATE ZoneChannels SET Position = Position - 1 WHERE ZoneId = $zoneId AND Position > $position;";
                shiftCmd.Parameters.Add(new SqliteParameter("$zoneId", zoneId));
                shiftCmd.Parameters.Add(new SqliteParameter("$position", position));
                shiftCmd.ExecuteNonQuery();
            }

            tx.Commit();
            LoadChannels($"Removed '{removedName}'.");
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not remove channel: {ex.Message}";
        }
    }

    private void OnMoveUpClicked(object sender, RoutedEventArgs e) => MoveChannel(sender, -1);
    private void OnMoveDownClicked(object sender, RoutedEventArgs e) => MoveChannel(sender, 1);

    private void MoveChannel(object sender, int direction)
    {
        if (SelectedZoneName is not { } zoneName) return;
        if ((sender as Button)?.Tag is not int position) return;
        var otherPosition = position + direction;
        if (otherPosition < 0) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            var zoneId = GetZoneId(db, zoneName);

            using var checkCmd = db.CreateCommand();
            checkCmd.CommandText = "SELECT COUNT(*) FROM ZoneChannels WHERE ZoneId = $zoneId AND Position = $pos;";
            checkCmd.Parameters.Add(new SqliteParameter("$zoneId", zoneId));
            checkCmd.Parameters.Add(new SqliteParameter("$pos", otherPosition));
            var exists = Convert.ToInt32(checkCmd.ExecuteScalar()) > 0;
            if (!exists) return;

            using var tx = db.BeginTransaction();
            const int sentinel = -1;

            void SetPosition(int fromPosition, int toPosition)
            {
                using var cmd = db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE ZoneChannels SET Position = $to WHERE ZoneId = $zoneId AND Position = $from;";
                cmd.Parameters.Add(new SqliteParameter("$to", toPosition));
                cmd.Parameters.Add(new SqliteParameter("$zoneId", zoneId));
                cmd.Parameters.Add(new SqliteParameter("$from", fromPosition));
                cmd.ExecuteNonQuery();
            }

            SetPosition(position, sentinel);
            SetPosition(otherPosition, position);
            SetPosition(sentinel, otherPosition);

            tx.Commit();
            LoadChannels();
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not reorder channel: {ex.Message}";
        }
    }
}
