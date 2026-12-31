using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Platform.IntegrationTests;

/// <summary>
/// p10 m4 (T5-6): with <c>DataProtection:KeysPath</c> set, the API keeps its key ring in that folder, so data protected
/// before a restart can still be read after it (two separate hosts = two "starts" of the API).
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class DataProtectionKeysTests(ApiFactory factory)
{
    [Fact]
    public async Task Protected_data_survives_a_restart_when_the_key_folder_is_set()
    {
        var folder = Path.Combine(Path.GetTempPath(), "dsr-dp-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string protectedText;
            string[] keysAfterFirstStart;
            await using (var first = factory.WithWebHostBuilder(b => b.UseSetting("DataProtection:KeysPath", folder)))
            {
                protectedText = first.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("t5-6").Protect("still readable");
                keysAfterFirstStart = Directory.GetFiles(folder, "key-*.xml").Select(Path.GetFileName).ToArray()!;
            }

            Assert.Single(keysAfterFirstStart);

            await using (var second = factory.WithWebHostBuilder(b => b.UseSetting("DataProtection:KeysPath", folder)))
            {
                var text = second.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("t5-6").Unprotect(protectedText);
                Assert.Equal("still readable", text);
            }

            Assert.Equal(keysAfterFirstStart, Directory.GetFiles(folder, "key-*.xml").Select(Path.GetFileName).ToArray());
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
