using SharpPcap;

namespace Peepnet.App;

/// <summary>
/// Счётчик потерь пакетов libpcap за текущую запись. Счётчики устройства
/// монотонные: значение обновляется только в большую сторону.
/// </summary>
public sealed class CaptureDropCounter
{
    private long _dropped;

    public long Dropped => _dropped;

    public void Reset()
    {
        _dropped = 0;
    }

    /// <summary>Суммирует потери по устройствам захвата. Меньшая сумма
    /// (счётчик прочитан до новых данных) значение не откатывает.</summary>
    public void Update(IEnumerable<ICaptureStatistics> statistics)
    {
        long sum = 0;
        foreach (var statistic in statistics)
        {
            sum += statistic.DroppedPackets;
        }
        if (sum > _dropped)
        {
            _dropped = sum;
        }
    }
}
