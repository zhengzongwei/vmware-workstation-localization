<#
.SYNOPSIS
Build the offline VMware Workstation 26H2 Simplified Chinese patch with Inno Setup.

.DESCRIPTION
Stages the pinned base resources plus 26H2 overlays under .work\inno-build,
validates the merged catalog with tools/check_catalog.py, prepares the official
icon assets (from an installed vmware.exe or pre-seeded by CI), paints the
purple setup sidebar, then compiles installer\VMwareWorkstation26H2-zhCN.iss
with ISCC.

Output: dist\VMwareWorkstation26H2-zhCN-Setup.exe (+ .sha256).
The EXE embeds the archived 17.6.4 base resources for offline personal use and
is ignored by Git. Requires Inno Setup 6 (ISCC.exe), Python 3, PowerShell 5.1+.
By default official ja/es/fr catalogs from an installed VMware are cross-checked.
On CI pass -KeysFile catalogs\zh_CN\26H2\keys.txt to use the ordered key-only
inventory; the merged catalog SHA-256 and size remain strictly pinned.
#>
[CmdletBinding()]
param(
    [string]$MakeISCC = '',
    [string]$BaseDir = '',
    [string]$Python = '',
    [string]$KeysFile = ''
)

$ErrorActionPreference = 'Stop'
try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 } catch { }
$root = $PSScriptRoot
$work = Join-Path $root '.work'
$stageRoot = Join-Path $work 'inno-build'
$stageMessages = Join-Path $stageRoot 'payload\messages\zh_CN'
$iconDir = Join-Path $work 'icons'
$icon = Join-Path $iconDir 'vmware-workstation.ico'
$smallImage = Join-Path $iconDir 'vmware-icon-64.png'
$sidebar = Join-Path $iconDir 'setup-sidebar.bmp'
$iss = Join-Path $root 'installer\VMwareWorkstation26H2-zhCN.iss'
$language = Join-Path $root 'installer\languages\ChineseSimplified.isl'
$dist = Join-Path $root 'dist'
$output = Join-Path $dist 'VMwareWorkstation26H2-zhCN-Setup.exe'

function Get-Sha256([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

# ---------- 1. Locate Inno Setup compiler ----------
$iscc = $null
if ($MakeISCC) {
    if (Test-Path -LiteralPath $MakeISCC -PathType Leaf) { $iscc = (Resolve-Path -LiteralPath $MakeISCC).Path }
    else { throw "ISCC.exe not found: $MakeISCC" }
}
if (-not $iscc -and $env:ISCC -and (Test-Path -LiteralPath $env:ISCC -PathType Leaf)) { $iscc = $env:ISCC }
if (-not $iscc) {
    $fromPath = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($fromPath) { $iscc = $fromPath.Source }
}
if (-not $iscc) {
    foreach ($candidate in @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    )) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { $iscc = $candidate; break }
    }
}
if (-not $iscc) { throw 'Inno Setup 6 ISCC.exe was not found. Install Inno Setup 6 or pass -MakeISCC <path>.' }
Write-Host ("ISCC compiler : {0}" -f $iscc)

foreach ($required in @($iss, $language, (Join-Path $root 'installer\prefs-locale.ps1'))) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Required input missing: $required" }
}

# ---------- 2. Verify cached base files (download into default cache if missing) ----------
$baseMeta = Get-Content -LiteralPath (Join-Path $root 'catalogs\zh_CN\base.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$explicitBase = -not [string]::IsNullOrWhiteSpace($BaseDir)
if (-not $explicitBase) {
    $BaseDir = Join-Path $env:LOCALAPPDATA ("vmware-workstation-localization\cache\zh_CN-{0}" -f $baseMeta.version)
}
foreach ($file in @($baseMeta.files)) {
    $dest = Join-Path $BaseDir ([string]$file.name)
    $valid = $false
    if (Test-Path -LiteralPath $dest -PathType Leaf) { $valid = ((Get-Sha256 $dest) -eq ([string]$file.sha256).ToLowerInvariant()) }
    if (-not $valid) {
        if ($explicitBase) { throw "BaseDir file is missing or its SHA-256 is wrong: $dest" }
        if (-not (Test-Path -LiteralPath $BaseDir)) { New-Item -ItemType Directory -Path $BaseDir -Force | Out-Null }
        if (Test-Path -LiteralPath $dest) { Remove-Item -LiteralPath $dest -Force }
        $partial = $dest + '.dl-' + [guid]::NewGuid().ToString('N')
        Write-Host ("Fetching pinned base: {0}" -f $file.name)
        Invoke-WebRequest -Uri ([string]$file.url) -OutFile $partial -UseBasicParsing -TimeoutSec 120
        if ((Get-Sha256 $partial) -ne ([string]$file.sha256).ToLowerInvariant()) {
            Remove-Item -LiteralPath $partial -Force -ErrorAction SilentlyContinue
            throw "Downloaded base SHA-256 mismatch: $($file.name)"
        }
        Move-Item -LiteralPath $partial -Destination $dest -Force
    }
}
Write-Host ("Base cache    : {0}" -f $BaseDir)

# ---------- 3. Official icon, small wizard image, purple sidebar ----------
if (-not (Test-Path -LiteralPath $icon -PathType Leaf) -or -not (Test-Path -LiteralPath $smallImage -PathType Leaf)) {
    & (Join-Path $root 'tools\extract_vmware_icon.ps1') -OutDir $iconDir
    if (-not (Test-Path -LiteralPath $icon -PathType Leaf) -or -not (Test-Path -LiteralPath $smallImage -PathType Leaf)) { throw 'Failed to extract the VMware Workstation icon.' }
}
if (-not (Test-Path -LiteralPath $sidebar -PathType Leaf)) {
    & (Join-Path $root 'tools\make_setup_sidebar.ps1') -OutFile $sidebar
    if (-not (Test-Path -LiteralPath $sidebar -PathType Leaf)) { throw 'Failed to generate the setup sidebar bitmap.' }
}

# ---------- 4. Stage validated payload ----------
if (Test-Path -LiteralPath $stageRoot) { Remove-Item -LiteralPath $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Path $stageMessages -Force | Out-Null

$pyCmd = $null
$pyPrefix = @()
if ($Python) {
    $pyCmd = $Python
    if ([IO.Path]::GetFileNameWithoutExtension($Python) -ieq 'py') { $pyPrefix = @('-3') }
} else {
    $candidate = Get-Command py.exe -ErrorAction SilentlyContinue
    if ($candidate) { $pyCmd = $candidate.Source; $pyPrefix = @('-3') }
    else {
        $candidate = Get-Command python.exe -ErrorAction SilentlyContinue
        if ($candidate) { $pyCmd = $candidate.Source }
    }
}
if (-not $pyCmd) { throw 'Python 3 is required at build time for catalog validation and merging.' }

$checker = Join-Path $root 'tools\check_catalog.py'
$vmsgOut = Join-Path $stageMessages 'vmware.vmsg'
$pyArgs = @()
$pyArgs += $pyPrefix
$pyArgs += @($checker, '--base-dir', $BaseDir, '--write-preview', $vmsgOut)
if ($KeysFile) {
    $KeysFile = (Resolve-Path -LiteralPath $KeysFile).Path
    $pyArgs += @('--keys-file', $KeysFile)
}
& $pyCmd @pyArgs
if ($LASTEXITCODE -ne 0) { throw "Catalog validation/merge failed (exit $LASTEXITCODE)." }

$manifest = Get-Content -LiteralPath (Join-Path $root 'catalogs\zh_CN\26H2\manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ((Get-Sha256 $vmsgOut) -ne ([string]$manifest.result.sha256).ToLowerInvariant()) { throw 'Staged vmware.vmsg SHA-256 mismatch.' }
foreach ($name in @('vmui-zh_CN.dll', 'vmappsdk-zh_CN.dll')) {
    $source = Join-Path $BaseDir $name
    $dest = Join-Path $stageMessages $name
    Copy-Item -LiteralPath $source -Destination $dest -Force
    $baseEntry = @($baseMeta.files) | Where-Object { $_.name -eq $name } | Select-Object -First 1
    if ((Get-Sha256 $dest) -ne ([string]$baseEntry.sha256).ToLowerInvariant()) { throw "Staged $name SHA-256 mismatch." }
}

# ---------- 5. Compile with Inno Setup ----------
if (-not (Test-Path -LiteralPath $dist)) { New-Item -ItemType Directory -Path $dist -Force | Out-Null }
if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Force }
& $iscc $iss
if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE" }
if (-not (Test-Path -LiteralPath $output -PathType Leaf)) { throw 'ISCC returned success but the installer EXE is missing.' }

$hash = Get-Sha256 $output
$sumPath = $output + '.sha256'
[IO.File]::WriteAllText($sumPath, ("{0}  {1}`n" -f $hash, [IO.Path]::GetFileName($output)), (New-Object System.Text.UTF8Encoding($false)))
$item = Get-Item -LiteralPath $output
Write-Host ''
Write-Host ("Built         : {0}" -f $output)
Write-Host ("Size          : {0:N0} bytes" -f $item.Length)
Write-Host ("SHA-256       : {0}" -f $hash)
Write-Host ("Company       : {0}" -f $item.VersionInfo.CompanyName)
Write-Host ("File version  : {0}" -f $item.VersionInfo.FileVersion)
