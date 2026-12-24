using Peepnet.App;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class DebugLogTests
{
    [Fact]
    public void Describe_SimpleException_TypeAndMessage()
    {
        var exception = new InvalidOperationException("что-то сломалось");

        Assert.Equal("InvalidOperationException: что-то сломалось", DebugLog.Describe(exception));
    }

    [Fact]
    public void Describe_ChainedInnerExceptions_AllShownWithArrow()
    {
        var inner = new DllNotFoundException("libpcap.so не найден");
        var outer = new TypeInitializationException(
            "SharpPcap.LibPcap.LibPcapSafeNativeMethods",
            inner);

        Assert.Equal(
            "TypeInitializationException: The type initializer for 'SharpPcap.LibPcap.LibPcapSafeNativeMethods' threw an exception. ← DllNotFoundException: libpcap.so не найден",
            DebugLog.Describe(outer));
    }

    [Fact]
    public void Describe_DeepChain_KeepsOrder()
    {
        var deepest = new ArgumentException("параметр");
        var middle = new Exception("средний", deepest);
        var top = new Exception("верхний", middle);

        Assert.Equal("Exception: верхний ← Exception: средний ← ArgumentException: параметр", DebugLog.Describe(top));
    }
}
