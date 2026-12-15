# Capability matrix

Legend — **Impl**: implemented in code · **Unit**: automated tests without Hyper-V · **Host**: validated on a real
Hyper-V host with VMs. "Host: pending" means the code path calls the documented API but has not yet been executed
against real VMs (see [real-host test plan](verification/real-host-test-plan.md)).

## Milestone 1

| Function | API (namespace `root\virtualization\v2` unless noted) | Min. version (per docs) | Privilege | Impl | Unit | Host |
|---|---|---|---|---|---|---|
| Detect Hyper-V / access | `Win32_Service` (vmms) in `root\cimv2`; `Msvm_VirtualSystemManagementService` count | WS2012 | none / Hyper-V Admins | ✅ | ✅ | ✅ non-admin → `AccessDenied` observed on Windows 11 26200 |
| Host facts | `Win32_OperatingSystem`, `Win32_ComputerSystem` (`root\cimv2`) | any | Users | ✅ | — | ✅ (Windows 11 26200) |
| List VMs | `Msvm_ComputerSystem` (filter `Name` = GUID) | WS2012 | Hyper-V Admins | ✅ | ✅ mapping | pending |
| Generation / config version | `Msvm_VirtualSystemSettingData` (`VirtualSystemType='Microsoft:Hyper-V:System:Realized'`, `VirtualSystemSubType`, `Version`) | WS2012 R2 (Gen2) | Hyper-V Admins | ✅ | ✅ parse | pending |
| vCPU / memory config | `Msvm_ProcessorSettingData.VirtualQuantity`, `Msvm_MemorySettingData.VirtualQuantity/DynamicMemoryEnabled` | WS2012 | Hyper-V Admins | ✅ | ✅ InstanceID parse | pending |
| Runtime stats | `Msvm_VirtualSystemManagementService.GetSummaryInformation` (0,1,4,101,103,104,105,106,109) | WS2012 | Hyper-V Admins | ✅ | — | pending |
| Guest shutdown availability | `Msvm_ShutdownComponent.OperationalStatus[0]==2` | WS2012 | Hyper-V Admins | ✅ | — | pending |
| Start / Resume | `Msvm_ComputerSystem.RequestStateChange(2)` + `Msvm_ConcreteJob` | WS2012 | Hyper-V Admins | ✅ | ✅ codes | pending |
| Turn off | `RequestStateChange(3)` | WS2012 | Hyper-V Admins | ✅ | ✅ | pending |
| Save | `RequestStateChange(6)` | WS2012 | Hyper-V Admins | ✅ | ✅ | pending |
| Pause | `RequestStateChange(9)` | WS2012 | Hyper-V Admins | ✅ | ✅ | pending |
| Reset | `RequestStateChange(11)` | WS2012 | Hyper-V Admins | ✅ | ✅ | pending |
| Guest shutdown | `Msvm_ShutdownComponent.InitiateShutdown(Force=false, Reason)` | WS2012 | Hyper-V Admins | ✅ | — | pending |
| Guest restart | `Msvm_ShutdownComponent.InitiateReboot(Force=false, Reason)` | **WS2016** | Hyper-V Admins | ✅ | — | pending |
| Out-of-portal change detection | periodic inventory diff (30 s) | — | — | ✅ | ✅ (via ingestion) | pending |

State mapping (`EnabledState`): 2 Running, 3 Off, 4/32774 Stopping, 6/32769/32779 Saved, 9/32768 Paused,
10/32770 Starting, 11 Resetting, 32773/32780 Saving, 32776 Pausing, 32777 Resuming, 32781–32792 critical variants.
Success proof: target state reached; for restart/reset additionally `OnTimeInMilliseconds`/`UpTime` lower than the
time since dispatch (**heuristic to be confirmed on real hosts**; if not observed the job ends `Unverified`).

Return codes mapped: 0 ok, 4096 job started, 32769 access denied, 32770 not supported, 32772 timeout,
32775 invalid state, 32781 guest locked (needs force), others → failed with the numeric code shown.

Availability by state (enforced in UI, API with fresh data, and agent):

| Operation | Allowed when | Destructive |
|---|---|---|
| Start | Off, Saved | no |
| Shutdown / Restart | Running + shutdown integration service OK | no (guest may refuse) |
| Turn off | Running, Paused, Starting, Stopping | **yes** (typed confirmation) |
| Reset | Running | **yes** (typed confirmation) |
| Pause | Running | no |
| Resume | Paused | no |
| Save | Running, Paused | no |

## v0.3 — configuration, creation, checkpoints, host resources, console, groups

Operations marked *PS* run in the fixed script `Ops\HvPortal.Ops.ps1` (Hyper-V PowerShell module, ADR-012).
"Unit" means gateway/agent automated tests with a test double for the host; the smoke test additionally verifies the
real gateway → agent → PowerShell path on a machine without Hyper-V rights (the script returns the real error).

| Function | API | Privilege | Online / offline | Impl | Unit | Host |
|---|---|---|---|---|---|---|
| Read VM configuration | *PS* `Get-VM`, `Get-VMProcessor`, `Get-VMMemory`, `Get-VMFirmware`, `Get-VMSecurity`, `Get-VMDvdDrive`, `Get-VMNetworkAdapter(+Vlan)`, `Get-VMHardDiskDrive` | Hyper-V Admins | both | ✅ | ✅ | pending |
| Name, notes, auto start/stop, checkpoint type | *PS* `Set-VM`, `Rename-VM` | Hyper-V Admins | both | ✅ | ✅ | pending |
| vCPU count | *PS* `Set-VMProcessor -Count` | Hyper-V Admins | **off only** (refused by API when the VM is not Off) | ✅ | ✅ | pending |
| CPU reserve / limit / weight | *PS* `Set-VMProcessor` | Hyper-V Admins | both (Hyper-V decides) | ✅ | ✅ | pending |
| Startup memory, dynamic memory min/max/buffer, weight | *PS* `Set-VMMemory` | Hyper-V Admins | toggling dynamic memory **off only**; runtime resize per Hyper-V rules | ✅ | ✅ | pending |
| Secure Boot on/off, template | *PS* `Set-VMFirmware` (Gen2) | Hyper-V Admins | **off only** | ✅ | ✅ | pending |
| Boot order (0.9.7, agent 0.9.7, ADR-052) | *PS* read `Get-VMFirmware().BootOrder` (Gen2) / `Get-VMBios().StartupOrder` (Gen1); write `Set-VMFirmware -BootOrder` / `Set-VMBios -StartupOrder` with the objects just read, reordered | Hyper-V Admins | **off only** (rule of the portal; what Hyper-V accepts on a running Gen2 VM is not verified) | ✅ | ✅ (the real script with stand-ins for the cmdlets) | pending (V97-V99) |
| Rename a VM with its disk files (0.9.7, agent 0.9.7, ADR-052) | *PS* `Rename-VM`; per disk file `Rename-Item` in its folder + `Set-VMHardDiskDrive -Path`; `Get-VMSnapshot`, `Get-VHD` (parents), `IsClustered`, `ReplicationState` for the refusals | Hyper-V Admins + NTFS rights of the agent account on the disk folders | name only: both; with files: **off only**, no checkpoints, not clustered, not replicated | ✅ | ✅ (the real script on real files, stand-ins for the cmdlets) | pending (V100, V101) |
| DVD: mount ISO from host library / eject | *PS* `Set-VMDvdDrive`, `Add-VMDvdDrive` | Hyper-V Admins | both | ✅ | ✅ | pending |
| vNIC: switch, disconnect, VLAN access/untagged, add vNIC | *PS* `Connect/Disconnect-VMNetworkAdapter`, `Set-VMNetworkAdapterVlan`, `Add-VMNetworkAdapter` | Hyper-V Admins | both (hot add per Hyper-V rules) | ✅ | ✅ | pending |
| New VHDX attached to the VM | *PS* `New-VHD` in `Get-VMHost.VirtualHardDiskPath`, `Add-VMHardDiskDrive` (file removed if attach fails) | Hyper-V Admins | SCSI hot add per Hyper-V rules | ✅ | ✅ | pending |
| Expand VHDX | *PS* `Resize-VHD` (grow only) | Hyper-V Admins | online for SCSI VHDX; not with checkpoints | ✅ | ✅ | pending |
| Create VM (Gen1/Gen2, CPU, memory, disk, switch, ISO + first boot, Secure Boot template, vTPM, start) | *PS* `New-VM`, `Set-VMProcessor`, `Set-VMMemory`, `Set-VMFirmware`, `Set-VMKeyProtector -NewLocalKeyProtector`, `Enable-VMTPM`, `Start-VM` | Hyper-V Admins | — | ✅ | ✅ | pending |
| Checkpoints: list (tree), create, apply, delete (+children) | *PS* `Get-VMSnapshot`, `Checkpoint-VM`, `Restore-VMSnapshot`, `Remove-VMSnapshot` | Hyper-V Admins | apply: API requires Off/Saved | ✅ | ✅ | pending |
| Host defaults, switches, VM disks, ISO library listing | *PS* `Get-VMHost`, `Get-VMHostSupportedVersion`, `Get-VMSwitch`, `Get-VHD`, `Get-ChildItem *.iso` (library roots only, depth 2, no reparse points) | Hyper-V Admins | — | ✅ | ✅ | pending |
| Console screen | `Msvm_VirtualSystemManagementService.GetVirtualSystemThumbnailImage` + `Msvm_VideoHead` | Hyper-V Admins | running VMs | ✅ | ✅ relay | pending |
| Console keyboard / Ctrl+Alt+Del / type text | `Msvm_Keyboard.TypeScancodes`, `TypeCtrlAltDel`, `TypeText` | Hyper-V Admins | running VMs | ✅ | ✅ relay | pending |
| Console mouse | `Msvm_SyntheticMouse.SetAbsolutePosition`, `SetButtonState` | Hyper-V Admins | integration services running | ✅ | ✅ relay | pending |
| Portal groups (folders), nesting, membership, RBAC inheritance | portal database | `groups.manage` (+`roles.manage` for access changes) | — | ✅ | ✅ | n/a |
| VM summary: creation time, configuration path, Hyper-V notes, replication mode/state/health, memory demand — agent 0.3.4 | `GetSummaryInformation` RequestedInformation 2, 3, 112, 113, 114, 115, 116; `Msvm_VirtualSystemSettingData.ConfigurationDataRoot` (learn.microsoft.com hyperv_v2/getsummaryinformation, msvm-summaryinformation) | Hyper-V Admins | MemoryAvailable/AvailableMemoryBuffer valid only with dynamic memory; demand = assigned × (100 − MemoryAvailable) / 100; ReplicationState/Health are the deprecated single-relationship values (Ex arrays not used yet) | ✅ | ✅ (ingestion) | pending (V27) |
| Host file explorer (browse, download, upload) — agent 0.3.3 | .NET `DirectoryInfo`/`FileStream` in the agent (no PowerShell) | agent service account (NTFS ACLs apply) | local fixed drives only; system/hidden/linked excluded | ✅ | ✅ (also e2e against the real agent on the dev machine) | pending (V21–V23) |
| Virtual switches: create (External / Internal / Private), remove — agent 0.5.0 | `New-VMSwitch`, `Remove-VMSwitch`, `Get-NetAdapter -Physical` (fixed script) | Hyper-V Administrators (external switches change the host network configuration) | SET teaming and VLAN on the host adapter not managed; delete refused while VMs are connected | ✅ | ✅ (validation, authorization, quotas, reconciliation logic) | pending (V38) |
| Apply checkpoint on a running VM — agent 0.5.0 | `Stop-VM -TurnOff` then `Restore-VMSnapshot` | Hyper-V Administrators | current state discarded (typed VM name) | ✅ | ✅ | pending (V39) |
| VM templates: create from a VM that is off, create a VM from a template, delete — agent 0.6.0 | `Get-VMHardDiskDrive`, `Get-VHD` (size, differencing), `Get-VMSnapshot`, `Copy-Item` of the .vhdx/.vhd files, `New-VM -VHDPath`, `Resize-VHD`, `Add-VMHardDiskDrive -ControllerType SCSI`, `Remove-Item` of the template disk files (fixed script) | Hyper-V Administrators; the agent account needs modify rights on the template library folder and on the VM location | the source VM is only read; a template is deleted with a typed name | ✅ | ✅ | pending (V46-V48) |
| Native VM groups (mirror of portal groups, import) — agent 0.3.2 | `Get-VMGroup`, `New-VMGroup -Name -GroupType -Id`, `Rename-VMGroup -VMGroup -NewName`, `Add-VMGroupMember` / `Remove-VMGroupMember -VMGroup (-VM \| -VMGroupMember)`, `Remove-VMGroup -VMGroup -Force` (group must be empty). Sources: learn.microsoft.com/powershell/module/hyper-v/{new,get,rename,remove}-vmgroup, {add,remove}-vmgroupmember (WS2016–2025) | Hyper-V Admins (to be confirmed on a real host) | ManagementCollectionType contains only VMCollectionType groups (documented); `VMMembers` / `VMGroupMembers` properties; the id property (`InstanceId`) is read defensively | ✅ | ✅ (fake agent) | pending (V17–V20) |
| Remote hosts through a management agent (ADR-022) — agent 0.4.0 | same WMI classes over DCOM with `ConnectionOptions.Username/SecurePassword` + packet privacy; typed operations through `Invoke-Command -ComputerName -Credential [-UseSSL] -FilePath HvPortal.Ops.ps1`; files through `\\host\X$` under `LogonUser(LOGON32_LOGON_NEW_CREDENTIALS)`; drives from `Win32_LogicalDisk` (learn.microsoft.com: connectionoptions, invoke-command, logonuserw) | administrator account of the host (UAC remote restrictions: built-in Administrator, or `LocalAccountTokenFilterPolicy = 1`) | firewall WMI/DCOM, WinRM 5985/5986, SMB 445 from the management server; WinRM HTTP in a workgroup needs TrustedHosts; no IPv6 literals | ✅ | ✅ (fake agent) | pending (V29–V34) |

Not in v0.3 (still research): boot order editing, TPM enable on existing VMs, controller management, VHD removal /
detach, NAT/QoS/SR-IOV, migration, Replica, backup. (Migration and backup arrived in v0.7.0, below.)

## v0.7.0 — agent protocol 9 (host health, VM move, VLAN networks, backups, storage folders, agent update)

"Unit" = gateway tests against the test double `FakeAgentDispatcher` and agent unit tests (validation, forbidden
constructs in the script, folder rules); **none of these Hyper-V paths has run on a real host yet**. Privileges are
those the agent runs with (*Hyper-V Administrators*, not an administrator) unless stated; "to be verified" means the
documentation of the cmdlet does not settle whether that is enough.

| Function | API (fixed script unless noted) | Privilege | Notes | Impl | Unit | Host |
|---|---|---|---|---|---|---|
| Host health (read-only) | CIM `Win32_ComputerSystem`, `Win32_BIOS`, `Win32_PhysicalMemory`, `Win32_Processor`; `Get-PhysicalDisk`, `Get-StorageReliabilityCounter`; `Get-Volume`; `Get-StoragePool -IsPrimordial $false`, `Get-VirtualDisk`; `Get-NetAdapter -Physical`; `Get-WinEvent` (System, filtered by provider; `Microsoft-Windows-Hyper-V-VMMS-Admin`; levels 1–2, 7 days); `Get-Service vmms, vmcompute, HvHost` | agent account; storage cmdlets and reliability counters may need administrator rights (to be verified) | each section read separately, unreadable sections reported in `errors`, status never better than what was read (ADR-036) | ✅ | ✅ (overall status rules) | pending (V52) |
| Move VM to another host | `Move-VM -VM -DestinationHost [-IncludeStorage -DestinationStoragePath <folder>\<name>]` | agent account on the source; live migration enabled by the administrators on both hosts (`Enable-VMMigration`, `Set-VMHost -VirtualMachineMigrationAuthenticationType Kerberos`). **Requirement to confirm (unverified):** CredSSP cannot work (the move is started by a service, no interactive sign-in on the source), so Kerberos only; the virtual service account appears on the network as the source's computer account `HOST$`, which must be allowed to manage Hyper-V on the destination (e.g. *Hyper-V Administrators* there), possibly with constrained delegation (V54) | running VM = live migration, VM off = moved; without storage only for files on shared storage; destination name from the portal's records; workgroup hosts outside a cluster not expected to work (ADR-035) | ✅ | ✅ | pending (V54) |
| Move VM files on the same host | `Move-VMStorage -VM -DestinationStoragePath <folder>\<name>` | agent account + NTFS rights on the destination | online; refused when the destination folder is not empty | ✅ | ✅ | pending (V55) |
| VLAN of new and added adapters (portal networks) | `Set-VMNetworkAdapterVlan -Access -VlanId` after `New-VM` / `Add-VMNetworkAdapter`; on failure `Disconnect-VMNetworkAdapter` | Hyper-V Admins | switch + VLAN from the portal network, resolved by the gateway at request and execution (ADR-030); change of an existing adapter's VLAN unchanged since v0.3 | ✅ | ✅ | pending (V53) |
| New folder (file explorer) | .NET `Directory.CreateDirectory` in the agent (no PowerShell) | agent account (NTFS) | inside the allowed storage folders only | ✅ | ✅ | pending (V50) |
| Allowed storage folders | `<agent data>\storage.json` written by `Install-Agent.ps1 -StorageFolders`; checked in-process by `HostFolderBrowser.CheckFolder` / `HostFileAccess.CheckAllowed` | — | fail closed on an invalid file; remote hosts: list from the portal (ADR-034) | ✅ | ✅ | pending (V50–V51) |
| Backup readiness | `Get-Command Export-VMSnapshot, Import-VM, Mount-VHD`, `Get-VM` (CheckpointType, State, Heartbeat), `Get-VMIntegrationService` (matched by id), write test (`Set-Content`/`Remove-Item`), `Get-PSDrive` free space | agent account; repository: see below | the integration service id used (`84EAAE65-…`) must be confirmed to be the backup (VSS) service (V56) | ✅ | ✅ | pending (V56) |
| Backup of a VM | `Set-VM -CheckpointType` (temporarily), `Checkpoint-VM -Passthru`, `Export-VMSnapshot -Path`, `Remove-VMSnapshot`, `Get-FileHash -Algorithm SHA256`, `Copy-Item`; shares with credentials `New-PSDrive -PSProvider FileSystem -Credential` (process scope) | Hyper-V Admins; on a share without credentials both Hyper-V (vmms, export/import) and the agent's virtual account are expected to reach it as the **computer account** `HOST$` of the host — **unverified** (V58); with credentials the export goes to a local staging folder first | production checkpoints use the guest's backup integration service and may fall back to standard: the type Hyper-V reports is recorded, application consistency is **not** claimed (ADR-031) | ✅ | ✅ | pending (V56–V58) |
| Verify / delete / list restore points | `Get-Item`, `Get-FileHash`, `Remove-Item -Recurse` (only a folder whose manifest has the same point id), `Get-ChildItem` + manifest read | agent account (local) / computer account or stored credentials (shares) | verify compares with the manifest (not signed) | ✅ | ✅ | pending (V62) |
| Restore a VM (new, replace, test) | `Compare-VM -Path <vmcx> -Copy [-GenerateNewId] -VirtualMachinePath -SnapshotFilePath -SmartPagingFilePath -VhdDestinationPath`, `Import-VM -CompatibilityReport`, `Rename-VM`, `Disconnect-/Connect-VMNetworkAdapter`; Replace: `Stop-VM -TurnOff`, `Remove-VM`, `Rename-Item` of the disks; Test: `Start-VM`, `Get-VM` heartbeat, `Stop-VM -TurnOff`, `Remove-VM`, `Remove-Item` of its folder | Hyper-V Admins + NTFS rights on the destination | Replace removes the VM from Hyper-V before the import (not re-registered if the import fails); test = heartbeat OK within the time limit | ✅ | ✅ | pending (V59–V60) |
| Restore one disk | `Copy-Item`, `Add-VMHardDiskDrive -ControllerType SCSI` | Hyper-V Admins | copy named `<disk>-restored-<stamp>` | ✅ | ✅ | pending (V61) |
| File restore from a restore point | `Mount-VHD -ReadOnly -Passthru`, `Get-VHD`, CIM `Win32_DiskDrive` → `Win32_DiskPartition` → `Win32_LogicalDisk`, `Dismount-VHD`; browsing and reading in-process (.NET) | *Hyper-V Administrators* is **not** enough for `Mount-VHD` (observed on a real host: `0x80070522`); the agent account also needs `SeManageVolumePrivilege`, granted by `Install-Agent -FileRestore Enabled` (ADR-050; **to be verified** that it is sufficient, V94); guest NTFS permissions apply to the agent account | only volumes with a drive letter; agent-owned list, idle detach 2 h; not for remote hosts | ✅ | ✅ | pending (V61) |
| Agent update | agent: `schtasks.exe /Query`, `/Run`; task (SYSTEM): `Get-AuthenticodeSignature`, `Test-FileCatalog -Detailed`, `Expand-Archive`, `Install-Agent.ps1`; packaging: `New-FileCatalog`, `Set-AuthenticodeSignature`; registration: `Register-ScheduledTask` + `Schedule.Service` COM `SetSecurityDescriptor` | service account: read + run the task only (SDDL `GRGX`); the task runs as SYSTEM | signed packages only, signer pinned to the installed agent, no downgrade (ADR-029) | ✅ | ✅ | pending (V64) |

## Later milestones (research notes; not implemented)

| Function | Planned API | Notes |
|---|---|---|
| Disks / DVD | `AddResourceSettings` / `RemoveResourceSettings`, `Msvm_ImageManagementService` (Create/Resize/ValidateVirtualHardDisk) | path validation, reparse point checks, ownership of VHDX vs other VMs |
| Checkpoints | `Msvm_VirtualSystemSnapshotService` (CreateSnapshot, ApplySnapshot, DestroySnapshot); `Msvm_VirtualSystemSettingData.UserSnapshotType` (production / production-only / standard) | merge monitoring through `OperationalStatus[1]=32772` |
| Native VM groups | `Msvm_VirtualSystemCollection`, `Msvm_CollectionReferencePoint`… | `CollectionType` VM vs management collection |
| Switches / NICs | `Msvm_VirtualEthernetSwitchManagementService`, `Msvm_EthernetPortAllocationSettingData`, VLAN `Msvm_EthernetSwitchPortVlanSettingData` | changes that can cut management require pre-checks and rollback timer |
| Live/storage migration | `Msvm_VirtualSystemMigrationService` | standalone hosts done in v0.7.0 with `Move-VM` / `Move-VMStorage`; between nodes of a cluster done in v0.9.0 with `Move-ClusterVirtualMachineRole` (ADR-041) |
| Failover clusters (v0.9.0, ADR-041) | inventory: WMI `root\MSCluster` (`MSCluster_Cluster`, `MSCluster_Node`, `MSCluster_Resource` *Virtual Machine*), `Win32_Volume` CSVFS; status: `Get-Cluster`, `Get-ClusterNode`, `Get-ClusterQuorum`, `Get-ClusterParameter` (witness share / account name only), `Get-ClusterNetwork`, `Get-ClusterSharedVolume(State)`, `Get-ClusterStorageSpacesDirect`, `Get-StoragePool`, `Get-VirtualDisk`, `Get-PhysicalDisk`, `Get-StorageJob`, `Get-StorageFaultDomain`, `Get-ClusterResource`, `Get-ClusterGroup`; changes: `Suspend-ClusterNode -Drain`, `Resume-ClusterNode`, `Enable/Disable-StorageMaintenanceMode`, `Add-ClusterVirtualMachineRole`, `Move-ClusterVirtualMachineRole`, `Move-ClusterSharedVolume` (0.9.1); 0.9.1 status also reads `Get-HealthFault` (S2D Health Service), `Get-SRGroup` / `Get-SRPartnership` (Storage Replica, when installed) and the core cluster group | cluster access for the agent account via `Grant-ClusterAccess` (Install-Agent `-ClusterAccess`); storage, Health Service and Storage Replica cmdlets may need administrator rights (unverified, real-host plan V72–V83) |
| Replica | `Msvm_ReplicationService` | M3+ |
| Backup | `Msvm_VirtualSystemSnapshotService` (recovery snapshots), `Msvm_VirtualSystemReferencePointService`, RCT via `Msvm_ImageManagementService` / `GetVirtualDiskChanges`, VSS | v0.7.0 does full copies with `Export-VMSnapshot`; incremental chains (RCT, reference points) still research; consistency levels must be reported as obtained |
