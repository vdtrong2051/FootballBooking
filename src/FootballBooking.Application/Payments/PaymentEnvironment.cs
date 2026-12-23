namespace FootballBooking.Application.Payments;

/// <summary>Tells payment rules whether demo-only methods may be offered.</summary>
public sealed record PaymentEnvironment(bool IsDevelopment);
