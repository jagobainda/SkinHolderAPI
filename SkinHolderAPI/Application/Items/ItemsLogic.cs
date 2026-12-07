using SkinHolderAPI.DataService.Items;
using SkinHolderAPI.DTOs.Items;

namespace SkinHolderAPI.Application.Items;

public interface IItemsLogic
{
    public Task<List<ItemDto>> GetItemsAsync(CancellationToken cancellationToken = default);
}

public class ItemsLogic(IItemsDataService itemsDataService) : IItemsLogic
{
    public Task<List<ItemDto>> GetItemsAsync(CancellationToken cancellationToken = default) =>
        itemsDataService.GetItemsAsync(cancellationToken);
}
