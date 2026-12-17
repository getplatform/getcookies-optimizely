using Microsoft.AspNetCore.Http;
using Xunit;

namespace GetCookies.Optimizely.Tests;

public sealed class HeadScriptBuilderTests
{
    [Fact]
    public void Build_DefaultOptions_EmitsSynchronousOptimizelyScriptWithoutAsyncOrDefer()
    {
        var options = new GetCookiesOptimizelyOptions
        {
            DomainId = "dom_opti_123"
        };

        var html = HeadScriptBuilder.Build(options, new DefaultHttpContext());

        Assert.Contains("src=\"https://api.getcookies.co/api/v1/widget/loader.js?id=dom_opti_123\"", html);
        Assert.Contains("data-platform=\"optimizely\"", html);
        Assert.Contains("data-cfasync=\"false\"", html);
        Assert.Contains("data-no-optimize=\"1\"", html);
        Assert.Contains("data-no-defer=\"1\"", html);
        Assert.DoesNotContain(" async", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" defer", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data-blocking=\"off\"", html);
        Assert.DoesNotContain("data-uet=\"off\"", html);
        Assert.DoesNotContain("data-preview=", html);
        Assert.DoesNotContain("nonce=", html);
    }

    [Fact]
    public void Build_DisabledBlockingAndUetAndPreviewEnabled_EmitsExpectedAttributes()
    {
        var options = new GetCookiesOptimizelyOptions
        {
            DomainId = "dom_opti_456",
            EnableAutoBlocking = false,
            EnableUetConsentMode = false,
            PreviewMode = true
        };

        var html = HeadScriptBuilder.Build(options, new DefaultHttpContext());

        Assert.Contains("data-blocking=\"off\"", html);
        Assert.Contains("data-uet=\"off\"", html);
        Assert.Contains("data-preview=\"true\"", html);
    }

    [Fact]
    public void Build_WithCspNonceInHttpContext_EmitsNonceAttribute()
    {
        var options = new GetCookiesOptimizelyOptions
        {
            DomainId = "dom_opti_789"
        };

        var httpContext = new DefaultHttpContext();
        httpContext.Items["CspNonce"] = "nonce-abc-123";

        var html = HeadScriptBuilder.Build(options, httpContext);

        Assert.Contains("nonce=\"nonce-abc-123\"", html);
    }

    [Fact]
    public void Build_MissingDomainId_ReturnsDiagnosticComment()
    {
        var options = new GetCookiesOptimizelyOptions
        {
            DomainId = ""
        };

        var html = HeadScriptBuilder.Build(options, new DefaultHttpContext());

        Assert.Equal("<!-- GetCookies.Optimizely: DomainId not configured -->", html);
    }

    [Fact]
    public void Build_InOptimizelyEditMode_ReturnsSuppressedComment()
    {
        var options = new GetCookiesOptimizelyOptions
        {
            DomainId = "dom_opti_123",
            SuppressInEditMode = true
        };

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/EPiServer/CMS";

        var html = HeadScriptBuilder.Build(options, httpContext);

        Assert.Equal("<!-- GetCookies.Optimizely: suppressed in Optimizely edit mode -->", html);
    }
}
