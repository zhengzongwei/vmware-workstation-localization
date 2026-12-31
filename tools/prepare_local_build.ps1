<#
.SYNOPSIS
Prepare and optionally build all localization artifacts from the user's own resources.
.DESCRIPTION
BYO resources: the user supplies an installed Workstation 26H2 directory and a
licensed copy of the three legacy zh_CN base files. No vendor binary is bundled
in this repository. Generated inputs are ignored by Git and stay local.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$WorkstationDir,
    [string]$BaseDir='',
    [string]$Python='py',
    [switch]$PrepareOnly
)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$WorkstationDir=(Resolve-Path -LiteralPath $WorkstationDir).Path
$inputs=@('vmware-tray.exe','vmnetcfg.exe','vmapputil.dll','vmware.exe')
foreach($name in $inputs){if(-not(Test-Path -LiteralPath (Join-Path $WorkstationDir $name) -PathType Leaf)){throw "Required installed file is missing from your licensed Workstation: $name"}}
$baseDest=Join-Path $root 'catalogs\zh_CN\base'
New-Item -ItemType Directory -Path $baseDest -Force|Out-Null
if($BaseDir){
    $BaseDir=(Resolve-Path -LiteralPath $BaseDir).Path
    foreach($name in @('vmware.vmsg','vmui-zh_CN.dll','vmappsdk-zh_CN.dll')){Copy-Item -LiteralPath (Join-Path $BaseDir $name) -Destination (Join-Path $baseDest $name) -Force}
} else {
    Write-Host 'Using the bundled catalogs\zh_CN\base files from this repository...'
    foreach($name in @('vmware.vmsg','vmui-zh_CN.dll','vmappsdk-zh_CN.dll')){if(-not(Test-Path -LiteralPath (Join-Path $baseDest $name) -PathType Leaf)){throw "Bundled base file missing: $name"}}
}
Write-Host 'Staging original recovery copies from the user-owned installation...'
$trayDir=Join-Path $root 'patches\tray\26H2';$vnetDir=Join-Path $root 'patches\vnetcfg\26H2';$appDir=Join-Path $root 'patches\vmapputil\26H2'
foreach($d in @($trayDir,$vnetDir,$appDir)){New-Item -ItemType Directory -Path $d -Force|Out-Null}
Copy-Item -LiteralPath (Join-Path $WorkstationDir 'vmware-tray.exe') -Destination (Join-Path $trayDir 'vmware-tray-original.exe') -Force
Copy-Item -LiteralPath (Join-Path $WorkstationDir 'vmnetcfg.exe') -Destination (Join-Path $vnetDir 'vmnetcfg-original.exe') -Force
Copy-Item -LiteralPath (Join-Path $WorkstationDir 'vmapputil.dll') -Destination (Join-Path $appDir 'vmapputil-original.dll') -Force
Write-Host 'Generating tray patch from your original executable (requires PyPI pefile at build time)...'
& $Python (Join-Path $root 'tools\tray_patch.py') build --source (Join-Path $WorkstationDir 'vmware-tray.exe') --output (Join-Path $trayDir '25993741.json')
if($LASTEXITCODE -ne 0){throw 'Tray patch generation failed. Install pefile with: py -m pip install pefile'}
Write-Host 'Generating Virtual Network Editor patch from your original executable...'
& $Python (Join-Path $root 'tools\vnetcfg_patch.py') build --source (Join-Path $WorkstationDir 'vmnetcfg.exe') --output (Join-Path $vnetDir '25993741.json')
if($LASTEXITCODE -ne 0){throw 'Virtual Network Editor patch generation failed.'}
Write-Host 'Generating localized vmapputil.dll from your original DLL and repository text resources...'
& $Python (Join-Path $root 'tools\vmapputil_patch.py') --original (Join-Path $WorkstationDir 'vmapputil.dll') --output (Join-Path $appDir 'vmapputil.dll')
if($LASTEXITCODE -ne 0){throw 'vmapputil patch generation failed. Check original file SHA-256 and version 26H2 build-25993741.'}
Write-Host 'All local inputs are ready under ignored build paths.'
if($PrepareOnly){return}
Write-Host 'Building native Patch and Wizard...'
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1');if($LASTEXITCODE -ne 0){throw 'build.ps1 failed'}
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build-wizard.ps1');if($LASTEXITCODE -ne 0){throw 'build-wizard.ps1 failed'}
Write-Host 'Building complete Inno Setup installer...'
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build-inno.ps1') -KeysFile (Join-Path $root 'catalogs\zh_CN\26H2\keys.txt') -Python $Python
if($LASTEXITCODE -ne 0){throw 'build-inno.ps1 failed. Install Inno Setup 6.7.3 first.'}
Write-Host 'Done. Your build is under dist\ and stays local.'
