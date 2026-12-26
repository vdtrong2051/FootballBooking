using System.Globalization;
using FootballBooking.Application.Common.Formatting;
using FootballBooking.Application.Bookings;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Tests.Regression;

public sealed class UiDisplayTests
{
    [Fact]
    public void Promotion_form_round_trips_business_time_to_utc()
    {
        var start = new DateTimeOffset(2026, 12, 25, 20, 30, 0, TimeSpan.Zero);
        var end = start.AddDays(1);
        var promotion = new PromoCodeDto(Guid.NewGuid(), "SAN50", "Ưu đãi sân",
            Domain.Bookings.PromoDiscountType.FixedAmount, 50000, null, 0, start, end, null, null, true);
        var form = FootballBooking.Web.ViewModels.Bookings.PromotionFormViewModel.FromDto(promotion);
        Assert.Equal("2026-12-26T03:30", form.StartsAtText);
        Assert.Equal("2026-12-27T03:30", form.EndsAtText);
        Assert.Equal(start, form.ParseStartsAt());
        Assert.Equal(end, form.ParseEndsAt());
        form.StartsAtText = "2026-12-26T09:30";
        Assert.Equal(new DateTimeOffset(2026, 12, 26, 2, 30, 0, TimeSpan.Zero), form.ParseStartsAt());
    }

    [Theory]
    [InlineData(Domain.Bookings.PromoDiscountType.FixedAmount, 50000, "50.000 ₫")]
    [InlineData(Domain.Bookings.PromoDiscountType.Percentage, 1250, "12,5%")]
    [InlineData(Domain.Bookings.PromoDiscountType.FixedAmount, 0, "0 ₫")]
    public void Promotion_values_preserve_their_units(Domain.Bookings.PromoDiscountType type, long value, string expected)
        => Assert.Equal(expected, BookingLabels.PromotionDiscount(type, value));

    [Theory]
    [InlineData(Domain.Bookings.PaymentStatus.Unpaid, "Chưa thanh toán")]
    [InlineData(Domain.Bookings.PaymentStatus.PartiallyPaid, "Đã thanh toán một phần")]
    [InlineData(Domain.Bookings.PaymentStatus.Paid, "Đã thanh toán đủ")]
    [InlineData(Domain.Bookings.PaymentStatus.RefundPending, "Đang chờ hoàn tiền")]
    [InlineData(Domain.Bookings.PaymentStatus.PartiallyRefunded, "Đã hoàn tiền một phần")]
    [InlineData(Domain.Bookings.PaymentStatus.Refunded, "Đã hoàn tiền")]
    [InlineData(Domain.Bookings.PaymentStatus.Failed, "Thanh toán thất bại")]
    public void Payment_statuses_have_vietnamese_labels(Domain.Bookings.PaymentStatus status, string expected)
        => Assert.Equal(expected, BookingLabels.PaymentStatus(status));

    [Theory]
    [InlineData(Domain.Bookings.BookingStatus.PendingPayment, "Chờ thanh toán")]
    [InlineData(Domain.Bookings.BookingStatus.Confirmed, "Đã xác nhận")]
    [InlineData(Domain.Bookings.BookingStatus.CheckedIn, "Khách đã đến")]
    [InlineData(Domain.Bookings.BookingStatus.InProgress, "Đang sử dụng")]
    [InlineData(Domain.Bookings.BookingStatus.Completed, "Đã hoàn thành")]
    [InlineData(Domain.Bookings.BookingStatus.Cancelled, "Đã hủy")]
    [InlineData(Domain.Bookings.BookingStatus.NoShow, "Khách không đến")]
    [InlineData(Domain.Bookings.BookingStatus.Expired, "Đã hết hạn")]
    public void Booking_statuses_have_vietnamese_labels(Domain.Bookings.BookingStatus status, string expected)
        => Assert.Equal(expected, BookingLabels.Status(status));

    [Theory]
    [InlineData(Domain.Bookings.PaymentMethod.Cash, "Tiền mặt")]
    [InlineData(Domain.Bookings.PaymentMethod.Card, "Thẻ ngân hàng")]
    [InlineData(Domain.Bookings.PaymentMethod.BankTransfer, "Chuyển khoản")]
    [InlineData(Domain.Bookings.PaymentMethod.Online, "Trực tuyến")]
    [InlineData(Domain.Bookings.PaymentMethod.Other, "Khác")]
    [InlineData(Domain.Bookings.PaymentMethod.VietQr, "Quét mã VietQR")]
    [InlineData(Domain.Bookings.PaymentMethod.MoMo, "Ví MoMo")]
    [InlineData(Domain.Bookings.PaymentMethod.ZaloPay, "Ví ZaloPay")]
    public void Payment_methods_have_vietnamese_labels(Domain.Bookings.PaymentMethod method, string expected)
        => Assert.Equal(expected, BookingLabels.PaymentMethod(method));

    [Theory]
    [InlineData(Domain.Bookings.PaymentRecordStatus.Pending, "Chờ xử lý")]
    [InlineData(Domain.Bookings.PaymentRecordStatus.Succeeded, "Đã ghi nhận")]
    [InlineData(Domain.Bookings.PaymentRecordStatus.Failed, "Thất bại")]
    [InlineData(Domain.Bookings.PaymentRecordStatus.Cancelled, "Đã hủy")]
    public void Payment_records_have_vietnamese_labels(Domain.Bookings.PaymentRecordStatus status, string expected)
        => Assert.Equal(expected, BookingLabels.PaymentRecordStatus(status));

    [Theory]
    [InlineData(Domain.Bookings.PaymentRecordType.Payment, "Thu tiền")]
    [InlineData(Domain.Bookings.PaymentRecordType.Refund, "Hoàn tiền")]
    public void Payment_record_types_have_vietnamese_labels(Domain.Bookings.PaymentRecordType type, string expected)
        => Assert.Equal(expected, BookingLabels.PaymentRecordType(type));

    [Theory]
    [InlineData(Domain.Bookings.BookingStatus.PendingPayment, "warning")]
    [InlineData(Domain.Bookings.BookingStatus.Confirmed, "info")]
    [InlineData(Domain.Bookings.BookingStatus.CheckedIn, "active")]
    [InlineData(Domain.Bookings.BookingStatus.InProgress, "warning")]
    [InlineData(Domain.Bookings.BookingStatus.Completed, "success")]
    [InlineData(Domain.Bookings.BookingStatus.Cancelled, "danger")]
    [InlineData(Domain.Bookings.BookingStatus.NoShow, "neutral")]
    [InlineData(Domain.Bookings.BookingStatus.Expired, "neutral")]
    public void Schedule_tones_match_status(Domain.Bookings.BookingStatus status, string expected)
        => Assert.Equal(expected, BookingLabels.ScheduleTone(status));

    [Theory]
    [InlineData("vi-VN")]
    [InlineData("en-US")]
    [InlineData("")]
    public void Display_is_independent_of_current_culture(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal("200.000 ₫", VietnameseDisplay.Money(200000));
            Assert.Equal("1.500.000 ₫", VietnameseDisplay.Money(1500000));
            Assert.Equal("0 ₫", VietnameseDisplay.Money(0));
            Assert.Equal("-50.000 ₫", VietnameseDisplay.Discount(50000));
            Assert.Equal("0 ₫", VietnameseDisplay.Discount(0));
            Assert.Equal("-1.500.000 ₫", VietnameseDisplay.Money(-1500000));
            Assert.Equal("9.223.372.036.854.775.807 ₫", VietnameseDisplay.Money(long.MaxValue));
            Assert.Equal("25/07/2026", VietnameseDisplay.Date(new DateOnly(2026, 7, 25)));
            Assert.Equal("18:30", VietnameseDisplay.Minute(1110));
            Assert.Equal("26/12/2026 09:30", VietnameseDisplay.Timestamp(new DateTimeOffset(2026, 12, 26, 2, 30, 0, TimeSpan.Zero)));
            Assert.Equal("26/12/2026 03:30", VietnameseDisplay.Timestamp(new DateTimeOffset(2026, 12, 25, 20, 30, 0, TimeSpan.Zero)));
            Assert.Equal(new DateOnly(2026, 12, 26), VietnameseDisplay.BusinessDate(new DateTimeOffset(2026, 12, 25, 20, 30, 0, TimeSpan.Zero)));
            Assert.Equal("12,5%", VietnameseDisplay.Percentage(1250));
            Assert.Equal("2026-12-26T03:30", VietnameseDisplay.BusinessInput(new DateTimeOffset(2026, 12, 25, 20, 30, 0, TimeSpan.Zero)));
            Assert.Equal(new DateTimeOffset(2026, 12, 25, 20, 30, 0, TimeSpan.Zero),
                VietnameseDisplay.ParseBusinessInput("2026-12-26T03:30"));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [InlineData(PaymentAttemptStatus.Pending, "Chờ thanh toán")]
    [InlineData(PaymentAttemptStatus.Succeeded, "Đã xác minh")]
    [InlineData(PaymentAttemptStatus.Failed, "Thất bại")]
    [InlineData(PaymentAttemptStatus.Expired, "Hết hạn")]
    [InlineData(PaymentAttemptStatus.Cancelled, "Đã hủy")]
    [InlineData(PaymentAttemptStatus.NeedsReconciliation, "Cần đối soát")]
    public void Payment_attempts_have_vietnamese_labels(PaymentAttemptStatus status, string expected)
        => Assert.Equal(expected, BookingLabels.PaymentAttemptStatus(status));
}
