using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Options;

namespace GetCookies.Optimizely.TagHelpers;

/// <summary>
/// Renders the GetCookies live cookie declaration either as server-fetched HTML (<c>mode="server"</c>)
/// or as an async JavaScript widget embed (<c>mode="embed"</c>).
/// </summary>
[HtmlTargetElement("getcookies-declaration")]
public sealed class GetCookiesDeclarationTagHelper : TagHelper
{
    private const string DefaultDeclarationScriptUrl = "https://api.getcookies.co/api/v1/widget/cookie-declaration.js";

    private readonly IGetCookiesOptimizelyClient _client;
    private readonly IOptions<GetCookiesOptimizelyOptions> _options;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public GetCookiesDeclarationTagHelper(
        IGetCookiesOptimizelyClient client,
        IOptions<GetCookiesOptimizelyOptions> options,
        IHttpContextAccessor httpContextAccessor)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    /// <summary>
    /// Optional two-letter language override (for example, <c>"en"</c> or <c>"no"</c>).
    /// </summary>
    [HtmlAttributeName("language")]
    public string? Language { get; set; }

    /// <summary>
    /// Optional layout override (<c>accordion</c>, <c>table</c>, <c>cards</c>, or <c>flat</c>).
    /// </summary>
    [HtmlAttributeName("layout")]
    public string? Layout { get; set; }

    /// <summary>
    /// Optional comma-separated columns override.
    /// </summary>
    [HtmlAttributeName("columns")]
    public string? Columns { get; set; }

    /// <summary>
    /// Rendering mode override: <c>"server"</c> or <c>"embed"</c>.
    /// </summary>
    [HtmlAttributeName("mode")]
    public string? Mode { get; set; }

    /// <summary>
    /// Whether to include default GetCookies styles.
    /// </summary>
    [HtmlAttributeName("include-styles")]
    public bool? IncludeStyles { get; set; }

    /// <inheritdoc />
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(output);

        output.TagName = null;

        var opts = _options.Value;
        var effectiveMode = string.IsNullOrWhiteSpace(Mode) ? opts.DeclarationMode : Mode.Trim();

        if (string.Equals(effectiveMode, "embed", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(opts.DomainId))
            {
                output.Content.SetHtmlContent("<!-- GetCookies.Optimizely: DomainId not configured -->");
                return;
            }

            var resolvedLang = OptimizelyContextDetector.ResolveLanguage(Language, opts);
            var resolvedLayout = string.IsNullOrWhiteSpace(Layout) ? opts.DeclarationLayout : Layout.Trim();
            var resolvedColumns = string.IsNullOrWhiteSpace(Columns) ? opts.DeclarationColumns : Columns.Trim();
            var resolvedIncludeStyles = IncludeStyles ?? opts.DeclarationIncludeStyles;
            var scriptUrl = string.IsNullOrWhiteSpace(opts.DeclarationScriptUrl)
                ? DefaultDeclarationScriptUrl
                : opts.DeclarationScriptUrl.Trim();

            var nonce = OptimizelyContextDetector.ResolveCspNonce(
                _httpContextAccessor.HttpContext,
                opts.CspNonceHttpContextItemKey);
            var nonceAttr = string.IsNullOrEmpty(nonce)
                ? string.Empty
                : $" nonce=\"{WebUtility.HtmlEncode(nonce)}\"";

            var html =
                $"<div id=\"getcookies-declaration\" " +
                $"data-domain-id=\"{WebUtility.HtmlEncode(opts.DomainId.Trim())}\" " +
                $"data-language=\"{WebUtility.HtmlEncode(resolvedLang)}\" " +
                $"data-layout=\"{WebUtility.HtmlEncode(resolvedLayout)}\" " +
                $"data-columns=\"{WebUtility.HtmlEncode(resolvedColumns)}\" " +
                $"data-include-styles=\"{(resolvedIncludeStyles ? "true" : "false")}\"></div>\n" +
                $"<script src=\"{WebUtility.HtmlEncode(scriptUrl)}\"{nonceAttr} async></script>";

            output.Content.SetHtmlContent(html);
            return;
        }

        var serverHtml = await _client.RenderDeclarationAsync(Language, Layout, Columns, IncludeStyles);
        output.Content.SetHtmlContent(serverHtml);
    }
}
