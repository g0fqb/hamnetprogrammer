using System.Runtime.InteropServices.WindowsRuntime;
using HamNetProgrammer.Core.Radios.AnyTone;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Chooses a start-up picture and shows how it will look on the radio. Returns it in the
/// radio's own format, or null if cancelled.</summary>
public static class BootPictureDialog
{
    /// <param name="current">The picture in the newest backup, in the radio's format, if there is one.</param>
    public static async Task<byte[]?> ShowAsync(XamlRoot xamlRoot, byte[]? current)
    {
        byte[]? chosen = null;
        string? path = null;

        var chosenImage = NewImage();
        var fitChoice = FormField.ClosedCombo(["Fill the screen (trims the edges)", "Show the whole picture (black bars)"], "Fill the screen (trims the edges)");
        var chooseButton = new Button { Content = "Choose Picture" };
        var statusText = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Text = "Choose a JPG, PNG or BMP. It's shrunk to 160 x 128, so bold, simple pictures work best." };

        var pictures = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        if (current is not null)
        {
            var currentImage = NewImage();
            currentImage.Source = ToBitmap(current);
            pictures.Children.Add(Framed("In your last backup", currentImage));
        }
        pictures.Children.Add(Framed("New picture", chosenImage));

        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        controls.Children.Add(chooseButton);
        controls.Children.Add(fitChoice);

        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(pictures);
        content.Children.Add(controls);
        content.Children.Add(statusText);
        content.Children.Add(new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Text = "The picture on the radio now is saved first, so you can put it back. Your channels and settings aren't touched. It takes under a minute, and the radio restarts twice.",
        });

        var dialog = new ContentDialog
        {
            Title = "Start-up Picture",
            Content = new ScrollViewer { Content = content },
            PrimaryButtonText = "Send to Radio",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            IsPrimaryButtonEnabled = false,
            XamlRoot = xamlRoot,
        };

        async Task RefreshAsync()
        {
            if (path is null) return;
            try
            {
                chosen = BootPicture.Encode(await PictureLoader.LoadAsync(path, fitChoice.SelectedIndex == 0));
                chosenImage.Source = ToBitmap(chosen);
                statusText.Text = Path.GetFileName(path);
            }
            catch (Exception ex)
            {
                chosen = null;
                chosenImage.Source = null;
                statusText.Text = $"That picture couldn't be opened: {ex.Message}";
            }
            dialog.IsPrimaryButtonEnabled = chosen is not null;
        }

        chooseButton.Click += async (_, _) =>
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker { SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.PicturesLibrary };
            foreach (var type in new[] { ".jpg", ".jpeg", ".png", ".bmp", ".gif" }) picker.FileTypeFilter.Add(type);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            if (await picker.PickSingleFileAsync() is not { } file) return;
            path = file.Path;
            await RefreshAsync();
        };
        fitChoice.SelectionChanged += async (_, _) => await RefreshAsync();

        return await dialog.ShowAsync() == ContentDialogResult.Primary ? chosen : null;
    }

    private static Image NewImage() => new() { Width = 200, Height = 160 };

    private static StackPanel Framed(string label, Image image)
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = label, FontSize = 12 });
        panel.Children.Add(new Border
        {
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Black),
            Child = image,
        });
        return panel;
    }

    private static WriteableBitmap ToBitmap(byte[] stored)
    {
        var bitmap = new WriteableBitmap(BootPicture.Width, BootPicture.Height);
        using (var pixels = bitmap.PixelBuffer.AsStream()) pixels.Write(BootPicture.Decode(stored));
        bitmap.Invalidate();
        return bitmap;
    }
}
