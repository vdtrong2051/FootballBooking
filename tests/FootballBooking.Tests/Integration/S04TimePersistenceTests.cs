using FootballBooking.Application.Common.Formatting;
using FootballBooking.Application.Common.Time;
using FootballBooking.Application;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Fields;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Fields;
using FootballBooking.Domain.Payments;
using FootballBooking.Infrastructure;
using FootballBooking.Infrastructure.Data;
using FootballBooking.Infrastructure.Fields;
using FootballBooking.Infrastructure.Bookings;
using FootballBooking.Infrastructure.SeedData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.FileProviders;

namespace FootballBooking.Tests.Integration;

public sealed class S04TimePersistenceTests
{
    [Fact]
    public async Task Schedule_ReturnsMidnightEndingBooking_WithinRequestedDateRange()
    {
        await using var db = await MySqlTestDatabase.CreateCleanContextAsync();
        var clock = new TestClock();
        var now = clock.UtcNow;
        var field = new Field(Guid.NewGuid(), "S04-TEST", "Sân kiểm thử", "san-kiem-thu", "Sân 5 người",
            null, null, null, null, 30, 30, FieldStatus.Active, now);
        field.ReplaceOperatingHours(Enumerable.Range(0, 7).Select(day => new FieldOperatingHour(Guid.NewGuid(), field.Id, day, false, 0, 1440)));
        field.ReplacePricingRules([new PricingRule(Guid.NewGuid(), field.Id, "Giá kiểm thử", PricingRuleType.SpecialRange,
            null, null, new(2026, 1, 1), null, 0, 1440, 200000, 1, true, now)]);
        db.Fields.Add(field);
        await db.SaveChangesAsync();

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = MySqlTestDatabase.ConnectionString
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new TestEnvironment());
        services.AddApplication(new BookingPolicyOptions());
        services.AddInfrastructure(config);
        services.RemoveAll<ISystemClock>();
        services.AddSingleton<ISystemClock>(clock);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var bookings = scope.ServiceProvider.GetRequiredService<IBookingService>();
        var date = new DateOnly(2026, 12, 3);
        var created = await bookings.CreateBookingAsync(new(field.Id, date, 1410, 1440, "Khách kiểm thử", "0990000142",
            null, null, BookingSource.GuestWeb, null));
        Assert.True(created.Succeeded, string.Join("; ", created.Errors));
        var payment = await bookings.RecordPaymentAsync(new(created.BookingId!.Value, PaymentRecordType.Payment,
            PaymentMethod.Cash, 100000, null, "Thanh toán kiểm thử", null));
        Assert.True(payment.Succeeded, string.Join("; ", payment.Errors));
        var events = await bookings.ListScheduleEventsAsync(date, date.AddDays(1), field.Id);
        var entry = Assert.Single(events);
        Assert.Equal(1410, entry.StartMinute);
        Assert.Equal(1440, entry.EndMinute);
        Assert.Empty(await bookings.ListScheduleEventsAsync(date.AddDays(1), date.AddDays(2), field.Id));
    }

    [Fact]
    public async Task FieldTimesAndBlocks_RoundTripBoundaries_RejectInvalidWithoutPartialChanges()
    {
        await using var db = await MySqlTestDatabase.CreateCleanContextAsync();
        var clock = new TestClock();
        await new DevelopmentFieldSeeder(db, clock).SeedAsync();
        var field = await db.Fields.SingleAsync(x => x.Code == "F5A");
        var zone = field.ZoneId;
        var id = field.Id;
        db.ChangeTracker.Clear();
        var service = new FieldService(new EfFieldStore(db), clock, new EfFieldZoneStore(db),
            new EfBookingStore(db), new MySqlBookingWriteLock(MySqlTestDatabase.ConnectionString));
        var command = new FieldEditorCommand("F5A", "Sân kiểm thử", "san-5a", "Sân 5 người", null, null, null,
            [], 60, 30, FieldStatus.Active, [new("/images/fields/san-5a.svg", "Ảnh sân", 1, true)],
            Enumerable.Range(0, 7).Select(day => new FieldOperatingHourCommand(day, false, 0, 1440)).ToArray(),
            [new("Giá đầu ngày", PricingRuleType.Weekday, null, null, new(2026, 1, 1), null, 0, 360, 100000, 1, true),
             new("Giá ban ngày", PricingRuleType.Weekday, null, null, new(2026, 1, 1), null, 360, 1410, 200000, 2, true),
             new("Giá ngừng", PricingRuleType.Weekday, null, null, new(2026, 1, 1), null, 1410, 1440, 300000, 3, false)], zone);
        Assert.True((await service.UpdateFieldAsync(id, command)).Succeeded);
        foreach (var (start, end) in new[] { (0, 360), (1410, 1439), (1439, 1440) })
            Assert.True((await service.AddBlockAsync(new(id, new(2026, 12, 1), start, end,
                FieldBlockType.Maintenance, "Khóa kiểm thử", Guid.NewGuid()))).Succeeded);
        Assert.False((await service.AddBlockAsync(new(id, new(2026, 12, 2), 1440, 1441,
            FieldBlockType.Maintenance, "Giờ sai", Guid.NewGuid()))).Succeeded);
        Assert.False((await service.AddBlockAsync(new(id, new(2026, 12, 2), 360, 360,
            FieldBlockType.Maintenance, "Giờ sai", Guid.NewGuid()))).Succeeded);
        Assert.False((await service.UpdateFieldAsync(id, command with
        {
            Name = "Không được lưu",
            OperatingHours = Enumerable.Range(0, 7).Select(day => new FieldOperatingHourCommand(day, false, 600, 360)).ToArray()
        })).Succeeded);
        Assert.False((await service.UpdateFieldAsync(id, command with
        {
            Name = "Không được lưu",
            PricingRules = [command.PricingRules[0] with { EndMinute = 1441 }]
        })).Succeeded);
        Assert.Null(VietnameseDisplay.ParseMinute("24:01"));
        Assert.Null(VietnameseDisplay.ParseMinute("giờ sai"));
        await using var verify = new ApplicationDbContext(MySqlTestDatabase.Options());
        var reloaded = await verify.Fields.Include(x => x.OperatingHours).Include(x => x.PricingRules)
            .Include(x => x.Blocks).SingleAsync(x => x.Id == id);
        Assert.Equal("Sân kiểm thử", reloaded.Name);
        Assert.All(reloaded.OperatingHours, x => { Assert.Equal(0, x.OpenMinute); Assert.Equal(1440, x.CloseMinute); });
        Assert.False(reloaded.PricingRules.Single(x => x.Name == "Giá ngừng").IsActive);
        Assert.Contains(reloaded.PricingRules, x => x.StartMinute == 1410 && x.EndMinute == 1440);
        Assert.Equal(3, reloaded.Blocks.Count);
        Assert.Contains(reloaded.Blocks, x => x.StartMinute == 1439 && x.EndMinute == 1440);
    }

    private sealed class TestClock : ISystemClock
    {
        public DateTimeOffset UtcNow => new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "FootballBooking.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
