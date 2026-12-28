using System.Net;
using System.Text.Json;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;
using FootballBooking.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FootballBooking.Tests.Integration;

/// <summary>What the customer is told between sending a deposit and staff confirming, or refunding, it.</summary>
public sealed class DepositNoticeAndRefundTests
{
    private const string Waiting = "Bạn đã báo chuyển khoản thành công";
    private const string Confirmed = "Nhân viên đã xác nhận tiền cọc";
    private const string RefundComing = "Nhân viên sẽ kiểm tra và hoàn lại";

    private static readonly Dictionary<string, string> Bank = new()
    {
        ["Payments:EnableRealBankQr"] = "true",
        ["Payments:BankBin"] = "970436",
        ["Payments:AccountNumber"] = "0123456789",
        ["Payments:AccountName"] = "SAN BONG AN PHU"
    };

    [Fact]
    public async Task DepositRecordedOnTheBookingPage_ReplacesTheQrWithAConfirmation()
    {
        await using var app = await BookingWebApp.CreateAsync(Bank);
        using var customer = app.CreateClient();
        using var owner = await app.LoginAsOwnerAsync();
        var (booking, checkout) = await BookAndShowQrAsync(app, customer);
        var attempt = await app.FindAttemptAsync(booking.Id);
        var before = await StateAsync(customer, checkout);

        await RecordDepositAsync(owner, booking);

        // The open page polls this value and reloads when it changes.
        Assert.NotEqual(before, await StateAsync(customer, checkout));
        var page = await BookingWebApp.GetPageAsync(customer, checkout);
        Assert.Contains(Confirmed, page);
        Assert.DoesNotContain("img.vietqr.io", page);
        Assert.DoesNotContain("không còn giữ sân", page);
        Assert.Contains(Confirmed, await BookingWebApp.GetPageAsync(customer, $"/booking/success/{booking.BookingCode}"));
        // Nothing left to confirm a second time.
        Assert.DoesNotContain($"/attempts/{attempt.Id}/", await BookingWebApp.GetPageAsync(owner, "/admin/payments"));

        // Bookings paid before this was fixed still have an open attempt in the database.
        await using (var scope = app.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().PaymentAttempts
                .ExecuteUpdateAsync(x => x.SetProperty(a => a.Status, PaymentAttemptStatus.Pending));
        Assert.Contains(Confirmed, await BookingWebApp.GetPageAsync(customer, checkout));
        Assert.DoesNotContain($"/attempts/{attempt.Id}/", await BookingWebApp.GetPageAsync(owner, "/admin/payments"));
    }

    [Fact]
    public async Task ReportedTransfer_ReassuresTheCustomer_AndHoldsTheFieldFor30Minutes()
    {
        await using var app = await BookingWebApp.CreateAsync(Bank);
        using var customer = app.CreateClient();
        using var owner = await app.LoginAsOwnerAsync();
        var (booking, checkout) = await BookAndShowQrAsync(app, customer);
        Assert.Contains("Tôi đã chuyển khoản", await BookingWebApp.GetPageAsync(customer, checkout));

        app.Clock.Advance(5);
        var page = await ReportAsync(customer, checkout);

        Assert.Contains(Waiting, page);
        Assert.Contains("đợi nhân viên xác nhận đặt cọc", page);
        Assert.DoesNotContain("img.vietqr.io", page); // must not pay twice
        var held = await app.FindBookingAsync(x => x.Id == booking.Id);
        // A customer's word is not a payment.
        Assert.Equal(BookingStatus.PendingPayment, held.Status);
        Assert.Equal(0, held.PaidAmount);
        Assert.InRange((held.ExpiresAtUtc!.Value - app.Clock.UtcNow).TotalMinutes, 29, 30.1);

        // Pressing again, or picking another method, neither prolongs the hold nor loses the report.
        app.Clock.Advance(10);
        Assert.Contains(Waiting, await ReportAsync(customer, checkout));
        await BookingWebApp.SubmitAsync(customer, "/booking/lookup", checkout + "/start", ("method", "Cash"));
        Assert.Contains(Waiting, await BookingWebApp.GetPageAsync(customer, checkout));
        Assert.Equal(held.ExpiresAtUtc, (await app.FindBookingAsync(x => x.Id == booking.Id)).ExpiresAtUtc);

        var details = await BookingWebApp.GetPageAsync(owner, $"/admin/bookings/{booking.Id}");
        Assert.Contains("Khách báo đã chuyển khoản", details);
        app.Clock.Advance(19);
        await RecordDepositAsync(owner, booking);
        Assert.Equal(BookingStatus.Confirmed, (await app.FindBookingAsync(x => x.Id == booking.Id)).Status);
        Assert.Contains(Confirmed, await BookingWebApp.GetPageAsync(customer, checkout));
    }

    [Fact]
    public async Task StaffTooSlow_FreesTheField_AndRefundsTheDeposit()
    {
        await using var app = await BookingWebApp.CreateAsync(Bank);
        using var customer = app.CreateClient();
        using var owner = await app.LoginAsOwnerAsync();
        var (booking, checkout) = await BookAndShowQrAsync(app, customer);
        var attempt = await app.FindAttemptAsync(booking.Id);
        var deposit = BookingWebApp.DepositOf(booking);
        await ReportAsync(customer, checkout);

        app.Clock.Advance(31);
        var page = await BookingWebApp.GetPageAsync(customer, checkout);
        Assert.Contains(RefundComing, page);
        Assert.DoesNotContain(Waiting, page);

        // Too late to confirm: the field may already belong to someone else.
        await RecordDepositAsync(owner, booking);
        Assert.Equal(BookingStatus.Expired, (await app.FindBookingAsync(x => x.Id == booking.Id)).Status);
        using var other = app.CreateClient();
        await BookingWebApp.SubmitAsync(other, "/booking", "/booking", BookingForm(booking));
        Assert.Equal(BookingStatus.PendingPayment, (await app.FindBookingAsync(x => x.StartMinute == 480 && x.Id != booking.Id)).Status);

        Assert.Contains("Số tài khoản phải có 6 đến 19 chữ hoặc số", await RefundAccountAsync(customer, checkout, "12"));
        Assert.Contains("9704000011", await RefundAccountAsync(customer, checkout, "9704 0000 11"));
        var payments = await BookingWebApp.GetPageAsync(owner, "/admin/payments");
        Assert.Contains("Chờ hoàn tiền", payments);
        Assert.Contains("ACB · 9704000011 · NGUYEN VAN A", payments);

        var refund = $"/admin/payments/attempts/{attempt.Id}/refund";
        Assert.Contains("Cần mã giao dịch", await BookingWebApp.SubmitAsync(owner, "/admin/payments", refund,
            ("refundReference", "1"), ("amount", deposit.ToString())));
        Assert.Contains("Đã ghi nhận hoàn tiền", await BookingWebApp.SubmitAsync(owner, "/admin/payments", refund,
            ("refundReference", "FTREFUND001"), ("amount", deposit.ToString())));
        // A double click must not refund twice.
        await BookingWebApp.SubmitAsync(owner, "/admin/payments", refund,
            ("refundReference", "FTREFUND002"), ("amount", deposit.ToString()));

        var closed = await app.FindBookingAsync(x => x.Id == booking.Id);
        Assert.Equal((BookingStatus.Expired, PaymentStatus.Refunded, deposit, deposit),
            (closed.Status, closed.PaymentStatus, closed.PaidAmount, closed.RefundedAmount));
        Assert.Equal(2, (await app.ListPaymentsAsync(booking.Id)).Count);
        var refunded = await BookingWebApp.GetPageAsync(customer, checkout);
        Assert.Contains("đã được hoàn lại", refunded);
        Assert.Contains("FTREFUND001", refunded);
    }

    [Fact]
    public async Task WrongAmount_IsExplainedToTheCustomer_AndWaitsForARefund()
    {
        await using var app = await BookingWebApp.CreateAsync(Bank);
        using var customer = app.CreateClient();
        using var owner = await app.LoginAsOwnerAsync();
        var (booking, checkout) = await BookAndShowQrAsync(app, customer);
        var attempt = await app.FindAttemptAsync(booking.Id);
        await ReportAsync(customer, checkout);

        await BookingWebApp.SubmitAsync(owner, "/admin/payments", $"/admin/payments/attempts/{attempt.Id}/confirm",
            ("externalReference", "FTWRONG001"), ("receivedAmount", "10000"));

        Assert.Equal(BookingStatus.PendingPayment, (await app.FindBookingAsync(x => x.Id == booking.Id)).Status);
        Assert.Contains("không khớp với tiền cọc", await BookingWebApp.GetPageAsync(customer, checkout));
        var payments = await BookingWebApp.GetPageAsync(owner, "/admin/payments");
        Assert.Contains("FTWRONG001", payments);
        Assert.Contains($"/attempts/{attempt.Id}/refund", payments);
    }

    [Fact]
    public async Task MoneyNeverArrived_StaffCloseTheRequestWithoutTouchingTheLedger()
    {
        await using var app = await BookingWebApp.CreateAsync(Bank);
        using var customer = app.CreateClient();
        using var owner = await app.LoginAsOwnerAsync();
        var (booking, checkout) = await BookAndShowQrAsync(app, customer);
        var attempt = await app.FindAttemptAsync(booking.Id);
        await ReportAsync(customer, checkout);
        app.Clock.Advance(31);

        var close = $"/admin/payments/attempts/{attempt.Id}/not-received";
        Assert.Contains("Đã đóng yêu cầu", await BookingWebApp.SubmitAsync(owner, "/admin/payments", close));

        Assert.Empty(await app.ListPaymentsAsync(booking.Id));
        Assert.Contains("không tìm thấy khoản tiền", await BookingWebApp.GetPageAsync(customer, checkout));
    }

    [Theory]
    [InlineData(false)] // pressed the button after the 10-minute hold ran out
    [InlineData(true)]  // staff cancelled while the customer was waiting
    public async Task PaidButNoLongerBooked_GoesStraightToRefund(bool cancelledByStaff)
    {
        await using var app = await BookingWebApp.CreateAsync(Bank);
        using var customer = app.CreateClient();
        using var owner = await app.LoginAsOwnerAsync();
        var (booking, checkout) = await BookAndShowQrAsync(app, customer);
        if (cancelledByStaff)
        {
            await ReportAsync(customer, checkout);
            await BookingWebApp.SubmitAsync(owner, $"/admin/bookings/{booking.Id}", $"/admin/bookings/{booking.Id}/cancel", ("Reason", "Sân hỏng"));
        }
        else
        {
            app.Clock.Advance(11);
            Assert.Contains("Tôi đã chuyển khoản", await BookingWebApp.GetPageAsync(customer, checkout));
            await ReportAsync(customer, checkout);
        }

        Assert.Contains(RefundComing, await BookingWebApp.GetPageAsync(customer, checkout));
        Assert.Contains("Chờ hoàn tiền", await BookingWebApp.GetPageAsync(owner, "/admin/payments"));
        Assert.Equal(cancelledByStaff ? BookingStatus.Cancelled : BookingStatus.Expired,
            (await app.FindBookingAsync(x => x.Id == booking.Id)).Status);
    }

    [Fact]
    public async Task StrangersCannotReportOrRedirectARefund_ButMayLookUpItsStatus()
    {
        await using var app = await BookingWebApp.CreateAsync(Bank);
        using var customer = app.CreateClient();
        var (booking, checkout) = await BookAndShowQrAsync(app, customer);
        using var stranger = app.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, await PostStatusAsync(stranger, checkout + "/reported"));
        await ReportAsync(customer, checkout);
        app.Clock.Advance(31);
        Assert.Equal(HttpStatusCode.NotFound, await PostStatusAsync(stranger, checkout + "/refund-account",
            ("bankName", "ACB"), ("accountNumber", "9704000011"), ("accountName", "KE GIAN")));

        var lookup = await BookingWebApp.SubmitAsync(stranger, "/booking/lookup", "/booking/lookup",
            ("BookingCode", booking.BookingCode), ("CustomerPhone", "0901234567"));
        Assert.Contains(RefundComing, lookup);
        Assert.DoesNotContain("refund-account", lookup);
    }

    private static async Task<(Booking Booking, string Checkout)> BookAndShowQrAsync(BookingWebApp app, HttpClient customer)
    {
        var booking = await app.BookAsync(customer, 480);
        var checkout = $"/booking/pay/{booking.BookingCode}";
        Assert.Contains("img.vietqr.io", await BookingWebApp.SubmitAsync(customer, checkout, checkout + "/start", ("method", "VietQr")));
        return (booking, checkout);
    }

    private static Task<string> ReportAsync(HttpClient customer, string checkout)
        => BookingWebApp.SubmitAsync(customer, "/booking/lookup", checkout + "/reported");

    private static Task<string> RefundAccountAsync(HttpClient customer, string checkout, string number)
        => BookingWebApp.SubmitAsync(customer, checkout, checkout + "/refund-account",
            ("bankName", "ACB"), ("accountNumber", number), ("accountName", "nguyen van a"));

    private static Task<string> RecordDepositAsync(HttpClient owner, Booking booking)
        => BookingWebApp.SubmitAsync(owner, "/admin/payments", $"/admin/bookings/{booking.Id}/payments",
            ("Amount", BookingWebApp.DepositOf(booking).ToString()), ("Method", "VietQr"));

    private static (string, string)[] BookingForm(Booking like) =>
    [
        ("FieldId", like.FieldId.ToString()), ("BookingDateText", like.BookingDate.ToString("dd/MM/yyyy")),
        ("StartMinute", like.StartMinute.ToString()), ("DurationMinutes", "60"), ("CustomerName", "Khách sau"),
        ("CustomerPhone", "0907654321"), ("PreferredPaymentMethod", "Cash")
    ];

    private static async Task<string?> StateAsync(HttpClient customer, string checkout)
    {
        using var json = JsonDocument.Parse(await customer.GetStringAsync(checkout + "/status"));
        return json.RootElement.TryGetProperty("state", out var state) ? state.GetString() : null;
    }

    private static async Task<HttpStatusCode> PostStatusAsync(HttpClient client, string url, params (string Key, string Value)[] fields)
    {
        var token = System.Text.RegularExpressions.Regex.Match(await client.GetStringAsync("/booking/lookup"),
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        using var response = await client.PostAsync(url, new FormUrlEncodedContent(
            fields.Select(x => KeyValuePair.Create(x.Key, x.Value)).Append(KeyValuePair.Create("__RequestVerificationToken", token))));
        return response.StatusCode;
    }
}
