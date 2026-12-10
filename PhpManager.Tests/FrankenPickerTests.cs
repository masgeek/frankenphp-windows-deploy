using System.IO.Compression;
using System.Text.Json;

namespace PhpManager.Tests;

public class FrankenReleaseCatalogTests
{
    private static readonly string Sha = new('a', 64);

    private static object Release(string tag, bool draft = false, object[]? assets = null) => new
    {
        tag_name = tag,
        draft,
        prerelease = true,
        published_at = "2026-12-10T10:00:00Z",
        assets = assets ?? []
    };

    private static object Asset(string name, string? digest = null, string? url = null, long size = 61_000_000) => new
    {
        name,
        size,
        digest = digest ?? "sha256:" + Sha,
        browser_download_url = url ?? $"https://github.com/masgeek/frankenphp-windows-deploy/releases/download/x/{name}"
    };

    private static string Json(params object[] releases) => JsonSerializer.Serialize(releases);

    private static object Build(string f, string p, bool draft = false) =>
        Release($"frankenphp-{f}-php{p}", draft, [Asset($"frankenphp-{f}-php{p}-windows-x86_64.zip")]);

    [Fact]
    public void ListsCompleteBuilds_FromTheReleaseTags()
    {
        var builds = FrankenReleaseCatalog.Parse(Json(Build("1.14.1", "8.4.28"), Build("1.14.1", "8.5.13")));

        Assert.Equal(2, builds.Count);
        var b = builds.Single(x => x.Php == "8.4.28");
        Assert.Equal("1.14.1", b.Frankenphp);
        Assert.Equal("8.4", b.PhpMinor);
        Assert.Equal("frankenphp-1.14.1-php8.4.28", b.Tag);
        Assert.Equal("frankenphp-1.14.1-php8.4.28-windows-x86_64.zip", b.Asset);
        Assert.Equal(Sha, b.Sha256);
        Assert.StartsWith("https://github.com/", b.Url);
        Assert.NotNull(b.Published);
    }

    [Fact]
    public void IgnoresTheAppsOwnReleases_Drafts_AndUnrelatedTags()
    {
        var json = Json(
            Release("3.0.0", assets: [Asset("php-manager-3.0.0-win-x64.zip")]),
            Release("frankenphp-index-notes"),
            Build("1.14.0", "8.4.27", draft: true),
            Build("1.14.1", "8.4.28"));

        var builds = FrankenReleaseCatalog.Parse(json);

        Assert.Equal("8.4.28", Assert.Single(builds).Php);
    }

    [Fact]
    public void NeverOffersAnUnverifiableBuild()
    {
        var json = Json(
            Release("frankenphp-1.14.1-php8.3.37", assets: [Asset("frankenphp-1.14.1-php8.3.37-windows-x86_64.zip", digest: "")]),
            Release("frankenphp-1.14.1-php8.4.28", assets: [Asset("frankenphp-1.14.1-php8.4.28-windows-x86_64.zip", digest: "sha1:" + new string('b', 40))]),
            Release("frankenphp-1.14.1-php8.5.13", assets: [Asset("frankenphp-1.14.1-php8.5.13-windows-x86_64.zip", url: "http://example.com/a.zip")]),
            Release("frankenphp-1.14.1-php8.6.0", assets: [Asset("some-other-name.zip")]),
            Release("frankenphp-1.14.1-php8.2.1", assets: [Asset("frankenphp-1.14.1-php8.2.1-windows-x86_64.zip", size: 0)]),
            Release("frankenphp-1.14.1-php8.1.1"));

        Assert.Empty(FrankenReleaseCatalog.Parse(json));
    }

    [Fact]
    public void SortsVersionsNumerically_NewestFirst()
    {
        var builds = FrankenReleaseCatalog.Parse(Json(
            Build("1.9.0", "8.4.9"), Build("1.14.1", "8.4.10"), Build("1.14.1", "8.4.9"), Build("1.14.0", "8.5.1")));

        Assert.Equal(["1.14.1:8.4.10", "1.14.1:8.4.9", "1.14.0:8.5.1", "1.9.0:8.4.9"], builds.Select(b => $"{b.Frankenphp}:{b.Php}"));
    }

    [Fact]
    public void PhpMinors_AreNewestFirst_AndForMinorPicksThatLine()
    {
        var builds = FrankenReleaseCatalog.Parse(Json(
            Build("1.14.1", "8.3.37"), Build("1.14.1", "8.4.28"), Build("1.14.1", "8.5.13"), Build("1.14.1", "8.6.0"),
            Build("1.14.0", "8.5.12")));

        Assert.Equal(["8.6", "8.5", "8.4", "8.3"], FrankenReleaseCatalog.PhpMinors(builds));
        Assert.Equal(["1.14.1", "1.14.0"], FrankenReleaseCatalog.ForMinor(builds, "8.5").Select(b => b.Frankenphp));
        Assert.Empty(FrankenReleaseCatalog.ForMinor(builds, "7.4"));
    }

    [Fact]
    public void IsInstalled_NeedsBothVersionsToMatch()
    {
        var build = FrankenReleaseCatalog.Parse(Json(Build("1.14.1", "8.4.28"))).Single();

        Assert.True(FrankenReleaseCatalog.IsInstalled(build, "1.14.1", "8.4.28"));
        Assert.False(FrankenReleaseCatalog.IsInstalled(build, "1.14.1", "8.5.13"));
        Assert.False(FrankenReleaseCatalog.IsInstalled(build, "1.14.0", "8.4.28"));
        Assert.False(FrankenReleaseCatalog.IsInstalled(build, null, null));
    }

    [Fact]
    public void NoReleasesYet_IsAnEmptyList_NotAnError()
    {
        Assert.Empty(FrankenReleaseCatalog.Parse("[]"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"message\":\"API rate limit exceeded\"}")]
    public void BadResponses_AreRejectedWithAReadableError(string? json)
    {
        var ex = Assert.Throws<InvalidDataException>(() => FrankenReleaseCatalog.Parse(json));
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }

    [Fact]
    public void Display_ShowsBothVersionsAndTheSize()
    {
        var b = FrankenReleaseCatalog.Parse(Json(Build("1.14.1", "8.4.28"))).Single();

        Assert.Contains("FrankenPHP 1.14.1", b.Display);
        Assert.Contains("PHP 8.4.28", b.Display);
        Assert.Contains("MB", b.Display);
    }
}

public sealed class FrankenPhpInstallTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "php-manager-fphp-" + Guid.NewGuid().ToString("N"));

    public FrankenPhpInstallTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Dir(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    private static void Put(string dir, string rel, string content)
    {
        var path = Path.Combine(dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    [Fact]
    public void ReplaceRuntime_SwapsTheRuntime_AndKeepsServicesServyPhpIniAndBackups()
    {
        var install = Dir("install");
        Put(install, "frankenphp.exe", "old exe");
        Put(install, "php8ts.dll", "old php 8.5");
        Put(install, @"ext\php_redis.dll", "redis for 8.5");
        Put(install, @"ext\php_curl.dll", "curl 8.5");
        Put(install, @"services\laravel\Caddyfile", "my service");
        Put(install, @"servy\servy-cli.exe", "servy");
        Put(install, "php.ini", "my settings");
        Put(install, "cacert.pem", "certs");
        Put(install, @".php-ini-backups\php.ini.1.bak", "backup");

        var package = Dir("package");
        Put(package, "frankenphp.exe", "new exe");
        Put(package, "php8ts.dll", "new php 8.4");
        Put(package, @"ext\php_curl.dll", "curl 8.4");
        Put(package, "php.ini", "template from the zip");

        FrankenPhpInstall.ReplaceRuntime(install, package);

        Assert.Equal("new exe", File.ReadAllText(Path.Combine(install, "frankenphp.exe")));
        Assert.Equal("new php 8.4", File.ReadAllText(Path.Combine(install, "php8ts.dll")));
        Assert.Equal("curl 8.4", File.ReadAllText(Path.Combine(install, "ext", "php_curl.dll")));
        Assert.False(File.Exists(Path.Combine(install, "ext", "php_redis.dll")));          // belonged to the old PHP
        Assert.Equal("my service", File.ReadAllText(Path.Combine(install, "services", "laravel", "Caddyfile")));
        Assert.Equal("servy", File.ReadAllText(Path.Combine(install, "servy", "servy-cli.exe")));
        Assert.Equal("my settings", File.ReadAllText(Path.Combine(install, "php.ini")));   // the zip's php.ini must not win
        Assert.Equal("certs", File.ReadAllText(Path.Combine(install, "cacert.pem")));
        Assert.Equal("backup", File.ReadAllText(Path.Combine(install, ".php-ini-backups", "php.ini.1.bak")));
    }

    [Fact]
    public void ReplaceRuntime_IntoAnEmptyOrMissingFolder_JustInstalls()
    {
        var package = Dir("pkg");
        Put(package, "frankenphp.exe", "exe");
        Put(package, "php.ini", "from zip");
        var target = Path.Combine(_root, "fresh");

        FrankenPhpInstall.ReplaceRuntime(target, package);

        Assert.Equal("exe", File.ReadAllText(Path.Combine(target, "frankenphp.exe")));
        Assert.Equal("from zip", File.ReadAllText(Path.Combine(target, "php.ini")));
    }

    [Fact]
    public void VerifySha256_AcceptsTheRightHash_AndRejectsATamperedFile()
    {
        var file = Path.Combine(_root, "a.zip");
        File.WriteAllText(file, "hello");
        var hash = FrankenPhpInstall.Sha256Of(file);

        Assert.Equal("2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824", hash);
        FrankenPhpInstall.VerifySha256(file, hash.ToUpperInvariant());

        var ex = Assert.Throws<InvalidDataException>(() => FrankenPhpInstall.VerifySha256(file, new string('0', 64)));
        Assert.Contains("discarded", ex.Message);
    }

    [Fact]
    public void ExtractToTemp_UnpacksTheZip_ToAFreshFolder()
    {
        var src = Dir("zipsrc");
        Put(src, "frankenphp.exe", "exe");
        Put(src, @"ext\php_gd.dll", "gd");
        var zip = Path.Combine(_root, "p.zip");
        ZipFile.CreateFromDirectory(src, zip);

        var dir = FrankenPhpInstall.ExtractToTemp(zip);
        try
        {
            Assert.Equal("exe", File.ReadAllText(Path.Combine(dir, "frankenphp.exe")));
            Assert.Equal("gd", File.ReadAllText(Path.Combine(dir, "ext", "php_gd.dll")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("1.14.1", "1.14.1")]
    [InlineData("8.6.0.0", "8.6.0")]
    [InlineData("v1.14.1+abc", "1.14.1")]
    [InlineData("nothing", null)]
    [InlineData(null, null)]
    public void Extract_FindsTheVersionInAResourceString(string? text, string? expected)
    {
        Assert.Equal(expected, FrankenPhpInstall.Extract(text));
    }

    [Fact]
    public void ReadInstalled_ForAnEmptyFolder_IsUnknown()
    {
        Assert.Equal((null, null), FrankenPhpInstall.ReadInstalled(Dir("none")));
    }
}
