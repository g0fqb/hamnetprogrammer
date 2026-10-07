using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>
/// Shared "tick several, then delete" dialog for the simple named-list pages (Zones, Scan Lists,
/// Group Lists, Roaming Zones) - added 2026-08-16 after these pages grew inconsistently (some had
/// New/Rename/Delete, some had neither, none had a way to remove more than one item at a time).
/// Deliberately a standalone dialog rather than switching the main ListView to multi-select mode -
/// that would have changed what a single click does (currently: select one item, show its members),
/// which every one of these pages relies on constantly. This keeps that behavior untouched and adds
/// bulk removal as a separate, explicit action instead.
/// </summary>
public static class BulkDeleteDialog
{
    public static async Task<List<string>?> ShowAsync(XamlRoot xamlRoot, string title, IReadOnlyList<string> itemNames)
    {
        var checkboxes = itemNames.Select(name => new CheckBox { Content = name }).ToList();
        var listPanel = new StackPanel { Spacing = 4 };
        foreach (var checkBox in checkboxes) listPanel.Children.Add(checkBox);

        var scroller = new ScrollViewer
        {
            Content = listPanel,
            MaxHeight = 320,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };

        var selectAllButton = new Button { Content = "Select All" };
        var selectNoneButton = new Button { Content = "Select None" };
        selectAllButton.Click += (_, _) => { foreach (var checkBox in checkboxes) checkBox.IsChecked = true; };
        selectNoneButton.Click += (_, _) => { foreach (var checkBox in checkboxes) checkBox.IsChecked = false; };

        var buttonRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        buttonRow.Children.Add(selectAllButton);
        buttonRow.Children.Add(selectNoneButton);

        var panel = new StackPanel { Spacing = 10, MinWidth = 320 };
        panel.Children.Add(buttonRow);
        panel.Children.Add(scroller);

        var dialog = new ContentDialog
        {
            Title = title,
            Content = panel,
            PrimaryButtonText = "Delete Selected",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = xamlRoot,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return null;

        var selected = checkboxes.Where(c => c.IsChecked == true).Select(c => (string)c.Content).ToList();
        return selected.Count > 0 ? selected : null;
    }
}
