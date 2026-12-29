using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Platform.Modules.Notifications.Settings;

/// <summary>
/// Table <c>platform_settings</c> (p11 CR-2/CR-3): exactly one row (<c>id = 1</c>). SMS texts and sender name, code length, the code
/// security rules and the support email. No credentials (they stay in the server secret file).
/// </summary>
public sealed class PlatformSettings
{
    public const short SingletonId = 1;

    public short Id { get; set; } = SingletonId;

    /// <summary>Msegat or Dev (Dev only where the environment allows it).</summary>
    public string SmsProvider { get; set; } = "Dev";

    public string SmsSenderName { get; set; } = string.Empty;

    public string OtpTemplateAr { get; set; } = string.Empty;

    public string OtpTemplateEn { get; set; } = string.Empty;

    public int OtpCodeLength { get; set; }

    public int WrongTriesPerCode { get; set; }

    public int FailedCodesBeforeLock { get; set; }

    public int LockMinutes { get; set; }

    public string SupportEmail { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; set; }
}

internal sealed class PlatformSettingsConfiguration : IEntityTypeConfiguration<PlatformSettings>
{
    public void Configure(EntityTypeBuilder<PlatformSettings> builder)
    {
        builder.ToTable("platform_settings", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Version).HasColumnName("xmin").HasColumnType("xid").IsRowVersion();
    }
}
