using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Platform.Api.RateLimiting;

namespace Platform.IntegrationTests;

/// <summary>
/// P8 M5 t1: SEC-03 (per-user limits) and SEC-04 (forwarded headers) on the real middleware, in a small in-memory pipeline (no database).
/// The "signed-in user" is taken from the <c>X-Test-User</c> header the same way authentication fills <c>sub</c>.
/// </summary>
public sealed class UserRateLimitTests
{
    private static async Task<IHost> StartAsync(Dictionary<string, string?> settings, bool forwarded = false)
    {
        var host = new HostBuilder().ConfigureWebHost(web => web
            .UseTestServer()
            .ConfigureAppConfiguration(c => c.AddInMemoryCollection(settings))
            .ConfigureServices((context, services) =>
            {
                services.AddRouting();
                services.AddAuthRateLimiting(context.Configuration);   // registers the options
                services.AddForwardedHeadersFromConfiguration(context.Configuration);
            })
            .Configure(app =>
            {
                var configuration = app.ApplicationServices.GetRequiredService<IConfiguration>();
                app.Use((context, next) =>
                {
                    context.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.1");   // the TestServer has none; a real connection always does
                    return next();
                });
                if (forwarded)
                {
                    app.UseForwardedHeadersFromConfiguration(configuration);
                }

                app.Use((context, next) =>
                {
                    if (context.Request.Headers.TryGetValue("X-Test-User", out var user))
                    {
                        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", user.ToString())], "test"));
                    }

                    return next();
                });
                app.UseUserRateLimiting();
                app.Run(context => context.Response.WriteAsync(context.Connection.RemoteIpAddress?.ToString() ?? ""));
            })).Build();
        await host.StartAsync();
        return host;
    }

    private static Dictionary<string, string?> Limits() => new()
    {
        ["RateLimiting:WritePerUserPerWindow"] = "3",
        ["RateLimiting:ChatPerUserPerWindow"] = "2",
        ["RateLimiting:UploadPerUserPerWindow"] = "1",
        ["RateLimiting:SearchPerUserPerWindow"] = "2",
    };

    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string url, string? user, string? forwardedFor = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (user is not null)
        {
            request.Headers.Add("X-Test-User", user);
        }

        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }

        return client.SendAsync(request);
    }

    [Fact]
    public async Task Writes_return_429_with_retry_after_after_the_limit_and_each_user_has_their_own_budget()
    {
        using var host = await StartAsync(Limits());
        var client = host.GetTestClient();

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/v1/projects", "alice")).StatusCode);
        }

        var blocked = await Send(client, HttpMethod.Post, "/api/v1/projects", "alice");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.Contains("Retry-After"));
        Assert.Equal("application/problem+json", blocked.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"rate_limited\"", await blocked.Content.ReadAsStringAsync());

        // another user, and the same user's reads, are not affected
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/v1/projects", "bob")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Get, "/api/v1/projects", "alice")).StatusCode);
    }

    [Fact]
    public async Task Chat_upload_and_search_have_their_own_limits()
    {
        using var host = await StartAsync(Limits());
        var client = host.GetTestClient();

        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/v1/projects/1/messages", "alice")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Send(client, HttpMethod.Post, "/api/v1/projects/1/messages", "alice")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/v1/files", "alice")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Send(client, HttpMethod.Post, "/api/v1/files", "alice")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Get, "/api/v1/projects?q=a", "alice")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Get, "/api/v1/projects?q=b", "alice")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Send(client, HttpMethod.Get, "/api/v1/projects?q=c", "alice")).StatusCode);
        // the write budget is untouched by chat and uploads
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/v1/projects", "alice")).StatusCode);
    }

    [Fact]
    public async Task Without_a_user_the_client_ip_is_the_partition_and_auth_paths_are_left_to_their_own_limiter()
    {
        using var host = await StartAsync(Limits());
        var client = host.GetTestClient();

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Put, "/api/v1/me", null)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Send(client, HttpMethod.Delete, "/api/v1/me", null)).StatusCode);
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/v1/auth/login/email", null)).StatusCode);
        }
    }

    [Fact]
    public async Task Forwarded_for_is_trusted_only_from_a_listed_proxy()
    {
        var settings = Limits();
        settings["ForwardedHeaders:KnownProxies:0"] = "10.9.9.9";   // the test server connection is not 10.9.9.9
        using var untrusted = await StartAsync(settings, forwarded: true);
        var body = await (await Send(untrusted.GetTestClient(), HttpMethod.Get, "/x", null, "203.0.113.7")).Content.ReadAsStringAsync();
        Assert.NotEqual("203.0.113.7", body);

        var trusted = Limits();
        trusted["ForwardedHeaders:KnownNetworks:0"] = "0.0.0.0/0";
        trusted["ForwardedHeaders:KnownNetworks:1"] = "::/0";
        using var host = await StartAsync(trusted, forwarded: true);
        var client = host.GetTestClient();
        Assert.Equal("203.0.113.7", await (await Send(client, HttpMethod.Get, "/x", null, "203.0.113.7")).Content.ReadAsStringAsync());

        // behind the proxy, two clients no longer share one budget
        for (var i = 0; i < 3; i++)
        {
            await Send(client, HttpMethod.Post, "/api/v1/projects", null, "203.0.113.7");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Send(client, HttpMethod.Post, "/api/v1/projects", null, "203.0.113.7")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/v1/projects", null, "203.0.113.8")).StatusCode);
    }

    [Fact]
    public void Forwarding_is_off_without_listed_proxies_or_when_switched_off()
    {
        Assert.False(ForwardedHeadersSetup.IsConfigured(new ConfigurationBuilder().Build()));
        var off = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ForwardedHeaders:Enabled"] = "false",
            ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.5",
        }).Build();
        Assert.False(ForwardedHeadersSetup.IsConfigured(off));
    }
}
