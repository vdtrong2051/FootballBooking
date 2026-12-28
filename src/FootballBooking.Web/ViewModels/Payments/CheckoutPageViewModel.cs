using FootballBooking.Application.Bookings;
using FootballBooking.Application.Payments;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Web.ViewModels.Payments;

public sealed class CheckoutPageViewModel
{
    public required BookingDetailDto Booking { get; init; }
    public long DepositRequiredAmount { get; init; }
    public required PaymentProgress Progress { get; init; }
    public string? VietQrImageUrl { get; init; }
    public string? LanDemoUrl { get; init; }
    public bool EnableLanDemo { get; init; }
    public bool BankConfigured { get; init; }
    public string? BankName { get; init; }
    public string? BankAccountNumber { get; init; }
    public string? BankAccountName { get; init; }
    public bool EnableDemoGateway { get; init; }
    /// <summary>A bank transfer the customer may have made just before the hold ran out.</summary>
    public bool CanReportLate => Progress.Stage is PaymentStage.HoldExpired or PaymentStage.Cancelled
        && Progress.Attempt is { Method: PaymentMethod.VietQr or PaymentMethod.BankTransfer,
            Status: PaymentAttemptStatus.Pending or PaymentAttemptStatus.Expired };
    public static string MethodName(PaymentMethod method) => method switch
    {
        PaymentMethod.VietQr => "VietQR",
        PaymentMethod.BankTransfer => "Chuyển khoản",
        PaymentMethod.Cash => "Tiền mặt tại sân",
        PaymentMethod.Card => "Thẻ/POS tại sân",
        PaymentMethod.MoMo => "MoMo (sandbox demo)",
        PaymentMethod.ZaloPay => "ZaloPay (sandbox demo)",
        _ => method.ToString()
    };
}
