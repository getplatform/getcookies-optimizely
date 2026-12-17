using System.Net;
using System.Text;
using GetCookies.Optimizely.TagHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace GetCookies.Optimizely.Tests;

public sealed class DeclarationClientAndTagHelperTests
{
    [Fact]
    public async Task GetDeclarationHtmlAsync_RequestsExactEndpointAndCachesResponse()
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<div class=\"gc-decl\">Cookies</div>", Encoding.UTF8, "text/html")
        });

        using var httpClient = new HttpClient(handler);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new GetCookiesOptimizelyOptions
        {
            DomainId = "dom_123",
            ApiUrl = "https://api.getcookies.co",
            DeclarationCacheMinutes = 30
        });

        var client = new GetCookiesOptimizelyClient(httpClient, cache, options, NullLogger<GetCookiesOptimizelyClient>.Instance);

        var firstHtml = await client.GetDeclarationHtmlAsync(language: "no", layout: "table", columns: "name,duration", includeStyles: false);
        var secondHtml = await client.GetDeclarationHtmlAsync(language: "no", layout: "table", columns: "name,duration", includeStyles: false);

        Assert.Equal("<div class=\"gc-decl\">Cookies</div>", firstHtml);
        Assert.Equal(firstHtml, secondHtml);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(
            "https://api.getcookies.co/api/v1/public/cookie-declaration/domains/dom_123?format=html&language=no&layout=table&columns=name%2Cduration&include_styles=false",
            handler.LastRequestUri?.ToString());
    }

    [Fact]
    public async Task RenderDeclarationAsync_On403Forbidden_ReturnsPaidPlanDiagnosticComment()
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        using var httpClient = new HttpClient(handler);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new GetCookiesOptimizelyOptions
        {
            DomainId = "dom_free",
            DefaultLanguage = "en",
            UseContentCultureForDeclaration = false
        });

        var client = new GetCookiesOptimizelyClient(httpClient, cache, options, NullLogger<GetCookiesOptimizelyClient>.Instance);

        var rendered = await client.RenderDeclarationAsync();
        var rawHtml = await client.GetDeclarationHtmlAsync();

        Assert.Null(rawHtml);
        Assert.Equal(
            "<!-- GetCookies.Optimizely: Live Cookie Declaration requires a paid GetCookies plan (https://getcookies.co/pricing) -->",
            rendered);
    }

    [Fact]
    public async Task GetDeclarationJsonAsync_SnakeCaseAndCategoryGroupingFallback_ParsesAndGroupsCookies()
    {
        const string json = """
        {
          "domain_id": "dom_json",
          "domain_name": "example.no",
          "language": "no",
          "cookies": [
            {
              "name": "_ga",
              "provider": "Google",
              "category": "analytics",
              "duration": "2 years",
              "description": "Analytics ID"
            },
            {
              "name": "ASP.NET_SessionId",
              "provider": "Optimizely",
              "category": "necessary",
              "duration": "Session",
              "description": "Session state"
            }
          ]
        }
        """;

        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        using var httpClient = new HttpClient(handler);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new GetCookiesOptimizelyOptions
        {
            DomainId = "dom_json",
            DefaultLanguage = "no",
            UseContentCultureForDeclaration = false
        });

        var client = new GetCookiesOptimizelyClient(httpClient, cache, options, NullLogger<GetCookiesOptimizelyClient>.Instance);

        var result = await client.GetDeclarationJsonAsync("no");

        Assert.NotNull(result);
        Assert.Equal("dom_json", result.DomainId);
        Assert.Equal("example.no", result.DomainName);
        Assert.Equal(2, result.TotalCookies);
        Assert.Equal(2, result.Categories.Count);
        Assert.Contains(result.Categories, c => c.Key == "analytics" && c.Cookies.Count == 1);
        Assert.Contains(result.Categories, c => c.Key == "necessary" && c.Cookies.Count == 1);
        Assert.Equal(
            "https://api.getcookies.co/api/v1/public/cookie-declaration/domains/dom_json?language=no",
            handler.LastRequestUri?.ToString());
    }

    [Fact]
    public async Task DeclarationTagHelper_EmbedMode_RendersContainerAndAsyncEmbedScript()
    {
        var client = Substitute.For<IGetCookiesOptimizelyClient>();
        var options = Options.Create(new GetCookiesOptimizelyOptions
        {
            DomainId = "dom_embed",
            DefaultLanguage = "en",
            UseContentCultureForDeclaration = false
        });

        var httpContext = new DefaultHttpContext();
        httpContext.Items["CspNonce"] = "embed-nonce";
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        var tagHelper = new GetCookiesDeclarationTagHelper(client, options, accessor)
        {
            Mode = "embed",
            Language = "no",
            Layout = "table",
            Columns = "name,provider",
            IncludeStyles = false
        };

        var output = CreateTagHelperOutput("getcookies-declaration");
        await tagHelper.ProcessAsync(CreateTagHelperContext("getcookies-declaration"), output);

        var rendered = output.Content.GetContent();
        Assert.Contains("<div id=\"getcookies-declaration\"", rendered);
        Assert.Contains("data-domain-id=\"dom_embed\"", rendered);
        Assert.Contains("data-language=\"no\"", rendered);
        Assert.Contains("data-layout=\"table\"", rendered);
        Assert.Contains("data-columns=\"name,provider\"", rendered);
        Assert.Contains("data-include-styles=\"false\"", rendered);
        Assert.Contains("<script src=\"https://api.getcookies.co/api/v1/widget/cookie-declaration.js\" nonce=\"embed-nonce\" async></script>", rendered);
        await client.DidNotReceiveWithAnyArgs().RenderDeclarationAsync();
    }

    [Fact]
    public async Task PreferencesButtonTagHelper_RendersAccessibleButton()
    {
        var tagHelper = new GetCookiesPreferencesButtonTagHelper
        {
            Label = "Manage cookies",
            CssClass = "btn btn-link"
        };

        var output = CreateTagHelperOutput("getcookies-preferences-button");
        await tagHelper.ProcessAsync(CreateTagHelperContext("getcookies-preferences-button"), output);

        Assert.Equal("button", output.TagName);
        Assert.Equal("button", output.Attributes["type"]?.Value);
        Assert.True(output.Attributes.ContainsName("data-getcookies-preferences"));
        Assert.Equal("btn btn-link", output.Attributes["class"]?.Value);
        Assert.Equal(
            "window.GetCookies&&window.GetCookies.openPreferences&&window.GetCookies.openPreferences()",
            output.Attributes["onclick"]?.Value);
        Assert.Equal("Manage cookies", output.Content.GetContent());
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

    private sealed class RecordingHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public Uri? LastRequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequestUri = request.RequestUri;
            return Task.FromResult(responder(request));
        }
    }
}
