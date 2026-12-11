using System.Collections.Concurrent;

namespace ModHub.Web.Auth;

public enum LimitBucket
{
    Write,
    Upload,
}

public interface IActionLimiter
{
    bool TryAcquire(int userId, LimitBucket bucket);
}

public sealed class ActionLimiter(TimeProvider time) : IActionLimiter
{
    private readonly ConcurrentDictionary<(int, LimitBucket), Queue<DateTimeOffset>> _hits = new();

    public bool TryAcquire(int userId, LimitBucket bucket)
    {
        var (limit, window) = bucket == LimitBucket.Write
            ? (10, TimeSpan.FromMinutes(1))
            : (30, TimeSpan.FromHours(1));
        var now = time.GetUtcNow();
        var queue = _hits.GetOrAdd((userId, bucket), _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() >= window)
            {
                queue.Dequeue();
            }

            if (queue.Count >= limit)
            {
                return false;
            }

            queue.Enqueue(now);
            return true;
        }
    }
}
