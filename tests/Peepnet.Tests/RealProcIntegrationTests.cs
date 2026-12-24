using System.Net;
using System.Net.Sockets;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public class RealProcIntegrationTests
{
    [Fact]
    public async Task Scan_FindsOwnLoopbackConnection_OnLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        using var server = await listener.AcceptTcpClientAsync();

        var records = new ConnectionScanner(new RealProcFileSystem()).Scan();

        Assert.Contains(records, record =>
            record.Pid == Environment.ProcessId && record.RemotePort == port);
        listener.Stop();
    }
}
