<#
.SYNOPSIS
  Decides which FrankenPHP + PHP combinations still need a Windows build.

.DESCRIPTION
  For every requested PHP minor (8.3, 8.4, ...) it finds the newest PHP patch release published on
  downloads.php.net (read from a saved copy of the directory listing), and skips combinations that already have a
  release in this repository (tag "frankenphp-<version>-php<php>") unless -Force is given.

  Writes a build matrix as JSON to stdout and, when -OutputFile is given (the GITHUB_OUTPUT file), as
  "matrix", "has_builds" and "fphp_version" outputs.

  Matrix entry: { minor, php, build, vs, zip, devel }
    php    exact patch version, e.g. 8.4.27
    build  PHP's own build string, e.g. 8.4.27 or 8.4.27-1 (rebuilt binaries get a -N suffix)
    zip    php-<build>-Win32-<vs>-x64.zip   (runtime)
    devel  php-devel-pack-<build>-Win32-<vs>-x64.zip   (headers and import libraries)
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$FrankenphpVersion,   # "1.14.1" or "v1.14.1"
    [Parameter(Mandatory)][string]$PhpMinors,            # "8.3,8.4,8.5,8.6"
    [Parameter(Mandatory)][string]$ListingFile,          # saved HTML of https://downloads.php.net/~windows/releases/
    [string]$ExistingTagsFile,                           # one release tag per line
    [switch]$Force,
    [string]$OutputFile
)

$ErrorActionPreference = 'Stop'

$fphp = $FrankenphpVersion.Trim().TrimStart('v')
if ($fphp -notmatch '^\d+\.\d+\.\d+$') { throw "FrankenPHP version '$FrankenphpVersion' is not like 1.14.1." }

$existing = @()
if ($ExistingTagsFile -and (Test-Path $ExistingTagsFile)) {
    $existing = Get-Content $ExistingTagsFile | ForEach-Object { $_.Trim() } | Where-Object { $_ }
}

$html = Get-Content -Raw $ListingFile
$rx = [regex]'php-(?<ver>\d+\.\d+\.\d+)(?:-(?<n>\d+))?-Win32-(?<vs>vs\d+)-x64\.zip'
$found = $rx.Matches($html) | ForEach-Object {
    [pscustomobject]@{
        Version = $_.Groups['ver'].Value
        Rebuild = if ($_.Groups['n'].Success) { [int]$_.Groups['n'].Value } else { 0 }
        Vs      = $_.Groups['vs'].Value
        Build   = if ($_.Groups['n'].Success) { "$($_.Groups['ver'].Value)-$($_.Groups['n'].Value)" } else { $_.Groups['ver'].Value }
    }
} | Sort-Object Build -Unique

$include = @()
foreach ($minor in ($PhpMinors -split '[,\s]+' | Where-Object { $_ })) {
    if ($minor -notmatch '^\d+\.\d+$') { throw "PHP minor '$minor' is not like 8.4." }

    $best = $found |
        Where-Object { $_.Version -like "$minor.*" -and $_.Version -match "^$([regex]::Escape($minor))\.\d+$" } |
        Sort-Object { [version]"$($_.Version).$($_.Rebuild)" } |
        Select-Object -Last 1

    if (-not $best) {
        Write-Warning "No PHP $minor Windows build found in the listing; skipping."
        continue
    }

    $tag = "frankenphp-$fphp-php$($best.Version)"
    if (-not $Force -and $existing -contains $tag) {
        Write-Host "Skipping PHP $($best.Version): release $tag already exists."
        continue
    }

    $include += [ordered]@{
        minor = $minor
        php   = $best.Version
        build = $best.Build
        vs    = $best.Vs
        zip   = "php-$($best.Build)-Win32-$($best.Vs)-x64.zip"
        devel = "php-devel-pack-$($best.Build)-Win32-$($best.Vs)-x64.zip"
    }
}

$matrix = ([ordered]@{ include = $include } | ConvertTo-Json -Depth 5 -Compress)
if ($include.Count -eq 0) { $matrix = '{"include":[]}' }
$has = if ($include.Count -gt 0) { 'true' } else { 'false' }

Write-Host "FrankenPHP ${fphp}: $($include.Count) build(s) planned"
if ($OutputFile) {
    Add-Content -Path $OutputFile -Value "matrix=$matrix"
    Add-Content -Path $OutputFile -Value "has_builds=$has"
    Add-Content -Path $OutputFile -Value "fphp_version=$fphp"
}

$matrix
