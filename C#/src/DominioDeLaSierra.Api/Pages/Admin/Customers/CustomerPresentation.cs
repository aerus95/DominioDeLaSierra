using DominioDeLaSierra.Domain;

namespace DominioDeLaSierra.Api.Pages.Admin.Customers;

public static class CustomerPresentation
{
    public const string PendingInvoiceNote =
        "Pendiente de facturar es un pedido cobrado sin factura. No es un pendiente de cobro.";

    public const string PendingCollectionLabel = "No disponible";

    public const string TotalsScope =
        "Totales de todos los clientes que cumplen el filtro, no solo de esta página.";

    public static string Money(long cents) => Orders.OrderPresentation.Money(cents);

    public static string When(DateTimeOffset value) => Orders.OrderPresentation.When(value);

    public static string Day(DateTimeOffset? value) =>
        value is null ? "—" : Orders.OrderPresentation.Day(value.Value);

    public static string Status(OrderStatus status) => Orders.OrderPresentation.Status(status);

    public static string StatusClass(OrderStatus status) => Orders.OrderPresentation.StatusClass(status);

    public static string Classification(CommercialClassification classification)
    {
        return classification switch
        {
            CommercialClassification.Live => "Real",
            CommercialClassification.Test => "Prueba",
            CommercialClassification.Unclassified => "Sin clasificar",
            CommercialClassification.Unresolved => "Sin resolver",
            _ => "Desconocido"
        };
    }

    public static string ClassificationClass(CommercialClassification classification)
    {
        return classification switch
        {
            CommercialClassification.Live => "paid",
            CommercialClassification.Test => "test",
            CommercialClassification.Unresolved => "closed",
            _ => "unknown"
        };
    }

    public static string FiscalForm(FiscalDocumentForm form)
    {
        return form switch
        {
            FiscalDocumentForm.Complete => "Completa",
            FiscalDocumentForm.NotApplicable => "No aplicable",
            FiscalDocumentForm.Simplified => "Simplificada",
            _ => "Desconocido"
        };
    }

    public static string? OperationWarning(int testOrders, int unclassifiedOrders, int unresolvedOrders)
    {
        var parts = new List<string>();
        Add(parts, testOrders, "operación de prueba", "operaciones de prueba");
        Add(parts, unclassifiedOrders, "operación sin clasificar", "operaciones sin clasificar");
        Add(parts, unresolvedOrders, "operación sin resolver", "operaciones sin resolver");
        return parts.Count == 0
            ? null
            : "Hay " + string.Join(", ", parts) + ". No se suman como ventas reales.";
    }

    private static void Add(List<string> parts, int count, string singular, string plural)
    {
        if (count <= 0)
        {
            return;
        }

        parts.Add(count == 1 ? "1 " + singular : count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + plural);
    }
}
