using System.Text.RegularExpressions;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Time;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Application.Payments;

/// <summary>Works under the same field/day lock as payments, so a deposit is either confirmed or refunded, never both.</summary>
public sealed class TransferRefundService(
    IPaymentAttemptStore store,
    IBookingWriteLock bookingLock,
    ISystemClock clock) : ITransferRefundService
{
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(5);

    public async Task ProcessOverdueAsync(CancellationToken ct = default)
    {
        foreach (var overdue in await store.ListOverdueTransfersAsync(clock.UtcNow, ct))
            await RunAsync(overdue.Id, (_, _) => Task.FromResult<string?>(null), ct); // Busy ones are picked up next time.
    }

    public async Task<PaymentAttemptResult> SetRefundAccountAsync(Guid bookingId, string? bankName, string? accountNumber,
        string? accountName, CancellationToken ct = default)
    {
        var bank = Clean(bankName);
        var holder = Clean(accountName).ToUpperInvariant();
        var number = Regex.Replace(accountNumber ?? string.Empty, @"\s", string.Empty);
        if (bank.Length is 0 or > 60) return PaymentAttemptResult.Fail("Vui lòng nhập tên ngân hàng (tối đa 60 ký tự).");
        if (!Regex.IsMatch(number, @"^[A-Za-z0-9]{6,19}\z")) return PaymentAttemptResult.Fail("Số tài khoản phải có 6 đến 19 chữ hoặc số.");
        if (holder.Length is 0 or > 100) return PaymentAttemptResult.Fail("Vui lòng nhập tên chủ tài khoản (tối đa 100 ký tự).");

        var candidate = (await store.ListLatestAttemptsAsync(bookingId, 20, ct))
            .FirstOrDefault(x => x.Status == PaymentAttemptStatus.TransferReported || x.AwaitsRefund);
        if (candidate is null) return PaymentAttemptResult.Fail("Booking này không có khoản tiền nào đang chờ hoàn.");
        return await RunAsync(candidate.Id, (_, attempt) =>
        {
            if (!attempt.AwaitsRefund)
                return Task.FromResult<string?>("Booking này không có khoản tiền nào đang chờ hoàn.");
            attempt.SetRefundAccount($"{bank} · {number} · {holder}", clock.UtcNow);
            return Task.FromResult<string?>(null);
        }, ct);
    }

    public Task<PaymentAttemptResult> CompleteAsync(Guid attemptId, string? refundReference, long amount, Guid? actorId, CancellationToken ct = default)
    {
        var reference = refundReference?.Trim() ?? string.Empty;
        if (reference.Length is < 6 or > 100 || amount <= 0)
            return Task.FromResult(PaymentAttemptResult.Fail("Cần mã giao dịch hoàn tiền (6 đến 100 ký tự) và số tiền lớn hơn 0."));
        return RunAsync(attemptId, async (booking, attempt) =>
        {
            if (!attempt.AwaitsRefund) return "Khoản này không còn chờ hoàn tiền.";
            if (await store.IsReferenceUsedAsync(reference, Guid.Empty, ct)) return "Mã giao dịch đã được ghi nhận trước đó.";
            var now = clock.UtcNow;
            // The late deposit was never in the ledger: record it coming in and going out so the totals stay true.
            store.AddPayment(booking.RecordPayment(PaymentRecordType.Payment, attempt.Method, amount,
                PaymentRecordStatus.Succeeded, attempt.ExternalReference, "Tiền cọc không dùng cho lượt đặt này, đã hoàn lại", actorId, now));
            store.AddPayment(booking.RecordPayment(PaymentRecordType.Refund, attempt.Method, amount,
                PaymentRecordStatus.Succeeded, reference, attempt.Note, actorId, now));
            // A wrong-amount transfer can be refunded while the hold is still running.
            if (booking.Status == BookingStatus.PendingPayment) booking.Cancel(now, "Đã hoàn tiền cọc cho khách");
            attempt.CloseRefund(PaymentAttemptStatus.Refunded, amount, actorId, now);
            return null;
        }, ct);
    }

    public Task<PaymentAttemptResult> CloseAsNotReceivedAsync(Guid attemptId, Guid? actorId, CancellationToken ct = default)
        => RunAsync(attemptId, (_, attempt) =>
        {
            if (!attempt.AwaitsRefund) return Task.FromResult<string?>("Khoản này không còn chờ hoàn tiền.");
            attempt.CloseRefund(PaymentAttemptStatus.TransferNotFound, null, actorId, clock.UtcNow);
            return Task.FromResult<string?>(null);
        }, ct);

    /// <summary>Loads both rows under the lock, applies an overdue deadline first, then the change.</summary>
    private async Task<PaymentAttemptResult> RunAsync(Guid attemptId, Func<Booking, PaymentAttempt, Task<string?>> change, CancellationToken ct)
    {
        var target = await store.FindAttemptSnapshotAsync(attemptId, ct);
        var info = target is null ? null : await store.FindBookingSnapshotAsync(target.BookingId, ct);
        if (target is null || info is null) return PaymentAttemptResult.Fail("Không tìm thấy lần thanh toán.");

        await using var lockHandle = await bookingLock.TryAcquireAsync(info.FieldId, info.BookingDate, LockTimeout, ct);
        if (lockHandle is null) return PaymentAttemptResult.Fail("Booking đang được xử lý, vui lòng thử lại.");
        var attempt = await store.GetAttemptAsync(attemptId, ct);
        var booking = await store.GetBookingWithPaymentsAsync(target.BookingId, ct);
        if (attempt is null || booking is null) return PaymentAttemptResult.Fail("Không tìm thấy lần thanh toán.");

        var now = clock.UtcNow;
        booking.ExpireIfNeeded(now);
        if (attempt.Status == PaymentAttemptStatus.TransferReported
            && (attempt.ExpiresAtUtc <= now || booking.Status != BookingStatus.PendingPayment))
            attempt.RequestRefund(now);

        var error = await change(booking, attempt);
        await store.SaveChangesAsync(ct);
        return error is null
            ? PaymentAttemptResult.Ok(PaymentAttemptDto.From(attempt, booking.BookingCode))
            : PaymentAttemptResult.Fail(error);
    }

    private static string Clean(string? value) => Regex.Replace(value ?? string.Empty, @"\s+", " ").Trim();
}
