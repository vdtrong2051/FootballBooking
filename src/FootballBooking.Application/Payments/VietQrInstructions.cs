namespace FootballBooking.Application.Payments;

public static class VietQrInstructions
{
    /// <summary>
    /// What the customer writes on the transfer: the booking code without dashes, because banks
    /// reject or strip special characters (FB-261225-MUZP becomes FB261225MUZP).
    /// </summary>
    public static string TransferContent(string bookingCode)
        => string.Concat(bookingCode.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();

    /// <summary>Creates an unsigned VietQR image URL, not a payment confirmation or bank API integration.</summary>
    public static string? BuildImageUrl(PaymentOptions options, long amount, string bookingCode)
    {
        // Fail closed: a placeholder account must never be turned into a scannable bank QR.
        if (!options.EnableRealBankQr || !options.HasBankAccount || amount <= 0) return null;
        return $"https://img.vietqr.io/image/{options.BankBin}-{options.AccountNumber}-compact2.png" +
            $"?amount={amount}&addInfo={TransferContent(bookingCode)}" +
            $"&accountName={Uri.EscapeDataString(options.AccountName!)}";
    }
}
