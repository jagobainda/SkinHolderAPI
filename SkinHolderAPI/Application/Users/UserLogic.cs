using Microsoft.AspNetCore.Identity;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DataService.Users;
using SkinHolderAPI.DTOs.Users;
using SkinHolderAPI.Models;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.Users;

public interface IUserLogic
{
    public Task<UserInfoDto?> GetUserInfoAsync(int userId, CancellationToken cancellationToken);
    public Task<AuthError?> ChangePasswordAsync(int userId, Guid sessionId, ChangePasswordDto dto, CancellationToken cancellationToken);
    public Task<AuthError?> DeleteAccountAsync(int userId, DeleteAccountDto dto, CancellationToken cancellationToken);
}

public class UserLogic(IUserDataService users, PasswordLogic passwords, SessionCache sessionCache, TimeProvider clock) : IUserLogic
{
    public async Task<UserInfoDto?> GetUserInfoAsync(int userId, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        return user is null ? null : new UserInfoDto
        {
            UserId = user.Userid,
            Username = user.Username,
            CreatedAt = user.Createdat
        };
    }

    public async Task<AuthError?> ChangePasswordAsync(int userId, Guid sessionId, ChangePasswordDto dto, CancellationToken cancellationToken)
    {
        var user = await VerifyPasswordAsync(userId, dto.CurrentPassword, cancellationToken);
        if (user is null) return AuthErrors.InvalidCurrentPassword;

        try
        {
            var newHash = passwords.Hash(user, dto.NewPassword);
            return await users.TryChangePasswordAsync(user, newHash, sessionId, clock.UtcNow(), cancellationToken)
                ? null
                : AuthErrors.InvalidCurrentPassword;
        }
        finally
        {
            sessionCache.Invalidate(userId);
        }
    }

    public async Task<AuthError?> DeleteAccountAsync(int userId, DeleteAccountDto dto, CancellationToken cancellationToken)
    {
        var user = await VerifyPasswordAsync(userId, dto.CurrentPassword, cancellationToken);
        if (user is null) return AuthErrors.InvalidCurrentPassword;

        try
        {
            return await users.TryDeleteAccountAsync(user, cancellationToken) ? null : AuthErrors.InvalidCurrentPassword;
        }
        finally
        {
            sessionCache.Invalidate(userId);
        }
    }

    private async Task<User?> VerifyPasswordAsync(int userId, string password, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        return passwords.Verify(user, password) == PasswordVerificationResult.Failed ? null : user;
    }
}
