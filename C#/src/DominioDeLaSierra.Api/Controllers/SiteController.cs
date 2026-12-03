using DominioDeLaSierra.Infrastructure.Contact;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace DominioDeLaSierra.Api.Controllers;

[ApiController]
[Route("api/v1/site")]
public sealed class SiteController(IOptions<SiteContactOptions> site) : ControllerBase
{
    [HttpGet("contact")]
    public ActionResult<SiteContactResponse> Contact()
    {
        var options = site.Value;
        var email = options.ContactEmail.Trim();
        if (!SiteContactChecks.LooksLikeEmail(email)
            || string.IsNullOrWhiteSpace(options.ContactPhone)
            || options.WhatsAppPhone.Length is < 8 or > 15
            || options.WhatsAppPhone.Any(character => !char.IsDigit(character)))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "El contacto de la bodega no está configurado." });
        }

        return Ok(new SiteContactResponse(email, options.ContactPhone.Trim(), options.WhatsAppPhone));
    }
}

public sealed record SiteContactResponse(string Email, string Phone, string WhatsAppPhone);

internal static class SiteContactChecks
{
    public static bool LooksLikeEmail(string email) =>
        email.Length <= 254
        && email.Count(character => character == '@') == 1
        && !email.Any(character => char.IsWhiteSpace(character) || character is '\r' or '\n' or '\0' or '<' or '>')
        && email.Split('@')[1].Contains('.', StringComparison.Ordinal);
}
