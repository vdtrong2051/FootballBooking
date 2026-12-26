using FootballBooking.Domain.Fields;
using FootballBooking.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Tests.Application;

public sealed class FieldUpdateTrackingTests
{
    [Fact]
    public void ReplacingChildrenOnTrackedField_MarksNewEntitiesAsAddedNotModified()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseMySQL("Server=127.0.0.1;Port=3306;Database=dummy;User=dummy;Password=dummy")
            .Options;

        using var dbContext = new ApplicationDbContext(options);
        var now = new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero);
        var fieldId = Guid.NewGuid();
        var field = new Field(fieldId, "F5A", "Sân 5A", "san-5a", "Sân 5 người", 10, null, null, null, 60, 30, FieldStatus.Active, now);

        var oldImage = new FieldImage(Guid.NewGuid(), fieldId, "/images/fields/san-5a.svg", "Cũ", 1, true, now);
        var oldHour = new FieldOperatingHour(Guid.NewGuid(), fieldId, 1, false, 360, 1380);
        var oldRule = new PricingRule(Guid.NewGuid(), fieldId, "Giá cũ", PricingRuleType.Weekday, null, null, new DateOnly(2026, 1, 1), null, 360, 1380, 200000, 10, true, now);

        field.ReplaceImages([oldImage]);
        field.ReplaceOperatingHours([oldHour]);
        field.ReplacePricingRules([oldRule]);

        dbContext.Attach(field);
        dbContext.ChangeTracker.DetectChanges();

        var newImage = new FieldImage(Guid.NewGuid(), fieldId, "/images/fields/san-5a.svg", "Mới", 1, true, now);
        var newHour = new FieldOperatingHour(Guid.NewGuid(), fieldId, 1, false, 300, 1380);
        var newRule = new PricingRule(Guid.NewGuid(), fieldId, "Giá mới", PricingRuleType.Weekday, null, null, new DateOnly(2026, 1, 1), null, 300, 1380, 250000, 10, true, now);
        var newBlock = new FieldBlock(Guid.NewGuid(), fieldId, new DateOnly(2026, 12, 27), 600, 720, FieldBlockType.Maintenance, "Bảo trì", Guid.NewGuid(), now);

        field.ReplaceImages([newImage]);
        field.ReplaceOperatingHours([newHour]);
        field.ReplacePricingRules([newRule]);
        field.AddBlock(newBlock);

        dbContext.ChangeTracker.DetectChanges();

        Assert.Equal(EntityState.Added, dbContext.Entry(newImage).State);
        Assert.Equal(EntityState.Added, dbContext.Entry(newHour).State);
        Assert.Equal(EntityState.Added, dbContext.Entry(newRule).State);
        Assert.Equal(EntityState.Added, dbContext.Entry(newBlock).State);
        Assert.Equal(EntityState.Deleted, dbContext.Entry(oldImage).State);
        Assert.Equal(EntityState.Deleted, dbContext.Entry(oldHour).State);
        Assert.Equal(EntityState.Deleted, dbContext.Entry(oldRule).State);
    }
}
