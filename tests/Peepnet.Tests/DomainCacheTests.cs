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

    private sealed class MutableResolver : IHostResolver
    {
        public int Calls;
        public string? Answer = "example.org";

        public Task<string?> ResolveAsync(IPAddress address)
        {
            Calls++;
            return Task.FromResult(Answer);
        }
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
    public async Task TryGet_CompletedResolution_ReturnsHost()
    {
        var resolver = new SlowResolver();
        var cache = new DomainCache(resolver);
        var address = IPAddress.Parse("1.2.3.4");

        var resolution = cache.Resolve(address);
        resolver.Complete("example.org");
        await resolution;

        Assert.Equal("example.org", cache.TryGet(address));
    }

    [Fact]
    public void TryGet_UnknownAddress_ReturnsNull()
    {
        var cache = new DomainCache(new FakeResolver());

        Assert.Null(cache.TryGet(IPAddress.Parse("1.2.3.4")));
    }

    [Fact]
    public async Task Resolve_PendingResolution_SecondCallReusesTask()
    {
        var resolver = new SlowResolver();
        var cache = new DomainCache(resolver);
        var address = IPAddress.Parse("1.2.3.4");

        var first = cache.Resolve(address);
        var second = cache.Resolve(address);
        resolver.Complete("example.org");

        Assert.Equal("example.org", await first);
        Assert.Equal("example.org", await second);
    }

    [Fact]
    public async Task Resolve_NegativeResult_CachedWithinLifetime()
    {
        var resolver = new MutableResolver { Answer = null };
        var cache = new DomainCache(resolver);
        var address = IPAddress.Parse("1.2.3.4");

        Assert.Null(await cache.Resolve(address));
        Assert.Null(await cache.Resolve(address));

        Assert.Equal(1, resolver.Calls);
    }

    [Fact]
    public async Task Resolve_WithinLifetime_CachedAnswerReturned()
    {
        var resolver = new MutableResolver();
        var now = DateTimeOffset.UnixEpoch;
        var cache = new DomainCache(resolver, clock: () => now);
        var address = IPAddress.Parse("1.2.3.4");

        Assert.Equal("example.org", await cache.Resolve(address));
        now += DomainCache.DefaultLifetime - TimeSpan.FromSeconds(1);

        Assert.Equal("example.org", await cache.Resolve(address));
        Assert.Equal(1, resolver.Calls);
    }

    [Fact]
    public async Task Resolve_AfterLifetime_ResolvedAgain()
    {
        var resolver = new MutableResolver();
        var now = DateTimeOffset.UnixEpoch;
        var cache = new DomainCache(resolver, clock: () => now);
        var address = IPAddress.Parse("1.2.3.4");
        Assert.Equal("example.org", await cache.Resolve(address));

        now += DomainCache.DefaultLifetime;
        resolver.Answer = "other.example.org";

        Assert.Equal("other.example.org", await cache.Resolve(address));
        Assert.Equal(2, resolver.Calls);
    }

    [Fact]
    public async Task Resolve_NegativeResult_AfterLifetime_ResolvedAgain()
    {
        var resolver = new MutableResolver { Answer = null };
        var now = DateTimeOffset.UnixEpoch;
        var cache = new DomainCache(resolver, clock: () => now);
        var address = IPAddress.Parse("1.2.3.4");
        Assert.Null(await cache.Resolve(address));

        now += DomainCache.DefaultLifetime;
        resolver.Answer = "host.example.net";

        Assert.Equal("host.example.net", await cache.Resolve(address));
        Assert.Equal(2, resolver.Calls);
    }

    [Fact]
    public async Task TryGet_StaleAnswer_ReturnsNull()
    {
        var resolver = new MutableResolver();
        var now = DateTimeOffset.UnixEpoch;
        var cache = new DomainCache(resolver, clock: () => now);
        var address = IPAddress.Parse("1.2.3.4");
        await cache.Resolve(address);

        now += DomainCache.DefaultLifetime;

        Assert.Null(cache.TryGet(address));
    }
}
