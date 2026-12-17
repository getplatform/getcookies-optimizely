namespace GetCookies.Optimizely;

/// <summary>
/// Configuration options for integrating GetCookies consent management and live cookie declarations
/// into an Optimizely CMS 12 (Episerver) ASP.NET Core application.
/// </summary>
public sealed class GetCookiesOptimizelyOptions
{
    /// <summary>
    /// Your GetCookies Domain ID (found in the GetCookies dashboard).
    /// </summary>
    public string DomainId { get; set; } = string.Empty;

    /// <summary>
    /// Optional GetCookies API key.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// GetCookies Plugin API token (<c>gcpat_...</c> or <c>olc_...</c>).
    /// When set, takes precedence over <see cref="ApiKey"/> on plugin management calls.
    /// </summary>
    public string PluginToken { get; set; } = string.Empty;

    internal string ResolveApiToken()
        => !string.IsNullOrWhiteSpace(PluginToken) ? PluginToken.Trim() : ApiKey.Trim();

    /// <summary>
    /// Base URL for the GetCookies API.
    /// </summary>
    public string ApiUrl { get; set; } = "https://api.getcookies.co";

    /// <summary>
    /// URL of the GetCookies consent loader script.
    /// </summary>
    public string LoaderUrl { get; set; } = "https://api.getcookies.co/api/v1/widget/loader.js";

    /// <summary>
    /// URL of the GetCookies client-side cookie declaration embed script.
    /// </summary>
    public string DeclarationScriptUrl { get; set; } = "https://api.getcookies.co/api/v1/widget/cookie-declaration.js";

    /// <summary>
    /// Enables automatic blocking of non-essential scripts before consent is granted.
    /// When <c>false</c>, emits <c>data-blocking="off"</c> on the loader script.
    /// </summary>
    public bool EnableAutoBlocking { get; set; } = true;

    /// <summary>
    /// Enables Microsoft UET Consent Mode integration.
    /// When <c>false</c>, emits <c>data-uet="off"</c> on the loader script.
    /// </summary>
    public bool EnableUetConsentMode { get; set; } = true;

    /// <summary>
    /// Enables GetCookies preview mode (<c>data-preview="true"</c>) for staging/testing.
    /// </summary>
    public bool PreviewMode { get; set; }

    /// <summary>
    /// Automatically prepends the GetCookies loader script as the first element inside <c>&lt;head&gt;</c>
    /// using an <see cref="Microsoft.AspNetCore.Razor.TagHelpers.ITagHelperComponent"/>.
    /// </summary>
    public bool AutoInjectHeadScript { get; set; } = true;

    /// <summary>
    /// Automatically suppresses consent banner injection when Optimizely CMS Edit/Preview mode
    /// or CMS shell routes are active.
    /// </summary>
    public bool SuppressInEditMode { get; set; } = true;

    /// <summary>
    /// Uses <see cref="System.Globalization.CultureInfo.CurrentUICulture"/> (Optimizely content language)
    /// when resolving the cookie declaration language.
    /// </summary>
    public bool UseContentCultureForDeclaration { get; set; } = true;

    /// <summary>
    /// Fallback two-letter language code used when no explicit or culture language is available.
    /// </summary>
    public string DefaultLanguage { get; set; } = "en";

    /// <summary>
    /// Default layout for rendered cookie declarations (<c>accordion</c>, <c>table</c>, <c>cards</c>, or <c>flat</c>).
    /// </summary>
    public string DeclarationLayout { get; set; } = "accordion";

    /// <summary>
    /// Comma-separated columns to include in the cookie declaration.
    /// </summary>
    public string DeclarationColumns { get; set; } = "name,provider,duration,description";

    /// <summary>
    /// Rendering mode for <c>&lt;getcookies-declaration /&gt;</c>: <c>"server"</c> (API-fetched HTML)
    /// or <c>"embed"</c> (async JS widget).
    /// </summary>
    public string DeclarationMode { get; set; } = "server";

    /// <summary>
    /// Whether to include default GetCookies styles in the cookie declaration output.
    /// </summary>
    public bool DeclarationIncludeStyles { get; set; } = true;

    /// <summary>
    /// Duration in minutes to cache cookie declaration API responses in memory.
    /// </summary>
    public int DeclarationCacheMinutes { get; set; } = 30;

    /// <summary>
    /// Primary <see cref="Microsoft.AspNetCore.Http.HttpContext.Items"/> key checked for a CSP script nonce.
    /// </summary>
    public string CspNonceHttpContextItemKey { get; set; } = "CspNonce";
}
