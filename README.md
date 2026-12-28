# HamNetProgrammer

**Set up your DMR radio without fighting the software.**

A free Windows app for the **AnyTone AT-D878UVII**. Manage your channels, zones and talkgroups in one
place on your own PC, then write them to the radio in about a minute and a half.

### [Download the latest version](https://github.com/g0fqb/hamnetprogrammer/releases/latest)

For 64-bit Windows 10 or 11. See [how to install it](#install).

![Zones](docs/zones.png)

## What it does

- **Knows which network you're on.** Tell it a hotspot is on Brandmeister, FreeDMR or TGIF, and it
  offers that network's talkgroups and marks channels that won't work there.
- **Helps you pick channels that work.** When you add a channel to a zone, it shows the ones that suit
  that hotspot or repeater. If you want a talkgroup from another zone, it makes a copy with the right
  frequency and colour code.
- **Add UK repeaters near you.** Type your locator and a distance, tick the FM and DMR repeaters you want,
  and they go in with the right shift, access tone or colour code.
- **Checks every write.** It reads everything back from the radio to make sure it arrived.
- **Backs up first, every time.** Each write starts with a full backup of the radio, so you can put it
  back as it was.
- **Shows who's calling.** Sends the worldwide callsign list, so the radio shows names instead of numbers.
- **Your own start-up picture.** Choose any picture, see how it will look, and send it to the radio.
- **Matches your zones.** Add a talkgroup to one hotspot's zone and it offers to add it to the others.
- **Up-to-date talkgroups.** Search the lists the networks publish, instead of typing numbers in.
- **Keeps your lists in step.** Scan, group and roaming lists can follow your zones automatically.
- **Checks your codeplug** for common mistakes, such as channels with no talkgroup.

![Adding a channel](docs/add-channel.png)

## Before you write to a radio

Writing has been proven on one AT-D878UVII. Yours may have different firmware, so:

- Keep a copy of your codeplug from the software you use now.
- Press **Read Codeplug from Radio** first, so the app starts from what you already have.
- Don't unplug the radio or switch it off during a write. It will restart by itself about twice.
- To undo a write, use **Restore Previous Codeplug**. To put a whole backup back, use
  **Restore Radio Memory**. Both take about a minute and a half and check the result.

The app comes with no warranty. You use it at your own risk.

## Install

1. Download `HamNetProgrammer-Setup` from the
   [latest release](https://github.com/g0fqb/hamnetprogrammer/releases/latest).
2. Run it. It doesn't need administrator rights.
3. Windows may say it doesn't recognise the app, because it isn't signed. Choose **More info**, then
   **Run anyway**.

You need 64-bit Windows 10 or 11, and the radio's USB cable.

## What goes over the internet

Your codeplug stays on your PC. The app uses:

- **This project's own server** for the talkgroup lists. It collects them from Brandmeister, FreeDMR and
  TGIF, so the app always has one place to ask. If the server is down, the app goes to the networks
  directly. The server also looks up callsigns and DMR IDs, and tells the app when there is a new version.
- **radioid.net** for the worldwide callsign list.
- **ukrepeater.net** for UK repeaters, in Add Repeaters on the Zones page and on the RT-950 Pro page.
- **Ofcom's public licence register** for local business radio, with Get Local Business List on the Scanner page.
  It is about 54 MB, only the entries near you are kept, and your location stays on your PC.

If you press **Send Diagnostic Report** or **Contribute Memory Sample**, the file goes through the server
to the author by email, and it includes a copy of what was in your radio.

**Airband and other scanner lists aren't included.** You can import your own, such as the lists UKAFG
provides, on the Scanner and RT-950 Pro pages. For military frequencies, go to
[ukafg.co.uk/live-mil](https://ukafg.co.uk/live-mil/), switch to Downloads, press Export and choose CSV File or Excel File. They stay on your PC, so import a newer one when you
want to update them.

## Other radios

The app is built for the AT-D878UVII (Mark II), and that's the only radio it writes a DMR codeplug to.

It **won't write to other AnyTone models** (the original AT-D878UV, AT-D868UV, AT-D578UV and AT-D890UV),
because they store some things differently and haven't been tested. If you have one, you can send in a
read-only sample to help add support.

It also has pages for a few other radios. Tick the ones you own under **My radios** in Settings:

- **Uniden BC125AT / UBC125XLT scanner:** read and write its channel memories. **Suggest for Me** fills it with
  nearby airfields, military aircraft and local businesses from the lists you import.
- **TYT MD-380 / MD-390:** import a codeplug from the radio. No writing.
- **ATS-Mini receiver**, with H.J. Berndt's firmware only: read and write its memories.
- **Radtel RT-950 Pro**, with Ferrite firmware only: make a file for Ferrite Console to load.

## Help and problems

Use **Send Diagnostic Report** in the app if a write goes wrong, or email admin@hamsoft.co.uk.

## Credits

AnyTone doesn't publish how the AT-D878UVII stores its settings. This app builds on work by:

- [qdmr](https://github.com/hmatuschek/qdmr) by Hannes Matuschek
- [anytone-flash-tools](https://github.com/reald/anytone-flash-tools) by reald
- [dmrconfig](https://github.com/OpenRTX/dmrconfig), for the MD-380 layout

Talkgroup lists come from Brandmeister, FreeDMR and TGIF, and callsigns from
[radioid.net](https://radioid.net). None of them, nor AnyTone, is connected with this project.

Written with [Claude](https://claude.com/claude-code), directed and tested on real radios by G0FQB.

## Licence

Free software under the [GNU General Public License v3](LICENSE). You can use, change and share it, as
long as you share the source of any version you pass on.

To build it or add a radio, see [docs/development.md](docs/development.md) and the
[memory map](docs/memory-map.md).
