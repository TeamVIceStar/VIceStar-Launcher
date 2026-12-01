param(
    [Parameter(Mandatory = $true)]
    [string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
$sourceRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\ViceStarDLL'))
$cmake = Get-Command cmake -ErrorAction Stop

# Let CMake locate MSVC from the installed Visual Studio instance. No hardcoded
# VS edition, install path, or Developer Prompt environment is required.
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path -LiteralPath $vswhere)) {
    throw 'vswhere.exe was not found. Install Visual Studio with the C++ desktop workload.'
}
$vsVersion = & $vswhere -latest -products '*' -property installationVersion
if ([string]::IsNullOrWhiteSpace($vsVersion)) {
    throw 'No Visual Studio installation was found. Install the C++ desktop workload.'
}
$vsMajor = [int]($vsVersion.Split('.')[0])
$generator = switch ($vsMajor) {
    18 { 'Visual Studio 18 2026' }
    17 { 'Visual Studio 17 2022' }
    default { throw "Unsupported Visual Studio major version $vsMajor. Set VICESTAR_CMAKE_GENERATOR to a supported CMake generator." }
}
if (-not [string]::IsNullOrWhiteSpace($env:VICESTAR_CMAKE_GENERATOR)) {
    $generator = $env:VICESTAR_CMAKE_GENERATOR
}

$buildBase = if (-not [string]::IsNullOrWhiteSpace($env:VICESTAR_BUILD_ROOT)) {
    [System.IO.Path]::GetFullPath($env:VICESTAR_BUILD_ROOT)
} else {
    Join-Path $env:LOCALAPPDATA 'ViceStar\NativeBuild'
}
$buildRoot = Join-Path $buildBase ('ViceStarDLL-vs' + $vsMajor)

& $cmake.Source -S $sourceRoot -B $buildRoot -G $generator -A x64 `
    -DVICESTAR_BUILD_TESTS=OFF `
    -DVICESTAR_CLANG_TIDY=OFF `
    -DVICESTAR_PROTO_PREGEN=ON
if ($LASTEXITCODE -ne 0) { throw "ViceStarDLL CMake configure failed ($LASTEXITCODE)." }

& $cmake.Source --build $buildRoot --config Release --parallel
if ($LASTEXITCODE -ne 0) { throw "ViceStarDLL build failed ($LASTEXITCODE)." }

$outputRoot = [System.IO.Path]::GetFullPath($OutputRoot)
New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null
$coreDll = Join-Path $buildRoot 'out\Release\ViceStarCore.dll'
$payloadDll = Join-Path $buildRoot 'out\Release\ViceStarPayload.dll'
$xinputDll = Join-Path $buildRoot 'out\Release\xinput1_4.dll'
foreach ($required in @($coreDll, $payloadDll, $xinputDll)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) {
        throw "Expected ViceStarDLL build output is missing: $required"
    }
    Copy-Item -LiteralPath $required -Destination $outputRoot -Force
}
Write-Host "ViceStarCore and XInput runtime files copied to: $outputRoot"
