using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using ModHub.Web.Api;
using ModHub.Web.Auth;
using ModHub.Web.Community;
using ModHub.Web.Components;
using ModHub.Web.Content;
using ModHub.Web.Data;
using ModHub.Web.GitHub;
using ModHub.Web.Localization;
using ModHub.Web.Markdown;
using ModHub.Web.Media;
using ModHub.Web.Meta;
using ModHub.Web.Options;
using ModHub.Web.Permissions;
using ModHub.Web.Sync;
using ModHub.Web.Theme;
using BlazorBlueprint.Components;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<SiteOptions>(builder.Configuration.GetSection(SiteOptions.SectionName));
builder.Services.Configure<GitHubOptions>(builder.Configuration.GetSection(GitHubOptions.SectionName));
var gitHubOptions = builder.Configuration.GetSection(GitHubOptions.SectionName).Get<GitHubOptions>() ?? new GitHubOptions();

builder.Services.AddSingleton<SitePaths>();
builder.Services.AddSingleton<SiteTheme>();
builder.Services.AddCultureSupport();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMemoryCache();

builder.Services.AddDbContextFactory<ModHubDbContext>((sp, options) =>
    options.UseSqlite($"Data Source={sp.GetRequiredService<SitePaths>().DatabasePath};Default Timeout=30"));

builder.Services.AddDataProtection()
    .SetApplicationName("constance-mod-hub")
    .PersistKeysToFileSystem(new DirectoryInfo(new SitePaths(
        Options.Create(builder.Configuration.GetSection(SiteOptions.SectionName).Get<SiteOptions>() ?? new SiteOptions()),
        builder.Environment).KeysDirectory));

var siteOptions = builder.Configuration.GetSection(SiteOptions.SectionName).Get<SiteOptions>() ?? new SiteOptions();
builder.Services.AddModHubAuthentication(gitHubOptions, secureCookies: !builder.Environment.IsDevelopment());
builder.Services.AddSingleton<IAdminPolicy, AdminPolicy>();

builder.Services.AddHttpClient<IGitHubApi, GitHubApi>(client =>
{
    client.BaseAddress = new Uri("https://api.github.com/");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("constance-mod-hub");
    client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
});
builder.Services.AddHttpClient<IDatabaseSource, HttpDatabaseSource>(client =>
{
    client.DefaultRequestHeaders.UserAgent.ParseAdd("constance-mod-hub");
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddSingleton<IUserStore, UserStore>();
builder.Services.AddSingleton<IParticipationGuard, ParticipationGuard>();
builder.Services.AddSingleton<IActionLimiter, ActionLimiter>();
builder.Services.AddSingleton<IModPermissionService, ModPermissionService>();
builder.Services.AddSingleton<IMarkdownRenderer, MarkdownRenderer>();
builder.Services.AddSingleton<IImageStore, ImageStore>();
builder.Services.AddSingleton<IMetaIndexService, MetaIndexService>();
builder.Services.AddSingleton<IDatabaseSyncService, DatabaseSyncService>();
builder.Services.AddSingleton<IModPageService, ModPageService>();
builder.Services.AddSingleton<IMediaService, MediaService>();
builder.Services.AddSingleton<ICommentService, CommentService>();
builder.Services.AddSingleton<IRatingService, RatingService>();
builder.Services.AddSingleton<IReportService, ReportService>();
builder.Services.AddSingleton<IAdminService, AdminService>();
builder.Services.AddSingleton<IActivityService, ActivityService>();
builder.Services.AddScoped<ICurrentUserAccessor, CurrentUserAccessor>();
builder.Services.AddHostedService<DatabaseSyncWorker>();

builder.Services.AddHealthChecks();
builder.Services.AddCors(options => options.AddPolicy(ApiEndpoints.PublicReadPolicy, policy =>
    policy.AllowAnyOrigin().WithMethods("GET")));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("write", http => RateLimitPartition.GetSlidingWindowLimiter(PartitionKey(http), _ => new SlidingWindowRateLimiterOptions
    {
        PermitLimit = 10,
        Window = TimeSpan.FromMinutes(1),
        SegmentsPerWindow = 6,
    }));
    options.AddPolicy("upload", http => RateLimitPartition.GetSlidingWindowLimiter(PartitionKey(http), _ => new SlidingWindowRateLimiterOptions
    {
        PermitLimit = 30,
        Window = TimeSpan.FromHours(1),
        SegmentsPerWindow = 6,
    }));
});
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    if (siteOptions.TrustedProxies.Length > 0)
    {
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        foreach (var entry in siteOptions.TrustedProxies)
        {
            if (entry.Contains('/'))
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(entry));
            }
            else
            {
                options.KnownProxies.Add(System.Net.IPAddress.Parse(entry));
            }
        }
    }
});

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.MimeTypes = ["font/ttf", "font/otf", "application/x-font-ttf"];
});
builder.Services.AddBlazorBlueprintComponents();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddHubOptions(options => options.MaximumReceiveMessageSize = 256 * 1024);

var app = builder.Build();

var paths = app.Services.GetRequiredService<SitePaths>();
Directory.CreateDirectory(paths.DataDirectory);
Directory.CreateDirectory(paths.KeysDirectory);
Directory.CreateDirectory(paths.MediaDirectory);
using (var scope = app.Services.CreateScope())
{
    await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<ModHubDbContext>>().CreateDbContextAsync();
    await db.Database.MigrateAsync();
    await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
    await scope.ServiceProvider.GetRequiredService<IAdminPolicy>().ReconcileAsync();
}

var startupLog = app.Services.GetRequiredService<ILogger<Program>>();
var site = app.Services.GetRequiredService<IOptions<SiteOptions>>().Value;
if (!app.Environment.IsDevelopment()
    && (!Uri.TryCreate(site.BaseUrl, UriKind.Absolute, out var baseUri) || baseUri.IsLoopback))
{
    startupLog.LogError("Site:BaseUrl is '{BaseUrl}', which is not a public URL; meta.json would publish unusable links.", site.BaseUrl);
}

if (site.Admins.Length > 0 && site.AdminIds.Length == 0)
{
    startupLog.LogWarning("Admins are configured by login only (Site:Admins). Configure Site:AdminIds with numeric GitHub ids instead.");
}

app.UseForwardedHeaders();
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["X-Frame-Options"] = "DENY";
    headers["Content-Security-Policy"] = "frame-ancestors 'none'";
    context.Response.OnStarting(() =>
    {
        if (context.Response.StatusCode == StatusCodes.Status404NotFound)
        {
            context.Response.Headers.CacheControl = "no-store";
        }
        return Task.CompletedTask;
    });
    await next();
});
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error", createScopeForErrors: true);
}

app.UseResponseCompression();
app.UseStaticFiles();
app.UseWhen(
    http => !http.Request.Path.StartsWithSegments("/api") && !http.Request.Path.StartsWithSegments("/media") && !http.Request.Path.StartsWithSegments("/theme"),
    branch => branch.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true));
app.UseRequestLocalization();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapAuthEndpoints();
app.MapDevLogin();
app.MapThemeEndpoints();
app.MapCultureEndpoint();
app.MapApiEndpoints();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();

static string PartitionKey(HttpContext http) =>
    http.User.Identity?.IsAuthenticated == true
        ? "u:" + http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
        : "ip:" + http.Connection.RemoteIpAddress;

public partial class Program;
