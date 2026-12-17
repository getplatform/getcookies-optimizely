using System.Net;
using Microsoft.AspNetCore.Http;

namespace GetCookies.Optimizely;

/// <summary>
/// Builds the synchronous GetCookies loader <c>&lt;script&gt;</c> tag for Optimizely CMS 12 pages.
/// </summary>
public static class HeadScriptBuilder
{
    private const string DefaultLoaderUrl = "https://api.getcookies.co/api/v1/widget/loader.js";

    /// <summary>
    /// Builds the HTML script tag (or diagnostic comment if unconfigured or suppressed in edit mode).
    /// </summary>
    public static string Build(GetCookiesOptimizelyOptions options, HttpContext? httpContext = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.DomainId))
        {
            return "<!-- GetCookies.Optimizely: DomainId not configured -->";
        }

        if (options.SuppressInEditMode && OptimizelyContextDetector.IsOptimizelyEditOrShellRequest(httpContext))
        {
            return "<!-- GetCookies.Optimizely: suppressed in Optimizely edit mode -->";
        }

        var loaderUrl = string.IsNullOrWhiteSpace(options.LoaderUrl)
            ? DefaultLoaderUrl
            : options.LoaderUrl.Trim();

        var separator = loaderUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        var src = $"{loaderUrl}{separator}id={Uri.EscapeDataString(options.DomainId.Trim())}";

        var blockingAttr = options.EnableAutoBlocking ? string.Empty : " data-blocking=\"off\"";
        var uetAttr = options.EnableUetConsentMode ? string.Empty : " data-uet=\"off\"";
        var previewAttr = options.PreviewMode ? " data-preview=\"true\"" : string.Empty;

        var nonce = OptimizelyContextDetector.ResolveCspNonce(httpContext, options.CspNonceHttpContextItemKey);
        var nonceAttr = string.IsNullOrEmpty(nonce)
            ? string.Empty
            : $" nonce=\"{WebUtility.HtmlEncode(nonce)}\"";

        return $"<script src=\"{WebUtility.HtmlEncode(src)}\" data-platform=\"optimizely\" data-cfasync=\"false\" data-no-optimize=\"1\" data-no-defer=\"1\"{blockingAttr}{uetAttr}{previewAttr}{nonceAttr}></script>";
    }
}
