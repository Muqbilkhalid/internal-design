using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Platform.Modules.Identity.Application;

/// <summary>Creates the 15-minute access token (ES256) and the opaque refresh tokens.</summary>
public sealed class JwtTokenService
{
    private readonly JwtOptions _options;
    private readonly TimeProvider _clock;
    private readonly SigningCredentials _credentials;

    public JwtTokenService(IOptions<JwtOptions> options, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _clock = clock;
        if (string.IsNullOrWhiteSpace(_options.PrivateKey))
        {
            throw new InvalidOperationException("Jwt:PrivateKey is not configured (use user-secrets or Jwt__PrivateKey; DbTool gen-jwt-key creates one).");
        }

        var ecdsa = ECDsa.Create();
        ecdsa.ImportPkcs8PrivateKey(Convert.FromBase64String(_options.PrivateKey), out _);
        ValidationKey = new ECDsaSecurityKey(ecdsa) { KeyId = "k1" };
        _credentials = new SigningCredentials(ValidationKey, SecurityAlgorithms.EcdsaSha256);
    }

    /// <summary>The key used to validate access tokens (same key pair, so one process signs and validates).</summary>
    public SecurityKey ValidationKey { get; }

    public int ExpiresInSeconds => _options.AccessTokenMinutes * 60;

    public string CreateAccessToken(Guid userId, IEnumerable<string> roles, string language, IEnumerable<string> authMethods)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(_options.AccessTokenMinutes),
            SigningCredentials = _credentials,
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = userId.ToString(),
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
                ["roles"] = roles.ToArray(),
                ["lang"] = language,
                ["amr"] = authMethods.ToArray(),
            },
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private const string ReauthAudience = "platform-reauth";

    /// <summary>Short-lived proof of a fresh password / provider check (contract G9). Its own audience: it never works as an access token.</summary>
    public string CreateReauthToken(Guid userId, int seconds)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = ReauthAudience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddSeconds(seconds),
            SigningCredentials = _credentials,
            Claims = new Dictionary<string, object> { [JwtRegisteredClaimNames.Sub] = userId.ToString(), ["purpose"] = "reauth" },
        });
    }

    /// <summary>The user id of a valid re-authentication token, or null.</summary>
    public async Task<Guid?> ValidateReauthTokenAsync(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = _options.Issuer,
            ValidAudience = ReauthAudience,
            IssuerSigningKey = ValidationKey,
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            ClockSkew = TimeSpan.FromSeconds(5),
        });
        return result.IsValid && result.ClaimsIdentity.FindFirst("purpose")?.Value == "reauth" && Guid.TryParse(result.ClaimsIdentity.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id)
            ? id
            : null;
    }

    public static string NewRefreshToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    public static byte[] HashRefreshToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
