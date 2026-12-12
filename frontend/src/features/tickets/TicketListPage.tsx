import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Bookmark,
  Download,
  ListFilter,
  Plus,
  Search,
  Trash2,
  Inbox,
  UserRound,
  UserRoundMinus,
  AlarmClock,
} from 'lucide-react'
import { ticketsApi } from '@/api/tickets'
import { usersApi } from '@/api/users'
import { teamsApi } from '@/api/teams'
import type { TicketDto, TicketStatus, TicketPriority } from '@/types'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { StatusBadge, PriorityBadge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import { Input, Select } from '@/components/ui/Input'
import { PageSpinner } from '@/components/ui/Spinner'
import { EmptyState, ErrorState } from '@/components/ui/EmptyState'
import { Modal } from '@/components/ui/Modal'
import { timeAgo, STATUS_LABELS, PRIORITY_LABELS } from '@/utils/format'
import { CreateTicketForm } from './CreateTicketForm'
import { useTicketRealtime } from '@/hooks/useTicketRealtime'
import { useAuthStore } from '@/stores/authStore'

const views = [
  ['all', 'All tickets', Inbox],
  ['mine', 'My tickets', UserRound],
  ['unassigned', 'Unassigned', UserRoundMinus],
  ['risk', 'SLA at risk', AlarmClock],
] as const
const initial = { view: 'all', status: '', priority: '', agent: '', team: '', date: '', search: '' }
type Filters = typeof initial
const options = (labels: Record<string, string>) =>
  Object.entries(labels).map(([value, label]) => ({ value, label }))

function readSaved(key: string): Filters[] {
  try {
    return JSON.parse(localStorage.getItem(key) || '[]')
  } catch {
    return []
  }
}

export function TicketListPage() {
  const { connectionState, onlineAgentCount } = useTicketRealtime()
  const { user } = useAuthStore()
  const manage = user?.role !== 'SupportAgent'
  const savedKey = 'sd:views:' + user?.organizationId + ':' + user?.id
  const [saved, setSaved] = useState(() => readSaved(savedKey))
  const [filter, setFilter] = useState(initial)
  const [page, setPage] = useState(1)
  const [search, setSearch] = useState('')
  const [advanced, setAdvanced] = useState(false)
  const [creating, setCreating] = useState(false)
  const [selected, setSelected] = useState<TicketDto[]>([])
  const [assignTo, setAssignTo] = useState('')
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState('')
  const qc = useQueryClient()
  const agents = useQuery({
    queryKey: ['org-users'],
    queryFn: usersApi.list,
    enabled: manage && (advanced || !!selected.length),
  })
  const agentOptions = (agents.data?.data.data ?? [])
    .filter((u) => u.status === 'Active' && u.role === 'SupportAgent')
    .map((u) => ({ value: u.id, label: u.fullName }))
  const teams = useQuery({ queryKey: ['teams'], queryFn: teamsApi.list, enabled: advanced })
  const params = {
    page,
    pageSize: 20,
    status: (filter.status as TicketStatus) || undefined,
    priority: (filter.priority as TicketPriority) || undefined,
    assignedAgentId: filter.view === 'mine' ? user?.id : filter.agent || undefined,
    view: filter.view,
    teamId: filter.team || undefined,
    since: filter.date ? new Date(filter.date + 'T00:00:00').toISOString() : undefined,
    search: filter.search || undefined,
  }
  const { data, isLoading, isError, refetch } = useQuery({
    queryKey: ['tickets', params],
    queryFn: () =>
      filter.search && !/^#?\d+$/.test(filter.search) && filter.view === 'all' && !filter.team && !filter.date
        ? ticketsApi.search(filter.search, params)
        : ticketsApi.list(params),
  })
  const result = data?.data
  const tickets = result?.data ?? []
  const pages = result?.pagination.totalPages ?? 1
  const savedIndex = saved.findIndex((item) => JSON.stringify(item) === JSON.stringify(filter))
  function update(change: Partial<Filters>) {
    setFilter({ ...filter, ...change })
    if (change.search !== undefined) setSearch(change.search)
    setPage(1)
    setSelected([])
    setNotice('')
  }
  function toggleSave() {
    const next = savedIndex >= 0 ? saved.filter((_, i) => i !== savedIndex) : [...saved, filter]
    setSaved(next)
    localStorage.setItem(savedKey, JSON.stringify(next))
  }
  async function bulk(action: 'start' | 'assign') {
    setBusy(true)
    const results = await Promise.allSettled(
      selected.map((t) =>
        action === 'start'
          ? ticketsApi.start(t.id, t.version)
          : ticketsApi.assign(t.id, { agentId: assignTo }, t.version),
      ),
    )
    const failed = selected.filter((_, i) => results[i].status === 'rejected')
    setNotice(
      failed.length
        ? 'Review failed tickets: ' + failed.map((t) => '#' + t.ticketNumber).join(', ')
        : selected.length + ' tickets updated.',
    )
    setSelected([])
    setBusy(false)
    void qc.invalidateQueries({ queryKey: ['tickets'] })
  }
  function download() {
    const url = URL.createObjectURL(
      new Blob([JSON.stringify(selected.length ? selected : tickets, null, 2)], { type: 'application/json' }),
    )
    const link = document.createElement('a')
    link.href = url
    link.download = 'signaldesk-tickets.json'
    link.click()
    URL.revokeObjectURL(url)
  }
  const filtered = !!(filter.status || filter.priority || filter.agent || filter.team || filter.date)
  return (
    <AppLayout connectionState={connectionState} onlineAgentCount={onlineAgentCount}>
      <div className="page-container queue">
        <PageHeader
          title="Ticket Queue"
          subtitle={result ? result.pagination.totalCount + ' tickets in this view' : undefined}
          action={
            <Button id="create-ticket-btn" icon={<Plus size={17} />} onClick={() => setCreating(true)}>
              New Ticket
            </Button>
          }
        />
        <div className="views">
          {views.map(([view, label, Icon]) => (
            <button
              key={view}
              aria-pressed={view === filter.view}
              onClick={() => update({ view, agent: '' })}
            >
              <Icon size={16} />
              {label}
            </button>
          ))}
        </div>
        <div className="queue-tools">
          <form
            onSubmit={(e) => {
              e.preventDefault()
              update({ search: search.trim() })
            }}
          >
            <button className="plain" aria-label="Run search">
              <Search size={17} />
            </button>
            <input
              aria-label="Search tickets"
              type="search"
              placeholder="Search tickets, customers or #ID"
              value={search}
              onChange={(e) => {
                setSearch(e.target.value)
                if (!e.target.value) update({ search: '' })
              }}
            />
          </form>
          <Button variant="secondary" aria-expanded={advanced} onClick={() => setAdvanced(!advanced)}>
            <ListFilter size={16} />
            Filters{filtered ? ' •' : ''}
          </Button>
          <Button
            variant="secondary"
            title={savedIndex < 0 ? 'Save current view' : 'Remove saved view'}
            aria-label={savedIndex < 0 ? 'Save current view' : 'Remove saved view'}
            onClick={toggleSave}
          >
            {savedIndex < 0 ? <Bookmark size={16} /> : <Trash2 size={16} />}
          </Button>
          <Button
            variant="secondary"
            title="Export selected tickets or current page"
            aria-label="Export tickets"
            onClick={download}
            disabled={!tickets.length}
          >
            <Download size={16} />
          </Button>
        </div>
        {advanced && (
          <div className="filters">
            <Select
              label="Status"
              value={filter.status}
              onChange={(status) => update({ status })}
              placeholder="All statuses"
              options={options(STATUS_LABELS)}
            />
            <Select
              label="Priority"
              value={filter.priority}
              onChange={(priority) => update({ priority })}
              placeholder="All priorities"
              options={options(PRIORITY_LABELS)}
            />
            {manage && filter.view !== 'mine' && filter.view !== 'unassigned' && (
              <Select
                label="Agent"
                value={filter.agent}
                onChange={(agent) => update({ agent })}
                placeholder="All agents"
                options={agentOptions}
              />
            )}
            <Select
              label="Team"
              value={filter.team}
              onChange={(team) => update({ team })}
              placeholder="All teams"
              options={(teams.data?.data.data ?? []).map((t) => ({ value: t.id, label: t.name }))}
            />
            <Input
              label="Created since"
              type="date"
              value={filter.date}
              onChange={(e) => update({ date: e.target.value })}
            />
          </div>
        )}
        {(!!saved.length || filtered || filter.search) && (
          <div className="inline-tools">
            {saved.map((s, i) => (
              <Button
                key={i}
                size="sm"
                variant="secondary"
                title={JSON.stringify(s)}
                onClick={() => {
                  update(s)
                  setAdvanced(true)
                }}
              >
                <Bookmark size={13} /> {s.search || s.status || s.priority || s.view} · {i + 1}
              </Button>
            ))}
            <Button size="sm" variant="ghost" onClick={() => update(initial)}>
              Reset filters
            </Button>
          </div>
        )}
        {selected.length > 0 && (
          <div className="inline-tools bulk">
            <strong>{selected.length} selected</strong>
            <Button
              size="sm"
              disabled={busy || selected.some((t) => !['Assigned', 'Open'].includes(t.status))}
              onClick={() => void bulk('start')}
            >
              Start work
            </Button>
            {manage && (
              <>
                <Select
                  value={assignTo}
                  onChange={setAssignTo}
                  placeholder="Select agent"
                  options={agentOptions}
                />
                <Button size="sm" disabled={busy || !assignTo} onClick={() => void bulk('assign')}>
                  Assign
                </Button>
              </>
            )}
            <Button variant="ghost" onClick={() => setSelected([])}>
              Clear
            </Button>
          </div>
        )}
        {notice && <p role="status">{notice}</p>}
        {isLoading && <PageSpinner />}
        {isError && <ErrorState onRetry={refetch} message="Could not load tickets." />}
        {result && !tickets.length && (
          <EmptyState
            icon="◎"
            title="No tickets found"
            description="There are no tickets in this view."
            action={
              <Button variant="secondary" onClick={() => update(initial)}>
                Clear filters
              </Button>
            }
          />
        )}
        {!!tickets.length && (
          <div className="queue-table">
            <div className="queue-head">
              <input
                type="checkbox"
                aria-label="Select all on this page"
                checked={tickets.every((t) => selected.some((x) => x.id === t.id))}
                onChange={(e) => setSelected(e.target.checked ? tickets : [])}
              />
              <span>Ticket</span>
              <span>Status</span>
              <span>Priority</span>
              <span>Assigned to</span>
              <span>Created</span>
            </div>
            {tickets.map((ticket) => {
              const checked = selected.some((x) => x.id === ticket.id)
              const owner = ticket.assignedAgentName ?? ticket.assignedTeamName
              return (
                <div key={ticket.id} className={'queue-row' + (checked ? ' selected' : '')}>
                  <input
                    aria-label={'Select ticket ' + ticket.ticketNumber}
                    type="checkbox"
                    checked={checked}
                    onChange={() =>
                      setSelected(
                        checked ? selected.filter((x) => x.id !== ticket.id) : [...selected, ticket],
                      )
                    }
                  />
                  <Link className="queue-item" to={'/tickets/' + ticket.id}>
                    <div className="subject">
                      <strong>{ticket.subject}</strong>
                      <small>
                        #{ticket.ticketNumber} · {ticket.customerName}
                      </small>
                    </div>
                    <StatusBadge status={ticket.status} size="sm" />
                    <PriorityBadge priority={ticket.priority} size="sm" />
                    <span className="owner">
                      {owner && <b className="initial">{owner[0]}</b>}
                      {owner || 'Unassigned'}
                    </span>
                    <time dateTime={ticket.createdAt}>{timeAgo(ticket.createdAt)}</time>
                  </Link>
                </div>
              )
            })}
            <div className="queue-foot">
              Page {page} of {pages}
              <Button
                size="sm"
                variant="secondary"
                disabled={page <= 1}
                onClick={() => {
                  setSelected([])
                  setPage(page - 1)
                }}
              >
                Previous
              </Button>
              <Button
                size="sm"
                variant="secondary"
                disabled={page >= pages}
                onClick={() => {
                  setSelected([])
                  setPage(page + 1)
                }}
              >
                Next
              </Button>
            </div>
          </div>
        )}
      </div>
      <Modal open={creating} onClose={() => setCreating(false)} title="Create New Ticket">
        <CreateTicketForm
          onSuccess={() => {
            setCreating(false)
            update(initial)
            void qc.invalidateQueries({ queryKey: ['tickets'] })
          }}
        />
      </Modal>
    </AppLayout>
  )
}
