<#
.SYNOPSIS
Build a self-contained native WinForms patch EXE on Windows without the .NET SDK.

.DESCRIPTION
Uses the .NET Framework 4.x C# compiler shipped with Windows. The engine and
WinForms UI are native C#; only the pinned overlay text and JSON manifests are
embedded. No PowerShell, Python, or .NET SDK is needed at runtime. No VMware
binaries or base language resources are embedded. The official Workstation
icon is extracted from the installed vmware.exe (or pre-seeded by CI).
#>
[CmdletBinding()]
param(
    [switch]$RegenerateIcon,
    [switch]$NoClean
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$sourceDir = Join-Path $root 'src\InstallerApp'
$iconDir = Join-Path $root '.work\icons'
$icon = Join-Path $iconDir 'vmware-workstation.ico'
$distDir = Join-Path $root 'dist'
$outFile = Join-Path $distDir 'VMwareWorkstation26H2-zhCN-Patch.exe'

$cscCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $cscCandidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $csc) { throw '.NET Framework 4.x csc.exe was not found. Windows PowerShell 5.1 installation is required.' }

if ($RegenerateIcon -or -not (Test-Path -LiteralPath $icon -PathType Leaf)) {
    & (Join-Path $root 'tools\extract_vmware_icon.ps1') -OutDir $iconDir
    if (-not (Test-Path -LiteralPath $icon -PathType Leaf)) { throw 'Failed to extract the VMware Workstation icon.' }
}
if (-not (Test-Path -LiteralPath $distDir)) { New-Item -ItemType Directory -Path $distDir -Force | Out-Null }
if (Test-Path -LiteralPath $outFile) { Remove-Item -LiteralPath $outFile -Force }

$sources = @(
    (Join-Path $sourceDir 'AssemblyInfo.cs'),
    (Join-Path $sourceDir 'Program.cs'),
    (Join-Path $sourceDir 'PatchEngine.cs'),
    (Join-Path $sourceDir 'MainForm.cs')
)
$resources = @(
    @{ Path = (Join-Path $root 'catalogs\zh_CN\base.json'); Name = 'Payload.catalogs.zh_CN.base.json' },
    @{ Path = (Join-Path $root 'catalogs\zh_CN\26H2\manifest.json'); Name = 'Payload.catalogs.zh_CN.26H2.manifest.json' },
    @{ Path = (Join-Path $root 'catalogs\zh_CN\26H2\overrides.vmsg'); Name = 'Payload.catalogs.zh_CN.26H2.overrides.vmsg' },
    @{ Path = (Join-Path $root 'catalogs\zh_CN\26H2\increment.vmsg'); Name = 'Payload.catalogs.zh_CN.26H2.increment.vmsg' },
    @{ Path = (Join-Path $root 'patches\tray\26H2\25993741.json'); Name = 'Payload.tray-patch.json' }
)
foreach ($source in $sources) { if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Source file missing: $source" } }
foreach ($resource in $resources) { if (-not (Test-Path -LiteralPath $resource.Path -PathType Leaf)) { throw "Embedded resource missing: $($resource.Path)" } }

$arguments = New-Object System.Collections.Generic.List[string]
foreach ($arg in @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/debug-',
    '/codepage:65001',
    '/warn:4',
    ('/out:' + $outFile),
    ('/win32icon:' + $icon),
    ('/win32manifest:' + (Join-Path $sourceDir 'app.manifest')),
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Web.Extensions.dll'
)) { $arguments.Add($arg) }
foreach ($resource in $resources) { $arguments.Add(('/resource:{0},{1}' -f $resource.Path, $resource.Name)) }
foreach ($source in $sources) { $arguments.Add($source) }

& $csc @arguments
if ($LASTEXITCODE -ne 0) { throw "csc.exe failed with exit code $LASTEXITCODE" }
if (-not (Test-Path -LiteralPath $outFile -PathType Leaf)) { throw 'Compiler returned success but the EXE is missing.' }

$hash = (Get-FileHash -LiteralPath $outFile -Algorithm SHA256).Hash.ToLowerInvariant()
$sumPath = $outFile + '.sha256'
[IO.File]::WriteAllText($sumPath, ($hash + '  VMwareWorkstation26H2-zhCN-Patch.exe' + "`n"), (New-Object System.Text.UTF8Encoding($false)))
$file = Get-Item -LiteralPath $outFile
Write-Host ('Built: {0}' -f $outFile)
Write-Host ('Size : {0:N0} bytes' -f $file.Length)
Write-Host ('SHA  : {0}' -f $hash)
Write-Host ('File version: {0}' -f $file.VersionInfo.FileVersion)
