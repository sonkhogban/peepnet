using System.Net;
using Avalonia.Headless.XUnit;
using Peepnet.App;
using Peepnet.App.ViewModels;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class MainWindowViewModelTests : IDisposable
{
    public MainWindowViewModelTests()
    {
        AppPaths.ConfigDirectoryOverride = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(AppPaths.ConfigDirectoryOverride);
        Localizer.ResetForTests(Language.Russian);
        ThemeManager.ResetForTests(ThemeMode.Auto);
        TruncationSetting.ResetForTests(false);
        LocalDnsSetting.ResetForTests(true);
    }

    public void Dispose()
    {
        Localizer.ResetForTests(Language.Russian);
        ThemeManager.ResetForTests(ThemeMode.Auto);
        TruncationSetting.ResetForTests(false);
        LocalDnsSetting.ResetForTests(true);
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

    private static ProcessGroupViewModel Group(string processName, int pid)
    {
        return new ProcessGroupViewModel(processName, pid);
    }

    [AvaloniaFact]
    public void CaptureMenuHeader_WithoutSelection_ShowsGenericLabel()
    {
        using var viewModel = new MainWindowViewModel();

        Assert.Equal(Localizer.Get(StringKey.CaptureStart), viewModel.CaptureMenuHeader);
        Assert.False(viewModel.IsRecording);
    }

    [AvaloniaFact]
    public void SelectGroup_MarksGroupAndShowsProcessName()
    {
        using var viewModel = new MainWindowViewModel();
        var firefox = Group("firefox", 42);
        var sshd = Group("sshd", 7);

        viewModel.SelectGroup(firefox);

        Assert.Equal(Localizer.Format(StringKey.CaptureProcess, "firefox"), viewModel.CaptureMenuHeader);
        Assert.True(firefox.IsSelected);
        Assert.False(sshd.IsSelected);

        viewModel.SelectGroup(sshd);

        Assert.False(firefox.IsSelected);
        Assert.True(sshd.IsSelected);
        Assert.Equal(Localizer.Format(StringKey.CaptureProcess, "sshd"), viewModel.CaptureMenuHeader);
    }

    [AvaloniaFact]
    public void ClearSelection_UnmarksGroupAndRestoresHeader()
    {
        using var viewModel = new MainWindowViewModel();
        var firefox = Group("firefox", 42);
        viewModel.SelectGroup(firefox);

        viewModel.ClearSelection();

        Assert.False(firefox.IsSelected);
        Assert.Equal(Localizer.Get(StringKey.CaptureStart), viewModel.CaptureMenuHeader);
    }

    [AvaloniaFact]
    public void SetAppLanguage_SwitchesHeaderAndCheckStates()
    {
        using var viewModel = new MainWindowViewModel();
        viewModel.SelectGroup(Group("firefox", 42));

        viewModel.SetAppLanguageCommand.Execute(Language.English);

        Assert.True(viewModel.IsLanguageEnglish);
        Assert.False(viewModel.IsLanguageRussian);
        Assert.Equal(Localizer.Format(StringKey.CaptureProcess, "firefox"), viewModel.CaptureMenuHeader);
    }

    [AvaloniaFact]
    public void SetTheme_MarksChosenMode()
    {
        using var viewModel = new MainWindowViewModel();

        viewModel.SetThemeCommand.Execute(ThemeMode.Dark);

        Assert.True(viewModel.IsThemeDark);
        Assert.False(viewModel.IsThemeAuto);
        Assert.Equal(ThemeMode.Dark, ThemeManager.Current);
    }

    [AvaloniaFact]
    public void InterfaceMenu_HasAllItemCheckedByDefault()
    {
        using var viewModel = new MainWindowViewModel();

        Assert.Null(viewModel.SelectedInterface);
        var all = Assert.Single(viewModel.InterfaceMenuItems);
        Assert.Equal(Localizer.Get(StringKey.InterfaceAll), all.Header as string);
        Assert.True(all.IsChecked);
        Assert.Equal(viewModel.SetInterfaceCommand, all.Command);
    }

    [AvaloniaFact]
    public void SetInterface_ShowsInterfaceInHeaderAndStatus()
    {
        using var viewModel = new MainWindowViewModel();

        viewModel.SetInterfaceCommand.Execute("eth0");

        Assert.Equal("eth0", viewModel.SelectedInterface);
        Assert.Equal(Localizer.Format(StringKey.CaptureInterfaceOnly, "eth0"), viewModel.CaptureMenuHeader);
        Assert.Contains(Localizer.Format(StringKey.StatusInterface, "eth0"), viewModel.StatusText);
    }

    [AvaloniaFact]
    public void SetInterface_WithGroup_ShowsProcessAndInterface()
    {
        using var viewModel = new MainWindowViewModel();
        viewModel.SetInterfaceCommand.Execute("eth0");
        viewModel.SelectGroup(Group("firefox", 42));

        Assert.Equal(Localizer.Format(StringKey.CaptureInterface, "firefox", "eth0"), viewModel.CaptureMenuHeader);
    }

    [AvaloniaFact]
    public void SetInterface_BackToAll_ClearsHeader()
    {
        using var viewModel = new MainWindowViewModel();
        viewModel.SetInterfaceCommand.Execute("eth0");

        viewModel.SetInterfaceCommand.Execute(null);

        Assert.Null(viewModel.SelectedInterface);
        Assert.Equal(Localizer.Get(StringKey.CaptureStart), viewModel.CaptureMenuHeader);
    }

    [AvaloniaFact]
    public void SetInterface_ClearsGroupSelection()
    {
        using var viewModel = new MainWindowViewModel();
        var firefox = Group("firefox", 42);
        viewModel.SelectGroup(firefox);

        viewModel.SetInterfaceCommand.Execute("eth0");

        Assert.False(firefox.IsSelected);
        Assert.Null(viewModel.SelectedGroup);
    }

    [AvaloniaFact]
    public void Refilter_AfterSearchClear_RestoresGroups()
    {
        using var viewModel = new MainWindowViewModel();
        viewModel.AddRow(Record("firefox", 42, "10.0.2.15", "93.184.216.34", 443), DateTime.Now);
        viewModel.AddRow(Record("dockerd", 99, "172.17.0.1", "172.17.0.5", 80), DateTime.Now);

        Assert.Equal(2, viewModel.Groups.Count);

        viewModel.SearchText = "nomatch";

        Assert.Empty(viewModel.Groups);

        viewModel.SearchText = string.Empty;

        Assert.Equal(2, viewModel.Groups.Count);
        Assert.Contains(viewModel.Groups, group => group.ProcessName == "firefox");
        Assert.Contains(viewModel.Groups, group => group.ProcessName == "dockerd");
        Assert.All(viewModel.Groups, group => Assert.Single(group.Rows));
    }

    [AvaloniaFact]
    public void SetInterface_FiltersGroupsAndRestoresAll()
    {
        var resolver = new ConnectionInterfaceResolver();
        resolver.Update(new[]
        {
            new InterfaceSnapshot("lo", true, Array.Empty<InterfaceNetwork>(), false),
            new InterfaceSnapshot(
                "eth0",
                false,
                new[] { new InterfaceNetwork(InterfaceSnapshotReader.NetworkOf(IPAddress.Parse("10.0.2.15"), 24), 24) },
                true),
            new InterfaceSnapshot(
                "docker0",
                false,
                new[] { new InterfaceNetwork(InterfaceSnapshotReader.NetworkOf(IPAddress.Parse("172.17.0.1"), 16), 16) },
                false)
        });
        using var viewModel = new MainWindowViewModel(resolver);
        viewModel.AddRow(Record("firefox", 42, "10.0.2.15", "93.184.216.34", 443), DateTime.Now);
        viewModel.AddRow(Record("dockerd", 99, "172.17.0.1", "172.17.0.5", 80), DateTime.Now);

        viewModel.SetInterfaceCommand.Execute("eth0");

        var group = Assert.Single(viewModel.Groups);
        Assert.Equal("firefox", group.ProcessName);
        Assert.Single(group.Rows);

        viewModel.SetInterfaceCommand.Execute("docker0");

        group = Assert.Single(viewModel.Groups);
        Assert.Equal("dockerd", group.ProcessName);
        Assert.Single(group.Rows);

        viewModel.SetInterfaceCommand.Execute(null);

        Assert.Equal(2, viewModel.Groups.Count);
        Assert.All(viewModel.Groups, item => Assert.Single(item.Rows));
    }

    private static ConnectionRecord Record(string processName, int pid, string local, string remote, int remotePort)
    {
        return new ConnectionRecord(
            pid,
            processName,
            "/usr/bin/" + processName,
            ConnectionType.Tcp,
            IPAddress.Parse(local),
            1111,
            IPAddress.Parse(remote),
            remotePort,
            TcpState.Established,
            7);
    }

    private static ConnectionRecord Record(string processName, int pid, long inode, string remote)
    {
        return new ConnectionRecord(
            pid,
            processName,
            "/usr/bin/" + processName,
            ConnectionType.Tcp,
            IPAddress.Parse("10.0.2.15"),
            1111,
            IPAddress.Parse(remote),
            443,
            TcpState.Established,
            inode);
    }

    private static ConnectionEvent Disappeared(ConnectionRecord record)
    {
        return new ConnectionEvent(ConnectionChange.Disappeared, record);
    }

    [AvaloniaFact]
    public void ClosedRow_MarkedClosedAndCounted()
    {
        using var viewModel = new MainWindowViewModel();
        var start = DateTime.Now;
        viewModel.AddRow(Record("firefox", 42, 7, "93.184.216.34"), start);
        viewModel.AddRow(Record("firefox", 42, 8, "93.184.216.35"), start);

        viewModel.ApplyEvents(new[] { Disappeared(Record("firefox", 42, 7, "93.184.216.34")) }, start.AddSeconds(1));

        var group = Assert.Single(viewModel.Groups);
        Assert.Equal(2, group.Rows.Count);
        var closedRow = group.Rows.Single(row => row.Record.Inode == 7);
        Assert.True(closedRow.IsRemoved);
        Assert.Equal(Localizer.Get(StringKey.StateClosed), closedRow.StateText);
        Assert.Equal(start.AddSeconds(1).ToString("yyyy-MM-dd HH:mm:ss"), closedRow.ClosedAtText);
        Assert.Contains(Localizer.Format(StringKey.GroupClosedConnections, 2, 1), group.CountText);
        Assert.Contains(Localizer.Format(StringKey.StatusClosedConnections, 2, 1), viewModel.StatusText);
    }

    [AvaloniaFact]
    public void ClosedRow_RetainedTenMinutes_FlashFadesToGray()
    {
        using var viewModel = new MainWindowViewModel();
        var start = DateTime.Now;
        viewModel.AddRow(Record("firefox", 42, 7, "93.184.216.34"), start);

        viewModel.ApplyEvents(new[] { Disappeared(Record("firefox", 42, 7, "93.184.216.34")) }, start);

        viewModel.ApplyEvents(Array.Empty<ConnectionEvent>(), start.AddSeconds(2));
        var row = Assert.Single(Assert.Single(viewModel.Groups).Rows);
        Assert.True(row.IsClosedRecent);
        Assert.True(row.IsRemoved);

        viewModel.ApplyEvents(Array.Empty<ConnectionEvent>(), start.AddSeconds(4));
        row = Assert.Single(Assert.Single(viewModel.Groups).Rows);
        Assert.False(row.IsClosedRecent);
        Assert.True(row.IsRemoved);

        viewModel.ApplyEvents(Array.Empty<ConnectionEvent>(), start.AddMinutes(9).AddSeconds(59));
        Assert.Single(Assert.Single(viewModel.Groups).Rows);

        viewModel.ApplyEvents(Array.Empty<ConnectionEvent>(), start.AddMinutes(10).AddSeconds(1));
        Assert.Empty(viewModel.Groups);
    }

    [AvaloniaFact]
    public void NewRow_GreenFlashLastsThreeSeconds()
    {
        using var viewModel = new MainWindowViewModel();
        var start = DateTime.Now;
        viewModel.AddRow(Record("firefox", 42, 7, "93.184.216.34"), start);

        viewModel.ApplyEvents(Array.Empty<ConnectionEvent>(), start.AddSeconds(2));
        Assert.True(Assert.Single(Assert.Single(viewModel.Groups).Rows).IsNew);

        viewModel.ApplyEvents(Array.Empty<ConnectionEvent>(), start.AddSeconds(4));
        Assert.False(Assert.Single(Assert.Single(viewModel.Groups).Rows).IsNew);
    }

    [AvaloniaFact]
    public void SetTruncation_SavesSettingAndMarksMenuItems()
    {
        using var viewModel = new MainWindowViewModel();
        Assert.False(viewModel.IsTruncationOn);
        Assert.True(viewModel.IsTruncationOff);

        viewModel.SetTruncationCommand.Execute("on");

        Assert.True(viewModel.IsTruncationOn);
        Assert.False(viewModel.IsTruncationOff);
        Assert.Equal("on", File.ReadAllText(Path.Combine(AppPaths.ConfigDirectory(), "truncation.txt")));

        viewModel.SetTruncationCommand.Execute("off");

        Assert.False(viewModel.IsTruncationOn);
        Assert.True(viewModel.IsTruncationOff);
        Assert.Equal("off", File.ReadAllText(Path.Combine(AppPaths.ConfigDirectory(), "truncation.txt")));
    }

    [AvaloniaFact]
    public void ToggleHideLocalDns_SavesSettingAndFlipsState()
    {
        using var viewModel = new MainWindowViewModel();
        Assert.True(viewModel.IsHideLocalDns);

        viewModel.ToggleHideLocalDnsCommand.Execute(null);

        Assert.False(viewModel.IsHideLocalDns);
        Assert.Equal("off", File.ReadAllText(Path.Combine(AppPaths.ConfigDirectory(), "hide-local-dns.txt")));

        viewModel.ToggleHideLocalDnsCommand.Execute(null);

        Assert.True(viewModel.IsHideLocalDns);
        Assert.Equal("on", File.ReadAllText(Path.Combine(AppPaths.ConfigDirectory(), "hide-local-dns.txt")));
    }

    [AvaloniaFact]
    public void ToggleHideLocalDns_On_RemovesExistingLocalDnsRows()
    {
        LocalDnsSetting.ResetForTests(true);
        LocalDnsSetting.Save(false);
        using var viewModel = new MainWindowViewModel();
        viewModel.AddRow(Record("firefox", 42, "10.0.2.15", "93.184.216.34", 443), DateTime.Now);
        viewModel.AddRow(OwnDnsRecord(), DateTime.Now);
        Assert.Equal(2, viewModel.Groups.Count);

        viewModel.ToggleHideLocalDnsCommand.Execute(null);

        var group = Assert.Single(viewModel.Groups);
        Assert.Equal("firefox", group.ProcessName);
    }

    private static ConnectionRecord OwnDnsRecord()
    {
        return new ConnectionRecord(
            Environment.ProcessId,
            "Peepnet.App",
            string.Empty,
            ConnectionType.Udp,
            IPAddress.Parse("127.0.0.1"),
            40000,
            IPAddress.Parse("127.0.0.53"),
            53,
            null,
            555);
    }

    private const string ContainerId = "3f9a2c1b8e7d4c2a9b8d7e6f5a4b3c2d1e0f9a8b7c6d5e4f3a2b1c0d9e8f7a6b";

    private sealed class FakeProc : IProcFileSystem
    {
        private readonly Dictionary<string, string[]> _files = new();
        private readonly Dictionary<string, string[]> _directories = new();

        public void AddFile(string path, params string[] lines) => _files[path] = lines;

        public void RemoveFile(string path) => _files.Remove(path);

        public void AddDirectory(string path, params string[] entryNames) => _directories[path] = entryNames;

        public bool FileExists(string path) => _files.ContainsKey(path);

        public bool DirectoryExists(string path) => _directories.ContainsKey(path);

        public IEnumerable<string> ReadLines(string path) =>
            _files.TryGetValue(path, out var lines) ? lines : Array.Empty<string>();

        public string? ReadLink(string path) => null;

        public IReadOnlyList<string> ListEntryNames(string path) =>
            _directories.TryGetValue(path, out var names) ? names : Array.Empty<string>();
    }

    private MainWindowViewModel BuildVmWithContainerProcess()
    {
        var proc = new FakeProc();
        proc.AddDirectory("/proc", "15214");
        proc.AddFile("/proc/15214/cgroup", "0::/system.slice/docker-" + ContainerId + ".scope");
        var viewModel = new MainWindowViewModel(new ConnectionInterfaceResolver())
        {
            ContainerCgroups = new ContainerCgroups(proc),
            DockerIdNames = new Dictionary<string, string> { [ContainerId] = "dnstest" }
        };
        return viewModel;
    }

    private static ConnectionRecord WgetRecord() =>
        new(
            15214,
            "wget",
            "/usr/bin/wget",
            ConnectionType.Tcp,
            IPAddress.Parse("192.168.100.5"),
            40000,
            IPAddress.Parse("1.2.3.4"),
            443,
            TcpState.Established,
            777);

    [AvaloniaFact]
    public void TransformRecord_ContainerProcess_CollapsedIntoDockerGroup()
    {
        using var viewModel = BuildVmWithContainerProcess();

        var collapsed = viewModel.TransformRecord(WgetRecord());

        Assert.Equal("Docker: dnstest", collapsed.ProcessName);
        Assert.Equal(0, collapsed.Pid);
        Assert.Equal(string.Empty, collapsed.ProcessPath);
        Assert.Equal("15214: wget", collapsed.InnerProcess);
    }

    [AvaloniaFact]
    public void TransformRecord_ProcessDiedAfterEvent_StillCollapsedIntoDockerGroup()
    {
        var proc = new FakeProc();
        proc.AddDirectory("/proc", "15214");
        proc.AddFile("/proc/15214/cgroup", "0::/system.slice/docker-" + ContainerId + ".scope");
        var cgroups = new ContainerCgroups(proc);
        using var viewModel = new MainWindowViewModel(new ConnectionInterfaceResolver())
        {
            ContainerCgroups = cgroups,
            DockerIdNames = new Dictionary<string, string> { [ContainerId] = "dnstest" }
        };
        cgroups.GetContainerId(15214);
        proc.RemoveFile("/proc/15214/cgroup");

        var collapsed = viewModel.TransformRecord(WgetRecord());

        Assert.Equal("Docker: dnstest", collapsed.ProcessName);
        Assert.Equal("15214: wget", collapsed.InnerProcess);
    }

    [AvaloniaFact]
    public void TransformRecord_UnknownContainerName_UsesShortId()
    {
        var proc = new FakeProc();
        proc.AddDirectory("/proc", "15214");
        proc.AddFile("/proc/15214/cgroup", "0::/system.slice/docker-" + ContainerId + ".scope");
        using var viewModel = new MainWindowViewModel(new ConnectionInterfaceResolver())
        {
            ContainerCgroups = new ContainerCgroups(proc)
        };

        var collapsed = viewModel.TransformRecord(WgetRecord());

        Assert.Equal("Docker: " + ContainerId[..12], collapsed.ProcessName);
        Assert.Equal("15214: wget", collapsed.InnerProcess);
    }

    [AvaloniaFact]
    public void TransformRecord_HostProcess_Unchanged()
    {
        using var viewModel = BuildVmWithContainerProcess();
        var firefox = Record("firefox", 42, "10.0.2.15", "93.184.216.34", 443);

        var transformed = viewModel.TransformRecord(firefox);

        Assert.Equal("firefox", transformed.ProcessName);
        Assert.Equal(42, transformed.Pid);
        Assert.Null(transformed.InnerProcess);
    }

    [AvaloniaFact]
    public void OpenDetails_ContainerRow_ShowsInnerProcess()
    {
        using var viewModel = BuildVmWithContainerProcess();
        viewModel.TransformRecord(WgetRecord());
        viewModel.AddRow(new ConnectionRecord(
            0,
            "Docker: dnstest",
            string.Empty,
            ConnectionType.Tcp,
            IPAddress.Parse("192.168.100.1"),
            0,
            IPAddress.Parse("1.2.3.4"),
            443,
            TcpState.Established,
            0,
            "flow:1"), DateTime.Now);
        var row = viewModel.Groups.SelectMany(group => group.Rows).Single();

        viewModel.OpenDetails(row);

        Assert.True(viewModel.HasDetails);
        Assert.True(row.HasContainerInnerProcesses);
        Assert.Equal("15214: wget", row.ContainerInnerProcessesText);
    }

    [AvaloniaFact]
    public void OpenDetails_RegularRow_NoInnerProcessLines()
    {
        using var viewModel = BuildVmWithContainerProcess();
        viewModel.AddRow(Record("firefox", 42, "10.0.2.15", "93.184.216.34", 443), DateTime.Now);
        var row = Assert.Single(Assert.Single(viewModel.Groups).Rows);

        viewModel.OpenDetails(row);

        Assert.True(viewModel.HasDetails);
        Assert.False(row.HasContainerInnerProcesses);
        Assert.Equal(string.Empty, row.ContainerInnerProcessesText);
    }

    [AvaloniaFact]
    public void ShouldHideRecord_SystemResolver_AlwaysHidden()
    {
        LocalDnsSetting.ResetForTests(false);
        using var viewModel = new MainWindowViewModel();
        var resolver = new ConnectionRecord(
            999, "systemd-resolve", string.Empty, ConnectionType.Udp,
            IPAddress.Parse("10.0.2.15"), 40000, IPAddress.Parse("192.168.100.1"), 53,
            null, 555);

        Assert.True(viewModel.ShouldHideRecord(resolver));
        Assert.False(viewModel.ShouldHideRecord(Record("firefox", 42, "10.0.2.15", "93.184.216.34", 443)));
    }

    [AvaloniaFact]
    public void StopRecording_ShowsReasonInStatusAndRestoresMenu()
    {
        using var viewModel = new MainWindowViewModel();

        viewModel.StopRecording("причина остановки");

        Assert.False(viewModel.IsRecording);
        Assert.Equal(Localizer.Get(StringKey.CaptureStart), viewModel.CaptureMenuHeader);
        Assert.Contains(Localizer.Format(StringKey.StatusRecordingStopped, "причина остановки"), viewModel.StatusText);
    }

    [AvaloniaFact]
    public void IsInterfaceGone_OnlyWhenRecordingSelectedInterfaceMissing()
    {
        var devices = new[] { ("eth0", (string?)null), ("docker0", (string?)null) };

        Assert.True(MainWindowViewModel.IsInterfaceGone(true, "eth0", new[] { ("docker0", (string?)null) }));
        Assert.False(MainWindowViewModel.IsInterfaceGone(true, "eth0", devices));
        Assert.False(MainWindowViewModel.IsInterfaceGone(true, null, Array.Empty<(string, string?)>()));
        Assert.False(MainWindowViewModel.IsInterfaceGone(false, "eth0", Array.Empty<(string, string?)>()));
    }

    [AvaloniaFact]
    public void StopRecordingIfInterfaceGone_WithoutRecording_DoesNothing()
    {
        using var viewModel = new MainWindowViewModel();

        viewModel.StopRecordingIfInterfaceGone(Array.Empty<(string, string?)>());

        Assert.DoesNotContain(Localizer.Get(StringKey.StatusRecordingStopped), viewModel.StatusText);
    }

    [AvaloniaFact]
    public void ShouldStopForInterfaceState_OnlyWhenRecordingAndDown()
    {
        Assert.True(MainWindowViewModel.ShouldStopForInterfaceState(true, "eth0", true));
        Assert.False(MainWindowViewModel.ShouldStopForInterfaceState(true, "eth0", false));
        Assert.False(MainWindowViewModel.ShouldStopForInterfaceState(true, "eth0", null));
        Assert.False(MainWindowViewModel.ShouldStopForInterfaceState(true, null, true));
        Assert.False(MainWindowViewModel.ShouldStopForInterfaceState(false, "eth0", true));
    }

    [AvaloniaFact]
    public void StopRecordingIfInterfaceDown_WithoutRecording_DoesNothing()
    {
        using var viewModel = new MainWindowViewModel();

        viewModel.StopRecordingIfInterfaceDown(new Dictionary<string, bool> { ["eth0"] = true });

        Assert.DoesNotContain(Localizer.Get(StringKey.StatusRecordingStopped), viewModel.StatusText);
    }

    [AvaloniaFact]
    public void BuildInterfaceMenuItemHeader_AppendsDownMarkerOnlyWhenDown()
    {
        Assert.Equal(
            "eth0 " + Localizer.Get(StringKey.InterfaceDownMarker),
            MainWindowViewModel.BuildInterfaceMenuItemHeader("eth0", true));
        Assert.Equal("eth0", MainWindowViewModel.BuildInterfaceMenuItemHeader("eth0", false));
    }

    [AvaloniaFact]
    public void InterfaceMenu_MarksDownInterfaces()
    {
        using var viewModel = new MainWindowViewModel();
        viewModel.UpdateInterfaceMenuData(
            new[] { ("eth0", (string?)null), ("veth-test", (string?)null) },
            new Dictionary<string, bool> { ["veth-test"] = true });

        var headers = viewModel.InterfaceMenuItems.Select(item => item.Header?.ToString()).ToList();

        Assert.Equal(Localizer.Get(StringKey.InterfaceAll), headers[0]);
        Assert.Equal("eth0", headers[1]);
        Assert.Equal("veth-test " + Localizer.Get(StringKey.InterfaceDownMarker), headers[2]);
    }

    [AvaloniaFact]
    public void AboutClose_ButtonTextIsImperative()
    {
        Assert.Equal("Закрыть", Localizer.Get(StringKey.AboutClose));
    }

    [AvaloniaFact]
    public void ShouldStopForWriteError_OnlyWhenRecordingAndErrorSet()
    {
        Assert.True(MainWindowViewModel.ShouldStopForWriteError(true, "нет места"));
        Assert.False(MainWindowViewModel.ShouldStopForWriteError(false, "нет места"));
        Assert.False(MainWindowViewModel.ShouldStopForWriteError(true, null));
    }

    [AvaloniaFact]
    public void DiskSpaceWarning_BelowThresholdOnly()
    {
        var below = MainWindowViewModel.DiskSpaceWarning(4L * 1024 * 1024 * 1024);
        Assert.NotNull(below);
        Assert.Equal(Localizer.Format(StringKey.StatusLowDiskSpace, FileSize.Text(4L * 1024 * 1024 * 1024)), below);
        Assert.Null(MainWindowViewModel.DiskSpaceWarning(6L * 1024 * 1024 * 1024));
        Assert.Null(MainWindowViewModel.DiskSpaceWarning(null));
    }

    [AvaloniaFact]
    public void UpdateDiskSpaceWarning_WithoutRecording_ShowsNoWarning()
    {
        using var viewModel = new MainWindowViewModel();
        viewModel.FreeSpaceBytesProvider = _ => 1L * 1024 * 1024 * 1024;

        viewModel.UpdateDiskSpaceWarning();

        Assert.DoesNotContain(Localizer.Get(StringKey.StatusLowDiskSpace), viewModel.StatusText);
    }

    [AvaloniaFact]
    public void FolderSizeWarning_AboveThresholdOnly()
    {
        Assert.NotNull(MainWindowViewModel.FolderSizeWarning(21L * 1024 * 1024 * 1024));
        Assert.Null(MainWindowViewModel.FolderSizeWarning(19L * 1024 * 1024 * 1024));
    }

    [AvaloniaFact]
    public void SumPeepnetFilesSize_CountsOnlyPeepnetFilesInTopFolder()
    {
        var directory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "peepnet-a.csv"), new string('x', 10));
            File.WriteAllText(Path.Combine(directory, "peepnet-b.pcap"), new string('x', 20));
            File.WriteAllText(Path.Combine(directory, "other.txt"), new string('x', 100));
            var sub = Path.Combine(directory, "sub");
            Directory.CreateDirectory(sub);
            File.WriteAllText(Path.Combine(sub, "peepnet-c.csv"), new string('x', 40));

            Assert.Equal(30, MainWindowViewModel.SumPeepnetFilesSize(directory));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [AvaloniaFact]
    public void TryGetFreeSpace_ReturnsValueForExistingPath()
    {
        var free = MainWindowViewModel.TryGetFreeSpace(Path.GetTempPath());

        Assert.NotNull(free);
        Assert.True(free > 0);
    }

    [AvaloniaFact]
    public void AddNotification_CountsUnreadAndBuildsMenu()
    {
        using var viewModel = new MainWindowViewModel();
        viewModel.ClearNotificationsCommand.Execute(null);
        viewModel.MarkNotificationsRead();

        viewModel.AddNotification(isError: true, "ошибка записи");

        Assert.Single(viewModel.Notifications);
        Assert.True(viewModel.Notifications[0].IsError);
        Assert.Equal(Localizer.Format(StringKey.MenuNotificationsCount, 1), viewModel.NotificationsMenuHeader);

        viewModel.MarkNotificationsRead();

        Assert.Equal(Localizer.Get(StringKey.MenuNotifications), viewModel.NotificationsMenuHeader);
    }

    [AvaloniaFact]
    public void NotificationMenu_BuildsRowsSeparatorAndClear()
    {
        using var viewModel = new MainWindowViewModel();
        viewModel.ClearNotificationsCommand.Execute(null);

        Assert.Single(viewModel.NotificationMenuItems);

        viewModel.AddNotification(isError: true, "ошибка");
        viewModel.AddNotification(isError: false, "предупреждение");

        Assert.Equal(4, viewModel.NotificationMenuItems.Count);

        viewModel.ClearNotificationsCommand.Execute(null);

        Assert.Single(viewModel.NotificationMenuItems);
    }

    [AvaloniaFact]
    public void AddNotification_CapsAtHundredEntries()
    {
        using var viewModel = new MainWindowViewModel();
        viewModel.ClearNotificationsCommand.Execute(null);

        for (var index = 0; index < MainWindowViewModel.MaxNotifications + 5; index++)
        {
            viewModel.AddNotification(isError: false, "текст " + index);
        }

        Assert.Equal(MainWindowViewModel.MaxNotifications, viewModel.Notifications.Count);
        Assert.Equal("текст " + (MainWindowViewModel.MaxNotifications + 4), viewModel.Notifications[^1].Text);
    }

    [AvaloniaFact]
    public void StopRecording_AddsErrorNotification()
    {
        using var viewModel = new MainWindowViewModel();
        viewModel.ClearNotificationsCommand.Execute(null);
        viewModel.MarkNotificationsRead();

        viewModel.StopRecording("причина остановки");

        Assert.Single(viewModel.Notifications);
        Assert.True(viewModel.Notifications[0].IsError);
        Assert.Equal(Localizer.Format(StringKey.MenuNotificationsCount, 1), viewModel.NotificationsMenuHeader);
    }

    [AvaloniaFact]
    public void HelpMenuHeaders_ShowLogPathAndDashWithoutSession()
    {
        using var viewModel = new MainWindowViewModel();

        Assert.Equal(Localizer.Format(StringKey.MenuLogPath, DebugLog.Path), viewModel.LogMenuHeader);
        Assert.Equal(Localizer.Format(StringKey.MenuJournalPath, Localizer.Get(StringKey.StateNone)), viewModel.JournalMenuHeader);
    }

    [AvaloniaFact]
    public void JournalMenuHeader_ShowsJournalPathAfterSessionSaved()
    {
        var directory = Path.Combine(Path.GetTempPath(), "peepnet-journal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            AppPaths.ApplySessionDirectory(directory);
            using var viewModel = new MainWindowViewModel();

            Assert.Contains(directory, viewModel.JournalMenuHeader);
            Assert.Contains(".csv", viewModel.JournalMenuHeader);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (IOException)
            {
            }
        }
    }

    [AvaloniaFact]
    public void RecordingFileLabel_NullWithoutRecording()
    {
        using var viewModel = new MainWindowViewModel();

        Assert.Null(viewModel.RecordingFileLabel);
    }

    [AvaloniaFact]
    public async Task OpenLogFolder_PassesLogDirectoryToOpener()
    {
        using var viewModel = new MainWindowViewModel();
        string? opened = null;
        viewModel.FolderOpener = folder =>
        {
            opened = folder;
            return Task.FromResult(true);
        };

        await viewModel.OpenLogFolderCommand.ExecuteAsync(null);

        Assert.Equal(Path.GetDirectoryName(DebugLog.Path), opened);
        Assert.Empty(viewModel.Notifications);
    }

    [AvaloniaFact]
    public async Task OpenJournalFolder_PassesSessionDirectoryToOpener()
    {
        using var viewModel = new MainWindowViewModel();
        string? opened = null;
        viewModel.FolderOpener = folder =>
        {
            opened = folder;
            return Task.FromResult(true);
        };

        await viewModel.OpenJournalFolderCommand.ExecuteAsync(null);

        Assert.Equal(viewModel.SessionDirectory, opened);
    }

    [AvaloniaFact]
    public async Task OpenFolder_Failure_AddsNotificationWithFolder()
    {
        using var viewModel = new MainWindowViewModel();
        viewModel.ClearNotificationsCommand.Execute(null);
        viewModel.FolderOpener = _ => Task.FromResult(false);

        await viewModel.OpenJournalFolderCommand.ExecuteAsync(null);

        Assert.Single(viewModel.Notifications);
        Assert.Equal(
            Localizer.Format(StringKey.NotificationFolderOpenFailed, viewModel.SessionDirectory),
            viewModel.Notifications[0].Text);
    }
}
