using System.Text.RegularExpressions;

namespace HvPortal.Contracts.HyperV;

/// <summary>Protocol 14 (v0.9.7): boot order of a VM, rename of a VM with its disk files.</summary>
public static partial class OperationValidation
{
    public const int MaxBootEntries = 64;

    /// <summary>Key of a boot entry as the agent makes it: type and device, letters, digits, ':' and '#'.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9:#]{1,80}$", RegexOptions.CultureInvariant)]
    private static partial Regex BootKeyRegex();

    /// <summary>A new boot order: 1-64 keys, each one once (the agent checks they are exactly the entries of the VM).</summary>
    public static bool IsValidBootOrder(IReadOnlyList<string>? order) =>
        order is { Count: >= 1 and <= MaxBootEntries }
        && order.All(k => k is not null && BootKeyRegex().IsMatch(k))
        && order.Distinct(StringComparer.OrdinalIgnoreCase).Count() == order.Count;

    public static string? Validate(RenameVmRequest r) =>
        r.VmId == Guid.Empty ? "invalid_vm"
        : !IsValidVmName(r.NewName) || r.NewName.Trim() != r.NewName ? "invalid_vm_name" : null;
}
