using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace GetCookies.Optimizely;

/// <summary>
/// Detects Optimizely CMS 12 edit/preview/shell contexts, resolves content culture languages,
/// and extracts Content Security Policy nonces from the current <see cref="HttpContext"/>.
/// </summary>
public static class OptimizelyContextDetector
{
    private static readonly string[] FallbackNonceKeys = ["csp-nonce", "ScriptNonce"];

    /// <summary>
    /// Determines whether the current request targets Optimizely CMS Edit/Preview mode or shell paths
    /// (<c>/EPiServer</c>, <c>/Util/</c>, or <c>epieditmode</c> / <c>epi.editmode</c> query parameters).
    /// </summary>
    public static bool IsOptimizelyEditOrShellRequest(HttpContext? httpContext)
    {
        if (httpContext is null)
        {
            return false;
        }

        var path = httpContext.Request.Path.Value;
        if (!string.IsNullOrEmpty(path))
        {
            if (path.Equals("/episerver", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/episerver/", StringComparison.OrdinalIgnoreCase) ||
                path.Equals("/util", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/util/", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        var query = httpContext.Request.Query;
        return HasEditModeQueryParam(query, "epieditmode") ||
               HasEditModeQueryParam(query, "epi.editmode");
    }

    /// <summary>
    /// Resolves the language code to use for cookie declarations based on an explicit override,
    /// the current UI culture (mapping Norwegian <c>nb</c>/<c>nn</c> to <c>no</c>), or <see cref="GetCookiesOptimizelyOptions.DefaultLanguage"/>.
    /// </summary>
    public static string ResolveLanguage(string? explicitLanguage, GetCookiesOptimizelyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!string.IsNullOrWhiteSpace(explicitLanguage))
        {
            return NormalizeLanguageCode(explicitLanguage.Trim());
        }

        if (options.UseContentCultureForDeclaration)
        {
            var iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            if (!string.IsNullOrWhiteSpace(iso) &&
                !string.Equals(iso, "iv", StringComparison.OrdinalIgnoreCase))
            {
                return NormalizeLanguageCode(iso);
            }
        }

        return string.IsNullOrWhiteSpace(options.DefaultLanguage)
            ? "en"
            : NormalizeLanguageCode(options.DefaultLanguage.Trim());
    }

    /// <summary>
    /// Resolves a CSP script nonce from <see cref="HttpContext.Items"/> using the configured key
    /// and standard fallback keys (<c>csp-nonce</c>, <c>ScriptNonce</c>).
    /// </summary>
    public static string? ResolveCspNonce(HttpContext? context, string itemKey)
    {
        if (context is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(itemKey) &&
            context.Items.TryGetValue(itemKey, out var primaryValue) &&
            primaryValue is string primaryNonce &&
            !string.IsNullOrWhiteSpace(primaryNonce))
        {
            return primaryNonce.Trim();
        }

        foreach (var fallbackKey in FallbackNonceKeys)
        {
            if (string.Equals(fallbackKey, itemKey, StringComparison.Ordinal))
            {
                continue;
            }

            if (context.Items.TryGetValue(fallbackKey, out var fallbackValue) &&
                fallbackValue is string fallbackNonce &&
                !string.IsNullOrWhiteSpace(fallbackNonce))
            {
                return fallbackNonce.Trim();
            }
        }

        return null;
    }

    private static bool HasEditModeQueryParam(IQueryCollection query, string key)
    {
        if (!query.TryGetValue(key, out var values))
        {
            return false;
        }

        foreach (var value in values)
        {
            if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string NormalizeLanguageCode(string code)
    {
        var lower = code.ToLowerInvariant();
        return lower is "nb" or "nn" ? "no" : lower;
    }
}
