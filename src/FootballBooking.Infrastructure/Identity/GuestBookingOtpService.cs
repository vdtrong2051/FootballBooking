using System.Security.Cryptography;
using System.Text;
using FootballBooking.Application.Common.Time;
using FootballBooking.Domain.Bookings;
using FootballBooking.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Infrastructure.Identity;

public sealed class GuestBookingOtpService(ApplicationDbContext db, IPhoneSmsSender sms,
    IDataProtectionProvider protection, ISystemClock clock)
{
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);
    private readonly IDataProtector _protector = protection.CreateProtector("FootballBooking.GD5D.GuestOTP.v1");

    public bool IsSmsConfigured => sms.IsConfigured;
    public bool IsDemoAlertMode => sms.IsDemoAlertMode;

    public async Task<(bool Ok, string Message)> SendAsync(string bookingCode, string? phone, CancellationToken ct)
    {
        var result = await SendWithResultAsync(bookingCode, phone, ct);
        return (result.Succeeded, result.Message);
    }

    public async Task<OtpSendResult> SendWithResultAsync(string bookingCode, string? phone, CancellationToken ct)
    {
        if (!sms.IsConfigured)
            return new OtpSendResult(false, false, "Dịch vụ SMS chưa được cấu hình. Vui lòng liên hệ nhân viên.");

        var normalized = VietnamPhone.Normalize(phone);
        // Uniform message to avoid revealing which booking codes or phone numbers exist.
        const string generic = "Nếu mã đặt và số điện thoại khớp, OTP sẽ được gửi trong ít phút.";
        if (normalized is null)
            return new OtpSendResult(true, false, generic);

        var booking = await db.Bookings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.BookingCode == bookingCode &&
                x.CustomerPhoneNormalized == normalized && x.Source == BookingSource.GuestWeb &&
                x.CustomerUserId == null && x.Status == BookingStatus.Confirmed, ct);
        if (booking is null)
            return new OtpSendResult(true, false, generic);

        var old = await db.GuestBookingOtpChallenges.FindAsync([booking.Id], ct);
        var now = clock.UtcNow;
        if (old is not null && now - old.SentAtUtc < Cooldown)
        {
            var remaining = (int)Math.Ceiling((Cooldown - (now - old.SentAtUtc)).TotalSeconds);
            return new OtpSendResult(true, false, generic, remaining);
        }

        var code = RandomNumberGenerator.GetInt32(0, 1000000).ToString("D6");
        var encrypted = _protector.Protect(code);
        try
        {
            await sms.SendAsync(normalized,
                $"FootballBooking: ma doi lich {code}, hieu luc 5 phut. Khong chia se ma.", ct);
        }
        catch
        {
            return new OtpSendResult(false, false, "Không gửi được SMS; vui lòng thử lại.");
        }

        if (old is null)
            db.GuestBookingOtpChallenges.Add(new GuestBookingOtpChallenge(booking.Id, normalized, encrypted, now));
        else
            old.Renew(normalized, encrypted, now);
        await db.SaveChangesAsync(ct);

        var msg = sms.IsDemoAlertMode
            ? "Đã tạo mã OTP chế độ Demo. Vui lòng xem hộp thoại thông báo trên màn hình."
            : generic;
        return new OtpSendResult(true, true, msg, (int)Cooldown.TotalSeconds, sms.IsDemoAlertMode ? code : null);
    }

    public async Task<Guid?> VerifyAsync(string bookingCode, string? phone, string? suppliedCode, CancellationToken ct)
    {
        var normalized = VietnamPhone.Normalize(phone);
        if (normalized is null || suppliedCode is null || suppliedCode.Length != 6 ||
            !suppliedCode.All(char.IsAsciiDigit)) return null;
        var booking = await db.Bookings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.BookingCode == bookingCode &&
                x.CustomerPhoneNormalized == normalized && x.Source == BookingSource.GuestWeb &&
                x.CustomerUserId == null && x.Status == BookingStatus.Confirmed, ct);
        if (booking is null) return null;
        var challenge = await db.GuestBookingOtpChallenges.FindAsync([booking.Id], ct);
        if (challenge is null || challenge.PhoneNormalized != normalized ||
            clock.UtcNow >= challenge.ExpiresAtUtc || challenge.Attempts >= 5) return null;
        string expected;
        try { expected = _protector.Unprotect(challenge.ProtectedCode); }
        catch (CryptographicException) { return null; }
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(suppliedCode)))
        {
            challenge.RegisterFailure();
            await db.SaveChangesAsync(ct);
            return null;
        }
        db.GuestBookingOtpChallenges.Remove(challenge);
        await db.SaveChangesAsync(ct);
        return booking.Id;
    }
}
