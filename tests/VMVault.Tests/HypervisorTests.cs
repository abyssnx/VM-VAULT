using VMVault.Core.Abstractions;
using VMVault.Core.Model;
using VMVault.Hypervisors;

namespace VMVault.Tests;

/// <summary>Records calls instead of running tools (mock tests, no hypervisor required).</summary>
sealed class FakeRunner(Func<IReadOnlyList<string>, ProcessResult> handler) : IProcessRunner
{
    public List<IReadOnlyList<string>> Calls { get; } = new();
    public Task<ProcessResult> RunAsync(string f, IReadOnlyList<string> args, TimeSpan t, CancellationToken ct = default) { Calls.Add(args); return Task.FromResult(handler(args)); }
    public void Launch(string f, IReadOnlyList<string> args) => Calls.Add(args);
}

public class VirtualBoxParserTests
{
    const string Info = """
        name="Lab \"DC\" 01"
        ostype="Windows 2022 (64-bit)"
        UUID="3a45fd5a-fdd8-46d0-9c12-abd7c0592136"
        CfgFile="C:\\Users\\x\\VirtualBox VMs\\Lab DC\\Lab DC.vbox"
        memory=4096
        cpus=2
        VMState="saved"
        "SATA-0-0"="C:\\Users\\x\\VirtualBox VMs\\Lab DC\\disk 1.vdi"
        "SATA-0-0-ImageUUID"="0000"
        "IDE-1-0"="emptydrive"
        nic1="bridged"
        bridgeadapter1="Intel(R) Ethernet"
        macaddress1="080027070D68"
        nic2="intnet"
        intnet2="ad-lab"
        macaddress2="080027AABBCC"
        nic3="none"
        SnapshotName="Base"
        SnapshotName-1="Promovido a DC"
        CurrentSnapshotName="Promovido a DC"
        """;

    [Fact]
    public void Parses_showvminfo()
    {
        var d = VirtualBoxProvider.ParseShowVmInfo(Info, "fallback");
        Assert.Equal("Lab \"DC\" 01", d.Info.Name);
        Assert.Equal(@"C:\Users\x\VirtualBox VMs\Lab DC\Lab DC.vbox", d.ConfigPath);
        Assert.Equal(MachineState.Suspended, d.State);
        Assert.Equal((2, 4096), (d.Info.Cpus!.Value, d.Info.MemoryMb!.Value));
        var disk = Assert.Single(d.Info.Disks);
        Assert.EndsWith("disk 1.vdi", disk.Path);
        Assert.Equal(2, d.Info.Adapters.Count);
        Assert.Equal("08:00:27:07:0D:68", d.Info.Adapters[0].Mac);
        Assert.Equal("ad-lab", d.Info.Adapters[1].Network);
        Assert.Equal(new[] { "Base", "Promovido a DC" }, d.Info.Snapshots);
    }

    [Fact]
    public void Parses_vm_list_with_special_names()
    {
        var list = VirtualBoxProvider.ParseVmList("\"Kali {test} \" {11111111-2222-3333-4444-555555555555}\r\n\"x\" {aaaaaaaa-2222-3333-4444-555555555555}\n").ToList();
        Assert.Equal(2, list.Count);
        Assert.Equal("Kali {test} ", list[0].Name);
    }

    [Theory]
    [InlineData("Name: /VirtualBox/GuestInfo/Net/0/V4/IP, value: 192.168.56.10, timestamp: 1, flags: ")]
    [InlineData("/VirtualBox/GuestInfo/Net/0/V4/IP = '192.168.56.10' @ 2026-01-01T00:00:00Z")]
    public void Parses_guest_ips(string line) => Assert.Equal(["192.168.56.10"], VirtualBoxProvider.ParseGuestIps(line));

    [Fact]
    public async Task Actions_use_argument_list_without_shell_injection()
    {
        var runner = new FakeRunner(_ => new ProcessResult(0, "", "", false));
        var vb = new VirtualBoxProvider(runner, () => new HypervisorOptions { VBoxManagePath = typeof(object).Assembly.Location });
        var evil = "x\" & calc.exe & \"";
        await vb.ExecuteAsync(new Machine { Hypervisor = HypervisorKind.VirtualBox, ExternalId = evil }, MachineAction.ShutdownAcpi);
        Assert.Equal(new[] { "controlvm", evil, "acpipowerbutton" }, runner.Calls.Single());
    }
}

public class VmwareParserTests
{
    [Fact]
    public void Parses_vmx()
    {
        using var dir = new TempDir();
        var vmx = dir.File("Win 11.vmx");
        File.WriteAllText(dir.File("Win 11.vmdk"), "descriptor");
        var text = """
            .encoding = "UTF-8"
            displayName = "Win 11 |22lab|22"
            guestOS = "windows11-64"
            memsize = "8192"
            numvcpus = "4"
            uuid.bios = "56 4d 12 34 56 78 9a bc-de f0 12 34 56 78 9a bc"
            nvme0:0.fileName = "Win 11.vmdk"
            nvme0:0.present = "TRUE"
            sata0:1.fileName = "C:\ISO\win.iso"
            ethernet0.present = "TRUE"
            ethernet0.connectionType = "custom"
            ethernet0.vnet = "VMnet2"
            ethernet0.generatedAddress = "00:0c:29:aa:bb:cc"
            ethernet1.present = "FALSE"
            """;
        var d = VmwareProvider.FromVmx(vmx, text, running: true);
        Assert.Equal("Win 11 \"lab\"", d.Info.Name);
        Assert.Equal("564d123456789abcdef0123456789abc", d.ExternalId);
        Assert.Equal(MachineState.Running, d.State);
        Assert.Equal((4, 8192), (d.Info.Cpus!.Value, d.Info.MemoryMb!.Value));
        var disk = Assert.Single(d.Info.Disks);
        Assert.Equal(10, disk.SizeBytes);
        var nic = Assert.Single(d.Info.Adapters);
        Assert.Equal(("custom", "00:0C:29:AA:BB:CC", "VMnet2"), (nic.Mode, nic.Mac, nic.Network));
    }

    [Fact]
    public void Parses_inventory_running_and_snapshots()
    {
        var inv = VmwareProvider.ParseInventory("vmlist1.config = \"D:\\VMs\\a b\\a b.vmx\"\nvmlist1.DisplayName = \"a\"\nvmlist2.config = \"\"\n").ToList();
        Assert.Equal([@"D:\VMs\a b\a b.vmx"], inv);
        Assert.Equal([@"D:\VMs\x.vmx"], VmwareProvider.ParseRunningList("Total running VMs: 1\r\nD:\\VMs\\x.vmx\r\n").ToList());
        Assert.Equal(["Limpio", "Con AD"], VmwareProvider.ParseSnapshots("Total snapshots: 2\nLimpio\nCon AD\n"));
    }

    [Fact]
    public async Task Missing_vmx_gives_clear_error()
    {
        var runner = new FakeRunner(_ => new ProcessResult(0, "", "", false));
        var vm = new VmwareProvider(runner, () => new HypervisorOptions { VmrunPath = typeof(object).Assembly.Location });
        var ex = await Assert.ThrowsAsync<HypervisorException>(() => vm.ExecuteAsync(new Machine { ConfigPath = @"Z:\no existe\x.vmx" }, MachineAction.Start));
        Assert.Contains(".vmx", ex.Message);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task Absent_hypervisor_is_reported_not_thrown()
    {
        var vm = new VmwareProvider(new FakeRunner(_ => throw new InvalidOperationException()), () => new HypervisorOptions { VmrunPath = @"Z:\nada\vmrun.exe" });
        // Only valid when VMware isn't installed in the default paths; otherwise detection legitimately succeeds.
        if (vm.ToolPath is null) Assert.False((await vm.DetectAsync()).Installed);
    }
}

public class InventorySyncTests
{
    static DiscoveredMachine D(string id, string path, string name = "vm") => new()
    {
        Hypervisor = HypervisorKind.VirtualBox, ExternalId = id, ConfigPath = path, State = MachineState.Off, Info = new DetectedInfo { Name = name },
    };

    [Fact]
    public void Keeps_user_data_and_marks_missing_without_deleting()
    {
        var m = new Machine { Hypervisor = HypervisorKind.VirtualBox, ExternalId = "a", ConfigPath = @"C:\a.vbox", Notes = "notas", Hostname = "dc01", Tags = ["ad"] };
        var gone = new Machine { Hypervisor = HypervisorKind.VirtualBox, ExternalId = "z" };
        var manual = new Machine { Hypervisor = HypervisorKind.Manual, DisplayName = "fÃ­sica" };
        var stored = new List<Machine> { m, gone, manual };

        var r = InventorySync.Merge(stored, HypervisorKind.VirtualBox, [D("a", @"C:\a.vbox", "nuevo nombre"), D("b", @"C:\b.vbox")], DateTime.UtcNow);

        Assert.Equal((1, 1, 1), (r.Added, r.Updated, r.Missing));
        Assert.Equal(4, stored.Count);
        Assert.Equal(("notas", "dc01", "nuevo nombre"), (m.Notes, m.Hostname, m.Name));
        Assert.Equal(MachineState.Missing, gone.State);
        Assert.Equal(MachineState.Unknown, manual.State);
    }

    [Fact]
    public void Moved_machine_matched_by_id_and_reregistered_by_path()
    {
        var moved = new Machine { Hypervisor = HypervisorKind.VirtualBox, ExternalId = "a", ConfigPath = @"C:\old\a.vbox", Notes = "n1" };
        var rereg = new Machine { Hypervisor = HypervisorKind.VirtualBox, ExternalId = "old-uuid", ConfigPath = @"D:\b\b.vbox", Notes = "n2" };
        var stored = new List<Machine> { moved, rereg };
        InventorySync.Merge(stored, HypervisorKind.VirtualBox, [D("a", @"E:\new\a.vbox"), D("new-uuid", @"D:\b\b.vbox")], DateTime.UtcNow);
        Assert.Equal(2, stored.Count);
        Assert.Equal(@"E:\new\a.vbox", moved.ConfigPath);
        Assert.Equal("new-uuid", rereg.ExternalId);
    }

    [Fact]
    public void Clones_with_same_id_become_separate_records()
    {
        var orig = new Machine { Hypervisor = HypervisorKind.VMware, ExternalId = "same", ConfigPath = @"C:\a\a.vmx", Notes = "orig" };
        var stored = new List<Machine> { orig };
        var r = InventorySync.Merge(stored, HypervisorKind.VMware,
            [D("same", @"C:\copy\a.vmx"), D("same", @"C:\a\a.vmx")], DateTime.UtcNow);
        Assert.Equal(2, stored.Count);
        Assert.Equal(@"C:\a\a.vmx", orig.ConfigPath);
        Assert.Equal(1, r.Added);
    }
}

/// <summary>Real-installation tests: read-only (detect + list). Skipped silently when VirtualBox is absent.</summary>
public class VirtualBoxIntegrationTests
{
    [Fact]
    [Trait("Category", "Integration")]
    public async Task Detects_and_lists_real_virtualbox_readonly()
    {
        var vb = new VirtualBoxProvider(new ProcessRunner(), () => new HypervisorOptions());
        if (vb.ToolPath is null) return;
        var status = await vb.DetectAsync();
        Assert.True(status.Installed, status.Message);
        var vms = await vb.ListMachinesAsync();
        Assert.All(vms, v => Assert.False(string.IsNullOrEmpty(v.ExternalId)));
    }
}

public class HyperVTests
{
    const string Json = """
        [{"Id":"6f1e2a3b-0000-4c1d-9e2f-112233445566","Name":"DC01 ñ","State":"Saved","Cpus":2,"MemoryMb":4096,"Path":"C:\\Hyper-V\\DC01","Generation":2,
          "Adapters":[{"Name":"Red","Switch":"Lab","Mac":"00155D010203","Ips":["10.0.0.5","fe80::1"]}],
          "Disks":[{"Controller":"SCSI 0:0","Path":"C:\\Hyper-V\\DC01\\dc01.vhdx"}],"Snapshots":["base"]}]
        """;

    [Fact]
    public void ParsesGetVmJson()
    {
        var vm = Assert.Single(HyperVProvider.ParseVms(Json));
        Assert.Equal(HypervisorKind.HyperV, vm.Hypervisor);
        Assert.Equal("DC01 ñ", vm.Info.Name);
        Assert.Equal(MachineState.Suspended, vm.State);
        Assert.Equal("00:15:5D:01:02:03", vm.Info.Adapters[0].Mac);
        Assert.Equal(["10.0.0.5"], vm.Info.IpAddresses);
        Assert.Equal(["base"], vm.Info.Snapshots);
        Assert.Equal(4096, vm.Info.MemoryMb);
    }

    [Fact]
    public void EmptyAndSingleObjectOutput()
    {
        Assert.Empty(HyperVProvider.ParseVms("[]"));
        Assert.Empty(HyperVProvider.ParseVms(""));
        Assert.Single(HyperVProvider.ParseVms("""{"Id":"6f1e2a3b-0000-4c1d-9e2f-112233445566","Name":"x","State":"Running"}"""));
    }

    [Fact]
    public async Task ActionsOnlyInterpolateAParsedGuid()
    {
        var runner = new FakeRunner(_ => new ProcessResult(0, "", "", false));
        var hv = new HyperVProvider(runner);
        var evil = new Machine { Hypervisor = HypervisorKind.HyperV, ExternalId = @"x'; Remove-Item C: -Recurse; '" };
        await Assert.ThrowsAsync<HypervisorException>(() => hv.ExecuteAsync(evil, MachineAction.Start));
        Assert.Null(await hv.RefreshAsync(evil));
        Assert.Empty(runner.Calls);

        var ok = new Machine { Hypervisor = HypervisorKind.HyperV, ExternalId = "6F1E2A3B-0000-4C1D-9E2F-112233445566" };
        await hv.ExecuteAsync(ok, MachineAction.Suspend);
        Assert.EndsWith("Get-VM -Id '6f1e2a3b-0000-4c1d-9e2f-112233445566'|Save-VM -Confirm:$false", runner.Calls[0][^1]);
    }
}

public class WslDockerTests
{
    [Fact]
    public void ParsesWslListFromUtf16Output()
    {
        // wsl.exe writes UTF-16LE; decoded as UTF-8 it carries NULs between ASCII characters
        var raw = string.Join("\0", "  NAME              STATE           VERSION\r\n* Ubuntu 24.04      Running         2\r\n  docker-desktop    Stopped         2\r\n  kali-linux        Stopped         1\r\n".ToCharArray());
        var list = WslProvider.ParseList(WslProvider.Clean(raw));
        Assert.Equal(2, list.Count);
        Assert.Equal("Ubuntu 24.04", list[0].ExternalId);
        Assert.Equal(MachineState.Running, list[0].State);
        Assert.Equal("WSL 1", list[1].Info.OsType);
        Assert.Equal(["172.20.1.5"], WslProvider.ParseIps("172.20.1.5 fd00::1 \n"));
    }

    [Fact]
    public async Task WslRejectsOptionLikeNames()
    {
        var runner = new FakeRunner(_ => new ProcessResult(0, "", "", false));
        var m = new Machine { Hypervisor = HypervisorKind.Wsl, ExternalId = "--unregister" };
        await Assert.ThrowsAsync<HypervisorException>(() => new WslProvider(runner).ExecuteAsync(m, MachineAction.ShutdownAcpi));
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public void ParsesDockerInspect()
    {
        const string json = """
            [{"Id":"4f2c0a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7","Name":"/web","State":{"Status":"paused"},
              "Config":{"Image":"nginx:alpine"},
              "NetworkSettings":{"Networks":{"lab":{"IPAddress":"172.18.0.2","MacAddress":"02:42:ac:12:00:02"}}}}]
            """;
        var c = Assert.Single(DockerProvider.ParseInspect(json));
        Assert.Equal("web", c.Info.Name);
        Assert.Equal("nginx:alpine", c.Info.OsType);
        Assert.Equal(MachineState.Paused, c.State);
        Assert.Equal(["172.18.0.2"], c.Info.IpAddresses);
        Assert.Equal("02:42:AC:12:00:02", c.Info.Adapters[0].Mac);
    }

    [Fact]
    public async Task DockerRejectsNonHexIds()
    {
        var runner = new FakeRunner(_ => new ProcessResult(0, "", "", false));
        var m = new Machine { Hypervisor = HypervisorKind.Docker, ExternalId = "--privileged" };
        if (DockerProvider.ToolPath is null) return; // the check runs after locating docker
        await Assert.ThrowsAsync<HypervisorException>(() => new DockerProvider(runner).ExecuteAsync(m, MachineAction.Start));
        Assert.Empty(runner.Calls);
    }
}

public class SnapshotTests
{
    static readonly string AnyFile = typeof(object).Assembly.Location;

    [Fact]
    public async Task VirtualBoxSnapshotArguments()
    {
        var runner = new FakeRunner(_ => new ProcessResult(0, "", "", false));
        var vb = new VirtualBoxProvider(runner, () => new HypervisorOptions { VBoxManagePath = AnyFile });
        var m = new Machine { Hypervisor = HypervisorKind.VirtualBox, ExternalId = "3a45fd5a-fdd8-46d0-9c12-abd7c0592136" };
        await vb.TakeSnapshotAsync(m, "  antes del exploit ; rm -rf / ");
        await vb.RestoreSnapshotAsync(m, "base");
        Assert.Equal(["snapshot", m.ExternalId, "take", "antes del exploit ; rm -rf /"], runner.Calls[0]);
        Assert.Equal(["snapshot", m.ExternalId, "restore", "base"], runner.Calls[1]);
    }

    [Fact]
    public async Task VmwareSnapshotArguments()
    {
        var vmx = Path.Combine(Path.GetTempPath(), $"vmvault-test-{Guid.NewGuid():N}.vmx");
        File.WriteAllText(vmx, "displayName = \"t\"");
        try
        {
            var runner = new FakeRunner(_ => new ProcessResult(0, "", "", false));
            var vm = new VmwareProvider(runner, () => new HypervisorOptions { VmrunPath = AnyFile });
            var m = new Machine { Hypervisor = HypervisorKind.VMware, ConfigPath = vmx };
            await vm.RestoreSnapshotAsync(m, "limpio");
            Assert.Equal(["-T", "ws", "revertToSnapshot", vmx, "limpio"], runner.Calls[0]);
        }
        finally { File.Delete(vmx); }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("--delete")]
    [InlineData("a\nb")]
    public async Task RejectsBadSnapshotNames(string name)
    {
        var runner = new FakeRunner(_ => new ProcessResult(0, "", "", false));
        var vb = new VirtualBoxProvider(runner, () => new HypervisorOptions { VBoxManagePath = AnyFile });
        var m = new Machine { Hypervisor = HypervisorKind.VirtualBox, ExternalId = "3a45fd5a-fdd8-46d0-9c12-abd7c0592136" };
        await Assert.ThrowsAsync<HypervisorException>(() => vb.TakeSnapshotAsync(m, name));
        Assert.Empty(runner.Calls);
    }
}
