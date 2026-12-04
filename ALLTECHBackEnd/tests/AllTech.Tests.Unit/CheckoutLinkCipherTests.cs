using System.Security.Cryptography;
using AllTech.Payments.Implementation.Security;

namespace AllTech.Tests.Unit;

// Changes process-wide environment variables: must not run alongside other tests.
[Collection(ProcessEnvironmentCollection.Name)]
public class CheckoutLinkCipherTests
{
    private static readonly string TestKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static T WithKey<T>(string? key, Func<T> action)
    {
        var previous = Environment.GetEnvironmentVariable(CheckoutLinkCipher.KeyEnvironmentVariable);
        Environment.SetEnvironmentVariable(CheckoutLinkCipher.KeyEnvironmentVariable, key);
        try
        {
            return action();
        }
        finally
        {
            Environment.SetEnvironmentVariable(CheckoutLinkCipher.KeyEnvironmentVariable, previous);
        }
    }

    [Fact]
    public void Token_Round_Trips_To_The_Intent_Id()
    {
        var id = Guid.NewGuid();
        WithKey(TestKey, () =>
        {
            var token = CheckoutLinkCipher.Encrypt(id);
            Assert.Equal(id, CheckoutLinkCipher.TryDecrypt(token));
            return token;
        });
    }

    [Fact]
    public void Token_Does_Not_Contain_The_Raw_Intent_Id()
    {
        var id = Guid.NewGuid();
        var token = WithKey(TestKey, () => CheckoutLinkCipher.Encrypt(id));
        Assert.DoesNotContain(id.ToString("N"), token);
        Assert.DoesNotContain(id.ToString(), token);
    }

    [Fact]
    public void Each_Token_Is_Different_For_The_Same_Intent()
    {
        var id = Guid.NewGuid();
        WithKey(TestKey, () =>
        {
            Assert.NotEqual(CheckoutLinkCipher.Encrypt(id), CheckoutLinkCipher.Encrypt(id));
            return 0;
        });
    }

    [Fact]
    public void Tampered_Token_Does_Not_Decrypt()
    {
        var token = WithKey(TestKey, () => CheckoutLinkCipher.Encrypt(Guid.NewGuid()));
        var flipped = token[..^2] + (token[^2] == 'A' ? "B" : "A") + token[^1];
        WithKey(TestKey, () =>
        {
            Assert.Null(CheckoutLinkCipher.TryDecrypt(flipped));
            return 0;
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e")]
    public void Garbage_Input_Returns_Null(string value)
    {
        WithKey(TestKey, () =>
        {
            Assert.Null(CheckoutLinkCipher.TryDecrypt(value));
            return 0;
        });
    }

    [Fact]
    public void Token_From_Another_Key_Does_Not_Decrypt()
    {
        var otherKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var token = WithKey(otherKey, () => CheckoutLinkCipher.Encrypt(Guid.NewGuid()));
        WithKey(TestKey, () =>
        {
            Assert.Null(CheckoutLinkCipher.TryDecrypt(token));
            return 0;
        });
    }

    [Fact]
    public void Issuing_A_Token_Fails_Closed_When_The_Key_Is_Missing()
    {
        WithKey(null, () =>
        {
            Assert.Throws<InvalidOperationException>(() => CheckoutLinkCipher.Encrypt(Guid.NewGuid()));
            return 0;
        });
    }
}
