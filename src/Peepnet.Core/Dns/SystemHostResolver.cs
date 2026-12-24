using System.Net;
using System.Net.Sockets;

namespace Peepnet.Core;

public sealed class SystemHostResolver : IHostResolver
{
    public async Task<string?> ResolveAsync(IPAddress address)
    {
        try
        {
            var entry = await Dns.GetHostEntryAsync(address);
            var host = entry.HostName?.TrimEnd('.').ToLowerInvariant();
            if (string.IsNullOrEmpty(host) || IPAddress.TryParse(host, out _))
            {
                return null;
            }
            return host;
        }
        catch (SocketException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
