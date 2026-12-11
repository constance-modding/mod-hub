using System.Globalization;

namespace ModHub.Web.Ui;

public static class Formatting
{
    public static string Compact(long value) => value switch
    {
        >= 1_000_000 => (value / 1_000_000d).ToString("0.#", CultureInfo.CurrentCulture) + "M",
        >= 1_000 => (value / 1_000d).ToString("0.#", CultureInfo.CurrentCulture) + "k",
        _ => value.ToString(CultureInfo.CurrentCulture),
    };

    public static string Size(long bytes) => bytes switch
    {
        >= 1_048_576 => (bytes / 1_048_576d).ToString("0.0", CultureInfo.CurrentCulture) + " MB",
        >= 1_024 => (bytes / 1_024d).ToString("0", CultureInfo.CurrentCulture) + " KB",
        _ => bytes.ToString(CultureInfo.CurrentCulture) + " B",
    };

    public static string Date(DateTimeOffset value) => value.ToString("d", CultureInfo.CurrentCulture);

    public static string DateTime(DateTimeOffset value) => value.ToString("g", CultureInfo.CurrentCulture);

    public static string Rating(double average) => average.ToString("0.0", CultureInfo.CurrentCulture);

    public static string? GitHubUrl(string repo) =>
        repo.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? repo : "https://github.com/" + repo.Trim('/');
}
