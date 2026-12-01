# Launcher architecture

This document describes the repository layout and portable build-output conventions. Paths are relative to this repository or derived from the active MSBuild project directory.

## Main components

- `RockstarGamesLauncher/` contains the Windows WPF launcher, its views, view models, services, localization resources, and launcher settings.
- `SocialClubOverlaySource/` contains the companion overlay UI, native Windows components, and Rust monitor library.
- `GTAVILoader/` contains the optional GTA VI loader project.
- `Native/DiscordPresenceHost/` contains the native Discord presence helper.
- `third_party/` contains upstream dependencies and their license files.

## Portable paths and build outputs

The launcher project derives sibling-project paths from `$(MSBuildProjectDirectory)`. Companion projects are addressed relative to the launcher project, and build outputs go to MSBuild's `$(TargetDir)` or `$(PublishDir)`. Build steps should not depend on a developer's Desktop, profile directory, or fixed drive letter.

The overlay native build script derives its source directory from the script's own location. CMake's generated trees are written outside the repository under `%TEMP%\ViceStar\NativeBuild\SocialClubOverlay` (or `VICESTAR_BUILD_ROOT` when set); the resulting binaries are copied into the selected MSBuild output directory. Rust's Cargo build tree is the crate-local `target/` directory. These generated folders can be recreated by the relevant toolchain.

The Discord presence helper uses `Native/DiscordPresenceHost/build/` for its CMake tree and copies runtime outputs from that component's `runtime/` directory to the launcher output. These paths are repository-relative.

## UI extension points

- Add a launcher page in `RockstarGamesLauncher/Views/` and its state and commands in `RockstarGamesLauncher/ViewModels/`.
- Add settings controls to the corresponding Settings view and view model; persist preferences through the existing settings service instead of hardcoding local paths.
- Add translated UI strings under `RockstarGamesLauncher/Resources/Languages/`, keeping English as the source key set.
- Rich Presence presentation is managed by the launcher service and companion host. Keep app configuration in user settings and never commit private credentials.
- Overlay presentation and monitoring live under `SocialClubOverlaySource/`; keep generated native and Rust outputs out of source control.

## Clean-source expectations

Do not commit Visual Studio state (`.vs/`, `*.user`, `*.suo`), .NET output (`bin/`, `obj/`), CMake build trees, Cargo `target/`, runtime logs, local profiles, API keys, OAuth tokens, or machine-specific paths. Use `.gitignore` and inspect the staged file list before publishing.

A clean-machine build still needs verification with the documented toolchain before the project can be called reproducible. This document does not claim every native/runtime integration builds from checked-in source alone.