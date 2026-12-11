namespace ModHub.Web.Auth;

public static class ReturnUrl
{
    private static readonly string[] PrivateRoots = ["dashboard", "me", "admin", "auth", "culture", "error"];

    public static string Normalize(string? url, string fallback = "/") =>
        AuthEndpoints.IsLocalUrl(url) ? url! : fallback;

    public static bool IsPrivate(string? url)
    {
        if (!AuthEndpoints.IsLocalUrl(url))
        {
            return true;
        }

        var path = url!.Split('?', '#')[0].Trim('/');
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return false;
        }

        return PrivateRoots.Contains(segments[0], StringComparer.OrdinalIgnoreCase)
            || (segments[0].Equals("mods", StringComparison.OrdinalIgnoreCase)
                && segments.Length > 2
                && segments[^1].Equals("edit", StringComparison.OrdinalIgnoreCase));
    }

    public static string ForLogout(string? url) =>
        IsPrivate(url) ? "/" : url!;

    public static string FromRelative(string baseRelativePath)
    {
        var cut = baseRelativePath.IndexOf('#');
        var trimmed = cut >= 0 ? baseRelativePath[..cut] : baseRelativePath;
        return Normalize("/" + trimmed);
    }
}
