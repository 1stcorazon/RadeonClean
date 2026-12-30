<#
.SYNOPSIS
    Downloads the unmodified 7-Zip console tool (7zr.exe) and the installer SFX module
    (7zSD.sfx) into third_party/7zip/. The downloaded binaries are ignored by git.

    Sources:
      * 7zr.exe   - https://www.7-zip.org/a/7zr.exe (7-Zip, GNU LGPL)
      * 7zSD.sfx  - LZMA SDK package linked from https://www.7-zip.org/sdk.html (public domain)
#>
[CmdletBinding()]
param(
    [string]$Destination
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $Destination) {
    $Destination = Join-Path $repoRoot 'third_party\7zip'
}
New-Item -ItemType Directory -Force -Path $Destination | Out-Null

Write-Host 'Finding the latest LZMA SDK package...'
$sdkPage = (Invoke-WebRequest -Uri 'https://www.7-zip.org/sdk.html' -UseBasicParsing).Content
$match = [regex]::Match($sdkPage, 'href="([^"]*lzma\d+\.7z)"')
if (-not $match.Success) {
    throw 'Could not find the LZMA SDK link on 7-zip.org/sdk.html.'
}
$sdkUrl = $match.Groups[1].Value
if ($sdkUrl -notmatch '^https?://') {
    $sdkUrl = 'https://www.7-zip.org/' + $sdkUrl.TrimStart('/')
}
Write-Host "LZMA SDK: $sdkUrl"

$sevenZipRun = Join-Path $Destination '7zr.exe'
$sfxModule = Join-Path $Destination '7zSD.sfx'

Write-Host 'Downloading 7zr.exe...'
Invoke-WebRequest -Uri 'https://www.7-zip.org/a/7zr.exe' -OutFile $sevenZipRun -UseBasicParsing

$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('radeonclean-7zip-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $tempRoot | Out-Null
try {
    $sdkArchive = Join-Path $tempRoot 'lzma-sdk.7z'
    Write-Host 'Downloading LZMA SDK...'
    Invoke-WebRequest -Uri $sdkUrl -OutFile $sdkArchive -UseBasicParsing

    Write-Host 'Extracting 7zSD.sfx from bin\...'
    $extractDir = Join-Path $tempRoot 'extracted'
    New-Item -ItemType Directory -Force -Path $extractDir | Out-Null
    & $sevenZipRun e $sdkArchive "-o$extractDir" '7zSD.sfx' '-r' '-y' | Out-Null
    $extracted = Join-Path $extractDir '7zSD.sfx'
    if (-not (Test-Path $extracted)) {
        throw '7zSD.sfx was not found in the LZMA SDK archive.'
    }

    Copy-Item $extracted $sfxModule -Force
}
finally {
    Remove-Item -Recurse -Force $tempRoot -ErrorAction SilentlyContinue
}

Write-Host ''
Write-Host "7-Zip tools are ready in $Destination"
Get-ChildItem $Destination | Select-Object Name, Length | Format-Table -AutoSize
