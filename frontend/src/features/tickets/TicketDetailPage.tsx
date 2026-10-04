import { useEffect, useState } from 'react'
import { useParams, useNavigate } from 'react-router-dom'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { ticketsApi } from '@/api/tickets'
import { usersApi } from '@/api/users'
import { teamsApi } from '@/api/teams'
import type { TicketDto, MessageType } from '@/types'
import { AppLayout } from '@/components/layout/AppLayout'
import { StatusBadge, PriorityBadge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import { TextArea, Input, Select } from '@/components/ui/Input'
import { Avatar } from '@/components/ui/Avatar'
import { Modal } from '@/components/ui/Modal'
import { PageSpinner } from '@/components/ui/Spinner'
import { ErrorState } from '@/components/ui/EmptyState'
import { formatDateTime, timeAgo, getApiError } from '@/utils/format'
import { AiPanel } from './AiPanel'
import { useAuthStore } from '@/stores/authStore'
import { useTicketRealtime } from '@/hooks/useTicketRealtime'

export function TicketDetailPage() {
  const { id } = useParams<{ id: string }>()
  const navigate = useNavigate()
  const qc = useQueryClient()
  const { user } = useAuthStore()
  useTicketRealtime(id)

  const [replyBody, setReplyBody] = useState('')
  const [msgType, setMsgType] = useState<MessageType>('AgentReply')
  const [msgError, setMsgError] = useState('')

  const [resolveOpen, setResolveOpen] = useState(false)
  const [escalateOpen, setEscalateOpen] = useState(false)
  const [reopenOpen, setReopenOpen] = useState(false)
  const [assignOpen, setAssignOpen] = useState(false)

  const { data: ticketData, isLoading, isError, refetch } = useQuery({
    queryKey: ['ticket', id],
    queryFn: () => ticketsApi.getById(id!),
    enabled: !!id,
  })

  const { data: messagesData } = useQuery({
    queryKey: ['ticket-messages', id],
    queryFn: () => ticketsApi.getMessages(id!),
    enabled: !!id,
  })

  const ticket = ticketData?.data.data
  const messages = messagesData?.data.data ?? []

  const addMessage = useMutation({
    mutationFn: (data: { body: string; messageType: MessageType }) =>
      ticketsApi.addMessage(id!, data),
    onSuccess: () => {
      setReplyBody('')
      setMsgError('')
      void qc.invalidateQueries({ queryKey: ['ticket-messages', id] })
      void qc.invalidateQueries({ queryKey: ['ticket', id] })
    },
    onError: (err) => setMsgError(getApiError(err)),
  })

  const startWork = useMutation({
    mutationFn: () => ticketsApi.start(id!),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['ticket', id] }),
  })

  if (isLoading) return <AppLayout><PageSpinner /></AppLayout>
  if (isError || !ticket) return <AppLayout><ErrorState onRetry={refetch} /></AppLayout>

  const canStart = ticket.status === 'Open' || ticket.status === 'Assigned'
  const canReply = ticket.status !== 'Resolved' && ticket.status !== 'Closed'
  const canResolve = ticket.status === 'InProgress' || ticket.status === 'Escalated'
  const canEscalate = ticket.status === 'InProgress'
  const canReopen = ticket.status === 'Resolved'
  const isAdmin = user?.role === 'OrganizationAdmin' || user?.role === 'SupportManager'

  return (
    <AppLayout>
      <div style={{ display: 'flex', height: '100vh', overflow: 'hidden' }}>
        {/* Main Panel */}
        <div style={{ flex: 1, minWidth: 0, display: 'flex', flexDirection: 'column', overflow: 'hidden' }}>
          {/* Header */}
          <div style={{
            padding: '1.25rem 1.5rem',
            borderBottom: '1px solid var(--border-subtle)',
            background: 'var(--bg-surface)',
            flexShrink: 0,
          }}>
            <div style={{ display: 'flex', alignItems: 'center', gap: '0.75rem', marginBottom: '0.5rem' }}>
              <button onClick={() => navigate('/tickets')}
                style={{ background: 'none', border: 'none', cursor: 'pointer', color: 'var(--text-muted)', fontSize: '1rem', padding: '2px' }}>
                ←
              </button>
              <span style={{ fontSize: '0.78rem', color: 'var(--text-muted)', fontWeight: 600 }}>#{ticket.ticketNumber}</span>
              <StatusBadge status={ticket.status} />
              <PriorityBadge priority={ticket.priority} />
            </div>
            <h1 style={{ fontSize: '1.15rem', fontWeight: 700, color: 'var(--text-primary)', lineHeight: 1.3 }}>
              {ticket.subject}
            </h1>
            <p style={{ fontSize: '0.8rem', color: 'var(--text-muted)', marginTop: '4px' }}>
              {ticket.customerName} · {ticket.customerEmail} · {timeAgo(ticket.createdAt)}
            </p>
          </div>

          {/* Action bar */}
          <div style={{
            display: 'flex',
            gap: '0.5rem',
            padding: '0.75rem 1.5rem',
            borderBottom: '1px solid var(--border-subtle)',
            background: 'var(--bg-surface)',
            flexWrap: 'wrap',
            flexShrink: 0,
          }}>
            {canStart && (
              <Button id="btn-start" size="sm" variant="secondary" loading={startWork.isPending}
                onClick={() => startWork.mutate()}>
                ▶ Start Work
              </Button>
            )}
            {isAdmin && (
              <Button id="btn-assign" size="sm" variant="secondary" onClick={() => setAssignOpen(true)}>
                👤 Assign
              </Button>
            )}
            {canEscalate && isAdmin && (
              <Button id="btn-escalate" size="sm" variant="danger" onClick={() => setEscalateOpen(true)}>
                ⚡ Escalate
              </Button>
            )}
            {canResolve && (
              <Button id="btn-resolve" size="sm" variant="outline" onClick={() => setResolveOpen(true)}>
                ✓ Resolve
              </Button>
            )}
            {canReopen && (
              <Button id="btn-reopen" size="sm" variant="ghost" onClick={() => setReopenOpen(true)}>
                ↩ Reopen
              </Button>
            )}
          </div>

          {/* Conversation */}
          <div style={{ flex: 1, overflowY: 'auto', padding: '1.25rem 1.5rem', display: 'flex', flexDirection: 'column', gap: '1rem' }}>
            {/* Original description */}
            <MessageBubble
              type="CustomerMessage"
              senderName={ticket.customerName}
              body={ticket.description}
              timestamp={ticket.createdAt}
              isFirst
            />

            {messages.map((msg) => (
              <MessageBubble
                key={msg.id}
                type={msg.messageType}
                senderName={msg.senderType === 'Agent' ? (user?.fullName ?? 'Agent') : ticket.customerName}
                body={msg.body}
                timestamp={msg.createdAt}
              />
            ))}
          </div>

          {/* Reply composer */}
          {canReply && (
            <div style={{
              padding: '1rem 1.5rem',
              borderTop: '1px solid var(--border-subtle)',
              background: 'var(--bg-surface)',
              flexShrink: 0,
            }}>
              <div style={{ display: 'flex', gap: '0.75rem', marginBottom: '0.6rem' }}>
                {[
                  { v: 'AgentReply' as MessageType, label: '💬 Reply to Customer' },
                  { v: 'InternalNote' as MessageType, label: '🔒 Internal Note' },
                ].map(({ v, label }) => (
                  <button key={v} onClick={() => setMsgType(v)}
                    style={{
                      padding: '4px 12px', fontSize: '0.78rem', fontFamily: 'inherit', fontWeight: 600,
                      cursor: 'pointer', borderRadius: 'var(--radius-full)',
                      background: msgType === v ? 'var(--accent-light)' : 'transparent',
                      border: `1px solid ${msgType === v ? 'var(--accent)' : 'var(--border-subtle)'}`,
                      color: msgType === v ? 'var(--accent)' : 'var(--text-muted)',
                      transition: 'all var(--t-fast)',
                    }}>
                    {label}
                  </button>
                ))}
              </div>

              {msgError && <p style={{ fontSize: '0.78rem', color: '#f87171', marginBottom: '0.5rem' }}>{msgError}</p>}

              <TextArea
                id="reply-body"
                value={replyBody}
                onChange={(e) => setReplyBody(e.target.value)}
                placeholder={msgType === 'AgentReply' ? 'Type your reply to the customer…' : 'Add an internal note (not visible to customer)…'}
                rows={3}
              />
              <div style={{ display: 'flex', justifyContent: 'flex-end', marginTop: '0.6rem' }}>
                <Button id="send-reply"
                  loading={addMessage.isPending}
                  disabled={!replyBody.trim()}
                  onClick={() => addMessage.mutate({ body: replyBody, messageType: msgType })}>
                  {msgType === 'AgentReply' ? 'Send Reply' : 'Add Note'}
                </Button>
              </div>
            </div>
          )}
        </div>

        {/* Right sidebar — details + AI */}
        <TicketSidebar ticket={ticket} />
      </div>

      {/* Modals */}
      <ResolveModal open={resolveOpen} onClose={() => setResolveOpen(false)} ticketId={id!}
        onSuccess={() => { setResolveOpen(false); void qc.invalidateQueries({ queryKey: ['ticket', id] }) }} />

      <EscalateModal open={escalateOpen} onClose={() => setEscalateOpen(false)} ticketId={id!}
        onSuccess={() => { setEscalateOpen(false); void qc.invalidateQueries({ queryKey: ['ticket', id] }) }} />

      <ReopenModal open={reopenOpen} onClose={() => setReopenOpen(false)} ticketId={id!}
        onSuccess={() => { setReopenOpen(false); void qc.invalidateQueries({ queryKey: ['ticket', id] }) }} />

      <AssignModal open={assignOpen} onClose={() => setAssignOpen(false)} ticketId={id!}
        onSuccess={() => { setAssignOpen(false); void qc.invalidateQueries({ queryKey: ['ticket', id] }) }} />
    </AppLayout>
  )
}

// ── Message bubble ────────────────────────────────────────────────────────────

interface MsgProps {
  type: MessageType
  senderName: string
  body: string
  timestamp: string
  isFirst?: boolean
}

function MessageBubble({ type, senderName, body, timestamp, isFirst }: MsgProps) {
  const isInternal = type === 'InternalNote'
  const isAgent = type === 'AgentReply'

  return (
    <div style={{
      display: 'flex',
      flexDirection: 'column',
      gap: '6px',
      animation: 'fadeIn 0.2s ease both',
      paddingLeft: isAgent ? '2rem' : 0,
    }}>
      <div style={{ display: 'flex', alignItems: 'center', gap: '8px' }}>
        <Avatar name={senderName} size={26} />
        <span style={{ fontSize: '0.8rem', fontWeight: 600, color: 'var(--text-secondary)' }}>{senderName}</span>
        {isFirst && <span style={{ fontSize: '0.7rem', color: 'var(--text-muted)', fontStyle: 'italic' }}>Original request</span>}
        {isInternal && (
          <span style={{
            fontSize: '0.68rem', fontWeight: 700, padding: '1px 7px',
            borderRadius: 'var(--radius-full)',
            background: 'rgba(251,191,36,0.1)', border: '1px solid rgba(251,191,36,0.25)',
            color: '#fbbf24',
          }}>🔒 Internal</span>
        )}
        <span style={{ fontSize: '0.72rem', color: 'var(--text-muted)', marginLeft: 'auto' }}>{formatDateTime(timestamp)}</span>
      </div>
      <div style={{
        padding: '12px 14px',
        borderRadius: 'var(--radius-md)',
        background: isInternal
          ? 'rgba(251,191,36,0.05)'
          : isAgent
            ? 'var(--accent-light)'
            : 'var(--bg-card)',
        border: `1px solid ${isInternal ? 'rgba(251,191,36,0.15)' : isAgent ? 'var(--accent-glow)' : 'var(--border-subtle)'}`,
        fontSize: '0.875rem',
        color: 'var(--text-primary)',
        lineHeight: 1.7,
        whiteSpace: 'pre-wrap',
      }}>
        {body}
      </div>
    </div>
  )
}

// ── Right sidebar ─────────────────────────────────────────────────────────────

function TicketSidebar({ ticket }: { ticket: TicketDto }) {
  return (
    <div style={{
      width: 320,
      minWidth: 320,
      borderLeft: '1px solid var(--border-subtle)',
      background: 'var(--bg-surface)',
      overflowY: 'auto',
      padding: '1.25rem',
      display: 'flex',
      flexDirection: 'column',
      gap: '1.25rem',
    }}>
      {/* Details */}
      <Section title="Details">
        <DetailRow label="Customer" value={ticket.customerName} />
        <DetailRow label="Email" value={ticket.customerEmail} />
        <DetailRow label="Assigned Agent" value={ticket.assignedAgentName ?? '—'} />
        <DetailRow label="Assigned Team" value={ticket.assignedTeamName ?? '—'} />
        <DetailRow label="Created" value={formatDateTime(ticket.createdAt)} />
        {ticket.resolvedAt && <DetailRow label="Resolved" value={formatDateTime(ticket.resolvedAt)} />}
      </Section>

      {/* SLA */}
      {(ticket.firstResponseDeadline || ticket.resolutionDeadline) && (
        <Section title="SLA">
          {ticket.firstResponseDeadline && (
            <SlaRow label="First Response" deadline={ticket.firstResponseDeadline} met={!!ticket.firstRespondedAt} />
          )}
          {ticket.resolutionDeadline && (
            <SlaRow label="Resolution" deadline={ticket.resolutionDeadline} met={!!ticket.resolvedAt} />
          )}
        </Section>
      )}

      {/* AI Panel */}
      <AiPanel ticketId={ticket.id} />
    </div>
  )
}

function Section({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <div>
      <p style={{
        fontSize: '0.68rem', fontWeight: 700, letterSpacing: '0.08em',
        textTransform: 'uppercase', color: 'var(--text-muted)', marginBottom: '0.6rem',
      }}>{title}</p>
      <div style={{ display: 'flex', flexDirection: 'column', gap: '6px' }}>
        {children}
      </div>
    </div>
  )
}

function DetailRow({ label, value }: { label: string; value: string }) {
  return (
    <div style={{ display: 'flex', justifyContent: 'space-between', gap: '0.5rem', fontSize: '0.8rem' }}>
      <span style={{ color: 'var(--text-muted)', flexShrink: 0 }}>{label}</span>
      <span style={{ color: 'var(--text-secondary)', textAlign: 'right', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{value}</span>
    </div>
  )
}

function SlaRow({ label, deadline, met }: { label: string; deadline: string; met: boolean }) {
  const [now, setNow] = useState(0)
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 30_000)
    return () => window.clearInterval(timer)
  }, [])
  const dl = new Date(deadline).getTime()
  const breached = !met && now !== 0 && dl < now
  const color = met ? 'var(--status-resolved-color)' : breached ? 'var(--status-escalated-color)' : 'var(--status-waiting-color)'

  return (
    <div style={{ display: 'flex', justifyContent: 'space-between', gap: '0.5rem', fontSize: '0.8rem' }}>
      <span style={{ color: 'var(--text-muted)' }}>{label}</span>
      <span style={{ color, fontWeight: 600 }}>
        {met ? '✓ Met' : breached ? '✗ Breached' : timeAgo(deadline)}
      </span>
    </div>
  )
}

// ── Action Modals ─────────────────────────────────────────────────────────────

function ResolveModal({ open, onClose, ticketId, onSuccess }: { open: boolean; onClose: () => void; ticketId: string; onSuccess: () => void }) {
  const [category, setCategory] = useState('')
  const [notes, setNotes]       = useState('')
  const [error, setError]       = useState('')

  const resolve = useMutation({
    mutationFn: () => ticketsApi.resolve(ticketId, { resolutionCategory: category, resolutionNotes: notes }),
    onSuccess,
    onError: (err) => setError(getApiError(err)),
  })

  return (
    <Modal open={open} onClose={onClose} title="Resolve Ticket"
      footer={<>
        <Button variant="secondary" size="sm" onClick={onClose}>Cancel</Button>
        <Button variant="outline" size="sm" loading={resolve.isPending} onClick={() => resolve.mutate()}>Resolve</Button>
      </>}>
      <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
        {error && <p style={{ color: '#f87171', fontSize: '0.84rem' }}>{error}</p>}
        <Input id="resolve-category" label="Resolution Category" value={category}
          onChange={e => setCategory(e.target.value)} placeholder="e.g. Bug Fixed, User Error, Escalated" required />
        <TextArea id="resolve-notes" label="Resolution Notes" value={notes}
          onChange={e => setNotes(e.target.value)} placeholder="Describe the resolution…" rows={4} />
      </div>
    </Modal>
  )
}

function EscalateModal({ open, onClose, ticketId, onSuccess }: { open: boolean; onClose: () => void; ticketId: string; onSuccess: () => void }) {
  const [reason, setReason] = useState('')
  const [error, setError]   = useState('')

  const escalate = useMutation({
    mutationFn: () => ticketsApi.escalate(ticketId, { reason }),
    onSuccess,
    onError: (err) => setError(getApiError(err)),
  })

  return (
    <Modal open={open} onClose={onClose} title="Escalate Ticket"
      footer={<>
        <Button variant="secondary" size="sm" onClick={onClose}>Cancel</Button>
        <Button variant="danger" size="sm" loading={escalate.isPending} onClick={() => escalate.mutate()}>Escalate</Button>
      </>}>
      <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
        {error && <p style={{ color: '#f87171', fontSize: '0.84rem' }}>{error}</p>}
        <TextArea id="escalate-reason" label="Reason for Escalation" value={reason}
          onChange={e => setReason(e.target.value)} placeholder="Describe why this needs escalation…" rows={4} />
      </div>
    </Modal>
  )
}

function ReopenModal({ open, onClose, ticketId, onSuccess }: { open: boolean; onClose: () => void; ticketId: string; onSuccess: () => void }) {
  const [reason, setReason] = useState('')
  const [error, setError]   = useState('')

  const reopen = useMutation({
    mutationFn: () => ticketsApi.reopen(ticketId, { reason }),
    onSuccess,
    onError: (err) => setError(getApiError(err)),
  })

  return (
    <Modal open={open} onClose={onClose} title="Reopen Ticket"
      footer={<>
        <Button variant="secondary" size="sm" onClick={onClose}>Cancel</Button>
        <Button size="sm" loading={reopen.isPending} onClick={() => reopen.mutate()}>Reopen</Button>
      </>}>
      <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
        {error && <p style={{ color: '#f87171', fontSize: '0.84rem' }}>{error}</p>}
        <TextArea id="reopen-reason" label="Reason for Reopening" value={reason}
          onChange={e => setReason(e.target.value)} placeholder="Why is the customer reopening this ticket?" rows={3} />
      </div>
    </Modal>
  )
}

function AssignModal({ open, onClose, ticketId, onSuccess }: { open: boolean; onClose: () => void; ticketId: string; onSuccess: () => void }) {
  const [teamId, setTeamId]   = useState('')
  const [agentId, setAgentId] = useState('')
  const [error, setError]     = useState('')

  const { data: teamsData } = useQuery({ queryKey: ['teams'], queryFn: teamsApi.list, enabled: open })
  const { data: usersData, isLoading: usersLoading } = useQuery({ queryKey: ['org-users'], queryFn: usersApi.list, enabled: open })

  const teamOptions  = (teamsData?.data?.data ?? []).map(t => ({ value: t.id, label: t.name }))
  const agentOptions = (usersData?.data?.data ?? [])
    .filter(u => u.status === 'Active' && u.role === 'SupportAgent')
    .map(u => ({ value: u.id, label: `${u.fullName} (${u.role})` }))

  const assign = useMutation({
    mutationFn: () => ticketsApi.assign(ticketId, {
      teamId: teamId || null,
      agentId: agentId || null,
    }),
    onSuccess,
    onError: (err) => setError(getApiError(err)),
  })

  return (
    <Modal open={open} onClose={onClose} title="Assign Ticket"
      footer={<>
        <Button variant="secondary" size="sm" onClick={onClose}>Cancel</Button>
        <Button size="sm" loading={assign.isPending} disabled={assign.isPending || usersLoading || (!agentId && !teamId)} onClick={() => assign.mutate()}>Assign</Button>
      </>}>
      <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
        {error && <p style={{ color: '#f87171', fontSize: '0.84rem' }}>{error}</p>}
        <Select label="Assign to Agent" value={agentId} onChange={setAgentId}
          options={agentOptions} placeholder="— No agent —" />
        <Select label="Assign to Team" value={teamId} onChange={setTeamId}
          options={teamOptions} placeholder="— No team —" />
        <p style={{ fontSize: '0.76rem', color: 'var(--text-muted)' }}>
          You can assign an agent, a team, or both.
        </p>
      </div>
    </Modal>
  )
}
