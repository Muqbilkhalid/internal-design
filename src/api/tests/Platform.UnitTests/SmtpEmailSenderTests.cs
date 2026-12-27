using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;
using Platform.Modules.Notifications.Senders;
using Platform.SharedKernel;

namespace Platform.UnitTests;

/// <summary>Minimal in-process SMTP server (no auth, no TLS) on 127.0.0.1 that records the first message.</summary>
internal sealed class FakeSmtpServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Task _loop;
    private readonly TaskCompletionSource<byte[]> _received = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly bool _rejectRecipient;

    public FakeSmtpServer(bool rejectRecipient = false)
    {
        _rejectRecipient = rejectRecipient;
        _listener.Start();
        _loop = Task.Run(Serve);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public async Task<MimeMessage> ReceivedAsync()
    {
        var bytes = await _received.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using var ms = new MemoryStream(bytes);
        return await MimeMessage.LoadAsync(ms);
    }

    private async Task Serve()
    {
        try
        {
            using var client = await _listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            async Task Reply(string line) => await stream.WriteAsync(Encoding.ASCII.GetBytes(line + "\r\n"));
            await Reply("220 fake ESMTP");
            while (true)
            {
                var line = await ReadLine(stream);
                if (line is null) return;
                var cmd = line.ToUpperInvariant();
                if (cmd.StartsWith("EHLO") || cmd.StartsWith("HELO")) await Reply("250 fake");
                else if (cmd.StartsWith("MAIL")) await Reply("250 ok");
                else if (cmd.StartsWith("RCPT")) await Reply(_rejectRecipient ? "550 no such user" : "250 ok");
                else if (cmd.StartsWith("DATA"))
                {
                    await Reply("354 go ahead");
                    var data = new List<byte>();
                    while (true)
                    {
                        var l = await ReadLineBytes(stream);
                        if (l is null) return;
                        if (l.Length == 1 && l[0] == (byte)'.') break;
                        var start = l.Length > 1 && l[0] == (byte)'.' ? 1 : 0;   // undo dot-stuffing
                        data.AddRange(l.Skip(start));
                        data.AddRange("\r\n"u8.ToArray());
                    }
                    _received.TrySetResult(data.ToArray());
                    await Reply("250 queued");
                }
                else if (cmd.StartsWith("QUIT")) { await Reply("221 bye"); return; }
                else await Reply("250 ok");
            }
        }
        catch (Exception) { /* listener disposed */ }
    }

    private static async Task<string?> ReadLine(NetworkStream s) => (await ReadLineBytes(s)) is { } b ? Encoding.ASCII.GetString(b) : null;

    private static async Task<byte[]?> ReadLineBytes(NetworkStream s)
    {
        var buf = new List<byte>();
        var one = new byte[1];
        while (await s.ReadAsync(one) == 1)
        {
            if (one[0] == (byte)'\n') { if (buf.Count > 0 && buf[^1] == (byte)'\r') buf.RemoveAt(buf.Count - 1); return buf.ToArray(); }
            buf.Add(one[0]);
        }
        return null;
    }

    public void Dispose() { _listener.Stop(); try { _loop.Wait(1000); } catch (Exception) { } }
}

public class SmtpEmailSenderTests
{
    private static SmtpEmailSender Sender(int port) => new(Options.Create(new SmtpEmailOptions
    {
        Host = "127.0.0.1", Port = port, Security = "None", FromAddress = "no-reply@example.test", FromName = "مسار", TimeoutSeconds = 5,
    }), NullLogger<SmtpEmailSender>.Instance);

    [Fact]
    public async Task Arabic_subject_and_body_arrive_decoded_with_headers()
    {
        using var server = new FakeSmtpServer();
        var msg = new EmailMessage("client@example.test", "auth.verify", "ar", "رمز التحقق من بريدك", "مرحباً، رمز التحقق: 123456\n.سطر ينتهي", new Dictionary<string, string> { ["code"] = "123456" });

        await Sender(server.Port).SendAsync(msg, CancellationToken.None);

        var got = await server.ReceivedAsync();
        Assert.Equal("رمز التحقق من بريدك", got.Subject);
        Assert.Contains("123456", got.TextBody);
        Assert.Contains("مرحباً", got.TextBody);
        Assert.Contains(".سطر ينتهي", got.TextBody);
        Assert.Equal("no-reply@example.test", got.From.Mailboxes.Single().Address);
        Assert.Equal("مسار", got.From.Mailboxes.Single().Name);
        Assert.Equal("client@example.test", got.To.Mailboxes.Single().Address);
        Assert.Equal("ar", Assert.IsType<TextPart>(got.Body).Headers["Content-Language"]);
        Assert.Equal("utf-8", Assert.IsType<TextPart>(got.Body).ContentType.Charset);
    }

    [Fact]
    public async Task Server_rejection_throws()
    {
        using var server = new FakeSmtpServer(rejectRecipient: true);
        await Assert.ThrowsAnyAsync<Exception>(() => Sender(server.Port).SendAsync(
            new EmailMessage("x@example.test", "t", "en", "s", "b"), CancellationToken.None));
    }

    [Fact]
    public async Task Unreachable_server_throws()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();   // nothing listens on this port now
        await Assert.ThrowsAnyAsync<Exception>(() => Sender(port).SendAsync(
            new EmailMessage("x@example.test", "t", "en", "s", "b"), CancellationToken.None));
    }

    private static IConfiguration Config(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void Smtp_without_host_refuses_startup_and_names_the_setting_only()
    {
        var cfg = Config(new() { ["Senders:Email:Provider"] = "Smtp", ["Senders:Email:Smtp:FromAddress"] = "a@example.test", ["Senders:Email:Smtp:Password"] = "s3cret-value" });
        Assert.True(EmailSenderExtensions.UsesSmtp(cfg));
        var ex = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddSmtpEmailSender(cfg, isProduction: false));
        Assert.Contains("Senders:Email:Smtp:Host", ex.Message);
        Assert.DoesNotContain("s3cret-value", ex.Message);
    }

    [Fact]
    public void Smtp_without_from_address_refuses_startup()
    {
        var cfg = Config(new() { ["Senders:Email:Provider"] = "Smtp", ["Senders:Email:Smtp:Host"] = "smtp.example.test" });
        var ex = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddSmtpEmailSender(cfg, false));
        Assert.Contains("Senders:Email:Smtp:FromAddress", ex.Message);
    }

    [Fact]
    public void Security_none_is_refused_in_production_but_allowed_elsewhere()
    {
        var cfg = Config(new() { ["Senders:Email:Provider"] = "Smtp", ["Senders:Email:Smtp:Host"] = "h.example.test", ["Senders:Email:Smtp:FromAddress"] = "a@example.test", ["Senders:Email:Smtp:Security"] = "None" });
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddSmtpEmailSender(cfg, isProduction: true));
        new ServiceCollection().AddSmtpEmailSender(cfg, isProduction: false);
    }

    [Fact]
    public void Defaults_and_valid_setup_register_the_sender()
    {
        var cfg = Config(new() { ["Senders:Email:Provider"] = "smtp", ["Senders:Email:Smtp:Host"] = "h.example.test", ["Senders:Email:Smtp:FromAddress"] = "a@example.test", ["Senders:Email:Smtp:Username"] = "u", ["Senders:Email:Smtp:Password"] = "p" });
        var services = new ServiceCollection().AddLogging().AddSmtpEmailSender(cfg, isProduction: true);
        using var sp = services.BuildServiceProvider();
        Assert.IsType<SmtpEmailSender>(sp.GetRequiredService<IEmailSender>());
        var o = sp.GetRequiredService<IOptions<SmtpEmailOptions>>().Value;
        Assert.Equal((587, "StartTls", "Masar", 30), (o.Port, o.Security, o.FromName, o.TimeoutSeconds));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Dev")]
    [InlineData("Logging")]
    public void Other_providers_do_not_select_smtp(string? provider)
        => Assert.False(EmailSenderExtensions.UsesSmtp(Config(new() { ["Senders:Email:Provider"] = provider })));
}
