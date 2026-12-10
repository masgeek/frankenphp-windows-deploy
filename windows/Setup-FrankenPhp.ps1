[CmdletBinding(SupportsShouldProcess)]
param(
    [Alias('help', '--help')]
    [switch] $ShowHelp,
    [string] $AppPath = 'C:\app',
    [string] $InstallPath = 'C:\FrankenPHP',
    [ValidateRange(1, 65535)]
    [int] $Port = 8001,
    [ValidateRange(1, 65535)]
    [int] $AdminPort = 2020,
    [ValidateRange(1, 64)]
    [int] $Workers = 2,
    [ValidateRange(1, 10000)]
    [int] $MaxRequests = 250,
    [string] $SqlServerDriverVersion = '5.13.3',
    [string] $RedisExtensionVersion = '6.3.0',
    [string] $ServiceName = 'laravel-frankenphp',
    [string] $ServiceDisplayName = 'Laravel - FrankenPHP',
    [string] $ServiceDescription = 'FrankenPHP and Laravel Octane service.',
    [string] $FirewallRuleName = 'Laravel FrankenPHP',
    [string] $HealthPath = '/up',
    [string] $ConfigPath = (Join-Path $PSScriptRoot '..\..\frankenphp-deploy.psd1'),
    [string] $LogPath = '',
    [switch] $Development,
    [switch] $OpenFirewall
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
trap {
    Show-FrankenPhpError $_
    exit 1
}
. (Join-Path $PSScriptRoot 'internal\FrankenPhp-Helpers.ps1')
if (Test-FrankenPhpHelpRequested -ShowHelp:$ShowHelp -Arguments $args -Invocation $MyInvocation) {
    Write-Host "Usage: $([IO.Path]::GetFileName($PSCommandPath)) [parameters]"
    Get-Help -Name $PSCommandPath -Full | Out-Host
    return
}
Assert-FrankenPhpAdministrator
Enable-FrankenPhpTls12

function Write-Step([string] $Message) {
    Write-Host "`n==> $Message" -ForegroundColor Cyan
}

if (Test-Path $ConfigPath -PathType Leaf) {
    $deploymentConfig = Import-PowerShellDataFile $ConfigPath
    foreach ($parameterName in @(
        'AppPath', 'InstallPath', 'Port', 'AdminPort', 'Workers', 'MaxRequests',
        'SqlServerDriverVersion', 'RedisExtensionVersion', 'ServiceName',
        'ServiceDisplayName', 'ServiceDescription', 'FirewallRuleName', 'HealthPath', 'LogPath'
    )) {
        if (-not $PSBoundParameters.ContainsKey($parameterName) -and $deploymentConfig.ContainsKey($parameterName)) {
            Set-Variable -Name $parameterName -Value $deploymentConfig[$parameterName]
        }
    }
}

$InstallPath = [IO.Path]::GetFullPath($InstallPath)
$frankenPhp = Join-Path $InstallPath 'frankenphp.exe'
$php = Join-Path $InstallPath 'php.exe'
if (-not (Test-Path $frankenPhp -PathType Leaf) -or -not (Test-Path $php -PathType Leaf)) {
    throw "FrankenPHP is not installed at $InstallPath. Install the FrankenPHP Windows release there first."
}
if (-not (Test-Path (Join-Path $InstallPath 'php.ini') -PathType Leaf)) {
    throw "php.ini was not found in $InstallPath. Provide a php.ini there before running setup."
}
if ($ServiceName -notmatch '^[A-Za-z0-9_.-]+$') {
    throw "Invalid service name '$ServiceName'."
}

$transcriptStarted = $false
if (-not [string]::IsNullOrWhiteSpace($LogPath)) {
    $LogPath = [IO.Path]::GetFullPath($LogPath)
    New-Item -ItemType Directory -Path (Split-Path -Parent $LogPath) -Force | Out-Null
    Start-Transcript -Path $LogPath -Append | Out-Null
    $transcriptStarted = $true
}
if ($WhatIfPreference) {
    Write-Verbose "WhatIf: application setup would run for '$AppPath'."
    if ($transcriptStarted) { Stop-Transcript | Out-Null }
    return
}

if ($Port -eq $AdminPort) {
    throw 'The public and admin ports must be different.'
}

$scriptPath = Split-Path -Parent $MyInvocation.MyCommand.Path
$appPathCache = Join-Path $scriptPath '.cache'
$AppPath = Resolve-FrankenPhpAppPath -AppPath $AppPath -Explicit:$PSBoundParameters.ContainsKey('AppPath') -CachePath $appPathCache

$AppPath = [IO.Path]::GetFullPath($AppPath)
if ($AppPath.TrimEnd('\').Equals($InstallPath.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'AppPath and InstallPath must be different directories.'
}
$artisan = Join-Path $AppPath 'artisan'
$envFile = Join-Path $AppPath '.env'
$phpIni = Join-Path $InstallPath 'php.ini'
$caddyFile = Join-Path $InstallPath 'Caddyfile'
$legacyServiceExecutable = Join-Path $InstallPath 'frankenphp-service.exe'
$serviceId = $ServiceName

if (-not (Test-Path $artisan -PathType Leaf)) {
    throw "Laravel was not found at $AppPath"
}

if (-not (Test-Path $envFile -PathType Leaf)) {
    throw "The application environment file is missing: $envFile"
}

[IO.File]::WriteAllText($appPathCache, $AppPath, [Text.UTF8Encoding]::new($false))
Write-Step 'Checking Servy'
$servyCommand = Get-Command servy-cli -ErrorAction SilentlyContinue
if (-not $servyCommand) {
    throw 'Servy must be installed separately and servy-cli must be available in PATH.'
}

$servyCli = $servyCommand.Source
Invoke-CheckedCommand $servyCli @('version')

Write-Step 'Stopping the existing FrankenPHP service when present'
$existingService = Get-Service -Name $serviceId -ErrorAction SilentlyContinue
if ($existingService -and $existingService.Status -ne 'Stopped') {
    Stop-Service -Name $serviceId -Force
    $existingService.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
}

if ($existingService -and (Test-Path $legacyServiceExecutable -PathType Leaf)) {
    $servicePath = (Get-CimInstance Win32_Service -Filter "Name='$serviceId'").PathName
    if ($servicePath -and $servicePath.IndexOf($legacyServiceExecutable, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
        Write-Step 'Removing the legacy WinSW service'
        Invoke-CheckedCommand $legacyServiceExecutable @('uninstall')

        for ($attempt = 1; $attempt -le 15; $attempt++) {
            if (-not (Get-Service -Name $serviceId -ErrorAction SilentlyContinue)) {
                break
            }

            Start-Sleep -Seconds 1
        }

        if (Get-Service -Name $serviceId -ErrorAction SilentlyContinue) {
            throw 'The legacy FrankenPHP service is still pending deletion. Wait briefly and run setup again.'
        }

        $existingService = $null
    }
}

Invoke-CheckedCommand $frankenPhp @('version')

Write-Step 'Updating Caddy configuration'
Copy-Item (Join-Path $scriptPath 'Caddyfile') $caddyFile -Force

$env:PHPRC = $phpIni
$env:FRANKENPHP_EXT_DIR = Join-Path $InstallPath 'ext'

Write-Step 'Installing Microsoft SQL Server PHP drivers'
& (Join-Path $scriptPath 'internal\Install-FrankenPhpSqlServerDrivers.ps1') `
    -InstallPath $InstallPath `
    -DriverVersion $SqlServerDriverVersion

Write-Step 'Installing the PHP Redis extension'
& (Join-Path $scriptPath 'internal\Install-FrankenPhpRedisExtension.ps1') `
    -InstallPath $InstallPath `
    -ExtensionVersion $RedisExtensionVersion

Write-Step 'Publishing the FrankenPHP runtime environment'
& (Join-Path $scriptPath 'internal\Set-FrankenPhpSystemPath.ps1') -InstallPath $InstallPath

Write-Step 'Validating the FrankenPHP runtime'
& (Join-Path $scriptPath 'internal\Test-FrankenPhp.ps1') `
    -FrankenPhp $frankenPhp `
    -AppPath $AppPath `
    -PhpIni $phpIni

Write-Step 'Installing and starting the FrankenPHP service'
& (Join-Path $scriptPath 'internal\Install-FrankenPhpService.ps1') `
    -AppPath $AppPath `
    -InstallPath $InstallPath `
    -Port $Port `
    -AdminPort $AdminPort `
    -Workers $Workers `
    -MaxRequests $MaxRequests `
    -ServiceName $ServiceName `
    -ServiceDisplayName $ServiceDisplayName `
    -ServiceDescription $ServiceDescription `
    -FirewallRuleName $FirewallRuleName `
    -HealthPath $HealthPath `
    -Development:$Development `
    -OpenFirewall:$OpenFirewall

Write-Host 'IIS was not modified and remains available for rollback.' -ForegroundColor Green
if ($transcriptStarted) { Stop-Transcript | Out-Null }
