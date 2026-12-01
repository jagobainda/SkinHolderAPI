using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SkinHolderAPI.Models;
using System.Security.Cryptography;
using System.Text;

namespace SkinHolderAPI.Application.Auth;

public class PasswordLogic
{
    private const string WrappedPrefix = "w1$";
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
        if (user is null)
        {
            _hasher.VerifyHashedPassword(_dummyUser, _dummyHash, password);
            return PasswordVerificationResult.Failed;
        }

        var storedHash = user.Passwordhash;
        if (IsLegacy(storedHash))
        {
            var candidate = LegacyHash(password);
            return CryptographicOperations.FixedTimeEquals(candidate, Convert.FromHexString(storedHash))
                ? PasswordVerificationResult.SuccessRehashNeeded
                : PasswordVerificationResult.Failed;
        }

        try
        {
            if (!storedHash.StartsWith(WrappedPrefix, StringComparison.Ordinal))
                return _hasher.VerifyHashedPassword(user, storedHash, password);

            var legacyHash = Convert.ToHexString(LegacyHash(password));
            return _hasher.VerifyHashedPassword(user, storedHash[WrappedPrefix.Length..], legacyHash) ==
                PasswordVerificationResult.Failed
                ? PasswordVerificationResult.Failed
                : PasswordVerificationResult.SuccessRehashNeeded;
        }
        catch (FormatException)
        {
            return PasswordVerificationResult.Failed;
        }
    }

    public string? WrapLegacy(User user) =>
        IsLegacy(user.Passwordhash) ? WrappedPrefix + Hash(user, user.Passwordhash) : null;

    private static bool IsLegacy(string hash) =>
        hash.Length == 128 && hash.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    private static byte[] LegacyHash(string password) => SHA512.HashData(Encoding.UTF8.GetBytes(password));
}
