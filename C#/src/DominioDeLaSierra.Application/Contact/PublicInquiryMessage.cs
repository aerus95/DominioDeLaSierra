namespace DominioDeLaSierra.Application.Contact;

public sealed record PublicInquiryMessage(string Subject, string TextBody, string ReplyTo);

public interface IPublicInquiryMailer
{
    Task SendAsync(PublicInquiryMessage message, CancellationToken cancellationToken = default);
}

public sealed class PublicInquiryDeliveryException(string message) : Exception(message);
