using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.Models;
using System.Security.Cryptography;
using System.Text;

namespace SkinHolderAPI.Tests.Auth;

public class PasswordLogicTests
{
    private const string Password = "una contraseña de prueba";
    private static readonly PasswordLogic Passwords = new();

    [Fact]
    public void Verify_DirectHashAcceptsOnlyTheOriginalPassword()
    {
        var user = new User();
        user.Passwordhash = Passwords.Hash(user, Password);

        Assert.Equal(84, user.Passwordhash.Length);
        Assert.Equal(PasswordVerificationResult.Success, Passwords.Verify(user, Password));
        Assert.Equal(PasswordVerificationResult.Failed, Passwords.Verify(user, Password + " "));
    }

    [Fact]
    public void Verify_WrappedLegacyHashNeedsDirectReplacement()
    {
        var user = new User { Passwordhash = LegacyHash(Password) };

        var wrapped = Passwords.WrapLegacy(user);
        Assert.NotNull(wrapped);
        user.Passwordhash = wrapped;

        Assert.Equal("w1$", wrapped[..3]);
        Assert.Equal(87, wrapped.Length);
        Assert.Null(Passwords.WrapLegacy(user));
        Assert.Equal(PasswordVerificationResult.Failed, Passwords.Verify(user, "incorrecta"));
        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, Passwords.Verify(user, Password));
    }

    [Fact]
    public void Verify_UnwrappedLegacyHashNeedsReplacement()
    {
        var user = new User { Passwordhash = LegacyHash(Password) };

        Assert.Equal(PasswordVerificationResult.Failed, Passwords.Verify(user, "incorrecta"));
        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, Passwords.Verify(user, Password));

        user.Passwordhash = Passwords.Hash(user, Password);
        Assert.Equal(PasswordVerificationResult.Success, Passwords.Verify(user, Password));
    }

    [Fact]
    public void Verify_AnEarlierIterationCountNeedsReplacement()
    {
        var user = new User();
        var oldHasher = new PasswordHasher<User>(Options.Create(new PasswordHasherOptions { IterationCount = 100_000 }));
        user.Passwordhash = oldHasher.HashPassword(user, Password);

        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, Passwords.Verify(user, Password));
    }

    [Fact]
    public void Verify_UnknownUserFails() => Assert.Equal(PasswordVerificationResult.Failed, Passwords.Verify(null, Password));

    private static string LegacyHash(string password) => Convert.ToHexString(SHA512.HashData(Encoding.UTF8.GetBytes(password)));
}
