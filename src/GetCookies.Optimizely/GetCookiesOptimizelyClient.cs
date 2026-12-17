using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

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

    Task<GetCookiesPluginStatus?> GetPluginStatusAsync(
        string? language = null,
        CancellationToken cancellationToken = default);

    Task<GetCookiesMatchStyleResult> MatchSiteStyleAsync(
        string? siteUrl = null,
        bool apply = true,
        string paletteSource = "page",
        CancellationToken cancellationToken = default);

    Task<GetCookiesAppearanceUpdateResult> UpdateAppearanceAsync(
        GetCookiesAppearanceUpdate request,
        CancellationToken cancellationToken = default);

    Task<GetCookiesDeclarationSettingsResult> UpdateDeclarationSettingsAsync(
        GetCookiesDeclarationSettingsUpdate request,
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
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;
    private readonly IOptions<GetCookiesOptimizelyOptions> _options;
    private readonly ILogger<GetCookiesOptimizelyClient> _logger;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _cacheTokens = new(StringComparer.OrdinalIgnoreCase);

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

                CacheIfEnabled(cacheKey, new CachedJsonResult(null), opts.DeclarationCacheMinutes, opts.DomainId);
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
            CacheIfEnabled(cacheKey, new CachedJsonResult(declaration), opts.DeclarationCacheMinutes, opts.DomainId);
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
                CacheIfEnabled(cacheKey, forbiddenResult, opts.DeclarationCacheMinutes, opts.DomainId);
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
            CacheIfEnabled(cacheKey, successResult, opts.DeclarationCacheMinutes, opts.DomainId);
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

    /// <inheritdoc />
    public async Task<GetCookiesPluginStatus?> GetPluginStatusAsync(
        string? language = null,
        CancellationToken cancellationToken = default)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return null;
        }

        var domainId = opts.DomainId.Trim();
        var lang = OptimizelyContextDetector.ResolveLanguage(language, opts);
        var baseUrl = string.IsNullOrWhiteSpace(opts.ApiUrl) ? DefaultApiUrl : opts.ApiUrl.Trim().TrimEnd('/');
        var requestUri = $"{baseUrl}/api/v1/plugin/domains/{Uri.EscapeDataString(domainId)}/status?language={Uri.EscapeDataString(lang)}";

        try
        {
            using var request = CreatePluginRequest(HttpMethod.Get, requestUri, opts);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("GetCookies plugin status request failed with HTTP {StatusCode}.", (int)response.StatusCode);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<GetCookiesPluginStatus>(JsonOptions, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error fetching GetCookies plugin status for domain {DomainId}.", domainId);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<GetCookiesMatchStyleResult> MatchSiteStyleAsync(
        string? siteUrl = null,
        bool apply = true,
        string paletteSource = "page",
        CancellationToken cancellationToken = default)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return new GetCookiesMatchStyleResult { Success = false, StatusCode = 400, Error = "DomainId is not configured." };
        }

        var domainId = opts.DomainId.Trim();
        var baseUrl = string.IsNullOrWhiteSpace(opts.ApiUrl) ? DefaultApiUrl : opts.ApiUrl.Trim().TrimEnd('/');
        var requestUri = $"{baseUrl}/api/v1/plugin/domains/{Uri.EscapeDataString(domainId)}/match-style";
        var payload = new
        {
            url = string.IsNullOrWhiteSpace(siteUrl) ? null : siteUrl.Trim(),
            palette_source = string.Equals(paletteSource, "logo", StringComparison.OrdinalIgnoreCase) ? "logo" : "page",
            apply
        };

        try
        {
            using var request = CreatePluginRequest(HttpMethod.Post, requestUri, opts, payload);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return new GetCookiesMatchStyleResult
                {
                    Success = false,
                    StatusCode = (int)response.StatusCode,
                    Error = await ReadErrorDetailAsync(response, cancellationToken)
                };
            }

            var parsed = await response.Content.ReadFromJsonAsync<GetCookiesMatchStyleResult>(JsonOptions, cancellationToken);
            return (parsed ?? new GetCookiesMatchStyleResult()) with { Success = true, StatusCode = (int)response.StatusCode };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error matching site style for domain {DomainId}.", domainId);
            return new GetCookiesMatchStyleResult { Success = false, StatusCode = 502, Error = ex.Message };
        }
    }

    /// <inheritdoc />
    public async Task<GetCookiesAppearanceUpdateResult> UpdateAppearanceAsync(
        GetCookiesAppearanceUpdate requestBody,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requestBody);

        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return new GetCookiesAppearanceUpdateResult { Success = false, StatusCode = 400, Error = "DomainId is not configured." };
        }

        var domainId = opts.DomainId.Trim();
        var baseUrl = string.IsNullOrWhiteSpace(opts.ApiUrl) ? DefaultApiUrl : opts.ApiUrl.Trim().TrimEnd('/');
        var requestUri = $"{baseUrl}/api/v1/plugin/domains/{Uri.EscapeDataString(domainId)}/appearance";

        try
        {
            using var request = CreatePluginRequest(HttpMethod.Patch, requestUri, opts, requestBody);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return new GetCookiesAppearanceUpdateResult
                {
                    Success = false,
                    StatusCode = (int)response.StatusCode,
                    Error = await ReadErrorDetailAsync(response, cancellationToken)
                };
            }

            var parsed = await response.Content.ReadFromJsonAsync<GetCookiesAppearanceUpdateResult>(JsonOptions, cancellationToken);
            return (parsed ?? new GetCookiesAppearanceUpdateResult()) with { Success = true, StatusCode = (int)response.StatusCode };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error updating banner appearance for domain {DomainId}.", domainId);
            return new GetCookiesAppearanceUpdateResult { Success = false, StatusCode = 502, Error = ex.Message };
        }
    }

    /// <inheritdoc />
    public async Task<GetCookiesDeclarationSettingsResult> UpdateDeclarationSettingsAsync(
        GetCookiesDeclarationSettingsUpdate requestBody,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requestBody);

        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return new GetCookiesDeclarationSettingsResult { Success = false, StatusCode = 400, Error = "DomainId is not configured." };
        }

        var domainId = opts.DomainId.Trim();
        var baseUrl = string.IsNullOrWhiteSpace(opts.ApiUrl) ? DefaultApiUrl : opts.ApiUrl.Trim().TrimEnd('/');
        var requestUri = $"{baseUrl}/api/v1/plugin/domains/{Uri.EscapeDataString(domainId)}/declaration";

        try
        {
            using var request = CreatePluginRequest(HttpMethod.Put, requestUri, opts, requestBody);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return new GetCookiesDeclarationSettingsResult
                {
                    Success = false,
                    StatusCode = (int)response.StatusCode,
                    Error = await ReadErrorDetailAsync(response, cancellationToken)
                };
            }

            var parsed = await response.Content.ReadFromJsonAsync<GetCookiesDeclarationSettingsResult>(JsonOptions, cancellationToken);
            InvalidateDomainCache(domainId);
            return (parsed ?? new GetCookiesDeclarationSettingsResult()) with { Success = true, StatusCode = (int)response.StatusCode };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error updating declaration settings for domain {DomainId}.", domainId);
            return new GetCookiesDeclarationSettingsResult { Success = false, StatusCode = 502, Error = ex.Message };
        }
    }

    private static HttpRequestMessage CreateRequest(string requestUri, GetCookiesOptimizelyOptions opts)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        var token = opts.ResolveApiToken();
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.TryAddWithoutValidation("X-API-Key", token);
        }

        return request;
    }

    private static HttpRequestMessage CreatePluginRequest(
        HttpMethod method,
        string requestUri,
        GetCookiesOptimizelyOptions opts,
        object? jsonBody = null)
    {
        var request = new HttpRequestMessage(method, requestUri);
        var token = opts.ResolveApiToken();
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.TryAddWithoutValidation("X-API-Key", token);
        }

        if (jsonBody is not null)
        {
            var json = JsonSerializer.Serialize(jsonBody, JsonOptions);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return request;
    }

    private static async Task<string> ReadErrorDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                using var doc = JsonDocument.Parse(raw);
                if (doc.RootElement.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                {
                    return detail.GetString() ?? $"HTTP {(int)response.StatusCode}";
                }
            }
        }
        catch
        {
            // Ignore malformed error body
        }

        return $"Request failed with HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).";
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

    private void CacheIfEnabled<T>(string key, T value, int cacheMinutes, string? domainId = null)
    {
        if (cacheMinutes <= 0)
        {
            return;
        }

        var entryOptions = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(cacheMinutes)
        };
        if (!string.IsNullOrWhiteSpace(domainId))
        {
            entryOptions.AddExpirationToken(GetCacheToken(domainId));
        }
        _cache.Set(key, value, entryOptions);
    }

    private IChangeToken GetCacheToken(string domainId)
    {
        var key = domainId.Trim().ToLowerInvariant();
        var cts = _cacheTokens.GetOrAdd(key, _ => new CancellationTokenSource());
        if (cts.IsCancellationRequested)
        {
            var fresh = new CancellationTokenSource();
            if (_cacheTokens.TryUpdate(key, fresh, cts))
            {
                cts.Dispose();
                cts = fresh;
            }
            else
            {
                fresh.Dispose();
                cts = _cacheTokens.GetOrAdd(key, _ => new CancellationTokenSource());
            }
        }
        return new CancellationChangeToken(cts.Token);
    }

    private void InvalidateDomainCache(string domainId)
    {
        var key = domainId.Trim().ToLowerInvariant();
        if (_cacheTokens.TryRemove(key, out var cts))
        {
            try
            {
                cts.Cancel();
            }
            finally
            {
                cts.Dispose();
            }
        }
    }

    private sealed record CachedHtmlResult(string? Html, bool IsForbidden);
    private sealed record CachedJsonResult(CookieDeclaration? Declaration);
}
