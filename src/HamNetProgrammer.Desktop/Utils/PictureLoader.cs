using HamNetProgrammer.Core.Radios.AnyTone;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Turns any picture Windows can open into the size of the radio's start-up screen, and saves
/// one back as a PNG. Pixels are rows from the top: blue, green, red, alpha.</summary>
public static class PictureLoader
{
    /// <param name="fill">True trims the edges to fill the screen; false shows it all, with black bars.</param>
    public static async Task<byte[]> LoadAsync(string path, bool fill)
    {
        const int width = BootPicture.Width, height = BootPicture.Height;
        using var file = File.OpenRead(path);
        var decoder = await BitmapDecoder.CreateAsync(file.AsRandomAccessStream());

        double w = decoder.OrientedPixelWidth, h = decoder.OrientedPixelHeight;
        var scale = fill ? Math.Max(width / w, height / h) : Math.Min(width / w, height / h);
        var scaledWidth = Math.Max(1, (int)Math.Round(w * scale));
        var scaledHeight = Math.Max(1, (int)Math.Round(h * scale));

        // A photo taken with the camera on its side is scaled before it's turned upright.
        var turned = decoder.OrientedPixelWidth != decoder.PixelWidth;
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)(turned ? scaledHeight : scaledWidth),
            ScaledHeight = (uint)(turned ? scaledWidth : scaledHeight),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        // Premultiplied makes see-through parts black.
        var data = (await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb)).DetachPixelData();

        var result = new byte[width * height * 4];
        var left = (scaledWidth - width) / 2;
        var top = (scaledHeight - height) / 2;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var to = (y * width + x) * 4;
                result[to + 3] = 255;
                int fromX = x + left, fromY = y + top;
                if (fromX < 0 || fromY < 0 || fromX >= scaledWidth || fromY >= scaledHeight) continue;
                Array.Copy(data, (fromY * scaledWidth + fromX) * 4, result, to, 3);
            }
        return result;
    }

    public static async Task SavePngAsync(string path, byte[] bgra)
    {
        using var memory = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, memory);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, BootPicture.Width, BootPicture.Height, 96, 96, bgra);
        await encoder.FlushAsync();
        memory.Seek(0);
        using var file = File.Create(path);
        await memory.AsStreamForRead().CopyToAsync(file);
    }
}
