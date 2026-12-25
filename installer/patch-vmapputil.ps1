# Hidden helper for Preferences category titles and OK/Cancel/Help buttons. ASCII-only.
param(
    [Parameter(Mandatory=$true)][ValidateSet('Apply','Restore')][string]$Mode,
    [Parameter(Mandatory=$true)][string]$TargetPath,
    [Parameter(Mandatory=$true)][string]$PayloadPath,
    [Parameter(Mandatory=$true)][string]$BackupPath
)
$ErrorActionPreference='Stop'
$original='72f806d214e37ea2330c4a27b53fd30066115ce9c3e044203874ed816db2677b'
$patched='38dddc110039821aa0c7c6b43b73e1d76fb9d38ae168d43d8325c05335f2678c'
function Get-Sha([string]$p){ (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant() }
function Assert-Pin([string]$p,[string]$pin,[string]$label){ if(-not(Test-Path -LiteralPath $p -PathType Leaf)){throw "$label missing: $p"};$h=Get-Sha $p;if($h -ne $pin){throw "$label SHA-256 mismatch: $h"} }
try {
    $cur=Get-Sha $TargetPath
    if($Mode -eq 'Apply'){
        Assert-Pin $TargetPath $original 'vmapputil target'
        Assert-Pin $PayloadPath $patched 'vmapputil localized payload'
        if($cur -eq $patched){ Assert-Pin $BackupPath $original 'Original vmapputil backup'; Write-Output 'Preferences localization already applied.'; exit 0 }
        $dir=Split-Path -Parent $BackupPath;if($dir -and -not(Test-Path -LiteralPath $dir -PathType Container)){New-Item -ItemType Directory -Path $dir -Force|Out-Null}
        if(Test-Path -LiteralPath $BackupPath -PathType Leaf){Assert-Pin $BackupPath $original 'Existing vmapputil backup'}else{Copy-Item -LiteralPath $TargetPath -Destination $BackupPath -Force;Assert-Pin $BackupPath $original 'New vmapputil backup'}
        $tmp=$TargetPath+'.l10n-apputil-'+[Guid]::NewGuid().ToString('N')
        try { Copy-Item -LiteralPath $PayloadPath -Destination $tmp -Force; Assert-Pin $tmp $patched 'Temporary localized vmapputil'; try{[IO.File]::Replace($tmp,$TargetPath,$null)}catch{Copy-Item -LiteralPath $tmp -Destination $TargetPath -Force}; Assert-Pin $TargetPath $patched 'Installed localized vmapputil' }
        finally { if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue} }
        Write-Output 'Preferences localization applied.'
    } elseif($Mode -eq 'Restore'){
        if(-not(Test-Path -LiteralPath $BackupPath -PathType Leaf)){ if($cur -eq $original){Write-Output 'vmapputil already original.';exit 0}; throw "Original vmapputil backup missing: $BackupPath" }
        Assert-Pin $BackupPath $original 'Original vmapputil backup'
        if($cur -eq $patched){ try{[IO.File]::Replace($BackupPath,$TargetPath,$null)}catch{Copy-Item -LiteralPath $BackupPath -Destination $TargetPath -Force} }
        Assert-Pin $TargetPath $original 'Restored vmapputil'
        if(Test-Path -LiteralPath $BackupPath){Remove-Item -LiteralPath $BackupPath -Force}
        Write-Output 'Original vmapputil restored.'
    }
    exit 0
} catch { Write-Error $_; exit 1 }
