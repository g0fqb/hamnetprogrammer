using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using HamNetProgrammer.Core.Data;
using HamNetProgrammer.Core.Online;
using HamNetProgrammer.Desktop.Utils;
using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Desktop.Views;

public sealed partial class ZonesPage : Page
{
    public sealed record ChannelRow(long ChannelId, int Position, string Name, string FrequencyMHz, string TalkGroup, string ColorCodeSlot, Brush TalkGroupBrush);
    public sealed record ZoneRow(string Name, bool IsActive, string? TargetRadios, string TargetRadiosLabel, string? Network);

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
            cmd.CommandText = "SELECT Name, IsActive, TargetRadios, Network FROM Zones ORDER BY Name;";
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
                rows.Add(new ZoneRow(reader.GetString(0), reader.GetInt64(1) != 0, targetRadios, label, network));
            }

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
                SELECT zc.Position, c.Id, c.Name, c.RxFrequencyHz, ct.Name AS TalkGroup, c.ColorCode, c.TimeSlot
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
                rows.Add(new ChannelRow(channelId, position, name, (rxHz / 1_000_000.0).ToString("F5"), talkGroup,
                    $"{colorCode}/{timeSlot}", hasProblem ? problemBrush : normalBrush));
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

        var dialog = new ContentDialog
        {
            Title = "Delete Zone",
            Content = $"Delete zone '{zoneName}' and its channel membership? Channels themselves are not deleted.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = this.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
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

        var toDelete = await BulkDeleteDialog.ShowAsync(this.XamlRoot, "Delete Multiple Zones", allNames);
        if (toDelete is null) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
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
        }
    }

    private async void OnAddChannelClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedZoneName is not { } zoneName) return;

        using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
        var zoneId = GetZoneId(db, zoneName);

        var candidates = ChannelQueries.GetChannelsNotIn(db, "ZoneChannels", "ZoneId", zoneId);
        if (NetworkDirectory.GetZoneNetwork(db, zoneId) is { } network)
        {
            // Don't offer a channel whose talkgroup this zone's hotspot can't reach.
            var unusable = NetworkDirectory.FindProblems(db, network).Select(p => p.ChannelId).ToHashSet();
            candidates = candidates.Where(c => !unusable.Contains(c.ChannelId)).ToList();
        }
        var picked = await ChannelPickerDialog.ShowAsync(this.XamlRoot, candidates);
        if (picked is null) return;

        try
        {
            using var insertCmd = db.CreateCommand();
            insertCmd.CommandText = """
                INSERT INTO ZoneChannels (ZoneId, ChannelId, Position)
                VALUES ($zoneId, $channelId, (SELECT COALESCE(MAX(Position) + 1, 0) FROM ZoneChannels WHERE ZoneId = $zoneId));
                """;
            insertCmd.Parameters.Add(new SqliteParameter("$zoneId", zoneId));
            insertCmd.Parameters.Add(new SqliteParameter("$channelId", picked.ChannelId));
            insertCmd.ExecuteNonQuery();

            LoadChannels($"Added '{picked.Name}'.");
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not add channel: {ex.Message}";
        }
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
