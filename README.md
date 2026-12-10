# FrankenPHP Windows Deployment

PowerShell automation for running Laravel Octane with FrankenPHP and Servy on Windows Server.

## Requirements

- Windows PowerShell 5.1 or PowerShell 7, elevated
- The FrankenPHP Windows release already extracted to the install path (default `C:\FrankenPHP`), with your `php.ini` in place
- Servy installed with `servy-cli` in `PATH`
- A deployed Laravel application with `.env`, dependencies, assets and caches already prepared

## Layout

```
windows/
  Setup-FrankenPhp.ps1      entry point
  Caddyfile                 copied to the install path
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

Setup copies the Caddyfile, smoke tests that Laravel boots under FrankenPHP, then installs and starts the Servy service and checks its health endpoint. It does not install PHP extensions. It does not install dependencies, build assets, run migrations or modify `.env`.

Use `-Development` for a service with `APP_ENV=local` and `APP_DEBUG=true`. The service can be reinstalled alone with `windows\internal\Install-FrankenPhpService.ps1`, and removed with `-Uninstall`.
