using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Platform.Modules.Identity.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Application;

/// <summary>Email + password sign-up and sign-in, refresh-token rotation with reuse detection, logout and the profile.</summary>
public sealed partial class AuthService(
    AppDbContext db,
    JwtTokenService jwt,
    IPasswordHasher<AppUser> hasher,
    IOptions<JwtOptions> options,
    TimeProvider clock,
    EmailAccountService emailAccounts,
    ActionTokenService actionTokens,
    IOptions<AuthOptions> authOptions,
    ISmsSender sms,
    IEmailSender email,
    IExternalTokenVerifier externalVerifier,
    ILogger<AuthService> logger,
    Platform.Modules.Identity.Infrastructure.ActiveUserGuard activeUsers)
{
    private static readonly Error EmailAlreadyRegistered = new("email_already_registered", "An account with this email already exists. Sign in or reset the password.");
    private static readonly Error Unauthenticated = new("unauthenticated", "Email or password is incorrect.");
    /// <summary>FR-16: a deactivated user is refused on every sign-in path (403), after the credential itself was proven.</summary>
    internal static readonly Error Deactivated = new("account_deactivated", "This account is deactivated. Contact the platform team.");
    private static readonly Error ExpiredToken = new("token_expired", "The refresh token has expired. Sign in again.");

    // Verified against when the email is unknown, so unknown and wrong accounts take the same time.
    private static readonly string DummyHash = new PasswordHasher<AppUser>().HashPassword(new AppUser(), "Dummy-password-1");

    private readonly JwtOptions _options = options.Value;

    public async Task<Result<AuthTokens>> RegisterAsync(RegisterEmailRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        var fullName = request.FullName?.Trim() ?? string.Empty;
        var email = request.Email?.Trim() ?? string.Empty;
        if (fullName.Length is < 1 or > 200)
        {
            errors["fullName"] = ["required"];
        }

        if (!IsPlausibleEmail(email))
        {
            errors["email"] = ["invalid"];
        }

        var passwordProblems = PasswordRules.Check(request.Password);
        if (passwordProblems.Count > 0)
        {
            errors["password"] = [.. passwordProblems];
        }

        var language = (request.PreferredLanguage ?? "AR").ToUpperInvariant();
        if (language is not ("AR" or "EN"))
        {
            errors["preferredLanguage"] = ["invalid"];
        }

        if (!request.AcceptTerms)
        {
            errors["acceptTerms"] = ["required"];
        }

        if (!request.AcceptPrivacy)
        {
            errors["acceptPrivacy"] = ["required"];
        }

        if (string.IsNullOrWhiteSpace(request.TermsVersion) || request.TermsVersion.Length > 20)
        {
            errors["termsVersion"] = ["required"];
        }

        if (string.IsNullOrWhiteSpace(request.PrivacyVersion) || request.PrivacyVersion.Length > 20)
        {
            errors["privacyVersion"] = ["required"];
        }

        if (errors.Count > 0)
        {
            return Result.Failure<AuthTokens>(new Error("validation_failed", "One or more fields are invalid.", errors));
        }

        var normalized = email.ToUpperInvariant();
        if (await db.Set<AppUser>().AsNoTracking().AnyAsync(u => u.NormalizedEmail == normalized, ct))
        {
            // P3M6-15: the same 409 for every existing email (client, freelancer or admin); never reveals a staff account.
            return Result.Failure<AuthTokens>(EmailAlreadyRegistered);
        }

        var now = clock.GetUtcNow();
        var id = Guid.CreateVersion7();
        var user = new AppUser
        {
            Id = id,
            UserName = id.ToString(),
            NormalizedUserName = id.ToString().ToUpperInvariant(),
            FullName = fullName,
            Email = email,
            NormalizedEmail = normalized,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            PreferredLanguage = language,
            CreatedAt = now,
        };
        user.PasswordHash = hasher.HashPassword(user, request.Password!);
        var channel = ClientType(request.ClientType) == "MOBILE" ? "MOBILE" : "WEB";
        db.Add(user);
        db.Add(new RoleGrant { Id = Guid.CreateVersion7(), UserId = id, Role = "CLIENT", GrantedAt = now });
        db.Add(new Consent { Id = Guid.CreateVersion7(), UserId = id, DocumentType = "TERMS", DocumentVersion = request.TermsVersion!, Language = language, Channel = channel, AcceptedAt = now });
        db.Add(new Consent { Id = Guid.CreateVersion7(), UserId = id, DocumentType = "PRIVACY", DocumentVersion = request.PrivacyVersion!, Language = language, Channel = channel, AcceptedAt = now });

        if (request.MarketingOptIn)
        {
            db.Add(new Consent { Id = Guid.CreateVersion7(), UserId = id, DocumentType = "MARKETING", DocumentVersion = request.PrivacyVersion!, Language = language, Channel = channel, AcceptedAt = now });
        }

        var verification = emailAccounts.AddVerification(id);
        var tokens = await IssueAsync(user, channel, Guid.NewGuid(), ["pwd"], ct);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Result.Failure<AuthTokens>(EmailAlreadyRegistered);
        }

        await emailAccounts.SendVerificationAsync(user, verification, ct);
        return Result.Success(tokens);
    }

    /// <summary>Password sign-in. An admin gets an <see cref="MfaChallenge"/> instead of tokens (FR-08).</summary>
    public async Task<Result<SignInOutcome>> LoginAsync(LoginEmailRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return Result.Failure<SignInOutcome>(new Error("validation_failed", "Email and password are required.",
                new Dictionary<string, string[]> { ["email"] = ["required"], ["password"] = ["required"] }));
        }

        var now = clock.GetUtcNow();
        var normalized = request.Email.Trim().ToUpperInvariant();
        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, ct);
        if (user?.PasswordHash is null)
        {
            hasher.VerifyHashedPassword(new AppUser(), DummyHash, request.Password);
            await RecordAsync(null, "SIGN_IN_FAILED", "FAILURE", "unknown_account", ct);
            return Result.Failure<SignInOutcome>(Unauthenticated);
        }

        if (user.Status != UserStatus.Active)
        {
            await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "deactivated", ct);
            // Only someone who knows the password learns the account state.
            var known = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) != PasswordVerificationResult.Failed;
            return Result.Failure<SignInOutcome>(known && user.Status == UserStatus.Deactivated ? Deactivated : Unauthenticated);
        }

        if (user.LockoutEnd is { } until && until > now)
        {
            await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "locked", ct);
            return Result.Failure<SignInOutcome>(Unauthenticated);
        }

        var verdict = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verdict == PasswordVerificationResult.Failed)
        {
            user.AccessFailedCount++;
            var locked = user.LockoutEnabled && user.AccessFailedCount >= _options.MaxFailedAttempts;
            if (locked)
            {
                user.LockoutEnd = now.AddMinutes(_options.LockoutMinutes);
                user.AccessFailedCount = 0;
            }

            await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "bad_password", ct, saveToo: true);
            if (locked)
            {
                await RecordAsync(user.Id, "ACCOUNT_LOCKED", "FAILURE", "too_many_attempts", ct);
            }

            return Result.Failure<SignInOutcome>(Unauthenticated);
        }

        if (verdict == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, request.Password);
        }

        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        return await CompleteFirstFactorAsync(user, ClientType(request.ClientType), "pwd", "PASSWORD", ct);
    }

    /// <summary>
    /// Ends a successful first factor (password, mobile code, Google, Apple). An admin must still pass the email
    /// code (FR-08): a challenge is created and sent, and no token is issued. Everyone else gets tokens at once.
    /// Saves the pending changes of the caller.
    /// </summary>
    private async Task<Result<SignInOutcome>> CompleteFirstFactorAsync(AppUser user, string clientType, string amr, string eventMethod, CancellationToken ct)
    {
        if (await IsAdminAsync(user.Id, ct))
        {
            var challenge = await StartMfaAsync(user, amr, clientType, ct);
            return challenge.IsSuccess ? Result.Success(new SignInOutcome(null, challenge.Value, clientType)) : Result.Failure<SignInOutcome>(challenge.Error);
        }

        user.LastSignInAt = clock.GetUtcNow();
        var tokens = await IssueAsync(user, clientType, Guid.NewGuid(), [amr], ct);
        db.Add(NewEvent(user.Id, "SIGN_IN_SUCCEEDED", "SUCCESS", null, eventMethod));
        await db.SaveChangesAsync(ct);
        return Result.Success(new SignInOutcome(tokens, null, clientType));
    }

    private Task<bool> IsAdminAsync(Guid userId, CancellationToken ct)
        => db.Set<RoleGrant>().AsNoTracking().AnyAsync(g => g.UserId == userId && g.Role == "ADMIN" && g.RevokedAt == null, ct);

    public async Task<Result<AuthTokens>> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return Result.Failure<AuthTokens>(Unauthenticated with { Message = "A refresh token is required." });
        }

        var now = clock.GetUtcNow();
        var hash = JwtTokenService.HashRefreshToken(request.RefreshToken);
        var token = await db.Set<RefreshToken>().FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null)
        {
            return Result.Failure<AuthTokens>(Unauthenticated with { Message = "The refresh token is not valid." });
        }

        if (token.RevokedAt is not null)
        {
            if (token.RevokedReason == "DEACTIVATED"
                && await db.Set<AppUser>().AsNoTracking().AnyAsync(u => u.Id == token.UserId && u.Status == UserStatus.Deactivated, ct))
            {
                return Result.Failure<AuthTokens>(Deactivated);
            }

            if (token.RevokedReason == "ROTATED")
            {
                await RevokeFamilyAsync(token.FamilyId, "REUSE_DETECTED", now, ct);
                await RecordAsync(token.UserId, "REFRESH_TOKEN_REUSE", "FAILURE", "reuse_detected", ct, method: "REFRESH");
            }

            return Result.Failure<AuthTokens>(Unauthenticated with { Message = "The refresh token is not valid." });
        }

        if (token.ExpiresAt <= now)
        {
            return Result.Failure<AuthTokens>(ExpiredToken);
        }

        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == token.UserId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            await RevokeFamilyAsync(token.FamilyId, user is null ? "ADMIN" : "DEACTIVATED", now, ct);
            if (user?.Status == UserStatus.Deactivated)
            {
                return Result.Failure<AuthTokens>(Deactivated);
            }

            return Result.Failure<AuthTokens>(Unauthenticated with { Message = "The refresh token is not valid." });
        }

        var (replacement, newId) = await IssueWithIdAsync(user, token.ClientType, token.FamilyId, token.AuthMethods, ct);
        token.RevokedAt = now;
        token.RevokedReason = "ROTATED";
        token.ReplacedById = newId;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request rotated the same token at the same moment: treat the second use as reuse.
            db.ChangeTracker.Clear();
            await RevokeFamilyAsync(token.FamilyId, "REUSE_DETECTED", now, ct);
            await RecordAsync(token.UserId, "REFRESH_TOKEN_REUSE", "FAILURE", "concurrent_use", ct, method: "REFRESH");
            return Result.Failure<AuthTokens>(Unauthenticated with { Message = "The refresh token is not valid." });
        }

        return Result.Success(replacement);
    }

    /// <summary>Revokes the whole token family of the given refresh token. Always succeeds (idempotent).</summary>
    public async Task LogoutAsync(RefreshRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return;
        }

        var hash = JwtTokenService.HashRefreshToken(request.RefreshToken);
        var token = await db.Set<RefreshToken>().AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is not null)
        {
            await RevokeFamilyAsync(token.FamilyId, "LOGOUT", clock.GetUtcNow(), ct);
            await RecordAsync(token.UserId, "SIGNED_OUT", "SUCCESS", null, ct, method: "REFRESH");
        }
    }

    public async Task<Result<MeResponse>> GetMeAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Set<AppUser>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure<MeResponse>(new Error("not_found", "The account was not found."));
        }

        var roles = await LoadRolesAsync(userId, ct);
        return Result.Success(new MeResponse(user.Id, user.FullName, user.Email, user.EmailConfirmed, user.EmailConfirmed, user.PreferredLanguage, user.Status, roles));
    }

    /// <summary>Paged list of client accounts for admins (newest first).</summary>
    public async Task<PagedResult<ClientListItem>> ListClientsAsync(int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = from u in db.Set<AppUser>().AsNoTracking()
                    join g in db.Set<RoleGrant>().AsNoTracking() on u.Id equals g.UserId
                    where g.Role == "CLIENT" && g.RevokedAt == null
                    select u;
        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new ClientListItem(u.Id, u.FullName, u.Email, u.MobileE164, u.Status, u.CreatedAt, u.LastSignInAt))
            .ToListAsync(ct);
        return new PagedResult<ClientListItem>(items, page, pageSize, total);
    }

    // Only an explicit "web" gets the HttpOnly cookie; anything else (mobile, scripts, unspecified) gets the token in the body.
    private static string ClientType(string? value) => string.Equals(value, "web", StringComparison.OrdinalIgnoreCase) ? "WEB" : "MOBILE";

    private static bool IsPlausibleEmail(string email)
    {
        if (email.Length is < 3 or > 256)
        {
            return false;
        }

        var at = email.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at == email.LastIndexOf('@') && at < email.Length - 3 && email.IndexOf('.', at) > at + 1
            && !email.Any(char.IsWhiteSpace) && !email.EndsWith('.');
    }

    private async Task<List<string>> LoadRolesAsync(Guid userId, CancellationToken ct)
    {
        var grants = await db.Set<RoleGrant>().AsNoTracking()
            .Where(g => g.UserId == userId && g.RevokedAt == null)
            .Select(g => g.Role).Distinct().ToListAsync(ct);
        return grants.Select(Roles.FromGrant).Order(StringComparer.Ordinal).ToList();
    }

    private async Task<AuthTokens> IssueAsync(AppUser user, string clientType, Guid familyId, string[] methods, CancellationToken ct)
        => (await IssueWithIdAsync(user, clientType, familyId, methods, ct)).Tokens;

    /// <summary>Builds the access token and adds a new (unsaved) refresh token row to the context.</summary>
    private async Task<(AuthTokens Tokens, Guid RefreshId)> IssueWithIdAsync(AppUser user, string clientType, Guid familyId, string[] methods, CancellationToken ct)
    {
        var roles = await LoadRolesAsyncForNew(user, ct);
        var now = clock.GetUtcNow();
        var raw = JwtTokenService.NewRefreshToken();
        var refreshId = Guid.CreateVersion7();
        db.Add(new RefreshToken
        {
            Id = refreshId,
            UserId = user.Id,
            FamilyId = familyId,
            TokenHash = JwtTokenService.HashRefreshToken(raw),
            ClientType = clientType,
            AuthMethods = methods,
            CreatedAt = now,
            ExpiresAt = now.AddDays(_options.RefreshTokenDays),
        });
        var access = jwt.CreateAccessToken(user.Id, roles, user.PreferredLanguage, methods);
        return (new AuthTokens(access, jwt.ExpiresInSeconds, raw), refreshId);
    }

    // A just-registered user has no saved grants yet: read the pending ones from the change tracker first.
    private async Task<List<string>> LoadRolesAsyncForNew(AppUser user, CancellationToken ct)
    {
        var pending = db.ChangeTracker.Entries<RoleGrant>()
            .Where(e => e.State == EntityState.Added && e.Entity.UserId == user.Id && e.Entity.RevokedAt is null)
            .Select(e => Roles.FromGrant(e.Entity.Role));
        var saved = await LoadRolesAsync(user.Id, ct);
        return saved.Concat(pending).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
    }

    private async Task RevokeFamilyAsync(Guid familyId, string reason, DateTimeOffset now, CancellationToken ct)
        => await db.Set<RefreshToken>()
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, reason), ct);

    private SecurityEvent NewEvent(Guid? userId, string type, string outcome, string? reason, string? method = "PASSWORD")
        => new()
        {
            Id = Guid.CreateVersion7(),
            OccurredAt = clock.GetUtcNow(),
            EventType = type,
            Outcome = outcome,
            UserId = userId,
            Method = method,
            FailureReason = reason,
        };

    private async Task RecordAsync(Guid? userId, string type, string outcome, string? reason, CancellationToken ct, bool saveToo = false, string? method = "PASSWORD")
    {
        _ = saveToo; // pending changes of the tracked user (failed-attempt counter) are saved together with the event
        db.Add(NewEvent(userId, type, outcome, reason, method));
        await db.SaveChangesAsync(ct);
    }
}
