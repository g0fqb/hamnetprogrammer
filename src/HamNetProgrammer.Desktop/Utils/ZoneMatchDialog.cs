using HamNetProgrammer.Core.Planning;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Shows what matching would add to each similar zone, and returns the ticked ones, or null if cancelled.</summary>
public static class ZoneMatchDialog
{
    public static async Task<List<ZoneMatchProposal>?> ShowAsync(XamlRoot xamlRoot, string zoneName, ZoneMatchPlan plan)
    {
        var muted = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));
        TextBlock Text(string text, bool heading = false) => new()
        {
            Text = text, TextWrapping = TextWrapping.Wrap, FontSize = heading ? 14 : 12,
            FontWeight = heading ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            Foreground = heading ? new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0xdc, 0xe6, 0xea)) : muted,
        };

        var panel = new StackPanel { Spacing = 6, Width = 440 };
        var boxes = new List<(CheckBox Box, ZoneMatchProposal Proposal)>();
        if (plan.SimilarZones.Count == 0)
            panel.Children.Add(Text($"No other zone shares at least half of {zoneName}'s talkgroups, so there is nothing to match it with."));
        else if (plan.Proposals.Count == 0)
            panel.Children.Add(Text($"These zones already have every talkgroup in {zoneName}: {string.Join(", ", plan.SimilarZones)}."));
        else
        {
            panel.Children.Add(Text($"These zones carry the same talkgroups as {zoneName}, apart from the ones below. " +
                                    "Tick what to add. Each new channel uses that zone's own frequency and colour code. Nothing is removed."));
            foreach (var zone in plan.Proposals.GroupBy(p => p.TargetZoneName))
            {
                panel.Children.Add(Text(zone.Key, heading: true));
                foreach (var p in zone)
                {
                    var box = new CheckBox { Content = p.TalkGroup + (p.Warning is null ? "" : $" ({p.Warning})"), IsChecked = p.Warning is null };
                    boxes.Add((box, p));
                    panel.Children.Add(box);
                }
            }
        }
        if (plan.Extras.Count > 0)
            panel.Children.Add(Text($"Not in {zoneName}: {string.Join(", ", plan.Extras)}. These stay as they are."));

        var dialog = new ContentDialog
        {
            Title = $"Match other zones to {zoneName}",
            Content = new ScrollViewer { Content = panel, MaxHeight = 420, Padding = new Thickness(0, 0, 16, 0) },
            CloseButtonText = boxes.Count > 0 ? "Not Now" : "Close",
            XamlRoot = xamlRoot,
        };
        if (boxes.Count > 0)
        {
            dialog.PrimaryButtonText = "Add Ticked";
            dialog.DefaultButton = ContentDialogButton.Primary;
        }
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return null;
        return boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Proposal).ToList();
    }
}
