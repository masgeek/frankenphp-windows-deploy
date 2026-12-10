function Assert-FrankenPhpAdministrator {
    param()

    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]::new($identity)
    if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        return
    }

    throw 'Administrator privileges are required. Re-open PowerShell as Administrator and run this script again.'
}

function Show-FrankenPhpError {
    param([System.Management.Automation.ErrorRecord] $ErrorRecord)

    Write-Host "`nERROR: $($ErrorRecord.Exception.Message)" -ForegroundColor Red
    if ($Host.Name -notmatch 'ServerRemoteHost') {
        [void](Read-Host 'Press Enter to close')
    }
}

function Test-FrankenPhpHelpRequested {
    param(
        [switch] $ShowHelp,
        $Arguments,
        [System.Management.Automation.InvocationInfo] $Invocation
    )

    $ShowHelp -or
        $Arguments -contains '--help' -or
        $Invocation.UnboundArguments -contains '--help' -or
        $Invocation.Line -match '(?:^|\s)--help(?:\s|$)'
}

function Enable-FrankenPhpTls12 {
    param()

    [Net.ServicePointManager]::SecurityProtocol =
        [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
}

function Invoke-CheckedCommand {
    param(
        [string] $Executable,
        [string[]] $Arguments
    )

    & $Executable @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed with exit code $LASTEXITCODE`: $Executable $($Arguments -join ' ')"
    }
}

function Resolve-FrankenPhpAppPath {
    param(
        [string] $AppPath,
        [switch] $Explicit,
        [string] $CachePath
    )

    if ($Explicit) {
        return $AppPath
    }

    if (Test-Path $CachePath -PathType Leaf) {
        $cachedAppPath = [IO.File]::ReadAllText($CachePath).Trim()
        if (-not [string]::IsNullOrWhiteSpace($cachedAppPath)) {
            $AppPath = $cachedAppPath
        }
    }

    $selectedAppPath = Read-Host "Application directory [$AppPath]"
    if (-not [string]::IsNullOrWhiteSpace($selectedAppPath)) {
        $AppPath = $selectedAppPath
    }

    $AppPath
}

function Find-FrankenPhpInstallPath {
    param()

    $candidates = [Collections.Generic.List[string]]::new()

    foreach ($scope in 'Process', 'User', 'Machine') {
        $value = [Environment]::GetEnvironmentVariable('FRANKENPHP_INSTALL', $scope)
        if ($value) { $candidates.Add($value) }
    }

    $command = Get-Command frankenphp.exe -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { $candidates.Add((Split-Path -Parent $command.Source)) }

    foreach ($path in @(
        'C:\FrankenPHP',
        (Join-Path $env:ProgramFiles 'FrankenPHP'),
        (Join-Path $env:ProgramData 'FrankenPHP'),
        (Join-Path $env:LOCALAPPDATA 'Programs\FrankenPHP'),
        (Join-Path $env:LOCALAPPDATA 'FrankenPHP')
    )) {
        if ($path) { $candidates.Add($path) }
    }

    $found = @()
    foreach ($candidate in $candidates) {
        try { $full = [IO.Path]::GetFullPath($candidate).TrimEnd('\') } catch { continue }
        if ($full -in $found) { continue }
        if (Test-Path (Join-Path $full 'frankenphp.exe') -PathType Leaf) { $found += $full }
    }

    $complete = @($found | Where-Object { Test-Path (Join-Path $_ 'php.exe') -PathType Leaf })
    if ($complete.Count -gt 0) { return $complete[0] }
    if ($found.Count -gt 0) { return $found[0] }
    $null
}

function Resolve-FrankenPhpInstallPath {
    param(
        [string] $InstallPath,
        [switch] $Explicit
    )

    if ($Explicit) {
        return $InstallPath
    }

    $detected = Find-FrankenPhpInstallPath
    if ($detected) {
        Write-Host "Detected FrankenPHP at $detected" -ForegroundColor Green
        return $detected
    }

    Write-Verbose "FrankenPHP was not detected; using '$InstallPath'."
    $InstallPath
}

function Assert-FrankenPhpAppPath {
    param([string] $AppPath)

    if ([string]::IsNullOrWhiteSpace($AppPath) -or -not (Test-Path $AppPath -PathType Container)) {
        throw "The application directory does not exist: $AppPath"
    }
}
