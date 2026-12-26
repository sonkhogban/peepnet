using System.Net;
using Peepnet.Core;

namespace Peepnet.App;

/// <summary>
/// Локальные DNS-запросы: соединения к DNS-серверу на loopback (порт 53),
/// например к системной заглушке 127.0.0.53.
/// </summary>
public static class LocalDnsFilter
{
    public static bool IsLocalDns(ConnectionRecord record)
    {
        return record.RemotePort == 53 && IPAddress.IsLoopback(record.RemoteAddress);
    }

    /// <summary>DNS-запрос самой программы: таблица и журнал его не показывают.
    /// Резолвер может быть каким угодно (заглушка, DNS на второй сети) —
    /// программа сама ходит на порт 53 только за DNS.</summary>
    public static bool IsOwnDns(ConnectionRecord record, int ownPid)
    {
        return record.Pid == ownPid && record.RemotePort == 53;
    }
}
