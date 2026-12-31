using System.Net;
using Peepnet.App.ViewModels;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class ConnectionRowViewModelTests
{
    private static ConnectionRowViewModel Row()
    {
        var record = new ConnectionRecord(
            1, "firefox", "/usr/bin/firefox", ConnectionType.Tcp,
            IPAddress.Loopback, 1111, IPAddress.Parse("93.184.216.34"), 443,
            TcpState.Established, 42);
        return new ConnectionRowViewModel(record, DateTime.Now);
    }

    [Fact]
    public void IcmpRow_TypeIcmpNoPortsRemoteAddressOnly()
    {
        var record = new ConnectionRecord(
            1, "ping", "/usr/bin/ping", ConnectionType.Icmp,
            IPAddress.Any, 0, IPAddress.Parse("8.8.8.8"), 0,
            null, 42);
        var row = new ConnectionRowViewModel(record, DateTime.Now);

        Assert.Equal("ICMP", row.TypeText);
        Assert.Equal("8.8.8.8", row.RemoteAddressText);
        Assert.Equal("—", row.RemotePortText);
        Assert.Equal("8.8.8.8", row.RemoteFull);
        Assert.Equal("0.0.0.0", row.Local);
    }

    [Fact]
    public void Local_EphemeralRecord_UnknownLocalAddressShownAsDash()
    {
        var record = new ConnectionRecord(
            4321, "wget", string.Empty, ConnectionType.Tcp,
            IPAddress.Any, 0, IPAddress.Parse("5.6.7.8"), 80,
            TcpState.SynSent, 0, "ebpf:1");
        var row = new ConnectionRowViewModel(record, DateTime.Now);

        Assert.Equal("—", row.Local);
    }

    [Fact]
    public void UnknownType_ShownAsDash()
    {
        var record = new ConnectionRecord(
            4321, "wget", string.Empty, ConnectionType.Unknown,
            IPAddress.Any, 0, IPAddress.Parse("5.6.7.8"), 80,
            TcpState.SynSent, 0, "ebpf:1");
        var row = new ConnectionRowViewModel(record, DateTime.Now);

        Assert.Equal("—", row.TypeText);
    }

    [Fact]
    public void ContainerRow_PidShownAsDash()
    {
        var record = new ConnectionRecord(
            0, "Docker: webtest", string.Empty, ConnectionType.Udp,
            IPAddress.Parse("172.17.0.2"), 40000, IPAddress.Parse("192.168.100.1"), 53,
            null, 0, "flow:1");
        var row = new ConnectionRowViewModel(record, DateTime.Now);

        Assert.Equal(0, row.Pid);
        Assert.Equal("—", row.PidText);
    }

    [Fact]
    public void RegularRow_PidShownAsNumber()
    {
        Assert.Equal("1", Row().PidText);
    }

    [Fact]
    public void Local_ListeningSocketWithPort_ShownWithAddress()
    {
        var record = new ConnectionRecord(
            1, "sshd", "/usr/sbin/sshd", ConnectionType.Tcp,
            IPAddress.Any, 22, IPAddress.Any, 0,
            TcpState.Listen, 42);
        var row = new ConnectionRowViewModel(record, DateTime.Now);

        Assert.Equal("0.0.0.0:22", row.Local);
    }

    [Fact]
    public void DomainText_DefaultsToDash()
    {
        Assert.Equal("—", Row().DomainText);
    }

    [Fact]
    public void SetPtrDomainIfEmpty_FillsDomain()
    {
        var row = Row();

        row.SetPtrDomainIfEmpty("ptr.example.com");

        Assert.Equal("ptr.example.com", row.DomainText);
        Assert.True(row.DomainFromPtr);
    }

    [Fact]
    public void SetPtrDomainIfEmpty_DoesNotOverwriteExistingDomain()
    {
        var row = Row();
        row.SetDomain("example.com");

        row.SetPtrDomainIfEmpty("ptr.example.com");

        Assert.Equal("example.com", row.DomainText);
    }

    [Fact]
    public void SetDomain_OverwritesPtrFallback()
    {
        var row = Row();
        row.SetPtrDomainIfEmpty("ptr.example.com");

        row.SetDomain("example.com");

        Assert.Equal("example.com", row.DomainText);
        Assert.False(row.DomainFromPtr);
    }

    [Fact]
    public void SetPtrName_FillsPtrColumn()
    {
        var row = Row();

        row.SetPtrName("ptr.example.com");

        Assert.Equal("ptr.example.com", row.PtrText);
    }

    [Fact]
    public void DomainWithSourceText_NoDomain_Dash()
    {
        Assert.Equal("—", Row().DomainWithSourceText);
    }

    [Fact]
    public void SetDomain_DomainWithSourceText_ShowsDns()
    {
        var row = Row();

        row.SetDomain("example.org");

        Assert.Equal("example.org (DNS)", row.DomainWithSourceText);
    }

    [Fact]
    public void SetPtrDomainIfEmpty_DomainWithSourceText_ShowsPtr()
    {
        var row = Row();

        row.SetPtrDomainIfEmpty("ptr.example.com");

        Assert.Equal("ptr.example.com (PTR)", row.DomainWithSourceText);
    }

    [Fact]
    public void SetDomain_AfterPtr_DomainWithSourceTextSwitchesToDns()
    {
        var row = Row();
        row.SetPtrDomainIfEmpty("ptr.example.com");

        row.SetDomain("example.org");

        Assert.Equal("example.org (DNS)", row.DomainWithSourceText);
    }

    [Fact]
    public void SetSniDomain_DomainWithSourceText_ShowsSni()
    {
        var row = Row();

        row.SetSniDomain("example.org");

        Assert.Equal("example.org (SNI)", row.DomainWithSourceText);
        Assert.True(row.DomainFromSni);
    }

    [Fact]
    public void SetPtrDomainIfEmpty_DoesNotOverwriteSniDomain()
    {
        var row = Row();
        row.SetSniDomain("example.org");

        row.SetPtrDomainIfEmpty("ptr.example.com");

        Assert.Equal("example.org", row.DomainText);
        Assert.True(row.DomainFromSni);
    }

    [Fact]
    public void SetDomain_ResetSniMark()
    {
        var row = Row();
        row.SetSniDomain("example.org");

        row.SetDomain("dns.example.org");

        Assert.Equal("dns.example.org (DNS)", row.DomainWithSourceText);
        Assert.False(row.DomainFromSni);
    }

    [Fact]
    public void SetAlsoKnownAs_SniDomainExcluded()
    {
        var row = Row();
        row.SetSniDomain("example.com");

        row.SetAlsoKnownAs(new[] { "example.org", "example.com", "download.db-ip.com" });

        Assert.Equal("example.org, download.db-ip.com", row.AlsoKnownAsText);
    }

    [Fact]
    public void SetAlsoKnownAs_ExcludesShownDomain()
    {
        var row = Row();
        row.SetDomain("example.org");

        row.SetAlsoKnownAs(new[] { "example.org", "download.db-ip.com", "example.com" });

        Assert.Equal("download.db-ip.com, example.com", row.AlsoKnownAsText);
        Assert.True(row.HasAlsoKnownAs);
    }

    [Fact]
    public void SetAlsoKnownAs_EmptyList_HasAlsoKnownAsFalse()
    {
        var row = Row();
        row.SetDomain("example.org");
        row.SetAlsoKnownAs(new[] { "download.db-ip.com" });

        row.SetAlsoKnownAs(Array.Empty<string>());

        Assert.Equal(string.Empty, row.AlsoKnownAsText);
        Assert.False(row.HasAlsoKnownAs);
    }

    [Fact]
    public void SetAlsoKnownAs_RowWithoutDomain_ShowsAllNames()
    {
        var row = Row();

        row.SetAlsoKnownAs(new[] { "example.org", "download.db-ip.com" });

        Assert.Equal("example.org, download.db-ip.com", row.AlsoKnownAsText);
    }

    [Fact]
    public void GeoInfo_DefaultsToDash()
    {
        Assert.Equal("—", Row().CountryText);
        Assert.Equal("—", Row().OrganizationText);
    }

    [Fact]
    public void SetGeoInfo_FillsCountryAndOrganization()
    {
        var row = Row();

        row.SetGeoInfo(new GeoIpInfo("RU", "Россия", "Russia", "YANDEX LLC"));

        Assert.Equal("Россия", row.CountryText);
        Assert.Equal("YANDEX LLC", row.OrganizationText);
    }

    [Fact]
    public void CountryText_FollowsInterfaceLanguage()
    {
        var row = Row();
        row.SetGeoInfo(new GeoIpInfo("RU", "Россия", "Russia", null));
        var original = Localizer.Language;
        var other = original == Language.Russian ? Language.English : Language.Russian;
        try
        {
            Localizer.SetLanguage(other);

            Assert.Equal("Russia", row.CountryText);
            Localizer.SetLanguage(original);
            row.RefreshLanguage();

            Assert.Equal("Россия", row.CountryText);
        }
        finally
        {
            Localizer.SetLanguage(original);
        }
    }

    [Fact]
    public void SetGeoInfo_WithoutCountryNames_ShowsIsoCode()
    {
        var row = Row();

        row.SetGeoInfo(new GeoIpInfo("RU", null, null, "YANDEX LLC"));

        Assert.Equal("RU", row.CountryText);
        Assert.Equal("YANDEX LLC", row.OrganizationText);
    }

    [Fact]
    public void MarkRemoved_SetsClosedFlagsAndTexts()
    {
        var row = Row();
        var closedAt = DateTime.Now;

        row.MarkRemoved(closedAt);

        Assert.True(row.IsRemoved);
        Assert.True(row.IsClosedRecent);
        Assert.False(row.IsNew);
        Assert.Equal(Localizer.Get(StringKey.StateClosed), row.StateText);
        Assert.Equal(closedAt.ToString("yyyy-MM-dd HH:mm:ss"), row.ClosedAtText);
    }

    [Fact]
    public void RefreshHighlight_FadesClosedFlashAfterThreeSeconds()
    {
        var row = Row();
        var closedAt = DateTime.Now;
        row.MarkRemoved(closedAt);

        row.RefreshHighlight(closedAt.AddSeconds(2));

        Assert.True(row.IsClosedRecent);
        Assert.True(row.IsRemoved);

        row.RefreshHighlight(closedAt.AddSeconds(4));

        Assert.False(row.IsClosedRecent);
        Assert.True(row.IsRemoved);
    }

    [Fact]
    public void WithoutTraffic_ColumnShowsDash()
    {
        var row = Row();

        Assert.False(row.HasTraffic);
        Assert.Equal("—", row.TrafficText);
        Assert.Equal("—", row.SentBytesText);
        Assert.Equal("—", row.ReceivedBytesText);
    }

    [Fact]
    public void SetTraffic_FillsColumnAndPanelTexts()
    {
        var row = Row();

        row.SetTraffic(2048, 512);

        Assert.True(row.HasTraffic);
        Assert.Equal("↑ 2 КБ · ↓ 512 Б", row.TrafficText);
        Assert.Equal("2 КБ", row.SentBytesText);
        Assert.Equal("512 Б", row.ReceivedBytesText);
    }

    [Fact]
    public void SetTraffic_SameValues_DoNotRaiseChanges()
    {
        var row = Row();
        row.SetTraffic(100, 50);

        var changed = false;
        row.PropertyChanged += (_, _) => changed = true;

        row.SetTraffic(100, 50);

        Assert.False(changed);
    }
}
