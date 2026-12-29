<#
.SYNOPSIS
  Downloads the pinned Windows FFmpeg that ships with LingoCue (gyan.dev "essentials", static, GPL v3).
  Only publishing needs it: `dotnet publish -r win-x64` calls this script when the files are missing.
  Development and tests use the FFmpeg installed on the computer.
  To upgrade: change $Version and $Sha256 together (the release page lists the digest of the .7z) and run
  the media tests with LINGOCUE_FFMPEG_DIR pointing at the new files. See docs/adr/0006-bundled-ffmpeg.md.
#>
param(
    [string]$Destination = (Join-Path $PSScriptRoot 'native/win-x64/ffmpeg')
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'fetch-archive.ps1')

$Version = '9.1'
$Sha256  = '835b9a733445ba7a56a37a26cf7bde84e2f3ce7da2a8ec984276bb2abb1b922c'
$Url     = "https://github.com/GyanD/codexffmpeg/releases/download/$Version/ffmpeg-$Version-essentials_build.7z"

# A new version must replace files fetched for the old one.
$stamp = Join-Path $Destination 'version.txt'
if ((Test-Path $stamp) -and ([System.IO.File]::ReadAllText($stamp).Trim() -eq "$Version $Sha256")) {
    Write-Host "FFmpeg $Version already present: $Destination"
    exit 0
}

$work = Join-Path ([System.IO.Path]::GetTempPath()) ("lingocue-ffmpeg-" + [guid]::NewGuid().ToString('N'))
try {
    $extract = Expand-PinnedArchive -Url $Url -Sha256 $Sha256 -Work $work
    $root = Join-Path $extract "ffmpeg-$Version-essentials_build"

    if (Test-Path $Destination) { Remove-Item -Recurse -Force $Destination }
    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
    # ffplay is not used. LICENSE is the GPL v3; README names the exact source commit and library versions.
    Copy-Item (Join-Path $root 'bin/ffmpeg.exe'), (Join-Path $root 'bin/ffprobe.exe'), (Join-Path $root 'LICENSE'), (Join-Path $root 'README.txt') $Destination
    [System.IO.File]::WriteAllText($stamp, "$Version $Sha256")
    Write-Host "FFmpeg $Version extracted to $Destination"
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
