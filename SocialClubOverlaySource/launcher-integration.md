# Launcher integration

ViceStar packages the self-contained launcher companion beside its own executable and starts it when a supported game process is detected. The launcher supplies the game's process ID and ID:

```csharp
Process game = Process.Start(gamePath)!;
Process.Start(new ProcessStartInfo(overlayPath, $"--game GTA-DE-SA --pid {game.Id}")
{
    UseShellExecute = false
});
```

Supported game IDs: `GTAVI`, `RDR2`, `GTA-DE-III`, `GTA-DE-SA`, `GTA-DE-VICE`, `V`, and `IV`. The companion follows the target process's client rectangle, starts hidden, and uses Insert to open/close. It exits when the game process ends.

Per-game Mods page availability and empty-state text are configured in `GameProfiles/<ID>.json`; this keeps title-specific options data-driven rather than duplicating the page UI. The launcher and companion share `profile.json`, including a UTC avatar update timestamp, so a newer selection from either app synchronizes to the other.

Keep `Games/`, built-in `Avatars/`, fonts, and image assets beside the EXE. The shared profile and custom-avatar ring are stored in `%LOCALAPPDATA%\ViceStar\SocialClubOverlay`, so the same profile is used for every title.

For an already-running companion, send `WM_COPYDATA` with `dwData = 0x802A` and the UTF-16 game ID. This changes the Home content without restarting the overlay.

This is a separate companion process, not a DLL injected into the game. It is intended for borderless/windowed games; exclusive fullscreen may require a game-specific graphics integration.
