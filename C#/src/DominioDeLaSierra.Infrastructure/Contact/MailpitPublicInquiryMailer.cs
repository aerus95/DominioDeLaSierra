using DominioDeLaSierra.Application.Checkout;
using DominioDeLaSierra.Application.Contact;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace DominioDeLaSierra.Infrastructure.Contact;

/// <summary>
/// Entrega consultas públicas solo a Mailpit en el bucle local. No usa la cola de pedidos.
/// </summary>
public sealed class MailpitPublicInquiryMailer(
    IOptions<SiteContactOptions> site,
    IOptions<OrderNotificationOptions> notifications,
    ILogger<MailpitPublicInquiryMailer> logger) : IPublicInquiryMailer
{
    public async Task SendAsync(PublicInquiryMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        var contact = site.Value;
        var smtp = notifications.Value;
        if (!IsLoopbackMailpit(smtp.SmtpHost, smtp.SmtpPort)
            || !MailboxAddress.TryParse(contact.ContactEmail, out var recipient)
            || !MailboxAddress.TryParse(SenderAddress(contact), out var sender)
            || !MailboxAddress.TryParse(message.ReplyTo, out var replyTo))
        {
            throw new PublicInquiryDeliveryException("El correo de la bodega no está disponible.");
        }

        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(contact.MailFromName, sender.Address));
        mime.To.Add(recipient);
        mime.ReplyTo.Add(replyTo);
        mime.Subject = message.Subject;
        mime.Body = new TextPart("plain") { Text = message.TextBody };

        using var client = new SmtpClient { Timeout = 10_000 };
        try
        {
            await client.ConnectAsync(smtp.SmtpHost, smtp.SmtpPort, SecureSocketOptions.None, cancellationToken);
            await client.SendAsync(mime, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Mailpit no ha aceptado una consulta pública.");
            throw new PublicInquiryDeliveryException("El servidor SMTP no ha aceptado el mensaje.");
        }
    }

    private static string SenderAddress(SiteContactOptions contact) =>
        string.IsNullOrWhiteSpace(contact.MailFromAddress) ? contact.ContactEmail : contact.MailFromAddress;

    private static bool IsLoopbackMailpit(string? host, int port) =>
        port == 1025 && host is "127.0.0.1" or "localhost" or "::1";
}
