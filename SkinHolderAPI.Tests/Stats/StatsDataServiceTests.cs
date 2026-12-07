using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.DataService.Stats;

namespace SkinHolderAPI.Tests.Stats;

public class StatsDataServiceTests
{
    [Fact]
    public async Task Queries_ResolveOwnedSnapshotsAndReadStoredQuantitiesAndCosts()
    {
        var connectionString = Environment.GetEnvironmentVariable("SKINHOLDER_TEST_MYSQL");
        if (string.IsNullOrWhiteSpace(connectionString))
            Assert.Skip("Set SKINHOLDER_TEST_MYSQL to a local MySQL test server to run this test.");

        var settings = new MySqlConnectionStringBuilder(connectionString) { SslMode = MySqlSslMode.Disabled };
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
            Assert.Contains("ux_useritems_userid_itemid", indexes);
            Assert.Contains("ux_itemprecio_registroid_itemid", indexes);
            Assert.Contains("ix_itemprecio_itemid_registroid", indexes);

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

            Assert.Equal(40m, await service.GetCurrentInvestedAsync(1, cancellationToken));
            Assert.Null(await service.GetCurrentInvestedAsync(2, cancellationToken));
            Assert.Null(await service.GetCurrentInvestedAsync(3, cancellationToken));
            Assert.Empty(await service.GetSessionActivityAsync(1, (new DateOnly(1900, 1, 1), new DateOnly(1900, 1, 2)), cancellationToken));

            var snapshotPrices = await service.GetPricesAsync(1, default, [13, 15, 20], [1], cancellationToken);
            Assert.Equal([103L, 106L], snapshotPrices.Select(row => row.Id).Order());
            var price = Assert.Single(snapshotPrices, row => row.RegistroId == 13);
            Assert.Equal(2, price.Quantity);
            Assert.Equal("One", price.Name);
            Assert.Null(price.Prices.CSFloat);
            Assert.Empty(await service.GetHoldingsAsync(1, 4, cancellationToken));
            Assert.Single(await service.GetPricesAsync(1, bounds, null, [4], cancellationToken));

            var evolution = await service.GetEvolutionRowsAsync(1, bounds, cancellationToken);
            Assert.Equal([11L, 12L, 13L, 14L, 15L], evolution.Select(row => row.Id));
            Assert.Equal([null, 1.25m, 24.90m, null, 0m], evolution.Select(row => row.Invested));
        }
        finally
        {
            using (var pooled = new MySqlConnection(settings.ConnectionString))
                MySqlConnection.ClearPool(pooled);
            using var drop = new MySqlCommand($"DROP DATABASE IF EXISTS `{database}`", admin);
            await drop.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static Task SeedAsync(SkinHolderDbContext context, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlRawAsync("""
            INSERT INTO users (userid, username, passwordhash, isactive, isbanned)
            VALUES (1, 'stats-one', 'fixture', 1, 0), (2, 'stats-two', 'fixture', 1, 0);
            INSERT INTO items (itemid, markethashname)
            VALUES (1, 'One'), (2, 'Two'), (3, 'Three'), (4, 'Four');
            INSERT INTO useritems (useritemid, userid, itemid, cantidad, preciomediocompra)
            VALUES (101, 1, 1, 3, 10), (103, 1, 2, 1, 10), (104, 1, 3, 1, NULL), (201, 2, 1, 1, NULL);
            INSERT INTO registros (registroid, userid, fechahora, totalsteam, totalcsfloat, totalbuff) VALUES
            (10, 1, '2024-01-31 23:59:59', 100, 100, 100),
            (11, 1, '2024-02-01 08:00:00', 100, 100, 100),
            (12, 1, '2024-02-08 12:00:00', 100, 100, 100),
            (13, 1, '2024-02-08 12:00:00', 100, 100, 100),
            (14, 1, '2024-02-15 12:00:00', 100, 100, 100),
            (15, 1, '2024-02-15 12:00:00', 100, 100, 100),
            (16, 1, '2024-02-16 00:00:00', 100, 100, 100),
            (20, 2, '2024-02-10 10:00:00', 100, 100, 100),
            (21, 2, '2018-01-01 00:00:00', 100, 100, 100);
            INSERT INTO itemprecio (itemprecioid, registroid, itemid, cantidad, preciomediocompra, preciosteam, preciocsfloat, preciobuff) VALUES
            (100, 10, 1, 1, 6, 999, 999, 999), (101, 11, 1, 1, NULL, 8, 40, NULL), (102, 12, 1, 1, 1.25, 18, 20, 30),
            (103, 13, 1, 2, 10, 500, NULL, 700), (104, 13, 4, 2, 2.45, 18, NULL, 10), (105, 14, 1, 1, NULL, NULL, 20, 30),
            (106, 15, 1, 3, 0, 8, 50, NULL), (107, 16, 1, 5, 100, 1000, 1000, 1000), (108, 20, 1, 8, 40, 900, 900, 900),
            (111, 15, 2, 1, NULL, 7, NULL, NULL), (112, 12, 3, 1, NULL, NULL, NULL, NULL);
            """, cancellationToken);
}
