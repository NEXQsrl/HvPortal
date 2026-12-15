using System.Net;
using System.Net.Http.Json;
using HvPortal.Contracts.HyperV;
using HvPortal.Gateway.Authorization;
using HvPortal.Gateway.Data;
using HvPortal.Gateway.Jobs;
using HvPortal.Gateway.Security;
using HvPortal.Gateway.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HvPortal.Gateway.Tests.Integration;

/// <summary>
/// v0.9.7 (agent protocol 14): rename of a VM with its disk files, boot order in the VM settings. Hyper-V (Rename-VM,
/// the files, Set-VMFirmware / Set-VMBios) is simulated by the test double; what a real host does is in the real-host
/// test plan (V97-V101).
/// </summary>
public sealed class RenameAndBootOrderTests : IAsyncLifetime
{
    private GatewayFactory _app = null!;

    public async Task InitializeAsync()
    {
        _app = new GatewayFactory();
        _ = _app.Server;
        await _app.SetMfaPolicyAsync(MfaRequirement.None);
    }

    public Task DisposeAsync()
    {
        _app.Dispose();
        return Task.CompletedTask;
    }

    private async Task<HttpClient> UserAsync(string name, string? role)
    {
        await _app.CreateUserAsync(name, role);
        var c = _app.CreateBrowser();
        await c.LoginAsync(name);
        return c;
    }

    /// <summary>A user whose only role holds the given permissions on one VM.</summary>
    private async Task<(HttpClient Client, Guid UserId)> VmUserAsync(string name, Guid vmId, params string[] permissions)
    {
        var user = await _app.CreateUserAsync(name);
        await _app.WithDbAsync(async db =>
        {
            var role = new Role { Name = "role-" + name };
            foreach (var p in permissions)
            {
                role.Permissions.Add(new RolePermission { RoleId = role.Id, Permission = p });
            }
            db.Roles.Add(role);
            db.RoleAssignments.Add(new RoleAssignment
            {
                PrincipalId = user.ToString("D"), RoleId = role.Id, ScopeType = ScopeType.Vm, ScopeId = vmId.ToString("D"),
                Effect = AssignmentEffect.Allow, CreatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        });
        var c = _app.CreateBrowser();
        await c.LoginAsync(name);
        return (c, user);
    }

    private static async Task<HttpResponseMessage> PatchAsync(HttpClient c, string url, object body)
    {
        await c.CsrfAsync();
        return await c.PatchAsJsonAsync(url, body, GatewayFactory.Json);
    }

    private async Task<Job> JobAsync(HttpResponseMessage accepted)
    {
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var id = (await accepted.JsonAsync()).GetProperty("jobId").GetGuid();
        await _app.RunJobsAsync();
        return await _app.WithDbAsync(db => db.Jobs.AsNoTracking().FirstAsync(j => j.Id == id));
    }

    private Task<Guid> HyperVIdAsync(Guid vmId) => _app.WithDbAsync(db => db.VirtualMachines.Where(v => v.Id == vmId).Select(v => v.HyperVId).FirstAsync());

    private Task<string> NameAsync(Guid vmId) => _app.WithDbAsync(db => db.VirtualMachines.Where(v => v.Id == vmId).Select(v => v.Name).FirstAsync());

    // ------------------------------------------------------------------ rename

    [Fact]
    public async Task Rename_needs_vm_config_compute_and_storage_for_the_files_the_vm_off_and_agent_0_9_7()
    {
        var (_, vms) = await _app.CreateHostAsync("ren-host", ("web01", VmPowerState.Off), ("live", VmPowerState.Running), ("taken", VmPowerState.Off));
        var (oldHost, oldVms) = await _app.CreateHostAsync("ren-old", ("legacy", VmPowerState.Off));
        _app.Agent.ProtocolVersions[oldHost] = 13;
        var vm = vms["web01"];
        var nobody = await UserAsync("ren-nobody", null);
        var reader = await UserAsync("ren-reader", BuiltInRoles.ReadOnly);
        var admin = await UserAsync("ren-admin", BuiltInRoles.InfrastructureAdmin);
        var (compute, _) = await VmUserAsync("ren-compute", vm, Permissions.InventoryRead, Permissions.VmConfigCompute);

        // No role: the VM does not exist for this user. Reader: refused and audited. Nothing reaches the host.
        Assert.Equal(HttpStatusCode.NotFound, (await nobody.PostJsonAsync($"/api/v1/vms/{vm}/rename", new { newName = "web02" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostJsonAsync($"/api/v1/vms/{vm}/rename", new { newName = "web02" })).StatusCode);
        Assert.True(await _app.WithDbAsync(db => db.AuditEntries.AnyAsync(a => a.Action == "vm.rename.request" && a.Outcome == AuditOutcome.Denied)));
        // The disk files are storage of the VM: vm.config.compute alone renames the VM, not its files.
        Assert.Equal(HttpStatusCode.Forbidden, (await compute.PostJsonAsync($"/api/v1/vms/{vm}/rename", new { newName = "web02", renameFiles = true })).StatusCode);
        Assert.Empty(_app.Agent.OperationsReceived(HvOperation.RenameVm));

        // Refused before anything is queued, each with its reason.
        Assert.Equal("invalid_vm_name", await (await admin.PostJsonAsync($"/api/v1/vms/{vm}/rename", new { newName = @"web\02" })).CodeAsync());
        Assert.Equal("invalid_vm_name", await (await admin.PostJsonAsync($"/api/v1/vms/{vm}/rename", new { newName = "" })).CodeAsync());
        Assert.Equal("same_name", await (await admin.PostJsonAsync($"/api/v1/vms/{vm}/rename", new { newName = " web01 " })).CodeAsync());
        Assert.Equal("vm_name_exists", await (await admin.PostJsonAsync($"/api/v1/vms/{vm}/rename", new { newName = "TAKEN" })).CodeAsync());
        Assert.Equal("agent_outdated", await (await admin.PostJsonAsync($"/api/v1/vms/{oldVms["legacy"]}/rename", new { newName = "legacy2" })).CodeAsync());
        Assert.Equal("requires_off", await (await admin.PostJsonAsync($"/api/v1/vms/{vms["live"]}/rename", new { newName = "live2", renameFiles = true })).CodeAsync());
        await _app.WithDbAsync(db => db.VirtualMachines.Where(v => v.Id == vms["taken"]).ExecuteUpdateAsync(u => u.SetProperty(v => v.CheckpointCount, 2)));
        Assert.Equal("vm_has_checkpoints", await (await admin.PostJsonAsync($"/api/v1/vms/{vms["taken"]}/rename", new { newName = "taken2", renameFiles = true })).CodeAsync());
        Assert.Empty(_app.Agent.OperationsReceived(HvOperation.RenameVm));

        // Only the name: also while the VM runs, with vm.config.compute alone.
        var liveJob = await JobAsync(await admin.PostJsonAsync($"/api/v1/vms/{vms["live"]}/rename", new { newName = "live2" }));
        Assert.Equal(JobStatus.Succeeded, liveJob.Status);
        Assert.Equal("live2", await NameAsync(vms["live"]));
        Assert.False(HvOperations.FromElement<RenameVmRequest>(_app.Agent.OperationsReceived(HvOperation.RenameVm).Single().OperationArgs)!.RenameFiles);

        // With the files, VM off: the Hyper-V id is the one of the portal's record, whatever the client sends.
        var job = await JobAsync(await admin.PostJsonAsync($"/api/v1/vms/{vm}/rename", new { newName = " web02 ", renameFiles = true, vmId = Guid.NewGuid() }));
        Assert.Equal(JobStatus.Succeeded, job.Status);
        Assert.Equal(JobService.ConfigJobType, job.Type);
        Assert.Equal(JobService.RenameOperation, job.Operation);
        var sent = HvOperations.FromElement<RenameVmRequest>(_app.Agent.OperationsReceived(HvOperation.RenameVm).Last().OperationArgs)!;
        Assert.Equal(await HyperVIdAsync(vm), sent.VmId);
        Assert.Equal("web02", sent.NewName);
        Assert.True(sent.RenameFiles);
        // The portal shows the new name at once and the job says what happened to the files, kept ones included.
        Assert.Equal("web02", await NameAsync(vm));
        Assert.Contains("Renamed web01 to web02.", job.ResultMessage, StringComparison.Ordinal);
        Assert.Contains("Disk files renamed: 1 (web02.vhdx)", job.ResultMessage, StringComparison.Ordinal);
        Assert.Contains("left as they are: 1", job.ResultMessage, StringComparison.Ordinal);
        Assert.True(await _app.WithDbAsync(db => db.AuditEntries.AnyAsync(a => a.Action == "vm.rename.request" && a.Outcome == AuditOutcome.Success)));
        Assert.True(await _app.WithDbAsync(db => db.AuditEntries.AnyAsync(a => a.Action == "vm.config.rename" && a.Outcome == AuditOutcome.Success)));

        // The host has the last word: a refusal there is a failed job and the portal keeps the name.
        _app.Agent.SetState(await HyperVIdAsync(vms["live"]), VmPowerState.Running);
        await _app.WithDbAsync(db => db.VirtualMachines.Where(v => v.Id == vms["live"]).ExecuteUpdateAsync(u => u.SetProperty(v => v.PowerState, VmPowerState.Off)));
        var refused = await JobAsync(await admin.PostJsonAsync($"/api/v1/vms/{vms["live"]}/rename", new { newName = "live3", renameFiles = true }));
        Assert.Equal(JobStatus.Failed, refused.Status);
        Assert.Contains("invalid_state", refused.ResultMessage, StringComparison.Ordinal);
        Assert.Equal("live2", await NameAsync(vms["live"]));
    }

    [Fact]
    public async Task Rename_is_authorized_again_when_the_job_runs_and_never_sent_to_an_older_agent()
    {
        var (hostId, vms) = await _app.CreateHostAsync("ren-reauth", ("app", VmPowerState.Off), ("other", VmPowerState.Off));
        var (user, userId) = await VmUserAsync("ren-revoked", vms["app"], Permissions.InventoryRead, Permissions.VmConfigCompute, Permissions.VmConfigStorage);
        var admin = await UserAsync("ren-admin2", BuiltInRoles.InfrastructureAdmin);

        // The role is on one VM only: the other VM of the host does not exist for this user.
        Assert.Equal(HttpStatusCode.NotFound, (await user.PostJsonAsync($"/api/v1/vms/{vms["other"]}/rename", new { newName = "x" })).StatusCode);
        var queued = await user.PostJsonAsync($"/api/v1/vms/{vms["app"]}/rename", new { newName = "app2", renameFiles = true });
        Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);
        await _app.WithDbAsync(db => db.RoleAssignments.Where(a => a.PrincipalId == userId.ToString("D")).ExecuteDeleteAsync());
        var revoked = await JobAsync(queued);
        Assert.Equal("authorization_revoked", revoked.ErrorCode);
        Assert.Empty(_app.Agent.OperationsReceived(HvOperation.RenameVm));
        Assert.Equal("app", await NameAsync(vms["app"]));

        // The agent was replaced by an older one after the request: the command is not sent, the job does not succeed.
        var second = await admin.PostJsonAsync($"/api/v1/vms/{vms["app"]}/rename", new { newName = "app2" });
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        _app.Agent.ProtocolVersions[hostId] = 13;
        var old = await JobAsync(second);
        Assert.NotEqual(JobStatus.Succeeded, old.Status);
        Assert.Empty(_app.Agent.OperationsReceived(HvOperation.RenameVm));
        Assert.Equal("app", await NameAsync(vms["app"]));
    }

    [Fact]
    public void The_result_of_a_rename_names_the_files_renamed_and_the_ones_kept()
    {
        Assert.Equal("Renamed a to b.", JobRunner.DescribeRename(new RenameVmResult { Name = "b", PreviousName = "a" }));
        var text = JobRunner.DescribeRename(new RenameVmResult
        {
            Name = "b", PreviousName = "a",
            Renamed = [new RenamedFile(@"D:\VMs\a.vhdx", @"D:\VMs\b.vhdx"), new RenamedFile(@"D:\VMs\a_1.vhdx", @"D:\VMs\b_1.vhdx")],
            Kept = [@"D:\VMs\data.vhdx (the name of the VM is not in the file name)"],
        });
        Assert.Equal(@"Renamed a to b. Disk files renamed: 2 (b.vhdx, b_1.vhdx). Disk files left as they are: 1 (D:\VMs\data.vhdx (the name of the VM is not in the file name)).", text);
    }

    // ------------------------------------------------------------------ boot order

    [Fact]
    public async Task Boot_order_is_read_with_the_settings_and_changed_with_vm_config_compute_on_a_vm_that_is_off()
    {
        var (hostId, vms) = await _app.CreateHostAsync("boot-host", ("app", VmPowerState.Off), ("live", VmPowerState.Running));
        var (oldHost, oldVms) = await _app.CreateHostAsync("boot-old", ("legacy", VmPowerState.Off));
        _app.Agent.ProtocolVersions[oldHost] = 13;
        var vm = vms["app"];
        var admin = await UserAsync("boot-admin", BuiltInRoles.InfrastructureAdmin);
        var (network, _) = await VmUserAsync("boot-network", vm, Permissions.InventoryRead, Permissions.VmConfigNetwork);

        var cfg = await (await admin.GetAsync($"/api/v1/vms/{vm}/config")).JsonAsync();
        Assert.True(cfg.GetProperty("bootOrder").GetBoolean());
        var keys = cfg.GetProperty("config").GetProperty("bootOrder").EnumerateArray().Select(e => e.GetProperty("key").GetString()!).ToArray();
        Assert.Equal(new[] { "File:File:SCSI:0:0", "Drive:HardDisk:SCSI:0:0", "Network:Network:NIC1" }, keys);
        Assert.Contains("bootOrder", cfg.GetProperty("requiresOff").EnumerateArray().Select(e => e.GetString()));
        Assert.False((await (await admin.GetAsync($"/api/v1/vms/{oldVms["legacy"]}/config")).JsonAsync()).GetProperty("bootOrder").GetBoolean());

        string[] wanted = [keys[2], keys[0], keys[1]];
        // The firmware belongs to the compute settings; refused and audited for who holds only the network ones.
        Assert.Equal(HttpStatusCode.Forbidden, (await PatchAsync(network, $"/api/v1/vms/{vm}/config", new { bootOrder = wanted })).StatusCode);
        Assert.True(await _app.WithDbAsync(db => db.AuditEntries.AnyAsync(a => a.Action == "vm.config.update.request" && a.Outcome == AuditOutcome.Denied)));
        Assert.Equal("requires_off", await (await PatchAsync(admin, $"/api/v1/vms/{vms["live"]}/config", new { bootOrder = wanted })).CodeAsync());
        Assert.Equal("invalid_boot_order", await (await PatchAsync(admin, $"/api/v1/vms/{vm}/config", new { bootOrder = new[] { keys[0], keys[0], keys[1] } })).CodeAsync());
        Assert.Equal("invalid_boot_order", await (await PatchAsync(admin, $"/api/v1/vms/{vm}/config", new { bootOrder = new[] { "x; Remove-VM" } })).CodeAsync());
        Assert.Equal("invalid_boot_order", await (await PatchAsync(admin, $"/api/v1/vms/{vm}/config", new { bootOrder = Array.Empty<string>() })).CodeAsync());
        Assert.Equal("agent_outdated", await (await PatchAsync(admin, $"/api/v1/vms/{oldVms["legacy"]}/config", new { bootOrder = wanted })).CodeAsync());
        Assert.Empty(_app.Agent.OperationsReceived(HvOperation.SetVmConfig));

        var job = await JobAsync(await PatchAsync(admin, $"/api/v1/vms/{vm}/config", new { bootOrder = wanted }));
        Assert.Equal(JobStatus.Succeeded, job.Status);
        var sent = HvOperations.FromElement<VmConfigChange>(_app.Agent.OperationsReceived(HvOperation.SetVmConfig).Single().OperationArgs)!;
        Assert.Equal(wanted, sent.BootOrder);
        Assert.Equal(wanted, _app.Agent.BootKeys);
        Assert.Null(sent.ProcessorCount);

        // An order made for other entries (a device was added meanwhile) is a failed job, never a silent success.
        var stale = await JobAsync(await PatchAsync(admin, $"/api/v1/vms/{vm}/config", new { bootOrder = new[] { keys[0], keys[1], "Drive:Dvd:SCSI:0:1" } }));
        Assert.Equal(JobStatus.Failed, stale.Status);
        Assert.Contains("boot_order_changed", stale.ResultMessage, StringComparison.Ordinal);
        Assert.Equal(wanted, _app.Agent.BootKeys);

        // The agent was replaced by an older one after the request: the change is not sent (it would ignore the order).
        var queued = await PatchAsync(admin, $"/api/v1/vms/{vm}/config", new { bootOrder = keys });
        Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);
        _app.Agent.ProtocolVersions[hostId] = 13;
        Assert.NotEqual(JobStatus.Succeeded, (await JobAsync(queued)).Status);
        Assert.Equal(2, _app.Agent.OperationsReceived(HvOperation.SetVmConfig).Count);
        Assert.Equal(wanted, _app.Agent.BootKeys);
    }
}
