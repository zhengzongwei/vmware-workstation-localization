<#
.SYNOPSIS
Build the native NSIS-style wizard edition of the VMware Workstation 26H2 patch.

.DESCRIPTION
Compiles the native PatchEngine plus the Welcome -> Installing -> Finish wizard.
The icon/logo comes from the installed VMware Workstation executable (extracted
locally into ignored .work\icons), so it matches the official application.
The previously delivered one-click EXE is intentionally not rebuilt here; it
remains in dist and in Git history exactly as shipped.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$engineDir = Join-Path $root 'src\InstallerApp'
$wizardDir = Join-Path $root 'src\InstallerWizard'
$iconDir = Join-Path $root '.work\icons'
$iconFile = Join-Path $iconDir 'vmware-workstation.ico'
$logoPng = Join-Path $iconDir 'vmware-icon-64.png'
$distDir = Join-Path $root 'dist'
$output = Join-Path $distDir 'VMwareWorkstation26H2-zhCN-Wizard.exe'

$csc = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $csc) { throw '.NET Framework 4.x csc.exe was not found.' }

if (-not (Test-Path -LiteralPath $iconFile -PathType Leaf) -or -not (Test-Path -LiteralPath $logoPng -PathType Leaf)) {
    & (Join-Path $root 'tools\extract_vmware_icon.ps1') -OutDir $iconDir
    if (-not (Test-Path -LiteralPath $iconFile -PathType Leaf) -or -not (Test-Path -LiteralPath $logoPng -PathType Leaf)) {
        throw 'Failed to extract the VMware Workstation icon.'
    }
}
if (-not (Test-Path -LiteralPath $distDir)) { New-Item -ItemType Directory -Path $distDir -Force | Out-Null }
if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Force }

$sources = @(
    (Join-Path $engineDir 'PatchEngine.cs'),
    (Join-Path $wizardDir 'AssemblyInfo.cs'),
    (Join-Path $wizardDir 'Program.cs'),
    (Join-Path $wizardDir 'WizardForm.cs')
)
$resources = @(
    @{ Path = (Join-Path $root 'catalogs\zh_CN\base.json'); Name = 'Payload.catalogs.zh_CN.base.json' },
    @{ Path = (Join-Path $root 'catalogs\zh_CN\26H2\manifest.json'); Name = 'Payload.catalogs.zh_CN.26H2.manifest.json' },
    @{ Path = (Join-Path $root 'catalogs\zh_CN\26H2\overrides.vmsg'); Name = 'Payload.catalogs.zh_CN.26H2.overrides.vmsg' },
    @{ Path = (Join-Path $root 'catalogs\zh_CN\26H2\increment.vmsg'); Name = 'Payload.catalogs.zh_CN.26H2.increment.vmsg' },
    @{ Path = (Join-Path $root 'patches\tray\26H2\25993741.json'); Name = 'Payload.tray-patch.json' },
    @{ Path = $logoPng; Name = 'Wizard.logo64.png' }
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
    ('/out:' + $output),
    ('/win32icon:' + $iconFile),
    ('/win32manifest:' + (Join-Path $engineDir 'app.manifest')),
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
if (-not (Test-Path -LiteralPath $output -PathType Leaf)) { throw 'Compiler returned success but the wizard EXE is missing.' }

$hash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText(($output + '.sha256'), ("{0}  {1}`n" -f $hash, [IO.Path]::GetFileName($output)), (New-Object System.Text.UTF8Encoding($false)))
$file = Get-Item -LiteralPath $output
Write-Host ('Built: {0}' -f $output)
Write-Host ('Size : {0:N0} bytes' -f $file.Length)
Write-Host ('SHA  : {0}' -f $hash)
Write-Host ('File version: {0}' -f $file.VersionInfo.FileVersion)
