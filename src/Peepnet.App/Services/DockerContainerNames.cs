using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Peepnet.App;

/// <summary>
/// Имена контейнеров через локальный Docker API (unix-сокет
/// /var/run/docker.sock). Сокета нет — Docker недоступен,
/// имена остаются неизвестными.
/// </summary>
public sealed class DockerContainerNames : IDisposable
{
    private const string DefaultSocketPath = "/var/run/docker.sock";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient? _http;
    private readonly bool _ownsHttp;

    public DockerContainerNames(HttpClient? http = null, string? socketPath = null)
    {
        var socket = socketPath ?? DefaultSocketPath;
        if (http is not null)
        {
            _http = http;
            return;
        }
        if (!File.Exists(socket))
        {
            return;
        }
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (_, cancellation) =>
            {
                var unixSocket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try
                {
                    await unixSocket.ConnectAsync(new UnixDomainSocketEndPoint(socket), cancellation);
                    return new NetworkStream(unixSocket, ownsSocket: true);
                }
                catch
                {
                    unixSocket.Dispose();
                    throw;
                }
            }
        };
        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://docker/"),
            Timeout = TimeSpan.FromSeconds(5)
        };
        _ownsHttp = true;
    }

    public bool IsAvailable => _http is not null;

    /// <summary>Карта «адрес контейнера → имя» и карта «полный ID → имя» одним запросом.</summary>
    public async Task<(IReadOnlyDictionary<IPAddress, string> ByAddress, IReadOnlyDictionary<string, string> ById)>
        ReadContainersAsync()
    {
        var emptyAddress = new Dictionary<IPAddress, string>();
        var emptyId = new Dictionary<string, string>();
        if (_http is null)
        {
            return (emptyAddress, emptyId);
        }
        try
        {
            using var response = await _http.GetAsync("containers/json?all=1").ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            var containers = await JsonSerializer.DeserializeAsync<List<DockerContainer>>(stream, JsonOptions)
                .ConfigureAwait(false);
            if (containers is null)
            {
                return (emptyAddress, emptyId);
            }
            var byAddress = new Dictionary<IPAddress, string>();
            var byId = new Dictionary<string, string>();
            foreach (var container in containers)
            {
                var name = container.Names?.FirstOrDefault()?.TrimStart('/') ?? container.Id[..12];
                byId[container.Id.ToLowerInvariant()] = name;
                foreach (var network in container.NetworkSettings?.Networks?.Values ?? Enumerable.Empty<DockerNetwork>())
                {
                    if (IPAddress.TryParse(network.IPAddress, out var address) && !address.Equals(IPAddress.IPv6Loopback))
                    {
                        byAddress[address] = name;
                    }
                }
            }
            return (byAddress, byId);
        }
        catch (Exception ex)
        {
            DebugLog.Info("контейнеры: Docker API не ответил: " + DebugLog.Describe(ex));
            return (emptyAddress, emptyId);
        }
    }

    /// <summary>Карта «адрес контейнера → имя». Docker недоступен — пустая карта.</summary>
    public async Task<IReadOnlyDictionary<IPAddress, string>> ReadNamesAsync()
    {
        return (await ReadContainersAsync().ConfigureAwait(false)).ByAddress;
    }

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http?.Dispose();
        }
    }

    private sealed class DockerContainer
    {
        public string Id { get; set; } = string.Empty;

        public List<string>? Names { get; set; }

        public DockerNetworkSettings? NetworkSettings { get; set; }
    }

    private sealed class DockerNetworkSettings
    {
        public Dictionary<string, DockerNetwork>? Networks { get; set; }
    }

    private sealed class DockerNetwork
    {
        public string IPAddress { get; set; } = string.Empty;
    }
}
