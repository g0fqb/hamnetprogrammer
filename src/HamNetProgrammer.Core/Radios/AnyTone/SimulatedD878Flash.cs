namespace HamNetProgrammer.Core.Radios.AnyTone;

/// <summary>
/// Stand-in for the AT-D878UV's flash, for trying write plans without a radio. Models the two
/// behaviours that have corrupted real radios in this project: entering a 256KB block erases all of
/// it (including on a second visit), and writing 0x024C0000 wipes its neighbour 0x02500000. It is a
/// model of what has been observed, not of the radio's firmware - passing here doesn't prove a plan
/// works on hardware.
/// </summary>
public sealed class SimulatedD878Flash
{
    private readonly Dictionary<uint, byte[]> _blocks = new();
    private uint? _current;

    public int Restarts { get; private set; }

    public static SimulatedD878Flash FromDump(DumpReader dump)
    {
        var flash = new SimulatedD878Flash();
        foreach (var name in dump.RegionNames)
        {
            var data = dump.GetRegion(name);
            var address = dump.GetRegionAddress(name);
            for (var i = 0; i < data.Length; i++) flash.Set(address + (uint)i, data[i]);
        }
        return flash;
    }

    public void Write(uint address, byte[] data)
    {
        var block = address / AnyToneD878OnePassPlan.EraseBlockSize;
        if (_current != block)
        {
            Erase(block);
            if (block == AnyToneD878CodeplugEncoder.GeneralUsedBitmapsBlockAddress / AnyToneD878OnePassPlan.EraseBlockSize)
                Erase(block + 1);
            _current = block;
        }
        for (var i = 0; i < data.Length; i++) Set(address + (uint)i, data[i]);
    }

    public void EndSession()
    {
        _current = null;
        Restarts++;
    }

    public byte[] Read(uint address, int length)
    {
        var result = new byte[length];
        for (var i = 0; i < length; i++) result[i] = Get(address + (uint)i);
        return result;
    }

    private void Erase(uint block) => Array.Fill(Block(block), (byte)0xFF);
    private void Set(uint address, byte value) => Block(address / AnyToneD878OnePassPlan.EraseBlockSize)[address % AnyToneD878OnePassPlan.EraseBlockSize] = value;
    private byte Get(uint address) => Block(address / AnyToneD878OnePassPlan.EraseBlockSize)[address % AnyToneD878OnePassPlan.EraseBlockSize];

    private byte[] Block(uint block)
    {
        if (_blocks.TryGetValue(block, out var data)) return data;
        data = new byte[AnyToneD878OnePassPlan.EraseBlockSize];
        Array.Fill(data, (byte)0xFF);
        return _blocks[block] = data;
    }
}
