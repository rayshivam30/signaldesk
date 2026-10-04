import { useState } from 'react'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { authApi } from '@/api/auth'
import { usersApi } from '@/api/users'
import type { UserDto } from '@/types'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { Button } from '@/components/ui/Button'
import { Input, Select } from '@/components/ui/Input'
import { Modal } from '@/components/ui/Modal'
import { Badge } from '@/components/ui/Badge'
import { Avatar } from '@/components/ui/Avatar'
import { PageSpinner } from '@/components/ui/Spinner'
import { EmptyState, ErrorState } from '@/components/ui/EmptyState'
import { getApiError } from '@/utils/format'
import { useAuthStore } from '@/stores/authStore'

const ROLE_OPTIONS = [
  { value: 'SupportAgent', label: 'Support Agent' },
  { value: 'SupportManager', label: 'Support Manager' },
  { value: 'OrganizationAdmin', label: 'Organization Admin' },
]

const ROLE_COLORS: Record<string, string> = {
  OrganizationAdmin: '#a78bfa',
  SupportManager: '#22d3ee',
  SupportAgent: 'var(--text-muted)',
}

export function UsersPage() {
  const { user: currentUser } = useAuthStore()
  const canCreateUsers = currentUser?.role === 'OrganizationAdmin'
  const qc = useQueryClient()
  const [createOpen, setCreateOpen] = useState(false)

  const { data, isLoading, isError, refetch } = useQuery({
    queryKey: ['org-users'],
    queryFn: usersApi.list,
  })

  const users: UserDto[] = data?.data?.data ?? []

  return (
    <AppLayout>
      <div style={{ padding: '2rem', maxWidth: 900, margin: '0 auto', width: '100%' }}>
        <PageHeader
          title="Organization Users"
          subtitle={users.length > 0 ? `${users.length} members` : 'Manage team members and their access levels'}
          action={canCreateUsers ? (
            <Button id="invite-user-btn" onClick={() => setCreateOpen(true)} icon={<span>＋</span>}>
              Add User
            </Button>
          ) : undefined}
        />

        {isLoading && <PageSpinner />}
        {isError && <ErrorState onRetry={refetch} message="Could not load users." />}

        {!isLoading && !isError && users.length === 0 && (
          <EmptyState icon="👥" title="No users yet"
            description="Add users to your organization using the button above."
            action={canCreateUsers ? <Button variant="secondary" size="sm" onClick={() => setCreateOpen(true)}>Add User</Button> : undefined}
          />
        )}

        {!isLoading && !isError && users.length > 0 && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.4rem' }}>
            {/* Header */}
            <div style={{
              display: 'grid', gridTemplateColumns: '1fr 160px 100px 80px',
              gap: '0.75rem', padding: '8px 16px',
              fontSize: '0.7rem', fontWeight: 700, letterSpacing: '0.05em',
              textTransform: 'uppercase', color: 'var(--text-muted)',
            }}>
              <span>User</span><span>Role</span><span>Status</span><span></span>
            </div>

            {users.map((u) => (
              <UserRow key={u.id} user={u} isSelf={u.id === currentUser?.id} />
            ))}
          </div>
        )}
      </div>

      {canCreateUsers && <Modal open={createOpen} onClose={() => setCreateOpen(false)} title="Add Organization User">
        <CreateUserForm onSuccess={() => {
          setCreateOpen(false)
          void qc.invalidateQueries({ queryKey: ['org-users'] })
        }} />
      </Modal>}
    </AppLayout>
  )
}

function UserRow({ user, isSelf }: { user: UserDto; isSelf: boolean }) {
  const [hovered, setHovered] = useState(false)

  return (
    <div
      onMouseEnter={() => setHovered(true)}
      onMouseLeave={() => setHovered(false)}
      style={{
        display: 'grid', gridTemplateColumns: '1fr 160px 100px 80px',
        gap: '0.75rem', alignItems: 'center', padding: '12px 16px',
        borderRadius: 'var(--radius-md)',
        background: hovered ? 'var(--bg-card-hover)' : 'var(--bg-card)',
        border: `1px solid ${isSelf ? 'var(--accent-glow)' : hovered ? 'var(--border-default)' : 'var(--border-subtle)'}`,
        transition: 'all var(--t-fast)',
        animation: 'fadeIn 0.2s ease both',
      }}
    >
      <div style={{ display: 'flex', alignItems: 'center', gap: '10px', minWidth: 0 }}>
        <Avatar name={user.fullName} size={32} />
        <div style={{ minWidth: 0 }}>
          <div style={{ fontSize: '0.88rem', fontWeight: 600, color: 'var(--text-primary)', display: 'flex', alignItems: 'center', gap: '6px' }}>
            {user.fullName}
            {isSelf && (
              <span style={{ fontSize: '0.65rem', color: 'var(--accent)', fontWeight: 700, padding: '1px 6px', borderRadius: 'var(--radius-full)', background: 'var(--accent-light)', border: '1px solid var(--accent-glow)' }}>you</span>
            )}
          </div>
          <div style={{ fontSize: '0.76rem', color: 'var(--text-muted)', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{user.email}</div>
        </div>
      </div>

      <Badge label={user.role} color={ROLE_COLORS[user.role] ?? 'var(--text-muted)'} />

      <span style={{
        fontSize: '0.72rem', fontWeight: 600,
        color: user.status === 'Active' ? 'var(--status-resolved-color)' : 'var(--text-muted)',
      }}>
        {user.status}
      </span>

      {/* placeholder for future actions */}
      <div />
    </div>
  )
}

function CreateUserForm({ onSuccess }: { onSuccess: () => void }) {
  const [form, setForm] = useState({ fullName: '', email: '', password: '', role: 'SupportAgent' })
  const [error, setError] = useState('')

  const create = useMutation({
    mutationFn: () => authApi.createUser(form),
    onSuccess,
    onError: (err) => setError(getApiError(err)),
  })

  return (
    <form onSubmit={(e) => { e.preventDefault(); create.mutate() }}
      style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      {error && <p style={{ color: '#f87171', fontSize: '0.84rem' }}>{error}</p>}
      <Input id="user-name" label="Full Name" value={form.fullName}
        onChange={e => setForm(p => ({ ...p, fullName: e.target.value }))} required />
      <Input id="user-email" label="Email" type="email" value={form.email}
        onChange={e => setForm(p => ({ ...p, email: e.target.value }))} required />
      <Input id="user-password" label="Temporary Password" type="password" value={form.password}
        onChange={e => setForm(p => ({ ...p, password: e.target.value }))}
        hint="Min 12 characters" required />
      <Select label="Role" value={form.role}
        onChange={v => setForm(p => ({ ...p, role: v }))} options={ROLE_OPTIONS} />
      <Button id="user-submit" type="submit" loading={create.isPending} style={{ width: '100%' }}>
        Create User
      </Button>
    </form>
  )
}
