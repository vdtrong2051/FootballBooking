using System.Security.Claims;
using FootballBooking.Application.Common.Security;
using FootballBooking.Infrastructure.SeedData;

namespace FootballBooking.Tests.Application;

public sealed class S04DemoAccountTests
{
    [Fact]
    public void ManifestHasStableDistinctIdentitiesAndRestrictedStaffPermissions()
    {
        var accounts = S04DemoProvisioner.Accounts;
        Assert.Equal(5, accounts.Count(a => a.Role == ApplicationRoles.Customer));
        Assert.Equal(2, accounts.Count(a => a.Role == ApplicationRoles.Staff));
        Assert.Equal(7, accounts.Select(a => a.Id).Distinct().Count());
        Assert.Equal(Guid.Parse("bafceb9b-b839-a59b-fe6d-7a8f86494261"),
            accounts.Single(a => a.Key == "customer05").Id);
        Assert.All(accounts, a => Assert.EndsWith("@example.com", a.Email));

        foreach (var account in accounts.Where(a => a.Role == ApplicationRoles.Staff))
        {
            var claims = new List<Claim> { new(ClaimTypes.Role, account.Role) };
            claims.AddRange(account.Permissions.Select(p => new Claim(StaffPermissions.ClaimType, p)));
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
            foreach (var permission in StaffPermissions.All)
                Assert.Equal(account.Permissions.Contains(permission), StaffPermissions.HasPermission(principal, permission));
            Assert.False(principal.IsInRole(ApplicationRoles.Owner));
        }
    }
}
