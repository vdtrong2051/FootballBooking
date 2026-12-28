using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Security;
using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Fields;
using FootballBooking.Application.Payments;
using FootballBooking.Application.Reports;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Fields;
using FootballBooking.Tests.Integration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FootballBooking.Tests.Web;

public sealed class ResponsiveUiTests
{
    [Fact]
    public async Task AccountSidebar_RendersAllSixTabsInWrappingGridFor390pxMobile()
    {
        // /account/help reads the real database, so this test cannot rely on an earlier one having created it.
        await (await MySqlTestDatabase.CreateCleanContextAsync()).DisposeAsync();
        await using var factory = CreateFactory(ApplicationRoles.Customer);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/account/help");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("grid-cols-2", html);
        Assert.DoesNotContain("flex gap-1 overflow-x-auto lg:flex-col", html);

        foreach (var tab in new[] { "Tổng quan", "Lịch đặt sân", "Thanh toán", "Hồ sơ", "Bảo mật", "Hỗ trợ" })
        {
            Assert.Contains(tab, html);
        }
    }

    [Theory]
    [InlineData("/admin/fields")]
    [InlineData("/admin/services")]
    [InlineData("/admin/promotions")]
    [InlineData("/admin/bookings")]
    public async Task AdminListPages_UseResponsiveCardTableMoneyNowrapAndActionCellMarkers(string route)
    {
        await using var factory = CreateFactory(ApplicationRoles.Owner);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(route);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("fb4c-responsive-table", html);
        Assert.Contains("data-label=", html);
        Assert.Contains("fb4c-money", html);
        Assert.Contains("fb4c-actions-cell", html);
    }

    private static WebApplicationFactory<Program> CreateFactory(string role)
    {
        var contentRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "FootballBooking.Web"));

        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseContentRoot(contentRoot);
                builder.ConfigureLogging(logging => logging.ClearProviders());
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IFieldService>();
                    services.AddSingleton<IFieldService, StubFieldService>();
                    services.RemoveAll<IFieldZoneService>();
                    services.AddSingleton<IFieldZoneService, StubZoneService>();
                    services.RemoveAll<IBookingService>();
                    services.AddSingleton<IBookingService, StubBookingService>();
                    services.RemoveAll<IReportStore>();
                    services.AddSingleton<IReportStore, StubReportStore>();

                    services.AddAuthentication(options =>
                    {
                        options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                        options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                        options.DefaultScheme = TestAuthHandler.SchemeName;
                    }).AddScheme<TestAuthOptions, TestAuthHandler>(TestAuthHandler.SchemeName, options =>
                    {
                        options.Role = role;
                    });
                });
            });
    }

    private sealed class TestAuthOptions : AuthenticationSchemeOptions
    {
        public string Role { get; set; } = ApplicationRoles.Owner;
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<TestAuthOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<TestAuthOptions>(options, logger, encoder)
    {
        public const string SchemeName = "ResponsiveTestScheme";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new(ClaimTypes.Name, "Test User"),
                new(ClaimTypes.Role, Options.Role)
            };
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
        }
    }

    private sealed class StubZoneService : IFieldZoneService
    {
        public Task<IReadOnlyList<FieldZoneDto>> ListAsync(bool includeInactive = false, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<FieldZoneDto>>([new(Guid.NewGuid(), "A", "Khu A", null, 1, true, 1, 1)]);
        public Task<bool> IsActiveAsync(Guid id, CancellationToken ct = default) => Task.FromResult(true);
        public Task<FieldZoneResult> SaveAsync(FieldZoneEditorCommand command, CancellationToken ct = default) => Task.FromResult(FieldZoneResult.Ok());
        public Task<FieldZoneResult> SetActiveAsync(Guid id, bool enabled, CancellationToken ct = default) => Task.FromResult(FieldZoneResult.Ok());
        public Task<FieldZoneResult> DeleteAsync(Guid id, CancellationToken ct = default) => Task.FromResult(FieldZoneResult.Ok());
    }

    private sealed class StubFieldService : IFieldService
    {
        private static readonly FieldSummaryDto SampleField = new(
            Guid.NewGuid(), "F5A", "Sân 5A", "san-5a", "Sân 5 người", 10, "12 D5",
            FieldStatus.Active, "/images/fields/old-trafford.jpg", "Sân 5A", 200000, [], Guid.NewGuid(), "Khu A");

        public Task<IReadOnlyList<FieldSummaryDto>> ListPublicFieldsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<FieldSummaryDto>>([SampleField]);
        public Task<IReadOnlyList<FieldSummaryDto>> ListAdminFieldsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<FieldSummaryDto>>([SampleField]);
        public Task<FieldDetailDto?> GetFieldDetailBySlugAsync(string slug, CancellationToken ct = default) => Task.FromResult<FieldDetailDto?>(null);
        public Task<FieldDetailDto?> GetFieldDetailByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult<FieldDetailDto?>(null);
        public Task<FieldCommandResult> CreateFieldAsync(FieldEditorCommand command, CancellationToken ct = default) => Task.FromResult(FieldCommandResult.Success(Guid.NewGuid()));
        public Task<FieldCommandResult> UpdateFieldAsync(Guid fieldId, FieldEditorCommand command, CancellationToken ct = default) => Task.FromResult(FieldCommandResult.Success(fieldId));
        public Task<FieldCommandResult> AddBlockAsync(FieldBlockCommand command, CancellationToken ct = default) => Task.FromResult(FieldCommandResult.Success(command.FieldId));
    }

    private sealed class StubBookingService : IBookingService
    {
        public Task<IReadOnlyList<BookingSlotDto>> GetAvailabilityAsync(Guid fieldId, DateOnly bookingDate, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<BookingSlotDto>>([]);
        public Task<IReadOnlyList<BookingSlotDto>> GetAvailabilityAsync(Guid fieldId, DateOnly bookingDate, int durationMinutes, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<BookingSlotDto>>([]);
        public Task<BookingPricePreviewDto> GetBookingQuoteAsync(BookingQuoteQuery query, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<PricingQuoteDto?> GetPricingQuoteAsync(Guid fieldId, DateOnly bookingDate, int startMinute, int endMinute, CancellationToken ct = default) => Task.FromResult<PricingQuoteDto?>(null);
        public Task<IReadOnlyList<ServiceItemDto>> ListActiveServicesAsync(CancellationToken ct = default) => ListAdminServicesAsync(ct);
        public Task<IReadOnlyList<ServiceItemDto>> ListAdminServicesAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<ServiceItemDto>>([new(Guid.NewGuid(), "BALL", "Thuê bóng", null, "quả", 30000, true, 20, true, 1)]);
        public Task<ServiceItemDto?> GetServiceAsync(Guid id, CancellationToken ct = default) => Task.FromResult<ServiceItemDto?>(null);
        public Task<BookingCommandResult> SaveServiceAsync(ServiceItemUpsertCommand command, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<BookingCommandResult> SetServiceActiveAsync(Guid id, bool isActive, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<PromoCodeDto>> ListActivePromotionsAsync(CancellationToken ct = default) => ListAdminPromotionsAsync(ct);
        public Task<IReadOnlyList<PromoCodeDto>> ListAdminPromotionsAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<PromoCodeDto>>([new(Guid.NewGuid(), "ANPHU50", "Giảm 50k", PromoDiscountType.FixedAmount, 50000, null, 200000, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30), 100, 1, true)]);
        public Task<PromoCodeDto?> GetPromotionAsync(Guid id, CancellationToken ct = default) => Task.FromResult<PromoCodeDto?>(null);
        public Task<BookingCommandResult> SavePromotionAsync(PromoCodeUpsertCommand command, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<BookingCommandResult> SetPromotionActiveAsync(Guid id, bool isActive, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<BookingCommandResult> CreateBookingAsync(BookingCreateCommand command, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<BookingDetailDto?> GetBookingByCodeAsync(string bookingCode, CancellationToken ct = default) => Task.FromResult<BookingDetailDto?>(null);
        public Task<BookingDetailDto?> LookupBookingAsync(BookingLookupQuery query, CancellationToken ct = default) => Task.FromResult<BookingDetailDto?>(null);
        public Task<IReadOnlyList<BookingSummaryDto>> ListCustomerBookingsAsync(Guid customerUserId, string? customerPhone, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<BookingSummaryDto>>([]);
        public Task<IReadOnlyList<BookingSummaryDto>> ListAdminBookingsAsync(DateOnly? bookingDate, Guid? fieldId, BookingStatus? status, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<BookingSummaryDto>>([new(Guid.NewGuid(), "FB-001", "Sân 5A", new DateOnly(2026, 12, 26), 1080, 1140, "Nguyễn Văn A", "0901234567", BookingStatus.Confirmed, PaymentStatus.PartiallyPaid, 300000, DateTimeOffset.UtcNow, Guid.NewGuid())]);
        public Task<IReadOnlyList<ScheduleEventDto>> ListScheduleEventsAsync(DateOnly startDate, DateOnly endDateExclusive, Guid? fieldId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ScheduleEventDto>>([]);
        public Task<IReadOnlyList<ScheduleEventDto>> ListScheduleEventsAsync(DateOnly startDate, DateOnly endDateExclusive, Guid? fieldId, BookingStatus? status, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ScheduleEventDto>>([]);
        public Task<BookingDetailDto?> GetAdminBookingAsync(Guid id, CancellationToken ct = default) => Task.FromResult<BookingDetailDto?>(null);
        public Task<BookingCommandResult> ChangeStatusAsync(Guid id, BookingStatus targetStatus, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<BookingCommandResult> RecordPaymentAsync(BookingPaymentCommand command, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<BookingCommandResult> CancelBookingAsync(BookingCancellationCommand command, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<BookingCommandResult> CancelPublicBookingAsync(PublicBookingCancellationCommand command, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class StubReportStore : IReportStore
    {
        public Task<IReadOnlyList<ReportBookingRecordDto>> ListBookingsAsync(DateOnly fromDate, DateOnly endExclusive, CancellationToken ct) => Task.FromResult<IReadOnlyList<ReportBookingRecordDto>>([]);
        public Task<IReadOnlyList<ReportFieldCapacityDto>> ListFieldCapacitiesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<ReportFieldCapacityDto>>([]);
        public Task<IReadOnlyList<ReportFieldBlockDto>> ListFieldBlocksAsync(DateOnly fromDate, DateOnly endExclusive, CancellationToken ct) => Task.FromResult<IReadOnlyList<ReportFieldBlockDto>>([]);
    }
}
