using FootballBooking.Infrastructure.Data;

namespace FootballBooking.Tests.Application;

public sealed class S04DesignTimeConfigurationTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", " ")]
    public void MissingConnectionFailsClosed(string? designTime, string? application)
        => Assert.Throws<InvalidOperationException>(() =>
            ApplicationDbContextFactory.ResolveConnectionString(designTime, application));

    [Fact]
    public void ExplicitDesignTimeConnectionTakesPrecedence()
        => Assert.Equal("design", ApplicationDbContextFactory.ResolveConnectionString("design", "application"));

    [Fact]
    public void ExplicitApplicationConnectionCanBeUsed()
        => Assert.Equal("application", ApplicationDbContextFactory.ResolveConnectionString(null, "application"));
}
