using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using HamNetProgrammer.Core.Data;
using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>
/// Add/rename/delete RadioProfiles (see that class's remarks) - e.g. splitting "AnyTone" into
/// "878-Shack" and "878-Mobile" once a second physical unit of the same model exists. Everything
/// here commits immediately per action rather than batching behind an OK/Cancel, matching how
/// ZonesPage's own New/Rename/Delete already work - and avoids ever needing a second ContentDialog
/// open at once, which WinUI3 doesn't support per XamlRoot.
/// </summary>
public static class RadioProfileManagerDialog
{
    private sealed record ProfileRow(long Id, string Name, string Family, string Label);

    public static async Task ShowAsync(XamlRoot xamlRoot, SqliteConnection db)
    {
        var listView = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 220, DisplayMemberPath = "Label" };
        var nameBox = new TextBox { PlaceholderText = "Radio name, e.g. 878-Mobile", Width = 220 };
        var familyCombo = new ComboBox { PlaceholderText = "Family (for Add New)", Width = 150, ItemsSource = new[] { ZoneRadioTargets.AnyTone, ZoneRadioTargets.Md380 } };
        var statusText = new TextBlock
        {
            FontSize = 11,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x6b, 0xb0, 0xb8)),
            TextWrapping = TextWrapping.Wrap,
        };

        long? selectedId = null;
        var deleteArmed = false;
        var addButton = new Button { Content = "Add New" };
        var renameButton = new Button { Content = "Rename Selected", IsEnabled = false };
        var deleteButton = new Button { Content = "Delete Selected", IsEnabled = false };

        void Refresh(long? reselectId = null)
        {
            var rows = RadioProfiles.GetAll(db)
                .Select(p => new ProfileRow(p.Id, p.Name, p.Family,
                    string.Equals(p.Name, p.Family, StringComparison.OrdinalIgnoreCase) ? p.Name : $"{p.Name} ({p.Family})"))
                .ToList();
            listView.ItemsSource = rows;
            if (reselectId is { } id)
                listView.SelectedItem = rows.FirstOrDefault(r => r.Id == id);
        }

        listView.SelectionChanged += (_, _) =>
        {
            deleteArmed = false;
            deleteButton.Content = "Delete Selected";
            if (listView.SelectedItem is ProfileRow row)
            {
                selectedId = row.Id;
                nameBox.Text = row.Name;
                renameButton.IsEnabled = true;
                deleteButton.IsEnabled = true;
            }
            else
            {
                selectedId = null;
                renameButton.IsEnabled = false;
                deleteButton.IsEnabled = false;
            }
        };

        addButton.Click += (_, _) =>
        {
            var name = nameBox.Text.Trim();
            if (name.Length == 0) { statusText.Text = "Enter a name first."; return; }
            if (familyCombo.SelectedItem is not string family) { statusText.Text = "Pick a family first."; return; }
            try
            {
                var created = RadioProfiles.Add(db, name, family);
                statusText.Text = $"Added '{name}'.";
                nameBox.Text = "";
                Refresh(created.Id);
            }
            catch (Exception ex)
            {
                statusText.Text = $"Could not add: {ex.Message}";
            }
        };

        renameButton.Click += (_, _) =>
        {
            if (selectedId is not { } id) return;
            var newName = nameBox.Text.Trim();
            if (newName.Length == 0) { statusText.Text = "Enter a name first."; return; }
            try
            {
                RadioProfiles.Rename(db, id, newName);
                statusText.Text = $"Renamed to '{newName}' (any zones tagged with the old name were updated to match).";
                Refresh(id);
            }
            catch (Exception ex)
            {
                statusText.Text = $"Could not rename: {ex.Message}";
            }
        };

        deleteButton.Click += (_, _) =>
        {
            if (selectedId is not { } id) return;
            if (!deleteArmed)
            {
                deleteArmed = true;
                deleteButton.Content = "Click again to confirm delete";
                return;
            }
            try
            {
                RadioProfiles.Delete(db, id);
                statusText.Text = "Deleted (any zones tagged with it are now untagged for that radio - re-tag if needed).";
                deleteArmed = false;
                deleteButton.Content = "Delete Selected";
                nameBox.Text = "";
                Refresh();
            }
            catch (Exception ex)
            {
                statusText.Text = $"Could not delete: {ex.Message}";
            }
        };

        var addRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        addRow.Children.Add(nameBox);
        addRow.Children.Add(familyCombo);

        var actionRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        actionRow.Children.Add(addButton);
        actionRow.Children.Add(renameButton);
        actionRow.Children.Add(deleteButton);

        var panel = new StackPanel { Spacing = 10, MinWidth = 360 };
        panel.Children.Add(new TextBlock
        {
            Text = "Each named radio here can be picked between at Write Codeplug time (when more than one shares a family) and tagged onto individual zones (Zones page > Radios...).",
            FontSize = 11,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0)),
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(listView);
        panel.Children.Add(addRow);
        panel.Children.Add(actionRow);
        panel.Children.Add(statusText);

        Refresh();

        var dialog = new ContentDialog
        {
            Title = "Manage Radios",
            Content = panel,
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = xamlRoot,
        };
        await dialog.ShowAsync();
    }
}
