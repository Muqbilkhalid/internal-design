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
    ISmsSettings smsSettings,
    ISecuritySettings securitySettings,
    CodeLockService locks,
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

    public async Task<Result<RegisterResponse>> RegisterAsync(RegisterEmailRequest request, CancellationToken ct)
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
            return Result.Failure<RegisterResponse>(new Error("validation_failed", "One or more fields are invalid.", errors));
        }

        var normalized = email.ToUpperInvariant();
        if (await db.Set<AppUser>().AsNoTracking().AnyAsync(u => u.NormalizedEmail == normalized, ct))
        {
            // P3M6-15: the same 409 for every existing email (client, freelancer or admin); never reveals a staff account.
            return Result.Failure<RegisterResponse>(EmailAlreadyRegistered);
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

        // p8 M7 rule 1 (client decision 2026-12-27): no tokens until the email is verified with the 6-digit code.
        var verification = await emailAccounts.AddVerificationAsync(id, ct);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Result.Failure<RegisterResponse>(EmailAlreadyRegistered);
        }

        await emailAccounts.SendVerificationAsync(user, verification, ct);
        return Result.Success(new RegisterResponse(true, email));
    }

    /// <summary>
    /// p8 M7 rule 1: an email/password account whose email is not verified may not sign in or refresh. Accounts that also
    /// have a confirmed mobile (phone sign-in) or a Google/Apple login are not held back: they proved another way in.
    /// </summary>
    /// Freelancers and admins are created by an admin and set their password through the emailed invitation, so they are not held here.
    private async Task<bool> NeedsEmailVerificationAsync(AppUser user, CancellationToken ct)
        => user is { EmailConfirmed: false, PasswordHash: not null, MobileConfirmed: false } && user.Email is not null
            && !await db.Set<ExternalLogin>().AsNoTracking().AnyAsync(l => l.UserId == user.Id, ct)
            && !await db.Set<RoleGrant>().AsNoTracking().AnyAsync(g => g.UserId == user.Id && g.Role != "CLIENT" && g.RevokedAt == null, ct);

    private static readonly Error EmailNotVerified = new("email_not_verified",
        "Verify your email with the 6-digit code we sent before signing in (POST /auth/verify-email).");

    /// <summary>
    /// p8 M7 rule 1: verifies the email. With the 6-digit code and a client type, a client or freelancer account is signed
    /// in at once (the code proves the mailbox, as a reset link does). Admins and the link never get tokens here.
    /// </summary>
    public async Task<Result<SignInOutcome?>> VerifyEmailAsync(VerifyEmailRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var verified = await emailAccounts.VerifyEmailAsync(request, ct);
        if (verified.IsFailure)
        {
            return Result.Failure<SignInOutcome?>(verified.Error);
        }

        if (!verified.Value.ByCode || string.IsNullOrWhiteSpace(request.ClientType) || await IsAdminAsync(verified.Value.User.Id, ct))
        {
            return Result.Success<SignInOutcome?>(null);
        }

        var outcome = await CompleteFirstFactorAsync(verified.Value.User, ClientType(request.ClientType), "otp", "OTP", ct);   // one-time code (by email here); the EMAIL_VERIFIED row before it tells them apart
        return outcome.IsSuccess ? Result.Success<SignInOutcome?>(outcome.Value) : Result.Failure<SignInOutcome?>(outcome.Error);
    }

    /// <summary>p8 M7 rule 1: corrects the email of a sign-up that is not verified yet (current email + password required).</summary>
    public async Task<Result> ChangeSignUpEmailAsync(ChangeSignUpEmailRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var newEmail = request.NewEmail?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password) || !IsPlausibleEmail(newEmail))
        {
            return Result.Failure(new Error("validation_failed", "Send the email, the password and a valid new email.",
                new Dictionary<string, string[]> { ["newEmail"] = ["invalid"] }));
        }

        var now = clock.GetUtcNow();
        var normalized = request.Email.Trim().ToUpperInvariant();
        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, ct);
        if (user?.PasswordHash is null || user.Status != UserStatus.Active || user.LockoutEnd is { } until && until > now)
        {
            hasher.VerifyHashedPassword(new AppUser(), DummyHash, request.Password);
            return Result.Failure(Unauthenticated);
        }

        if (hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
        {
            user.AccessFailedCount++;
            if (user.LockoutEnabled && user.AccessFailedCount >= _options.MaxFailedAttempts)
            {
                user.LockoutEnd = now.AddMinutes(_options.LockoutMinutes);
                user.AccessFailedCount = 0;
            }

            await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "change_email_bad_password", ct);
            return Result.Failure(Unauthenticated);
        }

        if (!await NeedsEmailVerificationAsync(user, ct))
        {
            return Result.Failure(new Error("email_already_verified", "This email is already verified. Change it from your profile."));
        }

        var newNormalized = newEmail.ToUpperInvariant();
        if (newNormalized == user.NormalizedEmail)
        {
            await emailAccounts.ResendVerificationAsync(new EmailOnlyRequest(user.Email), ct);
            return Result.Success();
        }

        if (await db.Set<AppUser>().AsNoTracking().AnyAsync(u => u.NormalizedEmail == newNormalized, ct))
        {
            return Result.Failure(EmailAlreadyRegistered);
        }

        if (await actionTokens.IsThrottledAsync(user.Id, ActionPurposes.EmailVerification, ct))
        {
            return Result.Failure(new Error("rate_limited", "Wait a minute before asking for another code."));
        }

        user.AccessFailedCount = 0;
        try
        {
            await emailAccounts.ChangeUnverifiedEmailAsync(user, newEmail, ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Result.Failure(EmailAlreadyRegistered);
        }

        return Result.Success();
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
        if (await locks.CheckAsync(user, ct) is { } codeLock)
        {
            // p11 (CR-3): only reached with the right password, so the lock is shown to the owner only (no enumeration).
            await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "code_locked", ct);
            return Result.Failure<SignInOutcome>(codeLock);
        }

        if (await NeedsEmailVerificationAsync(user, ct))
        {
            // Only reached with the right password, so it reveals nothing to someone who does not know it.
            await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "email_not_verified", ct);
            return Result.Failure<SignInOutcome>(EmailNotVerified);
        }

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

        // PERF-01: the user row has an xmin concurrency token, so parallel sign-ins of one account used to fail with
        // DbUpdateConcurrencyException (HTTP 500). Last sign-in is written with a direct update (no token), and a conflict on
        // the pending user changes (failed-count reset, rehash) is retried: those values are idempotent.
        var signedInAt = clock.GetUtcNow();
        await db.Set<AppUser>().Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSignInAt, signedInAt), ct);
        var tokens = await IssueAsync(user, clientType, Guid.NewGuid(), [amr], ct);
        db.Add(NewEvent(user.Id, "SIGN_IN_SUCCEEDED", "SUCCESS", null, eventMethod));
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateConcurrencyException ex) when (attempt < 10 && ex.Entries.All(e => e.Entity is AppUser))
            {
                foreach (var entry in ex.Entries)
                {
                    var current = await entry.GetDatabaseValuesAsync(ct);
                    if (current is null) { throw; }

                    entry.OriginalValues.SetValues(current);   // take the new xmin; our values are the ones to write
                }
            }
        }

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
            if (token.RevokedReason == "LOCKED" && await locks.CheckAsync(token.UserId, ct) is { } stillLocked)
            {
                return Result.Failure<AuthTokens>(stillLocked);   // the session was ended by the code lock; the refresh token proves it was theirs
            }

            if (token.RevokedReason == "DEACTIVATED"
                && await db.Set<AppUser>().AsNoTracking().AnyAsync(u => u.Id == token.UserId && u.Status == UserStatus.Deactivated, ct))
            {
                return Result.Failure<AuthTokens>(Deactivated);
            }

            if (token.RevokedReason == "ROTATED")
            {
                if (WithinReuseGrace(token, now) && await FamilyStillValidAsync(token.FamilyId, now, ct))
                {
                    return await ReissueInGraceAsync(token, ct);
                }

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

        if (await locks.CheckAsync(user, ct) is { } lockedNow)
        {
            await RevokeFamilyAsync(token.FamilyId, "LOCKED", now, ct);
            return Result.Failure<AuthTokens>(lockedNow);
        }

        if (await NeedsEmailVerificationAsync(user, ct))
        {
            // p8 M7 rule 1: sessions opened before the rule (or an email changed back to unverified) stop at the next refresh.
            return Result.Failure<AuthTokens>(EmailNotVerified);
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
            // Another request rotated the same token at the same moment (two tabs, a reload): within the grace
            // window that is not theft (UAT-14), so this request gets its own pair in the same family.
            db.ChangeTracker.Clear();
            if (_options.RefreshReuseGraceSeconds > 0 && await FamilyStillValidAsync(token.FamilyId, now, ct))
            {
                var fresh = await db.Set<RefreshToken>().AsNoTracking().FirstAsync(t => t.Id == token.Id, ct);
                return await ReissueInGraceAsync(fresh, ct);
            }

            await RevokeFamilyAsync(token.FamilyId, "REUSE_DETECTED", now, ct);
            await RecordAsync(token.UserId, "REFRESH_TOKEN_REUSE", "FAILURE", "concurrent_use", ct, method: "REFRESH");
            return Result.Failure<AuthTokens>(Unauthenticated with { Message = "The refresh token is not valid." });
        }

        return Result.Success(replacement);
    }

    private bool WithinReuseGrace(RefreshToken token, DateTimeOffset now) =>
        _options.RefreshReuseGraceSeconds > 0
        && token.RevokedAt is { } rotatedAt
        && now - rotatedAt <= TimeSpan.FromSeconds(_options.RefreshReuseGraceSeconds);

    /// <summary>The family is still alive: at least one of its tokens is neither revoked nor expired (no logout,
    /// reuse revocation or deactivation happened in the meantime).</summary>
    private Task<bool> FamilyStillValidAsync(Guid familyId, DateTimeOffset now, CancellationToken ct) =>
        db.Set<RefreshToken>().AsNoTracking().AnyAsync(t => t.FamilyId == familyId && t.RevokedAt == null && t.ExpiresAt > now, ct);

    /// <summary>UAT-14 grace: a new pair in the same family for a just-rotated token (only for an active user).</summary>
    private async Task<Result<AuthTokens>> ReissueInGraceAsync(RefreshToken token, CancellationToken ct)
    {
        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == token.UserId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure<AuthTokens>(Unauthenticated with { Message = "The refresh token is not valid." });
        }

        if (await locks.CheckAsync(user, ct) is { } lockedInGrace)
        {
            return Result.Failure<AuthTokens>(lockedInGrace);
        }

        var (pair, _) = await IssueWithIdAsync(user, token.ClientType, token.FamilyId, token.AuthMethods, ct);
        await db.SaveChangesAsync(ct);
        await RecordAsync(token.UserId, "REFRESH_TOKEN_REUSE", "SUCCESS", "grace_window", ct, method: "REFRESH");
        return Result.Success(pair);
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
        if (user.ConsecutiveFailedCodes != 0)
        {
            user.ConsecutiveFailedCodes = 0;   // p11 (CR-3): a successful sign-in resets the failed-codes-in-a-row counter
        }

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
