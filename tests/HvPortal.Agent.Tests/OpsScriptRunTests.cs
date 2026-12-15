using System.Diagnostics;
using System.Text;
using System.Text.Json;
using HvPortal.Contracts.Agent;

namespace HvPortal.Agent.Tests;

/// <summary>
/// 0.9.7: the real operations script (HvPortal.Ops.ps1) run in Windows PowerShell 5.1, as the agent runs it, for the
/// rename of a VM and the boot order. The Hyper-V cmdlets are replaced by stand-ins that keep the VMs in memory; the
/// disk files are real files in a folder of the test, so what is renamed, kept and put back is what the script really
/// does to a file system. Not covered here: what Hyper-V itself answers (docs/verification/real-host-test-plan.md,
/// V97-V101).
/// </summary>
public sealed class OpsScriptRunTests
{
    private static readonly string OpsScript = Path.Combine(AppContext.BaseDirectory, "Ops", "HvPortal.Ops.ps1");

    private const string VmId = "11111111-1111-1111-1111-111111111111";
    private const string OtherId = "22222222-2222-2222-2222-222222222222";

    /// <summary>Stand-ins for the Hyper-V module: VMs, their drives, checkpoints, disk parents and firmware in memory.</summary>
    private const string Stubs = """
        $ErrorActionPreference = 'Stop'
        class HardDiskDrive { [string]$ControllerType; [int]$ControllerNumber; [int]$ControllerLocation; [string]$Path }
        class DvdDrive { [string]$ControllerType; [int]$ControllerNumber; [int]$ControllerLocation; [string]$Path }
        class VMNetworkAdapter { [string]$Id; [string]$Name; [string]$SwitchName }
        $global:disks = $env:HVP_TEST_DISKS
        $global:log = New-Object System.Collections.Generic.List[string]
        $global:vms = New-Object System.Collections.ArrayList
        $global:drives = @{}
        $global:parents = @{}
        $global:snapshots = @{}
        $global:firmware = @{}
        $global:bios = @('CD', 'IDE', 'LegacyNetworkAdapter', 'Floppy')
        $global:failAttach = ''
        function Add-Vm([string]$id, [string]$name, [string]$state, [int]$generation = 2) {
            $vm = [pscustomobject]@{ Id = [guid]$id; Name = $name; State = $state; Generation = $generation; IsClustered = $false; ReplicationState = 'Disabled'
                Notes = ''; Version = '10.0'; ConfigurationLocation = $global:disks; AutomaticStartAction = 'Nothing'; AutomaticStartDelay = 0
                AutomaticStopAction = 'Save'; CheckpointType = 'Production' }
            [void]$global:vms.Add($vm)
            $global:drives[$id] = New-Object System.Collections.ArrayList
            return $vm
        }
        # A disk of a VM; the file is created unless $file is $false.
        function Add-Disk([string]$id, [int]$location, [string]$name, [bool]$file = $true) {
            $d = [HardDiskDrive]::new(); $d.ControllerType = 'SCSI'; $d.ControllerNumber = 0; $d.ControllerLocation = $location
            $d.Path = Join-Path $global:disks $name
            if ($file -and -not (Test-Path -LiteralPath $d.Path)) { [IO.File]::WriteAllText($d.Path, $name) }
            [void]$global:drives[$id].Add($d)
            return $d
        }
        function Import-Module { }
        function Get-VM {
            [CmdletBinding()] param($Id, $Name)
            foreach ($v in $global:vms) {
                if ($PSBoundParameters.ContainsKey('Id') -and $v.Id -ne $Id) { continue }
                if ($PSBoundParameters.ContainsKey('Name') -and $v.Name -ne $Name) { continue }
                $v
            }
        }
        function Rename-VM { [CmdletBinding()] param($VM, $NewName) $global:log.Add("Rename-VM $($VM.Name) -> $NewName"); $VM.Name = $NewName }
        function Get-VMSnapshot { [CmdletBinding()] param($VM) if ($global:snapshots["$($VM.Id)"]) { 'checkpoint' } }
        function Get-VMHardDiskDrive { [CmdletBinding()] param($VM) $global:drives["$($VM.Id)"] }
        function Get-VHD { [CmdletBinding()] param($Path) [pscustomobject]@{ ParentPath = $global:parents[(Split-Path -Path $Path -Leaf)]; Size = 1GB } }
        function Set-VMHardDiskDrive {
            [CmdletBinding()] param($VMHardDiskDrive, $Path)
            $leaf = Split-Path -Path $Path -Leaf
            if ($global:failAttach -and $leaf -eq $global:failAttach) { throw "Hyper-V refused $leaf." }
            if (-not (Test-Path -LiteralPath $Path)) { throw "The file $Path does not exist." }
            $VMHardDiskDrive.Path = $Path
            $global:log.Add("attach $($VMHardDiskDrive.ControllerType) $($VMHardDiskDrive.ControllerNumber):$($VMHardDiskDrive.ControllerLocation) $leaf")
        }
        function Get-VMFirmware { [CmdletBinding()] param($VM) [pscustomobject]@{ BootOrder = $global:firmware["$($VM.Id)"]; SecureBoot = 'On'; SecureBootTemplate = 'MicrosoftWindows' } }
        function Set-VMFirmware {
            [CmdletBinding()] param($VM, $BootOrder, $EnableSecureBoot, $SecureBootTemplate)
            if ($PSBoundParameters.ContainsKey('BootOrder')) { $global:firmware["$($VM.Id)"] = @($BootOrder); $global:log.Add('Set-VMFirmware -BootOrder') }
        }
        function Get-VMBios { [CmdletBinding()] param($VM) [pscustomobject]@{ StartupOrder = $global:bios } }
        function Set-VMBios { [CmdletBinding()] param($VM, $StartupOrder) $global:bios = @($StartupOrder | ForEach-Object { "$_" }); $global:log.Add('Set-VMBios -StartupOrder') }
        function Get-VMMemory { [CmdletBinding()] param($VM) [pscustomobject]@{ Startup = 1GB; DynamicMemoryEnabled = $false; Minimum = 512MB; Maximum = 1GB; Buffer = 20; Priority = 50 } }
        function Get-VMProcessor { [CmdletBinding()] param($VM) [pscustomobject]@{ Count = 2; Reserve = 0; Maximum = 100; RelativeWeight = 100 } }
        function Get-VMSecurity { [CmdletBinding()] param($VM) [pscustomobject]@{ TpmEnabled = $false } }
        function Get-VMDvdDrive { [CmdletBinding()] param($VM) }
        function Get-VMNetworkAdapter { [CmdletBinding()] param($VM) }
        function Boot([string]$type, [string]$description, $device) { [pscustomobject]@{ BootType = $type; Description = $description; Device = $device } }

        """;

    /// <summary>Runs the script with one request and prints what the stand-ins and the folder look like afterwards.</summary>
    private const string RunAndReport = """

        $response = & $env:HVP_TEST_OPS -RequestJson ([IO.File]::ReadAllText($env:HVP_TEST_REQUEST))
        "RESPONSE $response"
        foreach ($v in $global:vms) { "VM $($v.Name)" }
        foreach ($d in $global:drives[$env:HVP_TEST_VM]) { "DRIVE $(Split-Path -Path $d.Path -Leaf)" }
        foreach ($l in $global:log) { "LOG $l" }
        Get-ChildItem -LiteralPath $global:disks | Sort-Object Name | ForEach-Object { "FILE $($_.Name)" }
        "BOOT " + ((@($global:firmware[$env:HVP_TEST_VM]) | ForEach-Object { $_.Description }) -join ' > ')
        "BIOS " + ($global:bios -join ' > ')
        """;

    private sealed record Outcome(bool Ok, string? Error, string[] Applied, JsonElement Result, string[] Lines)
    {
        public string[] Of(string prefix) => [.. Lines.Where(l => l.StartsWith(prefix + " ", StringComparison.Ordinal)).Select(l => l[(prefix.Length + 1)..])];
    }

    private static Outcome Run(string setup, string op, object args, string[]? storageFolders = null)
    {
        var work = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "ops-run-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var disks = Directory.CreateDirectory(Path.Combine(work, "Virtual Hard Disks")).FullName;
            var request = Path.Combine(work, "request.json");
            File.WriteAllText(request, JsonSerializer.Serialize(new { op, args, storageFolders = storageFolders ?? [] }, AgentProtocol.Json), new UTF8Encoding(false));
            var script = Path.Combine(work, "run.ps1");
            File.WriteAllText(script, Stubs + setup.Replace("{disks}", disks.Replace("'", "''")) + RunAndReport, new UTF8Encoding(true));

            var ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            Assert.True(File.Exists(ps), ps);
            var psi = new ProcessStartInfo(ps) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = work };
            foreach (var a in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script })
            {
                psi.ArgumentList.Add(a);
            }
            psi.Environment["HVP_TEST_OPS"] = OpsScript;
            psi.Environment["HVP_TEST_REQUEST"] = request;
            psi.Environment["HVP_TEST_DISKS"] = disks;
            psi.Environment["HVP_TEST_VM"] = VmId;
            // As on a host: Windows PowerShell with its own modules (see InstallerScriptTests).
            psi.Environment.Remove("PSModulePath");
            var errors = new StringBuilder();
            using var process = new Process { StartInfo = psi };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    lock (errors)
                    {
                        errors.AppendLine(e.Data);
                    }
                }
            };
            process.Start();
            process.BeginErrorReadLine();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            string all;
            lock (errors)
            {
                all = output + errors;
            }
            Assert.True(process.ExitCode == 0, all);
            var lines = output.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToArray();
            var response = lines.FirstOrDefault(l => l.StartsWith("RESPONSE {", StringComparison.Ordinal));
            Assert.True(response is not null, all);
            using var doc = JsonDocument.Parse(response!["RESPONSE ".Length..]);
            var root = doc.RootElement;
            return new Outcome(root.GetProperty("ok").GetBoolean(),
                root.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null,
                [.. root.GetProperty("applied").EnumerateArray().Select(x => x.GetString()!)],
                root.GetProperty("result").Clone(), lines);
        }
        finally
        {
            try
            {
                Directory.Delete(work, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Left next to the test binaries (a file still held for an instant by the antivirus).
            }
        }
    }

    /// <summary>
    /// "web 01", off: the disk the portal created (web_01.vhdx), one named by hand with the name as it is, one added by the
    /// portal later, one without the name, one whose name only starts alike, and one another VM also uses.
    /// </summary>
    private const string WebVm = $$"""
        [void](Add-Vm '{{VmId}}' 'web 01' 'Off')
        [void](Add-Vm '{{OtherId}}' 'db' 'Running')
        [void](Add-Disk '{{VmId}}' 0 'web_01.vhdx')
        [void](Add-Disk '{{VmId}}' 1 'web 01-data.vhdx')
        [void](Add-Disk '{{VmId}}' 2 'web_01_20260101120000.vhdx')
        [void](Add-Disk '{{VmId}}' 3 'data.vhdx')
        [void](Add-Disk '{{VmId}}' 4 'web_011.vhdx')
        [void](Add-Disk '{{VmId}}' 5 'web_01-shared.vhdx')
        [void](Add-Disk '{{OtherId}}' 0 'web_01-shared.vhdx')
        [void](Add-Disk '{{OtherId}}' 1 'db.vhdx')

        """;

    private static object Rename(string newName, bool files) => new { vmId = VmId, newName, renameFiles = files };

    [Fact]
    public void Rename_with_files_renames_only_the_disks_that_carry_the_name_and_attaches_them_again()
    {
        var r = Run(WebVm, "RenameVm", Rename("app (prod)", true));
        Assert.True(r.Ok, r.Error);
        Assert.Equal(["app (prod)", "db"], r.Of("VM"));
        // The portal's form of the name in file names: what is not a letter, a digit, '_', '.' or '-' becomes '_'.
        Assert.Equal(["app__prod_.vhdx", "app__prod_-data.vhdx", "app__prod__20260101120000.vhdx", "data.vhdx", "web_011.vhdx", "web_01-shared.vhdx"], r.Of("DRIVE"));
        Assert.Equal(["app__prod_-data.vhdx", "app__prod_.vhdx", "app__prod__20260101120000.vhdx", "data.vhdx", "db.vhdx", "web_01-shared.vhdx", "web_011.vhdx"],
            r.Of("FILE").Order(StringComparer.Ordinal).ToArray());
        // Each renamed file is attached again where it was.
        Assert.Contains("attach SCSI 0:0 app__prod_.vhdx", r.Of("LOG"));
        Assert.Contains("attach SCSI 0:1 app__prod_-data.vhdx", r.Of("LOG"));
        Assert.Contains("attach SCSI 0:2 app__prod__20260101120000.vhdx", r.Of("LOG"));
        Assert.Equal(3, r.Of("LOG").Count(l => l.StartsWith("attach", StringComparison.Ordinal)));

        Assert.Equal("app (prod)", r.Result.GetProperty("name").GetString());
        Assert.Equal("web 01", r.Result.GetProperty("previousName").GetString());
        var renamed = r.Result.GetProperty("renamed").EnumerateArray().Select(x => Path.GetFileName(x.GetProperty("from").GetString()) + ">" + Path.GetFileName(x.GetProperty("to").GetString())).ToArray();
        Assert.Equal(["web_01.vhdx>app__prod_.vhdx", "web 01-data.vhdx>app__prod_-data.vhdx", "web_01_20260101120000.vhdx>app__prod__20260101120000.vhdx"], renamed);
        // The others are reported with the reason, never silently skipped.
        var kept = r.Result.GetProperty("kept").EnumerateArray().Select(x => x.GetString()!).ToArray();
        Assert.Equal(3, kept.Length);
        Assert.Contains(kept, k => k.Contains("data.vhdx (the name of the VM is not in the file name)", StringComparison.Ordinal));
        Assert.Contains(kept, k => k.Contains("web_011.vhdx (the name of the VM is not in the file name)", StringComparison.Ordinal));
        Assert.Contains(kept, k => k.Contains("web_01-shared.vhdx (used by another VM or by a differencing disk)", StringComparison.Ordinal));
        Assert.Equal("renamed", r.Applied[0]);
        Assert.Equal(4, r.Applied.Length);
    }

    [Fact]
    public void Only_the_name_is_changed_when_the_files_are_not_asked_for_also_while_the_vm_runs()
    {
        var r = Run(WebVm.Replace("'web 01' 'Off'", "'web 01' 'Running'"), "RenameVm", Rename("app", false));
        Assert.True(r.Ok, r.Error);
        Assert.Equal(["app", "db"], r.Of("VM"));
        Assert.Equal(["web_01.vhdx", "web 01-data.vhdx", "web_01_20260101120000.vhdx", "data.vhdx", "web_011.vhdx", "web_01-shared.vhdx"], r.Of("DRIVE"));
        Assert.DoesNotContain(r.Of("LOG"), l => l.StartsWith("attach", StringComparison.Ordinal));
        Assert.Equal(0, r.Result.GetProperty("renamed").GetArrayLength());
        Assert.Equal(["renamed"], r.Applied);
    }

    [Fact]
    public void A_failure_half_way_puts_the_files_and_the_name_back()
    {
        // Hyper-V refuses the second disk: the first one (already renamed and attached) and the name go back.
        var r = Run(WebVm + "$global:failAttach = 'app-data.vhdx'\r\n", "RenameVm", Rename("app", true));
        Assert.False(r.Ok);
        Assert.Contains("the VM and its files have their previous names again", r.Error, StringComparison.Ordinal);
        Assert.Contains("Hyper-V refused app-data.vhdx.", r.Error, StringComparison.Ordinal);
        Assert.Equal(["web 01", "db"], r.Of("VM"));
        Assert.Equal(["web_01.vhdx", "web 01-data.vhdx", "web_01_20260101120000.vhdx", "data.vhdx", "web_011.vhdx", "web_01-shared.vhdx"], r.Of("DRIVE"));
        Assert.Equal(["data.vhdx", "db.vhdx", "web 01-data.vhdx", "web_01-shared.vhdx", "web_01.vhdx", "web_011.vhdx", "web_01_20260101120000.vhdx"],
            r.Of("FILE").Order(StringComparer.Ordinal).ToArray());
        // Nothing is reported as applied: the job is a plain failure, not a partial change.
        Assert.Empty(r.Applied);
    }

    [Theory]
    [InlineData("'web 01' 'Off'|'web 01' 'Running'", "app", "invalid_state:")]
    [InlineData("'web 01' 'Off'|'web 01' 'Saved'", "app", "invalid_state:")]
    [InlineData("|$global:snapshots['11111111-1111-1111-1111-111111111111'] = 1", "app", "vm_has_checkpoints:")]
    [InlineData("|$global:vms[0].IsClustered = $true", "app", "vm_clustered:")]
    [InlineData("|$global:vms[0].ReplicationState = 'Replicating'", "app", "vm_replicated:")]
    [InlineData("|[IO.File]::WriteAllText((Join-Path $global:disks 'app-data.vhdx'), 'x')", "app", "file_exists:")]
    [InlineData("|", "DB", "vm_name_exists:")]
    [InlineData("|", "web 01", "The VM already has this name.")]
    public void Nothing_is_touched_when_a_check_fails(string change, string newName, string expected)
    {
        var parts = change.Split('|');
        var setup = parts[0].Length > 0 ? WebVm.Replace(parts[0], parts[1]) : WebVm + parts[1] + "\r\n";
        var r = Run(setup, "RenameVm", Rename(newName, true));
        Assert.False(r.Ok);
        Assert.Contains(expected, r.Error, StringComparison.Ordinal);
        Assert.Equal("web 01", r.Of("VM")[0]);
        Assert.Equal(["web_01.vhdx", "web 01-data.vhdx", "web_01_20260101120000.vhdx", "data.vhdx", "web_011.vhdx", "web_01-shared.vhdx"], r.Of("DRIVE"));
        Assert.Empty(r.Of("LOG"));
        Assert.Empty(r.Applied);
        Assert.Contains("web_01.vhdx", r.Of("FILE"));
    }

    [Fact]
    public void Disks_outside_the_allowed_folders_missing_or_parents_of_other_disks_keep_their_name()
    {
        // The host is restricted to another folder: no disk of the VM may be touched, the VM is renamed all the same.
        var restricted = Run(WebVm, "RenameVm", Rename("app", true), [@"Z:\Allowed"]);
        Assert.True(restricted.Ok, restricted.Error);
        Assert.Equal("app", restricted.Of("VM")[0]);
        Assert.Contains("web_01.vhdx", restricted.Of("FILE"));
        Assert.Equal(0, restricted.Result.GetProperty("renamed").GetArrayLength());
        Assert.Contains(restricted.Result.GetProperty("kept").EnumerateArray().Select(x => x.GetString()!), k => k.Contains("web_01.vhdx (outside the folders the portal may use", StringComparison.Ordinal));

        // A file that is not there, and the parent of a differencing disk of the same VM (the child records its path).
        var setup = $"""
            [void](Add-Vm '{VmId}' 'web' 'Off')
            [void](Add-Disk '{VmId}' 0 'web.vhdx')
            [void](Add-Disk '{VmId}' 1 'web-child.vhdx')
            [void](Add-Disk '{VmId}' 2 'web-gone.vhdx' $false)
            $global:parents['web-child.vhdx'] = (Join-Path $global:disks 'web.vhdx')

            """;
        var r = Run(setup, "RenameVm", Rename("app", true));
        Assert.True(r.Ok, r.Error);
        Assert.Equal(["web.vhdx", "app-child.vhdx", "web-gone.vhdx"], r.Of("DRIVE"));
        var kept = r.Result.GetProperty("kept").EnumerateArray().Select(x => x.GetString()!).ToArray();
        Assert.Contains(kept, k => k.Contains("web.vhdx (used by another VM or by a differencing disk)", StringComparison.Ordinal));
        Assert.Contains(kept, k => k.Contains("web-gone.vhdx (file not found)", StringComparison.Ordinal));
    }

    private const string BootVm = $$"""
        $vm = Add-Vm '{{VmId}}' 'web' 'Off'
        $disk = Add-Disk '{{VmId}}' 0 'web.vhdx'
        $dvd = [DvdDrive]::new(); $dvd.ControllerType = 'SCSI'; $dvd.ControllerNumber = 0; $dvd.ControllerLocation = 1; $dvd.Path = 'D:\ISO\win.iso'
        $nic = [VMNetworkAdapter]::new(); $nic.Id = 'Microsoft:11111111-1111-1111-1111-111111111111\AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE'; $nic.Name = 'Network Adapter'; $nic.SwitchName = 'vSwitch'
        $global:firmware['{{VmId}}'] = @(
            (Boot 'File' 'Windows Boot Manager' $disk), (Boot 'File' 'ubuntu' $disk), (Boot 'Drive' 'EFI SCSI Device' $disk),
            (Boot 'Drive' 'EFI SCSI Device DVD' $dvd), (Boot 'Network' 'EFI Network' $nic))

        """;

    private static readonly string[] BootKeys =
        ["File:File:SCSI:0:0", "File:File:SCSI:0:0#2", "Drive:HardDisk:SCSI:0:0", "Drive:Dvd:SCSI:0:1", "Network:Network:AAAAAAAABBBBCCCCDDDDEEEEEEEEEEEE"];

    [Fact]
    public void The_boot_order_is_read_with_a_key_per_entry_and_reordered_with_the_objects_hyper_v_returned()
    {
        var read = Run(BootVm, "GetVmConfig", new { vmId = VmId });
        Assert.True(read.Ok, read.Error);
        var entries = read.Result.GetProperty("bootOrder").EnumerateArray().ToArray();
        Assert.Equal(BootKeys, entries.Select(e => e.GetProperty("key").GetString()!).ToArray());
        Assert.Equal(["File", "File", "HardDisk", "Dvd", "Network"], entries.Select(e => e.GetProperty("type").GetString()!).ToArray());
        Assert.Equal("Windows Boot Manager", entries[0].GetProperty("description").GetString());
        Assert.Equal("SCSI 0:1", entries[3].GetProperty("device").GetString());
        Assert.Equal(@"D:\ISO\win.iso", entries[3].GetProperty("path").GetString());
        Assert.Equal("Network Adapter", entries[4].GetProperty("device").GetString());
        Assert.Equal("vSwitch", entries[4].GetProperty("path").GetString());
        // The keys the gateway accepts are the keys the agent makes.
        Assert.True(HvPortal.Contracts.HyperV.OperationValidation.IsValidBootOrder(BootKeys));

        string[] wanted = [BootKeys[4], BootKeys[3], BootKeys[1], BootKeys[0], BootKeys[2]];
        var set = Run(BootVm, "SetVmConfig", new { vmId = VmId, bootOrder = wanted });
        Assert.True(set.Ok, set.Error);
        Assert.Equal(["bootOrder"], set.Applied);
        Assert.Equal("EFI Network > EFI SCSI Device DVD > ubuntu > Windows Boot Manager > EFI SCSI Device", set.Of("BOOT").Single());
        // The answer is the configuration read again from the host, in the new order.
        Assert.Equal(BootKeys[4], set.Result.GetProperty("bootOrder")[0].GetProperty("key").GetString());
    }

    [Theory]
    [InlineData("File:File:SCSI:0:0,File:File:SCSI:0:0#2,Drive:HardDisk:SCSI:0:0,Drive:Dvd:SCSI:0:1")]
    [InlineData("File:File:SCSI:0:0,File:File:SCSI:0:0#2,Drive:HardDisk:SCSI:0:0,Drive:Dvd:SCSI:0:1,Drive:Dvd:SCSI:0:9")]
    [InlineData("File:File:SCSI:0:0,File:File:SCSI:0:0,Drive:HardDisk:SCSI:0:0,Drive:Dvd:SCSI:0:1,Network:Network:AAAAAAAABBBBCCCCDDDDEEEEEEEEEEEE")]
    public void An_order_that_does_not_name_exactly_the_entries_of_the_vm_changes_nothing(string keys)
    {
        var r = Run(BootVm, "SetVmConfig", new { vmId = VmId, bootOrder = keys.Split(',') });
        Assert.False(r.Ok);
        Assert.Contains("boot_order_changed:", r.Error, StringComparison.Ordinal);
        Assert.Empty(r.Of("LOG"));
        Assert.Empty(r.Applied);
        Assert.Equal("Windows Boot Manager > ubuntu > EFI SCSI Device > EFI SCSI Device DVD > EFI Network", r.Of("BOOT").Single());
    }

    [Fact]
    public void Generation_1_reorders_the_four_devices_of_the_bios()
    {
        var setup = $"[void](Add-Vm '{VmId}' 'old' 'Off' 1)\r\n";
        var read = Run(setup, "GetVmConfig", new { vmId = VmId });
        Assert.True(read.Ok, read.Error);
        Assert.Equal(["CD", "IDE", "LegacyNetworkAdapter", "Floppy"], read.Result.GetProperty("bootOrder").EnumerateArray().Select(e => e.GetProperty("key").GetString()!).ToArray());
        Assert.Equal("IDE", read.Result.GetProperty("bootOrder")[1].GetProperty("type").GetString());

        var set = Run(setup, "SetVmConfig", new { vmId = VmId, bootOrder = new[] { "IDE", "CD", "Floppy", "LegacyNetworkAdapter" } });
        Assert.True(set.Ok, set.Error);
        Assert.Equal("IDE > CD > Floppy > LegacyNetworkAdapter", set.Of("BIOS").Single());
        Assert.Contains("Set-VMBios -StartupOrder", set.Of("LOG"));

        var short3 = Run(setup, "SetVmConfig", new { vmId = VmId, bootOrder = new[] { "IDE", "CD", "Floppy" } });
        Assert.False(short3.Ok);
        Assert.Contains("boot_order_changed:", short3.Error, StringComparison.Ordinal);
        Assert.Equal("CD > IDE > LegacyNetworkAdapter > Floppy", short3.Of("BIOS").Single());
    }
}
