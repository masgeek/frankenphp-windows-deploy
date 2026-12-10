# FrankenPHP Windows Deployment

PowerShell automation for running Laravel Octane with FrankenPHP and Servy on Windows Server.

## Requirements

- Windows PowerShell 5.1 or PowerShell 7, elevated
- The FrankenPHP Windows release already extracted to the install path (default `C:\FrankenPHP`)
- Servy installed with `servy-cli` in `PATH`
- A deployed Laravel application with `.env`, dependencies, assets and caches already prepared

## Layout

```
windows/
  Setup-FrankenPhp.ps1      entry point
  Caddyfile                 copied to the install path
  php.ini, php.ini-development
  internal/                 helpers called by Setup-FrankenPhp.ps1
```

## Configuration

Create `frankenphp-deploy.psd1` two directories above `windows/Setup-FrankenPhp.ps1`:

```powershell
@{
    AppPath = 'C:\app'
    InstallPath = 'C:\FrankenPHP'
    ServiceName = 'my-app-frankenphp'
    ServiceDisplayName = 'My App - FrankenPHP'
    ServiceDescription = 'FrankenPHP and Laravel Octane service for My App.'
    FirewallRuleName = 'My App FrankenPHP'
    HealthPath = '/up'
    LogPath = 'C:\logs\frankenphp-install.log'
}
```

Every value can also be passed as a script parameter, and parameters take precedence over the file. All scripts support `--help`.

## Usage

```powershell
.\deploy\windows\Setup-FrankenPhp.ps1 -OpenFirewall
```

Setup updates `php.ini` and the Caddyfile, installs the SQL Server and Redis extensions, publishes FrankenPHP to the machine PATH, validates Laravel, then installs and starts the Servy service. It does not install dependencies, build assets, run migrations or modify `.env`.

Use `-Development` for a service with `APP_ENV=local` and `APP_DEBUG=true`. The service can be reinstalled alone with `windows\internal\Install-FrankenPhpService.ps1`, and removed with `-Uninstall`.
