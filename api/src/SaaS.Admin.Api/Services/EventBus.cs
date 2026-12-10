using StackExchange.Redis;

namespace SaaS.Admin.Api.Services;

/// <summary>
/// Event bus abstraction (ADR-05: Redis Pub/Sub substitutes Azure Service Bus on the free tier).
/// Falls back to a local in-process bus when REDIS_URL is not configured, so the API stays functional.
/// </summary>
public interface IEventBus
{
    Task PublishAsync(string type, Guid tenantId, string message);
    event Func<string, Guid, string, Task>? Received;
    string Mode { get; }
}

public class LocalEventBus : IEventBus
{
    public event Func<string, Guid, string, Task>? Received;
    public string Mode => "local";
    public async Task PublishAsync(string type, Guid tenantId, string message)
    {
        if (Received is not null) await Received.Invoke(type, tenantId, message);
    }
}

public class RedisEventBus : IEventBus, IDisposable
{
    private const string Channel = "saas-events";
    private readonly IConnectionMultiplexer _redis;
    public event Func<string, Guid, string, Task>? Received;
    public string Mode => "redis-pubsub";

    public RedisEventBus(string url)
    {
        _redis = ConnectionMultiplexer.Connect(url);
        _redis.GetSubscriber().Subscribe(RedisChannel.Literal(Channel), async (_, raw) =>
        {
            if (Received is null) return;
            var parts = ((string?)raw ?? "").Split('|', 3);
            if (parts.Length == 3 && Guid.TryParse(parts[1], out var tid))
                await Received.Invoke(parts[0], tid, parts[2]);
        });
    }

    public Task PublishAsync(string type, Guid tenantId, string message) =>
        _redis.GetSubscriber().PublishAsync(RedisChannel.Literal(Channel), $"{type}|{tenantId}|{message}");

    public void Dispose() => _redis.Dispose();
}
