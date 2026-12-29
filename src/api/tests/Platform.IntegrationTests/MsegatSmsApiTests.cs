using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Platform.Modules.Notifications.Senders;
using Platform.SharedKernel;

namespace Platform.IntegrationTests;

/// <summary>p9 M2 t1: with Senders:Sms:Provider=Msegat the OTP request goes out through the Msegat sender (stubbed HTTP handler, no network).</summary>
[Collection(ApiCollection.Name)]
public sealed class MsegatSmsApiTests(ApiFactory factory)
{
    private sealed class Stub : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Bodies) Bodies.Add(request.RequestUri!.AbsolutePath + " " + (request.Content is null ? "" : request.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult()));
            await Task.CompletedTask;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"code\":\"1\",\"message\":\"Success\"}", Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task Otp_request_sends_exactly_one_Msegat_request_with_the_right_number()
    {
        var stub = new Stub();
        await using var restore = await PlatformSettingsDb.SetAsync(factory, "sms_provider = 'Msegat', sms_sender_name = 'it-sender'");   // p11: the sender name comes from the database
        using var msegat = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Senders:Sms:Provider", "Msegat");
            b.UseSetting("Senders:Sms:Msegat:UserName", "it-user");
            b.UseSetting("Senders:Sms:Msegat:ApiKey", "it-key");
            b.UseSetting("Senders:Sms:Msegat:Sender", "it-sender");
            // ApiFactory swaps in a capturing sender; put the real typed client back, with a stubbed handler.
            b.ConfigureServices(services => services.AddHttpClient<ISmsSender, MsegatSmsSender>()
                .ConfigurePrimaryHttpMessageHandler(() => stub));
        });

        var mobile = "+9665" + RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
        using var client = msegat.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/otp/request", new { mobile });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var sent = Assert.Single(stub.Bodies);
        Assert.StartsWith("/gw/sendsms.php ", sent);
        using var doc = JsonDocument.Parse(sent[(sent.IndexOf(' ') + 1)..]);
        Assert.Equal(mobile[1..], doc.RootElement.GetProperty("numbers").GetString());
        Assert.Equal("it-sender", doc.RootElement.GetProperty("userSender").GetString());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("msg").GetString()));
    }
}
