using System.ComponentModel.DataAnnotations;
using System.Globalization;
using FootballBooking.Application.Common.Formatting;
using FootballBooking.Application.Fields;
using FootballBooking.Domain.Fields;

namespace FootballBooking.Web.Areas.Admin.ViewModels;

public sealed class FieldFormViewModel
{
    public Guid? Id { get; set; }

    [Display(Name = "Phân khu")]
    public Guid? ZoneId { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã sân.")]
    [StringLength(32, ErrorMessage = "Mã sân tối đa 32 ký tự.")]
    [Display(Name = "Mã sân")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập tên sân.")]
    [StringLength(120, ErrorMessage = "Tên sân tối đa 120 ký tự.")]
    [Display(Name = "Tên sân")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập đường dẫn công khai.")]
    [StringLength(140, ErrorMessage = "Đường dẫn công khai tối đa 140 ký tự.")]
    [Display(Name = "Đường dẫn công khai")]
    public string Slug { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập loại sân.")]
    [StringLength(60, ErrorMessage = "Loại sân tối đa 60 ký tự.")]
    [Display(Name = "Loại sân")]
    public string FieldType { get; set; } = string.Empty;

    [Range(1, 200, ErrorMessage = "Sức chứa phải từ 1 đến 200 người.")]
    [Display(Name = "Sức chứa (người)")]
    public int? Capacity { get; set; }

    [Display(Name = "Mô tả")]
    public string? Description { get; set; }

    [Display(Name = "Địa chỉ")]
    public string? Address { get; set; }

    [Display(Name = "Tiện ích")]
    public string AmenitiesText { get; set; } = string.Empty;

    [Range(15, 720, ErrorMessage = "Thời lượng tối thiểu phải từ 15 đến 720 phút.")]
    [Display(Name = "Thời lượng tối thiểu (phút)")]
    public int MinimumBookingMinutes { get; set; } = 60;

    [Range(15, 180, ErrorMessage = "Bước khung giờ phải từ 15 đến 180 phút.")]
    [Display(Name = "Bước khung giờ (phút)")]
    public int SlotStepMinutes { get; set; } = 30;

    [Display(Name = "Trạng thái")]
    public FieldStatus Status { get; set; } = FieldStatus.Active;

    public List<FieldImageFormViewModel> Images { get; set; } = [];
    public List<FieldOperatingHourFormViewModel> OperatingHours { get; set; } = [];
    public List<PricingRuleFormViewModel> PricingRules { get; set; } = [];

    public FieldEditorCommand ToCommand()
        => new(
            Code,
            Name,
            Slug,
            FieldType,
            Capacity,
            Description,
            Address,
            AmenitiesText.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
            MinimumBookingMinutes,
            SlotStepMinutes,
            Status,
            Images.Select(image => new FieldImageCommand(image.StoragePath, image.AltText, image.SortOrder, image.IsCover)).ToArray(),
            OperatingHours.Select(hour => new FieldOperatingHourCommand(hour.DayOfWeek, hour.IsClosed, hour.OpenMinute, hour.CloseMinute)).ToArray(),
            PricingRules.Select(rule => new PricingRuleCommand(rule.Name, rule.RuleType, rule.SpecificDate, rule.DayOfWeek, rule.EffectiveFrom, rule.EffectiveTo, rule.StartMinute, rule.EndMinute, rule.PricePerHour, rule.Priority, rule.IsActive)).ToArray(),
            ZoneId);

    public static FieldFormViewModel CreateDefault(DateOnly? businessToday = null)
    {
        var effectiveFrom = businessToday ?? VietnameseDisplay.BusinessDate(DateTimeOffset.UtcNow);
        return new()
        {
            Status = FieldStatus.Active,
            Address = "12 đường D5, Phường 25, Quận Bình Thạnh",
            AmenitiesText = "Cỏ nhân tạo, Đèn LED, Gửi xe miễn phí, Khu vực thay đồ",
            Images =
            [
                new() { StoragePath = "/images/fields/san-5a.svg", AltText = "Ảnh sân bóng", SortOrder = 1, IsCover = true }
            ],
            OperatingHours = Enumerable.Range(0, 7)
                .Select(day => new FieldOperatingHourFormViewModel
                {
                    DayOfWeek = day,
                    IsClosed = false,
                    OpenMinute = 360,
                    CloseMinute = 1380,
                    OpenTimeText = "06:00",
                    CloseTimeText = "23:00"
                })
                .ToList(),
            PricingRules =
            [
                new() { Name = "Giá ban ngày", RuleType = PricingRuleType.Weekday, EffectiveFrom = effectiveFrom, StartMinute = 360, EndMinute = 1080, StartTimeText = "06:00", EndTimeText = "18:00", PricePerHour = 200000, Priority = 10, IsActive = true },
                new() { Name = "Giá buổi tối", RuleType = PricingRuleType.Weekday, EffectiveFrom = effectiveFrom, StartMinute = 1080, EndMinute = 1380, StartTimeText = "18:00", EndTimeText = "23:00", PricePerHour = 250000, Priority = 20, IsActive = true }
            ]
        };
    }

    public static FieldFormViewModel FromDetail(FieldDetailDto detail)
        => new()
        {
            Id = detail.Id,
            ZoneId = detail.ZoneId,
            Code = detail.Code,
            Name = detail.Name,
            Slug = detail.Slug,
            FieldType = detail.FieldType,
            Capacity = detail.Capacity,
            Description = detail.Description,
            Address = detail.Address,
            AmenitiesText = string.Join(", ", detail.Amenities),
            MinimumBookingMinutes = detail.MinimumBookingMinutes,
            SlotStepMinutes = detail.SlotStepMinutes,
            Status = detail.Status,
            Images = detail.Images.Select(image => new FieldImageFormViewModel { StoragePath = image.StoragePath, AltText = image.AltText, SortOrder = image.SortOrder, IsCover = image.IsCover }).ToList(),
            OperatingHours = detail.OperatingHours.Select(hour => new FieldOperatingHourFormViewModel
            {
                DayOfWeek = hour.DayOfWeek,
                IsClosed = hour.IsClosed,
                OpenMinute = hour.OpenMinute,
                CloseMinute = hour.CloseMinute,
                OpenTimeText = hour.OpenMinute is null ? string.Empty : VietnameseDisplay.Minute(hour.OpenMinute.Value),
                CloseTimeText = hour.CloseMinute is null ? string.Empty : VietnameseDisplay.Minute(hour.CloseMinute.Value)
            }).ToList(),
            PricingRules = detail.PricingRules.Select(rule => new PricingRuleFormViewModel
            {
                Name = rule.Name,
                RuleType = rule.RuleType,
                SpecificDate = rule.SpecificDate,
                DayOfWeek = rule.DayOfWeek,
                EffectiveFrom = rule.EffectiveFrom,
                EffectiveTo = rule.EffectiveTo,
                StartMinute = rule.StartMinute,
                EndMinute = rule.EndMinute,
                StartTimeText = VietnameseDisplay.Minute(rule.StartMinute),
                EndTimeText = VietnameseDisplay.Minute(rule.EndMinute),
                PricePerHour = rule.PricePerHour,
                Priority = rule.Priority,
                IsActive = rule.IsActive
            }).ToList()
        };
}

public sealed class FieldImageFormViewModel
{
    public string StoragePath { get; set; } = string.Empty;
    public string? AltText { get; set; }
    [Range(0, 1000, ErrorMessage = "Thứ tự ảnh phải từ 0 đến 1000.")]
    public int SortOrder { get; set; }
    public bool IsCover { get; set; }
}

public sealed class FieldOperatingHourFormViewModel
{
    public int DayOfWeek { get; set; }
    public bool IsClosed { get; set; }
    [Range(0, 1440, ErrorMessage = "Giờ mở cửa phải từ 00:00 đến 24:00.")]
    public int? OpenMinute { get; set; }
    [Range(0, 1440, ErrorMessage = "Giờ đóng cửa phải từ 00:00 đến 24:00.")]
    public int? CloseMinute { get; set; }
    public string? OpenTimeText { get; set; }
    public string? CloseTimeText { get; set; }
}

public sealed class PricingRuleFormViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập tên bảng giá.")]
    public string Name { get; set; } = string.Empty;
    public PricingRuleType RuleType { get; set; } = PricingRuleType.Weekday;
    public DateOnly? SpecificDate { get; set; }
    public int? DayOfWeek { get; set; }
    public DateOnly EffectiveFrom { get; set; } = VietnameseDisplay.BusinessDate(DateTimeOffset.UtcNow);
    public DateOnly? EffectiveTo { get; set; }
    [Range(0, 1440, ErrorMessage = "Giờ bắt đầu phải từ 00:00 đến 24:00.")]
    public int StartMinute { get; set; }
    [Range(0, 1440, ErrorMessage = "Giờ kết thúc phải từ 00:00 đến 24:00.")]
    public int EndMinute { get; set; }
    public string? StartTimeText { get; set; }
    public string? EndTimeText { get; set; }
    [Range(1000, 100_000_000, ErrorMessage = "Giá mỗi giờ phải từ 1.000 ₫ đến 100.000.000 ₫.")]
    public long PricePerHour { get; set; }
    [Range(0, 1000, ErrorMessage = "Độ ưu tiên phải từ 0 đến 1000.")]
    public int Priority { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class FieldBlockFormViewModel
{
    public Guid FieldId { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập ngày khóa sân.")]
    public string BlockDateText { get; set; } = string.Empty;

    [Range(0, 1440, ErrorMessage = "Giờ bắt đầu khóa sân phải từ 00:00 đến 24:00.")]
    public int StartMinute { get; set; } = 1080;
    [Range(0, 1440, ErrorMessage = "Giờ kết thúc khóa sân phải từ 00:00 đến 24:00.")]
    public int EndMinute { get; set; } = 1200;
    public string? StartTimeText { get; set; } = "18:00";
    public string? EndTimeText { get; set; } = "20:00";
    public FieldBlockType BlockType { get; set; } = FieldBlockType.Maintenance;
    [StringLength(300, ErrorMessage = "Lý do khóa sân tối đa 300 ký tự.")]
    public string Reason { get; set; } = string.Empty;

    public DateOnly? ParseBlockDate()
        => DateOnly.TryParseExact(BlockDateText?.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var blockDate)
            ? blockDate
            : null;
}
