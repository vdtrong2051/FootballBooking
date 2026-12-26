using FootballBooking.Application;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Payments;
using FootballBooking.Application.Staff;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;
using FootballBooking.Infrastructure;
using FootballBooking.Infrastructure.Data;
using FootballBooking.Infrastructure.SeedData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace FootballBooking.Tests.Integration;

/// <summary>
/// Payment, match-day and reschedule/recurring workflows through their Application interfaces,
/// against the dedicated MySQL test database.
/// </summary>
public sealed class BookingWorkflowTests
{
    [Fact]
    public async Task ConcurrentBookings_SameFieldAndDate_OnlyOneHoldIsCreated()
    {
        await using var app = await TestApp.CreateAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<BookingCommandResult> Attempt() => app.UseAsync<IBookingService, BookingCommandResult>(async service =>
        {
            await gate.Task;
            return await service.CreateBookingAsync(new BookingCreateCommand(
                app.FieldId, Monday, 480, 540, "Khách kiểm thử", "0901234567", null, null, BookingSource.GuestWeb, null));
        });
        var first = Attempt();
        var second = Attempt();
        gate.SetResult();
        var results = await Task.WhenAll(first, second);
        Assert.Single(results, result => result.Succeeded);
        Assert.Single(results, result => !result.Succeeded);
    }

    private static readonly DateOnly Monday = new(2026, 7, 27);
    private static readonly BookingOperator Staff = new(Guid.NewGuid(), "Nhân viên trực", "Staff");

    [Fact]
    public async Task Payment_DepositConfirmsBooking_AndRepeatedConfirmationIsIdempotent()
    {
        await using var app = await TestApp.CreateAsync();
        var bookingId = await app.BookAsync(Monday, 480, 540);

        var started = await app.UseAsync<IPaymentAttemptService, PaymentAttemptResult>(s => s.StartAsync(bookingId, PaymentMethod.Cash));
        var again = await app.UseAsync<IPaymentAttemptService, PaymentAttemptResult>(s => s.StartAsync(bookingId, PaymentMethod.Cash));
        var confirmed = await app.ConfirmAsync(started.Attempt!.Id, "RECEIPT-001", 60_000);
        var repeated = await app.ConfirmAsync(started.Attempt.Id, "RECEIPT-001", 60_000);
        var otherReference = await app.ConfirmAsync(started.Attempt.Id, "RECEIPT-002", 60_000);

        Assert.Equal(60_000, started.Attempt.Amount);
        Assert.Equal(started.Attempt.Id, again.Attempt!.Id);
        Assert.Equal(PaymentAttemptStatus.Succeeded, confirmed.Attempt!.Status);
        Assert.True(repeated.Succeeded);
        Assert.False(otherReference.Succeeded);
        var booking = await app.GetBookingAsync(bookingId);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal(60_000, booking.PaidAmount);
        Assert.Single(await app.UseAsync<IPaymentAttemptService, IReadOnlyList<PaymentAttemptDto>>(s => s.ListForBookingAsync(bookingId)));
        Assert.Single(await app.UseAsync<IPaymentAttemptService, IReadOnlyList<PaymentAttemptDto>>(s => s.ListRecentAsync()));
    }

    [Fact]
    public async Task Payment_WrongAmountOrLateMoney_GoesToReconciliation()
    {
        await using var app = await TestApp.CreateAsync();
        var wrongId = await app.BookAsync(Monday, 480, 540);
        var lateId = await app.BookAsync(Monday, 600, 660);
        var wrong = await app.UseAsync<IPaymentAttemptService, PaymentAttemptResult>(s => s.StartAsync(wrongId, PaymentMethod.Cash));
        var late = await app.UseAsync<IPaymentAttemptService, PaymentAttemptResult>(s => s.StartAsync(lateId, PaymentMethod.Cash));

        var wrongAmount = await app.ConfirmAsync(wrong.Attempt!.Id, "RECEIPT-101", 10_000);
        var blocked = await app.UseAsync<IPaymentAttemptService, PaymentAttemptResult>(s => s.StartAsync(wrongId, PaymentMethod.Cash));
        app.Clock.UtcNow = app.Clock.UtcNow.AddMinutes(30);
        var lateMoney = await app.ConfirmAsync(late.Attempt!.Id, "RECEIPT-102", 60_000);

        Assert.Equal(PaymentAttemptStatus.NeedsReconciliation, wrongAmount.Attempt!.Status);
        Assert.False(blocked.Succeeded);
        Assert.Equal(PaymentAttemptStatus.NeedsReconciliation, lateMoney.Attempt!.Status);
        Assert.Equal(BookingStatus.Expired, (await app.GetBookingAsync(lateId)).Status);
        Assert.False((await app.UseAsync<IPaymentAttemptService, PaymentAttemptResult>(s => s.StartAsync(lateId, PaymentMethod.Cash))).Succeeded);
    }

    [Fact]
    public async Task MatchDay_CheckInStartExtendFinish_ChargesExtensionAndOvertime()
    {
        await using var app = await TestApp.CreateAsync();
        var bookingId = await app.BookConfirmedAsync(Monday, 480, 540);
        await app.BookConfirmedAsync(Monday, 600, 660);

        var tooEarly = await app.OperateAsync(s => s.CheckInAsync(bookingId, Staff));
        app.Clock.UtcNow = VietnamTime(Monday, 480);
        var notStaff = await app.OperateAsync(s => s.CheckInAsync(bookingId, new BookingOperator(Guid.NewGuid(), "Khách", "Customer")));
        var startBeforeCheckIn = await app.OperateAsync(s => s.StartAsync(bookingId, Staff));
        var checkIn = await app.OperateAsync(s => s.CheckInAsync(bookingId, Staff));
        var secondCheckIn = await app.OperateAsync(s => s.CheckInAsync(bookingId, Staff));
        var start = await app.OperateAsync(s => s.StartAsync(bookingId, Staff));
        var overlapping = await app.OperateAsync(s => s.ExtendAsync(bookingId, 630, Staff));
        var extend = await app.OperateAsync(s => s.ExtendAsync(bookingId, 570, Staff));
        app.Clock.UtcNow = VietnamTime(Monday, 590);
        var finish = await app.OperateAsync(s => s.FinishAsync(bookingId, Staff));

        Assert.False(tooEarly.Succeeded);
        Assert.False(notStaff.Succeeded);
        Assert.False(startBeforeCheckIn.Succeeded);
        Assert.True(checkIn.Succeeded, string.Join(" ", checkIn.Errors));
        Assert.False(secondCheckIn.Succeeded);
        Assert.True(start.Succeeded, string.Join(" ", start.Errors));
        Assert.False(overlapping.Succeeded);
        Assert.True(extend.Succeeded, string.Join(" ", extend.Errors));
        Assert.True(finish.Succeeded, string.Join(" ", finish.Errors));
        var booking = await app.GetBookingAsync(bookingId);
        Assert.Equal(BookingStatus.Completed, booking.Status);
        Assert.Equal(570, booking.EndMinute);
        // 200.000 court + 100.000 extension + 15 billed minutes of overtime at 200.000/h.
        Assert.Equal(350_000, booking.TotalAmount);
    }

    [Fact]
    public async Task Reschedule_RequiresOwnershipAndAcceptedQuote_AndIsLimited()
    {
        await using var app = await TestApp.CreateAsync();
        var customer = Guid.NewGuid();
        var bookingId = await app.BookConfirmedAsync(Monday, 480, 540, customer);
        await app.BookConfirmedAsync(Monday.AddDays(1), 600, 660);
        var request = new RescheduleRequest(bookingId, customer, false, Monday.AddDays(1), 480, 60);

        var stranger = await app.PreviewAsync(request with { CustomerUserId = Guid.NewGuid() });
        var taken = await app.PreviewAsync(request with { NewStartMinute = 600 });
        var preview = await app.PreviewAsync(request);
        var withoutQuote = await app.RescheduleAsync(request);
        var first = await app.RescheduleAsync(request with { ExpectedNewTotalAmount = preview.NewTotal });
        var second = await app.RescheduleAsync(request with { NewStartMinute = 720, ExpectedNewTotalAmount = preview.NewTotal });
        var third = await app.RescheduleAsync(request with { NewStartMinute = 840, ExpectedNewTotalAmount = preview.NewTotal });

        Assert.False(stranger.Succeeded);
        Assert.False(taken.Succeeded);
        Assert.True(preview.Succeeded, string.Join(" ", preview.Errors));
        Assert.Equal(200_000, preview.NewTotal);
        Assert.False(withoutQuote.Succeeded);
        Assert.True(first.Succeeded, string.Join(" ", first.Errors));
        Assert.True(second.Succeeded, string.Join(" ", second.Errors));
        Assert.False(third.Succeeded);
        var booking = await app.GetBookingAsync(bookingId);
        Assert.Equal(Monday.AddDays(1), booking.BookingDate);
        Assert.Equal(720, booking.StartMinute);
    }

    [Fact]
    public async Task Recurring_BooksEachWeek_ReportsConflicts_AndIsIdempotent()
    {
        await using var app = await TestApp.CreateAsync();
        var customer = Guid.NewGuid();
        await app.BookConfirmedAsync(Monday.AddDays(7), 480, 540);
        var request = new RecurringRequest(Guid.NewGuid(), customer, app.FieldId, Monday, 480, 60, 3,
            "Khách định kỳ", "0901234567", null);

        var created = await app.UseAsync<ICustomerBookingManagementService, RecurringOutcome>(s => s.CreateRecurringAsync(request));
        var repeated = await app.UseAsync<ICustomerBookingManagementService, RecurringOutcome>(s => s.CreateRecurringAsync(request));
        var stolen = await app.UseAsync<ICustomerBookingManagementService, RecurringOutcome>(
            s => s.CreateRecurringAsync(request with { CustomerUserId = Guid.NewGuid() }));
        var series = await app.UseAsync<ICustomerBookingManagementService, RecurringSeriesDto?>(s => s.GetSeriesAsync(request.SeriesId, customer));
        var hidden = await app.UseAsync<ICustomerBookingManagementService, RecurringSeriesDto?>(s => s.GetSeriesAsync(request.SeriesId, Guid.NewGuid()));
        var list = await app.UseAsync<ICustomerBookingManagementService, IReadOnlyList<RecurringSeriesSummaryDto>>(s => s.ListSeriesAsync(customer));

        Assert.True(created.Succeeded, string.Join(" ", created.Errors));
        Assert.True(repeated.Succeeded);
        Assert.False(stolen.Succeeded);
        Assert.Null(hidden);
        Assert.Equal(3, series!.Occurrences.Count);
        Assert.Equal(2, series.Occurrences.Count(x => x.BookingCode is not null));
        Assert.NotNull(series.Occurrences[1].Error);
        var summary = Assert.Single(list);
        Assert.Equal((2, 3), (summary.SuccessCount, summary.TotalCount));
    }

    [Fact]
    public async Task PaymentHistoryAndStaffActivity_OnlyCountTheOwnersRecords()
    {
        await using var app = await TestApp.CreateAsync();
        var customer = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var mine = await app.BookConfirmedAsync(Monday, 480, 540, customer);
        await app.BookConfirmedAsync(Monday, 600, 660);
        var counter = await app.BookAsync(Monday, 720, 780);
        var attempt = await app.UseAsync<IPaymentAttemptService, PaymentAttemptResult>(s => s.StartAsync(counter, PaymentMethod.Cash));
        await app.UseAsync<IPaymentAttemptService, PaymentAttemptResult>(
            s => s.ConfirmAsync(attempt.Attempt!.Id, "COUNTER-001", 60_000, staffId));

        var history = await app.UseAsync<ICustomerPaymentHistory, CustomerPaymentHistory>(s => s.GetAsync(customer));
        var activity = await app.UseAsync<IStaffActivityService, IReadOnlyDictionary<Guid, StaffMonthlyActivity>>(
            s => s.GetMonthlyActivityAsync([staffId], new DateOnly(2026, 7, 1)));

        Assert.Equal(mine, Assert.Single(history.ReceivedPayments).BookingId);
        Assert.Equal(mine, Assert.Single(history.Attempts).BookingId);
        Assert.Equal(new StaffMonthlyActivity(0, 60_000), activity[staffId]);
    }

    private static DateTimeOffset VietnamTime(DateOnly day, int minute)
        => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue).AddMinutes(minute), TimeSpan.FromHours(7)).ToUniversalTime();

    private sealed class MutableClock : ISystemClock
    {
        // Saturday 25/07/2026 07:00 in Vietnam.
        public DateTimeOffset UtcNow { get; set; } = new(2026, 7, 25, 0, 0, 0, TimeSpan.Zero);
    }

    private sealed class TestingEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "FootballBooking.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class TestApp : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;

        private TestApp(ServiceProvider provider, MutableClock clock)
        {
            _provider = provider;
            Clock = clock;
        }

        public MutableClock Clock { get; }
        public Guid FieldId { get; private set; }

        public static async Task<TestApp> CreateAsync()
        {
            await (await MySqlTestDatabase.CreateCleanContextAsync()).DisposeAsync();

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = MySqlTestDatabase.ConnectionString,
                    ["Database:ServerVersion"] = "8.0.46"
                })
                .Build();
            var clock = new MutableClock();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IHostEnvironment>(new TestingEnvironment());
            services.AddApplication(new BookingPolicyOptions());
            services.AddInfrastructure(configuration);
            services.RemoveAll<ISystemClock>();
            services.AddSingleton<ISystemClock>(clock);

            var app = new TestApp(services.BuildServiceProvider(validateScopes: true), clock);
            await using var scope = app._provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await new DevelopmentFieldSeeder(db, clock).SeedAsync();
            app.FieldId = (await db.Fields.SingleAsync(x => x.Code == "F5A")).Id;
            return app;
        }

        /// <summary>Each call gets its own scope, like one web request.</summary>
        public async Task<TResult> UseAsync<TService, TResult>(Func<TService, Task<TResult>> action)
            where TService : notnull
        {
            await using var scope = _provider.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<TService>());
        }

        public async Task<Guid> BookAsync(DateOnly day, int start, int end, Guid? customerUserId = null)
        {
            var result = await UseAsync<IBookingService, BookingCommandResult>(s => s.CreateBookingAsync(new BookingCreateCommand(
                FieldId, day, start, end, "Khách thử", "0901234567", null, null,
                customerUserId is null ? BookingSource.GuestWeb : BookingSource.CustomerAccount, null,
                CustomerUserId: customerUserId)));
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
            return result.BookingId!.Value;
        }

        public async Task<Guid> BookConfirmedAsync(DateOnly day, int start, int end, Guid? customerUserId = null)
        {
            var id = await BookAsync(day, start, end, customerUserId);
            var attempt = await UseAsync<IPaymentAttemptService, PaymentAttemptResult>(s => s.StartAsync(id, PaymentMethod.Cash));
            var confirmed = await ConfirmAsync(attempt.Attempt!.Id, "RC-" + id.ToString("N"), attempt.Attempt.Amount);
            Assert.True(confirmed.Succeeded, confirmed.Error);
            return id;
        }

        public Task<PaymentAttemptResult> ConfirmAsync(Guid attemptId, string reference, long amount)
            => UseAsync<IPaymentAttemptService, PaymentAttemptResult>(s => s.ConfirmAsync(attemptId, reference, amount, null));

        public Task<BookingCommandResult> OperateAsync(Func<IBookingOperationsService, Task<BookingCommandResult>> action)
            => UseAsync(action);

        public Task<ReschedulePreview> PreviewAsync(RescheduleRequest request)
            => UseAsync<ICustomerBookingManagementService, ReschedulePreview>(s => s.PreviewAsync(request));

        public Task<RescheduleOutcome> RescheduleAsync(RescheduleRequest request)
            => UseAsync<ICustomerBookingManagementService, RescheduleOutcome>(s => s.RescheduleAsync(request));

        public async Task<Booking> GetBookingAsync(Guid id)
        {
            await using var scope = _provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            return await db.Bookings.AsNoTracking().SingleAsync(x => x.Id == id);
        }

        public ValueTask DisposeAsync() => _provider.DisposeAsync();
    }
}
