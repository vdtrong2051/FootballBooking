using Microsoft.AspNetCore.HttpOverrides;

namespace FootballBooking.Web;

/// <summary>Settings read from plain environment variables on Render/Vercel. All are optional locally.</summary>
public static class CloudHosting
{
    /// <summary>Render assigns PORT at runtime; the container must listen on 0.0.0.0.</summary>
    public static void UsePlatformPort(this WebApplicationBuilder builder)
    {
        if (int.TryParse(builder.Configuration["PORT"], out var port))
            builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
    }

    /// <summary>Comma-separated origins; browsers never send a trailing slash, so it is removed.</summary>
    public static string[] ParseOrigins(string? value)
        => (value ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(origin => origin.TrimEnd('/'))
            .Where(origin => origin.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static bool IsBehindProxy(this IConfiguration configuration)
        => configuration.GetValue<bool>("BEHIND_PROXY");

    public static void AddProxyHeaders(this WebApplicationBuilder builder)
        => builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            // The container is only reachable through the platform proxy, whose address is not fixed.
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            // Render: CF-Connecting-IP is overwritten by the edge; X-Forwarded-For can be forged by callers.
            var clientIpHeader = builder.Configuration["CLIENT_IP_HEADER"];
            if (!string.IsNullOrWhiteSpace(clientIpHeader))
                options.ForwardedForHeaderName = clientIpHeader.Trim();
        });

    /// <summary>Keeps login redirects on the host the visitor used (Vercel), not the host Render saw.</summary>
    public static string ToLocalRedirect(string redirectUri)
        => Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri) && uri.Scheme.StartsWith("http", StringComparison.Ordinal)
            ? uri.PathAndQuery
            : redirectUri;
}
