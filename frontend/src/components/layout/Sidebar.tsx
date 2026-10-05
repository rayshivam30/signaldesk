import { NavLink, useNavigate } from 'react-router-dom'
import { useAuthStore } from '@/stores/authStore'
import { authApi } from '@/api/auth'

interface NavItem {
  to: string
  icon: string
  label: string
  exact?: boolean
}

const agentNav: NavItem[] = [
  { to: '/tickets', icon: '🎫', label: 'Tickets' },
  { to: '/knowledge', icon: '📚', label: 'Knowledge base' },
  { to: '/notifications', icon: '🔔', label: 'Notifications' },
  { to: '/analytics', icon: '📊', label: 'Analytics' },
  { to: '/account/security', icon: '🔐', label: 'Account security' },
]

const adminNav: NavItem[] = [
  { to: '/admin/users',     icon: '👥', label: 'Users' },
  { to: '/admin/customers', icon: '🏢', label: 'Customers' },
  { to: '/admin/teams',     icon: '🏷️',  label: 'Teams' },
  { to: '/admin/sla',       icon: '⏱️', label: 'SLA policies' },
  { to: '/admin/outbox',    icon: '📬', label: 'Outbox operations' },
]

export function Sidebar() {
  const { user, clearAuth } = useAuthStore()
  const navigate = useNavigate()

  const isAdmin = user?.role === 'OrganizationAdmin'
  const isManager = user?.role === 'SupportManager'

  async function handleLogout() {
    try { await authApi.logout() } catch { /* Clear local state even when API is unavailable. */ }
    clearAuth()
    navigate('/login')
  }

  return (
    <aside className="app-sidebar">
      {/* Logo */}
      <div className="app-sidebar-brand">
        <div className="sidebar-logo-row">
          <div className="sidebar-logo-icon">
            <img src="/favicon.svg" alt="" width="24" height="24" />
          </div>
          <span className="sidebar-logo-name">SignalDesk</span>
        </div>
      </div>

      {/* Nav */}
      <nav aria-label="Primary navigation" className="app-sidebar-nav">
        <SidebarSection label="Workspace">
          {agentNav.map((item) => (
            <SidebarLink key={item.to} {...item} />
          ))}
        </SidebarSection>

        {(isAdmin || isManager) && (
          <SidebarSection label="Admin">
            {adminNav.map((item) => (
              <SidebarLink key={item.to} {...item} />
            ))}
          </SidebarSection>
        )}
      </nav>

      {/* User footer */}
      <div className="sidebar-footer">
        {user && (
          <div className="sidebar-user">
            <div className="sidebar-user-avatar">
              {user.fullName.split(' ').map(w => w[0]).join('').slice(0, 2).toUpperCase()}
            </div>
            <div className="sidebar-user-info">
              <div className="sidebar-user-name">{user.fullName}</div>
              <div className="sidebar-user-role">{user.role}</div>
            </div>
          </div>
        )}
        <button onClick={handleLogout} className="sidebar-signout">
          ↩ Sign out
        </button>
      </div>
    </aside>
  )
}

function SidebarSection({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="sidebar-section">
      <p className="sidebar-section-label">{label}</p>
      {children}
    </div>
  )
}

function SidebarLink({ to, icon, label }: NavItem) {
  return (
    <NavLink to={to} className={({ isActive }) => `sidebar-link${isActive ? ' active' : ''}`}>
      <span className="sidebar-link-icon">{icon}</span>
      {label}
    </NavLink>
  )
}
