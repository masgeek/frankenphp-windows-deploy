<#
.SYNOPSIS
  Merges newly built FrankenPHP Windows packages into index.json.

.DESCRIPTION
  Each build writes a small "*.build.json" next to its zip:
    { frankenphp, php, phpBuild, compiler, asset, sha256, size, builtAt }
  This script reads every such file under -MetadataDir, adds the download URL, merges the entries into the existing
  index (-IndexPath, if it exists; a new build replaces an older entry with the same FrankenPHP + PHP version) and
  writes the result sorted newest first.

  The index is what PHP Manager reads to offer "FrankenPHP for PHP 8.3 / 8.4 / 8.5 / ...".

  index.json schema (version 1):
    { schema, updated, builds: [ { frankenphp, php, phpMinor, arch, compiler, tag, asset, url, sha256, size, built } ] }
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$MetadataDir,
    [Parameter(Mandatory)][string]$IndexPath,
    [Parameter(Mandatory)][string]$Repo,          # owner/name that holds the releases
    [string]$OutPath
)

$ErrorActionPreference = 'Stop'
if (-not $OutPath) { $OutPath = $IndexPath }

function Get-VersionKey([string]$v) {
    try { [version]$v } catch { [version]'0.0' }
}

$builds = @{}
if (Test-Path $IndexPath) {
    $old = Get-Content -Raw $IndexPath | ConvertFrom-Json
    if ($old.schema -ne 1) { throw "Existing index has schema $($old.schema); this script writes schema 1." }
    foreach ($b in $old.builds) { $builds["$($b.frankenphp)|$($b.php)"] = $b }
}

$files = @(Get-ChildItem -Path $MetadataDir -Filter '*.build.json' -Recurse -File)
foreach ($file in $files) {
    $m = Get-Content -Raw $file.FullName | ConvertFrom-Json
    foreach ($field in 'frankenphp', 'php', 'asset', 'sha256', 'size') {
        if (-not $m.$field) { throw "$($file.Name) is missing '$field'." }
    }

    $tag = "frankenphp-$($m.frankenphp)-php$($m.php)"
    $minor = ($m.php -split '\.')[0..1] -join '.'
    $builds["$($m.frankenphp)|$($m.php)"] = [pscustomobject][ordered]@{
        frankenphp = $m.frankenphp
        php        = $m.php
        phpMinor   = $minor
        arch       = 'x86_64'
        compiler   = $m.compiler
        tag        = $tag
        asset      = $m.asset
        url        = "https://github.com/$Repo/releases/download/$tag/$($m.asset)"
        sha256     = ([string]$m.sha256).ToLowerInvariant()
        size       = [int64]$m.size
        built      = if ($m.builtAt) { $m.builtAt } else { (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ') }
    }
}

$sorted = $builds.Values |
    Sort-Object @{ Expression = { Get-VersionKey $_.frankenphp }; Descending = $true },
                @{ Expression = { Get-VersionKey $_.php }; Descending = $true }

$index = [ordered]@{
    schema  = 1
    updated = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
    builds  = @($sorted)
}

$json = $index | ConvertTo-Json -Depth 6
[System.IO.File]::WriteAllText($OutPath, $json + "`n", [System.Text.UTF8Encoding]::new($false))
Write-Host "Index written to ${OutPath}: $(@($sorted).Count) build(s), $($files.Count) new/updated."
