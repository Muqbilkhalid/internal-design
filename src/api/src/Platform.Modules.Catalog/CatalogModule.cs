using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Platform.Modules.Catalog.Application;

namespace Platform.Modules.Catalog;

/// <summary>Entry point of the Catalog module: its assembly carries the entity configurations.</summary>
public static class CatalogModule
{
    public static Assembly Assembly => typeof(CatalogModule).Assembly;

    public static IServiceCollection AddCatalogModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<CatalogAdminService>();
        services.AddScoped<LookupService>();
        return services;
    }
}
