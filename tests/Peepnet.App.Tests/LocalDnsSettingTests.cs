using Peepnet.App;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class LocalDnsSettingTests : IDisposable
{
    public LocalDnsSettingTests()
    {
        AppPaths.ConfigDirectoryOverride = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(AppPaths.ConfigDirectoryOverride);
    }

    public void Dispose()
    {
        var directory = AppPaths.ConfigDirectoryOverride;
        AppPaths.ConfigDirectoryOverride = null;
        if (directory is null)
        {
            return;
        }
        try
        {
            Directory.Delete(directory, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void ReadSaved_DefaultsToOnWithoutFile()
    {
        Assert.True(LocalDnsSetting.ReadSaved());
    }

    [Fact]
    public void Save_PersistsOnOff()
    {
        LocalDnsSetting.Save(false);
        Assert.False(LocalDnsSetting.ReadSaved());
        Assert.Equal("off", File.ReadAllText(Path.Combine(AppPaths.ConfigDirectory(), "hide-local-dns.txt")));

        LocalDnsSetting.Save(true);
        Assert.True(LocalDnsSetting.ReadSaved());
        Assert.Equal("on", File.ReadAllText(Path.Combine(AppPaths.ConfigDirectory(), "hide-local-dns.txt")));
    }

    [Fact]
    public void Initialize_ReadsSavedValue()
    {
        LocalDnsSetting.Save(false);
        LocalDnsSetting.ResetForTests(true);

        LocalDnsSetting.Initialize();

        Assert.False(LocalDnsSetting.Current);
    }

    [Fact]
    public void Set_SkipsSaveWhenUnchanged()
    {
        LocalDnsSetting.ResetForTests(true);

        LocalDnsSetting.Set(true);

        Assert.False(File.Exists(Path.Combine(AppPaths.ConfigDirectory(), "hide-local-dns.txt")));
    }
}
