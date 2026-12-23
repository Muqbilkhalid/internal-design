using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Platform.Modules.Identity.Application;
using Platform.Modules.Identity.Domain;
using Platform.TestSupport;

namespace Platform.UnitTests;

public class SaudiMobileTests
{
    [Theory]
    [InlineData("0501234567", "+966501234567")]
    [InlineData("501234567", "+966501234567")]
    [InlineData("+966501234567", "+966501234567")]
    [InlineData("00966501234567", "+966501234567")]
    [InlineData("966 50 123 4567", "+966501234567")]
    [InlineData("+966-50-123-4567", "+966501234567")]
    [InlineData("٠٥٠١٢٣٤٥٦٧", "+966501234567")]
    [InlineData("(050) 123 4567", "+966501234567")]
    public void Valid_saudi_numbers_are_normalised(string input, string expected)
        => Assert.Equal(expected, SaudiMobile.Normalize(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0112345678")]       // landline
    [InlineData("+971501234567")]    // UAE
    [InlineData("05012345")]         // too short
    [InlineData("050123456789")]     // too long
    [InlineData("05A1234567")]       // letters
    public void Other_numbers_are_rejected(string? input)
        => Assert.Null(SaudiMobile.Normalize(input));

    [Fact]
    public void Mask_hides_the_middle()
        => Assert.Equal("+966••••••567", SaudiMobile.Mask("+966501234567"));
}

public class ExternalTokenVerifierTests
{
    private const string GoogleWeb = "google-web.apps.test";
    private const string GoogleIos = "google-ios.apps.test";
    private const string AppleServices = "sa.test.services";
    private const string AppleBundle = "sa.test.app";

    private readonly TestIdentityProvider _idp = new();
    private readonly ExternalTokenVerifier _verifier;

    public ExternalTokenVerifierTests()
        => _verifier = new ExternalTokenVerifier(_idp, Options.Create(new ExternalAuthOptions
        {
            GoogleClientIds = [GoogleWeb, GoogleIos],
            AppleClientIds = [AppleServices, AppleBundle],
        }), NullLogger<ExternalTokenVerifier>.Instance);

    private Task<ExternalIdentity?> VerifyGoogle(string token, string? nonce = null)
        => _verifier.VerifyAsync(ExternalProviders.Google, token, nonce, CancellationToken.None);

    private Task<ExternalIdentity?> VerifyApple(string token, string? nonce)
        => _verifier.VerifyAsync(ExternalProviders.Apple, token, nonce, CancellationToken.None);

    [Fact]
    public async Task Valid_google_token_gives_the_identity()
    {
        var identity = await VerifyGoogle(_idp.Mint("g-1", GoogleWeb, email: "a@b.com", name: "Ali"));
        Assert.NotNull(identity);
        Assert.Equal("g-1", identity.Subject);
        Assert.Equal("a@b.com", identity.Email);
        Assert.True(identity.EmailVerified);
        Assert.False(identity.IsPrivateRelay);
        Assert.Equal("Ali", identity.Name);
    }

    [Theory]
    [InlineData(GoogleWeb)]
    [InlineData(GoogleIos)]
    public async Task Every_configured_google_client_id_is_accepted(string audience)
        => Assert.NotNull(await VerifyGoogle(_idp.Mint("g-1", audience, email: "a@b.com")));

    [Fact]
    public async Task Google_token_for_another_audience_is_rejected()
        => Assert.Null(await VerifyGoogle(_idp.Mint("g-1", "someone-elses-client", email: "a@b.com")));

    [Fact]
    public async Task Google_token_from_another_issuer_is_rejected()
        => Assert.Null(await VerifyGoogle(_idp.Mint("g-1", GoogleWeb, issuer: "https://evil.example", email: "a@b.com")));

    [Fact]
    public async Task Apple_issuer_is_not_accepted_as_google()
        => Assert.Null(await VerifyGoogle(_idp.Mint("g-1", GoogleWeb, issuer: TestIdentityProvider.AppleIssuer, email: "a@b.com")));

    [Fact]
    public async Task Expired_token_is_rejected()
        => Assert.Null(await VerifyGoogle(_idp.Mint("g-1", GoogleWeb, email: "a@b.com", lifetime: TimeSpan.FromMinutes(-10))));

    [Fact]
    public async Task Token_signed_with_another_key_is_rejected()
    {
        using var other = RSA.Create(2048);
        Assert.Null(await VerifyGoogle(_idp.Mint("g-1", GoogleWeb, email: "a@b.com", signWith: other)));
    }

    [Fact]
    public async Task Unsigned_or_garbage_tokens_are_rejected()
    {
        Assert.Null(await VerifyGoogle("not-a-jwt"));
        Assert.Null(await VerifyGoogle(string.Empty));
        Assert.Null(await VerifyGoogle(new string('a', 5000)));
    }

    [Fact]
    public async Task Unverified_email_is_reported_as_unverified()
    {
        var identity = await VerifyGoogle(_idp.Mint("g-1", GoogleWeb, email: "a@b.com", emailVerified: false));
        Assert.NotNull(identity);
        Assert.False(identity.EmailVerified);
    }

    [Fact]
    public async Task A_provider_with_no_configured_client_ids_rejects_everything()
    {
        var verifier = new ExternalTokenVerifier(_idp, Options.Create(new ExternalAuthOptions()), NullLogger<ExternalTokenVerifier>.Instance);
        Assert.Null(await verifier.VerifyAsync(ExternalProviders.Google, _idp.Mint("g-1", GoogleWeb), null, CancellationToken.None));
    }

    [Fact]
    public async Task A_new_key_id_triggers_one_refresh_of_the_key_set()
    {
        // The published set first holds a different key id; the token's kid is unknown, so the verifier asks again.
        var rotating = new RotatingIdp(_idp);
        var verifier = new ExternalTokenVerifier(rotating, Options.Create(new ExternalAuthOptions { GoogleClientIds = [GoogleWeb] }), NullLogger<ExternalTokenVerifier>.Instance);
        var identity = await verifier.VerifyAsync(ExternalProviders.Google, _idp.Mint("g-1", GoogleWeb, email: "a@b.com"), null, CancellationToken.None);
        Assert.NotNull(identity);
        Assert.Equal([false, true], rotating.Requests);
    }

    [Fact]
    public async Task Apple_token_with_the_matching_nonce_is_accepted_for_both_client_ids()
    {
        Assert.NotNull(await VerifyApple(_idp.Mint("a-1", AppleServices, TestIdentityProvider.AppleIssuer, "x@y.com", nonce: "raw-nonce"), "raw-nonce"));
        Assert.NotNull(await VerifyApple(_idp.Mint("a-1", AppleBundle, TestIdentityProvider.AppleIssuer, "x@y.com", nonce: "raw-nonce"), "raw-nonce"));
    }

    [Fact]
    public async Task Apple_nonce_may_be_the_sha256_hex_of_the_raw_nonce()
    {
        var hashed = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("raw-nonce"))).ToLowerInvariant();
        Assert.NotNull(await VerifyApple(_idp.Mint("a-1", AppleBundle, TestIdentityProvider.AppleIssuer, "x@y.com", nonce: hashed), "raw-nonce"));
    }

    [Fact]
    public async Task Apple_nonce_mismatch_is_rejected()
        => Assert.Null(await VerifyApple(_idp.Mint("a-1", AppleBundle, TestIdentityProvider.AppleIssuer, "x@y.com", nonce: "other"), "raw-nonce"));

    [Fact]
    public async Task Apple_request_without_a_nonce_is_rejected()
        => Assert.Null(await VerifyApple(_idp.Mint("a-1", AppleBundle, TestIdentityProvider.AppleIssuer, "x@y.com", nonce: "raw-nonce"), null));

    [Fact]
    public async Task Apple_token_without_a_nonce_claim_is_rejected()
        => Assert.Null(await VerifyApple(_idp.Mint("a-1", AppleBundle, TestIdentityProvider.AppleIssuer, "x@y.com"), "raw-nonce"));

    [Fact]
    public async Task Apple_private_relay_address_is_flagged()
    {
        var byClaim = await VerifyApple(_idp.Mint("a-1", AppleBundle, TestIdentityProvider.AppleIssuer, "abc@privaterelay.appleid.com", nonce: "n", privateRelay: true), "n");
        var byDomain = await VerifyApple(_idp.Mint("a-2", AppleBundle, TestIdentityProvider.AppleIssuer, "abc@privaterelay.appleid.com", nonce: "n"), "n");
        Assert.True(byClaim!.IsPrivateRelay);
        Assert.True(byDomain!.IsPrivateRelay);
    }

    [Fact]
    public async Task Google_nonce_when_sent_must_match()
    {
        Assert.NotNull(await VerifyGoogle(_idp.Mint("g-1", GoogleWeb, nonce: "n1"), "n1"));
        Assert.Null(await VerifyGoogle(_idp.Mint("g-1", GoogleWeb, nonce: "n1"), "n2"));
    }

    /// <summary>Publishes a different key id on the first request and the real one after a forced refresh.</summary>
    private sealed class RotatingIdp(TestIdentityProvider inner) : IJwksProvider
    {
        public List<bool> Requests { get; } = [];

        public Task<IReadOnlyCollection<Microsoft.IdentityModel.Tokens.SecurityKey>> GetKeysAsync(string provider, bool forceRefresh, CancellationToken cancellationToken)
        {
            Requests.Add(forceRefresh);
            if (forceRefresh)
            {
                return inner.GetKeysAsync(provider, forceRefresh, cancellationToken);
            }

            // The stale set: an unrelated key (the provider has rotated since).
            using var stale = RSA.Create(2048);
            IReadOnlyCollection<Microsoft.IdentityModel.Tokens.SecurityKey> keys = [new Microsoft.IdentityModel.Tokens.RsaSecurityKey(stale.ExportParameters(false)) { KeyId = "old-key" }];
            return Task.FromResult(keys);
        }
    }
}
