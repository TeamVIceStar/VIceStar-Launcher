# One-click setup and build (Windows)

## Fast path

1. Install [App Installer](https://apps.microsoft.com/detail/9nblggh4nns1) if `winget` is not available.
2. From the repository root, double-click `INSTALL_AND_BUILD.bat`.
3. The script installs missing prerequisites, adds the two Rust targets used by the overlay, asks whether to use an optional Discord SDK folder, then builds **Release | Any CPU**.

The first setup can take a while. Visual Studio is a large download, and the first build fetches NuGet, CMake, and Rust dependencies. The script uses `winget` and Visual Studio Installer; review any installer prompts before accepting them. It does not install packages from unofficial mirrors.

## Prerequisites the script installs or configures

- Visual Studio Community 2022 with **.NET desktop development** and **Desktop development with C++** workloads, including MSVC x64 tools and the Windows SDK.
- .NET 8 SDK.
- CMake.
- Rustup and the `x86_64-pc-windows-msvc` plus `i686-pc-windows-msvc` Rust targets.

The build needs internet access the first time so NuGet, CMake FetchContent, and Cargo can restore the dependencies declared by this source. Subsequent builds reuse their local caches.

## Discord Social SDK (optional)

The launcher can be built and run with RPC without the full developer SDK. The repository contains the integrated `DiscordPresenceHost.exe` helper and its runtime DLL; that bundled pair is the fallback selected when you press Enter at the SDK prompt. It is the RPC helper already used by this source.

To rebuild the helper from its C++ source:

1. Sign in to the [Discord Developer Portal](https://discord.com/developers/applications) with your developer account.
2. Open the Discord application used by this project.
3. Select **Discord Social SDK** in the application sidebar and download the SDK release for Windows. Discord’s release notes describe this download location in the portal: [Social SDK release notes](https://discord.com/developers/docs/social-sdk/release_notes.html).
4. Extract the download to a folder you control. Do not copy the SDK into this repository or commit it.
5. Run `INSTALL_AND_BUILD.bat` and paste the extracted SDK root folder when prompted. The script checks that the folder contains:

   ```text
   include\discordpp.h
   lib\release\discord_partner_sdk.lib
   bin\release\discord_partner_sdk.dll
   ```

6. The script saves `DISCORD_SOCIAL_SDK_ROOT` as a user environment variable and builds the helper using that SDK. New Visual Studio sessions will inherit the saved setting. To change or remove it later, edit the Windows user environment variables or run the setup again and enter a different path.

The SDK download is user-specific and is not included in this source archive. Discord’s terms allow distribution integrated into an application but restrict redistribution of the standalone SDK; keep the downloaded developer package local. The included helper and DLL remain the no-extra-SDK fallback. [Discord Social SDK Terms](https://support-dev.discord.com/hc/en-us/articles/30225844245271-Discord-Social-SDK-Terms)

## Manual build

After installing the prerequisites, open `RockstarGamesLauncher.sln` in Visual Studio and build **Release | Any CPU**, or run:

```powershell
msbuild .\RockstarGamesLauncher.sln /m /p:Configuration=Release "/p:Platform=Any CPU" /restore
```

Set `DISCORD_SOCIAL_SDK_ROOT` before starting Visual Studio if you want the solution to rebuild the Discord helper. If it is unset or points to a folder without the full SDK structure above, the launcher uses the bundled RPC helper.

The launcher output is written to:

```text
RockstarGamesLauncher\bin\Release\net8.0-windows\
```
