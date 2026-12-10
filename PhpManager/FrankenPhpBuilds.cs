using System.IO;
using System.Net.Http;

namespace PhpManager;

/// <summary>Lists this project's FrankenPHP-per-PHP releases and installs the chosen one, replacing the current install.</summary>
public static class FrankenPhpBuilds
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All,
            UseProxy = true,
            DefaultProxyCredentials = System.Net.CredentialCache.DefaultCredentials
        }) { Timeout = TimeSpan.FromSeconds(30) };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("php-manager/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>The builds available to install (newest first). Throws with a readable message if GitHub cannot be read.</summary>
    public static async Task<List<FrankenBuild>> FetchAsync()
    {
        var url = Urls.FrankenPhp.BuildsApiUrl;
        if (string.IsNullOrWhiteSpace(url))
            throw new InvalidOperationException("No FrankenPHP builds URL is configured. Check the URLs page (FrankenPHP / Builds API).");

        string json;
        try
        {
            json = await Http.GetStringAsync(url);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"Could not read the FrankenPHP builds from {url}: {ex.Message}", ex);
        }
        catch (TaskCanceledException)
        {
            throw new InvalidOperationException($"Timed out reading the FrankenPHP builds from {url}.");
        }

        return FrankenReleaseCatalog.Parse(json);
    }

    /// <summary>
    /// Replaces the installed FrankenPHP with <paramref name="build"/>. Only one FrankenPHP exists at a time, so this
    /// refuses while a FrankenPHP service is running (the exe would be locked). The download is checked against the
    /// SHA-256 on the release and unpacked to a temp folder first, so a bad download never touches the current install.
    /// </summary>
    public static async Task<string> InstallAsync(FrankenBuild build, IProgress<string>? progress = null)
    {
        var running = FeatureService.RunningFrankenServices();
        if (running.Count > 0)
            throw new InvalidOperationException(
                $"Stop the running FrankenPHP service(s) first: {string.Join(", ", running)}. They use the files that would be replaced.");

        var zip = Path.Combine(Path.GetTempPath(), build.Asset);
        string? extracted = null;
        try
        {
            progress?.Report($"Downloading FrankenPHP {build.Frankenphp} for PHP {build.Php}...");
            LogWindow.LogDownload(build.Url);
            await PhpService.DownloadToFileAsync(build.Url, zip, build.Asset, progress);

            progress?.Report("Verifying the download...");
            FrankenPhpInstall.VerifySha256(zip, build.Sha256);

            progress?.Report("Unpacking...");
            extracted = FrankenPhpInstall.ExtractToTemp(zip);

            progress?.Report("Replacing the installed FrankenPHP...");
            LogWindow.LogExtract(PhpService.FrankenPhpPath);
            FrankenPhpInstall.ReplaceRuntime(PhpService.FrankenPhpPath, extracted);

            LogWindow.LogSuccess($"FrankenPHP {build.Frankenphp} (PHP {build.Php}) installed.");
            return $"FrankenPHP {build.Frankenphp} with PHP {build.Php} installed. Your services, Servy and php.ini were kept. " +
                   "Extensions you added earlier (Redis, Xdebug, SQL Server) belong to the old PHP and need reinstalling.";
        }
        finally
        {
            try { if (File.Exists(zip)) File.Delete(zip); } catch { /* best effort */ }
            try { if (extracted != null && Directory.Exists(extracted)) Directory.Delete(extracted, recursive: true); } catch { /* best effort */ }
        }
    }
}
