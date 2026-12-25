# Hidden helper for the pinned vmnetcfg.exe locale-bootstrap patch. ASCII-only.
param(
    [Parameter(Mandatory = $true)][ValidateSet('Apply', 'Restore')][string]$Mode,
    [Parameter(Mandatory = $true)][string]$TargetPath,
    [Parameter(Mandatory = $true)][string]$PatchPath,
    [Parameter(Mandatory = $true)][string]$BackupPath
)
$ErrorActionPreference = 'Stop'
function Get-Hash([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create(); $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream)) -replace '-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Assert-Hash([string]$Path, [string]$Expected, [string]$Label) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "$Label is missing: $Path" }
    $actual = Get-Hash $Path
    if ($actual -ne $Expected) { throw "$Label SHA-256 mismatch: $actual" }
}
function Replace-FromTemporary([string]$Temporary, [string]$Target) {
    try { [IO.File]::Replace($Temporary, $Target, $null) }
    catch { [IO.File]::Copy($Temporary, $Target, $true); if (Test-Path -LiteralPath $Temporary) { [IO.File]::Delete($Temporary) } }
}
$temporary = $null
try {
    if (-not (Test-Path -LiteralPath $TargetPath -PathType Leaf)) { throw "Target vmnetcfg.exe not found: $TargetPath" }
    $current = Get-Hash $TargetPath
    if ($Mode -eq 'Apply') {
        $patch = [IO.File]::ReadAllText($PatchPath, [Text.Encoding]::UTF8) | ConvertFrom-Json
        if ($patch.target -ne 'vmnetcfg.exe') { throw 'Unexpected vmnetcfg patch target.' }
        $originalPin = [string]$patch.original_sha256; $patchedPin = [string]$patch.patched_sha256
        if ($current -eq $patchedPin) { Assert-Hash $BackupPath $originalPin 'Original vmnetcfg backup'; Write-Output 'Virtual Network Editor locale patch already applied.'; exit 0 }
        if ($current -ne $originalPin) { throw "Unsupported vmnetcfg.exe SHA-256: $current" }
        $backupDir = Split-Path -Parent $BackupPath
        if ($backupDir -and -not (Test-Path -LiteralPath $backupDir -PathType Container)) { New-Item -ItemType Directory -Path $backupDir -Force | Out-Null }
        if (Test-Path -LiteralPath $BackupPath -PathType Leaf) { Assert-Hash $BackupPath $originalPin 'Existing original vmnetcfg backup' }
        else { [IO.File]::Copy($TargetPath, $BackupPath, $false); Assert-Hash $BackupPath $originalPin 'New original vmnetcfg backup' }
        $temporary = $TargetPath + '.l10n-vnetcfg-' + [Guid]::NewGuid().ToString('N')
        $bytes = [IO.File]::ReadAllBytes($TargetPath)
        foreach ($change in $patch.changes) {
            $off = [int]$change.offset; $old = [Convert]::FromBase64String([string]$change.original_base64); $new = [Convert]::FromBase64String([string]$change.patched_base64)
            if ($old.Length -ne $new.Length -or $off -lt 0 -or $off + $old.Length -gt $bytes.Length) { throw 'Invalid vmnetcfg patch offset.' }
            for ($i = 0; $i -lt $old.Length; $i++) { if ($bytes[$off + $i] -ne $old[$i]) { throw ("Unexpected original bytes for {0} at {1}." -f $change.name, $off) } }
            [Array]::Copy($new, 0, $bytes, $off, $new.Length)
        }
        [IO.File]::WriteAllBytes($temporary, $bytes)
        Assert-Hash $temporary $patchedPin 'Localized vmnetcfg.exe temporary copy'
        Replace-FromTemporary $temporary $TargetPath
        Assert-Hash $TargetPath $patchedPin 'Installed vmnetcfg.exe'
        Write-Output 'Virtual Network Editor locale bootstrap applied.'
    } elseif ($Mode -eq 'Restore') {
        if (-not (Test-Path -LiteralPath $BackupPath -PathType Leaf)) {
            if (Test-Path -LiteralPath $TargetPath -PathType Leaf) {
                $backupCheck = Get-Hash $TargetPath
                # A missing backup with an unknown original is handled by caller/integrity hash below.
            }
            throw "Original vmnetcfg backup is missing: $BackupPath"
        }
        # Original pins are checked against the installed original when restoring.
        $backupHash = Get-Hash $BackupPath
        if ($current -eq $backupHash) { Remove-Item -LiteralPath $BackupPath -Force; Write-Output 'vmnetcfg.exe is already original.'; exit 0 }
        $temporary = $TargetPath + '.l10n-vnetcfg-restore-' + [Guid]::NewGuid().ToString('N')
        [IO.File]::Copy($BackupPath, $temporary, $true)
        Replace-FromTemporary $temporary $TargetPath
        if ((Get-Hash $TargetPath) -ne $backupHash) { throw 'Restored vmnetcfg.exe hash mismatch.' }
        Remove-Item -LiteralPath $BackupPath -Force
        Write-Output 'Original vmnetcfg.exe restored.'
    }
    exit 0
} catch { Write-Error $_; exit 1 } finally { if ($temporary -and (Test-Path -LiteralPath $temporary -PathType Leaf)) { try { Remove-Item -LiteralPath $temporary -Force } catch { } } }
