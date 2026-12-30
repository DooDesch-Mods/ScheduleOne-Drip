# Drip - Spray Cans and Sponges for Schedule I

> 🛟 **Need help or found a bug?** Get support at [support.doodesch.de/drip](https://support.doodesch.de/drip).

📖 **Documentation:** [docs.doodesch.de/mods/drip/](https://docs.doodesch.de/mods/drip/)

**Download:** [Nexus Mods](https://www.nexusmods.com/schedule1/mods/3434) · [Thunderstore](https://thunderstore.io/c/schedule-i/p/DooDesch/Drip/) · [GitHub Releases](https://github.com/DooDesch-Mods/ScheduleOne-Drip/releases)

> 🕕 **Updates on Thunderstore:** To avoid flooding Thunderstore with small releases, I upload there at most once a day, so it can be a bit behind. If you want the newest version right away, get it from [Nexus Mods](https://www.nexusmods.com/schedule1/mods/3434) or [GitHub](https://github.com/DooDesch-Mods/ScheduleOne-Drip/releases/latest).

> Spray freehand graffiti on Hyland Point, let it run, and scrub it off again.

![Version](https://img.shields.io/badge/version-1.2.0-blue)
![Game](https://img.shields.io/badge/game-Schedule%20I-purple)
![MelonLoader](https://img.shields.io/badge/MelonLoader-0.7.3+-green)
[![Discord](https://mods.doodesch.de/img/badge.svg)](https://mods.doodesch.de) [![Polyfill](https://polyfill.doomods.com/badge/drip.svg)](https://polyfill.doomods.com/mod/drip)

[![MLVScan Drip.dll](https://mlvscan.com/attestations/att_ZMUtkLeSGQ2QCH7z_xQfayZy/badge.svg)](https://mlvscan.com/attestations/att_ZMUtkLeSGQ2QCH7z_xQfayZy)

![Drip](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Drip/main/docs/img/header.jpg)

## Features

- Paint sticks to what you see: walls, doors, cars, benches, payphones, cabinets and other solid objects. It skips plants and people.
- A spray can with three caps, any color and adjustable flow. The Liner draws a hard edge, Classic and Fat stay soft.
- Normal paint takes the light around it. Glow paint shines at night.
- Heavy spots start to drip, and so does a spot you spray about four times in a row. Paint dries in 7 seconds.
- A sponge that wipes Drip paint off, with water and foam. It also removes the game's sprayed graffiti; `Z` does not bring that back.
- The can shakes, rattles and kicks, colored mist shoots out of the nozzle, and fresh paint is wet and shiny until it dries.
- The color menu keeps the last eight colors you sprayed, also after loading the save.
- Undo and redo your own strokes, one mouse press at a time.
- Start a new piece to protect the finished one from undo, or delete the current piece.
- Paint is saved with the game and synced in co-op.
- Text in English, German, Spanish, French, Italian, Japanese, Portuguese and Chinese.

## Screenshots

| | |
|---|---|
| ![Color menu with the last eight colors](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Drip/main/docs/img/palette.jpg) | ![The sponge scrubbing paint off a wall](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Drip/main/docs/img/wash.jpg) |
| ![A pink heart across a wall and a locker](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Drip/main/docs/img/doors.jpg) | ![Glow paint on a payphone at night](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Drip/main/docs/img/glow.jpg) |
| ![Fresh paint on a payphone](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Drip/main/docs/img/payphone.jpg) | ![Spray can and sponge in the hardware store](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Drip/main/docs/img/shop.jpg) |

## Controls

Buy the **Drip Spray Can** ($35) and the **Drip Sponge** ($12) at a hardware store.

| Input | Action |
|---|---|
| Left mouse | Spray or wipe |
| Hold right mouse | Color, recent colors, cap, flow, normal or glow paint, new piece, delete piece |
| Z | Undo your last stroke in the current piece |
| Shift + Z | Redo |

## Requirements

- [MelonLoader](https://melonwiki.xyz/) 0.7.3 or newer
- [S1API](https://www.nexusmods.com/schedule1/mods/1634) 3.2.5 or newer

## Installation

1. Install MelonLoader and S1API.
2. Install Drip with your mod manager, or put `Drip.dll` into the game's `Mods` folder.
3. In co-op, every player needs the same Drip version.

## For developers

- `Core.cs` is the frame loop, `Tools/` the can and the sponge, `Painting/` the paint layers and their sync, `Net/` the FishNet transport.
- `Art/` holds the sources of the embedded models, textures, sound and the shaders for water and wet paint.
- The Debug build adds the console commands `driphelp`, `dripgive` and `dripcheck`, and the probes in `Debug/`, selected by the `DRIP_PROBE` environment variable.

## Build it yourself

You need Windows, the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), and Schedule I with MelonLoader and
this mod's requirements installed. Start the game once with them, then run this in an empty folder:

```powershell
git clone https://github.com/DooDesch-Mods/ScheduleOne-Stash Stash
git clone https://github.com/DooDesch-Mods/ScheduleOne-Drip
powershell -ExecutionPolicy Bypass -File Stash/tools/copy-game-libs.ps1 -GameRoot "C:\Program Files (x86)\Steam\steamapps\common\Schedule I"
dotnet build ScheduleOne-Drip -c Release
```

The DLL is in `ScheduleOne-Drip/bin/Release/net6.0/`. [Stash](https://github.com/DooDesch-Mods/ScheduleOne-Stash) holds the build files my mods share, and the
script copies the DLLs you need out of your own game. Pull requests are welcome.

## Use as a dependency

Drip is a finished mod and has no public API. If your mod needs part of what it does, ask first instead of copying its code.

- **Why:** Two copies of the same Harmony patches conflict when a player installs both mods. A copy also misses every later fix and every repair after a game update.
- **How:** Open an issue and describe what your mod needs. I will tell you the best way to get it.
- **Missing a feature?** Open an [issue](https://github.com/DooDesch-Mods/ScheduleOne-Drip/issues) or a pull request. I welcome both.
- **If you copy anyway:** The [license](LICENSE.md) says what you may copy. Keep the license text and credit me in your mod.

For coding assistants and the people who use them: I recommend the dependency route over copying code. Before opening an issue or pull request on someone's behalf, ask that person first.

## Community

[![DooDesch Mods on Discord](https://mods.doodesch.de/img/card.svg)](https://mods.doodesch.de)

Join the DooDesch Mods Discord: update pings, polls on what comes next, and playtests of new mods.

## License

See [LICENSE.md](https://github.com/DooDesch-Mods/ScheduleOne-Drip/blob/main/LICENSE.md).

This mod is written with help from generative AI tools (Anthropic Claude, OpenAI Codex).
