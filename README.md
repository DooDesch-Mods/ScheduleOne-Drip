# Drip - Spray Cans and Sponges for Schedule I

> 🛟 **Need help or found a bug?** Get support at [support.doodesch.de/drip](https://support.doodesch.de/drip).

> Spray freehand graffiti on Hyland Point, let it run, and scrub it off again.

## Features

- A spray can with three caps (Liner, Classic, Fat), any color and adjustable flow.
- Heavy spots start to drip.
- A sponge that wipes Drip paint off, with water and foam.
- Undo and redo your own strokes.
- Paint is saved with the game and synced in co-op.
- Text in English, German, Spanish, French, Italian, Japanese, Portuguese and Chinese.

## Controls

Buy the **Drip Spray Can** ($35) and the **Drip Sponge** ($12) at a hardware store.

| Input | Action |
|---|---|
| Left mouse | Spray or wipe |
| Hold right mouse | Color, cap and flow |
| Z | Undo |
| Shift + Z | Redo |

## Requirements

- [MelonLoader](https://melonwiki.xyz/) 0.7.3 or newer
- [S1API](https://www.nexusmods.com/schedule1/mods/1634) 3.2.5 or newer

## Installation

1. Install MelonLoader and S1API.
2. Put `Drip.dll` into the game's `Mods` folder.

In co-op, every player needs Drip.

## For developers

- `Core.cs` is the frame loop, `Tools/` the can and the sponge, `Painting/` the paint layers and their sync, `Net/` the FishNet transport.
- `Art/` holds the sources of the embedded models, textures, sound and the water shader.
- The Debug build adds the console commands `driphelp` and `dripgive`, and the probes in `Debug/`, selected by the `DRIP_PROBE` environment variable.

## License

See [LICENSE.md](LICENSE.md).

This mod is written with help from generative AI tools (Anthropic Claude, OpenAI Codex).
