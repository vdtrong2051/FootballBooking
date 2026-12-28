using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FootballBooking.Application.Common.Security;
using FootballBooking.Domain.Users;
using FootballBooking.Infrastructure.Data;
using FootballBooking.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace FootballBooking.Infrastructure.SeedData;

public sealed record S04DemoAccount(string Key, string Name, string Role, string? Phone, string[] Permissions)
{
    public string Email => $"s04.{Key}@example.com";
    public Guid Id => S04DemoProvisioner.StableId($"user:{Key}");
}

public sealed class S04DemoProvisioner(ApplicationDbContext db, UserManager<ApplicationUser> users,
    RoleManager<IdentityRole<Guid>> roles, IConfiguration configuration)
{
    public static readonly S04DemoAccount[] Accounts =
    [
        new("customer01", "Nguyễn Minh Tuấn", ApplicationRoles.Customer, "0990000101", []),
        new("customer02", "Trần Quốc Huy", ApplicationRoles.Customer, "0990000102", []),
        new("customer03", "Lê Hoàng Nam", ApplicationRoles.Customer, "0990000103", []),
        new("customer04", "Phạm Ngọc Ánh", ApplicationRoles.Customer, "0990000104", []),
        new("customer05", "Đặng Minh Khang", ApplicationRoles.Customer, "0990000105", []),
        new("staff01", "Lê Thu Hà", ApplicationRoles.Staff, null, [StaffPermissions.ManageSchedule]),
        new("staff02", "Võ Quốc Bảo", ApplicationRoles.Staff, null, [StaffPermissions.ManagePayments])
    ];

    public static Guid StableId(string key)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"footballbooking:s04-v1:{key}")));
        return Guid.ParseExact(hash[..32], "N");
    }

    public async Task ProvisionAsync(CancellationToken ct = default)
    {
        var connection = new MySqlConnectionStringBuilder(db.Database.GetDbConnection().ConnectionString);
        var expected = configuration["S04Demo:ExpectedDatabase"];
        var local = connection.Server is "localhost" or "127.0.0.1";
        var isIsolatedDemoName = expected is not null
            && expected.StartsWith("football_booking_", StringComparison.OrdinalIgnoreCase)
            && expected.Contains("demo", StringComparison.OrdinalIgnoreCase);
        var isConfirmedPrimaryDemo = string.Equals(expected, "football_booking", StringComparison.OrdinalIgnoreCase)
            && configuration.GetValue<bool>("S04Demo:ConfirmDemoTarget");
        if (!configuration.GetValue<bool>("S04Demo:AllowIsolatedTarget")
            || string.IsNullOrWhiteSpace(expected) || connection.Database != expected
            || (!isIsolatedDemoName && !isConfirmedPrimaryDemo)
            || (!local && !configuration.GetValue<bool>("S04Demo:AllowRemote")))
            throw new InvalidOperationException("Đích S04 phải là cơ sở dữ liệu trình diễn đã xác nhận.");

        var passwords = Accounts.Select(a => configuration[$"S04Demo:Passwords:{a.Key}"])
            .Where(p => !string.IsNullOrEmpty(p)).ToArray();
        if (passwords.Distinct(StringComparer.Ordinal).Count() != passwords.Length)
            throw new InvalidOperationException("Mật khẩu thử nghiệm phải riêng biệt.");

        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await ProvisionAccountsAsync(ct);
        });
    }

    private async Task ProvisionAccountsAsync(CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var account in Accounts)
        {
            var byEmail = await users.FindByEmailAsync(account.Email);
            var byId = await users.FindByIdAsync(account.Id.ToString());
            if ((byEmail is not null && byEmail.Id != account.Id)
                || (byId is not null && !string.Equals(byId.Email, account.Email, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"Xung đột định danh {account.Key}.");

            var user = byId;
            if (user is not null && await users.HasPasswordAsync(user))
            {
                var assigned = await users.GetRolesAsync(user);
                var permissions = (await users.GetClaimsAsync(user))
                    .Where(c => c.Type == StaffPermissions.ClaimType).Select(c => c.Value).Order().ToArray();
                if (user.AccountStatus != AccountStatus.Active || assigned.Count != 1 || assigned[0] != account.Role
                    || !permissions.SequenceEqual(account.Permissions.Order()))
                    throw new InvalidOperationException($"Quyền của {account.Key} khác bản kê. Cần kiểm tra thủ công.");
                continue;
            }

            var password = configuration[$"S04Demo:Passwords:{account.Key}"];
            if (string.IsNullOrWhiteSpace(password) || password.Length < 12)
                throw new InvalidOperationException($"Thiếu mật khẩu riêng đủ dài cho {account.Key}.");
            if (!await roles.RoleExistsAsync(account.Role))
                Check(await roles.CreateAsync(new IdentityRole<Guid>(account.Role)), account.Key);

            if (user is null)
            {
                user = new ApplicationUser
                {
                    Id = account.Id, UserName = account.Email, Email = account.Email, FullName = account.Name,
                    PhoneNumber = account.Phone, PhoneNumberConfirmed = account.Phone is not null,
                    EmailConfirmed = true, AccountStatus = AccountStatus.Active,
                    CreatedAtUtc = DateTimeOffset.UtcNow, UpdatedAtUtc = DateTimeOffset.UtcNow
                };
                Check(await users.CreateAsync(user, password), account.Key);
            }
            else
            {
                // Only activate an unprovisioned placeholder from the shared SQL.
                if (user.AccountStatus != AccountStatus.Inactive || user.EmailConfirmed
                    || (await users.GetRolesAsync(user)).Count != 0)
                    throw new InvalidOperationException($"Tài khoản {account.Key} không phải bản ghi chờ cấp quyền.");
                user.AccountStatus = AccountStatus.Active;
                user.EmailConfirmed = true;
                user.PhoneNumberConfirmed = account.Phone is not null;
                user.UpdatedAtUtc = DateTimeOffset.UtcNow;
                Check(await users.AddPasswordAsync(user, password), account.Key);
            }

            Check(await users.AddToRoleAsync(user, account.Role), account.Key);
            if (account.Phone is not null)
                Check(await users.AddLoginAsync(user, new UserLoginInfo("FootballBooking.Phone", account.Phone, "S04 demo")), account.Key);
            foreach (var permission in account.Permissions)
                Check(await users.AddClaimAsync(user, new Claim(StaffPermissions.ClaimType, permission)), account.Key);
        }
        await transaction.CommitAsync(ct);
    }

    private static void Check(IdentityResult result, string key)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException($"Không thể cấp tài khoản {key} ({string.Join(", ", result.Errors.Select(e => e.Code))}).");
    }
}
