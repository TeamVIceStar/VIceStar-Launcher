param([Parameter(Mandatory=$true)][string]$OutputRoot)
$ErrorActionPreference = 'Stop'
$nativeRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$cmake = Get-Command cmake -ErrorAction Stop
$licenseDirectory = Join-Path $OutputRoot 'Licenses'
New-Item -ItemType Directory -Force -Path $licenseDirectory | Out-Null
$licenseSources = @(
    @{ Source = (Join-Path $nativeRoot '..\..\third_party\Universal-Dear-ImGui-Hook\LICENSE'); Name = 'Universal-Dear-ImGui-Hook-MIT.txt' },
    @{ Source = (Join-Path $nativeRoot '..\..\third_party\Universal-Dear-ImGui-Hook\third_party\imgui\LICENSE.txt'); Name = 'Dear-ImGui-MIT.txt' },
    @{ Source = (Join-Path $nativeRoot '..\..\third_party\Universal-Dear-ImGui-Hook\third_party\minhook\LICENSE.txt'); Name = 'MinHook-BSD.txt' },
    @{ Source = (Join-Path $nativeRoot '..\..\third_party\Universal-Dear-ImGui-Hook\third_party\zydis\LICENSE'); Name = 'Zydis-MIT.txt' }
)
foreach ($license in $licenseSources) {
    if (Test-Path -LiteralPath $license.Source) {
        Copy-Item -LiteralPath $license.Source -Destination (Join-Path $licenseDirectory $license.Name) -Force
    }
}
$buildRoot = if (-not [string]::IsNullOrWhiteSpace($env:VICESTAR_BUILD_ROOT)) {
    $env:VICESTAR_BUILD_ROOT
} else {
    Join-Path $env:LOCALAPPDATA 'ViceStar\NativeBuild\SocialClubOverlay'
}

foreach ($arch in @('x64', 'x86')) {
    $platform = if ($arch -eq 'x86') { 'Win32' } else { 'x64' }
    $build = Join-Path $buildRoot $arch
    & $cmake.Source -S $nativeRoot -B $build -A $platform
    if ($LASTEXITCODE -ne 0) { throw "CMake configure failed for $arch ($LASTEXITCODE)." }
    & $cmake.Source --build $build --config Release --parallel
    if ($LASTEXITCODE -ne 0) { throw "Native overlay build failed for $arch ($LASTEXITCODE)." }
    $destination = Join-Path $OutputRoot $arch
    New-Item -ItemType Directory -Force -Path $destination | Out-Null
    Copy-Item -LiteralPath (Join-Path $build 'Release\ViceStarOverlayHook.dll') -Destination $destination -Force
    Copy-Item -LiteralPath (Join-Path $build 'Release\ViceStarOverlayInjector.exe') -Destination $destination -Force
}
