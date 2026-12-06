using System.Net;
using System.Net.Sockets;
using System.Text;
using ECommerce.Application.DTOs.Email;
using ECommerce.Application.Exceptions;
using ECommerce.Infrastructure.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ECommerce.Api.IntegrationTests;

public sealed class EmailTests
{
    private const string Recipient = "recipient@example.test";
    private const string Sender = "nexora@example.test";
    private const string RejectionText = "Private server response for recipient@example.test";

    [Fact]
    public void DisabledOptionsBindWithoutHostSenderOrCredentials()
    {
        using var provider = Bind(new Dictionary<string, string?>());
        var settings = provider.GetRequiredService<IOptions<EmailSettings>>().Value;
        Assert.False(settings.Enabled);
        Assert.Null(settings.Username);
        Assert.Null(settings.Password);
    }

    [Fact]
    public void EnabledOptionsRequireHostAndSenderWithoutExposingSettings()
    {
        using var provider = Bind(new Dictionary<string, string?> { ["Email:Enabled"] = "true" });
        var error = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<EmailSettings>>().Value);
        Assert.Contains("Email host", error.Message);
        Assert.Contains("sender email address", error.Message);
    }

    [Theory]
    [InlineData("Host", "https://smtp.example.test", "Email host")]
    [InlineData("Port", "0", "Email port")]
    [InlineData("SenderAddress", "Display Name <nexora@example.test>", "sender email address")]
    [InlineData("TlsMode", "99", "TLS mode")]
    [InlineData("TlsMode", "None", "unauthenticated loopback")]
    [InlineData("UseAuthentication", "true", "username and password")]
    [InlineData("ConnectionTimeoutSeconds", "0", "connection timeout")]
    [InlineData("OperationTimeoutSeconds", "121", "operation timeout")]
    public void EnabledOptionsRejectInvalidSettings(string key, string value, string expected)
    {
        var values = EnabledOptions();
        values["Email:" + key] = value;
        using var provider = Bind(values);
        var error = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<EmailSettings>>().Value);
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void EnabledOptionsAllowAuthenticatedTlsOrUnauthenticatedLoopback()
    {
        var secure = EnabledOptions();
        secure["Email:UseAuthentication"] = "true";
        secure["Email:Username"] = "synthetic-user";
        secure["Email:Password"] = "synthetic-only";
        using var secureProvider = Bind(secure);
        Assert.True(secureProvider.GetRequiredService<IOptions<EmailSettings>>().Value.UseAuthentication);

        var loopback = EnabledOptions();
        loopback["Email:Host"] = "127.0.0.1";
        loopback["Email:TlsMode"] = "None";
        using var loopbackProvider = Bind(loopback);
        Assert.Equal(EmailTlsMode.None, loopbackProvider.GetRequiredService<IOptions<EmailSettings>>().Value.TlsMode);
    }

    [Fact]
    public async Task DisabledSenderReturnsExplicitFailure()
    {
        var service = new SmtpEmailService(Options.Create(new EmailSettings()), NullLogger<SmtpEmailService>.Instance);
        var error = await Assert.ThrowsAsync<EmailDeliveryException>(
            () => service.SendAsync(new EmailMessageDto(Recipient, "Disabled message", "Test"), TestContext.Current.CancellationToken));
        Assert.Equal("Email delivery is disabled.", error.Message);
    }

    [Theory]
    [InlineData("not-an-address", "Test")]
    [InlineData("recipient@example.test", "Test\r\nBcc: another@example.test")]
    public async Task InvalidMessageIsRejectedBeforeOpeningAConnection(string recipient, string subject)
    {
        using var listener = Listen();
        await Assert.ThrowsAsync<ArgumentException>(
            () => Service(listener).SendAsync(new EmailMessageDto(recipient, subject, "Synthetic body"), TestContext.Current.CancellationToken));
        Assert.False(listener.Pending());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SendsExpectedEnvelopeAndBodyToTheLoopbackSink(bool isHtml)
    {
        using var listener = Listen();
        using var deadline = TestDeadline();
        var exchange = ReceiveAsync(listener, deadline.Token);
        var body = isHtml ? "<p>Synthetic email</p>" : "Synthetic email";

        await Service(listener).SendAsync(new EmailMessageDto($" {Recipient} ", "Nexora SMTP test", body, isHtml), deadline.Token);

        using var message = await exchange;
        Assert.NotNull(message);
        var sender = Assert.Single(message.From.Mailboxes);
        Assert.Equal((Sender, "Nexora"), (sender.Address, sender.Name));
        Assert.Equal(Recipient, Assert.Single(message.To.Mailboxes).Address);
        Assert.Equal("Nexora SMTP test", message.Subject);
        var part = Assert.IsType<TextPart>(message.Body);
        Assert.Equal(isHtml ? "text/html" : "text/plain", part.ContentType.MimeType);
        Assert.Equal(body, part.Text.TrimEnd('\r', '\n'));
    }

    [Fact]
    public async Task SendsRenderedNotificationAsOneMultipartAlternativeMessage()
    {
        using var listener = Listen();
        using var deadline = TestDeadline();
        var exchange = ReceiveAsync(listener, deadline.Token);
        var renderer = new NexoraEmailTemplateRenderer(Options.Create(new EmailTemplateSettings
        {
            ApplicationBaseUrl = "https://shop.example.test/"
        }));
        var rendered = renderer.RenderNotification(new NotificationEmailTemplateData(
            "Nexora preview", "Hello!", "Preview notification", Action: new EmailTemplateAction("Products", "/products")));

        await Service(listener).SendAsync(new EmailMessageDto(Recipient, rendered.Subject, rendered.HtmlBody, IsHtml: true)
        {
            PlainTextAlternative = rendered.PlainTextBody
        }, deadline.Token);

        using var message = await exchange;
        Assert.NotNull(message);
        Assert.Equal(rendered.Subject, message.Subject);
        Assert.Equal(Recipient, Assert.Single(message.To.Mailboxes).Address);
        var alternatives = Assert.IsType<MultipartAlternative>(message.Body);
        Assert.Collection(alternatives,
            part => AssertBodyPart(part, "text/plain", rendered.PlainTextBody),
            part => AssertBodyPart(part, "text/html", rendered.HtmlBody));
    }

    [Fact]
    public async Task PlainTextMessageWithAnAlternativeIsRejectedBeforeOpeningAConnection()
    {
        using var listener = Listen();
        var message = new EmailMessageDto(Recipient, "Preview", "Plain body") { PlainTextAlternative = "Second plain body" };

        await Assert.ThrowsAsync<ArgumentException>(
            () => Service(listener).SendAsync(message, TestContext.Current.CancellationToken));

        Assert.False(listener.Pending());
    }

    private static void AssertBodyPart(MimeEntity entity, string mimeType, string expected)
    {
        var part = Assert.IsType<TextPart>(entity);
        Assert.Equal(mimeType, part.ContentType.MimeType);
        Assert.Equal(expected.ReplaceLineEndings("\n"), part.Text.ReplaceLineEndings("\n").TrimEnd('\n'));
    }

    [Fact]
    public async Task ServerRejectionKeepsResponseDetailsOutOfTheErrorAndLogs()
    {
        using var listener = Listen();
        using var deadline = TestDeadline();
        var exchange = ReceiveAsync(listener, deadline.Token, rejectRecipient: true);
        var logger = new RecordingLogger();

        var error = await Assert.ThrowsAsync<EmailDeliveryException>(
            () => Service(listener, logger: logger).SendAsync(
                new EmailMessageDto(Recipient, "Private subject", "Private body"), deadline.Token));

        Assert.Equal("The SMTP server did not confirm email delivery.", error.Message);
        Assert.Null(error.InnerException);
        Assert.Null(await exchange);
        var log = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, log.Level);
        Assert.Equal("SMTP delivery failed (SmtpCommandException).", log.Message);
        Assert.Null(log.Exception);
    }

    [Fact]
    public async Task RequiredStartTlsDoesNotFallBackToPlaintext()
    {
        using var listener = Listen();
        using var deadline = TestDeadline();
        var exchange = ReceiveAsync(listener, deadline.Token);
        await Assert.ThrowsAsync<EmailDeliveryException>(
            () => Service(listener, tlsMode: EmailTlsMode.StartTls).SendAsync(
                new EmailMessageDto(Recipient, "No TLS available", "Synthetic body"), deadline.Token));
        Assert.Null(await exchange);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StalledSmtpStageTimesOutAndClosesTheConnection(bool afterGreeting)
    {
        using var listener = Listen();
        using var deadline = TestDeadline();
        var send = Service(listener, timeoutSeconds: 1).SendAsync(
            new EmailMessageDto(Recipient, "Timeout test", "Synthetic body"), deadline.Token);

        if (afterGreeting)
        {
            var exchange = ReceiveAsync(listener, deadline.Token, stallAfterMailFrom: true);
            var error = await Assert.ThrowsAsync<TimeoutException>(() => send);
            Assert.Equal("The email delivery timed out.", error.Message);
            Assert.Null(await exchange);
        }
        else
        {
            using var connection = await listener.AcceptTcpClientAsync(deadline.Token);
            var error = await Assert.ThrowsAsync<TimeoutException>(() => send);
            Assert.Equal("The email connection timed out.", error.Message);
            Assert.Equal(0, await connection.GetStream().ReadAsync(new byte[1], deadline.Token));
        }
    }

    [Fact]
    public async Task CallerCancellationIsPropagatedAndClosesTheConnection()
    {
        using var listener = Listen();
        using var deadline = TestDeadline();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        var send = Service(listener).SendAsync(new EmailMessageDto(Recipient, "Cancelled", "Synthetic body"), caller.Token);

        using var connection = await listener.AcceptTcpClientAsync(deadline.Token);
        await caller.CancelAsync();

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => send);
        Assert.Equal(caller.Token, error.CancellationToken);
        Assert.Equal(0, await connection.GetStream().ReadAsync(new byte[1], deadline.Token));
    }

    private static Dictionary<string, string?> EnabledOptions() => new()
    {
        ["Email:Enabled"] = "true",
        ["Email:Host"] = "smtp.example.test",
        ["Email:SenderAddress"] = Sender
    };

    private static ServiceProvider Bind(Dictionary<string, string?> values)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddOptions<EmailSettings>().BindConfiguration(EmailSettings.SectionName).ValidateDataAnnotations();
        return services.BuildServiceProvider();
    }

    private static SmtpEmailService Service(TcpListener listener, int timeoutSeconds = 5,
        EmailTlsMode tlsMode = EmailTlsMode.None, ILogger<SmtpEmailService>? logger = null) =>
        new(Options.Create(new EmailSettings
        {
            Enabled = true,
            Host = "127.0.0.1",
            Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            SenderAddress = Sender,
            TlsMode = tlsMode,
            ConnectionTimeoutSeconds = timeoutSeconds,
            OperationTimeoutSeconds = timeoutSeconds
        }), logger ?? NullLogger<SmtpEmailService>.Instance);

    private static TcpListener Listen()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return listener;
    }

    private static CancellationTokenSource TestDeadline()
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        return deadline;
    }

    private static async Task<MimeMessage?> ReceiveAsync(TcpListener listener, CancellationToken token,
        bool rejectRecipient = false, bool stallAfterMailFrom = false)
    {
        using var connection = await listener.AcceptTcpClientAsync(token);
        await using var stream = connection.GetStream();
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\r\n"
        };
        Task Reply(string line) => writer.WriteLineAsync(line.AsMemory(), token);
        await Reply("220 localhost test SMTP");

        MimeMessage? message = null;
        while (await reader.ReadLineAsync(token) is { } command)
        {
            if (command.StartsWith("EHLO ", StringComparison.Ordinal))
            {
                await Reply("250 localhost");
            }
            else if (command.StartsWith("MAIL FROM:", StringComparison.Ordinal))
            {
                Assert.Contains($"<{Sender}>", command);
                if (stallAfterMailFrom)
                {
                    Assert.Null(await reader.ReadLineAsync(token));
                    return null;
                }
                await Reply("250 Sender accepted");
            }
            else if (command.StartsWith("RCPT TO:", StringComparison.Ordinal))
            {
                Assert.Contains($"<{Recipient}>", command);
                await Reply(rejectRecipient ? $"550 {RejectionText}" : "250 Recipient accepted");
            }
            else if (command == "DATA")
            {
                await Reply("354 End with a dot");
                var data = new StringBuilder();
                while (await reader.ReadLineAsync(token) is { } line && line != ".")
                    data.Append(line).Append("\r\n");
                using var body = new MemoryStream(Encoding.UTF8.GetBytes(data.ToString()));
                message = await MimeMessage.LoadAsync(body, cancellationToken: token);
                await Reply("250 Message accepted");
            }
            else if (command == "QUIT")
            {
                await Reply("221 Bye");
                break;
            }
            else
            {
                Assert.Equal("RSET", command);
                await Reply("250 Reset");
            }
        }

        return message;
    }

    private sealed class RecordingLogger : ILogger<SmtpEmailService>
    {
        internal List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> format) =>
            Entries.Add((level, format(state, exception), exception));
    }
}
