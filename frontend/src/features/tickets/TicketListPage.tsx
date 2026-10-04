import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { ticketsApi } from '@/api/tickets'
import { usersApi } from '@/api/users'
import type { TicketStatus, TicketPriority, TicketDto } from '@/types'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { StatusBadge, PriorityBadge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import { Input, Select } from '@/components/ui/Input'
import { PageSpinner } from '@/components/ui/Spinner'
import { EmptyState, ErrorState } from '@/components/ui/EmptyState'
import { Modal } from '@/components/ui/Modal'
import { timeAgo } from '@/utils/format'
import { CreateTicketForm } from './CreateTicketForm'
import { useTicketRealtime } from '@/hooks/useTicketRealtime'
import { useAuthStore } from '@/stores/authStore'

const STATUS_OPTIONS = [
  { value: '', label: 'All Statuses' },
  { value: 'Open', label: 'Open' },
  { value: 'Assigned', label: 'Assigned' },
  { value: 'InProgress', label: 'In Progress' },
  { value: 'WaitingForCustomer', label: 'Waiting' },
  { value: 'Escalated', label: 'Escalated' },
  { value: 'Resolved', label: 'Resolved' },
  { value: 'Closed', label: 'Closed' },
]

const PRIORITY_OPTIONS = [
  { value: '', label: 'All Priorities' },
  { value: 'Low', label: 'Low' },
  { value: 'Medium', label: 'Medium' },
  { value: 'High', label: 'High' },
  { value: 'Urgent', label: 'Urgent' },
]

export function TicketListPage() {
  const { connectionState, onlineAgentCount } = useTicketRealtime()
  const canFilterByAgent = useAuthStore(state => state.user?.role !== 'SupportAgent')
  const [status, setStatus]       = useState<TicketStatus | ''>('')
  const [priority, setPriority]   = useState<TicketPriority | ''>('')
  const [agentId, setAgentId]     = useState('')
  const [page, setPage]           = useState(1)
  const [searchInput, setSearchInput] = useState('')
  const [searchTerm, setSearchTerm] = useState('')
  const [createOpen, setCreateOpen] = useState(false)

  const { data: usersData } = useQuery({ queryKey: ['org-users'], queryFn: usersApi.list, enabled: canFilterByAgent })
  const agentOptions = [
    { value: '', label: 'All Agents' },
    ...((usersData?.data?.data ?? [])
      .filter(u => u.status === 'Active' && u.role === 'SupportAgent')
      .map(u => ({ value: u.id, label: u.fullName }))),
  ]

  const { data, isLoading, isError, refetch } = useQuery({
    queryKey: ['tickets', status, priority, agentId, page, searchTerm],
    queryFn: () => {
      const filters = { page, pageSize: 20, status: status || undefined, priority: priority || undefined, assignedAgentId: agentId || undefined }
      return searchTerm ? ticketsApi.search(searchTerm, filters) : ticketsApi.list(filters)
    },
  })

  const result = data?.data
  const tickets = result?.data ?? []
  const totalPages = result?.pagination?.totalPages ?? 1

  function clearFilters() {
    setStatus(''); setPriority(''); setAgentId(''); setPage(1)
    setSearchInput(''); setSearchTerm('')
  }

  return (
    <AppLayout connectionState={connectionState} onlineAgentCount={onlineAgentCount}>
      <div className="sd-style-2fb15b9f">
        <PageHeader
          title="Ticket Queue"
          subtitle={result ? `${result.pagination.totalCount} total tickets` : undefined}
          action={
            <Button id="create-ticket-btn" onClick={() => setCreateOpen(true)} icon={<span>＋</span>}>
              New Ticket
            </Button>
          }
        />

        <form onSubmit={event => { event.preventDefault(); setPage(1); setSearchTerm(searchInput.trim()) }} className="sd-style-eca78e53">
          <Input aria-label="Search tickets" placeholder="Search subject, issue, customer…"
            value={searchInput} onChange={event => setSearchInput(event.target.value)} />
          <Button type="submit" variant="secondary" disabled={!searchInput.trim()}>Search</Button>
          {searchTerm && <Button type="button" variant="ghost" onClick={() => { setSearchTerm(''); setSearchInput(''); setPage(1) }}>Clear</Button>}
        </form>

        {/* Filters */}
        <div className="sd-style-923ac5dd">
          <div className="sd-style-54f91ac4">
            <Select label="Status" value={status} onChange={(v) => { setStatus(v as TicketStatus | ''); setPage(1) }}
              options={STATUS_OPTIONS} />
          </div>
          <div className="sd-style-54f91ac4">
            <Select label="Priority" value={priority} onChange={(v) => { setPriority(v as TicketPriority | ''); setPage(1) }}
              options={PRIORITY_OPTIONS} />
          </div>
          {canFilterByAgent && <div className="sd-style-2acaf3b5">
            <Select label="Assigned agent" value={agentId} onChange={(v) => { setAgentId(v); setPage(1) }}
              options={agentOptions} />
          </div>}
        </div>

        {/* Content */}
        {isLoading && <PageSpinner />}
        {isError && <ErrorState onRetry={refetch} message="Could not load tickets. Check that the backend is running." />}

        {!isLoading && !isError && tickets.length === 0 && (
          <EmptyState icon="🎫" title="No tickets found"
            description={searchTerm ? `No tickets match “${searchTerm}” and the current filters.` : 'No tickets match the current filters.'}
            action={<Button variant="secondary" size="sm" onClick={clearFilters}>Clear filters</Button>}
          />
        )}

        {!isLoading && !isError && tickets.length > 0 && (
          <div className="sd-style-187dce54">
            {/* Table header */}
            <div className="sd-style-95df96a7">
              <span>#</span>
              <span>Subject</span>
              <span>Status</span>
              <span>Priority</span>
              <span>Assigned To</span>
              <span>Created</span>
            </div>

            {tickets.map((ticket) => (
              <TicketRow key={ticket.id} ticket={ticket} />
            ))}

            {/* Pagination */}
            {totalPages > 1 && (
              <div className="sd-style-c31ea281">
                <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => setPage(p => p - 1)}>
                  ← Prev
                </Button>
                <span className="sd-style-e26e9344">
                  Page {page} of {totalPages}
                </span>
                <Button variant="secondary" size="sm" disabled={page >= totalPages} onClick={() => setPage(p => p + 1)}>
                  Next →
                </Button>
              </div>
            )}
          </div>
        )}
      </div>

      {/* Create Ticket Modal */}
      <Modal open={createOpen} onClose={() => setCreateOpen(false)} title="Create New Ticket">
        <CreateTicketForm onSuccess={() => { setCreateOpen(false); void refetch() }} />
      </Modal>
    </AppLayout>
  )
}

function TicketRow({ ticket }: { ticket: TicketDto }) {
  return (
    <Link
      to={`/tickets/${ticket.id}`}
      className="sd-style-e62a32cd hover-card">
      <span className="sd-style-9a8b79f7">
        #{ticket.ticketNumber}
      </span>

      <div className="sd-style-3922d326">
        <div className="sd-style-1d30c3d3">{ticket.subject}</div>
        <div className="sd-style-0b63f1bb">{ticket.customerName} · {ticket.customerEmail}</div>
      </div>

      <StatusBadge status={ticket.status} size="sm" />
      <PriorityBadge priority={ticket.priority} size="sm" />

      <div className="sd-style-60439724">
        {ticket.assignedAgentName ?? ticket.assignedTeamName ?? (
          <span className="sd-style-e0086d5c">Unassigned</span>
        )}
      </div>

      <div className="sd-style-bd69e921">
        {timeAgo(ticket.createdAt)}
      </div>
    </Link>
  )
}
