# Discord Social SDK build dependency

The launcher source includes a prebuilt `DiscordPresenceHost.exe` and the Discord runtime DLL as an integrated application component. Building the normal solution does not require the standalone SDK package; it reuses this helper and copies it beside the launcher.

The Discord helper's C++ source is also included. To rebuild that helper from source, obtain an authorized Discord Social SDK package through Discord's official developer distribution, extract it, and set `DISCORD_SOCIAL_SDK_ROOT` to the extracted SDK root. With the full package available, the solution rebuilds the helper automatically. CMake also checks `third_party/discord_social_sdk/` when the variable is unset.

The standalone SDK import library, headers, and full SDK package are not included because Discord's terms permit distribution as part of an integrated application, not redistribution of the standalone SDK package. The bundled runtime DLL is used only with the included helper application. Keep third-party notices with the application and do not add SDK development files to the source archive.
