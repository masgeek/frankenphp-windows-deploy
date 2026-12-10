param(
    [Alias('help', '--help')]
    [switch] $ShowHelp,
    [string] $FrankenPhp = 'C:\FrankenPHP\frankenphp.exe',
    [string] $AppPath = 'C:\app',
    [string] $PhpIni = '',
    [string] $ConfigPath = (Join-Path $PSScriptRoot '..\..\..\frankenphp-deploy.psd1')
)

$ErrorActionPreference = 'Stop'
trap {
    Show-FrankenPhpError $_
    exit 1
}
. (Join-Path $PSScriptRoot 'FrankenPhp-Helpers.ps1')
if (Test-FrankenPhpHelpRequested -ShowHelp:$ShowHelp -Arguments $args -Invocation $MyInvocation) {
    Write-Host "Usage: $([IO.Path]::GetFileName($PSCommandPath)) [parameters]"
    Get-Help -Name $PSCommandPath -Full | Out-Host
    return
}

if (
    -not $PSBoundParameters.ContainsKey('AppPath') -and
    (Test-Path $ConfigPath -PathType Leaf)
) {
    $deploymentConfig = Import-PowerShellDataFile $ConfigPath
    if ($deploymentConfig.ContainsKey('AppPath')) {
        $AppPath = $deploymentConfig.AppPath
    }
}

$scriptPath = Split-Path -Parent $MyInvocation.MyCommand.Path
$windowsPath = Split-Path -Parent $scriptPath
$appPathCache = Join-Path $windowsPath '.cache'
$AppPath = Resolve-FrankenPhpAppPath -AppPath $AppPath -Explicit:$PSBoundParameters.ContainsKey('AppPath') -CachePath $appPathCache

$AppPath = [IO.Path]::GetFullPath($AppPath)

if (-not (Test-Path $FrankenPhp -PathType Leaf)) {
    throw "FrankenPHP was not found at $FrankenPhp"
}

if (-not (Test-Path (Join-Path $AppPath 'artisan') -PathType Leaf)) {
    throw "Laravel was not found at $AppPath"
}

$installPath = Split-Path $FrankenPhp
$php = Join-Path $installPath 'php.exe'
if (-not $PhpIni) {
    $PhpIni = Join-Path $installPath 'php.ini'
}

if (-not (Test-Path $php -PathType Leaf)) {
    throw "The FrankenPHP PHP executable was not found at $php"
}

if (-not (Test-Path $PhpIni -PathType Leaf)) {
    throw "The FrankenPHP configuration was not found at $PhpIni"
}

$env:PHPRC = $PhpIni
$env:FRANKENPHP_EXT_DIR = Join-Path $installPath 'ext'
$modules = & $php -m
if ($LASTEXITCODE -ne 0) {
    throw 'Unable to query FrankenPHP PHP modules.'
}

$requiredModules = @(
    'curl',
    'fileinfo',
    'intl',
    'mbstring',
    'openssl',
    'PDO',
    'pdo_pgsql',
    'pdo_sqlite',
    'pdo_sqlsrv',
    'redis',
    'sqlite3',
    'sqlsrv'
)

$missingModules = $requiredModules | Where-Object { $_ -notin $modules }
if ($missingModules.Count -gt 0) {
    throw "Missing required FrankenPHP modules: $($missingModules -join ', ')"
}

& $php (Join-Path $AppPath 'artisan') about
if ($LASTEXITCODE -ne 0) {
    throw 'Laravel failed to boot with FrankenPHP.'
}

[IO.File]::WriteAllText($appPathCache, $AppPath, [Text.UTF8Encoding]::new($false))

Write-Host 'FrankenPHP is ready for application smoke testing.' -ForegroundColor Green
