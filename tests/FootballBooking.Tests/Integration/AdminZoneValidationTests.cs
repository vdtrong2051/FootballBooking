using FootballBooking.Application.Common.Security;
using FootballBooking.Domain.Users;
using FootballBooking.Infrastructure.Data;
using FootballBooking.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Text.RegularExpressions;

namespace FootballBooking.Tests.Integration;

public sealed class AdminZoneValidationTests
{
    [Fact]
    public async Task InvalidSortOrder_DisplaysOneErrorAndDoesNotCreateZone()
    {
        await using var app = await BookingWebApp.CreateAsync();
        using var owner = await app.LoginAsOwnerAsync();
        int countBefore;
        await using (var scope = app.Services.CreateAsyncScope())
            countBefore = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().FieldZones.CountAsync();

        var page = await BookingWebApp.SubmitAsync(owner, "/admin/zones", "/admin/zones/save",
            ("Code", "QA-INVALID"), ("Name", "Khu kiểm thử"), ("SortOrder", "abc"), ("IsActive", "true"));
        Assert.Single(Regex.Matches(page, "Dữ liệu phân khu chưa hợp lệ"));
        Assert.Contains("role=\"alert\"", page);
        await using var verify = app.Services.CreateAsyncScope();
        Assert.Equal(countBefore, await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().FieldZones.CountAsync());
    }

    [Fact]
    public async Task AdminAndCustomerForms_LoadValidationScriptsOnceInOrder()
    {
        await using var app = await BookingWebApp.CreateAsync();
        using var owner = await app.LoginAsOwnerAsync();
        foreach (var route in new[] { "/admin/services/create", "/admin/staff/create" })
            AssertValidationScripts(await BookingWebApp.GetPageAsync(owner, route));

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(ApplicationRoles.Customer))).Succeeded);
            var customer = new ApplicationUser
            {
                UserName = "form-test@example.com", Email = "form-test@example.com", FullName = "Khách kiểm thử",
                PhoneNumber = "0990000699", PhoneNumberConfirmed = true, AccountStatus = AccountStatus.Active
            };
            Assert.True((await users.CreateAsync(customer, "TestPassword1!")).Succeeded);
            Assert.True((await users.AddToRoleAsync(customer, ApplicationRoles.Customer)).Succeeded);
            Assert.True((await users.AddLoginAsync(customer,
                new UserLoginInfo("FootballBooking.Phone", customer.PhoneNumber, "Kiểm thử"))).Succeeded);
        }

        using var client = app.CreateClient();
        await BookingWebApp.SubmitAsync(client, "/account/login", "/account/login",
            ("Identifier", "form-test@example.com"), ("Password", "TestPassword1!"));
        foreach (var route in new[] { "/account/change-phone", "/account/profile", "/account/security" })
            AssertValidationScripts(await BookingWebApp.GetPageAsync(client, route));
    }

    private static void AssertValidationScripts(string html)
    {
        var scripts = new[]
        {
            "/lib/jquery/dist/jquery.min.js", "/lib/jquery-validation/dist/jquery.validate.min.js",
            "/lib/jquery-validation-unobtrusive/dist/jquery.validate.unobtrusive.min.js"
        };
        var positions = scripts.Select(script => html.IndexOf(script, StringComparison.Ordinal)).ToArray();
        Assert.All(scripts, script => Assert.Single(Regex.Matches(html, Regex.Escape(script))));
        Assert.True(positions[0] < positions[1] && positions[1] < positions[2]);
    }
}
