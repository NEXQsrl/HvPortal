# Testing

## v0.9.7 — boot order in the VM settings, rename of a VM with its disk files (2026-12-15, development machine)

Agent protocol 14 (ADR-052). This machine has no Hyper-V rights: **nothing here was run against Hyper-V**. What the
operations script does was run for real in Windows PowerShell 5.1, on real files, with stand-ins for the Hyper-V
cmdlets; what Hyper-V itself answers is in the real-host plan (V97-V101).

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Agent.Tests` | 199 | pass — adds 22. `Protocol14Tests` (5): protocol 14, `RenameVm` and a `SetVmConfig` with `bootOrder` need it, `RenameVm` is a change; names and boot keys refused by the validation, a long refused input in well under a second; the rules the script must keep (checks before any change, exact permutation, the objects of Hyper-V passed back). `OpsScriptRunTests` (17, the real `HvPortal.Ops.ps1`): rename with files renames only the disks that carry the name (as it is or in the portal's file form), in their folder, and attaches each where it was; name only on a running VM; a refused attach half way puts files and name back; nothing touched when the name exists, the VM is not off, has checkpoints, is clustered or replicated, or the new file exists; disks outside the allowed folders, missing, or parents of differencing disks keep their name with the reason; boot order read with one key per entry (two alike get `#2`) and reordered with the objects returned; an order with a missing, repeated or unknown key changes nothing; Generation 1 order |
| `tests/HvPortal.Gateway.Tests` | 263 | pass (8 min) — adds 4 (`RenameAndBootOrderTests`, test double): rename needs `vm.config.compute` and, with files, `vm.config.storage` (refusals audited); refused for an invalid or equal name, a name of another VM of the host, a VM that is not off / has checkpoints / is clustered when files are asked, an agent before 0.9.7; the job renames the VM in the records and its message lists renamed and kept files; the job is authorized again when it runs and never sent to an older agent; boot order read with the settings, changed with `vm.config.compute` on a VM that is off, refused when running, with invalid keys or an older agent, and a stale order fails without changing anything |
| `web`: `npx tsc -b --noEmit`, `npx vitest run` | 16 | pass (IT and EN dictionaries have the same keys) |
| `HvPortal.Ops.ps1` in the PowerShell 5.1 and 7 parsers | 2 | no errors |

`docs/openapi/v1.json` regenerated (adds `POST /vms/{id}/rename`). **Not run**: the smoke test and the browser e2e (a
real agent on this machine reports no VM, so neither the *Boot order* block nor the *Rename* dialog can be opened
there: the pages are type-checked and built, **not seen in a browser with a VM**). **Not verified**: everything
Hyper-V does — the entries `Get-VMFirmware` returns for real VMs and their type names, `Set-VMFirmware -BootOrder` and
`Set-VMBios -StartupOrder` with the reordered objects, `Set-VMHardDiskDrive -Path` after the rename of a file and the
start of the VM afterwards, NTFS rights of the agent account on the disk folders.

## v0.9.6 — installers where Windows tools cannot be started by a script (2026-11-27, development machine)

Reported from a real host with 0.9.5: the agent setup stopped at `Program 'sc.exe' failed to run: Access is denied`,
with the service stopped and its files already replaced (ADR-051). Reproduced here only in its effect: a program
Windows cannot start gives the same exception and error id (`ApplicationFailedException`, `NativeCommandFailed`) at the
same line. The security product of that host is not known and none like it is installed here, and this machine has no
elevated session: the fix is **not verified against the real Service Control Manager nor on that host** (V95, V96).

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Agent.Tests` | 177 | pass — adds 14 (`InstallerScriptTests`, the scripts run in Windows PowerShell 5.1). On functions of `Common.ps1`: a tool that cannot be started is told apart from a tool that returned an error (the real `sc.exe` queried for a missing service; a file Windows refuses to start), by full path, with a message that gives the cause and the command; the failure actions are read from the registry value (ours, one of Windows, short, truncated, missing) and the state of a real service is read; only the settings that differ are listed (path without quotes or in another case, account in another case, dedicated account not looked at); a registered service is not touched (no tool, no WMI call, nothing created); with `sc.exe` refused the settings only it can write become one warning with the four commands and it is asked once, with `sc.exe` available the four commands of the earlier releases are run; the account of a service left as `LocalSystem` is set through WMI without `sc.exe`, through `sc.exe` when WMI refuses, is an error naming both when neither works, and is an error when WMI answers 0 but nothing changed; a new service is created with its virtual account and an empty password, or as before when that is refused; a failed upgrade puts the previous files back and starts the service without hiding the first error, does not start an agent that was not enrolled, reports a service that does not start and does not empty the folder when the copy is missing; membership of *Hyper-V Administrators* and the removal of the service use the cmdlets and WMI before any tool. On the **real** `Install-Agent.ps1` and `Install-Gateway.ps1`, started as the updater task of the portal starts them, with stand-ins only for what needs administrator rights and no Windows tool able to start (4 cases): the upgrade of a registered service installs the new files and starts it with no tool, no WMI call and no group change; when the service cannot be registered the installer ends with an error that says why, the new version is never started and the previous one is back in place and started. A text check: no `& sc.exe` / `net.exe` / `secedit.exe` by name, no `Add-Type` / `Start-Process` in the four scripts, and everything between the replacement of the files and the start is inside the `try` that undoes it |
| `tests/HvPortal.Gateway.Tests` | 259 | pass (9 min) — same count; run for the version and because `SetupLogicTests` reads the real `Install-Gateway.ps1` and `Install-Agent.ps1` (parameters declared for the setup, refusals before the service is stopped) |
| Installer scripts (PowerShell 5.1 and 7 parser, all `installer\*.ps1`) | 12 × 2 | pass |
| By hand: the real `Install-Agent.ps1` with the same stand-ins, output read in full | 2 runs | as expected: with `sc.exe` refused and a registered service the upgrade ends with exit code 0 and one warning listing the four commands; with the service as `LocalSystem` and WMI refusing, exit code 1, *The previous version was put back and HvPortalAgent runs again*, the error names WMI and `sc.exe` |

Read on this machine (no change made): the registry values `Start`, `DelayedAutostart`, `ServiceSidType`,
`FailureActionsOnNonCrashFailures` and the layout of `FailureActions` of nine Windows services, compared with what
`sc.exe qc` / `qfailure` report for them. **Not run**: the web suites, the smoke test and the setup pages (no change
there: only the version number), a real installation, upgrade or uninstallation (needs an elevated session), the
update of an agent or of the gateway from the portal (needs a signed release). **Not verified**: that the values
written by `sc.exe failure` for our three restarts are read back as equal (if they were not, every upgrade would ask
`sc.exe` once more and, where it is refused, warn — never fail), `New-Service -Credential` with a virtual account,
`Win32_Service.Change` with a virtual account, `Win32_Service.Delete`, `Add-LocalGroupMember` with a service account.

## v0.9.5 — file restore: the right to attach a backup disk (2026-11-11, development machine)

Reported from a real host with 0.9.4: *Browse files* failed at `Mount-VHD` with `0x80070522` after the staged copy
(ADR-050). The fix is **not verified on a real host** (V94): this machine has neither Hyper-V rights nor a backup.

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Agent.Tests` | 163 | pass — same count; `Protocol9Tests` now also checks that the script tests the right before the repository is opened and before any copy, maps `0x80070522`, and lists the missing right in the repository check |
| `tests/HvPortal.Gateway.Tests` | 259 | pass (10 min) — same count; `SetupLogicTests`: `-FileRestore` is sent only when chosen, never for a management agent, refused with another value, and is declared by the real `Install-Agent.ps1` as a string |
| Setup pages (`HvPortal.Agent.Setup.exe --render`, IT and EN) | 7 × 2 | looked at: the new box fits on the *Service account* page, off by default; the summary shows the choice |

Not run: the web suites (no change there), `Install-Agent.ps1 -FileRestore` itself (needs an
elevated session and changes the local security policy). On this machine `whoami /priv` as read by the script lists no
`SeManageVolumePrivilege` for a standard user, which is the case the script refuses.

## v0.9.4 — storage jobs, cluster problems on the dashboard, update page, rename/delete, PowerShell queue, WMI diagnostics (2026-11-11, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 259 | pass (11 min) — adds 10. `StorageJobAndUpdateRulesTests` (6): a storage job keeps its identity across reads, a job no longer listed is *NotReported* and never completed, Completed / Failed only from what Windows says, ended jobs forgotten after a day, a job listed twice is one job, an unreadable storage section changes nothing; a running job is a Warning with the lowest reported percentage and **no percentage when Windows gives none**, a failed job Critical, a suspended one a Warning, completed jobs no problem, also without S2D; Storage Replica copy in progress = Warning, stopped = Critical; an update is *installed* only when the requested version runs, *failed* only for a result written after the request. `ClusterTests` +2: a cluster with a read older than three intervals or with no node agent connected is never `Ok` (list, stored view), and who may not read the cluster gets neither status nor problems; storage jobs through `/status` across four reads (duplicate, unreadable section, completed, vanished, failed) and maintenance still blocked by a job without percentage. `HostFileTests` +2: rename / delete need `host.files.manage` (upload rights are not enough: 403 + audit; unseen host 404), never over an existing name, delete needs `confirmName`, only empty folders, in-use and missing files, agents before protocol 13 are not asked; Hyper-V files, system folders, drives, traversal, UNC, and folders the portal uses (template library, ISO library, staging folder, VM folder) are refused before the agent is asked, each refusal audited. `FolderLimitsTests`: a folder user cannot rename or delete outside the storage paths of the folder, nor a storage path itself. `HostFileTests` also: the host list carries `canManageFiles` only for who holds the permission; an upload does not replace a Hyper-V file; a storage path of a VM folder is `path_in_use`. `PortalUpdateTests`: `install.outcome` pending after the hand-over, failed with the updater's reason; `/auth/state` gives the version anonymously, `/system/updates` does not. OpenAPI regenerated |
| `tests/HvPortal.Agent.Tests` | 163 | pass — adds 28. `HostFileServiceTests` +5 (an upload with *Replace* never replaces a virtual disk, at its start or at its end; a new one is accepted), of which 4 on a real NTFS folder next to the test binaries: rename never replaces, Hyper-V files neither renamed nor deleted nor used as new name, files in use and hidden entries refused; a folder is renamed only without Hyper-V files or links below it (symbolic link created and refused); delete removes a file or an empty folder only (hidden content counts, read-only and in-use files stay); protocol 13, `IsMutating`, validation incl. a 5 000-character refused input in under a second. `OperationGateTests` (6): at most N at once and the rest wait, refusal when the time runs out, a cancelled wait frees nothing, long copies never take the reserved slots, limits clamped, totals made of measured values only, the script returns its timing and reads storage jobs with or without S2D including completed ones. `WmiDiagnosticsTests` (17): 15 HRESULTs to their kind, timeouts and refused identities, the message keeps the original error and its code is read back by the gateway. Five existing tests updated for protocol 13 |
| `web`: `tsc -b`, `vitest`, `vite build` | 16 | pass — adds 11 (`lib/portal-update.test.ts`): phases of the update page (waiting, restart, success only on the requested version, updater failure, rollback after four answers on another version, no polling while downloading, backoff, stored run resumed or dropped), tab of each cluster problem, problems listed once / without notes / without unreadable clusters / without the agent of a host already listed as offline. IT and EN dictionaries have the same keys |
| `scripts/dev/Invoke-SmokeTest.ps1` (real Kestrel, real agent of this build, throw-away gateway on 28443/28444) | 46 | pass — the 0.9.4 agent enrolls, connects with protocol 13, reports `AccessDenied` with `wmi_access_denied: ...` (no Hyper-V rights here), and a script operation goes through the new queue and returns the Hyper-V error, not a success |
| Visual check (static build, API stubbed, Edge headless; IT light, EN dark, phone 390 px) | 11 views × 3 | pass, no JavaScript error, no horizontal overflow at 390 px — dashboard *Needs attention* with cluster problems, cluster Storage tab with the storage jobs section, file explorer row menu and delete dialog, host page with the WMI explanation, update page (preparing, installing, restarting, success, failure with the updater's reason resumed from the stored run), a drop-down open (list drawn by the portal, chosen entry marked) |

Measured on the development machine (`GetHostDefaults` through the real script, as the agent starts it): 1.3–1.9 s wall
clock per operation (2.9 s cold), 0.57–1.08 s of it before the script's first statement, 0.12–0.24 s for the Hyper-V
module, 134–140 MB peak working set; 8 at once: 3.4 s, about 1.1 GB together (`docs/performance-powershell.md`).

**Not verified here** (no Hyper-V rights, no cluster, no signed release to update to): what `Get-StorageJob` really
returns for each job state and how long Windows keeps ended jobs (V87); the update page against a real update, a wrong
publisher and a rollback (V88); the dashboard with a real degraded cluster (V89); rename / delete on CSV paths, through a
management agent, with NTFS denials and files locked by vmms (V90); the cost of operations and the queue on a loaded
host (V91); which HRESULT each WMI failure really produces (V92). One new agent test failed once in six runs before its
positive steps were made to retry: on this machine the antivirus keeps a just-written file open for an instant, so a
rename or delete right after a write can be refused as *in use* (the product reports it as such; the test now waits).

## v0.9.3 — rescan of a share reachable from one host only (2026-11-10, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 249 | pass — `BackupTests` adds 1: with no staging folder every host is named with its reason and the message points to *cluster page > Nodes > Set on all nodes*; a rescan from the host chosen in the dialog uses that host (refused with its own reason when it has no staging folder, accepted when it has one); without a choice the host of the last check is used first when it can use the repository (the fake agent now records the host of each command) |
| `tests/HvPortal.Agent.Tests` | 135 | pass — `Protocol9Tests` adds 1: no file is written with `Set-Content`/`Add-Content`/`Out-File`; the repository write test and the restore point manifest go through `Write-RepositoryText` |
| `web`: `tsc -b`, `vitest` | 5 | pass — *Rescan* dialog with the host picker (hosts without a staging folder marked, link to set it) |

Repository check on a share opened with credentials (reported on a real host: *Could not find a part of the path
'\\server\share\server\share\server\share\.hvportal-write-test-…'*): reproduced on the development machine in Windows
PowerShell 5.1 with a drive `New-PSDrive -Root \\localhost\C$`. On such a drive `Set-Content -LiteralPath` writes the
share path three times, both for a share root and for a sub-folder, while `New-Item`, `Copy-Item`, `Get-ChildItem` and
`Get-Content` work. The same `Set-Content` wrote the manifest of every backup, so the backups to those repositories
would have failed at their last step. `Write-RepositoryText` (the provider path + `[IO.File]::WriteAllText`) was run on
the development machine on a drive at a share root, on a drive at a sub-folder and on a local folder: the write test and
the manifest are written and read back (`Get-Content -Raw | ConvertFrom-Json`). Not run here: a drive opened with the
`-Credential` of a NAS (real-host plan V84).

## v0.9.2 — faster console (2026-11-10, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 248 | pass — `ConsoleFrameMessageTests` (3): full frames keep the original binary layout, partial frames carry first row and row count, a band outside the frame is never sent as partial. The console integration test also checks that after `{"t":"caps","partial":true}` the agent is asked for partial frames and the browser receives a type-2 message (row 1, 1 row) |
| `tests/HvPortal.Agent.Tests` | 134 | pass — `ConsoleFrameTests` (3): equal frames have no changed rows, the band goes from the first to the last changed row, frames of a different size (or a zero stride) are sent whole |
| `web`: `tsc -b`, `vitest`, `vite build` | 5 | pass |

Not measured: the real frame rate and key-to-screen latency (they depend on how fast Hyper-V produces the thumbnail and
on the network) — real-host plan V85. The development machine has no Hyper-V rights, so no real frame was captured.

## v0.9.1 (third part) — backup staging folder on every node of a cluster (2026-11-10, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 245 | pass — `ClusterTests` adds 1: setting the backup staging folder of the nodes needs `hosts.manage` or `backup.manage` (refusal audited); with a share with credentials and a job protecting a VM of one node, the repository list names **both** nodes (the VM can move); a rescan chosen by the portal lists every node with its reason; a node refusing the path (no such drive) changes nothing on any node and the refusal is returned, a drive root is refused; without `replaceExisting` a node keeps its own folder; audited per host and for the cluster; afterwards no node is listed and the rescan works; the cluster view returns `can.setBackupStaging` and the number of repositories with credentials. `BackupTests` unchanged (the single-host rescan still answers `staging_required`). OpenAPI regenerated |
| `tests/HvPortal.Agent.Tests` | 131 | not changed (no agent change) |
| `web`: `tsc -b`, `vitest`, `vite build` | 5 | pass |
| Visual check (static build, API stubbed, Edge headless; IT light, EN dark, phone) | 4 views × 3 | pass, no JavaScript error, no horizontal overflow at 390 px — cluster summary notice, Nodes tab section with the folder of each node and *Set on all nodes* dialog, repository list naming the host without folder |

Not run on real hosts: backups of cluster VMs to a NAS with credentials from each node (real-host plan V84).

## v0.9.1 (second part) — cluster state, copies of the data, Health Service and Storage Replica; portal updates from GitHub (2026-11-10, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 244 | pass — adds `PortalUpdateTests` (3, ADR-042): status, check, settings and install need `settings.manage` (3 refusals audited), GitHub is never contacted by reading the status, only by *check*; a release older than the portal is not an update, a failed check is stored and audited as Failure; install refuses a download whose SHA-256 does not match (nothing staged, updater not started), a release without checksum, a version that is not the latest found and a blocked updater (`container`), then stages the setup and `request.json` and starts the updater once (audited); only `https://github.com` / `api.github.com` URLs without user info are accepted. `ClusterRulesTests` adds 1: core cluster group / resource not online, Health Service faults (critical for Critical/Fatal), Storage Replica not in sync. `SetupLogicTests`: the gateway option `-DisableRemoteUpdate` exists in `Install-Gateway.ps1` with the type sent by the setup. OpenAPI document regenerated (4 new paths) |
| `tests/HvPortal.Agent.Tests` | 131 | pass — the script rule test also checks that `GetClusterStatus` reads `Get-HealthFault` and `Get-SRGroup` only where those cmdlets exist (still no changing verb in the branch) |
| PowerShell parser (7 and 5.1) on `installer\Update-HvPortalGateway.ps1`, `Common.ps1`, `Install-Gateway.ps1`, `Uninstall-HvPortal.ps1`, `Ops\HvPortal.Ops.ps1` | — | pass |
| `web`: `tsc -b`, `vitest` (IT/EN keys, no key defined in two dictionary files), `vite build` | 5 | pass — the new vitest found that the first portal-update texts reused 4 keys of the agent updates (`upd.title`, `upd.lastOk`, ...), which replaced those texts: renamed `pupd.*`; also `vm.path` defined twice (same text, one removed) |
| Screenshots of the README (static build, API stubbed, Edge headless, 1440×900) | 7 | pass, no JavaScript error — cluster summary (IT/EN, dark), storage tab (copies of the data, repair job with time left), nodes, new VM node picker, *Settings > System > Updates*. Sample data, not a real cluster |

Not run: the updater task end to end (download from the real GitHub release, signature check, upgrade keeping the
settings) — it needs a signed gateway installed as a service and a newer signed release (real-host plan V82); the
Health Service, Storage Replica and core group reads on a real cluster (V83).

## v0.9.1 (first part) — owner of cluster shared volumes, problems per node, VMs under the cluster, select fixes (2026-11-09, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 240 | pass — `ClusterTests` adds 2: moving the owner of a CSV needs `hosts.maintenance` (refusal audited), refuses an invalid name, a volume that does not exist, the node that already owns it and clusters with only 0.9.0 agents (`agent_outdated`), runs as job `cluster.storage` on the destination node with the node name from its inventory; the cluster list returns the problems of the last read and those of each node only to who reads the cluster status |
| `tests/HvPortal.Agent.Tests` | 131 | pass — adds 1: `MoveClusterSharedVolume` needs protocol 12 (agent 0.9.1), is mutating, volume names validated (also a long refused input, quickly), the script branch only runs `Move-ClusterSharedVolume`. Version assertions moved to protocol 12 |
| `web`: `tsc -b`, `vitest` (IT/EN keys), `vite build` | 4 | pass |
| Visual check of the static build with the API stubbed (Edge headless) | IT/EN, light/dark, phone | pass — tree: VMs of a cluster under the cluster after its nodes, problem icon on the cluster and on the node (problems in the tooltip); host page with the problems of its node; Storage tab *Move owner* dialog; node picker of the new VM wizard (state, free memory, suggested node). The open list of native selects follows the dark theme (`color-scheme`): not visible in a headless screenshot, to be checked by eye |

## v0.9.0 — failover clusters: one agent per node, cluster status, capacity, node maintenance, highly available VMs (2026-11-09, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 238 | pass — adds `ClusterTests` (9, ADR-041): creating a cluster needs `hosts.manage` + re-authentication (refusal audited), creates a pending host per node with its own enrollment (`-ClusterAccess Full` in the command) and takes hosts already in the portal, a host in one cluster only, removing a node / deleting the cluster keeps the hosts and deletes the role assignments on the cluster; a standalone host is unchanged (no cluster fields, no `GetClusterStatus` sent, maintenance and highly available VMs refused with `not_in_cluster`, normal VM creation as before); the cluster is read through another node when one agent fails (`readByNode`, nodes tried), with every agent gone the status is never Ok, a node down is critical; Cluster role assignments apply to the nodes and their VMs, the status needs the cluster scope (who reads one node sees the cluster without status, others nothing), an unknown cluster scope refused; maintenance needs `hosts.maintenance` (refusal audited), is blocked by a repair job (audited Denied), needs the warnings acknowledged (VM not highly available), runs as job `host.maintenance` with the node name taken from the node's inventory, another node is refused while the first is paused, *Exit* with failback runs through the other node when the node's agent is gone; a highly available VM needs a CSV of the chosen node, a name not used on any node, agent protocol 11; a VM moved by the cluster keeps its record, groups and history (no duplicate while both nodes report it); inside a cluster only highly available VMs are moved, with `MoveClusterVm` and the node name of the destination; a host whose Windows cluster differs (or a standalone host that is a node) is flagged and never changed. `ClusterRulesTests` (8): status rules (nodes, witness, CSV space and redirected access, S2D pool/volumes/disks/repair, agents, unreadable sections → Unknown, notes do not change the level), capacity with one node lost (memory of the highly available VMs vs free memory of the others minus 2 GB, vCPU ratio, S2D reserve, unknown memory not guessed), maintenance checks (other node not up, repair running, insufficient memory, witness on two nodes, already paused, not a node, VMs not highly available as warning), exit, CSV paths and node names. `SetupLogicTests`: `-ClusterAccess` exists in `Install-Agent.ps1` with the type sent by the setup, read from the setup data (`cluster=full`) and from the command, never for a management agent |
| `tests/HvPortal.Agent.Tests` | 130 | pass — adds `Protocol11Tests` (7): the cluster operations and `NewVm.HighlyAvailable` need protocol 11 (agent 0.9.0), only the changes are mutating, draining may run longer than 30 minutes; node names validated (injection-like and long inputs refused quickly), maintenance actions and failback validated; a highly available VM is refused unless its folder is a real CSV of this host (this machine has none); CSV roots are recognised only by path **and** CSVFS file system, junctions still refused; node state names; script rules: `GetClusterStatus` changes nothing and never reads the cloud witness key, maintenance uses `Suspend-ClusterNode -Drain -Wait` / `Resume-ClusterNode -Failback` and turns storage maintenance off before resuming, never evicts/stops/forces, `MoveClusterVm` moves only clustered VMs by id, `NewVm` says when the VM is NOT highly available. Version assertions moved to protocol 11 |
| PowerShell parser (5.1) on `Ops\HvPortal.Ops.ps1` and `installer\Install-Agent.ps1` | — | pass |
| `web`: `tsc -b`, `vitest` (IT/EN keys), `vite build` | 4 | pass |
| Graphical setup: build (`-p:SetupComponent=Agent`) and `--render` of every page (IT) | 8 pages | pass — the storage page shows the new *Node of a failover cluster* option without clipping |
| Visual check of the static build with the API stubbed in the browser (Edge headless, test harness in the session scratchpad) | 2 languages × light/dark + phone | pass — cluster summary (problems with what to do, capacity cards), nodes (state, agent, memory, maintenance), storage (CSV, S2D pool, volumes, repair job, disks), quorum, maintenance dialog (blocking problems, warnings, storage maintenance option), new VM wizard on a cluster (node with state and free memory, suggested node, *highly available*), inventory tree with the cluster; no JavaScript error, no horizontal overflow at 390 px. Found and fixed: two maintenance problems shown with an unreplaced `{…}` (parameters not sent by the server; the client now falls back to the server message). Data in this check is a stub of the API: it says nothing about what a real cluster reports |

Not validated on a real cluster (the development machine has neither Hyper-V rights nor a cluster): `root\MSCluster`
inventory, the FailoverClusters / Storage cmdlets and their rights with the agent account, `Grant-ClusterAccess` for
`NT SERVICE\HvPortalAgent`, draining and storage maintenance, `Add-ClusterVirtualMachineRole`,
`Move-ClusterVirtualMachineRole`, CSV mount points in the folder pickers — real-host plan V72–V80.

## v0.8.1 — backup fixes, license, third-party notices (2026-11-08, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 221 | pass (the additions are listed below, "After the 0.8.0 release") |
| `tests/HvPortal.Agent.Tests` | 123 | pass (no agent change) |
| `web`: `tsc -b`, `vitest` (IT/EN keys, staging folder suggestion) | 4 | pass |
| `installer/Build-Release.ps1 -SigningCertificateThumbprint <self-signed NEXQ S.r.l.>` | 123 + 221 | pass with tests; the published build was then repeated with `-SkipTests` after documentation and build-script changes only (PolyForm Shield `LICENSE`, `NOTICE`, `THIRD-PARTY-NOTICES.txt`). Checked: `LICENSE`, `NOTICE` and `THIRD-PARTY-NOTICES.txt` (303 KB, 59 .NET and 150 npm packages) in the release root, `gateway\` and `agent\`; the agent package contains them next to its signed catalog (`catalogSigned: true`). Published as the only GitHub release (`v0.8.1` on commit `98b3ece`), sizes of the uploaded setups equal to the local files |

## v0.8.0 — resource use history of VMs, confirmation code for Microsoft accounts, sign-out after inactivity (2026-11-08, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 220 | pass — adds `VmMetricsTests` (4, ADR-039): the history is read with `inventory.read` on the VM (a user without roles gets 404) and metering is changed only with `vm.config.compute` (refusal audited, nothing sent to the agent), refused with `agent_outdated` for agent protocol 9; the job `vm.metering` re-stamps the Hyper-V id and records the state; a stored sample combines the inventory readings of the period (average 40 / peak 60 from 20 and 60, assigned memory average and peak, lowest available memory) with the Hyper-V totals, VMs without metering are not collected; disk, IOPS and network rates are differences of the totals over the time Hyper-V measured (1 MB/s, 0.5 MB/s, 100 IOPS, 2 Mbit/s), a total going back is a reset (no negative values); after 10 days the counters are reset once (audited `vm.metering.reset`); samples older than 10 days are deleted; metering turned off outside the portal is followed, metering turned on outside the portal is adopted; deleting a VM deletes its history; series keep gaps (more than three intervals without samples), never more than 600 points, 95th percentile and totals across a gap. `UserOnboardingTests` (2, ADR-038): a Microsoft account confirms with a one-time code typed again (case and spaces ignored), a wrong code does not re-authenticate, a code works once, only in its session, is discarded after 5 wrong attempts, a password is not accepted instead, local accounts get `password_required`, without a session 401, success and failures audited; `logout?reason=idle` revokes the session with that reason and is audited as such |
| `tests/HvPortal.Agent.Tests` | 123 | pass — adds `Protocol10Tests` (3): the three metering operations need protocol 10 (agent 0.8.0), only the changes are mutating, arguments validated (VM id), the script branch `GetVmMetrics` changes nothing and measures only VMs with metering on (one failing VM does not hide the others), `SetVmResourceMetering` acts on the VM by id and reports the state Hyper-V has afterwards, `ResetVmResourceMetering` refuses a VM without metering. Version assertions moved to protocol 10 |
| PowerShell parser on `Ops\HvPortal.Ops.ps1` (5.1) | — | pass |
| `web`: `tsc -b`, `vitest` (IT/EN keys), `vite build` | — | pass |
| Visual check of the static build served with the gateway CSP, API stubbed in the browser (Edge headless, test harness in the session scratchpad) | 18 | pass — *Resource use* tab: 6 charts drawn with their series in light, dark and phone width, no horizontal overflow, no CSP violation (the chart colors are CSS variables set through the style property, no inserted `<style>`); range 10 days requests `hours=240`; "Turn off" on a Microsoft account opens the confirmation-code dialog, the typed code is accepted and the request retried; inactivity (browser clock moved forward): no warning before 15 minutes, warning with a 3-minute countdown, mouse movement does not dismiss it, "Stay signed in" does, at the end `logout?reason=idle` and the sign-in page explains why. Data in this check is a stub of the API: it says nothing about what a real host reports |

| `installer/Build-Release.ps1 -SigningCertificateThumbprint <self-signed NEXQ S.r.l.>` (full, with tests) | 123 + 220 | pass — release 0.8.0: 14 files signed, agent package `signed: true, selfSigned: true, catalogSigned: true`, `setup\HvPortal.Gateway.Setup.exe` (139 MB) and `setup\HvPortal.Agent.Setup.exe` (42 MB); setups not driven through an installation |

After the 0.8.0 release (next release): `Protocol9Tests` adds *the backup staging folder must be on a drive the host
has* (`drive_not_found` with the host's drives, from the inventory); `BackupTests` checks that a rescan of a share with
credentials from a host without staging folder says `staging_required` (it said "no connected host") and works once
the folder is set; the host page suggests a staging folder on the host's drive with most free space, inside its
storage folders (`web/src/lib/staging.test.ts`, 3 tests).

Not validated on a real host: Measure-VM and Get-VM values of real VMs, the enable/disable/reset cmdlets, rates against
what the guest sees (real-host plan V69–V71). The confirmation code and the inactivity sign-out do not depend on Hyper-V.

## v0.7.0 — backups, VM move, host health, networks with VLAN, storage folders, agent update from the portal (2026-11-07, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 214 | pass — adds `Protocol9Tests` (10): a VM is deleted with its disk files only with the explicit `deleteDisks` (job operation `DeleteWithDisks`, typed name, `vm.delete`, refused with `agent_outdated` for an agent older than 0.7.0 instead of keeping the disks silently; without the flag configuration only, as before); a portal network is a switch + VLAN and a VM created on it or whose adapter is put on it gets that VLAN (switch and VLAN taken from the network by the gateway, also when the job runs; an unknown network refused); changing the VLAN of a network re-tags only the adapters on the old switch + VLAN and only for VMs the user may reconfigure (others listed as skipped); host health read live only by who reads the host, overall state never better than what was read (unreadable sections → Unknown, stopped `vmms` → Critical), `agent_outdated` with protocol 8; VM move to another host keeps the portal record (same id, new host, events), needs `vm.migrate` on the VM **and** `vm.create` on the destination (refusals audited), respects folder limits and the storage folders of the destination; storage move follows the storage rules of the host; storage folders are read-only for hosts with their own agent (`decided_on_the_host`) and editable for remote hosts (`hosts.manage`, validated, sent to the management agent); new folders need `host.files.write` and agent 0.7; outdated agents listed with the reason they cannot be updated (not connected, agent older than 0.7.0, no updater task, unsigned package), update jobs only for agents that can check the package, job succeeds only when the agent reconnects with the new version, "update all" skips the others; the package on the agent port needs an agent client certificate. Adds `BackupTests` (7): repositories need `backup.manage`, their password is sealed, never returned nor audited and only reaches the agent inside a command; a job backs up its VMs and the VMs of its groups, closes the run and applies the retention (newest points kept, kept points never removed); a failed backup gives a failed point and a failed run, a lost result is reconciled as *Unverified*, never *Ok*; restores create a new VM, or replace the original only with the typed confirmation, and restore tests report what was checked (a failed test is reported as failed); files of a restore point are browsed only by who attached the disk, downloads are audited; API tokens are shown once, stored hashed, read backup status only (`/api/v1/public/backup/*`), revocable, other API calls refused; notification settings validated (HTTPS webhooks, SMTP) and their secrets write-only. After the code review of this
release the tests also check: the webhook address is sealed in the database (not only masked in the API), a masked
address sent back under another name is refused, `localhost` / loopback / link-local / `[::1]` webhooks are refused,
SMTP credentials without TLS are refused, attaching a backup disk on another host needs `host.files.write` there (a
backup operator is refused and audited), `GET /backup/mounts` really returns the list (it was mapped as a
`RequestDelegate` and answered an empty 200), storage folders cannot be set for a remote host whose management agent
is older than 0.7.0. `SetupLogicTests`: `Stop-HvPortalService` used by the installers, new `Install-Agent.ps1` parameters `-StorageFolders` and `-DisableRemoteUpdate` checked against the script, storage-folder rules of the agent wizard |
| `tests/HvPortal.Agent.Tests` | 120 | pass — adds `Protocol9Tests` (14): `Install-Agent.ps1` keeps several storage folders separate (runs the installer line in Windows PowerShell 5.1: the old `@(Test-StorageFolders ...)` turned two folders into one invalid path during an upgrade), delete with disks needs protocol 9, every check of `RemoveVmWithDisks` (Off/Saved, no checkpoints, files of other VMs and their parent chains, extension, allowed storage folders) comes before `Remove-VM`, files deleted one by one, never recursively; protocol 9 required for every new operation, for VLANs on new VMs/added adapters and for agent updates; VLAN 1-4094 with a switch; UNC share paths checked without backtracking (long refused inputs answered at once), hidden `$` shares refused; repository credentials only for shares, staging folder required, password never in `ToString`; backup/restore requests name exactly one restore point folder, restore tests are isolated (disconnected network, not started); moves and new folders follow the folder rules; allowed storage folders restrict every path the portal can use (browsing, files, VM locations, ISO/template libraries, backups) and an invalid `storage.json` blocks every folder (fail closed); files of an attached backup disk are reachable only inside its volumes; an update request is a version, a SHA-256 and a bounded size; `Update-HvPortalAgent.ps1` installs only packages whose signed catalog and agent executable are signed by the publisher of the installed agent, refuses older versions and restores on failure; the ops script removes the backup checkpoint in `finally`, never deletes the original disks on restore (renamed `*.pre-restore-<stamp>`). Existing tests updated to protocol 9 and the 12-hour limit for disk copies |
| PowerShell parser on `Ops\HvPortal.Ops.ps1`, `installer\*.ps1` (5.1) | — | pass |
| `web`: `tsc -b`, `vitest` (IT/EN keys), `vite build` | — | pass |
| `web/e2e/ui-smoke.mjs` (Edge headless, fresh gateway + real agent on this machine) | 84 | pass — updated for the new navigation (Users & roles and Audit are reached from the tree of the Settings area, no longer top icons) and adds: the backup area (overview and every tab) renders, the network tab of a host shows its portal networks (VLAN), the host page has the health tab, host settings show the allowed storage folders, the backup staging folder and the agent section, Settings has the Notifications and API tokens tabs; the update guide shows the agent table with the package state (the e2e package is unsigned: "update from the portal" is correctly not offered); no CSP violation or page error on any of them. The agent of this machine has no Hyper-V rights, so the health tab and the backup pages show no host data |

| `installer/Build-Release.ps1 -SigningCertificateThumbprint <self-signed NEXQ S.r.l.>` (full, with tests) | 120 + 214 | pass — release 0.7.0: 14 files signed, agent package manifest `signed: true, selfSigned: true, catalogSigned: true` (`HvPortal.Agent.cat` and `Update-HvPortalAgent.ps1` in the zip), `setup\HvPortal.Gateway.Setup.exe` (139 MB) and `setup\HvPortal.Agent.Setup.exe` (42 MB, also in `gateway\packages`); the setup wizards were rendered (`--render`), not driven through an installation |

Nothing that needs Hyper-V was run on
a real host — backups (checkpoint + export, NAS share with credentials and staging), every restore mode, restore tests,
file restore (`Mount-VHD`), Move-VM / Move-VMStorage, host health cmdlets, VLAN on adapters, the updater task and its
security descriptor, the end-to-end self-update, the storage folders on a real agent and the upgrade with a locked
`clrjit.dll`. Here the host side is the test double `FakeAgentDispatcher` and the scripts are checked by parsing and by
their text. See the real-host test plan for the items to validate.

## v0.6.0 — VM templates, readable audit, navigation icons, path pattern fix (2026-11-06, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 196 | pass — adds `TemplateTests` (5, ADR-028): a template is created only from a VM that is off, on a host with a template library (system and network folders refused), the agent is told to copy into `<library>\<template id>`, the record becomes *Ready* with the disks reported; a VM from the template gets the caller's name and resources and the template's disks, location and generation whatever the request says (injected `templateDisks` / `templateRoots` / generation ignored), a larger boot disk is kept and a smaller one raised to the template's; a creation without a template never reaches the agent with template fields; rename; delete with the typed name removes the files; a template cannot be used on another host. Permissions: an operator sees no template and cannot create, rename, delete or set the library (refusals audited); who creates VMs on the host uses the template but cannot change it and is not told where the files are; an administrator of another host does not see it; agents with protocol 7 never receive template commands (`agent_outdated`). Folder limits: every disk of the template counts against the disk quota at request time, the folder's users see the templates of the hosts opened to them. States: a failed copy leaves a *Failed* template that cannot be used and is cleaned by deleting it; a lost result (channel dropped, then reconciliation) gives *Unverified*, never *Ready*; a requester who loses the permission before execution leaves no template and nothing is sent; a template that stops being ready while a creation is queued fails that job (`template_not_available`), no VM is created; the library path rules answer at once on long refused paths. Adds `AuditListTests` (2): entries carry the name of their resource (current, or the recorded one when the resource was deleted), search by the name of a host or group, several action prefixes, period, correlation id; the list needs `audit.read` (refusal recorded) |
| `tests/HvPortal.Agent.Tests` | 106 | pass — adds `TemplateOperationTests` (5): a template folder is exactly one level below the library and named by an id (other folders, traversal, system and network paths refused, also by the agent before PowerShell runs); a VM from a template only takes .vhdx/.vhd files inside the library (template fields without disks are refused, not ignored); protocol 8 required for `NewTemplate`, `RemoveTemplate` and `NewVm` with template disks; copies may run up to 8 hours while everything else keeps 30 minutes; script rules (source VM only read: off, no checkpoints, no differencing or pass-through disks, nothing left behind on failure; template deletion file by file, never recursive, nothing deleted when the folder holds anything else; `NewVm` copies and never moves template disks); **path rules answer at once** on long refused names (see below) and accept/refuse the same paths as before |
| PowerShell parser on `Ops\HvPortal.Ops.ps1` (5.1) | — | pass |
| `web`: `tsc -b`, `vitest` (IT/EN keys), `vite build` | — | pass |
| `web/e2e/ui-smoke.mjs` (Edge headless, fresh gateway + real agent on this machine) | 80 | pass — adds: audit rows describe actions in words with the name of the resource, who acted and how, translated outcome, never raw JSON; a row expands to its details (action code, fields); filter by area; search by the name of a host; template library of the host saved from its settings (a path that is not a local folder is refused before saving); Templates page with its explanation and the tree of hosts; in the dark theme the navigation icons are white, at least 36 px high and **only the current section is highlighted** |
| Update of an existing database: gateway 0.6.0 started on a copy of the data directory left by the 0.5.1 e2e | — | pass — migration `VmTemplates` applied (new table, `Hosts.TemplateLibraryPath`), `PRAGMA integrity_check` ok, portal answers |
| `installer/Build-Release.ps1 -SigningCertificateThumbprint <self-signed NEXQ S.r.l.>` (full, with tests) | 106 + 196 | pass — release 0.6.0 |

**Defect found while writing these tests** (threat model D3): the pattern that validates folder paths
(`HostPaths`, `OperationPolicy`, and its copies in the web client) took exponential time on a long folder name followed
by a refused character: one request with such a path kept a thread busy indefinitely (the test host hung for 10
minutes before it was stopped). The pattern is rewritten so that it cannot backtrack; the new tests feed paths of 150-200
characters ending with `:`, `|`, `*` and require the answer within 2 seconds, on the agent contract and on the gateway.

Not executed (needs a host with Hyper-V access): creating a template from a real VM, creating VMs from it, deleting it,
copy times, the behaviour with checkpoints / differencing / pass-through disks. Here the host side is the test double
`FakeAgentDispatcher` and the script is checked by parsing and by its text; the e2e agent has no Hyper-V rights, so no
VM exists there and "Create template" is never offered. Real-host test plan V46–V48. The audit descriptions cover the
actions the gateway writes today; an action without a description is shown with its code.

## v0.5.1 — VM groups already on a host imported automatically (2026-11-06, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 189 | pass — adds to `VmGroupTests` (ADR-027): the first mirroring pass of a host imports the groups it already has with nobody signed in (management collection with its VM collections, standalone VM collection), the native groups are byte-for-byte as before (nothing created, renamed, emptied or removed), audit entry by `system`; empty groups and a management collection with an empty member are left alone and listed as not imported; it runs once per host (a group made later is taken only by the import on request, which still takes everything); a portal group with role assignments is never filled (suffixed group, the scoped operator still gets 404 on the VM, the VM keeps its native group); a group naming a VM the inventory has not reported waits, attempts are spaced, and it is imported once the VM is known; `Gateway:VmGroups:AutoImport=false` switches it off (no listing sent to the host); the selection rules alone (VM collection in two management collections, empty management collection, member added to an owned collection, unknown VM) |
| `tests/HvPortal.Agent.Tests` | 101 | pass (no agent change) |
| `web`: `tsc -b`, `vitest` (IT/EN keys), `vite build` | — | pass |
| `web/e2e/ui-smoke.mjs` (Edge headless, fresh gateway + real agent on this machine, packages directory of the release) | 69 | pass — unchanged checks on the 0.5.1 build |
| Update of an existing database: gateway 0.5.1 started on a copy of the data directory left by the 0.5.0 e2e | — | pass — migration `VmGroupAdoption` applied, `PRAGMA integrity_check` ok, portal answers; the statement that marks the hosts already organised by the portal was run verbatim on that copy with a link row added (host marked with its last mirroring time, integer like the other dates) |
| `installer/Build-Release.ps1 -SigningCertificateThumbprint <self-signed NEXQ S.r.l.>` (full, with tests) | 101 + 189 | pass — release 0.5.1, 13 files signed plus the two setups |

Not executed (needs a host with Hyper-V access and existing VM groups): the automatic import against real `Get-VMGroup`
output, and that Hyper-V is left unchanged by the mirroring pass that follows it. Here the host side is the test double
`FakeAgentDispatcher`; the e2e agent has no Hyper-V rights, so the import never starts there. Real-host test plan V45.

## v0.5.0 — networks, group limits, user deletion, automatic database copies, navigator, graphical setups (2026-11-06, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 185 | pass — adds `SetupLogicTests` (18, graphical setups, ADR-026): field rules of the wizard (names, ports, thumbprint, fingerprint, token, account, firewall addresses, gateway URL), options to script parameters (the enrollment token is never among them), settings read back from the service environment on an update, portal data line and PowerShell command both parsed, parameters file valid JSON whatever the values, the real `Invoke-Setup.ps1` run with a stub installer (typed literal values, hostile strings not executed, unknown parameter refused), every parameter name and type checked against the real `Install-Gateway.ps1` / `Install-Agent.ps1`, and the gateway installer refuses (ports, certificate) before it stops the running service; `DownloadTests` extended: agent setup absent (null in the listing, 404), served with size and SHA-256, download audited, refused without `hosts.manage`. Adds `FolderLimitsTests`: limits of a group need `groups.manage` + `hosts.manage` (group administrator, host-scoped admin and reader refused and audited, nothing changed) and are validated (ranges, unknown host, system folders, UNC); a *Folder administrator* creates VMs only in their group, only on the enabled host, network and storage (location set by the gateway), within VM / vCPU / memory / disk quotas, and is placed in the group without `groups.manage`; dynamic memory needs a maximum under a memory quota; configuration changes are limited too (vCPU, memory, new disk, network) and the new disk folder is decided by the gateway (a client-sent folder is ignored); queued creations reserve the quota, the limits are checked again when the job runs (`quota_exceeded`) and a host removed from the limits revokes a queued job; parent limits apply to subgroups and bind administrators; virtual switches need `network.manage` (reader refused, audited), group users get private networks only, within the quota, owned by the group and deletable only by them or by host administrators (typed name), external switch with adapter for host administrators, protocol 6 agents never receive the new operations; group users reach only the group's storage paths in the file explorer (list, download, upload refused and audited outside); user deletion (no `users.manage` refused, confirmation, not yourself, sessions and assignments removed, open session stops working); automatic database copy verified, pruned after 7 days, restricted to `settings.manage`; checkpoint apply on a running VM with a protocol 7 agent, refused with protocol 6. Existing tests updated: VM notes need `inventory.annotate` and are a configuration job; no portal description any more |
| `tests/HvPortal.Agent.Tests` | 101 | pass — adds switch argument validation (names, types, adapter only for external), new-disk folder rules, protocol 7 requirements (switch operations, disk folder), script branches for the new operations, VM turned off before `Restore-VMSnapshot` |
| `web`: `tsc -b`, `vitest` (IT/EN keys), `vite build` | — | pass |
| `web/e2e/ui-smoke.mjs` (Edge headless, fresh gateway + real agent on this machine, packages directory of the release) | 69 | pass — adds: "Add host" opens on the guided setup with the connection data line (gateway name, CA fingerprint, token, role; never localhost) and the setup file downloads with the SHA-256 shown; the guide page documents both installation methods (the PowerShell one keeps the commands); the tab bar of the host page has no scrollbar (nothing overflows it, bar hidden when it scrolls sideways); icon-only navigation above the tree on every page, new group dialog with advanced limits, limits and usage on the group page, user deleted from Users & roles, automatic database copy on demand listed in Settings, navigator trees of Networks and Tasks (status filter from the tree), guide pages reached from the tree; the earlier checks pass with the new layout (no CSP violations or page errors) |
| PowerShell parser on `Ops\HvPortal.Ops.ps1` (5.1) | — | pass |
| `installer/Build-Release.ps1 -SigningCertificateThumbprint <self-signed NEXQ S.r.l.>` (full, with tests) | 101 + 184 | pass — release 0.5.0, 13 files signed plus the two setups (`setup\HvPortal.Gateway.Setup.exe` 138 MB, `setup\HvPortal.Agent.Setup.exe` 42 MB, the latter also in `gateway\packages`), agent package manifest `signed: true, selfSigned: true`; rebuilt with `-SkipTests` after later changes (render of the failure page, a regression test, guide texts and loading state), with the suites above re-run on the final sources |
| Setup programs: `--render` (both components, IT and EN) | 28 pictures | looked at — every page of the two wizards and both outcomes of the last page; texts fit, no clipping |
| Setup programs of the release: `--extract`, `Get-AuthenticodeSignature` | — | pass — payload unpacked without elevation; `gateway\` (392 files) and `agent\` (232 files) identical by SHA-256 to the release folders, `installer\` contains `Invoke-Setup.ps1` and the install scripts; both setups carry the NEXQ signature (reported `UnknownError` here: self-signed root not trusted on this machine) |

Not executed (need a host with Hyper-V access): creating and removing virtual switches, checkpoint apply on a running
VM, the creation wizard inside a group, disk usage read from a real host, the new-disk folder: real-host test plan
V38–V42. The e2e host has no Hyper-V rights, so "New network" is not offered there and the dialog is covered by type
checks only. On this machine the antivirus blocks executables started from `%TEMP%` ("Access is denied"): the e2e
gateway was started with `dotnet HvPortal.Gateway.dll` and the agent from `artifacts\e2e\agent`.

Not executed (needs elevation, which this session does not have): an installation or an update through the two setup
programs — here the wizards were only rendered, never driven to an installation. What is covered is the logic it relies on (tests
above), the wrapper script against a stub installer, the pages (rendered) and the payload. The elevation prompt,
SmartScreen with the self-signed signature, the staging folder and its ACL, PFX import, the pre-filled update and the
agent enrollment through "Paste from the portal" are in the real-host test plan (V43–V44).

## v0.4.0 — management agents, icon-only copy buttons, disk expansion check (2026-11-06, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 158 | pass — adds management agents / remote hosts (ADR-022): every endpoint refused without global `hosts.manage` (host-scoped admin and read-only user, denial audited, nothing changed); password encrypted with the key ring, bound to the host id, absent from API responses, list and audit, connection details hidden from host viewers, kept on update without password, replaced with a new one; input validation (IP needs `HOST\user`, localhost, UNC, IPv6, bad user, empty password, unknown agent, duplicate computer); no enrollment token for remote hosts; moving a host reconfigures both agents; agent in use cannot be deleted, revoked agent disconnected and refused for new hosts; host delete reconfigures its agent; enrollment of a management agent returns role Management and creates no host |
| `tests/HvPortal.Agent.Tests` | 97 | pass — adds computer-name and user-name rules, password never in `ToString`, command routing (host agent refuses targeted commands, management agent refuses untargeted or unknown targets, protocol 6 requirement), target registry (unchanged targets kept, changed credentials replaced, invalid skipped), administrative-share path mapping both ways, remote launcher contains a single `Invoke-Command -FilePath` of the fixed script and no dynamic code or certificate-check bypass |
| `web`: `tsc -b`, `vitest` (IT/EN keys), `vite build` | — | pass |
| Follow-up (same day): `tests/HvPortal.Gateway.Tests` | 158 | pass — off-only fields extended (automatic stop action; Generation 1 NIC/disk hot-add) in `FieldsRequiringOff`; agent package manifest `selfSigned` reported as such (and never when `signed` is false) |
| `installer/Build-Release.ps1 -SigningCertificateThumbprint <self-signed NEXQ S.r.l.>` (full, with tests) | 97 + 158 | pass — 12 files (gateway/agent `HvPortal.*.exe/.dll`, every `.ps1`) carry the NEXQ S.r.l. signature (`Get-AuthenticodeSignature`: `UnknownError` = untrusted root on the build machine, expected until the `.cer` is imported); `installer\HvPortal-CodeSigning.cer` in the release and in the agent zip, whose installer scripts are now the signed ones; manifest `signed: true, selfSigned: true` |

| Installer scripts (PowerShell 5.1 and 7 parser, all `installer\*.ps1`) | — | pass; `Edit-UserRightsInf` checked on a sample `secedit` export: adds the SID to the 5 rights, idempotent, removal clears only that SID (rights left empty are written empty), other rights untouched; `New-RandomPassword` 40 chars with all four classes |
| `web`: guide page *Microsoft Entra ID sign-in* — `tsc -b`, `vitest` (IT/EN keys), `vite build` | — | pass |

Not executed: anything that needs a real remote Hyper-V host (WMI/DCOM, WinRM, SMB with credentials): real-host test
plan V29–V34; VM settings rules on a running VM: V35. Not executable on the development machine (no elevation):
`Install-Agent.ps1 -ServiceAccount` (user creation, `secedit`, `Win32_Service.Change`, uninstall cleanup) — V36; the
gateway port check and private-key grant with a CA PFX on port 443 — V37. Effect of the self-signed signature on Defender/SmartScreen or
other antivirus products after importing the certificate was not observed. `web/e2e/ui-smoke.mjs` was not re-run.

## v0.3.4 — Docker image and settings UI (2026-11-05)

| Check | Result |
|---|---|
| `docker build -f docker/Dockerfile` (SPA + gateway linux + cross-published win-x64 agent package) | ok |
| Container from `docker/docker-compose.yml` (read-only FS, non-root, cap_drop ALL) | healthy; migrations applied; setup token in the log |
| `Invoke-SmokeTest.ps1` against the container, **real Windows agent enrolled over mTLS** | 45/46 — the failing check reads the token file of its own copy of the data folder; inside the container the file is removed after setup (verified with `docker exec`) |
| Inside the container | `/data` 0700, files 0600 (uid 1654), key ring `kek-aesgcm` from the variable (no `kek.bin`), Data Protection keys encrypted with the key ring |
| Container restart on the same volume | healthy, data readable |
| `tests/HvPortal.Gateway.Tests` | 153 (adds KEK wrapping: env KEK, id binding, wrong KEK refused, generated KEK flagged, invalid values) |
| `web/e2e/ui-smoke.mjs` | 58 — adds Settings tabs, inputs aligned in the same row (security, Entra, backup), "?" help with tooltip |

Not executed in the container: restore applied by "Restart now" (restart policy) and Entra sign-in.

## v0.3.4 run (2026-11-05, development machine)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Gateway.Tests` | 148 | pass — adds user creation with role (anti-escalation: amplification refused, user not created), MFA enrollment forced after the first password change, Entra settings validation and encrypted secret (not in DB plain text nor audit), **Entra flow with a test identity provider**: PKCE/state/nonce in the authorize request, not-provisioned / foreign-signature / bad-nonce / other-tenant / forged-state refused, binding by object id, same UPN with another object id refused, no password sign-in for Entra users, Entra re-authentication of the session |
| `tests/HvPortal.Gateway.Tests` (later in v0.3.4) | 150 | pass — adds portal backup round trip (privileged-only, weak passphrase refused, sealed file, wrong passphrase refused, preview writes nothing, typed confirmation, staged restore applied at "startup", previous state kept, post-change user gone, sessions revoked, audit entry, audit chain valid) and VM summary details (notes/path/creation time stored, memory demand computed, notes change event, older agent does not erase values) |
| `web/e2e/ui-smoke.mjs` | 54 | pass — adds new-user dialog (type, role, MFA at first sign-in), user created with role, Entra section with redirect URI in Settings, sealed backup download and restore preview |

Not executed: sign-in against a real Entra tenant (needs an app registration): real-host test plan V24–V26.

## v0.3.3 run (2026-11-05, development machine, non-administrator)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Agent.Tests` | 79 | pass — adds upload state machine on the real file system (hidden temporary file, retried chunk ignored, gap refused, verified commit, no overwrite by default, hash mismatch leaves the existing file and removes the temporary one, abort), chunked reads, **files open for writing refused**, hidden files refused, file-name rules, protocol 5 |
| `tests/HvPortal.Gateway.Tests` | 144 | pass — adds file permissions (read vs write, host scope), blocked/invalid paths, 3-chunk download with audit SHA-256, in-use file 409, 2-chunk upload with SHA-256, conflict without overwrite, overwrite, invalid names, protocol gate |
| `web/e2e/ui-smoke.mjs` | 49 | pass — adds the file explorer **against the real agent on this machine**: system folders hidden at C:\, download equals the file on disk, 5 MB upload lands on disk byte-identical, overwrite confirmation, declined replacement leaves the file unchanged |
| `web` Vitest | 1 | pass |

## v0.3.2 run (2026-11-05, development machine, non-administrator)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Agent.Tests` | 68 | pass — adds `SyncVmGroups` argument validation (names, keys, types, members), protocol 4 requirement, script contains the VM group operations and limits removal to managed groups |
| `tests/HvPortal.Gateway.Tests` | 141 | pass — adds mirroring with native hierarchy (VM + management collections), rename in place, member changes, deletion, **foreign native groups untouched**, unchanged plan not re-sent, protocol-3 agents skipped (`agent_outdated`), import (management → parent + sub-groups, never merging into groups with role assignments, links, idempotent, audited, permissions), planner flattening of deep trees |
| `web/e2e/ui-smoke.mjs` | 44 | pass — adds the host tab "Gruppi VM Hyper-V" |
| `scripts/dev/Invoke-SmokeTest.ps1` | 46 | pass (agent protocol 4) |
| `web` Vitest | 1 | pass |

The ops script was parse-checked with Windows PowerShell 5.1 and PowerShell 7. The VM group cmdlets were **not**
executed (no Hyper-V rights here): real-host test plan V17–V20.

## v0.3.1 run (2026-11-05, development machine: Windows 11 Business 26200, non-administrator)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Agent.Tests` | 66 | pass — adds VM-location rules (system folders, UNC, traversal, streams, device paths), folder browser against the real file system (drives, hidden/system folders excluded, blocked roots refused, missing tail accepted only for the location), protocol 3 requirements, unknown command values answered without dropping the channel |
| `tests/HvPortal.Gateway.Tests` | 137 | pass — adds folder browser permissions (`vm.create` for folders, `hosts.manage` for ISO files), blocked/UNC/traversal paths, **nothing sent to protocol-2 agents** (`agent_outdated`), VM location validation + normalization + protocol check, console WebSocket route accepting HTTP/2 extended CONNECT |
| `web/e2e/ui-smoke.mjs` (Edge headless) | 43 | pass — adds single Inventory entry in the sidebar, tree sections Host / Groups / All VMs, "Add host" from the Host section context menu, All VMs view, groups note about Hyper-V VM groups, redirect of the old `/vms` link |
| `web` Vitest | 1 | pass |
| Manual probe (real Kestrel, `ClientWebSocket` HTTP/2 and HTTP/1.1, no session) | 2 | before the fix HTTP/2 got **400** (CSRF on CONNECT) and HTTP/1.1 401; after the fix both reach authentication (401) |

Not covered without a Hyper-V host where the agent has rights: creating a VM in a chosen folder, the folder browser
on a real server (LUNs, mount points), adding an ISO folder from the browser and booting from it (real-host test plan
V13–V15). The new-VM wizard is not exercised by the e2e (it needs a host with Hyper-V access): it is covered by type
checking and by the API tests.

## v0.3.0 run (2026-11-05, development machine: Windows 11 Business 26200, non-administrator)

| Suite | Count | Result |
|---|---|---|
| `tests/HvPortal.Agent.Tests` | 44 | pass — adds operation argument validation before PowerShell, forbidden constructs absent from the operations script, mutating vs read-only command classification |
| `tests/HvPortal.Gateway.Tests` | 134 | pass — adds nested group inheritance, cycle/duplicate/delete rules, **group membership and move escalation (Allow gained / Deny lifted)**, per-section configuration permissions, `requires_off`, **server re-stamping of VM id and ISO roots**, re-authorization at execution, ISO library containment, VM creation permission per host + group placement, checkpoint apply rules, **console ticket single use / session binding / foreign Origin rejection / frame streaming / input validation**, CSP nonce consistency |
| `scripts/dev/Invoke-SmokeTest.ps1` (real Kestrel + real agent) | 46 | pass — adds **gateway → agent → PowerShell script path with the real Hyper-V error** (no rights on this machine: 502 `host_operation_failed`), console ticket 404, ISO library validation, group tree rules, CSP style nonce matching the SPA shell |
| `web/e2e/ui-smoke.mjs` (Edge headless) | 31 | pass — new shell (header, sidebar, inventory tree, recent tasks), host tabs and ISO library editor, group creation from the tree + context menu, command palette, account menu radios, dark theme, **no CSP violations or page errors** |
| `web` Vitest | 1 | pass |

Not covered without a Hyper-V host where the agent has rights: real configuration changes, VM creation,
checkpoints, console frames and input (see the real-host test plan, v0.3 section).

## What has been executed (Milestone 1, development machine: Windows 11 Business 26200, non-administrator)

| Suite | Count | Result | What it proves |
|---|---|---|---|
| `tests/HvPortal.Agent.Tests` | 39 | pass | WMI state mapping, operation availability, WMI return codes, RASD InstanceID parsing, command de-duplication (same id executes once), malformed/undefined command rejection, shutdown-reason sanitization, pinned-CA validation, fingerprint comparison |
| `tests/HvPortal.Gateway.Tests` (unit) | ~50 | pass | PBKDF2 (no truncation, NFKC, rehash), password policy (length 15–256, blocklist incl. SHA-1 file, repetition, sequences), RFC 6238 vectors, drift ±1, replay rejection, key ring AEAD + purpose binding + export passphrase, recovery code HMAC, internal CA (subject chosen by gateway, foreign/self-signed/server certs rejected, weak CSR rejected), RBAC (default deny, inheritance, host/VM/group scopes, deny precedence, platform permissions global-only, disabled users), audit chain (modification and deletion detected) |
| `tests/HvPortal.Gateway.Tests` (integration, real pipeline on TestServer + SQLite) | ~33 | pass | unauthenticated access, CSRF, VM isolation (404), force permission + denied audit, typed confirmation, **revocation enforced at job execution**, sessions revoked after admin reset, re-authentication window, **escalation prevention**, last admin protection, user-name injection, hostile query strings, idempotency keys, **TOTP replay**, MFA challenge brute-force bound, progressive delay without account lockout, **restart before/after dispatch**, reconciliation without re-send, **channel loss**, unreachable host retry/fail, cancellation rules, per-VM lock, OpenAPI generation and protection |
| `scripts/dev/Invoke-SmokeTest.ps1` (real Kestrel, real TLS, real agent process) | 35 | pass | setup token + ACL, CSRF/Origin, common password, setup once, MFA restriction, TOTP enrollment (local QR), replay, recovery codes single use, generic login errors, port separation, enrollment with wrong pin refused, token single use, **mTLS agent channel**, real inventory reporting `AccessDenied` truthfully, revocation disconnects and blocks reconnection, audit chain verification, denied actions audited |
| `web` Vitest | 1 | pass | IT/EN dictionaries have identical keys |
| `tests/HvPortal.Gateway.Tests` (downloads) | 4 | pass | package download requires `hosts.manage`, missing package reported (no fake), real SHA-256 and manifest signature state, download audited, connection info never offers loopback names |
| `web/e2e/ui-smoke.mjs` (Edge headless via playwright-core) | 16 | pass | as below, plus: guide with ready-to-paste command never pointing to localhost, token countdown, package download matching the displayed SHA-256, live "agent connected" status in the guide, guide page in Italian and English |
| (previous run) `web/e2e/ui-smoke.mjs` | 10 | pass | setup → forced MFA → recovery codes → dashboard; host creation and enrollment dialog; real agent enrollment; **live update via SignalR**; host detail shows real access status; audit verification from UI; language/theme switch; no horizontal scroll at 390 px; **no CSP violations** |
| `installer/Build-Release.ps1 -SkipTests` | — | pass | self-contained publish of gateway and agent, SPA included, dependency inventory, SHA-256 checksums; unsigned (no certificate) |

## Executed on a real Hyper-V host (production, 2026-11-05)

- `Install-Agent.ps1` elevated on a real Hyper-V host: service account, *Hyper-V Administrators* membership,
  enrollment over the network to a gateway on another machine, mTLS channel, automatic reconnection after gateway
  restarts. Issues found and fixed: loopback URL in enrollment instructions, gateway bound to loopback only,
  transient "Access is denied" on first launch of the unsigned executable (antivirus scan), expired token reuse.
  These pitfalls are now covered by the in-app guide.

## Not executed yet (requires real hosts or elevation)

- Power operations on real VMs and the restart heuristic (inventory accuracy to be compared with Hyper-V Manager).
- `Install-Gateway.ps1` as a service, firewall rules, upgrade/rollback, uninstall.
- WS2025 Standard/Datacenter and WS2022 compatibility.
- Load/performance with many hosts/VMs; SignalR scale.

→ See [verification/real-host-test-plan.md](verification/real-host-test-plan.md).

## How to run

```powershell
dotnet test HvPortal.slnx
.\scripts\dev\Start-DevGateway.ps1 -Reset          # in a second terminal
.\scripts\dev\Invoke-SmokeTest.ps1
# UI e2e (fresh gateway; use separate ports if a dev gateway is already running): 
cd web; node e2e/ui-smoke.mjs --url https://localhost:18443 --agent-port 18444 --data $env:LOCALAPPDATA\HvPortal\dev-gateway `
  --agent-data $env:LOCALAPPDATA\HvPortal\dev-agent --agent-exe ..\src\HvPortal.Agent\bin\Debug\net10.0-windows10.0.17763.0\HvPortal.Agent.exe --out e2e-out
# Setup wizards: pictures of every page (no elevation, nothing installed); the guided-setup e2e checks need
# Gateway__PackagesDirectory pointing at a release (gateway\packages with HvPortal.Agent.Setup.exe)
dotnet build installer\HvPortal.Setup -c Release -p:SetupComponent=Gateway -o artifacts\setup-probe\Gateway
artifacts\setup-probe\Gateway\HvPortal.Gateway.Setup.exe --render artifacts\setup-probe\shots --lang it
```

The test double `FakeAgentDispatcher` exists only in the test project; production code never simulates host results.
