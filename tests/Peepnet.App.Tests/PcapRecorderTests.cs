using Peepnet.App;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class PcapRecorderTests
{
    [Fact]
    public void WriteError_IsNullForNewRecorder()
    {
        using var recorder = new PcapRecorder();

        Assert.Null(recorder.WriteError);
    }

    [Fact]
    public void EffectiveSnapLength_DependsOnTruncation()
    {
        using var recorder = new PcapRecorder();
        Assert.Equal(65536, recorder.EffectiveSnapLength);

        recorder.TruncatePackets = true;
        Assert.Equal(512, recorder.EffectiveSnapLength);
    }

    [Fact]
    public void BuildDumpFileName_WithProcessAndInterface()
    {
        var name = PcapRecorder.BuildDumpFileName(new DateTime(2026, 12, 24, 10, 37, 28), "firefox-esr", 2268, "veth-test");

        Assert.Equal("peepnet-firefox-esr-2268-(veth-test)-2026-12-24_10-37-28.pcap", name);
    }

    [Fact]
    public void BuildDumpFileName_WithoutProcessAndInterface()
    {
        var name = PcapRecorder.BuildDumpFileName(new DateTime(2026, 12, 24, 10, 37, 28), null, null, null);

        Assert.Equal("peepnet-2026-12-24_10-37-28.pcap", name);
    }

    [Fact]
    public void BuildDumpFileName_SanitizesInterfaceName()
    {
        var name = PcapRecorder.BuildDumpFileName(new DateTime(2026, 12, 24, 10, 37, 28), null, null, "ba/d");

        Assert.Equal("peepnet-(ba_d)-2026-12-24_10-37-28.pcap", name);
    }

    [Fact]
    public void DescribeDeviceError_TranslatesInterfaceNotUp()
    {
        Assert.Equal(
            Localizer.Get(StringKey.ReasonInterfaceDown),
            PcapRecorder.DescribeDeviceError(new Exception("Unable to activate the adapter (veth-test). (Error Code: InterfaceNotUp)")));
        Assert.Equal("другая ошибка", PcapRecorder.DescribeDeviceError(new Exception("другая ошибка")));
    }
}
