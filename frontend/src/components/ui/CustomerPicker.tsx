import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { customersApi } from '@/api/customers'
import { Input, Select } from './Input'
import { Button } from './Button'

export function CustomerPicker({
  value,
  onChange,
}: {
  value: string
  onChange: (id: string, email?: string) => void
}) {
  const [email, setEmail] = useState('')
  const [page, setPage] = useState(1)
  const query = useQuery({
    queryKey: ['customers', 'picker', email, page],
    queryFn: () => customersApi.list({ page, pageSize: 50, email: email.trim() || undefined }),
    staleTime: 0,
  })
  const result = query.data?.data
  const customers = result?.data ?? []
  return (
    <div className="picker">
      <Input
        label="Find customer by email"
        type="search"
        value={email}
        placeholder="Search all customers…"
        onChange={(e) => {
          setEmail(e.target.value)
          setPage(1)
          onChange('')
        }}
      />
      {query.isLoading ? (
        <p role="status">Loading customers…</p>
      ) : query.isError ? (
        <p role="alert">
          Customers unavailable.{' '}
          <Button type="button" variant="ghost" onClick={() => void query.refetch()}>
            Retry
          </Button>
        </p>
      ) : !customers.length ? (
        <p role="status">{email ? 'No matching customers.' : 'Add a customer before continuing.'}</p>
      ) : (
        <Select
          label="Customer"
          value={value}
          placeholder="Choose a customer"
          options={customers.map((c) => ({ value: c.id, label: c.name + ' · ' + c.email }))}
          onChange={(id) => onChange(id, customers.find((c) => c.id === id)?.email)}
        />
      )}
      {(result?.pagination?.totalPages ?? 1) > 1 && (
        <div className="pagination">
          <Button
            variant="secondary"
            type="button"
            disabled={page === 1}
            onClick={() => {
              setPage(page - 1)
              onChange('')
            }}
          >
            Previous
          </Button>
          Page {page}
          <Button
            variant="secondary"
            type="button"
            disabled={!result?.pagination.hasNextPage}
            onClick={() => {
              setPage(page + 1)
              onChange('')
            }}
          >
            Next
          </Button>
        </div>
      )}
    </div>
  )
}
