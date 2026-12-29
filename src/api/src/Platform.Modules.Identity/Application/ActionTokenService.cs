using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Platform.Modules.Identity.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Application;

/// <summary>
/// Single-use tokens in <c>user_action_tokens</c> (email verification, password reset, later invitations).
/// The link token and the 6-digit code are stored hashed only, expire, and die after one use.
/// </summary>
public sealed class ActionTokenService
{
    private readonly AppDbContext _db;
    private readonly AuthOptions _options;
    private readonly TimeProvider _clock;
    private readonly byte[] _pepper;

    public ActionTokenService(AppDbContext db, IOptions<AuthOptions> options, IOptions<JwtOptions> jwt, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(jwt);
        _db = db;
        _options = options.Value;
        _clock = clock;
        var seed = string.IsNullOrEmpty(_options.CodePepper) ? "code-pepper:" + jwt.Value.PrivateKey : _options.CodePepper;
        _pepper = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
    }

    /// <summary>A freshly issued token. <see cref="Token"/> and <see cref="Code"/> exist only here (and in the email).</summary>
    public sealed record Issued(string Token, string? Code, DateTimeOffset ExpiresAt);

    /// <summary>Adds a new (unsaved) token row. The caller saves.</summary>
    public Issued Add(Guid userId, string purpose, TimeSpan lifetime, bool withCode, Guid? createdBy = null, int maxAttempts = SmsSettingsSnapshot.DefaultMaxAttempts)
    {
        var now = _clock.GetUtcNow();
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var code = withCode ? RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture) : null;
        var expires = now.Add(lifetime);
        _db.Add(new UserActionToken
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            Purpose = purpose,
            TokenHash = HashToken(token),
            CodeHash = code is null ? null : HashCode(userId, code),
            ExpiresAt = expires,
            CreatedAt = now,
            CreatedBy = createdBy,
            MaxAttempts = (short)maxAttempts,   // p11: wrong tries allowed for this code, fixed now (the setting may change later)
        });
        return new Issued(token, code, expires);
    }

    public static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    public byte[] HashCode(Guid userId, string code)
        => HMACSHA256.HashData(_pepper, Encoding.UTF8.GetBytes(userId.ToString("N") + ":" + code));

    /// <summary>Keyed hash of a one-time code, bound to the id of its <c>otp_requests</c> row.</summary>
    public byte[] HashOtp(Guid otpId, string code)
        => HMACSHA256.HashData(_pepper, Encoding.UTF8.GetBytes("otp:" + otpId.ToString("N") + ":" + code));

    /// <summary>Marks every open token of the purpose as used up (a new one replaces them).</summary>
    public async Task InvalidateOpenAsync(Guid userId, string purpose, CancellationToken ct)
    {
        var now = _clock.GetUtcNow();
        await _db.Set<UserActionToken>()
            .Where(t => t.UserId == userId && t.Purpose == purpose && t.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ConsumedAt, now), ct);
    }

    /// <summary>True when the account got a token of this purpose less than the resend gap ago, or too many today.</summary>
    public async Task<bool> IsThrottledAsync(Guid userId, string purpose, CancellationToken ct)
    {
        var now = _clock.GetUtcNow();
        var recent = await _db.Set<UserActionToken>().AsNoTracking()
            .Where(t => t.UserId == userId && t.Purpose == purpose && t.CreatedAt > now.AddDays(-1))
            .Select(t => t.CreatedAt).ToListAsync(ct);
        return recent.Count >= _options.ResendPerDay
            || recent.Any(c => c > now.AddSeconds(-_options.ResendGapSeconds));
    }

    public Task<UserActionToken?> FindByTokenAsync(string token, string purpose, CancellationToken ct)
    {
        var hash = HashToken(token);
        return _db.Set<UserActionToken>().FirstOrDefaultAsync(t => t.TokenHash == hash && t.Purpose == purpose, ct);
    }

    public bool IsUsable(UserActionToken token) => token.ConsumedAt is null && token.ExpiresAt > _clock.GetUtcNow();

    public Task<UserActionToken?> FindLatestOpenWithCodeAsync(Guid userId, string purpose, CancellationToken ct)
    {
        var now = _clock.GetUtcNow();
        return _db.Set<UserActionToken>()
            .Where(t => t.UserId == userId && t.Purpose == purpose && t.ConsumedAt == null && t.ExpiresAt > now && t.CodeHash != null)
            .OrderByDescending(t => t.CreatedAt).FirstOrDefaultAsync(ct);
    }
}
