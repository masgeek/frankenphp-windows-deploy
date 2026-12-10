using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace PhpManager;

/// <summary>
/// File-level steps of replacing the single FrankenPHP install: what is installed now, integrity of the download, and
/// swapping the runtime while keeping the user's services, Servy and php.ini.
/// </summary>
public static class FrankenPhpInstall
{
    /// <summary>
    /// Kept when the runtime is replaced: service definitions and logs, the Servy CLI, the user's php.ini, the CA bundle.
    /// Anything starting with a dot (php.ini backups) is kept too.
    /// </summary>
    public static readonly string[] Preserved = ["services", "servy", "php.ini", "cacert.pem"];

    /// <summary>
    /// FrankenPHP and PHP versions of the install, read from the files' version resources (nothing is run):
    /// frankenphp.exe carries the FrankenPHP version, php8ts.dll the PHP version. Null when unknown.
    /// </summary>
    public static (string? Frankenphp, string? Php) ReadInstalled(string dir)
    {
        return (Version(Path.Combine(dir, "frankenphp.exe"), product: true), Version(Path.Combine(dir, "php8ts.dll"), product: false));

        static string? Version(string file, bool product)
        {
            if (!File.Exists(file))
                return null;

            try
            {
                var info = FileVersionInfo.GetVersionInfo(file);
                return Extract(product ? info.ProductVersion ?? info.FileVersion : info.FileVersion ?? info.ProductVersion);
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>First x.y.z in the text (version resources can look like "1.14.1" or "8.6.0.0" or "v1.14.1+abc").</summary>
    public static string? Extract(string? text)
    {
        var m = Regex.Match(text ?? "", @"\d+\.\d+\.\d+");
        return m.Success ? m.Value : null;
    }

    public static string Sha256Of(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    /// <summary>Throws when the file's SHA-256 differs from the one the release advertises.</summary>
    public static void VerifySha256(string file, string expected)
    {
        var actual = Sha256Of(file);
        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(
                $"The downloaded file is not the one the release lists (SHA-256 {actual[..12]}... instead of {expected[..12]}...). It was discarded.");
    }

    /// <summary>
    /// Replaces the runtime in <paramref name="installDir"/> with the contents of the extracted package. Everything the
    /// old runtime owned (its exe, PHP DLLs and ext folder) is removed first so files of the previous PHP minor cannot
    /// linger and mix with the new one; <see cref="Preserved"/> items and dot-folders are left alone.
    /// </summary>
    public static void ReplaceRuntime(string installDir, string extractedDir)
    {
        Directory.CreateDirectory(installDir);

        foreach (var entry in Directory.GetFileSystemEntries(installDir))
        {
            var name = Path.GetFileName(entry);
            if (name.StartsWith('.') || Preserved.Contains(name, StringComparer.OrdinalIgnoreCase))
                continue;

            if (Directory.Exists(entry))
                Directory.Delete(entry, recursive: true);
            else
                File.Delete(entry);
        }

        CopyTree(extractedDir, installDir);
    }

    /// <summary>Extracts a zip into an empty temp folder and returns it.</summary>
    public static string ExtractToTemp(string zip)
    {
        var dir = Path.Combine(Path.GetTempPath(), "frankenphp-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        ZipFile.ExtractToDirectory(zip, dir, overwriteFiles: true);
        return dir;
    }

    private static void CopyTree(string source, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (var file in Directory.GetFiles(source))
        {
            // a preserved file (the user's php.ini) is never overwritten by one from the package
            var name = Path.GetFileName(file);
            var target = Path.Combine(dest, name);
            if (File.Exists(target) && Preserved.Contains(name, StringComparer.OrdinalIgnoreCase))
                continue;

            File.Copy(file, target, overwrite: true);
        }

        foreach (var dir in Directory.GetDirectories(source))
        {
            var name = Path.GetFileName(dir);
            if (Preserved.Contains(name, StringComparer.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(dest, name)))
                continue;

            CopyTree(dir, Path.Combine(dest, name));
        }
    }
}
