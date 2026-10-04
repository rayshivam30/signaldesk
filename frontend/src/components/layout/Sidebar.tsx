import { NavLink, useNavigate } from 'react-router-dom'
import { useAuthStore } from '@/stores/authStore'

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
]

const adminNav: NavItem[] = [
  { to: '/admin/users',     icon: '👥', label: 'Users' },
  { to: '/admin/customers', icon: '🏢', label: 'Customers' },
  { to: '/admin/teams',     icon: '🏷️',  label: 'Teams' },
  { to: '/admin/sla', icon: '⏱️', label: 'SLA policies' },
]

export function Sidebar() {
  const { user, clearAuth } = useAuthStore()
  const navigate = useNavigate()

  const isAdmin = user?.role === 'OrganizationAdmin'
  const isManager = user?.role === 'SupportManager'

  function handleLogout() {
    clearAuth()
    navigate('/login')
  }

  return (
    <aside style={{
      width: 'var(--sidebar-w)',
      minWidth: 'var(--sidebar-w)',
      height: '100vh',
      background: 'var(--bg-surface)',
      borderRight: '1px solid var(--border-subtle)',
      display: 'flex',
      flexDirection: 'column',
      padding: '0',
      position: 'sticky',
      top: 0,
      zIndex: 100,
    }}>
      {/* Logo */}
      <div style={{
        padding: '1.25rem 1.25rem 1rem',
        borderBottom: '1px solid var(--border-subtle)',
      }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: '10px' }}>
          <div style={{
            width: 32, height: 32,
            background: 'linear-gradient(135deg, var(--accent) 0%, #22d3ee 100%)',
            borderRadius: 'var(--radius-sm)',
            display: 'flex', alignItems: 'center', justifyContent: 'center',
            fontSize: '1rem', flexShrink: 0,
            boxShadow: '0 2px 12px var(--accent-glow)',
          }}>
            📡
          </div>
          <span style={{
            fontWeight: 800,
            fontSize: '1.05rem',
            background: 'linear-gradient(135deg, #a78bfa 0%, #22d3ee 100%)',
            WebkitBackgroundClip: 'text',
            WebkitTextFillColor: 'transparent',
            backgroundClip: 'text',
          }}>
            SignalDesk
          </span>
        </div>
      </div>

      {/* Nav */}
      <nav style={{ flex: 1, padding: '1rem 0.75rem', display: 'flex', flexDirection: 'column', gap: '2px' }}>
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
      <div style={{
        padding: '0.85rem 1rem',
        borderTop: '1px solid var(--border-subtle)',
        display: 'flex',
        flexDirection: 'column',
        gap: '0.5rem',
      }}>
        {user && (
          <div style={{ display: 'flex', alignItems: 'center', gap: '9px' }}>
            <div style={{
              width: 30, height: 30, borderRadius: '50%',
              background: 'var(--accent-light)',
              border: '1px solid var(--accent-glow)',
              display: 'flex', alignItems: 'center', justifyContent: 'center',
              fontSize: '0.7rem', fontWeight: 700, color: 'var(--accent)',
              flexShrink: 0,
            }}>
              {user.fullName.split(' ').map(w => w[0]).join('').slice(0, 2).toUpperCase()}
            </div>
            <div style={{ minWidth: 0 }}>
              <div style={{
                fontSize: '0.78rem', fontWeight: 600,
                color: 'var(--text-primary)',
                overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap',
              }}>{user.fullName}</div>
              <div style={{
                fontSize: '0.68rem', color: 'var(--text-muted)',
                overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap',
              }}>{user.role}</div>
            </div>
          </div>
        )}
        <button
          onClick={handleLogout}
          style={{
            width: '100%',
            padding: '6px 10px',
            fontSize: '0.78rem',
            fontFamily: 'inherit',
            fontWeight: 600,
            cursor: 'pointer',
            background: 'transparent',
            border: '1px solid var(--border-subtle)',
            borderRadius: 'var(--radius-sm)',
            color: 'var(--text-muted)',
            transition: 'all var(--t-fast)',
            textAlign: 'left',
          }}
          onMouseEnter={(e) => {
            e.currentTarget.style.borderColor = 'var(--status-escalated-color)'
            e.currentTarget.style.color = 'var(--status-escalated-color)'
          }}
          onMouseLeave={(e) => {
            e.currentTarget.style.borderColor = 'var(--border-subtle)'
            e.currentTarget.style.color = 'var(--text-muted)'
          }}
        >
          ↩ Sign out
        </button>
      </div>
    </aside>
  )
}

function SidebarSection({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div style={{ marginBottom: '1.25rem' }}>
      <p style={{
        fontSize: '0.65rem',
        fontWeight: 700,
        letterSpacing: '0.08em',
        textTransform: 'uppercase',
        color: 'var(--text-muted)',
        padding: '0 6px',
        marginBottom: '4px',
      }}>{label}</p>
      {children}
    </div>
  )
}

function SidebarLink({ to, icon, label }: NavItem) {
  return (
    <NavLink
      to={to}
      style={({ isActive }) => ({
        display: 'flex',
        alignItems: 'center',
        gap: '9px',
        padding: '7px 10px',
        borderRadius: 'var(--radius-sm)',
        fontSize: '0.85rem',
        fontWeight: isActive ? 700 : 500,
        color: isActive ? 'var(--text-primary)' : 'var(--text-secondary)',
        background: isActive ? 'var(--bg-card-hover)' : 'transparent',
        border: isActive ? '1px solid var(--border-subtle)' : '1px solid transparent',
        transition: 'all var(--t-fast)',
        textDecoration: 'none',
      })}
      onMouseEnter={(e) => {
        const el = e.currentTarget
        if (!el.classList.contains('active')) {
          el.style.background = 'var(--bg-card)'
          el.style.color = 'var(--text-primary)'
        }
      }}
      onMouseLeave={(e) => {
        const el = e.currentTarget
        if (!el.classList.contains('active')) {
          el.style.background = 'transparent'
          el.style.color = 'var(--text-secondary)'
        }
      }}
    >
      <span style={{ fontSize: '1rem', flexShrink: 0 }}>{icon}</span>
      {label}
    </NavLink>
  )
}
