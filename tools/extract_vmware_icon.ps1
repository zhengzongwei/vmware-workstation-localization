# Extracts the installed VMware Workstation application icon for local patch packaging.
# The source is the user's installed vmware.exe; the generated assets stay in
# ignored build output and are not committed. ASCII-only for Windows PowerShell 5.1.
[CmdletBinding()]
param(
    [string]$SourceExe = '',
    [string]$OutDir = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

if (-not $SourceExe) {
    $installPath = $null
    foreach ($key in @(
        'HKLM:\SOFTWARE\VMware, Inc.\VMware Workstation',
        'HKLM:\SOFTWARE\WOW6432Node\VMware, Inc.\VMware Workstation'
    )) {
        $item = Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
        if ($item -and $item.InstallPath) { $installPath = $item.InstallPath.TrimEnd('\', '/'); break }
    }
    if (-not $installPath) { $installPath = Join-Path $env:ProgramFiles 'VMware\VMware Workstation' }
    $SourceExe = Join-Path $installPath 'vmware.exe'
}
if (-not (Test-Path -LiteralPath $SourceExe -PathType Leaf)) { throw "vmware.exe not found for icon extraction: $SourceExe" }
if (-not $OutDir) { $OutDir = Join-Path (Split-Path -Parent $PSScriptRoot) '.work\icons' }
if (-not (Test-Path -LiteralPath $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }

if (-not ('NativeVmwareIconExtract' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class NativeVmwareIconExtract {
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    public static extern uint PrivateExtractIcons(string szFileName, int nIconIndex, int cxIcon, int cyIcon, out IntPtr phicon, out uint piconid, uint nIcons, uint flags);
    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr hIcon);
}
'@
}

$pngPaths = @{}
$entries = New-Object System.Collections.Generic.List[object]
foreach ($size in @(256, 128, 64, 48, 32, 16)) {
    $handle = [IntPtr]::Zero
    [uint32]$iconId = 0
    $count = [NativeVmwareIconExtract]::PrivateExtractIcons($SourceExe, 0, $size, $size, [ref]$handle, [ref]$iconId, 1, 0)
    if ($count -lt 1 -or $handle -eq [IntPtr]::Zero) { throw "PrivateExtractIcons failed for size $size (Win32 $([Runtime.InteropServices.Marshal]::GetLastWin32Error()))." }
    try {
        $icon = [System.Drawing.Icon]::FromHandle($handle)
        try {
            $bitmap = $icon.ToBitmap()
            try {
                $pngPath = Join-Path $OutDir ("vmware-icon-{0}.png" -f $size)
                $bitmap.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)
                $pngPaths[$size] = $pngPath
                $stream = New-Object System.IO.MemoryStream
                try {
                    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
                    $entries.Add([pscustomobject]@{ Size = $size; Data = $stream.ToArray() })
                } finally { $stream.Dispose() }
            } finally { $bitmap.Dispose() }
        } finally { $icon.Dispose() }
    } finally {
        [void][NativeVmwareIconExtract]::DestroyIcon($handle)
    }
}

$icoPath = Join-Path $OutDir 'vmware-workstation.ico'
$fs = [System.IO.File]::Create($icoPath)
$writer = New-Object System.IO.BinaryWriter($fs)
try {
    $writer.Write([UInt16]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]$entries.Count)
    $offset = 6 + 16 * $entries.Count
    foreach ($entry in $entries) {
        $dim = if ($entry.Size -eq 256) { 0 } else { $entry.Size }
        $writer.Write([Byte]$dim)
        $writer.Write([Byte]$dim)
        $writer.Write([Byte]0)
        $writer.Write([Byte]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]32)
        $writer.Write([UInt32]$entry.Data.Length)
        $writer.Write([UInt32]$offset)
        $offset += $entry.Data.Length
    }
    foreach ($entry in $entries) { $writer.Write($entry.Data) }
} finally {
    $writer.Dispose()
    $fs.Dispose()
}

$verify = New-Object System.Drawing.Icon($icoPath, 32, 32)
try {
    if ($verify.Width -ne 32 -or $verify.Height -ne 32) { throw 'Generated icon failed verification.' }
} finally { $verify.Dispose() }

Write-Host ("Source icon : {0}" -f $SourceExe)
Write-Host ("ICO written : {0} ({1} bytes)" -f $icoPath, (Get-Item -LiteralPath $icoPath).Length)
Write-Host ("PNG sizes   : {0}" -f (($pngPaths.Keys | Sort-Object -Descending) -join ', '))
