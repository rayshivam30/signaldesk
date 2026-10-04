import type { ReactNode } from 'react'

interface EmptyStateProps {
  icon?: ReactNode
  title: string
  description?: string
  action?: ReactNode
}

export function EmptyState({ icon, title, description, action }: EmptyStateProps) {
  return (
    <div style={{
      display: 'flex',
      flexDirection: 'column',
      alignItems: 'center',
      justifyContent: 'center',
      padding: '4rem 2rem',
      gap: '1rem',
      textAlign: 'center',
    }}>
      {icon && (
        <div style={{
          fontSize: '2.5rem',
          opacity: 0.3,
          marginBottom: '0.5rem',
        }}>{icon}</div>
      )}
      <h3 style={{ fontSize: '1rem', fontWeight: 600, color: 'var(--text-secondary)' }}>{title}</h3>
      {description && (
        <p style={{ fontSize: '0.85rem', color: 'var(--text-muted)', maxWidth: 380, lineHeight: 1.7 }}>{description}</p>
      )}
      {action && <div style={{ marginTop: '0.5rem' }}>{action}</div>}
    </div>
  )
}

interface ErrorStateProps {
  title?: string
  message?: string
  onRetry?: () => void
}

export function ErrorState({ title = 'Something went wrong', message, onRetry }: ErrorStateProps) {
  return (
    <div style={{
      display: 'flex',
      flexDirection: 'column',
      alignItems: 'center',
      justifyContent: 'center',
      padding: '4rem 2rem',
      gap: '0.75rem',
      textAlign: 'center',
    }}>
      <div style={{ fontSize: '2rem', opacity: 0.5 }}>⚠️</div>
      <h3 style={{ fontSize: '1rem', fontWeight: 600, color: 'var(--status-escalated-color)' }}>{title}</h3>
      {message && <p style={{ fontSize: '0.84rem', color: 'var(--text-muted)', maxWidth: 400 }}>{message}</p>}
      {onRetry && (
        <button
          onClick={onRetry}
          style={{
            marginTop: '0.5rem',
            padding: '7px 16px',
            fontSize: '0.85rem',
            fontFamily: 'inherit',
            fontWeight: 600,
            cursor: 'pointer',
            background: 'var(--bg-elevated)',
            border: '1px solid var(--border-default)',
            borderRadius: 'var(--radius-sm)',
            color: 'var(--text-primary)',
          }}
        >
          Try again
        </button>
      )}
    </div>
  )
}
