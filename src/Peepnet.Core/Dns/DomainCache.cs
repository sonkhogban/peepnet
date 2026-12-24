using System.Collections.Concurrent;
using System.Net;

namespace Peepnet.Core;

public interface IHostResolver
{
    Task<string?> ResolveAsync(IPAddress address);
}

public sealed class DomainCache
{
    private readonly IHostResolver _resolver;
    private readonly ConcurrentDictionary<IPAddress, Task<string?>> _resolutions = new();

    public DomainCache(IHostResolver resolver)
    {
        _resolver = resolver;
    }

    public Task<string?> Resolve(IPAddress address)
    {
        return _resolutions.GetOrAdd(address, _resolver.ResolveAsync);
    }

    public string? TryGet(IPAddress address)
    {
        if (_resolutions.TryGetValue(address, out var task)
            && task.IsCompletedSuccessfully)
        {
            return task.Result;
        }
        return null;
    }
}
