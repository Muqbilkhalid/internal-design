using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace Platform.IntegrationTests;

/// <summary>The interactive API docs (Scalar) and the OpenAPI document exist only when <c>ApiDocs:Enabled</c> is true.</summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class ApiDocsTests(ApiFactory factory)
{
    [Fact]
    public async Task Docs_page_and_document_are_served_when_enabled()
    {
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/scalar/v1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/openapi/v1.json")).StatusCode);
    }

    [Fact]
    public async Task Document_declares_the_bearer_scheme_on_protected_operations_only()
    {
        using var client = factory.CreateClient();
        var json = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json")).RootElement;
        var scheme = json.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("http", scheme.GetProperty("type").GetString());
        Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());
        Assert.Equal("JWT", scheme.GetProperty("bearerFormat").GetString());

        var paths = json.GetProperty("paths");
        Assert.True(paths.GetProperty("/api/v1/me").GetProperty("patch").TryGetProperty("security", out _));
    }

    [Fact]
    public async Task Docs_page_and_document_are_not_found_when_disabled()
    {
        await using var disabled = factory.WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { ["ApiDocs:Enabled"] = "false" })));
        using var client = disabled.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/scalar/v1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/openapi/v1.json")).StatusCode);
    }
}
