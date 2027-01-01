using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Platform.Api.Health;
using Platform.Api.Problems;
using Platform.Api.RateLimiting;
using Platform.Api.Senders;
using Platform.Modules.Audit;
using Platform.Modules.Notifications;
using Platform.Modules.Catalog;
using Platform.Modules.Files;
using Platform.Modules.Identity;
using Platform.Modules.Identity.Application;
using Platform.Modules.Projects;
using Platform.Modules.Workflow;
using Platform.Persistence;
using Platform.SharedKernel;
using Scalar.AspNetCore;
using Serilog;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    ProductionStartupGuard.EnsureValid(builder.Configuration, builder.Environment.IsProduction(), StartupHost.Api);   // Production: no dev senders/scanner, keys present

    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services.AddControllers()
        .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(e => e.Value is { Errors.Count: > 0 })
                .ToDictionary(
                    e => string.IsNullOrEmpty(e.Key) ? "body" : e.Key,
                    e => e.Value!.Errors.Select(x => string.IsNullOrEmpty(x.ErrorMessage) ? "invalid" : x.ErrorMessage).ToArray());
            var problem = ApiProblems.Create(context.HttpContext, "validation_failed", "One or more fields are invalid.", errors);
            return new ObjectResult(problem) { StatusCode = problem.Status, ContentTypes = { ApiProblems.ContentType } };
        });
    builder.Services.AddOpenApi(o =>
    {
        // HTTP bearer (JWT) scheme, so the API docs page has a token box; applied to every operation that needs a sign-in.
        o.AddDocumentTransformer((document, _, _) =>
        {
            document.Components ??= new Microsoft.OpenApi.OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, Microsoft.OpenApi.IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes["Bearer"] = new Microsoft.OpenApi.OpenApiSecurityScheme
            {
                Type = Microsoft.OpenApi.SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Access token from the sign-in endpoints (admins: after the MFA step).",
            };
            return Task.CompletedTask;
        });
        o.AddOperationTransformer((operation, context, _) =>
        {
            var metadata = context.Description.ActionDescriptor.EndpointMetadata;
            if (!metadata.OfType<IAllowAnonymous>().Any())   // the fallback policy requires a sign-in everywhere else
            {
                operation.Security ??= [];
                operation.Security.Add(new Microsoft.OpenApi.OpenApiSecurityRequirement
                {
                    [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", context.Document)] = [],
                });
            }

            return Task.CompletedTask;
        });
        o.AddSchemaTransformer((schema, context, _) =>
    {
        // Allowed values of the string "enums" (P5M5 / M4 note): catalog type and design requirement go out as Design/Implementation and None/Required/Optional
        // (CatalogAdminService.Pascal); the timeline kind as STATUS/ASSIGNMENT.
        var typeName = context.JsonTypeInfo.Type.Name;
        if (typeName is "CatalogServiceDto" or "PublicCatalogServiceDto" or "TimelineEventDto" && schema.Properties is not null)
        {
            void Allow(string property, params string[] values)
            {
                if (schema.Properties.TryGetValue(property, out var p) && p is Microsoft.OpenApi.OpenApiSchema s)
                {
                    s.Enum = values.Select(v => (System.Text.Json.Nodes.JsonNode)System.Text.Json.Nodes.JsonValue.Create(v)!).ToList();
                }
            }

            if (typeName == "TimelineEventDto") { Allow("kind", "STATUS", "ASSIGNMENT"); }
            else { Allow("type", "Design", "Implementation"); Allow("designRequirement", "None", "Required", "Optional"); }
        }

        // Publish the Problem Details extensions the API always sends (architecture section 11.4).
        if (context.JsonTypeInfo.Type == typeof(ProblemDetails))
        {
            schema.Properties ??= new Dictionary<string, Microsoft.OpenApi.IOpenApiSchema>();
            schema.Properties["code"] = new Microsoft.OpenApi.OpenApiSchema { Type = Microsoft.OpenApi.JsonSchemaType.String, Description = "Stable machine-readable error code, e.g. validation_failed, unauthenticated, email_already_registered, rate_limited." };
            schema.Properties["traceId"] = new Microsoft.OpenApi.OpenApiSchema { Type = Microsoft.OpenApi.JsonSchemaType.String, Description = "Correlation id of the request (also in the server log)." };
            schema.Properties["errors"] = new Microsoft.OpenApi.OpenApiSchema
            {
                Type = Microsoft.OpenApi.JsonSchemaType.Object,
                Description = "Field errors for validation_failed: field name to a list of rule codes.",
                AdditionalProperties = new Microsoft.OpenApi.OpenApiSchema
                {
                    Type = Microsoft.OpenApi.JsonSchemaType.Array,
                    Items = new Microsoft.OpenApi.OpenApiSchema { Type = Microsoft.OpenApi.JsonSchemaType.String },
                },
            };
        }

        return Task.CompletedTask;
    });
    });
    builder.Services.Configure<SendersOptions>(builder.Configuration.GetSection(SendersOptions.SectionName));
    if (Platform.Modules.Notifications.Senders.EmailSenderExtensions.UsesSmtp(builder.Configuration))   // Senders:Email:Provider = Smtp
        Platform.Modules.Notifications.Senders.EmailSenderExtensions.AddSmtpEmailSender(builder.Services,builder.Configuration, builder.Environment.IsProduction());
    else
        builder.Services.AddSingleton<IEmailSender, DevEmailSender>();   // dev senders until the client chooses providers
    builder.Services.AddSingleton<Platform.Modules.Notifications.Settings.DbPlatformSettings>();   // p11: SMS + code-security settings from the database (cached, invalidated on update)
    builder.Services.AddSingleton<ISmsSettings>(sp => sp.GetRequiredService<Platform.Modules.Notifications.Settings.DbPlatformSettings>());
    builder.Services.AddSingleton<ISecuritySettings>(sp => sp.GetRequiredService<Platform.Modules.Notifications.Settings.DbPlatformSettings>());
    builder.Services.AddSingleton(new Platform.Modules.Notifications.Settings.RuntimeMode(builder.Environment.IsProduction(), ProductionStartupGuard.TestSenderOverride(builder.Configuration)));
    Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton(builder.Services, TimeProvider.System);
    builder.Services.AddSingleton<Platform.Modules.Notifications.Settings.SmsTestLimiter>();
    builder.Services.AddScoped<Platform.Modules.Notifications.Settings.SmsSettingsAdminService>();
    builder.Services.AddSingleton<ISettingsCache>(sp => sp.GetRequiredService<Platform.Modules.Notifications.Settings.DbPlatformSettings>());
    if (Platform.Modules.Notifications.Senders.ConfigSmsSettings.Validate(builder.Configuration) is { Count: > 0 } smsProblems)
        throw new InvalidOperationException($"The SMS settings are invalid: {string.Join("; ", smsProblems)}.");
    if (Platform.Modules.Notifications.Senders.SmsSenderExtensions.Choose(builder.Configuration, builder.Environment.EnvironmentName) == Platform.Modules.Notifications.Senders.SmsSenderExtensions.SmsProviderChoice.Msegat)   // Senders:Sms:Provider = Msegat
        Platform.Modules.Notifications.Senders.SmsSenderExtensions.AddMsegatSmsSender(builder.Services, builder.Configuration);
    else
        builder.Services.AddSingleton<ISmsSender, DevSmsSender>();   // Development, Staging or prelaunch only (R1M1-2)
    if (Platform.Modules.Notifications.Senders.PushSenderExtensions.UsesFcm(builder.Configuration))   // Senders:Push:Provider = Fcm
        Platform.Modules.Notifications.Senders.PushSenderExtensions.AddFcmPushSender(builder.Services, builder.Configuration);
    else
        builder.Services.AddSingleton<IPushSender, DevPushSender>();
    builder.Services.AddAuthRateLimiting(builder.Configuration);
    builder.Services.AddForwardedHeadersFromConfiguration(builder.Configuration);   // SEC-04: only the listed proxies are trusted
    // p10 m4 (T5-6): Data Protection keys on a volume when DataProtection:KeysPath is set (VPS compose), so they survive
    // restarts and redeploys. Unset (dev, staging, tests) = the framework default.
    var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Masar");
    var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
    if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
        dataProtection.PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
    builder.Services.AddPersistence(
        builder.Configuration,
        IdentityModule.Assembly,
        Platform.Modules.Catalog.CatalogModule.Assembly,
        Platform.Modules.Audit.AuditModule.Assembly,
        Platform.Modules.Files.FilesModule.Assembly,
        Platform.Modules.Workflow.WorkflowModule.Assembly,
        Platform.Modules.Assignments.AssignmentsModule.Assembly,
        Platform.Modules.Chat.ChatModule.Assembly,
        Platform.Modules.Notifications.NotificationsModule.Assembly,
        Platform.Modules.Projects.ProjectsModule.Assembly);
    builder.Services.AddIdentityModule(builder.Configuration);
    builder.Services.AddAuditModule();
    builder.Services.AddCatalogModule();
    builder.Services.AddFilesModule(builder.Configuration);
    builder.Services.AddWorkflowModule();
    builder.Services.AddProjectsModule();
    Platform.Modules.Assignments.AssignmentsModule.AddAssignmentsModule(builder.Services);
    Platform.Modules.Chat.ChatModule.AddChatModule(builder.Services);
    builder.Services.AddNotificationsModule();

    // Real time (chat). One instance locally; SignalR:Redis:ConnectionString (cloud, 2+ instances) turns the Redis backplane on.
    var signalR = builder.Services.AddSignalR();
    if (builder.Configuration["SignalR:Redis:ConnectionString"] is { Length: > 0 } redis)
    {
        signalR.AddStackExchangeRedis(redis, o => o.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("platform"));
    }

    builder.Services.AddSingleton<Microsoft.AspNetCore.SignalR.IUserIdProvider, Platform.Api.Hubs.SubUserIdProvider>();
    builder.Services.AddSingleton<Platform.Api.Hubs.SignalRChatEvents>();
    builder.Services.AddSingleton<Platform.Modules.Chat.Application.IChatEvents>(sp => new Platform.Api.Hubs.CompositeChatEvents(
        new Platform.Api.Hubs.BackgroundChatEvents(sp.GetRequiredService<Platform.Api.Hubs.SignalRChatEvents>(),
            sp.GetRequiredService<ILogger<Platform.Api.Hubs.BackgroundChatEvents>>()), sp.GetRequiredService<Platform.Modules.Notifications.NotificationChatEvents>()));   // hub + N-19; replaces the no-op default
    builder.Services.AddSingleton<Platform.Modules.Notifications.Application.INotificationRealtime, Platform.Api.Hubs.SignalRNotificationRealtime>();
    builder.Services.AddNotificationHost(builder.Configuration, "Api");   // Notifications:DispatcherHost = Api (default) | Worker

    // The web app normally calls through its own origin (dev proxy / same host); listed origins are allowed for the API and the hub.
    var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    {
        if (corsOrigins.Length > 0)
        {
            p.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
        }
    }));

    // RFC 9457 bodies for everything the pipeline produces without a body (401, 403, 404) and for unhandled errors.
    builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = context =>
    {
        var status = context.ProblemDetails.Status ?? context.HttpContext.Response.StatusCode;
        var expired = context.HttpContext.Response.Headers.WWWAuthenticate.ToString().Contains("expired", StringComparison.OrdinalIgnoreCase);
        var code = status switch
        {
            StatusCodes.Status401Unauthorized => expired ? "token_expired" : "unauthenticated",
            StatusCodes.Status403Forbidden => "forbidden",
            StatusCodes.Status404NotFound => "not_found",
            _ => status >= 500 ? "internal_error" : "request_failed",
        };
        context.ProblemDetails.Type = "https://errors.platform.sa/" + code;
        var failure = context.Exception ?? context.HttpContext.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
        if (status >= 500 && failure is not null && context.HttpContext.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            context.ProblemDetails.Detail = failure.ToString();   // development only
        }

        ApiProblems.Decorate(context.HttpContext, context.ProblemDetails, code);
    });

    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
    builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
        .Configure<JwtTokenService, IOptions<JwtOptions>>((bearer, tokens, jwtOptions) =>
        {
            bearer.MapInboundClaims = false;
            bearer.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = jwtOptions.Value.Issuer,
                ValidAudience = jwtOptions.Value.Audience,
                IssuerSigningKey = tokens.ValidationKey,
                ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
                RoleClaimType = "roles",
                NameClaimType = "sub",
                ClockSkew = TimeSpan.FromSeconds(30),
            };
            // A token stays valid until it expires, so deleted or deactivated users are rejected here (status cached 30 s).
            bearer.Events = new JwtBearerEvents
            {
                // WebSockets cannot send headers: the hub (and only the hub) reads the token from ?access_token=
                OnMessageReceived = context =>
                {
                    if (context.Request.Path.StartsWithSegments(Platform.Api.Hubs.RealtimeHub.Path, StringComparison.OrdinalIgnoreCase)
                        && context.Request.Query["access_token"].ToString() is { Length: > 0 } token)
                    {
                        context.Token = token;
                    }

                    return Task.CompletedTask;
                },
                OnTokenValidated = async context =>
                {
                    var services = context.HttpContext.RequestServices;
                    if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var userId)
                        || !await services.GetRequiredService<Platform.Modules.Identity.Infrastructure.ActiveUserGuard>()
                            .IsActiveAsync(userId, services.GetRequiredService<Platform.Persistence.AppDbContext>(), context.HttpContext.RequestAborted))
                    {
                        context.Fail("The account is not active.");
                    }
                },
            };
        });
    builder.Services.AddAuthorizationBuilder()
        .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
        .AddPolicy(Policies.Client, p => p.RequireRole(Roles.Client))
        .AddPolicy(Policies.Freelancer, p => p.RequireRole(Roles.Freelancer))
        // a client, or an admin who passed the second factor (shared endpoints such as cancel and the role-shaped reads)
        .AddPolicy(Policies.ClientOrAdmin, p => p.RequireAssertion(ctx =>
            ctx.User.IsInRole(Roles.Client) || ctx.User.IsInRole(Roles.Admin) && ctx.User.HasClaim("amr", "mfa")))
        .AddPolicy(Policies.AnyRole, p => p.RequireAssertion(ctx =>
            ctx.User.IsInRole(Roles.Client) || ctx.User.IsInRole(Roles.Freelancer) || ctx.User.IsInRole(Roles.Admin) && ctx.User.HasClaim("amr", "mfa")))
        // FR-08: an admin token counts only when the second factor was passed (amr contains "mfa").
        .AddPolicy(Policies.Admin, p => p.RequireRole(Roles.Admin).RequireClaim("amr", "mfa"));
    builder.Services.AddHealthChecks()
        .AddCheck<NpgsqlReadinessCheck>("postgresql", tags: ["ready"]);

    var app = builder.Build();

    if (app.Environment.IsProduction())   // p11: the effective (database) SMS values must also pass the Production rules
    {
        var effectiveSms = await app.Services.GetRequiredService<ISmsSettings>().GetAsync(CancellationToken.None);
        if (ProductionStartupGuard.CheckEffectiveSms(effectiveSms, app.Configuration) is { Count: > 0 } smsDbProblems)
            throw new InvalidOperationException("Production configuration is not valid (Api):" + Environment.NewLine + "- " + string.Join(Environment.NewLine + "- ", smsDbProblems));
    }

    {
        // CR-5 (p13): the free-test SMS sender override is a server setting; warn at every start and audit each change of its value.
        var testOverride = ProductionStartupGuard.TestSenderOverride(app.Configuration);
        if (app.Environment.IsProduction() && testOverride)
        {
            app.Logger.LogWarning("Free-test SMS sender allowed in Production (Sms:AllowFreeTestSenderInProduction=true): about 10 SMS per day, 4-digit code, fixed English text; the client's own risk.");
        }

        if (app.Environment.IsProduction())
        {
            await using var scope = app.Services.CreateAsyncScope();
            try
            {
                var written = await Platform.Modules.Notifications.Settings.TestSenderOverrideAudit.RecordIfChangedAsync(
                    scope.ServiceProvider.GetRequiredService<AppDbContext>(), testOverride, TimeProvider.System, CancellationToken.None);
                if (written is not null)
                {
                    app.Logger.LogWarning("Audit entry written: {Action}", written);
                }
            }
#pragma warning disable CA1031 // an audit hiccup at start must not stop the API
            catch (Exception ex)
#pragma warning restore CA1031
            {
                app.Logger.LogError("Could not record the test-sender override in the audit log ({Type})", ex.GetType().Name);
            }
        }
    }

    app.UseForwardedHeadersFromConfiguration(app.Configuration);   // first: later steps (limiter, logs) see the real client IP
    app.UseSerilogRequestLogging();
    app.UseExceptionHandler();
    if (!app.Environment.IsDevelopment())
    {
        app.UseHsts();   // SEC-01: Strict-Transport-Security (the API is JSON only; TLS ends at the proxy or Kestrel)
    }

    // SEC-01 (ASVS 14.4): defensive headers on every answer. The API serves JSON and files, never pages, so the CSP is closed;
    // the Scalar docs (dev/staging only) load scripts and are left without a CSP.
    app.Use(async (context, next) =>
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers["X-Frame-Options"] = "DENY";
            if (!context.Request.Path.StartsWithSegments("/scalar") && !context.Request.Path.StartsWithSegments("/openapi"))
            {
                headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
            }

            if (context.Request.Path.StartsWithSegments("/api/v1/auth"))
            {
                headers.CacheControl = "no-store";   // tokens in the answer must not be cached
            }

            return Task.CompletedTask;
        });
        await next();
    });
    app.UseStatusCodePages();
    app.UseAuthRateLimiting();
    app.UseCors();
    app.UseAuthentication();
    app.UseUserRateLimiting();   // SEC-03: after authentication, so the partition is the user id
    app.UseAuthorization();

    // Interactive API docs (Scalar) and the OpenAPI document: only when ApiDocs:Enabled is true (Development, Staging).
    if (ProductionStartupGuard.ApiDocsEnabled(app.Configuration, app.Environment.IsProduction()))   // never in Production
    {
        app.MapOpenApi("/openapi/{documentName}.json").AllowAnonymous();
        app.MapScalarApiReference().AllowAnonymous();   // /scalar/v1
    }
    else
    {
        // Off: answer 404 (not the fallback policy's 401) so the docs paths look absent.
        app.MapGet("/scalar/{**path}", () => Results.NotFound()).AllowAnonymous();
        app.MapGet("/openapi/{**path}", () => Results.NotFound()).AllowAnonymous();
    }

    // Liveness: the process is up (no dependencies). Readiness: the database answers. Both are public.
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
    app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();

    if (Platform.Api.TestSupport.TestSupportEndpoints.IsActive(app.Configuration, app.Environment))   // staging/dev tests only; never Production
    {
        Platform.Api.TestSupport.TestSupportEndpoints.Map(app);
    }

    app.MapControllers();
    app.MapHub<Platform.Api.Hubs.RealtimeHub>(Platform.Api.Hubs.RealtimeHub.Path);

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Platform.Api terminated unexpectedly");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}

/// <summary>Entry point marker for WebApplicationFactory in the integration tests.</summary>
public partial class Program;
