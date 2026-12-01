# Victory Fork Research — Architecture & Diff Notes
*Fetched 2026-11-28. Repos update frequently — treat as a snapshot, re-verify before merging.*

Forks researched:
- `ZSlayerHQ/VIctory-ALFRED`
- `ZSlayerHQ/CBJ` (AMD RDNA 3 optimized)
- `Marvisak/VIctory`

---

## Quick Comparison Table

| Property | ALFRED (ZSlayerHQ) | CBJ (ZSlayerHQ AMD) | Marvisak |
|----------|--------------------|---------------------|----------|
| Binary name | `victory.exe` | `victory.exe` | `victory.exe` |
| App crate path | `victory/` *(flat, not apps/)* | `apps/victory/` | `apps/victory/` |
| Build profile | `diag` (diagnostics) | `release` or `diag` | `release` |
| Root marker | unknown | `.victory-root` | `.victory-root` |
| Config file | `victory.toml` | `victory.example.toml` | `victory.example.toml` |
| Game env var | `VICTORY_HOME` | `VICTORY_GAME_DIR` | `VICTORY_LOG` / no single var |
| Launch verb | `play` | env var or `.cmd` | `run --execute` |
| AMD support | No | Yes (RDNA 3) | Unknown |
| AI guidelines | `AGENTS.md` | No | No |
| Shader pre-bake | `preload` / `victory preload` | `victory warm --used` | `victory translate --cache` |
| RAM requirement | Not stated | 64 GB recommended | ~33 GB commit |
| VRAM | Not stated | Not stated | ~10 GB |
| World perf (2026-11) | 40-45ms median | 60-165ms/frame | ~1 fps (heavy WIP) |

---

## ZSlayerHQ/VIctory-ALFRED

### Structure
```
VIctory-ALFRED/
  victory/           ← main crate (NOT inside apps/ — flat structure)
  harness/           ← test measurement harness
  issues/            ← task documentation
  references/        ← reference materials
  docs/              ← diagnostics, media assets
  scripts/           ← build scripts, overlay art
  AGENTS.md          ← AI contributor guidelines (useful — read this)
  CONTRIBUTING.md
  KNOWN-FAULTS.md    ← known bugs catalog
  TASKS.md           ← active task list
  THIRD-PARTY.md     ← attribution
```

### Key Differences from Our Codebase
- Crate lives at `victory/` not `apps/victory/` — workspace structure differs
- Build profile is `diag` not `release`:
  ```powershell
  cargo build --profile diag -p victory --features diagnostics --locked
  ```
- Has a **harness** (`harness/run-world.sh`) for automated frame measurement
- Has `AGENTS.md` — worth reading for how they want AI to contribute (can copy patterns)
- `VICTORY_HOME` = settings/saves dir (`%LOCALAPPDATA%\victory` by default)
- Has `--framegen 2-6` CLI flag for frame generation multiplier
- Has `--fg-type auto|dlss|fsr` for choosing upscaler
- F1 = settings menu, F3 = performance overlay, FPS counter top-left
- 222 of ~25,800 shaders still untranslated as of fetch date
- Currently best-performing fork (40-45ms median open world)

### Environment Variables (ALFRED-specific)
```
VICTORY_HOME              %LOCALAPPDATA%\victory  (settings root)
VICTORY_RT_RESOLVE=1      ray-traced bounce light
VICTORY_ACTIVATE_RAYS=1   companion to RT_RESOLVE
VICTORY_WATER_LIGHT=0     disable water tiled lighting
VICTORY_STRICT_HALVES=1   refuse approx 64→32-lane programs
VICTORY_WAVE_WIDE=1       exact last-resort wave programs
VICTORY_FPS_LINE=0        hide FPS counter
VICTORY_PANEL=1           show F3 performance overlay
VICTORY_MENU_PANEL=0      plain text settings menu
VICTORY_CAPTION_STATS=0   hide window title statistics
```

### Our Rename Mapping (when merging ALFRED)
| ALFRED string | Ours |
|---------------|------|
| `VICTORY_HOME` | `RAGE_HOME` |
| `%LOCALAPPDATA%\victory` | `%LOCALAPPDATA%\ViceStarTeam` |
| `victory/` (crate path) | `apps/gta6/` ← move it into apps/ |
| `--profile diag` | keep or switch to `--release` |
| `AGENTS.md` | delete or repurpose |

### CLI Commands
```powershell
# Build
cargo build --profile diag -p victory --features diagnostics --locked

# Launch
.\target\diag\victory.exe play "path\to\game_scarlett_master.exe"

# Shader preload
.\target\diag\victory.exe preload

# Config
cargo run -p victory --locked -- config
```

---

## ZSlayerHQ/CBJ (AMD RDNA 3 Fork)

### Structure
```
CBJ/
  apps/victory/         ← standard Victory app crate
  crates/               ← supporting crates
  docs/
  scripts/
    play.ps1            ← launcher script (accepts -Safe, -RayTracing flags)
  tests/fixtures/hle-probe/
  xtask/
  .victory-root
  Cargo.lock
  Cargo.toml
  Play-VIctory.cmd      ← Windows .cmd launcher
  victory.example.toml
```

### Key Differences from Our Codebase
- AMD RDNA 3 specific optimizations — if the target machine has AMD GPU, this fork matters
- Has `Play-VIctory.cmd` — a `.cmd` launcher (what the user sees as "double-click to play")
- Has `scripts/play.ps1` with flags: `-Safe` (safe mode), `-RayTracing` (enable RT)
- Uses `VICTORY_GAME_DIR` env var (not `VICTORY_HOME` like ALFRED)
- Requires 64 GB RAM — most demanding fork
- Performance: menus 30fps, outdoor 60-90ms, complex scenes 100-165ms (worse than ALFRED)
- Structure matches ours most closely (`apps/victory/`, `crates/`) — easiest merge target

### Environment Variables (CBJ-specific)
```
VICTORY_GAME_DIR    path to game dump folder
VICTORY_CACHE_DIR   shader cache directory
```

### Our Rename Mapping (when merging CBJ)
| CBJ string | Ours |
|------------|------|
| `VICTORY_GAME_DIR` | `RAGE_GAME_DIR` (already matches our env var name base) |
| `VICTORY_CACHE_DIR` | `RAGE_CACHE_DIR` |
| `.victory-root` | `.gta6-root` |
| `victory.example.toml` | `gta6.example.toml` |
| `Play-VIctory.cmd` | delete — our loader handles launch |
| `apps/victory/` | `apps/gta6/` |

### CLI Commands
```powershell
# Launch via .cmd (replace with loader)
Play-VIctory.cmd

# Launch via PowerShell
.\scripts\play.ps1 -RayTracing

# Shader warm
.\target\release\victory.exe warm --used
```

---

## Marvisak/VIctory

### Structure
```
Marvisak-VIctory/
  apps/victory/
  crates/
  docs/
  tests/fixtures/hle-probe/
  xtask/
  .victory-root
  Cargo.lock
  Cargo.toml
  victory.example.toml
  rust-toolchain.toml
  rustfmt.toml
```

### Key Differences from Our Codebase
- Uses `victory run <exe> --execute` NOT `victory play <exe>` — different launch verb
- Has `victory translate --cache --pipelines` for shader pre-translation (separate step)
- Has `victory inspect <exe|dll> [--imports] [--exports]` — debug tool for PE analysis
- Has `victory census [paths...]` — inventory tool
- Has `victory shader-info [paths...]` — shader analysis
- Currently ~1fps in-world (most WIP of the three) but most complete CLI toolset
- Has `VICTORY_D3D12_WARP` for software rendering (useful for debugging without GPU)
- Has `VICTORY_FIDELITYFX_DIR` — AMD FSR path override

### Environment Variables (Marvisak-specific)
```
VICTORY_LOG               logging config
VICTORY_WINDOW_MAX        window size limit
VICTORY_FIDELITYFX_DIR    AMD FidelityFX / FSR path
VICTORY_D3D12_WARP        software rendering fallback (debugging)
VICTORY_CRASH_BREAKPOINTS  break on crash (debugging)
VICTORY_GPU_TIMING         GPU perf timing
VICTORY_TRACE_SHADERS      shader trace (debugging)
```

### Our Rename Mapping (when merging Marvisak)
| Marvisak string | Ours |
|-----------------|------|
| `VICTORY_LOG` | `RAGE_LOG` |
| `VICTORY_WINDOW_MAX` | `RAGE_WINDOW_MAX` |
| `VICTORY_FIDELITYFX_DIR` | `RAGE_FIDELITYFX_DIR` |
| `VICTORY_D3D12_WARP` | `RAGE_D3D12_WARP` |
| `VICTORY_CRASH_BREAKPOINTS` | `RAGE_CRASH_BREAKPOINTS` |
| `VICTORY_GPU_TIMING` | `RAGE_GPU_TIMING` |
| `VICTORY_TRACE_SHADERS` | `RAGE_TRACE_SHADERS` |
| `victory run` verb | `GrandTheftAutoVI play` (or add `run` as alias) |
| `.victory-root` | `.gta6-root` |
| `apps/victory/` | `apps/gta6/` |

### CLI Commands
```powershell
# Build
cargo build --release -p victory

# Shader pre-translation (do this before first launch, slow)
.\target\release\victory.exe translate --cache --pipelines path\to\shaders.rpf path\to\game.exe

# Launch
.\target\release\victory.exe run path\to\game_scarlett_master.exe --execute

# Debug tools
.\target\release\victory.exe inspect path\to\some.dll --imports --exports
.\target\release\victory.exe census path\to\game\ --missing
.\target\release\victory.exe shader-info path\to\shaders\ --verbose --disasm
```

---

## What to Pull from Each Fork

| Feature | Best source |
|---------|-------------|
| Overall performance / stability | **ALFRED** (40-45ms, most polished) |
| AMD GPU support | **CBJ** (RDNA 3 specific) |
| Debug/analysis tooling | **Marvisak** (`inspect`, `census`, `shader-info`) |
| Shader warm/preload | ALFRED (`preload`) or Marvisak (`translate --cache`) |
| Ray tracing support | ALFRED (`VICTORY_RT_RESOLVE`, `VICTORY_ACTIVATE_RAYS`) |
| Frame generation | ALFRED (`--framegen`, `--fg-type`) |
| `.cmd` / `.ps1` launcher patterns | CBJ (then replace with our loader) |

---

## Merge Workflow (Any Fork)

1. Clone fork to a **temp folder** — never directly into `Grand Theft Auto VI`
2. Check the fork's crate path (`apps/victory/` vs `victory/`) and adjust accordingly
3. Run `REBRAND_GUIDE.md` Steps 1-10 fully
4. Pay special attention to:
   - Launch verb (`play` vs `run --execute`) — standardize to `play`
   - New env vars — add to rename table (`VICTORY_*` → `RAGE_*`)
   - New byte string literals with fixed-size slices
   - Crate structure differences (ALFRED is flat, others use `apps/`)
5. Grep final binary: `strings GrandTheftAutoVI.exe | grep -i victory`
6. Run the game to confirm it boots before calling the merge done

---

## Launcher Integration Notes

The launcher (`GrandTheftAutoVI_Loader.exe`) needs to handle forks that use:
- `play "<exe>"` — ALFRED style (current default)
- `run "<exe>" --execute` — Marvisak style
- Env var `RAGE_GAME_DIR` set before launch — CBJ style

Recommended: launcher sets `RAGE_GAME_DIR` env var AND passes path as arg,
so whichever verb/style ends up in the final build, one of them will work.

```csharp
var psi = new ProcessStartInfo(gta6Exe, $"play \"{gameExe}\"")
{
    Environment = { ["RAGE_GAME_DIR"] = Path.GetDirectoryName(gameExe)! },
    // ...
};
```
