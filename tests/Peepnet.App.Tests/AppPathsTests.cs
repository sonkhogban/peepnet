using Peepnet.App;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class AppPathsTests : IDisposable
{
    private readonly string _configDirectory;
    private readonly string _sessionDirectory;

    public AppPathsTests()
    {
        _configDirectory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid().ToString("N"));
        _sessionDirectory = Path.Combine(_configDirectory, "sessions");
        Directory.CreateDirectory(_sessionDirectory);
        AppPaths.ConfigDirectoryOverride = _configDirectory;
    }

    public void Dispose()
    {
        AppPaths.ConfigDirectoryOverride = null;
        try
        {
            Directory.Delete(_configDirectory, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void SessionDirectory_NoSavedFile_ReturnsHome()
    {
        Assert.Equal(AppPaths.HomeDirectory, AppPaths.SessionDirectory());
    }

    [Fact]
    public void SessionDirectory_SavedFolderExists_ReturnsSavedFolder()
    {
        File.WriteAllText(AppPaths.SessionDirectoryPath, _sessionDirectory);

        Assert.Equal(_sessionDirectory, AppPaths.SessionDirectory());
    }

    [Fact]
    public void SessionDirectory_SavedFolderMissing_ReturnsHome()
    {
        File.WriteAllText(AppPaths.SessionDirectoryPath, Path.Combine(_configDirectory, "deleted"));

        Assert.Equal(AppPaths.HomeDirectory, AppPaths.SessionDirectory());
    }

    [Fact]
    public void SessionDirectory_BlankValue_ReturnsHome()
    {
        File.WriteAllText(AppPaths.SessionDirectoryPath, "   ");

        Assert.Equal(AppPaths.HomeDirectory, AppPaths.SessionDirectory());
    }

    [Fact]
    public void SessionDirectory_RelativeValue_ReturnsHome()
    {
        File.WriteAllText(AppPaths.SessionDirectoryPath, "sessions");

        Assert.Equal(AppPaths.HomeDirectory, AppPaths.SessionDirectory());
    }

    [Fact]
    public void ApplySessionDirectory_ValidFolder_SavesAndReturnsIt()
    {
        var result = AppPaths.ApplySessionDirectory(_sessionDirectory);

        Assert.Equal(_sessionDirectory, result);
        Assert.Equal(_sessionDirectory, File.ReadAllText(AppPaths.SessionDirectoryPath));
        Assert.Equal(_sessionDirectory, AppPaths.SessionDirectory());
    }

    [Fact]
    public void ApplySessionDirectory_Cancelled_ReturnsNullAndKeepsSavedFolder()
    {
        AppPaths.ApplySessionDirectory(_sessionDirectory);

        Assert.Null(AppPaths.ApplySessionDirectory(null));
        Assert.Equal(_sessionDirectory, AppPaths.SessionDirectory());
    }

    [Fact]
    public void ApplySessionDirectory_Whitespace_ReturnsNullAndWritesNothing()
    {
        Assert.Null(AppPaths.ApplySessionDirectory("  "));
        Assert.False(File.Exists(AppPaths.SessionDirectoryPath));
    }

    [Fact]
    public void ApplySessionDirectory_MissingFolder_ReturnsNull()
    {
        Assert.Null(AppPaths.ApplySessionDirectory(Path.Combine(_configDirectory, "missing")));
        Assert.False(File.Exists(AppPaths.SessionDirectoryPath));
    }

    [Fact]
    public void ApplySessionDirectory_ConfigFolderMissing_CreatesItAndSaves()
    {
        AppPaths.ConfigDirectoryOverride = Path.Combine(_configDirectory, "new-config");

        Assert.Equal(_sessionDirectory, AppPaths.ApplySessionDirectory(_sessionDirectory));
        Assert.Equal(_sessionDirectory, AppPaths.SessionDirectory());
    }

    [Fact]
    public void ApplySessionDirectory_HomeFolder_RemembersDefaultChoice()
    {
        Assert.Equal(AppPaths.HomeDirectory, AppPaths.ApplySessionDirectory(AppPaths.HomeDirectory));
        Assert.True(AppPaths.TryGetSavedSessionDirectory(out var directory));
        Assert.Equal(AppPaths.HomeDirectory, directory);
    }

    [Fact]
    public void TryGetSavedSessionDirectory_NoSavedFile_ReturnsFalse()
    {
        Assert.False(AppPaths.TryGetSavedSessionDirectory(out _));
    }

    [Fact]
    public void TryGetSavedSessionDirectory_SavedFolderExists_ReturnsTrueAndFolder()
    {
        AppPaths.ApplySessionDirectory(_sessionDirectory);

        Assert.True(AppPaths.TryGetSavedSessionDirectory(out var directory));
        Assert.Equal(_sessionDirectory, directory);
    }

    [Fact]
    public void TryGetSavedSessionDirectory_SavedFolderMissing_ReturnsFalse()
    {
        File.WriteAllText(AppPaths.SessionDirectoryPath, Path.Combine(_configDirectory, "deleted"));

        Assert.False(AppPaths.TryGetSavedSessionDirectory(out _));
    }

    [Fact]
    public void SameDirectory_TrailingSeparator_TreatedAsSame()
    {
        var folder = Path.Combine(_sessionDirectory, "dumps");

        Assert.True(AppPaths.SameDirectory(folder, folder + Path.DirectorySeparatorChar));
        Assert.True(AppPaths.SameDirectory(folder, folder + Path.AltDirectorySeparatorChar));
    }

    [Fact]
    public void SameDirectory_Null_ReturnsFalse()
    {
        Assert.False(AppPaths.SameDirectory(null, "/a"));
        Assert.False(AppPaths.SameDirectory("/a", null));
    }

    [Fact]
    public void SameDirectory_DifferentFolders_ReturnsFalse()
    {
        Assert.False(AppPaths.SameDirectory(_sessionDirectory, _configDirectory));
    }
}
