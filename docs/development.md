# Developing HamNetProgrammer

The [front page](../README.md) covers what the app does. This is for anyone building it, checking how
it works, or adding a radio.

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
the GNU General Public License v3.0 (see [LICENSE](../LICENSE)) - the source stays public.

If you're extending support to another AnyTone model or just want the byte-level detail, see
[memory-map.md](memory-map.md) - the region addresses, shared-erase-block hazards, and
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

## How the AT-D878UV write works

Everything is sent in one session, then read back and compared (`AnyToneD878OnePassPlan`). Any block
that doesn't match is sent again on its own. If that fails, the app offers the older method, which
writes and checks one section at a time.

Both restores work the same way (`OnePassRestore`): only the flash blocks that differ from the backup
are sent, in one session where they fit, and then checked. The radio's call-routing table isn't in the
backups, so it is rebuilt from the backup's talkgroup list. Try changes without a radio first, using the
CLI's `simulate-fast-write`, `simulate-restore`, `simulate-restore-memory`, `simulate-sync` and `simulate-boot-picture`.

GPS Mode, APRS Sending Text and GPS Template Text are saved but not written to the radio, because
their addresses haven't been confirmed.

## Roadmap

1. ~~Serial handshake proof of concept (read-only)~~
2. ~~Full memory read of a real radio -> dump to SQLite as a known-good baseline~~
3. ~~SQLite schema + domain model~~
4. ~~Binary encoder (SQLite model -> D878UV memory image)~~
5. ~~Write path to real hardware~~
6. ~~WinUI3 front end~~
7. ~~Digital Contacts (shared talkgroup backend)~~
8. Remaining CPS-parity settings categories (Digital/VOX, Key Func/Hot Key)
9. Real read/write support for a second radio family (MD-380-family codeplug decode, building on
   the proven DFU transport)
