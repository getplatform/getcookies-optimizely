using Microsoft.AspNetCore.Razor.TagHelpers;

namespace GetCookies.Optimizely.TagHelpers;

/// <summary>
/// Renders an accessible button that opens the GetCookies consent preferences dialog.
/// </summary>
[HtmlTargetElement("getcookies-preferences-button")]
public sealed class GetCookiesPreferencesButtonTagHelper : TagHelper
{
    /// <summary>
    /// Button text rendered when no child content is provided.
    /// </summary>
    [HtmlAttributeName("label")]
    public string Label { get; set; } = "Cookie settings";

    /// <summary>
    /// Optional CSS class name(s) applied to the rendered <c>&lt;button&gt;</c>.
    /// </summary>
    [HtmlAttributeName("class")]
    public string? CssClass { get; set; }

    /// <inheritdoc />
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(output);

        output.TagName = "button";
        output.TagMode = TagMode.StartTagAndEndTag;

        output.Attributes.SetAttribute("type", "button");
        output.Attributes.SetAttribute(new TagHelperAttribute("data-getcookies-preferences", null, HtmlAttributeValueStyle.Minimized));
        output.Attributes.SetAttribute(
            "onclick",
            "window.GetCookies&&window.GetCookies.openPreferences&&window.GetCookies.openPreferences()");

        if (!string.IsNullOrWhiteSpace(CssClass))
        {
            output.Attributes.SetAttribute("class", CssClass);
        }

        var childContent = await output.GetChildContentAsync();
        if (childContent.IsEmptyOrWhiteSpace)
        {
            output.Content.SetContent(string.IsNullOrWhiteSpace(Label) ? "Cookie settings" : Label);
        }
        else
        {
            output.Content.SetHtmlContent(childContent);
        }
    }
}
