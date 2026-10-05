import type { TicketStatus, TicketPriority } from '@/types'

// ── Date / time ───────────────────────────────────────────────────────────────

export function formatDate(iso: string | null | undefined): string {
  if (!iso) return '—'
  // Use browser locale so dates render in the user's regional format
  return new Date(iso).toLocaleDateString(undefined, {
    day: '2-digit',
    month: 'short',
    year: 'numeric',
  })
}

export function formatDateTime(iso: string | null | undefined): string {
  if (!iso) return '—'
  // Include short timezone name so agents see deadlines in their local zone
  return new Date(iso).toLocaleString(undefined, {
    day: '2-digit',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    hour12: true,
    timeZoneName: 'short',
  })
}

/**
 * Format an ISO timestamp in a specific IANA timezone (e.g. org timezone).
 * Falls back to browser locale when timezone is not provided or not supported.
 */
export function formatDateTimeInZone(iso: string | null | undefined, timeZone?: string): string {
  if (!iso) return '—'
  try {
    return new Date(iso).toLocaleString(undefined, {
      day: '2-digit',
      month: 'short',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
      hour12: true,
      timeZoneName: 'short',
      ...(timeZone ? { timeZone } : {}),
    })
  } catch {
    return formatDateTime(iso)
  }
}

export function timeAgo(iso: string | null | undefined): string {
  if (!iso) return '—'
  const now = Date.now()
  const then = new Date(iso).getTime()
  const diff = now - then
  const secs = Math.floor(diff / 1000)
  if (secs < 60)   return `${secs}s ago`
  const mins = Math.floor(secs / 60)
  if (mins < 60)   return `${mins}m ago`
  const hrs = Math.floor(mins / 60)
  if (hrs < 24)    return `${hrs}h ago`
  const days = Math.floor(hrs / 24)
  if (days < 30)   return `${days}d ago`
  return formatDate(iso)
}

// ── Status helpers ────────────────────────────────────────────────────────────

export const STATUS_LABELS: Record<TicketStatus, string> = {
  Open:               'Open',
  Assigned:           'Assigned',
  InProgress:         'In Progress',
  WaitingForCustomer: 'Waiting',
  Escalated:          'Escalated',
  Resolved:           'Resolved',
  Closed:             'Closed',
}

export const STATUS_STYLES: Record<TicketStatus, { color: string; bg: string }> = {
  Open:               { color: 'var(--status-open-color)',       bg: 'var(--status-open-bg)' },
  Assigned:           { color: 'var(--status-assigned-color)',   bg: 'var(--status-assigned-bg)' },
  InProgress:         { color: 'var(--status-inprogress-color)', bg: 'var(--status-inprogress-bg)' },
  WaitingForCustomer: { color: 'var(--status-waiting-color)',    bg: 'var(--status-waiting-bg)' },
  Escalated:          { color: 'var(--status-escalated-color)',  bg: 'var(--status-escalated-bg)' },
  Resolved:           { color: 'var(--status-resolved-color)',   bg: 'var(--status-resolved-bg)' },
  Closed:             { color: 'var(--status-closed-color)',     bg: 'var(--status-closed-bg)' },
}

// ── Priority helpers ──────────────────────────────────────────────────────────

export const PRIORITY_LABELS: Record<TicketPriority, string> = {
  Low:      'Low',
  Medium:   'Medium',
  High:     'High',
  Urgent:   'Urgent',
}

export const PRIORITY_STYLES: Record<TicketPriority, { color: string; bg: string }> = {
  Low:      { color: 'var(--priority-low-color)',      bg: 'var(--priority-low-bg)' },
  Medium:   { color: 'var(--priority-medium-color)',   bg: 'var(--priority-medium-bg)' },
  High:     { color: 'var(--priority-high-color)',     bg: 'var(--priority-high-bg)' },
  Urgent:   { color: 'var(--priority-critical-color)', bg: 'var(--priority-critical-bg)' },
}

// ── Misc ──────────────────────────────────────────────────────────────────────

export function initials(name: string): string {
  return name
    .split(' ')
    .slice(0, 2)
    .map((w) => w[0]?.toUpperCase() ?? '')
    .join('')
}

export function getApiError(error: unknown): string {
  if (!error) return 'An unknown error occurred.'
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const err = error as any
  const status = err?.response?.status
  // Surface 409 Conflict with a clear message
  if (status === 409) {
    const detail = err?.response?.data?.detail ?? err?.response?.data?.title
    return typeof detail === 'string' ? detail : 'This record was modified by another user. Please reload and try again.'
  }
  // Axios-style
  const detail = err?.response?.data?.detail
    ?? err?.response?.data?.title
    ?? err?.response?.data?.errors?.[Object.keys(err?.response?.data?.errors ?? {})[0]]?.[0]
    ?? err?.message
    ?? 'Something went wrong.'
  return typeof detail === 'string' ? detail : JSON.stringify(detail)
}
