using System.Net;
using System.Text.RegularExpressions;
using DominioDeLaSierra.Domain;
using DominioDeLaSierra.Domain.Entities;
using DominioDeLaSierra.Infrastructure.Persistence;
using DominioDeLaSierra.TestDatabase;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DominioDeLaSierra.IntegrationTests;

public sealed class AdminCustomerPageTests(PostgresFixture fixture) : DatabaseTest(fixture)
{
    [Fact]
    public async Task Anonymous_is_sent_to_login_and_viewer_can_open_the_section()
    {
        await TestCatalog.SeedAsync();
        using var anonymous = Fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var denied = await anonymous.GetAsync("/admin/customers");
        var rows = await anonymous.GetAsync("/admin/customers?handler=Rows");
        var detail = await anonymous.GetAsync("/admin/customers/" + new string('a', 64));

        using var viewer = CreateClient();
        await LoginAsync(viewer, TestAccounts.ViewerUsername);
        var page = await viewer.GetAsync("/admin/customers");
        var html = Text(await page.Content.ReadAsStringAsync());
        var orders = Text(await viewer.GetStringAsync("/admin/orders"));

        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.Contains("/admin/login", denied.Headers.Location?.OriginalString, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Redirect, rows.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, detail.StatusCode);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("href=\"/admin/customers\"", orders, StringComparison.Ordinal);
        Assert.Contains("Pendiente de facturar es un pedido cobrado sin factura. No es un pendiente de cobro.", html, StringComparison.Ordinal);
        Assert.Contains("id=\"pending-collection\">No disponible", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Pendiente de cobro</h3>\n        <p class=\"quiet\" id=\"pending-collection\">0,00 €", html, StringComparison.Ordinal);
        Assert.Contains("no solo de esta página", html, StringComparison.Ordinal);
        Assert.Contains("No hay clientes con estos filtros.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Filters_pages_and_opens_the_detail_without_putting_the_email_in_the_url()
    {
        await TestCatalog.SeedAsync();
        var at = new DateTimeOffset(2026, 8, 1, 10, 0, 0, TimeSpan.Zero);
        for (var index = 1; index <= 11; index++)
        {
            await Place($"cliente{index:00}@shop.test", $"Cliente {index:00}", 7_000 + (index * 100), live: true, at.AddDays(index));
        }

        await Place("prueba@shop.test", "Prueba Sola", 8_000, live: false, at);

        using var client = CreateClient();
        await LoginAsync(client, TestAccounts.ViewerUsername);
        var first = Text(await client.GetStringAsync("/admin/customers"));
        var second = Text(await client.GetStringAsync("/admin/customers?listPage=2"));
        var search = Text(await client.GetStringAsync("/admin/customers?search=Cliente%2007&sort=amount&direction=desc"));
        var commercial = Text(await client.GetStringAsync("/admin/customers?activity=commercial"));
        var pending = Text(await client.GetStringAsync("/admin/customers?pending=invoice"));
        var fragment = Text(await client.GetStringAsync("/admin/customers?handler=Rows&search=Prueba"));
        var key = CustomerRouteKey.For("cliente01@shop.test");
        var detail = await client.GetAsync("/admin/customers/" + key + "?orderPage=2");
        var detailHtml = Text(await detail.Content.ReadAsStringAsync());
        var missing = await client.GetAsync("/admin/customers/cliente01@shop.test");

        Assert.Contains("Cliente 01", first, StringComparison.Ordinal);
        Assert.DoesNotContain("Cliente 11", first, StringComparison.Ordinal);
        Assert.Contains("836,00 €", first, StringComparison.Ordinal);
        Assert.Contains("1 operación de prueba", first, StringComparison.Ordinal);
        Assert.Contains("Cliente 11", second, StringComparison.Ordinal);
        Assert.Contains("Prueba 1", second, StringComparison.Ordinal);
        Assert.Contains("Página 2 de 2", second, StringComparison.Ordinal);
        Assert.DoesNotContain("Cliente 01", second, StringComparison.Ordinal);
        Assert.Contains("Cliente 07", search, StringComparison.Ordinal);
        Assert.Contains("77,00 €", search, StringComparison.Ordinal);
        Assert.DoesNotContain("Cliente 01", search, StringComparison.Ordinal);
        Assert.DoesNotContain("Prueba Sola", commercial, StringComparison.Ordinal);
        Assert.DoesNotContain("operación de prueba", commercial, StringComparison.Ordinal);
        Assert.Contains("Cliente 01", commercial, StringComparison.Ordinal);
        Assert.DoesNotContain("Prueba Sola", pending, StringComparison.Ordinal);
        Assert.Contains("id=\"customer-fragment\"", fragment, StringComparison.Ordinal);
        Assert.Contains("Prueba Sola", fragment, StringComparison.Ordinal);
        Assert.DoesNotContain("Cliente 01", fragment, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.Contains("600111222", detailHtml, StringComparison.Ordinal);
        Assert.Contains("id=\"pending-collection\">No disponible", detailHtml, StringComparison.Ordinal);
        Assert.Contains("/admin/orders/", detailHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("cs_live_", detailHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("cs_test_", detailHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("handler=DownloadInvoice", detailHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("/admin/customers/cliente01@shop.test", detailHtml, StringComparison.Ordinal);
        Assert.Contains("/admin/customers/" + key, first, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Downloads_an_existing_invoice_and_does_not_issue_a_missing_one()
    {
        await TestCatalog.SeedAsync();
        var at = new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero);
        var invoiced = await Place("ana@shop.test", "Ana Fiscal", 8_000, live: true, at, "B12345678", fiscal: true);
        await Place("ana@shop.test", "Ana Fiscal", 9_000, live: true, at.AddDays(1), "12345678Z");
        var other = await Place("otra@shop.test", "Otra", 8_000, live: true, at);
        var before = await CountInvoicesAsync();

        using var client = CreateClient();
        await LoginAsync(client, TestAccounts.ViewerUsername);
        var key = CustomerRouteKey.For("ana@shop.test");
        var otherKey = CustomerRouteKey.For("otra@shop.test");
        var page = Text(await client.GetStringAsync("/admin/customers/" + key));
        var pdf = await client.GetAsync("/admin/customers/" + key + "?handler=Invoice&orderId=" + invoiced);
        var bytes = await pdf.Content.ReadAsByteArrayAsync();
        var wrongCustomer = await client.GetAsync("/admin/customers/" + otherKey + "?handler=Invoice&orderId=" + invoiced);
        var missingInvoice = await client.GetAsync("/admin/customers/" + key + "?handler=Invoice&orderId=" + other);
        var after = await CountInvoicesAsync();

        Assert.Contains("NIF contradictorios", page, StringComparison.Ordinal);
        Assert.Contains("B12345678", page, StringComparison.Ordinal);
        Assert.Contains("12345678Z", page, StringComparison.Ordinal);
        Assert.Contains("handler=Invoice&orderId=" + invoiced, page, StringComparison.Ordinal);
        Assert.Contains("Factura fiscal", page, StringComparison.Ordinal);
        Assert.DoesNotContain("cs_live_", page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.Equal((byte)'%', bytes[0]);
        Assert.Equal((byte)'P', bytes[1]);
        Assert.Equal(HttpStatusCode.NotFound, wrongCustomer.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingInvoice.StatusCode);
        Assert.Equal(before, after);
        Assert.Equal(1, after);
    }

    private static string Text(string html) => System.Net.WebUtility.HtmlDecode(html);

    private async Task<int> CountInvoicesAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Invoices.CountAsync();
    }

    private async Task<Guid> Place(
        string email,
        string name,
        long unitCents,
        bool live,
        DateTimeOffset createdAt,
        string? taxId = null,
        bool fiscal = false)
    {
        var harness = new CatalogHarness(Fixture.Factory.Services);
        var categoryId = await harness.CreateCategoryAsync();
        var product = await harness.CreateProductAsync(categoryId, "P" + Guid.NewGuid().ToString("N")[..8]);
        var order = Order.CreatePending(
            Guid.NewGuid(),
            "C" + Guid.NewGuid().ToString("N"),
            Guid.NewGuid().ToString("N"),
            name,
            email,
            "600111222",
            "Calle Entrega 2",
            "37001",
            "Salamanca",
            "Salamanca",
            null,
            [new OrderLine(product.Id, "Vino", "REF", ProductKind.Standard, 1, unitCents, 21m, null)],
            createdAt);
        if (taxId is not null)
        {
            order.AssignCustomerTaxId(taxId);
        }

        var paidAt = createdAt.AddMinutes(5);
        var payment = order.AddPayment(Guid.NewGuid(), createdAt);
        order.AssignCheckoutSession(payment.Id, (live ? "cs_live_" : "cs_test_") + Guid.NewGuid().ToString("N"));
        order.MarkPaid(payment.Id, paidAt);
        Invoice? invoice = null;
        if (fiscal)
        {
            var seller = FiscalIdentity.RequireParty("Bodega de prueba", "A12345678", "Calle Fiscal 1", "37001", "Salamanca", "Salamanca", "ES");
            var buyer = FiscalIdentity.RequireParty(order.CustomerName, order.CustomerTaxId, order.AddressLine, order.PostalCode, order.City, order.Province, order.CountryCode);
            invoice = Invoice.IssueFiscal(
                Guid.NewGuid(),
                order.Id,
                order.Number,
                "F2026",
                1,
                paidAt,
                seller,
                buyer,
                order.Items.Select(item => new InvoiceLineDraft(item.Name, item.Reference, item.Quantity, item.UnitPriceCents, item.VatRate, item.LineTotalCents, item.TaxableBaseCents, item.VatCents)).ToArray(),
                order.ProductSubtotalCents,
                order.ProductTaxableBaseCents,
                order.ProductVatCents,
                order.ShippingCents,
                order.ShippingVatRate!.Value,
                order.ShippingTaxableBaseCents!.Value,
                order.ShippingVatCents!.Value,
                order.TotalCents);
        }

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Orders.Add(order);
        if (invoice is not null)
        {
            db.Invoices.Add(invoice);
        }

        await db.SaveChangesAsync();
        return order.Id;
    }

    private HttpClient CreateClient()
    {
        var handler = new CookieHandler
        {
            InnerHandler = Fixture.Factory.Server.CreateHandler()
        };
        return new HttpClient(handler)
        {
            BaseAddress = Fixture.Factory.Server.BaseAddress
        };
    }

    private static async Task LoginAsync(HttpClient client, string username)
    {
        var page = await client.GetAsync("/admin/login");
        var html = await page.Content.ReadAsStringAsync();
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var response = await client.PostAsync("/admin/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Username"] = username,
            ["Password"] = TestAccounts.Password,
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }
}
