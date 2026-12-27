using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Platform.IntegrationTests;

/// <summary>The staging-only test outbox endpoint: needs the key, test recipients only, 404 for everything else. Keys here are throw-away test strings.</summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class TestSupportTests(ApiFactory factory) : IDisposable
{
    private const string Key = "test-support-key-for-tests-only";
    private readonly string outbox = Path.Combine(Path.GetTempPath(), "dsr-ts-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(outbox))
        {
            Directory.Delete(outbox, true);
        }
    }

    private WebApplicationFactory<Program> Host(bool enabled = true, string? key = Key, string environment = "Development") => factory.WithWebHostBuilder(b =>
    {
        b.UseEnvironment(environment);
        b.UseSetting("TestSupport:Enabled", enabled.ToString());
        if (key is not null)
        {
            b.UseSetting("TestSupport:ApiKey", key);
        }

        b.UseSetting("TestSupport:AllowedPhones:0", "+966500000001");
        b.UseSetting("Senders:OutboxPath", outbox);
    });

    private void Write(string folder, string name, string json)
    {
        Directory.CreateDirectory(Path.Combine(outbox, folder));
        File.WriteAllText(Path.Combine(outbox, folder, name), json);
    }

    private static HttpRequestMessage Get(string url, string? key = Key)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (key is not null)
        {
            request.Headers.Add("X-Test-Support-Key", key);
        }

        return request;
    }

    [Fact]
    public async Task Returns_the_newest_code_for_a_test_recipient_with_the_key()
    {
        Write("email", "20261224T100000000-aaaa-uat-a@dsr.local.json", """{"To":"uat-a@dsr.local","Template":"email-verification","Data":{"code":"111111","link":"http://x/old"}}""");
        Write("email", "20261224T110000000-bbbb-uat-a@dsr.local.json", """{"To":"uat-a@dsr.local","Template":"email-verification","Data":{"code":"222222","link":"http://x/new"}}""");
        Write("email", "20261224T120000000-cccc-uat-a@dsr.local.json", """{"To":"uat-a@dsr.local","Template":"notif.N-01","Data":{"eventCode":"N-01"}}""");
        Write("sms", "20261224T110000000-dddd-+966500000001.json", """{"ToE164":"+966500000001","Template":"otp-sign-in","Data":{"code":"654321"}}""");
        await using var app = Host();
        using var client = app.CreateClient();

        var email = await client.SendAsync(Get("/api/test-support/outbox/latest?to=uat-a@dsr.local&kind=email"));
        Assert.Equal(HttpStatusCode.OK, email.StatusCode);
        var body = JsonDocument.Parse(await email.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("222222", body.GetProperty("code").GetString());
        Assert.Equal("http://x/new", body.GetProperty("link").GetString());
        Assert.True(body.TryGetProperty("sentAt", out _));

        var sms = await client.SendAsync(Get("/api/test-support/outbox/latest?to=%2B966500000001&kind=otp"));
        Assert.Equal(HttpStatusCode.OK, sms.StatusCode);
        Assert.Equal("654321", JsonDocument.Parse(await sms.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-key")]
    [InlineData("")]
    public async Task A_missing_or_wrong_key_is_404(string? key)
    {
        Write("email", "20261224T100000000-aaaa-uat-a@dsr.local.json", """{"To":"uat-a@dsr.local","Template":"t","Data":{"code":"111111"}}""");
        await using var app = Host();
        using var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(Get("/api/test-support/outbox/latest?to=uat-a@dsr.local&kind=email", key))).StatusCode);
    }

    [Theory]
    [InlineData("real.person@example.com", "email")]   // not a test recipient
    [InlineData("+966599999999", "otp")]               // phone not in AllowedPhones
    [InlineData("uat-a@dsr.local", "push")]            // unknown kind
    [InlineData("uat-nobody@dsr.local", "email")]      // nothing sent
    public async Task Other_recipients_kinds_or_nothing_sent_are_404(string to, string kind)
    {
        Write("email", "20261224T100000000-zzzz-real.json", """{"To":"real.person@example.com","Template":"t","Data":{"code":"999999"}}""");
        Write("sms", "20261224T100000000-zzzz-phone.json", """{"ToE164":"+966599999999","Template":"t","Data":{"code":"999999"}}""");
        await using var app = Host();
        using var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(Get($"/api/test-support/outbox/latest?to={Uri.EscapeDataString(to)}&kind={kind}"))).StatusCode);
    }

    [Theory]
    [InlineData(false, Key, "Development")]
    [InlineData(true, null, "Development")]     // no key configured
    [InlineData(true, "", "Development")]
    public async Task The_endpoint_is_not_registered_unless_enabled_with_a_key_in_dev_or_staging(bool enabled, string? key, string environment)
    {
        await using var app = Host(enabled, key, environment);
        using var client = app.CreateClient();
        // Not registered: the answer is the same as for any unknown path (the API's fallback policy), so it does not stand out.
        var unknown = await client.SendAsync(Get("/api/no-such-path/xyz"));
        var response = await client.SendAsync(Get("/api/test-support/outbox/latest?to=uat-a@dsr.local&kind=email"));
        Assert.Equal(unknown.StatusCode, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("Development", "true", "k", true)]
    [InlineData("Staging", "true", "k", true)]
    [InlineData("Production", "true", "k", false)]
    [InlineData("Staging", "false", "k", false)]
    [InlineData("Staging", "true", " ", false)]
    public void IsActive_needs_dev_or_staging_the_flag_and_a_key(string environment, string enabled, string key, bool expected)
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["TestSupport:Enabled"] = enabled, ["TestSupport:ApiKey"] = key }).Build();
        var env = new Microsoft.Extensions.Hosting.Internal.HostingEnvironment { EnvironmentName = environment };
        Assert.Equal(expected, Platform.Api.TestSupport.TestSupportEndpoints.IsActive(config, env));
    }

    [Fact]
    public async Task The_endpoint_is_not_in_the_openapi_document()
    {
        await using var app = Host();
        using var client = app.CreateClient();
        Assert.DoesNotContain("test-support", await client.GetStringAsync("/openapi/v1.json"), StringComparison.Ordinal);
    }
}
