using Library.Api.Security;
using Xunit;

namespace Library.Tests;

public sealed class PasswordHasherTests
{
    [Fact]
    public void Hash_ThenVerify_AcceptsOriginalPassword()
    {
        var (hash, salt) = PasswordHasher.Hash("reader123");

        Assert.True(PasswordHasher.Verify("reader123", hash, salt));
    }

    [Fact]
    public void Verify_RejectsWrongPassword()
    {
        var (hash, salt) = PasswordHasher.Hash("reader123");

        Assert.False(PasswordHasher.Verify("reader124", hash, salt));
    }

    [Fact]
    public void Hash_UsesRandomSalt()
    {
        var first = PasswordHasher.Hash("same-password");
        var second = PasswordHasher.Hash("same-password");

        Assert.NotEqual(first.Salt, second.Salt);
        Assert.NotEqual(first.Hash, second.Hash);
    }
}
