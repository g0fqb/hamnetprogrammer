using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using HamNetProgrammer.Core.Data;
using HamNetProgrammer.Core.Planning;
using HamNetProgrammer.Desktop.Utils;
using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Desktop.Views;

public sealed partial class GroupListsPage : Page
{
    public sealed record MemberRow(int Position, string Name, string CallType, string DmrId);

    public sealed record ListRow(string Name, bool FromZone)
    {
        public string Origin => FromZone ? $"Made from zone {Name}" : "Your own list";
    }

    public GroupListsPage()
    {
        this.InitializeComponent();
        LoadGroupLists();
    }

    private string? SelectedGroupListName => (GroupListListView.SelectedItem as ListRow)?.Name;
    private bool SelectedIsFromZone => (GroupListListView.SelectedItem as ListRow)?.FromZone == true;

    private void LoadGroupLists(string? selectName = null)
    {
        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            var fromZones = ZoneMadeLists.GroupListNames(db);
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT Name FROM GroupLists ORDER BY Name;";
            using var reader = cmd.ExecuteReader();

            var rows = new List<ListRow>();
            while (reader.Read())
                rows.Add(new ListRow(reader.GetString(0), fromZones.Contains(reader.GetString(0))));

            GroupListListView.ItemsSource = rows;
            SummaryText.Text = $"{rows.Count} group lists ({AppPaths.CodeplugDbPath})";

            if (rows.Count > 0)
            {
                var indexToSelect = selectName is not null ? rows.FindIndex(r => r.Name == selectName) : 0;
                GroupListListView.SelectedIndex = indexToSelect >= 0 ? indexToSelect : 0;
            }
            else
            {
                MemberListView.ItemsSource = null;
            }
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not open codeplug database: {ex.Message}";
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var own = SelectedGroupListName is not null && !SelectedIsFromZone;
        OriginText.Text = SelectedGroupListName is null ? ""
            : own ? "Your own list. The app doesn't change it when you write to the radio."
            : $"Made from zone {SelectedGroupListName}, and updated each time you write to the radio. To change it, edit the zone.";
        if (SelectedGroupListName is not { } name)
        {
            MemberListView.ItemsSource = null;
            return;
        }

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                SELECT glc.Position, ct.Name, ct.CallType, ct.DmrId
                FROM GroupLists gl
                JOIN GroupListContacts glc ON glc.GroupListId = gl.Id
                JOIN Contacts ct ON ct.Id = glc.ContactId
                WHERE gl.Name = $name
                ORDER BY glc.Position;
                """;
            cmd.Parameters.Add(new SqliteParameter("$name", name));
            using var reader = cmd.ExecuteReader();

            var rows = new List<MemberRow>();
            while (reader.Read())
            {
                var position = reader.GetInt32(0);
                var contactName = reader.GetString(1);
                var callType = reader.GetString(2);
                var dmrId = reader.IsDBNull(3) ? "-" : reader.GetInt64(3).ToString();
                rows.Add(new MemberRow(position, contactName, callType, dmrId));
            }

            MemberListView.ItemsSource = rows;
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not load group list '{name}': {ex.Message}";
        }
    }

    private async void OnNewClicked(object sender, RoutedEventArgs e)
    {
        var name = await TextInputDialog.ShowAsync(this.XamlRoot, "New Group List", "Group list name", "");
        if (string.IsNullOrWhiteSpace(name)) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            if (ZoneMadeLists.GroupListNames(db).Contains(name.Trim()))
            {
                SummaryText.Text = $"The zone '{name.Trim()}' already makes a list with that name.";
                return;
            }
            using var cmd = db.CreateCommand();
            cmd.CommandText = "INSERT INTO GroupLists (Name) VALUES ($name);";
            cmd.Parameters.Add(new SqliteParameter("$name", name.Trim()));
            cmd.ExecuteNonQuery();
            LoadGroupLists(name.Trim());
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not create group list: {ex.Message}";
        }
    }

    private async void OnRenameClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedGroupListName is not { } name) return;
        if (SelectedIsFromZone)
        {
            await ZoneMadeListDialog.ShowForGroupListAsync(this.XamlRoot, name);
            return;
        }

        var newName = await TextInputDialog.ShowAsync(this.XamlRoot, "Rename Group List", "Group list name", name);
        if (string.IsNullOrWhiteSpace(newName) || newName.Trim() == name) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            if (ZoneMadeLists.GroupListNames(db).Contains(newName.Trim()))
            {
                SummaryText.Text = $"The zone '{newName.Trim()}' already makes a list with that name.";
                return;
            }
            using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE GroupLists SET Name = $newName WHERE Name = $oldName;";
            cmd.Parameters.Add(new SqliteParameter("$newName", newName.Trim()));
            cmd.Parameters.Add(new SqliteParameter("$oldName", name));
            cmd.ExecuteNonQuery();
            LoadGroupLists(newName.Trim());
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not rename group list: {ex.Message}";
        }
    }

    private async void OnDeleteClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedGroupListName is not { } name) return;
        if (SelectedIsFromZone)
        {
            await ZoneMadeListDialog.ShowForGroupListAsync(this.XamlRoot, name);
            return;
        }

        var dialog = new ContentDialog
        {
            Title = "Delete Group List",
            Content = $"Delete group list '{name}' and its contact membership? Contacts themselves are not deleted.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = this.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            ZoneMadeLists.DeleteGroupList(db, name);
            LoadGroupLists();
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not delete group list: {ex.Message}";
        }
    }

    private async void OnDeleteMultipleClicked(object sender, RoutedEventArgs e)
    {
        var allNames = (GroupListListView.ItemsSource as IEnumerable<ListRow>)?.Where(r => !r.FromZone).Select(r => r.Name).ToList() ?? [];
        if (allNames.Count == 0)
        {
            await ZoneMadeListDialog.ShowNoneOfYourOwnAsync(this.XamlRoot);
            return;
        }

        var toDelete = await BulkDeleteDialog.ShowAsync(this.XamlRoot, "Delete Multiple Group Lists", allNames);
        if (toDelete is null) return;

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            foreach (var name in toDelete) ZoneMadeLists.DeleteGroupList(db, name);

            LoadGroupLists();
            SummaryText.Text = $"Deleted {toDelete.Count} group list(s). " + SummaryText.Text;
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Could not delete group lists: {ex.Message}";
        }
    }
}
