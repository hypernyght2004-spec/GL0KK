## Community
Questions, help, benchmarks and news: [![Discord](https://img.shields.io/badge/Discord-Join-5865F2?logo=discord&logoColor=white)](https://discord.gg/NxTvFBydUS)

**Discord:** https://discord.gg/NxTvFBydUS

# GL0KK

GL0KK is a Windows launcher for **foxhound**, the layer that runs your own copy of the game's Xbox Series version on a PC.
It sets up the game folder, the graphics options and the controls, starts the game, and writes a short report after each session.

> **Game files are not included.** You need your own copy of the game: the Xbox Series version foxhound supports.

## Download

Get the newest version from **[Releases](../../releases/latest)**: `GL0KK-foxhound.zip`.
From GL0KK 1.1 on, GL0KK finds new versions itself: the button at the top right of the home page says **Update** when there is one.
Every update is checked before it is installed: the owner's signature, the size and the checksum.

## What you need

- Windows 11 or 10 (64-bit), a CPU with AVX2, an SSD
- 32 GB of RAM or more; let Windows manage the page file (the default)
- a graphics card with 12 GB or more. Best: AMD Radeon RX 9000 (FSR 4) or NVIDIA GeForce RTX (DLSS)
- your own copy of the game, in the supported Xbox Series version

## Install

1. Unpack the folder `GL0KK-foxhound` from the ZIP anywhere, e.g. to `C:\Games`.
   Keep everything together: `GL0KK.exe`, `victory.exe` and the folder `fidelityfx`.
2. Start `GL0KK.exe`. On the first start, pick the game's folder (the one with its `.exe`).
3. Press **PLAY**. On the very first start the shaders are translated: a few minutes, once (and once after each update).

The file `READ ME.txt` in the ZIP has everything else: the keys, the graphics settings and what is new in each version.

## Tips

- **Free RAM = less stutter.** The game itself needs about 20 GB. Close your browser and other big programs while playing; GL0KK offers to do that before PLAY when RAM is short.
- **Graphics → "1080p"** needs about 2 GB less RAM and is lighter on the graphics card.
- Programs with hardware acceleration (browser, Discord, recording software) also take video memory.

## Known issues

- **AMD Radeon RX 6000 (RDNA 2):** on one tester's RX 6800 the graphics driver resets while the save loads into the world. It always happens at the same spot.
  It does not happen with `VICTORY_RELAY=0` (System → More switches), but that setting is slow. A proper fix is being worked on.
- Some flickering of foliage and single frames is still being worked on.

## Reporting a problem

After a session GL0KK writes a report (`bericht-….txt`). If the game crashed, please also send the log of that session, zipped:
`C:\Users\<you>\AppData\Local\foxhound\logs\foxhound-….log`.
Both contain your PC's hardware and Windows version, and no files of yours.

## Source code and license

GL0KK and foxhound are free software under the **GNU General Public License v3.0 or later** (see [LICENSE](LICENSE)).
The complete source of the programs in each release is attached to it as `GL0KK-<version>-source.zip`:
`victory.exe` (Rust) and `GL0KK.exe` (C#), with the build commands in `SOURCE.txt`.
The FidelityFX DLLs are AMD's own files (AMD FidelityFX SDK, MIT license). NVIDIA's Streamline SDK for DLSS is never shipped: GL0KK downloads it from NVIDIA on request, and NVIDIA's license applies to it.

## Credits

GL0KK is built on **foxhound / VIctory**. It includes fixes and ideas from other versions of the same emulator: VIctory-MA, VIctory-NVIDIA, VIctory-xmem and mandy/leonida. Each is named where it is used in the code and in `READ ME.txt`.

This project is not affiliated with the makers of the game, with Microsoft, AMD or NVIDIA.
