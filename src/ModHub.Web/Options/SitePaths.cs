using Microsoft.Extensions.Options;

namespace ModHub.Web.Options;

public sealed class SitePaths
{
    public SitePaths(IOptions<SiteOptions> options, IHostEnvironment environment)
    {
        var configured = options.Value.DataDirectory;
        DataDirectory = Path.GetFullPath(string.IsNullOrWhiteSpace(configured)
            ? (environment.IsDevelopment() ? "./.data" : "/data")
            : configured);
        ThemeDirectory = Path.GetFullPath(string.IsNullOrWhiteSpace(options.Value.ThemeDirectory)
            ? Path.Combine(DataDirectory, "theme")
            : options.Value.ThemeDirectory);
    }

    public string DataDirectory { get; }
    public string ThemeDirectory { get; }
    public string DatabasePath => Path.Combine(DataDirectory, "modhub.db");
    public string MediaDirectory => Path.Combine(DataDirectory, "media");
    public string KeysDirectory => Path.Combine(DataDirectory, "keys");
}
