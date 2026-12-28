using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Data.Sqlite;
using HamNetProgrammer.Core.Data;
using HamNetProgrammer.Core.Online;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>
/// Full channel field editor. Covers every column in the Channels table (the fields the AT-D878UV
/// encoder actually consumes). RT Systems exports a lot more columns than that (2 Tone, 5 Tone,
/// APRS *, Encryption ID, etc.) - those aren't individually modeled in the schema since most are
/// legacy-analog/APRS-only concerns the encoder doesn't use yet, but the CSV importer already
/// preserves them verbatim in Channels.ExtraAttributesJson rather than dropping them. This dialog
/// surfaces that JSON as editable key/value rows so nothing imported is hidden or lost, without a
/// speculative schema migration for fields nothing writes to the radio yet.
/// </summary>
public static class ChannelEditDialog
{
    private sealed record PickerOption(long? Id, string Display);

    public static async Task<bool> ShowAsync(XamlRoot xamlRoot, long channelId, bool isNew = false)
    {
        using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);

        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT ChannelNumber, Name, Mode, RxFrequencyHz, TxFrequencyHz, Bandwidth, Power, AdmitCriteria,
                   ColorCode, TimeSlot, ContactId, RadioIdId, ScanListId, GroupListId, ToneMode, CtcssHz, RxCtcssHz,
                   DcsCode, RxDcsCode, ExtraAttributesJson, RxOnly
            FROM Channels WHERE Id = $id;
            """;
        cmd.Parameters.Add(new SqliteParameter("$id", channelId));
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return false;

        string GetStr(int i) => reader.IsDBNull(i) ? "" : reader.GetValue(i).ToString() ?? "";
        long? GetLongOrNull(int i) => reader.IsDBNull(i) ? null : reader.GetInt64(i);

        var channelNumberBox = new TextBox { Text = GetStr(0) };
        double? GetDoubleOrNull(int i) => reader.IsDBNull(i) ? null : reader.GetDouble(i);
        var nameBox = new TextBox { Text = isNew ? "" : GetStr(1), MaxLength = 16 };
        var type = new ChannelTypeFields(GetStr(2), GetStr(5), GetStr(14), GetDoubleOrNull(15), GetDoubleOrNull(16), GetStr(17), GetStr(18));
        var rxMhzBox = new TextBox { Text = isNew ? "" : (reader.GetInt64(3) / 1_000_000.0).ToString("F5"), PlaceholderText = "e.g. 145.500" };
        var txMhzBox = new TextBox { Text = isNew ? "" : (reader.GetInt64(4) / 1_000_000.0).ToString("F5"), PlaceholderText = "e.g. 145.500" };
        if (isNew)
        {
            // Transmit follows receive until it's typed separately, as most channels use one frequency.
            var last = "";
            rxMhzBox.TextChanged += (_, _) =>
            {
                if (txMhzBox.Text == last) txMhzBox.Text = rxMhzBox.Text;
                last = rxMhzBox.Text;
            };
        }
        var powerCombo = FormField.ClosedCombo(["Low", "Mid", "High", "Turbo"], GetStr(6));
        List<string> admitOptions = ["(none)", "Always", "Channel Free", "Color Code", "CTCSS/DCS"];
        if (GetStr(7) is { Length: > 0 } admit && !admitOptions.Contains(admit, StringComparer.OrdinalIgnoreCase)) admitOptions.Add(admit);
        var admitCombo = FormField.ClosedCombo(admitOptions, GetStr(7));
        var colorCodeCombo = FormField.ClosedCombo(Enumerable.Range(0, 16).Select(n => n.ToString()).ToList(), GetStr(8));
        var timeSlotCombo = FormField.ClosedCombo(["1", "2"], GetStr(9));
        var rxOnlyBox = new CheckBox { Content = "Never transmit on this channel", IsChecked = reader.GetInt64(20) != 0 };
        var extraJson = reader.IsDBNull(19) ? null : reader.GetString(19);

        var contactId = GetLongOrNull(10);
        var radioIdId = GetLongOrNull(11);
        var scanListId = GetLongOrNull(12);
        var groupListId = GetLongOrNull(13);
        reader.Close();

        var contactPicker = ContactPicker.Build(db, contactId, zoneNetwork: NetworkDirectory.GetChannelNetwork(db, channelId));

        var radioIdCombo = BuildPickerCombo(db, "SELECT Id, Callsign FROM RadioIds ORDER BY Callsign;", radioIdId);
        var scanListCombo = BuildPickerCombo(db, "SELECT Id, Name FROM ScanLists ORDER BY Name;", scanListId);
        var groupListCombo = BuildPickerCombo(db, "SELECT Id, Name FROM GroupLists ORDER BY Name;", groupListId);

        // Digital and analogue channels each show only their own fields. Advanced = fields rarely
        // hand-edited (channel number, admit criteria, radio ID, plus whatever RT Systems columns
        // aren't individually modeled) - hidden by default per user request.
        var form = new StackPanel { Spacing = 8 };
        form.Children.Add(type.TypeRow);
        form.Children.Add(FormField.Row("Name", nameBox, "The channel's display name on the radio (max 16 characters)."));
        form.Children.Add(FormField.Row("Rx Frequency (MHz)", rxMhzBox, "The frequency this channel listens on."));
        form.Children.Add(FormField.Row("Tx Frequency (MHz)", txMhzBox, "The frequency this channel transmits on. The same as Rx for simplex channels and hotspots."));
        form.Children.Add(ChannelTypeFields.ShiftRow(rxMhzBox, txMhzBox));
        var digitalPanel = new StackPanel { Spacing = 8 };
        digitalPanel.Children.Add(FormField.Row("Contact", contactPicker.Container, "Group Call sends to a talkgroup - type to search your existing talkgroups, or type a new one (e.g. \"TG12345 My New TG\") to create it. Private Call rings one specific person - search their callsign or name (searches your own contacts plus radioid.net live)."));
        digitalPanel.Children.Add(FormField.Row("Color Code", colorCodeCombo, "DMR colour code (0-15). Must match your hotspot/repeater's colour code or you won't be heard and won't hear anyone."));
        digitalPanel.Children.Add(FormField.Row("Repeater Slot", timeSlotCombo, "DMR timeslot (1 or 2) this channel uses. Must match the talkgroup's slot on your hotspot/repeater."));
        form.Children.Add(digitalPanel);
        form.Children.Add(type.AnaloguePanel);
        form.Children.Add(FormField.Row("Tx Power", powerCombo, "Transmit power level."));
        form.Children.Add(FormField.Row("Receive Only", rxOnlyBox, "Stops the transmit button working on this channel. For frequencies you only listen to."));
        // "Belongs to" was the wrong framing - this is a per-channel property (byte 27 of the
        // radio's own channel record: which list turns ON when you scan from THIS channel), not
        // membership in a list (that's ScanListChannels/GroupListContacts, managed on the Scan
        // Lists/Group Lists pages themselves - a different relationship entirely, real confusion
        // once pointed out since both are called "lists").
        form.Children.Add(FormField.Row("Scan List", scanListCombo, "Which scan list activates when you press Scan while on this channel. To edit which channels a scan list itself contains, use the Scan Lists page."));
        var groupListRow = FormField.Row("Group List", groupListCombo, "Which receive group list filters incoming calls on this channel - controls which talkgroups you can hear besides the one you're set to. To edit which contacts a group list itself contains, use the Group Lists page.");
        form.Children.Add(groupListRow);

        var advancedToggle = new CheckBox { Content = "Show advanced fields", Margin = new Thickness(0, 8, 0, 0) };
        form.Children.Add(advancedToggle);

        var advancedPanel = new StackPanel { Spacing = 8, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        advancedPanel.Children.Add(FormField.Row("Channel Number", channelNumberBox, "The channel's position in the radio's overall channel list. Changing this can collide with another channel's number."));
        advancedPanel.Children.Add(FormField.Row("Admit Criteria", admitCombo, "Condition that must be met before the radio will transmit. Not yet written to the radio - recorded here for reference/future use."));
        var radioIdRow = FormField.Row("Radio ID", radioIdCombo, "Which of your programmed DMR IDs this channel transmits with, if you have more than one.");
        advancedPanel.Children.Add(radioIdRow);

        void ShowFieldsForType() =>
            digitalPanel.Visibility = groupListRow.Visibility = radioIdRow.Visibility = ChannelTypeFields.Show(!type.IsAnalogue);
        type.Changed += ShowFieldsForType;
        ShowFieldsForType();

        var extraValues = string.IsNullOrWhiteSpace(extraJson)
            ? new Dictionary<string, string>()
            : JsonSerializer.Deserialize<Dictionary<string, string>>(extraJson) ?? new();
        var extraBoxes = new Dictionary<string, TextBox>();

        if (extraValues.Count > 0)
        {
            // Deliberately NOT phrased "not written to the radio" - Admit Criteria above this
            // heading shares that same status and already says so itself; implying that's what sets this section apart would be
            // misleading. What actually distinguishes this section: these columns have no
            // dedicated field in the schema at all, just raw imported key/value pairs.
            advancedPanel.Children.Add(new TextBlock
            {
                Text = "Other imported fields (not individually modeled in this app yet)",
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                FontSize = 12,
                Margin = new Thickness(0, 10, 0, 0),
            });
            foreach (var (key, value) in extraValues.OrderBy(kv => kv.Key))
            {
                var box = new TextBox { Text = value };
                extraBoxes[key] = box;
                advancedPanel.Children.Add(FormField.Row(key, box, null));
            }
        }

        form.Children.Add(advancedPanel);
        advancedToggle.Checked += (_, _) => advancedPanel.Visibility = Visibility.Visible;
        advancedToggle.Unchecked += (_, _) => advancedPanel.Visibility = Visibility.Collapsed;

        var scrollViewer = new ScrollViewer
        {
            Content = form,
            Height = 560,
            Width = 620,
            Padding = new Thickness(0, 0, 16, 0), // room for the scroll bar
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };

        var problemText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0xe0, 0x92, 0x4a)),
        };
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(problemText);
        content.Children.Add(scrollViewer);

        var dialog = new ContentDialog
        {
            Title = isNew ? "New Channel" : "Edit Channel",
            Content = content,
            PrimaryButtonText = isNew ? "Create" : "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
        };

        // The standard limit is narrower than the form, and cut off its right-hand edge.
        dialog.Resources["ContentDialogMaxWidth"] = 700.0;

        void ClearProblem() => problemText.Visibility = Visibility.Collapsed;
        type.Changed += ClearProblem;
        nameBox.TextChanged += (_, _) => ClearProblem();

        // Keep the window open and say what's wrong, rather than closing with nothing saved.
        dialog.PrimaryButtonClick += (sender, args) =>
        {
            var problem = (string.IsNullOrWhiteSpace(nameBox.Text) ? "Give the channel a name." : null)
                ?? (type.IsAnalogue ? type.Problem() : contactPicker.Problem())
                ?? (int.TryParse(channelNumberBox.Text, out _) && double.TryParse(rxMhzBox.Text, out _) && double.TryParse(txMhzBox.Text, out _) ? null : "Check the channel number and both frequencies. They must be numbers, such as 433.45.");
            if (problem is null) return;
            args.Cancel = true;
            problemText.Text = problem;
            problemText.Visibility = Visibility.Visible;
        };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary) return false;

        if (!int.TryParse(channelNumberBox.Text, out var channelNumber) ||
            !double.TryParse(rxMhzBox.Text, out var rxMhz) ||
            !double.TryParse(txMhzBox.Text, out var txMhz))
        {
            return false;
        }

        foreach (var (key, box) in extraBoxes)
            extraValues[key] = box.Text;
        var updatedExtraJson = extraValues.Count > 0 ? JsonSerializer.Serialize(extraValues) : null;

        using var updateCmd = db.CreateCommand();
        updateCmd.CommandText = """
            UPDATE Channels SET
                ChannelNumber = $channelNumber, Name = $name, Mode = $mode,
                RxFrequencyHz = $rxHz, TxFrequencyHz = $txHz, Bandwidth = $bandwidth, Power = $power,
                AdmitCriteria = $admit, ColorCode = $colorCode, TimeSlot = $timeSlot,
                ContactId = $contactId, RadioIdId = $radioIdId, ScanListId = $scanListId, GroupListId = $groupListId,
                ToneMode = $toneMode, CtcssHz = $ctcss, RxCtcssHz = $rxCtcss, DcsCode = $dcs, RxDcsCode = $rxDcs,
                ExtraAttributesJson = $extraJson, RxOnly = $rxOnly
            WHERE Id = $id;
            """;
        var admitSelected = admitCombo.SelectedItem as string;
        updateCmd.Parameters.Add(new SqliteParameter("$channelNumber", channelNumber));
        updateCmd.Parameters.Add(new SqliteParameter("$name", nameBox.Text.Trim()));
        updateCmd.Parameters.Add(new SqliteParameter("$mode", type.Mode));
        updateCmd.Parameters.Add(new SqliteParameter("$rxHz", (long)Math.Round(rxMhz * 1_000_000)));
        updateCmd.Parameters.Add(new SqliteParameter("$txHz", (long)Math.Round(txMhz * 1_000_000)));
        updateCmd.Parameters.Add(new SqliteParameter("$bandwidth", type.IsAnalogue ? type.Bandwidth : "12.5 kHz"));
        updateCmd.Parameters.Add(new SqliteParameter("$power", (object?)(powerCombo.SelectedItem as string) ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$admit", (object?)(admitSelected == "(none)" ? null : admitSelected) ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$colorCode", (object?)ParseIntOrNull(colorCodeCombo.SelectedItem as string) ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$timeSlot", (object?)ParseIntOrNull(timeSlotCombo.SelectedItem as string) ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$contactId", (object?)(type.IsAnalogue ? null : contactPicker.GetOrCreateId(db)) ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$radioIdId", (object?)(radioIdCombo.SelectedItem as PickerOption)?.Id ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$scanListId", (object?)(scanListCombo.SelectedItem as PickerOption)?.Id ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$groupListId", (object?)(type.IsAnalogue ? null : (groupListCombo.SelectedItem as PickerOption)?.Id) ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$toneMode", type.IsAnalogue ? type.ToneMode : "Off"));
        updateCmd.Parameters.Add(new SqliteParameter("$ctcss", (object?)type.Tone ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$rxCtcss", (object?)type.RxTone ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$dcs", (object?)type.Dcs ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$rxDcs", (object?)type.RxDcs ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$extraJson", (object?)updatedExtraJson ?? DBNull.Value));
        updateCmd.Parameters.Add(new SqliteParameter("$rxOnly", rxOnlyBox.IsChecked == true ? 1L : 0L));
        updateCmd.Parameters.Add(new SqliteParameter("$id", channelId));
        updateCmd.ExecuteNonQuery();

        return true;
    }

    private static ComboBox BuildPickerCombo(SqliteConnection db, string query, long? selectedId)
    {
        var options = new List<PickerOption> { new(null, "(none)") };
        using var cmd = db.CreateCommand();
        cmd.CommandText = query;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            options.Add(new PickerOption(reader.GetInt64(0), reader.GetString(1)));

        var combo = new ComboBox
        {
            ItemsSource = options,
            DisplayMemberPath = "Display",
            SelectedIndex = 0,
        };
        if (selectedId is { } id)
        {
            var match = options.FirstOrDefault(o => o.Id == id);
            if (match is not null) combo.SelectedItem = match;
        }
        return combo;
    }

    private static int? ParseIntOrNull(string? value) => int.TryParse(value, out var v) ? v : null;
}
