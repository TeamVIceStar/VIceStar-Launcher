# Home pages and game folders

Each game has an independent folder under `Games/`:

| ID / folder | Title |
|---|---|
| `GTAVI` | Grand Theft Auto VI |
| `RDR2` | Red Dead Redemption 2 |
| `GTA-DE-III` | Grand Theft Auto III Definitive Edition |
| `GTA-DE-SA` | Grand Theft Auto: San Andreas Definitive Edition |
| `GTA-DE-VICE` | Grand Theft Auto: Vice City Definitive Edition |
| `V` | Grand Theft Auto V |
| `IV` | Grand Theft Auto IV |

Each folder contains `home.json`, `Home.png`, and its game logo PNG. `home.json` fields are case-insensitive:

```json
{
  "gameName": "Grand Theft Auto VI",
  "description": "Story text shown below the hero image.",
  "image": "Home.png",
  "articleTitle": "Game Information",
  "articleText": "Optional supporting copy; currently not rendered in the Home card.",
  "logo": "GTAVILogo.png"
}
```

Replace the background file in that game's folder and set `image` to its filename. Set `logo` to the logo PNG in that folder. The logo is contained proportionally and centered in the right panel; the VI logo has a small optical alignment adjustment in `Program.cs`. The story paragraph is the `description` field. Keep each game's copy in its own JSON so changing titles does not overwrite another game's content.

The external launcher sets the active ID with `--game <ID> --pid <PID>`. It can instead send the `WM_COPYDATA` selection message documented in `launcher-and-assets.md`.
