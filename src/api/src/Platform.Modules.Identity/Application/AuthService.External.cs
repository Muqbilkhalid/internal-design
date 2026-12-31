using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Platform.Modules.Identity.Domain;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Application;

/// <summary>Google and Apple sign-in, account linking (FR-03, FR-04), re-authentication and invitation acceptance (FR-06).</summary>
public sealed partial class AuthService
{
    private static readonly Error ReauthRequired = new("reauth_required", "Confirm your identity again first (POST /me/reauth).");
    private static readonly Error InvalidInvitation = new("invalid_or_expired_token", "The invitation link is not valid or has expired.");

    private static readonly Error InvitationAlreadyUsed = new("invitation_already_used", "This invitation was already used. Sign in instead.");

    private static string? ProviderOf(string? route) => route?.ToLowerInvariant() switch
    {
        "google" => ExternalProviders.Google,
        "apple" => ExternalProviders.Apple,
        _ => null,
    };

    /// <summary>Signs in or signs up with a Google/Apple ID token. <paramref name="route"/> is <c>google</c> or <c>apple</c>.</summary>
    /// <remarks>
    /// Order: (1) the provider id is already linked: that user; (2) a verified, non-relay email equals a user's email: link
    /// to that user; (3) otherwise a new Client. Apple "Hide my email" is matched by Apple id only (FR-04).
    /// </remarks>
    public async Task<Result<SignInOutcome>> ExternalSignInAsync(string route, ExternalSignInBody request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var provider = ProviderOf(route) ?? throw new ArgumentOutOfRangeException(nameof(route), route, "Unknown provider");
        var method = provider;
        var identity = await externalVerifier.VerifyAsync(provider, request.IdToken ?? string.Empty, request.Nonce, ct);
        if (identity is null)
        {
            await RecordAsync(null, "SIGN_IN_FAILED", "FAILURE", "invalid_provider_token", ct, method: method);
            return Result.Failure<SignInOutcome>(new Error("unauthenticated", "The sign-in token is not valid."));
        }

        var now = clock.GetUtcNow();
        var clientType = ClientType(request.ClientType);
        var login = await db.Set<ExternalLogin>().FirstOrDefaultAsync(l => l.LoginProvider == provider && l.ProviderKey == identity.Subject, ct);
        AppUser? user;
        var linkedToExisting = false;
        if (login is not null)
        {
            user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == login.UserId, ct);
            if (user is null || user.Status != UserStatus.Active)
            {
                await RecordAsync(user?.Id, "SIGN_IN_FAILED", "FAILURE", "deactivated", ct, method: method);
                return Result.Failure<SignInOutcome>(user?.Status == UserStatus.Deactivated ? Deactivated : Unauthenticated);
            }

            if (await locks.CheckAsync(user, ct) is { } linkedLocked)
            {
                await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "code_locked", ct, method: method);
                return Result.Failure<SignInOutcome>(linkedLocked);   // the provider token proves the identity
            }

            if (await IsAdminAsync(user.Id, ct))
            {
                // p8 M7 rule 4: admins never sign in with Google/Apple (an identity linked before the rule is refused too).
                await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "external_not_allowed_admin", ct, method: method);
                return Result.Failure<SignInOutcome>(ExternalNotAllowed);
            }

            login.LastUsedAt = now;
        }
        else
        {
            var matchByEmail = identity is { EmailVerified: true, IsPrivateRelay: false, Email: not null };
            user = matchByEmail
                ? await db.Set<AppUser>().FirstOrDefaultAsync(u => u.NormalizedEmail == identity.Email!.ToUpperInvariant(), ct)
                : null;
            if (user is not null)
            {
                if (user.Status != UserStatus.Active)
                {
                    await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "deactivated", ct, method: method);
                    return Result.Failure<SignInOutcome>(user.Status == UserStatus.Deactivated ? Deactivated : Unauthenticated);
                }

                if (await locks.CheckAsync(user, ct) is { } matchedLocked)
                {
                    await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "code_locked", ct, method: method);
                    return Result.Failure<SignInOutcome>(matchedLocked);   // a verified provider email matched: the identity is proven
                }

                if (await IsAdminAsync(user.Id, ct))
                {
                    await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "external_not_allowed_admin", ct, method: method);
                    return Result.Failure<SignInOutcome>(ExternalNotAllowed);
                }

                if (!user.EmailConfirmed && user.PasswordHash is null)
                {
                    // p8 M7 rule 4: a phone-only account (its email, if any, never verified and no password) is never taken
                    // over by email. The person signs in with the mobile code and links Google/Apple from the profile.
                    await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "email_match_not_allowed", ct, method: method);
                    return Result.Failure<SignInOutcome>(EmailAlreadyRegistered with
                    {
                        Message = "An account with this email exists. Sign in with your mobile number, then add this sign-in method from your profile.",
                    });
                }

                AddLogin(user.Id, identity, now);
                await ConfirmEmailByProviderAsync(user, now, ct);
                db.Add(NewEvent(user.Id, "LOGIN_LINKED", "SUCCESS", "email_match", method));
                linkedToExisting = true;
            }
            else
            {
                var errors = ConsentErrors(request.AcceptTerms, request.AcceptPrivacy, request.TermsVersion, request.PrivacyVersion);
                if (errors is not null)
                {
                    return Result.Failure<SignInOutcome>(new Error("validation_failed", "Accept the terms and the privacy policy to create the account.", errors));
                }

                var language = NormalizeLanguage(request.PreferredLanguage);
                var verifiedEmail = matchByEmail ? identity.Email : null;
                user = NewClient(request.FullName ?? identity.Name, verifiedEmail, verifiedEmail is not null, null, language, now);
                AddConsents(user.Id, request.AcceptTerms, request.AcceptPrivacy, request.TermsVersion!, request.PrivacyVersion!, request.MarketingOptIn, language, clientType, now);
                AddLogin(user.Id, identity, now);
                db.Add(NewEvent(user.Id, "LOGIN_LINKED", "SUCCESS", "sign_up", method));
            }
        }

        Result<SignInOutcome> outcome;
        try
        {
            outcome = await CompleteFirstFactorAsync(user, clientType, provider.ToLowerInvariant(), method, ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Result.Failure<SignInOutcome>(EmailAlreadyRegistered);
        }

        if (outcome.IsSuccess && linkedToExisting)
        {
            await emailAccounts.SendLoginAddedAsync(user, provider, ct);   // p8 M7 rule 5
        }

        return outcome;
    }

    private static readonly Error ExternalNotAllowed = new("external_sign_in_not_allowed",
        "Google and Apple sign-in are not available for platform team accounts. Sign in with your email and password.");

    private void AddLogin(Guid userId, ExternalIdentity identity, DateTimeOffset now)
        => db.Add(new ExternalLogin
        {
            LoginProvider = identity.Provider,
            ProviderKey = identity.Subject,
            UserId = userId,
            ProviderEmail = identity.Email,
            ProviderEmailVerified = identity.EmailVerified,
            CreatedAt = now,
            LastUsedAt = now,
        });

    /// <summary>
    /// The provider vouched for the email. If the account had not verified it, whoever registered it may not be the owner:
    /// the password is removed and every session and open emailed link is ended, so the real owner takes over.
    /// </summary>
    private async Task ConfirmEmailByProviderAsync(AppUser user, DateTimeOffset now, CancellationToken ct)
    {
        if (user.EmailConfirmed)
        {
            return;
        }

        user.EmailConfirmed = true;
        db.Add(NewEvent(user.Id, "EMAIL_VERIFIED", "SUCCESS", "provider", null));
        if (user.PasswordHash is not null)
        {
            // p8 M7 rule 2: the unverified email/password sign-up is taken over; audited apart from the link itself.
            db.Add(NewEvent(user.Id, "PASSWORD_CHANGED", "SUCCESS", "provider_takeover", null));
        }

        user.PasswordHash = null;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        await db.Set<RefreshToken>().Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, "PASSWORD_CHANGED"), ct);
        await db.Set<UserActionToken>().Where(t => t.UserId == user.Id && t.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ConsumedAt, now), ct);
    }

    /// <summary>Which sign-in methods the account has (for the settings screen and the last-method rule).</summary>
    public async Task<Result<LoginMethodsResponse>> GetLoginMethodsAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Set<AppUser>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure<LoginMethodsResponse>(new Error("not_found", "The account was not found."));
        }

        var logins = await db.Set<ExternalLogin>().AsNoTracking().Where(l => l.UserId == userId).OrderBy(l => l.CreatedAt)
            .Select(l => new LinkedLogin(l.LoginProvider, l.ProviderEmail, l.ProviderEmailVerified, l.CreatedAt)).ToListAsync(ct);
        return Result.Success(new LoginMethodsResponse(user.PasswordHash is not null, user.MobileConfirmed ? user.MobileE164 : null, logins));
    }

    /// <summary>Confirms the signed-in user again (password, or a provider token of an identity already linked) and returns a 5-minute token.</summary>
    public async Task<Result<ReauthResponse>> ReauthAsync(Guid userId, ReauthBody request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure<ReauthResponse>(Unauthenticated);
        }

        var now = clock.GetUtcNow();
        if (!string.IsNullOrEmpty(request.Password))
        {
            if (user.LockoutEnd is { } until && until > now)
            {
                return Result.Failure<ReauthResponse>(Unauthenticated);
            }

            var ok = user.PasswordHash is not null && hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) != PasswordVerificationResult.Failed;
            if (!ok)
            {
                if (user.PasswordHash is null)
                {
                    hasher.VerifyHashedPassword(new AppUser(), DummyHash, request.Password);
                }

                user.AccessFailedCount++;
                if (user.LockoutEnabled && user.AccessFailedCount >= _options.MaxFailedAttempts)
                {
                    user.LockoutEnd = now.AddMinutes(_options.LockoutMinutes);
                    user.AccessFailedCount = 0;
                }

                db.Add(NewEvent(user.Id, "SIGN_IN_FAILED", "FAILURE", "reauth_bad_password"));
                await db.SaveChangesAsync(ct);
                return Result.Failure<ReauthResponse>(Unauthenticated with { Message = "The password is incorrect." });
            }

            user.AccessFailedCount = 0;
            await db.SaveChangesAsync(ct);
        }
        else if (!string.IsNullOrEmpty(request.OtpCode))
        {
            switch (await VerifyReauthOtpAsync(userId, request.OtpCode.Trim(), now, ct))
            {
                case ReauthOtpResult.AttemptsExceeded:
                    return Result.Failure<ReauthResponse>(OtpAttemptsExceeded);
                case ReauthOtpResult.Invalid:
                    return Result.Failure<ReauthResponse>(Unauthenticated with { Message = "The code is not valid or has expired." });
            }
        }
        else if (ProviderOf(request.Provider) is { } provider)
        {
            var identity = await externalVerifier.VerifyAsync(provider, request.IdToken ?? string.Empty, request.Nonce, ct);
            var linked = identity is not null
                && await db.Set<ExternalLogin>().AsNoTracking().AnyAsync(l => l.LoginProvider == provider && l.ProviderKey == identity.Subject && l.UserId == userId, ct);
            if (!linked)
            {
                return Result.Failure<ReauthResponse>(Unauthenticated with { Message = "The sign-in token is not valid for this account." });
            }
        }
        else
        {
            return Result.Failure<ReauthResponse>(new Error("validation_failed", "Send the password, an otpCode, or a provider and idToken.",
                new Dictionary<string, string[]> { ["password"] = ["required"] }));
        }

        var seconds = authOptions.Value.ReauthSeconds;
        return Result.Success(new ReauthResponse(jwt.CreateReauthToken(userId, seconds), seconds));
    }

    /// <summary>Adds a Google/Apple identity to the signed-in account. Needs a fresh re-authentication token.</summary>
    public async Task<Result<LoginMethodsResponse>> LinkLoginAsync(Guid userId, string route, LinkLoginBody request, string? reauthToken, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var provider = ProviderOf(route);
        if (provider is null)
        {
            return Result.Failure<LoginMethodsResponse>(new Error("not_found", "Unknown sign-in provider."));
        }

        if (await jwt.ValidateReauthTokenAsync(reauthToken) != userId)
        {
            return Result.Failure<LoginMethodsResponse>(ReauthRequired);
        }

        if (await IsAdminAsync(userId, ct))
        {
            return Result.Failure<LoginMethodsResponse>(ExternalNotAllowed);   // p8 M7 rule 4
        }

        var identity = await externalVerifier.VerifyAsync(provider, request.IdToken ?? string.Empty, request.Nonce, ct);
        if (identity is null)
        {
            return Result.Failure<LoginMethodsResponse>(new Error("unauthenticated", "The sign-in token is not valid."));
        }

        var existing = await db.Set<ExternalLogin>().AsNoTracking().Where(l => l.LoginProvider == provider && (l.ProviderKey == identity.Subject || l.UserId == userId)).ToListAsync(ct);
        if (existing.Any(l => l.ProviderKey == identity.Subject && l.UserId != userId))
        {
            return Result.Failure<LoginMethodsResponse>(new Error("identity_in_use", "This account is already linked to another user."));
        }

        if (existing.Any(l => l.UserId == userId && l.ProviderKey != identity.Subject))
        {
            return Result.Failure<LoginMethodsResponse>(new Error("provider_already_linked", "Unlink the current account of this provider first."));
        }

        if (existing.Count == 0)
        {
            AddLogin(userId, identity, clock.GetUtcNow());
            db.Add(NewEvent(userId, "LOGIN_LINKED", "SUCCESS", "explicit", provider));
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // The identity was linked to another user meanwhile (PK login_provider + provider_key).
                return Result.Failure<LoginMethodsResponse>(new Error("provider_already_linked", "Unlink the current account of this provider first."));
            }

            if (await db.Set<AppUser>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct) is { } owner)
            {
                await emailAccounts.SendLoginAddedAsync(owner, provider, ct);   // p8 M7 rule 5
            }
        }

        return await GetLoginMethodsAsync(userId, ct);
    }

    /// <summary>Removes a linked Google/Apple identity. Refuses to remove the last sign-in method.</summary>
    public async Task<Result<LoginMethodsResponse>> UnlinkLoginAsync(Guid userId, string route, string? reauthToken, CancellationToken ct)
    {
        var provider = ProviderOf(route);
        if (provider is null)
        {
            return Result.Failure<LoginMethodsResponse>(new Error("not_found", "Unknown sign-in provider."));
        }

        if (await jwt.ValidateReauthTokenAsync(reauthToken) != userId)
        {
            return Result.Failure<LoginMethodsResponse>(ReauthRequired);
        }

        var user = await db.Set<AppUser>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        var logins = await db.Set<ExternalLogin>().Where(l => l.UserId == userId).ToListAsync(ct);
        var target = logins.FirstOrDefault(l => l.LoginProvider == provider);
        if (user is null || target is null)
        {
            return Result.Failure<LoginMethodsResponse>(new Error("not_found", "This sign-in method is not linked."));
        }

        var methods = (user.PasswordHash is not null ? 1 : 0) + (user.MobileConfirmed && user.MobileE164 is not null ? 1 : 0) + logins.Count;
        if (methods <= 1)
        {
            return Result.Failure<LoginMethodsResponse>(new Error("last_sign_in_method", "This is the only way to sign in. Set a password or add another method first."));
        }

        db.Remove(target);
        db.Add(NewEvent(userId, "LOGIN_UNLINKED", "SUCCESS", null, provider));
        await db.SaveChangesAsync(ct);
        return await GetLoginMethodsAsync(userId, ct);
    }

    /// <summary>
    /// Accepts the invitation of a freelancer or admin account (created by an admin): sets the password, confirms the
    /// email (the link went there), records the consent. An admin continues with the second factor.
    /// </summary>
    public async Task<Result<SignInOutcome>> AcceptInvitationAsync(AcceptInvitationBody request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = ConsentErrors(request.AcceptTerms, request.AcceptPrivacy, request.TermsVersion, request.PrivacyVersion) ?? [];
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            errors["token"] = ["required"];
        }

        var problems = PasswordRules.Check(request.Password);
        if (problems.Count > 0)
        {
            errors["password"] = [.. problems];
        }

        if (errors.Count > 0)
        {
            return Result.Failure<SignInOutcome>(new Error("validation_failed", "One or more fields are invalid.", errors));
        }

        var token = await actionTokens.FindByTokenAsync(request.Token!.Trim(), ActionPurposes.Invitation, ct);
        if (token is null || !actionTokens.IsUsable(token))
        {
            // UAT-06: a link that was used to set the password says so; expired, replaced (resend) or unknown links keep the generic answer.
            if (token?.ConsumedAt is not null
                && await db.Set<AppUser>().AsNoTracking().AnyAsync(u => u.Id == token.UserId && u.PasswordHash != null, ct))
            {
                return Result.Failure<SignInOutcome>(InvitationAlreadyUsed);
            }

            return Result.Failure<SignInOutcome>(InvalidInvitation);
        }

        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == token.UserId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure<SignInOutcome>(user?.Status == UserStatus.Deactivated ? Deactivated : InvalidInvitation);
        }

        if (await locks.CheckAsync(user, ct) is { } inviteLocked)
        {
            return Result.Failure<SignInOutcome>(inviteLocked);   // the invitation token proves the account
        }

        var now = clock.GetUtcNow();
        var clientType = ClientType(request.ClientType);
        token.ConsumedAt = now;
        user.PasswordHash = hasher.HashPassword(user, request.Password!);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            user.EmailConfirmed = true;
        }

        AddConsents(user.Id, true, true, request.TermsVersion!, request.PrivacyVersion!, false, user.PreferredLanguage, clientType, now);
        db.Add(NewEvent(user.Id, "INVITATION_ACCEPTED", "SUCCESS", null));
        await actionTokens.InvalidateOpenAsync(user.Id, ActionPurposes.Invitation, ct);
        return await CompleteFirstFactorAsync(user, clientType, "pwd", "PASSWORD", ct);
    }
}
