<#
.SYNOPSIS
    Creates a synthetic "extracted AMD driver package" tree that matches
    manifests/example-layout.json, so the full wizard (inspect -> pick -> build SFX)
    can be tried without downloading a real driver.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts/make-demo-package.ps1
#>
[CmdletBinding()]
param(
    [string]$Destination
)

$ErrorActionPreference = 'Stop'
if (-not $Destination) {
    $Destination = Join-Path ([System.IO.Path]::GetTempPath()) 'RadeonClean-demo-package'
}
if (Test-Path $Destination) {
    Remove-Item -Recurse -Force $Destination
}

$files = @{
    'setup.exe'                                            = 4096
    'Example/Packages/Drivers/Display/amdkmdag.sys'        = 262144
    'Example/Packages/Drivers/Display/amdkmdap.sys'        = 131072
    'Example/Packages/Drivers/Display/amduw23g.inf'        = 8192
    'Example/Packages/Drivers/Audio/amdhda.sys'            = 65536
    'Example/Packages/Apps/AMD Software/RadeonSoftware.exe' = 524288
    'Example/Packages/Apps/AMD Software/data.bin'          = 524288
    'Example/Packages/Apps/Telemetry/telemetry.exe'        = 32768
    'Example/Packages/Apps/Telemetry/report.dll'           = 16384
    'Config/settings.ini'                                  = 512
}

$random = [System.Random]::new(1337)
foreach ($entry in $files.GetEnumerator()) {
    $path = Join-Path $Destination $entry.Key
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path) | Out-Null
    $buffer = [byte[]]::new($entry.Value)
    $random.NextBytes($buffer)
    [System.IO.File]::WriteAllBytes($path, $buffer)
}

Write-Host "Demo package created at: $Destination"
Write-Host 'Pick this folder in RadeonClean (step "Driver" -> "Select extracted folder...").'
