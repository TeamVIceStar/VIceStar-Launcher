# AI maintenance notes

Read this index before changing the overlay. All UI code currently lives in `Program.cs`; the JSON and asset files next to it are the intended editing surface for content.

| File | Use it for |
|---|---|
| [launcher-and-assets.md](launcher-and-assets.md) | Dev and launcher builds, game selection, shared files, limitations |
| [home-pages.md](home-pages.md) | Game backgrounds, logos, stories, and per-title folders |
| [profile-and-avatars.md](profile-and-avatars.md) | Name, status, profile persistence, avatar categories, custom avatar ring |
| [discord-rich-presence.md](discord-rich-presence.md) | Current toggle and steps to implement Discord RPC |
| [network-information.md](network-information.md) | Current WIP page and future lobby data integration |
| [game-settings-and-mods.md](game-settings-and-mods.md) | Setting names, enable/disable state, and safe mod adapters |
| [navbar-pages.md](navbar-pages.md) | Home, Accomplishments, Mods, and Logs routing |
| [accomplishments-portwatch.md](accomplishments-portwatch.md) | PortWatch source, local data file, and Accomplishments UI |

## Current state

- The harness uses the same UI drawing code as the launcher build and adds only a simulated game scene.
- The launcher build is a companion window that follows a game window by process ID. It is not injected into the game process.
- Insert opens/closes the overlay globally. Opening animates the navbar first and slides the active content down underneath it.
- Profile and custom-avatar data live in `%LOCALAPPDATA%\ViceStar\SocialClubOverlay`; this is shared across games.
- Discord RPC, online lobby support, and actual mod execution are UI placeholders until a corresponding service or mod adapter is implemented.
