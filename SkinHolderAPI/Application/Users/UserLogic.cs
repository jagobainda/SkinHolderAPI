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
    public Task<AuthError?> ChangePasswordAsync(int userId, Guid sessionId, string? client, string ipAddress, ChangePasswordDto dto,
        CancellationToken cancellationToken);
    public Task<AuthError?> DeleteAccountAsync(int userId, DeleteAccountDto dto, CancellationToken cancellationToken);
}

public class UserLogic(IUserDataService users, PasswordLogic passwords, LoginLockoutLogic lockouts, SessionCache sessionCache,
    TurnstileLogic turnstile, TimeProvider clock) : IUserLogic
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

    public async Task<AuthError?> ChangePasswordAsync(int userId, Guid sessionId, string? client, string ipAddress, ChangePasswordDto dto,
        CancellationToken cancellationToken)
    {
        if (client is not ("desktop" or "android"))
        {
            var error = await turnstile.VerifyAsync(dto.TurnstileToken, TurnstileActions.ChangePassword, ipAddress, cancellationToken);
            if (error is not null) return error;
        }

        return await WithCurrentPasswordAsync(userId, dto.CurrentPassword, (user, key) =>
            users.TryChangePasswordAsync(user, passwords.Hash(user, dto.NewPassword), sessionId, clock.UtcNow(), key, cancellationToken),
            cancellationToken);
    }

    public Task<AuthError?> DeleteAccountAsync(int userId, DeleteAccountDto dto, CancellationToken cancellationToken) =>
        WithCurrentPasswordAsync(userId, dto.CurrentPassword, (user, key) => users.TryDeleteAccountAsync(user, key, cancellationToken),
            cancellationToken);

    private async Task<AuthError?> WithCurrentPasswordAsync(int userId, string password, Func<User, string, Task<bool>> update,
        CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null) return AuthErrors.InvalidCurrentPassword;

        var key = LoginLockoutLogic.Key(user.Username);
        var lockoutError = await lockouts.GetErrorAsync(key, cancellationToken);
        if (lockoutError is not null) return lockoutError;

        if (passwords.Verify(user, password) != PasswordVerificationResult.Failed)
        {
            try
            {
                if (await update(user, key)) return null;
            }
            finally
            {
                sessionCache.Invalidate(userId);
            }
        }

        await lockouts.RecordFailureAsync(key, cancellationToken);
        return AuthErrors.InvalidCurrentPassword;
    }
}
