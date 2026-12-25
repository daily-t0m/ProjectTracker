using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ProjectTracker.Core;
namespace ProjectTracker.Tests;

static class UpdateTests
{
    sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage q, CancellationToken ct) => Task.FromResult(f(q)); }

    public static async Task Run(Action<string, bool, object?> check, Action<string> part)
    {
        part("Updates, with a stand-in for GitHub"); var good = RandomNumberGenerator.GetBytes(300_000); string Print(byte[] b) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(b));
        string tag = "v1.3.0", name = Updater.FileName; string? digest = Print(good); var sent = good; var place = "https://release-assets.githubusercontent.com/x"; var keySeen = false; var status = HttpStatusCode.OK; var right = true;
        var api = new Fake(q =>
        {
            right &= q.Headers.Authorization == null && q.RequestUri!.AbsolutePath.StartsWith("/repos/daily-t0m/ProjectTracker/releases/");
            if (status == 0) throw new HttpRequestException("offline");
            if (q.RequestUri!.AbsolutePath.Contains("/assets/")) { var r = new HttpResponseMessage(HttpStatusCode.Found); r.Headers.Location = new Uri(place); return r; }
            return new(status) { Content = new StringContent(JsonSerializer.Serialize(new { tag_name = tag, body = "Faster.\nBetter.", assets = new[] { new { id = 5, name, size = good.Length, digest } } })) };
        });
        var files = new Fake(q => { keySeen |= q.Headers.Authorization != null; return new(HttpStatusCode.OK) { Content = new ByteArrayContent(sent) }; });
        using var u = new Updater(api, files); async Task<(UpdateInfo? Update, string Message)> Look(string mine = "1.2.0") => await u.Check(new Version(mine)); async Task<bool> Get() => await u.Download((await Look()).Update!) != null;
        var a = await Look(); check("finds a newer version", a.Update?.Version == new Version(1, 3, 0) && a.Update.Notes == "Faster. Better.", a.Message); check("same or older version: nothing offered", (await Look("1.3.0")).Update == null && (await Look("1.10.0")).Update == null, null);
        check("downloads it without sending the key", await Get() && !keySeen, null); sent = (byte[])good.Clone(); sent[9] ^= 1; check("a changed file is refused", !await Get(), null); sent = good[..1000]; check("half a file is refused", !await Get(), null); sent = [.. good, 1]; check("a longer file is refused", !await Get(), null); sent = good;
        place = "https://evil.example.com/x"; check("a file from anywhere but GitHub is refused", !await Get(), null); place = "http://a.githubusercontent.com/x"; check("an unprotected address is refused", !await Get(), null); place = "https://release-assets.githubusercontent.com/x";
        digest = null; check("no fingerprint: not offered", (await Look()).Update == null, null); digest = Print(good); name = "other.exe"; check("some other file: not offered", (await Look()).Update == null, null); name = Updater.FileName; tag = "newest"; check("odd version number: not offered", (await Look()).Update == null, null); tag = "v1.3.0";
        status = HttpStatusCode.NotFound; check("nothing posted yet", (await Look()).Message.Contains("No versions"), null); status = 0; check("offline says so", (await Look()).Message.StartsWith("Can't reach"), null); check("always asks the app's own public repo, with no key", right, null);
    }
}
