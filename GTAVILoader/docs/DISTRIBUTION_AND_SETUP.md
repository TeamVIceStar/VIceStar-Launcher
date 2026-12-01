# Distribution Guide — No-Bundle Architecture & Auto-Setup Script
*How to ship the launcher + loader on GitHub without including Victory/ALFRED,
and how to wire the path override system between ViceStarRAGEhandler and GTAVILoader.*

---

## Why No-Bundle

Shipping `GrandTheftAutoVI.exe` (the renamed ALFRED binary) in your GitHub repo means:
- Rockstar/Take-Two can file a DMCA against the repo directly
- GitHub will nuke the whole repo, not just the binary
- You lose the loader, the docs, everything

**The safe model:** ship only YOUR code (loader, main launcher, scripts).
The user downloads ALFRED themselves, points your setup at it, your script rebuilds/renames it.
You never host the binary — you host the *instructions and tooling* to build it.
GPL-3.0 (what ALFRED uses) explicitly allows this pattern.

---

## Path Override System

Three tiers, checked in order:

### Tier 1 — Master Override (command-line arg from ViceStarRAGEhandler)
ViceStarRAGEhandler passes paths directly when it spawns the loader:
```
GrandTheftAutoVI_Loader.exe --engine "C:\path\to\GrandTheftAutoVI.exe" --game "E:\dump\game_scarlett_master.exe"
```
The loader reads these args first. If both are present, skip all scanning entirely.

### Tier 2 — Soft Override (config file, user-editable)
`launcher.toml` beside the loader exe:
```toml
[paths]
engine = ""    # set to full path of GrandTheftAutoVI.exe, overrides auto-scan
game   = ""    # set to full path of game_scarlett_master.exe, overrides auto-scan
```
Empty string = use auto-scan. User or setup script writes this after first-run setup.

### Tier 3 — Auto-scan (current behavior, fallback)
Scans `RAGE_GAME_DIR` env var, then all fixed/removable drives for `game_scarlett_master.exe`.
Looks for `GrandTheftAutoVI.exe` beside the loader, then in `target\release\`.

---

## Launcher.toml — Full Config Schema

```toml
[paths]
engine = ""                        # GrandTheftAutoVI.exe location (soft override)
game   = ""                        # game_scarlett_master.exe location (soft override)

[scripts]
run_before_launch = ["get-nvidia-sdks.ps1", "get-amd-fsr.ps1"]
auto_run_bats     = true

[dlls]
required = []

[logging]
dir          = "%LOCALAPPDATA%\\ViceStarTeam\\logs"
keep_last_n  = 20

[ui]
close_after_ms  = 1500
hang_timeout_s  = 60
```

---

## Loader Code — Arg Parsing + Config Reading

Add this to `MainWindow.xaml.cs`:

```csharp
// ── Path resolution priority ──────────────────────────────────────────────

static readonly string? EngineExeOverride;   // from --engine arg
static readonly string? GameExeOverride;     // from --game arg

static MainWindow()  // static constructor runs before instance constructor
{
    var args = Environment.GetCommandLineArgs();
    for (int i = 1; i < args.Length - 1; i++)
    {
        if (args[i] == "--engine") EngineExeOverride = args[i + 1];
        if (args[i] == "--game")   GameExeOverride   = args[i + 1];
    }

    // Fall back to launcher.toml soft override
    var toml = Path.Combine(AppContext.BaseDirectory, "launcher.toml");
    if (File.Exists(toml))
    {
        foreach (var line in File.ReadAllLines(toml))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("engine") && trimmed.Contains('='))
            {
                var val = trimmed.Split('=', 2)[1].Trim().Trim('"');
                if (!string.IsNullOrEmpty(val) && EngineExeOverride == null)
                    EngineExeOverride = val;
            }
            if (trimmed.StartsWith("game") && trimmed.Contains('='))
            {
                var val = trimmed.Split('=', 2)[1].Trim().Trim('"');
                if (!string.IsNullOrEmpty(val) && GameExeOverride == null)
                    GameExeOverride = val;
            }
        }
    }
}
```

Then update `FindGta6Exe()` and `FindGameExe()` to check the overrides first:
```csharp
static string? FindGta6Exe()
{
    if (EngineExeOverride != null && File.Exists(EngineExeOverride))
        return EngineExeOverride;
    // ... existing scan logic
}

static string? FindGameExe()
{
    if (GameExeOverride != null && File.Exists(GameExeOverride))
        return GameExeOverride;
    // ... existing scan logic
}
```

---

## ViceStarRAGEhandler — Spawning the Loader

When the user clicks PLAY NOW in the main launcher, it spawns the loader with master override paths:

```csharp
// In ViceStarRAGEhandler — PLAY NOW button handler
var loaderExe  = Settings.LoaderPath;   // path to GrandTheftAutoVI_Loader.exe
var engineExe  = Settings.EnginePath;   // path to GrandTheftAutoVI.exe
var gameExe    = Settings.GamePath;     // path to game_scarlett_master.exe

var psi = new ProcessStartInfo(loaderExe,
    $"--engine \"{engineExe}\" --game \"{gameExe}\"")
{
    UseShellExecute = false,
};
Process.Start(psi);
```

The loader gets both paths handed to it — no scanning, instant launch.

---

## First-Run Setup Script (PowerShell)

This script is what a user runs once after downloading ALFRED themselves.
It handles: download check, build, rename, write `launcher.toml`.

Ship this as `setup.ps1` in your GitHub repo.

```powershell
#Requires -Version 5.1
<#
.SYNOPSIS
    ViceStarTeam — First-run setup for Grand Theft Auto VI launcher.
    Builds the engine from source and configures paths.
.NOTES
    You must supply your own copy of VIctory-ALFRED source.
    Download from: https://github.com/ZSlayerHQ/VIctory-ALFRED
#>

param(
    [Parameter(Mandatory)]
    [string]$AlfredSourcePath,       # path to cloned VIctory-ALFRED folder

    [Parameter(Mandatory)]
    [string]$GameDumpPath,           # path to game_scarlett_master.exe

    [string]$OutputPath = "$PSScriptRoot\engine"   # where to put the built exe
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Write-Step([string]$msg) {
    Write-Host "`n[ ViceStarTeam Setup ] $msg" -ForegroundColor Cyan
}

function Assert-Path([string]$path, [string]$label) {
    if (-not (Test-Path $path)) {
        Write-Error "$label not found at: $path"
        exit 1
    }
}

# ── Validate inputs ────────────────────────────────────────────────────────

Write-Step "Validating inputs..."
Assert-Path $AlfredSourcePath   "VIctory-ALFRED source folder"
Assert-Path $GameDumpPath       "game_scarlett_master.exe"
Assert-Path (Join-Path $AlfredSourcePath "Cargo.toml") "Cargo.toml in ALFRED source"

# ── Check Rust toolchain ───────────────────────────────────────────────────

Write-Step "Checking Rust toolchain..."
if (-not (Get-Command cargo -ErrorAction SilentlyContinue)) {
    Write-Error "Rust/Cargo not found. Install from https://rustup.rs"
    exit 1
}
cargo --version

# ── Rebrand strings ────────────────────────────────────────────────────────

Write-Step "Rebranding source strings..."

$renamePairs = @(
    @{ From = 'victory'; To = 'gta6' },
    @{ From = 'Victory'; To = 'GrandTheftAutoVI' },
    @{ From = 'VIctory'; To = 'GrandTheftAutoVI' },
    @{ From = 'VICTORY_'; To = 'RAGE_' },
    @{ From = '.victory-root'; To = '.gta6-root' },
    @{ From = 'victory.example.toml'; To = 'gta6.example.toml' },
    @{ From = 'victory.toml'; To = 'gta6.toml' },
    @{ From = '%LOCALAPPDATA%\victory'; To = '%LOCALAPPDATA%\ViceStarTeam' }
)

$sourceFiles = Get-ChildItem -Path $AlfredSourcePath -Recurse -Include *.rs,*.toml,*.ps1,*.md `
    | Where-Object { $_.FullName -notmatch '\\target\\' -and $_.FullName -notmatch '\\.git\\' }

foreach ($file in $sourceFiles) {
    $content = [System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8)
    $modified = $content
    foreach ($pair in $renamePairs) {
        $modified = $modified.Replace($pair.From, $pair.To)
    }
    if ($modified -ne $content) {
        [System.IO.File]::WriteAllText($file.FullName, $modified, [System.Text.Encoding]::UTF8)
        Write-Host "  Patched: $($file.Name)" -ForegroundColor Gray
    }
}

# Rename crate folders
$cratePath = Join-Path $AlfredSourcePath "crates"
if (Test-Path $cratePath) {
    Get-ChildItem $cratePath -Directory | Where-Object { $_.Name -like "victory-*" } | ForEach-Object {
        $newName = $_.Name -replace '^victory-', 'rage-'
        Rename-Item $_.FullName $newName
        Write-Host "  Renamed crate: $($_.Name) -> $newName" -ForegroundColor Gray
    }
}

# Rename apps/victory -> apps/gta6
$appVictory = Join-Path $AlfredSourcePath "apps\victory"
$appGta6    = Join-Path $AlfredSourcePath "apps\gta6"
if ((Test-Path $appVictory) -and -not (Test-Path $appGta6)) {
    Rename-Item $appVictory $appGta6
    Write-Host "  Renamed: apps\victory -> apps\gta6" -ForegroundColor Gray
}

# Create .gta6-root marker
$rootMarker = Join-Path $AlfredSourcePath ".gta6-root"
if (-not (Test-Path $rootMarker)) {
    New-Item -ItemType File -Path $rootMarker -Force | Out-Null
    Write-Host "  Created: .gta6-root" -ForegroundColor Gray
}

# Remove .victory-root if present
$oldMarker = Join-Path $AlfredSourcePath ".victory-root"
if (Test-Path $oldMarker) { Remove-Item $oldMarker -Force }

# Rename config example
$oldToml = Join-Path $AlfredSourcePath "victory.example.toml"
$newToml = Join-Path $AlfredSourcePath "gta6.example.toml"
if ((Test-Path $oldToml) -and -not (Test-Path $newToml)) {
    Rename-Item $oldToml $newToml
}

# ── Download NVIDIA SDK ────────────────────────────────────────────────────

Write-Step "Downloading NVIDIA DLSS files..."
$nvidiaScript = Join-Path $AlfredSourcePath "scripts\get-nvidia-sdks.ps1"
if (Test-Path $nvidiaScript) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File $nvidiaScript
} else {
    Write-Warning "get-nvidia-sdks.ps1 not found — NVIDIA DLSS files may be missing."
}

# ── Build ──────────────────────────────────────────────────────────────────

Write-Step "Building GrandTheftAutoVI.exe (this takes a few minutes)..."
Push-Location $AlfredSourcePath
try {
    cargo build --release -p gta6
    if ($LASTEXITCODE -ne 0) { Write-Error "Build failed."; exit 1 }
} finally {
    Pop-Location
}

# ── Create NVIDIA junction ─────────────────────────────────────────────────

Write-Step "Creating NVIDIA SDK junction..."
$releaseDir  = Join-Path $AlfredSourcePath "target\release"
$junctionDst = Join-Path $releaseDir "nvidia-sdk"
$junctionSrc = Join-Path $AlfredSourcePath "nvidia-sdk"

if ((Test-Path $junctionSrc) -and -not (Test-Path $junctionDst)) {
    New-Item -ItemType Junction -Path $junctionDst -Target $junctionSrc -Force | Out-Null
    Write-Host "  Junction created: target\release\nvidia-sdk -> nvidia-sdk" -ForegroundColor Gray
}

# ── Copy built exe to output ───────────────────────────────────────────────

Write-Step "Copying engine to output folder..."
$builtExe  = Join-Path $AlfredSourcePath "target\release\GrandTheftAutoVI.exe"
$outputDir = $OutputPath
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
[System.IO.File]::Copy($builtExe, (Join-Path $outputDir "GrandTheftAutoVI.exe"), $true)
Write-Host "  Engine at: $outputDir\GrandTheftAutoVI.exe" -ForegroundColor Green

# ── Write launcher.toml ────────────────────────────────────────────────────

Write-Step "Writing launcher.toml..."
$enginePath = Join-Path $outputDir "GrandTheftAutoVI.exe"
$tomlPath   = Join-Path $PSScriptRoot "launcher.toml"

$tomlContent = @"
[paths]
engine = "$($enginePath.Replace('\','\\'))"
game   = "$($GameDumpPath.Replace('\','\\'))"

[scripts]
run_before_launch = ["get-nvidia-sdks.ps1", "get-amd-fsr.ps1"]
auto_run_bats     = true

[dlls]
required = []

[logging]
dir         = "%LOCALAPPDATA%\\ViceStarTeam\\logs"
keep_last_n = 20

[ui]
close_after_ms = 1500
hang_timeout_s = 60
"@

[System.IO.File]::WriteAllText($tomlPath, $tomlContent, [System.Text.Encoding]::UTF8)
Write-Host "  launcher.toml written to: $tomlPath" -ForegroundColor Green

# ── Verify ─────────────────────────────────────────────────────────────────

Write-Step "Verifying..."
Assert-Path (Join-Path $outputDir "GrandTheftAutoVI.exe") "Built engine exe"
Assert-Path $tomlPath "launcher.toml"
Write-Host "`n  All good. Launch GrandTheftAutoVI_Loader.exe to play." -ForegroundColor Green

# ── Done ───────────────────────────────────────────────────────────────────

Write-Host "`n[ ViceStarTeam ] Setup complete." -ForegroundColor Cyan
```

---

## What to Ship on GitHub

```
Your GitHub repo:
  GrandTheftAutoVI_Loader.exe    (or source to build it)
  setup.ps1                      (the setup script above)
  launcher.toml.example          (template, no paths filled in)
  bg.jpg / logo.png / icon.ico   (your assets)
  docs/
    REBRAND_GUIDE.md
    FORK_RESEARCH.md
    LAUNCHER_ARCHITECTURE.md
    UNBUILD_GUIDE.md
    DISTRIBUTION_AND_SETUP.md    (this file)
  README.md                      (tells user: download ALFRED, run setup.ps1)

NOT in repo:
  GrandTheftAutoVI.exe           (never — DMCA target)
  game_scarlett_master.exe       (never)
  nvidia-sdk/                    (never — NVIDIA proprietary)
  launcher.toml                  (has local paths — gitignored)
```

---

## README Template for GitHub

```markdown
## Setup

1. Clone or download [VIctory-ALFRED](https://github.com/ZSlayerHQ/VIctory-ALFRED)
2. Install [Rust](https://rustup.rs)
3. Run the setup script, pointing it at your ALFRED source and game dump:
   ```powershell
   .\setup.ps1 -AlfredSourcePath "C:\path\to\VIctory-ALFRED" `
               -GameDumpPath "E:\dump\game_scarlett_master.exe"
   ```
4. Launch `GrandTheftAutoVI_Loader.exe`

The setup script builds the engine from source, renames it, and configures
all paths automatically. No prebuilt binaries are distributed here.
```

---

## Code Signing (Recommended)

To prevent Windows SmartScreen from blocking your loader exe and to prove
it's genuinely from ViceStarTeam, sign the exe with a certificate.

Options by cost:
| Option | Cost | Trust level |
|--------|------|-------------|
| Self-signed cert | Free | None (SmartScreen still blocks until reputation builds) |
| Certum Open Source | ~$80/yr | EV-equivalent for open source projects |
| SSL.com EV cert | ~$300/yr | Full SmartScreen bypass immediately |

Sign after build:
```powershell
signtool sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 `
    /f "ViceStarTeam.pfx" /p "yourpassword" `
    "GrandTheftAutoVI_Loader.exe"
```

A signed exe from a known publisher is worth more protection than any
obfuscation — Rockstar's lawyers look at network requests and binary
similarity, not script readability.
