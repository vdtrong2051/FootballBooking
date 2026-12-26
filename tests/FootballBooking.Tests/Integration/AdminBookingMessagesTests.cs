using System.Text.RegularExpressions;
using FootballBooking.Domain.Bookings;

namespace FootballBooking.Tests.Integration;

/// <summary>Every action on the admin booking page must tell staff what happened, on the page they land on.</summary>
public sealed class AdminBookingMessagesTests
{
    [Fact]
    public async Task RejectedActions_ShowTheReasonInVietnamese()
    {
        await using var app = await BookingWebApp.CreateAsync();
        using var owner = await app.LoginAsOwnerAsync();
        var (id, page, deposit) = await BookAsync(app, owner, 480);

        AssertMessage("error", "Số tiền phải là số nguyên lớn hơn 0.", await PostAsync(owner, id, "payments", ("Amount", ""), ("Method", "Cash")));
        AssertMessage("error", "Số tiền vượt quá công nợ còn lại của booking.", await PostAsync(owner, id, "payments", ("Amount", "9000000"), ("Method", "Cash")));
        AssertMessage("error", "Mã giao dịch tối đa 100 ký tự.", await PostAsync(owner, id, "payments",
            ("Amount", deposit), ("Method", "Cash"), ("TransactionCode", new string('9', 101))));
        AssertMessage("error", "Ghi chú tối đa 500 ký tự.", await PostAsync(owner, id, "payments",
            ("Amount", deposit), ("Method", "Cash"), ("Note", new string('a', 501))));
        AssertMessage("error", "Vui lòng nhập lý do hủy.", await PostAsync(owner, id, "cancel", ("Reason", "")));
        AssertMessage("error", "Lý do hủy tối đa 500 ký tự.", await PostAsync(owner, id, "cancel", ("Reason", new string('a', 501))));

        await PostAsync(owner, id, "payments", ("Amount", deposit), ("Method", "Cash"));
        AssertMessage("error", "Chỉ được check-in từ 30 phút trước đến 15 phút sau giờ đặt.", await PostAsync(owner, id, "check-in"));
        AssertMessage("error", "Chỉ có thể ghi nhận khách không đến sau giờ bắt đầu và thời gian chờ theo chính sách.", await PostAsync(owner, id, "no-show"));
        Assert.Equal(BookingStatus.Confirmed, (await app.FindBookingAsync(x => x.Id == id)).Status);
        // Shown once: opening the page again starts clean.
        Assert.DoesNotContain("data-flash", await BookingWebApp.GetPageAsync(owner, page));
    }

    [Fact]
    public async Task SuccessfulActions_ConfirmWhatHappened()
    {
        await using var app = await BookingWebApp.CreateAsync();
        using var owner = await app.LoginAsOwnerAsync();
        var (played, _, deposit) = await BookAsync(app, owner, 480);
        var (cancelled, _, _) = await BookAsync(app, owner, 600);
        var (missed, _, missedDeposit) = await BookAsync(app, owner, 720);

        AssertMessage("success", "Đã ghi nhận thanh toán", await PostAsync(owner, played, "payments", ("Amount", deposit), ("Method", "Cash")));
        await PostAsync(owner, missed, "payments", ("Amount", missedDeposit), ("Method", "Cash"));
        AssertMessage("success", "Đã hủy booking.", await PostAsync(owner, cancelled, "cancel", ("Reason", "Khách báo bận")));

        app.Clock.MoveTo(BookingWebApp.Tomorrow, 480);
        AssertMessage("success", "Đã cập nhật trạng thái booking.", await PostAsync(owner, played, "check-in"));
        AssertMessage("success", "Đã cập nhật trạng thái booking.", await PostAsync(owner, played, "start"));
        AssertMessage("success", "Đã gia hạn sân", await PostAsync(owner, played, "extend", ("newEndMinute", "570")));
        AssertMessage("error", "", await PostAsync(owner, played, "extend", ("newEndMinute", "")));
        AssertMessage("success", "Đã xác nhận hoàn thành", await PostAsync(owner, played, "settlement/complete"));
        AssertMessage("success", "Đã ghi nhận thanh toán quyết toán.", await PostAsync(owner, played, "settlement/payments", ("Amount", "50000"), ("Method", "Cash")));

        app.Clock.MoveTo(BookingWebApp.Tomorrow, 740);
        AssertMessage("success", "Đã cập nhật trạng thái booking.", await PostAsync(owner, missed, "no-show"));
    }

    private static async Task<(Guid Id, string Page, string Deposit)> BookAsync(BookingWebApp app, HttpClient client, int startMinute)
    {
        var booking = await app.BookAsync(client, startMinute);
        return (booking.Id, $"/admin/bookings/{booking.Id}", BookingWebApp.DepositOf(booking).ToString());
    }

    private static Task<string> PostAsync(HttpClient client, Guid id, string action, params (string, string)[] fields)
        => BookingWebApp.SubmitAsync(client, $"/admin/bookings/{id}", $"/admin/bookings/{id}/{action}", fields);

    private static void AssertMessage(string kind, string text, string page)
    {
        var messages = Regex.Matches(page, "<div[^>]*data-flash=\"(\\w+)\".*?</div>", RegexOptions.Singleline);
        var message = Assert.Single(messages);
        Assert.Equal(kind, message.Groups[1].Value);
        Assert.Contains(text, message.Value);
        // Read out by screen readers, stays until staff close it.
        Assert.Contains(kind == "error" ? "role=\"alert\"" : "role=\"status\"", message.Value);
        Assert.Contains("aria-label=\"Đóng thông báo\"", message.Value);
    }
}
