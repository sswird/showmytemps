# ShowMyTemps

A lightweight always-on-top hardware overlay for Windows: CPU / GPU / disk temperatures, usage, clocks, RAM, network and in-game FPS (with 1% low), built to stay out of the way of your frame rate.

## Download

Grab `ShowMyTemps.exe` from the [Releases](https://github.com/sswird/showmytemps/releases) page. It's a single self-contained file — no install, no .NET runtime needed. It asks for administrator rights because reading hardware sensors requires it.

## Features

- 20 ready-made overlay designs (classic panel, glass cards, in-game text, gauges, rings, neon bars, LCD digits, terminal, big numbers, and more) plus a fully custom layout
- Live preview while you tweak colors, fonts, spacing, effects and position
- FPS, frame time and 1% low from DirectX 9–12 games
- Hides animations while a game is in the foreground, runs at low priority
- English and Turkish
- First-run setup that asks how you want it to look

## Build

Requires the .NET 10 SDK.

```
dotnet build -c Release
publish.cmd
```

`publish.cmd` produces the single-file `dist\ShowMyTemps.exe`.

## Credits

Sensor reading by [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), FPS via [TraceEvent](https://github.com/microsoft/perfview). See `THIRD-PARTY-NOTICES.txt`.
