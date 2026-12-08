export function statusClass(status: string | null | undefined): string {
  const s = (status ?? '').toLowerCase();
  if (['autoanswered', 'answered', 'resolved', 'closed', 'sent', 'done', 'clean', 'approved'].includes(s)) return 'chip-green';
  if (['pendinghuman', 'processing', 'autoReplyPending', 'retrying', 'draftcreated', 'sending', 'assigned', 'inprogress', 'open', 'reopened'].includes(s)) return 'chip-gold';
  if (['failed', 'sendunknown', 'sla breached', 'quarantined', 'rejected', 'breached'].includes(s)) return 'chip-red';
  if (['ignored', 'held', 'new', 'queued', 'pending', 'received', 'onhold', 'awaitingcustomer', 'draft'].includes(s)) return 'chip-gray';
  return 'chip-blue';
}

export function priorityClass(priority: string | null | undefined): string {
  switch ((priority ?? '').toLowerCase()) {
    case 'urgent': return 'chip-red';
    case 'high': return 'chip-gold';
    case 'normal': return 'chip-blue';
    default: return 'chip-gray';
  }
}

export function formatDate(value: string | null | undefined, withTime = true): string {
  if (!value) return '—';
  const d = new Date(value);
  if (isNaN(d.getTime())) return value;
  return d.toLocaleString('en-GB', {
    day: '2-digit', month: 'short', year: 'numeric',
    ...(withTime ? { hour: '2-digit', minute: '2-digit' } : {}),
  });
}

export function timeAgo(value: string | null | undefined): string {
  if (!value) return '—';
  const d = new Date(value).getTime();
  if (isNaN(d)) return value;
  const diff = Date.now() - d;
  const mins = Math.round(diff / 60000);
  if (mins < 1) return 'just now';
  if (mins < 60) return `${mins}m ago`;
  const hours = Math.round(mins / 60);
  if (hours < 24) return `${hours}h ago`;
  return `${Math.round(hours / 24)}d ago`;
}

export function slaState(due: string | null | undefined): 'ok' | 'soon' | 'late' {
  if (!due) return 'ok';
  const ms = new Date(due).getTime() - Date.now();
  if (ms < 0) return 'late';
  if (ms < 2 * 3600 * 1000) return 'soon';
  return 'ok';
}
