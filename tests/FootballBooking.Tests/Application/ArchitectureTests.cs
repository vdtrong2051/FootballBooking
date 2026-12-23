using FootballBooking.Application.Bookings;
using FootballBooking.Application.Payments;
using FootballBooking.Application.Staff;
using FootballBooking.Domain.Bookings;
using FootballBooking.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;

namespace FootballBooking.Tests.Application;

/// <summary>Keeps the layer boundaries described in docs/ARCHITECTURE.md.</summary>
public sealed class ArchitectureTests
{
    [Fact]
    public void Domain_DependsOnNoOtherLayerOrFramework()
        => AssertNoReference(typeof(Booking).Assembly,
            "FootballBooking.", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore");

    [Fact]
    public void Application_DoesNotKnowTheDatabaseOrTheWeb()
        => AssertNoReference(typeof(IBookingService).Assembly,
            "FootballBooking.Infrastructure", "FootballBooking.Web",
            "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "MySql");

    [Theory]
    [InlineData(typeof(BookingService))]
    [InlineData(typeof(BookingOperationsService))]
    [InlineData(typeof(CustomerBookingManagementService))]
    [InlineData(typeof(PaymentAttemptService))]
    [InlineData(typeof(StaffActivityService))]
    public void BusinessServices_LiveInApplication(Type service)
        => Assert.Equal(typeof(IBookingService).Assembly, service.Assembly);

    [Fact]
    public void Controllers_NeverReceiveTheDbContext()
    {
        var offenders = typeof(Program).Assembly.GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type))
            .Where(type => type.GetConstructors()
                .SelectMany(constructor => constructor.GetParameters())
                .Any(parameter => parameter.ParameterType == typeof(ApplicationDbContext)))
            .Select(type => type.Name);

        Assert.Empty(offenders);
    }

    private static void AssertNoReference(System.Reflection.Assembly assembly, params string[] forbidden)
        => Assert.DoesNotContain(assembly.GetReferencedAssemblies(),
            reference => forbidden.Any(prefix => reference.Name!.StartsWith(prefix, StringComparison.Ordinal)));
}
