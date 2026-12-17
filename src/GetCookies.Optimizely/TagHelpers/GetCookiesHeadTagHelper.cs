using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Options;

namespace GetCookies.Optimizely.TagHelpers;

/// <summary>
/// Renders the synchronous GetCookies loader <c>&lt;script&gt;</c> tag manually inside <c>&lt;head&gt;</c>.
/// Automatically deduplicates if <see cref="GetCookiesHeadTagHelperComponent"/> already injected the script.
/// </summary>
[HtmlTargetElement("getcookies-head")]
public sealed class GetCookiesHeadTagHelper : TagHelper
{
    private readonly IOptions<GetCookiesOptimizelyOptions> _options;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public GetCookiesHeadTagHelper(
        IOptions<GetCookiesOptimizelyOptions> options,
        IHttpContextAccessor httpContextAccessor)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    /// <inheritdoc />
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(output);

        output.TagName = null;

        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext is not null)
        {
            if (httpContext.Items.ContainsKey(GetCookiesHeadTagHelperComponent.HeadRenderedItemKey))
            {
                output.SuppressOutput();
                return;
            }

            httpContext.Items[GetCookiesHeadTagHelperComponent.HeadRenderedItemKey] = true;
        }

        var script = HeadScriptBuilder.Build(_options.Value, httpContext);
        output.Content.SetHtmlContent(script);
    }
}
