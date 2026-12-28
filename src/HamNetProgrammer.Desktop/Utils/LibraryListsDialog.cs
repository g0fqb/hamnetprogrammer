using HamNetProgrammer.Core.Radios.Uniden;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Naming a group for ticked library rows, and removing a whole list at once.</summary>
public static class LibraryListsDialog
{
    /// <returns>The group name, empty to take them out of their group, or null if cancelled.</returns>
    public static async Task<string?> ShowSetGroupAsync(XamlRoot xamlRoot, int count, IReadOnlyList<string> existing)
    {
        // A text box rather than an editable drop-down, whose Text isn't updated until it loses focus.
        var nameBox = new TextBox { Header = "Group name", PlaceholderText = "e.g. Local airfields", MaxLength = 40 };
        var panel = new StackPanel { Spacing = 10, Width = 400 };
        panel.Children.Add(nameBox);
        if (existing.Count > 0)
        {
            var pick = new ComboBox { Header = "Or one you already have", ItemsSource = existing, HorizontalAlignment = HorizontalAlignment.Stretch };
            pick.SelectionChanged += (_, _) => { if (pick.SelectedItem is string name) nameBox.Text = name; };
            panel.Children.Add(pick);
        }
        panel.Children.Add(new TextBlock
        {
            Text = "You can search for a group by name, and tick it in Suggest for Me. Leave the name blank to take them out of their group.",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7,
        });
        var dialog = new ContentDialog
        {
            Title = count == 1 ? "Set the group for 1 frequency" : $"Set the group for {count} frequencies",
            Content = panel, PrimaryButtonText = "Set Group", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = xamlRoot,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? nameBox.Text.Trim() : null;
    }

    /// <returns>The list to remove, or null if cancelled.</returns>
    public static async Task<LibraryList?> ShowRemoveAsync(XamlRoot xamlRoot, IReadOnlyList<LibraryList> lists)
    {
        var listView = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single, MaxHeight = 300,
            ItemsSource = lists.Select(l => $"{l.Name}  ({l.Count}{(l.Imported ? ", imported" : ", yours")})").ToList(),
        };
        AutomationProperties.SetName(listView, "Lists in the library");
        var effect = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, MinHeight = 34, Text = "Choose the list to remove." };
        var panel = new StackPanel { Spacing = 10, Width = 460 };
        panel.Children.Add(listView);
        panel.Children.Add(effect);
        var dialog = new ContentDialog
        {
            Title = "Remove a List", Content = panel, PrimaryButtonText = "Remove", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close, IsPrimaryButtonEnabled = false, XamlRoot = xamlRoot,
        };
        listView.SelectionChanged += (_, _) =>
        {
            dialog.IsPrimaryButtonEnabled = listView.SelectedIndex >= 0;
            if (listView.SelectedIndex < 0) return;
            var l = lists[listView.SelectedIndex];
            effect.Text = $"Removes {l.Count} from the library" + (l.Heard > 0 ? $", including {l.Heard} you've marked as heard" : "") + ". Anything already on the scanner stays there.";
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary && listView.SelectedIndex >= 0 ? lists[listView.SelectedIndex] : null;
    }
}
