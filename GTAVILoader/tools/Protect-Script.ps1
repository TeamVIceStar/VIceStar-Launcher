#Requires -Version 5.1
<#
.SYNOPSIS
    ViceStarTeam Script Protector -- AES-256 encrypt + junk-pad a PowerShell script.
    Only your key decrypts it. Ship the output; keep this tool and the key private.

.EXAMPLE
    .\Protect-Script.ps1 -InputScript ..\docs\setup.ps1 `
                         -Key "ViceStarTeamSecretKey2026!" `
                         -Output ..\setup_protected.ps1
#>

param(
    [Parameter(Mandatory)] [string] $InputScript,
    [Parameter(Mandatory)] [string] $Key,
    [Parameter(Mandatory)] [string] $Output,
    [int] $JunkFunctionCount = 20
)

Set-StrictMode  -Version Latest
$ErrorActionPreference = 'Stop'

# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

function Get-RandName {
    $pre = @('_svc','_drv','_sys','_io','_net','_buf','_mem','_ctx',
             '_ref','_obj','_node','_proc','_kern','_alloc','_cache',
             '_hal','_mm','_pte','_dpc','_irp','_mdl','_idt','_gdt')
    $suf = @('Init','Flush','Scan','Probe','Exec','Load','Free','Poll',
             'Bind','Link','Map','Sync','Push','Pull','Tick','Walk',
             'Pack','Sort','Hash','Find','Open','Lock','Drop','Trim')
    return (($pre | Get-Random) + ($suf | Get-Random) + (Get-Random -Min 10 -Max 9999))
}

function New-JunkBlock {
    param([int]$N)
    $sb   = New-Object System.Text.StringBuilder
    $adj  = @('volatile','residual','orphaned','deferred','stale',
              'transient','ambient','peripheral','auxiliary','latent',
              'ephemeral','defunct','suspended','recycled','pending')
    $noun = @('descriptor','manifest','registry','channel','arbiter',
              'sentinel','payload','vector','segment','handle',
              'dispatcher','allocator','scheduler','resolver','broker')

    for ($i = 0; $i -lt $N; $i++) {
        $fn  = Get-RandName
        $v1  = '_' + ([System.IO.Path]::GetRandomFileName() -replace '\.','')
        $v2  = '_' + ([System.IO.Path]::GetRandomFileName() -replace '\.','')
        $v3  = '_' + ([System.IO.Path]::GetRandomFileName() -replace '\.','')
        $a   = $adj  | Get-Random
        $n2  = $noun | Get-Random
        $m1  = Get-Random -Min 0x1000 -Max 0xFFFF
        $m2  = Get-Random -Min 100    -Max 99999
        $m3  = Get-Random -Min 2      -Max 127
        $hex = '0x{0:X4}' -f $m1
        $tag = "$a-$n2-$m2"

        [void]$sb.AppendLine("function $fn {")
        [void]$sb.AppendLine("    param([byte[]] `$$v1)")
        [void]$sb.AppendLine("    [int]    `$$v2 = $hex")
        [void]$sb.AppendLine("    [string] `$$v3 = '$tag'")
        [void]$sb.AppendLine("    if (`$$v1.Length -eq 0) { return `$$v2 }")
        [void]$sb.AppendLine("    foreach (`$_b in `$$v1) {")
        [void]$sb.AppendLine("        `$$v2 = (`$$v2 -bxor `$_b) * $m3")
        [void]$sb.AppendLine("        if (`$$v2 -gt 0x7FFFFFFF) { `$$v2 = `$$v2 -band 0x7FFFFFFF }")
        [void]$sb.AppendLine("    }")
        [void]$sb.AppendLine("    return `$$v2")
        [void]$sb.AppendLine("}")
        [void]$sb.AppendLine("")
    }
    # Dead hashtables
    for ($i = 0; $i -lt [Math]::Ceiling($N / 3); $i++) {
        $v  = '_' + ([System.IO.Path]::GetRandomFileName() -replace '\.','')
        $k1 = [System.IO.Path]::GetRandomFileName() -replace '\.',''
        $k2 = [System.IO.Path]::GetRandomFileName() -replace '\.',''
        $r  = Get-Random -Min 1 -Max 65535
        [void]$sb.AppendLine("`$$v = @{ '$k1' = '$k2'; 'ref' = $r }")
    }
    return $sb.ToString()
}

# ---------------------------------------------------------------------------
# Encrypt
# ---------------------------------------------------------------------------

Write-Host '[*] Reading input...' -ForegroundColor Cyan
$plain    = [System.IO.File]::ReadAllText($InputScript, [System.Text.Encoding]::UTF8)
$rawBytes = [System.Text.Encoding]::UTF8.GetBytes($plain)

Write-Host '[*] Encrypting AES-256-CBC...' -ForegroundColor Cyan

$sha    = [System.Security.Cryptography.SHA384]::Create()
$km     = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($Key))

$aes          = [System.Security.Cryptography.Aes]::Create()
$aes.Mode     = [System.Security.Cryptography.CipherMode]::CBC
$aes.Padding  = [System.Security.Cryptography.PaddingMode]::PKCS7
$aes.KeySize  = 256
$aes.Key      = $km[0..31]
$aes.IV       = $km[32..47]

$enc    = $aes.CreateEncryptor()
$cipher = $enc.TransformFinalBlock($rawBytes, 0, $rawBytes.Length)
$b64    = [Convert]::ToBase64String($cipher)
$aes.Dispose()

# Key embedded as int array (not plaintext string)
$keyInts = ($Key.ToCharArray() | ForEach-Object { [int][char]$_ }) -join ','

# ---------------------------------------------------------------------------
# Junk
# ---------------------------------------------------------------------------

Write-Host "[*] Generating $JunkFunctionCount junk functions..." -ForegroundColor Cyan
$topN    = [Math]::Ceiling($JunkFunctionCount * 0.45)
$botN    = $JunkFunctionCount - $topN
$junkTop = New-JunkBlock -N $topN
$junkBot = New-JunkBlock -N $botN

# ---------------------------------------------------------------------------
# Build stub using string concatenation (avoids here-string parse edge cases)
# ---------------------------------------------------------------------------

Write-Host '[*] Assembling protected stub...' -ForegroundColor Cyan

$year  = (Get-Date).Year
$lines = [System.Collections.Generic.List[string]]::new()

$lines.Add('# ViceStarTeam Initialization Module')
$lines.Add("# Protected -- ViceStarTeam (c) $year. All rights reserved.")
$lines.Add('# Unauthorized redistribution or resale is prohibited.')
$lines.Add('')
$lines.Add($junkTop)
$lines.Add('')
$lines.Add('function Invoke-VST_Bootstrap {')
$lines.Add('    $__m = ' + "'$b64'")
$lines.Add('    $__c = @(' + $keyInts + ')')
$lines.Add('    $__p = -join ($__c | ForEach-Object { [char]$_ })')
$lines.Add('    $__h = [System.Security.Cryptography.SHA384]::Create()')
$lines.Add('    $__k = $__h.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($__p))')
$lines.Add('    $__a = [System.Security.Cryptography.Aes]::Create()')
$lines.Add('    $__a.Mode    = [System.Security.Cryptography.CipherMode]::CBC')
$lines.Add('    $__a.Padding = [System.Security.Cryptography.PaddingMode]::PKCS7')
$lines.Add('    $__a.KeySize = 256')
$lines.Add('    $__a.Key     = $__k[0..31]')
$lines.Add('    $__a.IV      = $__k[32..47]')
$lines.Add('    $__d = $__a.CreateDecryptor()')
$lines.Add('    $__r = [Convert]::FromBase64String($__m)')
$lines.Add('    $__x = $__d.TransformFinalBlock($__r, 0, $__r.Length)')
$lines.Add('    $__a.Dispose()')
$lines.Add('    $__s = [System.Text.Encoding]::UTF8.GetString($__x)')
$lines.Add('    Invoke-Expression $__s')
$lines.Add('}')
$lines.Add('')
$lines.Add('Invoke-VST_Bootstrap')
$lines.Add('')
$lines.Add($junkBot)

$stub = $lines -join [Environment]::NewLine

# ---------------------------------------------------------------------------
# Write
# ---------------------------------------------------------------------------

[System.IO.File]::WriteAllText($Output, $stub, [System.Text.Encoding]::UTF8)

$inKB  = [Math]::Round((Get-Item $InputScript).Length / 1KB, 1)
$outKB = [Math]::Round((Get-Item $Output).Length      / 1KB, 1)

Write-Host ''
Write-Host '[+] Done.' -ForegroundColor Green
Write-Host "    Input  : $InputScript ($inKB KB)"  -ForegroundColor Gray
Write-Host "    Output : $Output ($outKB KB)"      -ForegroundColor Gray
Write-Host "    Ratio  : ${inKB}KB -> ${outKB}KB"  -ForegroundColor Gray
Write-Host '    Key    : [keep private]'            -ForegroundColor Yellow
Write-Host ''
Write-Host '    Ship the output file. Without the key the payload is unreadable.' -ForegroundColor Cyan
