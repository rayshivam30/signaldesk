import { NavLink, useNavigate } from 'react-router-dom'
import {
  BookOpen,
  Inbox,
  Bell,
  ChartNoAxesCombined,
  ShieldCheck,
  Users,
  UsersRound,
  Contact,
  Timer,
  Settings2,
  Send,
  LogOut,
  X,
  type LucideIcon,
} from 'lucide-react'
import { useAuthStore } from '@/stores/authStore'
import { authApi } from '@/api/auth'

type Item = [string, string, LucideIcon]
const workspace: Item[] = [
  ['/tickets', 'Tickets', Inbox],
  ['/notifications', 'Notifications', Bell],
  ['/knowledge', 'Knowledge base', BookOpen],
  ['/analytics', 'Analytics', ChartNoAxesCombined],
]
const administration: Item[] = [
  ['/admin/customers', 'Customers', Contact],
  ['/admin/users', 'Users', Users],
  ['/admin/teams', 'Teams', UsersRound],
  ['/admin/sla', 'SLA policies', Timer],
  ['/admin/outbox', 'Outbox', Send],
  ['/admin/settings', 'Settings', Settings2],
]

export function Sidebar({ open, close }: { open: boolean; close: () => void }) {
  const { user, clearAuth } = useAuthStore()
  const navigate = useNavigate()
  const admin = user?.role === 'OrganizationAdmin'
  const manager = user?.role === 'SupportManager'
  async function logout() {
    try {
      await authApi.logout()
    } finally {
      clearAuth()
      navigate('/login')
    }
  }
  function links(items: Item[]) {
    return items.map(([url, label, Icon]) => (
      <NavLink key={url} to={url} onClick={close} className="desk-link">
        <Icon size={18} strokeWidth={1.8} aria-hidden />
        {label}
      </NavLink>
    ))
  }
  return (
    <aside className={'rail' + (open ? ' shown' : '')} id="navigation">
      <div className="wordmark">
        <img alt="" width="32" height="32" src="/favicon.svg" />
        SignalDesk
        <button className="mobile-only plain" onClick={close} aria-label="Close menu">
          <X />
        </button>
      </div>
      <nav aria-label="Primary navigation">
        <h2>Workspace</h2>
        {links(workspace)}
        {(admin || manager) && (
          <>
            <h2>Manage</h2>
            {links(administration.filter(([url]) => admin || url !== '/admin/outbox'))}
          </>
        )}
      </nav>
      <div className="rail-bottom">
        {links([['/account/security', 'Account security', ShieldCheck]])}
        <div className="profile">
          <span className="initial">
            {user?.fullName
              .split(' ')
              .map((s) => s[0])
              .slice(0, 2)
              .join('')}
          </span>
          <div>
            <strong>{user?.fullName}</strong>
            <small>{admin ? 'Administrator' : manager ? 'Manager' : 'Support agent'}</small>
          </div>
          <button className="plain" aria-label="Sign out" title="Sign out" onClick={logout}>
            <LogOut size={17} />
          </button>
        </div>
      </div>
    </aside>
  )
}
