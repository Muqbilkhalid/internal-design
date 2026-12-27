using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Platform.Modules.Files.Application;
using Platform.Modules.Files.Domain;

namespace Platform.Modules.Files;

/// <summary>Entry point of the Files module: uploads, the local-disk storage and the malware scanner (select by configuration).</summary>
public static class FilesModule
{
    public static Assembly Assembly => typeof(FilesModule).Assembly;

    /// <summary>
    /// Settings: <c>Uploads:*</c>, <c>Storage:Provider|LocalRootPath</c>, <c>Scanner:Provider</c> (DevStub | ClamAv) with
    /// <c>Scanner:ClamAvHost|ClamAvPort</c>. The storage root must be outside the web root and the repository.
    /// </summary>
    public static IServiceCollection AddFilesModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.TryAddSingleton(TimeProvider.System);
        services.Configure<UploadOptions>(configuration.GetSection(UploadOptions.SectionName));
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.Configure<ScannerOptions>(configuration.GetSection(ScannerOptions.SectionName));
        services.AddSingleton(sp =>
        {
            // Without a configured key each instance signs with its own random key, so links fail across instances and restarts.
            var uploads = sp.GetRequiredService<IOptions<UploadOptions>>();
            if (sp.GetRequiredService<IHostEnvironment>().IsProduction() && (uploads.Value.SigningKey?.Length ?? 0) < 32)
            {
                throw new InvalidOperationException("Uploads:SigningKey (at least 32 characters, from a secret store) is required in production.");
            }

            return new DownloadLinkSigner(uploads, sp.GetRequiredService<TimeProvider>());
        });
        services.AddSingleton<IFileStorage>(sp =>
        {
            var settings = sp.GetRequiredService<IOptions<StorageOptions>>().Value;
            if (string.Equals(settings.Provider, "S3", StringComparison.OrdinalIgnoreCase))
            {
                var problems = settings.S3.Validate();
                if (problems.Count > 0)
                {
                    throw new InvalidOperationException($"Storage:Provider=S3 but the S3 settings are invalid: {string.Join("; ", problems)}.");
                }

                return new S3FileStorage(settings.S3.CreateClient(), settings.S3, sp.GetService<Microsoft.Extensions.Logging.ILogger<S3FileStorage>>());
            }

            if (!string.Equals(settings.Provider, "Local", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Storage:Provider '{settings.Provider}' is not supported (Local | S3).");
            }

            var environment = sp.GetRequiredService<IHostEnvironment>();
            var root = string.IsNullOrWhiteSpace(settings.LocalRootPath)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Platform", "uploads", environment.EnvironmentName)
                : settings.LocalRootPath;
            var full = Path.GetFullPath(root);
            if (full.StartsWith(Path.GetFullPath(environment.ContentRootPath), StringComparison.OrdinalIgnoreCase)
                || full.Contains("wwwroot", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Storage:LocalRootPath must be outside the application folder and the web root.");
            }

            return new LocalDiskFileStorage(full);
        });
        services.AddSingleton<IMalwareScanner>(sp =>
        {
            var provider = sp.GetRequiredService<IOptions<ScannerOptions>>().Value.Provider;
            if (string.Equals(provider, "DevStub", StringComparison.OrdinalIgnoreCase) && sp.GetRequiredService<IHostEnvironment>().IsProduction())
            {
                throw new InvalidOperationException("Scanner:Provider must be ClamAv in Production (the dev stub is not a malware scanner).");
            }

            return (IMalwareScanner)(provider.ToLowerInvariant() switch
            {
                "devstub" => new DevStubMalwareScanner(),
                "clamav" => new ClamAvMalwareScanner(sp.GetRequiredService<IOptions<ScannerOptions>>()),
                _ => throw new InvalidOperationException($"Scanner:Provider '{provider}' is not supported (DevStub | ClamAv)."),
            });
        });
        services.AddScoped<FileService>();
        return services;
    }
}

internal sealed class FileRecordConfiguration : IEntityTypeConfiguration<FileRecord>
{
    public void Configure(EntityTypeBuilder<FileRecord> builder)
    {
        builder.ToTable("files", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Ignore(x => x.IsUsable);
    }
}
