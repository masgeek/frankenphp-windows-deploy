# AGENTS.md

This file provides guidance to AI coding agents when working with code in this repository.

## Project

PHP Manager: a WPF desktop app (.NET 10, `net10.0-windows`, Windows x64 only) for managing PHP versions, extensions (Redis, SQL Server, Xdebug), php.ini, CA certs and FrankenPHP (as a Windows service via Servy). The app is `PhpManager/` (assembly name `php-manager`); xUnit tests live in `PhpManager.Tests/` (see `InternalsVisibleTo` in the app csproj). Keep testable logic out of code-behind and `PhpService` (its static constructor touches `settings.json` and SQLite next to the exe), e.g. in `Urls.PhpCatalog`.

## Commands

```powershell
dotnet build PhpManager/PhpManager.csproj -c Release
dotnet test PhpManager.Tests/PhpManager.Tests.csproj -c Release
dotnet run --project PhpManager/PhpManager.csproj
dotnet publish PhpManager/PhpManager.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

## Release flow

- `ci.yml` (workflow `CI`) restores, builds, runs the tests (always, even on a cache hit) and publishes on pushes to `main`/`develop` and PRs. The `publish/` output is cached by a hash of `PhpManager/**` plus the SDK version; on a hit restore/build/publish are skipped (caches are only saved on success, and GitHub scopes them per branch, so develop/main caches serve PRs into them).
- `next-release.yml` (`Create next release`) runs after CI succeeds on `develop` and opens a PR into `main` (label `bot-release`, title `Release: <head commit subject>`) as the munywele-bot App. Merging that PR to `main` is what starts the release chain below.
- `bump-and-tag.yml` (`BumpVersion`) runs after CI succeeds on `main` (push events only). If `PhpManager/` changed since the last tag it tags the next version (no prefix, e.g. `1.0.1`), creates a **draft** release with the munywele-bot GitHub App token (`vars.APP_CLIENT_ID`, `secrets.APP_PRIVATE_KEY`), then dispatches `release.yml` with the new version. Releases must stay drafts until the zip is attached: GitHub release immutability locks assets on publish.
- `release.yml` (`Publish Release`) is `workflow_dispatch` only (draft releases don't fire `release: published`). It checks out the tag, builds with `-p:Version=<tag>`, smoke-checks the exe version, attests provenance, uploads `php-manager-<version>-win-x64.zip` to the draft, and as the last step publishes it (`--draft=false --latest`). All release writes use the App token. It refuses to modify an already-published release. Don't hand-edit version properties in the csproj.

- `frankenphp-builds.yml` (`Build FrankenPHP per PHP version`) exists because upstream's Windows zip bundles only the newest PHP and `frankenphp.exe` cannot run against another PHP's `php8ts.dll`. It runs daily and on dispatch: `plan` (`.github/scripts/frankenphp-plan.ps1`) picks the newest PHP patch per minor (8.3-8.6) from downloads.php.net and skips combinations that already have a release; `build` compiles php/frankenphp at the chosen tag against that PHP (one Windows job per minor, adapted from upstream's `windows.yaml`) and smoke-tests it; `publish` creates one immutable pre-release per build (`frankenphp-<fphp>-php<php>`) and merges `.github/scripts/frankenphp-index.ps1` output into `index.json` on the `frankenphp-index` data branch. Release tags target commits on that branch, which is not reachable from `main`/`develop`, so `bump-and-tag.yml`'s `git describe` never sees them. The app does not use these builds yet; the workflow is self-contained (nothing in `PhpManager/` depends on it).

- **Release notes** are built by `.github/scripts/release-notes.ps1` (run by `release.yml` just before publishing; GitHub's auto-generated notes are not used). It collects the PRs merged since the previous tag and writes a user-facing `What's new` section from each PR's `## Release note` section (see `.github/pull_request_template.md`; blank falls back to the PR title, `none` marks an internal change). CI, docs, dependency and `none` PRs go into a collapsed `Maintenance` block, followed by a Download block (SHA-256 and `gh attestation verify`). `pr-title.yml` requires PR titles like `feat(scope): ...` / `fix: ...` (a leading emoji is fine) and labels them; the script classifies by label, then title prefix, then by what the PR changed: a PR with no `Release note` that touches nothing under `PhpManager/` is Maintenance even if titled `feat:`, and one that changes a `.csproj` under `PhpManager/` (e.g. Renovate package bumps) is shown under Dependency updates. `.github/release.yml` only affects GitHub's manual "Generate release notes" button.

## Architecture

- **UI shell**: `MainWindow` builds one instance of each page (`*Page.xaml` UserControls, keyed by nav button `Tag`) up front and swaps them into `ContentArea`. A new page needs registration in `MainWindow.xaml.cs` plus a nav button in `MainWindow.xaml`. Code-behind only, no MVVM.
- **`PhpService.cs`** (~1600 lines, static): all business logic. PHP versions live in `<BasePath>\<version>` (default `C:\PHP`); the active version is a switch/junction, with `frankenphp` as a special "version". It also covers php.ini and extension handling, download/zip helpers, Xdebug/Redis/SQL Server installers, FrankenPHP install and service management through the Servy CLI, and the elevated-PATH helpers.
- **Elevation**: system PATH changes relaunch the exe with `--set-system-path <dir>` or `--set-frankenphp-path`. `App.xaml.cs` `OnStartup` handles these args, shows a message box and exits without opening the main window.
- **Persistence sits next to the exe** (`AppContext.BaseDirectory`):
  - `settings.json` holds the PHP and FrankenPHP paths (`PhpService.LoadSettings`/`SaveSettings`).
  - `urls.db` (SQLite) holds the `urls` table (`UrlDatabase`) and the generic JSON `app_config` key/value table (`AppConfig`).
  - `frankenphp-services.db` (SQLite) holds the `services` table (`FrankenPhpDatabase`).
- **URLs are data, not constants**: every download, catalog and documentation URL is seeded into `urls.db` from the `Defaults` array in `UrlDatabase.cs` and is editable in the UI (`UrlsPage`). Code reads them through the typed accessors in `Urls.cs`, never hardcoded. Download templates use tokens (`{0}`, `{version}`, `{package}`, `{path}`). The catalog scraper regex is derived from the primary download template so the two stay in sync. When adding a downloadable, add a default row in `UrlDatabase` and an accessor in `Urls`.
- **FrankenPHP per PHP version**: only one FrankenPHP is installed at a time (`FrankenPhpPath`). The FrankenPHP page lists this project's `frankenphp-<fphp>-php<php>` releases (GitHub API, URL row `FrankenPHP / Builds API`, parsed by `FrankenReleaseCatalog`; only builds with an https URL and a `sha256:` digest are offered) and `FrankenPhpBuilds.InstallAsync` replaces the install: refuses while a service runs, verifies the SHA-256, unpacks to a temp folder first, then `FrankenPhpInstall.ReplaceRuntime` swaps the runtime and keeps `services`, `servy`, `php.ini`, `cacert.pem` and dot-folders. The builds come from `frankenphp-builds.yml`; until it has published releases the list is empty.
- **Logging**: `LogWindow.LogWarn` and related static methods feed a shared log window. Long operations take `IProgress<string>` and report through it.
- Extension installers (`InstallRedisAsync`, `InstallXdebugAsync`, `InstallSqlServerAsync`) detect the PHP build (version, NTS/TS, arch, compiler) to pick the right package. `XdebugEnvironment`/`XdebugConfig` model that for the Xdebug wizard.
