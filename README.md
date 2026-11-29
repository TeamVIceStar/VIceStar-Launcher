> [!WARNING]
> **This repository is currently being actively updated.** Right now you're looking at the bones and a working UI — many backend features are still being built while the **VAGE engine** is being developed in the background. Once the backend engine is fully operational and stable, we will push more frequent updates and unlock server-side features. After that, we plan to move toward a dedicated website with a newer public build. Thank you for your patience — this is early access, not a finished product.

---

<div align="center">

![ViceStar Launcher preview](https://github.com/rohanharikr/RockstarGamesLauncher/assets/12775813/70d57f4a-8853-48ce-a6dc-18a634379174)

# ViceStar Launcher

**Your Rockstar Games collection. One place. No headaches.**

[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](https://www.gnu.org/licenses/gpl-3.0)
[![Platform](https://img.shields.io/badge/Platform-Windows%2011-lightgrey)](https://www.microsoft.com/windows)
[![.NET](https://img.shields.io/badge/.NET-8.0%20WPF-purple)](https://dotnet.microsoft.com/)
[![Version](https://img.shields.io/badge/Version-1.1.0-green)](./CHANGELOG.md)
[![Status](https://img.shields.io/badge/Status-Early%20Access-orange)](https://github.com)

*An independent, community-built game launcher for Rockstar Games titles — built first around compatibility with the various ports of Grand Theft Auto VI.*

</div>

---

## What Is ViceStar?

If you've ever used **Steam**, **Epic Games Launcher**, or the official **Rockstar Games Launcher**, you already understand the concept: a single desktop application that acts as your personal hub for a collection of games. It knows where your games are installed, keeps things updated, lets you launch titles with a single click, and wraps the whole experience in a polished interface that feels like it belongs alongside the games it serves.

**ViceStar Launcher** is that — built specifically for Rockstar Games titles, and designed from day one around the reality of how players on PC actually run these games today.

The official Rockstar Games Launcher (released October 2, 2019) brought cloud saves, automatic library updates, and a news feed directly into one place for PC players — across digital and disc-based titles, including purchases from other digital storefronts. ViceStar takes that same philosophy and extends it: you get game detection, clean launching, a live in-game overlay, performance monitoring, Steam manifest management, Lua package integration, game patches, DLC tools, and Discord Rich Presence — in one cohesive application that actually works with the way GTA VI runs on PC today.

**You shouldn't have to fight your launcher to play your games. ViceStar fixes that.**

---

## Why ViceStar Exists

Grand Theft Auto VI on PC arrives in a landscape of ports, compatibility layers, and community-maintained tools. The official launcher doesn't account for any of that. ViceStar does. It is built **around compatibility with the various ports of Grand Theft Auto VI**, handling the nuanced launch flows, file structures, and engine requirements that those ports demand — so you can go from desktop to in-game in seconds, not minutes of troubleshooting.

For the rest of your Rockstar library — Red Dead Redemption 2, GTA V, GTA IV, GTA: The Trilogy — ViceStar handles everything from detecting your existing installs to deploying Lua packages, pre-seeding manifests, and applying community patches before launch, all automatically.

---

## Features

### Game Library & Launching

- **Instant game detection** — ViceStar scans your Steam libraries, Epic Games folders, registry, and manual install paths to find your Rockstar titles automatically.
- **One-click launching** — click **PLAY NOW** and ViceStar handles the rest: Lua package checks, manifest pre-seeding, patch application, and process launch, in the right order, every time.
- **GTA VI dedicated loader** — a specialized launch flow for GTA VI that bootstraps NVIDIA DLSS and AMD FSR SDK files, locates your install across drives, and hands off cleanly to the RAGE engine.
- **Third-party compatibility tools** — if the correct files aren't present, ViceStar links you to the right unaffiliated third-party resources so you can get them installed. It never downloads game content itself — it just points you in the right direction and handles the plumbing once you have what you need.

**Supported titles:**
| Title | Launcher Support | Overlay | Lua Packages |
|---|---|---|---|
| Grand Theft Auto VI | Dedicated RAGE loader | Yes | — |
| Red Dead Redemption 2 | Full | Yes | Yes (App 1174180) |
| GTA: The Trilogy – Definitive Edition | Full + game picker | Yes | — |
| Grand Theft Auto V | Full | Yes | Yes (App 3240220) |
| Grand Theft Auto IV | Full | Yes | Yes (App 12210) |

---

### Manifest Editing & Steam Management

ViceStar includes an advanced Steam game setup and management system built around **manifest handling** — one of the most common pain points when managing Rockstar titles through Steam.

- **Manifest pre-seeding** — before launch, ViceStar pre-populates Steam's `depotcache/` with binary manifest files pulled from a smart provider chain: Hubcap → Ryuu → DepotBox → community GitHub mirror. This means Steam has what it needs on the first try, with no waiting.
- **Manifest GID rollback** — roll back to a specific depot version using the manifest settings dialog. Useful when an update breaks something.
- **Update pinning** — lock a depot to a specific manifest GID to prevent Steam from updating it automatically.
- **Library folder management** — ViceStar reads and writes `libraryfolders.vdf`, registers apps in the correct library, and refreshes download size calculations automatically.
- **Stale manifest cleanup** — removes outdated `.manifest` files bundled with Lua packages that would cause conflicts.

---

### Lua Integration & LumaCore Deployment

For Steam-based Rockstar titles, ViceStar manages **Lua packages** via a native bridge layer:

- Authenticates with LuaTools via **Discord OAuth (PKCE)** — sign in once, stay signed in.
- Checks whether a game's Lua package is already installed (`config/stplug-in/{appId}.lua`).
- If missing, calls the native `ViceStarBridge.dll` to fetch and install it automatically before launch.
- Deploys **LumaCore** / **ViceStarCore** — the core companion DLL that interfaces with Steam's internal manifest bridge on the fly.
- Manages per-package sidecar `.vicestar` files that track which manifests belong to which Lua package.

---

### Game Patches & Fixes

- Embedded patch archives (ZIP) for each supported title stored directly in the launcher.
- `RockstarFixService` extracts and applies patches on demand before each launch.
- `GamePatchWatcher` monitors your game folder for real-time patch application.
- Per-game patch toggles in Settings so you stay in control.

---

### DLC Unlocking

ViceStar includes tooling for **DLC management** as part of its broader Steam game setup toolkit. The launcher integrates with the community DLC ecosystem through its manifest and Lua package pipeline. DLC unlock capabilities depend on the title, your configuration, and the providers you have set up. See the SecuroServ settings panel for configuration details.

---

### Backups

Before applying patches or making changes to game files, ViceStar surfaces confirmation dialogs and respects your existing installation. Back up your saves and configuration before making changes — the launcher does not currently automate save backups, but **Cloud Saving support is on the roadmap** (see below).

---

### The In-Game Overlay

This is where ViceStar becomes something the official launcher never was.

While playing any supported Rockstar title, press **`Insert`** at any time to bring up the **ViceStar overlay** — a Social Club-inspired companion interface rendered directly inside the game using a D3D11/D3D12 hook.

**What you get in the overlay:**

| Feature | Details |
|---|---|
| **WIP Output Console** | A live output panel showing launcher logs, game events, and system messages in real time. Great for debugging or just seeing what's happening under the hood. |
| **Resource Usage Monitor** | Live CPU usage, RAM consumption, GPU load, VRAM utilization, FPS, and frame time — all rendered in-game, no alt-tab required. Powered by a native Rust system monitor (`vicestar_sysmon.dll`). |
| **Profile Picture** | Change your ViceStar profile picture directly from inside the overlay. It syncs back to the launcher instantly — you'll see it updated the moment you alt-tab or close the game. |
| **Game Profiles** | Per-title profile data, mod options, and game information pages. |
| **Discord RPC Controls** | Toggle Rich Presence on or off, adjust update intervals, and preview what your status looks like — without leaving the game. |

The overlay animates open in **210ms**, closes on **Escape**, and toggles with **Insert**. It's designed to feel like it belongs inside the game, not bolted on top.

---

### Discord Rich Presence

ViceStar broadcasts your game session to Discord through the **Discord Social SDK** (Partner tier), running in a dedicated companion process (`DiscordPresenceHost.exe`) to keep the main launcher stable.

- Displays current game, session state, and optional performance details.
- Full privacy controls — disable it entirely or adjust what gets shared.
- Automatically clears your status when the game closes.
- Configurable update interval so it never hammers Discord's API.

---

### System Tray Integration

ViceStar lives in your system tray. Minimize to tray, restore from tray, and keep the launcher running quietly in the background while you're in-game. No unnecessary windows cluttering your taskbar.

---

### Personalization

- **13 languages** — English, German, Spanish (ES + LATAM), French, Italian, Japanese, Korean, Polish, Brazilian Portuguese, Russian, Simplified Chinese, Traditional Chinese.
- **Avatar selection** — choose from built-in avatars or set a custom profile picture. Changes made in the overlay sync to the launcher and vice versa.
- **Profile name** — set your display name in the launcher settings.
- **Start with Windows** — optional startup registration so ViceStar is always ready.

---

## Coming Soon

ViceStar is in active development. Features currently being built or planned:

- **Automatic Updates** — the launcher will check for and apply its own updates without manual reinstall.
- **Save System** — per-title save file management, organized and accessible from within the launcher.
- **Cloud Saving** — sync save files across machines through ViceStar's cloud infrastructure, once the backend engine is finalized.
- **VAGE Engine Integration** — the backend engine powering ViceStar's deeper game management features is under active construction. More details as it matures.
- **Server Features** — additional connected features will unlock once the server-side infrastructure is ready.
- **Dedicated Website** — a public-facing site with a newer build, documentation, and community resources.

---

## Screenshots

### Games View
![Games view](./README/GamesView.png)

### Settings View
![Settings view](./README/SettingsView.png)

[Watch the launcher demo](./README/Demo.mov)

---

## Interface Highlights

| Feature | Preview |
|---|---|
| MVVM architecture | ![MVVM](./README/MVVM.png) |
| Animated buttons | ![Button effects](./README/ButtonEffects.gif) |
| Collapsible sidebar | ![Collapsible sidebar](./README/CollapsibleSidebar.gif) |
| Custom navigation | ![Custom navigation](./README/CustomNavigation.gif) |
| Animated carousel | ![Animated carousel](./README/AnimatedCarousel.gif) |
| JSON file API | ![JSON file API](./README/JsonFileApi.png) |
| Custom title bar | ![Custom title bar](./README/CustomTitlebar.gif) |

---

## Build from Source

ViceStar is a Windows desktop application built with **C#/.NET 8 WPF** and an MVVM architecture, with native components written in C++ and Rust for selected integrations.

**Tech stack at a glance:**

| Component | Technology |
|---|---|
| Main Launcher | C# / .NET 8 / WPF (MVVM via CommunityToolkit.Mvvm) |
| In-Game Overlay | C# WinForms + C++ ImGui D3D11/D3D12 hook |
| System Monitor | Rust (`windows-rs`) compiled to `vicestar_sysmon.dll` |
| Lua Package Bridge | C++ DLL (`ViceStarBridge.dll`) with P/Invoke exports |
| Discord RPC Host | C++ standalone process (Discord Social SDK / CMake) |
| GTA VI Loader | C# / WPF splash-screen bootstrapper |

The full Visual Studio 2022 solution (`RockstarGamesLauncher.sln`) includes all projects. See the [Developer Guide](./DEVELOPER_GUIDE.md) for prerequisites, project structure, and build instructions.

---

## License

ViceStar Launcher source code is licensed under the **GNU General Public License v3.0**.

> This license applies to the ViceStar Launcher source code contained in this repository. It does **not** relicense third-party tools, binaries, unlockers, emulators, assets, APIs, services, or external projects used by, bundled with, downloaded by, or integrated with ViceStar. Those components remain under their original authorship, licenses, and terms.
>
> If any third-party credit, license notice, or ownership note is missing or unclear, please open an issue with the exact file or component and it will be reviewed.

---

## Legal & Responsible Use

### Independent Project

ViceStar is an independent, community-driven project. It is not developed, approved, sponsored, or endorsed by Rockstar Games, Take-Two Interactive, Valve, Discord, or any other publisher or platform. Rockstar Games, Grand Theft Auto, Red Dead Redemption, Steam, Discord, and all other product names, logos, and marks are the property of their respective owners and are referenced here solely to identify compatible products and services. No affiliation, partnership, or license is implied.

### Game Access & Third-Party Terms

This repository does not provide game executables, game content, account credentials, license keys, or purchase entitlements. Third-party tools and resources linked from this launcher are unaffiliated with ViceStar and remain under their own authorship, terms, and licenses.

You are responsible for:
- Obtaining and using games and files through authorized means.
- Complying with applicable law and the terms of your platform, publisher, and service providers.
- Ensuring any modifications you use are permitted for your play context (especially online/multiplayer).

ViceStar does not grant ownership or access rights to any game or service. It cannot and does not bypass DRM, online protections, or anti-cheat systems, and should not be used to do so.

Review the current [Rockstar Terms of Service](https://www.rockstargames.com/legal) and [Steam Subscriber Agreement](https://store.steampowered.com/subscriber_agreement/) for the terms that govern your use.

### Disclaimer

> This project is provided for **research and educational purposes**. You are solely responsible for complying with local laws, platform terms of service, and applicable software licenses. ViceStar is provided **"as is"** without warranty of any kind. The maintainers are not liable for indirect or consequential loss arising from use of this project. Back up your saves and configuration before making changes. This notice is informational and does not constitute legal advice.

For questions or issue reports, use [GitHub Issues](../../issues). Do not post credentials or sensitive personal information.

---

<div align="center">

*ViceStar — the true way to experience GTA VI on PC.*

</div>
