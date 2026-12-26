using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Fields;
using FootballBooking.Domain.Fields;

namespace FootballBooking.Tests.Application;

public sealed class FieldServiceTests
{
    [Fact]
    public async Task CreateFieldAsync_WhenOperatingHourInvalid_ReturnsVietnameseValidationError()
    {
        var store = new InMemoryFieldStore();
        var service = new FieldService(store, new FixedClock());
        var command = ValidCommand() with
        {
            OperatingHours = Enumerable.Range(0, 7)
                .Select(day => new FieldOperatingHourCommand(day, false, 900, 360))
                .ToArray()
        };

        var result = await service.CreateFieldAsync(command);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Contains("Giờ hoạt động", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CreateFieldAsync_WhenDuplicateSlug_ReturnsFailure()
    {
        var store = new InMemoryFieldStore { ExistingSlug = "san-5a" };
        var service = new FieldService(store, new FixedClock());

        var result = await service.CreateFieldAsync(ValidCommand());

        Assert.False(result.Succeeded);
        Assert.Contains("Đường dẫn công khai đã tồn tại.", result.Errors);
    }

    [Fact]
    public async Task UpdateFieldAsync_WhenValidWithActiveZone_UpdatesDetailsZoneAndChildCollections()
    {
        var now = new FixedClock().UtcNow;
        var zoneId = Guid.NewGuid();
        var fieldId = Guid.NewGuid();
        var existingField = new Field(fieldId, "F5A", "Sân 5A", "san-5a", "Sân 5 người", 10, null, null, null, 60, 30, FieldStatus.Active, now);
        var store = new InMemoryFieldStore { FieldToReturn = existingField };
        var zoneStore = new StubZoneStore(zoneId);
        var service = new FieldService(store, new FixedClock(), zoneStore);

        var command = ValidCommand() with
        {
            Name = "Sân 5A Mới",
            ZoneId = zoneId
        };

        var result = await service.UpdateFieldAsync(fieldId, command);

        Assert.True(result.Succeeded, string.Join("; ", result.Errors));
        Assert.Equal("Sân 5A Mới", existingField.Name);
        Assert.Equal(zoneId, existingField.ZoneId);
        Assert.Single(existingField.Images);
        Assert.Equal(7, existingField.OperatingHours.Count);
        Assert.Single(existingField.PricingRules);
        Assert.True(store.Saved);
    }

    private static FieldEditorCommand ValidCommand()
        => new(
            "F5A",
            "Sân 5A",
            "san-5a",
            "Sân 5 người",
            10,
            "Sân cỏ nhân tạo.",
            "12 đường D5, Phường 25, Quận Bình Thạnh",
            ["Cỏ nhân tạo", "Đèn LED"],
            60,
            30,
            FieldStatus.Active,
            [new FieldImageCommand("/images/fields/san-5a.svg", "Ảnh Sân 5A", 1, true)],
            Enumerable.Range(0, 7).Select(day => new FieldOperatingHourCommand(day, false, 360, 1380)).ToArray(),
            [new PricingRuleCommand("Giá buổi tối", PricingRuleType.Weekday, null, null, new DateOnly(2026, 1, 1), null, 1080, 1380, 250000, 10, true)]);

    private sealed class FixedClock : ISystemClock
    {
        public DateTimeOffset UtcNow => new(2026, 7, 25, 0, 0, 0, TimeSpan.Zero);
    }

    private sealed class InMemoryFieldStore : IFieldStore
    {
        public string? ExistingSlug { get; init; }
        public Field? FieldToReturn { get; init; }
        public bool Saved { get; private set; }

        public Task<IReadOnlyList<FieldSummaryDto>> ListPublicFieldsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<FieldSummaryDto>>([]);

        public Task<IReadOnlyList<FieldSummaryDto>> ListAdminFieldsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<FieldSummaryDto>>([]);

        public Task<FieldDetailDto?> GetFieldDetailBySlugAsync(string slug, CancellationToken cancellationToken) => Task.FromResult<FieldDetailDto?>(null);

        public Task<FieldDetailDto?> GetFieldDetailByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<FieldDetailDto?>(null);

        public Task<Field?> GetFieldForUpdateAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(FieldToReturn);

        public Task<bool> CodeExistsAsync(string code, Guid? exceptFieldId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<bool> SlugExistsAsync(string slug, Guid? exceptFieldId, CancellationToken cancellationToken) => Task.FromResult(slug == ExistingSlug);

        public Task AddFieldAsync(Field field, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saved = true;
            return Task.CompletedTask;
        }
    }

    private sealed class StubZoneStore(Guid activeZoneId) : IFieldZoneStore
    {
        public Task<IReadOnlyList<FieldZoneDto>> ListAsync(bool activeOnly, CancellationToken ct) => Task.FromResult<IReadOnlyList<FieldZoneDto>>([]);
        public Task<FieldZone?> FindAsync(Guid id, CancellationToken ct) => Task.FromResult<FieldZone?>(null);
        public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> IsActiveAsync(Guid id, CancellationToken ct) => Task.FromResult(id == activeZoneId);
        public Task<int> CountFieldsAsync(Guid id, CancellationToken ct) => Task.FromResult(0);
        public Task AddAsync(FieldZone zone, CancellationToken ct) => Task.CompletedTask;
        public void Remove(FieldZone zone) { }
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
