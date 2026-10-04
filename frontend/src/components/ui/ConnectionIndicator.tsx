interface ConnectionIndicatorProps {
  state: 'connected' | 'reconnecting' | 'disconnected'
}

export function ConnectionIndicator({ state }: ConnectionIndicatorProps) {
  if (state === 'connected') return null  // Only show when degraded

  const isReconnecting = state === 'reconnecting'

  return (
    <div
      role="status"
      aria-live="polite"
      data-state={state}
      className="connection-indicator">
      <span data-state={state} className="connection-indicator-dot" />
      {isReconnecting ? 'Reconnecting…' : 'Disconnected from live updates'}
    </div>
  )
}
