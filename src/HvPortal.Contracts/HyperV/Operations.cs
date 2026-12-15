using System.Text.Json;

namespace HvPortal.Contracts.HyperV;

/// <summary>
/// Closed set of Hyper-V management operations executed by the agent through the official Hyper-V PowerShell
/// module (fixed script, typed arguments on stdin, no dynamic code). Each operation has a typed argument record.
/// </summary>
public enum HvOperation
{
    GetVmConfig,
    SetVmConfig,
    NewVm,
    GetHostDefaults,
    ListIsos,
    ListCheckpoints,
    NewCheckpoint,
    RestoreCheckpoint,
    RemoveCheckpoint,
    ListSwitches,
    ListHostDisks,
    /// <summary>Protocol 3. Read-only listing of local fixed drives / sub-folders (and .iso files) for the location and ISO pickers.</summary>
    BrowseFolders,
    /// <summary>Protocol 4. Native Hyper-V VM groups of the host (Get-VMGroup).</summary>
    ListVmGroups,
    /// <summary>Protocol 4. Reconcile the native VM groups owned by the portal with the desired state (VmGroupSyncRequest).</summary>
    SyncVmGroups,
    /// <summary>Protocol 5. Folders and files of a host folder (file explorer). In-process in the agent.</summary>
    ListFolder,
    /// <summary>Protocol 5. One chunk of a file (download). Files open for writing by others (running VM disks) cannot be read.</summary>
    ReadFile,
    /// <summary>Protocol 5. Upload: begin (temporary hidden file), chunk, commit (size + SHA-256 verified, then renamed), abort.</summary>
    WriteFileBegin,
    WriteFileChunk,
    WriteFileCommit,
    WriteFileAbort,
    /// <summary>Protocol 7. Physical network adapters of the host and the virtual switch bound to each (for external switches).</summary>
    ListNetAdapters,
    /// <summary>Protocol 7. Create a virtual switch (NewSwitchRequest).</summary>
    NewSwitch,
    /// <summary>Protocol 7. Remove a virtual switch by id; refused while VM adapters are connected to it (SwitchRef).</summary>
    RemoveSwitch,
    /// <summary>Protocol 8. Copy the disks of a VM that is off into a new template folder (NewTemplateRequest). The VM is not changed.</summary>
    NewTemplate,
    /// <summary>Protocol 8. Delete the folder of a template (TemplateFolderRequest): only disk files directly inside it.</summary>
    RemoveTemplate,
    /// <summary>Protocol 9. Hardware, disks, volumes and storage health of the host, recent hardware errors (read-only, HostHealthReport).</summary>
    GetHostHealth,
    /// <summary>Protocol 9. Move a VM to another Hyper-V host (Move-VM: live migration when running, with its storage when asked).</summary>
    MoveVm,
    /// <summary>Protocol 9. Move the files of a VM to another folder of the same host (Move-VMStorage; a running VM keeps running).</summary>
    MoveVmStorage,
    /// <summary>Protocol 9. Create a sub-folder inside an allowed folder of the host (file explorer, in-process).</summary>
    NewFolder,
    /// <summary>Protocol 9. What backups need on this host: Hyper-V module, backup integration of the VMs, repository and staging folder.</summary>
    GetBackupReadiness,
    /// <summary>Protocol 9. Back up a VM: checkpoint, export of the checkpoint into the repository, checkpoint removed, manifest with SHA-256.</summary>
    BackupVm,
    /// <summary>Protocol 9. Verify a restore point: every file of its manifest present with the same size and SHA-256.</summary>
    VerifyBackup,
    /// <summary>Protocol 9. Delete the folder of a restore point (only a folder that carries a HvPortal manifest with the same point id).</summary>
    RemoveBackup,
    /// <summary>Protocol 9. Restore a VM from a restore point: as a new VM, over the original VM, or as a test (started isolated, checked, removed).</summary>
    RestoreBackup,
    /// <summary>Protocol 9. Copy one disk of a restore point to a folder of the host and optionally attach it to a VM (file-level restore inside the guest).</summary>
    RestoreBackupDisk,
    /// <summary>Protocol 9. Attach one disk of a restore point to the host read-only, to browse and download its files.</summary>
    MountBackupDisk,
    /// <summary>Protocol 9. Detach a disk attached by MountBackupDisk.</summary>
    DismountBackupDisk,
    /// <summary>Protocol 9. Folders and files inside a mounted restore point disk (in-process, read-only).</summary>
    ListBackupFiles,
    /// <summary>Protocol 9. One chunk of a file inside a mounted restore point disk (in-process, read-only).</summary>
    ReadBackupFile,
    /// <summary>Protocol 9. Restore points found in a repository (their manifests), to show or import them again.</summary>
    ListBackups,
    /// <summary>
    /// Protocol 9. Delete a VM (Off or Saved, no checkpoints) AND its virtual disk files: only the disks attached to it,
    /// never a file another VM uses (attached or as parent of a differencing disk), never outside the allowed storage
    /// folders. Sent by the agent itself for <c>DeleteVm</c> with <c>DeleteDisks</c>; never queued by the gateway.
    /// </summary>
    RemoveVmWithDisks,
    /// <summary>
    /// Protocol 10. Resource use of VMs (Get-VM + Measure-VM): one VM (VmMetricsRequest.VmId, also when metering is off)
    /// or every VM of the host with resource metering on. Read-only (VmMetricsReport).
    /// </summary>
    GetVmMetrics,
    /// <summary>Protocol 10. Enable-VMResourceMetering / Disable-VMResourceMetering on one VM (VmMeteringChange).</summary>
    SetVmResourceMetering,
    /// <summary>Protocol 10. Reset-VMResourceMetering on one VM (VmRef): the counters of Measure-VM start again from zero.</summary>
    ResetVmResourceMetering,
    /// <summary>
    /// Protocol 11. The failover cluster of the host (nodes, quorum and witness, networks, shared volumes, Storage Spaces
    /// Direct, roles, failed resources). Read-only (ClusterStatusReport); any node can answer for the whole cluster.
    /// </summary>
    GetClusterStatus,
    /// <summary>Protocol 11. Put a cluster node in maintenance (drain + storage maintenance) or bring it back (ClusterNodeMaintenanceRequest).</summary>
    SetClusterNodeMaintenance,
    /// <summary>Protocol 11. Move a clustered VM to another node of its cluster (MoveClusterVmRequest).</summary>
    MoveClusterVm,
    /// <summary>
    /// Protocol 12. Make another node the owner (coordinator) of a cluster shared volume (Move-ClusterSharedVolume,
    /// MoveSharedVolumeRequest). The data stays where it is; VMs keep running (I/O pauses for a moment).
    /// </summary>
    MoveClusterSharedVolume,
    /// <summary>
    /// Protocol 13. Rename a file or a folder of the file explorer (RenamePathRequest), in place: same parent folder,
    /// never over an existing name. Refused for Hyper-V files (ProtectedHostFiles) and for folders that contain them.
    /// In-process in the agent.
    /// </summary>
    RenamePath,
    /// <summary>
    /// Protocol 13. Delete a file, or a folder that is EMPTY, of the file explorer (DeletePathRequest). Never recursive;
    /// refused for Hyper-V files (ProtectedHostFiles). In-process in the agent.
    /// </summary>
    DeletePath,
    /// <summary>
    /// Protocol 14. Rename a VM (RenameVmRequest): Rename-VM and, when asked, the virtual disk files that carry the old
    /// name, in place (same folder), each attached again to the same controller position. The files are renamed only
    /// while the VM is off and has no checkpoints; a failure half way puts files and name back.
    /// </summary>
    RenameVm,
}

/// <summary>
/// Files the file explorer never renames or deletes (0.9.4): virtual disks and their checkpoints, VM configuration and
/// state, replica and change-tracking files. They belong to Hyper-V: a VM, a checkpoint chain or a backup may depend on
/// them even when no process has them open. They are removed with the VM, checkpoint, template or restore point they
/// belong to. Decided by the name only, on the gateway and again on the agent.
/// </summary>
public static class ProtectedHostFiles
{
    public static readonly string[] Extensions =
    [
        ".vhd", ".vhdx", ".avhd", ".avhdx", ".vhds", ".vhdpmem", // virtual disks, differencing disks of checkpoints, shared disks
        ".vmcx", ".vmrs", ".vmgs", ".vsv", ".vmtx",              // VM configuration, runtime state, guest state, saved state
        ".hrl", ".rct", ".mrt",                                  // Hyper-V Replica log, resilient change tracking
    ];

    /// <summary>True when the name (of a file, or of a folder named like one) ends with a protected extension.</summary>
    public static bool IsProtected(string? name) =>
        name is not null && Extensions.Any(e => name.TrimEnd().EndsWith(e, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Protocol 13. <see cref="Path"/> = the file or folder; <see cref="NewName"/> = its new name in the same folder.</summary>
public sealed record RenamePathRequest(string Path, string NewName);

/// <summary>Protocol 13. <see cref="Path"/> = a file, or a folder that must be empty.</summary>
public sealed record DeletePathRequest(string Path);

/// <summary>What RenamePath / DeletePath did: the entry, its new path after a rename, whether it was a folder.</summary>
public sealed record PathChangeResult(string Path, string? NewPath, bool IsFolder);

public static class HvOperations
{
    public static JsonElement ToElement<T>(T value) => JsonSerializer.SerializeToElement(value, Agent.AgentProtocol.Json);
    public static T? FromElement<T>(JsonElement? e) => e is { } v ? v.Deserialize<T>(Agent.AgentProtocol.Json) : default;
}

// ---------------------------------------------------------------- arguments

public sealed record VmRef(Guid VmId);

/// <summary>
/// NetworkId (gateway only, never used by the agent): the portal network (switch + VLAN) chosen for the adapter; the
/// gateway replaces SwitchName and VlanId with the network's values.
/// </summary>
public sealed record NetworkAdapterChange(string AdapterId, string? SwitchName, int? VlanId, Guid? NetworkId = null);

/// <summary>
/// Folder (protocol 7): where the new VHDX is created. Null = host default virtual disk folder. Set by the gateway only
/// (storage limits of a VM folder, ADR-024); the agent validates it like a VM location (no system folders, no links).
/// </summary>
public sealed record NewDiskSpec(int SizeGb, bool Fixed, string? Folder = null);

public sealed record ExpandDiskSpec(string Path, int NewSizeGb);

/// <summary>All properties are optional: only non-null ones are applied. VM-state rules are enforced by the gateway and by Hyper-V.</summary>
public sealed record VmConfigChange
{
    public Guid VmId { get; init; }
    public string? NewName { get; init; }
    public string? Notes { get; init; }
    public int? ProcessorCount { get; init; }
    public int? ProcessorReserve { get; init; }
    public int? ProcessorLimit { get; init; }
    public int? ProcessorWeight { get; init; }
    public long? MemoryStartupMb { get; init; }
    public bool? DynamicMemoryEnabled { get; init; }
    public long? MemoryMinimumMb { get; init; }
    public long? MemoryMaximumMb { get; init; }
    public int? MemoryBuffer { get; init; }
    public int? MemoryPriority { get; init; }
    /// <summary>Nothing | StartIfRunning | Start</summary>
    public string? AutomaticStartAction { get; init; }
    public int? AutomaticStartDelaySeconds { get; init; }
    /// <summary>TurnOff | Save | ShutDown</summary>
    public string? AutomaticStopAction { get; init; }
    /// <summary>Disabled | Production | ProductionOnly | Standard</summary>
    public string? CheckpointType { get; init; }
    public bool? SecureBootEnabled { get; init; }
    /// <summary>MicrosoftWindows | MicrosoftUEFICertificateAuthority | OpenSourceShieldedVM</summary>
    public string? SecureBootTemplate { get; init; }
    /// <summary>ISO path to mount in the first DVD drive; empty string ejects.</summary>
    public string? DvdIsoPath { get; init; }
    public IReadOnlyList<NetworkAdapterChange>? NetworkAdapterChanges { get; init; }
    /// <summary>Add a synthetic network adapter connected to this switch ("" = not connected).</summary>
    public string? AddNetworkAdapterSwitch { get; init; }
    /// <summary>
    /// Protocol 9. Access VLAN of the added adapter (1-4094; null = untagged). Set by the gateway from the portal network
    /// the adapter is connected to; older agents would ignore it, so the gateway never sends it to them.
    /// </summary>
    public int? AddNetworkAdapterVlanId { get; init; }
    /// <summary>Gateway only: portal network of the added adapter (resolved to AddNetworkAdapterSwitch/AddNetworkAdapterVlanId).</summary>
    public Guid? AddNetworkAdapterNetworkId { get; init; }
    public NewDiskSpec? NewDisk { get; init; }
    public ExpandDiskSpec? ExpandDisk { get; init; }
    /// <summary>
    /// Protocol 14. New boot order: the keys of <see cref="VmConfig.BootOrder"/>, every one of them exactly once, in the
    /// wanted order. Nothing is added or removed: the agent refuses a list that does not name exactly the entries the VM
    /// has when the change runs. The VM must be off. Older agents would ignore it, so the gateway never sends it to them.
    /// </summary>
    public IReadOnlyList<string>? BootOrder { get; init; }
    /// <summary>Allowed ISO library roots (from the host settings); the agent refuses ISO paths outside them.</summary>
    public IReadOnlyList<string> IsoRoots { get; init; } = [];
}

/// <summary>
/// Protocol 14. <see cref="RenameFiles"/>: also rename the virtual disk files whose name starts with the old VM name
/// (the VM must be off, without checkpoints, not a cluster role and not replicated).
/// </summary>
public sealed record RenameVmRequest
{
    public Guid VmId { get; init; }
    public required string NewName { get; init; }
    public bool RenameFiles { get; init; }
}

public sealed record RenamedFile(string From, string To);

/// <summary>What RenameVm did. <see cref="Kept"/>: disk files left with their name, each with the reason.</summary>
public sealed record RenameVmResult
{
    public string? Name { get; init; }
    public string? PreviousName { get; init; }
    public IReadOnlyList<RenamedFile> Renamed { get; init; } = [];
    public IReadOnlyList<string> Kept { get; init; } = [];
}

/// <summary>Types of <see cref="VmBootEntry"/>.</summary>
public static class BootEntryTypes
{
    // Generation 2 (UEFI firmware): one entry per device, plus the boot loaders operating systems register.
    public const string HardDisk = "HardDisk";
    public const string Dvd = "Dvd";
    public const string Network = "Network";
    /// <summary>A boot loader file on a disk (for example "Windows Boot Manager").</summary>
    public const string File = "File";
    public const string Other = "Other";
    // Generation 1 (BIOS): the four fixed devices of Get-VMBios.
    public const string Cd = "CD";
    public const string Ide = "IDE";
    public const string LegacyNetworkAdapter = "LegacyNetworkAdapter";
    public const string Floppy = "Floppy";
}

/// <summary>
/// Protocol 14. One entry of the boot order of a VM. <see cref="Key"/> identifies it in <see cref="VmConfigChange.BootOrder"/>
/// (type and device, made by the agent). <see cref="Description"/>: text of the firmware (generation 2).
/// <see cref="Device"/>: controller position ("SCSI 0:1") or name of the network adapter. <see cref="Path"/>: disk or
/// ISO file, or the virtual switch of the adapter.
/// </summary>
public sealed record VmBootEntry(string Key, string Type, string? Description, string? Device, string? Path);

public sealed record NewVmRequest
{
    public required string Name { get; init; }
    public int Generation { get; init; } = 2;
    public int ProcessorCount { get; init; } = 2;
    public long MemoryStartupMb { get; init; } = 4096;
    public bool DynamicMemory { get; init; }
    public long? MemoryMinimumMb { get; init; }
    public long? MemoryMaximumMb { get; init; }
    /// <summary>0 = no disk.</summary>
    public int DiskSizeGb { get; init; } = 60;
    public bool DiskFixed { get; init; }
    public string? SwitchName { get; init; }
    /// <summary>
    /// Protocol 9. Access VLAN of the network adapter (1-4094; null = untagged), from the portal network chosen in the
    /// wizard. Older agents would create the VM untagged, so the gateway never sends it to them.
    /// </summary>
    public int? VlanId { get; init; }
    /// <summary>Gateway only: the portal network (switch + VLAN) chosen in the wizard; resolved to SwitchName/VlanId by the gateway.</summary>
    public Guid? NetworkId { get; init; }
    public string? IsoPath { get; init; }
    /// <summary>Gen2: MicrosoftWindows | MicrosoftUEFICertificateAuthority | Off</summary>
    public string? SecureBootTemplate { get; init; }
    public bool EnableTpm { get; init; }
    public string? CheckpointType { get; init; }
    public string? AutomaticStartAction { get; init; }
    public bool StartAfterCreate { get; init; }
    public string? Notes { get; init; }
    /// <summary>
    /// Protocol 3. Local folder that will contain the VM (configuration and new disk go to &lt;Location&gt;\&lt;name&gt;\).
    /// Null = host defaults (Get-VMHost VirtualMachinePath / VirtualHardDiskPath). System folders are refused (see HostPaths).
    /// </summary>
    public string? Location { get; init; }
    public IReadOnlyList<string> IsoRoots { get; init; } = [];
    /// <summary>Gateway only: the template this VM is created from (the agent never uses it).</summary>
    public Guid? TemplateId { get; init; }
    /// <summary>
    /// Protocol 8. Disk files of the template, the boot disk first: each one is COPIED into the folder of the new VM and
    /// attached (no new empty disk). Set by the gateway from its own records, never taken from a client. With a
    /// template, DiskSizeGb greater than the first disk grows the copy (0 = keep the size); it never shrinks it.
    /// </summary>
    public IReadOnlyList<string> TemplateDisks { get; init; } = [];
    /// <summary>Protocol 8. Template library folders of the host: every TemplateDisks entry must be inside one of them.</summary>
    public IReadOnlyList<string> TemplateRoots { get; init; } = [];
    /// <summary>Gateway only: virtual size (GB, rounded up) of the template disks after the first, counted by the folder quotas.</summary>
    public int TemplateExtraDiskGb { get; init; }
    /// <summary>
    /// Protocol 11. Make the new VM a role of the host's failover cluster (Add-ClusterVirtualMachineRole), so that it is
    /// restarted on another node when its node fails. Its files must be on a cluster shared volume (Location). Older
    /// agents would create a VM that is not highly available, so the gateway never sends it to them.
    /// </summary>
    public bool HighlyAvailable { get; init; }
}

/// <summary>Protocol 8. <see cref="Folder"/> = &lt;template library&gt;\&lt;template id&gt;, set by the gateway; must be inside one of <see cref="Roots"/>.</summary>
public sealed record NewTemplateRequest
{
    public Guid VmId { get; init; }
    public required string Folder { get; init; }
    public IReadOnlyList<string> Roots { get; init; } = [];
}

/// <summary>Protocol 8. Folder of an existing template (RemoveTemplate).</summary>
public sealed record TemplateFolderRequest
{
    public required string Folder { get; init; }
    public IReadOnlyList<string> Roots { get; init; } = [];
}

/// <summary>One disk of a template: file name inside the template folder, virtual size, size of the file.</summary>
public sealed record TemplateDisk(string File, long SizeBytes, long FileBytes);

/// <summary>What NewTemplate copied and the hardware of the source VM, proposed again when a VM is created from the template.</summary>
public sealed record NewTemplateResult
{
    public string? Folder { get; init; }
    public IReadOnlyList<TemplateDisk> Disks { get; init; } = [];
    public int Generation { get; init; }
    public int ProcessorCount { get; init; }
    public long MemoryStartupMb { get; init; }
    public bool DynamicMemory { get; init; }
    public long? MemoryMinimumMb { get; init; }
    public long? MemoryMaximumMb { get; init; }
    /// <summary>Generation 2: the Secure Boot template, or "Off".</summary>
    public string? SecureBootTemplate { get; init; }
    public bool TpmEnabled { get; init; }
}

public sealed record IsoListRequest(IReadOnlyList<string> Roots);

/// <summary>Path null = list the local fixed drives.</summary>
public sealed record FolderBrowseRequest(string? Path, bool IncludeIsos);

public sealed record DriveEntry(string Path, string? Label, long TotalBytes, long FreeBytes);

public sealed record FolderEntry(string Name, string Path);

public sealed record FileEntry(string Name, string Path, long SizeBytes, DateTimeOffset ModifiedUtc);

/// <summary>File transfer between the portal and a host (protocol 5): fixed-size chunks, base64 in the agent channel.</summary>
public static class FileTransfer
{
    public const int ChunkBytes = 4 * 1024 * 1024;
    /// <summary>Base64 length of a full chunk.</summary>
    public const int MaxChunkBase64 = (ChunkBytes + 2) / 3 * 4;
    public const long MaxUploadBytes = 1L << 40; // 1 TB
}

public sealed record FileListRequest(string Path);
public sealed record FileReadRequest(string Path, long Offset, int Length);
public sealed record FileChunk(long Offset, long TotalBytes, DateTimeOffset ModifiedUtc, string Data, bool Eof);
public sealed record FileWriteBeginRequest(string Folder, string Name, long SizeBytes, bool Overwrite);
public sealed record FileWriteBeginResult(Guid UploadId, string Path);
public sealed record FileWriteChunkRequest(Guid UploadId, long Offset, string Data);
public sealed record FileWriteCommitRequest(Guid UploadId, string Sha256);
public sealed record FileWriteAbortRequest(Guid UploadId);
public sealed record FileWriteResult(string Path, long SizeBytes, string Sha256);

public sealed record FolderListing
{
    public string? Path { get; init; }
    public string? Parent { get; init; }
    public IReadOnlyList<DriveEntry> Drives { get; init; } = [];
    public IReadOnlyList<FolderEntry> Folders { get; init; } = [];
    public IReadOnlyList<IsoFile> Isos { get; init; } = [];
    /// <summary>ListFolder only: all files (hidden/system/linked excluded).</summary>
    public IReadOnlyList<FileEntry> Files { get; init; } = [];
    /// <summary>Free space of the drive containing Path.</summary>
    public long? FreeBytes { get; init; }
    public bool Truncated { get; init; }
}

public sealed record CheckpointRequest(Guid VmId, string? Name, string? CheckpointId, bool IncludeChildren);

/// <summary>Hyper-V virtual switch types (New-VMSwitch).</summary>
public static class SwitchTypes
{
    /// <summary>Bound to a physical network adapter: VMs reach the physical network.</summary>
    public const string External = "External";
    /// <summary>VMs and the host only.</summary>
    public const string Internal = "Internal";
    /// <summary>VMs only.</summary>
    public const string Private = "Private";
    public static readonly string[] All = [External, Internal, Private];
}

/// <summary>
/// NetAdapterName (External only) = name of a physical adapter as returned by ListNetAdapters. AllowManagementOs
/// (External only): the host keeps using the adapter through a virtual adapter on the switch.
/// </summary>
public sealed record NewSwitchRequest(string Name, string Type, string? NetAdapterName, bool AllowManagementOs, string? Notes);

/// <summary>A switch identified by its id (names are not unique in Hyper-V); Name is used for messages only.</summary>
public sealed record SwitchRef(string SwitchId, string? Name);

public sealed record NetAdapterEntry(string Name, string? Description, string? Status, string? LinkSpeed, string? MacAddress, string? SwitchName);

/// <summary>Hyper-V VM group types (New-VMGroup -GroupType).</summary>
public static class VmGroupTypes
{
    public const string Vm = "VMCollectionType";
    public const string Management = "ManagementCollectionType";
}

/// <summary>
/// One native group the portal wants on the host. Key = "&lt;portal group id&gt;:vms|mgmt"; Id = native id when already
/// linked (null = create, the agent creates it with a new id). VmIds = Hyper-V VM ids (VM collections);
/// MemberKeys = keys of VM collections (management collections).
/// </summary>
public sealed record VmGroupSyncItem(string Key, string Name, string GroupType, Guid? Id, IReadOnlyList<Guid> VmIds, IReadOnlyList<string> MemberKeys);

/// <summary>Managed = native ids owned by the portal on this host: only these are modified or removed.</summary>
public sealed record VmGroupSyncRequest(IReadOnlyList<VmGroupSyncItem> Items, IReadOnlyList<Guid> Managed);

public sealed record VmGroupSyncResult
{
    /// <summary>Key -> native id of every desired group that exists after the sync.</summary>
    public IReadOnlyDictionary<string, Guid> Ids { get; init; } = new Dictionary<string, Guid>();
    /// <summary>Managed ids that were removed (or found already gone).</summary>
    public IReadOnlyList<Guid> Removed { get; init; } = [];
    public IReadOnlyList<string> Errors { get; init; } = [];
}

public sealed record NativeVmGroup(Guid Id, string Name, string GroupType, IReadOnlyList<Guid> VmIds, IReadOnlyList<Guid> GroupIds);

// ---------------------------------------------------------------- results

public sealed record VmConfig
{
    public required string Name { get; init; }
    public string? Notes { get; init; }
    public int Generation { get; init; }
    public string? State { get; init; }
    public string? Version { get; init; }
    public string? ConfigurationLocation { get; init; }
    public int ProcessorCount { get; init; }
    public int ProcessorReserve { get; init; }
    public int ProcessorLimit { get; init; }
    public int ProcessorWeight { get; init; }
    public long MemoryStartupBytes { get; init; }
    public bool DynamicMemoryEnabled { get; init; }
    public long MemoryMinimumBytes { get; init; }
    public long MemoryMaximumBytes { get; init; }
    public int MemoryBuffer { get; init; }
    public int MemoryPriority { get; init; }
    public string? AutomaticStartAction { get; init; }
    public int AutomaticStartDelay { get; init; }
    public string? AutomaticStopAction { get; init; }
    public string? CheckpointType { get; init; }
    public bool? SecureBootEnabled { get; init; }
    public string? SecureBootTemplate { get; init; }
    public bool? TpmEnabled { get; init; }
    public IReadOnlyList<VmDvdDrive> DvdDrives { get; init; } = [];
    public IReadOnlyList<VmNetworkAdapterConfig> NetworkAdapters { get; init; } = [];
    public IReadOnlyList<VmHardDisk> HardDisks { get; init; } = [];
    /// <summary>Protocol 14. Boot entries in firmware order; null = not read (older agent, or the host could not tell).</summary>
    public IReadOnlyList<VmBootEntry>? BootOrder { get; init; }
}

public sealed record VmDvdDrive(string? ControllerType, int ControllerNumber, int ControllerLocation, string? Path);

public sealed record VmNetworkAdapterConfig(string Id, string? Name, string? SwitchName, string? MacAddress, bool DynamicMac, int VlanId, string? VlanMode);

public sealed record VmHardDisk(string? ControllerType, int ControllerNumber, int ControllerLocation, string? Path);

public sealed record HvOperationOutcome
{
    public bool Ok { get; init; }
    public string? Error { get; init; }
    /// <summary>For multi-step operations: steps applied before a failure.</summary>
    public IReadOnlyList<string> Applied { get; init; } = [];
    public JsonElement? Result { get; init; }
}

/// <summary>HighlyAvailable (protocol 11): the VM was made a role of the cluster (null when it was not asked).</summary>
public sealed record NewVmResult(Guid VmId, string Name, string? ConfigurationLocation, string? DiskPath, string? Warning, bool? HighlyAvailable = null);

public sealed record HostDefaults(string? VirtualHardDiskPath, string? VirtualMachinePath, int LogicalProcessorCount, long MemoryCapacityBytes,
    IReadOnlyList<string> SupportedVersions, string? DefaultVersion);

public sealed record IsoFile(string Path, long SizeBytes, DateTimeOffset ModifiedUtc);

public sealed record CheckpointInfo(string Id, string Name, string? ParentId, DateTimeOffset CreatedUtc, string? Type, bool IsCurrent);

public sealed record SwitchInfo(string Id, string Name, string Type, string? NetAdapter, bool AllowManagementOs, bool EmbeddedTeaming, IReadOnlyList<string> ConnectedVms);

public sealed record HostDiskInfo(string Path, Guid? VmId, string? VmName, string? Controller, string? Format, string? DiskType,
    long? SizeBytes, long? FileSizeBytes, string? ParentPath);

// ---------------------------------------------------------------- console

/// <summary>
/// One console frame. <paramref name="Partial"/> (0.9.2+): the gateway accepts a frame with only the band of rows that
/// changed since the previous one. An older agent ignores it and keeps sending full frames (Rows = 0), so no protocol
/// version is needed.
/// </summary>
public sealed record ConsoleFrameRequest(Guid VmId, int MaxWidth, int MaxHeight, bool ForceFull, bool Partial = false);

public sealed record ConsoleFrame
{
    public int Width { get; init; }
    public int Height { get; init; }
    /// <summary>zlib-compressed RGB565 little-endian pixels, base64: the whole frame, or rows Top..Top+Rows-1. Null when unchanged.</summary>
    public string? Data { get; init; }
    /// <summary>First row of a partial frame (only with <see cref="ConsoleFrameRequest.Partial"/>).</summary>
    public int Top { get; init; }
    /// <summary>Number of rows of a partial frame; 0 = full frame.</summary>
    public int Rows { get; init; }
    public bool Unchanged { get; init; }
    public bool MouseAvailable { get; init; }
    public int GuestWidth { get; init; }
    public int GuestHeight { get; init; }
}

public enum ConsoleInputKind
{
    Scancodes,
    MouseMove,
    MouseButton,
    CtrlAltDel,
    TypeText,
}

public sealed record ConsoleInput
{
    public Guid VmId { get; init; }
    public ConsoleInputKind Kind { get; init; }
    public byte[]? Scancodes { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    /// <summary>1-based button index (1 left, 2 right, 3 middle).</summary>
    public int Button { get; init; }
    public bool Down { get; init; }
    public string? Text { get; init; }
}
