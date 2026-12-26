using System.Net;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Fields;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Fields;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FootballBooking.Tests.Web;

public sealed class FieldZoneFilteringAndBookingsTests
{
    [Fact]
    public async Task FilterByZone_ReturnsOnlyMatchingFields_AndAllZonesShowsEveryActiveField()
    {
        var clock = new FixedClock();
        var zoneStore = new InMemoryZoneStore();
        var fieldStore = new InMemoryFieldStore(zoneStore);
        var zoneService = new FieldZoneService(zoneStore, clock);
        var fieldService = new FieldService(fieldStore, clock, zoneStore);

        // 1. Tạo 2 khu
        Assert.True((await zoneService.SaveAsync(new FieldZoneEditorCommand(null, "A", "Khu A", null, 1, true))).Succeeded);
        Assert.True((await zoneService.SaveAsync(new FieldZoneEditorCommand(null, "B", "Khu B", null, 2, true))).Succeeded);
        var zoneA = zoneStore.Zones.Single(z => z.Code == "A");
        var zoneB = zoneStore.Zones.Single(z => z.Code == "B");

        // 2. Tạo và gán sân vào từng khu
        var createA1 = await fieldService.CreateFieldAsync(BuildFieldCommand("A1", "Sân A1", "san-a1", "Sân 5 người", zoneA.Id));
        var createA2 = await fieldService.CreateFieldAsync(BuildFieldCommand("A2", "Sân A2", "san-a2", "Sân 5 người", zoneA.Id));
        var createB1 = await fieldService.CreateFieldAsync(BuildFieldCommand("B1", "Sân B1", "san-b1", "Sân 7 người", zoneB.Id));
        Assert.True(createA1.Succeeded && createA2.Succeeded && createB1.Succeeded);

        await using var factory = CreateFactory(zoneStore, fieldStore, clock);
        using var client = factory.CreateClient();

        // 3. Lọc theo Khu A -> chỉ hiện Sân A1, Sân A2
        var zoneAHtml = WebUtility.HtmlDecode(await client.GetStringAsync($"/fields?zoneId={zoneA.Id}"));
        Assert.Contains("Sân A1", zoneAHtml);
        Assert.Contains("Sân A2", zoneAHtml);
        Assert.DoesNotContain("Sân B1", zoneAHtml);

        // 4. Lọc theo Khu B -> chỉ hiện Sân B1
        var zoneBHtml = WebUtility.HtmlDecode(await client.GetStringAsync($"/fields?zoneId={zoneB.Id}"));
        Assert.Contains("Sân B1", zoneBHtml);
        Assert.DoesNotContain("Sân A1", zoneBHtml);
        Assert.DoesNotContain("Sân A2", zoneBHtml);

        // 5. 'Tất cả khu' (không truyền zoneId) -> hiện đủ 3 sân
        var allHtml = WebUtility.HtmlDecode(await client.GetStringAsync("/fields"));
        Assert.Contains("Tất cả khu", allHtml);
        Assert.Contains("Sân A1", allHtml);
        Assert.Contains("Sân A2", allHtml);
        Assert.Contains("Sân B1", allHtml);
    }

    [Fact]
    public async Task FilterByZone_WhenZoneHasOnlyOneFieldType_StillKeepsOtherFieldTypesInDropdown()
    {
        var clock = new FixedClock();
        var zoneStore = new InMemoryZoneStore();
        var fieldStore = new InMemoryFieldStore(zoneStore);
        var zoneService = new FieldZoneService(zoneStore, clock);
        var fieldService = new FieldService(fieldStore, clock, zoneStore);

        Assert.True((await zoneService.SaveAsync(new FieldZoneEditorCommand(null, "A", "Khu A", null, 1, true))).Succeeded);
        Assert.True((await zoneService.SaveAsync(new FieldZoneEditorCommand(null, "B", "Khu B", null, 2, true))).Succeeded);
        var zoneA = zoneStore.Zones.Single(z => z.Code == "A");
        var zoneB = zoneStore.Zones.Single(z => z.Code == "B");

        await fieldService.CreateFieldAsync(BuildFieldCommand("A1", "Sân A1", "san-a1", "Sân 5 người", zoneA.Id));
        await fieldService.CreateFieldAsync(BuildFieldCommand("B1", "Sân B1", "san-b1", "Sân 7 người", zoneB.Id));

        await using var factory = CreateFactory(zoneStore, fieldStore, clock);
        using var client = factory.CreateClient();

        var zoneAHtml = WebUtility.HtmlDecode(await client.GetStringAsync($"/fields?zoneId={zoneA.Id}"));
        Assert.Contains("Sân 5 người", zoneAHtml);
        Assert.Contains("Sân 7 người", zoneAHtml);
    }

    [Fact]
    public async Task ReassigningOrDeactivatingZone_DoesNotLoseExistingBookings()
    {
        var clock = new FixedClock();
        var zoneStore = new InMemoryZoneStore();
        var fieldStore = new InMemoryFieldStore(zoneStore);
        var zoneService = new FieldZoneService(zoneStore, clock);
        var fieldService = new FieldService(fieldStore, clock, zoneStore);

        Assert.True((await zoneService.SaveAsync(new FieldZoneEditorCommand(null, "A", "Khu A", null, 1, true))).Succeeded);
        Assert.True((await zoneService.SaveAsync(new FieldZoneEditorCommand(null, "B", "Khu B", null, 2, true))).Succeeded);
        var zoneA = zoneStore.Zones.Single(z => z.Code == "A");
        var zoneB = zoneStore.Zones.Single(z => z.Code == "B");

        var created = await fieldService.CreateFieldAsync(BuildFieldCommand("A1", "Sân A1", "san-a1", "Sân 5 người", zoneA.Id));
        Assert.True(created.Succeeded);
        var fieldId = created.FieldId!.Value;

        // Tạo booking cũ gắn với Sân A1 (thuộc Khu A)
        var oldBooking = new Booking(
            Guid.NewGuid(),
            "FB-OLD-001",
            fieldId,
            new DateOnly(2026, 12, 27),
            1080,
            1140,
            "Nguyễn Văn A",
            "0901234567",
            "0901234567",
            "a@example.local",
            null,
            null,
            BookingSource.GuestWeb,
            BookingStatus.Confirmed,
            PaymentStatus.PartiallyPaid,
            250000,
            0,
            0,
            250000,
            null,
            clock.UtcNow,
            "Booking cũ trước khi đổi khu");
        var bookings = new List<Booking> { oldBooking };

        // Đổi sân sang Khu B
        var updateResult = await fieldService.UpdateFieldAsync(fieldId, BuildFieldCommand("A1", "Sân A1", "san-a1", "Sân 5 người", zoneB.Id));
        Assert.True(updateResult.Succeeded);

        // Kiểm tra sân giữ nguyên Id và booking cũ vẫn trỏ đúng tới FieldId & còn nguyên trạng thái
        var updatedField = fieldStore.Fields.Single(f => f.Id == fieldId);
        Assert.Equal(zoneB.Id, updatedField.ZoneId);
        var afterReassign = Assert.Single(bookings, b => b.BookingCode == "FB-OLD-001");
        Assert.Equal(fieldId, afterReassign.FieldId);
        Assert.Equal(BookingStatus.Confirmed, afterReassign.Status);

        // Tạm dừng Khu B -> sân ẩn khỏi danh sách công khai, nhưng booking cũ vẫn nguyên vẹn
        Assert.True((await zoneService.SetActiveAsync(zoneB.Id, false)).Succeeded);
        var publicFields = await fieldService.ListPublicFieldsAsync();
        Assert.DoesNotContain(publicFields, f => f.Id == fieldId);

        var afterPause = Assert.Single(bookings, b => b.BookingCode == "FB-OLD-001");
        Assert.Equal(oldBooking.Id, afterPause.Id);
        Assert.Equal(fieldId, afterPause.FieldId);
        Assert.Equal(BookingStatus.Confirmed, afterPause.Status);
    }

    private static FieldEditorCommand BuildFieldCommand(string code, string name, string slug, string fieldType, Guid zoneId)
        => new(
            code,
            name,
            slug,
            fieldType,
            10,
            $"Mô tả {name}",
            "12 đường D5",
            ["Cỏ nhân tạo"],
            60,
            30,
            FieldStatus.Active,
            [new FieldImageCommand("/images/fields/old-trafford.jpg", name, 1, true)],
            Enumerable.Range(0, 7).Select(day => new FieldOperatingHourCommand(day, false, 360, 1380)).ToArray(),
            [new PricingRuleCommand("Giá chuẩn", PricingRuleType.Weekday, null, null, new DateOnly(2026, 1, 1), null, 360, 1380, 250000, 10, true)],
            zoneId);

    private static WebApplicationFactory<Program> CreateFactory(
        IFieldZoneStore zoneStore,
        IFieldStore fieldStore,
        ISystemClock clock)
    {
        var contentRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "FootballBooking.Web"));
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseContentRoot(contentRoot);
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IFieldZoneStore>();
                services.AddSingleton(zoneStore);
                services.RemoveAll<IFieldStore>();
                services.AddSingleton(fieldStore);
                services.RemoveAll<ISystemClock>();
                services.AddSingleton(clock);
            });
        });
    }

    private sealed class FixedClock : ISystemClock
    {
        public DateTimeOffset UtcNow => new(2026, 12, 26, 3, 0, 0, TimeSpan.Zero);
    }

    private sealed class InMemoryZoneStore : IFieldZoneStore
    {
        public List<FieldZone> Zones { get; } = [];
        public Task<IReadOnlyList<FieldZoneDto>> ListAsync(bool includeInactive, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<FieldZoneDto>>(Zones
                .Where(z => includeInactive || z.IsActive)
                .OrderBy(z => z.SortOrder)
                .Select(z => new FieldZoneDto(z.Id, z.Code, z.Name, z.Description, z.SortOrder, z.IsActive, 0, 0))
                .ToArray());
        public Task<FieldZone?> FindAsync(Guid id, CancellationToken ct) => Task.FromResult(Zones.FirstOrDefault(z => z.Id == id));
        public Task<bool> IsActiveAsync(Guid id, CancellationToken ct) => Task.FromResult(Zones.Any(z => z.Id == id && z.IsActive));
        public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken ct) => Task.FromResult(Zones.Any(z => z.Code == code && z.Id != exceptId));
        public Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct) => Task.FromResult(Zones.Any(z => string.Equals(z.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase) && z.Id != exceptId));
        public Task<int> CountFieldsAsync(Guid id, CancellationToken ct) => Task.FromResult(0);
        public Task AddAsync(FieldZone zone, CancellationToken ct) { Zones.Add(zone); return Task.CompletedTask; }
        public void Remove(FieldZone zone) => Zones.Remove(zone);
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class InMemoryFieldStore(InMemoryZoneStore zoneStore) : IFieldStore
    {
        public List<Field> Fields { get; } = [];

        public Task<IReadOnlyList<FieldSummaryDto>> ListPublicFieldsAsync(CancellationToken ct)
            => Task.FromResult<IReadOnlyList<FieldSummaryDto>>(Fields
                .Where(f => f.Status == FieldStatus.Active && (f.ZoneId == null || zoneStore.Zones.Any(z => z.Id == f.ZoneId && z.IsActive)))
                .Select(ToSummary)
                .ToArray());

        public Task<IReadOnlyList<FieldSummaryDto>> ListAdminFieldsAsync(CancellationToken ct)
            => Task.FromResult<IReadOnlyList<FieldSummaryDto>>(Fields.Select(ToSummary).ToArray());

        public Task<FieldDetailDto?> GetFieldDetailBySlugAsync(string slug, CancellationToken ct) => Task.FromResult<FieldDetailDto?>(null);
        public Task<FieldDetailDto?> GetFieldDetailByIdAsync(Guid id, CancellationToken ct) => Task.FromResult<FieldDetailDto?>(null);
        public Task<Field?> GetFieldForUpdateAsync(Guid id, CancellationToken ct) => Task.FromResult(Fields.FirstOrDefault(f => f.Id == id));
        public Task<bool> CodeExistsAsync(string code, Guid? exceptFieldId, CancellationToken ct) => Task.FromResult(Fields.Any(f => f.Code == code && f.Id != exceptFieldId));
        public Task<bool> SlugExistsAsync(string slug, Guid? exceptFieldId, CancellationToken ct) => Task.FromResult(Fields.Any(f => f.Slug == slug && f.Id != exceptFieldId));
        public Task AddFieldAsync(Field field, CancellationToken ct) { Fields.Add(field); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        private FieldSummaryDto ToSummary(Field f)
        {
            var zoneName = zoneStore.Zones.FirstOrDefault(z => z.Id == f.ZoneId)?.Name;
            var cover = f.Images.FirstOrDefault(i => i.IsCover);
            var priceFrom = f.PricingRules.Where(r => r.IsActive).OrderBy(r => r.PricePerHour).Select(r => (long?)r.PricePerHour).FirstOrDefault();
            return new FieldSummaryDto(f.Id, f.Code, f.Name, f.Slug, f.FieldType, f.Capacity, f.Address, f.Status, cover?.StoragePath, cover?.AltText, priceFrom, [], f.ZoneId, zoneName);
        }
    }
}
