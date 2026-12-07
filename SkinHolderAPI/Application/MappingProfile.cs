using Mapster;
using SkinHolderAPI.DTOs.Registros;
using SkinHolderAPI.DTOs.UserItemsDto;
using SkinHolderAPI.Models;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application;

public class MappingProfile : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<Useritem, UserItemDto>()
            .NameMatchingStrategy(NameMatchingStrategy.IgnoreCase)
            .Map(dest => dest.MarketHashName, src => src.Item.Markethashname);

        config.NewConfig<Registro, RegistroDto>()
            .NameMatchingStrategy(NameMatchingStrategy.IgnoreCase)
            .Map(dest => dest.FechaHora, src => SpainTime.ToOffset(src.Fechahora));

        config.NewConfig<Itemprecio, RegistroPrecioDto>()
            .NameMatchingStrategy(NameMatchingStrategy.IgnoreCase)
            .Map(dest => dest.MarketHashName, src => src.Item.Markethashname);
    }
}
