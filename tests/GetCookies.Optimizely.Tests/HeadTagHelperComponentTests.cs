using GetCookies.Optimizely.TagHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace GetCookies.Optimizely.Tests;

public sealed class HeadTagHelperComponentTests
{
    [Fact]
    public void Process_HeadTagWithAutoInjectEnabled_PrependsScriptFirstInHead()
    {
        var options = Options.Create(new GetCookiesOptimizelyOptions
        {
            DomainId = "dom_head_1",
            AutoInjectHeadScript = true
        });

        var httpContext = new DefaultHttpContext();
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        var component = new GetCookiesHeadTagHelperComponent(options, accessor);
        Assert.Equal(int.MinValue, component.Order);

        var context = CreateTagHelperContext("head");
        var output = CreateTagHelperOutput("head");

        component.Process(context, output);

        var preContent = output.PreContent.GetContent();
        Assert.Contains("https://api.getcookies.co/api/v1/widget/loader.js?id=dom_head_1", preContent);
        Assert.True(httpContext.Items.ContainsKey(GetCookiesHeadTagHelperComponent.HeadRenderedItemKey));
    }

    [Fact]
    public void Process_CalledTwiceOrWithManualTagHelper_DeduplicatesViaHttpContextItems()
    {
        var options = Options.Create(new GetCookiesOptimizelyOptions
        {
            DomainId = "dom_head_dedup",
            AutoInjectHeadScript = true
        });

        var httpContext = new DefaultHttpContext();
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        var component = new GetCookiesHeadTagHelperComponent(options, accessor);
        var headContext = CreateTagHelperContext("head");
        var firstHeadOutput = CreateTagHelperOutput("head");

        component.Process(headContext, firstHeadOutput);
        Assert.NotEmpty(firstHeadOutput.PreContent.GetContent());

        // Second component invocation on the same HttpContext must be a no-op
        var secondHeadOutput = CreateTagHelperOutput("head");
        component.Process(headContext, secondHeadOutput);
        Assert.Empty(secondHeadOutput.PreContent.GetContent());

        // Manual <getcookies-head /> in the same request must also suppress output
        var manualTagHelper = new GetCookiesHeadTagHelper(options, accessor);
        var manualOutput = CreateTagHelperOutput("getcookies-head");
        manualTagHelper.Process(CreateTagHelperContext("getcookies-head"), manualOutput);
        Assert.True(manualOutput.IsContentModified || manualOutput.TagName is null);
        Assert.Empty(manualOutput.Content.GetContent());
    }

    [Fact]
    public void Process_AutoInjectDisabled_DoesNotInjectScript()
    {
        var options = Options.Create(new GetCookiesOptimizelyOptions
        {
            DomainId = "dom_head_disabled",
            AutoInjectHeadScript = false
        });

        var httpContext = new DefaultHttpContext();
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        var component = new GetCookiesHeadTagHelperComponent(options, accessor);
        var output = CreateTagHelperOutput("head");

        component.Process(CreateTagHelperContext("head"), output);

        Assert.Empty(output.PreContent.GetContent());
        Assert.False(httpContext.Items.ContainsKey(GetCookiesHeadTagHelperComponent.HeadRenderedItemKey));
    }

    private static TagHelperContext CreateTagHelperContext(string tagName) =>
        new(
            tagName: tagName,
            allAttributes: new TagHelperAttributeList(),
            items: new Dictionary<object, object>(),
            uniqueId: Guid.NewGuid().ToString("N"));

    private static TagHelperOutput CreateTagHelperOutput(string tagName) =>
        new(
            tagName: tagName,
            attributes: new TagHelperAttributeList(),
            getChildContentAsync: (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
}
