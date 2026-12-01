<#
    ViceStarTeam — Quick protect runner.
    Edit $Key below, then run this whenever setup.ps1 changes.
    OUTPUT goes to the repo root as setup_protected.ps1
#>

$Key    = "CHANGE_THIS_TO_YOUR_SECRET_KEY"   # <-- only you should know this
$Input  = "$PSScriptRoot\..\docs\setup.ps1"
$Output = "$PSScriptRoot\..\setup_protected.ps1"
$Junk   = 24   # number of junk functions — bump this to make file look fuller

& "$PSScriptRoot\Protect-Script.ps1" `
    -InputScript $Input `
    -Key         $Key   `
    -Output      $Output `
    -JunkFunctionCount $Junk
