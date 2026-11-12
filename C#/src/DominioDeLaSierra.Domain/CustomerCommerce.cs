namespace DominioDeLaSierra.Domain;

/// <summary>
/// Identidad provisional por correo y totales comerciales en céntimos.
/// Una operación entra en los indicadores reales solo con marca persistente de entorno live.
/// La ausencia de marca de prueba no la convierte en real.
/// </summary>
public static class CustomerCommerceRules
{
    public const int DefaultPageSize = 10;

    public const bool PartialCollectionsSupported = false;

    public static IReadOnlyList<CustomerCommerceStatement> Summarize(IReadOnlyList<CommercialOrderFacts> orders)
    {
        ArgumentNullException.ThrowIfNull(orders);
        return orders
            .GroupBy(order => CustomerIdentityRules.NormalizeEmail(order.Email), StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => Build(group.Key, group.ToArray()))
            .ToArray();
    }

    public static CommercialClassification Classify(CommercialOrderFacts order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return Assess(order).Classification;
    }

    public static CustomerCommercePage<T> Page<T>(
        IReadOnlyList<T> items,
        int page = 1,
        int pageSize = DefaultPageSize)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (pageSize < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), "El tamaño de página no es válido.");
        }

        if (page < 1)
        {
            page = 1;
        }

        var total = items.Count;
        if (total == 0)
        {
            return new CustomerCommercePage<T>([], 1, pageSize, 0);
        }

        var pageCount = ((total - 1) / pageSize) + 1;
        if (page > pageCount)
        {
            page = pageCount;
        }

        var slice = items.Skip((page - 1) * pageSize).Take(pageSize).ToArray();
        return new CustomerCommercePage<T>(slice, page, pageSize, total);
    }

    private static CustomerCommerceStatement Build(string email, IReadOnlyList<CommercialOrderFacts> orders)
    {
        var taxIds = TaxIds(orders);
        long purchased = 0;
        long invoiced = 0;
        long collected = 0;
        long pendingInvoice = 0;
        var commercialOrders = 0;
        var excludedTest = 0;
        var unclassified = 0;
        var unresolved = 0;
        DateTimeOffset? lastPurchase = null;

        foreach (var order in orders)
        {
            var assessment = Assess(order);
            switch (assessment.Classification)
            {
                case CommercialClassification.Live:
                    commercialOrders++;
                    purchased = Add(purchased, assessment.PurchasedCents);
                    invoiced = Add(invoiced, assessment.InvoicedCents);
                    collected = Add(collected, assessment.CollectedCents);
                    pendingInvoice = Add(pendingInvoice, assessment.PendingInvoiceCents);
                    if (assessment.LastPurchaseAt is { } at && (lastPurchase is null || at > lastPurchase))
                    {
                        lastPurchase = at;
                    }

                    break;
                case CommercialClassification.Test:
                    excludedTest++;
                    break;
                case CommercialClassification.Unclassified:
                    unclassified++;
                    break;
                case CommercialClassification.Unresolved:
                    unresolved++;
                    break;
                default:
                    throw new InvalidOperationException("La clasificación comercial no es válida.");
            }
        }

        return new CustomerCommerceStatement(
            email,
            taxIds,
            taxIds.Count > 1,
            commercialOrders,
            excludedTest,
            unclassified,
            unresolved,
            purchased,
            invoiced,
            collected,
            pendingInvoice,
            PendingCollection.Unavailable,
            lastPurchase);
    }

    private static Assessment Assess(CommercialOrderFacts order)
    {
        if (!Enum.IsDefined(order.Status))
        {
            throw new ArgumentException("El estado del pedido no es válido.");
        }

        if (order.TotalCents < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(order), "El importe del pedido no es válido.");
        }

        var settlements = order.Payments.Where(payment => payment.Status is PaymentStatus.Succeeded or PaymentStatus.Refunded).ToArray();
        if (settlements.Length > 1)
        {
            return Assessment.Unresolved();
        }

        if (settlements.Length == 1)
        {
            if (order.Status != OrderStatus.Paid)
            {
                return Assessment.Unresolved();
            }

            return AssessSettled(order, settlements[0]);
        }

        if (order.Status == OrderStatus.Paid)
        {
            return Assessment.Unresolved();
        }

        return AssessOpen(order);
    }

    private static Assessment AssessSettled(CommercialOrderFacts order, CommercialPaymentFacts settlement)
    {
        var reading = PaymentEnvironmentRules.Read(settlement);
        if (reading.Contradictory)
        {
            return Assessment.Unresolved();
        }

        var document = ReadDocument(order.Invoice);
        if (document == DocumentKind.Contradictory)
        {
            return Assessment.Unresolved();
        }

        if (document == DocumentKind.Fictional && reading.Evidence == PaymentEvidenceMark.Live)
        {
            return Assessment.Unresolved();
        }

        if (document == DocumentKind.Fiscal && reading.Evidence == PaymentEvidenceMark.Test)
        {
            return Assessment.Unresolved();
        }

        if (document == DocumentKind.Fiscal && order.Invoice!.TotalCents != order.TotalCents)
        {
            return Assessment.Unresolved();
        }

        if (document == DocumentKind.Fiscal && settlement.AmountCents != order.Invoice!.TotalCents)
        {
            return Assessment.Unresolved();
        }

        if (document == DocumentKind.Fictional)
        {
            return Assessment.Test();
        }

        if (settlement.AmountCents != order.TotalCents)
        {
            return Assessment.Unresolved();
        }

        if (reading.Evidence is null)
        {
            return Assessment.Unclassified();
        }

        if (reading.Evidence == PaymentEvidenceMark.Test)
        {
            return Assessment.Test();
        }

        var total = order.TotalCents;
        if (settlement.Status == PaymentStatus.Refunded)
        {
            var invoiced = document == DocumentKind.Fiscal ? total : 0;
            return Assessment.Live(purchased: 0, invoiced: invoiced, collected: 0, pendingInvoice: 0, lastPurchaseAt: null);
        }

        if (document == DocumentKind.Fiscal)
        {
            return Assessment.Live(total, total, total, pendingInvoice: 0, order.PaidAt);
        }

        return Assessment.Live(total, invoiced: 0, total, pendingInvoice: total, order.PaidAt);
    }

    private static Assessment AssessOpen(CommercialOrderFacts order)
    {
        var document = ReadDocument(order.Invoice);
        if (document == DocumentKind.Contradictory || document == DocumentKind.Fiscal)
        {
            return Assessment.Unresolved();
        }

        PaymentEvidenceMark? evidence = null;
        foreach (var payment in order.Payments)
        {
            var reading = PaymentEnvironmentRules.Read(payment);
            if (reading.Contradictory)
            {
                return Assessment.Unresolved();
            }

            if (reading.Evidence is null)
            {
                continue;
            }

            if (evidence is null)
            {
                evidence = reading.Evidence;
                continue;
            }

            if (evidence != reading.Evidence)
            {
                return Assessment.Unresolved();
            }
        }

        if (document == DocumentKind.Fictional)
        {
            return evidence == PaymentEvidenceMark.Live ? Assessment.Unresolved() : Assessment.Test();
        }

        return evidence switch
        {
            PaymentEvidenceMark.Live => Assessment.Live(0, 0, 0, 0, null),
            PaymentEvidenceMark.Test => Assessment.Test(),
            _ => Assessment.Unclassified()
        };
    }

    private static DocumentKind ReadDocument(CommercialInvoiceFacts? invoice)
    {
        if (invoice is null)
        {
            return DocumentKind.Absent;
        }

        if (invoice.TotalCents < 0 || !Enum.IsDefined(invoice.Form))
        {
            return DocumentKind.Contradictory;
        }

        if (invoice.Fictional && invoice.Form == FiscalDocumentForm.NotApplicable)
        {
            return DocumentKind.Fictional;
        }

        if (!invoice.Fictional && invoice.Form == FiscalDocumentForm.Complete)
        {
            return DocumentKind.Fiscal;
        }

        return DocumentKind.Contradictory;
    }

    private static IReadOnlyList<string> TaxIds(IReadOnlyList<CommercialOrderFacts> orders)
    {
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var order in orders)
        {
            AddTaxId(ids, order.CustomerTaxId);
            if (order.Invoice is not null)
            {
                AddTaxId(ids, order.Invoice.BuyerTaxId);
            }
        }

        return ids.ToArray();
    }

    private static void AddTaxId(SortedSet<string> ids, string? value)
    {
        if (FiscalIdentity.TryTaxId(value, out var taxId))
        {
            ids.Add(taxId);
        }
    }

    private static long Add(long total, long amount)
    {
        try
        {
            return checked(total + amount);
        }
        catch (OverflowException)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "El importe acumulado no es válido.");
        }
    }

    private enum DocumentKind
    {
        Absent,
        Fiscal,
        Fictional,
        Contradictory
    }

    private readonly record struct Assessment(
        CommercialClassification Classification,
        long PurchasedCents,
        long InvoicedCents,
        long CollectedCents,
        long PendingInvoiceCents,
        DateTimeOffset? LastPurchaseAt)
    {
        public static Assessment Live(long purchased, long invoiced, long collected, long pendingInvoice, DateTimeOffset? lastPurchaseAt) =>
            new(CommercialClassification.Live, purchased, invoiced, collected, pendingInvoice, lastPurchaseAt);

        public static Assessment Test() => new(CommercialClassification.Test, 0, 0, 0, 0, null);

        public static Assessment Unclassified() => new(CommercialClassification.Unclassified, 0, 0, 0, 0, null);

        public static Assessment Unresolved() => new(CommercialClassification.Unresolved, 0, 0, 0, 0, null);
    }
}

public static class CustomerIdentityRules
{
    public static string NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new ArgumentException("El correo electrónico no es válido.");
        }

        var text = email.Trim().ToLowerInvariant();
        var at = text.IndexOf('@');
        if (at <= 0 || at != text.LastIndexOf('@') || at == text.Length - 1 || text.Contains(' '))
        {
            throw new ArgumentException("El correo electrónico no es válido.");
        }

        foreach (var character in text)
        {
            if (char.IsControl(character))
            {
                throw new ArgumentException("El correo electrónico no es válido.");
            }
        }

        return text;
    }
}

public enum CommercialClassification
{
    Live,
    Test,
    Unclassified,
    Unresolved
}

public enum PaymentEvidenceMark
{
    Test,
    Live
}

public static class PaymentEnvironmentRules
{
    public const string StripeTestSessionPrefix = "cs_test_";
    public const string StripeLiveSessionPrefix = "cs_live_";
    public const string StripeTestIntentPrefix = "pi_test_";
    public const string StripeLiveIntentPrefix = "pi_live_";
    public const string PayPalSandboxHost = "www.sandbox.paypal.com";
    public const string PayPalLiveHost = "www.paypal.com";
    public const string RedsysTestHost = "sis-t.redsys.es";
    public const string RedsysLiveHost = "sis.redsys.es";

    public static PaymentEnvironmentReading Read(CommercialPaymentFacts payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (!Enum.IsDefined(payment.Provider) || !Enum.IsDefined(payment.Status))
        {
            throw new ArgumentException("El pago no es válido.");
        }

        if (payment.AmountCents < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(payment), "El importe del pago no es válido.");
        }

        var stripeFields = HasText(payment.StripeCheckoutSessionId) || HasText(payment.StripePaymentIntentId);
        if (payment.Provider != PaymentProvider.Stripe && stripeFields)
        {
            return PaymentEnvironmentReading.Contradiction;
        }

        if (payment.Provider == PaymentProvider.Stripe)
        {
            return Combine(
                Prefix(payment.StripeCheckoutSessionId, StripeTestSessionPrefix, StripeLiveSessionPrefix),
                Prefix(payment.StripePaymentIntentId, StripeTestIntentPrefix, StripeLiveIntentPrefix));
        }

        return new PaymentEnvironmentReading(UrlEvidence(payment.Provider, payment.CheckoutUrl), false);
    }

    private static PaymentEnvironmentReading Combine(PaymentEvidenceMark? left, PaymentEvidenceMark? right)
    {
        if (left is null)
        {
            return new PaymentEnvironmentReading(right, false);
        }

        if (right is null || left == right)
        {
            return new PaymentEnvironmentReading(left, false);
        }

        return PaymentEnvironmentReading.Contradiction;
    }

    private static PaymentEvidenceMark? Prefix(string? value, string testPrefix, string livePrefix)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (value.StartsWith(testPrefix, StringComparison.Ordinal))
        {
            return PaymentEvidenceMark.Test;
        }

        if (value.StartsWith(livePrefix, StringComparison.Ordinal))
        {
            return PaymentEvidenceMark.Live;
        }

        return null;
    }

    private static PaymentEvidenceMark? UrlEvidence(PaymentProvider provider, string? checkoutUrl)
    {
        if (string.IsNullOrWhiteSpace(checkoutUrl)
            || !Uri.TryCreate(checkoutUrl.Trim(), UriKind.Absolute, out var url)
            || url.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(url.UserInfo))
        {
            return null;
        }

        var host = url.Host;
        if (provider == PaymentProvider.PayPal)
        {
            if (IsHost(host, PayPalSandboxHost))
            {
                return PaymentEvidenceMark.Test;
            }

            if (IsHost(host, PayPalLiveHost))
            {
                return PaymentEvidenceMark.Live;
            }

            return null;
        }

        if (provider == PaymentProvider.Redsys)
        {
            if (IsHost(host, RedsysTestHost))
            {
                return PaymentEvidenceMark.Test;
            }

            if (IsHost(host, RedsysLiveHost))
            {
                return PaymentEvidenceMark.Live;
            }
        }

        return null;
    }

    private static bool IsHost(string host, string expected) =>
        string.Equals(host, expected, StringComparison.OrdinalIgnoreCase);

    private static bool HasText(string? value) => !string.IsNullOrWhiteSpace(value);
}

public readonly record struct PaymentEnvironmentReading(PaymentEvidenceMark? Evidence, bool Contradictory)
{
    public static PaymentEnvironmentReading Contradiction { get; } = new(null, true);
}

/// <summary>
/// El pendiente de cobro no tiene importe. La factura no guarda un pago ni un saldo,
/// el cobro persistido es el total del pedido y no existen cobros parciales.
/// Un pedido pagado sin factura no es deuda del cliente.
/// </summary>
public sealed record PendingCollection
{
    public const string UnavailableReason =
        "No disponible. No hay un cobro asociado a la factura ni un saldo pendiente. El pago guardado es el total del pedido y no hay cobros parciales. Un pedido pagado sin factura no es deuda del cliente.";

    private PendingCollection()
    {
    }

    public bool IsAvailable => false;

    public long? Cents => null;

    public string Reason => UnavailableReason;

    public static PendingCollection Unavailable { get; } = new();
}

public sealed record CustomerCommerceStatement(
    string NormalizedEmail,
    IReadOnlyList<string> TaxIds,
    bool TaxIdsConflict,
    int CommercialOrderCount,
    int ExcludedTestCount,
    int UnclassifiedCount,
    int UnresolvedCount,
    long PurchasedCents,
    long InvoicedCents,
    long CollectedCents,
    long PendingInvoiceCents,
    PendingCollection PendingCollection,
    DateTimeOffset? LastPurchaseAt);

public sealed record CustomerCommercePage<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record CommercialOrderFacts(
    string Email,
    string? CustomerTaxId,
    OrderStatus Status,
    long TotalCents,
    DateTimeOffset? PaidAt,
    CommercialInvoiceFacts? Invoice,
    IReadOnlyList<CommercialPaymentFacts> Payments)
{
    public IReadOnlyList<CommercialPaymentFacts> Payments { get; init; } = Payments ?? throw new ArgumentNullException(nameof(Payments));
}

public sealed record CommercialInvoiceFacts(
    bool Fictional,
    FiscalDocumentForm Form,
    long TotalCents,
    string? BuyerTaxId);

public sealed record CommercialPaymentFacts(
    PaymentStatus Status,
    long AmountCents,
    PaymentProvider Provider,
    string? StripeCheckoutSessionId,
    string? StripePaymentIntentId,
    string? CheckoutUrl);
