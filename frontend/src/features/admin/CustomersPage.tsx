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

  const result     = data?.data
  const customers  = result?.data ?? []
  const totalPages = result?.pagination?.totalPages ?? 1

  return (
    <AppLayout>
      <div className="page-container">
        <PageHeader
          title="Customers"
          subtitle={result ? `${result.pagination.totalCount} customers` : undefined}
          action={
            <Button id="create-customer-btn" onClick={() => setCreateOpen(true)} icon={<span>＋</span>}>
              Add Customer
            </Button>
          }
        />

        <div className="search-bar-sm">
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
          <div className="list-container">
            <div className="customers-table-header">
              <span>Customer</span><span>Company</span><span>Tier</span><span>Joined</span>
            </div>

            {customers.map((c) => <CustomerRow key={c.id} customer={c} />)}

            {totalPages > 1 && (
              <div className="pagination">
                <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => setPage(p => p - 1)}>← Prev</Button>
                <span className="pagination-label">{page} / {totalPages}</span>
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
  return (
    <div className="customers-row hover-card">
      <div>
        <div className="customer-name">{customer.name}</div>
        <div className="customer-email">{customer.email}</div>
      </div>
      <div className="customer-company">{customer.company || '—'}</div>
      <Badge label={customer.tier} color={TIER_COLORS[customer.tier] ?? 'var(--text-muted)'} />
      <div className="text-muted-sm">{formatDate(customer.createdAt)}</div>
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
    <form onSubmit={(e) => { e.preventDefault(); create.mutate() }} className="form-stack">
      {error && <p role="alert" className="form-error">{error}</p>}
      <Input id="cust-name" label="Full Name" value={form.name} onChange={e => setForm(p => ({ ...p, name: e.target.value }))} required />
      <Input id="cust-email" label="Email" type="email" value={form.email} onChange={e => setForm(p => ({ ...p, email: e.target.value }))} required />
      <Input id="cust-company" label="Company" value={form.company} onChange={e => setForm(p => ({ ...p, company: e.target.value }))} />
      <Select label="Customer Tier" value={form.tier} onChange={v => setForm(p => ({ ...p, tier: v }))} options={TIER_OPTIONS} />
      <Button id="cust-submit" type="submit" loading={create.isPending} className="w-full">Add Customer</Button>
    </form>
  )
}
