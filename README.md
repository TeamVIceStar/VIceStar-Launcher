# ViceStar Launcher

![ViceStar Launcher preview](https://github.com/rohanharikr/RockstarGamesLauncher/assets/12775813/70d57f4a-8853-48ce-a6dc-18a634379174)

**A Windows game launcher and companion overlay for supported Rockstar titles.** ViceStar brings game discovery, per-title launch flows, an in-game Social Club-inspired overlay, performance monitoring, and Discord Rich Presence into one desktop app.

ViceStar is an independent community project in active development. Its interface takes inspiration from familiar game-launcher and Social Club design patterns while providing its own library, settings, and companion tools.

> [!IMPORTANT]
> ViceStar is unofficial and is not affiliated with, endorsed by, or sponsored by Rockstar Games or any other game publisher. Use it only with game installations and content you are authorized to access. ViceStar does not grant game ownership or access rights.

## What you can do

- **Manage a game library** — browse supported titles, detect local installations, and launch through the title's configured launch flow.
- **Use title-specific tools** — access per-game settings, patch options, and community mod-package integrations where available.
- **Open the in-game overlay** — press **Insert** to bring up the companion interface, with game profiles, settings, and logs.
- **Monitor gameplay** — view frame rate, frame time, CPU and memory use, graphics information, and session details when the game and system expose those readings.
- **Share Discord activity** — publish supported game activity and optional performance details using the launcher’s privacy controls.
- **Personalize the experience** — configure language, profile, avatar, and launcher preferences.

Support varies by title and installation. GTA VI uses a dedicated loader workflow; other supported games use their configured local launch path. Some features are experimental or still in progress.

## Screenshots

### Games

![Games view](./README/GamesView.png)

### Settings

![Settings view](./README/SettingsView.png)

[Watch the launcher demo](./README/Demo.mov)

## Interface highlights

| Feature | Preview |
| --- | --- |
| MVVM architecture | ![MVVM](./README/MVVM.png) |
| Animated buttons | ![Button effects](./README/ButtonEffects.gif) |
| Collapsible sidebar | ![Collapsible sidebar](./README/CollapsibleSidebar.gif) |
| Custom navigation | ![Custom navigation](./README/CustomNavigation.gif) |
| Animated carousel | ![Animated carousel](./README/AnimatedCarousel.gif) |
| JSON file API | ![JSON file API](./README/JsonFileApi.png) |
| Custom title bar | ![Custom title bar](./README/CustomTitlebar.gif) |

## Build from source

ViceStar is a Windows desktop application built with C#/.NET and WPF, with native components for selected integrations. Start with the [developer guide](./DEVELOPER_GUIDE.md) for project structure, prerequisites, and build instructions.

## Legal and responsible use

### Independent project and trademarks

ViceStar is an independent community project. It is not developed, approved, sponsored, or endorsed by Rockstar Games, Take-Two Interactive, Valve, Discord, or any other publisher or service provider. Rockstar Games, Grand Theft Auto, Red Dead Redemption, Steam, Discord, and other product names, logos, and marks belong to their respective owners. They are used only to identify compatible products or services; no affiliation or license is implied.

### Game access and third-party terms

This repository does not provide game executables, game content, account credentials, license keys, or purchase entitlements. You are responsible for obtaining and using games, files, manifests, accounts, APIs, and other content through authorized means and for complying with the applicable law and the terms of the relevant publisher, platform, and service. ViceStar does not grant ownership or access rights. Do not use it to bypass ownership, activation, license, DRM, security, or anti-cheat checks; access content you are not authorized to use; or interfere with online services or other players.

Mod and community content support depends on the title and the content provider. Use modifications only where permitted by the publisher and platform, and avoid unsupported modifications in online or multiplayer play. A publisher or service may restrict or suspend an account for activity that violates its rules; this project cannot prevent or reverse those actions. Review the current [Rockstar terms](https://www.rockstargames.com/legal), [Steam Subscriber Agreement](https://store.steampowered.com/subscriber_agreement/), and any other terms that apply to your setup.

### Third-party software and content

Third-party libraries, SDKs, services, and media remain subject to their own licenses and terms. See the notices distributed with each component. This README does not grant rights to third-party software, game assets, or trademarks, and this repository does not authorize redistribution of materials whose licenses do not permit it. Discord Social SDK use is subject to [Discord's Social SDK Terms](https://support-dev.discord.com/hc/en-us/articles/30225844245271-Discord-Social-SDK-Terms).

### Warranty and risk

ViceStar is provided “as is” and may contain defects, change without notice, or fail to work with a particular game, system, or service. To the extent permitted by applicable law, the maintainers disclaim warranties and are not liable for indirect or consequential loss arising from use of the project. Back up saves and configuration before making changes. Nothing in this notice excludes or limits liability where doing so is not permitted by law.

This README is informational; it is not legal advice, a license to third-party material, or a guarantee that use of the project complies with a particular agreement or law. A disclaimer cannot replace reviewing the terms that apply to your distribution and use. For project questions or issue reports, use the repository's GitHub Issues and do not post credentials or other sensitive personal information.
