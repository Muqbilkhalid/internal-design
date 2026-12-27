using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Platform.Api.RateLimiting;

/// <summary>
/// SEC-04: behind a load balancer the client IP is in <c>X-Forwarded-For</c>. Only the proxies listed in
/// <c>ForwardedHeaders:KnownProxies</c> (IP addresses) and <c>ForwardedHeaders:KnownNetworks</c> (CIDR, e.g. 10.0.0.0/16) are trusted;
/// nothing is trusted by default and there is no "trust all" switch. <c>ForwardedHeaders:ForwardLimit</c> (default 1) is the number of proxy hops.
/// Without any listed proxy the middleware is not added (the direct connection is the client).
/// </summary>
public static class ForwardedHeadersSetup
{
    /// <summary>True when proxies are configured and forwarding is not switched off.</summary>
    public static bool IsConfigured(IConfiguration configuration)
    {
        if (string.Equals(configuration["ForwardedHeaders:Enabled"], "false", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return Values(configuration, "KnownProxies").Any() || Values(configuration, "KnownNetworks").Any();
    }

    public static IServiceCollection AddForwardedHeadersFromConfiguration(this IServiceCollection services, IConfiguration configuration)
    {
        if (!IsConfigured(configuration))
        {
            return services;
        }

        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.ForwardLimit = int.TryParse(configuration["ForwardedHeaders:ForwardLimit"], out var limit) && limit > 0 ? limit : 1;
            o.KnownProxies.Clear();     // drop the loopback defaults: only the listed proxies are trusted
            o.KnownIPNetworks.Clear();
            foreach (var proxy in Values(configuration, "KnownProxies"))
            {
                o.KnownProxies.Add(IPAddress.Parse(proxy));
            }

            foreach (var network in Values(configuration, "KnownNetworks"))
            {
                o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });
        return services;
    }

    public static IApplicationBuilder UseForwardedHeadersFromConfiguration(this IApplicationBuilder app, IConfiguration configuration)
        => IsConfigured(configuration) ? app.UseForwardedHeaders() : app;

    private static IEnumerable<string> Values(IConfiguration configuration, string name)
        => configuration.GetSection("ForwardedHeaders:" + name).GetChildren().Select(c => c.Value).Where(v => !string.IsNullOrWhiteSpace(v))!;
}
