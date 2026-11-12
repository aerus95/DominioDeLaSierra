using System.Data;
using System.Data.Common;
using DominioDeLaSierra.Application.Admin;
using DominioDeLaSierra.Domain;
using DominioDeLaSierra.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DominioDeLaSierra.Infrastructure.Admin;

public sealed class AdminCustomerService(ApplicationDbContext dbContext) : IAdminCustomers
{
    public async Task<AdminCustomerListPage> ListAsync(AdminCustomerListQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        EnsureQuery(query);
        var totals = await ReadTotalsAsync(query, cancellationToken);
        if (totals.CustomerCount == 0)
        {
            return new AdminCustomerListPage([], 1, query.PageSize, 0, totals);
        }

        var pageCount = ((totals.CustomerCount - 1) / query.PageSize) + 1;
        var page = Math.Min(query.Page, pageCount);
        var rows = await ReadGroupsAsync(query, email: null, (page - 1) * query.PageSize, query.PageSize, cancellationToken);
        return new AdminCustomerListPage(
            rows.Select(ToListItem).ToArray(),
            page,
            query.PageSize,
            totals.CustomerCount,
            totals);
    }

    public async Task<bool> ContainsInvoiceAsync(string routeKey, Guid orderId, CancellationToken cancellationToken = default)
    {
        if (orderId == Guid.Empty)
        {
            return false;
        }

        var email = await ResolveEmailAsync(routeKey, cancellationToken);
        if (email is null)
        {
            return false;
        }

        var count = await ScalarAsync(
            WithScored + """
                SELECT (COUNT(*))::int
                FROM scored AS s
                WHERE s.normalized_email = @email
                  AND s."Id" = @orderId
                  AND s.invoice_id IS NOT NULL
                """,
            command =>
            {
                Add(command, "email", email, DbType.String);
                Add(command, "orderId", orderId, DbType.Guid);
            },
            cancellationToken);
        return count == 1;
    }

    public async Task<AdminCustomerDetail?> GetAsync(string routeKey, CancellationToken cancellationToken = default)
    {
        var email = await ResolveEmailAsync(routeKey, cancellationToken);
        if (email is null)
        {
            return null;
        }

        var query = AdminCustomerListQuery.Create(null, false, false, AdminCustomerSort.Name, false, 1, 1);
        var row = await ReadGroupsAsync(query, email, 0, 1, cancellationToken);
        var customer = row.SingleOrDefault();
        if (customer is null)
        {
            return null;
        }

        return new AdminCustomerDetail(CustomerRouteKey.For(customer.NormalizedEmail), Contact(customer), Metrics(customer));
    }

    public Task<AdminCustomerOrderPage?> ListOrdersAsync(
        string routeKey,
        int page,
        CommercialClassification? classification = null,
        CancellationToken cancellationToken = default)
    {
        return ReadHistoryAsync(
            routeKey,
            page,
            classification,
            CountOrdersSql,
            ReadOrdersSql,
            ReadOrder,
            static (items, resolvedPage, total) => new AdminCustomerOrderPage(items, resolvedPage, CustomerCommerceRules.DefaultPageSize, total),
            cancellationToken);
    }

    public Task<AdminCustomerInvoicePage?> ListInvoicesAsync(
        string routeKey,
        int page,
        CommercialClassification? classification = null,
        CancellationToken cancellationToken = default)
    {
        return ReadHistoryAsync(
            routeKey,
            page,
            classification,
            CountInvoicesSql,
            ReadInvoicesSql,
            ReadInvoice,
            static (items, resolvedPage, total) => new AdminCustomerInvoicePage(items, resolvedPage, CustomerCommerceRules.DefaultPageSize, total),
            cancellationToken);
    }

    private async Task<TPage?> ReadHistoryAsync<TItem, TPage>(
        string routeKey,
        int page,
        CommercialClassification? classification,
        string countSql,
        string pageSql,
        Func<DbDataReader, TItem> map,
        Func<IReadOnlyList<TItem>, int, int, TPage> pageOf,
        CancellationToken cancellationToken)
        where TPage : class
    {
        if (classification is { } requested && !Enum.IsDefined(requested))
        {
            throw new ArgumentException("La clasificación no es válida.");
        }

        var email = await ResolveEmailAsync(routeKey, cancellationToken);
        if (email is null)
        {
            return null;
        }

        var requestedPage = page < 1 ? 1 : Math.Min(page, AdminCustomerListQuery.MaxPage);
        var total = await ScalarAsync(
            countSql,
            command => BindHistory(command, email, classification),
            cancellationToken);
        if (total == 0)
        {
            return pageOf([], 1, 0);
        }

        var size = CustomerCommerceRules.DefaultPageSize;
        var pageCount = ((total - 1) / size) + 1;
        var resolvedPage = Math.Min(requestedPage, pageCount);
        var rows = await QueryAsync(
            pageSql,
            command =>
            {
                BindHistory(command, email, classification);
                Add(command, "take", size, DbType.Int32);
                Add(command, "skip", (resolvedPage - 1) * size, DbType.Int32);
            },
            map,
            cancellationToken);
        return pageOf(rows, resolvedPage, total);
    }

    private async Task<string?> ResolveEmailAsync(string? routeKey, CancellationToken cancellationToken)
    {
        if (!CustomerRouteKey.TryRead(routeKey, out var key))
        {
            return null;
        }

        var emails = await QueryAsync(
            """SELECT DISTINCT lower(btrim("Email")) AS email FROM "Orders" """,
            static _ => { },
            static reader => reader.GetString(0),
            cancellationToken);
        foreach (var email in emails)
        {
            try
            {
                if (string.Equals(CustomerRouteKey.For(email), key, StringComparison.Ordinal))
                {
                    return email;
                }
            }
            catch (ArgumentException)
            {
                continue;
            }
        }

        return null;
    }

    private async Task<AdminCustomerListTotals> ReadTotalsAsync(AdminCustomerListQuery query, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(
            VisibleSql + """
                SELECT
                    (COUNT(*))::bigint,
                    (COALESCE(SUM("CommercialOrderCount"), 0))::bigint,
                    (COALESCE(SUM("TestOrderCount"), 0))::bigint,
                    (COALESCE(SUM("UnclassifiedOrderCount"), 0))::bigint,
                    (COALESCE(SUM("UnresolvedOrderCount"), 0))::bigint,
                    (COALESCE(SUM("PendingInvoiceOrderCount"), 0))::bigint,
                    (COALESCE(SUM("PurchasedCents"), 0))::bigint,
                    (COALESCE(SUM("InvoicedCents"), 0))::bigint,
                    (COALESCE(SUM("CollectedCents"), 0))::bigint,
                    (COALESCE(SUM("PendingInvoiceCents"), 0))::bigint
                FROM visible
                """,
            command => BindGroup(command, query, email: null),
            ReadTotals,
            cancellationToken);
        return rows.Single();
    }

    private Task<List<CustomerGroupRow>> ReadGroupsAsync(
        AdminCustomerListQuery query,
        string? email,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        return QueryAsync(
            VisibleSql + $"""
                SELECT
                    "NormalizedEmail",
                    "DisplayName",
                    "DisplayEmail",
                    "Phone",
                    "AddressLine",
                    "PostalCode",
                    "City",
                    "Province",
                    "CountryCode",
                    "CommercialOrderCount",
                    "TestOrderCount",
                    "UnclassifiedOrderCount",
                    "UnresolvedOrderCount",
                    "PendingInvoiceOrderCount",
                    "PurchasedCents",
                    "InvoicedCents",
                    "CollectedCents",
                    "PendingInvoiceCents",
                    "LastPurchaseAt",
                    "CustomerTaxIds",
                    "BuyerTaxIds"
                FROM visible
                ORDER BY {OrderBy(query.Sort, query.Descending)}
                LIMIT @take OFFSET @skip
                """,
            command =>
            {
                BindGroup(command, query, email);
                Add(command, "take", take, DbType.Int32);
                Add(command, "skip", skip, DbType.Int32);
            },
            ReadGroup,
            cancellationToken);
    }

    private static void BindGroup(DbCommand command, AdminCustomerListQuery query, string? email)
    {
        Add(command, "applySearch", query.Search is not null, DbType.Boolean);
        Add(command, "pattern", query.Search is null ? "%" : ContainsPattern(query.Search), DbType.String);
        Add(command, "email", email, DbType.String);
        Add(command, "commercial", query.CommercialActivity, DbType.Boolean);
        Add(command, "pending", query.PendingInvoice, DbType.Boolean);
    }

    private static void BindHistory(DbCommand command, string email, CommercialClassification? classification)
    {
        Add(command, "email", email, DbType.String);
        Add(command, "class", classification?.ToString(), DbType.String);
    }

    private async Task<int> ScalarAsync(string sql, Action<DbCommand> bind, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(sql, bind, static reader => reader.GetInt32(0), cancellationToken);
        return rows.Single();
    }

    private async Task<List<T>> QueryAsync<T>(
        string sql,
        Action<DbCommand> bind,
        Func<DbDataReader, T> map,
        CancellationToken cancellationToken)
    {
        var connection = dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        bind(command);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<T>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    private static AdminCustomerListTotals ReadTotals(DbDataReader reader)
    {
        return new AdminCustomerListTotals(
            ReadBoundedInt(reader, 0),
            ReadBoundedInt(reader, 1),
            ReadBoundedInt(reader, 2),
            ReadBoundedInt(reader, 3),
            ReadBoundedInt(reader, 4),
            ReadBoundedInt(reader, 5),
            reader.GetInt64(6),
            reader.GetInt64(7),
            reader.GetInt64(8),
            reader.GetInt64(9));
    }

    private static int ReadBoundedInt(DbDataReader reader, int ordinal)
    {
        var value = reader.GetInt64(ordinal);
        if (value is < 0 or > int.MaxValue)
        {
            throw new OverflowException("El total de clientes no cabe en el listado.");
        }

        return (int)value;
    }

    private static CustomerGroupRow ReadGroup(DbDataReader reader)
    {
        return new CustomerGroupRow(
            reader.GetString(reader.GetOrdinal("NormalizedEmail")),
            reader.GetString(reader.GetOrdinal("DisplayName")),
            reader.GetString(reader.GetOrdinal("DisplayEmail")),
            reader.GetString(reader.GetOrdinal("Phone")),
            reader.GetString(reader.GetOrdinal("AddressLine")),
            reader.GetString(reader.GetOrdinal("PostalCode")),
            reader.GetString(reader.GetOrdinal("City")),
            reader.GetString(reader.GetOrdinal("Province")),
            reader.GetString(reader.GetOrdinal("CountryCode")),
            reader.GetInt32(reader.GetOrdinal("CommercialOrderCount")),
            reader.GetInt32(reader.GetOrdinal("TestOrderCount")),
            reader.GetInt32(reader.GetOrdinal("UnclassifiedOrderCount")),
            reader.GetInt32(reader.GetOrdinal("UnresolvedOrderCount")),
            reader.GetInt32(reader.GetOrdinal("PendingInvoiceOrderCount")),
            reader.GetInt64(reader.GetOrdinal("PurchasedCents")),
            reader.GetInt64(reader.GetOrdinal("InvoicedCents")),
            reader.GetInt64(reader.GetOrdinal("CollectedCents")),
            reader.GetInt64(reader.GetOrdinal("PendingInvoiceCents")),
            ReadTime(reader, "LastPurchaseAt"),
            ReadOptional(reader, "CustomerTaxIds"),
            ReadOptional(reader, "BuyerTaxIds"));
    }

    private static AdminCustomerOrderItem ReadOrder(DbDataReader reader)
    {
        return new AdminCustomerOrderItem(
            reader.GetGuid(reader.GetOrdinal("OrderId")),
            reader.GetString(reader.GetOrdinal("Number")),
            ReadTime(reader, "CreatedAt") ?? throw new InvalidOperationException("La fecha del pedido no es válida."),
            ReadTime(reader, "PaidAt"),
            ParseEnum<OrderStatus>(reader.GetString(reader.GetOrdinal("Status"))),
            reader.GetInt64(reader.GetOrdinal("TotalCents")),
            ParseEnum<CommercialClassification>(reader.GetString(reader.GetOrdinal("Classification"))),
            ReadOptional(reader, "InvoiceNumber"),
            ReadOptionalBool(reader, "InvoiceFictional"));
    }

    private static AdminCustomerInvoiceItem ReadInvoice(DbDataReader reader)
    {
        return new AdminCustomerInvoiceItem(
            reader.GetString(reader.GetOrdinal("FullNumber")),
            ReadTime(reader, "IssuedAt") ?? throw new InvalidOperationException("La fecha de la factura no es válida."),
            reader.GetBoolean(reader.GetOrdinal("Fictional")),
            ParseEnum<FiscalDocumentForm>(reader.GetString(reader.GetOrdinal("FiscalForm"))),
            reader.GetInt64(reader.GetOrdinal("TotalCents")),
            reader.GetGuid(reader.GetOrdinal("OrderId")),
            reader.GetString(reader.GetOrdinal("OrderNumber")),
            ParseEnum<CommercialClassification>(reader.GetString(reader.GetOrdinal("Classification"))));
    }

    private static AdminCustomerListItem ToListItem(CustomerGroupRow row)
    {
        return new AdminCustomerListItem(CustomerRouteKey.For(row.NormalizedEmail), row.DisplayName, row.DisplayEmail, Metrics(row));
    }

    private static AdminCustomerContact Contact(CustomerGroupRow row)
    {
        return new AdminCustomerContact(
            row.DisplayName,
            row.DisplayEmail,
            row.Phone,
            row.AddressLine,
            row.PostalCode,
            row.City,
            row.Province,
            row.CountryCode);
    }

    private static AdminCustomerMetrics Metrics(CustomerGroupRow row)
    {
        var taxIds = TaxIds(row.CustomerTaxIds, row.BuyerTaxIds);
        return new AdminCustomerMetrics(
            row.CommercialOrderCount,
            row.TestOrderCount,
            row.UnclassifiedOrderCount,
            row.UnresolvedOrderCount,
            row.PendingInvoiceOrderCount,
            row.PurchasedCents,
            row.InvoicedCents,
            row.CollectedCents,
            row.PendingInvoiceCents,
            PendingCollection.Unavailable,
            row.LastPurchaseAt,
            taxIds.Count > 1,
            taxIds);
    }

    private static IReadOnlyList<string> TaxIds(string? customerTaxes, string? buyerTaxes)
    {
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        AddTaxLines(ids, customerTaxes);
        AddTaxLines(ids, buyerTaxes);
        return ids.ToArray();
    }

    private static void AddTaxLines(SortedSet<string> ids, string? packed)
    {
        if (string.IsNullOrEmpty(packed))
        {
            return;
        }

        foreach (var line in packed.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            ids.Add(line);
        }
    }

    private static void EnsureQuery(AdminCustomerListQuery query)
    {
        if (!Enum.IsDefined(query.Sort))
        {
            throw new ArgumentException("El orden no es válido.");
        }

        if (query.Page < 1 || query.Page > AdminCustomerListQuery.MaxPage)
        {
            throw new ArgumentOutOfRangeException(nameof(query), "La página no es válida.");
        }

        if (query.PageSize < 1 || query.PageSize > AdminCustomerListQuery.MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(query), "El tamaño de página no es válido.");
        }
    }

    private static string OrderBy(AdminCustomerSort sort, bool descending)
    {
        return sort switch
        {
            AdminCustomerSort.Name when descending => "\"DisplayName\" DESC, \"NormalizedEmail\" ASC",
            AdminCustomerSort.Name => "\"DisplayName\" ASC, \"NormalizedEmail\" ASC",
            AdminCustomerSort.PurchasedAmount when descending => "\"PurchasedCents\" DESC, \"NormalizedEmail\" ASC",
            AdminCustomerSort.PurchasedAmount => "\"PurchasedCents\" ASC, \"NormalizedEmail\" ASC",
            AdminCustomerSort.LastPurchase when descending => "\"LastPurchaseAt\" DESC NULLS LAST, \"NormalizedEmail\" ASC",
            AdminCustomerSort.LastPurchase => "\"LastPurchaseAt\" ASC NULLS FIRST, \"NormalizedEmail\" ASC",
            _ => throw new ArgumentException("El orden no es válido.")
        };
    }

    private static void Add(DbCommand command, string name, object? value, DbType type)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }

    private static string ContainsPattern(string value)
    {
        return "%" + value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal) + "%";
    }

    private static string? ReadOptional(DbDataReader reader, string name)
    {
        var ordinal = reader.GetOrdinal(name);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private static bool? ReadOptionalBool(DbDataReader reader, string name)
    {
        var ordinal = reader.GetOrdinal(name);
        return reader.IsDBNull(ordinal) ? null : reader.GetBoolean(ordinal);
    }

    private static DateTimeOffset? ReadTime(DbDataReader reader, string name)
    {
        var ordinal = reader.GetOrdinal(name);
        if (reader.IsDBNull(ordinal))
        {
            return null;
        }

        var value = reader.GetValue(ordinal);
        return value switch
        {
            DateTimeOffset offset => offset,
            DateTime date when date.Kind == DateTimeKind.Utc => new DateTimeOffset(date),
            DateTime date => new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc)),
            _ => throw new InvalidOperationException("La fecha del cliente no es válida.")
        };
    }

    private static TEnum ParseEnum<TEnum>(string value)
        where TEnum : struct, Enum
    {
        if (!Enum.TryParse<TEnum>(value, out var parsed) || !Enum.IsDefined(parsed))
        {
            throw new InvalidOperationException("El dato comercial no es válido.");
        }

        return parsed;
    }

    private sealed record CustomerGroupRow(
        string NormalizedEmail,
        string DisplayName,
        string DisplayEmail,
        string Phone,
        string AddressLine,
        string PostalCode,
        string City,
        string Province,
        string CountryCode,
        int CommercialOrderCount,
        int TestOrderCount,
        int UnclassifiedOrderCount,
        int UnresolvedOrderCount,
        int PendingInvoiceOrderCount,
        long PurchasedCents,
        long InvoicedCents,
        long CollectedCents,
        long PendingInvoiceCents,
        DateTimeOffset? LastPurchaseAt,
        string? CustomerTaxIds,
        string? BuyerTaxIds);

    private static string GroupedSql => WithScored + """
        ,
        matched AS (
            SELECT DISTINCT s.normalized_email
            FROM scored AS s
            WHERE (@email IS NULL OR s.normalized_email = @email)
              AND (
                    @applySearch = FALSE
                    OR s."CustomerName" ILIKE @pattern ESCAPE '\'
                    OR s."Email" ILIKE @pattern ESCAPE '\'
                    OR COALESCE(s."CustomerTaxId", '') ILIKE @pattern ESCAPE '\'
                    OR COALESCE(s."BuyerTaxId", '') ILIKE @pattern ESCAPE '\'
                  )
        ),
        grouped AS (
            SELECT
                s.normalized_email AS "NormalizedEmail",
                (ARRAY_AGG(s."CustomerName" ORDER BY s."PaidAt" DESC NULLS LAST, s."CreatedAt" DESC, s."Id" DESC))[1] AS "DisplayName",
                (ARRAY_AGG(s."Email" ORDER BY s."PaidAt" DESC NULLS LAST, s."CreatedAt" DESC, s."Id" DESC))[1] AS "DisplayEmail",
                (ARRAY_AGG(s."Phone" ORDER BY s."PaidAt" DESC NULLS LAST, s."CreatedAt" DESC, s."Id" DESC))[1] AS "Phone",
                (ARRAY_AGG(s."AddressLine" ORDER BY s."PaidAt" DESC NULLS LAST, s."CreatedAt" DESC, s."Id" DESC))[1] AS "AddressLine",
                (ARRAY_AGG(s."PostalCode" ORDER BY s."PaidAt" DESC NULLS LAST, s."CreatedAt" DESC, s."Id" DESC))[1] AS "PostalCode",
                (ARRAY_AGG(s."City" ORDER BY s."PaidAt" DESC NULLS LAST, s."CreatedAt" DESC, s."Id" DESC))[1] AS "City",
                (ARRAY_AGG(s."Province" ORDER BY s."PaidAt" DESC NULLS LAST, s."CreatedAt" DESC, s."Id" DESC))[1] AS "Province",
                (ARRAY_AGG(s."CountryCode" ORDER BY s."PaidAt" DESC NULLS LAST, s."CreatedAt" DESC, s."Id" DESC))[1] AS "CountryCode",
                (COUNT(*) FILTER (WHERE s.class = 'Live'))::int AS "CommercialOrderCount",
                (COUNT(*) FILTER (WHERE s.class = 'Test'))::int AS "TestOrderCount",
                (COUNT(*) FILTER (WHERE s.class = 'Unclassified'))::int AS "UnclassifiedOrderCount",
                (COUNT(*) FILTER (WHERE s.class = 'Unresolved'))::int AS "UnresolvedOrderCount",
                (COALESCE(SUM(s.pending_invoice_order), 0))::int AS "PendingInvoiceOrderCount",
                (COALESCE(SUM(s.purchased_cents), 0))::bigint AS "PurchasedCents",
                (COALESCE(SUM(s.invoiced_cents), 0))::bigint AS "InvoicedCents",
                (COALESCE(SUM(s.collected_cents), 0))::bigint AS "CollectedCents",
                (COALESCE(SUM(s.pending_invoice_cents), 0))::bigint AS "PendingInvoiceCents",
                MAX(s.purchase_at) AS "LastPurchaseAt",
                string_agg(DISTINCT CASE WHEN upper(btrim(s."CustomerTaxId")) ~ '^[A-Z0-9-]{5,20}$' THEN upper(btrim(s."CustomerTaxId")) END, chr(10)) AS "CustomerTaxIds",
                string_agg(DISTINCT CASE WHEN s."BuyerTaxId" IS NOT NULL AND upper(btrim(s."BuyerTaxId")) ~ '^[A-Z0-9-]{5,20}$' THEN upper(btrim(s."BuyerTaxId")) END, chr(10)) AS "BuyerTaxIds"
            FROM scored AS s
            JOIN matched AS m ON m.normalized_email = s.normalized_email
            GROUP BY s.normalized_email
        )
        """;

    private static string VisibleSql => GroupedSql + """
        ,
        visible AS (
            SELECT *
            FROM grouped
            WHERE (@commercial = FALSE OR "CommercialOrderCount" > 0)
              AND (@pending = FALSE OR "PendingInvoiceOrderCount" > 0)
        )
        """;

    private static string CountOrdersSql => WithScored + """
        SELECT (COUNT(*))::int
        FROM scored AS s
        WHERE s.normalized_email = @email
          AND (@class IS NULL OR s.class = @class)
        """;

    private static string ReadOrdersSql => WithScored + """
        SELECT
            s."Id" AS "OrderId",
            s."Number" AS "Number",
            s."CreatedAt" AS "CreatedAt",
            s."PaidAt" AS "PaidAt",
            s."Status" AS "Status",
            s."TotalCents" AS "TotalCents",
            s.class AS "Classification",
            s.invoice_number AS "InvoiceNumber",
            s.invoice_fictional AS "InvoiceFictional"
        FROM scored AS s
        WHERE s.normalized_email = @email
          AND (@class IS NULL OR s.class = @class)
        ORDER BY s."CreatedAt" DESC, s."Id" DESC
        LIMIT @take OFFSET @skip
        """;

    private static string CountInvoicesSql => WithScored + """
        SELECT (COUNT(*))::int
        FROM scored AS s
        WHERE s.normalized_email = @email
          AND s.invoice_id IS NOT NULL
          AND (@class IS NULL OR s.class = @class)
        """;

    private static string ReadInvoicesSql => WithScored + """
        SELECT
            s.invoice_number AS "FullNumber",
            s.invoice_issued_at AS "IssuedAt",
            s.invoice_fictional AS "Fictional",
            s.invoice_form AS "FiscalForm",
            s.invoice_total AS "TotalCents",
            s."Id" AS "OrderId",
            s."Number" AS "OrderNumber",
            s.class AS "Classification"
        FROM scored AS s
        WHERE s.normalized_email = @email
          AND s.invoice_id IS NOT NULL
          AND (@class IS NULL OR s.class = @class)
        ORDER BY s.invoice_issued_at DESC, s.invoice_id DESC
        LIMIT @take OFFSET @skip
        """;

    private static readonly string WithScored = $"""
        WITH payment_base AS (
            SELECT
                p."OrderId",
                p."Status",
                p."AmountCents",
                p."Provider",
                CASE
                    WHEN p."StripeCheckoutSessionId" IS NOT NULL
                         AND btrim(p."StripeCheckoutSessionId") <> ''
                         AND starts_with(p."StripeCheckoutSessionId", '{PaymentEnvironmentRules.StripeTestSessionPrefix}') THEN 'Test'
                    WHEN p."StripeCheckoutSessionId" IS NOT NULL
                         AND btrim(p."StripeCheckoutSessionId") <> ''
                         AND starts_with(p."StripeCheckoutSessionId", '{PaymentEnvironmentRules.StripeLiveSessionPrefix}') THEN 'Live'
                END AS session_mark,
                CASE
                    WHEN p."StripePaymentIntentId" IS NOT NULL
                         AND btrim(p."StripePaymentIntentId") <> ''
                         AND starts_with(p."StripePaymentIntentId", '{PaymentEnvironmentRules.StripeTestIntentPrefix}') THEN 'Test'
                    WHEN p."StripePaymentIntentId" IS NOT NULL
                         AND btrim(p."StripePaymentIntentId") <> ''
                         AND starts_with(p."StripePaymentIntentId", '{PaymentEnvironmentRules.StripeLiveIntentPrefix}') THEN 'Live'
                END AS intent_mark,
                (
                    (p."StripeCheckoutSessionId" IS NOT NULL AND btrim(p."StripeCheckoutSessionId") <> '')
                    OR (p."StripePaymentIntentId" IS NOT NULL AND btrim(p."StripePaymentIntentId") <> '')
                ) AS stripe_present,
                CASE
                    WHEN p."CheckoutUrl" ~ '^https://[^/@?#]+(:[0-9]+)?([/?#].*)?$'
                    THEN lower((regexp_match(p."CheckoutUrl", '^https://([^/:?#]+)'))[1])
                END AS host
            FROM "Payments" AS p
        ),
        payment_mark AS (
            SELECT
                b."OrderId",
                b."Status",
                b."AmountCents",
                CASE
                    WHEN b."Provider" <> 'Stripe' AND b.stripe_present THEN 'Bad'
                    WHEN b."Provider" = 'Stripe'
                         AND b.session_mark IS NOT NULL
                         AND b.intent_mark IS NOT NULL
                         AND b.session_mark <> b.intent_mark THEN 'Bad'
                    WHEN b."Provider" = 'Stripe' THEN COALESCE(b.session_mark, b.intent_mark)
                    WHEN b."Provider" = 'PayPal' AND b.host = '{PaymentEnvironmentRules.PayPalSandboxHost}' THEN 'Test'
                    WHEN b."Provider" = 'PayPal' AND b.host = '{PaymentEnvironmentRules.PayPalLiveHost}' THEN 'Live'
                    WHEN b."Provider" = 'Redsys' AND b.host = '{PaymentEnvironmentRules.RedsysTestHost}' THEN 'Test'
                    WHEN b."Provider" = 'Redsys' AND b.host = '{PaymentEnvironmentRules.RedsysLiveHost}' THEN 'Live'
                END AS mark
            FROM payment_base AS b
        ),
        payment_summary AS (
            SELECT
                m."OrderId",
                COUNT(*) FILTER (WHERE m."Status" IN ('Succeeded', 'Refunded')) AS settlement_count,
                (ARRAY_AGG(m."Status") FILTER (WHERE m."Status" IN ('Succeeded', 'Refunded')))[1] AS settlement_status,
                (ARRAY_AGG(m."AmountCents") FILTER (WHERE m."Status" IN ('Succeeded', 'Refunded')))[1] AS settlement_amount,
                (ARRAY_AGG(m.mark) FILTER (WHERE m."Status" IN ('Succeeded', 'Refunded')))[1] AS settlement_mark,
                COALESCE(BOOL_OR(m.mark = 'Bad'), FALSE) AS any_bad,
                COALESCE(BOOL_OR(m.mark = 'Test'), FALSE) AS any_test,
                COALESCE(BOOL_OR(m.mark = 'Live'), FALSE) AS any_live
            FROM payment_mark AS m
            GROUP BY m."OrderId"
        ),
        classified AS (
            SELECT
                lower(btrim(o."Email")) AS normalized_email,
                o."Id",
                o."Number",
                o."Email",
                o."CustomerName",
                o."Phone",
                o."AddressLine",
                o."PostalCode",
                o."City",
                o."Province",
                o."CountryCode",
                o."CustomerTaxId",
                o."Status",
                o."TotalCents",
                o."CreatedAt",
                o."PaidAt",
                i."Id" AS invoice_id,
                i."FullNumber" AS invoice_number,
                i."IssuedAt" AS invoice_issued_at,
                i."Fictional" AS invoice_fictional,
                i."FiscalForm" AS invoice_form,
                i."TotalCents" AS invoice_total,
                i."BuyerTaxId",
                CASE
                    WHEN i."Id" IS NULL THEN 'Absent'
                    WHEN i."TotalCents" < 0 THEN 'Bad'
                    WHEN i."Fictional" = TRUE AND i."FiscalForm" = 'NotApplicable' THEN 'Fictional'
                    WHEN i."Fictional" = FALSE AND i."FiscalForm" = 'Complete' THEN 'Fiscal'
                    ELSE 'Bad'
                END AS document,
                COALESCE(s.settlement_count, 0) AS settlement_count,
                s.settlement_status,
                s.settlement_amount,
                s.settlement_mark,
                COALESCE(s.any_bad, FALSE) AS any_bad,
                COALESCE(s.any_test, FALSE) AS any_test,
                COALESCE(s.any_live, FALSE) AS any_live
            FROM "Orders" AS o
            LEFT JOIN "Invoices" AS i ON i."OrderId" = o."Id"
            LEFT JOIN payment_summary AS s ON s."OrderId" = o."Id"
        ),
        assessed AS (
            SELECT
                c.*,
                CASE
                    WHEN c.settlement_count > 1 THEN 'Unresolved'
                    WHEN c.settlement_count = 1 AND c."Status" <> 'Paid' THEN 'Unresolved'
                    WHEN c.settlement_count = 0 AND c."Status" = 'Paid' THEN 'Unresolved'
                    WHEN c.settlement_count = 1 AND c.settlement_mark = 'Bad' THEN 'Unresolved'
                    WHEN c.settlement_count = 1 AND c.document = 'Bad' THEN 'Unresolved'
                    WHEN c.settlement_count = 1 AND c.document = 'Fictional' AND c.settlement_mark = 'Live' THEN 'Unresolved'
                    WHEN c.settlement_count = 1 AND c.document = 'Fiscal' AND c.settlement_mark = 'Test' THEN 'Unresolved'
                    WHEN c.settlement_count = 1 AND c.document = 'Fiscal' AND c.invoice_total <> c."TotalCents" THEN 'Unresolved'
                    WHEN c.settlement_count = 1 AND c.document = 'Fiscal' AND c.settlement_amount <> c.invoice_total THEN 'Unresolved'
                    WHEN c.settlement_count = 1 AND c.document = 'Fictional' THEN 'Test'
                    WHEN c.settlement_count = 1 AND c.settlement_amount <> c."TotalCents" THEN 'Unresolved'
                    WHEN c.settlement_count = 1 AND c.settlement_mark IS NULL THEN 'Unclassified'
                    WHEN c.settlement_count = 1 AND c.settlement_mark = 'Test' THEN 'Test'
                    WHEN c.settlement_count = 1 AND c.settlement_mark = 'Live' THEN 'Live'
                    WHEN c.document IN ('Bad', 'Fiscal') THEN 'Unresolved'
                    WHEN c.any_bad OR (c.any_test AND c.any_live) THEN 'Unresolved'
                    WHEN c.document = 'Fictional' AND c.any_live THEN 'Unresolved'
                    WHEN c.document = 'Fictional' THEN 'Test'
                    WHEN c.any_live THEN 'Live'
                    WHEN c.any_test THEN 'Test'
                    ELSE 'Unclassified'
                END AS class
            FROM classified AS c
        ),
        scored AS (
            SELECT
                a.*,
                CASE
                    WHEN a.class = 'Live' AND a.settlement_status = 'Succeeded' AND a.document IN ('Fiscal', 'Absent') THEN a."TotalCents"
                    ELSE 0
                END AS purchased_cents,
                CASE
                    WHEN a.class = 'Live' AND a.document = 'Fiscal' AND a.settlement_status IN ('Succeeded', 'Refunded') THEN a."TotalCents"
                    ELSE 0
                END AS invoiced_cents,
                CASE
                    WHEN a.class = 'Live' AND a.settlement_status = 'Succeeded' THEN a."TotalCents"
                    ELSE 0
                END AS collected_cents,
                CASE
                    WHEN a.class = 'Live' AND a.settlement_status = 'Succeeded' AND a.document = 'Absent' THEN a."TotalCents"
                    ELSE 0
                END AS pending_invoice_cents,
                CASE
                    WHEN a.class = 'Live' AND a.settlement_status = 'Succeeded' AND a.document = 'Absent' THEN 1
                    ELSE 0
                END AS pending_invoice_order,
                CASE
                    WHEN a.class = 'Live' AND a.settlement_status = 'Succeeded' THEN a."PaidAt"
                END AS purchase_at
            FROM assessed AS a
        )
        """;
}
