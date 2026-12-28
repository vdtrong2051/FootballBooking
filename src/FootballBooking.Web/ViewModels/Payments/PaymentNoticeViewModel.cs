using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Formatting;
using FootballBooking.Application.Payments;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Web.ViewModels.Payments;

/// <summary>One sentence telling the customer where their deposit is. Null when there is nothing to announce.</summary>
public sealed record PaymentNoticeViewModel(string Title, string Message, string Tone)
{
    public static PaymentNoticeViewModel? For(BookingDetailDto booking, PaymentProgress progress)
    {
        var amount = progress.Attempt is null ? string.Empty
            : VietnameseDisplay.Money(progress.Attempt.ReportedAmount ?? progress.Attempt.Amount);
        return progress.Stage switch
        {
            PaymentStage.AwaitingConfirmation => new($"Bạn đã báo chuyển khoản thành công {amount}",
                $"Vui lòng đợi nhân viên xác nhận đặt cọc, chậm nhất lúc {VietnameseDisplay.BusinessTime(progress.Attempt!.ExpiresAtUtc):HH:mm}. Sân vẫn được giữ cho bạn. Nếu quá giờ này mà chưa được xác nhận, tiền cọc sẽ được hoàn lại.", "info"),
            PaymentStage.Confirmed when booking.Status == BookingStatus.Confirmed => new("Nhân viên đã xác nhận tiền cọc. Bạn đã đặt sân thành công!",
                $"Hẹn gặp bạn tại {booking.FieldName} lúc {VietnameseDisplay.Minute(booking.StartMinute)} ngày {VietnameseDisplay.Date(booking.BookingDate)}.", "success"),
            PaymentStage.RefundPending when progress.Attempt is { Status: PaymentAttemptStatus.NeedsReconciliation } wrong
                && wrong.ReportedAmount is { } received && received != wrong.Amount => new(
                $"Số tiền nhận được {amount} không khớp với tiền cọc {VietnameseDisplay.Money(wrong.Amount)}",
                "Sân chưa được xác nhận. Nhân viên sẽ kiểm tra và hoàn lại số tiền này. Bạn hãy nhập tài khoản nhận tiền hoàn hoặc liên hệ sân.", "warning"),
            PaymentStage.RefundPending => new("Rất tiếc, tiền cọc không được xác nhận kịp nên sân không còn được giữ",
                $"Nhân viên sẽ kiểm tra và hoàn lại {amount} cho bạn. Xin lỗi vì sự bất tiện này.", "warning"),
            PaymentStage.Refunded => new($"Tiền cọc {amount} đã được hoàn lại",
                $"Mã giao dịch hoàn tiền: {booking.Payments.LastOrDefault(x => x.PaymentType == PaymentRecordType.Refund)?.TransactionCode ?? "liên hệ nhân viên"}. Bạn có thể đặt lại khung giờ khác.", "success"),
            PaymentStage.TransferNotFound => new("Nhân viên không tìm thấy khoản tiền chuyển cho lượt đặt này",
                "Nếu tài khoản của bạn đã bị trừ tiền, hãy liên hệ sân và cung cấp mã giao dịch ngân hàng.", "danger"),
            _ => null
        };
    }
}
