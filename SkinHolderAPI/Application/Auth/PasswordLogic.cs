using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SkinHolderAPI.Models;
using System.Security.Cryptography;

namespace SkinHolderAPI.Application.Auth;

public class PasswordLogic
{
    private readonly PasswordHasher<User> _hasher = new(Options.Create(new PasswordHasherOptions
    {
        CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
        IterationCount = 220_000
    }));
    private readonly User _dummyUser = new();
    private readonly string _dummyHash;

    public PasswordLogic() => _dummyHash = Hash(_dummyUser, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

    public string Hash(User user, string password) => _hasher.HashPassword(user, password);

    public PasswordVerificationResult Verify(User? user, string password)
    {
        if (user is not null)
        {
            try
            {
                var result = _hasher.VerifyHashedPassword(user, user.Passwordhash, password);
                if (result != PasswordVerificationResult.Failed || user.Passwordhash.Length == _dummyHash.Length)
                    return result;
            }
            catch (FormatException)
            {
                return VerifyDummy(password);
            }
        }

        return VerifyDummy(password);
    }

    private PasswordVerificationResult VerifyDummy(string password)
    {
        _hasher.VerifyHashedPassword(_dummyUser, _dummyHash, password);
        return PasswordVerificationResult.Failed;
    }
}
