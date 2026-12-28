using System.Text.RegularExpressions;
using FootballBooking.Infrastructure.Data;
using FootballBooking.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FootballBooking.Tests.Integration;

public sealed class ContentCleanupTests
{
    [Fact]
    public async Task Contact_ShowsNoMadeUpDetailsAndNoFormThatSendsNothing()
    {
        await using var app = await BookingWebApp.CreateAsync();
        using var client = app.CreateClient();

        var page = await BookingWebApp.GetPageAsync(client, "/contact");

        Assert.DoesNotContain("<form", page);
        Assert.DoesNotContain("Nguyễn Minh Tuấn", page);
        Assert.DoesNotContain("phiên bản phát triển", page);
        Assert.DoesNotContain("0901 234 567", page);
        Assert.Contains("href=\"/booking/lookup\"", page);
    }

    [Theory]
    [InlineData("/admin/bookings", "Quản trị|Lịch đặt sân")]
    [InlineData("/admin/bookings/create", "Quản trị|Lịch đặt sân|Tạo booking")]
    [InlineData("/admin/staff", "Quản trị|Nhân viên & Bảng lương")]
    [InlineData("/admin/staff/create", "Quản trị|Nhân viên|Thêm nhân viên")]
    public async Task AdminBreadcrumb_NamesEachLevelOnce(string url, string expected)
    {
        await using var app = await BookingWebApp.CreateAsync();
        using var client = await app.LoginAsOwnerAsync();

        var page = await BookingWebApp.GetPageAsync(client, url);

        var nav = Regex.Match(page, "<nav[^>]*aria-label=\"Đường dẫn\">(.*?)</nav>", RegexOptions.Singleline).Groups[1].Value;
        var labels = Regex.Matches(nav, "<(a|span)\\b[^>]*>([^<]+)</\\1>").Select(x => x.Groups[2].Value.Trim());
        Assert.Equal(expected.Split('|'), labels);
    }

    [Fact]
    public async Task AccountOverview_GreetsTheCustomerOnce()
    {
        await using var app = await BookingWebApp.CreateAsync();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "khach@test.local", Email = "khach@test.local", FullName = "Khách Quen" };
            Assert.True((await users.CreateAsync(user, "CustomerPassword1!")).Succeeded);
        }
        using var client = app.CreateClient();

        // Signing in lands on the overview, together with the "just signed in" banner.
        var page = await BookingWebApp.SubmitAsync(client, "/account/login?returnUrl=%2Faccount", "/account/login",
            ("Identifier", "khach@test.local"), ("Password", "CustomerPassword1!"), ("ReturnUrl", "/account"));

        Assert.Contains("Tổng quan tài khoản", page);
        Assert.Single(Regex.Matches(page, "Xin chào"));
    }

    [Fact]
    public async Task FieldDetails_ListOpeningHoursFromMondayToSunday()
    {
        await using var app = await BookingWebApp.CreateAsync();
        using var client = app.CreateClient();

        var page = await BookingWebApp.GetPageAsync(client, "/fields/san-5a");

        var days = Regex.Matches(page, ">(Thứ (?:hai|ba|tư|năm|sáu|bảy)|Chủ nhật)<").Select(x => x.Groups[1].Value);
        Assert.Equal(["Thứ hai", "Thứ ba", "Thứ tư", "Thứ năm", "Thứ sáu", "Thứ bảy", "Chủ nhật"], days);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/edit")]
    public async Task AdminFieldPages_ListOpeningHoursFromMondayToSunday(string page)
    {
        await using var app = await BookingWebApp.CreateAsync();
        using var client = await app.LoginAsOwnerAsync();
        Guid fieldId;
        await using (var scope = app.Services.CreateAsyncScope())
            fieldId = (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Fields.SingleAsync(x => x.Code == "F5A")).Id;

        var html = await BookingWebApp.GetPageAsync(client, $"/admin/fields/{fieldId}{page}");

        var days = Regex.Matches(html, "<span class=\"[^\"]*font-medium[^\"]*\">(Thứ (?:hai|ba|tư|năm|sáu|bảy)|Chủ nhật)</span>").Select(x => x.Groups[1].Value);
        Assert.Equal(["Thứ hai", "Thứ ba", "Thứ tư", "Thứ năm", "Thứ sáu", "Thứ bảy", "Chủ nhật"], days);
    }
}
