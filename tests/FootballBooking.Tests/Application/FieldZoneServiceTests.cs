using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Fields;
using FootballBooking.Domain.Fields;

namespace FootballBooking.Tests.Application;

public sealed class FieldZoneServiceTests
{
    private sealed class FixedClock : ISystemClock
    {
        public DateTimeOffset UtcNow => new(2026, 11, 18, 7, 0, 0, TimeSpan.Zero);
    }
    private sealed class ZoneStore : IFieldZoneStore
    {
        public List<FieldZone> Zones { get; } = [];
        public Dictionary<Guid, int> FieldCounts { get; } = [];
        public Task<IReadOnlyList<FieldZoneDto>> ListAsync(bool includeInactive, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<FieldZoneDto>>(Zones
                .Where(z => includeInactive || z.IsActive)
                .Select(z => new FieldZoneDto(z.Id, z.Code, z.Name, z.Description, z.SortOrder, z.IsActive,
                    FieldCounts.GetValueOrDefault(z.Id), FieldCounts.GetValueOrDefault(z.Id)))
                .ToArray());
        public Task<FieldZone?> FindAsync(Guid id, CancellationToken ct)
            => Task.FromResult(Zones.FirstOrDefault(z => z.Id == id));
        public Task<bool> IsActiveAsync(Guid id, CancellationToken ct)
            => Task.FromResult(Zones.Any(z => z.Id == id && z.IsActive));
        public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken ct)
            => Task.FromResult(Zones.Any(z => z.Code == code && z.Id != exceptId));
        public Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct)
            => Task.FromResult(Zones.Any(z => string.Equals(z.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase) && z.Id != exceptId));
        public Task<int> CountFieldsAsync(Guid id, CancellationToken ct)
            => Task.FromResult(FieldCounts.GetValueOrDefault(id));
        public Task AddAsync(FieldZone zone, CancellationToken ct)
        {
            Zones.Add(zone);
            return Task.CompletedTask;
        }
        public void Remove(FieldZone zone) => Zones.Remove(zone);
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public async Task CreateZone_ThenDisable_ChangesPublicVisibility()
    {
        var store = new ZoneStore();
        var service = new FieldZoneService(store, new FixedClock());
        var result = await service.SaveAsync(new FieldZoneEditorCommand(null,"a","Khu A",null,0,true));
        Assert.True(result.Succeeded);
        var zone = Assert.Single(store.Zones);
        Assert.Equal("A", zone.Code);
        Assert.Single(await service.ListAsync());
        Assert.True((await service.SetActiveAsync(zone.Id,false)).Succeeded);
        Assert.Empty(await service.ListAsync());
        Assert.Single(await service.ListAsync(true));
    }

    [Fact]
    public async Task DuplicateZoneCode_IsRejected()
    {
        var store = new ZoneStore();
        var service = new FieldZoneService(store, new FixedClock());
        Assert.True((await service.SaveAsync(new FieldZoneEditorCommand(null,"A","Khu A",null,0,true))).Succeeded);
        var result = await service.SaveAsync(new FieldZoneEditorCommand(null,"a","Khác",null,1,true));
        Assert.False(result.Succeeded);
        Assert.Contains("Mã khu đã tồn tại.", result.Errors);
        Assert.Single(store.Zones);
    }

    [Fact]
    public async Task DeleteAsync_WhenZoneHasNoFields_RemovesZone()
    {
        var store = new ZoneStore();
        var service = new FieldZoneService(store, new FixedClock());
        Assert.True((await service.SaveAsync(new FieldZoneEditorCommand(null, "D", "Khu D", null, 4, true))).Succeeded);
        var zone = Assert.Single(store.Zones);

        var result = await service.DeleteAsync(zone.Id);

        Assert.True(result.Succeeded);
        Assert.Empty(store.Zones);
    }

    [Fact]
    public async Task DeleteAsync_WhenZoneHasFields_ReturnsFailureAndKeepsZone()
    {
        var store = new ZoneStore();
        var service = new FieldZoneService(store, new FixedClock());
        Assert.True((await service.SaveAsync(new FieldZoneEditorCommand(null, "A", "Khu A", null, 1, true))).Succeeded);
        var zone = Assert.Single(store.Zones);
        store.FieldCounts[zone.Id] = 2;

        var result = await service.DeleteAsync(zone.Id);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("đang có 2 sân", StringComparison.OrdinalIgnoreCase));
        Assert.Single(store.Zones);
    }

    [Fact]
    public async Task DeleteAsync_WhenZoneNotFound_ReturnsFailure()
    {
        var store = new ZoneStore();
        var service = new FieldZoneService(store, new FixedClock());

        var result = await service.DeleteAsync(Guid.NewGuid());

        Assert.False(result.Succeeded);
        Assert.Contains("Không tìm thấy phân khu.", result.Errors);
    }

    [Fact]
    public async Task DuplicateZoneName_IsRejectedCaseInsensitively()
    {
        var store = new ZoneStore();
        var service = new FieldZoneService(store, new FixedClock());
        Assert.True((await service.SaveAsync(new FieldZoneEditorCommand(null, "A", "Khu A", null, 1, true))).Succeeded);

        var result = await service.SaveAsync(new FieldZoneEditorCommand(null, "B", "  khu a  ", null, 2, true));

        Assert.False(result.Succeeded);
        Assert.Contains("Tên khu đã tồn tại.", result.Errors);
        Assert.Single(store.Zones);
    }

    [Fact]
    public async Task UpdateZone_KeepingOwnName_Succeeds()
    {
        var store = new ZoneStore();
        var service = new FieldZoneService(store, new FixedClock());
        Assert.True((await service.SaveAsync(new FieldZoneEditorCommand(null, "A", "Khu A", null, 1, true))).Succeeded);
        var zone = Assert.Single(store.Zones);

        var result = await service.SaveAsync(new FieldZoneEditorCommand(zone.Id, "A", "Khu A", "Đã cập nhật mô tả", 1, true));

        Assert.True(result.Succeeded);
        Assert.Equal("Đã cập nhật mô tả", zone.Description);
    }
}
