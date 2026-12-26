using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Fields;
using FootballBooking.Domain.Fields;
using FootballBooking.Infrastructure;
using FootballBooking.Infrastructure.Data;
using FootballBooking.Infrastructure.Fields;
using FootballBooking.Infrastructure.SeedData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FootballBooking.Tests.Integration;

public sealed class FieldPersistenceTests
{
    [Fact]
    public async Task MySqlWriteLock_SerializesSameFieldAndDate_AndReleasesIt()
    {
        await MySqlTestDatabase.EnsureDatabaseExistsAsync();
        var writeLock = new FootballBooking.Infrastructure.Bookings.MySqlBookingWriteLock(MySqlTestDatabase.ConnectionString);
        var field = Guid.NewGuid();
        var date = new DateOnly(2026, 7, 25);
        var first = await writeLock.TryAcquireAsync(field, date, TimeSpan.FromSeconds(1), CancellationToken.None);
        Assert.NotNull(first);
        try
        {
            await using var competing = await writeLock.TryAcquireAsync(field, date, TimeSpan.Zero, CancellationToken.None);
            Assert.Null(competing);
            await using var otherDate = await writeLock.TryAcquireAsync(field, date.AddDays(1), TimeSpan.Zero, CancellationToken.None);
            Assert.NotNull(otherDate);
        }
        finally { await first.DisposeAsync(); }
        await using var reacquired = await writeLock.TryAcquireAsync(field, date, TimeSpan.FromSeconds(1), CancellationToken.None);
        Assert.NotNull(reacquired);
    }

    [Fact]
    public async Task DevelopmentFieldSeeder_WhenRunTwice_CreatesMultiZoneFieldsOnlyOnce()
    {
        await using var dbContext = await MySqlTestDatabase.CreateCleanContextAsync();

        var seeder = new DevelopmentFieldSeeder(dbContext, new FixedClock());

        await seeder.SeedAsync();
        await seeder.SeedAsync();

        Assert.Equal(3, await dbContext.FieldZones.CountAsync());
        Assert.Equal(9, await dbContext.Fields.CountAsync());
        Assert.Equal(63, await dbContext.FieldOperatingHours.CountAsync());
        Assert.Equal(27, await dbContext.PricingRules.CountAsync());

        var fieldsWithZones = await dbContext.Fields.Include(f => f.Zone).Include(f => f.Images).ToListAsync();
        Assert.All(fieldsWithZones, field => Assert.NotNull(field.ZoneId));
        Assert.Equal(["Khu A", "Khu B", "Khu C"], fieldsWithZones.Select(f => f.Zone!.Name).Distinct().Order().ToArray());
        Assert.All(fieldsWithZones, field => Assert.All(field.Images, img => Assert.EndsWith(".jpg", img.StoragePath)));
    }

    [Fact]
    public async Task EfFieldStore_ListPublicFields_ReturnsSeededVietnameseFieldsAcrossZones()
    {
        await using var dbContext = await MySqlTestDatabase.CreateCleanContextAsync();
        await new DevelopmentFieldSeeder(dbContext, new FixedClock()).SeedAsync();

        IFieldStore store = new EfFieldStore(dbContext);

        var fields = await store.ListPublicFieldsAsync(CancellationToken.None);

        Assert.Equal(9, fields.Count);
        Assert.Contains(fields, field => field.Name == "Sân 5A");
        Assert.Contains(fields, field => field.Name == "Sân 5B");
        Assert.Contains(fields, field => field.Name == "Sân 7A");
        Assert.All(fields, field => Assert.NotNull(field.PriceFrom));
        Assert.All(fields, field => Assert.False(string.IsNullOrWhiteSpace(field.ZoneName)));
        Assert.True(fields.Select(field => field.ZoneName).Distinct().Count() >= 3);
    }

    [Fact]
    public async Task FieldService_UpdateFieldAsync_WhenUpdatingExistingFieldInMySql_PersistsDetailsZoneAndChildren()
    {
        await using var setupContext = await MySqlTestDatabase.CreateCleanContextAsync();
        await new DevelopmentFieldSeeder(setupContext, new FixedClock()).SeedAsync();

        var targetField = await setupContext.Fields.SingleAsync(f => f.Code == "F5A");
        var targetZone = await setupContext.FieldZones.SingleAsync(z => z.Code == "KHU-C");

        await using (var updateContext = new ApplicationDbContext(MySqlTestDatabase.Options()))
        {
            var service = new FieldService(
                new EfFieldStore(updateContext),
                new FixedClock(),
                new EfFieldZoneStore(updateContext));

            var command = new FieldEditorCommand(
                "F5A",
                "Sân 5A Nâng Cấp",
                "san-5a",
                "Sân 5 người",
                12,
                "Đã thay cỏ nhân tạo mới.",
                "12 đường D5, Phường 25, Quận Bình Thạnh",
                ["Cỏ nhân tạo", "Mái che", "Đèn LED"],
                60,
                30,
                FieldStatus.Active,
                [new FieldImageCommand("/images/fields/san-5a.svg", "Ảnh Sân 5A mới", 1, true)],
                Enumerable.Range(0, 7).Select(day => new FieldOperatingHourCommand(day, false, 300, 1380)).ToArray(),
                [new PricingRuleCommand("Giá chuẩn mới", PricingRuleType.Weekday, null, null, new DateOnly(2026, 1, 1), null, 300, 1380, 280000, 10, true)],
                targetZone.Id);

            var result = await service.UpdateFieldAsync(targetField.Id, command, CancellationToken.None);

            Assert.True(result.Succeeded, string.Join("; ", result.Errors));
        }

        await using var verifyContext = new ApplicationDbContext(MySqlTestDatabase.Options());
        var reloaded = await verifyContext.Fields
            .Include(f => f.Images)
            .Include(f => f.OperatingHours)
            .Include(f => f.PricingRules)
            .SingleAsync(f => f.Id == targetField.Id);

        Assert.Equal("Sân 5A Nâng Cấp", reloaded.Name);
        Assert.Equal(targetZone.Id, reloaded.ZoneId);
        Assert.Single(reloaded.Images);
        Assert.Equal("Ảnh Sân 5A mới", reloaded.Images.Single().AltText);
        Assert.Equal(7, reloaded.OperatingHours.Count);
        Assert.All(reloaded.OperatingHours, hour => Assert.Equal(300, hour.OpenMinute));
        Assert.Single(reloaded.PricingRules);
        Assert.Equal(280000, reloaded.PricingRules.Single().PricePerHour);
    }

    [Fact]
    public async Task DevelopmentCommerceSeeder_WhenRunTwice_CreatesVietnameseServicesAndPromotionsOnce()
    {
        await using var dbContext = await MySqlTestDatabase.CreateCleanContextAsync();

        var seeder = new DevelopmentCommerceSeeder(dbContext, new FixedClock());

        await seeder.SeedAsync();
        await seeder.SeedAsync();

        Assert.Equal(4, await dbContext.Services.CountAsync());
        Assert.Equal(2, await dbContext.PromoCodes.CountAsync());
        Assert.Contains(await dbContext.Services.Select(service => service.Name).ToArrayAsync(), name => name == "Thuê trọng tài");
        Assert.Contains(await dbContext.PromoCodes.Select(promotion => promotion.Code).ToArrayAsync(), code => code == "ANPHU50");
    }

    [Fact]
    public async Task AddInfrastructure_WhenConfiguredWithMySql_UsesMySqlWriteLock()
    {
        await MySqlTestDatabase.EnsureDatabaseExistsAsync();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = MySqlTestDatabase.ConnectionString,
                ["Database:ServerVersion"] = "8.0.46"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(configuration);

        await using var provider = services.BuildServiceProvider();
        var writeLock = provider.GetRequiredService<IBookingWriteLock>();
        await using var handle = await writeLock.TryAcquireAsync(Guid.NewGuid(), new DateOnly(2026, 7, 25), TimeSpan.FromSeconds(1), CancellationToken.None);

        Assert.NotNull(handle);
    }

    private sealed class FixedClock : ISystemClock
    {
        public DateTimeOffset UtcNow => new(2026, 7, 25, 0, 0, 0, TimeSpan.Zero);
    }
}
