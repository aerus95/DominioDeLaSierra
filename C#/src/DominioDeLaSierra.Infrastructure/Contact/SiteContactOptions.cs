namespace DominioDeLaSierra.Infrastructure.Contact;

public sealed class SiteContactOptions
{
    public const string SectionName = "Site";

    public string ContactEmail { get; set; } = string.Empty;

    public string ContactPhone { get; set; } = string.Empty;

    public string WhatsAppPhone { get; set; } = string.Empty;

    public string MailFromAddress { get; set; } = string.Empty;

    public string MailFromName { get; set; } = "Dominio de la Sierra";
}
