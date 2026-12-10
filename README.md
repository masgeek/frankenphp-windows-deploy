# FrankenPHP Windows Deployment

PowerShell automation that installs a Laravel Octane application as a FrankenPHP Windows service managed by Servy, and smoke tests it.

The scripts do not install PHP, FrankenPHP or PHP extensions, and they do not touch the application's dependencies, assets, migrations or `.env`.

## Requirements

- Windows PowerShell 5.1 or PowerShell 7, run as Administrator
- The FrankenPHP Windows release extracted somewhere detectable (see below) or to `C:\FrankenPHP`, containing `frankenphp.exe` and `php.exe`
- A `php.ini` in the install path, with every extension the application needs (for example `pdo_sqlsrv`, `redis`) already configured
- [Servy](https://github.com/aelassas/servy) installed, with `servy-cli` in `PATH`
- A deployed Laravel application with `.env`, dependencies, assets and caches prepared, and Laravel Octane installed

## Layout

```
windows/
  Setup-FrankenPhp.ps1             entry point
  Caddyfile                        copied to the install path
  internal/
    FrankenPhp-Helpers.ps1         shared functions
    Test-FrankenPhp.ps1            smoke test: Laravel boots under FrankenPHP
    Install-FrankenPhpService.ps1  installs, starts and health checks the service
```

## Usage

```powershell
.\deploy\windows\Setup-FrankenPhp.ps1 -OpenFirewall
```

Setup runs these steps and stops at the first failure:

1. Checks FrankenPHP, `php.ini`, Laravel, `.env` and Servy.
2. Stops an existing service of the same name, and removes a legacy WinSW service if found.
3. Copies `Caddyfile` to the install path.
4. Smoke tests that `php artisan about` succeeds under FrankenPHP.
5. Installs and starts the service, optionally opens the firewall port, and checks the health endpoint.

When `-AppPath` is omitted, setup prompts for the application directory and offers the last used one. The choice is cached in `windows/.cache` (gitignored). Pass `-AppPath` for unattended runs.

### Parameters

| Parameter | Default | Purpose |
|---|---|---|
| `-AppPath` | `C:\app` | Laravel application directory |
| `-InstallPath` | auto-detected, else `C:\FrankenPHP` | FrankenPHP directory |
| `-Port` | `8001` | Public listener port |
| `-AdminPort` | `2020` | Octane admin port, must differ from `-Port` |
| `-Workers` | `2` | Octane worker count |
| `-MaxRequests` | `250` | Requests before a worker is recycled |
| `-ServiceName` | `laravel-frankenphp` | Windows service name |
| `-ServiceDisplayName` | `Laravel - FrankenPHP` | Service display name |
| `-ServiceDescription` | generic text | Service description |
| `-FirewallRuleName` | `Laravel FrankenPHP` | Name of the inbound rule created by `-OpenFirewall` |
| `-HealthPath` | `/up` | Path checked after the service starts |
| `-LogPath` | none | Write a transcript of the setup run |
| `-Development` | off | Run the service with `APP_ENV=local` and `APP_DEBUG=true` |
| `-OpenFirewall` | off | Add an inbound TCP rule for `-Port` |
| `-ConfigPath` | `frankenphp-deploy.psd1` | Settings file, see below |

Every script accepts `--help` and prints its parameters without running anything. `-WhatIf` is supported by `Setup-FrankenPhp.ps1`.

## FrankenPHP detection

When `-InstallPath` is not passed and the config file has no `InstallPath`, setup and the service script look for `frankenphp.exe` in this order and use the first folder that has it, preferring one that also has `php.exe`:

1. the `FRANKENPHP_INSTALL` environment variable (process, user, then machine)
2. `frankenphp.exe` on `PATH`
3. `C:\FrankenPHP`, `%ProgramFiles%\FrankenPHP`, `%ProgramData%\FrankenPHP`, `%LOCALAPPDATA%\Programs\FrankenPHP`, `%LOCALAPPDATA%\FrankenPHP`

An explicit parameter or config value always wins and is never second-guessed. If nothing is found, it falls back to `C:\FrankenPHP` and fails with a clear message.

## Configuration file

Create `frankenphp-deploy.psd1` two directories above `windows/` (the repository root when this folder is a submodule named `deploy`):

```powershell
@{
    AppPath = 'C:\app'
    InstallPath = 'C:\FrankenPHP'   # optional; omit to auto-detect
    ServiceName = 'my-app-frankenphp'
    ServiceDisplayName = 'My App - FrankenPHP'
    ServiceDescription = 'FrankenPHP and Laravel Octane service for My App.'
    FirewallRuleName = 'My App FrankenPHP'
    HealthPath = '/up'
    LogPath = 'C:\logs\frankenphp-install.log'
}
```

Any key can be omitted, and an explicit script parameter always overrides the file.

## Service operations

Reinstall only the service, without the smoke test or Caddyfile copy:

```powershell
.\deploy\windows\internal\Install-FrankenPhpService.ps1
```

Stop and remove the service without touching FrankenPHP or the application:

```powershell
.\deploy\windows\internal\Install-FrankenPhpService.ps1 -Uninstall
```

Run the smoke test alone:

```powershell
.\deploy\windows\internal\Test-FrankenPhp.ps1 -AppPath C:\app
```

After a deployment or `.env` change, restart the service so Octane reloads the code:

```powershell
servy-cli restart --name=<ServiceName>
```

## Troubleshooting

- **FrankenPHP is not installed at ...** — extract the release, set `FRANKENPHP_INSTALL`, or pass `-InstallPath`.
- **php.ini was not found** — put a `php.ini` in the install path first.
- **Laravel failed to boot with FrankenPHP** — usually a missing extension in `php.ini`; run `php.exe -m` from the install path to see what is loaded.
- **Health check fails** — read the service logs under the install path's `logs` folder.
