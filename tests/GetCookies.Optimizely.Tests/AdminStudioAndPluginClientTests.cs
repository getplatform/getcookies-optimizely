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

public sealed class AdminStudioAndPluginClientTests
{
    private const string SampleDomainId = "1b4e28ba-2fa1-11d2-883f-0016d3cca427";
    private const string SampleToken = "gcpat_optimizely_token_123";

    [Fact]
    public async Task PluginClient_Methods_CallExpectedEndpoints_AndInvalidateDeclarationCache()
    {
        var htmlCalls = 0;
        var handler = new RecordingHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (req.Method == HttpMethod.Get && path.Contains("/public/cookie-declaration/"))
            {
                htmlCalls++;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"<div>opt-decl-{htmlCalls}</div>", Encoding.UTF8, "text/html")
                };
            }

            if (req.Method == HttpMethod.Get && path.EndsWith("/status"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                    {
                      "domain_id": "1b4e28ba-2fa1-11d2-883f-0016d3cca427",
                      "authenticated": true,
                      "paid_mode": true,
                      "plan_tier": "starter",
                      "appearance": { "primary_color": "#2563eb", "border_radius": 8 },
                      "declaration": { "layout": "accordion", "cookies": [ { "name": "_ga", "visibility_key": "_ga|.example.com", "visible": true } ] }
                    }
                    """, Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Post && path.EndsWith("/match-style"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"applied":true,"palette_source":"page","appearance":{"primary_color":"#0f766e"}}""", Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Patch && path.EndsWith("/appearance"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"updated":true,"appearance":{"layout":"bar","border_radius":16}}""", Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"updated":true,"total_detected_cookies":3,"visible_cookies_count":2,"hidden_cookies_count":1,"cookies":[]}""", Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new GetCookiesOptimizelyOptions
        {
            DomainId = SampleDomainId,
            PluginToken = SampleToken,
            UseContentCultureForDeclaration = false
        });
        var client = new GetCookiesOptimizelyClient(http, cache, options, NullLogger<GetCookiesOptimizelyClient>.Instance);

        var status = await client.GetPluginStatusAsync("en");
        Assert.NotNull(status);
        Assert.True(status!.PaidMode);
        Assert.Equal($"Bearer {SampleToken}", handler.LastAuthorization);
        Assert.Equal(SampleToken, handler.LastApiKey);

        var match = await client.MatchSiteStyleAsync("https://example.com/", true, "page");
        Assert.True(match.Success);
        Assert.Equal("#0f766e", match.Appearance?.PrimaryColor);

        var app = await client.UpdateAppearanceAsync(new GetCookiesAppearanceUpdate { Layout = "bar", BorderRadius = 16 });
        Assert.True(app.Success);
        Assert.Equal("bar", app.Appearance?.Layout);

        Assert.Equal("<div>opt-decl-1</div>", await client.GetDeclarationHtmlAsync());
        Assert.Equal("<div>opt-decl-1</div>", await client.GetDeclarationHtmlAsync());
        Assert.Equal(1, htmlCalls);

        var decl = await client.UpdateDeclarationSettingsAsync(new GetCookiesDeclarationSettingsUpdate
        {
            Enabled = true,
            Layout = "table",
            HiddenCookies = ["_fbp|.example.com"]
        });
        Assert.True(decl.Success);
        Assert.Equal(2, decl.VisibleCookiesCount);

        Assert.Equal("<div>opt-decl-2</div>", await client.GetDeclarationHtmlAsync());
        Assert.Equal(2, htmlCalls);
    }

    [Fact]
    public async Task AdminStudioTagHelper_RendersPaidAndFreeModes()
    {
        var client = Substitute.For<IGetCookiesOptimizelyClient>();
        client.GetPluginStatusAsync("en", Arg.Any<CancellationToken>())
            .Returns(
                new GetCookiesPluginStatus
                {
                    DomainId = SampleDomainId,
                    PaidMode = true,
                    PlanTier = "pro",
                    Declaration = new GetCookiesDeclarationDetails
                    {
                        Cookies = [new GetCookiesDetectedCookie { Name = "_ga", VisibilityKey = "_ga|.example.com", Visible = true }]
                    }
                },
                new GetCookiesPluginStatus
                {
                    DomainId = SampleDomainId,
                    PaidMode = false,
                    PlanTier = "free",
                    Urls = new GetCookiesPluginUrls { Upgrade = $"https://getcookies.co/billing?domain={SampleDomainId}" }
                });

        var options = Options.Create(new GetCookiesOptimizelyOptions
        {
            DomainId = SampleDomainId,
            PluginToken = SampleToken,
            UseContentCultureForDeclaration = false
        });
        var httpContext = new DefaultHttpContext();
        httpContext.Items["CspNonce"] = "opt-nonce";
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        var tagHelper = new GetCookiesAdminStudioTagHelper(client, options, accessor);

        var paidOut = CreateOutput();
        await tagHelper.ProcessAsync(CreateContext(), paidOut);
        var paidHtml = paidOut.Content.GetContent();
        Assert.Contains("data-paid-mode=\"true\"", paidHtml);
        Assert.Contains("Paid Mode Active (pro)", paidHtml);
        Assert.Contains("Match My Site's Design", paidHtml);
        Assert.Contains("Showing 1 of 1 detected cookies", paidHtml);
        Assert.Contains("nonce=\"opt-nonce\"", paidHtml);

        var freeOut = CreateOutput();
        await tagHelper.ProcessAsync(CreateContext(), freeOut);
        var freeHtml = freeOut.Content.GetContent();
        Assert.Contains("data-paid-mode=\"false\"", freeHtml);
        Assert.Contains("Paid Mode Preview (Starter+)", freeHtml);
        Assert.Contains("Activate Paid Mode on GetCookies.co", freeHtml);
    }

    private static TagHelperContext CreateContext() =>
        new("getcookies-admin-studio", new TagHelperAttributeList(), new Dictionary<object, object>(), Guid.NewGuid().ToString("N"));

    private static TagHelperOutput CreateOutput() =>
        new("getcookies-admin-studio", new TagHelperAttributeList(), (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));

    private sealed class RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public string? LastAuthorization { get; private set; }
        public string? LastApiKey { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastAuthorization = request.Headers.Authorization?.ToString();
            LastApiKey = request.Headers.TryGetValues("X-API-Key", out var v) ? v.FirstOrDefault() : null;
            return Task.FromResult(responder(request));
        }
    }
}
