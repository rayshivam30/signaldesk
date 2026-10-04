import type { ReactNode } from 'react'

interface EmptyStateProps {
  icon?: ReactNode
  title: string
  description?: string
  action?: ReactNode
}

export function EmptyState({ icon, title, description, action }: EmptyStateProps) {
  return (
    <div className="sd-style-21c3003b">
      {icon && (
        <div className="sd-style-517527ec">{icon}</div>
      )}
      <h3 className="sd-style-c364ccde">{title}</h3>
      {description && (
        <p className="sd-style-d00c0699">{description}</p>
      )}
      {action && <div className="sd-style-3dc98b5e">{action}</div>}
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
    <div className="sd-style-0bf3c264">
      <div className="sd-style-f53dfc19">⚠️</div>
      <h3 className="sd-style-f47cfb1f">{title}</h3>
      {message && <p className="sd-style-e7cf336c">{message}</p>}
      {onRetry && (
        <button
          onClick={onRetry}
         className="sd-style-5335aebc">
          Try again
        </button>
      )}
    </div>
  )
}
