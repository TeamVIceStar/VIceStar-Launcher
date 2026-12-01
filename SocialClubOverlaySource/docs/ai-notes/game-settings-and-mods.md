# Game Settings and Mods

Game-specific mod folders are created at `Mods/<game ID>` for `GTAVI`, `RDR2`, `GTA-DE-III`, `GTA-DE-SA`, `GTA-DE-VICE`, `V`, and `IV`. The corresponding `README.txt` files describe the drop location. `HasAvailableMods()` enables the Game Settings controls when the current game's profile allows mods or that folder contains files beyond its README. Otherwise the controls are covered by the disabled state and a centered “No mods available or detected” message.

The five `UserProfile.ModOptions` values remain placeholder settings and are not yet connected to game-specific mod behavior. Do not present them as working integrations until an adapter and persisted game-specific settings have been implemented.

The former MODS navbar page is now MONITOR. The page is separate from mod availability and displays live process metrics. FPS/frame time are derived from the native hook's shared frame counter; CPU, private RAM, process uptime, GPU 3D, adapter VRAM budget, card name, and driver are sampled by the Rust monitor source. VRAM values describe the selected graphics adapter and can include other applications. Unsupported counters display as unavailable.
