# Hidden helper called by Inno Setup install/uninstall. ASCII-only for Windows PowerShell 5.1.
# Applies the pinned vmware-tray.exe resource localization (UpdateResource) and
# keeps a persistent original backup so the tray menu can be restored on uninstall.
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Apply', 'Restore')]
    [string]$Mode,
    [Parameter(Mandatory = $true)]
    [string]$TrayPath,
    [string]$PatchPath = '',
    [string]$BackupPath = '',
    [string]$OriginalPath = ''
)

$ErrorActionPreference = 'Stop'
if (-not $PatchPath) { $PatchPath = Join-Path $PSScriptRoot '.tray-patch.json' }
if (-not $BackupPath) { $BackupPath = Join-Path $env:LOCALAPPDATA 'vmware-workstation-localization\backups\vmware-tray.original.exe' }
$trayOriginal = '49d6690c14ddd2b5ca14127e8b068b52ccc10fd19c59856628079d9532449ea8'
$trayPatched = '9e4d4428355e19f60c4e92fc52ec3e8da3d2f71d78a1f26b53fb64d55ff186b6'

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class TrayResourceNative {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr BeginUpdateResourceW(string fileName, bool deleteExistingResources);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool UpdateResourceW(IntPtr hUpdate, IntPtr lpType, IntPtr lpName, ushort wLanguage, byte[] lpData, uint cbData);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool EndUpdateResourceW(IntPtr hUpdate, bool discard);
}
'@

function Get-Sha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try {
        $bytes = $sha.ComputeHash($stream)
        return ([BitConverter]::ToString($bytes) -replace '-', '').ToLowerInvariant()
    } finally {
        $stream.Dispose()
        $sha.Dispose()
    }
}

function Assert-Hash([string]$Path, [string]$Expected, [string]$Label) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "$Label is missing: $Path" }
    $actual = Get-Sha256 $Path
    if ($actual -ne $Expected) { throw "$Label SHA-256 mismatch: $actual" }
}

function Replace-FromTemporary([string]$Temporary, [string]$Target) {
    try {
        [IO.File]::Replace($Temporary, $Target, $null)
    } catch {
        [IO.File]::Copy($Temporary, $Target, $true)
        if (Test-Path -LiteralPath $Temporary) { [IO.File]::Delete($Temporary) }
    }
}

function Update-TrayResources([string]$Target, [object]$Patch) {
    $handle = [TrayResourceNative]::BeginUpdateResourceW($Target, $false)
    if ($handle -eq [IntPtr]::Zero) { throw ("BeginUpdateResource failed, Win32 error " + [Runtime.InteropServices.Marshal]::GetLastWin32Error()) }
    $committed = $false
    try {
        foreach ($resource in $Patch.resources) {
            $data = [Convert]::FromBase64String([string]$resource.data_base64)
            $ok = [TrayResourceNative]::UpdateResourceW($handle, [IntPtr]([int]$resource.type), [IntPtr]([int]$resource.name), [uint16]([int]$resource.language), $data, [uint32]$data.Length)
            if (-not $ok) { throw ("UpdateResource failed, Win32 error " + [Runtime.InteropServices.Marshal]::GetLastWin32Error()) }
        }
        if (-not [TrayResourceNative]::EndUpdateResourceW($handle, $false)) { throw ("EndUpdateResource failed, Win32 error " + [Runtime.InteropServices.Marshal]::GetLastWin32Error()) }
        $committed = $true
    } finally {
        if (-not $committed) { try { [void][TrayResourceNative]::EndUpdateResourceW($handle, $true) } catch { } }
    }
}

$temporary = $null
try {
    if (-not (Test-Path -LiteralPath $TrayPath -PathType Leaf)) { throw "VMware tray executable not found: $TrayPath" }
    $current = Get-Sha256 $TrayPath
    if ($Mode -eq 'Apply') {
        $patch = [IO.File]::ReadAllText($PatchPath, [Text.Encoding]::UTF8) | ConvertFrom-Json
        if ($patch.target -ne 'vmware-tray.exe') { throw 'Unexpected tray patch target.' }
        if ($patch.original_sha256 -ne $trayOriginal -or $patch.patched_sha256 -ne $trayPatched) { throw 'Tray patch pins do not match this helper.' }
        $backupDir = Split-Path -Parent $BackupPath
        if ($backupDir -and -not (Test-Path -LiteralPath $backupDir -PathType Container)) { New-Item -ItemType Directory -Path $backupDir -Force | Out-Null }
        if ($current -eq $trayPatched) {
            if (-not (Test-Path -LiteralPath $BackupPath -PathType Leaf) -and $OriginalPath -and (Test-Path -LiteralPath $OriginalPath -PathType Leaf)) {
                [IO.File]::Copy($OriginalPath, $BackupPath, $false)
                Assert-Hash $BackupPath $trayOriginal 'Recovered tray original backup'
                Write-Output 'Recreated missing tray backup from verified installer payload.'
            }
            Assert-Hash $BackupPath $trayOriginal 'Tray original backup'
            Write-Output 'VMware tray menu is already localized.'
            exit 0
        }
        if ($current -ne $trayOriginal) { throw "Unsupported vmware-tray.exe SHA-256: $current" }
        if (Test-Path -LiteralPath $BackupPath -PathType Leaf) {
            Assert-Hash $BackupPath $trayOriginal 'Existing tray original backup'
        } else {
            [IO.File]::Copy($TrayPath, $BackupPath, $false)
            Assert-Hash $BackupPath $trayOriginal 'New tray original backup'
        }
        $temporary = $TrayPath + '.l10n-tray-' + [Guid]::NewGuid().ToString('N')
        [IO.File]::Copy($TrayPath, $temporary, $true)
        Update-TrayResources $temporary $patch
        Assert-Hash $temporary $trayPatched 'Localized vmware-tray.exe temporary copy'
        Replace-FromTemporary $temporary $TrayPath
        Assert-Hash $TrayPath $trayPatched 'Installed vmware-tray.exe'
        Write-Output 'VMware tray menu resources localized.'
    } elseif ($Mode -eq 'Restore') {
        if ($current -eq $trayOriginal) {
            if (Test-Path -LiteralPath $BackupPath -PathType Leaf) { Remove-Item -LiteralPath $BackupPath -Force }
            Write-Output 'VMware tray executable is already original.'
            exit 0
        }
        if ($current -ne $trayPatched) { throw "vmware-tray.exe was modified by another program (SHA-256 $current); refusing to overwrite it." }
        $restoreSource = $BackupPath
        if (-not (Test-Path -LiteralPath $BackupPath -PathType Leaf)) {
            if (-not $OriginalPath -or -not (Test-Path -LiteralPath $OriginalPath -PathType Leaf)) { throw "Tray original backup is missing and no recovery payload is available: $BackupPath" }
            $restoreSource = $OriginalPath
        }
        Assert-Hash $restoreSource $trayOriginal 'Tray original restore source'
        $temporary = $TrayPath + '.l10n-restore-' + [Guid]::NewGuid().ToString('N')
        [IO.File]::Copy($restoreSource, $temporary, $true)
        Assert-Hash $temporary $trayOriginal 'Tray original restore temporary copy'
        Replace-FromTemporary $temporary $TrayPath
        Assert-Hash $TrayPath $trayOriginal 'Restored vmware-tray.exe'
        if (Test-Path -LiteralPath $BackupPath -PathType Leaf) { Remove-Item -LiteralPath $BackupPath -Force }
        Write-Output 'Original VMware tray executable restored.'
    }
    exit 0
} catch {
    Write-Error $_
    exit 1
} finally {
    if ($temporary -and (Test-Path -LiteralPath $temporary -PathType Leaf)) { try { Remove-Item -LiteralPath $temporary -Force } catch { } }
}
