import { useRef, useState } from 'react'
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
  { value: 'Urgent', label: 'Urgent' },
]

export function CreateTicketForm({ onSuccess }: CreateTicketFormProps) {
  const [customerId, setCustomerId] = useState('')
  const [subject, setSubject]       = useState('')
  const [description, setDescription] = useState('')
  const [priority, setPriority]     = useState<TicketPriority>('Medium')
  const [error, setError]           = useState('')
  const [loading, setLoading]       = useState(false)
  const idempotencyKey = useRef(crypto.randomUUID())
  const rotateRequestKey = () => { idempotencyKey.current = crypto.randomUUID() }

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
      await ticketsApi.create({ customerId, subject, description, priority }, idempotencyKey.current)
      onSuccess()
    } catch (err) {
      setError(getApiError(err))
    } finally {
      setLoading(false)
    }
  }

  return (
    <form onSubmit={handleSubmit} className="sd-style-ae1f6892">
      {error && (
        <div className="sd-style-5922d3dd">{error}</div>
      )}

      <Select
        label="Customer"
        value={customerId}
        onChange={(value) => { setCustomerId(value); rotateRequestKey() }}
        options={customerOptions}
        placeholder="Select a customer…"
      />

      <Input id="ticket-subject" label="Subject" value={subject}
        onChange={(e) => { setSubject(e.target.value); rotateRequestKey() }}
        placeholder="Brief description of the issue"
        required />

      <TextArea id="ticket-description" label="Description" value={description}
        onChange={(e) => { setDescription(e.target.value); rotateRequestKey() }}
        placeholder="Provide full details…"
        rows={5} />

      <Select label="Priority" value={priority} onChange={(v) => { setPriority(v as TicketPriority); rotateRequestKey() }}
        options={PRIORITY_OPTIONS} />

      <Button id="ticket-submit" type="submit" loading={loading} className="sd-style-0466783d">
        Create Ticket
      </Button>
    </form>
  )
}
