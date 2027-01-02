using System.Diagnostics;

namespace EzTierList.Core.Storage;

public sealed record GitHubReleaseInfo(string TagName, string VersionText, string DownloadUrl, string AssetName, string? ChecksumUrl, string? ReleasePageUrl);

public sealed class GitHubReleaseUpdater {
    public const string DefaultOwner = "LowComDenom", DefaultRepo = "ez-tierlist";
    private const long MaxDownloadBytes = 250L * 1024 * 1024;
    private static readonly JsonSerializerOptions GhJson = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static readonly HttpClient Http = HttpOps.CreateClient(TimeSpan.FromMinutes(3), "ez-tierlist-updater", "application/vnd.github+json");
    private sealed record GhAsset(string? Name, string? BrowserDownloadUrl);
    private sealed record GhRelease(string? TagName, string? HtmlUrl, GhAsset[]? Assets);

    public static bool TryParseVersion(string? raw, out Version version, out bool isPrerelease) {
        version = new(0, 0, 0, 0); isPrerelease = false;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var s = raw.Trim(); if (s is ['v' or 'V', .. var rest]) s = rest;
        if (s.IndexOf('+') is >= 0 and var p) s = s[..p];
        if (s.IndexOf('-') is >= 0 and var d) { isPrerelease = true; s = s[..d]; }
        if (!Version.TryParse(s.Trim(), out var parsed) || parsed is null) return false;
        version = new(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision)); return true;
    }

    public static bool IsNewerVersion(string? cur, string? latest) {
        if (!TryParseVersion(latest, out var l, out var lp)) return false;
        if (!TryParseVersion(cur, out var c, out var cp)) return true;
        return l.CompareTo(c) is not 0 and var cmp ? cmp > 0 : cp && !lp;
    }

    public static GitHubReleaseInfo? ParseLatestReleaseJson(string json) {
        if (string.IsNullOrWhiteSpace(json) || JsonSerializer.Deserialize<GhRelease>(json, GhJson) is not { Assets: not null } rel || string.IsNullOrWhiteSpace(rel.TagName)) return null;
        var tag = rel.TagName.Trim();
        var assets = rel.Assets.Select(a => (Name: a.Name?.Trim() ?? "", Url: a.BrowserDownloadUrl?.Trim() ?? ""))
            .Where(a => a.Name.Length > 0 && Uri.TryCreate(a.Url, UriKind.Absolute, out var u) && u.Scheme == "https").Select(a => (a.Name, Url: new Uri(a.Url).AbsoluteUri)).ToList();
        var chosen = assets.FirstOrDefault(a => a.Name.EndsWith("-win-x64.zip", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(chosen.Name)) chosen = assets.FirstOrDefault(a => a.Name.EndsWith("-win-x64.exe", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(chosen.Name)) return null;
        var cs = assets.FirstOrDefault(a => a.Name.Equals(chosen.Name + ".sha256", StringComparison.OrdinalIgnoreCase));
        return new(tag, $"v{(tag is ['v' or 'V', .. var r] ? r : tag)}", chosen.Url, chosen.Name, string.IsNullOrEmpty(cs.Url) ? null : cs.Url, rel.HtmlUrl);
    }

    public static bool VerifySha256(string filePath, string checksumText) {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath) || string.IsNullOrWhiteSpace(checksumText)) return false;
        var exp = checksumText.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        if (exp is not { Length: 64 } || !exp.All(Uri.IsHexDigit)) return false;
        using var fs = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(fs)).Equals(exp, StringComparison.OrdinalIgnoreCase);
    }

    public static string ExtractAndStageUpdate(string dlPath, string assetName, string currentExe, out string? multiDir, out string stageRoot) {
        multiDir = null; stageRoot = "";
        if (string.IsNullOrWhiteSpace(currentExe)) throw new InvalidOperationException("Unable to determine the current executable path.");
        var fullExe = Path.GetFullPath(currentExe);
        if (Path.GetFileName(fullExe).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("In-place updating is not supported when running under dotnet.exe.");
        var installDir = Path.GetDirectoryName(fullExe);
        if (string.IsNullOrWhiteSpace(installDir) || !Directory.Exists(installDir)) throw new DirectoryNotFoundException("The application folder could not be found.");

        EnsureWritableDirectory(installDir);
        stageRoot = Path.Combine(Path.GetTempPath(), $"ez-tierlist-update-{Guid.NewGuid():N}");
        var payloadDir = Directory.CreateDirectory(Path.Combine(stageRoot, "payload")).FullName;
        var rootPrefix = Path.GetFullPath(payloadDir) + Path.DirectorySeparatorChar;
        try {
            if (assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) {
                using var zip = ZipFile.OpenRead(dlPath);
                foreach (var entry in zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name))) {
                    var dest = Path.GetFullPath(Path.Combine(payloadDir, FileOps.ValidateArchivePath(entry.FullName)));
                    if (!dest.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"Release archive entry escapes target folder: '{entry.FullName}'.");
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!); entry.ExtractToFile(dest, true);
                }
            }
            else if (assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) File.Copy(dlPath, Path.Combine(payloadDir, "EzTierList.App.exe"), true);
            else throw new InvalidDataException($"Unsupported release asset format: '{assetName}'.");

            var extracted = Directory.GetFiles(payloadDir, "*", SearchOption.AllDirectories);
            var payloadExe = Path.Combine(payloadDir, "EzTierList.App.exe");
            if (!File.Exists(payloadExe)) { var top = Directory.GetFiles(payloadDir, "*.exe", SearchOption.TopDirectoryOnly); payloadExe = top.Length == 1 ? top[0] : throw new InvalidDataException("Release package does not contain EzTierList.App.exe."); }
            if (extracted.Length == 1) { var staged = fullExe + ".new"; File.Copy(payloadExe, staged, true); return staged; }
            multiDir = payloadDir; return payloadExe;
        }
        catch { try { if (Directory.Exists(stageRoot)) Directory.Delete(stageRoot, true); } catch { } throw; }
    }

    public static string BuildApplyScript(string currentExe, string stagedExe, string? multiDir, string stageRoot) {
        static string Esc(string v) => v.Replace("\"", "\"\"");
        var fullTarget = Path.GetFullPath(currentExe);
        var extra = string.IsNullOrWhiteSpace(multiDir) ? ""
            : $"set \"PAYLOAD_DIR={Esc(Path.GetFullPath(multiDir))}\"\r\nset \"INSTALL_DIR={Esc(Path.GetDirectoryName(fullTarget) ?? "")}\"\r\n";
        var copy = string.IsNullOrWhiteSpace(multiDir) ? "move /y \"%STAGED%\" \"%TARGET%\" >nul 2>&1"
            : "copy /y \"%STAGED%\" \"%TARGET%\" >nul 2>&1\r\nif errorlevel 1 goto wait\r\nxcopy /e /y /i /q \"%PAYLOAD_DIR%\\*\" \"%INSTALL_DIR%\\\" >nul 2>&1";
        return $"@echo off\r\nsetlocal DisableDelayedExpansion\r\nset \"TARGET={Esc(fullTarget)}\"\r\nset \"STAGED={Esc(Path.GetFullPath(stagedExe))}\"\r\nset \"STAGE_DIR={Esc(Path.GetFullPath(stageRoot))}\"\r\n{extra}"
            + $"set /a TRIES=0\r\n:retry\r\nping -n 2 127.0.0.1 >nul\r\n{copy}\r\nif not errorlevel 1 goto launch\r\n:wait\r\nset /a TRIES+=1\r\nif %TRIES% LSS 40 goto retry\r\ngoto cleanup\r\n:launch\r\nstart \"\" \"%TARGET%\"\r\n:cleanup\r\nrmdir /s /q \"%STAGE_DIR%\" >nul 2>&1\r\ndel /f /q \"%~f0\" >nul 2>&1\r\n";
    }

    public async Task<GitHubReleaseInfo> GetLatestReleaseAsync(string owner = DefaultOwner, string repo = DefaultRepo, CancellationToken ct = default) {
        using var resp = await Http.GetAsync($"https://api.github.com/repos/{owner}/{repo}/releases/latest", ct);
        if (resp.StatusCode == HttpStatusCode.NotFound) throw new InvalidOperationException("No published GitHub release was found.");
        if (resp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests) throw new InvalidOperationException("GitHub API rate limit reached. Please try again later.");
        resp.EnsureSuccessStatusCode();
        return ParseLatestReleaseJson(await resp.Content.ReadAsStringAsync(ct)) ?? throw new InvalidDataException("Latest GitHub release does not include a Windows x64 download.");
    }

    public async Task<string> DownloadAndStageReleaseAsync(GitHubReleaseInfo rel, string currentExe, IProgress<string>? status = null, CancellationToken ct = default) {
        ArgumentNullException.ThrowIfNull(rel);
        var dlDir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ez-tierlist-dl-{Guid.NewGuid():N}")).FullName;
        var dlFile = Path.Combine(dlDir, Path.GetFileName(rel.AssetName));
        try {
            status?.Report($"Downloading {rel.VersionText}...");
            using (var resp = await Http.GetAsync(rel.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct)) {
                resp.EnsureSuccessStatusCode();
                if (resp.Content.Headers.ContentLength is > MaxDownloadBytes) throw new InvalidDataException("Release download exceeds the maximum allowed size.");
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = new FileStream(dlFile, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
                await HttpOps.CopyBoundedAsync(src, dst, MaxDownloadBytes, ct);
            }
            if (!string.IsNullOrWhiteSpace(rel.ChecksumUrl)) {
                status?.Report("Verifying download checksum...");
                if (!VerifySha256(dlFile, await Http.GetStringAsync(rel.ChecksumUrl, ct))) throw new InvalidDataException("Downloaded release failed SHA-256 checksum verification.");
            }
            status?.Report("Preparing update...");
            var staged = ExtractAndStageUpdate(dlFile, rel.AssetName, currentExe, out var multiDir, out var stageRoot);
            var scriptPath = Path.Combine(Path.GetTempPath(), $"ez-tierlist-apply-{Guid.NewGuid():N}.cmd");
            await File.WriteAllTextAsync(scriptPath, BuildApplyScript(currentExe, staged, multiDir, stageRoot), new UTF8Encoding(false), ct);
            return scriptPath;
        }
        finally { try { if (Directory.Exists(dlDir)) Directory.Delete(dlDir, true); } catch { } }
    }

    public static void LaunchApplyScript(string scriptPath) => Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{scriptPath}\"") { UseShellExecute = false, CreateNoWindow = true });

    private static void EnsureWritableDirectory(string dir) {
        var probe = Path.Combine(dir, $".ez-update-check-{Guid.NewGuid():N}.tmp");
        try { File.WriteAllText(probe, ""); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { throw new UnauthorizedAccessException($"Cannot write to install folder \"{dir}\". Move the app to a user-writable folder or run as administrator.", ex); }
        finally { FileOps.TryDelete(probe); }
    }
}
