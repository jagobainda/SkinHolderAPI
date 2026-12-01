using SkinHolderAPI.Application.Stats;

namespace SkinHolderAPI.Tests.Stats;

public class ItemCategoryParserTests
{
    [Theory]
    [InlineData("★ Karambit | Doppler (Factory New)", "knife", "FN", false, false, "Karambit")]
    [InlineData("★ StatTrak™ M9 Bayonet", "knife", null, true, false, "M9 Bayonet")]
    [InlineData("★ Sport Gloves | Pandora's Box (Field-Tested)", "gloves", "FT", false, false, null)]
    [InlineData("★ Hand Wraps | Cobalt Skulls (Well-Worn)", "gloves", "WW", false, false, null)]
    [InlineData("StatTrak™ AK-47 | Redline (Battle-Scarred)", "weaponSkin", "BS", true, false, "AK-47")]
    [InlineData("Souvenir AWP | Dragon Lore (Minimal Wear)", "weaponSkin", "MW", false, true, "AWP")]
    [InlineData("Zeus x27 | Olympus", "weaponSkin", null, false, false, "Zeus x27")]
    [InlineData("Sticker | Natus Vincere (Holo) | Katowice 2014", "sticker", null, false, false, null)]
    [InlineData("CS:GO Weapon Case 3", "container", null, false, false, null)]
    [InlineData("CS:GO Graffiti Box", "container", null, false, false, null)]
    [InlineData("Paris 2023 Mirage Souvenir Package", "container", null, false, true, null)]
    [InlineData("Paris 2023 Legends Sticker Capsule", "capsule", null, false, false, null)]
    [InlineData("EMS Katowice 2014 Legends", "capsule", null, false, false, null)]
    [InlineData("DreamHack 2014 Legends (Holo/Foil)", "capsule", null, false, false, null)]
    [InlineData("ESL One Cologne 2014 Challengers", "capsule", null, false, false, null)]
    [InlineData("ESL One Katowice 2015 Legends (Holo/Foil)", "capsule", null, false, false, null)]
    [InlineData("MLG Columbus 2016 Legends (Holo/Foil)", "capsule", null, false, false, null)]
    [InlineData("Krakow 2017 Challengers (Holo/Foil)", "capsule", null, false, false, null)]
    [InlineData("Boston 2018 Returning Challengers (Holo/Foil)", "capsule", null, false, false, null)]
    [InlineData("London 2018 Minor Challengers (Holo/Foil)", "capsule", null, false, false, null)]
    [InlineData("Katowice 2019 Contenders (Holo/Foil)", "capsule", null, false, false, null)]
    [InlineData("Example Major 2017 Legends (Foil)", "capsule", null, false, false, null)]
    [InlineData("Sticker | DreamHack 2014 Legends (Holo/Foil)", "sticker", null, false, false, null)]
    [InlineData("Patch | Krakow 2017 Challengers (Holo/Foil)", "patch", null, false, false, null)]
    [InlineData("Sealed Graffiti | London 2018 Minor Challengers", "graffiti", null, false, false, null)]
    [InlineData("Sir Bloody Miami Darryl | The Professionals", "agent", null, false, false, null)]
    [InlineData("Markus Delrow | FBI HRT", "agent", null, false, false, null)]
    [InlineData("Patch | Howl", "patch", null, false, false, null)]
    [InlineData("Sealed Graffiti | GG (Wire Blue)", "graffiti", null, false, false, null)]
    [InlineData("Music Kit | Various Artists, Hotline Miami", "musicKit", null, false, false, null)]
    [InlineData("StatTrak™ Music Kit | Austin Wintory, Bachram", "musicKit", null, true, false, null)]
    [InlineData("Charm | Lil' Whiskers", "charm", null, false, false, null)]
    [InlineData("Chroma Case Key", "other", null, false, false, null)]
    [InlineData("Unknown | Skin (Factory New)", "other", null, false, false, null)]
    public void Parse_RecognizesMarketHashNames(string name, string type, string? wear, bool statTrak, bool souvenir, string? weapon)
    {
        var category = ItemCategoryParser.Parse(name);

        Assert.Equal(type, category.Type);
        Assert.Equal(wear, category.Wear);
        Assert.Equal(statTrak, category.IsStatTrak);
        Assert.Equal(souvenir, category.IsSouvenir);
        Assert.Equal(weapon, category.Weapon);
    }
}
