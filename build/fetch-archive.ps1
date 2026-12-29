# Shared by fetch-libmpv.ps1 and fetch-ffmpeg.ps1: downloads a pinned archive, checks its SHA256 and extracts
# it. Returns the folder; the caller copies what it needs and removes $Work.
#
# Plain .NET instead of Invoke-WebRequest/Get-FileHash: when Windows PowerShell is launched from
# PowerShell 7 (e.g. GitHub Actions), an inherited PSModulePath can make those cmdlets unavailable.
function Expand-PinnedArchive {
    param(
        [Parameter(Mandatory)] [string] $Url,
        [Parameter(Mandatory)] [string] $Sha256,
        [Parameter(Mandatory)] [string] $Work
    )

    New-Item -ItemType Directory -Force -Path $Work | Out-Null
    $archive = Join-Path $Work ([System.IO.Path]::GetFileName($Url))
    Write-Host "Downloading $Url"
    [System.Net.ServicePointManager]::SecurityProtocol = [System.Net.SecurityProtocolType]::Tls12
    $client = New-Object System.Net.WebClient
    try { $client.DownloadFile($Url, $archive) } finally { $client.Dispose() }

    $sha = [System.Security.Cryptography.SHA256]::Create()
    $stream = [System.IO.File]::OpenRead($archive)
    try { $hashBytes = $sha.ComputeHash($stream) } finally { $stream.Dispose(); $sha.Dispose() }
    $actual = -join ($hashBytes | ForEach-Object { $_.ToString('x2') })
    if ($actual -ne $Sha256) {
        throw "SHA256 mismatch for $Url. Expected $Sha256, got $actual."
    }

    $extract = Join-Path $Work 'x'
    New-Item -ItemType Directory -Force -Path $extract | Out-Null
    # Windows 10+ tar (libarchive) reads 7z.
    & "$env:SystemRoot\System32\tar.exe" -xf $archive -C $extract
    if ($LASTEXITCODE -ne 0) { throw "tar failed with exit code $LASTEXITCODE" }
    return $extract
}
