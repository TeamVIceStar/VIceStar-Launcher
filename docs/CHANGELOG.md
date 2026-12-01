# Changelog

## 1.1.0 — 2026-11-28

- Migrated Discord Rich Presence to Discord Social SDK, with per-game activity names, uploaded cover art, the ViceStar badge, and existing activity buttons.
- Added GrandTheftAutoVI.exe to the monitored game processes and logged process transitions so GTA VI switches from browsing to in-game activity.
- Bundled the SDK runtime and its license notices so launcher users do not install a separate SDK.
- Kept presence updates tied to detected game processes and clear them when the launcher shuts down or the setting is disabled.

## 1.0.9 — 2026-11-26

- Added launcher-wide language selection with 13 language options, English as the default, and a saved language preference.
- Removed the standalone Library settings page; per-game manifest controls are opened from each SecuroServ game row.
- Updated legal document branding and contact details for ViceStar.

## 1.0.8 — 2026-11-26

- Added a per-game wrench in SecuroServ that opens manifest controls for update locking, SteamDB GID rollback, and package repair.

## 1.0.7 — 2026-11-26

- The successful OAuth callback now removes its one-time code from the address bar and asks the browser to close the tab.

## 1.0.6 — 2026-11-26

- Removed hover tooltips from the SecuroServ action icons while keeping accessible names for assistive technology.

## 1.0.5 — 2026-11-26

- Matched the SecuroServ settings content width and padding to the Installed page and added its white-to-orange slim scrollbar.
- Changed the primary action in confirmation dialogs to Rockstar orange.

## 1.0.4 — 2026-11-26

- Added a ViceStar-managed game list to Settings > SecuroServ with styled uninstall confirmations, library refresh, update controls, and repair-all actions.
- Limited library management to Lua packages marked by ViceStar sidecar files; uninstall removes only the manifests tracked for that package and preserves manifests shared by other ViceStar packages.
- Removed the speculative local 25/day counter. The launcher now shows the signed-in account without a quota until LuaTools exposes a server-side usage endpoint.
- Updated the localhost OAuth completion page to the latest ViceStar styling.

## 1.0.3 — 2026-11-26

- Moved Discord OAuth into Settings > SecuroServ beside the Steam folder setting.
- Replaced manual token entry with browser sign-in, a localhost PKCE callback, DPAPI session storage, and automatic refresh.
- Added anonymous free-pack attempts with inline status instead of dialogs.
- Removed the separate LuaTools settings page and the old token prompt.

## 1.0.2 — 2026-11-26

- Added the ViceStarBridge native project and packaged x64 runtime DLL to the solution.
- Wired the Inject Steam action to recheck local installation state, request a LuaTools session token, and call ViceStar for the mapped app ID.
- Added per-edition GTA Trilogy chooser behavior and LuaTools IDs for III, Vice City, and San Andreas.
- Added install progress and error feedback; the button refreshes to Play Now after a local game install is detected.

## 1.0.1 — 2026-11-25

- Updated the Settings workspace colors.
- Added a version label beside the launcher logo and made the logo return to Games.
- Added the SecuroServ settings page with a saved Steam-folder selection.
- Added an uninstall control placeholder; it does not remove files until supported uninstall behavior is defined.
- Retained the launcher’s existing installed-game detection and Play Now behavior.

## 1.0.0

- Initial tracked release version for this launcher project.
