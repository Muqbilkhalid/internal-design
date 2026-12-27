using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Platform.Api.Problems;

namespace Platform.Api.RateLimiting;

/// <summary>Limits on <c>/api/v1/auth/*</c> (section "RateLimiting"). Read per request, so tests and operators can change them.</summary>
public sealed class AuthRateLimitOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Requests per client IP per window.</summary>
    public int AuthPerIpPerWindow { get; set; } = 60;

    /// <summary>Requests per identifier (the <c>email</c> in the body) per window. Slows guessing against one account across many IPs.</summary>
    public int AuthPerIdentifierPerWindow { get; set; } = 10;

    public int WindowSeconds { get; set; } = 60;

    /// <summary>SEC-03: per signed-in user (else per IP) and window, for create/update/delete calls.</summary>
    public int WritePerUserPerWindow { get; set; } = 60;

    /// <summary>Chat messages per user per window.</summary>
    public int ChatPerUserPerWindow { get; set; } = 30;

    /// <summary>File uploads per user per window.</summary>
    public int UploadPerUserPerWindow { get; set; } = 20;

    /// <summary>Searches (GET with q or search) per user per window.</summary>
    public int SearchPerUserPerWindow { get; set; } = 120;
}

/// <summary>ASP.NET rate limiter for the auth endpoints: per IP and per identifier, 429 as Problem Details with <c>Retry-After</c>.</summary>
public static class AuthRateLimiting
{
    private const string IdentifierKey = "rl-identifier";
    private const string AuthPrefix = "/api/v1/auth/";

    public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AuthRateLimitOptions>(configuration.GetSection(AuthRateLimitOptions.SectionName));
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context => IsAuth(context)
                    ? RateLimitPartition.GetFixedWindowLimiter("ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"), _ => Window(context, perIdentifier: false))
                    : RateLimitPartition.GetNoLimiter("none")),
                PartitionedRateLimiter.Create<HttpContext, string>(context => IsAuth(context) && context.Items[IdentifierKey] is string id
                    ? RateLimitPartition.GetFixedWindowLimiter("id:" + id, _ => Window(context, perIdentifier: true))
                    : RateLimitPartition.GetNoLimiter("none")));
            o.OnRejected = async (context, cancellationToken) =>
            {
                var http = context.HttpContext;
                var window = http.RequestServices.GetRequiredService<IOptions<AuthRateLimitOptions>>().Value.WindowSeconds;
                var retry = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? (int)Math.Ceiling(after.TotalSeconds) : window;
                http.Response.Headers.RetryAfter = retry.ToString(System.Globalization.CultureInfo.InvariantCulture);
                http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Platform.Api.RateLimiting")
                    .LogWarning("Rate limit hit on {Path} from {Ip}", http.Request.Path, http.Connection.RemoteIpAddress);
                var problem = ApiProblems.Create(http, "rate_limited", "Too many requests. Try again later.");
                http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                http.Response.ContentType = ApiProblems.ContentType;
                await http.Response.WriteAsync(JsonSerializer.Serialize(problem, new JsonSerializerOptions(JsonSerializerDefaults.Web)), cancellationToken);
            };
        });
        return services;
    }

    /// <summary>Reads the <c>email</c> of an auth request body (kept buffered for the controller), then applies the limiter.</summary>
    public static IApplicationBuilder UseAuthRateLimiting(this IApplicationBuilder app)
    {
        app.Use(async (context, next) =>
        {
            if (IsAuth(context) && context.Request.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true)
            {
                context.Request.EnableBuffering();
                var buffer = new byte[4096];
                var read = await context.Request.Body.ReadAsync(buffer, context.RequestAborted);
                context.Request.Body.Position = 0;
                try
                {
                    using var document = JsonDocument.Parse(buffer.AsMemory(0, read), new JsonDocumentOptions { AllowTrailingCommas = true });
                    // The account being attacked: an email, a mobile number or a second-factor challenge.
                    foreach (var name in new[] { "email", "mobile", "mfaToken" })
                    {
                        if (document.RootElement.ValueKind == JsonValueKind.Object
                            && document.RootElement.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String
                            && field.GetString() is { Length: > 0 and <= 256 } value)
                        {
                            context.Items[IdentifierKey] = name + ":" + value.Trim().ToUpperInvariant();
                            break;
                        }
                    }
                }
                catch (JsonException)
                {
                    // not JSON or truncated: the per-IP limit still applies and the model binder reports the error
                }
            }

            await next();
        });
        return app.UseRateLimiter();
    }

    private static bool IsAuth(HttpContext context)
        => HttpMethods.IsPost(context.Request.Method) && context.Request.Path.StartsWithSegments(AuthPrefix.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    private static FixedWindowRateLimiterOptions Window(HttpContext context, bool perIdentifier)
    {
        var o = context.RequestServices.GetRequiredService<IOptions<AuthRateLimitOptions>>().Value;
        return new FixedWindowRateLimiterOptions
        {
            PermitLimit = perIdentifier ? o.AuthPerIdentifierPerWindow : o.AuthPerIpPerWindow,
            Window = TimeSpan.FromSeconds(o.WindowSeconds),
            QueueLimit = 0,
            AutoReplenishment = true,
        };
    }
}
