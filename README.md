# Overseer

An in-raid overlay and trainer for [SPT](https://sp-tarkov.com/), the offline single-player version of
Escape from Tarkov. It is built for SPT 5 and the IL2CPP client.

**Offline only.** Do not use this with the live game. It does nothing to hide from anti-cheat, and you
would be banned.

![Overlay](docs/overlay.png)
![Menu](docs/menu.png)

*Both pictures come from the preview tool with made-up data, not from a raid.*

## Features

| Page | What it has |
|---|---|
| Players | Boxes, skeletons, health bars, names, weapons and distance. Targets change colour when you have a clear line of sight. Arrows point to targets outside your view. |
| Loot | Loose items, containers and corpses with rouble values, a minimum value filter, and a search list that always shows matches. |
| World | Extraction points with their status, grenade warnings, radar, clear weather, door unlocking. |
| Combat | Aim lock with bullet redirection, no recoil, no sway, unlimited ammo, no malfunctions, crosshair. |
| Self | God mode, no fall damage, stamina, hunger and thirst, invisible to bots, fly, night and thermal vision, no visor, no flash. |

## Install

1. Start the game once with SPT, then close it.
2. Put `Overseer.dll` in `BepInEx/plugins/Overseer/`.
3. Start the game and press **Insert**.

Settings are saved in `BepInEx/config/com.overseer.spt.cfg` when you close the menu.

## Building

You need the .NET 10 SDK and an SPT install that has been started once, because the game's own
assemblies are referenced from it. None of them are in this repository.

Create `LocalPaths.props` next to `Overseer.csproj`:

```xml
<Project><PropertyGroup><GameDir>C:\path\to\your\SPT</GameDir></PropertyGroup></Project>
```

Then build, and copy the result into the game:

```
dotnet build Overseer.csproj -c Release -p:Deploy=true
```

To see interface changes without starting the game, render them to PNG files:

```
dotnet run -c Release --project tools/Preview -- previews
```

## How it stays light

- The whole overlay, text and menu included, is one mesh, one texture and one draw call.
- Vertices are written straight into the memory Unity reads.
- World-to-screen projection is done in the plugin, so a point costs no engine call beyond reading its position.
- Loot is scanned a few objects per frame. Health, weapons and line of sight refresh on staggered timers.
- Game methods are hooked only when a feature that needs them is first switched on.

The menu's sidebar shows what the overlay costs per frame on your machine.

## Known limits

- Boxes do not line up inside magnified scopes, which use a second camera.
- Loot values are the base prices in the game's item data, not flea market prices.

## Credits

Inspired by [EscapeFromTarkov-Trainer](https://github.com/sailro/EscapeFromTarkov-Trainer) by Sebastien
Lebreton (MIT), which was discontinued when the game moved to IL2CPP. Overseer is a new codebase, but
that project showed which parts of the game several features need to touch.
