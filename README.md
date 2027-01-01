# ShowMyTemps

A small always-on-top hardware overlay for Windows: CPU, GPU and disk temperatures, usage, clocks, memory, network and in-game FPS.

## Download

Get `ShowMyTemps.exe` from [Releases](https://github.com/sswird/showmytemps/releases). One small file, no installation. It needs the free [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0); if it is missing, Windows offers the download link when you start the app. It asks for administrator rights because Windows only allows reading CPU temperature and FPS that way.

## What it does

- 31 overlay designs, from the classic benchmark-video look and a plain panel to a car dashboard, pocket LCD, shop receipt, bedside monitor, metro map, fighter HUD, sticky note, glow tubes, 8-bit and full sentences
- Opens like a car: the needles sweep, then settle on your real temperatures
- Every design remembers its own colors, font, opacity and shape; color themes change it all at once
- Drag parts and values into any order, rename them, give each its own color, and watch the result live over a scene
- FPS, 1% low and frame time in DirectX 9–12 games (Vulkan and OpenGL report none), without touching the game
- Overview of your hardware with graphs, plus a searchable list of every sensor
- Warning when something gets too hot
- Follows the Windows theme and accent color; English and Turkish

Shortcuts (can be changed): `Ctrl+Shift+F9` show/hide, `Ctrl+Shift+F10` allow dragging, `Ctrl+Shift+F8` next design.

## Build

Needs the .NET 10 SDK.

```
publish.cmd                          single-file dist\ShowMyTemps.exe
dotnet run --project Tests           self-check
dotnet run --project Tests sensors   print a real reading
```

The first version is kept under the `v1` tag.
