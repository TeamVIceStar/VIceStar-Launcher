# Network Information and Online Support

The settings page currently labels Online Support as a WIP mod and describes the future ping, server, and lobby-player display. It displays placeholders; no network requests or lobby inspection are implemented.

When a network mod/service is added:

1. Define an explicit `INetworkStatusProvider` interface returning ping, server, and lobby members for the active game.
2. Keep provider implementations outside `OverlayForm`; never infer lobby contents by scraping unrelated processes.
3. Treat offline/unsupported/private lobbies as normal empty states. Use cancellation and timeouts, and marshal updates to the UI thread.
4. Make data collection opt-in, explain what is read/transmitted, and keep credentials/tokens out of logs.
5. Update the Network Information page renderer and status model; the page's current code is `DrawNetworkPage` in `Program.cs`.

The Online Support button on the Mods page is also a placeholder toggle; it does not install or execute a mod.
