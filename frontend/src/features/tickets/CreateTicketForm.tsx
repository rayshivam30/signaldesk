import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ticketsApi } from '@/api/tickets'
import { customersApi } from '@/api/customers'
import type { TicketPriority } from '@/types'
import { Button } from '@/components/ui/Button'
import { Input, TextArea, Select } from '@/components/ui/Input'
import { getApiError } from '@/utils/format'

interface CreateTicketFormProps {
  onSuccess: () => void
}

const PRIORITY_OPTIONS = [
  { value: 'Low', label: 'Low' },
  { value: 'Medium', label: 'Medium' },
  { value: 'High', label: 'High' },
  { value: 'Critical', label: 'Critical' },
]

export function CreateTicketForm({ onSuccess }: CreateTicketFormProps) {
  const [customerId, setCustomerId] = useState('')
  const [subject, setSubject]       = useState('')
  const [description, setDescription] = useState('')
  const [priority, setPriority]     = useState<TicketPriority>('Medium')
  const [error, setError]           = useState('')
  const [loading, setLoading]       = useState(false)

  const { data: customersData } = useQuery({
    queryKey: ['customers-dropdown'],
    queryFn: () => customersApi.list({ pageSize: 100 }),
  })

  const customerOptions = (customersData?.data?.data ?? []).map(c => ({
    value: c.id,
    label: `${c.name} (${c.email})`,
  }))

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault()
    if (!customerId) { setError('Please select a customer.'); return }
    setError('')
    setLoading(true)
    try {
      await ticketsApi.create({ customerId, subject, description, priority })
      onSuccess()
    } catch (err) {
      setError(getApiError(err))
    } finally {
      setLoading(false)
    }
  }

  return (
    <form onSubmit={handleSubmit} style={{ display: 'flex', flexDirection: 'column', gap: '1.1rem' }}>
      {error && (
        <div style={{
          padding: '9px 13px', borderRadius: 'var(--radius-sm)',
          background: 'rgba(248,113,113,0.1)', border: '1px solid rgba(248,113,113,0.25)',
          color: '#f87171', fontSize: '0.84rem',
        }}>{error}</div>
      )}

      <Select
        label="Customer"
        value={customerId}
        onChange={setCustomerId}
        options={customerOptions}
        placeholder="Select a customer…"
      />

      <Input id="ticket-subject" label="Subject" value={subject}
        onChange={(e) => setSubject(e.target.value)}
        placeholder="Brief description of the issue"
        required />

      <TextArea id="ticket-description" label="Description" value={description}
        onChange={(e) => setDescription(e.target.value)}
        placeholder="Provide full details…"
        rows={5} />

      <Select label="Priority" value={priority} onChange={(v) => setPriority(v as TicketPriority)}
        options={PRIORITY_OPTIONS} />

      <Button id="ticket-submit" type="submit" loading={loading} style={{ width: '100%' }}>
        Create Ticket
      </Button>
    </form>
  )
}
