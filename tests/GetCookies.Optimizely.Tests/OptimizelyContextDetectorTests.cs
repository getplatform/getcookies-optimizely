using System.Globalization;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace GetCookies.Optimizely.Tests;

public sealed class OptimizelyContextDetectorTests
{
    [Theory]
    [InlineData("/EPiServer")]
    [InlineData("/EPiServer/CMS")]
    [InlineData("/episerver/cms/content")]
    [InlineData("/Util/login.aspx")]
    [InlineData("/util/editor/tinymce")]
    public void IsOptimizelyEditOrShellRequest_ShellPaths_ReturnsTrue(string path)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = path;

        Assert.True(OptimizelyContextDetector.IsOptimizelyEditOrShellRequest(httpContext));
    }

    [Theory]
    [InlineData("?epieditmode=True")]
    [InlineData("?epieditmode=False")]
    [InlineData("?epi.editmode=true")]
    [InlineData("?foo=bar&epieditmode=true")]
    public void IsOptimizelyEditOrShellRequest_EditModeQueryParams_ReturnsTrue(string queryString)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/en/about-us";
        httpContext.Request.QueryString = new QueryString(queryString);

        Assert.True(OptimizelyContextDetector.IsOptimizelyEditOrShellRequest(httpContext));
    }

    [Fact]
    public void IsOptimizelyEditOrShellRequest_NormalVisitorUrl_ReturnsFalse()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/en/products/example";
        httpContext.Request.QueryString = new QueryString("?utm_source=newsletter");

        Assert.False(OptimizelyContextDetector.IsOptimizelyEditOrShellRequest(httpContext));
    }

    [Theory]
    [InlineData("nb-NO", "no")]
    [InlineData("nn-NO", "no")]
    [InlineData("sv-SE", "sv")]
    [InlineData("da-DK", "da")]
    public void ResolveLanguage_ContentCulture_MapsNorwegianAndPreservesOtherCultures(string cultureName, string expected)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(cultureName);
            var options = new GetCookiesOptimizelyOptions
            {
                UseContentCultureForDeclaration = true,
                DefaultLanguage = "en"
            };

            var resolved = OptimizelyContextDetector.ResolveLanguage(null, options);

            Assert.Equal(expected, resolved);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Fact]
    public void ResolveLanguage_ExplicitLanguageOverridesCulture()
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("nb-NO");
            var options = new GetCookiesOptimizelyOptions
            {
                UseContentCultureForDeclaration = true,
                DefaultLanguage = "en"
            };

            var resolved = OptimizelyContextDetector.ResolveLanguage("de", options);

            Assert.Equal("de", resolved);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Fact]
    public void ResolveCspNonce_ChecksConfiguredAndFallbackKeys()
    {
        var contextWithPrimary = new DefaultHttpContext();
        contextWithPrimary.Items["CustomNonce"] = "nonce-primary";
        Assert.Equal("nonce-primary", OptimizelyContextDetector.ResolveCspNonce(contextWithPrimary, "CustomNonce"));

        var contextWithFallback = new DefaultHttpContext();
        contextWithFallback.Items["csp-nonce"] = "nonce-fallback";
        Assert.Equal("nonce-fallback", OptimizelyContextDetector.ResolveCspNonce(contextWithFallback, "CspNonce"));
    }
}
