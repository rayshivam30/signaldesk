import { useState } from 'react'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { customersApi } from '@/api/customers'
import type { CustomerDto } from '@/types'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { Button } from '@/components/ui/Button'
import { Input, Select } from '@/components/ui/Input'
import { Badge } from '@/components/ui/Badge'
import { Modal } from '@/components/ui/Modal'
import { PageSpinner } from '@/components/ui/Spinner'
import { EmptyState, ErrorState } from '@/components/ui/EmptyState'
import { formatDate, getApiError } from '@/utils/format'

const TIER_OPTIONS = [
  { value: 'Standard', label: 'Standard' },
  { value: 'Premium', label: 'Premium' },
  { value: 'Enterprise', label: 'Enterprise' },
]

const TIER_COLORS: Record<string, string> = {
  Enterprise: '#a78bfa',
  Premium: '#22d3ee',
  Standard: 'var(--text-muted)',
}

export function CustomersPage() {
  const qc = useQueryClient()
  const [search, setSearch]   = useState('')
  const [page, setPage]       = useState(1)
  const [createOpen, setCreateOpen] = useState(false)

  const { data, isLoading, isError, refetch } = useQuery({
    queryKey: ['customers', search, page],
    queryFn: () => customersApi.list({ page, pageSize: 20, email: search || undefined }),
  })

  const result   = data?.data
  const customers = result?.data ?? []
  const totalPages = result?.pagination?.totalPages ?? 1

  return (
    <AppLayout>
      <div style={{ padding: '2rem', maxWidth: 1000, margin: '0 auto', width: '100%' }}>
        <PageHeader
          title="Customers"
          subtitle={result ? `${result.pagination.totalCount} customers` : undefined}
          action={
            <Button id="create-customer-btn" onClick={() => setCreateOpen(true)} icon={<span>＋</span>}>
              Add Customer
            </Button>
          }
        />

        {/* Search */}
        <div style={{ maxWidth: 360, marginBottom: '1.5rem' }}>
          <Input id="customer-search" placeholder="Search by email…" value={search}
            onChange={(e) => { setSearch(e.target.value); setPage(1) }} />
        </div>

        {isLoading && <PageSpinner />}
        {isError && <ErrorState onRetry={refetch} />}

        {!isLoading && !isError && customers.length === 0 && (
          <EmptyState icon="🏢" title="No customers found"
            description="Add your first customer to start creating tickets."
            action={<Button variant="secondary" size="sm" onClick={() => setCreateOpen(true)}>Add Customer</Button>}
          />
        )}

        {!isLoading && !isError && customers.length > 0 && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.4rem' }}>
            {/* Header */}
            <div style={{
              display: 'grid', gridTemplateColumns: '1fr 200px 130px 120px',
              gap: '0.75rem', padding: '8px 16px',
              fontSize: '0.7rem', fontWeight: 700, letterSpacing: '0.05em',
              textTransform: 'uppercase', color: 'var(--text-muted)',
            }}>
              <span>Customer</span><span>Company</span><span>Tier</span><span>Joined</span>
            </div>

            {customers.map((c) => <CustomerRow key={c.id} customer={c} />)}

            {totalPages > 1 && (
              <div style={{ display: 'flex', justifyContent: 'center', gap: '0.5rem', marginTop: '1.25rem' }}>
                <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => setPage(p => p - 1)}>← Prev</Button>
                <span style={{ display: 'flex', alignItems: 'center', fontSize: '0.84rem', color: 'var(--text-secondary)', padding: '0 0.75rem' }}>
                  {page} / {totalPages}
                </span>
                <Button variant="secondary" size="sm" disabled={page >= totalPages} onClick={() => setPage(p => p + 1)}>Next →</Button>
              </div>
            )}
          </div>
        )}
      </div>

      <Modal open={createOpen} onClose={() => setCreateOpen(false)} title="Add Customer">
        <CreateCustomerForm onSuccess={() => {
          setCreateOpen(false)
          void qc.invalidateQueries({ queryKey: ['customers'] })
        }} />
      </Modal>
    </AppLayout>
  )
}

function CustomerRow({ customer }: { customer: CustomerDto }) {
  const [hovered, setHovered] = useState(false)
  return (
    <div
      onMouseEnter={() => setHovered(true)}
      onMouseLeave={() => setHovered(false)}
      style={{
        display: 'grid', gridTemplateColumns: '1fr 200px 130px 120px',
        gap: '0.75rem', alignItems: 'center', padding: '12px 16px',
        borderRadius: 'var(--radius-md)',
        background: hovered ? 'var(--bg-card-hover)' : 'var(--bg-card)',
        border: `1px solid ${hovered ? 'var(--border-default)' : 'var(--border-subtle)'}`,
        transition: 'all var(--t-fast)',
      }}
    >
      <div>
        <div style={{ fontSize: '0.88rem', fontWeight: 600, color: 'var(--text-primary)' }}>{customer.name}</div>
        <div style={{ fontSize: '0.76rem', color: 'var(--text-muted)', marginTop: '2px' }}>{customer.email}</div>
      </div>
      <div style={{ fontSize: '0.84rem', color: 'var(--text-secondary)' }}>{customer.company || '—'}</div>
      <Badge label={customer.tier} color={TIER_COLORS[customer.tier] ?? 'var(--text-muted)'} />
      <div style={{ fontSize: '0.78rem', color: 'var(--text-muted)' }}>{formatDate(customer.createdAt)}</div>
    </div>
  )
}

function CreateCustomerForm({ onSuccess }: { onSuccess: () => void }) {
  const [form, setForm] = useState({ name: '', email: '', company: '', tier: 'Standard' })
  const [error, setError] = useState('')

  const create = useMutation({
    mutationFn: () => customersApi.create(form),
    onSuccess,
    onError: (err) => setError(getApiError(err)),
  })

  return (
    <form onSubmit={(e) => { e.preventDefault(); create.mutate() }}
      style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      {error && <p style={{ color: '#f87171', fontSize: '0.84rem' }}>{error}</p>}
      <Input id="cust-name" label="Full Name" value={form.name} onChange={e => setForm(p => ({ ...p, name: e.target.value }))} required />
      <Input id="cust-email" label="Email" type="email" value={form.email} onChange={e => setForm(p => ({ ...p, email: e.target.value }))} required />
      <Input id="cust-company" label="Company" value={form.company} onChange={e => setForm(p => ({ ...p, company: e.target.value }))} />
      <Select label="Customer Tier" value={form.tier} onChange={v => setForm(p => ({ ...p, tier: v }))} options={TIER_OPTIONS} />
      <Button id="cust-submit" type="submit" loading={create.isPending} style={{ width: '100%' }}>Add Customer</Button>
    </form>
  )
}
