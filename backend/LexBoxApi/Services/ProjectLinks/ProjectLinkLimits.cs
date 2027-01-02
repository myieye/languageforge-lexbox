using System.Threading.RateLimiting;

namespace LexBoxApi.Services.ProjectLinks;

/// <summary>
/// How often project links can be opened and used. Doesn't look at addresses, because a whole workshop may share one.
/// People who aren't logged in can only be counted together, per link. They have to log in to join, and then only their
/// own tries count, so nobody can use up the tries of others.
/// Every server counts for itself, so with several servers people get more tries. Singleton.
/// </summary>
public sealed class ProjectLinkLimits : IDisposable
{
    public const int TriesPerPerson = 30;
    public const int TriesPerLinkWithoutLogin = 300;

    private readonly PartitionedRateLimiter<Guid> _people;
    private readonly PartitionedRateLimiter<Guid> _links;

    public ProjectLinkLimits() : this(TimeSpan.FromMinutes(1))
    {
    }

    /// <param name="refillTime">How long it takes to get a third of the tries back. A little of it comes back all the time.</param>
    internal ProjectLinkLimits(TimeSpan refillTime)
    {
        _people = Limiter(TriesPerPerson, refillTime);
        _links = Limiter(TriesPerLinkWithoutLogin, refillTime);
    }

    public bool AllowsPerson(Guid userId) => IsAllowed(_people, userId);

    /// <param name="linkId">From a valid key, so that made up links don't fill the memory.</param>
    public bool AllowsWithoutLogin(Guid linkId) => IsAllowed(_links, linkId);

    private static bool IsAllowed(PartitionedRateLimiter<Guid> limiter, Guid id)
    {
        using var lease = limiter.AttemptAcquire(id);
        return lease.IsAcquired;
    }

    private static PartitionedRateLimiter<Guid> Limiter(int tries, TimeSpan refillTime)
    {
        return PartitionedRateLimiter.Create<Guid, Guid>(id => RateLimitPartition.GetTokenBucketLimiter(id,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = tries,
                TokensPerPeriod = tries / 3,
                ReplenishmentPeriod = refillTime,
                QueueLimit = 0,
            }));
    }

    public void Dispose()
    {
        _people.Dispose();
        _links.Dispose();
    }
}
