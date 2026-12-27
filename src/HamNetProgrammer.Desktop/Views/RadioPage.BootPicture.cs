using HamNetProgrammer.Core.Diagnostics;
using HamNetProgrammer.Core.Radios.AnyTone;
using HamNetProgrammer.Desktop.Utils;
using Microsoft.UI.Xaml;

namespace HamNetProgrammer.Desktop.Views;

public sealed partial class RadioPage
{
    private async void OnBootPictureClicked(object sender, RoutedEventArgs e)
    {
        if (_operationInProgress) return;
        if (SelectedPort is not { } port)
        {
            SetComplete(false, "Select a port first.");
            return;
        }
        if (_connectedDeviceId is not { } deviceId)
        {
            SetComplete(false, "Press Test Connection first.");
            return;
        }
        var profile = RadioRiskCatalog.Lookup(deviceId);
        if (profile.Tier != RadioRiskTier.Validated)
        {
            SetComplete(false, $"Start-up pictures aren't available for the {profile.ModelLabel}, because they haven't been tested on one. Nothing was changed.");
            return;
        }

        if (await BootPictureDialog.ShowAsync(this.XamlRoot, await Task.Run(PictureInNewestBackup)) is not { } picture) return;
        if (await OpenRadioAsync(port, deviceId) is not { } radio) return;
        SetRebootNoticeVisible(true);

        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var safeDeviceId = string.Join("_", deviceId.Split(Path.GetInvalidFileNameChars()));
        var sessionFolder = Path.Combine(AppPaths.DiagnosticsDirectory, $"{stamp}_picture_{safeDeviceId}");
        Directory.CreateDirectory(sessionFolder);
        _lastDiagnosticsSession = sessionFolder;
        var toolVersion = typeof(RadioPage).Assembly.GetName().Version?.ToString() ?? "dev";
        var savedAs = Path.Combine(AppPaths.StartupPicturesDirectory, $"Radio picture {DateTime.Now:yyyy-MM-dd HHmmss}.png");

        var result = await Task.Run(async () =>
        {
            using var auditLog = WriteSessionAuditLog.Start(
                Path.Combine(sessionFolder, "audit.jsonl"), "startup-picture", port, deviceId, toolVersion);
            var sent = false;
            try
            {
                AnyToneD878OnePassPlan plan;
                bool shown;
                using (radio)
                {
                    byte[] Read(uint address, int length) => AnyToneD878CodeplugWriter.ReadRange(radio, address, length);
                    try
                    {
                        Log("Saving the picture that's on the radio now...");
                        SetBusy(true, "Saving the current picture...");
                        var old = Read(BootPicture.Address, BootPicture.Length);
                        File.WriteAllBytes(Path.Combine(sessionFolder, "picture_before.bin"), old);
                        await PictureLoader.SavePngAsync(savedAs, BootPicture.Decode(old));
                        shown = BootPicture.IsShownAtStartup(Read);
                        plan = BootPicture.BuildPlan(picture, Read);
                    }
                    catch
                    {
                        // Nothing has been sent, so ending the session just lets the radio go.
                        try { radio.EndProgrammingSession(); } catch { }
                        throw;
                    }

                    Log("Sending the new picture...");
                    auditLog.LogNote($"Picture plan: {plan.TotalBytes} bytes, one block. Shown at start-up: {shown}.");
                    sent = true;
                    SetOverallProgress(1, 2, "Sending the picture");
                    plan.Send((address, data) => radio.WriteMemory(address, data));
                    radio.EndProgrammingSession();
                }
                auditLog.LogRegion("BootLogo", BootPicture.Address, plan.TotalBytes, WriteSessionAuditLog.SentStatus);
                auditLog.LogNote(WriteSessionAuditLog.CommitConfirmedMessage);

                Log("All sent. The radio is restarting, which is normal. It will be checked when it comes back.");
                SetOverallProgress(2, 2, "Checking the picture");
                var wrong = CheckRadio(plan);
                if (wrong.Count > 0)
                {
                    Log("The picture didn't check out. Sending it again...");
                    foreach (var repair in plan.RepairRegions(wrong))
                        AnyToneD878CodeplugWriter.WriteRegionChunkedAndVerify(port, repair, repair.Data.Length, msg => auditLog.LogNote(msg));
                    wrong = CheckRadio(plan);
                }
                if (wrong.Count > 0)
                {
                    auditLog.End("failed", "Picture still wrong after sending it again.");
                    return (Success: false, Message: "The picture didn't read back correctly. Your channels aren't affected. Please try again, and use Send Diagnostic Report if it keeps happening.");
                }

                auditLog.End("success");
                Log($"The old picture is saved as {savedAs}");
                return (Success: true, Message: shown
                    ? "The new start-up picture is on the radio and checked."
                    : "The picture is on the radio and checked, but the radio isn't set to show it. Choose the picture as the start-up screen in the radio's own menu.");
            }
            catch (Exception ex)
            {
                Log($"Error: {ex.Message}");
                auditLog.End("failed", ex.Message);
                return (Success: false, Message: sent
                    ? $"The picture may not have been sent properly: {ex.Message} Your channels aren't affected. Please send it again."
                    : $"Nothing was changed: {ex.Message}");
            }

            IReadOnlyList<OnePassMismatch> CheckRadio(AnyToneD878OnePassPlan plan)
            {
                SetBusy(true, "Waiting for the radio to restart...");
                if (!WaitForPortToReturn(port, TimeSpan.FromSeconds(60), auditLog))
                    throw new InvalidOperationException("The radio didn't come back after restarting, so the picture hasn't been checked.");
                Thread.Sleep(1500); // same settle time every other session in this app allows
                using var check = new AnyToneD878Transport(port);
                check.Open();
                check.StartProgrammingSession();
                check.ReadDeviceId();
                SetBusy(true, "Checking the picture...");
                var found = plan.Verify((address, length) => AnyToneD878CodeplugWriter.ReadRange(check, address, length));
                check.EndProgrammingSession();
                foreach (var m in found)
                    auditLog.LogNote($"MISMATCH Block 0x{m.BlockAddress:x8}: {m.BytesDiffering:N0} bytes differ, first at 0x{m.FirstAddress:x8}.");
                auditLog.LogNote($"Picture check: {found.Count} mismatched block(s).");
                return found;
            }
        });

        SetRebootNoticeVisible(false);
        SetComplete(result.Success, result.Message);
        SetBusy(false);
        if (result.Success) await WatchRadioSettleAsync(port, "after the picture was sent");
    }

    private static byte[]? PictureInNewestBackup()
    {
        foreach (var backup in MemoryDumpPicker.Scan(AppPaths.DumpsDirectory, AppPaths.DiagnosticsDirectory).Take(3))
        {
            try
            {
                var dump = DumpReader.Load(backup.BinPath, backup.ManifestPath);
                if (dump.HasRegion("BootLogo") && dump.RegionSucceeded("BootLogo")) return dump.GetRegion("BootLogo").ToArray();
            }
            catch (Exception) { } // only a preview, so an unreadable backup doesn't matter
        }
        return null;
    }
}
