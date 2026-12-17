using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GetCookies.Optimizely;

/// <summary>
/// Dependency injection registration extensions for GetCookies Optimizely CMS 12 integration.
/// </summary>
public static class GetCookiesOptimizelyExtensions
{
    /// <summary>
    /// Registers GetCookies Optimizely services, configuration binding, HTTP client, memory caching,
    /// and automatic <c>&lt;head&gt;</c> script injection.
    /// </summary>
    public static IServiceCollection AddGetCookiesOptimizely(
        this IServiceCollection services,
        IConfiguration configuration,
        string sectionName = "GetCookies")
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        if (string.IsNullOrWhiteSpace(sectionName))
        {
            throw new ArgumentException("Configuration section name cannot be empty.", nameof(sectionName));
        }

        services.Configure<GetCookiesOptimizelyOptions>(configuration.GetSection(sectionName));
        AddGetCookiesOptimizelyCore(services);
        return services;
    }

    /// <summary>
    /// Registers GetCookies Optimizely services using an options configuration delegate,
    /// HTTP client, memory caching, and automatic <c>&lt;head&gt;</c> script injection.
    /// </summary>
    public static IServiceCollection AddGetCookiesOptimizely(
        this IServiceCollection services,
        Action<GetCookiesOptimizelyOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        services.Configure(configure);
        AddGetCookiesOptimizelyCore(services);
        return services;
    }

    private static void AddGetCookiesOptimizelyCore(IServiceCollection services)
    {
        if (services.Any(d => d.ServiceType == typeof(GetCookiesOptimizelyMarker)))
        {
            return;
        }

        services.AddSingleton<GetCookiesOptimizelyMarker>();
        services.AddHttpContextAccessor();
        services.AddMemoryCache();
        services.AddHttpClient<IGetCookiesOptimizelyClient, GetCookiesOptimizelyClient>();
        services.AddTransient<ITagHelperComponent, GetCookiesHeadTagHelperComponent>();
    }

    private sealed class GetCookiesOptimizelyMarker;
}
