using System.Text.Json.Serialization;

namespace EzTierList.Core.Storage;

internal static class JsonDefaults {
    public static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
}

public static class FileOps {
    private static readonly SearchValues<char> InvalidNameChars = SearchValues.Create([.. Path.GetInvalidFileNameChars(), '/', '\\']);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);

    public static string StripInvalidFileChars(string value) {
        if (value.AsSpan().IndexOfAny(InvalidNameChars) < 0) return value;
        Span<char> buf = value.Length <= 256 ? stackalloc char[value.Length] : new char[value.Length];
        var n = 0; foreach (var c in value) if (!InvalidNameChars.Contains(c)) buf[n++] = c;
        return new string(buf[..n]);
    }

    public static string SanitizeFileName(string? raw, string fallback = "file", int maxLen = 64, bool trimPunct = true) {
        var s = (raw ?? "").Trim();
        if (s.Length > 0 && s.AsSpan().IndexOfAny(InvalidNameChars) >= 0)
            s = string.Create(s.Length, s, static (dst, src) => { for (var i = 0; i < src.Length; i++) dst[i] = InvalidNameChars.Contains(src[i]) ? '-' : src[i]; });
        if (trimPunct) s = s.Trim('-', '.', ' ');
        return string.IsNullOrWhiteSpace(s) ? fallback : s.Length > maxLen ? s[..maxLen] : s;
    }

    public static string ValidateArchivePath(string raw) {
        if (string.IsNullOrWhiteSpace(raw)) throw new InvalidDataException("Archive contains an empty entry path.");
        var norm = raw.Replace('\\', '/');
        if (norm.StartsWith('/') || norm.Contains(':') || norm.Contains('\0') || norm.Split('/').Contains(".."))
            throw new InvalidDataException($"Archive contains an unsafe entry path: '{raw}'.");
        return norm;
    }

    public static void WriteAtomicText(string path, string text) =>
        WriteAtomicAsync(path, (tmp, _) => { File.WriteAllText(tmp, text, new UTF8Encoding(false)); return Task.CompletedTask; }, CancellationToken.None).GetAwaiter().GetResult();

    public static Task WriteAtomicJsonAsync<T>(string path, T value, CancellationToken ct) =>
        WriteAtomicAsync(path, async (tmp, token) => { await using var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, true); await JsonSerializer.SerializeAsync(fs, value, JsonDefaults.Options, token).ConfigureAwait(false); }, ct);

    private static async Task WriteAtomicAsync(string path, Func<string, CancellationToken, Task> writeTmp, CancellationToken ct) {
        var full = Path.GetFullPath(path);
        if (Path.GetDirectoryName(full) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        var gate = Gates.GetOrAdd(full, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct).ConfigureAwait(false);
        var tmp = $"{full}.{Guid.NewGuid():N}.tmp";
        try {
            await writeTmp(tmp, ct).ConfigureAwait(false);
            for (var i = 0; ; i++) {
                try { File.Move(tmp, full, true); break; }
                catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && i < 3) { await Task.Delay(30 * (i + 1), ct).ConfigureAwait(false); }
            }
        }
        finally { TryDelete(tmp); gate.Release(); }
    }
    internal static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
}

internal static class HttpOps {
    public static HttpClient CreateClient(TimeSpan timeout, string ua, string accept) {
        var handler = new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5), MaxConnectionsPerServer = 12 };
        var c = new HttpClient(handler) { Timeout = timeout, DefaultRequestVersion = HttpVersion.Version20, DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower };
        c.DefaultRequestHeaders.UserAgent.ParseAdd(ua); c.DefaultRequestHeaders.Accept.ParseAdd(accept); return c;
    }

    public static async Task<long> CopyBoundedAsync(Stream src, Stream dst, long maxBytes, CancellationToken ct, bool throwOnExceed = true) {
        var buf = ArrayPool<byte>.Shared.Rent(81920);
        try {
            long total = 0; int read;
            while ((read = await src.ReadAsync(buf, ct)) > 0) {
                if ((total += read) > maxBytes) return throwOnExceed ? throw new InvalidDataException("Download exceeds the maximum allowed size.") : -1;
                await dst.WriteAsync(buf.AsMemory(0, read), ct);
            }
            return total;
        }
        finally { ArrayPool<byte>.Shared.Return(buf); }
    }
}
