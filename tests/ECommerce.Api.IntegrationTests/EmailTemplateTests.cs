using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Infrastructure.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.IntegrationTests;

public sealed class EmailTemplateTests
{
    [Fact]
    public void RendersBrandedHtmlAndPlainTextFromTheSameData()
    {
        var result = Renderer("https://shop.example.test/nexora").RenderNotification(new NotificationEmailTemplateData(
            "A notification", "Hello, customer", "First line\r\nSecond line",
            [new EmailTemplateDetail("Reference", "DEMO-001")],
            new EmailTemplateAction("Browse products", "/products?sort=name&search=screen#list")));

        Assert.Equal("A notification", result.Subject);
        Assert.Contains(">Nexora</td>", result.HtmlBody);
        Assert.Contains("<h1", result.HtmlBody);
        Assert.Contains("Hello, customer", result.HtmlBody);
        Assert.Contains("First line<br>Second line", result.HtmlBody);
        Assert.Contains("DEMO-001", result.HtmlBody);
        Assert.Contains("href=\"https://shop.example.test/nexora/products?sort=name&amp;search=screen#list\"", result.HtmlBody);
        Assert.Equal("""
            A notification

            Hello, customer

            First line
            Second line

            Reference: DEMO-001

            Browse products: https://shop.example.test/nexora/products?sort=name&search=screen#list

            Nexora
            """.ReplaceLineEndings("\n"), result.PlainTextBody.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void EscapesAllDynamicHtmlTextAndPreservesItsPlainTextMeaning()
    {
        const string title = "<title> & \"quote\"";
        const string greeting = "<img src=x onerror=alert(1)>";
        const string body = "<script>alert('body')</script>";
        const string label = "<label>";
        const string value = "<value>";
        const string actionLabel = "<action>";
        var result = Renderer("https://shop.example.test/").RenderNotification(new NotificationEmailTemplateData(
            title, greeting, body, [new EmailTemplateDetail(label, value)],
            new EmailTemplateAction(actionLabel, "/products?q=\"test\"&sort=name")));

        Assert.Equal(title, result.Subject);
        foreach (var (raw, encoded) in new[]
        {
            (title, "&lt;title&gt; &amp; &quot;quote&quot;"),
            (greeting, "&lt;img src=x onerror=alert(1)&gt;"),
            (body, "&lt;script&gt;alert(&#x27;body&#x27;)&lt;/script&gt;"),
            (label, "&lt;label&gt;"),
            (value, "&lt;value&gt;"),
            (actionLabel, "&lt;action&gt;")
        })
        {
            Assert.Contains(raw, result.PlainTextBody);
            Assert.DoesNotContain(raw, result.HtmlBody);
            Assert.Contains(encoded, result.HtmlBody);
        }
        Assert.Contains("href=\"https://shop.example.test/products?q=%22test%22&amp;sort=name\"", result.HtmlBody);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OmitsOptionalSectionsWithoutRequiringAnApplicationUrl(bool emptyDetails)
    {
        var result = Renderer(null).RenderNotification(new NotificationEmailTemplateData(
            "A notification", "Hello", "Body", emptyDetails ? [] : null));

        Assert.DoesNotContain("<th", result.HtmlBody);
        Assert.DoesNotContain("<a ", result.HtmlBody);
        Assert.Equal("A notification\n\nHello\n\nBody\n\nNexora", result.PlainTextBody);
    }

    [Fact]
    public void RequiresAnApplicationUrlWhenRenderingAnAction()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Renderer(null).RenderNotification(WithAction("/products")));
        Assert.Contains("EmailTemplates:ApplicationBaseUrl", error.Message);
    }

    [Fact]
    public void RejectsMultilineSubjects()
    {
        Assert.Throws<ArgumentException>(() => Renderer(null).RenderNotification(
            new NotificationEmailTemplateData("Title\r\nBcc: other@example.test", "Hello", "Body")));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,unsafe")]
    [InlineData("https://elsewhere.example.test/products")]
    [InlineData("//elsewhere.example.test/products")]
    [InlineData("/\\elsewhere.example.test/products")]
    [InlineData("/\t/elsewhere.example.test/products")]
    [InlineData("/../outside")]
    [InlineData("/%2e%2e/outside")]
    [InlineData("/..%2foutside")]
    public void RejectsUnsafeOrOutOfApplicationActionUrls(string path)
    {
        Assert.Throws<ArgumentException>(() => Renderer("https://shop.example.test/nexora/").RenderNotification(WithAction(path)));
    }

    [Theory]
    [InlineData("http://shop.example.test/")]
    [InlineData("ftp://shop.example.test/")]
    [InlineData("https://someone@shop.example.test/")]
    [InlineData("https://shop.example.test/?seed=0")]
    [InlineData("https://shop.example.test/#top")]
    [InlineData("/nexora")]
    public void OptionsRejectInvalidApplicationBaseUrls(string baseUrl)
    {
        using var provider = Bind(baseUrl);
        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IEmailTemplateRenderer>());
        Assert.Contains("application base URL", error.Message);
    }

    [Fact]
    public void BoundOptionsAllowLocalDevelopmentAndResolveTheActionLink()
    {
        using var provider = Bind("http://localhost:4200/");
        var result = provider.GetRequiredService<IEmailTemplateRenderer>().RenderNotification(WithAction("/products"));
        Assert.Contains("Products: http://localhost:4200/products", result.PlainTextBody);
        Assert.Contains("href=\"http://localhost:4200/products\"", result.HtmlBody);
    }

    private static NotificationEmailTemplateData WithAction(string path) =>
        new("A notification", "Hello", "Body", Action: new EmailTemplateAction("Products", path));

    private static NexoraEmailTemplateRenderer Renderer(string? baseUrl) =>
        new(Options.Create(new EmailTemplateSettings { ApplicationBaseUrl = baseUrl }));

    private static ServiceProvider Bind(string baseUrl)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["EmailTemplates:ApplicationBaseUrl"] = baseUrl }).Build());
        services.AddOptions<EmailTemplateSettings>().BindConfiguration(EmailTemplateSettings.SectionName).ValidateDataAnnotations();
        services.AddSingleton<IEmailTemplateRenderer, NexoraEmailTemplateRenderer>();
        return services.BuildServiceProvider();
    }
}
