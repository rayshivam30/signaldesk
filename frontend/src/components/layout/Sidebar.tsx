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
  { to: '/admin/sla', icon: '⏱️', label: 'SLA policies' },
  { to: '/admin/outbox',    icon: '📬', label: 'Outbox operations' },
]

export function Sidebar() {
  const { user, clearAuth } = useAuthStore()
  const navigate = useNavigate()

  const isAdmin = user?.role === 'OrganizationAdmin'
  const isManager = user?.role === 'SupportManager'

  async function handleLogout() {
    try { await authApi.logout() } catch { /* Clear local user state even when the API is unavailable. */ }
    clearAuth()
    navigate('/login')
  }

  return (
    <aside className="app-sidebar sd-style-1737e5f7">
      {/* Logo */}
      <div className="app-sidebar-brand sd-style-f24be1b7">
        <div className="sd-style-b87ca324">
          <div className="sd-style-283c4fc8">
            <img src="/favicon.svg" alt="" width="24" height="24" />
          </div>
          <span className="sd-style-47b0c38c">
            SignalDesk
          </span>
        </div>
      </div>

      {/* Nav */}
      <nav aria-label="Primary navigation" className="app-sidebar-nav sd-style-251d7ead">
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
      <div className="sd-style-6c564712">
        {user && (
          <div className="sd-style-0c88fe3a">
            <div className="sd-style-75ca16db">
              {user.fullName.split(' ').map(w => w[0]).join('').slice(0, 2).toUpperCase()}
            </div>
            <div className="sd-style-3922d326">
              <div className="sd-style-bab254ec">{user.fullName}</div>
              <div className="sd-style-903a6ad7">{user.role}</div>
            </div>
          </div>
        )}
        <button
          onClick={handleLogout}
         className="sd-style-109401f7 sidebar-signout">
          ↩ Sign out
        </button>
      </div>
    </aside>
  )
}

function SidebarSection({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="sd-style-3ffdc926">
      <p className="sd-style-8146b744">{label}</p>
      {children}
    </div>
  )
}

function SidebarLink({ to, icon, label }: NavItem) {
  return (
    <NavLink to={to} className={({ isActive }) => `sidebar-link${isActive ? ' active' : ''}`}>
      <span className="sd-style-b9bc9bb7">{icon}</span>
      {label}
    </NavLink>
  )
}
