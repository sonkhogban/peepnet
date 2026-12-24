using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public class DomainCacheTests
{
    private sealed class FakeResolver : IHostResolver
    {
        public int Calls;

        public Task<string?> ResolveAsync(IPAddress address)
        {
            Calls++;
            return Task.FromResult<string?>("example.org");
        }
    }

    private sealed class SlowResolver : IHostResolver
    {
        private readonly TaskCompletionSource<string?> _source = new();

        public Task<string?> ResolveAsync(IPAddress address) => _source.Task;

        public void Complete(string? host) => _source.SetResult(host);
    }

    [Fact]
    public async Task Resolve_SameAddress_ResolvedOnce()
    {
        var resolver = new FakeResolver();
        var cache = new DomainCache(resolver);
        var address = IPAddress.Parse("1.2.3.4");

        var first = await cache.Resolve(address);
        var second = await cache.Resolve(address);

        Assert.Equal("example.org", first);
        Assert.Equal("example.org", second);
        Assert.Equal(1, resolver.Calls);
    }

    [Fact]
    public void TryGet_PendingResolution_ReturnsNull()
    {
        var resolver = new SlowResolver();
        var cache = new DomainCache(resolver);
        var address = IPAddress.Parse("1.2.3.4");

        cache.Resolve(address);

        Assert.Null(cache.TryGet(address));
    }

    [Fact]
    public void TryGet_CompletedResolution_ReturnsHost()
    {
        var resolver = new SlowResolver();
        var cache = new DomainCache(resolver);
        var address = IPAddress.Parse("1.2.3.4");

        cache.Resolve(address);
        resolver.Complete("example.org");

        Assert.Equal("example.org", cache.TryGet(address));
    }

    [Fact]
    public void TryGet_UnknownAddress_ReturnsNull()
    {
        var cache = new DomainCache(new FakeResolver());

        Assert.Null(cache.TryGet(IPAddress.Parse("1.2.3.4")));
    }
}
