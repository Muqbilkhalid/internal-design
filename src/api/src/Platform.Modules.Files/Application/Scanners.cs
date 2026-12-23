using System.Net.Sockets;
using System.Buffers.Binary;
using Microsoft.Extensions.Options;

namespace Platform.Modules.Files.Application;

/// <summary>Settings section <c>Scanner</c>.</summary>
public sealed class ScannerOptions
{
    public const string SectionName = "Scanner";

    /// <summary><c>DevStub</c> (default: rejects the EICAR test string only) or <c>ClamAv</c> (clamd over TCP).</summary>
    public string Provider { get; set; } = "DevStub";

    public string ClamAvHost { get; set; } = "localhost";

    public int ClamAvPort { get; set; } = 3310;

    /// <summary>Connect and read timeout of the clamd call.</summary>
    public int TimeoutSeconds { get; set; } = 30;
}

public enum ScanVerdict
{
    Clean,
    Infected,

    /// <summary>The scanner could not give an answer: the file must not be accepted.</summary>
    Unavailable,
}

public sealed record ScanResult(ScanVerdict Verdict, string Engine, string? Signature = null);

/// <summary>Malware scanner (NFR-05). A file is usable only after a Clean verdict.</summary>
public interface IMalwareScanner
{
    Task<ScanResult> ScanAsync(Stream content, CancellationToken cancellationToken);
}

/// <summary>
/// Development stub: accepts every file except one that contains the standard EICAR antivirus test string. It is NOT a real
/// scanner; staging and production must use <c>Scanner:Provider = ClamAv</c>.
/// </summary>
public sealed class DevStubMalwareScanner : IMalwareScanner
{
    public const string Engine = "dev-stub";

    /// <summary>The EICAR test string (harmless; every real antivirus flags it).</summary>
    public const string Eicar = "X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*";

    private static readonly byte[] Needle = System.Text.Encoding.ASCII.GetBytes(Eicar);

    public async Task<ScanResult> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var buffer = new byte[81920 + Needle.Length];
        var kept = 0;
        while (true)
        {
            var read = await content.ReadAsync(buffer.AsMemory(kept, 81920), cancellationToken);
            if (read == 0)
            {
                return new ScanResult(ScanVerdict.Clean, Engine);
            }

            var span = buffer.AsSpan(0, kept + read);
            if (span.IndexOf(Needle) >= 0)
            {
                return new ScanResult(ScanVerdict.Infected, Engine, "Eicar-Test-Signature");
            }

            // keep the tail so a signature split across two reads is still found
            kept = Math.Min(Needle.Length - 1, span.Length);
            span[^kept..].CopyTo(buffer);
        }
    }
}

/// <summary>ClamAV adapter: the clamd <c>INSTREAM</c> command over TCP (chunks of up to 64 KB, each prefixed by its length, ended by a zero length).</summary>
public sealed class ClamAvMalwareScanner(IOptions<ScannerOptions> options) : IMalwareScanner
{
    public const string Engine = "clamav";
    private const int ChunkSize = 64 * 1024;

    public async Task<ScanResult> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var settings = options.Value;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(settings.ClamAvHost, settings.ClamAvPort, timeout.Token);
            await using var stream = client.GetStream();
            await stream.WriteAsync("zINSTREAM\0"u8.ToArray(), timeout.Token);

            var buffer = new byte[ChunkSize];
            var length = new byte[4];
            int read;
            while ((read = await content.ReadAsync(buffer, timeout.Token)) > 0)
            {
                BinaryPrimitives.WriteInt32BigEndian(length, read);
                await stream.WriteAsync(length, timeout.Token);
                await stream.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
            }

            await stream.WriteAsync(new byte[4], timeout.Token);   // zero-length chunk ends the stream
            await stream.FlushAsync(timeout.Token);

            using var reader = new MemoryStream();
            await stream.CopyToAsync(reader, timeout.Token);   // clamd closes the connection after the answer
            return Parse(System.Text.Encoding.UTF8.GetString(reader.ToArray()));
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException or ObjectDisposedException)
        {
            return new ScanResult(ScanVerdict.Unavailable, Engine);
        }
    }

    /// <summary>Reads clamd's answer: <c>stream: OK</c>, <c>stream: Name FOUND</c> or <c>... ERROR</c>.</summary>
    public static ScanResult Parse(string answer)
    {
        var text = (answer ?? string.Empty).Trim('\0', ' ', '\n', '\r');
        if (text.EndsWith("OK", StringComparison.Ordinal))
        {
            return new ScanResult(ScanVerdict.Clean, Engine);
        }

        if (text.EndsWith("FOUND", StringComparison.Ordinal))
        {
            var name = text.Replace("stream:", string.Empty, StringComparison.Ordinal).Replace("FOUND", string.Empty, StringComparison.Ordinal).Trim();
            return new ScanResult(ScanVerdict.Infected, Engine, name.Length == 0 ? null : name);
        }

        return new ScanResult(ScanVerdict.Unavailable, Engine);
    }
}
