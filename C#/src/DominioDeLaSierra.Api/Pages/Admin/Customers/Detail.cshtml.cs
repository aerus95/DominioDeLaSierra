using System.Globalization;
using DominioDeLaSierra.Api.Security;
using DominioDeLaSierra.Application.Admin;
using DominioDeLaSierra.Application.Invoicing;
using DominioDeLaSierra.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DominioDeLaSierra.Api.Pages.Admin.Customers;

[Authorize(Policy = AdminAuthOptions.PanelPolicy)]
public sealed class CustomerDetailModel(IAdminCustomers customers, IInvoiceIssuance invoices) : PageModel
{
    private static readonly AdminCustomerOrderPage EmptyOrders = new([], 1, CustomerCommerceRules.DefaultPageSize, 0);
    private static readonly AdminCustomerInvoicePage EmptyInvoices = new([], 1, CustomerCommerceRules.DefaultPageSize, 0);

    [BindProperty(SupportsGet = true, Name = "orderPage")]
    public int OrderPageNumber { get; set; } = 1;

    [BindProperty(SupportsGet = true, Name = "invoicePage")]
    public int InvoicePageNumber { get; set; } = 1;

    [BindProperty(SupportsGet = true, Name = "ordersClass")]
    public string? OrdersClassValue { get; set; }

    [BindProperty(SupportsGet = true, Name = "invoicesClass")]
    public string? InvoicesClassValue { get; set; }

    public string Key { get; private set; } = string.Empty;

    public string BackUrl => AdminReturn.List("/admin/customers", Request.Query["return"].ToString());

    public AdminCustomerDetail? Customer { get; private set; }

    public AdminCustomerOrderPage Orders { get; private set; } = EmptyOrders;

    public AdminCustomerInvoicePage Invoices { get; private set; } = EmptyInvoices;

    public CommercialClassification? OrdersClass { get; private set; }

    public CommercialClassification? InvoicesClass { get; private set; }

    public async Task OnGetAsync(string key, CancellationToken cancellationToken)
    {
        if (!CustomerRouteKey.TryRead(key, out var routeKey))
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        Key = routeKey;
        OrdersClass = ParseClass(OrdersClassValue);
        InvoicesClass = ParseClass(InvoicesClassValue);
        Customer = await customers.GetAsync(routeKey, cancellationToken);
        if (Customer is null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        Orders = await customers.ListOrdersAsync(routeKey, OrderPageNumber, OrdersClass, cancellationToken) ?? EmptyOrders;
        Invoices = await customers.ListInvoicesAsync(routeKey, InvoicePageNumber, InvoicesClass, cancellationToken) ?? EmptyInvoices;
        OrderPageNumber = Orders.Page;
        InvoicePageNumber = Invoices.Page;
    }

    public async Task<IActionResult> OnGetInvoiceAsync(string key, Guid orderId, CancellationToken cancellationToken)
    {
        if (!CustomerRouteKey.TryRead(key, out var routeKey) || orderId == Guid.Empty)
        {
            return NotFound();
        }

        if (!await customers.ContainsInvoiceAsync(routeKey, orderId, cancellationToken))
        {
            return NotFound();
        }

        var file = await invoices.ReadIssuedAsync(orderId, cancellationToken);
        if (file is null)
        {
            return NotFound();
        }

        return File(file.Content, "application/pdf", file.FileName);
    }

    public string OrdersUrl(CommercialClassification? classification, int page) =>
        HistoryUrl(classification, page, InvoicesClass, InvoicePageNumber);

    public string InvoicesUrl(CommercialClassification? classification, int page) =>
        HistoryUrl(OrdersClass, OrderPageNumber, classification, page);

    public string InvoiceFileUrl(Guid orderId) =>
        "/admin/customers/" + Key + "?handler=Invoice&orderId=" + orderId.ToString("D", CultureInfo.InvariantCulture);

    private string HistoryUrl(
        CommercialClassification? ordersClass,
        int orderPage,
        CommercialClassification? invoicesClass,
        int invoicePage)
    {
        var pairs = new List<string>();
        if (ordersClass is { } orders)
        {
            pairs.Add("ordersClass=" + orders.ToString());
        }

        if (orderPage > 1)
        {
            pairs.Add("orderPage=" + orderPage.ToString(CultureInfo.InvariantCulture));
        }

        if (invoicesClass is { } invoices)
        {
            pairs.Add("invoicesClass=" + invoices.ToString());
        }

        if (invoicePage > 1)
        {
            pairs.Add("invoicePage=" + invoicePage.ToString(CultureInfo.InvariantCulture));
        }

        return pairs.Count == 0 ? "/admin/customers/" + Key : "/admin/customers/" + Key + "?" + string.Join("&", pairs);
    }

    private static CommercialClassification? ParseClass(string? value)
    {
        if (!Enum.TryParse<CommercialClassification>(value, out var parsed) || !Enum.IsDefined(parsed))
        {
            return null;
        }

        return parsed;
    }
}
