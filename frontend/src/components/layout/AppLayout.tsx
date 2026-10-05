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
    <div className="app-shell">
      <Sidebar />
      <main className="app-main">
        {children}
      </main>
      {connectionState && <ConnectionIndicator state={connectionState} />}
      {onlineAgentCount !== undefined && (
        <div className="presence-indicator" aria-label={`${onlineAgentCount} other agents online`}>
          {onlineAgentCount} {onlineAgentCount === 1 ? 'teammate' : 'teammates'} online
        </div>
      )}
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
    <div className="page-header">
      <div>
        <h1 className="page-header-title">{title}</h1>
        {subtitle && <p className="page-header-subtitle">{subtitle}</p>}
      </div>
      {action && <div className="page-header-action">{action}</div>}
    </div>
  )
}
