using DominioDeLaSierra.Domain;
using DominioDeLaSierra.Domain.Entities;

namespace DominioDeLaSierra.Application.Admin;

public enum AdminCustomerSort
{
    Name,
    LastPurchase,
    PurchasedAmount
}

public sealed record AdminCustomerListQuery(
    string? Search,
    bool CommercialActivity,
    bool PendingInvoice,
    AdminCustomerSort Sort,
    bool Descending,
    int Page,
    int PageSize)
{
    public const int MaxPage = 10_000;
    public const int MaxPageSize = 100;

    public const string UnclassifiedOrdersWarning =
        "Hay operaciones sin marca de entorno. No se suman como ventas reales.";

    public static AdminCustomerListQuery Create(
        string? search,
        bool commercialActivity,
        bool pendingInvoice,
        AdminCustomerSort sort,
        bool descending,
        int page,
        int? pageSize = null)
    {
        if (!Enum.IsDefined(sort))
        {
            throw new ArgumentException("El orden no es válido.");
        }

        var size = pageSize is null or < 1
            ? CustomerCommerceRules.DefaultPageSize
            : Math.Min(pageSize.Value, MaxPageSize);
        var text = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (text is { Length: > Order.EmailMaxLength })
        {
            text = text[..Order.EmailMaxLength];
        }

        return new AdminCustomerListQuery(
            text,
            commercialActivity,
            pendingInvoice,
            sort,
            descending,
            page < 1 ? 1 : Math.Min(page, MaxPage),
            size);
    }
}

public sealed record AdminCustomerMetrics(
    int CommercialOrderCount,
    int TestOrderCount,
    int UnclassifiedOrderCount,
    int UnresolvedOrderCount,
    int PendingInvoiceOrderCount,
    long PurchasedCents,
    long InvoicedCents,
    long CollectedCents,
    long PendingInvoiceCents,
    PendingCollection PendingCollection,
    DateTimeOffset? LastPurchaseAt,
    bool TaxIdsConflict,
    IReadOnlyList<string> TaxIds);

public sealed record AdminCustomerListItem(
    string RouteKey,
    string DisplayName,
    string Email,
    AdminCustomerMetrics Metrics);

/// <summary>
/// Totales del filtro completo. No son la suma de la página visible.
/// El pendiente de cobro no forma parte: sigue sin estar disponible.
/// </summary>
public sealed record AdminCustomerListTotals(
    int CustomerCount,
    int CommercialOrderCount,
    int TestOrderCount,
    int UnclassifiedOrderCount,
    int UnresolvedOrderCount,
    int PendingInvoiceOrderCount,
    long PurchasedCents,
    long InvoicedCents,
    long CollectedCents,
    long PendingInvoiceCents)
{
    public static AdminCustomerListTotals None { get; } = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
}

public sealed record AdminCustomerListPage(
    IReadOnlyList<AdminCustomerListItem> Items,
    int Page,
    int PageSize,
    int TotalCount,
    AdminCustomerListTotals Totals)
{
    public int PageCount => TotalCount == 0 ? 0 : ((TotalCount - 1) / PageSize) + 1;
}

public sealed record AdminCustomerContact(
    string DisplayName,
    string Email,
    string Phone,
    string AddressLine,
    string PostalCode,
    string City,
    string Province,
    string CountryCode);

public sealed record AdminCustomerDetail(
    string RouteKey,
    AdminCustomerContact Contact,
    AdminCustomerMetrics Metrics);

public sealed record AdminCustomerOrderItem(
    Guid OrderId,
    string Number,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt,
    OrderStatus Status,
    long TotalCents,
    CommercialClassification Classification,
    string? InvoiceNumber,
    bool? InvoiceFictional);

public sealed record AdminCustomerOrderPage(
    IReadOnlyList<AdminCustomerOrderItem> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int PageCount => TotalCount == 0 ? 0 : ((TotalCount - 1) / PageSize) + 1;
}

public sealed record AdminCustomerInvoiceItem(
    string FullNumber,
    DateTimeOffset IssuedAt,
    bool Fictional,
    FiscalDocumentForm FiscalForm,
    long TotalCents,
    Guid OrderId,
    string OrderNumber,
    CommercialClassification Classification);

public sealed record AdminCustomerInvoicePage(
    IReadOnlyList<AdminCustomerInvoiceItem> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int PageCount => TotalCount == 0 ? 0 : ((TotalCount - 1) / PageSize) + 1;
}

public interface IAdminCustomers
{
    Task<AdminCustomerListPage> ListAsync(AdminCustomerListQuery query, CancellationToken cancellationToken = default);

    Task<AdminCustomerDetail?> GetAsync(string routeKey, CancellationToken cancellationToken = default);

    Task<AdminCustomerOrderPage?> ListOrdersAsync(
        string routeKey,
        int page,
        CommercialClassification? classification = null,
        CancellationToken cancellationToken = default);

    Task<AdminCustomerInvoicePage?> ListInvoicesAsync(
        string routeKey,
        int page,
        CommercialClassification? classification = null,
        CancellationToken cancellationToken = default);

    Task<bool> ContainsInvoiceAsync(string routeKey, Guid orderId, CancellationToken cancellationToken = default);
}
