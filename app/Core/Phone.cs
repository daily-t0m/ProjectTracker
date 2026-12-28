using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ProjectTracker.Core;

/// <summary>
/// Sends the list of running jobs to a private page of the person's own, for a phone widget. Off until it's turned on.
/// Only names, steps and times are sent: never files, notes, folders or keys.
/// </summary>
public sealed class Phone : IDisposable
{
    /// <summary>The page is free up to 1,000 saves a day, so a change waits at least this long.</summary>
    public static readonly TimeSpan Soonest = TimeSpan.FromSeconds(100), Latest = TimeSpan.FromMinutes(10);
    readonly HttpClient http; string last = ""; DateTimeOffset? sent;
    public DateTimeOffset? Sent => sent;

    public Phone(HttpMessageHandler? inner = null) =>
        http = new HttpClient(inner ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(15) }) { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 100_000 };

    /// <summary>The page's address in its plain form, or null when it isn't a Cloudflare Workers address.</summary>
    public static string? Clean(string typed)
    {
        typed = typed.Trim(); if (typed.Length == 0 || typed.Length > 200) return null; if (!typed.Contains("://")) typed = "https://" + typed;
        return Uri.TryCreate(typed, UriKind.Absolute, out var u) && u is { Scheme: "https", IsDefaultPort: true, UserInfo: "" } && u.Host.EndsWith(".workers.dev", StringComparison.OrdinalIgnoreCase) && u.Host.Length > 12 ? "https://" + u.Host.ToLowerInvariant() : null;
    }
    public static string NewSecret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    /// <summary>What the widget reads. It can't be turned back into the secret.</summary>
    public static string Link(string address, string secret) => $"{address}/j/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)))}";

    static string State(JobStatus s) => s switch { JobStatus.NeedsYou => "needs_me", JobStatus.Stuck => "stuck", JobStatus.Quiet => "quiet", JobStatus.Held => "hold", _ => "working" };
    static IEnumerable<object> Jobs(Snapshot now, bool times) => now.Jobs.Where(j => j.Status != JobStatus.Done).Take(8).Select(j =>
    {
        var at = j.Steps.FirstOrDefault(s => s.Mark == StepMark.Current); string Cut(string s) => s.Length > 80 ? s[..80] : s;
        return (object)new { name = Cut(j.Name.Length == 0 || j.Key.StartsWith("cw:") ? j.Project : j.Name), project = Cut(j.Project), state = State(j.Status), step = at?.Number ?? 0, steps = j.Steps.Count, doing = Cut(at?.Name ?? ""),
            low = times && j.LowMinutes is { } a ? Math.Round(a) : 0, high = times && j.HighMinutes is { } b ? Math.Round(b) : 0, used = times ? Math.Round(j.Used ?? 0, 2) : 0 };
    });
    public static string Text(Snapshot now, DateTimeOffset at) => JsonSerializer.Serialize(new { at = at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ"), jobs = Jobs(now, true) });

    /// <summary>Sends when something changed, and every 10 minutes anyway. Null means it wasn't time yet, empty means it was sent.</summary>
    public async Task<string?> Send(string address, string secret, Snapshot now, DateTimeOffset at, CancellationToken ct, bool hurry = false)
    {
        var sign = JsonSerializer.Serialize(Jobs(now, false)); var since = at - sent;
        if (!hurry && since < (sign == last ? Latest : Soonest)) return null;
        var problem = await Ask(HttpMethod.Post, address, secret, Text(now, at), ct); if (problem.Length == 0) { last = sign; sent = at; } return problem;
    }
    /// <summary>Deletes the list from the page.</summary>
    public async Task<string> Clear(string address, string secret, CancellationToken ct) { var p = await Ask(HttpMethod.Delete, address, secret, null, ct); if (p.Length == 0) { last = ""; sent = null; } return p; }

    async Task<string> Ask(HttpMethod how, string address, string secret, string? body, CancellationToken ct)
    {
        if (Clean(address) != address) return "That isn't a workers.dev address";
        try
        {
            using var q = new HttpRequestMessage(how, Link(address, secret)); q.Headers.Authorization = new("Bearer", secret); if (body != null) q.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var a = await http.SendAsync(q, ct);
            return a.StatusCode switch
            {
                HttpStatusCode.OK => "", HttpStatusCode.Conflict => "That page already belongs to another copy of this app", HttpStatusCode.NotFound => "That page isn't set up for Project Tracker",
                HttpStatusCode.TooManyRequests => "The page has reached its free limit for today", _ => $"The page answered with an error ({(int)a.StatusCode})",
            };
        }
        catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException && !ct.IsCancellationRequested) { return "Can't reach the page"; }
    }
    public void Dispose() => http.Dispose();
}
