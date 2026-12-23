using System.Net;
using System.Text.Json;

namespace Platform.IntegrationTests;

/// <summary>
/// The OpenAPI document lists the account self-service endpoints and the Problem Details shape. Set the environment variable
/// <c>OPENAPI_OUT</c> to a file path to also write the document there (how docs/api/openapi.json is regenerated without a running server).
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class OpenApiDocumentTests(ApiFactory factory)
{
    [Fact]
    public async Task Document_describes_the_account_self_service_endpoints()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        var json = JsonDocument.Parse(text).RootElement;
        var paths = json.GetProperty("paths");
        Assert.True(paths.GetProperty("/api/v1/me").TryGetProperty("delete", out _));
        Assert.True(paths.GetProperty("/api/v1/me").TryGetProperty("patch", out _));
        Assert.True(paths.TryGetProperty("/api/v1/me/export", out _));
        Assert.True(paths.TryGetProperty("/api/v1/me/reauth/otp", out _));

        // Refresh the committed document when it exists (docs/api/openapi.json); a variable overrides the path.
        var output = Environment.GetEnvironmentVariable("OPENAPI_OUT") ?? DefaultOutput();
        if (!string.IsNullOrWhiteSpace(output) && (Environment.GetEnvironmentVariable("OPENAPI_OUT") is not null || File.Exists(output)))
        {
            await File.WriteAllTextAsync(output, JsonSerializer.Serialize(json, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
    }

    private static string? DefaultOutput([System.Runtime.CompilerServices.CallerFilePath] string? source = null)
    {
        // <repo>/src/api/tests/Platform.IntegrationTests/OpenApiDocumentTests.cs -> <repo>/docs/api/openapi.json
        var dir = source is null ? null : Path.GetDirectoryName(source);
        for (var i = 0; i < 4 && dir is not null; i++)
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir is null ? null : Path.Combine(dir, "docs", "api", "openapi.json");
    }
}
