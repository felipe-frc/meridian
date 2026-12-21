using System.Text.Json;
using Aurora.Application.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Aurora.Infrastructure.Caching;

public sealed class RedisFinancialCache : IFinancialCache
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan MaxL1Ttl = TimeSpan.FromSeconds(30);
    private readonly IConnectionMultiplexer? _redis;
    private readonly IMemoryCache? _memoryCache;
    private readonly IFinancialTelemetry _telemetry;
    private readonly ILogger<RedisFinancialCache> _logger;
    private readonly Dictionary<string, RefCountedGate> _singleFlightLocks = new(StringComparer.Ordinal);
    private readonly object _gateSync = new();

    private sealed class RefCountedGate
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int RefCount;
    }

    public RedisFinancialCache(
        IFinancialTelemetry telemetry,
        ILogger<RedisFinancialCache> logger,
        IConnectionMultiplexer? redis = null,
        IMemoryCache? memoryCache = null)
    {
        _redis = redis;
        _memoryCache = memoryCache;
        _telemetry = telemetry;
        _logger = logger;
    }

    public int ActiveSingleFlightKeyCount
    {
        get
        {
            lock (_gateSync)
            {
                return _singleFlightLocks.Count;
            }
        }
    }

    public async Task<T> GetOrCreateAsync<T>(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken cancellationToken)
        where T : class
    {
        var keyNamespace = ExtractNamespace(key);
        if (_memoryCache is not null && _memoryCache.TryGetValue(key, out T? l1Hit) && l1Hit is not null)
        {
            _telemetry.RecordCacheHit(keyNamespace);
            return l1Hit;
        }

        var cached = await TryReadFromRedisAsync<T>(key, keyNamespace);
        if (cached is not null)
        {
            StoreInL1(key, cached, ttl);
            _telemetry.RecordCacheHit(keyNamespace);
            return cached;
        }

        var gate = AcquireGate(key);
        var entered = false;
        try
        {
            await gate.Semaphore.WaitAsync(cancellationToken);
            entered = true;

            if (_memoryCache is not null && _memoryCache.TryGetValue(key, out l1Hit) && l1Hit is not null)
            {
                _telemetry.RecordCacheHit(keyNamespace);
                return l1Hit;
            }

            cached = await TryReadFromRedisAsync<T>(key, keyNamespace);
            if (cached is not null)
            {
                StoreInL1(key, cached, ttl);
                _telemetry.RecordCacheHit(keyNamespace);
                return cached;
            }

            _telemetry.RecordCacheMiss(keyNamespace);
            var computed = await factory(cancellationToken);
            await TryWriteToRedisAsync(key, keyNamespace, computed, ttl);
            StoreInL1(key, computed, ttl);
            return computed;
        }
        finally
        {
            if (entered)
            {
                gate.Semaphore.Release();
            }

            ReleaseGate(key, gate);
        }
    }

    private RefCountedGate AcquireGate(string key)
    {
        lock (_gateSync)
        {
            if (!_singleFlightLocks.TryGetValue(key, out var gate))
            {
                gate = new RefCountedGate();
                _singleFlightLocks[key] = gate;
            }

            gate.RefCount++;
            return gate;
        }
    }

    private void ReleaseGate(string key, RefCountedGate gate)
    {
        var shouldDispose = false;
        lock (_gateSync)
        {
            gate.RefCount--;
            if (gate.RefCount <= 0 &&
                _singleFlightLocks.TryGetValue(key, out var current) &&
                ReferenceEquals(current, gate))
            {
                _singleFlightLocks.Remove(key);
                shouldDispose = true;
            }
        }

        if (shouldDispose)
        {
            gate.Semaphore.Dispose();
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken)
    {
        _memoryCache?.Remove(key);
        if (_redis is null || !_redis.IsConnected)
        {
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            await db.KeyDeleteAsync(key);
        }
        catch (Exception)
        {
            _telemetry.RecordCacheError(ExtractNamespace(key));
            _logger.LogWarning("Redis key eviction failed; continuing without interrupting request.");
        }
    }

    private void StoreInL1<T>(string key, T value, TimeSpan ttl)
        where T : class
    {
        if (_memoryCache is null || ttl <= TimeSpan.Zero)
        {
            return;
        }

        var l1Ttl = ttl < MaxL1Ttl ? ttl : MaxL1Ttl;
        using var entry = _memoryCache.CreateEntry(key);
        entry.Value = value;
        entry.Size = 1;
        entry.AbsoluteExpirationRelativeToNow = l1Ttl;
    }

    private async Task<T?> TryReadFromRedisAsync<T>(string key, string keyNamespace)
        where T : class
    {
        if (_redis is null || !_redis.IsConnected)
        {
            return null;
        }

        try
        {
            var db = _redis.GetDatabase();
            var value = await db.StringGetAsync(key);
            if (value.IsNullOrEmpty)
            {
                return null;
            }

            // Deserialize directly from UTF-8 bytes to avoid intermediate UTF-16 string allocations.
            var bytes = (byte[]?)value;
            if (bytes is null || bytes.Length == 0)
            {
                return null;
            }

            return JsonSerializer.Deserialize<T>(bytes, JsonOptions);
        }
        catch (Exception)
        {
            _telemetry.RecordCacheError(keyNamespace);
            _logger.LogWarning("Redis read degraded for namespace {Namespace}; falling back to durable store.", keyNamespace);
            return null;
        }
    }

    private async Task TryWriteToRedisAsync<T>(string key, string keyNamespace, T payload, TimeSpan ttl)
        where T : class
    {
        if (_redis is null || !_redis.IsConnected)
        {
            return;
        }

        try
        {
            var serialized = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
            var db = _redis.GetDatabase();
            await db.StringSetAsync(key, serialized, ttl);
        }
        catch (Exception)
        {
            _telemetry.RecordCacheError(keyNamespace);
            _logger.LogWarning("Redis write degraded for namespace {Namespace}; durable PostgreSQL remains authoritative.", keyNamespace);
        }
    }

    private static string ExtractNamespace(string key)
    {
        // Labels/logs must never contain symbols, dates or arbitrary fragments of request keys.
        // Return literals only: this also bounds telemetry cardinality on public endpoints.
        return key switch
        {
            _ when key.StartsWith("aurora:v1:currencies", StringComparison.Ordinal) => "aurora:v1:currencies",
            _ when key.StartsWith("aurora:v1:fx:latest:", StringComparison.Ordinal) => "aurora:v1:fx:latest",
            _ when key.StartsWith("aurora:v1:fx:history:", StringComparison.Ordinal) => "aurora:v1:fx:history",
            _ when key.StartsWith("aurora:v1:econ:history:", StringComparison.Ordinal) => "aurora:v1:econ:history",
            _ when key.StartsWith("aurora:v1:observatory:", StringComparison.Ordinal) => "aurora:v1:observatory",
            _ when key.StartsWith("markets:", StringComparison.Ordinal) => "markets",
            _ when key.StartsWith("commodities:", StringComparison.Ordinal) => "commodities",
            _ when key.StartsWith("calendar:", StringComparison.Ordinal) => "calendar",
            _ when key.StartsWith("cvm:", StringComparison.Ordinal) => "cvm",
            _ when key.StartsWith("sec-edgar:", StringComparison.Ordinal) => "sec-edgar",
            _ when key.StartsWith("wb-pink-sheet:", StringComparison.Ordinal) => "wb-pink-sheet",
            _ => "aurora:v1:default",
        };
    }
}
