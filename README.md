# HamNetProgrammer

An open-source, SQLite-backed codeplug programmer for DMR radios, starting with the AnyTone AT-D878UV.

## Why

Anytone CPS and RT Systems both have real problems: CPS's Zones/Scan Lists reference channels by
identity, so any reimport of a restructured channel CSV silently breaks them and forces a manual
rebuild; RT Systems' contact importer runs out of memory on the full ~309k-row radioid.net database;
and both tools store your codeplug as an opaque binary blob. This project aims to replace both,
using SQLite as an open, inspectable source of truth instead.

## Status

A working WinUI3 desktop application, hardware-verified against a real AT-D878UV - though
"hardware-verified" varies by operation, not just by radio model. Write Codeplug, Read Codeplug, and
Restore Previous Codeplug have been reliable across many real-radio sessions. Restore Radio Memory
(restoring an arbitrary full dump, as opposed to undoing one specific write) has a rockier history:
real hardware corruption incidents on 2026-07-17, 2026-07-19, and 2026-07-23, all from the same root
cause (a shared flash erase block written outside its proper read-modify-write splice) recurring in
slightly different forms - and none of this restore-path logic has automated test coverage yet, so
each incident was only ever caught by writing to someone's actual radio. Treat it as the least-proven
feature in the app until that changes. Not yet a general release - see [Roadmap](#roadmap).

### Features

- **Zones, Channels, Scan Lists, Group Lists, Roaming Zones** - full read/write, with each of
  Scan/Group/Roaming independently enable-able (or fully skipped) from the **Lists** page, and a
  "Sync Lists with Zones" automation that derives them from zone membership rather than maintaining
  them by hand.
- **Digital Contacts** - live search across the talkgroup lists Brandmeister, FreeDMR and TGIF
  publish, served by the project's own server. The lists are stored for offline use but never bulk-written to the radio.
- **Zone networks** - set which network a zone's hotspot is on, and only that network's talkgroups
  are offered for it; channels that won't work there are marked.
- **Radio Settings** - GPS and APRS (Digital reporting via a DMR talkgroup), written to the radio.
  A few fields (GPS Mode, APRS Sending Text, GPS Template Text) are saved but deliberately not
  written yet - no independently-confirmed byte offset exists for them on the D878UV in either
  reference source checked, and this project would rather leave a field unwritten than guess at an
  unverified flash offset.
- **Write safety** - a risk-tiered disclaimer scaled to how well a given radio model's memory map is
  actually verified (typed confirmation required for anything not hardware-validated), an automatic
  pre/post-write memory backup on every write, and a one-click "Restore Previous Codeplug" that
  undoes the last write using that backup.
- **Diagnostic reporting** - if a write goes wrong, the automatic backup + a log of every region
  written can be sent with one click for investigation.
- **Contribute a memory-map sample** - read-only capture for radio models this project has no
  hardware to validate against, uploaded to help extend support to them.

### Supported radios

| Model | Status |
|---|---|
| AnyTone AT-D878UV | Read, Write Codeplug, and Restore Previous Codeplug are hardware-verified and reliable. Restore Radio Memory (full-dump restore) works but has a real corruption history and no automated tests yet - see [Status](#status). |
| AnyTone AT-D868UV / AT-D578UV / AT-D890UV | Believed protocol-compatible (same vendor SDK family) but **not hardware-verified** - writes require typed confirmation of the risk. Read-only memory-map contribution is the safest way to help extend real support. |
| TYT MD-380 / MD-390 / MD-UV380 / MD-UV390 / MD2017, Baofeng DM-1701 | DFU-mode transport layer proven against real MD-380 hardware (see `HamNetProgrammer.Cli`'s `tyt-identify`/`tyt-dump` commands) - **read-only, CLI-only, no codeplug decode/write yet.** The protocol itself is documented by qdmr (see its `tyt_codeplug.cc`), just not wired into the desktop app or GUI. |
| ATS-Mini SI4732 receiver (H.J. Berndt firmware only) | Read and write the 64 memory slots over USB, with read-back verify - tested on an ATS-Mini V4 with HJB's 1 Oct 2026 build. **Not for the open-source esp32-si4732/ats-mini firmware**, which uses a different protocol. HJB's firmware changes often, so newer builds may need rechecking. |
| Radtel RT-950 Pro (Ferrite firmware only) | Builds a channel file (`.ferrite`) for Ferrite Console to write, plus a CHIRP CSV per zone: local analogue 2 m/70 cm repeaters from ukrepeater.net (picked by distance from your locator), simplex, PMR446 (receive only) and UKAFG scanner lists as receive-only zones. Checked against Ferrite's own validation code. HamNetProgrammer doesn't talk to the radio itself; Ferrite Console does the writing. **Not for Radtel's stock firmware.** |

## Architecture

- `src/HamNetProgrammer.Core` - domain model, SQLite persistence, binary codecs, and radio
  transports:
  - `Radios/AnyTone/` - the AT-D878UV's serial (COM-port) protocol, encoder/decoder, and
    read-modify-write handling for flash regions shared with other data.
  - `Radios/TyT/` - the MD-380-family DFU/USB protocol (`TytDfuTransport`), transport-layer only.
  - `Radios/AtsMini/` - the ATS-Mini's serial protocol under H.J. Berndt's firmware (memory export/import, one command per ~6 s).
  - `Radios/Ferrite/` - RT-950 Pro under Ferrite firmware: `.ferrite` codeplug writer (format v2, 41-byte channel / 26-byte zone records), CHIRP CSV writer, UKAFG + ukrepeater.net readers.
  - `Online/` - the networks' talkgroup lists, and which talkgroups work on which network.
  - `Diagnostics/` - write-session audit logging, risk-tier catalog, diagnostic report packaging.
- `src/HamNetProgrammer.Desktop` - the WinUI3 application.
- `src/HamNetProgrammer.Cli` - console entry point, used for hardware validation and one-off
  operations (`dump`, `write-codeplug`, `tyt-identify`, `tyt-dump`, etc.) without a full UI session.

## Protocol & memory layout references

The AT-D878UV's USB protocol and binary codeplug layout are not officially documented by AnyTone.
This project's understanding of them was built from two independently-documented open-source
projects (both GPL-licensed) and confirmed directly against real hardware wherever possible - see
the commit history for the byte-level validation work this involved:

- [hmatuschek/qdmr](https://github.com/hmatuschek/qdmr) - full-featured C++ codeplug editor covering
  AnyTone, TYT/Retevis, Radioddity, and others (no Windows binary, Linux-only flatpak releases) -
  also the source for the MD-380-family DFU/TyT protocol and memory layout.
- [reald/anytone-flash-tools](https://github.com/reald/anytone-flash-tools) - Wireshark-derived
  protocol (`at-d878uv_protocol.md`) and memory layout (`at-d878uv_memory.md`) notes, plus a Python
  radio emulator for safe testing over a virtual COM port pair (e.g. com0com on Windows).

Because of that, and in keeping with both projects' own terms, HamNetProgrammer is licensed under
the GNU General Public License v3.0 (see [LICENSE](LICENSE)) - the source stays public.

If you're extending support to another AnyTone model or just want the byte-level detail, see
[docs/memory-map.md](docs/memory-map.md) - the region addresses, shared-erase-block hazards, and
per-record layouts this project has confirmed so far.

## Build & run

```
dotnet build
```

### Packaging an installer

```
powershell -File installer\build.ps1
```

Publishes a fresh self-contained build (the exact flags this WinUI3 app shape needs are baked into
the script and `HamNetProgrammer.Desktop.csproj`'s comments - a plain `dotnet publish` produces a
build that runs here but fails on a clean machine) and wraps it with
[Inno Setup](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`) into a
single installer under `dist\`. Per-user install, no admin/UAC prompt required.

For hardware testing without the full UI:

```
dotnet run --project src/HamNetProgrammer.Cli -- COM5              # read-only handshake + dump
dotnet run --project src/HamNetProgrammer.Cli -- write-codeplug COM5
dotnet run --project src/HamNetProgrammer.Cli -- tyt-identify      # MD-380-family, DFU mode
dotnet run --project src/HamNetProgrammer.Cli -- atsmini-read COM3 mem.txt   # ATS-Mini memories
dotnet run --project src/HamNetProgrammer.Cli -- atsmini-write COM3 mem.txt  # write + verify
dotnet run --project src/HamNetProgrammer.Cli -- ferrite-export out --callsign G0ABC --locator IO93FD --repeaters download --zone "Mil Today=mil.csv"  # RT-950 Pro (Ferrite)
```

## Contributing a memory-map sample

If you own an AnyTone or TYT-family radio not listed as hardware-verified above, the desktop app's
Radio page has a **Contribute a memory-map sample** button - it only reads (the same operation
Backup uses), never writes, and uploads the result to help extend real support to your model.

## Roadmap

1. ~~Serial handshake proof of concept (read-only)~~
2. ~~Full memory read of a real radio -> dump to SQLite as a known-good baseline~~
3. ~~SQLite schema + domain model~~
4. ~~Binary encoder (SQLite model -> D878UV memory image)~~
5. ~~Write path to real hardware~~
6. ~~WinUI3 front end~~
7. ~~Digital Contacts (shared talkgroup backend)~~
8. Remaining CPS-parity settings categories (Digital/VOX, Key Func/Hot Key, boot logo)
9. Real read/write support for a second radio family (MD-380-family codeplug decode, building on
   the proven DFU transport)
10. Packaged installer / first public release
