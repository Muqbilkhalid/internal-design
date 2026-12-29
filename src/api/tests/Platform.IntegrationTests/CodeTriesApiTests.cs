using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Identity.Domain;

namespace Platform.IntegrationTests;

/// <summary>
/// p11 M1 t3 (CR-3): every code type allows exactly <c>wrong_tries_per_code</c> (default 3) wrong tries, also under parallel load, and the
/// setting applies to codes created after the change only. Code types: SMS sign-in, SMS re-auth, email verification (also used after an
/// email change) and the admin email second factor. Users are qa-p11m1t3-*; fake senders only, no real SMS or email.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class CodeTriesApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Base = "/api/v1/auth/";
    private const string Password = "Passw0rd-Test";
    private readonly List<string> _emails = [];
    private readonly List<string> _mobiles = [];

    public async Task InitializeAsync() => await PlatformSettingsDb.ResetAsync(factory);

    public async Task DisposeAsync()
    {
        await PlatformSettingsDb.ResetAsync(factory);
        await using var connection = await PlatformSettingsDb.OpenMigratorAsync(factory);
        var target = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        if (target.Host is not ("localhost" or "127.0.0.1" or "::1")
            || !(target.Database!.EndsWith("_dev", StringComparison.Ordinal) || target.Database.EndsWith("_test", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Refusing test clean-up: only on localhost *_dev / *_test databases.");
        }

        await using var tx = await connection.BeginTransactionAsync();
        const string sql = """
            create temp table qa_ids on commit drop as
                select id from app.users where email like 'qa-p11m1t3-%@test.local' or mobile_e164 = any(@mobiles);
            alter table app.security_events disable trigger trg_security_events_append_only;
            delete from app.security_events where user_id in (select id from qa_ids);
            alter table app.security_events enable trigger trg_security_events_append_only;
            delete from app.otp_requests where user_id in (select id from qa_ids) or destination = any(@mobiles) or destination = any(@emails);
            delete from app.user_action_tokens where user_id in (select id from qa_ids);
            delete from app.refresh_tokens where user_id in (select id from qa_ids);
            alter table app.consents disable trigger trg_consents_append_only;
            delete from app.consents where user_id in (select id from qa_ids);
            alter table app.consents enable trigger trg_consents_append_only;
            delete from app.role_grants where user_id in (select id from qa_ids);
            delete from app.users where id in (select id from qa_ids);
            """;
        await using var command = new NpgsqlCommand(sql, connection, tx);
        command.Parameters.AddWithValue("mobiles", _mobiles.ToArray());
        command.Parameters.AddWithValue("emails", _emails.ToArray());
        await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    // ---------------------------------------------------------------- helpers

    private async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var c = await PlatformSettingsDb.OpenMigratorAsync(factory);
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (n, v) in parameters)
        {
            cmd.Parameters.AddWithValue(n, v);
        }

        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var c = await PlatformSettingsDb.OpenMigratorAsync(factory);
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (n, v) in parameters)
        {
            cmd.Parameters.AddWithValue(n, v);
        }

        return (T)(await cmd.ExecuteScalarAsync())!;
    }

    private string NewEmail()
    {
        var email = $"qa-p11m1t3-{Guid.NewGuid():N}@test.local";
        _emails.Add(email);
        return email;
    }

    private string NewMobile()
    {
        var number = "+9665" + RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
        _mobiles.Add(number);
        return number;
    }

    private async Task<Guid> CreateUserAsync(string role, string email, bool emailConfirmed, bool withPassword)
    {
        var id = Guid.CreateVersion7();
        var hash = withPassword ? new PasswordHasher<AppUser>().HashPassword(new AppUser(), Password) : null;
        await ExecAsync(
            "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, password_hash, security_stamp, preferred_language) " +
            "values (@id, @id::text, @id::text, 'qa-p11m1t3 user', @e, @ne, @ec, @h, 'x', 'EN'); " +
            "insert into app.role_grants (id, user_id, role) values (@gid, @id, @role)",
            ("id", id), ("e", email), ("ne", email.ToUpperInvariant()), ("ec", emailConfirmed), ("h", (object?)hash ?? DBNull.Value), ("gid", Guid.CreateVersion7()), ("role", role));
        return id;
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string> CodeOf(HttpResponseMessage response) => (await JsonOf(response)).GetProperty("code").GetString()!;

    /// <summary>One kind of code under test.</summary>
    private sealed class Scenario
    {
        public required Func<string, Task<HttpResponseMessage>> Try { get; init; }

        public required Func<string> Right { get; init; }

        /// <summary>Issues a fresh code (after the resend gap has been aged away); <see cref="Right"/> then returns the new one.</summary>
        public required Func<Task> NewCode { get; init; }

        /// <summary>Wrong tries counted on the newest code.</summary>
        public required Func<Task<int>> Attempts { get; init; }

        /// <summary>The status of an ordinary wrong try (the exceeded answer is always 400).</summary>
        public required HttpStatusCode WrongStatus { get; init; }

        public string Wrong => Right() == "000000" ? "111111" : "000000";
    }

    public static TheoryData<string> Kinds => new() { "sms-sign-in", "sms-reauth", "email-verify", "admin-mfa" };

    private async Task<Scenario> StartAsync(string kind)
    {
        var client = factory.CreateClient();
        switch (kind)
        {
            case "email-verify":
            {
                var email = NewEmail();
                var id = await CreateUserAsync("CLIENT", email, emailConfirmed: false, withPassword: false);
                Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(Base + "verify-email/resend", new { email })).StatusCode);
                string Right() => factory.LastEmail(email, "email-verification")!.Data!["code"];
                return new Scenario
                {
                    Try = code => client.PostAsJsonAsync(Base + "verify-email", new { email, code }),
                    Right = Right,
                    NewCode = async () =>
                    {
                        await ExecAsync("update app.user_action_tokens set created_at = created_at - interval '90 seconds' where user_id = @id", ("id", id));
                        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(Base + "verify-email/resend", new { email })).StatusCode);
                    },
                    Attempts = () => ScalarAsync<int>("select attempts::int from app.user_action_tokens where user_id = @id and purpose = 'EMAIL_VERIFICATION' order by created_at desc limit 1", ("id", id)),
                    WrongStatus = HttpStatusCode.UnprocessableEntity,
                };
            }

            case "admin-mfa":
            {
                var email = NewEmail();
                var id = await CreateUserAsync("ADMIN", email, emailConfirmed: true, withPassword: true);
                var challenge = await JsonOf(await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" }));
                var mfaToken = challenge.GetProperty("mfaToken").GetString()!;
                return new Scenario
                {
                    Try = code => client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken, code }),
                    Right = () => factory.LastEmail(email, "admin-mfa")!.Data!["code"],
                    NewCode = async () =>
                    {
                        await ExecAsync("update app.otp_requests set created_at = created_at - interval '90 seconds' where user_id = @id", ("id", id));
                        var sent = await client.PostAsJsonAsync(Base + "mfa/send", new { mfaToken, channel = "email" });
                        Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
                        mfaToken = (await JsonOf(sent)).GetProperty("mfaToken").GetString()!;
                    },
                    Attempts = () => ScalarAsync<int>("select attempts::int from app.otp_requests where user_id = @id and purpose = 'MFA' order by created_at desc limit 1", ("id", id)),
                    WrongStatus = HttpStatusCode.UnprocessableEntity,
                };
            }

            case "sms-sign-in":
            {
                var mobile = NewMobile();
                Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(Base + "otp/request", new { mobile })).StatusCode);
                return new Scenario
                {
                    Try = code => client.PostAsJsonAsync(Base + "otp/verify", new { mobile, code, clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" }),
                    Right = () => factory.LastSms(mobile, "otp-sign-in")!.Data!["code"],
                    NewCode = async () =>
                    {
                        await ExecAsync("update app.otp_requests set created_at = created_at - interval '90 seconds' where destination = @m", ("m", mobile));
                        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(Base + "otp/request", new { mobile })).StatusCode);
                    },
                    Attempts = () => ScalarAsync<int>("select attempts::int from app.otp_requests where destination = @m and purpose = 'SIGN_IN' order by created_at desc limit 1", ("m", mobile)),
                    WrongStatus = HttpStatusCode.UnprocessableEntity,
                };
            }

            default:   // sms-reauth: sign up by SMS, then ask for the re-auth code
            {
                var mobile = NewMobile();
                Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(Base + "otp/request", new { mobile })).StatusCode);
                var signUp = await client.PostAsJsonAsync(Base + "otp/verify", new { mobile, code = factory.LastSms(mobile, "otp-sign-in")!.Data!["code"], clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" });
                Assert.Equal(HttpStatusCode.OK, signUp.StatusCode);
                var access = (await JsonOf(signUp)).GetProperty("accessToken").GetString()!;
                var userId = await ScalarAsync<Guid>("select id from app.users where mobile_e164 = @m", ("m", mobile));
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
                async Task Ask()
                {
                    var response = await client.PostAsync("/api/v1/me/reauth/otp", null);
                    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                }

                await Ask();
                return new Scenario
                {
                    Try = code => client.PostAsJsonAsync("/api/v1/me/reauth", new { otpCode = code }),
                    Right = () => factory.LastSms(mobile, "otp-reauth")!.Data!["code"],
                    NewCode = async () =>
                    {
                        await ExecAsync("update app.otp_requests set created_at = created_at - interval '90 seconds' where user_id = @id", ("id", userId));
                        await Ask();
                    },
                    Attempts = () => ScalarAsync<int>("select attempts::int from app.otp_requests where user_id = @id and purpose = 'REAUTH' order by created_at desc limit 1", ("id", userId)),
                    WrongStatus = HttpStatusCode.Unauthorized,
                };
            }
        }
    }

    // ---------------------------------------------------------------- tests

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task Two_wrong_tries_keep_the_old_answer_the_third_is_otp_attempts_exceeded_and_the_right_code_is_then_refused(string kind)
    {
        var s = await StartAsync(kind);
        var wrong = s.Wrong;
        var right = s.Right();
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(s.WrongStatus, (await s.Try(wrong)).StatusCode);
        }

        var third = await s.Try(wrong);
        Assert.Equal(HttpStatusCode.BadRequest, third.StatusCode);
        Assert.Equal("otp_attempts_exceeded", await CodeOf(third));
        Assert.Equal(3, await s.Attempts());

        var late = await s.Try(right);
        Assert.Equal(HttpStatusCode.BadRequest, late.StatusCode);
        Assert.Equal("otp_attempts_exceeded", await CodeOf(late));
        Assert.Equal(3, await s.Attempts());   // refused tries are not counted further

        await s.NewCode();   // a new code works again
        var fresh = s.Right();
        Assert.NotEqual(right, fresh);
        Assert.Equal(0, await s.Attempts());
        var ok = await s.Try(fresh);
        Assert.True(ok.StatusCode == HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task Eight_parallel_wrong_tries_use_exactly_three_attempts(string kind)
    {
        var s = await StartAsync(kind);
        var wrong = s.Wrong;
        var right = s.Right();
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => s.Try(wrong))));

        Assert.Equal(3, await s.Attempts());
        var codes = new List<(HttpStatusCode Status, string? Code)>();
        foreach (var answer in answers)
        {
            codes.Add((answer.StatusCode, answer.StatusCode == HttpStatusCode.BadRequest ? await CodeOf(answer) : null));
        }

        // At most the first two tries answer "wrong code" (a racing try may already see the used-up counter and say "exceeded");
        // every other answer is otp_attempts_exceeded. Never more than 2 plain wrong answers, never an answer of another kind.
        var plain = codes.Count(c => c.Status == s.WrongStatus);
        var exceeded = codes.Count(c => c.Status == HttpStatusCode.BadRequest && c.Code == "otp_attempts_exceeded");
        Assert.InRange(plain, 0, 2);
        Assert.Equal(8, plain + exceeded);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Try(right)).StatusCode);   // locked for the right code too
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task A_changed_setting_applies_to_new_codes_only(string kind)
    {
        var s = await StartAsync(kind);   // created with the default 3
        await using var restore = await PlatformSettingsDb.SetAsync(factory, "wrong_tries_per_code = 2");
        var wrong = s.Wrong;
        Assert.Equal(s.WrongStatus, (await s.Try(wrong)).StatusCode);
        Assert.Equal(s.WrongStatus, (await s.Try(wrong)).StatusCode);   // the old code still has its 3rd try
        Assert.Equal("otp_attempts_exceeded", await CodeOf(await s.Try(wrong)));

        await s.NewCode();   // created after the change: 2 tries
        wrong = s.Wrong;
        Assert.Equal(s.WrongStatus, (await s.Try(wrong)).StatusCode);
        var second = await s.Try(wrong);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Equal("otp_attempts_exceeded", await CodeOf(second));
        Assert.Equal(2, await s.Attempts());
    }

    [Fact]
    public async Task A_completely_failed_code_is_audited_with_a_locked_reason_per_code_type()
    {
        var expected = new Dictionary<string, (string Type, string Reason)>
        {
            ["sms-sign-in"] = ("OTP_FAILED", "bad_code_locked"),
            ["sms-reauth"] = ("OTP_FAILED", "reauth_bad_code_locked"),
            ["email-verify"] = ("EMAIL_VERIFICATION_FAILED", "email_verify_bad_code_locked"),
            ["admin-mfa"] = ("MFA_FAILED", "mfa_bad_code_locked"),
        };
        foreach (var (kind, (type, reason)) in expected)
        {
            var s = await StartAsync(kind);
            var before = await ScalarAsync<long>("select count(*) from app.security_events where event_type = @t and failure_reason = @r", ("t", type), ("r", reason));
            for (var i = 0; i < 3; i++)
            {
                await s.Try(s.Wrong);
            }

            Assert.Equal(before + 1, await ScalarAsync<long>("select count(*) from app.security_events where event_type = @t and failure_reason = @r", ("t", type), ("r", reason)));
        }
    }
}
