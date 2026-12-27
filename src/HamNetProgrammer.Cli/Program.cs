using System.IO.Ports;
using System.Threading;
using HamNetProgrammer.Core.Data;
using HamNetProgrammer.Core.Diagnostics;
using HamNetProgrammer.Core.Export;
using HamNetProgrammer.Core.Import;
using HamNetProgrammer.Core.Online;
using HamNetProgrammer.Core.Planning;
using HamNetProgrammer.Core.Radios.AnyTone;
using HamNetProgrammer.Core.Radios.AtsMini;
using HamNetProgrammer.Core.Radios.Ferrite;
using HamNetProgrammer.Core.Radios.AnyTone.CallsignDb;
using HamNetProgrammer.Core.Radios.AnyTone.Codecs;
using HamNetProgrammer.Core.Radios.TyT;
using HamNetProgrammer.Core.Radios.Uniden;

if (args.Length > 0 && args[0].Equals("import", StringComparison.OrdinalIgnoreCase))
    return RunImport(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("query", StringComparison.OrdinalIgnoreCase))
    return RunQuery(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("build-scanlists", StringComparison.OrdinalIgnoreCase))
    return RunBuildScanLists(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("build-grouplists", StringComparison.OrdinalIgnoreCase))
    return RunBuildGroupLists(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("build-roaming", StringComparison.OrdinalIgnoreCase))
    return RunBuildRoaming(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("export-json", StringComparison.OrdinalIgnoreCase))
    return RunExportJson(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("preview", StringComparison.OrdinalIgnoreCase))
    return RunPreview(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("validate-codecs", StringComparison.OrdinalIgnoreCase))
    return RunValidateCodecs(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("encode", StringComparison.OrdinalIgnoreCase))
    return RunEncode(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("simulate-fast-write", StringComparison.OrdinalIgnoreCase))
    return RunSimulateFastWrite(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("simulate-restore", StringComparison.OrdinalIgnoreCase))
    return RunSimulateRestore(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("simulate-restore-memory", StringComparison.OrdinalIgnoreCase))
    return RunSimulateRestoreMemory(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("simulate-boot-picture", StringComparison.OrdinalIgnoreCase))
    return RunSimulateBootPicture(args[1..]);

if (args.Length > 0 && args[0].Equals("simulate-sync", StringComparison.OrdinalIgnoreCase))
    return RunSimulateSync(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("match-zones", StringComparison.OrdinalIgnoreCase))
    return RunMatchZones(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("write-codeplug", StringComparison.OrdinalIgnoreCase))
    return RunWriteCodeplug(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("read-codeplug", StringComparison.OrdinalIgnoreCase))
    return RunReadCodeplug(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("lookup-dmrid", StringComparison.OrdinalIgnoreCase))
    return await RunLookupDmrId(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("callsigndb-test", StringComparison.OrdinalIgnoreCase))
    return await RunCallsignDbTest(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("fix-poweron-block", StringComparison.OrdinalIgnoreCase))
    return RunFixPowerOnBlock(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("test-restore", StringComparison.OrdinalIgnoreCase))
    return RunTestRestore(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("restore-block", StringComparison.OrdinalIgnoreCase))
    return RunRestoreBlock(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("read-region", StringComparison.OrdinalIgnoreCase))
    return RunReadRegion(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("stress-block", StringComparison.OrdinalIgnoreCase))
    return RunStressBlock(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("sync-talkgroups", StringComparison.OrdinalIgnoreCase))
    return RunSyncTalkGroups(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("write-wide-sweep", StringComparison.OrdinalIgnoreCase))
    return RunWriteWideSweep(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("merge-duplicate-talkgroups", StringComparison.OrdinalIgnoreCase))
    return RunMergeDuplicateTalkGroups(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("health-check", StringComparison.OrdinalIgnoreCase))
    return RunHealthCheck(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("mmdvm-check", StringComparison.OrdinalIgnoreCase))
    return RunMmdvmCheck(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("audit-talkgroups", StringComparison.OrdinalIgnoreCase))
    return await RunAuditTalkGroups(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("compare-dumps", StringComparison.OrdinalIgnoreCase))
    return RunCompareDumps(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("decode-channels", StringComparison.OrdinalIgnoreCase))
    return RunDecodeChannels(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("tyt-identify", StringComparison.OrdinalIgnoreCase))
    return RunTytIdentify();

if (args.Length > 0 && args[0].Equals("tyt-dump", StringComparison.OrdinalIgnoreCase))
    return RunTytDump(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("tyt-channels", StringComparison.OrdinalIgnoreCase))
    return RunTytChannels(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("tyt-contacts", StringComparison.OrdinalIgnoreCase))
    return RunTytContacts(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("tyt-grouplists", StringComparison.OrdinalIgnoreCase))
    return RunTytGroupLists(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("tyt-scanlists", StringComparison.OrdinalIgnoreCase))
    return RunTytScanLists(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("tyt-zones", StringComparison.OrdinalIgnoreCase))
    return RunTytZones(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("tyt-import", StringComparison.OrdinalIgnoreCase))
    return RunTytImport(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("bc125-test", StringComparison.OrdinalIgnoreCase))
    return RunBc125Test(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("atsmini-read", StringComparison.OrdinalIgnoreCase))
    return RunAtsMiniRead(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("atsmini-write", StringComparison.OrdinalIgnoreCase))
    return RunAtsMiniWrite(args.Skip(1).ToArray());

if (args.Length > 0 && args[0].Equals("ferrite-export", StringComparison.OrdinalIgnoreCase))
    return RunFerriteExport(args.Skip(1).ToArray());

var peekAddressArg = args.FirstOrDefault(a => a.StartsWith("peek=", StringComparison.OrdinalIgnoreCase));
var pokeArg = args.FirstOrDefault(a => a.StartsWith("poke=", StringComparison.OrdinalIgnoreCase));
var positional = args.Where(a =>
    !a.Equals("dump", StringComparison.OrdinalIgnoreCase) &&
    !a.StartsWith("peek=", StringComparison.OrdinalIgnoreCase) &&
    !a.StartsWith("poke=", StringComparison.OrdinalIgnoreCase)).ToArray();
var runDump = args.Any(a => a.Equals("dump", StringComparison.OrdinalIgnoreCase));

var ports = SerialPort.GetPortNames();
if (ports.Length == 0)
{
    Console.WriteLine("No serial ports found. Plug in the radio's USB programming cable and try again.");
    return 1;
}

Console.WriteLine("Available serial ports:");
foreach (var p in ports) Console.WriteLine($"  {p}");

string portName;
if (positional.Length > 0)
{
    portName = positional[0];
}
else if (ports.Length == 1)
{
    portName = ports[0];
    Console.WriteLine($"Using the only available port: {portName}");
}
else
{
    Console.Write("Enter the COM port to use (e.g. COM5): ");
    portName = Console.ReadLine()?.Trim() ?? string.Empty;
}

if (string.IsNullOrWhiteSpace(portName))
{
    Console.WriteLine("No port selected.");
    return 1;
}

using var radio = new AnyToneD878Transport(portName);

try
{
    Console.WriteLine($"Opening {portName}...");
    radio.Open();

    Console.WriteLine("Starting programming session (radio should show 'PC Mode')...");
    radio.StartProgrammingSession();

    var id = radio.ReadDeviceId();
    Console.WriteLine($"Device identifier: {id}");

    if (peekAddressArg is not null)
    {
        var addr = Convert.ToUInt32(peekAddressArg["peek=".Length..], 16);
        var data = radio.ReadMemory(addr, 64);
        Console.WriteLine($"  0x{addr:x8}: {Convert.ToHexString(data)}");
    }
    else if (pokeArg is not null)
    {
        var parts = pokeArg["poke=".Length..].Split(':');
        var addr = Convert.ToUInt32(parts[0], 16);
        var bytes = Convert.FromHexString(parts[1]);
        if (bytes.Length % 16 != 0) throw new InvalidOperationException("poke data must be a multiple of 16 bytes.");
        for (var i = 0; i < bytes.Length; i += 16)
            radio.WriteMemory(addr + (uint)i, bytes.AsSpan(i, 16));
        Console.WriteLine($"  Wrote {bytes.Length} bytes to 0x{addr:x8} (commits at END).");
    }
    else if (runDump)
    {
        RunFullDump(radio);
    }
    else
    {
        Console.WriteLine("Reading first channel record (0x00800000, 16 bytes, read-only)...");
        var sample = radio.ReadMemory(0x00800000);
        Console.WriteLine($"  {Convert.ToHexString(sample)}");
    }

    Console.WriteLine("Ending programming session...");
    radio.EndProgrammingSession();
    Console.WriteLine("Done. Radio has returned to normal operation.");
    return 0;
}
catch (Exception ex)
{
    Console.WriteLine($"Error: {ex.Message}");
    return 1;
}

static void RunFullDump(AnyToneD878Transport radio)
{
    var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
    var dumpDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "dumps");
    dumpDir = Path.GetFullPath(dumpDir);
    Directory.CreateDirectory(dumpDir);

    var binaryPath = Path.Combine(dumpDir, $"d878uv_{stamp}.bin");
    var manifestPath = Path.Combine(dumpDir, $"d878uv_{stamp}.manifest.csv");

    Console.WriteLine($"Dumping baseline memory regions to {binaryPath}");
    var failures = 0;
    var results = AnyToneD878MemoryDumper.Dump(radio, binaryPath, manifestPath, (region, index, total, bytesDone, totalBytes) =>
    {
        if (index == 1 || index % 25 == 0 || index == total)
            Console.WriteLine($"  [{index}/{total}] {region.Name} (0x{region.Address:x8}, {region.Length} bytes) - {bytesDone:N0}/{totalBytes:N0} bytes");
    });

    foreach (var r in results)
    {
        if (!r.Succeeded)
        {
            failures++;
            Console.WriteLine($"  FAILED: {r.Region.Name} - {r.Error}");
        }
    }

    var totalBytes = results.Sum(r => (long)r.Region.Length);
    Console.WriteLine($"Dump complete: {results.Count} regions, {totalBytes:N0} bytes, {failures} failure(s).");
    Console.WriteLine($"Binary: {binaryPath}");
    Console.WriteLine($"Manifest: {manifestPath}");
}

static async Task<int> RunLookupDmrId(string[] lookupArgs)
{
    if (lookupArgs.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli lookup-dmrid <callsign> [dbPath]");
        return 1;
    }

    var callsign = lookupArgs[0];
    var dbPath = lookupArgs.Length > 1
        ? lookupArgs[1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));
    var cachePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "radioid_users.csv"));

    if (!File.Exists(cachePath) || (DateTime.UtcNow - File.GetLastWriteTimeUtc(cachePath)).TotalDays > 7)
    {
        Console.WriteLine("Downloading radioid.net user database (~17MB, cached for 7 days)...");
        await RadioIdLookup.DownloadToCacheAsync(cachePath);
    }
    else
    {
        Console.WriteLine($"Using cached database ({cachePath}, last updated {File.GetLastWriteTimeUtc(cachePath):yyyy-MM-dd}).");
    }

    var result = RadioIdLookup.FindByCallsign(cachePath, callsign);
    if (result is null)
    {
        Console.WriteLine($"No entry found for callsign '{callsign}'.");
        return 1;
    }

    Console.WriteLine($"Found: {result.Callsign} - DMR ID {result.DmrId} ({result.Name}, {result.Country})");

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    using var cmd = db.CreateCommand();
    cmd.CommandText = "UPDATE RadioIds SET DmrId = $dmrId WHERE Callsign = $callsign;";
    cmd.Parameters.AddWithValue("$dmrId", result.DmrId);
    cmd.Parameters.AddWithValue("$callsign", result.Callsign);
    var rowsUpdated = cmd.ExecuteNonQuery();
    Console.WriteLine(rowsUpdated > 0
        ? $"Updated {rowsUpdated} RadioIds row(s) in {dbPath}."
        : $"No matching RadioIds row for '{callsign}' in {dbPath} - nothing updated.");

    return 0;
}

// Builds the bulk Callsign Database write plan against the real cached radioid.net data (no
// hardware touched) and round-trip-decodes one known entry from the produced bytes to confirm the
// encoder is actually correct before it's ever tried on real, virgin flash territory - the same
// "decode real data, cross-check against a known value" discipline used to validate every other
// codec in this project, just done here instead of via validate-codecs since this format has no
// existing device dump to decode from (it was confirmed empty on real hardware).
static async Task<int> RunCallsignDbTest(string[] testArgs)
{
    var checkCallsign = testArgs.Length > 0 ? testArgs[0] : "G0FQB";
    var cachePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "radioid_users.csv"));

    if (!File.Exists(cachePath) || (DateTime.UtcNow - File.GetLastWriteTimeUtc(cachePath)).TotalDays > 7)
    {
        Console.WriteLine("Downloading radioid.net user database (~17MB, cached for 7 days)...");
        await RadioIdLookup.DownloadToCacheAsync(cachePath);
    }

    Console.WriteLine("Reading full radioid.net database...");
    var users = RadioIdLookup.ReadAll(cachePath);
    Console.WriteLine($"  {users.Count:N0} unique individuals, sorted ascending by DMR ID.");

    var callsignDbUsers = users
        .Select(u => new CallsignDbUser(u.DmrId, u.Callsign, u.Name, u.City, u.State, u.Country))
        .ToList();

    var warnings = new List<string>();
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var regions = CallsignDbEncoder.Build(callsignDbUsers, warnings);
    sw.Stop();

    var totalBytes = regions.Sum(r => (long)r.Data.Length);
    Console.WriteLine($"Encoded {regions.Count} regions, {totalBytes:N0} bytes, in {sw.Elapsed.TotalSeconds:F1}s.");
    foreach (var w in warnings) Console.WriteLine($"  Warning: {w}");

    var target = users.FirstOrDefault(u => u.Callsign.Equals(checkCallsign, StringComparison.OrdinalIgnoreCase));
    if (target is null)
    {
        Console.WriteLine($"Could not find '{checkCallsign}' in the source data to verify against.");
        return 1;
    }

    // Reconstruct the virtual (gapless) entries stream by concatenating every entry bank's real
    // bytes in order, then decode straight from the byte offset the algorithm assigned this user -
    // exactly what a real device does when it follows an index entry's offset field.
    var entryBankRegions = regions.Where(r => r.Name.StartsWith("CallsignDbEntries[")).ToList();
    var virtualStream = new byte[entryBankRegions.Sum(r => r.Data.Length)];
    var pos = 0;
    foreach (var r in entryBankRegions) { r.Data.CopyTo(virtualStream, pos); pos += r.Data.Length; }

    var sortedIndex = callsignDbUsers.FindIndex(u => u.DmrId == target.DmrId);
    long byteOffset = 0;
    for (var i = 0; i < sortedIndex; i++) byteOffset += CallsignDbEntryCodec.Size(callsignDbUsers[i]);

    var callType = virtualStream[byteOffset];
    var decodedId = BcdCodec.Decode(virtualStream.AsSpan((int)byteOffset + 1, 4));
    var nameOffset = (int)byteOffset + CallsignDbEntryCodec.HeaderLength;
    string ReadCString(ref int offset)
    {
        var start = offset;
        while (virtualStream[offset] != 0) offset++;
        var text = System.Text.Encoding.ASCII.GetString(virtualStream, start, offset - start);
        offset++; // skip terminator
        return text;
    }
    var decodedName = ReadCString(ref nameOffset);
    var decodedCity = ReadCString(ref nameOffset);
    var decodedCall = ReadCString(ref nameOffset);
    var decodedState = ReadCString(ref nameOffset);
    var decodedCountry = ReadCString(ref nameOffset);

    Console.WriteLine($"Decoded entry for '{checkCallsign}' at virtual offset {byteOffset}:");
    Console.WriteLine($"  CallType={callType} (expect 0=Private), DmrId={decodedId} (expect {target.DmrId})");
    Console.WriteLine($"  Name='{decodedName}' City='{decodedCity}' Call='{decodedCall}' State='{decodedState}' Country='{decodedCountry}'");
    Console.WriteLine($"  Source: Name='{target.Name}' City='{target.City}' Call='{target.Callsign}' State='{target.State}' Country='{target.Country}'");

    // Field lengths are truncated by design (see CallsignDbEntryCodec's max lengths) - compare
    // against the same truncation, not the raw source, so a long name doesn't read as a false
    // mismatch.
    static string Truncate(string value, int max) => value.Length > max ? value[..max] : value;
    var ok = callType == 0
        && decodedId == target.DmrId
        && decodedCall == Truncate(target.Callsign, 8)
        && decodedName == Truncate(target.Name, 16)
        && decodedCity == Truncate(target.City, 15)
        && decodedState == Truncate(target.State, 16)
        && decodedCountry == Truncate(target.Country, 16);
    Console.WriteLine(ok ? "MATCH - round trip confirmed correct." : "MISMATCH - something is wrong, do not write this to a radio.");
    return ok ? 0 : 1;
}

// Emergency, isolated recovery for the shared 0x02500000 erase block - the same block behind the
// original 2026-07-17 "stuck on Chinese password screen" incident. Splices back every named
// sub-region this project knows about within it (not just the two the built-in Restore path
// covers), in ONE read-modify-write, nothing else touched in the session - the same proven-safe
// pattern, just complete this time.
static int RunFixPowerOnBlock(string[] fixArgs)
{
    if (fixArgs.Length < 2)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli fix-poweron-block <port> <diagnosticsSessionFolder>");
        return 1;
    }

    var portName = fixArgs[0];
    var sessionFolder = fixArgs[1];
    var baselinePath = Path.Combine(sessionFolder, "baseline_before.bin");
    var manifestPath = Path.Combine(sessionFolder, "baseline_before.manifest.csv");
    if (!File.Exists(baselinePath) || !File.Exists(manifestPath))
    {
        Console.WriteLine($"Could not find baseline_before.bin/.manifest.csv in {sessionFolder}");
        return 1;
    }

    var baseline = DumpReader.Load(baselinePath, manifestPath);

    // Every named region AnyToneD878MemoryMap knows about within the shared 0x02500000-
    // 0x02501900 block, with its offset relative to the block start.
    var subRegions = new (string Name, int Offset)[]
    {
        ("PowerOnAndOptionalSettings", 0x0000),
        ("ZoneAChannel", AnyToneD878CodeplugEncoder.ZoneAChannelOffset),
        ("ZoneBChannel", AnyToneD878CodeplugEncoder.ZoneBChannelOffset),
        ("PowerOnSettings", 0x0600),
        ("AprsGeneralSettings", 0x1000),
        ("AprsSendingText", 0x1200),
        ("GpsTemplateText", 0x1280),
        ("MoreOptionalSettings", 0x1400),
        ("AnalogAprsList", 0x1800),
    };

    var missing = subRegions.Where(r => !baseline.HasRegion(r.Name)).Select(r => r.Name).ToList();
    if (missing.Count > 0)
    {
        Console.WriteLine($"Baseline is missing: {string.Join(", ", missing)} - cannot safely proceed.");
        return 1;
    }

    const uint address = AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress;
    const int length = AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockLength;

    using var radio = new AnyToneD878Transport(portName);
    try
    {
        Console.WriteLine($"Opening {portName}...");
        radio.Open();
        radio.StartProgrammingSession();
        var deviceId = radio.ReadDeviceId();
        Console.WriteLine($"Device identifier: {deviceId}");

        Console.WriteLine($"Reading live block at 0x{address:x8} ({length} bytes)...");
        var buffer = new byte[length];
        var offset = 0;
        while (offset < length)
        {
            var chunkLength = (byte)Math.Min(0xFF, length - offset);
            radio.ReadMemory(address + (uint)offset, chunkLength).CopyTo(buffer, offset);
            offset += chunkLength;
        }
        Console.WriteLine($"  Live PowerOnAndOptionalSettings[0..8] before splice: {Convert.ToHexString(buffer.AsSpan(0, 8))}");

        foreach (var (name, regionOffset) in subRegions)
        {
            baseline.GetRegion(name).CopyTo(buffer.AsSpan(regionOffset));
            Console.WriteLine($"  Spliced {name} at offset 0x{regionOffset:x4} ({baseline.GetRegion(name).Length} bytes).");
        }

        Console.WriteLine("Writing spliced block back (this is the only write in this session)...");
        for (var writeOffset = 0; writeOffset < length; writeOffset += 16)
            radio.WriteMemory(address + (uint)writeOffset, buffer.AsSpan(writeOffset, 16));

        Console.WriteLine("Ending programming session (commits - radio will drop off USB and re-enumerate)...");
        radio.EndProgrammingSession();
        radio.Close();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error: {ex.Message}");
        return 1;
    }

    Console.WriteLine("Waiting for the radio to re-enumerate...");
    var deadline = DateTime.Now + TimeSpan.FromSeconds(45);
    while (DateTime.Now < deadline && SerialPort.GetPortNames().Contains(portName))
        Thread.Sleep(500);
    while (DateTime.Now < deadline && !SerialPort.GetPortNames().Contains(portName))
        Thread.Sleep(500);
    if (!SerialPort.GetPortNames().Contains(portName))
    {
        Console.WriteLine("WARNING: port did not reappear within 45s.");
        return 1;
    }
    Thread.Sleep(1500); // let the port fully settle before reopening, same margin used elsewhere

    Console.WriteLine("Verifying with a fresh read-only session...");
    using var verifyRadio = new AnyToneD878Transport(portName);
    try
    {
        verifyRadio.Open();
        verifyRadio.StartProgrammingSession();
        var deviceId = verifyRadio.ReadDeviceId();
        var readBack = new byte[length];
        var off = 0;
        while (off < length)
        {
            var chunkLength = (byte)Math.Min(0xFF, length - off);
            verifyRadio.ReadMemory(address + (uint)off, chunkLength).CopyTo(readBack, off);
            off += chunkLength;
        }
        verifyRadio.EndProgrammingSession();
        verifyRadio.Close();

        Console.WriteLine($"Device identifier: {deviceId}");
        var allMatch = true;
        foreach (var (name, regionOffset) in subRegions)
        {
            var expected = baseline.GetRegion(name).ToArray();
            var actual = readBack.AsSpan(regionOffset, expected.Length);
            var matches = actual.SequenceEqual(expected);
            allMatch &= matches;
            Console.WriteLine($"  {name}: {(matches ? "MATCH" : "MISMATCH")}");
        }
        Console.WriteLine($"Password byte (PowerOnAndOptionalSettings offset 7): 0x{readBack[7]:x2}");
        Console.WriteLine(allMatch
            ? "ALL REGIONS MATCH the known-good baseline."
            : "At least one region did NOT match - do not assume this is fully fixed.");
        return allMatch ? 0 : 1;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Verification read failed: {ex.Message}");
        return 1;
    }
}

// Exercises AnyToneD878CodeplugRestorer's actual shared-block splice logic (the same code
// RadioPage's "Restore Previous Codeplug" button uses) against an existing baseline, WITHOUT
// requiring a fresh Write Codeplug first - restorer normally only ever runs after a same-session
// write auto-captures its own baseline, so this is the first way to test the 9-region-fix
// (2026-07-19) independently, on demand, against whatever's currently on the radio right now.
// Order matches every other write path in this project: RoamingBlock, GeneralUsedBitmapsBlock,
// then ZoneChannelDefaults strictly LAST (see AnyToneD878CodeplugEncoder's erase-block-disturb
// remarks - writing GeneralUsedBitmapsBlock after ZoneChannelDefaults is what corrupts it).
static int RunTestRestore(string[] restoreArgs)
{
    if (restoreArgs.Length < 2)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli test-restore <port> <baselineSessionFolder>");
        return 1;
    }

    var portName = restoreArgs[0];
    var sessionFolder = restoreArgs[1];
    var baselinePath = Path.Combine(sessionFolder, "baseline_before.bin");
    var manifestPath = Path.Combine(sessionFolder, "baseline_before.manifest.csv");
    if (!File.Exists(baselinePath) || !File.Exists(manifestPath))
    {
        Console.WriteLine($"Could not find baseline_before.bin/.manifest.csv in {sessionFolder}");
        return 1;
    }

    var baseline = DumpReader.Load(baselinePath, manifestPath);

    var results = new List<SharedBlockWriteResult>();
    void RunOne(string label, Func<AnyToneD878Transport, EncodedRegion> build)
    {
        Console.WriteLine($"--- {label} ---");
        var result = AnyToneD878CodeplugWriter.WriteAndVerifySharedBlock(portName, build,
            msg => Console.WriteLine($"  {msg}"));
        results.Add(result);
    }

    RunOne("RoamingBlock", radio => AnyToneD878CodeplugRestorer.BuildRestoredRoamingBlock(radio, baseline));
    RunOne("GeneralUsedBitmapsBlock", radio => AnyToneD878CodeplugRestorer.BuildRestoredGeneralUsedBitmapsBlock(radio, baseline));
    RunOne("ZoneChannelDefaults", radio => AnyToneD878CodeplugRestorer.BuildRestoredZoneChannelDefaults(radio, baseline));

    var failed = results.Where(r => !r.Verified).ToList();
    if (failed.Count > 0)
    {
        Console.WriteLine("FAILED - one or more shared blocks did not verify correctly after retries:");
        foreach (var f in failed) Console.WriteLine($"  {f.RegionName}: {f.Error}");
        Console.WriteLine("Do not assume the radio is in a good state. Take a fresh backup and check before writing again.");
        return 1;
    }

    Console.WriteLine("All three shared blocks reported verified during write. Running an independent fresh-session confirmation read...");

    var address = AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress;
    var length = AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockLength;
    var subRegions = new (string Name, int Offset)[]
    {
        ("PowerOnAndOptionalSettings", 0x0000),
        ("ZoneAChannel", AnyToneD878CodeplugEncoder.ZoneAChannelOffset),
        ("ZoneBChannel", AnyToneD878CodeplugEncoder.ZoneBChannelOffset),
        ("PowerOnSettings", 0x0600),
        ("AprsGeneralSettings", 0x1000),
        ("AprsSendingText", 0x1200),
        ("GpsTemplateText", 0x1280),
        ("MoreOptionalSettings", 0x1400),
        ("AnalogAprsList", 0x1800),
    };

    Thread.Sleep(1500);
    using var verifyRadio = new AnyToneD878Transport(portName);
    try
    {
        verifyRadio.Open();
        verifyRadio.StartProgrammingSession();
        var deviceId = verifyRadio.ReadDeviceId();
        var readBack = new byte[length];
        var off = 0;
        while (off < length)
        {
            var chunkLength = (byte)Math.Min(0xFF, length - off);
            verifyRadio.ReadMemory(address + (uint)off, chunkLength).CopyTo(readBack, off);
            off += chunkLength;
        }
        verifyRadio.EndProgrammingSession();
        verifyRadio.Close();

        Console.WriteLine($"Device identifier: {deviceId}");
        var allMatch = true;
        foreach (var (name, regionOffset) in subRegions)
        {
            if (!baseline.HasRegion(name))
            {
                Console.WriteLine($"  {name}: no baseline data, skipped");
                continue;
            }
            var expected = baseline.GetRegion(name).ToArray();
            var actual = readBack.AsSpan(regionOffset, expected.Length);
            var matches = actual.SequenceEqual(expected);
            allMatch &= matches;
            Console.WriteLine($"  {name}: {(matches ? "MATCH" : "MISMATCH")}");
        }
        Console.WriteLine($"Password byte (PowerOnAndOptionalSettings offset 7): 0x{readBack[7]:x2}");
        Console.WriteLine(allMatch
            ? "ALL REGIONS MATCH the baseline - Restorer's 9-region fix confirmed working on real hardware."
            : "At least one region did NOT match - the Restore path still has a real gap.");
        return allMatch ? 0 : 1;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Verification read failed: {ex.Message}");
        return 1;
    }
}

// Restores exactly ONE shared erase block from a baseline, in its own isolated session, leaving
// every other block (including the boot-critical ZoneChannelDefaults) untouched. Built 2026-07-21
// to restore GeneralUsedBitmapsBlock (0x024C0000) after a sparse-write bug erased it, without
// re-writing the already-good boot block that test-restore would also touch. Doubles as an MMDVM
// experiment: restoring the official-CPS-captured content of this block onto a radio that otherwise
// has HamNetProgrammer's channels tests whether this block's content (channel bitmap etc.) is the
// missing piece for MMDVM reception.
static int RunRestoreBlock(string[] args)
{
    if (args.Length < 3)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli restore-block <port> <dumpBasePath> <roaming|generalbitmaps|zonedefaults|grouplists>");
        Console.WriteLine("  <dumpBasePath> is a .bin/.manifest.csv pair without the extension, e.g.");
        Console.WriteLine("  diagnostics\\20260723_100709_ID878UV2\\baseline_after");
        return 1;
    }

    var portName = args[0];
    var dumpBasePath = args[1];
    var blockName = args[2].ToLowerInvariant();

    var baselinePath = dumpBasePath + ".bin";
    var manifestPath = dumpBasePath + ".manifest.csv";
    if (!File.Exists(baselinePath) || !File.Exists(manifestPath))
    {
        Console.WriteLine($"Could not find {baselinePath} / {manifestPath}");
        return 1;
    }

    var baseline = DumpReader.Load(baselinePath, manifestPath);

    Func<AnyToneD878Transport, EncodedRegion> build = blockName switch
    {
        "roaming" => radio => AnyToneD878CodeplugRestorer.BuildRestoredRoamingBlock(radio, baseline),
        "generalbitmaps" => radio => AnyToneD878CodeplugRestorer.BuildRestoredGeneralUsedBitmapsBlock(radio, baseline),
        "zonedefaults" => radio => AnyToneD878CodeplugRestorer.BuildRestoredZoneChannelDefaults(radio, baseline),
        "grouplists" => radio => AnyToneD878CodeplugRestorer.BuildRestoredGroupListsBlock(radio, baseline),
        _ => null!,
    };
    if (build is null)
    {
        Console.WriteLine($"Unknown block '{blockName}' - expected roaming, generalbitmaps, zonedefaults, or grouplists.");
        return 1;
    }

    Console.WriteLine($"Restoring ONLY the {blockName} block from baseline (all other blocks left untouched)...");
    var result = AnyToneD878CodeplugWriter.WriteAndVerifySharedBlock(portName, build,
        msg => Console.WriteLine($"  {msg}"));

    if (!result.Verified)
    {
        Console.WriteLine($"FAILED: {result.Error}");
        Console.WriteLine("Do not assume the radio is in a good state. Take a fresh backup and check before writing again.");
        return 1;
    }

    Console.WriteLine($"{result.RegionName} restored and verified (attempt {result.Attempts}).");
    return 0;
}

// Generic multi-chunk read in ONE session (unlike peek=, which is capped at 64 bytes) - for
// inspecting a wider region without paying a separate reboot cost per 64-byte chunk.
static int RunReadRegion(string[] readArgs)
{
    if (readArgs.Length < 3)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli read-region <port> <hexAddress> <lengthBytes>");
        return 1;
    }
    var portName = readArgs[0];
    var address = Convert.ToUInt32(readArgs[1], 16);
    var length = int.Parse(readArgs[2]);

    using var radio = new AnyToneD878Transport(portName);
    radio.Open();
    radio.StartProgrammingSession();
    var deviceId = radio.ReadDeviceId();
    Console.WriteLine($"Device identifier: {deviceId}");

    var buffer = new byte[length];
    var offset = 0;
    while (offset < length)
    {
        var chunkLength = (byte)Math.Min(0xFF, length - offset);
        radio.ReadMemory(address + (uint)offset, chunkLength).CopyTo(buffer, offset);
        offset += chunkLength;
    }
    radio.EndProgrammingSession();
    radio.Close();

    for (var i = 0; i < buffer.Length; i += 32)
    {
        var chunk = buffer.AsSpan(i, Math.Min(32, buffer.Length - i));
        var ascii = string.Concat(chunk.ToArray().Select(b => b is >= 32 and < 127 ? (char)b : '.'));
        Console.WriteLine($"0x{address + i:x8}: {Convert.ToHexString(chunk),-64} {ascii}");
    }
    return 0;
}

// Reads a dump's ChannelBank[N] records directly (not via SQLite - the dump is ground truth for
// what's actually on the radio, and the SQLite database that produced a given write may not be the
// one active on this machine), filters by a case-insensitive name substring, and for each match
// decodes its ContactIndex and looks up the resulting TalkGroupList entry - so a "channel X keys to
// the wrong talkgroup" report can be checked directly against the real bytes rather than guessed at.
static int RunDecodeChannels(string[] args)
{
    if (args.Length < 2)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli decode-channels <dumpBasePath> <nameSubstring>");
        return 1;
    }

    var dump = DumpReader.Load(args[0] + ".bin", args[0] + ".manifest.csv");
    var filter = args[1];

    var bank = 0;
    var matches = 0;
    while (dump.HasRegion($"ChannelBank[{bank}]"))
    {
        for (var slot = 0; slot < 128; slot++)
        {
            var flatIndex = (uint)(bank * 128 + slot);
            ChannelRecord? record;
            try
            {
                record = ChannelRecordCodec.Decode(dump.GetChannelRecord(flatIndex));
            }
            catch
            {
                continue; // past the end of real channel data in this bank
            }

            if (record.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
            matches++;

            string tgDescription;
            try
            {
                var tg = TalkGroupRecordCodec.Decode(dump.GetTalkGroupRecord((int)record.ContactIndex));
                tgDescription = $"{tg.Name} (TG{tg.DmrId})";
            }
            catch (Exception ex)
            {
                tgDescription = $"<could not decode: {ex.Message}>";
            }

            Console.WriteLine($"Channel #{flatIndex + 1} '{record.Name}': ContactIndex={record.ContactIndex} -> {tgDescription}");
        }
        bank++;
    }

    Console.WriteLine($"{matches} channel(s) matched '{filter}'.");
    return 0;
}

// Diagnostic for the 2026-07-19 "does writing block B corrupt already-good block A" investigation
// (see AnyToneD878CodeplugWriter's remarks). Reads a block's live content ONCE, then writes that
// exact same content back to the SAME address N times, each in its own isolated Start/End session
// - a real physical erase+program cycle every time (the flash controller can't selectively skip
// the erase just because the new bytes happen to match the old ones), but semantically a no-op so
// it never touches anything this radio actually depends on. Deliberately never reads or writes
// anywhere near a DIFFERENT block - the point is to see whether repeatedly cycling ONE block's
// physical flash disturbs an unrelated block elsewhere on the same die, checked separately with
// read-region before and after.
static int RunStressBlock(string[] stressArgs)
{
    if (stressArgs.Length < 4)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli stress-block <port> <hexAddress> <lengthBytes> <cycles>");
        return 1;
    }
    var portName = stressArgs[0];
    var address = Convert.ToUInt32(stressArgs[1], 16);
    var length = int.Parse(stressArgs[2]);
    var cycles = int.Parse(stressArgs[3]);

    byte[] content;
    using (var radio = new AnyToneD878Transport(portName))
    {
        Console.WriteLine($"Opening {portName} to read the block once (this content gets written back unchanged every cycle)...");
        radio.Open();
        radio.StartProgrammingSession();
        Console.WriteLine($"Device identifier: {radio.ReadDeviceId()}");
        content = new byte[length];
        var offset = 0;
        while (offset < length)
        {
            var chunkLength = (byte)Math.Min(0xFF, length - offset);
            radio.ReadMemory(address + (uint)offset, chunkLength).CopyTo(content, offset);
            offset += chunkLength;
        }
        radio.EndProgrammingSession();
    }
    Console.WriteLine($"Read {length:N0} bytes at 0x{address:x8}. Now cycling {cycles} isolated write sessions...");

    for (var cycle = 1; cycle <= cycles; cycle++)
    {
        var deadline = DateTime.Now + TimeSpan.FromSeconds(45);
        while (DateTime.Now < deadline && SerialPort.GetPortNames().Contains(portName)) Thread.Sleep(500);
        while (DateTime.Now < deadline && !SerialPort.GetPortNames().Contains(portName)) Thread.Sleep(500);
        if (!SerialPort.GetPortNames().Contains(portName))
        {
            Console.WriteLine($"WARNING: port did not re-enumerate within 45s before cycle {cycle} - stopping.");
            return 1;
        }
        Thread.Sleep(1500);

        using var radio = new AnyToneD878Transport(portName);
        radio.Open();
        radio.StartProgrammingSession();
        radio.ReadDeviceId();
        for (var offset = 0; offset < length; offset += 16)
            radio.WriteMemory(address + (uint)offset, content.AsSpan(offset, 16));
        radio.EndProgrammingSession();
        radio.Close();
        Console.WriteLine($"  Cycle {cycle}/{cycles} written and committed.");
    }

    Console.WriteLine("Done. Check the OTHER block(s) now with read-region.");
    return 0;
}

// Writes ONLY the talkgroup list (not the Callsign Database - that's much larger/slower and
// unrelated to this specific bug class) and updates the contact-sync fingerprint on success.
// Exists because "write-codeplug" deliberately never touches the talkgroup list (see
// AnyToneD878CodeplugEncoder.Build's includeTalkGroups remarks) - if channels get rewritten
// (recomputing ContactIndex fresh from the CURRENT Contacts table) without ever re-syncing the
// list itself, a channel's index can point at a stale slot on the radio that no longer holds the
// contact it's supposed to (confirmed on real hardware 2026-07-19: a channel's ContactIndex was
// provably correct per today's Contacts table, but the on-device TalkGroupList slot it pointed at
// still held an unrelated contact from an earlier, no-longer-current sync).
static int RunSyncTalkGroups(string[] syncArgs)
{
    if (syncArgs.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli sync-talkgroups <port> [dbPath]");
        return 1;
    }

    var portName = syncArgs[0];
    var dbPath = syncArgs.Length > 1
        ? syncArgs[1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    var warnings = new List<string>();
    var regions = AnyToneD878CodeplugEncoder.BuildTalkGroupsOnly(db, warnings);
    var fingerprint = AnyToneD878CodeplugEncoder.GetContactIndexFingerprint(db);
    var totalBytes = regions.Sum(r => (long)r.Data.Length);
    Console.WriteLine($"Encoded {regions.Count} region(s), {totalBytes:N0} bytes to write.");
    foreach (var w in warnings) Console.WriteLine($"  Warning: {w}");

    // Each TalkGroupList[N] bank region (see AnyToneD878CodeplugEncoder's remarks on bank-based
    // addressing - real hardware corruption 2026-07-19 traced back to treating this as one flat
    // array) gets written in its own committed session and read-back verified. Each bank is at
    // most 100,000 bytes, comfortably under the size that's separately confirmed unsafe in one
    // session (~558,000 bytes silently failed) - a generous maxBytesPerSession here just means
    // WriteRegionChunkedAndVerify writes each bank as a single chunk, no further splitting needed.
    var talkGroupBankRegions = regions.Where(r => r.Name.StartsWith("TalkGroupList[")).OrderBy(r => r.Name).ToList();
    var otherRegions = regions.Where(r => !r.Name.StartsWith("TalkGroupList[")).ToList();

    try
    {
        using (var radio = new AnyToneD878Transport(portName))
        {
            Console.WriteLine($"Opening {portName}...");
            radio.Open();
            radio.StartProgrammingSession();
            Console.WriteLine($"Device identifier: {radio.ReadDeviceId()}");

            var started = DateTime.Now;
            AnyToneD878CodeplugWriter.WriteSafeRegions(radio, otherRegions, (region, index, total, written, totalW) =>
            {
                var elapsed = DateTime.Now - started;
                Console.WriteLine($"  [{index}/{total}] {region.Name} - {written:N0}/{totalW:N0} bytes, {elapsed.TotalSeconds:F0}s elapsed");
            });

            Console.WriteLine("Ending programming session (this commits the write - device will drop off USB and re-enumerate)...");
            radio.EndProgrammingSession();
        }

        var anyBankFailed = false;
        foreach (var bankRegion in talkGroupBankRegions)
        {
            const int maxBytesPerSession = 200_000;
            var verified = AnyToneD878CodeplugWriter.WriteRegionChunkedAndVerify(portName, bankRegion, maxBytesPerSession,
                msg => Console.WriteLine($"  {msg}"));
            if (!verified)
            {
                Console.WriteLine($"FAILED - {bankRegion.Name} did not verify correctly.");
                anyBankFailed = true;
            }
        }

        if (anyBankFailed)
        {
            Console.WriteLine("Do not assume the radio's talkgroup list is correct.");
            return 1;
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error: {ex.Message}");
        return 1;
    }

    using (var updateCmd = db.CreateCommand())
    {
        updateCmd.CommandText = "UPDATE RadioSettings SET LastSyncedContactCount = $count, LastSyncedMaxContactId = $maxId WHERE Id = 1;";
        updateCmd.Parameters.AddWithValue("$count", fingerprint.Count);
        updateCmd.Parameters.AddWithValue("$maxId", fingerprint.Hash);
        updateCmd.ExecuteNonQuery();
    }

    Console.WriteLine("Done. Contact-sync fingerprint updated.");
    return 0;
}

// Names which specific regions differ between two dumps - the restore/verify flows only ever
// logged a COUNT of mismatches ("2 region(s) still differ"), not which ones, which is exactly the
// piece of information needed to actually act on a failed verification. Read-only, offline - just
// diffs two already-captured .bin/.manifest.csv pairs on disk.
static int RunCompareDumps(string[] compareArgs)
{
    if (compareArgs.Length < 4)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli compare-dumps <beforeBin> <beforeManifest> <afterBin> <afterManifest>");
        return 1;
    }

    var before = DumpReader.Load(compareArgs[0], compareArgs[1]);
    var after = DumpReader.Load(compareArgs[2], compareArgs[3]);
    var result = DumpComparer.Compare(before, after);

    Console.WriteLine($"{result.RegionsCompared} region(s) compared, {result.MismatchedRegionNames.Count} mismatch(es), {result.SkippedRegionNames.Count} skipped (not comparable).");
    if (result.MismatchedRegionNames.Count > 0)
    {
        Console.WriteLine("Mismatched regions:");
        foreach (var name in result.MismatchedRegionNames) Console.WriteLine($"  {name}");
    }
    return result.AllMatch ? 0 : 1;
}

// Read-only sanity check - no radio, no database writes. Answers "if a talkgroup was carried
// over wrong (e.g. a Brandmeister-era label that doesn't mean the same thing on FreeDMR), how
// would we know?" - see TalkGroupAuditor's remarks. (A second check, comparing each channel's own
// name against its linked contact's name, was tried and dropped 2026-07-22 - too noisy against
// this project's zone-suffix abbreviation convention, e.g. "Eastmids" vs "East Midlands" shares no
// long substring even though they're obviously the same thing to a person. 453 findings, mostly
// false positives - not worth shipping.)
static async Task<int> RunAuditTalkGroups(string[] auditArgs)
{
    var dbPath = auditArgs.Length > 0
        ? auditArgs[0]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);

    Console.WriteLine("Fetching the full talkgroup directory (Brandmeister + TGIF + FreeDMR)...");
    var networkData = await TalkGroupNetworkImporter.FetchAsync();
    Console.WriteLine($"  {networkData.Count:N0} entries fetched.");

    var networkFindings = TalkGroupAuditor.AuditAgainstNetwork(db, networkData);

    Console.WriteLine();
    Console.WriteLine($"=== Talkgroup name vs. network directory ({networkFindings.Count} finding(s)) ===");
    foreach (var f in networkFindings.OrderBy(f => f.Kind).ThenBy(f => f.DmrId))
    {
        Console.WriteLine($"  [{f.Kind}] TG{f.DmrId} '{f.LocalName}'");
        foreach (var d in f.Details) Console.WriteLine($"    {d}");
    }

    Console.WriteLine();
    Console.WriteLine("Advisory only - review each finding, nothing here was changed automatically.");
    return 0;
}

// Local-database-only cleanup - no radio involved. Fixes the "two SOARC entries" class of
// problem: a legacy/manually-created contact (Network NULL) and a later network-tagged import
// both existing for the same real-world talkgroup, splitting search results and which channels
// reference which row (see DuplicateTalkGroupMerger's remarks for why TalkGroupNetworkImporter
// itself deliberately never fixes this on its own).
static int RunMergeDuplicateTalkGroups(string[] mergeArgs)
{
    var dbPath = mergeArgs.Length > 0
        ? mergeArgs[0]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    var duplicateGroups = DuplicateTalkGroupMerger.FindDuplicates(db);
    if (duplicateGroups.Count == 0)
    {
        Console.WriteLine("No duplicate talkgroups found.");
        return 0;
    }

    Console.WriteLine($"Found {duplicateGroups.Count} DmrId(s) with duplicate Group contacts:");
    var merged = 0;
    var skipped = 0;
    foreach (var group in duplicateGroups)
    {
        var names = string.Join(" | ", group.Contacts.Select(c => $"#{c.Id} '{c.Name}' (Network={c.Network ?? "none"})"));
        Console.WriteLine($"  TG{group.DmrId}: {names}");

        var result = DuplicateTalkGroupMerger.Merge(db, group);
        if (result is null)
        {
            Console.WriteLine("    Skipped - ambiguous (no single network-tagged row to prefer over the others). Resolve manually.");
            skipped++;
            continue;
        }

        Console.WriteLine($"    Kept #{result.KeptId} '{result.KeptName}', removed {string.Join(",", result.RemovedIds)} " +
                           $"({result.ChannelsRepointed} channel(s), {result.GroupListEntriesRepointed} group-list entry(ies) repointed).");
        merged++;
    }

    Console.WriteLine($"Done. {merged} DmrId(s) merged, {skipped} skipped for manual review.");
    return 0;
}

static int RunMmdvmCheck(string[] mmdvmArgs)
{
    if (mmdvmArgs.Length == 0)
    {
        Console.WriteLine("Usage: mmdvm-check <mmdvmhost-logfile> [dbPath]");
        return 1;
    }

    var logPath = mmdvmArgs[0];
    if (!File.Exists(logPath))
    {
        Console.WriteLine($"Log file not found: {logPath}");
        return 1;
    }

    var dbPath = mmdvmArgs.Length > 1
        ? mmdvmArgs[1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    var snapshot = MmdvmLogParser.Parse(File.ReadAllText(logPath));
    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    var result = MmdvmCrossCheck.Run(db, snapshot);

    Console.WriteLine(MmdvmCrossCheck.Format(snapshot, result));
    return 0;
}

static int RunHealthCheck(string[] healthArgs)
{
    var dbPath = healthArgs.Length > 0
        ? healthArgs[0]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    var findings = CodeplugHealthCheck.Run(db);

    if (findings.Count == 0)
    {
        Console.WriteLine("No issues found.");
        return 0;
    }

    Console.WriteLine($"{findings.Count} category(ies) with findings:");
    foreach (var finding in findings)
    {
        Console.WriteLine($"  {finding.Category}: {finding.Summary}");
        foreach (var detail in finding.Details)
            Console.WriteLine($"    - {detail}");
    }

    return 0;
}

static int RunWriteCodeplug(string[] writeArgs)
{
    if (writeArgs.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli write-codeplug <port> [dbPath]");
        return 1;
    }

    var portName = writeArgs[0];
    var dbPath = writeArgs.Length > 1
        ? writeArgs[1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    var encodeWarnings = new List<string>();
    var regions = AnyToneD878CodeplugEncoder.Build(db, encodeWarnings);
    var totalBytes = regions.Sum(r => (long)r.Data.Length);
    Console.WriteLine($"Encoded {regions.Count} regions, {totalBytes:N0} bytes to write.");
    foreach (var warning in encodeWarnings) Console.WriteLine($"  Warning: {warning}");

    // ChannelBank[N] regions (channel table + TX Color Code table combined, see
    // AnyToneD878CodeplugEncoder.EncodeChannels' remarks) each get their own committed,
    // read-back-verified session, same as TalkGroupList[N] below - kept OUT of the big bundled
    // write both because it was found to overflow that session's reliability threshold once
    // these were included (2026-07-21) and, more importantly, because splitting a bank's two
    // halves across separate sessions would risk a same-erase-block disturb between them.
    var channelBankRegions = regions.Where(r => r.Name.StartsWith("ChannelBank[")).OrderBy(r => r.Name).ToList();
    var sharedBlockFailures = new List<string>();

    try
    {
        using (var radio = new AnyToneD878Transport(portName))
        {
            Console.WriteLine($"Opening {portName}...");
            radio.Open();

            Console.WriteLine("Starting programming session (radio should show 'PC Mode')...");
            radio.StartProgrammingSession();
            Console.WriteLine($"Device identifier: {radio.ReadDeviceId()}");

            var started = DateTime.Now;
            var bundledRegions = regions.Where(r => !r.Name.StartsWith("ChannelBank[")).ToList();
            AnyToneD878CodeplugWriter.WriteSafeRegions(radio, bundledRegions, (region, index, total, written, totalW) =>
            {
                var elapsed = DateTime.Now - started;
                Console.WriteLine($"  [{index}/{total}] {region.Name} done - {written:N0}/{totalW:N0} bytes, {elapsed.TotalSeconds:F0}s elapsed");
            });

            Console.WriteLine("Ending programming session (this commits the write - device will drop off USB and re-enumerate)...");
            radio.EndProgrammingSession();
        }

        foreach (var bankRegion in channelBankRegions)
        {
            const int maxBytesPerSession = 20_000; // each bank is at most ~16,384 bytes - one chunk per bank
            var verified = AnyToneD878CodeplugWriter.WriteRegionChunkedAndVerify(portName, bankRegion, maxBytesPerSession,
                msg => Console.WriteLine($"  {msg}"));
            if (!verified)
                sharedBlockFailures.Add($"{bankRegion.Name} did not verify correctly.");
        }

        // Each shared-block region gets its own isolated session, built/written/verified/retried
        // end to end by WriteAndVerifySharedBlock. ZoneChannelDefaults MUST be written LAST - see
        // AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress's remarks: it starts at exactly
        // GeneralUsedBitmapsBlockAddress + GeneralUsedBitmapsBlockLength, i.e. the two are physically
        // contiguous erase blocks on the same flash die, and writing GeneralUsedBitmapsBlock was
        // proven on real hardware (2026-07-19) to corrupt an already-good, untouched
        // ZoneChannelDefaults purely as a program/erase-disturb side effect - no amount of session
        // isolation or write-verify-retry on ZoneChannelDefaults itself helps if something else
        // writes its neighbor afterward. RoamingBlock is at a completely different address and was
        // confirmed NOT to cause this, so its position relative to the other two doesn't matter.
        WriteSharedBlockAndCheck("RoamingBlock", AnyToneD878CodeplugWriter.HasRoamingBlock(regions),
            r => AnyToneD878CodeplugWriter.BuildRoamingBlockRegion(r, regions));
        WriteSharedBlockAndCheck("GeneralUsedBitmapsBlock", AnyToneD878CodeplugWriter.HasGeneralUsedBitmapsBlock(regions),
            r => AnyToneD878CodeplugWriter.BuildGeneralUsedBitmapsBlockRegion(r, regions));
        WriteSharedBlockAndCheck("ZoneChannelDefaults", AnyToneD878CodeplugWriter.HasZoneChannelDefaults(regions),
            r => AnyToneD878CodeplugWriter.BuildZoneChannelDefaultsRegion(r, regions));

        if (sharedBlockFailures.Count > 0)
        {
            Console.WriteLine("FAILED - one or more shared blocks did not verify correctly after retries:");
            foreach (var f in sharedBlockFailures) Console.WriteLine($"  {f}");
            Console.WriteLine("Do not assume the radio is in a good state. Take a fresh backup and check before writing again.");
            return 1;
        }

        Console.WriteLine("Done.");
        return 0;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error: {ex.Message}");
        return 1;
    }

    void WriteSharedBlockAndCheck(string label, bool needed, Func<AnyToneD878Transport, EncodedRegion> build)
    {
        if (!needed) return;

        var result = AnyToneD878CodeplugWriter.WriteAndVerifySharedBlock(portName, build, msg => Console.WriteLine($"  [{label}] {msg}"));
        if (!result.Verified)
            sharedBlockFailures.Add(result.Error ?? $"{label} failed to verify.");
    }
}

// Decodes a full radio memory dump back into the SQLite database - the reverse of write-codeplug,
// for a user who already has a working radio and wants its configuration as a starting point.
// Gated on RadioRiskTier.Validated (D878UV only): reads are safe on the radio regardless of model,
// but silently importing an unverified model's mis-decoded bytes into the shared database is not
// the same kind of safe - a bad decode fails invisibly, unlike a bad write, which fails loudly.
static int RunReadCodeplug(string[] readArgs)
{
    if (readArgs.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli read-codeplug <port> [dbPath]");
        return 1;
    }

    var portName = readArgs[0];
    var dbPath = readArgs.Length > 1
        ? readArgs[1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    try
    {
        string deviceId;
        string binaryPath, manifestPath;
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var dumpDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "dumps"));
        Directory.CreateDirectory(dumpDir);
        binaryPath = Path.Combine(dumpDir, $"read_{stamp}.bin");
        manifestPath = Path.Combine(dumpDir, $"read_{stamp}.manifest.csv");

        using (var radio = new AnyToneD878Transport(portName))
        {
            Console.WriteLine($"Opening {portName}...");
            radio.Open();
            radio.StartProgrammingSession();
            deviceId = radio.ReadDeviceId();
            Console.WriteLine($"Device identifier: {deviceId}");

            var profile = RadioRiskCatalog.Lookup(deviceId);
            if (profile.Tier != RadioRiskTier.Validated)
            {
                Console.WriteLine($"FAILED - {profile.ModelLabel} ({profile.Tier} risk) is not a hardware-verified model for Read Codeplug.");
                Console.WriteLine("Decoding an unverified model's memory layout risks silently importing wrong data into the shared database.");
                Console.WriteLine("Use the Desktop app's \"Contribute a Memory Sample\" instead - it only reads, never decodes/imports.");
                radio.EndProgrammingSession();
                return 1;
            }

            Console.WriteLine($"Dumping full memory to {binaryPath}...");
            var results = AnyToneD878MemoryDumper.Dump(radio, binaryPath, manifestPath, (region, index, total, bytesDone, totalBytes) =>
            {
                if (index == 1 || index % 25 == 0 || index == total)
                    Console.WriteLine($"  [{index}/{total}] {region.Name} - {bytesDone:N0}/{totalBytes:N0} bytes");
            });
            radio.EndProgrammingSession();

            var failed = results.Count(r => !r.Succeeded);
            Console.WriteLine($"Dump complete: {results.Count} regions, {failed} failed.");
        }

        Console.WriteLine("Decoding and importing into the database...");
        var dump = DumpReader.Load(binaryPath, manifestPath);
        using var db = CodeplugDatabase.OpenOrCreate(dbPath);
        var result = AnyToneD878CodeplugImporter.Import(db, dump);

        foreach (var category in result.Categories)
        {
            Console.WriteLine($"  {category.Category}: {category.Matched} matched, {category.New} new, {category.Skipped} skipped.");
            foreach (var label in category.NewItemLabels)
                Console.WriteLine($"    + {label}");
        }
        foreach (var warning in result.Warnings)
            Console.WriteLine($"  Warning: {warning}");

        Console.WriteLine("Done.");
        return 0;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error: {ex.Message}");
        return 1;
    }
}

// Experimental variant of write-codeplug (2026-07-19): instead of isolating
// GeneralUsedBitmapsBlock/ZoneChannelDefaults into their own sessions, sweeps the full
// 0x02480000-0x02600000 range in ONE session - the same footprint and order a real USB capture
// showed RT Systems using successfully. RoamingBlock (0x01040000, unrelated address) still gets
// its own isolated session same as before.
static int RunWriteWideSweep(string[] writeArgs)
{
    if (writeArgs.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli write-wide-sweep <port> [dbPath]");
        return 1;
    }

    var portName = writeArgs[0];
    var dbPath = writeArgs.Length > 1
        ? writeArgs[1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    var encodeWarnings = new List<string>();
    var regions = AnyToneD878CodeplugEncoder.Build(db, encodeWarnings);
    var totalBytes = regions.Sum(r => (long)r.Data.Length);
    Console.WriteLine($"Encoded {regions.Count} regions, {totalBytes:N0} bytes to write.");
    foreach (var warning in encodeWarnings) Console.WriteLine($"  Warning: {warning}");

    // See RunWriteCodeplug's remarks on channelBankRegions - same reasoning applies here.
    var channelBankRegions = regions.Where(r => r.Name.StartsWith("ChannelBank[")).OrderBy(r => r.Name).ToList();

    try
    {
        using (var radio = new AnyToneD878Transport(portName))
        {
            Console.WriteLine($"Opening {portName}...");
            radio.Open();
            radio.StartProgrammingSession();
            Console.WriteLine($"Device identifier: {radio.ReadDeviceId()}");

            var started = DateTime.Now;
            var bundledRegions = regions.Where(r => !r.Name.StartsWith("ChannelBank[")).ToList();
            AnyToneD878CodeplugWriter.WriteSafeRegions(radio, bundledRegions, (region, index, total, written, totalW) =>
            {
                var elapsed = DateTime.Now - started;
                Console.WriteLine($"  [{index}/{total}] {region.Name} done - {written:N0}/{totalW:N0} bytes, {elapsed.TotalSeconds:F0}s elapsed");
            });

            Console.WriteLine("Ending programming session (this commits the write - device will drop off USB and re-enumerate)...");
            radio.EndProgrammingSession();
        }

        var failures = new List<string>();

        foreach (var bankRegion in channelBankRegions)
        {
            const int maxBytesPerSession = 20_000; // each bank is at most ~16,384 bytes - one chunk per bank
            var verified = AnyToneD878CodeplugWriter.WriteRegionChunkedAndVerify(portName, bankRegion, maxBytesPerSession,
                msg => Console.WriteLine($"  {msg}"));
            if (!verified)
                failures.Add($"{bankRegion.Name} did not verify correctly.");
        }

        if (AnyToneD878CodeplugWriter.HasRoamingBlock(regions))
        {
            var roamingResult = AnyToneD878CodeplugWriter.WriteAndVerifySharedBlock(portName,
                r => AnyToneD878CodeplugWriter.BuildRoamingBlockRegion(r, regions),
                msg => Console.WriteLine($"  [RoamingBlock] {msg}"));
            if (!roamingResult.Verified)
                failures.Add(roamingResult.Error ?? "RoamingBlock failed to verify.");
        }

        if (AnyToneD878CodeplugWriter.HasGeneralUsedBitmapsBlock(regions) || AnyToneD878CodeplugWriter.HasZoneChannelDefaults(regions))
        {
            var verified = AnyToneD878CodeplugWriter.WriteWideSettingsSweepAndVerify(portName, regions,
                msg => Console.WriteLine($"  [WideSettingsSweep] {msg}"));
            if (!verified)
                failures.Add("WideSettingsSweep did not verify correctly.");
        }

        if (failures.Count > 0)
        {
            Console.WriteLine("FAILED - one or more shared regions did not verify correctly:");
            foreach (var f in failures) Console.WriteLine($"  {f}");
            Console.WriteLine("Do not assume the radio is in a good state. Take a fresh backup and check before writing again.");
            return 1;
        }

        Console.WriteLine("Done.");
        return 0;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error: {ex.Message}");
        return 1;
    }
}

// Smoke test for TytDfuTransport against real hardware, before any of this is wired into the
// desktop UI. Requires the radio to already be in DFU/bootloader mode (button-and-power-on
// combo, model-specific) and, on Windows, bound to a WinUSB driver rather than its default one.
static int RunTytIdentify()
{
    if (!TytDfuTransport.AnyDeviceConnected())
    {
        Console.WriteLine($"No device found presenting the DFU interface (VID {TytDfuTransport.VendorId:x4}:PID {TytDfuTransport.ProductId:x4}).");
        Console.WriteLine("Put the radio into DFU/bootloader mode (button-and-power-on combo) and check Windows has it bound to a WinUSB driver (see Zadig), then try again.");
        return 1;
    }

    using var radio = new TytDfuTransport();
    try
    {
        Console.WriteLine("DFU device found - opening...");
        radio.Open();
        Console.WriteLine("Entering programming mode...");
        radio.EnterProgramMode();
        var id = radio.Identify();
        Console.WriteLine($"Device identifier: '{id}'");
        Console.WriteLine("Rebooting radio back to normal mode...");
        radio.Reboot();
        Console.WriteLine("Done.");
        return 0;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error: {ex.Message}");
        return 1;
    }
}

// Reads the MD-380/MD-390's single known codeplug segment (per qdmr's md390_codeplug.hh -
// there's no separate MD-380 class in qdmr at all, meaning the DR780/MD-380 and MD-390 are
// documented as sharing the identical layout) to a raw .bin file, for offline inspection against
// qdmr's documented byte layout - read-only, no write/erase involved. A DM-1701 or other
// TyT-family model would need different addresses (see dm1701_codeplug.hh's two-segment layout).
static int RunTytDump(string[] dumpArgs)
{
    var outputPath = dumpArgs.Length > 0
        ? dumpArgs[0]
        : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "dumps", $"tyt_{DateTime.Now:yyyyMMdd_HHmmss}.bin");
    outputPath = Path.GetFullPath(outputPath);
    Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

    (uint Start, uint End)[] segments = [(0x002000, 0x040000)];
    const int chunkSize = 1024;

    using var radio = new TytDfuTransport();
    try
    {
        Console.WriteLine("Opening DFU device...");
        radio.Open();
        radio.EnterProgramMode();
        var id = radio.Identify();
        Console.WriteLine($"Device identifier: '{id}'");

        using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
        var buffer = new byte[chunkSize];
        foreach (var (start, end) in segments)
        {
            Console.WriteLine($"Reading 0x{start:x6}-0x{end:x6}...");
            for (var address = start; address < end; address += chunkSize)
            {
                radio.Read(address, buffer, chunkSize);
                output.Write(buffer, 0, chunkSize);
                if ((address - start) % (chunkSize * 64) == 0)
                    Console.WriteLine($"  0x{address:x6} ({(address - start) * 100 / (end - start)}%)");
            }
        }

        Console.WriteLine("Rebooting radio back to normal mode...");
        radio.Reboot();
        Console.WriteLine($"Done. Saved to {outputPath}");
        return 0;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error: {ex.Message}");
        return 1;
    }
}

// Smoke test for TytMd380MemoryMap/Codecs.ChannelRecordCodec against an already-captured dump
// (from tyt-dump) - no radio needed. Decodes and prints every channel whose name is non-empty
// (VALID_CHANNEL per dmrconfig - a zero/0xffff-terminated name means an unused slot).
static int RunTytChannels(string[] channelsArgs)
{
    var dumpPath = channelsArgs.Length > 0
        ? channelsArgs[0]
        : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "dumps", "tyt_20260718_150353.bin");
    dumpPath = Path.GetFullPath(dumpPath);

    if (!File.Exists(dumpPath))
    {
        Console.WriteLine($"Dump file not found: {dumpPath}");
        return 1;
    }

    var dump = TytMd380DumpReader.Load(dumpPath);
    var count = 0;
    for (var i = 0; i < TytMd380MemoryMap.ChannelCount; i++)
    {
        var record = HamNetProgrammer.Core.Radios.TyT.Codecs.ChannelRecordCodec.Decode(dump.GetChannelRecord(i));
        if (record.Name.Length == 0) continue;

        count++;
        var mode = record.IsDigital ? "D" : "A";
        var tone = record.CtcssDecodeHz is { } rx || record.CtcssEncodeHz is { } tx
            ? $" ctcss(rx={record.CtcssDecodeHz}, tx={record.CtcssEncodeHz})"
            : "";
        var contactName = "";
        if (record.ContactNameIndex is > 0 and <= TytMd380MemoryMap.ContactCount)
        {
            var contact = HamNetProgrammer.Core.Radios.TyT.Codecs.ContactRecordCodec.Decode(dump.GetContactRecord(record.ContactNameIndex - 1));
            contactName = $" -> '{contact.Name}'";
        }
        Console.WriteLine(
            $"[{i,4}] {mode} cc{record.ColorCode,-2} ts{record.RepeaterSlot} " +
            $"{record.RxFrequencyHz / 1_000_000.0,10:F6}/{record.TxFrequencyHz / 1_000_000.0,10:F6} MHz " +
            $"contact={record.ContactNameIndex,-4} scanlist={record.ScanListIndex,-3} grouplist={record.GroupListIndex,-3} " +
            $"{(record.HighPower ? "HI" : "LO")} '{record.Name}'{contactName}{tone}");
    }
    Console.WriteLine($"Done. {count} channel(s) with a non-empty name out of {TytMd380MemoryMap.ChannelCount} slots.");
    return 0;
}

// Smoke test for Codecs.ContactRecordCodec - see RunTytChannels' remarks (same fixture-based,
// no-radio-needed approach).
static int RunTytContacts(string[] contactsArgs)
{
    var dumpPath = contactsArgs.Length > 0
        ? contactsArgs[0]
        : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "dumps", "tyt_20260718_150353.bin");
    dumpPath = Path.GetFullPath(dumpPath);

    if (!File.Exists(dumpPath))
    {
        Console.WriteLine($"Dump file not found: {dumpPath}");
        return 1;
    }

    var dump = TytMd380DumpReader.Load(dumpPath);
    var count = 0;
    for (var i = 0; i < TytMd380MemoryMap.ContactCount; i++)
    {
        var record = HamNetProgrammer.Core.Radios.TyT.Codecs.ContactRecordCodec.Decode(dump.GetContactRecord(i));
        if (record.Name.Length == 0) continue;

        count++;
        Console.WriteLine(
            $"[{i,4}] id={record.DmrId,-9} type={record.CallType,-7} (raw={record.RawCallType,-2}) " +
            $"tone={record.ReceiveTone} '{record.Name}'");
    }
    Console.WriteLine($"Done. {count} contact(s) with a non-empty name out of {TytMd380MemoryMap.ContactCount} slots.");
    return 0;
}

static TytMd380DumpReader LoadTytFixture(string[] cmdArgs)
{
    var dumpPath = cmdArgs.Length > 0
        ? cmdArgs[0]
        : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "dumps", "tyt_20260718_150353.bin");
    return TytMd380DumpReader.Load(Path.GetFullPath(dumpPath));
}

// Smoke test for Codecs.GroupListRecordCodec - see RunTytChannels' remarks.
static int RunTytGroupLists(string[] cmdArgs)
{
    var dump = LoadTytFixture(cmdArgs);
    var count = 0;
    for (var i = 0; i < TytMd380MemoryMap.GroupListCount; i++)
    {
        var record = HamNetProgrammer.Core.Radios.TyT.Codecs.GroupListRecordCodec.Decode(dump.GetGroupListRecord(i));
        if (record.Name.Length == 0) continue;
        count++;
        Console.WriteLine($"[{i,4}] '{record.Name}' members: [{string.Join(", ", record.MemberContactIndices)}]");
    }
    Console.WriteLine($"Done. {count} group list(s) with a non-empty name out of {TytMd380MemoryMap.GroupListCount} slots.");
    return 0;
}

// Smoke test for Codecs.ScanListRecordCodec - see RunTytChannels' remarks.
static int RunTytScanLists(string[] cmdArgs)
{
    var dump = LoadTytFixture(cmdArgs);
    var count = 0;
    for (var i = 0; i < TytMd380MemoryMap.ScanListCount; i++)
    {
        var record = HamNetProgrammer.Core.Radios.TyT.Codecs.ScanListRecordCodec.Decode(dump.GetScanListRecord(i));
        if (record.Name.Length == 0) continue;
        count++;
        Console.WriteLine($"[{i,4}] '{record.Name}' p1={record.PriorityChannel1Index} p2={record.PriorityChannel2Index} txd={record.TxDesignatedChannelIndex} members: [{string.Join(", ", record.MemberChannelIndices)}]");
    }
    Console.WriteLine($"Done. {count} scan list(s) with a non-empty name out of {TytMd380MemoryMap.ScanListCount} slots.");
    return 0;
}

// Smoke test for Codecs.ZoneRecordCodec - see RunTytChannels' remarks.
static int RunTytZones(string[] cmdArgs)
{
    var dump = LoadTytFixture(cmdArgs);
    var count = 0;
    for (var i = 0; i < TytMd380MemoryMap.ZoneCount; i++)
    {
        var record = HamNetProgrammer.Core.Radios.TyT.Codecs.ZoneRecordCodec.Decode(dump.GetZoneRecord(i));
        if (record.Name.Length == 0) continue;
        count++;
        Console.WriteLine($"[{i,4}] '{record.Name}' members: [{string.Join(", ", record.MemberChannelIndices)}]");
    }
    Console.WriteLine($"Done. {count} zone(s) with a non-empty name out of {TytMd380MemoryMap.ZoneCount} slots.");
    return 0;
}

// Requires the dbPath to be given explicitly and be an already-existing file - deliberately no
// "defaults to data/codeplug.db" convenience here (unlike every other tyt-* command), so this can
// never be run against the real, live database by a bare/no-args invocation.
static int RunTytImport(string[] importArgs)
{
    if (importArgs.Length < 2)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli tyt-import <dumpPath> <dbPath>");
        return 1;
    }
    var dumpPath = Path.GetFullPath(importArgs[0]);
    var dbPath = Path.GetFullPath(importArgs[1]);
    if (!File.Exists(dumpPath))
    {
        Console.WriteLine($"Dump file not found: {dumpPath}");
        return 1;
    }
    if (!File.Exists(dbPath))
    {
        Console.WriteLine($"Database file not found: {dbPath} (this command never creates a new database - point it at an existing copy).");
        return 1;
    }

    var dump = TytMd380DumpReader.Load(dumpPath);
    using var db = HamNetProgrammer.Core.Data.CodeplugDatabase.OpenOrCreate(dbPath);
    var result = TytMd380CodeplugImporter.Import(db, dump);

    foreach (var category in result.Categories)
    {
        Console.WriteLine($"  {category.Category}: {category.Matched} matched, {category.New} new, {category.Skipped} skipped.");
        foreach (var label in category.NewItemLabels)
            Console.WriteLine($"    + {label}");
    }
    foreach (var warning in result.Warnings)
        Console.WriteLine($"  Warning: {warning}");

    Console.WriteLine("Done.");
    return 0;
}

static int RunImport(string[] importArgs)
{
    if (importArgs.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli import <csvPath> [dbPath]");
        return 1;
    }

    var csvPath = importArgs[0];
    var dbPath = importArgs.Length > 1
        ? importArgs[1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

    Console.WriteLine($"Importing {csvPath} into {dbPath}");
    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    var result = RtSystemsChannelCsvImporter.Import(csvPath, db);

    Console.WriteLine($"Channels imported: {result.ChannelsImported}");
    Console.WriteLine($"Zones created: {result.ZonesCreated}");
    Console.WriteLine($"Contacts (talkgroups) created: {result.ContactsCreated}");
    Console.WriteLine($"Radio IDs created: {result.RadioIdsCreated}");
    Console.WriteLine($"Scan lists created: {result.ScanListsCreated}");
    Console.WriteLine($"Group lists created: {result.GroupListsCreated}");

    if (result.Warnings.Count > 0)
    {
        Console.WriteLine($"Warnings ({result.Warnings.Count}):");
        foreach (var w in result.Warnings) Console.WriteLine($"  {w}");
    }

    return 0;
}

// Shows what matching other zones to this one would add; --apply does it.
static int RunMatchZones(string[] matchArgs)
{
    if (matchArgs.Length < 2)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli match-zones <dbPath> <zone> [--apply]");
        return 1;
    }

    using var db = CodeplugDatabase.OpenOrCreate(matchArgs[0]);
    using var cmd = db.CreateCommand();
    cmd.CommandText = "SELECT Id FROM Zones WHERE Name = $name;";
    cmd.Parameters.AddWithValue("$name", matchArgs[1]);
    if (cmd.ExecuteScalar() is not long zoneId)
    {
        Console.WriteLine($"No zone called '{matchArgs[1]}'.");
        return 1;
    }

    var plan = ZoneMatcher.Plan(db, zoneId);
    Console.WriteLine($"Similar zones: {string.Join(", ", plan.SimilarZones)}");
    foreach (var p in plan.Proposals) Console.WriteLine($"  {p.TargetZoneName}: add {p.TalkGroup}{(p.Warning is null ? "" : $" ({p.Warning})")}");
    if (plan.Extras.Count > 0) Console.WriteLine($"Only in the other zones: {string.Join(", ", plan.Extras)}");
    if (matchArgs.Contains("--apply"))
        Console.WriteLine($"Added: {string.Join(", ", ZoneMatcher.Apply(db, zoneId, plan.Proposals.Where(p => p.Warning is null)))}");
    return 0;
}

static int RunBuildScanLists(string[] buildArgs)
{
    var dbPath = buildArgs.Length > 0
        ? buildArgs[0]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    var result = ZoneScanListBuilder.BuildFromZones(db);

    Console.WriteLine($"Zones processed: {result.ZonesProcessed}");
    Console.WriteLine($"Channels linked to a zone scan list: {result.ChannelsLinked}");
    if (result.Warnings.Count > 0)
    {
        Console.WriteLine($"Warnings ({result.Warnings.Count}):");
        foreach (var w in result.Warnings) Console.WriteLine($"  {w}");
    }

    return 0;
}

static int RunBuildGroupLists(string[] buildArgs)
{
    var dbPath = buildArgs.Length > 0
        ? buildArgs[0]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    var result = ZoneGroupListBuilder.BuildFromZones(db);

    Console.WriteLine($"Zones processed: {result.ZonesProcessed}");
    Console.WriteLine($"Channels linked to a zone group list: {result.ChannelsLinked}");
    if (result.Warnings.Count > 0)
    {
        Console.WriteLine($"Warnings ({result.Warnings.Count}):");
        foreach (var w in result.Warnings) Console.WriteLine($"  {w}");
    }

    return 0;
}

static int RunBuildRoaming(string[] buildArgs)
{
    var dbPath = buildArgs.Length > 0
        ? buildArgs[0]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    var result = TalkGroupRoamingZoneBuilder.BuildFromZones(db);

    Console.WriteLine($"Roaming zones created: {result.RoamingZonesProcessed}");
    Console.WriteLine($"Channels linked into a roaming zone: {result.ChannelsLinked}");
    if (result.Warnings.Count > 0)
    {
        Console.WriteLine($"Warnings ({result.Warnings.Count}):");
        foreach (var w in result.Warnings) Console.WriteLine($"  {w}");
    }

    return 0;
}

static int RunExportJson(string[] exportArgs)
{
    var dbPath = exportArgs.Length > 0
        ? exportArgs[0]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));
    var outputPath = exportArgs.Length > 1
        ? exportArgs[1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug_export.json"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    CodeplugJsonExporter.ExportToFile(db, outputPath);
    Console.WriteLine($"Exported to {outputPath}");
    return 0;
}

static int RunPreview(string[] previewArgs)
{
    var dbPath = previewArgs.Length > 0
        ? previewArgs[0]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));
    var outputPath = previewArgs.Length > 1
        ? previewArgs[1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug_preview.html"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    CodeplugPreviewBuilder.BuildToFile(db, outputPath);
    Console.WriteLine($"Preview written to {outputPath}");
    return 0;
}

static int RunEncode(string[] encodeArgs)
{
    var dbPath = encodeArgs.Length > 0
        ? encodeArgs[0]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));
    var outputDir = encodeArgs.Length > 1
        ? encodeArgs[1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "encoded"));

    Directory.CreateDirectory(outputDir);

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    var encodeWarnings = new List<string>();
    var regions = AnyToneD878CodeplugEncoder.Build(db, encodeWarnings);
    foreach (var warning in encodeWarnings) Console.WriteLine($"Warning: {warning}");

    var binaryPath = Path.Combine(outputDir, "codeplug_image.bin");
    var manifestPath = Path.Combine(outputDir, "codeplug_image.manifest.csv");

    using (var output = new FileStream(binaryPath, FileMode.Create, FileAccess.Write))
    using (var manifest = new StreamWriter(Path.Combine(outputDir, "codeplug_image.manifest.csv")))
    {
        manifest.WriteLine("Name,Address,Length,FileOffset");
        foreach (var region in regions.OrderBy(r => r.Address))
        {
            manifest.WriteLine($"{region.Name},0x{region.Address:x8},{region.Data.Length},{output.Position}");
            output.Write(region.Data, 0, region.Data.Length);
        }
    }

    var totalBytes = regions.Sum(r => (long)r.Data.Length);
    Console.WriteLine($"Encoded {regions.Count} regions, {totalBytes:N0} bytes.");
    Console.WriteLine($"Binary: {binaryPath}");
    Console.WriteLine($"Manifest: {manifestPath}");
    return 0;
}

// Checks the start-up picture format against a real backup, then writes one to a simulated radio. Touches no hardware.
static int RunSimulateBootPicture(string[] simArgs)
{
    if (simArgs.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli simulate-boot-picture <backup.bin>");
        return 1;
    }

    var ok = true;
    void Check(string what, bool good)
    {
        ok &= good;
        Console.WriteLine($"{(good ? "PASS" : "FAIL")}  {what}");
    }

    var dump = DumpReader.Load(simArgs[0], Path.ChangeExtension(simArgs[0], null) + ".manifest.csv");
    var stored = dump.GetRegion("BootLogo").ToArray();
    Check("the radio's own picture is unchanged by decoding and encoding it", BootPicture.Encode(BootPicture.Decode(stored)).SequenceEqual(stored));

    var bgra = new byte[BootPicture.Width * BootPicture.Height * 4];
    bgra[(1 * BootPicture.Width + 2) * 4 + 2] = 255; // one red dot, 2 across and 1 down
    var dot = BootPicture.Encode(bgra);
    var at = (2 * BootPicture.Height + 1) * 2;
    Check("a red dot lands in the right place", dot[at] == 0xF8 && dot[at + 1] == 0 && dot.Count(b => b != 0) == 1);

    var flash = SimulatedD878Flash.FromDump(dump);
    // Something in the blocks either side that must survive.
    byte[] marker = Enumerable.Range(1, 16).Select(i => (byte)i).ToArray();
    uint[] others = [BootPicture.Address - 0x10, BootPicture.Address + 0x40000];
    foreach (var address in others) flash.Write(address, marker);
    flash.EndSession();
    var before = dump.RegionNames.Where(n => n != "BootLogo").ToDictionary(n => n, n => flash.Read(dump.GetRegionAddress(n), dump.GetRegion(n).Length));

    foreach (var picture in new[] { stored, dot, stored })
    {
        var plan = BootPicture.BuildPlan(picture, flash.Read);
        plan.Send(flash.Write);
        flash.EndSession();
        Check($"picture written and read back ({plan.TotalBytes:N0} bytes, {plan.Blocks.Count} block)",
            plan.Verify(flash.Read).Count == 0 && flash.Read(BootPicture.Address, BootPicture.Length).SequenceEqual(picture));
    }
    Check("neighbouring data survives", others.All(a => flash.Read(a, 16).SequenceEqual(marker)));
    Check("nothing else in the radio changed", before.All(b => flash.Read(dump.GetRegionAddress(b.Key), b.Value.Length).SequenceEqual(b.Value)));
    Check("this radio is set to show its picture", BootPicture.IsShownAtStartup(flash.Read));

    // The radio's own second copy is fine to lose; anything else in the block must stop the write.
    bool Refused(uint address)
    {
        var other = SimulatedD878Flash.FromDump(dump);
        other.Write(address, marker);
        other.EndSession();
        try { BootPicture.BuildPlan(dot, other.Read); return false; }
        catch (InvalidOperationException) { return true; }
    }
    Check("the radio's second copy and markers don't stop the write", new uint[] { 0x1FFF0, 0x20000, 0x3FFF0 }.All(o => !Refused(BootPicture.Address + o)));
    Check("unknown data in the block stops the write", new uint[] { 0xA000, 0x1FFE0, 0x2A000, 0x3FFE0 }.All(o => Refused(BootPicture.Address + o)));
    return ok ? 0 : 1;
}

// Runs a worldwide sync and then each smaller one over the top of it on a simulated radio. Touches no hardware.
static int RunSimulateSync(string[] simArgs)
{
    if (simArgs.Length < 2)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli simulate-sync <dbPath> <radioid_users.csv>");
        return 1;
    }

    using var db = CodeplugDatabase.OpenOrCreate(simArgs[0]);
    var talkGroups = AnyToneD878CodeplugEncoder.BuildTalkGroupsOnly(db);
    var users = RadioIdLookup.ReadAll(simArgs[1]);
    var flash = new SimulatedD878Flash();
    var ok = true;
    foreach (var area in new[] { CallsignArea.Worldwide, CallsignArea.Europe })
    {
        var chosen = users.Where(u => ReferenceDataPlan.IsInArea(u.DmrId, area))
            .Select(u => new CallsignDbUser(u.DmrId, u.Callsign, u.Name, u.City, u.State, u.Country)).ToList();
        var plan = ReferenceDataPlan.Build(talkGroups, CallsignDbEncoder.Build(chosen));
        foreach (var r in plan.Regions)
            for (var i = 0; i < r.Data.Length; i += 16) flash.Write(r.Address + (uint)i, r.Data[i..(i + 16)]);
        flash.EndSession();

        var wrong = plan.Verify(flash.Read).Count;
        // Everything in the index past the last person must be blank, whatever was there before.
        var indexEntries = CallsignDbEncoder.IndexBankAddresses
            .SelectMany(a => flash.Read(a, 128_000).Chunk(8)).Count(e => e.Any(b => b != 0xFF));
        flash.Write(talkGroups[0].Address, new byte[16]); // damage one block: the check has to notice
        flash.EndSession();
        var caught = plan.Verify(flash.Read).Count;
        var good = wrong == 0 && indexEntries == chosen.Count && caught > 0;
        ok &= good;
        Console.WriteLine($"{area}: {chosen.Count:N0} people, {plan.TotalBytes:N0} bytes (~{plan.TotalBytes / 35_000.0 / 60:F1} min), {wrong} wrong, {indexEntries:N0} index entries, damage noticed: {caught > 0} -> {(good ? "PASS" : "FAIL")}");
    }
    return ok ? 0 : 1;
}

// Tries the one-pass write against a simulated radio loaded from a real backup, and compares the
// result with what the normal block-at-a-time write would have left behind. Touches no hardware.
static int RunSimulateFastWrite(string[] simArgs)
{
    if (simArgs.Length < 2)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli simulate-fast-write <dbPath> <backup.bin> [--talkgroups]");
        return 1;
    }

    var dump = DumpReader.Load(simArgs[1], Path.ChangeExtension(simArgs[1], null) + ".manifest.csv");
    using var db = CodeplugDatabase.OpenOrCreate(simArgs[0]);
    var regions = AnyToneD878CodeplugEncoder.Build(db, includeTalkGroups: simArgs.Contains("--talkgroups"));
    var emptiedBanks = AnyToneD878CodeplugEncoder.BuildEmptiedChannelBanks(dump, regions);
    regions.AddRange(emptiedBanks);
    Console.WriteLine($"Emptied channel banks to clear: {(emptiedBanks.Count == 0 ? "none" : string.Join(", ", emptiedBanks.Select(r => r.Name)))}");

    var fast = SimulatedD878Flash.FromDump(dump);
    var plan = AnyToneD878OnePassPlan.Build(regions, fast.Read);
    Console.WriteLine($"Plan: {plan.Blocks.Count} blocks, {plan.TotalBytes:N0} bytes, one session.");
    foreach (var b in plan.Blocks)
        Console.WriteLine($"  0x{b.BlockAddress:x8}  {b.Chunks.Count * 16,7:N0} bytes  0x{b.Chunks[0].Address:x8}-0x{b.Chunks[^1].Address + 16:x8}");
    plan.Send(fast.Write);
    fast.EndSession();
    var mismatches = plan.Verify(fast.Read);
    Console.WriteLine($"Read-back after simulated write: {mismatches.Count} block(s) wrong.");

    // The normal write, block by block, on an identical simulated radio.
    var normal = SimulatedD878Flash.FromDump(dump);
    void Session(IEnumerable<EncodedRegion> parts)
    {
        foreach (var r in parts)
            for (var i = 0; i < r.Data.Length; i += 16) normal.Write(r.Address + (uint)i, r.Data[i..(i + 16)]);
        normal.EndSession();
    }
    bool Isolated(EncodedRegion r) => r.Name.StartsWith("ChannelBank[") || r.Name.StartsWith("TalkGroupList[");
    bool Shared(EncodedRegion r) => r.Name.StartsWith(AnyToneD878CodeplugEncoder.SharedBlockRegionPrefix)
        || AnyToneD878CodeplugEncoder.RoamingBlockRegionNames.Contains(r.Name)
        || AnyToneD878CodeplugEncoder.GeneralUsedBitmapsBlockRegionNames.Contains(r.Name);
    Session(regions.Where(r => !Isolated(r) && !Shared(r)));
    foreach (var r in regions.Where(Isolated)) Session([r]);
    if (AnyToneD878CodeplugWriter.HasRoamingBlock(regions)) Session([AnyToneD878CodeplugWriter.BuildRoamingBlockRegion(normal.Read, regions)]);
    Session([AnyToneD878CodeplugWriter.BuildGeneralUsedBitmapsBlockRegion(normal.Read, regions)]);
    Session([AnyToneD878CodeplugWriter.BuildZoneChannelDefaultsRegion(normal.Read, regions)]);

    var differences = 0;
    foreach (var region in regions.Select(r => (r.Name, r.Address, r.Data.Length)))
    {
        var a = fast.Read(region.Address, region.Length);
        var b = normal.Read(region.Address, region.Length);
        var real = Enumerable.Range(0, a.Length).Count(i => a[i] != b[i] && !(a[i] == 0xFF && b[i] == 0x00));
        var padding = Enumerable.Range(0, a.Length).Count(i => a[i] == 0xFF && b[i] == 0x00);
        if (real > 0) { differences++; Console.WriteLine($"  DIFFERENT from normal write: {region.Name}, {real} bytes"); }
        if (padding > 0) Console.WriteLine($"  {region.Name}: {padding:N0} bytes left erased instead of zero-filled");
    }

    var untouched = 0;
    var planned = plan.Blocks.Select(b => b.BlockAddress).ToHashSet();
    foreach (var name in dump.RegionNames.Where(n => !planned.Contains(dump.GetRegionAddress(n) / 0x40000 * 0x40000)))
        if (!fast.Read(dump.GetRegionAddress(name), dump.GetRegion(name).Length).AsSpan().SequenceEqual(dump.GetRegion(name)))
        { untouched++; Console.WriteLine($"  Changed but not planned: {name}"); }

    // Prove the safety checks notice trouble rather than always passing.
    var broken = SimulatedD878Flash.FromDump(dump);
    foreach (var b in plan.Blocks.Reverse()) foreach (var c in b.Chunks) broken.Write(c.Address, c.Data);
    var caught = plan.Verify(broken.Read);
    Console.WriteLine($"Same data in the wrong order: check finds {caught.Count} damaged block(s){(caught.Count > 0 ? " (as it should)" : " - CHECK IS NOT WORKING")}.");
    foreach (var r in plan.RepairRegions(caught))
    {
        for (var i = 0; i < r.Data.Length; i += 16) broken.Write(r.Address + (uint)i, r.Data[i..(i + 16)]);
        broken.EndSession();
    }
    var afterRepair = plan.Verify(broken.Read).Count;
    Console.WriteLine($"After repair: {afterRepair} block(s) wrong.");

    var ok = mismatches.Count == 0 && differences == 0 && untouched == 0 && caught.Count > 0 && afterRepair == 0;
    Console.WriteLine(ok ? "PASS" : "FAIL");
    return ok ? 0 : 1;
}

// Undoes a past one-session write on a simulated radio, starting from the backup taken after it.
static int RunSimulateRestore(string[] simArgs)
{
    if (simArgs.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli simulate-restore <write session folder> [<folder whose after-backup is on the radio now>]");
        return 1;
    }
    DumpReader Load(string folder, string name) => DumpReader.Load(Path.Combine(folder, name + ".bin"), Path.Combine(folder, name + ".manifest.csv"));
    var before = Load(simArgs[0], "baseline_before");
    var now = Load(simArgs[^1], "baseline_after");
    var flash = SimulatedD878Flash.FromDump(now);
    var sent = WriteSessionAuditLog.ReadSentBlocks(Path.Combine(simArgs[0], "audit.jsonl"));

    int Wrong(bool report)
    {
        var wrong = 0;
        foreach (var n in before.RegionNames.Where(n => !n.StartsWith("RawFill_")))
            if (!flash.Read(before.GetRegionAddress(n), before.GetRegion(n).Length).AsSpan().SequenceEqual(before.GetRegion(n)))
            { wrong++; if (report) Console.WriteLine($"  STILL DIFFERENT: {n}"); }
        return wrong;
    }

    var toUndo = Wrong(false);
    var plans = OnePassRestore.Build(before, sent.Select(s => s.Address), flash.Read);
    foreach (var plan in plans) { plan.Send(flash.Write); flash.EndSession(); }
    var mismatches = plans.Sum(p => p.Verify(flash.Read).Count);
    var left = Wrong(true);
    var ok = sent.Count > 0 && mismatches == 0 && left == 0;

    // Independent check of the rebuilt lookup table: every talkgroup's own number must lead back to it.
    var table = flash.Read(0x04800000, 10000 * 8);
    var usedBits = before.GetRegion("TalkGroupListUsed").ToArray();
    int talkgroups = 0, astray = 0;
    uint previous = 0;
    for (var i = 0; ; i++)
    {
        var key = BitConverter.ToUInt32(table, i * 8);
        if (key == 0xFFFFFFFF) break;
        var position = (int)BitConverter.ToUInt32(table, i * 8 + 4);
        var digits = Convert.ToHexString(before.GetTalkGroupRecord(position).Slice(35, 4));
        if (string.CompareOrdinal(digits[..2], "16") > 0) digits = "00" + digits[2..]; // letter spilled over from a long name
        if (key < previous || (key >> 1).ToString("X8") != digits || (usedBits[position / 8] & (1 << (position % 8))) != 0) astray++;
        previous = key;
        talkgroups++;
    }
    var listed = Enumerable.Range(0, 10000).Count(i => (usedBits[i / 8] & (1 << (i % 8))) == 0);
    ok = ok && astray == 0 && talkgroups == listed;
    Console.WriteLine($"Lookup table: {talkgroups} entries for {listed} talkgroups, {astray} wrong.");
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}: {sent.Count} blocks sent, {toUndo} parts to undo, {plans.Count} session(s), {plans.Sum(p => p.TotalBytes):N0} bytes, {mismatches} blocks wrong, {left} parts still different.");
    return ok ? 0 : 1;
}

// Restores a whole backup onto a simulated radio holding a different one, without a radio.
static int RunSimulateRestoreMemory(string[] simArgs)
{
    if (simArgs.Length != 2)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli simulate-restore-memory <backup.bin> <backup of the radio now.bin>");
        return 1;
    }
    DumpReader Load(string bin) => DumpReader.Load(bin, Path.ChangeExtension(bin, null) + ".manifest.csv");
    var backup = Load(simArgs[0]);
    var now = Load(simArgs[1]);
    var flash = SimulatedD878Flash.FromDump(now);
    var before = OnePassRestore.FindDifferences(backup, flash.Read).Count;
    IReadOnlyList<AnyToneD878OnePassPlan> plans;
    try { plans = OnePassRestore.BuildForWholeBackup(backup, OnePassRestore.ReadFrom(now, flash.Read)); }
    catch (InvalidOperationException ex) { Console.WriteLine($"REFUSED: {ex.Message}"); return 2; }
    foreach (var plan in plans) { plan.Send(flash.Write); flash.EndSession(); }

    // Compared here byte by byte, apart from the code being tested.
    var wrong = new List<string>();
    foreach (var n in backup.RegionNames.Where(n => !n.StartsWith("RawFill_") && n != "LocalInformation" && backup.RegionSucceeded(n)))
    {
        var actual = flash.Read(backup.GetRegionAddress(n), backup.GetRegion(n).Length);
        for (var i = 0; i < actual.Length; i++)
            if (actual[i] != backup.GetRegion(n)[i] && backup.GetRegionAddress(n) + (uint)i is not (0x0250001F or 0x02500020 or (>= 0x02500100 and < 0x025002F4) or (>= 0x02500300 and < 0x025004F4))) { wrong.Add(n); break; }
    }
    // Anything the backup doesn't name must be as it was, unless it's in a block that was rewritten.
    var rewritten = plans.SelectMany(p => p.Blocks).Select(b => b.BlockAddress).ToHashSet();
    var disturbed = now.RegionNames.Count(n => !rewritten.Contains(now.GetRegionAddress(n) / 0x40000 * 0x40000)
        && now.GetRegionAddress(n) / 0x40000 == (now.GetRegionAddress(n) + (uint)now.GetRegion(n).Length - 1) / 0x40000
        && !flash.Read(now.GetRegionAddress(n), now.GetRegion(n).Length).AsSpan().SequenceEqual(now.GetRegion(n)));
    var mismatches = plans.Sum(p => p.Verify(flash.Read).Count);
    var again = OnePassRestore.BuildForWholeBackup(backup, flash.Read).Count;
    var ok = wrong.Count == 0 && mismatches == 0 && disturbed == 0 && again == 0;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}: {before} parts differed, {rewritten.Count} blocks, {plans.Count} session(s), {plans.Sum(p => p.TotalBytes):N0} bytes, {wrong.Count} still different {string.Join(",", wrong.Take(4))}, {mismatches} blocks wrong, {disturbed} disturbed, second restore needs {again} session(s).");
    return ok ? 0 : 1;
}

static int RunValidateCodecs(string[] validateArgs)
{
    var binaryPath = validateArgs.Length > 0
        ? validateArgs[0]
        : FindLatestDump();
    var manifestPath = validateArgs.Length > 1
        ? validateArgs[1]
        : Path.ChangeExtension(binaryPath, null) + ".manifest.csv";

    if (binaryPath is null || !File.Exists(binaryPath))
    {
        Console.WriteLine("No dump found. Run 'dump' against the radio first, or pass a .bin path explicitly.");
        return 1;
    }

    Console.WriteLine($"Validating codecs against {binaryPath}");
    var dump = DumpReader.Load(binaryPath, manifestPath);
    var results = CodecValidator.Run(dump);

    var failed = 0;
    foreach (var r in results)
    {
        Console.WriteLine($"  [{(r.Passed ? "PASS" : "FAIL")}] {r.Name}: {r.Detail}");
        if (!r.Passed) failed++;
    }

    Console.WriteLine($"{results.Count - failed}/{results.Count} checks passed.");
    return failed == 0 ? 0 : 1;
}

static string? FindLatestDump()
{
    var dumpDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "dumps"));
    if (!Directory.Exists(dumpDir)) return null;
    return Directory.GetFiles(dumpDir, "*.bin").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
}

static int RunQuery(string[] queryArgs)
{
    if (queryArgs.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli query <sql> [dbPath]");
        return 1;
    }

    var sql = queryArgs[0];
    var dbPath = queryArgs.Length > 1
        ? queryArgs[1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "codeplug.db"));

    using var db = CodeplugDatabase.OpenOrCreate(dbPath);
    using var cmd = db.CreateCommand();
    cmd.CommandText = sql;
    using var reader = cmd.ExecuteReader();

    var columnNames = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
    Console.WriteLine(string.Join(" | ", columnNames));
    while (reader.Read())
    {
        var values = Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "" : reader.GetValue(i).ToString());
        Console.WriteLine(string.Join(" | ", values));
    }

    return 0;
}

// First live-hardware test of the BC125AT/UBC125XLT transport (Radios/Uniden) - everything up to
// this point (protocol, channel codec, tone table, bank math, UKAFG CSV import) has only been
// verified against the official protocol PDF/Owner's Manual and in-memory round-trips, never
// against a real scanner over serial. Defaults to the LAST bank (496-500) with synthetic data so a
// first run on a scanner that already has real channels programmed doesn't clobber anything a user
// cares about; the existing content of the target channels is read and printed BEFORE they're
// overwritten so nothing is silently lost.
static int RunBc125Test(string[] testArgs)
{
    if (testArgs.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli bc125-test <port> [csvPath] [startChannel] [count]");
        Console.WriteLine("  Writes a handful of test channels to a BC125AT/UBC125XLT and reads them back to verify.");
        Console.WriteLine("  With no csvPath, writes synthetic test data. With a csvPath (UKAFG UBC125XLT export),");
        Console.WriteLine("  imports the first [count] rows starting at [startChannel] instead.");
        Console.WriteLine("  Defaults: startChannel=496, count=5 (the last 5 slots of bank 10).");
        return 1;
    }

    var portName = testArgs[0];
    var csvPath = testArgs.Length > 1 ? testArgs[1] : null;
    var startChannel = testArgs.Length > 2 ? int.Parse(testArgs[2]) : 496;
    var count = testArgs.Length > 3 ? int.Parse(testArgs[3]) : 5;
    var endChannel = startChannel + count - 1;

    List<Bc125Channel> testChannels;
    if (csvPath is not null)
    {
        Console.WriteLine($"Importing up to {count} channel(s) from {csvPath} starting at channel {startChannel}...");
        var import = UkafgChannelCsvImporter.Import(csvPath, startIndex: startChannel, maxIndex: endChannel);
        foreach (var w in import.Warnings) Console.WriteLine($"  Warning: {w}");
        testChannels = import.Channels.ToList();
    }
    else
    {
        Console.WriteLine($"No CSV given - writing {count} synthetic test channel(s) at {startChannel}-{endChannel}.");
        testChannels = Enumerable.Range(0, count).Select(i => new Bc125Channel
        {
            Index = startChannel + i,
            Name = $"HNP TEST {i + 1}",
            FrequencyHz = 145_500_000 + i * 1_000_000,
            Modulation = i % 2 == 0 ? Bc125Modulation.Nfm : Bc125Modulation.Am,
            ToneCode = Bc125ToneCodes.None,
            DelaySeconds = 2,
            LockedOut = false,
            Priority = false,
        }).ToList();
    }

    if (testChannels.Count == 0)
    {
        Console.WriteLine("No channels to write.");
        return 1;
    }

    using var radio = new Bc125Transport(portName);
    try
    {
        Console.WriteLine($"Opening {portName}...");
        radio.Open();

        Console.WriteLine("Entering Program Mode (scanner should show 'Remote Mode')...");
        radio.EnterProgramMode();

        Console.WriteLine($"Model: {radio.GetModel()}, Firmware: {radio.GetFirmwareVersion()}");

        Console.WriteLine($"Reading existing content of channel(s) {startChannel}-{endChannel} before overwriting...");
        foreach (var index in Enumerable.Range(startChannel, count))
        {
            var existing = radio.ReadChannel(index);
            Console.WriteLine(existing.IsEmpty
                ? $"  #{index}: empty"
                : $"  #{index}: '{existing.Name}' {existing.FrequencyHz / 1_000_000.0:0.000000}MHz {existing.Modulation}");
        }

        Console.WriteLine("Writing test channel(s)...");
        foreach (var channel in testChannels)
        {
            radio.WriteChannel(channel);
            Console.WriteLine($"  Wrote #{channel.Index}: '{channel.Name}' {channel.FrequencyHz / 1_000_000.0:0.000000}MHz {channel.Modulation}");
        }

        Console.WriteLine("Reading back and verifying...");
        var allMatch = true;
        foreach (var expected in testChannels)
        {
            var actual = radio.ReadChannel(expected.Index);
            var matches = actual.Name == expected.Name
                && actual.FrequencyHz == expected.FrequencyHz
                && actual.Modulation == expected.Modulation
                && actual.ToneCode == expected.ToneCode
                && actual.DelaySeconds == expected.DelaySeconds
                && actual.LockedOut == expected.LockedOut
                && actual.Priority == expected.Priority;
            allMatch &= matches;
            Console.WriteLine(matches
                ? $"  #{expected.Index}: MATCH"
                : $"  #{expected.Index}: MISMATCH\n    wrote:  {expected}\n    read:   {actual}");
        }

        Console.WriteLine("Exiting Program Mode...");
        radio.ExitProgramMode();

        Console.WriteLine(allMatch
            ? "ALL TEST CHANNELS MATCH - write path confirmed working on real hardware."
            : "At least one channel did NOT match - do not trust this write path yet.");
        return allMatch ? 0 : 1;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error: {ex.Message}");
        return 1;
    }
}

// ATS-Mini (H.J. Berndt firmware) memory export. Read-only: prints the status line and every used
// memory slot, and optionally saves them in the radio's own import format so the file can be
// edited and sent back with atsmini-write.
static int RunAtsMiniRead(string[] readArgs)
{
    if (readArgs.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli atsmini-read <port> [outFile]");
        return 1;
    }

    using var radio = new AtsMiniTransport(readArgs[0]);
    try
    {
        radio.Open();
        var status = radio.GetStatus();
        Console.WriteLine($"Radio: {status.FrequencyDisplay} {status.ModeName} ({status.BandName}), battery {status.BatteryVolts} V");
        Console.WriteLine($"  raw status: {status.Raw}");

        var memories = radio.ReadMemories();
        Console.WriteLine($"{memories.Count} memory slot(s) in use:");
        foreach (var m in memories)
            Console.WriteLine($"  M{m.SlotDisplay}  {m.FrequencyDisplay,-11} {m.ModeDisplay,-4} {m.BandDisplay,-4} bfo {m.Bfo}");

        if (readArgs.Length > 1)
        {
            File.WriteAllLines(readArgs[1], AtsMiniMemory.ToFileLines(memories));
            Console.WriteLine($"Saved to {readArgs[1]}");
        }
        return 0;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error: {ex.Message}");
        return 1;
    }
}

// ATS-Mini (H.J. Berndt firmware) memory upload with read-back verify. Only the slots in the file
// are touched - the radio's import is a selective overwrite - and the full memory list is read and
// printed BEFORE writing so nothing is silently lost.
static int RunAtsMiniWrite(string[] writeArgs)
{
    if (writeArgs.Length < 2)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli atsmini-write <port> <memFile>");
        Console.WriteLine("  memFile: first line 9999, then slot,freq,band,mode,bfo per line ('#' starts a comment).");
        return 1;
    }

    var (toWrite, warnings) = AtsMiniMemory.ParseFile(File.ReadAllLines(writeArgs[1]));
    foreach (var w in warnings) Console.WriteLine($"Warning: {w}");
    if (toWrite.Count == 0)
    {
        Console.WriteLine("No memories in file.");
        return 1;
    }

    using var radio = new AtsMiniTransport(writeArgs[0]);
    try
    {
        radio.Open();
        radio.GetStatus();

        var before = radio.ReadMemories();
        Console.WriteLine($"Before: {before.Count} slot(s) in use.");
        foreach (var m in toWrite)
        {
            var existing = before.FirstOrDefault(b => b.Slot == m.Slot);
            if (existing is not null && existing != m)
                Console.WriteLine($"  M{m.SlotDisplay} will change: {existing.ToLine()} -> {m.ToLine()}");
        }

        Console.WriteLine($"Writing {toWrite.Count} memory slot(s)...");
        radio.WriteMemories(toWrite);

        var after = radio.ReadMemories();
        var mismatches = toWrite.Where(m => !after.Contains(m)).ToList();
        foreach (var m in mismatches)
            Console.WriteLine($"  MISMATCH M{m.SlotDisplay}: wrote {m.ToLine()}, read {after.FirstOrDefault(a => a.Slot == m.Slot)?.ToLine() ?? "(empty)"}");

        var untouched = before.Where(b => toWrite.All(w => w.Slot != b.Slot)).ToList();
        var lost = untouched.Where(b => !after.Contains(b)).ToList();
        foreach (var m in lost)
            Console.WriteLine($"  UNEXPECTED CHANGE M{m.SlotDisplay}: was {m.ToLine()}, not in file, now {after.FirstOrDefault(a => a.Slot == m.Slot)?.ToLine() ?? "(empty)"}");

        var ok = mismatches.Count == 0 && lost.Count == 0;
        Console.WriteLine(ok
            ? $"All {toWrite.Count} slot(s) verified; {untouched.Count} other slot(s) unchanged."
            : "Verification FAILED - see above.");
        return ok ? 0 : 1;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error: {ex.Message}");
        return 1;
    }
}

static int RunFerriteExport(string[] a)
{
    if (a.Length < 1)
    {
        Console.WriteLine("Usage: HamNetProgrammer.Cli ferrite-export <outDir> [options]");
        Console.WriteLine("  --callsign G0FQB  --locator IO93FD  [--radius 45]");
        Console.WriteLine("  --repeaters <ukrepeater csvcreate8.csv | download>");
        Console.WriteLine("  --zone \"Zone name=<frequency list csv>\"   (repeatable; UKAFG exports)");
        Console.WriteLine("  --no-simplex  --no-pmr");
        return 1;
    }

    var o = new FerriteExportOptions();
    var lists = new List<FerriteListSource>();
    for (var i = 1; i < a.Length; i++)
    {
        string Next() => i + 1 < a.Length ? a[++i] : throw new ArgumentException($"{a[i]} needs a value");
        switch (a[i].ToLowerInvariant())
        {
            case "--callsign": o = o with { Callsign = Next() }; break;
            case "--locator": o = o with { Locator = Next() }; break;
            case "--radius": o = o with { RadiusKm = double.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture) }; break;
            case "--repeaters": o = o with { RepeaterListPath = Next() }; break;
            case "--no-simplex": o = o with { IncludeSimplex = false }; break;
            case "--no-pmr": o = o with { IncludePmr446 = false }; break;
            case "--zone":
                var spec = Next();
                var eq = spec.IndexOf('=');
                if (eq < 1) throw new ArgumentException($"--zone expects \"Name=path\", got '{spec}'");
                lists.Add(new(spec[..eq].Trim(), spec[(eq + 1)..].Trim().Trim('"')));
                break;
            default: Console.WriteLine($"Unknown option {a[i]}"); return 1;
        }
    }
    o = o with { Lists = lists };

    if (string.Equals(o.RepeaterListPath, "download", StringComparison.OrdinalIgnoreCase))
    {
        var dest = Path.Combine(a[0], $"ukrepeater_{DateTime.Now:yyyy-MM-dd}.csv");
        FerriteExport.DownloadRepeaterListAsync(dest).GetAwaiter().GetResult();
        Console.WriteLine($"Downloaded repeater list to {dest}");
        o = o with { RepeaterListPath = dest };
    }

    var plan = FerriteExport.BuildPlan(o);
    var result = FerriteExport.Write(plan, o.Callsign, a[0]);

    Console.WriteLine($"{plan.Zones.Count} zone(s), {plan.ChannelCount} channel(s):");
    foreach (var z in plan.Zones) Console.WriteLine($"  {z.Name,-16} {z.Channels.Count,4}");
    if (plan.Notes.Count > 0)
    {
        Console.WriteLine($"\n{plan.Notes.Count} note(s):");
        foreach (var note in plan.Notes) Console.WriteLine($"  {note}");
    }
    Console.WriteLine($"\nWrote {result.FerritePath}\nCHIRP CSV per zone in {result.ChirpDirectory}");
    return 0;
}
