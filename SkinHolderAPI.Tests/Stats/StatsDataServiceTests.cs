using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.DataService.Stats;

namespace SkinHolderAPI.Tests.Stats;

public class StatsDataServiceTests
{
    [Fact]
    public async Task Queries_ResolveBoundedSnapshotsAndAggregatePricesWithDeterministicTies()
    {
        var connectionString = Environment.GetEnvironmentVariable("SKINHOLDER_TEST_MYSQL");
        if (string.IsNullOrWhiteSpace(connectionString))
            Assert.Skip("Set SKINHOLDER_TEST_MYSQL to a local MySQL test server to run this test.");

        var settings = new MySqlConnectionStringBuilder(connectionString) { Pooling = false };
        Assert.True(settings.Server is "127.0.0.1" or "localhost" or "::1", "Use a local MySQL test server.");
        Assert.True(string.IsNullOrEmpty(settings.Database), "Supply a server connection without a database.");
        var cancellationToken = TestContext.Current.CancellationToken;

        var database = $"sh_stats_test_{Guid.NewGuid():N}";
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(cancellationToken);
        using var create = new MySqlCommand($"CREATE DATABASE `{database}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci", admin);
        await create.ExecuteNonQueryAsync(cancellationToken);
        try
        {
            settings.Database = database;
            var options = new DbContextOptionsBuilder<SkinHolderDbContext>().UseMySQL(settings.ConnectionString).Options;
            await using var context = new SkinHolderDbContext(options);
            await context.Database.EnsureCreatedAsync(cancellationToken);
            var indexes = await context.Database.SqlQuery<string>(
                $"SELECT DISTINCT index_name AS Value FROM information_schema.statistics WHERE table_schema = {database}")
                .ToListAsync(cancellationToken);
            Assert.Contains("ix_registros_userid_fechahora_registroid", indexes);
            Assert.Contains("ix_useritems_userid_itemid", indexes);
            Assert.Contains("ix_itemprecio_registroid_useritemid", indexes);
            Assert.Contains("ix_itemprecio_useritemid_registroid", indexes);

            await SeedAsync(context, cancellationToken);

            var service = new StatsDataService(context);
            var bounds = (new DateOnly(2024, 2, 1), new DateOnly(2024, 2, 15));
            var latest = await service.GetLatestRegistroAsync(1, bounds, cancellationToken);
            Assert.NotNull(latest);
            Assert.Equal(15, latest.Id);
            Assert.Equal(14, (await service.GetPreviousRegistroAsync(1, latest, bounds, cancellationToken))?.Id);
            Assert.Equal(13, (await service.GetLatestAtOrBeforeAsync(1, bounds, latest.Date.AddDays(-7), cancellationToken))?.Id);
            Assert.Null(await service.GetLatestAtOrBeforeAsync(1, bounds, latest.Date.AddDays(-30), cancellationToken));
            Assert.Equal(new DateTime(2024, 1, 31, 23, 59, 59), await service.GetFirstRegistroDateAsync(1, cancellationToken));
            Assert.Null(await service.GetFirstRegistroDateAsync(3, cancellationToken));

            var firstPage = await service.GetRegistrosPageAsync(1, bounds, 1, 2, cancellationToken);
            Assert.Equal(5, firstPage.TotalCount);
            Assert.Equal([15L, 14L], firstPage.Rows.Select(row => row.Id));
            Assert.Equal(13L, firstPage.Previous?.Id);

            var lastPage = await service.GetRegistrosPageAsync(1, bounds, 3, 2, cancellationToken);
            Assert.Equal(5, lastPage.TotalCount);
            Assert.Equal([11L], lastPage.Rows.Select(row => row.Id));
            Assert.Equal(10L, lastPage.Previous?.Id);

            var beyondLastPage = await service.GetRegistrosPageAsync(1, bounds, 4, 2, cancellationToken);
            Assert.Equal(5, beyondLastPage.TotalCount);
            Assert.Empty(beyondLastPage.Rows);
            Assert.Null(beyondLastPage.Previous);

            Assert.Equal(new HoldingsTotals(3, 5, 50m), await service.GetHoldingsTotalsAsync(1, cancellationToken));
            Assert.Equal(new HoldingsTotals(1, 1, 10m), await service.GetHoldingsTotalsAsync(2, cancellationToken));
            Assert.Equal(new HoldingsTotals(0, 0, 0m), await service.GetHoldingsTotalsAsync(3, cancellationToken));
            Assert.Empty(await service.GetSessionActivityAsync(1, (new DateOnly(1900, 1, 1), new DateOnly(1900, 1, 2)), cancellationToken));

            var snapshotPrices = await service.GetPricesAsync(1, default, [13, 15], [1], cancellationToken);
            Assert.Equal([103L, 104L, 106L], snapshotPrices.Select(row => row.Id).Order());

            var extremes = await service.GetPriceExtremesAsync(1, bounds, [1, 3], ["steam", "gamerpay", "csfloat"], cancellationToken);
            Assert.Equal(3, extremes.Count);
            Assert.All(extremes, row => Assert.Equal(1, row.ItemId));
            AssertExtremes(extremes.Single(row => row.Market == "steam"), 18m, 12, 8m, 11);
            AssertExtremes(extremes.Single(row => row.Market == "gamerpay"), 30m, 12, 10m, 13);
            AssertExtremes(extremes.Single(row => row.Market == "csfloat"), 50m, 15, 20m, 12);
            Assert.Equal(new DateTime(2024, 2, 8, 12, 0, 0), extremes.Single(row => row.Market == "steam").MaximumDate);
            Assert.Equal(new DateTime(2024, 2, 1, 8, 0, 0), extremes.Single(row => row.Market == "steam").MinimumDate);

            var allDates = await service.GetPriceExtremesAsync(1, default, [1], ["steam"], cancellationToken);
            AssertExtremes(Assert.Single(allDates), 1000m, 16, 8m, 11);
            var otherUser = await service.GetPriceExtremesAsync(2, (null, bounds.Item2), [1], ["steam"], cancellationToken);
            AssertExtremes(Assert.Single(otherUser), 123m, 20, 123m, 20);
        }
        finally
        {
            using var drop = new MySqlCommand($"DROP DATABASE IF EXISTS `{database}`", admin);
            await drop.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static void AssertExtremes(PriceExtremesRow row, decimal maximum, long maximumId, decimal minimum, long minimumId)
    {
        Assert.Equal((maximum, maximumId), (row.MaximumPrice, row.MaximumRegistroId));
        Assert.Equal((minimum, minimumId), (row.MinimumPrice, row.MinimumRegistroId));
    }

    private static Task SeedAsync(SkinHolderDbContext context, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlRawAsync("""
            INSERT INTO users (userid, username, passwordhash, isactive, isbanned)
            VALUES (1, 'stats-one', 'fixture', 1, 0), (2, 'stats-two', 'fixture', 1, 0);
            INSERT INTO items (itemid, nombre, hashnamesteam, gamerpaynombre)
            VALUES (1, 'One', 'One', 'One'), (2, 'Two', 'Two', 'Two'), (3, 'Three', 'Three', 'Three');
            INSERT INTO useritems (useritemid, userid, itemid, cantidad, preciomediocompra)
            VALUES (101, 1, 1, 1, 10), (102, 1, 1, 2, 10), (103, 1, 2, 1, 10), (104, 1, 3, 1, 10), (201, 2, 1, 1, 10), (202, 2, 2, 0, 50);
            INSERT INTO registros (registroid, userid, fechahora, totalsteam, totalgamerpay, totalcsfloat) VALUES
            (10, 1, '2024-01-31 23:59:59', 100, 100, 100),
            (11, 1, '2024-02-01 08:00:00', 100, 100, 100),
            (12, 1, '2024-02-08 12:00:00', 100, 100, 100),
            (13, 1, '2024-02-08 12:00:00', 100, 100, 100),
            (14, 1, '2024-02-15 12:00:00', 100, 100, 100),
            (15, 1, '2024-02-15 12:00:00', 100, 100, 100),
            (16, 1, '2024-02-16 00:00:00', 100, 100, 100),
            (20, 2, '2024-02-10 10:00:00', 100, 100, 100),
            (21, 2, '2018-01-01 00:00:00', 100, 100, 100);
            INSERT INTO itemprecio (itemprecioid, registroid, useritemid, preciosteam, preciogamerpay, preciocsfloat) VALUES
            (100, 10, 101, 999, 999, 999), (101, 11, 101, 8, 0, 40), (102, 12, 101, 18, 30, 20),
            (103, 13, 101, 500, 700, 600), (104, 13, 102, 18, 10, 0), (105, 14, 101, 0, 30, 20),
            (106, 15, 101, 8, 0, 50), (107, 16, 101, 1000, 1000, 1000), (108, 20, 101, 900, 900, 900),
            (109, 15, 201, 800, 800, 800), (110, 20, 201, 123, 123, 123), (111, 15, 103, 7, 0, 0), (112, 12, 104, 0, 0, 0);
            """, cancellationToken);
}
