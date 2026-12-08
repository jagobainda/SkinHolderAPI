using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DataService.Users;
using SkinHolderAPI.Models;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.Users;

public interface IUserAdminLogic
{
    public Task<User?> CreateAsync(string username, string password, CancellationToken cancellationToken);
    public Task<User?> ResetPasswordAsync(string username, string password, CancellationToken cancellationToken);
}

public class UserAdminLogic(IUserDataService users, PasswordLogic passwords, TimeProvider clock) : IUserAdminLogic
{
    public async Task<User?> CreateAsync(string username, string password, CancellationToken cancellationToken)
    {
        var user = new User { Username = username, Isactive = true, Isbanned = false, Createdat = SpainTime.Now };
        user.Passwordhash = passwords.Hash(user, password);
        return await users.TryCreateAsync(user, cancellationToken) ? user : null;
    }

    public async Task<User?> ResetPasswordAsync(string username, string password, CancellationToken cancellationToken)
    {
        var user = await users.GetByUsernameAsync(username, cancellationToken);
        return user is not null && await users.TryResetPasswordAsync(user.Userid, passwords.Hash(user, password), clock.UtcNow(),
            LoginLockoutLogic.Key(user.Username), cancellationToken)
            ? user
            : null;
    }
}
