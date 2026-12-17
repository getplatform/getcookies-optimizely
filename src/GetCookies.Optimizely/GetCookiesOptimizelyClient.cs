using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GetCookies.Optimizely;

/// <summary>
/// Client for retrieving live GetCookies cookie declarations for Optimizely CMS 12 sites.
/// </summary>
public interface IGetCookiesOptimizelyClient
{
    /// <summary>
    /// Fetches the server-rendered HTML cookie declaration from the GetCookies API, or <c>null</c>
    /// if the domain is unconfigured, unavailable, or on a Free plan (HTTP 403).
    /// </summary>
    Task<string?> GetDeclarationHtmlAsync(
        string? language = null,
        string? layout = null,
        string? columns = null,
        bool? includeStyles = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches the structured JSON cookie declaration from the GetCookies API, or <c>null</c>
    /// if the domain is unconfigured, unavailable, or on a Free plan (HTTP 403).
    /// </summary>
    Task<CookieDeclaration?> GetDeclarationJsonAsync(
        string? language = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Renders the cookie declaration HTML, returning a diagnostic HTML comment when the domain
    /// is unconfigured, unavailable, or requires a paid GetCookies plan.
    /// </summary>
    Task<string> RenderDeclarationAsync(
        string? language = null,
        string? layout = null,
        string? columns = null,
        bool? includeStyles = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Structured cookie declaration payload returned by the GetCookies public API.
/// </summary>
public sealed record CookieDeclaration
{
    public string? DomainId { get; init; }
    public string? DomainName { get; init; }
    public string? Language { get; init; }
    public DateTimeOffset? LastUpdated { get; init; }
    public int TotalCookies { get; init; }
    public IReadOnlyList<CookieDeclarationCategory> Categories { get; init; } = [];
    public IReadOnlyList<CookieDeclarationItem> Cookies { get; init; } = [];
}

/// <summary>
/// A cookie category within a <see cref="CookieDeclaration"/>.
/// </summary>
public sealed record CookieDeclarationCategory
{
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public IReadOnlyList<CookieDeclarationItem> Cookies { get; init; } = [];
}

/// <summary>
/// An individual cookie entry within a <see cref="CookieDeclaration"/>.
/// </summary>
public sealed record CookieDeclarationItem
{
    public string Name { get; init; } = string.Empty;
    public string? Provider { get; init; }
    public string? Category { get; init; }
    public string? Duration { get; init; }
    public string? Description { get; init; }
    public string? Type { get; init; }
}

/// <summary>
/// Default HTTP-backed implementation of <see cref="IGetCookiesOptimizelyClient"/> with <see cref="IMemoryCache"/> caching.
/// </summary>
public sealed class GetCookiesOptimizelyClient : IGetCookiesOptimizelyClient
{
    private const string DefaultApiUrl = "https://api.getcookies.co";
    private const string PaidPlanComment =
        "<!-- GetCookies.Optimizely: Live Cookie Declaration requires a paid GetCookies plan (https://getcookies.co/pricing) -->";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;
    private readonly IOptions<GetCookiesOptimizelyOptions> _options;
    private readonly ILogger<GetCookiesOptimizelyClient> _logger;

    public GetCookiesOptimizelyClient(
        HttpClient httpClient,
        IMemoryCache cache,
        IOptions<GetCookiesOptimizelyOptions> options,
        ILogger<GetCookiesOptimizelyClient> logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<string?> GetDeclarationHtmlAsync(
        string? language = null,
        string? layout = null,
        string? columns = null,
        bool? includeStyles = null,
        CancellationToken cancellationToken = default)
    {
        var result = await FetchDeclarationHtmlCoreAsync(language, layout, columns, includeStyles, cancellationToken);
        return result.Html;
    }

    /// <inheritdoc />
    public async Task<string> RenderDeclarationAsync(
        string? language = null,
        string? layout = null,
        string? columns = null,
        bool? includeStyles = null,
        CancellationToken cancellationToken = default)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return "<!-- GetCookies.Optimizely: DomainId not configured -->";
        }

        var result = await FetchDeclarationHtmlCoreAsync(language, layout, columns, includeStyles, cancellationToken);
        if (result.IsForbidden)
        {
            return PaidPlanComment;
        }

        return string.IsNullOrWhiteSpace(result.Html)
            ? "<!-- GetCookies.Optimizely: Cookie declaration unavailable -->"
            : result.Html;
    }

    /// <inheritdoc />
    public async Task<CookieDeclaration?> GetDeclarationJsonAsync(
        string? language = null,
        CancellationToken cancellationToken = default)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return null;
        }

        var resolvedLang = OptimizelyContextDetector.ResolveLanguage(language, opts);
        var cacheKey = $"getcookies:optimizely:decl:json:{opts.DomainId.Trim()}:{resolvedLang}";

        if (opts.DeclarationCacheMinutes > 0 &&
            _cache.TryGetValue(cacheKey, out CachedJsonResult? cached) &&
            cached is not null)
        {
            return cached.Declaration;
        }

        var baseUrl = string.IsNullOrWhiteSpace(opts.ApiUrl) ? DefaultApiUrl : opts.ApiUrl.Trim().TrimEnd('/');
        var requestUri =
            $"{baseUrl}/api/v1/public/cookie-declaration/domains/{Uri.EscapeDataString(opts.DomainId.Trim())}?language={Uri.EscapeDataString(resolvedLang)}";

        try
        {
            using var request = CreateRequest(requestUri, opts);
            using var response = await _httpClient.SendAsync(request, cancellationToken);

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                _logger.LogWarning(
                    "GetCookies returned 403 Forbidden for domain {DomainId}. Live Cookie Declaration is a paid Starter+ feature.",
                    opts.DomainId);

                CacheIfEnabled(cacheKey, new CachedJsonResult(null), opts.DeclarationCacheMinutes);
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "GetCookies declaration JSON request failed with HTTP {StatusCode} for domain {DomainId}.",
                    (int)response.StatusCode,
                    opts.DomainId);
                return null;
            }

            var declaration = await response.Content.ReadFromJsonAsync<CookieDeclaration>(JsonOptions, cancellationToken);
            if (declaration is null)
            {
                return null;
            }

            declaration = ApplyCategoryGroupingFallback(declaration);
            CacheIfEnabled(cacheKey, new CachedJsonResult(declaration), opts.DeclarationCacheMinutes);
            return declaration;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error fetching GetCookies JSON declaration for domain {DomainId}.", opts.DomainId);
            return null;
        }
    }

    private async Task<CachedHtmlResult> FetchDeclarationHtmlCoreAsync(
        string? language,
        string? layout,
        string? columns,
        bool? includeStyles,
        CancellationToken cancellationToken)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return new CachedHtmlResult(null, IsForbidden: false);
        }

        var resolvedLang = OptimizelyContextDetector.ResolveLanguage(language, opts);
        var resolvedLayout = string.IsNullOrWhiteSpace(layout) ? opts.DeclarationLayout : layout.Trim();
        var resolvedColumns = string.IsNullOrWhiteSpace(columns) ? opts.DeclarationColumns : columns.Trim();
        var resolvedIncludeStyles = includeStyles ?? opts.DeclarationIncludeStyles;

        var cacheKey =
            $"getcookies:optimizely:decl:html:{opts.DomainId.Trim()}:{resolvedLang}:{resolvedLayout}:{resolvedColumns}:{resolvedIncludeStyles}";

        if (opts.DeclarationCacheMinutes > 0 &&
            _cache.TryGetValue(cacheKey, out CachedHtmlResult? cached) &&
            cached is not null)
        {
            return cached;
        }

        var baseUrl = string.IsNullOrWhiteSpace(opts.ApiUrl) ? DefaultApiUrl : opts.ApiUrl.Trim().TrimEnd('/');
        var requestUri =
            $"{baseUrl}/api/v1/public/cookie-declaration/domains/{Uri.EscapeDataString(opts.DomainId.Trim())}" +
            $"?format=html&language={Uri.EscapeDataString(resolvedLang)}" +
            $"&layout={Uri.EscapeDataString(resolvedLayout)}" +
            $"&columns={Uri.EscapeDataString(resolvedColumns)}" +
            $"&include_styles={(resolvedIncludeStyles ? "true" : "false")}";

        try
        {
            using var request = CreateRequest(requestUri, opts);
            using var response = await _httpClient.SendAsync(request, cancellationToken);

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                _logger.LogWarning(
                    "GetCookies returned 403 Forbidden for domain {DomainId}. Live Cookie Declaration requires a paid GetCookies plan.",
                    opts.DomainId);

                var forbiddenResult = new CachedHtmlResult(null, IsForbidden: true);
                CacheIfEnabled(cacheKey, forbiddenResult, opts.DeclarationCacheMinutes);
                return forbiddenResult;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "GetCookies declaration HTML request failed with HTTP {StatusCode} for domain {DomainId}.",
                    (int)response.StatusCode,
                    opts.DomainId);
                return new CachedHtmlResult(null, IsForbidden: false);
            }

            var html = await response.Content.ReadAsStringAsync(cancellationToken);
            var successResult = new CachedHtmlResult(html, IsForbidden: false);
            CacheIfEnabled(cacheKey, successResult, opts.DeclarationCacheMinutes);
            return successResult;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error fetching GetCookies HTML declaration for domain {DomainId}.", opts.DomainId);
            return new CachedHtmlResult(null, IsForbidden: false);
        }
    }

    private static HttpRequestMessage CreateRequest(string requestUri, GetCookiesOptimizelyOptions opts)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        if (!string.IsNullOrWhiteSpace(opts.ApiKey))
        {
            request.Headers.TryAddWithoutValidation("X-API-Key", opts.ApiKey.Trim());
        }

        return request;
    }

    private static CookieDeclaration ApplyCategoryGroupingFallback(CookieDeclaration declaration)
    {
        var categories = declaration.Categories ?? [];
        var cookies = declaration.Cookies ?? [];

        if (categories.Count == 0 && cookies.Count > 0)
        {
            categories = cookies
                .GroupBy(c => string.IsNullOrWhiteSpace(c.Category) ? "uncategorized" : c.Category.Trim(),
                    StringComparer.OrdinalIgnoreCase)
                .Select(g => new CookieDeclarationCategory
                {
                    Key = g.Key.ToLowerInvariant(),
                    Name = g.Key,
                    Cookies = g.ToArray()
                })
                .ToArray();
        }

        var total = declaration.TotalCookies > 0
            ? declaration.TotalCookies
            : categories.Sum(c => c.Cookies?.Count ?? 0);

        return declaration with
        {
            Categories = categories,
            Cookies = cookies,
            TotalCookies = total
        };
    }

    private void CacheIfEnabled<T>(string key, T value, int cacheMinutes)
    {
        if (cacheMinutes > 0)
        {
            _cache.Set(key, value, TimeSpan.FromMinutes(cacheMinutes));
        }
    }

    private sealed record CachedHtmlResult(string? Html, bool IsForbidden);
    private sealed record CachedJsonResult(CookieDeclaration? Declaration);
}
