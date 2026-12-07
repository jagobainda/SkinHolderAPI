using MapsterMapper;
using SkinHolderAPI.Application.Shared;
using SkinHolderAPI.DataService.UserItems;
using SkinHolderAPI.DTOs.UserItemsDto;
using SkinHolderAPI.Models;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.UserItems;

public interface IUserItemsLogic
{
    public Task<List<UserItemDto>> GetUserItemsAsync(int userId, CancellationToken cancellationToken);
    public Task<(UserItemDto? UserItem, ApiError? Error)> CreateUserItemAsync(int userId, CreateUserItemRequest request, CancellationToken cancellationToken);
    public Task<UserItemDto?> UpdateUserItemAsync(int userId, long userItemId, UpdateUserItemRequest request, CancellationToken cancellationToken);
    public Task<bool> DeleteUserItemAsync(int userId, long userItemId, CancellationToken cancellationToken);
}

public class UserItemsLogic(IUserItemsDataService userItemsDataService, IMapper mapper, IConfiguration config, ILogger<UserItemsLogic> logger) : BaseLogic(mapper, config, logger), IUserItemsLogic
{
    public async Task<List<UserItemDto>> GetUserItemsAsync(int userId, CancellationToken cancellationToken) =>
        _mapper.Map<List<UserItemDto>>(await userItemsDataService.GetUserItemsAsync(userId, cancellationToken));

    public async Task<(UserItemDto? UserItem, ApiError? Error)> CreateUserItemAsync(int userId, CreateUserItemRequest request, CancellationToken cancellationToken)
    {
        if (!await userItemsDataService.ItemExistsAsync(request.ItemId, cancellationToken)) return (null, ApiErrors.ItemNotFound);

        var userItem = new Useritem
        {
            Userid = userId,
            Itemid = request.ItemId,
            Cantidad = request.Cantidad,
            Preciomediocompra = request.PrecioMedioCompra
        };

        if (!await userItemsDataService.CreateUserItemAsync(userItem, cancellationToken)) return (null, ApiErrors.UserItemDuplicate);

        return (await GetUserItemAsync(userId, userItem.Useritemid, cancellationToken), null);
    }

    public async Task<UserItemDto?> UpdateUserItemAsync(int userId, long userItemId, UpdateUserItemRequest request, CancellationToken cancellationToken)
    {
        await userItemsDataService.UpdateUserItemAsync(userId, userItemId, request.Cantidad, request.PrecioMedioCompra, cancellationToken);
        return await GetUserItemAsync(userId, userItemId, cancellationToken);
    }

    public Task<bool> DeleteUserItemAsync(int userId, long userItemId, CancellationToken cancellationToken) =>
        userItemsDataService.DeleteUserItemAsync(userId, userItemId, cancellationToken);

    private async Task<UserItemDto?> GetUserItemAsync(int userId, long userItemId, CancellationToken cancellationToken) =>
        await userItemsDataService.GetUserItemAsync(userId, userItemId, cancellationToken) is { } userItem ? _mapper.Map<UserItemDto>(userItem) : null;
}
