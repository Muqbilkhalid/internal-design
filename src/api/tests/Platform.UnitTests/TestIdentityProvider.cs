using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Platform.Modules.Identity.Application;

namespace Platform.TestSupport;

/// <summary>
/// A fake Google/Apple: a locally generated RSA key that signs ID tokens and is served as the JWKS (no network).
/// Shared by the unit tests and (as a linked file) the integration tests.
/// </summary>
public sealed class TestIdentityProvider : IJwksProvider
{
    public const string GoogleIssuer = "https://accounts.google.com";
    public const string AppleIssuer = "https://appleid.apple.com";

    private readonly RSA _rsa = RSA.Create(2048);

    public string KeyId { get; } = "test-key-1";

    /// <summary>How often the key set was requested (to test the cache and the forced refresh).</summary>
    public int Fetches { get; private set; }

    /// <summary>When set, the key set holds only this key id (to simulate a rotation).</summary>
    public string? PublishedKeyId { get; set; }

    public Task<IReadOnlyCollection<SecurityKey>> GetKeysAsync(string provider, bool forceRefresh, CancellationToken cancellationToken)
    {
        Fetches++;
        IReadOnlyCollection<SecurityKey> keys = [new RsaSecurityKey(_rsa.ExportParameters(false)) { KeyId = PublishedKeyId ?? KeyId }];
        return Task.FromResult(keys);
    }

    /// <summary>Signs an ID token. Defaults describe a valid Google token for a verified email.</summary>
    public string Mint(
        string subject,
        string audience,
        string issuer = GoogleIssuer,
        string? email = null,
        bool emailVerified = true,
        string? nonce = null,
        bool privateRelay = false,
        string? name = null,
        TimeSpan? lifetime = null,
        RSA? signWith = null,
        string? keyId = null)
    {
        var now = DateTime.UtcNow;
        var life = lifetime ?? TimeSpan.FromMinutes(10);
        var claims = new Dictionary<string, object> { ["sub"] = subject };
        if (email is not null)
        {
            claims["email"] = email;
            claims["email_verified"] = emailVerified;
        }

        if (nonce is not null)
        {
            claims["nonce"] = nonce;
        }

        if (privateRelay)
        {
            claims["is_private_email"] = "true";
        }

        if (name is not null)
        {
            claims["name"] = name;
        }

        var key = new RsaSecurityKey(signWith ?? _rsa) { KeyId = keyId ?? KeyId };
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = life < TimeSpan.Zero ? now.Add(life).AddMinutes(-5) : now,
            NotBefore = life < TimeSpan.Zero ? now.Add(life).AddMinutes(-5) : now,
            Expires = now.Add(life),
            Claims = claims,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
        });
    }
}
