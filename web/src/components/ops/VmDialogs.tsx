import { useState } from 'react';
import { api, newIdempotencyKey, post } from '@/api/client';
import type { Accepted } from '@/api/ops-types';
import type { PowerOperation, Vm } from '@/api/types';
import { KeyValue, Notice, PowerBadge } from '@/components/common';
import { Checkbox } from '@/components/ui/checkbox';
import { ActionDialog, Field } from '@/components/dialogs';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { useI18n, type TKey } from '@/i18n';
import { CHECKPOINT_NAME, VM_NAME } from '@/lib/format';

export function PowerDialog({ vm, op, onQueued, onClose }: { vm: Vm; op: PowerOperation; onQueued: (r: Accepted, label: string) => void; onClose: () => void }) {
  const { t } = useI18n();
  const destructive = vm.destructiveOperations.includes(op);
  const [typed, setTyped] = useState('');
  const [key] = useState(newIdempotencyKey);
  const label = t(('op.' + op) as TKey);
  return (
    <ActionDialog title={t('confirm.title', { op: label, name: vm.name })} confirmLabel={label} danger={destructive}
      disabled={destructive && typed !== vm.name} onClose={onClose}
      onConfirm={async () => {
        const r = await post<Accepted>(`/api/v1/vms/${vm.id}/power`, { operation: op, confirmName: destructive ? typed : undefined, idempotencyKey: key });
        onQueued(r, `${label} — ${vm.name}`);
      }}>
      <Notice kind={destructive ? 'danger' : 'info'}>{t(('impact.' + op) as TKey)}</Notice>
      <KeyValue items={[['VM', vm.name], [t('vm.host'), vm.hostName], [t('vm.state'), <PowerBadge key="s" state={vm.powerState} critical={vm.isCritical} />]]} />
      {destructive && (
        <Field label={t('confirm.typeName', { name: vm.name })} htmlFor="confirm-name">
          <Input id="confirm-name" autoComplete="off" value={typed} onChange={(e) => setTyped(e.target.value)} autoFocus />
        </Field>
      )}
    </ActionDialog>
  );
}

export function CreateCheckpointDialog({ vm, onQueued, onClose }: { vm: Vm; onQueued: (r: Accepted, label: string) => void; onClose: () => void }) {
  const { t } = useI18n();
  const [name, setName] = useState('');
  const [key] = useState(newIdempotencyKey);
  const valid = name.trim() === '' || CHECKPOINT_NAME.test(name.trim());
  return (
    <ActionDialog title={`${t('cp.create')} — ${vm.name}`} confirmLabel={t('cp.create')} disabled={!valid} onClose={onClose}
      onConfirm={async () => {
        const r = await post<Accepted>(`/api/v1/vms/${vm.id}/checkpoints`, { name: name.trim() || undefined, idempotencyKey: key });
        onQueued(r, `${t('cp.create')} — ${vm.name}`);
      }}>
      <Field label={t('cp.name')} htmlFor="cp-name" error={valid ? undefined : t('wiz.nameInvalid')}>
        <Input id="cp-name" value={name} maxLength={100} placeholder={t('cp.namePlaceholder')} onChange={(e) => setName(e.target.value)} autoFocus />
      </Field>
      <Notice kind="warn">{t('cp.notBackup')}</Notice>
    </ActionDialog>
  );
}

/** The notes of a VM live in Hyper-V (Set-VM -Notes): saving queues a configuration job on the host. */
export function EditNotesDialog({ vm, onQueued, onClose }: { vm: Vm; onQueued: (r: Accepted, label: string) => void; onClose: () => void }) {
  const { t } = useI18n();
  const [notes, setNotes] = useState(vm.notes ?? '');
  return (
    <ActionDialog title={t('vm.notesTitle', { name: vm.name })} confirmLabel={t('common.save')} disabled={notes === (vm.notes ?? '')} onClose={onClose}
      onConfirm={async () => {
        const r = await api<Accepted>('PATCH', `/api/v1/vms/${vm.id}/config`, { notes });
        onQueued(r, `${t('menu.editNotes').replace('…', '')} — ${vm.name}`);
      }}>
      <Field label={t('vm.notes')} htmlFor="vm-notes" hint={t('vm.notesHint')} aside={`${notes.length}/4000`}>
        <Textarea id="vm-notes" rows={6} maxLength={4000} value={notes} onChange={(e) => setNotes(e.target.value)} autoFocus />
      </Field>
    </ActionDialog>
  );
}

/**
 * Rename a VM (POST /vms/{id}/rename, agent 0.9.7+). With "also the disk files" the host renames the virtual disk files
 * that carry the old name and attaches them again: only while the VM is off and has no checkpoints, so the dialog says
 * so before anything is queued. The server and the agent check again and explain every refusal.
 */
export function RenameVmDialog({ vm, onQueued, onClose }: { vm: Vm; onQueued: (r: Accepted, label: string) => void; onClose: () => void }) {
  const { t } = useI18n();
  const off = vm.powerState === 'Off';
  const checkpoints = (vm.checkpointCount ?? 0) > 0;
  const clustered = vm.isClustered === true;
  const filesPossible = off && !checkpoints && !clustered;
  const [name, setName] = useState(vm.name);
  const [files, setFiles] = useState(filesPossible);
  const [key] = useState(newIdempotencyKey);
  const n = name.trim();
  const changed = n !== vm.name;
  const valid = VM_NAME.test(n);
  const withFiles = files && filesPossible;
  return (
    <ActionDialog title={t('ren.title', { name: vm.name })} confirmLabel={t('ren.confirm')} disabled={!changed || !valid} onClose={onClose}
      onConfirm={async () => {
        const r = await post<Accepted>(`/api/v1/vms/${vm.id}/rename`, { newName: n, renameFiles: withFiles, idempotencyKey: key });
        onQueued(r, `${t('jobop.vm.config.Rename')} — ${vm.name} → ${n}`);
      }}>
      <Field label={t('ren.newName')} htmlFor="ren-name" error={changed && !valid ? t('wiz.nameInvalid') : undefined}>
        <Input id="ren-name" value={name} maxLength={100} autoFocus autoComplete="off" onChange={(e) => setName(e.target.value)} aria-invalid={changed && !valid} />
      </Field>
      <label className={filesPossible ? 'flex items-start gap-2 text-sm' : 'flex items-start gap-2 text-sm text-muted-foreground'}>
        <Checkbox checked={withFiles} disabled={!filesPossible} onCheckedChange={(v) => setFiles(!!v)} className="mt-0.5" />
        <span>{t('ren.files')}<span className="block text-xs text-muted-foreground">{t('ren.filesHelp')}</span></span>
      </label>
      {!off && <Notice kind="warn" title={t('ren.offTitle')}>{t('ren.offHelp')}</Notice>}
      {off && checkpoints && <Notice kind="warn">{t('ren.checkpoints')}</Notice>}
      {off && !checkpoints && clustered && <Notice kind="warn">{t('ren.clustered')}</Notice>}
      {withFiles && <Notice kind="warn" title={t('ren.warnTitle')}>{t('ren.warn')}</Notice>}
      <p className="text-xs text-muted-foreground">{t('ren.folderNote')}</p>
    </ActionDialog>
  );
}
