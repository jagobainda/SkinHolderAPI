using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.Models;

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
    public void Verify_InvalidBase64Fails()
    {
        var user = new User { Passwordhash = "invalid!" };

        Assert.Equal(PasswordVerificationResult.Failed, Passwords.Verify(user, Password));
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
}
