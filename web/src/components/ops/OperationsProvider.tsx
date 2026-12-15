import { Archive, Boxes, Camera, FolderInput, TextCursorInput, Wrench, LayoutTemplate, MoveRight, FolderMinus, FolderPlus, Gauge, KeyRound, Monitor, Network, Pause, Pencil, Play, Plus, Power, PowerOff, RefreshCw, RotateCcw, Save, Settings2, ShieldOff, SquareArrowOutUpRight, Trash2, Undo2 } from 'lucide-react';
import { createContext, useCallback, useContext, useMemo, useRef, useState, type ReactNode } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { del, patch, post, put } from '@/api/client';
import type { Accepted, Group, VmTemplate } from '@/api/ops-types';
import type { ClusterNodeEnrollment, ClusterSummary } from '@/api/cluster-types';
import { realtime } from '@/api/realtime';
import type { EnrollmentInfo, Host, PowerOperation, Vm } from '@/api/types';
import type { Action } from '@/components/actions';
import { errorText } from '@/components/common';
import { ActionDialog, ConfirmTypedDialog, EditDialog } from '@/components/dialogs';
import { useInventory } from '@/components/inventory/InventoryProvider';
import { useI18n, type TKey } from '@/i18n';
import { watchJob } from '@/lib/jobs';
import { toast } from '@/lib/toast';
import { useSession } from '@/session';
import { CreateVmWizard } from './CreateVmWizard';
import { GroupLimitsDialog } from '@/components/ops/GroupLimits';
import { AddToGroupDialog, AddVmsDialog, MoveGroupDialog, NewGroupDialog } from './GroupDialogs';
import { AddHostDialog, EnrollmentDialog, RemoteHostDialog, RevokeHostDialog } from './HostDialogs';
import { AddClusterNodeDialog, ClusterEnrollmentDialog, MaintenanceDialog } from './ClusterDialogs';
import { LiveManagementEnrollment, NewManagementAgentDialog } from './ManagementAgents';
import { CaptureTemplateDialog } from './TemplateDialogs';
import { CreateCheckpointDialog, EditNotesDialog, PowerDialog, RenameVmDialog } from './VmDialogs';
import { DeleteVmDialog } from './DeleteVmDialog';
import { MoveVmDialog } from './MoveVmDialog';
import { BackupNowDialog } from '@/components/backup/BackupNowDialog';

const POWER_ICONS: Record<PowerOperation, typeof Play> = {
  Start: Play, Shutdown: Power, Restart: RotateCcw, TurnOff: PowerOff, Reset: Undo2, Pause, Resume: Play, Save,
};

type DialogState =
  | { kind: 'power'; vm: Vm; op: PowerOperation }
  | { kind: 'deleteVm'; vm: Vm }
  | { kind: 'editVm'; vm: Vm }
  | { kind: 'renameVm'; vm: Vm }
  | { kind: 'addToGroup'; vms: Vm[] }
  | { kind: 'checkpoint'; vm: Vm }
  | { kind: 'createVm'; hostId?: string; groupId?: string; template?: VmTemplate }
  | { kind: 'captureTemplate'; vm: Vm }
  | { kind: 'addHost' }
  | { kind: 'enroll'; info: EnrollmentInfo; hostId: string }
  | { kind: 'editHost'; host: Host }
  | { kind: 'deleteHost'; host: Host }
  | { kind: 'revokeHost'; host: Host }
  | { kind: 'remoteHost'; host: Host }
  | { kind: 'newManagementAgent' }
  | { kind: 'enrollManagement'; info: EnrollmentInfo; agentId: string; name: string }
  | { kind: 'newGroup'; parentId: string | null }
  | { kind: 'groupLimits'; group: Group }
  | { kind: 'editGroup'; group: Group }
  | { kind: 'moveGroup'; group: Group }
  | { kind: 'deleteGroup'; group: Group }
  | { kind: 'addVms'; group: Group }
  | { kind: 'moveVm'; vm: Vm }
  | { kind: 'backupVm'; vm: Vm }
  | { kind: 'clusterEnroll'; name: string; nodes: ClusterNodeEnrollment[] }
  | { kind: 'maintenance'; host: Host; action: 'Enter' | 'Exit' }
  | { kind: 'addClusterNode'; cluster: { id: string; name: string } }
  | { kind: 'editCluster'; cluster: { id: string; name: string; description: string | null } }
  | { kind: 'deleteCluster'; cluster: { id: string; name: string }; nodes: number }
  | { kind: 'removeClusterNode'; clusterId: string; host: { id: string; displayName: string } };

interface Ops {
  vmActions: (vm: Vm, opts?: { groupId?: string; page?: boolean }) => Action[];
  powerActions: (vm: Vm) => Action[];
  hostActions: (host: Host, opts?: { page?: boolean }) => Action[];
  /** Failover cluster (ADR-041): open, new VM, add node, rename, delete. */
  clusterActions: (cluster: ClusterSummary | { id: string; name: string; description: string | null; can: { manage: boolean } }, opts?: { page?: boolean; nodes?: number; createVm?: boolean }) => Action[];
  openMaintenance: (host: Host, action: 'Enter' | 'Exit') => void;
  openRemoveClusterNode: (clusterId: string, host: { id: string; displayName: string }) => void;
  groupActions: (group: Group | null) => Action[];
  openCreateVm: (opts?: { hostId?: string; groupId?: string; template?: VmTemplate }) => void;
  openAddHost: () => void;
  openNewManagementAgent: () => void;
  openManagementEnrollment: (info: EnrollmentInfo, agentId: string, name: string) => void;
  /** Subscribe to management agent changes made through these dialogs; returns the unsubscribe function. */
  onManagementAgentsChanged: (listener: () => void) => () => void;
  openNewGroup: (parentId: string | null) => void;
  openPower: (vm: Vm, op: PowerOperation) => void;
  /** "Rename…" of a VM (also offered next to its name in the Settings tab). */
  openRename: (vm: Vm) => void;
  openConsole: (vm: Vm, popout?: boolean) => void;
  /** Drag and drop: add VMs to a group, optionally removing them from the group they were dragged from. */
  placeVms: (vmIds: string[], groupId: string, fromGroupId?: string) => Promise<void>;
  moveGroup: (groupId: string, parentId: string | null) => Promise<void>;
  queued: (r: Accepted, label: string) => void;
}

const Ctx = createContext<Ops | null>(null);

/**
 * Every action on VMs, hosts and groups and their dialogs live here, so the tree, the tables and the object pages
 * show exactly the same actions. The server authorizes each request; flags from the API only hide what would fail.
 */
export function OperationsProvider({ children }: { children: ReactNode }) {
  const { t } = useI18n();
  const { can } = useSession();
  const inv = useInventory();
  const navigate = useNavigate();
  const [dialog, setDialog] = useState<DialogState | null>(null);
  const close = useCallback(() => setDialog(null), []);
  const manageHosts = can('hosts.manage');
  const manageGroups = inv.canManageGroups;
  const agentListeners = useRef(new Set<() => void>());
  const agentsChanged = useCallback(() => agentListeners.current.forEach((l) => l()), []);
  const onManagementAgentsChanged = useCallback((listener: () => void) => {
    agentListeners.current.add(listener);
    return () => { agentListeners.current.delete(listener); };
  }, []);

  const queued = useCallback((r: Accepted, label: string) => {
    watchJob(r.jobId, label);
    toast.info(t('job.queuedToast'), <span>{label} · <Link className="text-primary underline-offset-2 hover:underline" to={`/jobs/${r.jobId}`}>{t('job.openTask')}</Link></span>);
    realtime.emit('jobChanged', { jobId: r.jobId });
  }, [t]);

  const fail = useCallback((e: unknown) => toast.error(t('common.error'), errorText(e)), [t]);

  const openConsole = useCallback((vm: Vm, popout?: boolean) => {
    if (popout) window.open(`/console/${vm.id}`, `hvp-console-${vm.id}`, 'popup,width=1280,height=900');
    else navigate(`/vms/${vm.id}?tab=console`);
  }, [navigate]);

  const placeVms = useCallback(async (vmIds: string[], groupId: string, fromGroupId?: string) => {
    const target = inv.groupById.get(groupId);
    try {
      await post(`/api/v1/groups/${groupId}/members`, { vmIds });
      if (fromGroupId && fromGroupId !== groupId) await post(`/api/v1/groups/${fromGroupId}/members/remove`, { vmIds });
      toast.success(t(fromGroupId ? 'group.moved' : 'group.added', { group: target?.name ?? '' }));
      inv.reload();
    } catch (e) { fail(e); }
  }, [inv, t, fail]);

  const moveGroup = useCallback(async (groupId: string, parentId: string | null) => {
    try {
      await patch(`/api/v1/groups/${groupId}`, parentId ? { parentId } : { moveToRoot: true });
      toast.success(t('group.moved', { group: parentId ? inv.groupById.get(parentId)?.name ?? '' : t('group.root') }));
      inv.reload();
    } catch (e) { fail(e); }
  }, [inv, t, fail]);

  const powerActions = useCallback((vm: Vm): Action[] => vm.allowedOperations.map((op) => ({
    key: 'power-' + op, label: t(('op.' + op) as TKey), icon: POWER_ICONS[op], danger: vm.destructiveOperations.includes(op),
    onSelect: () => setDialog({ kind: 'power', vm, op }),
  })), [t]);

  const vmActions = useCallback((vm: Vm, opts: { groupId?: string; page?: boolean } = {}): Action[] => {
    const list: Action[] = [];
    if (!opts.page) list.push({ key: 'open', label: t('menu.open'), icon: SquareArrowOutUpRight, onSelect: () => navigate(`/vms/${vm.id}`) });
    if (vm.canConsole) {
      list.push({ key: 'console', label: t('vm.openConsole'), icon: Monitor, onSelect: () => openConsole(vm) });
      list.push({ key: 'console-popout', label: t('con.popout'), icon: SquareArrowOutUpRight, onSelect: () => openConsole(vm, true) });
    }
    powerActions(vm).forEach((a, i) => list.push({ ...a, separatorBefore: i === 0 }));
    if (vm.canConfigure) list.push({ key: 'settings', label: t('vm.editSettings'), icon: Settings2, separatorBefore: true, onSelect: () => navigate(`/vms/${vm.id}?tab=settings`) });
    if (vm.canRename) list.push({ key: 'rename', label: t('ren.action'), icon: TextCursorInput, separatorBefore: !vm.canConfigure, onSelect: () => setDialog({ kind: 'renameVm', vm }) });
    if (vm.canCheckpoint) list.push({ key: 'checkpoint', label: t('vm.createCheckpoint'), icon: Camera, separatorBefore: !vm.canConfigure && !vm.canRename, onSelect: () => setDialog({ kind: 'checkpoint', vm }) });
    if (vm.canAnnotate) list.push({ key: 'notes', label: t('menu.editNotes'), icon: Pencil, onSelect: () => setDialog({ kind: 'editVm', vm }) });
    if (vm.canTemplate) list.push({ key: 'template', label: t('tpl.capture'), icon: LayoutTemplate, onSelect: () => setDialog({ kind: 'captureTemplate', vm }) });
    if (vm.canMigrate) list.push({ key: 'move', label: t('move.action'), icon: MoveRight, onSelect: () => setDialog({ kind: 'moveVm', vm }) });
    if (vm.canBackup) list.push({ key: 'backup', label: t('bk.backupNow'), icon: Archive, onSelect: () => setDialog({ kind: 'backupVm', vm }) });
    if (manageGroups) {
      list.push({ key: 'add-group', label: t('vm.addToGroup'), icon: FolderPlus, separatorBefore: true, onSelect: () => setDialog({ kind: 'addToGroup', vms: [vm] }) });
      const g = opts.groupId ? inv.groupById.get(opts.groupId) : undefined;
      if (g) {
        list.push({
          key: 'remove-group', label: t('vm.removeFromGroup', { group: g.name }), icon: FolderMinus,
          onSelect: async () => {
            try { await post(`/api/v1/groups/${g.id}/members/remove`, { vmIds: [vm.id] }); inv.reload(); } catch (e) { fail(e); }
          },
        });
      }
    }
    if (vm.canDelete) list.push({ key: 'delete', label: t('vm.delete'), icon: Trash2, danger: true, separatorBefore: true, onSelect: () => setDialog({ kind: 'deleteVm', vm }) });
    if (vm.canForget) {
      list.push({
        key: 'forget', label: t('vm.forget'), icon: Trash2, danger: true, separatorBefore: true,
        onSelect: async () => {
          try { await post(`/api/v1/vms/${vm.id}/forget`); inv.reload(); navigate('/vms'); } catch (e) { fail(e); }
        },
      });
    }
    return list;
  }, [t, navigate, openConsole, powerActions, manageGroups, inv, fail]);

  const hostActions = useCallback((h: Host, opts: { page?: boolean } = {}): Action[] => {
    const list: Action[] = [];
    if (!opts.page) list.push({ key: 'open', label: t('menu.open'), icon: SquareArrowOutUpRight, onSelect: () => navigate(`/hosts/${h.id}`) });
    if (h.canCreateVm) list.push({ key: 'new-vm', label: t('host.newVm'), icon: Plus, onSelect: () => setDialog({ kind: 'createVm', hostId: h.id }) });
    if (h.clusterId && !opts.page) list.push({ key: 'cluster', label: t('cl.open'), icon: Boxes, onSelect: () => navigate(`/clusters/${h.clusterId}`) });
    if (h.canMaintain) {
      // Paused node: bring it back; otherwise put it in maintenance.
      const paused = h.clusterFacts?.nodeState === 'Paused';
      list.push({
        key: 'maintenance', label: t(paused ? 'cl.maint.exit' : 'cl.maint.enter'), icon: Wrench, separatorBefore: true,
        onSelect: () => setDialog({ kind: 'maintenance', host: h, action: paused ? 'Exit' : 'Enter' }),
      });
    }
    list.push({
      key: 'refresh', label: t('common.refresh'), icon: RefreshCw, disabled: !h.connected,
      onSelect: async () => { try { await post(`/api/v1/hosts/${h.id}/refresh`); inv.reload(); } catch (e) { fail(e); } },
    });
    if (manageHosts) {
      list.push({ key: 'edit', label: t('menu.editDescription'), icon: Pencil, separatorBefore: true, onSelect: () => setDialog({ kind: 'editHost', host: h }) });
      if (h.connectionMode === 'Remote') {
        // Reached through a management agent: there is no agent to enroll, only connection and credentials.
        list.push({ key: 'remote', label: t('remote.edit'), icon: Network, onSelect: () => setDialog({ kind: 'remoteHost', host: h }) });
      } else {
        list.push({
          key: 'token', label: t('host.newToken'), icon: KeyRound,
          onSelect: async () => {
            try { setDialog({ kind: 'enroll', info: await post<EnrollmentInfo>(`/api/v1/hosts/${h.id}/enrollment-token`), hostId: h.id }); } catch (e) { fail(e); }
          },
        });
      }
      list.push({ key: 'revoke', label: t('host.revoke'), icon: ShieldOff, danger: true, separatorBefore: true, disabled: h.status === 'Revoked', onSelect: () => setDialog({ kind: 'revokeHost', host: h }) });
      list.push({ key: 'delete', label: t('host.delete'), icon: Trash2, danger: true, onSelect: () => setDialog({ kind: 'deleteHost', host: h }) });
    }
    return list;
  }, [t, navigate, manageHosts, inv, fail]);

  const clusterActions = useCallback((c: { id: string; name: string; description?: string | null; can: { manage: boolean } },
    opts: { page?: boolean; nodes?: number; createVm?: boolean } = {}): Action[] => {
    const list: Action[] = [];
    if (!opts.page) list.push({ key: 'open', label: t('cl.open'), icon: SquareArrowOutUpRight, onSelect: () => navigate(`/clusters/${c.id}`) });
    const nodeIds = inv.hosts.filter((h) => h.clusterId === c.id && h.canCreateVm).map((h) => h.id);
    if (opts.createVm ?? nodeIds.length > 0) {
      list.push({ key: 'new-vm', label: t('cl.newVm'), icon: Plus, onSelect: () => setDialog({ kind: 'createVm', hostId: nodeIds[0] }) });
    }
    if (c.can.manage && manageHosts) {
      list.push({ key: 'add-node', label: t('cl.addNode'), icon: Plus, separatorBefore: true, onSelect: () => setDialog({ kind: 'addClusterNode', cluster: c }) });
      list.push({ key: 'edit', label: t('cl.edit'), icon: Pencil, onSelect: () => setDialog({ kind: 'editCluster', cluster: { id: c.id, name: c.name, description: c.description ?? null } }) });
      list.push({
        key: 'delete', label: t('cl.delete'), icon: Trash2, danger: true, separatorBefore: true,
        onSelect: () => setDialog({ kind: 'deleteCluster', cluster: c, nodes: opts.nodes ?? inv.hosts.filter((h) => h.clusterId === c.id).length }),
      });
    }
    return list;
  }, [t, navigate, inv.hosts, manageHosts]);

  const groupActions = useCallback((g: Group | null): Action[] => {
    if (!manageGroups) {
      // Users of a group (no group management): open it and, where its limits allow, create VMs inside it.
      return g ? [
        { key: 'open', label: t('menu.open'), icon: SquareArrowOutUpRight, onSelect: () => navigate(`/groups/${g.id}`) },
        ...(g.canCreateVm ? [{ key: 'new-vm', label: t('group.newVmHere'), icon: Monitor, separatorBefore: true, onSelect: () => setDialog({ kind: 'createVm', groupId: g.id }) }] : []),
      ] : [];
    }
    if (!g) return [{ key: 'new', label: t('group.new'), icon: FolderPlus, onSelect: () => setDialog({ kind: 'newGroup', parentId: null }) }];
    return [
      { key: 'open', label: t('menu.open'), icon: SquareArrowOutUpRight, onSelect: () => navigate(`/groups/${g.id}`) },
      // The wizard opens with this group preselected: the VM is added to it as soon as it appears in the inventory.
      ...(inv.hosts.some((h) => h.canCreateVm) || g.canCreateVm ? [{ key: 'new-vm', label: t('group.newVmHere'), icon: Monitor, separatorBefore: true, onSelect: () => setDialog({ kind: 'createVm', groupId: g.id }) }] : []),
      { key: 'new-sub', label: t('group.newSub'), icon: FolderPlus, separatorBefore: !(inv.hosts.some((h) => h.canCreateVm) || g.canCreateVm), onSelect: () => setDialog({ kind: 'newGroup', parentId: g.id }) },
      { key: 'add-vms', label: t('group.addVms'), icon: Plus, onSelect: () => setDialog({ kind: 'addVms', group: g }) },
      { key: 'edit', label: t('group.edit'), icon: Pencil, separatorBefore: true, onSelect: () => setDialog({ kind: 'editGroup', group: g }) },
      ...(manageHosts ? [{ key: 'limits', label: t('lim.edit'), icon: Gauge, onSelect: () => setDialog({ kind: 'groupLimits', group: g }) }] : []),
      { key: 'move', label: t('group.move'), icon: FolderInput, onSelect: () => setDialog({ kind: 'moveGroup', group: g }) },
      { key: 'delete', label: t('group.delete'), icon: Trash2, danger: true, separatorBefore: true, onSelect: () => setDialog({ kind: 'deleteGroup', group: g }) },
    ];
  }, [manageGroups, t, navigate, inv.hosts]);

  const value = useMemo<Ops>(() => ({
    vmActions, powerActions, hostActions, groupActions, queued, placeVms, moveGroup, openConsole,
    openCreateVm: (o) => setDialog({ kind: 'createVm', hostId: o?.template?.hostId ?? o?.hostId, groupId: o?.groupId, template: o?.template }),
    openAddHost: () => setDialog({ kind: 'addHost' }),
    openNewManagementAgent: () => setDialog({ kind: 'newManagementAgent' }),
    openManagementEnrollment: (info, agentId, name) => setDialog({ kind: 'enrollManagement', info, agentId, name }),
    onManagementAgentsChanged,
    openNewGroup: (parentId) => setDialog({ kind: 'newGroup', parentId }),
    clusterActions,
    openMaintenance: (host, action) => setDialog({ kind: 'maintenance', host, action }),
    openRemoveClusterNode: (clusterId, host) => setDialog({ kind: 'removeClusterNode', clusterId, host }),
    openPower: (vm, op) => setDialog({ kind: 'power', vm, op }),
    openRename: (vm) => setDialog({ kind: 'renameVm', vm }),
  }), [vmActions, powerActions, hostActions, clusterActions, groupActions, queued, placeVms, moveGroup, openConsole, onManagementAgentsChanged]);

  const d = dialog;
  return (
    <Ctx.Provider value={value}>
      {children}
      {d?.kind === 'power' && <PowerDialog vm={d.vm} op={d.op} onQueued={queued} onClose={close} />}
      {d?.kind === 'checkpoint' && <CreateCheckpointDialog vm={d.vm} onQueued={queued} onClose={close} />}
      {d?.kind === 'editVm' && <EditNotesDialog vm={d.vm} onQueued={queued} onClose={close} />}
      {d?.kind === 'renameVm' && <RenameVmDialog vm={d.vm} onQueued={queued} onClose={close} />}
      {d?.kind === 'deleteVm' && <DeleteVmDialog vm={d.vm} onQueued={queued} onClose={close} />}
      {d?.kind === 'addToGroup' && (
        <AddToGroupDialog vmIds={d.vms.map((v) => v.id)} title={`${t('vm.addToGroup')} ${d.vms.map((v) => v.name).join(', ')}`} onClose={close}
          onAdd={async (groupId) => { await post(`/api/v1/groups/${groupId}/members`, { vmIds: d.vms.map((v) => v.id) }); inv.reload(); }} />
      )}
      {d?.kind === 'createVm' && <CreateVmWizard hostId={d.hostId} groupId={d.groupId} template={d.template} onQueued={queued} onClose={close} />}
      {d?.kind === 'captureTemplate' && <CaptureTemplateDialog vm={d.vm} onQueued={queued} onClose={close} />}
      {d?.kind === 'addHost' && (
        // The enrollment guide replaces this dialog: closing must not clear it.
        <AddHostDialog onClose={() => setDialog((cur) => (cur?.kind === 'addHost' ? null : cur))}
          onCreated={(info, hostId) => { inv.reload(); setDialog({ kind: 'enroll', info, hostId }); }}
          onRemoteCreated={(hostId) => { inv.reload(); agentsChanged(); toast.success(t('remote.created')); navigate(`/hosts/${hostId}`); }}
          onClusterCreated={(clusterId, name, nodes) => {
            inv.reload();
            navigate(`/clusters/${clusterId}`);
            setDialog(nodes.length > 0 ? { kind: 'clusterEnroll', name, nodes } : null);
          }}
          onNewManagementAgent={() => setDialog({ kind: 'newManagementAgent' })} />
      )}
      {d?.kind === 'remoteHost' && <RemoteHostDialog host={d.host} onClose={() => { close(); inv.reload(); agentsChanged(); }} />}
      {d?.kind === 'newManagementAgent' && (
        <NewManagementAgentDialog onClose={() => setDialog((cur) => (cur?.kind === 'newManagementAgent' ? null : cur))}
          onCreated={(info, agentId, name) => { agentsChanged(); setDialog({ kind: 'enrollManagement', info, agentId, name }); }} />
      )}
      {d?.kind === 'enrollManagement' && <LiveManagementEnrollment info={d.info} agentId={d.agentId} name={d.name} onClose={() => { close(); agentsChanged(); }} />}
      {d?.kind === 'enroll' && <EnrollmentDialog info={d.info} hostId={d.hostId} onClose={() => { close(); inv.reload(); }} />}
      {d?.kind === 'editHost' && (
        <EditDialog title={t('host.editTitle', { name: d.host.displayName })} withName initialName={d.host.displayName} initialDescription={d.host.description} onClose={close}
          onSave={async (name, description) => { await patch(`/api/v1/hosts/${d.host.id}`, { displayName: name, description }); inv.reload(); }} />
      )}
      {d?.kind === 'deleteHost' && (
        <ConfirmTypedDialog title={t('host.deleteTitle', { name: d.host.displayName })} name={d.host.displayName} confirmLabel={t('host.delete')} onClose={close}
          impact={t('host.deleteImpact', { n: d.host.vmCount })}
          onConfirm={async (typed) => { await post(`/api/v1/hosts/${d.host.id}/delete`, { confirmName: typed }); inv.reload(); navigate('/hosts'); }} />
      )}
      {d?.kind === 'revokeHost' && <RevokeHostDialog host={d.host} onClose={() => { close(); inv.reload(); }} />}
      {d?.kind === 'groupLimits' && <GroupLimitsDialog group={d.group} onSaved={() => inv.reload()} onClose={close} />}
      {d?.kind === 'newGroup' && <NewGroupDialog parentId={d.parentId} onClose={close} onCreated={(id) => { inv.reload(); navigate(`/groups/${id}`); }} />}
      {d?.kind === 'editGroup' && (
        <EditDialog title={`${t('group.edit').replace('…', '')} — ${d.group.name}`} withName nameLabel={t('group.name')} initialName={d.group.name} initialDescription={d.group.description}
          onClose={close} onSave={async (name, description) => { await patch(`/api/v1/groups/${d.group.id}`, { name, description }); inv.reload(); }} />
      )}
      {d?.kind === 'moveGroup' && (
        <MoveGroupDialog group={d.group} onClose={close}
          onMove={async (parentId) => { await patch(`/api/v1/groups/${d.group.id}`, parentId ? { parentId } : { moveToRoot: true }); inv.reload(); }} />
      )}
      {d?.kind === 'deleteGroup' && (
        <ActionDialog title={t('group.delete').replace('…', '')} confirmLabel={t('common.delete')} danger onClose={close}
          onConfirm={async () => { await del(`/api/v1/groups/${d.group.id}`); inv.reload(); navigate('/inventory'); }}>
          <p className="text-sm">{t('group.deleteConfirm', { name: d.group.name })}</p>
        </ActionDialog>
      )}
      {d?.kind === 'addVms' && <AddVmsDialog group={d.group} onClose={() => { close(); inv.reload(); }} />}
      {d?.kind === 'moveVm' && <MoveVmDialog vm={d.vm} onQueued={queued} onClose={close} />}
      {d?.kind === 'backupVm' && <BackupNowDialog vm={d.vm} onQueued={queued} onClose={close} />}
      {d?.kind === 'clusterEnroll' && <ClusterEnrollmentDialog clusterName={d.name} nodes={d.nodes} onClose={() => { close(); inv.reload(); }} />}
      {d?.kind === 'maintenance' && <MaintenanceDialog host={d.host} action={d.action} onQueued={queued} onClose={close} />}
      {d?.kind === 'addClusterNode' && (
        <AddClusterNodeDialog cluster={d.cluster} onClose={() => setDialog((cur) => (cur?.kind === 'addClusterNode' ? null : cur))}
          onEnroll={(node) => setDialog({ kind: 'clusterEnroll', name: d.cluster.name, nodes: [node] })} />
      )}
      {d?.kind === 'editCluster' && (
        <EditDialog title={t('cl.editTitle', { name: d.cluster.name })} withName nameLabel={t('cl.add.name')} initialName={d.cluster.name} initialDescription={d.cluster.description}
          onClose={close} onSave={async (name, description) => { await put(`/api/v1/clusters/${d.cluster.id}`, { name, description }); inv.reload(); }} />
      )}
      {d?.kind === 'deleteCluster' && (
        <ConfirmTypedDialog title={t('cl.deleteTitle', { name: d.cluster.name })} name={d.cluster.name} confirmLabel={t('common.delete')} onClose={close}
          impact={t('cl.deleteImpact', { n: d.nodes })}
          onConfirm={async () => { await post(`/api/v1/clusters/${d.cluster.id}/delete`); inv.reload(); navigate('/inventory?view=hosts'); }} />
      )}
      {d?.kind === 'removeClusterNode' && (
        <ActionDialog title={t('cl.node.removeTitle', { name: d.host.displayName })} confirmLabel={t('common.remove')} danger onClose={close}
          onConfirm={async () => { await post(`/api/v1/clusters/${d.clusterId}/nodes/${d.host.id}/remove`); inv.reload(); }}>
          <p className="text-sm text-muted-foreground">{t('cl.node.removeImpact')}</p>
        </ActionDialog>
      )}
    </Ctx.Provider>
  );
}

export function useOps(): Ops {
  const v = useContext(Ctx);
  if (!v) throw new Error('OperationsProvider missing');
  return v;
}
