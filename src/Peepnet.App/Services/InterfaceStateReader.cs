using System.Net.NetworkInformation;

namespace Peepnet.App;

public static class InterfaceStateReader
{
    public static IReadOnlyDictionary<string, bool> ReadAll()
    {
        try
        {
            var states = new Dictionary<string, bool>();
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                states[adapter.Name] = adapter.OperationalStatus
                    is OperationalStatus.Down
                    or OperationalStatus.LowerLayerDown
                    or OperationalStatus.NotPresent;
            }
            return states;
        }
        catch (Exception ex)
        {
            DebugLog.Info("интерфейсы: состояния не прочитаны: " + DebugLog.Describe(ex));
            return new Dictionary<string, bool>();
        }
    }
}
