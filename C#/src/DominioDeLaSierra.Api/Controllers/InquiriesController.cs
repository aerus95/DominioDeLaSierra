using System.Globalization;
using DominioDeLaSierra.Application.Contact;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DominioDeLaSierra.Api.Controllers;

[ApiController]
[Route("api/v1/inquiries")]
[EnableRateLimiting("public-inquiry")]
public sealed class InquiriesController(IPublicInquiryMailer mailer, ILogger<InquiriesController> logger) : ControllerBase
{
    private const string ContactSubject = "Nueva consulta desde la web — Dominio de la Sierra";
    private const string GroupSubject = "Solicitud de visita para grupo — Dominio de la Sierra";

    [HttpPost("contact")]
    public async Task<IActionResult> Contact([FromBody] ContactInquiryRequest? request, CancellationToken cancellationToken)
    {
        if (request is null || !string.IsNullOrEmpty(request.Website))
        {
            return BadRequest(new { error = "La consulta no es válida." });
        }

        if (!TryPerson(request.Name, 120, out var name)
            || !TryEmail(request.Email, out var email)
            || !Topics.TryGetValue(request.Topic ?? string.Empty, out var topic)
            || !TryMessage(request.Message, out var message)
            || request.Privacy != true)
        {
            return BadRequest(new { error = "Revisa los datos de la consulta." });
        }

        var body = string.Join("\n",
            "Se ha recibido una nueva consulta a través del formulario de contacto de la página web de Dominio de la Sierra.",
            string.Empty,
            "Datos del remitente:",
            string.Empty,
            "Nombre: " + name,
            "Correo electrónico: " + email,
            "Asunto: " + topic,
            string.Empty,
            "Mensaje:",
            string.Empty,
            message);
        return await DeliverAsync(ContactSubject, body, email, cancellationToken);
    }

    [HttpPost("group-visit")]
    public async Task<IActionResult> GroupVisit([FromBody] GroupVisitInquiryRequest? request, CancellationToken cancellationToken)
    {
        if (request is null || !string.IsNullOrEmpty(request.Website))
        {
            return BadRequest(new { error = "La solicitud no es válida." });
        }

        if (!TryPerson(request.Name, 120, out var name)
            || !TryEmail(request.Email, out var email)
            || !TryPhone(request.Phone, out var phone)
            || request.ApproximatePeople is not int people
            || people < 7
            || people > 200
            || !TryPerson(request.Experience, 80, out var experience)
            || !TryOptional(request.PreferredDate, 40, out var date)
            || !TryOptional(request.PreferredTime, 40, out var time)
            || request.Privacy != true)
        {
            return BadRequest(new { error = "Revisa los datos de la solicitud." });
        }

        var lines = new List<string>
        {
            "Buenos días:",
            string.Empty,
            "Me gustaría solicitar información y disponibilidad para realizar una visita a la bodega Dominio de la Sierra con un grupo de más de seis personas.",
            string.Empty,
            "A continuación, facilito los datos de la solicitud:",
            string.Empty,
            "Nombre: " + name,
            "Correo electrónico: " + email,
            "Teléfono: " + phone,
            "Número de personas: " + people.ToString(CultureInfo.InvariantCulture),
            "Experiencia seleccionada: " + experience
        };
        if (date.Length > 0)
        {
            lines.Add("Fecha preferida: " + date);
        }

        if (time.Length > 0)
        {
            lines.Add("Hora orientativa: " + time);
        }

        lines.Add(string.Empty);
        lines.Add("Quedo pendiente de vuestra respuesta para confirmar la disponibilidad y organizar la visita.");
        lines.Add(string.Empty);
        lines.Add("Muchas gracias.");
        lines.Add(string.Empty);
        lines.Add("Un saludo,");
        lines.Add(name);
        return await DeliverAsync(GroupSubject, string.Join("\n", lines), email, cancellationToken);
    }

    private async Task<IActionResult> DeliverAsync(
        string subject,
        string body,
        string replyTo,
        CancellationToken cancellationToken)
    {
        try
        {
            await mailer.SendAsync(new PublicInquiryMessage(subject, body, replyTo), cancellationToken);
            return Ok(new { accepted = true });
        }
        catch (PublicInquiryDeliveryException exception)
        {
            logger.LogWarning(exception, "No se ha entregado una consulta pública.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "No ha sido posible enviar el correo." });
        }
    }

    private static readonly Dictionary<string, string> Topics = new(StringComparer.Ordinal)
    {
        ["visita"] = "Organizar una visita",
        ["pedido"] = "Pedido o tienda online",
        ["restauracion"] = "Restauración y distribución",
        ["otro"] = "Otra consulta"
    };

    private static bool TryPerson(string? value, int max, out string text)
    {
        text = value?.Trim() ?? string.Empty;
        return text.Length > 0 && text.Length <= max && !text.Any(character => character is '\r' or '\n' or '\0');
    }

    private static bool TryOptional(string? value, int max, out string text)
    {
        text = value?.Trim() ?? string.Empty;
        return text.Length <= max && !text.Any(character => character is '\r' or '\n' or '\0');
    }

    private static bool TryMessage(string? value, out string text)
    {
        text = (value ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
        return text.Length > 0 && text.Length <= 4000 && !text.Contains('\0', StringComparison.Ordinal);
    }

    private static bool TryEmail(string? value, out string email)
    {
        email = value?.Trim() ?? string.Empty;
        return SiteContactChecks.LooksLikeEmail(email);
    }

    private static bool TryPhone(string? value, out string phone)
    {
        phone = value?.Trim() ?? string.Empty;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return phone.Length <= 40
            && digits.Length is >= 7 and <= 15
            && phone.All(character => char.IsDigit(character) || character is '+' or ' ' or '-' or '(' or ')');
    }
}

public sealed record ContactInquiryRequest(
    string? Name,
    string? Email,
    string? Topic,
    string? Message,
    bool? Privacy,
    string? Website);

public sealed record GroupVisitInquiryRequest(
    string? Name,
    string? Email,
    string? Phone,
    int? ApproximatePeople,
    string? Experience,
    string? PreferredDate,
    string? PreferredTime,
    bool? Privacy,
    string? Website);
