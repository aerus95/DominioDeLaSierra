using DominioDeLaSierra.Domain;

namespace DominioDeLaSierra.UnitTests;

public class CustomerCommerceRulesTests
{
    private static readonly DateTimeOffset PaidAt = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Folds_the_same_email_into_one_provisional_identity()
    {
        var statement = Assert.Single(CustomerCommerceRules.Summarize(
        [
            Sale("Maria@Ejemplo.es", 1_500),
            Sale("  maria@ejemplo.es ", 2_500)
        ]));

        Assert.Equal("maria@ejemplo.es", statement.NormalizedEmail);
        Assert.Equal(4_000, statement.PurchasedCents);
        Assert.Equal(4_000, statement.CollectedCents);
        Assert.Equal(4_000, statement.PendingInvoiceCents);
        Assert.Equal(0, statement.InvoicedCents);
        Assert.Equal(2, statement.CommercialOrderCount);
        Assert.False(statement.TaxIdsConflict);
    }

    [Fact]
    public void Keeps_contradictory_tax_ids_visible_and_does_not_merge_other_emails()
    {
        var sameEmail = Assert.Single(CustomerCommerceRules.Summarize(
        [
            Sale("Ana@X.com", 1_000, taxId: "b12345678"),
            Sale("ana@x.com", 2_000, taxId: "12345678Z")
        ]));
        var separateEmails = CustomerCommerceRules.Summarize(
        [
            Sale("ana@x.com", 1_000, taxId: "B12345678"),
            Sale("bob@y.com", 2_000, taxId: "B12345678")
        ]);

        Assert.True(sameEmail.TaxIdsConflict);
        Assert.Equal(["12345678Z", "B12345678"], sameEmail.TaxIds);
        Assert.Equal(3_000, sameEmail.PurchasedCents);
        Assert.Equal(2, separateEmails.Count);
        Assert.All(separateEmails, statement => Assert.False(statement.TaxIdsConflict));
        Assert.Equal(1_000, separateEmails.Single(statement => statement.NormalizedEmail == "ana@x.com").PurchasedCents);
        Assert.Equal(2_000, separateEmails.Single(statement => statement.NormalizedEmail == "bob@y.com").PurchasedCents);
    }

    [Fact]
    public void Treats_a_paid_order_without_an_invoice_as_pending_billing()
    {
        var statement = Assert.Single(CustomerCommerceRules.Summarize([Sale("ana@x.com", 8_000)]));

        Assert.Equal(8_000, statement.PurchasedCents);
        Assert.Equal(0, statement.InvoicedCents);
        Assert.Equal(8_000, statement.CollectedCents);
        Assert.Equal(8_000, statement.PendingInvoiceCents);
        AssertCollectionUnavailable(statement);
    }

    [Fact]
    public void Counts_a_fiscal_invoice_without_leaving_anything_to_bill()
    {
        var statement = Assert.Single(CustomerCommerceRules.Summarize(
        [
            Sale("ana@x.com", 8_000, invoice: Fiscal(8_000))
        ]));

        Assert.Equal(8_000, statement.PurchasedCents);
        Assert.Equal(8_000, statement.InvoicedCents);
        Assert.Equal(8_000, statement.CollectedCents);
        Assert.Equal(0, statement.PendingInvoiceCents);
        Assert.Equal(PaidAt, statement.LastPurchaseAt);
        AssertCollectionUnavailable(statement);
    }

    [Fact]
    public void Excludes_a_fictional_invoice_from_the_commercial_totals()
    {
        var order = Sale(
            "ana@x.com",
            8_000,
            invoice: new CommercialInvoiceFacts(true, FiscalDocumentForm.NotApplicable, 8_000, null),
            payment: Payment(PaymentStatus.Succeeded, 8_000, sessionId: "cs_test_abc"));
        var statement = Assert.Single(CustomerCommerceRules.Summarize([order]));

        Assert.Equal(CommercialClassification.Test, CustomerCommerceRules.Classify(order));
        Assert.Equal(0, statement.PurchasedCents);
        Assert.Equal(0, statement.InvoicedCents);
        Assert.Equal(0, statement.CollectedCents);
        Assert.Equal(0, statement.PendingInvoiceCents);
        Assert.Equal(1, statement.ExcludedTestCount);
        Assert.Equal(0, statement.CommercialOrderCount);
        AssertCollectionUnavailable(statement);
    }

    [Fact]
    public void Removes_a_refund_from_purchased_and_collected_money()
    {
        var refunded = Sale("ana@x.com", 8_000, payment: Payment(PaymentStatus.Refunded, 8_000));
        var invoicedRefund = Sale(
            "ana@x.com",
            5_000,
            invoice: Fiscal(5_000),
            payment: Payment(PaymentStatus.Refunded, 5_000));
        var statement = Assert.Single(CustomerCommerceRules.Summarize([refunded, invoicedRefund]));

        Assert.Equal(0, statement.PurchasedCents);
        Assert.Equal(5_000, statement.InvoicedCents);
        Assert.Equal(0, statement.CollectedCents);
        Assert.Equal(0, statement.PendingInvoiceCents);
        Assert.Null(statement.LastPurchaseAt);
        AssertCollectionUnavailable(statement);
        Assert.Null(statement.PendingCollection.Cents);
    }

    [Fact]
    public void Counts_one_succeeded_payment_and_ignores_failed_attempts()
    {
        var order = new CommercialOrderFacts(
            "ana@x.com",
            null,
            OrderStatus.Paid,
            5_000,
            PaidAt,
            null,
            [
                Payment(PaymentStatus.Failed, 5_000, sessionId: "cs_test_one"),
                Payment(PaymentStatus.Cancelled, 5_000, sessionId: "cs_test_two"),
                Payment(PaymentStatus.Failed, 5_000, sessionId: null),
                Payment(PaymentStatus.Succeeded, 5_000, sessionId: "cs_live_ok")
            ]);
        var statement = Assert.Single(CustomerCommerceRules.Summarize([order]));

        Assert.Equal(CommercialClassification.Live, CustomerCommerceRules.Classify(order));
        Assert.Equal(5_000, statement.PurchasedCents);
        Assert.Equal(5_000, statement.CollectedCents);
        Assert.Equal(5_000, statement.PendingInvoiceCents);
        Assert.Equal(0, statement.InvoicedCents);
    }

    [Fact]
    public void Leaves_pending_cancelled_and_expired_orders_out_of_the_money()
    {
        var statement = Assert.Single(CustomerCommerceRules.Summarize(
        [
            Open("ana@x.com", OrderStatus.PendingPayment, "cs_live_pending"),
            Open("ana@x.com", OrderStatus.Cancelled, "cs_live_cancelled"),
            Open("ana@x.com", OrderStatus.Expired, "cs_live_expired")
        ]));

        Assert.Equal(3, statement.CommercialOrderCount);
        Assert.Equal(0, statement.PurchasedCents);
        Assert.Equal(0, statement.InvoicedCents);
        Assert.Equal(0, statement.CollectedCents);
        Assert.Equal(0, statement.PendingInvoiceCents);
        Assert.Null(statement.LastPurchaseAt);
    }

    [Fact]
    public void Does_not_treat_a_payment_without_an_environment_mark_as_live()
    {
        var order = Sale(
            "ana@x.com",
            8_000,
            invoice: Fiscal(8_000),
            payment: Payment(PaymentStatus.Succeeded, 8_000, sessionId: null, intentId: "pi_3MtwBwLkdIwHu7ix28a3tqPa"));
        var statement = Assert.Single(CustomerCommerceRules.Summarize([order]));

        Assert.Equal(CommercialClassification.Unclassified, CustomerCommerceRules.Classify(order));
        Assert.Equal(0, statement.PurchasedCents);
        Assert.Equal(0, statement.InvoicedCents);
        Assert.Equal(0, statement.CollectedCents);
        Assert.Equal(0, statement.PendingInvoiceCents);
        Assert.Equal(1, statement.UnclassifiedCount);
        Assert.Equal(0, statement.CommercialOrderCount);
    }

    [Fact]
    public void Does_not_invent_a_balance_from_a_partial_payment()
    {
        var order = Sale("ana@x.com", 10_000, payment: Payment(PaymentStatus.Succeeded, 4_000));
        var statement = Assert.Single(CustomerCommerceRules.Summarize([order]));

        Assert.False(CustomerCommerceRules.PartialCollectionsSupported);
        Assert.Equal(CommercialClassification.Unresolved, CustomerCommerceRules.Classify(order));
        Assert.Equal(0, statement.PurchasedCents);
        Assert.Equal(0, statement.CollectedCents);
        Assert.Equal(0, statement.InvoicedCents);
        Assert.Equal(0, statement.PendingInvoiceCents);
        Assert.Equal(1, statement.UnresolvedCount);
        AssertCollectionUnavailable(statement);
    }

    [Fact]
    public void Uses_only_a_persisted_gateway_host_as_environment_evidence()
    {
        Assert.Equal(CommercialClassification.Test, CustomerCommerceRules.Classify(Gateway(PaymentProvider.PayPal, "https://www.sandbox.paypal.com/checkoutnow?token=1")));
        Assert.Equal(CommercialClassification.Live, CustomerCommerceRules.Classify(Gateway(PaymentProvider.PayPal, "https://www.paypal.com/checkoutnow?token=1")));
        Assert.Equal(CommercialClassification.Unclassified, CustomerCommerceRules.Classify(Gateway(PaymentProvider.PayPal, null)));
        Assert.Equal(CommercialClassification.Test, CustomerCommerceRules.Classify(Gateway(PaymentProvider.Redsys, "https://sis-t.redsys.es:25443/sis/realizarPago")));
        Assert.Equal(CommercialClassification.Live, CustomerCommerceRules.Classify(Gateway(PaymentProvider.Redsys, "https://sis.redsys.es/sis/realizarPago")));
        Assert.Equal(CommercialClassification.Unclassified, CustomerCommerceRules.Classify(Gateway(PaymentProvider.Redsys, null)));
    }

    [Fact]
    public void Builds_a_stable_route_key_without_the_email()
    {
        var left = CustomerRouteKey.For("  Ana@Shop.test ");
        var right = CustomerRouteKey.For("ana@shop.test");

        Assert.Equal(left, right);
        Assert.Equal(CustomerRouteKey.Length, left.Length);
        Assert.DoesNotContain("@", left);
        Assert.DoesNotContain("ana@shop.test", left, StringComparison.OrdinalIgnoreCase);
        Assert.True(CustomerRouteKey.TryRead(left.ToUpperInvariant(), out var read));
        Assert.Equal(left, read);
        Assert.False(CustomerRouteKey.TryRead("ana@shop.test", out _));
    }

    [Fact]
    public void Pages_ten_records_by_default()
    {
        var items = Enumerable.Range(1, 25).ToArray();

        var first = CustomerCommerceRules.Page(items);
        var second = CustomerCommerceRules.Page(items, 2);

        Assert.Equal(10, CustomerCommerceRules.DefaultPageSize);
        Assert.Equal(10, first.PageSize);
        Assert.Equal(10, first.Items.Count);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], first.Items);
        Assert.Equal(10, second.Items.Count);
        Assert.Equal(11, second.Items[0]);
        Assert.Equal(25, first.TotalCount);
    }

    private static void AssertCollectionUnavailable(CustomerCommerceStatement statement)
    {
        Assert.False(statement.PendingCollection.IsAvailable);
        Assert.Null(statement.PendingCollection.Cents);
        Assert.Equal(PendingCollection.UnavailableReason, statement.PendingCollection.Reason);
    }

    private static CommercialOrderFacts Sale(
        string email,
        long totalCents,
        string? taxId = null,
        CommercialInvoiceFacts? invoice = null,
        CommercialPaymentFacts? payment = null)
    {
        return new CommercialOrderFacts(
            email,
            taxId,
            OrderStatus.Paid,
            totalCents,
            PaidAt,
            invoice,
            [payment ?? Payment(PaymentStatus.Succeeded, totalCents)]);
    }

    private static CommercialOrderFacts Open(string email, OrderStatus status, string sessionId)
    {
        return new CommercialOrderFacts(
            email,
            null,
            status,
            8_000,
            null,
            null,
            [Payment(PaymentStatus.Pending, 8_000, sessionId: sessionId)]);
    }

    private static CommercialInvoiceFacts Fiscal(long totalCents) =>
        new(false, FiscalDocumentForm.Complete, totalCents, "B12345678");

    private static CommercialOrderFacts Gateway(PaymentProvider provider, string? checkoutUrl)
    {
        return new CommercialOrderFacts(
            "ana@x.com",
            null,
            OrderStatus.Paid,
            1_000,
            PaidAt,
            null,
            [new CommercialPaymentFacts(PaymentStatus.Succeeded, 1_000, provider, null, null, checkoutUrl)]);
    }

    private static CommercialPaymentFacts Payment(
        PaymentStatus status,
        long amountCents,
        string? sessionId = "cs_live_abc",
        string? intentId = null,
        string? checkoutUrl = null)
    {
        return new CommercialPaymentFacts(
            status,
            amountCents,
            PaymentProvider.Stripe,
            sessionId,
            intentId,
            checkoutUrl);
    }
}
