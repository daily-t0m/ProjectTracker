using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace ProjectTracker.Core;

public sealed record UpdateInfo(Version Version, string Notes, long FileId, long Size, string Sha256);

/// <summary>Lets through GET requests to GitHub's file servers and nothing else. The key is never sent there.</summary>
public sealed class FileServerHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.Method != HttpMethod.Get || request.Content != null || request.Headers.Authorization != null) throw new InvalidOperationException("Updates are only downloaded, and without the key.");
        if (request.RequestUri is not { Scheme: "https" } u || !u.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Updates only come from GitHub.");
        return base.SendAsync(request, ct);
    }
}

/// <summary>Looks for a newer release in the app's public repo, without any key, and downloads its installer. A file that doesn't match GitHub's fingerprint is thrown away.</summary>
public sealed class Updater : IDisposable
{
    public const string FileName = "ProjectTracker-Setup.exe", Owner = "daily-t0m", Repo = "ProjectTracker"; const long Most = 300_000_000;
    readonly HttpClient api, files;

    public Updater(HttpMessageHandler? apiInner = null, HttpMessageHandler? fileInner = null)
    {
        SocketsHttpHandler Plain() => new() { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(15) };
        api = new HttpClient(new ReadOnlyHandler(apiInner ?? Plain())) { BaseAddress = new Uri("https://api.github.com/"), Timeout = TimeSpan.FromSeconds(30) };
        files = new HttpClient(new FileServerHandler(fileInner ?? Plain())) { Timeout = TimeSpan.FromMinutes(15) };
        foreach (var h in new[] { api, files }) h.DefaultRequestHeaders.UserAgent.ParseAdd("ProjectTracker/1.0");
    }

    static HttpRequestMessage Ask(string path, string accept)
    { var r = new HttpRequestMessage(HttpMethod.Get, path); r.Headers.Accept.ParseAdd(accept); return r; }

    /// <summary>The newer version, or null with a plain message.</summary>
    public async Task<(UpdateInfo? Update, string Message)> Check(Version mine, CancellationToken ct = default)
    {
        try
        {
            using var a = await api.SendAsync(Ask($"repos/{Owner}/{Repo}/releases/latest", "application/vnd.github+json"), ct).ConfigureAwait(false);
            if (a.StatusCode == HttpStatusCode.NotFound) return (null, "No versions have been posted yet.");
            if (!a.IsSuccessStatusCode) return (null, a.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests ? "GitHub is busy. Try again in an hour." : $"GitHub couldn't be checked (error {(int)a.StatusCode}).");
            using var doc = JsonDocument.Parse(await a.Content.ReadAsStringAsync(ct).ConfigureAwait(false)); var r = doc.RootElement;
            if (!Version.TryParse((r.GetProperty("tag_name").GetString() ?? "").TrimStart('v'), out var v)) return (null, "The newest version has an odd number, so it was skipped.");
            if (Three(v) <= Three(mine)) return (null, "You have the newest version.");
            foreach (var f in r.GetProperty("assets").EnumerateArray())
            {
                if (f.GetProperty("name").GetString() != FileName) continue; var size = f.GetProperty("size").GetInt64();
                var print = f.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString()! : "";
                if (!print.StartsWith("sha256:") || print.Length != 71 || size is <= 0 or > Most) break;
                return (new(Three(v), r.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? JobParser.Clean(b.GetString(), 400) : "", f.GetProperty("id").GetInt64(), size, print[7..].ToLowerInvariant()), $"Version {Three(v)} is ready.");
            }
            return (null, $"Version {Three(v)} exists, but its installer isn't complete yet.");
        }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested) { return (null, "Can't reach GitHub right now."); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or FormatException || e is InvalidOperationException { Source: "System.Text.Json" }) { return (null, "GitHub sent an answer the app can't read."); }
    }

    /// <summary>Downloads the installer. Returns null when it is damaged or isn't the file GitHub listed.</summary>
    public async Task<byte[]?> Download(UpdateInfo u, Action<double>? progress = null, CancellationToken ct = default)
    {
        try
        {
            using var a = await api.SendAsync(Ask($"repos/{Owner}/{Repo}/releases/assets/{u.FileId}", "application/octet-stream"), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (a.StatusCode is not (HttpStatusCode.Found or HttpStatusCode.TemporaryRedirect) || a.Headers.Location is not { IsAbsoluteUri: true } from) return null;
            using var f = await files.SendAsync(new HttpRequestMessage(HttpMethod.Get, from), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!f.IsSuccessStatusCode) return null;
            var bytes = new byte[u.Size]; var got = 0; using var s = await f.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            while (got < bytes.Length) { var n = await s.ReadAsync(bytes.AsMemory(got, Math.Min(1 << 17, bytes.Length - got)), ct).ConfigureAwait(false); if (n == 0) return null; got += n; progress?.Invoke((double)got / bytes.Length); }
            if (await s.ReadAsync(new byte[1], ct).ConfigureAwait(false) != 0) return null;
            return Convert.ToHexStringLower(SHA256.HashData(bytes)) == u.Sha256 ? bytes : null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException || e is OperationCanceledException && !ct.IsCancellationRequested) { return null; }
    }
    static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
    public void Dispose() { api.Dispose(); files.Dispose(); }
}
