$ErrorActionPreference = 'Stop'

function Invoke-WingetInstall {
    param(
        [Parameter(Mandatory = $true)][string]$Id,
        [string]$Override
    )

    Write-Host "Installing $Id..." -ForegroundColor Cyan
    $arguments = @(
        'install', '--id', $Id, '--exact',
        '--accept-source-agreements', '--accept-package-agreements'
    )
    if ($Override) { $arguments += @('--override', $Override) }
    & winget @arguments
    if ($LASTEXITCODE -ne 0) { throw "winget failed to install $Id (exit $LASTEXITCODE)." }
}

function Invoke-WingetUpgrade {
    param([Parameter(Mandatory = $true)][string]$Id)
    Write-Host "Upgrading $Id..." -ForegroundColor Cyan
    & winget upgrade --id $Id --exact --accept-source-agreements --accept-package-agreements
    if ($LASTEXITCODE -ne 0) { throw "winget could not upgrade $Id. Update it with winget or install the current version manually, then rerun." }
}

function Get-VSWherePath {
    Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
}

function Ensure-VisualStudioWorkloads {
    $vswhere = Get-VSWherePath
    if (Test-Path -LiteralPath $vswhere) {
        $installPath = (& $vswhere -latest -products '*' -property installationPath | Select-Object -First 1)
    } else {
        $installPath = $null
    }

    if ([string]::IsNullOrWhiteSpace($installPath)) {
        Invoke-WingetInstall -Id 'Microsoft.VisualStudio.2022.Community' -Override '--wait --passive --add Microsoft.VisualStudio.Workload.ManagedDesktop --add Microsoft.VisualStudio.Workload.NativeDesktop --includeRecommended'
    } else {
        $installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vs_installer.exe'
        if (-not (Test-Path -LiteralPath $installer)) { throw "Visual Studio Installer was not found at $installer" }
        Write-Host 'Ensuring .NET desktop and C++ desktop workloads are installed...' -ForegroundColor Cyan
        & $installer modify --installPath $installPath --add Microsoft.VisualStudio.Workload.ManagedDesktop --add Microsoft.VisualStudio.Workload.NativeDesktop --includeRecommended --passive --norestart
        if ($LASTEXITCODE -notin 0, 3010) { throw "Visual Studio workload setup failed (exit $LASTEXITCODE)." }
    }
}

function Refresh-ProcessPath {
    $machinePath = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = "$machinePath;$userPath"
    $cargoBin = Join-Path $env:USERPROFILE '.cargo\bin'
    if (Test-Path -LiteralPath $cargoBin) { $env:Path = "$cargoBin;$env:Path" }
}

function Get-MSBuildPath {
    $vswhere = Get-VSWherePath
    if (-not (Test-Path -LiteralPath $vswhere)) { throw 'Visual Studio installation was not found after setup.' }
    $installPath = (& $vswhere -latest -products '*' -property installationPath | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($installPath)) { throw 'Visual Studio installation was not found after setup.' }
    $msbuild = Join-Path $installPath 'MSBuild\Current\Bin\MSBuild.exe'
    if (-not (Test-Path -LiteralPath $msbuild)) { throw "MSBuild was not found at $msbuild" }
    return $msbuild
}

try {
    if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
        throw 'winget is missing. Install App Installer from the Microsoft Store, then run this file again.'
    }

    $sdkList = if (Get-Command dotnet -ErrorAction SilentlyContinue) { & dotnet --list-sdks 2>$null } else { @() }
    if (-not ($sdkList | Where-Object { $_ -match '^8\.' })) {
        Invoke-WingetInstall -Id 'Microsoft.DotNet.SDK.8'
    }
    $cmakeCommand = Get-Command cmake -ErrorAction SilentlyContinue
    $cmakeVersionText = if ($cmakeCommand) { (& cmake --version 2>$null | Select-Object -First 1) } else { '' }
    $cmakeVersion = [version]'0.0'
    $cmakeNeedsInstall = $true
    if ($cmakeVersionText -match 'cmake version\s+(\d+\.\d+(?:\.\d+)?)') {
        $cmakeVersion = [version]::Parse($Matches[1])
        $cmakeNeedsInstall = $cmakeVersion -lt [version]'3.20'
    }
    if (-not $cmakeCommand) {
        Invoke-WingetInstall -Id 'Kitware.CMake'
    } elseif ($cmakeNeedsInstall) {
        Invoke-WingetUpgrade -Id 'Kitware.CMake'
    }
    if (-not (Get-Command rustup -ErrorAction SilentlyContinue)) {
        Invoke-WingetInstall -Id 'Rustlang.Rustup'
    }

    Ensure-VisualStudioWorkloads
    Refresh-ProcessPath

    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw '.NET 8 SDK was installed but dotnet is not available. Close this window, sign out/in if needed, and rerun.' }
    if (-not (Get-Command cmake -ErrorAction SilentlyContinue)) { throw 'CMake was installed but is not available on PATH. Close this window and rerun the setup.' }
    if (-not (Get-Command rustup -ErrorAction SilentlyContinue)) { throw 'Rustup was installed but is not available on PATH. Close this window and rerun the setup.' }

    Write-Host 'Installing Rust targets used by the overlay monitor...' -ForegroundColor Cyan
    & rustup toolchain install stable --profile minimal
    if ($LASTEXITCODE -ne 0) { throw "Rust stable toolchain installation failed (exit $LASTEXITCODE)." }
    & rustup default stable
    if ($LASTEXITCODE -ne 0) { throw "Could not select the Rust stable toolchain (exit $LASTEXITCODE)." }
    & rustup target add x86_64-pc-windows-msvc i686-pc-windows-msvc
    if ($LASTEXITCODE -ne 0) { throw "Rust target installation failed (exit $LASTEXITCODE)." }

    $sdkRoot = $null
    $savedSdkRoot = [Environment]::GetEnvironmentVariable('DISCORD_SOCIAL_SDK_ROOT', 'User')
    if ($savedSdkRoot) {
        Write-Host "Saved Discord SDK path: $savedSdkRoot"
        $answer = Read-Host 'Enter a different SDK folder, press Enter to keep it, or type FALLBACK to use the bundled RPC helper'
        if ([string]::IsNullOrWhiteSpace($answer)) { $sdkRoot = $savedSdkRoot }
        elseif ($answer.Trim().ToUpperInvariant() -eq 'FALLBACK') {
            [Environment]::SetEnvironmentVariable('DISCORD_SOCIAL_SDK_ROOT', $null, 'User')
            $sdkRoot = $null
        }
        else { $sdkRoot = $answer.Trim().Trim('"') }
    } else {
        Write-Host 'The full Discord Social SDK is optional; the bundled RPC helper works without it.'
        $answer = Read-Host 'Paste the extracted SDK folder path to rebuild the RPC helper, or press Enter to use the bundled fallback'
        if (-not [string]::IsNullOrWhiteSpace($answer)) { $sdkRoot = $answer.Trim().Trim('"') }
    }

    if ($sdkRoot) {
        $sdkRoot = [IO.Path]::GetFullPath($sdkRoot)
        $requiredSdkFiles = @(
            'include\discordpp.h',
            'lib\release\discord_partner_sdk.lib',
            'bin\release\discord_partner_sdk.dll'
        )
        foreach ($relativeFile in $requiredSdkFiles) {
            if (-not (Test-Path -LiteralPath (Join-Path $sdkRoot $relativeFile) -PathType Leaf)) {
                throw "That folder does not look like the extracted Discord Social SDK. Missing: $relativeFile"
            }
        }
        [Environment]::SetEnvironmentVariable('DISCORD_SOCIAL_SDK_ROOT', $sdkRoot, 'User')
        $env:DISCORD_SOCIAL_SDK_ROOT = $sdkRoot
        Write-Host 'Discord SDK path saved for future terminals and Visual Studio sessions.' -ForegroundColor Green
    } else {
        $env:DISCORD_SOCIAL_SDK_ROOT = Join-Path $env:TEMP 'ViceStar-UseBundledDiscordRuntime'
        Write-Host 'Using the included Discord helper and runtime DLL.' -ForegroundColor Green
    }

    $repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
    $hostExe = Join-Path $repoRoot 'Native\DiscordPresenceHost\runtime\DiscordPresenceHost.exe'
    $runtimeDll = Join-Path $repoRoot 'Native\DiscordPresenceHost\runtime\discord_partner_sdk.dll'
    foreach ($runtime in @($hostExe, $runtimeDll)) {
        if (-not (Test-Path -LiteralPath $runtime -PathType Leaf)) { throw "Required bundled Discord RPC fallback is missing: $runtime" }
    }

    Write-Host 'Ensuring patch archives are present...' -ForegroundColor Cyan
    & (Join-Path $PSScriptRoot 'DownloadPatches.ps1') -PatchesDir (Join-Path $repoRoot 'RockstarGamesLauncher\Resources\Patches')
    if ($LASTEXITCODE -ne 0) { throw "Patch download/extraction failed (exit $LASTEXITCODE)." }

    $msbuild = Get-MSBuildPath
    Write-Host 'Building RockstarGamesLauncher.sln (Release | Any CPU)...' -ForegroundColor Cyan
    & $msbuild (Join-Path $repoRoot 'RockstarGamesLauncher.sln') /m /p:Configuration=Release '/p:Platform=Any CPU' /restore
    if ($LASTEXITCODE -ne 0) { throw "Release build failed (MSBuild exit $LASTEXITCODE)." }

    $output = Join-Path $repoRoot 'RockstarGamesLauncher\bin\Release\net8.0-windows'
    Write-Host "Build completed. Output: $output" -ForegroundColor Green
    exit 0
} catch {
    Write-Host "`nSetup/build error: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
