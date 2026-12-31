using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Platform.Modules.Identity.Application;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Identity.Infrastructure;
using Platform.SharedKernel;

namespace Platform.Modules.Identity;

public static class IdentityServiceCollectionExtensions
{
    /// <summary>Registers the sign-in services, the token service and the access policy.</summary>
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
        services.AddSingleton<JwtTokenService>();
        services.Configure<AuthOptions>(configuration.GetSection(AuthOptions.SectionName));
        services.Configure<ExternalAuthOptions>(configuration.GetSection(ExternalAuthOptions.SectionName));
        services.AddHttpClient("jwks", c => c.Timeout = TimeSpan.FromSeconds(10));
        services.TryAddSingleton<IJwksProvider, HttpJwksProvider>();
        services.TryAddSingleton<IExternalTokenVerifier, ExternalTokenVerifier>();
        services.AddMemoryCache();
        services.AddSingleton<ActiveUserGuard>();
        services.AddScoped<CodeLockService>();
        services.AddScoped<ActionTokenService>();
        services.AddScoped<EmailAccountService>();
        services.AddScoped<IProjectSubmitGuard, ProjectSubmitGuard>();
        services.AddScoped<AuthService>();
        services.AddScoped<AdminUserService>();
        services.AddScoped<IAccessPolicy, AccessPolicy>();
        return services;
    }
}
