using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EzTierList.Core.Storage;

public sealed record GitHubReleaseInfo(
    string TagName,
    string VersionText,
    string DownloadUrl,
    string AssetName,
    string? ChecksumUrl,
    string? ReleasePageUrl);

public sealed class GitHubReleaseUpdater
{
    public const string DefaultOwner = "LowComDenom";
    public const string DefaultRepo = "ez-tierlist";
    private const long MaxDownloadBytes = 250L * 1024 * 1024;

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromMinutes(3)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ez-tierlist-updater");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static bool TryParseVersion(string? raw, out Version version, out bool isPrerelease)
    {
        version = new Version(0, 0, 0, 0);
        isPrerelease = false;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        var plusIdx = s.IndexOf('+');
        if (plusIdx >= 0) s = s[..plusIdx];
        var dashIdx = s.IndexOf('-');
        if (dashIdx >= 0)
        {
            isPrerelease = true;
            s = s[..dashIdx];
        }
        s = s.Trim();
        if (s.Length == 0) return false;

        if (!Version.TryParse(s, out var parsed) || parsed is null) return false;
        version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision));
        return true;
    }

    public static bool IsNewerVersion(string? currentVersion, string? latestVersion)
    {
        if (!TryParseVersion(latestVersion, out var latest, out var latestPre)) return false;
        if (!TryParseVersion(currentVersion, out var current, out var currentPre)) return true;

        var cmp = latest.CompareTo(current);
        if (cmp != 0) return cmp > 0;
        return currentPre && !latestPre;
    }

    public static GitHubReleaseInfo? ParseLatestReleaseJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("tag_name", out var tagProp) || tagProp.ValueKind != JsonValueKind.String) return null;
        var tag = tagProp.GetString()?.Trim();
        if (string.IsNullOrWhiteSpace(tag)) return null;

        var pageUrl = root.TryGetProperty("html_url", out var htmlProp) && htmlProp.ValueKind == JsonValueKind.String
            ? htmlProp.GetString()
            : null;

        if (!root.TryGetProperty("assets", out var assetsProp) || assetsProp.ValueKind != JsonValueKind.Array) return null;

        var assets = new List<(string Name, string Url)>();
        foreach (var el in assetsProp.EnumerateArray())
        {
            if (!el.TryGetProperty("name", out var nProp) || nProp.ValueKind != JsonValueKind.String) continue;
            if (!el.TryGetProperty("browser_download_url", out var uProp) || uProp.ValueKind != JsonValueKind.String) continue;
            var name = nProp.GetString()?.Trim();
            var url = uProp.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url)) continue;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https") continue;
            assets.Add((name, uri.AbsoluteUri));
        }

        var chosen = assets.FirstOrDefault(a => a.Name.EndsWith("-win-x64.zip", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(chosen.Name))
            chosen = assets.FirstOrDefault(a => a.Name.EndsWith("-win-x64.exe", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(chosen.Name)) return null;

        var checksumName = chosen.Name + ".sha256";
        var checksum = assets.FirstOrDefault(a => a.Name.Equals(checksumName, StringComparison.OrdinalIgnoreCase));

        var cleanTag = tag.StartsWith('v') || tag.StartsWith('V') ? tag[1..] : tag;
        return new GitHubReleaseInfo(
            TagName: tag,
            VersionText: $"v{cleanTag}",
            DownloadUrl: chosen.Url,
            AssetName: chosen.Name,
            ChecksumUrl: string.IsNullOrEmpty(checksum.Url) ? null : checksum.Url,
            ReleasePageUrl: pageUrl);
    }

    public static bool VerifySha256(string filePath, string checksumFileContent)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath) || string.IsNullOrWhiteSpace(checksumFileContent))
            return false;

        var expected = checksumFileContent
            .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault()?.Trim();
        if (expected is null || expected.Length != 64 || !expected.All(Uri.IsHexDigit))
            return false;

        using var fs = File.OpenRead(filePath);
        var actual = Convert.ToHexString(SHA256.HashData(fs));
        return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
    }

    public static string ExtractAndStageUpdate(
        string downloadedFilePath,
        string assetName,
        string currentExePath,
        out string? multiFilePayloadDir,
        out string stageRootDir)
    {
        multiFilePayloadDir = null;
        stageRootDir = "";

        if (string.IsNullOrWhiteSpace(currentExePath))
            throw new InvalidOperationException("Unable to determine the current executable path.");
        var fullExePath = Path.GetFullPath(currentExePath);
        var exeName = Path.GetFileName(fullExePath);
        if (exeName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("In-place updating is not supported when running under dotnet.exe.");

        var installDir = Path.GetDirectoryName(fullExePath);
        if (string.IsNullOrWhiteSpace(installDir) || !Directory.Exists(installDir))
            throw new DirectoryNotFoundException("The application folder could not be found.");

        EnsureWritableDirectory(installDir);

        stageRootDir = Path.Combine(Path.GetTempPath(), $"ez-tierlist-update-{Guid.NewGuid():N}");
        var payloadDir = Path.Combine(stageRootDir, "payload");
        Directory.CreateDirectory(payloadDir);
        var payloadRootPrefix = Path.GetFullPath(payloadDir) + Path.DirectorySeparatorChar;

        try
        {
            if (assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var zip = ZipFile.OpenRead(downloadedFilePath);
                foreach (var entry in zip.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    var rel = entry.FullName.Replace('\\', '/');
                    if (rel.StartsWith('/') || rel.Contains(':') || rel.Contains('\0') || rel.Split('/').Contains(".."))
                        throw new InvalidDataException($"Release archive contains an unsafe path: '{entry.FullName}'.");

                    var dest = Path.GetFullPath(Path.Combine(payloadDir, rel));
                    if (!dest.StartsWith(payloadRootPrefix, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"Release archive entry escapes target folder: '{entry.FullName}'.");

                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    entry.ExtractToFile(dest, overwrite: true);
                }
            }
            else if (assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(downloadedFilePath, Path.Combine(payloadDir, "EzTierList.App.exe"), overwrite: true);
            }
            else
            {
                throw new InvalidDataException($"Unsupported release asset format: '{assetName}'.");
            }

            var extractedFiles = Directory.GetFiles(payloadDir, "*", SearchOption.AllDirectories);
            var payloadExe = Path.Combine(payloadDir, "EzTierList.App.exe");
            if (!File.Exists(payloadExe))
            {
                var topExes = Directory.GetFiles(payloadDir, "*.exe", SearchOption.TopDirectoryOnly);
                if (topExes.Length != 1)
                    throw new InvalidDataException("Release package does not contain EzTierList.App.exe.");
                payloadExe = topExes[0];
            }

            if (extractedFiles.Length == 1)
            {
                var stagedExe = fullExePath + ".new";
                File.Copy(payloadExe, stagedExe, overwrite: true);
                return stagedExe;
            }

            multiFilePayloadDir = payloadDir;
            return payloadExe;
        }
        catch
        {
            try { if (Directory.Exists(stageRootDir)) Directory.Delete(stageRootDir, recursive: true); } catch { }
            throw;
        }
    }

    public static string BuildApplyScript(
        string currentExePath,
        string stagedExePath,
        string? multiFilePayloadDir,
        string stageRootDir)
    {
        var fullTarget = Path.GetFullPath(currentExePath);
        var fullStaged = Path.GetFullPath(stagedExePath);
        var fullStageRoot = Path.GetFullPath(stageRootDir);
        var installDir = Path.GetDirectoryName(fullTarget) ?? "";

        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("setlocal DisableDelayedExpansion");
        sb.AppendLine($"set \"TARGET={EscapeCmdValue(fullTarget)}\"");
        sb.AppendLine($"set \"STAGED={EscapeCmdValue(fullStaged)}\"");
        sb.AppendLine($"set \"STAGE_DIR={EscapeCmdValue(fullStageRoot)}\"");
        if (!string.IsNullOrWhiteSpace(multiFilePayloadDir))
        {
            sb.AppendLine($"set \"PAYLOAD_DIR={EscapeCmdValue(Path.GetFullPath(multiFilePayloadDir))}\"");
            sb.AppendLine($"set \"INSTALL_DIR={EscapeCmdValue(installDir)}\"");
        }
        sb.AppendLine("set /a TRIES=0");
        sb.AppendLine(":retry");
        sb.AppendLine("ping -n 2 127.0.0.1 >nul");
        if (string.IsNullOrWhiteSpace(multiFilePayloadDir))
        {
            sb.AppendLine("move /y \"%STAGED%\" \"%TARGET%\" >nul 2>&1");
        }
        else
        {
            sb.AppendLine("copy /y \"%STAGED%\" \"%TARGET%\" >nul 2>&1");
            sb.AppendLine("if errorlevel 1 goto wait");
            sb.AppendLine("xcopy /e /y /i /q \"%PAYLOAD_DIR%\\*\" \"%INSTALL_DIR%\\\" >nul 2>&1");
        }
        sb.AppendLine("if not errorlevel 1 goto launch");
        sb.AppendLine(":wait");
        sb.AppendLine("set /a TRIES+=1");
        sb.AppendLine("if %TRIES% LSS 40 goto retry");
        sb.AppendLine("goto cleanup");
        sb.AppendLine(":launch");
        sb.AppendLine("start \"\" \"%TARGET%\"");
        sb.AppendLine(":cleanup");
        sb.AppendLine("rmdir /s /q \"%STAGE_DIR%\" >nul 2>&1");
        sb.AppendLine("del /f /q \"%~f0\" >nul 2>&1");
        return sb.ToString();
    }

    public async Task<GitHubReleaseInfo> GetLatestReleaseAsync(
        string owner = DefaultOwner,
        string repo = DefaultRepo,
        CancellationToken ct = default)
    {
        var url = $"https://api.github.com/repos/{owner}/{repo}/releases/latest";
        using var resp = await Http.GetAsync(url, ct);
        if (resp.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException("No published GitHub release was found.");
        if (resp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new InvalidOperationException("GitHub API rate limit reached. Please try again later.");
        resp.EnsureSuccessStatusCode();

        var json = await resp.Content.ReadAsStringAsync(ct);
        return ParseLatestReleaseJson(json)
            ?? throw new InvalidDataException("Latest GitHub release does not include a Windows x64 download.");
    }

    public async Task<string> DownloadAndStageReleaseAsync(
        GitHubReleaseInfo release,
        string currentExePath,
        IProgress<string>? status = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(release);
        var dlDir = Path.Combine(Path.GetTempPath(), $"ez-tierlist-dl-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dlDir);
        var dlFile = Path.Combine(dlDir, Path.GetFileName(release.AssetName));

        try
        {
            status?.Report($"Downloading {release.VersionText}...");
            using (var resp = await Http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                if (resp.Content.Headers.ContentLength is > MaxDownloadBytes)
                    throw new InvalidDataException("Release download exceeds the maximum allowed size.");

                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = new FileStream(dlFile, FileMode.Create, FileAccess.Write, FileShare.None);
                var buf = new byte[81920];
                long total = 0;
                int read;
                while ((read = await src.ReadAsync(buf, ct)) > 0)
                {
                    total += read;
                    if (total > MaxDownloadBytes)
                        throw new InvalidDataException("Release download exceeds the maximum allowed size.");
                    await dst.WriteAsync(buf.AsMemory(0, read), ct);
                }
            }

            if (!string.IsNullOrWhiteSpace(release.ChecksumUrl))
            {
                status?.Report("Verifying download checksum...");
                var checksumText = await Http.GetStringAsync(release.ChecksumUrl, ct);
                if (!VerifySha256(dlFile, checksumText))
                    throw new InvalidDataException("Downloaded release failed SHA-256 checksum verification.");
            }

            status?.Report("Preparing update...");
            var stagedExe = ExtractAndStageUpdate(dlFile, release.AssetName, currentExePath, out var multiFileDir, out var stageRoot);
            var script = BuildApplyScript(currentExePath, stagedExe, multiFileDir, stageRoot);
            var scriptPath = Path.Combine(Path.GetTempPath(), $"ez-tierlist-apply-{Guid.NewGuid():N}.cmd");
            await File.WriteAllTextAsync(scriptPath, script, new UTF8Encoding(false), ct);
            return scriptPath;
        }
        finally
        {
            try { if (Directory.Exists(dlDir)) Directory.Delete(dlDir, recursive: true); } catch { }
        }
    }

    public static void LaunchApplyScript(string scriptPath)
    {
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{scriptPath}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        });
    }

    private static void EnsureWritableDirectory(string dir)
    {
        var probe = Path.Combine(dir, $".ez-update-check-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(probe, "");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            throw new UnauthorizedAccessException($"Cannot write to install folder \"{dir}\". Move the app to a user-writable folder or run as administrator.", ex);
        }
        finally
        {
            try { if (File.Exists(probe)) File.Delete(probe); } catch { }
        }
    }

    private static string EscapeCmdValue(string value) => value.Replace("\"", "\"\"");
}
