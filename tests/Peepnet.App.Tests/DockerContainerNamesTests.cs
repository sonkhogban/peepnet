using System.Net;
using System.Text;
using Peepnet.App;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class DockerContainerNamesTests
{
    private static HttpClient Http(string json) =>
        new(new FakeHandler(json)) { BaseAddress = new Uri("http://docker/") };

    private static readonly string Json = """
        [
          {
            "Id": "abcdef1234567890abcdef1234567890abcdef1234567890",
            "Names": ["/web"],
            "NetworkSettings": {
              "Networks": {
                "bridge": { "IPAddress": "172.17.0.2" }
              }
            }
          },
          {
            "Id": "1234567890abcdef1234567890abcdef1234567890abcdef12",
            "Names": ["/mail"],
            "NetworkSettings": {
              "Networks": {
                "bridge": { "IPAddress": "172.17.0.3" },
                "custom": { "IPAddress": "172.18.0.5" }
              }
            }
          }
        ]
        """;

    [Fact]
    public async Task ReadNamesAsync_MapsEveryContainerAddress()
    {
        using var docker = new DockerContainerNames(Http(Json));

        var names = await docker.ReadNamesAsync();

        Assert.True(docker.IsAvailable);
        Assert.Equal(3, names.Count);
        Assert.Equal("web", names[IPAddress.Parse("172.17.0.2")]);
        Assert.Equal("mail", names[IPAddress.Parse("172.17.0.3")]);
        Assert.Equal("mail", names[IPAddress.Parse("172.18.0.5")]);
    }

    [Fact]
    public async Task ReadNamesAsync_EmptyList_EmptyMap()
    {
        using var docker = new DockerContainerNames(Http("[]"));

        var names = await docker.ReadNamesAsync();

        Assert.Empty(names);
    }

    [Fact]
    public async Task ReadNamesAsync_BrokenJson_EmptyMap()
    {
        using var docker = new DockerContainerNames(Http("не json"));

        var names = await docker.ReadNamesAsync();

        Assert.Empty(names);
    }

    [Fact]
    public async Task ReadNamesAsync_HttpError_EmptyMap()
    {
        using var docker = new DockerContainerNames(Http("<html>500</html>"));

        var names = await docker.ReadNamesAsync();

        Assert.Empty(names);
    }

    [Fact]
    public async Task ReadNamesAsync_WithoutDocker_EmptyMapAndUnavailable()
    {
        var missingSocket = Path.Combine(Path.GetTempPath(), "peepnet-tests-no-docker.sock");
        using var docker = new DockerContainerNames(socketPath: missingSocket);

        var names = await docker.ReadNamesAsync();

        Assert.Empty(names);
        Assert.False(docker.IsAvailable);
    }

    [Fact]
    public async Task ReadContainersAsync_ReturnsAddressAndIdMaps()
    {
        using var docker = new DockerContainerNames(Http(Json));

        var (byAddress, byId) = await docker.ReadContainersAsync();

        Assert.Equal(3, byAddress.Count);
        Assert.Equal("web", byAddress[IPAddress.Parse("172.17.0.2")]);
        Assert.Equal(2, byId.Count);
        Assert.Equal("web", byId["abcdef1234567890abcdef1234567890abcdef1234567890"]);
        Assert.Equal("mail", byId["1234567890abcdef1234567890abcdef1234567890abcdef12"]);
    }

    [Fact]
    public async Task ReadContainersAsync_WithoutDocker_EmptyMaps()
    {
        var missingSocket = Path.Combine(Path.GetTempPath(), "peepnet-tests-no-docker.sock");
        using var docker = new DockerContainerNames(socketPath: missingSocket);

        var (byAddress, byId) = await docker.ReadContainersAsync();

        Assert.Empty(byAddress);
        Assert.Empty(byId);
    }

    [Fact]
    public void TryReconnect_SocketAppearedAfterStart_BecomesAvailable()
    {
        var socket = Path.Combine(Path.GetTempPath(), "peepnet-tests-late-docker.sock");
        File.Delete(socket);
        try
        {
            using var docker = new DockerContainerNames(socketPath: socket);
            Assert.False(docker.IsAvailable);

            docker.TryReconnect();
            Assert.False(docker.IsAvailable);

            File.WriteAllText(socket, string.Empty);
            docker.TryReconnect();

            Assert.True(docker.IsAvailable);
        }
        finally
        {
            File.Delete(socket);
        }
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly string _response;

        public FakeHandler(string response)
        {
            _response = response;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var content = new StringContent(_response, Encoding.UTF8, "application/json");
            var message = _response.StartsWith("[")
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = content }
                : new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = content };
            return Task.FromResult(message);
        }
    }
}
