using HamNetProgrammer.Core.Radios.AnyTone;
using HamNetProgrammer.Core.Radios.TyT.Codecs;
using Microsoft.Data.Sqlite;

namespace HamNetProgrammer.Core.Radios.TyT;

/// <summary>
/// Decodes a full MD-380/MD-390 memory dump into the SQLite codeplug database - the MD-380
/// counterpart of AnyToneD878CodeplugImporter, sharing its "merge, never delete" policy and (for
/// Contacts/GroupLists/ScanLists/Zones) its exact matching approach: existing rows are matched by
/// natural key (DmrId+CallType for Contacts, Name for everything else) and updated in place: rows
/// that exist in the DB but not on this radio are left alone, since they may belong to a different
/// radio sharing this same library.
///
/// Channels are the one deliberate departure from the AnyTone importer's approach: AnyTone matches
/// Channels by ChannelNumber, because that number is meaningful, radio-native addressing AnyTone's
/// own encoder needs to reproduce on write. The MD-380 side of this app is read-only (no encoder
/// exists), so there's no equivalent need to preserve a stable slot-number mapping - and reusing
/// ChannelNumber the same way would be actively wrong: the DB's Channels.ChannelNumber column is
/// GLOBAL and UNIQUE across the whole shared library, and this user's existing AnyTone codeplug
/// already occupies numbers 1-581 (confirmed against their real data/codeplug.db, 2026-07-28) - an
/// MD-380 "channel 1" would otherwise collide with and overwrite their real, actively-used AnyTone
/// channel 1. So MD-380 channels are matched by Name instead (distinctive real-world strings like
/// "GB3IN WW", not going to collide with an AnyTone user's own naming), and only assigned a fresh
/// ChannelNumber (next free number, same COALESCE(MAX(ChannelNumber),0)+1 idiom NewChannelDialog
/// already uses) the first time they're created - never touched again on a later re-match, since
/// it's purely this app's internal bookkeeping for an MD-380 channel, not physical radio data.
///
/// Several DB columns genuinely have no MD-380 equivalent and are deliberately left NULL rather
/// than guessed: RadioIdId (MD-380 has no per-channel multi-identity concept, unlike AnyTone),
/// DcsCode/RxDcsCode (not decoded this session - see ChannelRecordCodec's remarks), and ScanLists'
/// PriorityChannel1/2Id, LookBackTimeA/B, DropoutDelayTime, DwellTime, RevertMode (AnyTone-specific
/// fields with no confirmed MD-380 mapping - see ScanListRecordCodec's remarks on the "no
/// confirmed 'none' sentinel" caveat for the raw priority/tx-designated fields).
/// </summary>
public static class TytMd380CodeplugImporter
{
    public static ImportResult Import(SqliteConnection db, TytMd380DumpReader dump)
    {
        var warnings = new List<string>();
        var categories = new List<ImportCategoryResult>();

        using var tx = db.BeginTransaction();

        var contactIndex = ImportContacts(db, tx, dump, categories, warnings);
        var (groupListIndex, decodedGroupLists) = ImportGroupListsMetadata(db, tx, dump, categories);
        var (scanListIndex, decodedScanLists) = ImportScanListsMetadata(db, tx, dump, categories);
        var channelIndex = ImportChannels(db, tx, dump, contactIndex, scanListIndex, groupListIndex, categories);
        ImportZones(db, tx, dump, channelIndex, categories, warnings);
        ImportScanListMembership(db, tx, decodedScanLists, channelIndex, warnings);
        ImportGroupListMembership(db, tx, decodedGroupLists, contactIndex, warnings);

        tx.Commit();
        return new ImportResult(categories, warnings);
    }

    // ---- Contacts ----

    private static Dictionary<int, long> ImportContacts(SqliteConnection db, SqliteTransaction tx, TytMd380DumpReader dump,
        List<ImportCategoryResult> categories, List<string> warnings)
    {
        var map = new Dictionary<int, long>();
        int matched = 0, created = 0;
        var newLabels = new List<string>();

        for (var i = 0; i < TytMd380MemoryMap.ContactCount; i++)
        {
            var record = ContactRecordCodec.Decode(dump.GetContactRecord(i));
            var name = record.Name.Trim();
            if (name.Length == 0) continue;

            string callType;
            switch (record.CallType)
            {
                case ContactCallType.Group: callType = "Group"; break;
                case ContactCallType.Private: callType = "Private"; break;
                default:
                    callType = "Group";
                    warnings.Add($"Contact '{name}' has an unrecognized call type (raw={record.RawCallType}) - imported as Group.");
                    break;
            }

            long? existingId = null;
            string? existingNetwork = null;
            using (var find = db.CreateCommand())
            {
                find.Transaction = tx;
                find.CommandText = "SELECT Id, Network FROM Contacts WHERE DmrId = $dmr AND CallType = $ct;";
                find.Parameters.AddWithValue("$dmr", record.DmrId);
                find.Parameters.AddWithValue("$ct", callType);
                using var reader = find.ExecuteReader();
                if (reader.Read())
                {
                    existingId = reader.GetInt64(0);
                    existingNetwork = reader.IsDBNull(1) ? null : reader.GetString(1);
                }
            }

            long id;
            if (existingId is { } eid)
            {
                id = eid;
                // Same freshness policy as AnyToneD878CodeplugImporter: never override a
                // network-tagged contact's Name (TalkGroupNetworkImporter owns that).
                if (existingNetwork is null)
                {
                    using var upd = db.CreateCommand();
                    upd.Transaction = tx;
                    upd.CommandText = "UPDATE Contacts SET Name = $name WHERE Id = $id;";
                    upd.Parameters.AddWithValue("$name", name);
                    upd.Parameters.AddWithValue("$id", id);
                    upd.ExecuteNonQuery();
                }
                matched++;
            }
            else
            {
                using var ins = db.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = "INSERT INTO Contacts (Name, CallType, DmrId, Network) VALUES ($name, $ct, $dmr, NULL); SELECT last_insert_rowid();";
                ins.Parameters.AddWithValue("$name", name);
                ins.Parameters.AddWithValue("$ct", callType);
                ins.Parameters.AddWithValue("$dmr", record.DmrId);
                id = (long)ins.ExecuteScalar()!;
                created++;
                newLabels.Add($"{name} (TG{record.DmrId}, {callType})");
            }
            map[i] = id;
        }

        categories.Add(new ImportCategoryResult("Contacts", matched, created, 0, newLabels));
        return map;
    }

    // ---- Group Lists (metadata pass - membership needs Contacts, done above; Channels not needed) ----

    private static (Dictionary<int, long> Index, List<(long Id, GroupListRecord Record)> Decoded) ImportGroupListsMetadata(
        SqliteConnection db, SqliteTransaction tx, TytMd380DumpReader dump, List<ImportCategoryResult> categories)
    {
        var index = new Dictionary<int, long>();
        var decoded = new List<(long, GroupListRecord)>();
        int matched = 0, created = 0;
        var newLabels = new List<string>();

        for (var i = 0; i < TytMd380MemoryMap.GroupListCount; i++)
        {
            var record = GroupListRecordCodec.Decode(dump.GetGroupListRecord(i));
            var name = record.Name.Trim();
            if (name.Length == 0) continue;

            using var find = db.CreateCommand();
            find.Transaction = tx;
            find.CommandText = "SELECT Id FROM GroupLists WHERE Name = $name;";
            find.Parameters.AddWithValue("$name", name);
            var existing = find.ExecuteScalar();

            long id;
            if (existing is long existingId)
            {
                id = existingId;
                matched++;
            }
            else
            {
                using var ins = db.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = "INSERT INTO GroupLists (Name) VALUES ($name); SELECT last_insert_rowid();";
                ins.Parameters.AddWithValue("$name", name);
                id = (long)ins.ExecuteScalar()!;
                created++;
                newLabels.Add(name);
            }
            index[i] = id;
            decoded.Add((id, record));
        }

        categories.Add(new ImportCategoryResult("Group Lists", matched, created, 0, newLabels));
        return (index, decoded);
    }

    // ---- Scan Lists (metadata pass - Name + membership only, see this file's remarks on deferred fields) ----

    private static (Dictionary<int, long> Index, List<(long Id, ScanListRecord Record)> Decoded) ImportScanListsMetadata(
        SqliteConnection db, SqliteTransaction tx, TytMd380DumpReader dump, List<ImportCategoryResult> categories)
    {
        var index = new Dictionary<int, long>();
        var decoded = new List<(long, ScanListRecord)>();
        int matched = 0, created = 0;
        var newLabels = new List<string>();

        for (var i = 0; i < TytMd380MemoryMap.ScanListCount; i++)
        {
            var record = ScanListRecordCodec.Decode(dump.GetScanListRecord(i));
            var name = record.Name.Trim();
            if (name.Length == 0) continue;

            using var find = db.CreateCommand();
            find.Transaction = tx;
            find.CommandText = "SELECT Id FROM ScanLists WHERE Name = $name;";
            find.Parameters.AddWithValue("$name", name);
            var existing = find.ExecuteScalar();

            long id;
            if (existing is long existingId)
            {
                id = existingId;
                matched++;
            }
            else
            {
                using var ins = db.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = "INSERT INTO ScanLists (Name) VALUES ($name); SELECT last_insert_rowid();";
                ins.Parameters.AddWithValue("$name", name);
                id = (long)ins.ExecuteScalar()!;
                created++;
                newLabels.Add(name);
            }
            index[i] = id;
            decoded.Add((id, record));
        }

        categories.Add(new ImportCategoryResult("Scan Lists", matched, created, 0, newLabels));
        return (index, decoded);
    }

    // ---- Channels (matched by Name - see this file's remarks on why, unlike AnyTone) ----

    private static Dictionary<int, long> ImportChannels(SqliteConnection db, SqliteTransaction tx, TytMd380DumpReader dump,
        Dictionary<int, long> contactIndex, Dictionary<int, long> scanListIndex, Dictionary<int, long> groupListIndex,
        List<ImportCategoryResult> categories)
    {
        var channelIndex = new Dictionary<int, long>();
        int matched = 0, created = 0;
        var newLabels = new List<string>();

        for (var i = 0; i < TytMd380MemoryMap.ChannelCount; i++)
        {
            var record = ChannelRecordCodec.Decode(dump.GetChannelRecord(i));
            var name = record.Name.Trim();
            if (name.Length == 0) continue;

            var mode = record.IsDigital ? "Digital" : "Analog";
            var bandwidth = record.Bandwidth switch { 1 => "20 kHz", 2 => "25 kHz", _ => "12.5 kHz" };
            var power = record.HighPower ? "High" : "Low";
            var admit = record.AdmitCriteria switch
            {
                1 => "ChannelFree",
                2 => "CorrectTone",
                3 => "CorrectColorCode",
                _ => "Always",
            };
            var toneMode = record.CtcssEncodeHz is not null || record.CtcssDecodeHz is not null ? "CTCSS" : null;

            long? contactId = record.ContactNameIndex > 0 && contactIndex.TryGetValue(record.ContactNameIndex - 1, out var cid) ? cid : null;
            long? scanListId = record.ScanListIndex > 0 && scanListIndex.TryGetValue(record.ScanListIndex - 1, out var sid) ? sid : null;
            long? groupListId = record.GroupListIndex > 0 && groupListIndex.TryGetValue(record.GroupListIndex - 1, out var gid) ? gid : null;

            using var find = db.CreateCommand();
            find.Transaction = tx;
            find.CommandText = "SELECT Id FROM Channels WHERE Name = $name;";
            find.Parameters.AddWithValue("$name", name);
            var existing = find.ExecuteScalar();

            long id;
            if (existing is long existingId)
            {
                id = existingId;
                using var upd = db.CreateCommand();
                upd.Transaction = tx;
                upd.CommandText = """
                    UPDATE Channels SET Mode = $mode, RxFrequencyHz = $rx, TxFrequencyHz = $tx,
                           Bandwidth = $bw, Power = $pow, AdmitCriteria = $admit, ColorCode = $cc, TimeSlot = $ts,
                           ContactId = $contact, ScanListId = $scanList, GroupListId = $groupList,
                           ToneMode = $toneMode, CtcssHz = $ctcss, RxCtcssHz = $rxCtcss
                    WHERE Id = $id;
                    """;
                AddChannelParameters(upd, record, name, mode, bandwidth, power, admit, toneMode, contactId, scanListId, groupListId);
                upd.Parameters.AddWithValue("$id", id);
                upd.ExecuteNonQuery();
                matched++;
            }
            else
            {
                using var ins = db.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = """
                    INSERT INTO Channels (ChannelNumber, Name, Mode, RxFrequencyHz, TxFrequencyHz, Bandwidth, Power,
                           AdmitCriteria, ColorCode, TimeSlot, ContactId, ScanListId, GroupListId, ToneMode, CtcssHz, RxCtcssHz)
                    VALUES ((SELECT COALESCE(MAX(ChannelNumber), 0) + 1 FROM Channels),
                           $name, $mode, $rx, $tx, $bw, $pow, $admit, $cc, $ts, $contact, $scanList, $groupList, $toneMode, $ctcss, $rxCtcss);
                    SELECT last_insert_rowid();
                    """;
                AddChannelParameters(ins, record, name, mode, bandwidth, power, admit, toneMode, contactId, scanListId, groupListId);
                id = (long)ins.ExecuteScalar()!;
                created++;
                newLabels.Add(name);
            }
            channelIndex[i] = id;
        }

        categories.Add(new ImportCategoryResult("Channels", matched, created, 0, newLabels));
        return channelIndex;
    }

    private static void AddChannelParameters(SqliteCommand cmd, ChannelRecord record, string name, string mode,
        string bandwidth, string power, string admit, string? toneMode, long? contactId, long? scanListId, long? groupListId)
    {
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$mode", mode);
        cmd.Parameters.AddWithValue("$rx", record.RxFrequencyHz);
        cmd.Parameters.AddWithValue("$tx", record.TxFrequencyHz);
        cmd.Parameters.AddWithValue("$bw", bandwidth);
        cmd.Parameters.AddWithValue("$pow", power);
        cmd.Parameters.AddWithValue("$admit", admit);
        cmd.Parameters.AddWithValue("$cc", record.ColorCode);
        cmd.Parameters.AddWithValue("$ts", record.RepeaterSlot);
        cmd.Parameters.AddWithValue("$contact", (object?)contactId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$scanList", (object?)scanListId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$groupList", (object?)groupListId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$toneMode", (object?)toneMode ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ctcss", (object?)record.CtcssEncodeHz ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$rxCtcss", (object?)record.CtcssDecodeHz ?? DBNull.Value);
    }

    // ---- Zones ----

    private static void ImportZones(SqliteConnection db, SqliteTransaction tx, TytMd380DumpReader dump,
        Dictionary<int, long> channelIndex, List<ImportCategoryResult> categories, List<string> warnings)
    {
        int matched = 0, created = 0;
        var newLabels = new List<string>();

        for (var i = 0; i < TytMd380MemoryMap.ZoneCount; i++)
        {
            var record = ZoneRecordCodec.Decode(dump.GetZoneRecord(i));
            var name = record.Name.Trim();
            if (name.Length == 0) continue;

            using var find = db.CreateCommand();
            find.Transaction = tx;
            find.CommandText = "SELECT Id FROM Zones WHERE Name = $name;";
            find.Parameters.AddWithValue("$name", name);
            var existing = find.ExecuteScalar();

            long zoneId;
            if (existing is long existingId)
            {
                zoneId = existingId;
                using var del = db.CreateCommand();
                del.Transaction = tx;
                del.CommandText = "DELETE FROM ZoneChannels WHERE ZoneId = $id;";
                del.Parameters.AddWithValue("$id", zoneId);
                del.ExecuteNonQuery();
                matched++;
            }
            else
            {
                using var ins = db.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = "INSERT INTO Zones (Name, IsActive) VALUES ($name, 1); SELECT last_insert_rowid();";
                ins.Parameters.AddWithValue("$name", name);
                zoneId = (long)ins.ExecuteScalar()!;
                created++;
                newLabels.Add(name);
            }

            var position = 0;
            foreach (var memberIndex in record.MemberChannelIndices)
            {
                if (!channelIndex.TryGetValue(memberIndex - 1, out var channelId))
                {
                    warnings.Add($"Zone '{name}' references channel index {memberIndex}, which wasn't imported (blank/out of range) - skipped.");
                    continue;
                }
                using var insMember = db.CreateCommand();
                insMember.Transaction = tx;
                insMember.CommandText = "INSERT INTO ZoneChannels (ZoneId, ChannelId, Position) VALUES ($zone, $channel, $pos);";
                insMember.Parameters.AddWithValue("$zone", zoneId);
                insMember.Parameters.AddWithValue("$channel", channelId);
                insMember.Parameters.AddWithValue("$pos", position++);
                insMember.ExecuteNonQuery();
            }
        }

        categories.Add(new ImportCategoryResult("Zones", matched, created, 0, newLabels));
    }

    // ---- Scan List / Group List membership (second pass, now that Channels/Contacts exist) ----

    private static void ImportScanListMembership(SqliteConnection db, SqliteTransaction tx,
        List<(long Id, ScanListRecord Record)> decoded, Dictionary<int, long> channelIndex, List<string> warnings)
    {
        foreach (var (scanListId, record) in decoded)
        {
            using (var del = db.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM ScanListChannels WHERE ScanListId = $id;";
                del.Parameters.AddWithValue("$id", scanListId);
                del.ExecuteNonQuery();
            }

            var position = 0;
            foreach (var memberIndex in record.MemberChannelIndices)
            {
                if (!channelIndex.TryGetValue(memberIndex - 1, out var channelId))
                {
                    warnings.Add($"Scan List '{record.Name.Trim()}' references channel index {memberIndex}, which wasn't imported - skipped.");
                    continue;
                }
                using var ins = db.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = "INSERT INTO ScanListChannels (ScanListId, ChannelId, Position) VALUES ($sl, $channel, $pos);";
                ins.Parameters.AddWithValue("$sl", scanListId);
                ins.Parameters.AddWithValue("$channel", channelId);
                ins.Parameters.AddWithValue("$pos", position++);
                ins.ExecuteNonQuery();
            }
        }
    }

    private static void ImportGroupListMembership(SqliteConnection db, SqliteTransaction tx,
        List<(long Id, GroupListRecord Record)> decoded, Dictionary<int, long> contactIndex, List<string> warnings)
    {
        foreach (var (groupListId, record) in decoded)
        {
            using (var del = db.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM GroupListContacts WHERE GroupListId = $id;";
                del.Parameters.AddWithValue("$id", groupListId);
                del.ExecuteNonQuery();
            }

            var position = 0;
            foreach (var memberIndex in record.MemberContactIndices)
            {
                if (!contactIndex.TryGetValue(memberIndex - 1, out var contactId))
                {
                    warnings.Add($"Group List '{record.Name.Trim()}' references contact index {memberIndex}, which wasn't imported - skipped.");
                    continue;
                }
                using var ins = db.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = "INSERT INTO GroupListContacts (GroupListId, ContactId, Position) VALUES ($gl, $contact, $pos);";
                ins.Parameters.AddWithValue("$gl", groupListId);
                ins.Parameters.AddWithValue("$contact", contactId);
                ins.Parameters.AddWithValue("$pos", position++);
                ins.ExecuteNonQuery();
            }
        }
    }
}
