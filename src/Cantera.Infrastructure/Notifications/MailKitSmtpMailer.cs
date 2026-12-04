using System.Net;
using Cantera.Application.Notifications;
using Cantera.Application.Tenancy;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Cantera.Infrastructure.Notifications;

/// <summary>
/// NOT-03. MailKit behind the mailer interface. 465 is TLS from the first byte; every other port
/// tries STARTTLS and falls back only when the server does not offer it. The test returns the SMTP
/// status; the worker lets the exception through so the log row keeps the detail.
/// </summary>
public sealed class MailKitSmtpMailer : ISmtpMailer
{
    public async Task<SmtpTestResult> SendTestAsync(
        SmtpConfiguration configuration, string recipient, CancellationToken cancellationToken)
    {
        try
        {
            await SendAsync(
                configuration,
                recipient,
                "Prueba de correo de Cantera",
                "Este es un envío de prueba desde la configuración SMTP de tu instalación.",
                cancellationToken);

            return new SmtpTestResult(true, null, null);
        }
        catch (SmtpCommandException failure)
        {
            return new SmtpTestResult(false, failure.StatusCode.ToString(), failure.Message);
        }
        catch (SmtpProtocolException failure)
        {
            return new SmtpTestResult(false, "PROTOCOL", failure.Message);
        }
        catch (Exception failure)
        {
            return new SmtpTestResult(false, failure.GetType().Name, failure.Message);
        }
    }

    public async Task SendAsync(
        SmtpConfiguration configuration,
        string recipient,
        string subject,
        string body,
        CancellationToken cancellationToken)
    {
        using var client = new SmtpClient();

        var security = configuration.Port == 465
            ? SecureSocketOptions.SslOnConnect
            : SecureSocketOptions.StartTlsWhenAvailable;

        await client.ConnectAsync(configuration.Host, configuration.Port, security, cancellationToken);

        if (!string.IsNullOrWhiteSpace(configuration.User) && configuration.Secret is not null)
        {
            await client.AuthenticateAsync(configuration.User, configuration.Secret, cancellationToken);
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(configuration.Sender, configuration.Sender));

        if (configuration.ReplyTo is not null)
        {
            message.ReplyTo.Add(new MailboxAddress(configuration.ReplyTo, configuration.ReplyTo));
        }

        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = subject;

        var builder = new BodyBuilder { TextBody = body };

        if (configuration.LogoKey is { } logo && Uri.TryCreate(logo, UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp))
        {
            builder.HtmlBody = $"<p>{WebUtility.HtmlEncode(body).Replace("\n", "<br />")}</p><p><img src=\"{WebUtility.HtmlEncode(logo)}\" alt=\"\" height=\"48\" /></p>";
        }

        message.Body = builder.ToMessageBody();

        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}
