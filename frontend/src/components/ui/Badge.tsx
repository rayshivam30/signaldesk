import type { TicketStatus, TicketPriority } from '@/types'
import { STATUS_LABELS, PRIORITY_LABELS } from '@/utils/format'

interface StatusBadgeProps {
  status: TicketStatus
  size?: 'sm' | 'md'
}

export function StatusBadge({ status, size = 'md' }: StatusBadgeProps) {
  return (
    <span data-status={status} className={`sd-style-4ea49af9 status-badge size-${size}`}>
      <span data-status={status} className="sd-style-19c48407 status-badge-dot" />
      {STATUS_LABELS[status]}
    </span>
  )
}

interface PriorityBadgeProps {
  priority: TicketPriority
  size?: 'sm' | 'md'
}

export function PriorityBadge({ priority, size = 'md' }: PriorityBadgeProps) {
  return (
    <span data-priority={priority} className={`sd-style-5655c966 priority-badge size-${size}`}>
      {PRIORITY_LABELS[priority]}
    </span>
  )
}

interface GenericBadgeProps {
  label: string
  color?: string
}

export function Badge({ label, color = 'var(--text-secondary)' }: GenericBadgeProps) {
  const tones: Record<string, string> = {
    '#a78bfa': 'purple', '#22d3ee': 'cyan', 'var(--text-muted)': 'muted',
    'var(--status-assigned-color)': 'purple', '#7c3aed': 'purple', '#0284c7': 'cyan',
    '#059669': 'green', '#d97706': 'amber', '#dc2626': 'red', '#0891b2': 'cyan', '#65a30d': 'green',
  }
  return (
    <span data-tone={tones[color] ?? 'muted'} className="sd-style-0d73e6c9 generic-badge">
      {label}
    </span>
  )
}
