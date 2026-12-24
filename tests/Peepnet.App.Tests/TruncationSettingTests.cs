using Peepnet.App;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class TruncationSettingTests : IDisposable
{
    public TruncationSettingTests()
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
    public void ReadSaved_DefaultsToOffWithoutFile()
    {
        Assert.False(TruncationSetting.ReadSaved());
    }

    [Fact]
    public void Save_PersistsOnOff()
    {
        TruncationSetting.Save(true);
        Assert.True(TruncationSetting.ReadSaved());
        Assert.Equal("on", File.ReadAllText(Path.Combine(AppPaths.ConfigDirectory(), "truncation.txt")));

        TruncationSetting.Save(false);
        Assert.False(TruncationSetting.ReadSaved());
        Assert.Equal("off", File.ReadAllText(Path.Combine(AppPaths.ConfigDirectory(), "truncation.txt")));
    }

    [Fact]
    public void Initialize_ReadsSavedValue()
    {
        TruncationSetting.Save(true);
        TruncationSetting.ResetForTests(false);

        TruncationSetting.Initialize();

        Assert.True(TruncationSetting.Current);
    }

    [Fact]
    public void Set_SkipsSaveWhenUnchanged()
    {
        TruncationSetting.ResetForTests(true);

        TruncationSetting.Set(true);

        Assert.False(File.Exists(Path.Combine(AppPaths.ConfigDirectory(), "truncation.txt")));
    }
}
