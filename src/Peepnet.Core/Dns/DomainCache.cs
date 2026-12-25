using System.Collections.Concurrent;
using System.Net;

namespace Peepnet.Core;

public interface IHostResolver
{
    Task<string?> ResolveAsync(IPAddress address);
}

/// <summary>
/// Кэш обратного DNS: ответ и «нет имени» живут ограниченное время.
/// Адрес без PTR не перезапрашивается при каждом обновлении таблицы.
/// </summary>
public sealed class DomainCache
{
    /// <summary>Время жизни ответа, в течение которого адрес не перезапрашивается.</summary>
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromHours(1);

    private sealed record Answer(string? Host, DateTimeOffset ResolvedAt);

    private readonly IHostResolver _resolver;
    private readonly ConcurrentDictionary<IPAddress, Answer> _answers = new();
    private readonly ConcurrentDictionary<IPAddress, Task<string?>> _inFlight = new();
    private readonly TimeSpan _lifetime;
    private readonly Func<DateTimeOffset> _clock;

    public DomainCache(IHostResolver resolver, TimeSpan? lifetime = null, Func<DateTimeOffset>? clock = null)
    {
        _resolver = resolver;
        _lifetime = lifetime ?? DefaultLifetime;
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    public Task<string?> Resolve(IPAddress address)
    {
        if (IsFresh(address, out var cachedHost))
        {
            return Task.FromResult(cachedHost);
        }
        return ResolveSlow(address);
    }

    public string? TryGet(IPAddress address)
    {
        if (_inFlight.TryGetValue(address, out var pending) && pending.IsCompletedSuccessfully)
        {
            return pending.Result;
        }
        return IsFresh(address, out var cachedHost) ? cachedHost : null;
    }

    private Task<string?> ResolveSlow(IPAddress address)
    {
        while (true)
        {
            var task = _inFlight.GetOrAdd(address, ResolveAndCache);
            if (!task.IsCompleted)
            {
                return task;
            }
            // GetOrAdd вставляет задачу после возврата фабрики, поэтому
            // завершённая задача снимается здесь. Ответ уже в _answers:
            // если он свежий — возвращаем его, иначе пробуем ещё раз.
            _inFlight.TryRemove(address, out _);
            if (IsFresh(address, out var cachedHost))
            {
                return Task.FromResult(cachedHost);
            }
        }
    }

    private bool IsFresh(IPAddress address, out string? host)
    {
        if (_answers.TryGetValue(address, out var cached) && _clock() - cached.ResolvedAt < _lifetime)
        {
            host = cached.Host;
            return true;
        }
        host = null;
        return false;
    }

    private async Task<string?> ResolveAndCache(IPAddress address)
    {
        string? host;
        try
        {
            host = await _resolver.ResolveAsync(address).ConfigureAwait(false);
        }
        catch (Exception)
        {
            host = null;
        }
        _answers[address] = new Answer(host, _clock());
        return host;
    }
}
