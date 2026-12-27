namespace HamNetProgrammer.Core.Radios.AnyTone;

/// <summary>
/// The picture an AT-D878UV shows while it starts: 160x128, 16-bit colour (RGB565, high byte first),
/// stored column by column from the left, each column from the top down. Worked out from a real
/// radio's own picture (2026-12-27).
/// </summary>
public static class BootPicture
{
    public const int Width = 160;
    public const int Height = 128;
    public const uint Address = 0x02ac0000;
    public const int Length = Width * Height * 2;

    private const int SecondCopyOffset = 0x20000;
    private const uint BlockSize = AnyToneD878OnePassPlan.EraseBlockSize;

    // Which start-up screen the radio is set to show. Only ever read here: it's in the block the radio
    // needs in order to start, so it's better changed from the radio's own menu.
    private const uint StartupScreenAddress = 0x02500000;
    private const int StartupScreenOffset = 6;
    private const byte StartupScreenPicture = 2;

    /// <param name="bgra">Rows from the top, four bytes a pixel: blue, green, red, unused.</param>
    public static byte[] Encode(byte[] bgra)
    {
        if (bgra.Length != Width * Height * 4) throw new ArgumentException($"The picture must be {Width}x{Height}.", nameof(bgra));
        var result = new byte[Length];
        for (var x = 0; x < Width; x++)
            for (var y = 0; y < Height; y++)
            {
                var from = (y * Width + x) * 4;
                var value = (Scale(bgra[from + 2], 31) << 11) | (Scale(bgra[from + 1], 63) << 5) | Scale(bgra[from], 31);
                var to = (x * Height + y) * 2;
                result[to] = (byte)(value >> 8);
                result[to + 1] = (byte)value;
            }
        return result;

        static int Scale(byte value, int max) => (value * max + 127) / 255;
    }

    /// <summary>The reverse of <see cref="Encode"/>, for showing a stored picture on screen.</summary>
    public static byte[] Decode(byte[] stored)
    {
        if (stored.Length != Length) throw new ArgumentException($"A stored picture is {Length} bytes.", nameof(stored));
        var bgra = new byte[Width * Height * 4];
        for (var x = 0; x < Width; x++)
            for (var y = 0; y < Height; y++)
            {
                var from = (x * Height + y) * 2;
                var value = (stored[from] << 8) | stored[from + 1];
                var to = (y * Width + x) * 4;
                bgra[to] = Scale(value & 31, 31);
                bgra[to + 1] = Scale((value >> 5) & 63, 63);
                bgra[to + 2] = Scale(value >> 11, 31);
                bgra[to + 3] = 255;
            }
        return bgra;

        static byte Scale(int value, int max) => (byte)((value * 255 + max / 2) / max);
    }

    /// <summary>
    /// Plans the write: only the picture is sent. Entering a flash block erases all 256KB of it, so this
    /// refuses if the block holds anything unexpected. What is expected is the radio's own second copy of
    /// the picture, halfway through, and a 16-byte marker ending each half. The radio replaces those itself:
    /// sending the old copy back just made the check fail (real radio, 2026-12-27).
    /// </summary>
    public static AnyToneD878OnePassPlan BuildPlan(byte[] stored, ReadRadioMemory read)
    {
        if (stored.Length != Length) throw new ArgumentException($"A stored picture is {Length} bytes.", nameof(stored));
        RequireBlank(Address + Length, SecondCopyOffset - Length - 16);
        RequireBlank(Address + SecondCopyOffset + Length, (int)BlockSize - SecondCopyOffset - Length - 16);
        return AnyToneD878OnePassPlan.FromBlocks([AnyToneD878OnePassPlan.BuildBlock(Address, [new EncodedRegion("BootLogo", Address, stored)])]);

        void RequireBlank(uint address, int length)
        {
            if (read(address, length).AsSpan().IndexOfAnyExcept((byte)0xFF) is var at and >= 0)
                throw new InvalidOperationException($"This radio keeps something else next to its picture (at 0x{address + at:x8}), and sending a picture would erase it.");
        }
    }

    public static bool IsShownAtStartup(ReadRadioMemory read) =>
        read(StartupScreenAddress, 16)[StartupScreenOffset] == StartupScreenPicture;
}
