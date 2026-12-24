using SharpPcap;
using SharpPcap.LibPcap;

namespace Peepnet.App;

/// <summary>
/// Список устройств захвата libpcap для меню «Сетевой интерфейс».
/// Устройство «any» не возвращается: пункту «Все» оно не нужно.
/// Вызов может занимать время — запускать в фоне.
/// </summary>
public static class CaptureDevices
{
    public static IReadOnlyList<(string Name, string? Description)> List()
    {
        try
        {
            return CaptureDeviceList.New()
                .Where(device => device.Name != "any")
                .Select(device => (device.Name, (string?)device.Description))
                .ToList();
        }
        catch
        {
            return Array.Empty<(string, string?)>();
        }
    }
}
