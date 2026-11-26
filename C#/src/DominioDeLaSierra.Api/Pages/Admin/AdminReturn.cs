namespace DominioDeLaSierra.Api.Pages.Admin;

public static class AdminReturn
{
    public static string List(string listPath, string? candidate)
    {
        if (!IsList(listPath, candidate))
        {
            return listPath;
        }

        return WithoutPageHandler(listPath, candidate!.Trim());
    }

    public static string Detail(string detailPath, string listPath, string? queryString)
    {
        var list = listPath;
        if (!string.IsNullOrEmpty(queryString) && queryString != "?")
        {
            var suffix = queryString.StartsWith('?') ? queryString : "?" + queryString;
            var candidate = WithoutPageHandler(listPath, listPath + suffix);
            if (IsList(listPath, candidate))
            {
                list = candidate;
            }
        }

        return detailPath + "?return=" + Uri.EscapeDataString(list);
    }

    private static bool IsList(string listPath, string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate) || string.IsNullOrWhiteSpace(listPath))
        {
            return false;
        }

        var value = candidate.Trim();
        if (value.Length > 400
            || value.Contains('\\')
            || value.Contains("://", StringComparison.Ordinal)
            || value.Contains('@')
            || value.Contains('\r')
            || value.Contains('\n')
            || value.Contains('\0')
            || value.StartsWith("//", StringComparison.Ordinal)
            || value.StartsWith("/\\", StringComparison.Ordinal))
        {
            return false;
        }

        var path = value;
        var query = value.IndexOf('?');
        if (query >= 0)
        {
            path = value[..query];
        }

        if (path.Contains('%') || path.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        return path.Equals(listPath, StringComparison.OrdinalIgnoreCase);
    }

    private static string WithoutPageHandler(string listPath, string value)
    {
        var query = value.IndexOf('?');
        if (query < 0 || query == value.Length - 1)
        {
            return listPath;
        }

        var kept = new List<string>();
        foreach (var part in value[(query + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            var name = separator >= 0 ? part[..separator] : part;
            if (name.Equals("handler", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            kept.Add(part);
        }

        return kept.Count == 0 ? listPath : listPath + "?" + string.Join("&", kept);
    }
}
