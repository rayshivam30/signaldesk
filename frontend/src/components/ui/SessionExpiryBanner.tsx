import { useEffect, useState } from 'react'
import { useAuthStore } from '@/stores/authStore'

// Show a warning banner when fewer than WARN_BEFORE_MS remain on the session
const WARN_BEFORE_MS = 5 * 60 * 1000   // 5 minutes
const TICK_INTERVAL  = 30_000           // re-check every 30s

export function SessionExpiryBanner() {
  const { expiresAt } = useAuthStore()
  const [dismissed, setDismissed] = useState(false)
  const [minutesLeft, setMinutesLeft] = useState<number | null>(null)

  useEffect(() => {
    if (!expiresAt) return

    function check() {
      const ms = new Date(expiresAt!).getTime() - Date.now()
      if (ms <= 0) {
        // The API client rotates the httpOnly refresh cookie on the next 401.
        setMinutesLeft(null)
        return
      }
      if (ms <= WARN_BEFORE_MS) {
        setMinutesLeft(Math.ceil(ms / 60_000))
        setDismissed(false)          // always re-surface when time crosses threshold
      } else {
        setMinutesLeft(null)
      }
    }

    check()
    const timer = setInterval(check, TICK_INTERVAL)
    return () => clearInterval(timer)
  }, [expiresAt])

  if (!minutesLeft || dismissed) return null

  return (
    <div
      role="alert"
      aria-live="polite"
     className="session-expiry-banner">
      <span className="session-expiry-icon">⏳</span>
      <div className="session-expiry-copy">
        <p className="session-expiry-title">
          Session expiring soon
        </p>
        <p className="session-expiry-text">
          Your session expires in {minutesLeft} minute{minutesLeft !== 1 ? 's' : ''}.
          Your session renews automatically while you continue working.
        </p>
      </div>
      <button
        onClick={() => setDismissed(true)}
        aria-label="Dismiss"
       className="session-expiry-dismiss">
        ✕
      </button>
    </div>
  )
}
