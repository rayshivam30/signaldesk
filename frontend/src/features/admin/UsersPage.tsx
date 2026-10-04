import { useState } from 'react'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { authApi } from '@/api/auth'
import { customersApi } from '@/api/customers'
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
      <div className="sd-style-e78fdc50">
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
          <div className="sd-style-99791112">
            {/* Header */}
            <div className="sd-style-27e6e84b">
              <span>User</span><span>Role</span><span>Status</span>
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
  const queryClient = useQueryClient()
  const resendInvite = useMutation({ mutationFn: () => usersApi.resendInvite(user.id), onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['org-users'] }) })
  return (
    <div
     className={`sd-style-427bfcb6 user-row${isSelf ? ' user-row-self' : ''}`}>
      <div className="sd-style-f01088fb">
        <Avatar name={user.fullName} size={32} />
        <div className="sd-style-3922d326">
          <div className="sd-style-cd8cd659">
            {user.fullName}
            {isSelf && (
              <span className="sd-style-652d1629">you</span>
            )}
          </div>
          <div className="sd-style-dfbf9950">{user.email}</div>
        </div>
      </div>

      <Badge label={user.role} color={ROLE_COLORS[user.role] ?? 'var(--text-muted)'} />

      {user.status === 'Invited' && <Button size="sm" variant="secondary" loading={resendInvite.isPending} onClick={() => resendInvite.mutate()}>Resend invitation</Button>}

      <span className={`sd-style-bdf973ff user-status${user.status === 'Active' ? ' active' : ''}`}>
        {user.status}
      </span>

    </div>
  )
}

function CreateUserForm({ onSuccess }: { onSuccess: () => void }) {
  const [form, setForm] = useState({ fullName: '', email: '', role: 'SupportAgent', customerId: '' })
  const [error, setError] = useState('')
  const customerQuery = useQuery({ queryKey: ['customers', 'portal-user-select'], queryFn: () => customersApi.list({ page: 1, pageSize: 100 }) })
  const customerOptions = (customerQuery.data?.data.data ?? []).map(customer => ({ value: customer.id, label: `${customer.name} (${customer.email})` }))

  const create = useMutation({
    mutationFn: () => {
      const { customerId, ...details } = form
      return authApi.inviteUser({ ...details, ...(form.role === 'Customer' ? { customerId } : {}) })
    },
    onSuccess,
    onError: (err) => setError(getApiError(err)),
  })

  return (
    <form onSubmit={(e) => { e.preventDefault(); create.mutate() }} className="sd-style-2c54f9d8">
      {error && <p className="sd-style-e29953df">{error}</p>}
      <Input id="user-name" label="Full Name" value={form.fullName}
        onChange={e => setForm(p => ({ ...p, fullName: e.target.value }))} required />
      <Input id="user-email" label="Email" type="email" value={form.email}
        onChange={e => setForm(p => ({ ...p, email: e.target.value }))} required />
      <Select label="Role" value={form.role}
        onChange={v => setForm(p => ({ ...p, role: v }))} options={ROLE_OPTIONS} />
      {form.role === 'Customer' && <Select label="Linked customer" value={form.customerId}
        onChange={v => setForm(p => ({ ...p, customerId: v }))} options={[{ value: '', label: 'Choose a customer' }, ...customerOptions]} />}
      {form.role === 'Customer' && <p className="text-muted">The login email must match the selected customer. The invitation email contains a one-time password setup link.</p>}
      <Button id="user-submit" type="submit" loading={create.isPending} className="sd-style-0466783d">
        Send invitation
      </Button>
    </form>
  )
}
