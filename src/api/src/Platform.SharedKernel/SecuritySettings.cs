namespace Platform.SharedKernel;

/// <summary>
/// p11 (CR-3): the code security rules, one snapshot per use. <see cref="WrongTriesPerCode"/> is the same value as
/// <see cref="SmsSettingsSnapshot.OtpMaxAttempts"/> (one column), exposed here for the email and admin-MFA codes too.
/// </summary>
public sealed record SecuritySettingsSnapshot(int WrongTriesPerCode, int FailedCodesBeforeLock, int LockMinutes, string SupportEmail)
{
    public const int DefaultFailedCodesBeforeLock = 3;
    public const int MinFailedCodesBeforeLock = 1;
    public const int MaxFailedCodesBeforeLock = 10;
    public const int DefaultLockMinutes = 1440;   // 24 h
    public const int MinLockMinutes = 1;
    public const int MaxLockMinutes = 43200;      // 30 days
    public const string DefaultSupportEmail = "support@masar-tech.io";

    public static SecuritySettingsSnapshot Defaults { get; } = new(SmsSettingsSnapshot.DefaultMaxAttempts, DefaultFailedCodesBeforeLock, DefaultLockMinutes, DefaultSupportEmail);
}

public interface ISecuritySettings
{
    Task<SecuritySettingsSnapshot> GetAsync(CancellationToken cancellationToken);
}

/// <summary>Drops the cached settings so the next read goes to the database (call after an update; p11 t2).</summary>
public interface ISettingsCache
{
    void Invalidate();
}
