using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Tests.Integration;

/// <summary>Paying a deposit by VietQR or bank transfer, from the customer's page to staff confirmation.</summary>
public sealed class BankTransferCheckoutTests
{
    private static readonly Dictionary<string, string> Bank = new()
    {
        ["Payments:EnableRealBankQr"] = "true",
        ["Payments:BankBin"] = "970436",
        ["Payments:AccountNumber"] = "0123456789",
        ["Payments:AccountName"] = "SAN BONG AN PHU"
    };

    [Fact]
    public async Task VietQr_ShowsAccountDepositAndBookingCode_AndStaffConfirmationSecuresTheField()
    {
        await using var app = await BookingWebApp.CreateAsync(Bank);
        using var customer = app.CreateClient();
        var form = await BookingWebApp.GetPageAsync(customer, "/booking");
        Assert.Contains("value=\"VietQr\"", form);
        Assert.Contains("value=\"BankTransfer\"", form);
        var booking = await app.BookAsync(customer, 480);
        var deposit = BookingWebApp.DepositOf(booking);
        var content = booking.BookingCode.Replace("-", "");
        var checkout = $"/booking/pay/{booking.BookingCode}";

        var page = await BookingWebApp.SubmitAsync(customer, checkout, checkout + "/start", ("method", "VietQr"));

        Assert.Contains($"https://img.vietqr.io/image/970436-0123456789-compact2.png?amount={deposit}&addInfo={content}&accountName=SAN%20BONG%20AN%20PHU", page);
        AssertTransferDetails(page, content, deposit);
        // Showing a QR is not a payment.
        Assert.Equal(BookingStatus.PendingPayment, (await app.FindBookingAsync(x => x.Id == booking.Id)).Status);

        using var owner = await app.LoginAsOwnerAsync();
        Assert.Contains(content, await BookingWebApp.GetPageAsync(owner, "/admin/payments"));
        var attempt = await app.FindAttemptAsync(booking.Id);
        await BookingWebApp.SubmitAsync(owner, "/admin/payments", $"/admin/payments/attempts/{attempt.Id}/confirm",
            ("externalReference", "FT26360000001"), ("receivedAmount", deposit.ToString()));

        var confirmed = await app.FindBookingAsync(x => x.Id == booking.Id);
        Assert.Equal(BookingStatus.Confirmed, confirmed.Status);
        Assert.Equal(PaymentStatus.PartiallyPaid, confirmed.PaymentStatus);
        Assert.Equal(deposit, confirmed.PaidAmount);
    }

    [Fact]
    public async Task BankTransfer_ShowsTheSameDetailsWithoutAQrImage()
    {
        await using var app = await BookingWebApp.CreateAsync(Bank);
        using var customer = app.CreateClient();
        var booking = await app.BookAsync(customer, 480, PaymentMethod.BankTransfer);
        var checkout = $"/booking/pay/{booking.BookingCode}";

        var page = await BookingWebApp.SubmitAsync(customer, checkout, checkout + "/start", ("method", "BankTransfer"));

        AssertTransferDetails(page, booking.BookingCode.Replace("-", ""), BookingWebApp.DepositOf(booking));
        Assert.DoesNotContain("img.vietqr.io", page);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithoutAUsableAccount_BankMethodsAreNotOffered(bool enabledButIncomplete)
    {
        await using var app = await BookingWebApp.CreateAsync(enabledButIncomplete
            ? new Dictionary<string, string>(Bank) { ["Payments:BankBin"] = "" }
            : null);
        using var customer = app.CreateClient();

        var form = await BookingWebApp.GetPageAsync(customer, "/booking");
        Assert.DoesNotContain("value=\"VietQr\"", form);
        Assert.DoesNotContain("value=\"BankTransfer\"", form);
        Assert.Matches("<input[^>]*checked[^>]*value=\"Cash\"|<input[^>]*value=\"Cash\"[^>]*checked", form);

        // A form opened before the methods were turned off still posts VietQR.
        var booking = await app.BookAsync(customer, 480);
        Assert.Contains("Tiền mặt", booking.Note);
        var checkout = $"/booking/pay/{booking.BookingCode}";
        var page = await BookingWebApp.GetPageAsync(customer, checkout);
        Assert.DoesNotContain("value=\"VietQr\"", page);
        Assert.DoesNotContain("value=\"BankTransfer\"", page);
        Assert.Contains("VietQR và chuyển khoản hiện chưa sử dụng được", page);

        var forced = await BookingWebApp.SubmitAsync(customer, checkout, checkout + "/start", ("method", "VietQr"));
        Assert.Contains("VietQR và chuyển khoản hiện chưa sử dụng được", forced);
        Assert.DoesNotContain("img.vietqr.io", forced);
    }

    private static void AssertTransferDetails(string page, string content, long deposit)
    {
        Assert.Contains("0123456789", page);
        Assert.Contains("SAN BONG AN PHU", page);
        Assert.Contains($"Số tiền cọc của lần thanh toán này: {deposit / 1000}.000 ₫", page);
        Assert.Contains("Nội dung chuyển khoản", page);
        Assert.Contains(content, page);
        // One reference only: the internal attempt code must not compete with the transfer content.
        Assert.DoesNotContain("FBPAY", page);
    }
}
