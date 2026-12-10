using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PhpManager;

/// <summary>One FrankenPHP Windows build published as a release of this project (tag frankenphp-&lt;fphp&gt;-php&lt;php&gt;).</summary>
public sealed record FrankenBuild(
    string Frankenphp, string Php, string Tag, string Asset, string Url, string Sha256, long Size, DateTime? Published)
{
    public string PhpMinor => string.Join('.', Php.Split('.').Take(2));

    public string Display => $"FrankenPHP {Frankenphp}  (PHP {Php}, {Size / 1048576.0:0.#} MB)";
}

/// <summary>
/// Reads this project's GitHub releases to find the FrankenPHP builds available per PHP version. Upstream's own Windows
/// zip bundles only the newest PHP, so the "Build FrankenPHP per PHP version" workflow publishes one release per PHP
/// minor, and the app lists them here. Only complete, verifiable builds are offered.
/// </summary>
public static class FrankenReleaseCatalog
{
    private static readonly Regex TagPattern = new(@"^frankenphp-(?<f>\d+\.\d+\.\d+)-php(?<p>\d+\.\d+\.\d+)$", RegexOptions.Compiled);

    /// <summary>
    /// Parses the GitHub "list releases" response. Drafts, other releases (the app's own), builds whose asset is missing
    /// or has no SHA-256 digest, and non-https download links are skipped: nothing that cannot be verified is offered.
    /// </summary>
    public static List<FrankenBuild> Parse(string? releasesJson)
    {
        if (string.IsNullOrWhiteSpace(releasesJson))
            throw new InvalidDataException("The releases list is empty.");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(releasesJson);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"The releases list is not valid JSON: {ex.Message}");
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Expected a list of releases (GitHub says: " + Shorten(releasesJson) + ").");

            var builds = new List<FrankenBuild>();
            foreach (var release in doc.RootElement.EnumerateArray())
            {
                if (release.ValueKind != JsonValueKind.Object ||
                    Bool(release, "draft") ||
                    Str(release, "tag_name") is not { } tag ||
                    TagPattern.Match(tag) is not { Success: true } m)
                    continue;

                var fver = m.Groups["f"].Value;
                var php = m.Groups["p"].Value;
                var assetName = $"frankenphp-{fver}-php{php}-windows-x86_64.zip";

                if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var asset in assets.EnumerateArray())
                {
                    if (Str(asset, "name") != assetName)
                        continue;

                    var digest = Str(asset, "digest") ?? "";
                    var sha = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..].ToLowerInvariant() : "";
                    var url = Str(asset, "browser_download_url") ?? "";
                    var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var sz) ? sz : 0;

                    if (!Regex.IsMatch(sha, "^[0-9a-f]{64}$") || size <= 0 ||
                        !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                        break;

                    DateTime? published = DateTime.TryParse(Str(release, "published_at"), null,
                        System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var dt)
                        ? dt : null;

                    builds.Add(new FrankenBuild(fver, php, tag, assetName, url, sha, size, published));
                    break;
                }
            }

            return builds
                .OrderByDescending(b => Ver(b.Frankenphp))
                .ThenByDescending(b => Ver(b.Php))
                .ToList();
        }
    }

    /// <summary>PHP minors that have at least one build, newest first (8.6, 8.5, 8.4, 8.3).</summary>
    public static List<string> PhpMinors(IEnumerable<FrankenBuild> builds) =>
        builds.Select(b => b.PhpMinor).Distinct().OrderByDescending(Ver).ToList();

    /// <summary>Builds for one PHP minor, newest FrankenPHP first.</summary>
    public static List<FrankenBuild> ForMinor(IEnumerable<FrankenBuild> builds, string phpMinor) =>
        builds.Where(b => b.PhpMinor == phpMinor)
            .OrderByDescending(b => Ver(b.Frankenphp))
            .ThenByDescending(b => Ver(b.Php))
            .ToList();

    /// <summary>True when the installed FrankenPHP and PHP are exactly this build.</summary>
    public static bool IsInstalled(FrankenBuild build, string? installedFrankenphp, string? installedPhp) =>
        build.Frankenphp == installedFrankenphp && build.Php == installedPhp;

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static Version Ver(string text) => Version.TryParse(text, out var v) ? v : new Version(0, 0);

    private static string Shorten(string text) => text.Length <= 160 ? text.Trim() : text[..160].Trim() + "...";
}
