using FootballBooking.Application.Bookings;
using FootballBooking.Application.Fields;
using FootballBooking.Application.Payments;
using FootballBooking.Application.Reports;
using FootballBooking.Application.Staff;
using Microsoft.Extensions.DependencyInjection;

namespace FootballBooking.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services,
        BookingPolicyOptions bookingPolicy)
    {
        services.AddSingleton(bookingPolicy);
        services.AddScoped<IFieldService, FieldService>();
        services.AddScoped<IFieldZoneService, FieldZoneService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IBookingOperationsService, BookingOperationsService>();
        services.AddScoped<ICustomerBookingManagementService, CustomerBookingManagementService>();
        services.AddScoped<IPaymentAttemptService, PaymentAttemptService>();
        services.AddScoped<ITransferRefundService, TransferRefundService>();
        services.AddScoped<IStaffActivityService, StaffActivityService>();

        return services;
    }
}
