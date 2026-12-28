using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Time;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Application.Payments;

/// <summary>All money-affecting transitions share the GĐ0 MySQL field/date named lock.</summary>
public sealed class PaymentAttemptService(
    IPaymentAttemptStore store,
    IBookingWriteLock bookingLock,
    ISystemClock clock,
    PaymentOptions options,
    PaymentEnvironment environment,
    BookingPolicyOptions? bookingPolicy = null) : IPaymentAttemptService
{
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(5);

    public async Task<PaymentAttemptResult> StartAsync(Guid bookingId, PaymentMethod method, CancellationToken ct = default)
    {
        if (method is not (PaymentMethod.VietQr or PaymentMethod.BankTransfer or PaymentMethod.Cash
            or PaymentMethod.Card or PaymentMethod.MoMo or PaymentMethod.ZaloPay))
            return PaymentAttemptResult.Fail("Phương thức thanh toán không được hỗ trợ.");
        if ((method is PaymentMethod.MoMo or PaymentMethod.ZaloPay)
            && (!environment.IsDevelopment || !options.EnableDemoGateway))
            return PaymentAttemptResult.Fail("Ví điện tử chưa được kết nối; chỉ hỗ trợ sandbox nội bộ khi bật chế độ demo.");
        if (!options.IsBankMethodAvailable(method, environment.IsDevelopment))
            return PaymentAttemptResult.Fail("VietQR và chuyển khoản hiện chưa sử dụng được. Vui lòng chọn phương thức khác.");

        var referenceBooking = await store.FindBookingSnapshotAsync(bookingId, ct);
        if (referenceBooking is null) return PaymentAttemptResult.Fail("Không tìm thấy booking.");

        await using var lockHandle = await bookingLock.TryAcquireAsync(referenceBooking.FieldId,
            referenceBooking.BookingDate, LockTimeout, ct);
        if (lockHandle is null) return PaymentAttemptResult.Fail("Booking đang được xử lý, vui lòng thử lại.");

        var now = clock.UtcNow;
        var booking = await store.GetBookingAsync(bookingId, ct);
        if (booking is null) return PaymentAttemptResult.Fail("Không tìm thấy booking.");
        if (booking.ExpireIfNeeded(now))
        {
            await store.SaveChangesAsync(ct);
            return PaymentAttemptResult.Fail("Booking đã hết hạn giữ sân.");
        }
        if (booking.Status != BookingStatus.PendingPayment || booking.ExpiresAtUtc is null
            || booking.ExpiresAtUtc <= now)
            return PaymentAttemptResult.Fail("Booking không còn ở trạng thái chờ thanh toán.");

        var remaining = booking.TotalAmount - booking.PaidAmount + booking.RefundedAmount;
        var depositDue = BookingDepositPolicy.OutstandingToConfirm(booking.TotalAmount,
            booking.PaidAmount, booking.RefundedAmount, bookingPolicy ?? new BookingPolicyOptions());
        if (remaining <= 0 || depositDue <= 0)
            return PaymentAttemptResult.Fail("Booking không còn tiền cọc cần thanh toán.");
        // During the hold, QR collects only the outstanding deposit, not the whole invoice.
        var amountToCollect = Math.Min(remaining, depositDue);

        var existing = await store.ListAttemptsForUpdateAsync(bookingId, ct);
        if (existing.Any(x => x.Status == PaymentAttemptStatus.NeedsReconciliation))
            return PaymentAttemptResult.Fail("Booking đang có khoản tiền cần đối soát; vui lòng liên hệ nhân viên.");
        foreach (var previous in existing)
        {
            previous.Expire(now);
            if (previous.IsLive(now) && previous.Method == method && previous.Amount == amountToCollect)
            {
                await store.SaveChangesAsync(ct);
                return PaymentAttemptResult.Ok(ToDto(previous, booking.BookingCode));
            }
            previous.Cancel(now);
        }

        var attempt = new PaymentAttempt(Guid.NewGuid(), booking.Id, method, amountToCollect,
            "FBPAY" + Guid.NewGuid().ToString("N")[..18].ToUpperInvariant(), booking.ExpiresAtUtc.Value, now);
        store.AddAttempt(attempt);
        await store.SaveChangesAsync(ct);
        return PaymentAttemptResult.Ok(ToDto(attempt, booking.BookingCode));
    }

    public async Task<IReadOnlyList<PaymentAttemptDto>> ListForBookingAsync(Guid bookingId, CancellationToken ct = default)
    {
        var booking = await store.FindBookingSnapshotAsync(bookingId, ct);
        if (booking is null) return [];
        var attempts = await store.ListLatestAttemptsAsync(bookingId, 20, ct);
        return attempts.Select(x => ToDto(x, booking.BookingCode)).ToArray();
    }

    public async Task<IReadOnlyList<PaymentAttemptDto>> ListRecentAsync(
        int count = 100,
        CancellationToken ct = default)
    {
        count = Math.Clamp(count, 1, 200);

        var rows = await store.ListRecentAttemptsAsync(count, ct);

        return rows
            .Select(row => ToDto(row.Attempt, row.BookingCode))
            .ToArray();
    }

    public async Task<PagedResult<PaymentAttemptDto>> ListRecentPagedAsync(
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var safePage = Math.Max(1, page);
        var paged = await store.ListRecentAttemptsPagedAsync(safePage, safeSize, ct);
        return new PagedResult<PaymentAttemptDto>(
            paged.Items.Select(row => ToDto(row.Attempt, row.BookingCode)).ToArray(),
            paged.Page,
            paged.PageSize,
            paged.TotalCount);
    }

    /// <summary>Must be invoked only after trusted manual verification or authenticated demo webhook.</summary>
    public async Task<PaymentAttemptResult> ConfirmAsync(Guid attemptId, string reference,
        long receivedAmount, Guid? actorId, CancellationToken ct = default)
    {
        reference = reference?.Trim() ?? string.Empty;
        if (reference.Length is < 6 or > 100 || receivedAmount <= 0)
            return PaymentAttemptResult.Fail("Cần mã giao dịch hợp lệ và số tiền lớn hơn 0.");
        var target = await store.FindAttemptSnapshotAsync(attemptId, ct);
        if (target is null) return PaymentAttemptResult.Fail("Không tìm thấy payment attempt.");
        var info = await store.FindBookingSnapshotAsync(target.BookingId, ct);
        if (info is null) return PaymentAttemptResult.Fail("Không tìm thấy booking.");

        await using var lockHandle = await bookingLock.TryAcquireAsync(info.FieldId, info.BookingDate, LockTimeout, ct);
        if (lockHandle is null) return PaymentAttemptResult.Fail("Booking đang được xử lý, vui lòng thử lại.");

        var now = clock.UtcNow;
        var attempt = await store.GetAttemptAsync(attemptId, ct);
        var booking = await store.GetBookingWithPaymentsAsync(target.BookingId, ct);
        if (attempt is null || booking is null) return PaymentAttemptResult.Fail("Không tìm thấy payment attempt.");

        if (attempt.Status == PaymentAttemptStatus.Succeeded)
            return string.Equals(attempt.ExternalReference, reference, StringComparison.OrdinalIgnoreCase)
                && attempt.ReportedAmount == receivedAmount
                ? PaymentAttemptResult.Ok(ToDto(attempt, booking.BookingCode))
                : PaymentAttemptResult.Fail("Giao dịch đã được xác nhận bằng tham chiếu khác.");
        if (attempt.Status == PaymentAttemptStatus.NeedsReconciliation)
            return PaymentAttemptResult.Fail("Khoản tiền đang chờ xử lý thủ công; không thể tự xác nhận lại.");
        if (await store.IsReferenceUsedAsync(reference, attempt.Id, ct))
            return PaymentAttemptResult.Fail("Mã giao dịch đã được ghi nhận trước đó.");

        if (attempt.Status is PaymentAttemptStatus.Cancelled or PaymentAttemptStatus.Failed)
        {
            attempt.FlagForReconciliation(reference, receivedAmount,
                "Tiền đến cho lần thử đã hủy/thất bại; cần đối soát hoặc hoàn tiền.", now);
            await store.SaveChangesAsync(ct);
            return PaymentAttemptResult.Ok(ToDto(attempt, booking.BookingCode));
        }

        var expired = booking.ExpireIfNeeded(now) || attempt.ExpiresAtUtc <= now
            || booking.Status == BookingStatus.Expired;
        if (expired || receivedAmount != attempt.Amount || booking.Status != BookingStatus.PendingPayment)
        {
            var reason = expired ? "Tiền đến sau khi hết hạn giữ sân; cần hoàn tiền/đối soát."
                : receivedAmount != attempt.Amount ? "Số tiền không khớp với booking; cần đối soát."
                : "Booking đã chuyển trạng thái; không tự xác nhận thanh toán.";
            attempt.FlagForReconciliation(reference, receivedAmount, reason, now);
            await store.SaveChangesAsync(ct);
            return PaymentAttemptResult.Ok(ToDto(attempt, booking.BookingCode));
        }

        var conflicts = await store.ListOtherBookingsAsync(booking.FieldId, booking.BookingDate, booking.Id, ct);
        if (conflicts.Any(x => x.BlocksAvailability(now)
            && x.Overlaps(booking.BookingDate, booking.StartMinute, booking.EndMinute)))
        {
            attempt.FlagForReconciliation(reference, receivedAmount,
                "Khung giờ đã được booking khác giữ/đặt; cần đối soát hoặc hoàn tiền.", now);
            await store.SaveChangesAsync(ct);
            return PaymentAttemptResult.Ok(ToDto(attempt, booking.BookingCode));
        }

        var receiptNote = environment.IsDevelopment && reference.StartsWith("LAN-DEMO-", StringComparison.Ordinal)
            ? "DEMO LAN: mô phỏng thanh toán, không có giao dịch ngân hàng thật."
            : "GĐ2: xác nhận dựa trên chứng từ đã kiểm tra";
        var payment = booking.RecordPayment(PaymentRecordType.Payment, attempt.Method, receivedAmount,
            PaymentRecordStatus.Succeeded, reference, receiptNote,
            actorId, now);
        store.AddPayment(payment);
        if (BookingDepositPolicy.OutstandingToConfirm(booking.TotalAmount,
            booking.PaidAmount, booking.RefundedAmount, bookingPolicy ?? new BookingPolicyOptions()) == 0)
            booking.Confirm(now);
        attempt.Confirm(reference, receivedAmount, actorId, now);
        await store.SaveChangesAsync(ct); // EF Core saves ledger + booking + attempt atomically.
        return PaymentAttemptResult.Ok(ToDto(attempt, booking.BookingCode));
    }

    private static PaymentAttemptDto ToDto(PaymentAttempt x, string code)
        => new(x.Id, x.BookingId, code, x.Method, x.Amount, x.RequestCode,
            x.Status, x.ExpiresAtUtc, x.CreatedAtUtc, x.ExternalReference, x.ReportedAmount);
}
