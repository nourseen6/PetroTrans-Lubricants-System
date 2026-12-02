using System.Net;
using System.Net.Http.Json;
using PetroTrans.Api.Auth;
using Xunit;

namespace PetroTrans.Api.Tests;

public class SecurityTests
{
    [Fact]
    public async Task Login_LocksTheUserNameAfterTooManyWrongPasswords_AndUnlocksOnTime()
    {
        await using var host = await TestHost.StartAsync();
        await host.Client.PostAsJsonAsync("/api/auth/setup", TestHost.SampleSetup());
        await host.Client.PostAsync("/api/auth/logout", null);

        for (var i = 0; i < LoginThrottle.MaxFailures; i++)
        {
            var wrong = await host.AnonymousClient.PostAsJsonAsync("/api/auth/login", new { userName = "father", password = "bad-" + i });
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        // Even the right password is refused while the name is locked.
        var locked = await host.AnonymousClient.PostAsJsonAsync("/api/auth/login", new { userName = "father", password = "father1" });
        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);

        // Another account is not affected.
        var other = await host.AnonymousClient.PostAsJsonAsync("/api/auth/login", new { userName = "me", password = "operator1" });
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public void LoginThrottle_ClearsAfterTheLockTime_AndOnSuccess()
    {
        var now = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        var throttle = new LoginThrottle(() => now);
        for (var i = 0; i < LoginThrottle.MaxFailures; i++)
        {
            throttle.RecordFailure("Nader");
        }

        Assert.True(throttle.MinutesLocked("nader") > 0);
        now += LoginThrottle.LockFor + TimeSpan.FromSeconds(1);
        Assert.Equal(0, throttle.MinutesLocked("NADER"));

        throttle.RecordFailure("nader");
        throttle.RecordSuccess("nader");
        for (var i = 0; i < LoginThrottle.MaxFailures - 1; i++)
        {
            throttle.RecordFailure("nader");
        }

        Assert.Equal(0, throttle.MinutesLocked("nader"));
    }

    [Fact]
    public async Task Requests_ForAnotherHostName_AreRefused()
    {
        await using var host = await TestHost.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.Host = "evil.example.com";
        var response = await host.AnonymousClient.SendAsync(request);
        Assert.Equal(HttpStatusCode.MisdirectedRequest, response.StatusCode);

        using var local = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        local.Headers.Host = "localhost:5055";
        Assert.Equal(HttpStatusCode.OK, (await host.AnonymousClient.SendAsync(local)).StatusCode);
    }

    [Fact]
    public async Task Changes_FromAnotherWebSite_AreRefused()
    {
        await using var host = await TestHost.StartAsync();
        using var foreign = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { userName = "father", password = "x" })
        };
        foreign.Headers.Add("Origin", "https://evil.example.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await host.AnonymousClient.SendAsync(foreign)).StatusCode);

        using var crossSite = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { userName = "father", password = "x" })
        };
        crossSite.Headers.Add("Sec-Fetch-Site", "cross-site");
        Assert.Equal(HttpStatusCode.Forbidden, (await host.AnonymousClient.SendAsync(crossSite)).StatusCode);

        using var ownPage = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { userName = "father", password = "x" })
        };
        ownPage.Headers.Add("Origin", "http://127.0.0.1:5055");
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.AnonymousClient.SendAsync(ownPage)).StatusCode);
    }

    [Fact]
    public async Task Responses_CarrySecurityHeaders_AndApiIsNotCached()
    {
        await using var host = await TestHost.StartAsync();
        var response = await host.AnonymousClient.GetAsync("/api/health");
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Backup_RefusesTheLiveDatabase_AndFilesThatAreNotCopies()
    {
        await using var host = await TestHost.StartAsync();
        await host.Client.PostAsJsonAsync("/api/auth/setup", TestHost.SampleSetup());
        await host.Client.PostAsync("/api/auth/logout", null);
        await host.Client.PostAsJsonAsync("/api/auth/login", new { userName = "father", password = "father1" });

        var onLive = await host.Client.PostAsJsonAsync("/api/backup", new { destinationPath = host.DatabasePath });
        Assert.Equal(HttpStatusCode.BadRequest, onLive.StatusCode);
        Assert.True(File.Exists(host.DatabasePath));

        var notDb = Path.Combine(Path.GetDirectoryName(host.DatabasePath)!, "notes.txt");
        await File.WriteAllTextAsync(notDb, "important");
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.PostAsJsonAsync("/api/backup", new { destinationPath = notDb })).StatusCode);

        var unrelated = Path.Combine(Path.GetDirectoryName(host.DatabasePath)!, "other.db");
        await File.WriteAllTextAsync(unrelated, "not a database");
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.PostAsJsonAsync("/api/backup", new { destinationPath = unrelated })).StatusCode);
        Assert.Equal("not a database", await File.ReadAllTextAsync(unrelated));

        // Restoring "from" the live file itself would be a no-op that deletes the safety copy path; refuse it.
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.PostAsJsonAsync("/api/restore", new { sourcePath = host.DatabasePath, confirm = true })).StatusCode);
    }
}
