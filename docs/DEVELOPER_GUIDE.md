# Developer Guide — Rockstar Games Launcher

A complete reference for contributors and anyone who wants to understand, build,
extend, or fork this project.

---

## Table of Contents

1. [Project Overview](#1-project-overview)
2. [Repository Structure](#2-repository-structure)
3. [Tech Stack](#3-tech-stack)
4. [Prerequisites & Build](#4-prerequisites--build)
5. [Architecture — How Everything Connects](#5-architecture--how-everything-connects)
6. [Main Launcher Deep Dive](#6-main-launcher-deep-dive)
7. [How Buttons Work](#7-how-buttons-work)
8. [Adding a New Settings Page](#8-adding-a-new-settings-page)
9. [Adding a New Navigation Page](#9-adding-a-new-navigation-page)
10. [Discord Rich Presence — Adding Your Own RPC](#10-discord-rich-presence--adding-your-own-rpc)
11. [How the Core DLLs Work](#11-how-the-core-dlls-work)
12. [Social Club Overlay](#12-social-club-overlay)
13. [GTAVILoader — Smart Game Loader](#13-gtaviloader--smart-game-loader)
14. [Process Monitoring & Stats](#14-process-monitoring--stats)
15. [Localization — Adding a New Language](#15-localization--adding-a-new-language)
16. [Adding a New Game](#16-adding-a-new-game)
17. [Configuration System](#17-configuration-system)
18. [GitHub Release Checklist](#18-github-release-checklist)

---

## 1. Project Overview

This is a feature-complete rewrite of the Rockstar Games Launcher desktop client,
built with C#/.NET 8 WPF. It detects installed Rockstar games, launches them,
shows Discord Rich Presence while you play, and includes an in-game Social Club
style overlay companion.

**What it is NOT:**
- Not affiliated with Rockstar Games or Take-Two Interactive
- Not a game crack or piracy tool
- Not a replacement for the official Rockstar Games Launcher
- Strictly educational — showcasing MVVM, animations, native interop, multi-language UI

**Key features:**
- Animated WPF UI with MVVM architecture
- 13-language localization
- Game detection from registry, Epic Games, and manual folders
- Play Now button with process monitoring
- Discord Rich Presence (per-game activity with cover art)
- In-game overlay (Insert key to toggle)
- LuaTools OAuth integration for game patching
- ViceStarBridge native DLL for game management
- Rust-powered system monitor (GPU, CPU, RAM, VRAM)

---

## 2. Repository Structure

```
RockstarGamesLauncher-main/
│
├── RockstarGamesLauncher/          Main C# WPF application
│   ├── App.xaml / App.xaml.cs      Entry point, global resources
│   ├── MainWindow.xaml/.cs         Root window, sidebar, navigation host
│   ├── Resources/
│   │   ├── Data/games.json         Game definitions (names, IDs, icons)
│   │   ├── Icons/                  Game icon PNGs
│   │   ├── Images/                 Game background art
│   │   ├── Gifs/                   Loading animation GIF
│   │   ├── Languages/              Localization JSON (en.json, de.json, ...)
│   │   ├── Legal/                  EULA, Privacy Policy, Terms (+ translated copies)
│   │   ├── Patches/                Game patches as ZIPs
│   │   ├── Styles/                 Global WPF styles and themes
│   │   └── DiscordPresenceAssets/  RPC image assets
│   ├── Services/                   Business logic (24 services)
│   ├── ViewModels/                 MVVM view models
│   ├── Views/                      XAML pages and dialogs
│   │   ├── GamesView.xaml          Main games library page
│   │   ├── SettingsView.xaml       Settings shell (hosts sub-pages)
│   │   └── Settings/               Settings sub-pages (one file per tab)
│   ├── Controls/                   Reusable custom controls
│   ├── Converters/                 XAML value converters
│   ├── Models/                     Data models
│   └── Native/ViceStarBridge/      C++ DLL project (builds ViceStarBridge.dll)
│
├── SocialClubOverlaySource/        In-game overlay companion (C# WinForms + ImGui)
│   ├── Program.cs                  Main overlay application (1800+ LOC)
│   ├── MonitorSource/              Rust DLL for system stats (vicestar_sysmon.dll)
│   ├── Native/                     C++ ImGui hook (renders overlay inside game)
│   └── Games/ + GameProfiles/      Per-game content and mod settings
│
├── GTAVILoader/                    GTA VI specific splash-screen loader (C# WPF)
│   ├── docs/                       Architecture and reference docs
│   └── monitor/                    Standalone Rust process monitor module
│
├── Native/DiscordPresenceHost/     Standalone C++ Discord RPC host process
│
├── third_party/
│   ├── discord_social_sdk/         Discord Partner SDK
│   └── Universal-Dear-ImGui-Hook/  ImGui D3D hook library (header-only C++)
│
├── work/                           Developer utilities (not shipped)
├── artifacts/                      Published release builds
├── RockstarGamesLauncher.sln       Visual Studio 2022 solution
├── CHANGELOG.md
├── README.md
└── DEVELOPER_GUIDE.md              This file
```

---

## 3. Tech Stack

| Component              | Technology              | Notes                              |
|------------------------|-------------------------|------------------------------------|
| Main launcher UI       | C# / WPF / .NET 8       | XAML, x64 only                     |
| MVVM framework         | CommunityToolkit.Mvvm   | ObservableProperty, RelayCommand   |
| In-game overlay UI     | C# / WinForms / .NET 8  | Borderless, transparent window     |
| Overlay renderer       | C++ / ImGui             | Hooks D3D11/D3D12 Present          |
| Native bridge DLL      | C++ / MSVC 2022         | P/Invoke from C# → C++ → Win32    |
| Discord SDK            | C++ Partner SDK         | Separate host process              |
| System monitor         | Rust / windows-rs       | Builds to vicestar_sysmon.dll      |
| Settings storage       | DPAPI + JSON            | Windows Crypto API, per-user       |
| Localization           | JSON files              | 13 languages                       |
| Build system           | MSBuild + CMake + Cargo | All triggered from VS solution     |

---

## 4. Prerequisites & Build

### Required Tools

- **Visual Studio 2022** (Community or higher)
  - Workloads: `.NET desktop development`, `Desktop development with C++`
- **.NET 8 SDK** — https://dotnet.microsoft.com/download
- **CMake 3.20+** — https://cmake.org (add to PATH)
- **Rust + Cargo** — https://rustup.rs
  ```powershell
  rustup target add x86_64-pc-windows-msvc
  rustup target add i686-pc-windows-msvc
  ```
- **Git**

### Build Everything (Visual Studio)

1. Open `RockstarGamesLauncher.sln` in Visual Studio 2022
2. Set configuration to `Release`, platform to `x64`
3. Build → Build Solution (`Ctrl+Shift+B`)

The solution build triggers the included components in order:
- Main launcher (C# WPF)
- ViceStarBridge.dll (C++)
- DiscordPresenceHost.exe (included integrated runtime; rebuilt only if the full Discord Social SDK package is available)
- SocialClubOverlay (C# WinForms, self-contained)
- GTAVILoader (C# WPF, self-contained)
- vicestar_sysmon.dll x64 + x86 (Rust/Cargo)

### Build Individual Components

**Main launcher only:**
```powershell
cd RockstarGamesLauncher
dotnet build -c Release
```

**Publish self-contained single-folder:**
```powershell
dotnet publish -c Release -r win-x64 --self-contained true -o ..\artifacts\launcher-publish
```

**SocialClubOverlay (development mode — real window, no game needed):**
```powershell
cd SocialClubOverlaySource
dotnet publish -c Release -r win-x64 --self-contained true -p:UseTestHarness=true -o ..\artifacts\overlay-dev
```

**SocialClubOverlay (launcher companion — hidden overlay, attaches to game):**
```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:UseTestHarness=false -o ..\artifacts\overlay-launcher
```

**Discord host (C++ / CMake, optional rebuild):**
The launcher solution already includes the integrated host executable and runtime DLL. Rebuilding the C++ helper requires the full Discord Social SDK package obtained through Discord's authorized developer distribution; set `DISCORD_SOCIAL_SDK_ROOT` first. The standalone import library is not part of this repository.

```powershell
cd Native\DiscordPresenceHost
cmake -S . -B build -A x64
cmake --build build --config Release
# Output: build\x64\Release\DiscordPresenceHost.exe
```

**Overlay native hook (C++ / CMake via PowerShell):**
```powershell
cd SocialClubOverlaySource\Native
.\BuildNativeOverlay.ps1 -OutputRoot "..\..\artifacts\overlay-hooks"
```

**Rust monitor DLL:**
```powershell
cd SocialClubOverlaySource\MonitorSource
cargo build --release --target x86_64-pc-windows-msvc
cargo build --release --target i686-pc-windows-msvc
```

### Output Layout (Release)

```
artifacts\launcher-publish\
  RockstarGamesLauncher.exe
  ViceStarBridge.dll
  ViceStarCore.dll
  xinput1_4.dll
  DiscordPresenceHost.exe
  discord_partner_sdk.dll
  Resources\
    Data\games.json
    Languages\*.json
    Legal\*.txt + translated folders
    Icons\*.png
    Images\*.png
    Gifs\*.gif
  SocialClubOverlay\        (companion subfolder)
  GTAVILoader\              (companion subfolder)
```

---

## 5. Architecture — How Everything Connects

```
User clicks Play Now
        |
        v
GamesViewModel.PlayCommand
        |
        v
GameInstallLocator.GetInstallPath(game)
        |
        +--> Found locally?  --> Process.Start(gameExe)
        |
        +--> Not found?      --> ViceStarBridgeClient.FetchAndInstall()
                                      |
                                      v
                                 ViceStarBridge.dll (C++ P/Invoke)
                                      |
                                      v
                                 ViceStarCore.dll (game management)

After launch:
MainWindow monitors game process (GameMonitorTelemetry)
        |
        +--> Updates Discord RPC (DiscordRichPresenceService)
        |          |
        |          v
        |    DiscordPresenceHost.exe (separate process, Partner SDK)
        |
        +--> Spawns SocialClubOverlay.exe --game GTAV --pid <PID>
                   |
                   v
              Overlay attaches to game window
              ImGui hook renders inside D3D11/D3D12 frame
              vicestar_sysmon.dll feeds GPU/CPU/RAM stats
              User presses Insert to toggle
```

---

## 6. Main Launcher Deep Dive

### Entry Point

`App.xaml.cs` → creates `MainWindow` → `MainWindow.xaml.cs` sets up:
- Sidebar navigation (Games, Settings)
- Window chrome (custom title bar, drag, minimize, close)
- Game process watcher loop
- Overlay companion lifecycle

### Navigation System

Navigation is handled with a `Frame` host in `MainWindow.xaml`.
Each sidebar button calls `NavigateTo(typeof(SomePage))`:

```csharp
// MainWindow.xaml.cs
void NavigateTo(Type pageType)
{
    ContentFrame.Navigate(Activator.CreateInstance(pageType));
    UpdateSidebarSelection(pageType);
}
```

Pages are `Page` subclasses (not `Window`). They live in `Views/`.

### MVVM Pattern

ViewModels inherit from `ObservableObject` (CommunityToolkit.Mvvm).
Properties use `[ObservableProperty]` to auto-generate `INotifyPropertyChanged`.
Commands use `[RelayCommand]`.

```csharp
// GamesViewModel.cs
[ObservableProperty]
string selectedGameName = "";

[RelayCommand]
async Task PlayAsync()
{
    // launch logic
}
```

The View binds to ViewModel properties:
```xml
<TextBlock Text="{Binding SelectedGameName}" />
<Button Command="{Binding PlayCommand}" />
```

### Services Pattern

All business logic is in `Services/`. Services are instantiated once and
passed to ViewModels via constructor injection or as singletons.

---

## 7. How Buttons Work

### Standard Animated Buttons

Buttons use a custom `Style` defined in `Resources/Styles/`.
The style applies:
- Background color transitions on hover/press via `Trigger` + `BeginStoryboard`
- Scale transform on press (`ScaleTransform`)
- Rounded corners via `CornerRadius`

To make any control act like a button with the launcher style:
```xml
<Button Style="{StaticResource RockstarButtonStyle}"
        Content="PLAY NOW"
        Command="{Binding PlayCommand}"/>
```

### Play Now Button

Defined in `GamesView.xaml`, bound to `GamesViewModel.PlayCommand`.

Flow:
1. `PlayCommand` fires
2. `GameInstallLocator.GetInstallPath(selectedGame)` checks registry + file system
3. If found: `Process.Start(installPath)` launches the game
4. If not found: calls `ViceStarBridgeClient` to install it

### Sidebar Navigation Buttons

Each sidebar item is a `RadioButton` styled to look like a nav item.
Selecting one calls `MainWindow.NavigateTo(pageType)`.

The active state is controlled by `IsChecked` on the `RadioButton`,
which triggers a style that highlights the selected item.

### Add a New Button Anywhere

```xml
<!-- In any .xaml file -->
<Button Content="MY BUTTON"
        Style="{StaticResource RockstarButtonStyle}"
        Command="{Binding MyNewCommand}"
        Width="160" Height="40"/>
```

```csharp
// In the matching ViewModel
[RelayCommand]
void MyNew()
{
    // your logic here
}
```

---

## 8. Adding a New Settings Page

Settings is a tabbed panel. Each tab = one XAML View + ViewModel.

### Step 1 — Create the View

Add `Views/Settings/SettingsMyFeatureView.xaml`:
```xml
<UserControl x:Class="RockstarGamesLauncher.Views.Settings.SettingsMyFeatureView"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <StackPanel Margin="24">
        <TextBlock Text="MY FEATURE" FontSize="18" FontWeight="Bold"/>
        <!-- your settings controls here -->
    </StackPanel>
</UserControl>
```

### Step 2 — Add a ViewModel (optional)

```csharp
// ViewModels/SettingsMyFeatureViewModel.cs
public partial class SettingsMyFeatureViewModel : ObservableObject
{
    [ObservableProperty]
    bool myToggle = false;

    partial void OnMyToggleChanged(bool value)
    {
        LauncherSettings.Instance.MyToggle = value;
        LauncherSettings.Instance.Save();
    }
}
```

### Step 3 — Wire it into SettingsView.xaml

```xml
<!-- In Views/SettingsView.xaml, add a tab item -->
<TabItem Header="MY FEATURE">
    <views:SettingsMyFeatureView/>
</TabItem>
```

### Step 4 — Add to LauncherSettings (if persisting a value)

```csharp
// Services/LauncherSettings.cs
public bool MyToggle { get; set; } = false;
```

---

## 9. Adding a New Navigation Page

### Step 1 — Create the Page

```csharp
// Views/MyNewPage.xaml.cs
public partial class MyNewPage : Page
{
    public MyNewPage()
    {
        InitializeComponent();
        DataContext = new MyNewViewModel();
    }
}
```

```xml
<!-- Views/MyNewPage.xaml -->
<Page x:Class="RockstarGamesLauncher.Views.MyNewPage"
      xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
      xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <Grid>
        <TextBlock Text="MY NEW PAGE" HorizontalAlignment="Center"
                   VerticalAlignment="Center" FontSize="24"/>
    </Grid>
</Page>
```

### Step 2 — Add a Sidebar Button

In `MainWindow.xaml`, add a `RadioButton` in the sidebar panel:
```xml
<RadioButton Content="MY PAGE"
             Style="{StaticResource SidebarNavButtonStyle}"
             Click="MyPageButton_Click"/>
```

```csharp
// MainWindow.xaml.cs
void MyPageButton_Click(object sender, RoutedEventArgs e)
{
    NavigateTo(typeof(MyNewPage));
}
```

---

## 10. Discord Rich Presence — Adding Your Own RPC

### How it Works

The launcher runs `DiscordPresenceHost.exe` as a child process.
Main launcher sends game state to it via IPC (named pipe or stdout).
DiscordPresenceHost holds the Discord Partner SDK connection and
publishes `Activity` updates.

The Partner SDK requires a separate process because it uses a background
thread that conflicts with WPF's dispatcher in the same process.

### Service: DiscordRichPresenceService.cs

Key methods:
```csharp
SetActivity(string gameId, string state, string details)
ClearActivity()
```

`gameId` maps to a Discord application ID in the game's config.

### Adding a New Activity State

In `DiscordRichPresenceService.cs`, find the `BuildActivity()` method
and add your state to the switch:

```csharp
var activity = new Discord.Activity
{
    State   = state,          // e.g. "In Menus"
    Details = details,        // e.g. "Grand Theft Auto VI"
    Assets  =
    {
        LargeImage = "gtavi_cover",   // asset key uploaded to Discord Dev Portal
        LargeText  = "Grand Theft Auto VI",
        SmallImage = "vicestar_badge",
        SmallText  = "ViceStarTeam"
    },
    Timestamps =
    {
        Start = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
    }
};
```

### Adding RPC for a New Game

1. Create a Discord application at https://discord.com/developers/applications
2. Upload your cover art and badge images under Rich Presence → Art Assets
3. Add the application ID to `games.json`:
   ```json
   {
     "id": "my-game",
     "discordAppId": "123456789012345678",
     "discordLargeImageKey": "my_game_cover"
   }
   ```
4. `DiscordRichPresenceService` reads `discordAppId` and passes it to the host

### Disabling RPC

Users can toggle it in Settings → General → Discord Rich Presence.
Internally: `LauncherSettings.Instance.DiscordRichPresenceEnabled = false`
calls `ClearActivity()` and stops the host process.

---

## 11. How the Core DLLs Work

### ViceStarBridge.dll (C++)

**Location:** `RockstarGamesLauncher/Native/ViceStarBridge/`
**Built:** MSVC 2022, x64, produces `runtime/ViceStarBridge.dll`
**Purpose:** P/Invoke bridge exposing a simple C API to C# for game management

**C API (ViceStarBridge.h):**
```cpp
extern "C" {
    __declspec(dllexport) bool  VS_IsActive();
    __declspec(dllexport) bool  VS_FetchAndInstall(const char* appId, const char* token, const char* steamPath);
    __declspec(dllexport) bool  VS_DeployCore(const char* steamPath);
    __declspec(dllexport) bool  VS_RemoveCore(const char* steamPath);
    __declspec(dllexport) const char* VS_GetLastError();
}
```

**C# P/Invoke (ViceStarBridgeClient.cs):**
```csharp
[DllImport("ViceStarBridge.dll", CharSet = CharSet.Ansi)]
static extern bool VS_FetchAndInstall(string appId, string token, string steamPath);
```

**To add a new native function:**
1. Declare it in `ViceStarBridge.h`
2. Implement it in `ViceStarBridge.cpp`
3. Rebuild the C++ project (right-click → Build in VS)
4. Add `[DllImport]` in `ViceStarBridgeClient.cs`

**Dependencies of ViceStarBridge.dll:**
- `ViceStarCore.dll` — core game management (bundled prebuilt)
- `winhttp.lib` — Windows HTTP APIs
- `psapi.lib` — process information APIs

### DiscordPresenceHost.exe (C++)

**Location:** `Native/DiscordPresenceHost/`
**Built:** CMake + MSVC when the full Discord Social SDK package is available; otherwise the launcher uses the integrated runtime at `runtime/DiscordPresenceHost.exe`.
**Purpose:** Holds the Discord Partner SDK connection in its own process

The main launcher spawns it at startup if Discord RPC is enabled:
```csharp
Process.Start("DiscordPresenceHost.exe", "--app-id 123456 --pipe \\\\.\\pipe\\VSDiscord");
```

It reads activity updates from a named pipe and calls Discord SDK:
```cpp
core->ActivityManager().UpdateActivity(activity, [](discord::Result r) {});
```

**To rebuild:**
```powershell
cd Native\DiscordPresenceHost
cmake --build build --config Release
```

### vicestar_sysmon.dll (Rust)

**Location:** `SocialClubOverlaySource/MonitorSource/`
**Built:** Cargo, produces x64 and x86 DLLs
**Purpose:** System monitoring — GPU%, CPU%, RAM, VRAM, card name, driver

The overlay P/Invokes into it for live stats during gameplay.
Full documentation: `GTAVILoader/docs/SYSMON_USAGE.md`

**To rebuild:**
```powershell
cd SocialClubOverlaySource\MonitorSource
cargo build --release --target x86_64-pc-windows-msvc
```

**Exported functions:**
```rust
#[no_mangle] pub extern "C" fn sysmon_create(pid: u32) -> *mut Monitor { ... }
#[no_mangle] pub extern "C" fn sysmon_sample(mon: *mut Monitor) -> Stats { ... }
#[no_mangle] pub extern "C" fn sysmon_free(mon: *mut Monitor) { ... }
```

---

## 12. Social Club Overlay

### What It Is

A companion process that attaches to a running game and renders an ImGui overlay
inside the game's D3D11/D3D12 frame. User toggles it with the Insert key.

### Two Build Modes

**Test Harness** (`-p:UseTestHarness=true`):
Runs as a normal resizable window. Use this for UI development without needing
a game running. Fake game data is loaded from `Games/` JSON files.

**Launcher Companion** (`-p:UseTestHarness=false`):
Hidden process launched by the main launcher when a game starts.
Finds the game window, injects the ImGui hook, and renders inside it.

### Launch Flow

```
Main launcher detects game process
        |
        v
SocialClubOverlayIntegration.cs spawns:
"SocialClubOverlay.exe --game GTAVI --pid 1234"
        |
        v
Program.cs parses --game and --pid
        |
        v
NativeOverlayBootstrap.InitHook(pid)
        |
        v
C++ ImGui hook attaches to game's D3D present chain
        |
        v
Every frame: OverlayFrameBridge renders C# UI via ImGui draw calls
        |
        v
vicestar_sysmon.dll feeds GPU/CPU stats into MonitorService
```

### Per-Game Content

Each game's home page content lives in `Games/<GAME_ID>/`:
```
Games/
  GTAVI/
    home.json        What shows on the Home tab
    links.json       Quick links
  V/
    home.json
  RDR2/
    home.json
```

To add a new game's overlay content, create a new folder with its ID
and populate the JSON files matching the existing schema.

### Accomplishments / Stats

Defined in `portwatch-status.json`. Each entry is an achievement shown
on the Accomplishments tab:
```json
{
  "id": "my_achievement",
  "title": "First Launch",
  "description": "Launched the game for the first time",
  "earned": true,
  "earnedDate": "2026-11-28"
}
```

---

## 13. GTAVILoader — Smart Game Loader

A WPF splash screen that runs before GTA VI loads. Full documentation:
`GTAVILoader/docs/LAUNCHER_ARCHITECTURE.md`

### What It Does

1. Runs NVIDIA/AMD setup scripts hidden (no CMD popup)
2. Scans drives for `game_scarlett_master.exe`
3. Shows branded progress bar splash screen
4. Launches `GrandTheftAutoVI.exe play "<path>"`
5. Monitors game process — stays open until game window appears
6. Closes itself when game is confirmed running

### Path Override System

Three tiers (checked in order):
1. **CLI args** from main launcher: `--engine "path" --game "path"`
2. **launcher.toml** soft override (user editable)
3. **Auto-scan** of all fixed drives

### Customization

- `bg.jpg` — splash background (replace with any image)
- `logo.png` — bottom-left logo
- `icon.ico` — taskbar icon
- `MainWindow.xaml` — layout, colors, progress bar gradient

---

## 14. Process Monitoring & Stats

### GameMonitorTelemetry.cs

Polls all monitored game processes every second:
```csharp
static readonly string[] WatchedExes = {
    "GrandTheftAutoVI", "GTA5", "RDR2", "PlayGTAIV", ...
};
```

When a game process appears:
- Discord RPC switches to in-game activity
- Overlay companion is spawned
- Play time counter starts

When the process exits:
- RPC clears or switches back to browsing
- Overlay companion terminates

### Adding a New Watched Process

In `GameMonitorTelemetry.cs`, add to `WatchedExes`:
```csharp
"MyNewGame",   // matches MyNewGame.exe in task manager
```

Add a matching Discord activity in `DiscordRichPresenceService.cs`:
```csharp
"MyNewGame" => BuildActivity("my_game_cover", "Playing My New Game", "In Game"),
```

---

## 15. Localization — Adding a New Language

All UI strings live in `Resources/Languages/*.json`.
Key = string ID, Value = translated text.

### Adding a New Language

1. Copy `en.json` to `xx.json` (use BCP-47 code, e.g. `sv.json` for Swedish)
2. Translate all values (do not translate the keys)
3. Add the language to `LocalizationManager.cs`:
   ```csharp
   { "sv", "Svenska" },
   ```
4. Add to the Settings language dropdown:
   ```csharp
   Languages.Add(new LanguageOption { Code = "sv", DisplayName = "Svenska" });
   ```

### Translating Legal Documents

Use the `work/translate_legal.ps1` script (requires internet):
```powershell
# Translates TermsOfService.txt, PrivacyPolicy.txt, EULA, ThirdPartyLicenses
# into all configured languages using Google Translate (free tier)
cd work
.\translate_legal.ps1
```

Output goes to `Resources/Legal/<language-code>/`.

---

## 16. Adding a New Game

### Step 1 — Add to games.json

`Resources/Data/games.json` defines every game the launcher knows about:
```json
{
  "id": "my-game",
  "title": "My Game",
  "developer": "My Studio",
  "luaToolsId": 12345,
  "discordAppId": "123456789012345678",
  "discordLargeImageKey": "my_game_cover",
  "processName": "MyGame",
  "iconPath": "Icons/my-game.png",
  "backgroundPath": "Images/my-game-bg.png"
}
```

### Step 2 — Add Icons and Images

Place files in:
- `Resources/Icons/my-game.png` — 64×64 sidebar icon
- `Resources/Images/my-game-bg.png` — 1280×720 background art

### Step 3 — Add Game Detection

In `GameInstallLocator.cs`, add registry or folder paths:
```csharp
case "my-game":
    return CheckRegistry(@"SOFTWARE\MyStudio\MyGame", "InstallFolder")
        ?? CheckFolder(@"C:\Program Files\My Studio\My Game");
```

### Step 4 — Add Overlay Content

Create `SocialClubOverlaySource/Games/MY-GAME/home.json`.

### Step 5 — Add a GameProfile for Mod Settings

Create `SocialClubOverlaySource/GameProfiles/MY-GAME.json`.

---

## 17. Configuration System

### Settings Storage

Settings are stored at `%APPDATA%\RockstarGamesLauncher\launcher.cfg` as JSON.
Sensitive values (tokens, API keys) are DPAPI-encrypted:

```csharp
// Write encrypted
LauncherSettings.Instance.SetProtectedString("myKey", sensitiveValue);

// Read encrypted
string value = LauncherSettings.Instance.GetProtectedString("myKey");

// Plain values
LauncherSettings.Instance.Language = "en";
LauncherSettings.Instance.Save();
```

DPAPI encryption is per Windows user and per machine — tokens cannot be
transferred between user accounts or machines.

### Game Install Paths

Stored at `%APPDATA%\RockstarGamesLauncher\game-installs.json`:
```json
{
  "GTA5": "D:\\Games\\Grand Theft Auto V",
  "RDR2": "E:\\Games\\Red Dead Redemption 2"
}
```

Users can set these manually in Settings → Installed.

### Overlay Profile

Stored at `%LOCALAPPDATA%\ViceStar\SocialClubOverlay\profile.json`:
```json
{
  "displayName": "Player",
  "avatarCategory": "Rockstar",
  "avatarFile": "niko.png",
  "overlayScale": 1.0
}
```

---

## 18. GitHub Release Checklist

Before pushing to a public repo or creating a release:

### Source Cleanup
- [ ] No hardcoded machine paths in source (`C:\Users\...`)
- [ ] No personal usernames in any committed file
- [ ] `work/` scripts use `$PSScriptRoot` or relative paths only
- [ ] API keys and tokens NOT committed (use DPAPI or env vars at runtime)
- [ ] `.gitignore` covers all build output directories

### Build Artifacts to Delete Before Commit
```powershell
# Run from repo root
Remove-Item -Recurse -Force `
    RockstarGamesLauncher\bin,`
    RockstarGamesLauncher\obj,`
    SocialClubOverlaySource\bin,`
    SocialClubOverlaySource\obj,`
    SocialClubOverlaySource\MonitorSource\target,`
    SocialClubOverlaySource\Native\build-win32,`
    GTAVILoader\bin,`
    GTAVILoader\obj,`
    Native\DiscordPresenceHost\build,`
    .vs,`
    artifacts
```

### Release Build
```powershell
# Full publish
cd RockstarGamesLauncher
dotnet publish -c Release -r win-x64 --self-contained true `
    -o ..\artifacts\launcher-publish

# Zip for GitHub Release
Compress-Archive `
    -Path   ..\artifacts\launcher-publish\* `
    -DestinationPath ..\artifacts\RockstarGamesLauncher-v1.1.0-win-x64.zip
```

### Runtime DLLs — What Users Need

The following are bundled in the publish output (users don't install them):
- `ViceStarBridge.dll` — built from source (included in publish)
- `discord_partner_sdk.dll` — Discord SDK (prebuilt, included)
- `xinput1_4.dll` — Xbox input shim (included)
- `vicestar_sysmon.dll` — Rust monitor (built from source, included)

The following are NOT needed by end users:
- .NET Runtime — bundled (self-contained publish)
- Visual C++ Redistributable — statically linked
- Rust toolchain — only needed to rebuild from source
- Visual Studio — only needed to rebuild from source

### GitHub Release Notes Template

```markdown
## RockstarGamesLauncher v1.1.0

Educational Rockstar Games Launcher rewrite for Windows.

### Download
RockstarGamesLauncher-v1.1.0-win-x64.zip

### Requirements
- Windows 10 or 11, 64-bit
- No additional installs needed (self-contained)

### Disclaimer
Not affiliated with Rockstar Games. Educational purposes only.
All trademarks are property of their respective owners.

### Changes
See CHANGELOG.md
```
