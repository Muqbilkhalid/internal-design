using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Platform.Modules.Identity.Domain;

namespace Platform.Modules.Identity.Application;

/// <summary>A verified Google or Apple identity.</summary>
/// <param name="Provider">GOOGLE or APPLE.</param>
/// <param name="Subject">The provider's stable user id (<c>sub</c>).</param>
/// <param name="Email">The email in the token, if any.</param>
/// <param name="EmailVerified">True only when the provider vouches for the email.</param>
/// <param name="IsPrivateRelay">Apple "Hide my email": matched by <paramref name="Subject"/> only, never by email (FR-04).</param>
/// <param name="Name">Display name when the token has one (Google).</param>
public sealed record ExternalIdentity(string Provider, string Subject, string? Email, bool EmailVerified, bool IsPrivateRelay, string? Name);

/// <summary>Verifies an ID token from Google or Apple (signature, issuer, audience, expiry, nonce).</summary>
public interface IExternalTokenVerifier
{
    /// <summary>Returns the identity, or null when the token is not acceptable (the reason is logged, never returned).</summary>
    Task<ExternalIdentity?> VerifyAsync(string provider, string idToken, string? nonce, CancellationToken cancellationToken);
}

/// <summary>Source of a provider's public keys. The HTTP implementation caches; tests use a fake with locally generated keys.</summary>
public interface IJwksProvider
{
    /// <param name="provider">GOOGLE or APPLE.</param>
    /// <param name="forceRefresh">Download again (an unknown <c>kid</c>), subject to a one-minute floor.</param>
    Task<IReadOnlyCollection<SecurityKey>> GetKeysAsync(string provider, bool forceRefresh, CancellationToken cancellationToken);
}

/// <summary>Downloads the provider's JWKS over HTTPS and keeps it in memory.</summary>
public sealed class HttpJwksProvider(IHttpClientFactory httpFactory, IOptions<ExternalAuthOptions> options, TimeProvider clock, ILogger<HttpJwksProvider> logger) : IJwksProvider
{
    private readonly Dictionary<string, (DateTimeOffset FetchedAt, IReadOnlyCollection<SecurityKey> Keys)> _cache = [];
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IReadOnlyCollection<SecurityKey>> GetKeysAsync(string provider, bool forceRefresh, CancellationToken cancellationToken)
    {
        var o = options.Value;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var now = clock.GetUtcNow();
            if (_cache.TryGetValue(provider, out var hit)
                && (now - hit.FetchedAt < TimeSpan.FromMinutes(o.JwksCacheMinutes) && !forceRefresh || now - hit.FetchedAt < TimeSpan.FromMinutes(1)))
            {
                return hit.Keys;
            }

            var url = provider == ExternalProviders.Apple ? o.AppleJwksUrl : o.GoogleJwksUrl;
            try
            {
                using var http = httpFactory.CreateClient("jwks");
                var json = await http.GetStringAsync(url, cancellationToken);
                var keys = new JsonWebKeySet(json).GetSigningKeys().ToArray();
                _cache[provider] = (now, keys);
                return keys;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ArgumentException or InvalidOperationException)
            {
                logger.LogError(ex, "Downloading the {Provider} signing keys failed", provider);
                return hit.Keys ?? [];   // stale keys are better than none
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}

/// <summary>Validates ID tokens with <see cref="JsonWebTokenHandler"/>: RS256 only, issuer, audience from configuration, lifetime, signature.</summary>
public sealed class ExternalTokenVerifier(IJwksProvider jwks, IOptions<ExternalAuthOptions> options, ILogger<ExternalTokenVerifier> logger) : IExternalTokenVerifier
{
    private static readonly string[] GoogleIssuers = ["https://accounts.google.com", "accounts.google.com"];
    private const string AppleIssuer = "https://appleid.apple.com";

    public async Task<ExternalIdentity?> VerifyAsync(string provider, string idToken, string? nonce, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var isApple = provider == ExternalProviders.Apple;
        var audiences = (isApple ? o.AppleClientIds : o.GoogleClientIds).Where(a => !string.IsNullOrWhiteSpace(a)).ToArray();
        if (audiences.Length == 0)
        {
            logger.LogWarning("{Provider} sign-in is not configured (ExternalAuth client ids are empty)", provider);
            return null;
        }

        if (string.IsNullOrWhiteSpace(idToken) || idToken.Length > 4096)
        {
            return null;
        }

        if (isApple && string.IsNullOrWhiteSpace(nonce))
        {
            return null;   // Apple sign-in always carries a nonce
        }

        var handler = new JsonWebTokenHandler();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var keys = await jwks.GetKeysAsync(provider, forceRefresh: attempt == 1, cancellationToken);
            var result = await handler.ValidateTokenAsync(idToken, new TokenValidationParameters
            {
                ValidIssuers = isApple ? [AppleIssuer] : GoogleIssuers,
                ValidAudiences = audiences,
                IssuerSigningKeys = keys,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ClockSkew = TimeSpan.FromSeconds(o.ClockSkewSeconds),
            });

            if (!result.IsValid)
            {
                // A key we do not know yet (rotation): download once more, then give up.
                if (attempt == 0 && result.Exception is SecurityTokenSignatureKeyNotFoundException or SecurityTokenInvalidSignatureException)
                {
                    continue;
                }

                logger.LogInformation("{Provider} ID token rejected: {Reason}", provider, result.Exception?.GetType().Name);
                return null;
            }

            return ToIdentity(provider, (JsonWebToken)result.SecurityToken, nonce);
        }

        return null;
    }

    private ExternalIdentity? ToIdentity(string provider, JsonWebToken token, string? requestNonce)
    {
        var sub = token.Subject;
        if (string.IsNullOrEmpty(sub))
        {
            return null;
        }

        token.TryGetPayloadValue<string>("nonce", out var tokenNonce);
        if (!string.IsNullOrEmpty(requestNonce) && !NonceMatches(requestNonce, tokenNonce))
        {
            logger.LogInformation("{Provider} ID token rejected: nonce mismatch", provider);
            return null;
        }

        if (provider == ExternalProviders.Apple && string.IsNullOrEmpty(tokenNonce))
        {
            return null;
        }

        token.TryGetPayloadValue<string>("email", out var email);
        var verified = ReadBool(token, "email_verified");
        var isRelay = ReadBool(token, "is_private_email")
            || (email?.EndsWith("@privaterelay.appleid.com", StringComparison.OrdinalIgnoreCase) ?? false);
        token.TryGetPayloadValue<string>("name", out var name);
        return new ExternalIdentity(provider, sub, string.IsNullOrWhiteSpace(email) ? null : email.Trim(), verified && !string.IsNullOrWhiteSpace(email), isRelay, name);
    }

    /// <summary>Apple clients usually send the SHA-256 (hex) of the raw nonce to Apple, so both the raw and the hashed form match.</summary>
    private static bool NonceMatches(string requestNonce, string? tokenNonce)
    {
        if (string.IsNullOrEmpty(tokenNonce))
        {
            return false;
        }

        var hashed = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(requestNonce)));
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(requestNonce), Encoding.UTF8.GetBytes(tokenNonce))
            || string.Equals(hashed, tokenNonce, StringComparison.OrdinalIgnoreCase);
    }

    // Google sends a JSON boolean, Apple sometimes the string "true".
    private static bool ReadBool(JsonWebToken token, string claim)
    {
        if (token.TryGetPayloadValue<bool>(claim, out var b))
        {
            return b;
        }

        return token.TryGetPayloadValue<string>(claim, out var s) && string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
    }
}
