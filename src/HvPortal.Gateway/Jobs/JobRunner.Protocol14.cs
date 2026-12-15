using HvPortal.Contracts.HyperV;
using HvPortal.Gateway.Data;
using Microsoft.EntityFrameworkCore;

namespace HvPortal.Gateway.Jobs;

/// <summary>Protocol 14 jobs (v0.9.7): rename of a VM, with its disk files when asked.</summary>
public sealed partial class JobRunner
{
    /// <summary>
    /// A finished rename: the portal shows the new name at once (the next inventory of the host confirms it) and the job
    /// says which disk files were renamed and which were left as they are, with the reason the host gave.
    /// </summary>
    private async Task<string?> ApplyRenameResultAsync(PortalDbContext db, HvOperation op, VirtualMachine? vm, Guid hostId, JobStatus status,
        HvOperationOutcome? outcome, string? message)
    {
        if (op != HvOperation.RenameVm || status != JobStatus.Succeeded || vm is null
            || HvOperations.FromElement<RenameVmResult>(outcome?.Result) is not { Name: { Length: > 0 } name } result)
        {
            return message;
        }
        try
        {
            if (OperationValidation.IsValidVmName(name))
            {
                await db.VirtualMachines.Where(v => v.Id == vm.Id).ExecuteUpdateAsync(u => u.SetProperty(v => v.Name, name));
                await _notifier.HostChangedAsync(hostId);
            }
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Could not record the new name of VM {VmId}", vm.Id);
        }
        return DescribeRename(result);
    }

    internal static string DescribeRename(RenameVmResult result)
    {
        var text = $"Renamed {result.PreviousName} to {result.Name}.";
        if (result.Renamed.Count > 0)
        {
            text += $" Disk files renamed: {result.Renamed.Count} ({string.Join(", ", result.Renamed.Take(8).Select(f => Path.GetFileName(f.To)))}).";
        }
        if (result.Kept.Count > 0)
        {
            text += $" Disk files left as they are: {result.Kept.Count} ({string.Join("; ", result.Kept.Take(8))}).";
        }
        return text;
    }
}
