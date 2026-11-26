using System.Globalization;
using DominioDeLaSierra.Api.Security;
using DominioDeLaSierra.Application.Admin;
using DominioDeLaSierra.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DominioDeLaSierra.Api.Pages.Admin.Customers;

[Authorize(Policy = AdminAuthOptions.PanelPolicy)]
public sealed class CustomerListModel(IAdminCustomers customers) : PageModel
{
    public string CustomerHref(string key) =>
        AdminReturn.Detail("/admin/customers/" + key, "/admin/customers", Request.QueryString.Value);

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Activity { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Pending { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Sort { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Direction { get; set; }

    [BindProperty(SupportsGet = true, Name = "listPage")]
    public int PageNumber { get; set; } = 1;

    public AdminCustomerListPage Results { get; private set; } =
        new([], 1, CustomerCommerceRules.DefaultPageSize, 0, AdminCustomerListTotals.None);

    public bool CommercialOnly => string.Equals(Activity, "commercial", StringComparison.OrdinalIgnoreCase);

    public bool PendingOnly => string.Equals(Pending, "invoice", StringComparison.OrdinalIgnoreCase);

    public bool Descending => string.Equals(Direction, "desc", StringComparison.OrdinalIgnoreCase);

    public string SortValue => CanonicalSort(Sort);

    public static string? CheckedAttr(bool selected) => selected ? "checked" : null;

    public static string? SelectedAttr(bool selected) => selected ? "selected" : null;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
    }

    public async Task<IActionResult> OnGetRowsAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        return Partial("_CustomerFragment", this);
    }

    public string PageUrl(int page)
    {
        var pairs = new List<string>();
        Add(pairs, "search", Search);
        if (CommercialOnly)
        {
            pairs.Add("activity=commercial");
        }

        if (PendingOnly)
        {
            pairs.Add("pending=invoice");
        }

        if (SortValue != "name")
        {
            pairs.Add("sort=" + SortValue);
        }

        if (Descending)
        {
            pairs.Add("direction=desc");
        }

        if (page > 1)
        {
            pairs.Add("listPage=" + page.ToString(CultureInfo.InvariantCulture));
        }

        return pairs.Count == 0 ? "/admin/customers" : "/admin/customers?" + string.Join("&", pairs);
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var query = AdminCustomerListQuery.Create(
            Search,
            CommercialOnly,
            PendingOnly,
            ParseSort(SortValue),
            Descending,
            PageNumber);
        Results = await customers.ListAsync(query, cancellationToken);
        PageNumber = Results.Page;
    }

    private static string CanonicalSort(string? sort)
    {
        return sort?.Trim().ToLowerInvariant() switch
        {
            "last" => "last",
            "amount" => "amount",
            _ => "name"
        };
    }

    private static AdminCustomerSort ParseSort(string sort)
    {
        return sort switch
        {
            "last" => AdminCustomerSort.LastPurchase,
            "amount" => AdminCustomerSort.PurchasedAmount,
            _ => AdminCustomerSort.Name
        };
    }

    private static void Add(List<string> pairs, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            pairs.Add(name + "=" + Uri.EscapeDataString(value.Trim()));
        }
    }
}
