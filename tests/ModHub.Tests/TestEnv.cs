using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using ModDb.Models;
using ModHub.Web.Auth;
using ModHub.Web.Common;
using ModHub.Web.Community;
using ModHub.Web.Content;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;
using ModHub.Web.GitHub;
using ModHub.Web.Markdown;
using ModHub.Web.Media;
using ModHub.Web.Meta;
using ModHub.Web.Options;
using ModHub.Web.Permissions;

namespace ModHub.Tests;

public sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;
}

public sealed class FakeGitHubApi : IGitHubApi
{
    public Dictionary<string, GitHubRepoInfo> Repos { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int RepoCalls { get; private set; }
    public bool Unavailable { get; set; }

    public Task<GitHubUserInfo?> GetUserAsync(string token, CancellationToken ct = default) => Task.FromResult<GitHubUserInfo?>(null);

    public Task<GitHubRepoInfo?> GetRepoAsync(string token, string ownerRepo, CancellationToken ct = default)
    {
        RepoCalls++;
        if (Unavailable)
        {
            throw new GitHubUnavailableException("down");
        }

        return Task.FromResult(Repos.GetValueOrDefault(ownerRepo));
    }

    public Task<IReadOnlyList<GitHubRepoInfo>> ListUserReposAsync(string token, CancellationToken ct = default) =>
        Unavailable
            ? throw new GitHubUnavailableException("down")
            : Task.FromResult<IReadOnlyList<GitHubRepoInfo>>(Repos.Values.ToList());
}

public sealed class TestEnv : IDisposable, IDbContextFactory<ModHubDbContext>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly string _dataDirectory = Path.Combine(Path.GetTempPath(), "modhub-tests-" + Guid.NewGuid().ToString("N"));
    private int _nextGitHubId = 1000;

    public TestEnv()
    {
        _connection.Open();
        using (var db = CreateDbContext())
        {
            db.Database.EnsureCreated();
        }

        Site = new SiteOptions { BaseUrl = "https://hub.example.com/", DataDirectory = _dataDirectory, MinAccountAgeDays = 7 };
        var options = Microsoft.Extensions.Options.Options.Create(Site);
        Paths = new SitePaths(options, new FakeEnvironment());
        Time = new MutableTimeProvider(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
        Meta = new MetaIndexService(this, options, Time);
        Permissions = new ModPermissionService(this, GitHub, new MemoryCache(new MemoryCacheOptions()));
        Guard = new ParticipationGuard(options, Time);
        Limiter = new ActionLimiter(Time);
        Store = new ImageStore(Paths);
        Markdown = new MarkdownRenderer();
        Pages = new ModPageService(this, Permissions, Meta, Time);
        Media = new MediaService(this, Store, Permissions, Limiter, Meta, Time);
        Comments = new CommentService(this, Guard, Permissions, Limiter, Markdown, Meta, Time);
        Ratings = new RatingService(this, Guard, Permissions, Limiter, Meta, Time);
    }

    public SiteOptions Site { get; }
    public SitePaths Paths { get; }
    public MutableTimeProvider Time { get; }
    public FakeGitHubApi GitHub { get; } = new();
    public MetaIndexService Meta { get; }
    public ModPermissionService Permissions { get; }
    public ParticipationGuard Guard { get; }
    public ActionLimiter Limiter { get; }
    public ImageStore Store { get; }
    public MarkdownRenderer Markdown { get; }
    public ModPageService Pages { get; }
    public MediaService Media { get; }
    public CommentService Comments { get; }
    public RatingService Ratings { get; }

    public ModHubDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<ModHubDbContext>().UseSqlite(_connection).Options);

    public ActingUser AddUser(string login, int accountAgeDays = 400, bool admin = false, bool banned = false, string? token = "token")
    {
        using var db = CreateDbContext();
        var ghId = _nextGitHubId++;
        var user = new User
        {
            GitHubId = ghId,
            Login = login,
            GitHubCreatedAt = Time.Now.AddDays(-accountAgeDays),
            IsAdmin = admin,
            IsBanned = banned,
            CreatedAt = Time.Now,
            LastSeenAt = Time.Now,
        };
        db.Users.Add(user);
        db.SaveChanges();
        return new ActingUser(user.Id, ghId, login, admin, token);
    }

    public void AddMod(string id, string repo, string name = "Mod")
    {
        using var db = CreateDbContext();
        var mod = new DatabaseMod { Id = id, Name = name, Author = "author", Repo = repo };
        db.Snapshots.Add(new ModSnapshot
        {
            Id = id,
            Repo = repo,
            Name = name,
            Author = "author",
            DatabaseModJson = ModDbJson.SerializeDatabaseMod(mod),
            SyncedAt = Time.Now,
        });
        db.SaveChanges();
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_dataDirectory))
        {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }

    private sealed class FakeEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "tests";
        public string ContentRootPath { get; set; } = ".";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
