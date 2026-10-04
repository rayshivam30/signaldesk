import type { ReactNode } from 'react'
import { Sidebar } from './Sidebar'
import { SessionExpiryBanner } from '@/components/ui/SessionExpiryBanner'
import { ConnectionIndicator } from '@/components/ui/ConnectionIndicator'
import type { RealtimeConnectionState } from '@/hooks/useTicketRealtime'

interface AppLayoutProps {
  children: ReactNode
  connectionState?: RealtimeConnectionState
  onlineAgentCount?: number
}

export function AppLayout({ children, connectionState, onlineAgentCount }: AppLayoutProps) {
  return (
    <div className="app-shell sd-style-58783b3f">
      <Sidebar />
      <main className="app-main sd-style-e70369ad">
        {children}
      </main>
      {connectionState && <ConnectionIndicator state={connectionState} />}
      {onlineAgentCount !== undefined && <div className="presence-indicator" aria-label={`${onlineAgentCount} other agents online`}>{onlineAgentCount} {onlineAgentCount === 1 ? 'teammate' : 'teammates'} online</div>}
      <SessionExpiryBanner />
    </div>
  )
}

interface PageHeaderProps {
  title: string
  subtitle?: string
  action?: ReactNode
}

export function PageHeader({ title, subtitle, action }: PageHeaderProps) {
  return (
    <div className="sd-style-d553eb22">
      <div>
        <h1 className="sd-style-d5cfaf99">{title}</h1>
        {subtitle && (
          <p className="sd-style-498b7e9c">{subtitle}</p>
        )}
      </div>
      {action && <div className="sd-style-6ee0661e">{action}</div>}
    </div>
  )
}
