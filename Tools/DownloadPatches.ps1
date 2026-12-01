param(
    [string]$PatchesDir = (Join-Path $PSScriptRoot '..\RockstarGamesLauncher\Resources\Patches'),
    [string]$MediaFireUrl = 'https://www.mediafire.com/file/g5owahzjid1xe96/Patches.rar/file',
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

$PatchesDir = [IO.Path]::GetFullPath($PatchesDir)
$expectedZips = @(
    'GTAIII-DE.zip',
    'GTAIV.zip',
    'GTAV-Enhanced.zip',
    'RDR2.zip',
    'SA-DE.zip'
)

function Test-PatchesPresent {
    param([string]$Directory, [string[]]$Files)
    if (-not (Test-Path -LiteralPath $Directory -PathType Container)) {
        return $false
    }
    foreach ($file in $Files) {
        $fullPath = Join-Path $Directory $file
        if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) {
            return $false
        }
        if ((Get-Item -LiteralPath $fullPath).Length -le 0) {
            return $false
        }
    }
    return $true
}

function Find-RarExtractor {
    $sevenZipCandidates = @(
        (Get-Command 7z -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1),
        (Join-Path $env:ProgramFiles '7-Zip\7z.exe'),
        (Join-Path ${env:ProgramFiles(x86)} '7-Zip\7z.exe')
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) }

    if ($sevenZipCandidates) {
        return @{ Type = '7z'; Path = ($sevenZipCandidates | Select-Object -First 1) }
    }

    $unrarCandidates = @(
        (Get-Command unrar -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1),
        (Join-Path $env:ProgramFiles 'WinRAR\UnRAR.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'WinRAR\UnRAR.exe')
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) }

    if ($unrarCandidates) {
        return @{ Type = 'unrar'; Path = ($unrarCandidates | Select-Object -First 1) }
    }

    return $null
}

function Get-MediaFireDirectUrl {
    param([string]$PageUrl)

    $headers = @{
        'User-Agent' = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36'
    }
    $response = Invoke-WebRequest -Uri $PageUrl -Headers $headers -UseBasicParsing
    $html = $response.Content

    if ($html -match 'href="(https://download[^"]+)"') {
        return $Matches[1]
    }
    if ($html -match 'data-scrambled-url="([^"]+)"') {
        $bytes = [Convert]::FromBase64String($Matches[1])
        return [Text.Encoding]::UTF8.GetString($bytes)
    }

    throw "Could not find a direct MediaFire download link on $PageUrl"
}

if (-not $Force -and (Test-PatchesPresent -Directory $PatchesDir -Files $expectedZips)) {
    Write-Host "All patch archives are already present in $PatchesDir" -ForegroundColor Green
    exit 0
}

if (-not (Test-Path -LiteralPath $PatchesDir -PathType Container)) {
    New-Item -ItemType Directory -Path $PatchesDir -Force | Out-Null
}

$extractor = Find-RarExtractor
if (-not $extractor -and (Get-Command winget -ErrorAction SilentlyContinue)) {
    Write-Host '7-Zip / UnRAR not found. Installing 7-Zip via winget...' -ForegroundColor Cyan
    & winget install --id 7zip.7zip --exact --accept-source-agreements --accept-package-agreements
    if ($LASTEXITCODE -eq 0) {
        $extractor = Find-RarExtractor
    }
}

if (-not $extractor) {
    throw 'A RAR extractor (7-Zip or WinRAR/UnRAR) is required to extract Patches.rar. Install 7-Zip from https://www.7-zip.org/ and rerun.'
}

$tempRar = Join-Path $env:TEMP ("ViceStar-Patches-{0}.rar" -f [Guid]::NewGuid().ToString('N'))

try {
    Write-Host "Resolving MediaFire download link from $MediaFireUrl..." -ForegroundColor Cyan
    $directUrl = Get-MediaFireDirectUrl -PageUrl $MediaFireUrl

    Write-Host "Downloading Patches.rar..." -ForegroundColor Cyan
    $curl = Get-Command curl.exe -ErrorAction SilentlyContinue
    if ($curl) {
        & $curl.Source -fL --retry 3 --retry-delay 2 -o $tempRar $directUrl
        if ($LASTEXITCODE -ne 0) {
            throw "curl failed to download Patches.rar (exit $LASTEXITCODE)."
        }
    } else {
        Invoke-WebRequest -Uri $directUrl -OutFile $tempRar -UseBasicParsing
    }

    if (-not (Test-Path -LiteralPath $tempRar -PathType Leaf) -or (Get-Item -LiteralPath $tempRar).Length -lt 1048576) {
        throw "Downloaded file $tempRar is missing or unexpectedly small."
    }

    Write-Host "Extracting Patches.rar into $PatchesDir..." -ForegroundColor Cyan
    if ($extractor.Type -eq '7z') {
        & $extractor.Path x -y "-o$PatchesDir" $tempRar
        if ($LASTEXITCODE -ne 0) {
            throw "7-Zip extraction failed (exit $LASTEXITCODE)."
        }
    } else {
        & $extractor.Path x -o+ -y $tempRar "$PatchesDir\"
        if ($LASTEXITCODE -ne 0) {
            throw "UnRAR extraction failed (exit $LASTEXITCODE)."
        }
    }

    if (-not (Test-PatchesPresent -Directory $PatchesDir -Files $expectedZips)) {
        throw "Extraction completed, but one or more expected patch .zip files are missing in $PatchesDir"
    }

    Write-Host "Patches downloaded and extracted to $PatchesDir" -ForegroundColor Green
} finally {
    if (Test-Path -LiteralPath $tempRar -PathType Leaf) {
        Remove-Item -LiteralPath $tempRar -Force -ErrorAction SilentlyContinue
    }
}
