using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Merchants.Implementation.Developer.Services;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Models.Developers;

namespace AllTech.Tests.Unit;

public class MerchantSecretCipherTests
{
    private static readonly byte[] Master = RandomNumberGenerator.GetBytes(32);

    [Fact]
    public void RoundTripsWithoutStoringThePlainSecret()
    {
        var cipher = new WebhookSecretCipher(Master);
        var stored = cipher.Encrypt("whsec_live_abc123");

        Assert.StartsWith("v2:", stored);
        Assert.DoesNotContain("whsec_live_abc123", stored);
        Assert.Equal("whsec_live_abc123", cipher.Decrypt(stored));
    }

    [Fact]
    public void TamperedValuesAndOtherKeysDoNotDecrypt()
    {
        var stored = new WebhookSecretCipher(Master).Encrypt("whsec_live_abc123");
        var bytes = Convert.FromBase64String(stored[3..]);
        bytes[14] ^= 0xFF;

        Assert.Null(new WebhookSecretCipher(Master).Decrypt("v2:" + Convert.ToBase64String(bytes)));
        Assert.Null(new WebhookSecretCipher(RandomNumberGenerator.GetBytes(32)).Decrypt(stored));
        // Each kind of secret has its own subkey: an API-key value can't be read as a webhook secret.
        Assert.Null(new WebhookSecretCipher(Master).Decrypt(new ApiKeySecretCipher(Master).Encrypt("sk_live_x")));
    }

    [Fact]
    public void ValuesWrittenByTheOldCodeStillDecrypt()
    {
        var webhook = new WebhookSecretCipher(Master);
        var apiKey = new ApiKeySecretCipher(Master);

        Assert.Equal("whsec_live_old", webhook.Decrypt(webhook.EncryptLegacyForTests("whsec_live_old")));
        Assert.Equal("sk_live_old", apiKey.Decrypt(apiKey.EncryptLegacyForTests("sk_live_old")));
    }

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IConfiguration Config(params (string Key, string Value)[] values)
        => new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    [Fact]
    public void ProductionRequiresAConfiguredKey()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MerchantSecretCipher.ResolveMasterKey(
            Config(("Jwt:TokenSecret", "some-secret-that-is-long-enough-123456")), new Env(Environments.Production), NullLogger.Instance));
        Assert.Contains(MerchantSecretCipher.ConfigKey, ex.Message);
    }

    [Fact]
    public void ConfiguredKeyIsUsedAndValidated()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        Assert.Equal(key, MerchantSecretCipher.ResolveMasterKey(
            Config((MerchantSecretCipher.ConfigKey, Convert.ToBase64String(key))), new Env(Environments.Production), NullLogger.Instance));

        Assert.Throws<InvalidOperationException>(() => MerchantSecretCipher.ResolveMasterKey(
            Config((MerchantSecretCipher.ConfigKey, "too-short")), new Env(Environments.Production), NullLogger.Instance));
    }

    [Fact]
    public void OutsideProductionAKeyIsDerivedFromTheJwtSecret()
    {
        var key = MerchantSecretCipher.ResolveMasterKey(
            Config(("Jwt:TokenSecret", "some-secret-that-is-long-enough-123456")), new Env("Staging"), NullLogger.Instance);
        Assert.Equal(32, key.Length);
    }
}

public class MerchantSecretReencryptionTests
{
    [Fact]
    public async Task LegacyWebhookSecretsAreReencryptedAndApiSecretsAreDropped()
    {
        var master = RandomNumberGenerator.GetBytes(32);
        var webhookCipher = new WebhookSecretCipher(master);
        var apiKeyCipher = new ApiKeySecretCipher(master);
        var dbName = Guid.NewGuid().ToString();

        var services = new ServiceCollection()
            .AddDbContext<MerchantDbContext>(o => o.UseInMemoryDatabase(dbName))
            .BuildServiceProvider();

        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MerchantDbContext>();
            db.WebhookEndpoints.Add(new WebhookEndpoint { Url = "https://shop.test/a", SecretHash = $"hash1|{webhookCipher.EncryptLegacyForTests("whsec_live_1")}" });
            db.WebhookEndpoints.Add(new WebhookEndpoint { Url = "https://shop.test/b", SecretHash = $"hash2|{webhookCipher.Encrypt("whsec_live_2")}" });
            db.WebhookEndpoints.Add(new WebhookEndpoint { Url = "https://shop.test/c", SecretHash = "REVOKED" });
            db.ApiKeys.Add(new ApiKey { KeyLabel = $"pk_live_1|{apiKeyCipher.EncryptLegacyForTests("sk_live_1")}|Live API Key" });
            await db.SaveChangesAsync();
        }

        var job = new MerchantSecretReencryption(services.GetRequiredService<IServiceScopeFactory>(), webhookCipher, apiKeyCipher,
            NullLogger<MerchantSecretReencryption>.Instance);

        Assert.Equal((1, 1), await job.RunAsync());
        Assert.Equal((0, 0), await job.RunAsync()); // nothing left to convert

        using var check = services.CreateScope();
        var after = check.ServiceProvider.GetRequiredService<MerchantDbContext>();
        var a = await after.WebhookEndpoints.SingleAsync(e => e.Url == "https://shop.test/a");
        Assert.StartsWith("hash1|v2:", a.SecretHash);
        Assert.Equal("whsec_live_1", webhookCipher.Decrypt(a.SecretHash.Split('|')[1]));
        Assert.Equal("REVOKED", (await after.WebhookEndpoints.SingleAsync(e => e.Url == "https://shop.test/c")).SecretHash);

        var key = await after.ApiKeys.SingleAsync();
        var parts = key.KeyLabel.Split('|');
        Assert.Equal("pk_live_1", parts[0]);
        Assert.Equal("Live API Key", parts[2]);
        // The secret itself is gone; only a hint for display is left (the hash in KeyHash still authenticates).
        Assert.Equal("last4:ve_1", parts[1]);
        Assert.Null(apiKeyCipher.Decrypt(parts[1]));
    }
}
