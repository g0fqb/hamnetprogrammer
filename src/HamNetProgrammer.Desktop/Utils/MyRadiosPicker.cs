using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>The "which radios do you own" tick boxes, used by Settings and the welcome screen. Each tick
/// changes the menu and is saved straight away.</summary>
public static class MyRadiosPicker
{
    private static readonly SolidColorBrush MutedBrush = new(ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));

    /// <param name="onSaved">Told after each tick whether the choice could be saved.</param>
    public static StackPanel Build(Action<bool>? onSaved = null)
    {
        var shown = MyRadios.Load();
        var panel = new StackPanel { Spacing = 6 };
        foreach (var radio in MyRadios.All)
        {
            var label = new StackPanel();
            label.Children.Add(new TextBlock { Text = radio.Name });
            label.Children.Add(new TextBlock { Text = radio.Status, FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap });

            var box = new CheckBox { Content = label, IsChecked = shown.Contains(radio.Tag) };
            AutomationProperties.SetName(box, $"{radio.Name}. {radio.Status}");
            void Changed(bool on)
            {
                if (on) shown.Add(radio.Tag); else shown.Remove(radio.Tag);
                AppShell.ActiveInstance?.ShowRadioPages(shown);
                var saved = MyRadios.TrySave(shown); // on its own line: inside onSaved?.Invoke(...) it is skipped when onSaved is null
                onSaved?.Invoke(saved);
            }
            box.Checked += (_, _) => Changed(true);
            box.Unchecked += (_, _) => Changed(false);
            panel.Children.Add(box);
        }
        return panel;
    }
}
