using FootballBooking.Application.Common.Time;
using FootballBooking.Domain.Fields;
using FootballBooking.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Infrastructure.SeedData;

public sealed class DevelopmentFieldSeeder(ApplicationDbContext dbContext, ISystemClock clock)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var zonesByCode = await SeedZonesAsync(now, cancellationToken);
        var seedFields = BuildSeedFields(now, zonesByCode);

        foreach (var field in seedFields)
        {
            var existing = await dbContext.Fields.FirstOrDefaultAsync(item => item.Code == field.Code, cancellationToken);
            if (existing is not null)
            {
                if (existing.ZoneId is null && field.ZoneId is not null)
                {
                    existing.AssignZone(field.ZoneId, now);
                }
                continue;
            }

            await dbContext.Fields.AddAsync(field, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<Dictionary<string, Guid>> SeedZonesAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var seedZones = new[]
        {
            new FieldZone(Guid.NewGuid(), "KHU-A", "Khu A - Sân 5 người", "Cụm sân 5 người cỏ nhân tạo gần cổng chính, tiện gửi xe.", 1, true, now),
            new FieldZone(Guid.NewGuid(), "KHU-B", "Khu B - Sân 7 người", "Cụm sân 7 người rộng rãi, hệ thống đèn LED chống chói.", 2, true, now),
            new FieldZone(Guid.NewGuid(), "KHU-C", "Khu C - Sân VIP & 11 người", "Cụm sân VIP có mái che và sân lớn cho giải đấu phong trào.", 3, true, now)
        };

        var result = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var zone in seedZones)
        {
            var existing = await dbContext.FieldZones.FirstOrDefaultAsync(item => item.Code == zone.Code, cancellationToken);
            if (existing is not null)
            {
                result[existing.Code] = existing.Id;
                continue;
            }

            await dbContext.FieldZones.AddAsync(zone, cancellationToken);
            result[zone.Code] = zone.Id;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return result;
    }

    private static IReadOnlyList<Field> BuildSeedFields(DateTimeOffset now, IReadOnlyDictionary<string, Guid> zonesByCode)
    {
        var zoneA = zonesByCode["KHU-A"];
        var zoneB = zonesByCode["KHU-B"];
        var zoneC = zonesByCode["KHU-C"];

        return
        [
            CreateField(
                "F5A",
                "Sân 5A",
                "san-5a",
                "Sân 5 người",
                10,
                "Sân cỏ nhân tạo mặt êm, phù hợp đội đá phong trào sau giờ làm.",
                "/images/fields/san-5a.svg",
                "Ảnh minh họa Sân 5A",
                250000,
                zoneA,
                now),
            CreateField(
                "F5B",
                "Sân 5B",
                "san-5b",
                "Sân 5 người",
                10,
                "Sân gần khu vực chờ, thuận tiện cho đội có trẻ em hoặc người đi cùng.",
                "/images/fields/san-5b.svg",
                "Ảnh minh họa Sân 5B",
                230000,
                zoneA,
                now),
            CreateField(
                "F5C",
                "Sân 5C",
                "san-5c",
                "Sân 5 người",
                10,
                "Sân 5 người thoáng gió cuối dãy Khu A, thích hợp đá giao hữu buổi tối.",
                "/images/fields/san-5a.svg",
                "Ảnh minh họa Sân 5C",
                240000,
                zoneA,
                now),
            CreateField(
                "F7A",
                "Sân 7A",
                "san-7a",
                "Sân 7 người",
                18,
                "Sân rộng cho đội 7 người, có đèn LED và khu vực khởi động riêng.",
                "/images/fields/san-7a.svg",
                "Ảnh minh họa Sân 7A",
                420000,
                zoneB,
                now),
            CreateField(
                "F7B",
                "Sân 7B",
                "san-7b",
                "Sân 7 người",
                18,
                "Sân 7 người trung tâm Khu B, mặt cỏ mới thay và lưới chắn cao.",
                "/images/fields/san-7a.svg",
                "Ảnh minh họa Sân 7B",
                400000,
                zoneB,
                now),
            CreateField(
                "F7C",
                "Sân 7C",
                "san-7c",
                "Sân 7 người",
                18,
                "Sân 7 người góc thoáng gần căng tin, tiện tổ chức giao lưu công ty.",
                "/images/fields/san-7a.svg",
                "Ảnh minh họa Sân 7C",
                430000,
                zoneB,
                now),
            CreateField(
                "F5V",
                "Sân 5 VIP",
                "san-5-vip",
                "Sân 5 người",
                12,
                "Sân 5 người có mái che toàn phần, đá ổn định kể cả khi trời mưa.",
                "/images/fields/san-5b.svg",
                "Ảnh minh họa Sân 5 VIP",
                320000,
                zoneC,
                now),
            CreateField(
                "F7V",
                "Sân 7 VIP",
                "san-7-vip",
                "Sân 7 người",
                18,
                "Sân 7 người tiêu chuẩn giải đấu, có mái che và khu ghế dự bị riêng.",
                "/images/fields/san-7a.svg",
                "Ảnh minh họa Sân 7 VIP",
                520000,
                zoneC,
                now),
            CreateField(
                "F11A",
                "Sân 11A",
                "san-11a",
                "Sân 11 người",
                26,
                "Sân lớn 11 người cho các trận giao hữu câu lạc bộ và giải phong trào.",
                "/images/fields/san-7a.svg",
                "Ảnh minh họa Sân 11A",
                850000,
                zoneC,
                now)
        ];
    }

    private static Field CreateField(
        string code,
        string name,
        string slug,
        string fieldType,
        int capacity,
        string description,
        string imagePath,
        string imageAlt,
        long eveningPrice,
        Guid zoneId,
        DateTimeOffset now)
    {
        var fieldId = Guid.NewGuid();
        var field = new Field(
            fieldId,
            code,
            name,
            slug,
            fieldType,
            capacity,
            description,
            "12 đường D5, Phường 25, Quận Bình Thạnh",
            """["Cỏ nhân tạo","Đèn LED","Gửi xe miễn phí","Khu vực thay đồ"]""",
            60,
            30,
            FieldStatus.Active,
            now);

        field.AssignZone(zoneId, now);

        field.ReplaceImages([
            new FieldImage(Guid.NewGuid(), fieldId, imagePath, imageAlt, 1, true, now)
        ]);

        field.ReplaceOperatingHours(Enumerable.Range(0, 7)
            .Select(day => new FieldOperatingHour(Guid.NewGuid(), fieldId, day, false, 360, 1380)));

        field.ReplacePricingRules([
            new PricingRule(Guid.NewGuid(), fieldId, "Giá ban ngày", PricingRuleType.Weekday, null, null, new DateOnly(2026, 1, 1), null, 360, 1080, eveningPrice - 50000, 10, true, now),
            new PricingRule(Guid.NewGuid(), fieldId, "Giá buổi tối", PricingRuleType.Weekday, null, null, new DateOnly(2026, 1, 1), null, 1080, 1380, eveningPrice, 20, true, now),
            new PricingRule(Guid.NewGuid(), fieldId, "Giá cuối tuần", PricingRuleType.Weekend, null, null, new DateOnly(2026, 1, 1), null, 360, 1380, eveningPrice + 50000, 30, true, now)
        ]);

        return field;
    }
}
