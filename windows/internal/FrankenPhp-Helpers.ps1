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
