# Discord Rich Presence

The Privacy page currently has a Discord RPC on/off toggle. The Mods page also has a Discord Rich Presence module button. At this stage both are UI state only; the app does not connect to Discord or publish activity.

To implement later:

1. Add a separate `IDiscordPresenceService` adapter rather than putting IPC logic in paint handlers.
2. Implement Discord's local Rich Presence IPC using the supported client protocol/SDK and an application ID owned by this project.
3. Initialize or dispose the service as the toggle changes; handle Discord not running, reconnect, and errors without blocking the UI thread.
4. Publish only the selected game ID/name and user-approved activity fields. Do not send game files, account credentials, or private lobby details.
5. Keep `profile.DiscordRpcEnabled` as the persisted preference and show connection state separately from the preference.
6. Add a mock service for the harness so the toggle and failure states can be exercised without Discord.

Suggested code location: `Services/DiscordPresenceService.cs`. Keep the UI in `DrawPrivacyPage` / `DrawNavPage` and click handling in `OnMouseClick`; the service owns connection lifecycle. Document required Discord app configuration and packaging before enabling it by default.
