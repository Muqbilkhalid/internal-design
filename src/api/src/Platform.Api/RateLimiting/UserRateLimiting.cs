using System.Globalization;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using Platform.Api.Problems;

namespace Platform.Api.RateLimiting;

/// <summary>What a request counts against (SEC-03).</summary>
public enum UserLimitKind
{
    None,
    Write,
    Chat,
    Upload,
    Search,
}

/// <summary>
/// SEC-03: per-user limits on writes, chat messages, uploads and searches. The partition is the signed-in user (<c>sub</c>), else the client IP
/// (which is the real client when ForwardedHeaders is set up). Numbers: section "RateLimiting" (<see cref="AuthRateLimitOptions"/>), read per request.
/// Placed after authentication; the auth endpoints keep their own limiter (<see cref="AuthRateLimiting"/>).
/// </summary>
public static class UserRateLimiting
{
    public static UserLimitKind Classify(HttpContext context)
    {
        var path = context.Request.Path;
        var method = context.Request.Method;
        if (!path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments("/api/v1/auth", StringComparison.OrdinalIgnoreCase))
        {
            return UserLimitKind.None;
        }

        if (HttpMethods.IsGet(method))
        {
            return context.Request.Query.ContainsKey("q") || context.Request.Query.ContainsKey("search") ? UserLimitKind.Search : UserLimitKind.None;
        }

        if (!(HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method)))
        {
            return UserLimitKind.None;
        }

        if (HttpMethods.IsPost(method) && path.StartsWithSegments("/api/v1/files", StringComparison.OrdinalIgnoreCase))
        {
            return UserLimitKind.Upload;
        }

        if (HttpMethods.IsPost(method) && path.Value is { } p && p.EndsWith("/messages", StringComparison.OrdinalIgnoreCase))
        {
            return UserLimitKind.Chat;
        }

        return UserLimitKind.Write;
    }

    public static string PartitionKey(HttpContext context, UserLimitKind kind)
    {
        var sub = context.User.FindFirst("sub")?.Value;
        var who = !string.IsNullOrEmpty(sub) ? "user:" + sub : "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        return kind + ":" + who;
    }

    public static IApplicationBuilder UseUserRateLimiting(this IApplicationBuilder app)
    {
        var limiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        {
            var kind = Classify(context);
            if (kind == UserLimitKind.None)
            {
                return RateLimitPartition.GetNoLimiter("none");
            }

            var o = context.RequestServices.GetRequiredService<IOptions<AuthRateLimitOptions>>().Value;
            var permits = kind switch
            {
                UserLimitKind.Chat => o.ChatPerUserPerWindow,
                UserLimitKind.Upload => o.UploadPerUserPerWindow,
                UserLimitKind.Search => o.SearchPerUserPerWindow,
                _ => o.WritePerUserPerWindow,
            };
            return RateLimitPartition.GetFixedWindowLimiter(PartitionKey(context, kind), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = TimeSpan.FromSeconds(o.WindowSeconds),
                QueueLimit = 0,
                AutoReplenishment = true,
            });
        });

        return app.Use(async (context, next) =>
        {
            using var lease = await limiter.AcquireAsync(context, 1, context.RequestAborted);
            if (lease.IsAcquired)
            {
                await next();
                return;
            }

            var window = context.RequestServices.GetRequiredService<IOptions<AuthRateLimitOptions>>().Value.WindowSeconds;
            var retry = lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? (int)Math.Ceiling(after.TotalSeconds) : window;
            context.Response.Headers.RetryAfter = retry.ToString(CultureInfo.InvariantCulture);
            context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Platform.Api.RateLimiting")
                .LogWarning("User rate limit hit on {Path} ({Kind})", context.Request.Path, Classify(context));
            var problem = ApiProblems.Create(context, "rate_limited", "Too many requests. Try again later.");
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.ContentType = ApiProblems.ContentType;
            await context.Response.WriteAsync(JsonSerializer.Serialize(problem, new JsonSerializerOptions(JsonSerializerDefaults.Web)), context.RequestAborted);
        });
    }
}
