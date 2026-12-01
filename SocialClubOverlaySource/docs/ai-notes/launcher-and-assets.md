# Launcher integration and content deployment

## Build variants

The single project selects its build flavor with `UseTestHarness`:

- `true` (default) defines `TEST_HARNESS`; `DrawTestGame` draws the fake game scene so UI work can be previewed.
- `false` compiles without the fake scene and enables the borderless launcher companion behavior.

Build both from the project folder:

```powershell
dotnet publish .\SocialClubOverlay.csproj -c Release -r win-x64 --self-contained true -p:UseTestHarness=true -o <output-folder>\Dev
dotnet publish .\SocialClubOverlay.csproj -c Release -r win-x64 --self-contained true -p:UseTestHarness=false -o <output-folder>\Launcher
```

Keep `Games`, `Avatars`, `social-club-logo.png`, `pencil-icon.png`, `Boheld-Five.ttf`, and the documentation folder beside the launcher EXE. The project file copies these assets on publish. Do not put per-game content in the profile file.

## Start from a game launcher

Start the overlay companion after launching the game and pass the game's process ID:

```csharp
Process game = Process.Start(gamePath)!;
Process.Start(new ProcessStartInfo(overlayPath, $"--game IV --pid {game.Id}") { UseShellExecute = false });
```

Replace `IV` with one of `GTAVI`, `RDR2`, `GTA-DE-III`, `GTA-DE-SA`, `GTA-DE-VICE`, `V`, or `IV`. The process ID selects the game window rectangle; the ID selects `Games/<ID>/home.json`. Insert toggles the companion. The overlay closes when the target process exits.

The launcher companion is an external topmost window, not a DLL injected into GTA. This keeps the UI, content, and saved profile independent of each game. Borderless/windowed presentation is the expected mode; exclusive fullscreen and games that block topmost companion windows need a game-specific integration layer.

Rockstar's internal Social Club implementation is proprietary; this project does not assume or reproduce its private architecture. The companion-process design here is our own integration point and can be replaced later if the host launcher adopts a different rendering API.

## Game selection for an already-running companion

The existing message hook accepts `WM_COPYDATA` with `dwData = 0x802A` and a UTF-16 game ID. It updates `currentGame` and redraws. This is useful if the launcher reuses one companion process.

## Where data is stored

- Read-only shipped content: next to the EXE (`Games`, built-in `Avatars`, fonts, logos).
- Shared user profile and custom avatars: `%LOCALAPPDATA%\ViceStar\SocialClubOverlay`.
- Logs: `Save Logs` opens a file picker; the user chooses the `.txt` destination.

This separate user-data location allows installs in protected directories and keeps the profile picture/name shared across GTA and RDR titles.
