import { useState } from 'react'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { apiClient } from '@/api/client'
import { authApi } from '@/api/auth'
import { CustomerPicker } from '@/components/ui/CustomerPicker'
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
  { value: 'Customer', label: 'Customer Portal' },
]

const ROLE_COLORS: Record<string, string> = {
  OrganizationAdmin: '#a78bfa',
  SupportManager: '#22d3ee',
  SupportAgent: 'var(--text-muted)',
  Customer: 'var(--status-assigned-color)',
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
      <div className="page-container">
        <PageHeader
          title="Organization Users"
          subtitle={
            users.length > 0 ? `${users.length} members` : 'Manage team members and their access levels'
          }
          action={
            canCreateUsers ? (
              <Button id="invite-user-btn" onClick={() => setCreateOpen(true)} icon={<span>＋</span>}>
                Add User
              </Button>
            ) : undefined
          }
        />

        {isLoading && <PageSpinner />}
        {isError && <ErrorState onRetry={refetch} message="Could not load users." />}

        {!isLoading && !isError && users.length === 0 && (
          <EmptyState
            icon="👥"
            title="No users yet"
            description="Add users to your organization using the button above."
            action={
              canCreateUsers ? (
                <Button variant="secondary" size="sm" onClick={() => setCreateOpen(true)}>
                  Add User
                </Button>
              ) : undefined
            }
          />
        )}

        {!isLoading && !isError && users.length > 0 && (
          <div className="list-container">
            <div className="users-table-header">
              <span>User</span>
              <span>Role</span>
              <span>Status</span>
              <span>Access</span>
            </div>
            {users.map((u) => (
              <UserRow key={u.id} user={u} isSelf={u.id === currentUser?.id} />
            ))}
          </div>
        )}
      </div>

      {canCreateUsers && (
        <Modal open={createOpen} onClose={() => setCreateOpen(false)} title="Add Organization User">
          <CreateUserForm
            onSuccess={() => {
              setCreateOpen(false)
              void qc.invalidateQueries({ queryKey: ['org-users'] })
            }}
          />
        </Modal>
      )}
    </AppLayout>
  )
}

function UserRow({ user, isSelf }: { user: UserDto; isSelf: boolean }) {
  const queryClient = useQueryClient()
  const admin = useAuthStore((state) => state.user?.role === 'OrganizationAdmin')
  const [open, setOpen] = useState(false)
  const [role, setRole] = useState<string>(user.role)
  const [active, setActive] = useState(user.status === 'Active')
  const save = useMutation({
    mutationFn: () => apiClient.patch('/organization/users/' + user.id + '/access', { role, active }),
    onSuccess: () => {
      setOpen(false)
      void queryClient.invalidateQueries({ queryKey: ['org-users'] })
    },
  })
  const resendInvite = useMutation({
    mutationFn: () => usersApi.resendInvite(user.id),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['org-users'] }),
  })

  return (
    <div className={`users-row hover-card user-row${isSelf ? ' user-row-self' : ''}`}>
      <div className="user-info">
        <Avatar name={user.fullName} size={32} />
        <div className="min-w-0">
          <div className="user-name">
            {user.fullName}
            {isSelf && <span className="badge-you">you</span>}
          </div>
          <div className="user-email">{user.email}</div>
        </div>
      </div>

      <Badge
        label={ROLE_OPTIONS.find((o) => o.value === user.role)?.label ?? user.role}
        color={ROLE_COLORS[user.role] ?? 'var(--text-muted)'}
      />

      <span className={user.status === 'Active' ? 'user-status active' : 'user-status'}>{user.status}</span>
      {admin &&
        !isSelf &&
        (user.status === 'Invited' ? (
          <Button
            size="sm"
            variant="secondary"
            loading={resendInvite.isPending}
            onClick={() => resendInvite.mutate()}
          >
            Resend invite
          </Button>
        ) : (
          <Button
            size="sm"
            variant="secondary"
            onClick={() => {
              setRole(user.role)
              setActive(user.status === 'Active')
              setOpen(true)
            }}
          >
            Manage
          </Button>
        ))}
      {open && (
        <Modal open={open} onClose={() => setOpen(false)} title={'Manage ' + user.fullName}>
          <div className="stack">
            {user.role !== 'Customer' && (
              <Select
                label="Role"
                value={role}
                options={ROLE_OPTIONS.filter((o) => o.value !== 'Customer')}
                onChange={setRole}
              />
            )}
            <label>
              <input type="checkbox" checked={active} onChange={(e) => setActive(e.target.checked)} /> Account
              enabled
            </label>
            <p>Saving revokes existing refresh sessions.</p>
            {save.isError && <p role="alert">{getApiError(save.error)}</p>}
            <Button loading={save.isPending} onClick={() => save.mutate()}>
              Save access
            </Button>
          </div>
        </Modal>
      )}
    </div>
  )
}

function CreateUserForm({ onSuccess }: { onSuccess: () => void }) {
  const [form, setForm] = useState({ fullName: '', email: '', role: 'SupportAgent', customerId: '' })
  const [error, setError] = useState('')
  const create = useMutation({
    mutationFn: () => {
      const { customerId, ...details } = form
      return authApi.inviteUser({ ...details, ...(form.role === 'Customer' ? { customerId } : {}) })
    },
    onSuccess,
    onError: (err) => setError(getApiError(err)),
  })

  return (
    <form
      onSubmit={(e) => {
        e.preventDefault()
        create.mutate()
      }}
      className="form-stack"
    >
      {error && (
        <p role="alert" className="form-error">
          {error}
        </p>
      )}
      <Input
        id="user-name"
        label="Full Name"
        value={form.fullName}
        onChange={(e) => setForm((p) => ({ ...p, fullName: e.target.value }))}
        required
      />
      <Input
        id="user-email"
        label="Email"
        type="email"
        value={form.email}
        onChange={(e) => setForm((p) => ({ ...p, email: e.target.value }))}
        required
      />
      <Select
        label="Role"
        value={form.role}
        onChange={(v) => setForm((p) => ({ ...p, role: v }))}
        options={ROLE_OPTIONS}
      />
      {form.role === 'Customer' && (
        <CustomerPicker
          value={form.customerId}
          onChange={(customerId, email) => setForm((p) => ({ ...p, customerId, email: email ?? p.email }))}
        />
      )}
      {form.role === 'Customer' && (
        <p className="field-hint">
          The login email must match the selected customer. The invitation email contains a one-time password
          setup link.
        </p>
      )}
      <Button id="user-submit" type="submit" loading={create.isPending} className="w-full">
        Send invitation
      </Button>
    </form>
  )
}
