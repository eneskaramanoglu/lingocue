<#
.SYNOPSIS
  Downloads the pinned Windows libmpv build (shinchiro/mpv-winbuild-cmake) and extracts libmpv-2.dll.
  The DLL is not committed; the App build calls this script when the DLL is missing.
  To upgrade: change $Release/$Asset/$Sha256 together and record the change in docs/adr/0001-video-player.md.
#>
param(
    [string]$Destination = (Join-Path $PSScriptRoot 'native/win-x64')
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'fetch-archive.ps1')

$Release = '20261111'
$Asset   = 'mpv-dev-x86_64-20261111-git-bcde6b93cc.7z'
$Sha256  = '273c079b11ea5575822f972756f4c9a71149a5c10130353abeb8586738938452'
$Url     = "https://github.com/shinchiro/mpv-winbuild-cmake/releases/download/$Release/$Asset"

$dll = Join-Path $Destination 'libmpv-2.dll'
if (Test-Path $dll) {
    Write-Host "libmpv already present: $dll"
    exit 0
}

$work = Join-Path ([System.IO.Path]::GetTempPath()) ("lingocue-libmpv-" + [guid]::NewGuid().ToString('N'))
try {
    $extract = Expand-PinnedArchive -Url $Url -Sha256 $Sha256 -Work $work
    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
    Copy-Item (Join-Path $extract 'libmpv-2.dll') $dll
    Write-Host "libmpv extracted to $dll"
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
