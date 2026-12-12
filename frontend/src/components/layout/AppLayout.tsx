import { useState, useEffect, type ReactNode } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { PanelLeft, ChevronRight, Bell, Building2 } from 'lucide-react'
import { useOrgStore } from '@/stores/orgStore'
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
  const [open, setOpen] = useState(false)
  const org = useOrgStore((state) => state.name)
  const route = useLocation().pathname.split('/').filter(Boolean)
  const section = route[0] === 'admin' ? route[1] : route[0]
  useEffect(() => {
    const dismiss = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setOpen(false)
    }
    window.addEventListener('keydown', dismiss)
    return () => window.removeEventListener('keydown', dismiss)
  }, [])
  return (
    <div className="app-shell">
      {open && <button aria-label="Dismiss navigation" className="scrim" onClick={() => setOpen(false)} />}
      <Sidebar open={open} close={() => setOpen(false)} />
      <main className="app-main">
        <header className="desk-top">
          <button
            className="mobile-only plain"
            aria-expanded={open}
            aria-controls="navigation"
            aria-label="Open navigation"
            onClick={() => setOpen(true)}
          >
            <PanelLeft size={19} />
          </button>
          <Building2 size={16} />
          <strong>{(typeof org === 'string' && org) || 'Workspace'}</strong>
          <ChevronRight size={14} />
          <span>{section === 'sla' ? 'SLA policies' : section}</span>
          <div className="top-right">
            {connectionState === 'connected' ? (
              <span className="live-dot">
                Live
                {onlineAgentCount
                  ? ' · ' +
                    onlineAgentCount +
                    (onlineAgentCount === 1 ? ' teammate' : ' teammates') +
                    ' online'
                  : ' updates'}
              </span>
            ) : (
              connectionState && <ConnectionIndicator state={connectionState} />
            )}
            <Link className="plain" to="/notifications" aria-label="Open notifications">
              <Bell size={18} />
            </Link>
          </div>
        </header>
        <SessionExpiryBanner />
        {children}
      </main>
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
