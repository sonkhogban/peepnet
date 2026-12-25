using Peepnet.Core;

namespace Peepnet.App;

/// <summary>
/// Обёртка контейнерного скана: полный дамп conntrack читается каждый
/// N-й опрос сокетов, между сканами возвращается кэш последнего
/// результата. Без кэша трекер сочтёт строки исчезнувшими на каждом
/// опросе без скана, и строки контейнеров замигают.
/// </summary>
public sealed class ContainerScanThrottle
{
    private readonly Func<IReadOnlyList<ConnectionRecord>> _scan;
    private IReadOnlyList<ConnectionRecord> _last = Array.Empty<ConnectionRecord>();
    private int _tick;

    public ContainerScanThrottle(Func<IReadOnlyList<ConnectionRecord>> scan, int scanEveryTicks = 10)
    {
        if (scanEveryTicks < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(scanEveryTicks));
        }
        _scan = scan;
        ScanEveryTicks = scanEveryTicks;
    }

    public int ScanEveryTicks { get; set; }

    /// <summary>Один вызов на опрос сокетов: скан или кэш.</summary>
    public IReadOnlyList<ConnectionRecord> Tick()
    {
        _tick++;
        if ((_tick - 1) % ScanEveryTicks == 0)
        {
            _last = _scan();
        }
        return _last;
    }
}
