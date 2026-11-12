using DominioDeLaSierra.Application.Admin;
using DominioDeLaSierra.Domain;
using DominioDeLaSierra.Domain.Entities;
using DominioDeLaSierra.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DominioDeLaSierra.IntegrationTests;

public sealed class AdminCustomerQueryTests(PostgresFixture fixture) : DatabaseTest(fixture)
{
    private Guid? productId;
    private int invoiceNumber = 1;

    [Fact]
    public async Task Groups_normalized_emails_and_matches_the_commerce_rules()
    {
        var early = new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);
        var later = early.AddDays(2);
        await Place("ana@shop.test", "Ana", "B12345678", 8_000, Sample.Live, early);
        await Place("Ana@Shop.test", "Ana Posterior", null, 9_000, Sample.FailedThenLive, later);
        await Place("ana@shop.test", "Ana", null, 8_000, Sample.Pending, early.AddDays(3));
        await Place("ana@shop.test", "Ana", null, 8_000, Sample.Cancelled, early);
        await Place("ana@shop.test", "Ana", null, 8_000, Sample.Expired, early);
        await Place("paypal@shop.test", "PayPal", null, 8_000, Sample.PayPalTest, early);
        await Place("redsys@shop.test", "Redsys", null, 8_000, Sample.RedsysTest, early);
        await Place("duda@shop.test", "Duda", null, 8_000, Sample.Unclassified, early);

        var page = await ListAll();
        var ana = Assert.Single(page.Items, item => item.RouteKey == CustomerRouteKey.For("ana@shop.test"));

        Assert.Equal("Ana Posterior", ana.DisplayName);
        Assert.Equal("Ana@Shop.test", ana.Email);
        Assert.Equal(17_000, ana.Metrics.PurchasedCents);
        Assert.Equal(17_000, ana.Metrics.CollectedCents);
        Assert.Equal(17_000, ana.Metrics.PendingInvoiceCents);
        Assert.Equal(0, ana.Metrics.InvoicedCents);
        Assert.Equal(2, ana.Metrics.PendingInvoiceOrderCount);
        Assert.Equal(later.AddMinutes(5), ana.Metrics.LastPurchaseAt);
        Assert.Equal(0, Assert.Single(page.Items, item => item.DisplayName == "PayPal").Metrics.PurchasedCents);
        Assert.Equal(0, Assert.Single(page.Items, item => item.DisplayName == "Redsys").Metrics.PurchasedCents);
        Assert.Equal(0, Assert.Single(page.Items, item => item.DisplayName == "Duda").Metrics.PurchasedCents);
        Assert.Equal(1, Assert.Single(page.Items, item => item.DisplayName == "Duda").Metrics.UnclassifiedOrderCount);
        Assert.Null(ana.Metrics.PendingCollection.Cents);
        await AssertMatchesRules();
    }

    [Fact]
    public async Task Searches_by_name_email_and_tax_id_and_filters_commercial_activity()
    {
        var at = new DateTimeOffset(2026, 4, 1, 10, 0, 0, TimeSpan.Zero);
        await Place("norte@shop.test", "Bodega Norte", "B12345678", 8_000, Sample.Live, at);
        await Place("sur@shop.test", "Bodega Sur", "B12345678", 8_000, Sample.Live, at, fiscal: true);
        await Place("test@shop.test", "Bodega Test", null, 8_000, Sample.Test, at, fictional: true);
        await Place("duda@shop.test", "Bodega Duda", null, 8_000, Sample.Unclassified, at);

        var byName = await List(AdminCustomerListQuery.Create("Norte", false, false, AdminCustomerSort.Name, false, 1));
        var byEmail = await List(AdminCustomerListQuery.Create("NORTE@shop", false, false, AdminCustomerSort.Name, false, 1));
        var byTax = await List(AdminCustomerListQuery.Create("b12345678", false, false, AdminCustomerSort.Name, false, 1));
        var commercial = await List(AdminCustomerListQuery.Create(null, true, false, AdminCustomerSort.Name, false, 1));
        var pending = await List(AdminCustomerListQuery.Create(null, false, true, AdminCustomerSort.Name, false, 1));

        Assert.Equal("Bodega Norte", Assert.Single(byName.Items).DisplayName);
        Assert.Equal("Bodega Norte", Assert.Single(byEmail.Items).DisplayName);
        Assert.Equal(2, byTax.TotalCount);
        Assert.Equal(["Bodega Norte", "Bodega Sur"], commercial.Items.Select(item => item.DisplayName).OrderBy(name => name, StringComparer.Ordinal).ToArray());
        Assert.Equal("Bodega Norte", Assert.Single(pending.Items).DisplayName);
        Assert.Equal(8_000, pending.Items[0].Metrics.PendingInvoiceCents);
        Assert.Equal(0, Assert.Single(commercial.Items, item => item.DisplayName == "Bodega Sur").Metrics.PendingInvoiceCents);
        Assert.Equal(8_000, Assert.Single(commercial.Items, item => item.DisplayName == "Bodega Sur").Metrics.InvoicedCents);
        Assert.Equal(8_000, byName.Totals.PurchasedCents);
        Assert.Equal(1, byName.Totals.CustomerCount);
        Assert.Equal(16_000, commercial.Totals.PurchasedCents);
        Assert.Equal(8_000, commercial.Totals.InvoicedCents);
        Assert.Equal(8_000, commercial.Totals.PendingInvoiceCents);
        Assert.Equal(8_000, pending.Totals.PendingInvoiceCents);
        Assert.Equal(0, pending.Totals.InvoicedCents);
        Assert.Equal(0, pending.Totals.TestOrderCount);
        await AssertMatchesRules();
    }

    [Fact]
    public async Task Pages_ten_customers_and_sorts_on_the_server()
    {
        for (var index = 1; index <= 12; index++)
        {
            await Place(
                $"cliente{index:00}@shop.test",
                $"Cliente {index:00}",
                null,
                7_000 + (index * 100),
                Sample.Live,
                new DateTimeOffset(2026, 5, index, 10, 0, 0, TimeSpan.Zero));
        }

        var purchased = await List(AdminCustomerListQuery.Create(null, false, false, AdminCustomerSort.PurchasedAmount, true, 1));
        var second = await List(AdminCustomerListQuery.Create(null, false, false, AdminCustomerSort.PurchasedAmount, true, 2));
        var names = await List(AdminCustomerListQuery.Create(null, false, false, AdminCustomerSort.Name, false, 1));
        var recent = await List(AdminCustomerListQuery.Create(null, false, false, AdminCustomerSort.LastPurchase, true, 1));
        var clamped = await List(AdminCustomerListQuery.Create(null, false, false, AdminCustomerSort.PurchasedAmount, true, 50));

        Assert.Equal(10, purchased.PageSize);
        Assert.Equal(12, purchased.TotalCount);
        Assert.Equal(10, purchased.Items.Count);
        Assert.Equal(91_800, purchased.Totals.PurchasedCents);
        Assert.Equal(91_800, purchased.Totals.CollectedCents);
        Assert.Equal(91_800, purchased.Totals.PendingInvoiceCents);
        Assert.Equal(0, purchased.Totals.InvoicedCents);
        Assert.Equal(12, purchased.Totals.CustomerCount);
        Assert.Equal(purchased.Totals, second.Totals);
        Assert.True(purchased.Totals.PurchasedCents > purchased.Items.Sum(item => item.Metrics.PurchasedCents));
        Assert.Equal("Cliente 12", purchased.Items[0].DisplayName);
        Assert.Equal(["Cliente 02", "Cliente 01"], second.Items.Select(item => item.DisplayName).ToArray());
        Assert.Equal("Cliente 01", names.Items[0].DisplayName);
        Assert.Equal("Cliente 12", recent.Items[0].DisplayName);
        Assert.Equal(2, clamped.Page);
        Assert.Equal(second.Items.Select(item => item.RouteKey), clamped.Items.Select(item => item.RouteKey));
        await AssertMatchesRules();
    }

    [Fact]
    public async Task Separates_refunds_fiscal_documents_and_tax_conflicts()
    {
        var at = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        await Place("mixto@shop.test", "Mixto", "B12345678", 8_000, Sample.Live, at);
        await Place("mixto@shop.test", "Mixto", "12345678Z", 9_000, Sample.Refunded, at.AddDays(1), fiscal: true);

        var item = Assert.Single((await ListAll()).Items);
        Assert.Equal(8_000, item.Metrics.PurchasedCents);
        Assert.Equal(8_000, item.Metrics.CollectedCents);
        Assert.Equal(9_000, item.Metrics.InvoicedCents);
        Assert.Equal(8_000, item.Metrics.PendingInvoiceCents);
        Assert.Equal(1, item.Metrics.PendingInvoiceOrderCount);
        Assert.True(item.Metrics.TaxIdsConflict);
        Assert.Equal(["12345678Z", "B12345678"], item.Metrics.TaxIds);
        Assert.Equal(at.AddMinutes(5), item.Metrics.LastPurchaseAt);
        Assert.False(item.Metrics.PendingCollection.IsAvailable);
        Assert.Null(item.Metrics.PendingCollection.Cents);
        await AssertMatchesRules();
    }

    [Fact]
    public async Task Opens_a_customer_by_opaque_key_and_pages_the_history()
    {
        var at = new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero);
        for (var index = 0; index < 9; index++)
        {
            await Place(
                "ficha@shop.test",
                "Ficha",
                "B12345678",
                8_000,
                index == 0 ? Sample.FailedThenLive : Sample.Live,
                at.AddDays(index),
                fiscal: index == 1);
        }

        await Place("ficha@shop.test", "Ficha", null, 8_000, Sample.Test, at, fictional: true);
        await Place("ficha@shop.test", "Ficha", null, 8_000, Sample.Unclassified, at);

        var listed = Assert.Single((await ListAll()).Items);
        Assert.DoesNotContain("@", listed.RouteKey);
        Assert.Equal(72_000, listed.Metrics.PurchasedCents);
        Assert.Equal(8_000, listed.Metrics.InvoicedCents);
        Assert.Equal(8, listed.Metrics.PendingInvoiceOrderCount);
        Assert.Equal(1, listed.Metrics.UnclassifiedOrderCount);
        Assert.Equal(1, listed.Metrics.TestOrderCount);
        Assert.Null(listed.Metrics.PendingCollection.Cents);

        var detail = await Use(customers => customers.GetAsync(listed.RouteKey));
        var orders = await Use(customers => customers.ListOrdersAsync(listed.RouteKey, 1));
        var next = await Use(customers => customers.ListOrdersAsync(listed.RouteKey, 2));
        var tests = await Use(customers => customers.ListOrdersAsync(listed.RouteKey, 1, CommercialClassification.Test));
        var invoices = await Use(customers => customers.ListInvoicesAsync(listed.RouteKey, 1));
        var missing = await Use(customers => customers.GetAsync("ana@shop.test"));

        Assert.NotNull(detail);
        Assert.Equal(listed.Metrics.PurchasedCents, detail.Metrics.PurchasedCents);
        Assert.Equal("600111222", detail.Contact.Phone);
        Assert.Equal(10, orders!.Items.Count);
        Assert.Equal(11, orders.TotalCount);
        Assert.Single(next!.Items);
        Assert.Equal(CommercialClassification.Test, Assert.Single(tests!.Items).Classification);
        Assert.Equal(2, invoices!.TotalCount);
        Assert.Contains(invoices.Items, item => item.Fictional);
        Assert.Contains(invoices.Items, item => !item.Fictional && item.FiscalForm == FiscalDocumentForm.Complete);
        Assert.Null(missing);
        Assert.DoesNotContain(
            typeof(AdminCustomerOrderItem).GetProperties().Select(property => property.Name),
            name => name.Contains("Session", StringComparison.Ordinal)
                || name.Contains("Checkout", StringComparison.Ordinal)
                || name.Contains("Token", StringComparison.Ordinal)
                || name.Contains("Intent", StringComparison.Ordinal));
        await AssertMatchesRules();
    }

    private async Task AssertMatchesRules()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orders = await db.Orders.AsNoTracking().Include(order => order.Payments).ToListAsync();
        var invoices = await db.Invoices.AsNoTracking().ToDictionaryAsync(invoice => invoice.OrderId);
        var expected = CustomerCommerceRules.Summarize(orders.Select(order => ToFacts(order, invoices)).ToArray());
        var listed = await scope.ServiceProvider.GetRequiredService<IAdminCustomers>().ListAsync(
            AdminCustomerListQuery.Create(null, false, false, AdminCustomerSort.Name, false, 1, 100));

        Assert.Equal(expected.Count, listed.TotalCount);
        foreach (var statement in expected)
        {
            var metrics = Assert.Single(listed.Items, item => item.RouteKey == CustomerRouteKey.For(statement.NormalizedEmail)).Metrics;
            Assert.Equal(statement.PurchasedCents, metrics.PurchasedCents);
            Assert.Equal(statement.InvoicedCents, metrics.InvoicedCents);
            Assert.Equal(statement.CollectedCents, metrics.CollectedCents);
            Assert.Equal(statement.PendingInvoiceCents, metrics.PendingInvoiceCents);
            Assert.Equal(statement.CommercialOrderCount, metrics.CommercialOrderCount);
            Assert.Equal(statement.ExcludedTestCount, metrics.TestOrderCount);
            Assert.Equal(statement.UnclassifiedCount, metrics.UnclassifiedOrderCount);
            Assert.Equal(statement.UnresolvedCount, metrics.UnresolvedOrderCount);
            Assert.Equal(statement.TaxIdsConflict, metrics.TaxIdsConflict);
            Assert.Equal(statement.TaxIds, metrics.TaxIds);
            Assert.Equal(statement.LastPurchaseAt, metrics.LastPurchaseAt);
            Assert.False(metrics.PendingCollection.IsAvailable);
            Assert.Null(metrics.PendingCollection.Cents);
        }

        Assert.Equal(expected.Count, listed.Totals.CustomerCount);
        Assert.Equal(expected.Sum(statement => statement.PurchasedCents), listed.Totals.PurchasedCents);
        Assert.Equal(expected.Sum(statement => statement.InvoicedCents), listed.Totals.InvoicedCents);
        Assert.Equal(expected.Sum(statement => statement.CollectedCents), listed.Totals.CollectedCents);
        Assert.Equal(expected.Sum(statement => statement.PendingInvoiceCents), listed.Totals.PendingInvoiceCents);
        Assert.Equal(expected.Sum(statement => statement.CommercialOrderCount), listed.Totals.CommercialOrderCount);
        Assert.Equal(expected.Sum(statement => statement.ExcludedTestCount), listed.Totals.TestOrderCount);
        Assert.Equal(expected.Sum(statement => statement.UnclassifiedCount), listed.Totals.UnclassifiedOrderCount);
        Assert.Equal(expected.Sum(statement => statement.UnresolvedCount), listed.Totals.UnresolvedOrderCount);
        Assert.True(listed.Totals.PurchasedCents >= listed.Items.Sum(item => item.Metrics.PurchasedCents));
    }

    private static CommercialOrderFacts ToFacts(Order order, IReadOnlyDictionary<Guid, Invoice> invoices)
    {
        invoices.TryGetValue(order.Id, out var invoice);
        return new CommercialOrderFacts(
            order.Email,
            order.CustomerTaxId,
            order.Status,
            order.TotalCents,
            order.PaidAt,
            invoice is null
                ? null
                : new CommercialInvoiceFacts(invoice.Fictional, invoice.FiscalForm, invoice.TotalCents, invoice.BuyerTaxId),
            order.Payments.Select(payment => new CommercialPaymentFacts(
                payment.Status,
                payment.AmountCents,
                payment.Provider,
                payment.StripeCheckoutSessionId,
                payment.StripePaymentIntentId,
                payment.CheckoutUrl)).ToArray());
    }

    private async Task<AdminCustomerListPage> ListAll()
    {
        return await List(AdminCustomerListQuery.Create(null, false, false, AdminCustomerSort.Name, false, 1, 100));
    }

    private async Task<AdminCustomerListPage> List(AdminCustomerListQuery query)
    {
        return await Use(customers => customers.ListAsync(query));
    }

    private async Task<T> Use<T>(Func<IAdminCustomers, Task<T>> action)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IAdminCustomers>());
    }

    private async Task<Order> Place(
        string email,
        string name,
        string? taxId,
        long unitCents,
        Sample sample,
        DateTimeOffset createdAt,
        bool fiscal = false,
        bool fictional = false)
    {
        var product = await Product();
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
            [new OrderLine(product, "Vino", "REF", ProductKind.Standard, 1, unitCents, 21m, null)],
            createdAt);
        if (taxId is not null)
        {
            order.AssignCustomerTaxId(taxId);
        }

        var paidAt = createdAt.AddMinutes(5);
        switch (sample)
        {
            case Sample.Live:
                Pay(order, createdAt, paidAt, "cs_live_" + Guid.NewGuid().ToString("N"));
                break;
            case Sample.FailedThenLive:
                Fail(order, createdAt, "cs_test_" + Guid.NewGuid().ToString("N"));
                Fail(order, createdAt.AddMinutes(1), "cs_test_" + Guid.NewGuid().ToString("N"));
                Pay(order, createdAt.AddMinutes(2), paidAt, "cs_live_" + Guid.NewGuid().ToString("N"));
                break;
            case Sample.Test:
                Pay(order, createdAt, paidAt, "cs_test_" + Guid.NewGuid().ToString("N"));
                break;
            case Sample.Unclassified:
                var unmarked = order.AddPayment(Guid.NewGuid(), createdAt);
                order.AssignPaymentIntent(unmarked.Id, "pi_" + Guid.NewGuid().ToString("N"));
                order.MarkPaid(unmarked.Id, paidAt);
                break;
            case Sample.Refunded:
                var refunded = Pay(order, createdAt, paidAt, "cs_live_" + Guid.NewGuid().ToString("N"));
                order.RecordRefund(refunded, paidAt.AddMinutes(10));
                break;
            case Sample.Pending:
                order.AssignCheckoutSession(
                    order.AddPayment(Guid.NewGuid(), createdAt).Id,
                    "cs_live_" + Guid.NewGuid().ToString("N"));
                break;
            case Sample.Cancelled:
                order.AssignCheckoutSession(
                    order.AddPayment(Guid.NewGuid(), createdAt).Id,
                    "cs_live_" + Guid.NewGuid().ToString("N"));
                order.Cancel(createdAt.AddMinutes(1));
                break;
            case Sample.Expired:
                order.AssignCheckoutSession(
                    order.AddPayment(Guid.NewGuid(), createdAt).Id,
                    "cs_live_" + Guid.NewGuid().ToString("N"));
                order.Expire(createdAt.AddMinutes(31));
                break;
            case Sample.PayPalTest:
                var paypal = order.AddPayment(Guid.NewGuid(), createdAt, PaymentProvider.PayPal);
                order.AssignExternalCheckout(
                    paypal.Id,
                    "PAY" + Guid.NewGuid().ToString("N")[..12],
                    "https://www.sandbox.paypal.com/checkoutnow?token=" + Guid.NewGuid().ToString("N"),
                    createdAt.AddMinutes(20),
                    null);
                order.MarkPaid(paypal.Id, paidAt);
                break;
            case Sample.RedsysTest:
                var redsys = order.AddPayment(Guid.NewGuid(), createdAt, PaymentProvider.Redsys);
                var operation = Random.Shared.Next(10_000_000, 99_999_999).ToString();
                order.AssignExternalCheckout(
                    redsys.Id,
                    "R" + operation,
                    "https://sis-t.redsys.es:25443/sis/realizarPago",
                    createdAt.AddMinutes(20),
                    operation);
                order.MarkPaid(redsys.Id, paidAt);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(sample));
        }

        Assert.Equal(unitCents, order.TotalCents);
        Invoice? invoice = null;
        if (fiscal)
        {
            invoice = IssueFiscal(order);
        }
        else if (fictional)
        {
            invoice = IssueTest(order);
        }

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Orders.Add(order);
        if (invoice is not null)
        {
            db.Invoices.Add(invoice);
        }

        await db.SaveChangesAsync();
        return order;
    }

    private static Guid Pay(Order order, DateTimeOffset createdAt, DateTimeOffset paidAt, string sessionId)
    {
        var payment = order.AddPayment(Guid.NewGuid(), createdAt);
        order.AssignCheckoutSession(payment.Id, sessionId);
        order.MarkPaid(payment.Id, paidAt);
        return payment.Id;
    }

    private static void Fail(Order order, DateTimeOffset at, string sessionId)
    {
        var payment = order.AddPayment(Guid.NewGuid(), at);
        order.AssignCheckoutSession(payment.Id, sessionId);
        order.RecordPaymentFailure(payment.Id, at);
    }

    private Invoice IssueFiscal(Order order)
    {
        var seller = FiscalIdentity.RequireParty(
            "Bodega de prueba",
            "A12345678",
            "Calle Fiscal 1",
            "37001",
            "Salamanca",
            "Salamanca",
            "ES");
        var buyer = FiscalIdentity.RequireParty(
            order.CustomerName,
            order.CustomerTaxId,
            order.AddressLine,
            order.PostalCode,
            order.City,
            order.Province,
            order.CountryCode);
        return Invoice.IssueFiscal(
            Guid.NewGuid(),
            order.Id,
            order.Number,
            "F2026",
            invoiceNumber++,
            order.PaidAt ?? order.CreatedAt,
            seller,
            buyer,
            Drafts(order),
            order.ProductSubtotalCents,
            order.ProductTaxableBaseCents,
            order.ProductVatCents,
            order.ShippingCents,
            order.ShippingVatRate!.Value,
            order.ShippingTaxableBaseCents!.Value,
            order.ShippingVatCents!.Value,
            order.TotalCents);
    }

    private Invoice IssueTest(Order order)
    {
        return Invoice.IssueTest(
            Guid.NewGuid(),
            order.Id,
            order.Number,
            "F2026",
            invoiceNumber++,
            order.PaidAt ?? order.CreatedAt,
            TestDocumentIssuer.Party,
            order.CustomerName,
            order.CustomerTaxId,
            order.AddressLine,
            order.PostalCode,
            order.City,
            order.Province,
            order.CountryCode,
            Drafts(order),
            order.ProductSubtotalCents,
            order.ProductTaxableBaseCents,
            order.ProductVatCents,
            order.ShippingCents,
            order.ShippingVatRate,
            order.ShippingTaxableBaseCents,
            order.ShippingVatCents,
            order.TotalCents);
    }

    private static InvoiceLineDraft[] Drafts(Order order)
    {
        return order.Items.Select(item => new InvoiceLineDraft(
            item.Name,
            item.Reference,
            item.Quantity,
            item.UnitPriceCents,
            item.VatRate,
            item.LineTotalCents,
            item.TaxableBaseCents,
            item.VatCents)).ToArray();
    }

    private async Task<Guid> Product()
    {
        if (productId is Guid id)
        {
            return id;
        }

        var harness = new CatalogHarness(Fixture.Factory.Services);
        var categoryId = await harness.CreateCategoryAsync();
        var created = await harness.CreateProductAsync(categoryId, "P" + Guid.NewGuid().ToString("N")[..8]);
        productId = created.Id;
        return created.Id;
    }

    private enum Sample
    {
        Live,
        FailedThenLive,
        Test,
        Unclassified,
        Refunded,
        Pending,
        Cancelled,
        Expired,
        PayPalTest,
        RedsysTest
    }
}
