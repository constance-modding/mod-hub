using Microsoft.Extensions.Options;
using ModHub.Web.Common;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;
using ModHub.Web.Options;

namespace ModHub.Web.Auth;

public interface IParticipationGuard
{
    Task<Result<User>> RequireAsync(ModHubDbContext db, ActingUser? actor, bool requireAccountAge, CancellationToken ct = default);
}

public sealed class ParticipationGuard(IOptions<SiteOptions> options, TimeProvider time) : IParticipationGuard
{
    public async Task<Result<User>> RequireAsync(ModHubDbContext db, ActingUser? actor, bool requireAccountAge, CancellationToken ct = default)
    {
        if (actor is null)
        {
            return Result<User>.Fail(ServiceError.Unauthenticated, "Login required.");
        }

        var user = await db.Users.FindAsync([actor.Id], ct);
        if (user is null)
        {
            return Result<User>.Fail(ServiceError.Unauthenticated, "Unknown user.");
        }

        if (user.IsBanned)
        {
            return Result<User>.Fail(ServiceError.Banned, "This account is banned.");
        }

        if (requireAccountAge && time.GetUtcNow() - user.GitHubCreatedAt < TimeSpan.FromDays(options.Value.MinAccountAgeDays))
        {
            return Result<User>.Fail(ServiceError.AccountTooNew, $"GitHub accounts must be at least {options.Value.MinAccountAgeDays} days old.");
        }

        return Result<User>.Ok(user);
    }
}
