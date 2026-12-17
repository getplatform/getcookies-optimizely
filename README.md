# GetCookies.Optimizely

GDPR/CCPA-compliant cookie consent management and live cookie declaration for **Optimizely CMS 12** (Episerver) on **.NET 8** and **.NET 9**.

- Automatic synchronous `<head>` injection (zero `_Layout.cshtml` edits required)
- Automatic suppression in Optimizely CMS Edit Mode, Preview Mode, and CMS shell routes (`/EPiServer`, `/Util/`, `?epieditmode=True|False`)
- Google Consent Mode v2 & Microsoft UET Consent Mode support
- Content Security Policy (CSP) `nonce` support
- Server-rendered and JS-embedded live Cookie Declaration TagHelper (`<getcookies-declaration />`) with Optimizely content language detection (`nb`/`nn` automatically mapped to `no`)
- Zero external NuGet dependencies — compatible across all Optimizely CMS 12.x and Commerce 14.x minor versions

## Installation

```bash
dotnet add package GetCookies.Optimizely
```

## Quick Start

### 1. Register services in `Program.cs`

```csharp
builder.Services.AddGetCookiesOptimizely(builder.Configuration);
```

Or configure options inline:

```csharp
builder.Services.AddGetCookiesOptimizely(options =>
{
    options.DomainId = "your-getcookies-domain-id";
});
```

### 2. Add configuration to `appsettings.json`

```json
{
  "GetCookies": {
    "DomainId": "your-getcookies-domain-id",
    "EnableAutoBlocking": true,
    "EnableUetConsentMode": true,
    "AutoInjectHeadScript": true,
    "SuppressInEditMode": true,
    "UseContentCultureForDeclaration": true,
    "DefaultLanguage": "en",
    "DeclarationLayout": "accordion",
    "DeclarationColumns": "name,provider,duration,description",
    "DeclarationMode": "server",
    "DeclarationIncludeStyles": true,
    "DeclarationCacheMinutes": 30,
    "CspNonceHttpContextItemKey": "CspNonce"
  }
}
```

### 3. Enable TagHelpers in `_ViewImports.cshtml` (for declaration & preferences button)

```cshtml
@addTagHelper *, GetCookies.Optimizely
```

## How Automatic `<head>` Injection & Edit-Mode Suppression Work

When `AutoInjectHeadScript` is `true` (default), `GetCookiesHeadTagHelperComponent` runs with `Order = int.MinValue` and prepends the synchronous GetCookies loader `<script>` as the **very first element inside `<head>`** — ensuring auto-blocking and Google Consent Mode v2 / UET Consent Mode initialize before any tracking scripts execute.

- **No manual `_Layout.cshtml` edits needed** when `<head>` is processed by Razor.
- If you prefer manual placement, set `AutoInjectHeadScript` to `false` and add `<getcookies-head />` inside `<head>`. Even if both are present, a per-request `HttpContext.Items` guard prevents duplicate script tags.
- When `SuppressInEditMode` is `true` (default), the loader script is automatically replaced with an HTML comment during Optimizely CMS On-Page Editing, Preview mode (`?epieditmode=True` / `?epieditmode=False` / `epi.editmode`), and CMS shell requests (`/EPiServer`, `/Util/`), so editors never have to dismiss a consent banner while editing pages.

## Cookie Declaration (`<getcookies-declaration />`)

> **Note:** Live Cookie Declaration requires a paid GetCookies **Starter+** plan ([getcookies.co/pricing](https://getcookies.co/pricing)). On the Free plan, the TagHelper safely outputs a non-intrusive HTML comment instead of failing.

Render the live cookie declaration on your Privacy / Cookie Policy page:

```cshtml
<getcookies-declaration />
```

You can override language, layout, columns, styles, or rendering mode per usage:

```cshtml
<getcookies-declaration
    language="no"
    layout="table"
    columns="name,provider,duration,description"
    mode="server"
    include-styles="true" />
```

- `mode="server"` (default): Fetches and caches HTML from the GetCookies API (`IMemoryCache`, configurable via `DeclarationCacheMinutes`).
- `mode="embed"`: Renders `<div id="getcookies-declaration" ...></div>` and loads `cookie-declaration.js` asynchronously.
- When `language` is omitted and `UseContentCultureForDeclaration` is `true`, the current Optimizely UI culture (`CultureInfo.CurrentUICulture`) is used automatically, mapping `nb` and `nn` to `no`.

## Preferences Button (`<getcookies-preferences-button />`)

Add a footer or policy-page button that reopens the GetCookies consent preferences modal:

```cshtml
<getcookies-preferences-button label="Cookie settings" class="btn btn-link" />
```

## Paid Mode Admin Studio (`<getcookies-admin-studio />`)

Drop the self-contained Admin Studio TagHelper into an authenticated Optimizely CMS admin view (never on public pages):

```cshtml
<getcookies-admin-studio />
<!-- or <getcookies-optimizely-studio /> -->
```

- **1-Click Connect**: Captures `DomainId` and `PluginToken` (`gcpat_...`) automatically.
- **1-Click "Match My Site's Design"** (`MatchSiteStyleAsync`): Extracts your site's palette, font, and corner radius and applies them to your live banner (Paid Mode).
- **Custom Banner Styling** (`UpdateAppearanceAsync`): Customize colors, layout (`box|banner|bar`), position, and border radius directly inside Optimizely (Paid Mode).
- **Always-Updated Cookie Page & Visibility Controls** (`UpdateDeclarationSettingsAsync`): Choose which detected cookies appear in `<getcookies-declaration />` and automatically invalidate `IMemoryCache`.
- **Free / Unconnected Mode**: Displays a locked **Paid Mode Preview** with detected cookies and an **"Activate Paid Mode on GetCookies.co →"** CTA.

## CSP Nonce Support

If your Optimizely site enforces a strict Content Security Policy, store the per-request script nonce in `HttpContext.Items["CspNonce"]` (or `"csp-nonce"` / `"ScriptNonce"`, or configure `CspNonceHttpContextItemKey`). The TagHelpers and `<head>` component will automatically attach `nonce="..."` to rendered `<script>` tags.

## Support & Links

- Website & Dashboard: [https://getcookies.co](https://getcookies.co)
- Issues & Bug Reports: [https://github.com/getplatform/getcookies-optimizely/issues](https://github.com/getplatform/getcookies-optimizely/issues)
