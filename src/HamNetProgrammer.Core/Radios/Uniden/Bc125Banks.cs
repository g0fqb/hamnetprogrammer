namespace HamNetProgrammer.Core.Radios.Uniden;

/// <summary>
/// The BC125AT/UBC125XLT's 500 channels are divided into 10 fixed 50-channel banks
/// (Owner's Manual, "Understanding Banks", p.20) - bank membership is determined entirely by
/// channel index (Bank 1 = channels 1-50, Bank 2 = 51-100, ...), not a per-channel property you
/// can set. There is no way to move a channel to a different bank without renumbering it.
/// </summary>
public static class Bc125Banks
{
    public const int BankCount = 10;
    public const int ChannelsPerBank = 50;

    /// <summary>Returns the (first, last) channel index for a bank, 1-10.</summary>
    public static (int First, int Last) GetChannelRange(int bankNumber)
    {
        if (bankNumber is < 1 or > BankCount)
            throw new ArgumentOutOfRangeException(nameof(bankNumber), bankNumber, "Bank number must be 1-10.");
        var first = (bankNumber - 1) * ChannelsPerBank + 1;
        return (first, first + ChannelsPerBank - 1);
    }

    /// <summary>Returns the (first, last) channel index spanning an inclusive range of banks, e.g. banks 6-10.</summary>
    public static (int First, int Last) GetChannelRange(int firstBank, int lastBank)
    {
        if (firstBank > lastBank)
            throw new ArgumentException("firstBank must be <= lastBank.");
        return (GetChannelRange(firstBank).First, GetChannelRange(lastBank).Last);
    }

    public static int GetBankNumber(int channelIndex)
    {
        if (channelIndex is < 1 or > 500)
            throw new ArgumentOutOfRangeException(nameof(channelIndex), channelIndex, "Channel index must be 1-500.");
        return (channelIndex - 1) / ChannelsPerBank + 1;
    }
}
