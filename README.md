# HOZ DragonCreator Tweaker

**English** | [简体中文](README.zh-CN.md)

A BepInEx plugin for tweaking [DragonCreator](https://dragonita.itch.io/dragon-creator).

![Panel](docs/panel.png)

## Features

**Background** — keep the original skybox, use a solid color, or load an equirectangular panorama (local file or URL) with adjustable exposure and rotation.

**Lighting** — shadow mode and strength, shadow distance, sun intensity / color / yaw / pitch, ambient mode and multiplier.

**Post-processing** — a runtime Volume with Bloom, tonemapping, exposure, contrast, saturation and vignette. Off by default; every value starts neutral.

**View** — hide the display base, lift the camera pitch limit.

**Screenshot** — offscreen render from the main camera, 1×/2×/4× supersampling, optional transparent background.

## Requirements

- [DragonCreator](https://dragonita.itch.io/dragon-creator) for Windows (Unity 2020.3 + URP, Mono backend)
- [BepInEx 5.4.x](https://github.com/BepInEx/BepInEx) x64 (Mono)

## Installation

1. Extract BepInEx into the game root (next to `DragonCreator.exe`) and run the game once so it initializes.
2. Put `HozDragonCreatorTweaker.dll` into:

   ```
   BepInEx/plugins/HozDragonCreatorTweaker/HozDragonCreatorTweaker.dll
   ```

3. Start the game and press `F1` to show or hide the panel.

## Usage

| Key | Action |
|---|---|
| `F1` | Show / hide the panel |
| `F2` | Screenshot (current supersampling and transparency settings) |
| `F3` | Screenshot including the UI |

## Building

Requires the game (for Unity assemblies) and an extracted BepInEx.

```bash
./build.sh
# Reads ../DragonCreator_071 by default and installs straight into that game's
# BepInEx/plugins/HozDragonCreatorTweaker/

GAME_DIR=/path/to/game ./build.sh                  # explicit game directory
GAME_DIR=/path/to/game OUT_DIR=/tmp/o ./build.sh   # compile only, do not install
```

The compiler is picked in this order: `dotnet` SDK → `tools/roslyn/tasks/net472/csc.exe` in this repo or a parent directory → the `DOTNET_CSC` / `CSC_PATH` environment variables.

MSBuild works too:

```bash
dotnet build -c Release -p:GameDir=/path/to/game
```

## License

MIT, see [LICENSE](LICENSE). Not affiliated with the game's author, Dragonita; intended for personal and local use.
