# Social Club Overlay

This repository builds two variants from the same C# WinForms UI source:

- **Development harness**: a normal resizable window with a simulated game scene behind the overlay.
- **Launcher companion**: no fake scene; starts hidden over a selected game window, dims it, and toggles with Insert.

See [`docs/ai-notes/README.md`](docs/ai-notes/README.md) for the editable UI map, integration notes, and feature-specific guides.

## Build

From this directory on Windows with the .NET 8 SDK, Rust/Cargo with the `x86_64-pc-windows-msvc` and `i686-pc-windows-msvc` targets, and the Visual Studio C++ build tools:

```powershell
dotnet publish .\SocialClubOverlay.csproj -c Release -r win-x64 --self-contained true -p:UseTestHarness=true -o ..\..\outputs\SocialClubOverlay-Dev
dotnet publish .\SocialClubOverlay.csproj -c Release -r win-x64 --self-contained true -p:UseTestHarness=false -o ..\..\outputs\SocialClubOverlay-Launcher
```

The launcher starts the companion next to the game and supplies the game's process ID and ID. Example:

```powershell
Start-Process .\SocialClubOverlay.exe -ArgumentList '--game IV --pid 1234'
```

The launcher build's content folders (`Games`, `Mods`, `Avatars`, fonts, and logos) must stay beside the EXE. Per-game mod folders are `Mods/<ID>/`; files there enable the corresponding Game Settings page. Per-user profile settings and custom avatars are kept in `%LOCALAPPDATA%\ViceStar\SocialClubOverlay`, shared across titles and build variants.

## Project notes

- Main UI and integration code: `Program.cs`.
- Per-title Home config and images: `Games/<ID>/`.
- Built-in avatar images: `Avatars/<category>/`.
- Per-game mod content: `Mods/<ID>/`.
- Accomplishments data: `portwatch-status.json`.
- Monitor UI: `MONITOR` navbar page. Its metrics backend is `MonitorSource/sysmon.rs`; the native game hook supplies the presented-frame counter used for FPS and frame time.
- Future AI maintenance notes: `docs/ai-notes/`.
