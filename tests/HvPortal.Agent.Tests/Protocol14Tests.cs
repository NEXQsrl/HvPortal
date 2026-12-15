using HvPortal.Agent.Commands;
using HvPortal.Agent.HyperV;
using HvPortal.Contracts.Agent;
using HvPortal.Contracts.HyperV;

namespace HvPortal.Agent.Tests;

/// <summary>
/// Protocol 14 (v0.9.7): boot order of a VM and rename of a VM with its disk files: which commands need it, validation
/// and the rules of the operations script. What Hyper-V really does is in the real-host test plan (V97-V101).
/// </summary>
public sealed class Protocol14Tests
{
    private static string Script()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Ops", "HvPortal.Ops.ps1"));
        return string.Join('\n', System.Text.RegularExpressions.Regex.Replace(source, "(?s)<#.*?#>", "").Split('\n').Where(l => !l.TrimStart().StartsWith('#')));
    }

    private static string Branch(string script, string op)
    {
        var start = script.IndexOf($"'{op}' {{", StringComparison.Ordinal);
        Assert.True(start >= 0, op);
        var next = System.Text.RegularExpressions.Regex.Match(script[(start + 10)..], @"\n        '[A-Za-z]+' \{");
        return next.Success ? script.Substring(start, next.Index + 10) : script[start..];
    }

    private static AgentCommand Op(HvOperation op, object? args = null) => new()
    {
        CommandId = Guid.NewGuid(), Kind = AgentCommandKind.HyperVOperation, Operation = op, OperationArgs = args is null ? null : HvOperations.ToElement(args),
    };

    [Fact]
    public void Rename_and_a_boot_order_need_protocol_14()
    {
        Assert.Equal(14, AgentProtocol.Version);
        Assert.Equal("0.9.7", AgentProtocol.MinimumAgentFor(14));
        Assert.Equal("0.9.4", AgentProtocol.MinimumAgentFor(13));
        var vm = Guid.NewGuid();
        Assert.Equal(14, AgentProtocol.RequiredVersion(Op(HvOperation.RenameVm, new RenameVmRequest { VmId = vm, NewName = "web02" })));
        Assert.True(CommandExecutor.IsMutating(Op(HvOperation.RenameVm)));
        // An older agent would ignore the boot order and answer "done": the change is never sent to it.
        Assert.Equal(14, AgentProtocol.RequiredVersion(Op(HvOperation.SetVmConfig, new VmConfigChange { VmId = vm, BootOrder = ["Drive:HardDisk:SCSI:0:0"] })));
        Assert.True(AgentProtocol.RequiredVersion(Op(HvOperation.SetVmConfig, new VmConfigChange { VmId = vm, ProcessorCount = 2 })) < 14);
        Assert.Equal(13, AgentProtocol.RequiredVersion(Op(HvOperation.RenamePath)));
    }

    [Fact]
    public void Rename_arguments_are_validated_by_the_agent()
    {
        var vm = Guid.NewGuid();
        string? Check(Guid id, string name) => PowerShellOperationRunner.Validate(HvOperation.RenameVm, HvOperations.ToElement(new RenameVmRequest { VmId = id, NewName = name, RenameFiles = true }));
        Assert.Null(Check(vm, "web02"));
        Assert.Null(Check(vm, "Web 02 (prod)_v1.2-b"));
        Assert.Equal("invalid_vm", Check(Guid.Empty, "web02"));
        foreach (var bad in new[] { "", " web", "web ", "..", @"a\b", "a/b", "a:b", "a*b", "a'b", "a;b", "a$b", "a`b", new string('a', 101) })
        {
            Assert.Equal("invalid_vm_name", Check(vm, bad));
        }
        Assert.NotNull(PowerShellOperationRunner.Validate(HvOperation.RenameVm, null));
    }

    [Fact]
    public void A_boot_order_is_a_list_of_distinct_keys_and_needs_the_vm_off()
    {
        var vm = Guid.NewGuid();
        string? Check(params string[] keys) => OperationValidation.Validate(new VmConfigChange { VmId = vm, BootOrder = keys });
        Assert.Null(Check("File:File:SCSI:0:0", "Drive:HardDisk:SCSI:0:0", "Drive:HardDisk:SCSI:0:0#2", "Network:Network:0123456789ABCDEF0123456789ABCDEF"));
        Assert.Null(Check("CD", "IDE", "LegacyNetworkAdapter", "Floppy"));
        Assert.Equal("invalid_boot_order", Check());
        Assert.Equal("invalid_boot_order", Check("IDE", "IDE"));
        // PowerShell compares the keys without case: two keys that differ only by case are the same entry.
        Assert.Equal("invalid_boot_order", Check("ide", "IDE"));
        foreach (var bad in new[] { "", "a b", "a;b", "$(x)", "a'b", @"a\b", "a\nb", new string('A', 81) })
        {
            Assert.Equal("invalid_boot_order", Check("IDE", bad));
        }
        Assert.Equal("invalid_boot_order", Check([.. Enumerable.Range(0, OperationValidation.MaxBootEntries + 1).Select(i => "K" + i)]));
        // A long refused key is answered at once (the pattern cannot backtrack).
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("invalid_boot_order", Check(new string('A', 200_000) + "!"));
        Assert.True(watch.ElapsedMilliseconds < 1000);

        Assert.Contains("bootOrder", OperationValidation.FieldsRequiringOff(new VmConfigChange { VmId = vm, BootOrder = ["IDE", "CD"] }));
        Assert.DoesNotContain("bootOrder", OperationValidation.FieldsRequiringOff(new VmConfigChange { VmId = vm, Notes = "x" }));
        // The agent validates the same change again before the script runs.
        Assert.Equal("invalid_boot_order", PowerShellOperationRunner.Validate(HvOperation.SetVmConfig, HvOperations.ToElement(new VmConfigChange { VmId = vm, BootOrder = ["a b"] })));
    }

    [Fact]
    public void The_script_only_reorders_the_boot_entries_the_vm_has()
    {
        var script = Script();
        // Read: both generations, never a reason for the configuration not to be read.
        Assert.Contains("(Get-VMFirmware -VM $vm).BootOrder", script, StringComparison.Ordinal);
        Assert.Contains("(Get-VMBios -VM $vm).StartupOrder", script, StringComparison.Ordinal);
        Assert.Contains("} catch { $boot = $null }", script, StringComparison.Ordinal);
        Assert.Contains("bootOrder = $boot", script, StringComparison.Ordinal);

        var set = Branch(script, "SetVmConfig");
        Assert.Contains("$entries = @(Get-BootEntries $vm)", set, StringComparison.Ordinal);
        // Same number of entries, every key known and used once: otherwise nothing is changed.
        Assert.Contains("$same = ($wanted.Count -eq $entries.Count)", set, StringComparison.Ordinal);
        Assert.Contains("if (-not $byKey.ContainsKey($k) -or $used.ContainsKey($k)) { $same = $false }", set, StringComparison.Ordinal);
        Assert.Contains("if (-not $same) { throw 'boot_order_changed:", set, StringComparison.Ordinal);
        Assert.True(set.IndexOf("if (-not $same) { throw", StringComparison.Ordinal) < set.IndexOf("Set-VMFirmware -VM $vm -BootOrder $ordered", StringComparison.Ordinal));
        Assert.Contains("Set-VMBios -VM $vm -StartupOrder $ordered", set, StringComparison.Ordinal);
        // The objects handed to Hyper-V are the ones it returned, never something built from the request.
        Assert.Contains("$ordered = @($wanted | ForEach-Object { $byKey[$_].source })", set, StringComparison.Ordinal);
    }

    [Fact]
    public void The_script_renames_disk_files_only_after_every_check_and_puts_them_back_on_failure()
    {
        var rename = Branch(Script(), "RenameVm");
        Assert.Contains("$vm = Get-VmById $a.vmId", rename, StringComparison.Ordinal);
        Assert.Contains("throw \"vm_name_exists:", rename, StringComparison.Ordinal);
        // The files: only with the VM off, without checkpoints, not a cluster role, not replicated.
        Assert.Contains("if (\"$($vm.State)\" -ne 'Off') { throw \"invalid_state:", rename, StringComparison.Ordinal);
        Assert.Contains("if (Get-VMSnapshot -VM $vm -ErrorAction SilentlyContinue | Select-Object -First 1) {", rename, StringComparison.Ordinal);
        Assert.Contains("throw 'vm_has_checkpoints:", rename, StringComparison.Ordinal);
        Assert.Contains("throw 'vm_clustered:", rename, StringComparison.Ordinal);
        Assert.Contains("throw \"vm_replicated:", rename, StringComparison.Ordinal);
        // Never a file another VM uses, never outside the allowed folders or through a link, never over an existing file.
        Assert.Contains("if ($inUse.Contains($c.from)) {", rename, StringComparison.Ordinal);
        Assert.Contains("Assert-StorageFolder (Split-Path -Path $c.from -Parent) 'The folder of the disk'", rename, StringComparison.Ordinal);
        Assert.Contains("Assert-NoReparsePoint $item", rename, StringComparison.Ordinal);
        Assert.Contains("if (Test-Path -LiteralPath $c.to) { throw \"file_exists:", rename, StringComparison.Ordinal);
        // "web" is not the name in webserver.vhdx.
        Assert.Contains("if ($tail.Length -eq 0 -or -not [char]::IsLetterOrDigit($tail[0])) { $rest = $tail; break }", rename, StringComparison.Ordinal);
        // The file stays in its folder: the new path is built from the old parent folder.
        Assert.Contains("$dest = Join-Path (Split-Path -Path $p -Parent) ($newSafe + $rest + $ext)", rename, StringComparison.Ordinal);

        // Every check comes before the first change.
        var firstChange = rename.IndexOf("Rename-VM -VM $vm -NewName $new", StringComparison.Ordinal);
        Assert.True(firstChange > 0);
        foreach (var check in new[] { "invalid_state:", "vm_has_checkpoints:", "vm_clustered:", "vm_replicated:", "file_exists:", "vm_name_exists:" })
        {
            Assert.True(rename.IndexOf(check, StringComparison.Ordinal) < firstChange, check);
        }
        Assert.True(rename.IndexOf("Rename-Item", StringComparison.Ordinal) > firstChange);

        // A file is renamed and attached again at the same controller position; a failure undoes files and name.
        Assert.Contains("Rename-Item -LiteralPath $step.from -NewName (Split-Path -Path $step.to -Leaf) -ErrorAction Stop", rename, StringComparison.Ordinal);
        Assert.Contains("Set-VMHardDiskDrive -VMHardDiskDrive (Get-DriveAt $a.vmId $step.controllerType $step.number $step.location) -Path $step.to -ErrorAction Stop", rename, StringComparison.Ordinal);
        Assert.Contains("Rename-Item -LiteralPath $state.step.to -NewName (Split-Path -Path $state.step.from -Leaf) -ErrorAction Stop", rename, StringComparison.Ordinal);
        Assert.Contains("Rename-VM -VM (Get-VmById $a.vmId) -NewName $old", rename, StringComparison.Ordinal);
        Assert.Contains("and not everything could be put back", rename, StringComparison.Ordinal);
        // Nothing here deletes, moves to another folder or removes anything.
        foreach (var never in new[] { "Remove-Item", "Remove-VM", "Move-Item", "Move-VMStorage", "Copy-Item", "Stop-VM", "Remove-VMHardDiskDrive" })
        {
            Assert.DoesNotContain(never, rename, StringComparison.OrdinalIgnoreCase);
        }
    }
}
