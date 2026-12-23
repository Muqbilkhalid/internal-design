namespace Platform.IntegrationTests;

/// <summary>One API host for all integration tests (Serilog's bootstrap logger can be frozen only once per process).</summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
