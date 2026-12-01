# verify_version.ps1
# Post-build check: confirms the compiled DLL carries the expected Windows
# version resource. Called by CMake's attach_version_resource() function.
#
# Usage:
#   verify_version.ps1 -TargetFile <path-to-dll> -ExpectedVersion <x.y.z>

param(
    [Parameter(Mandatory)][string]$TargetFile,
    [Parameter(Mandatory)][string]$ExpectedVersion
)

if (-not (Test-Path $TargetFile)) {
    Write-Error "verify_version: target file not found: $TargetFile"
    exit 1
}

$info = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($TargetFile)
$actual = "$($info.FileMajorPart).$($info.FileMinorPart).$($info.FileBuildPart)"

if ($actual -ne $ExpectedVersion) {
    Write-Error "verify_version: version mismatch in '$TargetFile': expected $ExpectedVersion, got $actual"
    exit 1
}

Write-Host "verify_version: OK $TargetFile @ $actual"
exit 0
