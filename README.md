# PHP Manager

A Windows desktop application for managing PHP versions, extensions, and configuration. Built with WPF and .NET 10, self-contained single executable with no dependencies.

## Download

Grab the latest `php-manager-*-win-x64.zip` from [Releases](../../releases). Extract and run `php-manager.exe`.

## Installation Path

By default, PHP versions are installed to `C:\PHP`, one folder per version (e.g. `C:\PHP\8.4.3`). FrankenPHP is installed to `C:\PHP\frankenphp`. A folder only needs a `php.exe` to be listed: the real version is read with `php --version` and cached in `C:\PHP\.php-installations`.

To change these paths, go to **Settings** in the sidebar and update:

- **PHP Installation Path** — where PHP versions are stored (default: `C:\PHP`)
- **FrankenPHP Path** — where FrankenPHP is installed (default: `<PHP path>\frankenphp`)

App data is saved next to the executable: `settings.json` (paths), `urls.db` (download URLs and app config), `frankenphp-services.db` (FrankenPHP services) and `window.json` (window position, size and monitor).

## Features

The sidebar groups the pages as PHP, Add-ons, Runtime and App. The active PHP version is shown in a strip above every page.

### Health Check
- One-click checks of the active PHP: support status (active, security-only or end of life), extension folder, duplicate or broken extension lines, CA bundle, PATH and Composer
- A **Fix** button next to each problem that can be fixed automatically

### Versions
- Install PHP from the official Windows catalog (3 fallback mirrors), with a php.ini choice (Development, Production or none)
- Switch the active version with one click; remove versions (fast rename-then-delete)
- **Update Selected** installs a newer patch release beside the old one and carries over php.ini, extra extension DLLs and the CA bundle
- Detects a PHP already on your PATH and lists it as read-only
- System PATH management with admin elevation, including cleanup on removal

### Project PHP
- Pick a project folder: the app reads `.php-version` or `composer.json` (`config.platform.php`, `require.php`) and lists the installed versions that satisfy it
- **Pin** writes `.php-version` and a `php.cmd` shim into the folder

### Configuration
- Apply php.ini-development or php.ini-production from the templates inside each PHP install
- **Laravel preset** (Local or Production): Laravel extensions, OPcache and recommended settings in one backed-up write
- **Common PHP Settings**: `post_max_size`, `upload_max_filesize`, `memory_limit`, timezone, OPcache and more, edited from dropdowns with presets and a custom-value option
- **php.ini Backups**: every change backs up php.ini first (newest 25 kept in `.php-ini-backups`); compare with the current file and restore, and a restore can itself be undone
- **CA Certificate**: downloads cacert.pem from curl.se and patches `curl.cainfo` and `openssl.cafile`

### Extensions
- Every extension DLL in `ext` plus every `extension=` / `zend_extension=` line in php.ini, in collapsible groups (Database, Caching, Web, Security, and so on); core extensions are hidden
- Enabled extensions are ticked; OPcache and Xdebug toggle as `zend_extension`
- **Select Laravel Set** ticks the extensions Laravel needs
- **Verify Loaded** runs `php -m` and explains failures (missing DLL, PHP version or thread-safety mismatch, duplicate line) with an option to disable the broken ones
- Each extension is kept on exactly one php.ini line

### Add-ons
- **Redis** and **SQL Server** (pdo_sqlsrv and sqlsrv): download the build that matches the PHP version, thread safety and architecture, then check PHP can load it and roll the php.ini change back if not
- **Xdebug**: wizard that picks the right DLL; mode is a multi-select (develop, debug, profile, trace, coverage, gcstats)

### Composer
- Install or update `composer.phar` with a `composer.bat` shim on your user PATH, and set `COMPOSER_HOME`

### FrankenPHP
- Upstream's Windows build bundles only the newest PHP, so this project builds FrankenPHP per PHP version in GitHub Actions and publishes them as releases named `frankenphp-<version>-php<version>`. Pick a PHP line (8.3 to 8.6) and a FrankenPHP version, then install. Only one FrankenPHP is installed at a time, and installing replaces it (refused while a service is running; SHA-256 verified; services, Servy and php.ini are kept)
- **Install Latest (upstream)** installs the newest upstream build instead
- Presets (Octane-style, light dev, production) generate the Caddyfile; install, remove and restart the Windows service via Servy; view its log
- Add FrankenPHP to the system PATH with admin elevation

### Servy
- Detects `servy-cli.exe` in the app folder, on your current PATH or in the usual install folders, and can download it from the latest [Servy release](https://github.com/aelassas/servy/releases)

### Settings and URLs
- **Export All Settings** writes paths, URLs, php.ini settings and extension choices to one file; **Import Settings** restores it on another machine
- Every download, catalog and documentation URL is an editable row on the **URLs** page

## Building from Source

Requires .NET 10 SDK.

```bash
dotnet publish PhpManager/PhpManager.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

Output: `publish/php-manager.exe`

Run the tests with:

```bash
dotnet test PhpManager.Tests/PhpManager.Tests.csproj -c Release
```

CI runs them on every push and pull request. Close a running Debug build of the app first, since it locks the exe.

## Building FrankenPHP per PHP version

The **Build FrankenPHP per PHP version** workflow runs daily and on manual dispatch. For each PHP minor (8.3 to 8.6) it finds the newest patch release, skips combinations that already have a release, builds FrankenPHP against that PHP, smoke tests it and publishes an immutable pre-release such as `frankenphp-1.14.1-php8.4.28` with a SHA-256 and a provenance attestation. To build only some lines, dispatch it from the Actions tab and set `php_minors` (e.g. `8.4,8.5`).

## Creating a Release

Releases are automatic. When CI succeeds on `develop`, the **Create next release** workflow opens a PR into `main` as munywele-bot. Merging it pushes to `main`; when CI succeeds there and `PhpManager/` changed since the last tag, the **BumpVersion** workflow tags the next version (via `masgeek/github-tag-action`) and creates a **draft** release as munywele-bot, then dispatches **Publish Release**. That workflow builds `php-manager-<version>-win-x64.zip`, attests its provenance, attaches it to the draft and only then publishes the release. Releases stay drafts until the asset is uploaded because GitHub release immutability locks assets once a release is published.

The workflows need the repo variable `APP_CLIENT_ID` and secret `APP_PRIVATE_KEY` for the munywele-bot GitHub App (installed on this repo with Contents, Pull requests and Actions read/write).

Release notes are written for users: a **What's new** section built from each PR's `Release note` field (see the PR template), a Download block with the zip's SHA-256, and a collapsed **Maintenance** list for CI, docs and dependency changes.

To release manually, run the **Publish Release** workflow from the Actions tab with an existing tag (e.g. `1.2.3`). It builds that tag, attaches the zip to its draft release (creating one if needed) and publishes it. It refuses to touch a release that is already published.

## Requirements

- Windows 10/11 x64
- No .NET runtime required (self-contained)
- Admin privileges only for system PATH updates
- Servy for FrankenPHP service management (the Servy page can download it; needs .NET Framework 4.8, included with Windows 10/11)
