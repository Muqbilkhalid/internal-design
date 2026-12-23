using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Platform.IntegrationTests;

[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public class HealthTests(ApiFactory factory)
{
    [Fact]
    public async Task Live_returns_200_without_touching_the_database()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/live", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_returns_200_when_the_local_database_answers()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Database_is_utf8_and_the_app_role_is_not_a_superuser()
    {
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        await using var connection = new NpgsqlConnection(configuration.GetConnectionString("Default"));
        await connection.OpenAsync(CancellationToken.None);
        await using var command = new NpgsqlCommand(
            "select pg_encoding_to_char(d.encoding), r.rolsuper from pg_database d, pg_roles r " +
            "where d.datname = current_database() and r.rolname = current_user", connection);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken.None);

        Assert.True(await reader.ReadAsync(CancellationToken.None));
        Assert.Equal("UTF8", reader.GetString(0));
        Assert.False(reader.GetBoolean(1));
    }
}
