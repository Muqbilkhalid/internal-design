using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Platform.Modules.Identity.Application;
using Platform.Modules.Identity.Domain;
using Platform.SharedKernel;

namespace Platform.UnitTests;

public class AuthLogicTests
{
    private static JwtTokenService NewTokenService(TimeProvider? clock = null)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var options = Options.Create(new JwtOptions { PrivateKey = Convert.ToBase64String(key.ExportPkcs8PrivateKey()) });
        return new JwtTokenService(options, clock ?? TimeProvider.System);
    }

    [Theory]
    [InlineData("Passw0rdOK", true)]
    [InlineData("short1", false)]
    [InlineData("onlyletters", false)]
    [InlineData("1234567890", false)]
    [InlineData("", false)]
    public void Password_rules(string password, bool acceptable)
        => Assert.Equal(acceptable, PasswordRules.Check(password).Count == 0);

    [Fact]
    public void Password_hash_verifies_and_rejects_a_wrong_password()
    {
        var hasher = new PasswordHasher<AppUser>();
        var user = new AppUser();
        var hash = hasher.HashPassword(user, "Passw0rdOK");

        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(user, hash, "Passw0rdOK"));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, hash, "wrong-Passw0rd"));
    }

    [Fact]
    public async Task Access_token_carries_sub_roles_and_lives_15_minutes()
    {
        var service = NewTokenService();
        var userId = Guid.NewGuid();

        var token = service.CreateAccessToken(userId, [Roles.Client], "AR", ["pwd"]);
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = "https://api.platform.sa",
            ValidAudience = "platform-clients",
            IssuerSigningKey = service.ValidationKey,
        });

        Assert.True(result.IsValid);
        var jwt = (JsonWebToken)result.SecurityToken;
        Assert.Equal(userId.ToString(), jwt.Subject);
        Assert.Equal([Roles.Client], jwt.GetPayloadValue<string[]>("roles"));
        Assert.Equal(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.ValidFrom);
    }

    [Fact]
    public async Task Token_signed_with_another_key_is_rejected()
    {
        var token = NewTokenService().CreateAccessToken(Guid.NewGuid(), [Roles.Admin], "EN", ["pwd"]);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = "https://api.platform.sa",
            ValidAudience = "platform-clients",
            IssuerSigningKey = NewTokenService().ValidationKey,
        });

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Refresh_tokens_are_random_and_hash_to_32_bytes()
    {
        var a = JwtTokenService.NewRefreshToken();
        var b = JwtTokenService.NewRefreshToken();

        Assert.NotEqual(a, b);
        Assert.Equal(32, JwtTokenService.HashRefreshToken(a).Length);
        Assert.Equal(JwtTokenService.HashRefreshToken(a), JwtTokenService.HashRefreshToken(a));
    }

    [Theory]
    [InlineData("CLIENT", "Client")]
    [InlineData("FREELANCER", "Freelancer")]
    [InlineData("ADMIN", "Admin")]
    public void Role_grants_map_to_policy_roles(string grant, string role)
        => Assert.Equal(role, Roles.FromGrant(grant));

    [Fact]
    public void Missing_signing_key_fails_fast()
        => Assert.Throws<InvalidOperationException>(() => new JwtTokenService(Options.Create(new JwtOptions()), TimeProvider.System));
}
