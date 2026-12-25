using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ProjectTracker.Core;

public enum Link { NoKey, Checking, Ok, WrongKey, NoAccess, NoJobs, Offline, Busy, Trouble }

public sealed record LinkState(Link Link, string Message, DateTimeOffset? KeyEnds = null, DateTimeOffset? RetryAt = null);

/// <summary>Lets through GET requests to api.github.com and nothing else, so the app cannot write to GitHub.</summary>
public sealed class ReadOnlyHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.Method != HttpMethod.Get || request.Content != null)
            throw new InvalidOperationException("Project Tracker only reads from GitHub.");
        if (request.RequestUri is not { Scheme: "https", Host: "api.github.com" })
            throw new InvalidOperationException("Project Tracker only talks to api.github.com.");
        return base.SendAsync(request, ct);
    }
}

public sealed class GitHubReader : IDisposable
{
    readonly HttpClient http;
    readonly Func<string?> key;

    public GitHubReader(Func<string?> key, HttpMessageHandler? inner = null)
    {
        this.key = key;
        http = new HttpClient(new ReadOnlyHandler(inner ?? new SocketsHttpHandler
        { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(10), ConnectTimeout = TimeSpan.FromSeconds(15) }))
        { BaseAddress = new Uri("https://api.github.com/"), Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 20_000_000 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ProjectTracker/1.0");
        http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
    }

    /// <summary>Says what is wrong with a key before it is saved, or null when it looks right.</summary>
    public static string? KeyProblem(string key)
    {
        key = key.Trim();
        if (key.Length == 0) return "Paste your GitHub key first.";
        if (key.Any(c => char.IsWhiteSpace(c) || c > 126)) return "That isn't a GitHub key. It should have no spaces.";
        if (key.StartsWith("ghp_") || key.StartsWith("gho_") || key.StartsWith("ghu_"))
            return "That is an older kind of key that can change things. Make a fine-grained key instead.";
        if (!key.StartsWith("github_pat_") || key.Length < 40) return "That isn't a fine-grained key. It should start with github_pat_.";
        return null;
    }

    /// <summary>Reads "name/repo" or a github.com link. Null when it isn't one.</summary>
    public static (string Owner, string Repo)? RepoName(string text)
    {
        text = text.Trim(); foreach (var start in new[] { "https://github.com/", "http://github.com/", "github.com/" }) if (text.StartsWith(start, StringComparison.OrdinalIgnoreCase)) text = text[start.Length..];
        var p = text.TrimEnd('/').Split('/'); if (p.Length != 2) return null; if (p[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase)) p[1] = p[1][..^4];
        return p.All(x => x.Length is > 0 and <= 100 && x is not ("." or "..") && x.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) ? (p[0], p[1]) : null;
    }

    async Task<HttpResponseMessage> Get(string path, string? etag, bool raw, CancellationToken ct)
    {
        var r = new HttpRequestMessage(HttpMethod.Get, path);
        r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key());
        r.Headers.Accept.ParseAdd(raw ? "application/vnd.github.raw+json" : "application/vnd.github+json");
        if (!string.IsNullOrEmpty(etag)) r.Headers.TryAddWithoutValidation("If-None-Match", etag);
        return await http.SendAsync(r, ct).ConfigureAwait(false);
    }

    /// <summary>Checks the jobs folder and downloads only the files that changed. The cache is changed only when a whole check works.</summary>
    public async Task<(LinkState State, bool Changed)> Check(Cache cache, string owner, string repo, DateTimeOffset now, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(key())) return (new(Link.NoKey, "GitHub isn't set up"), false);
        if (owner.Length == 0 || repo.Length == 0) return (new(Link.NoAccess, "Choose your GitHub repo in Settings"), false);
        var root = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}";
        var source = $"{owner}/{repo}";
        if (cache.Source != source) lock (cache) { cache.Source = source; cache.ETag = ""; cache.Files.Clear(); cache.LastGood = null; }
        DateTimeOffset? ends = null;
        try
        {
            using var tree = await Get($"{root}/git/trees/HEAD:jobs", cache.ETag, false, ct).ConfigureAwait(false);
            ends = Ends(tree);
            if (tree.StatusCode == HttpStatusCode.NotModified) { cache.LastGood = now; return (new(Link.Ok, "", ends), false); }
            if (tree.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict)
            {
                using var home = await Get(root, null, false, ct).ConfigureAwait(false);
                if (home.IsSuccessStatusCode) return (new(Link.NoJobs, $"{source} has no jobs folder yet", ends), false);
                return (await Problem(home, source, now, ends, ct).ConfigureAwait(false), false);
            }
            if (!tree.IsSuccessStatusCode) return (await Problem(tree, source, now, ends, ct).ConfigureAwait(false), false);

            var listed = new Dictionary<string, string>();
            using (var doc = JsonDocument.Parse(await tree.Content.ReadAsStringAsync(ct).ConfigureAwait(false)))
                foreach (var f in doc.RootElement.GetProperty("tree").EnumerateArray())
                {
                    var name = f.GetProperty("path").GetString() ?? "";
                    if (f.GetProperty("type").GetString() != "blob" || !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                    if (f.TryGetProperty("size", out var size) && size.GetInt64() > JobParser.MaxBytes) continue;
                    listed[name] = f.GetProperty("sha").GetString() ?? "";
                }

            var fresh = new Dictionary<string, CachedFile>();
            foreach (var (name, sha) in listed.Where(l => !cache.Files.TryGetValue(l.Key, out var had) || had.Sha != l.Value))
            {
                using var blob = await Get($"{root}/git/blobs/{Uri.EscapeDataString(sha)}", null, true, ct).ConfigureAwait(false);
                if (!blob.IsSuccessStatusCode) return (await Problem(blob, source, now, ends, ct).ConfigureAwait(false), false);
                var text = await blob.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                cache.Files.TryGetValue(name, out var old);
                var good = JobParser.Parse(name, text, out _) != null;
                fresh[name] = new CachedFile { Sha = sha, Text = text, LastGoodText = good ? null : old?.LastGoodText ?? old?.Text };
            }
            lock (cache)
            {
            var gone = cache.Files.Keys.Where(k => !listed.ContainsKey(k)).ToList();
            foreach (var g in gone) cache.Files.Remove(g);
            foreach (var (name, file) in fresh) cache.Files[name] = file;
            cache.ETag = tree.Headers.TryGetValues("ETag", out var tag) ? tag.FirstOrDefault() ?? "" : "";
            cache.LastGood = now;
            return (new(Link.Ok, "", ends), fresh.Count > 0 || gone.Count > 0);
            }
        }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested)
        { return (new(Link.Offline, "Can't reach GitHub", ends), false); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException { Source: "System.Text.Json" })
        { return (new(Link.Trouble, "GitHub sent an answer the app can't read", ends), false); }
    }

    static async Task<LinkState> Problem(HttpResponseMessage r, string source, DateTimeOffset now, DateTimeOffset? ends, CancellationToken ct)
    {
        var body = await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var code = (int)r.StatusCode;
        if (code == 401) return new(Link.WrongKey, "GitHub refused your key. It may be wrong, deleted or expired", ends);
        var used = r.Headers.TryGetValues("X-RateLimit-Remaining", out var left) && left.FirstOrDefault() == "0";
        if (code == 429 || code == 403 && (used || r.Headers.RetryAfter != null || body.Contains("rate limit", StringComparison.OrdinalIgnoreCase)))
        {
            var retry = r.Headers.RetryAfter?.Delta is { } d ? now + d
                : r.Headers.TryGetValues("X-RateLimit-Reset", out var reset) && long.TryParse(reset.FirstOrDefault(), out var s)
                    ? DateTimeOffset.FromUnixTimeSeconds(s) : now.AddMinutes(5);
            return new(Link.Busy, "GitHub asked the app to slow down", ends, retry > now.AddHours(1) ? now.AddHours(1) : retry);
        }
        if (code == 403) return new(Link.NoAccess, $"Your key can't read files in {source}. Set Contents to read-only", ends);
        if (code is 404 or 301 or 302 or 307 or 451) return new(Link.NoAccess, $"{source} doesn't exist yet, or your key doesn't include it", ends);
        return new(Link.Trouble, $"GitHub is having trouble (error {code})", ends);
    }

    static DateTimeOffset? Ends(HttpResponseMessage r) =>
        r.Headers.TryGetValues("github-authentication-token-expiration", out var v) &&
        DateTimeOffset.TryParse((v.FirstOrDefault() ?? "").Replace(" UTC", "Z"), CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? t : null;

    public void Dispose() => http.Dispose();
}
