# ViceStar in-game overlay runtime

The in-game path keeps `Program.cs` as the UI renderer. The companion publishes its GDI+ frame to a per-game shared-memory surface; the matching native hook draws that RGBA frame from the active Direct3D, Vulkan, or OpenGL present path. Mouse events are forwarded to the same WinForms view, so page layout and styling remain data-driven in C#.

The launcher passes the game PID and title ID. `NativeOverlayBootstrap` detects the target process architecture and starts the matching helper and hook from `Native/x86` or `Native/x64`. The native loader accepts only the supported game executable names. Optional remote-control and memory features in the upstream library are disabled in the hook configuration.

The native binaries are built for both architectures by `BuildNativeOverlay.ps1`. The script uses CMake and Visual Studio 2026 Build Tools; the output package includes the four applicable upstream license notices under `Native/Licenses`.

Current limitations: HDR floating-point swap chains may not accept the RGBA frame path, and the hidden WinForms host is not yet able to route keyboard text into the profile-name editor. Mouse-based navigation and the in-game Insert toggle are bridged.
