import type { TicketStatus, TicketPriority } from '@/types'
import { STATUS_LABELS, STATUS_STYLES, PRIORITY_LABELS, PRIORITY_STYLES } from '@/utils/format'

interface StatusBadgeProps {
  status: TicketStatus
  size?: 'sm' | 'md'
}

export function StatusBadge({ status, size = 'md' }: StatusBadgeProps) {
  const style = STATUS_STYLES[status]
  const fontSize = size === 'sm' ? '0.7rem' : '0.75rem'
  const padding  = size === 'sm' ? '2px 7px' : '3px 10px'

  return (
    <span style={{
      display: 'inline-flex',
      alignItems: 'center',
      gap: '5px',
      fontSize,
      fontWeight: 600,
      letterSpacing: '0.02em',
      padding,
      borderRadius: 'var(--radius-full)',
      color: style.color,
      background: style.bg,
      border: `1px solid ${style.color}30`,
      whiteSpace: 'nowrap',
      lineHeight: 1.4,
    }}>
      <span style={{
        width: 6, height: 6,
        borderRadius: '50%',
        background: style.color,
        flexShrink: 0,
      }} />
      {STATUS_LABELS[status]}
    </span>
  )
}

interface PriorityBadgeProps {
  priority: TicketPriority
  size?: 'sm' | 'md'
}

export function PriorityBadge({ priority, size = 'md' }: PriorityBadgeProps) {
  const style = PRIORITY_STYLES[priority]
  const fontSize = size === 'sm' ? '0.7rem' : '0.75rem'
  const padding  = size === 'sm' ? '2px 7px' : '3px 10px'

  return (
    <span style={{
      display: 'inline-flex',
      alignItems: 'center',
      fontSize,
      fontWeight: 600,
      letterSpacing: '0.02em',
      padding,
      borderRadius: 'var(--radius-full)',
      color: style.color,
      background: style.bg,
      border: `1px solid ${style.color}30`,
      whiteSpace: 'nowrap',
      lineHeight: 1.4,
    }}>
      {PRIORITY_LABELS[priority]}
    </span>
  )
}

interface GenericBadgeProps {
  label: string
  color?: string
}

export function Badge({ label, color = 'var(--text-secondary)' }: GenericBadgeProps) {
  return (
    <span style={{
      display: 'inline-flex',
      alignItems: 'center',
      fontSize: '0.72rem',
      fontWeight: 600,
      padding: '2px 9px',
      borderRadius: 'var(--radius-full)',
      color,
      background: `${color}18`,
      border: `1px solid ${color}30`,
    }}>
      {label}
    </span>
  )
}
