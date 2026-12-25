# Hidden helper called by the Inno Setup script. ASCII-only for Windows PowerShell 5.1.
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Set', 'Remove')]
    [string]$Mode,
    [string]$Locale = 'zh_CN',
    [string]$IniPath = ''
)

$ErrorActionPreference = 'Stop'
if (-not $IniPath) { $IniPath = Join-Path $env:APPDATA 'VMware\preferences.ini' }
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Get-Lines {
    if (Test-Path -LiteralPath $IniPath -PathType Leaf) {
        return @([IO.File]::ReadAllLines($IniPath, [Text.Encoding]::UTF8))
    }
    return @()
}

function Write-Lines([string[]]$Lines) {
    $parent = Split-Path -Parent $IniPath
    if ($parent -and -not (Test-Path -LiteralPath $parent -PathType Container)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }
    [IO.File]::WriteAllLines($IniPath, $Lines, $utf8NoBom)
}

try {
    $lines = @(Get-Lines)
    if ($Mode -eq 'Set') {
        $replacement = 'pref.locale = "' + $Locale + '"'
        $found = $false
        $updated = New-Object System.Collections.Generic.List[string]
        if ($lines.Count -eq 0) { $updated.Add('.encoding = "UTF-8"') }
        foreach ($line in $lines) {
            if ($line -match '^\s*pref\.locale\s*=') {
                $updated.Add($replacement)
                $found = $true
            } else {
                $updated.Add($line)
            }
        }
        if (-not $found) { $updated.Add($replacement) }
        Write-Lines ([string[]]$updated.ToArray())
    } elseif ($Mode -eq 'Remove') {
        if ($lines.Count -eq 0) { exit 0 }
        $kept = New-Object System.Collections.Generic.List[string]
        foreach ($line in $lines) {
            if ($line -match '^\s*pref\.locale\s*=') { continue }
            $kept.Add($line)
        }
        $meaningful = @($kept | Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and $_ -notmatch '^\s*\.encoding\s*=' })
        if ($meaningful.Count -eq 0) {
            if (Test-Path -LiteralPath $IniPath -PathType Leaf) { Remove-Item -LiteralPath $IniPath -Force }
        } else {
            Write-Lines ([string[]]$kept.ToArray())
        }
    }
    exit 0
} catch {
    Write-Error $_
    exit 1
}
