using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Tests.Utils;

public class SpainTimeTests
{
    [Theory]
    [InlineData(2026, 1, 15, 1)]
    [InlineData(2026, 7, 15, 2)]
    public void ToOffset_UsesSpanishOffset(int year, int month, int day, int expectedHours)
    {
        var offset = SpainTime.ToOffset(new DateTime(year, month, day, 12, 0, 0));

        Assert.Equal(TimeSpan.FromHours(expectedHours), offset.Offset);
    }
}
