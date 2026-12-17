using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Options;

namespace GetCookies.Optimizely;

/// <summary>
/// Automatically injects the synchronous GetCookies loader script as the first element inside <c>&lt;head&gt;</c>
/// when <see cref="GetCookiesOptimizelyOptions.AutoInjectHeadScript"/> is enabled.
/// </summary>
public sealed class GetCookiesHeadTagHelperComponent : TagHelperComponent
{
    internal const string HeadRenderedItemKey = "GetCookies.Optimizely.HeadRendered";

    private readonly IOptions<GetCookiesOptimizelyOptions> _options;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public GetCookiesHeadTagHelperComponent(
        IOptions<GetCookiesOptimizelyOptions> options,
        IHttpContextAccessor httpContextAccessor)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    /// <inheritdoc />
    public override int Order => int.MinValue;

    /// <inheritdoc />
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(output);

        var opts = _options.Value;
        if (!opts.AutoInjectHeadScript)
        {
            return;
        }

        if (!string.Equals(context.TagName, "head", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext is not null)
        {
            if (httpContext.Items.ContainsKey(HeadRenderedItemKey))
            {
                return;
            }

            httpContext.Items[HeadRenderedItemKey] = true;
        }

        var script = HeadScriptBuilder.Build(opts, httpContext);
        output.PreContent.AppendHtml(new HtmlString(script + "\n"));
    }
}
