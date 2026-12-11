using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.Text.Json;
using ModHub.Web.Data.Entities;

namespace ModHub.Web.Data;

public sealed class ModHubDbContext(DbContextOptions<ModHubDbContext> options) : DbContext(options)
{
    public DbSet<ModSnapshot> Snapshots => Set<ModSnapshot>();
    public DbSet<ModPage> Pages => Set<ModPage>();
    public DbSet<ModImage> Images => Set<ModImage>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Rating> Ratings => Set<Rating>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        configurationBuilder.Properties<ModImageKind>().HaveConversion<string>();
        configurationBuilder.Properties<CommentState>().HaveConversion<string>();
        configurationBuilder.Properties<ReportTargetKind>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ModSnapshot>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Tags)
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>(),
                    new ValueComparer<List<string>>(
                        (a, b) => a != null && b != null && a.SequenceEqual(b),
                        v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
                        v => v.ToList()));
            e.HasIndex(x => x.Repo);
        });

        modelBuilder.Entity<ModPage>(e =>
        {
            e.HasKey(x => x.ModId);
            e.Property(x => x.Summary).HasMaxLength(200);
            e.Property(x => x.DescriptionMarkdown).HasMaxLength(50_000);
        });

        modelBuilder.Entity<ModImage>(e =>
        {
            e.HasIndex(x => new { x.ModId, x.Kind, x.Order });
            e.HasIndex(x => x.Hash);
        });

        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(x => x.GitHubId).IsUnique();
            e.HasIndex(x => x.Login);
        });

        modelBuilder.Entity<Comment>(e =>
        {
            e.Property(x => x.BodyMarkdown).HasMaxLength(2000);
            e.HasIndex(x => new { x.ModId, x.ParentId });
            e.HasIndex(x => x.UserId);
        });

        modelBuilder.Entity<Rating>(e =>
        {
            e.HasIndex(x => new { x.ModId, x.UserId }).IsUnique();
        });

        modelBuilder.Entity<Report>(e =>
        {
            e.HasIndex(x => x.ResolvedAt);
            e.HasIndex(x => new { x.ReporterUserId, x.TargetKind, x.ModId, x.CommentId });
        });

        modelBuilder.Entity<AuditEntry>(e =>
        {
            e.HasIndex(x => x.CreatedAt);
        });
    }
}
