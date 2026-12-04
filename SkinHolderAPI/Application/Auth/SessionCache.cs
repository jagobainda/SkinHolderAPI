using Microsoft.Extensions.Caching.Memory;

namespace SkinHolderAPI.Application.Auth;

public class SessionCache(IMemoryCache cache)
{
    private readonly Lock _gate = new();
    private long _revision;

    public bool TryGet(int userId, Guid sessionId, DateTime now, out long revision, out bool valid)
    {
        lock (_gate)
        {
            var entry = cache.GetOrCreate(Key(userId), item =>
            {
                item.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
                return new Entry(++_revision);
            })!;
            revision = entry.Revision;
            var found = entry.Sessions.TryGetValue(sessionId, out var expiresAt);
            valid = expiresAt > now;
            return found && (expiresAt is null || valid);
        }
    }

    public bool TryAdd(int userId, Guid sessionId, DateTime? expiresAt, long revision)
    {
        lock (_gate)
        {
            if (!cache.TryGetValue<Entry>(Key(userId), out var entry) || entry?.Revision != revision)
                return false;

            entry.Sessions[sessionId] = expiresAt;
            return true;
        }
    }

    public void Invalidate(int userId)
    {
        lock (_gate)
            cache.Remove(Key(userId));
    }

    private static (Type, int) Key(int userId) => (typeof(SessionCache), userId);

    private sealed class Entry(long revision)
    {
        public long Revision { get; } = revision;

        public Dictionary<Guid, DateTime?> Sessions { get; } = [];
    }
}
