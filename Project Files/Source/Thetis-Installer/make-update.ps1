<#  make-update.ps1: the small update for a Kainos release (Console\KainosDeltaUpdate.cs reads it)

    Run after the release's installer is built, before the GitHub release is published:

        .\make-update.ps1 -Msi ..\..\..\..\dist\Kainos-1.0.20-x64.msi -Version 1.0.20

    It unpacks the installer (an administrative install: exactly the files it would put in the install folder),
    and writes to -OutDir (default: dist\update-<version> beside the installer):

        kainos-update.json   every installed file: path, size, SHA-256, and the URL of its compressed copy
        <sha>.gz             the compressed copies of the files that changed since the previous release

    Upload all of them to the release with the installer:
        gh release upload kainos-1.0.20 dist\update-1.0.20\* --repo PNWHam-K7JUS/Kainos

    A file that hasn't changed points at the release that last changed it, so it's uploaded once. The previous
    release's kainos-update.json is read from GitHub (the latest release), or from -Previous (a file or URL).

    minDeltaFrom: the oldest version that can take this update as a small one. It's this version when the set of
    files changed (the installer adds shortcuts, components and registry entries, so a new or removed file needs it),
    otherwise the previous release's minDeltaFrom. -MinDeltaFrom overrides it (testing).
#>
param(
    [Parameter(Mandatory = $true)] [string] $Msi,
    [Parameter(Mandatory = $true)] [string] $Version,
    [string] $OutDir,
    [string] $Previous = "https://github.com/PNWHam-K7JUS/Kainos/releases/latest/download/kainos-update.json",
    [string] $BaseUrl = "https://github.com/PNWHam-K7JUS/Kainos/releases/download",
    [string] $MinDeltaFrom,
    [switch] $SkipVersionCheck      # testing only: an installer that isn't KainosVersion.cs's version
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression

$Msi = (Resolve-Path $Msi).Path
if (-not $OutDir) { $OutDir = Join-Path (Split-Path $Msi) "update-$Version" }
if (Test-Path $OutDir) { Remove-Item $OutDir -Recurse -Force }
New-Item -ItemType Directory $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path

# Kainos.exe's own version must be this one, or the update would install the wrong program
$kv = Get-Content (Join-Path $PSScriptRoot "..\Console\KainosVersion.cs") -Raw
if (-not $SkipVersionCheck -and $kv -notmatch "Number = `"$([regex]::Escape($Version))`"") { throw "KainosVersion.cs isn't $Version" }

# ---- the installer's files ----
$x = Join-Path ([IO.Path]::GetTempPath()) ("kainos-update-" + [guid]::NewGuid().ToString("N"))
Write-Host "Unpacking $Msi"
$p = Start-Process msiexec -ArgumentList "/a `"$Msi`" /qn TARGETDIR=`"$x`"" -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "msiexec /a failed: $($p.ExitCode)" }
$install = Get-ChildItem $x -Recurse -Filter Kainos.exe | Select-Object -First 1 | ForEach-Object { $_.DirectoryName }
if (-not $install) { throw "Kainos.exe isn't in the installer" }
if (-not (Test-Path (Join-Path $install "KainosUpdater.exe"))) { throw "KainosUpdater.exe isn't in the installer" }

# ---- the previous release ----
$prev = $null
if ($Previous) {
    try {
        if ($Previous -match '^https?://') { $prev = Invoke-RestMethod $Previous -UseBasicParsing }
        else { $prev = Get-Content $Previous -Raw | ConvertFrom-Json }
        Write-Host "Previous release: $($prev.version)"
    } catch { Write-Host "No previous kainos-update.json ($($_.Exception.Message)): every file is uploaded" }
}
$old = @{}
if ($prev) { foreach ($f in $prev.files) { $old[$f.path.ToLowerInvariant()] = $f } }

# ---- every file ----
$files = @()
$new = 0; $newBytes = 0
foreach ($fi in Get-ChildItem $install -Recurse -File | Sort-Object FullName) {
    $rel = $fi.FullName.Substring($install.Length).TrimStart('\')
    $sha = (Get-FileHash $fi.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $o = $old[$rel.ToLowerInvariant()]
    if ($o -and $o.sha256 -eq $sha) { $url = $o.url; $packed = [long]$o.packed }
    else {
        $name = $sha.Substring(0, 24) + ".gz"
        $gz = Join-Path $OutDir $name
        $in = [IO.File]::OpenRead($fi.FullName)
        $out = [IO.File]::Create($gz)
        $z = New-Object IO.Compression.GZipStream($out, [IO.Compression.CompressionLevel]::Optimal)
        $in.CopyTo($z); $z.Dispose(); $out.Dispose(); $in.Dispose()
        $packed = (Get-Item $gz).Length
        $url = "$BaseUrl/kainos-$Version/$name"
        $new++; $newBytes += $packed
    }
    $files += [ordered]@{ path = $rel; size = $fi.Length; sha256 = $sha; packed = $packed; url = $url }
}

# ---- can older versions take it as a small update? ----
$sameSet = $false
if ($prev) {
    $a = ($files | ForEach-Object { $_.path.ToLowerInvariant() } | Sort-Object) -join "|"
    $b = ($prev.files | ForEach-Object { $_.path.ToLowerInvariant() } | Sort-Object) -join "|"
    $sameSet = $a -eq $b
}
if (-not $MinDeltaFrom) { $MinDeltaFrom = if ($sameSet) { $prev.minDeltaFrom } else { $Version } }

$manifest = [ordered]@{ version = $Version; minDeltaFrom = $MinDeltaFrom; created = (Get-Date).ToString("yyyy-MM-dd"); files = $files }
$json = $manifest | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText((Join-Path $OutDir "kainos-update.json"), $json, (New-Object Text.UTF8Encoding($false)))
Remove-Item $x -Recurse -Force

$total = 0; foreach ($f in $files) { $total += $f.packed }
Write-Host ("{0} files, {1:N1} MB compressed; {2} new or changed ({3:N1} MB) to upload" -f $files.Count, ($total / 1MB), $new, ($newBytes / 1MB))
Write-Host "minDeltaFrom $MinDeltaFrom$(if (-not $sameSet -and $prev) { ' (the set of files changed: older versions need the installer)' })"
Write-Host "Upload: gh release upload kainos-$Version `"$OutDir\*`" --repo PNWHam-K7JUS/Kainos"
