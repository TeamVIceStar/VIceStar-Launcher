# Build from source (Windows)

For a guided one-click setup that installs prerequisites and builds Release, see [BUILD_AND_DISCORD_SDK.md](docs/BUILD_AND_DISCORD_SDK.md) and run `INSTALL_AND_BUILD.bat` from the repository root.

## Requirements

- Visual Studio 2022 or newer with the **.NET desktop development** and **Desktop development with C++** workloads, MSVC x64 tools, and a Windows 10/11 SDK.
- .NET 8 SDK and CMake available on `PATH`.
- Rust stable with `x86_64-pc-windows-msvc` and `i686-pc-windows-msvc` targets for the overlay monitor.
- Internet access on the first CMake/NuGet restore so declared dependencies can be fetched.

## Build

Open `RockstarGamesLauncher.sln` in Visual Studio and build **Release | Any CPU**. The solution builds the native bridge project; the launcher MSBuild target builds ViceStarCore, ViceStarPayload, and the XInput proxy from `ViceStarDLL`, then copies those runtime DLLs into the bridge runtime folder. The Bridge project also builds from its included C++ source. The overlay and GTA VI loader are built by their companion targets. The included Discord host and its runtime are copied into the launcher output, so the normal solution build does not need the standalone Discord SDK package.

The Core build cache defaults to `%LOCALAPPDATA%\ViceStar\NativeBuild\ViceStarDLL-vs<major>`. The overlay cache defaults to `%LOCALAPPDATA%\ViceStar\NativeBuild\SocialClubOverlay`. Set `VICESTAR_BUILD_ROOT` to override both cache roots. CMake and Cargo outputs are generated; do not commit them.

You can also build from a Developer PowerShell with Visual Studio's MSBuild (the solution includes a native C++ project, so use MSBuild rather than `dotnet build`):

```powershell
msbuild .\RockstarGamesLauncher.sln /m /p:Configuration=Release "/p:Platform=Any CPU" /restore
```

For the Core project alone, run:

```powershell
.\Tools\BuildViceStarCore.ps1 -OutputRoot .\RockstarGamesLauncher\Native\ViceStarBridge\runtime
```

## Outputs and limitations

The launcher executable and companion output are placed under `RockstarGamesLauncher\bin\Release\net8.0-windows\` by Visual Studio/MSBuild unless a custom output directory is selected. First builds take longer because CMake FetchContent, NuGet, and Cargo may restore dependencies. The overlay cache defaults to `%LOCALAPPDATA%\ViceStar\NativeBuild\SocialClubOverlay`; set `VICESTAR_BUILD_ROOT` to override both native cache roots.

The solution uses the included `Native\DiscordPresenceHost\runtime\DiscordPresenceHost.exe` and `discord_partner_sdk.dll` by default, so no standalone Discord SDK download is needed to build and run the launcher. To rebuild the helper itself from source, obtain the full SDK through Discord's authorized developer distribution and set `DISCORD_SOCIAL_SDK_ROOT` before building. The SDK import library is intentionally not included in this repository. Optional local-only integrations such as a GTA VI companion DLL are copied only when that file is supplied.
