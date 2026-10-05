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
import { formatDateTime, formatDateTimeInZone, timeAgo, getApiError } from '@/utils/format'
import { AiPanel } from './AiPanel'
import { useAuthStore } from '@/stores/authStore'
import { useOrgStore } from '@/stores/orgStore'
import { useTicketRealtime } from '@/hooks/useTicketRealtime'
import { attachmentsApi } from '@/api/attachments'

export function TicketDetailPage() {
  const { id } = useParams<{ id: string }>()
  const navigate = useNavigate()
  const qc = useQueryClient()
  const { user } = useAuthStore()
  const { connectionState, typingAgent, setTyping, onlineAgentCount } = useTicketRealtime(id)

  const [replyBody, setReplyBody] = useState('')
  const [msgType, setMsgType] = useState<MessageType>('AgentReply')
  const [msgError, setMsgError] = useState('')
  const [conflictError, setConflictError] = useState(false)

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
  const attachmentsQuery = useQuery({
    queryKey: ['ticket-attachments', id],
    queryFn: () => attachmentsApi.list(id!),
    enabled: !!id,
  })

  // Helper: detect 409 Conflict (concurrent edit by another agent)
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const isConflict = (err: unknown) => (err as any)?.response?.status === 409

  const addMessage = useMutation({
    mutationFn: (data: { body: string; messageType: MessageType }) =>
      ticketsApi.addMessage(id!, data),
    onSuccess: () => {
      setReplyBody('')
      setMsgError('')
      setConflictError(false)
      void qc.invalidateQueries({ queryKey: ['ticket-messages', id] })
      void qc.invalidateQueries({ queryKey: ['ticket', id] })
    },
    onError: (err) => {
      if (isConflict(err)) { setConflictError(true); return }
      setMsgError(getApiError(err))
    },
  })

  const startWork = useMutation({
    mutationFn: () => ticketsApi.start(id!),
    onSuccess: () => {
      setConflictError(false)
      void qc.invalidateQueries({ queryKey: ['ticket', id] })
    },
    onError: (err) => { if (isConflict(err)) setConflictError(true) },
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
    <AppLayout connectionState={connectionState} onlineAgentCount={onlineAgentCount}>
      <div className="sd-style-16b72716">
        {/* Main Panel */}
        <div className="sd-style-e70369ad">
          {/* Header */}
          <div className="sd-style-345e4f7c">
            <div className="sd-style-72666213">
              <button onClick={() => navigate('/tickets')} className="sd-style-0abc4bc8">
                ←
              </button>
              <span className="sd-style-774a48a2">#{ticket.ticketNumber}</span>
              <StatusBadge status={ticket.status} />
              <PriorityBadge priority={ticket.priority} />
            </div>
            <h1 className="sd-style-d1d8f02b">
              {ticket.subject}
            </h1>
            <p className="sd-style-c767495b">
              {ticket.customerName} · {ticket.customerEmail} · {timeAgo(ticket.createdAt)}
            </p>
          </div>

          {/* Conflict banner */}
          {conflictError && (
            <div
              role="alert"
             className="ticket-conflict-banner">
              <span>⚠️ <strong>Conflict:</strong> Another agent updated this ticket. Your version is stale.</span>
              <button
                onClick={() => {
                  setConflictError(false)
                  void qc.invalidateQueries({ queryKey: ['ticket', id] })
                  void qc.invalidateQueries({ queryKey: ['ticket-messages', id] })
                }}
               className="ticket-conflict-reload">
                Reload ticket
              </button>
            </div>
          )}

          {/* Action bar */}
          <div className="sd-style-4cecbfe9">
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
          <div className="sd-style-711b9b42">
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
            <AttachmentsPanel ticketId={ticket.id} files={attachmentsQuery.data?.data ?? []}
              loading={attachmentsQuery.isLoading} onUploaded={() => { void qc.invalidateQueries({ queryKey: ['ticket-attachments', id] }) }} />
          </div>

          {/* Reply composer */}
          {canReply && (
            <div className="sd-style-3a26224d">
              <div className="sd-style-1e9ecf14">
                {[
                  { v: 'AgentReply' as MessageType, label: '💬 Reply to Customer' },
                  { v: 'InternalNote' as MessageType, label: '🔒 Internal Note' },
                ].map(({ v, label }) => (
                  <button key={v} onClick={() => setMsgType(v)} aria-pressed={msgType === v}
                    className={`sd-style-7f29acb9 message-mode${msgType === v ? ' active' : ''}`}>
                    {label}
                  </button>
                ))}
              </div>

              {msgError && <p className="sd-style-9829e994">{msgError}</p>}

              <TextArea
                id="reply-body"
                value={replyBody}
                onChange={(e) => { setReplyBody(e.target.value); setTyping(Boolean(e.target.value.trim())) }}
                placeholder={msgType === 'AgentReply' ? 'Type your reply to the customer…' : 'Add an internal note (not visible to customer)…'}
                rows={3}
              />
              {typingAgent && <p className="ticket-typing-indicator" aria-live="polite">{typingAgent} is typing…</p>}
              <div className="sd-style-879cf094">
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
        onSuccess={() => { setResolveOpen(false); setConflictError(false); void qc.invalidateQueries({ queryKey: ['ticket', id] }) }}
        onConflict={() => { setResolveOpen(false); setConflictError(true) }} />

      <EscalateModal open={escalateOpen} onClose={() => setEscalateOpen(false)} ticketId={id!}
        onSuccess={() => { setEscalateOpen(false); setConflictError(false); void qc.invalidateQueries({ queryKey: ['ticket', id] }) }}
        onConflict={() => { setEscalateOpen(false); setConflictError(true) }} />

      <ReopenModal open={reopenOpen} onClose={() => setReopenOpen(false)} ticketId={id!}
        onSuccess={() => { setReopenOpen(false); setConflictError(false); void qc.invalidateQueries({ queryKey: ['ticket', id] }) }}
        onConflict={() => { setReopenOpen(false); setConflictError(true) }} />

      <AssignModal open={assignOpen} onClose={() => setAssignOpen(false)} ticketId={id!}
        onSuccess={() => { setAssignOpen(false); setConflictError(false); void qc.invalidateQueries({ queryKey: ['ticket', id] }) }}
        onConflict={() => { setAssignOpen(false); setConflictError(true) }} />
    </AppLayout>
  )
}

function AttachmentsPanel({ ticketId, files, loading, onUploaded }: {
  ticketId: string
  files: Array<{ id: string; fileName: string; sizeBytes: number }>
  loading: boolean
  onUploaded: () => void
}) {
  const [error, setError] = useState('')
  const [uploading, setUploading] = useState(false)
  async function upload(file?: File) {
    if (!file) return
    setError('')
    setUploading(true)
    try { await attachmentsApi.upload(ticketId, file); onUploaded() }
    catch (err) { setError(getApiError(err)) }
    finally { setUploading(false) }
  }
  async function download(id: string, fileName: string) {
    setError('')
    try {
      const response = await attachmentsApi.download(ticketId, id)
      const url = URL.createObjectURL(response.data)
      const anchor = document.createElement('a')
      anchor.href = url
      anchor.download = fileName
      anchor.click()
      URL.revokeObjectURL(url)
    } catch (err) { setError(getApiError(err)) }
  }
  return (
    <section aria-labelledby="attachments-heading" className="ticket-attachments">
      <div className="ticket-attachments-header">
        <h2 id="attachments-heading">Attachments</h2>
        <label className="attachment-upload">
          {uploading ? 'Uploading…' : 'Add file'}
          <input type="file" aria-label="Upload attachment" accept=".pdf,.png,.jpg,.jpeg,.txt" disabled={uploading}
            onChange={event => { void upload(event.currentTarget.files?.[0]); event.currentTarget.value = '' }} />
        </label>
      </div>
      {error && <p role="alert" className="attachment-error">{error}</p>}
      {loading && <p className="attachment-muted">Loading attachments…</p>}
      {!loading && files.length === 0 && <p className="attachment-muted">No files attached yet.</p>}
      {files.length > 0 && <ul className="attachment-list">{files.map(file => (
        <li key={file.id}><span>{file.fileName} <small>{Math.max(1, Math.ceil(file.sizeBytes / 1024))} KB</small></span>
          <button type="button" onClick={() => { void download(file.id, file.fileName) }}>Download</button></li>
      ))}</ul>}
      <p className="attachment-muted">PDF, PNG, JPEG, or text · up to 10 MiB</p>
    </section>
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
    <div className={`sd-style-b6a095aa message-row${isAgent ? ' agent' : ''}`}>
      <div className="sd-style-015a5e7f">
        <Avatar name={senderName} size={26} />
        <span className="sd-style-d62f6019">{senderName}</span>
        {isFirst && <span className="sd-style-e778be56">Original request</span>}
        {isInternal && (
          <span className="sd-style-09d595d7">🔒 Internal</span>
        )}
        <span className="sd-style-5e9b512e">{formatDateTime(timestamp)}</span>
      </div>
      <div className={`sd-style-65c693c3 message-content${isInternal ? ' internal' : isAgent ? ' agent' : ' customer'}`}>
        {body}
      </div>
    </div>
  )
}

// ── Right sidebar ─────────────────────────────────────────────────────────────

function TicketSidebar({ ticket }: { ticket: TicketDto }) {
  const timezone = useOrgStore(state => state.timezone)
  return (
    <div className="sd-style-843617bb">
      {/* Details */}
      <Section title="Details">
        <DetailRow label="Customer" value={ticket.customerName} />
        <DetailRow label="Email" value={ticket.customerEmail} />
        <DetailRow label="Assigned Agent" value={ticket.assignedAgentName ?? '—'} />
        <DetailRow label="Assigned Team" value={ticket.assignedTeamName ?? '—'} />
        <DetailRow label="Created" value={formatDateTimeInZone(ticket.createdAt, timezone)} />
        {ticket.resolvedAt && <DetailRow label="Resolved" value={formatDateTimeInZone(ticket.resolvedAt, timezone)} />}
      </Section>

      {/* SLA */}
      {(ticket.firstResponseDeadline || ticket.resolutionDeadline) && (
        <Section title={`SLA (${timezone})`}>
          {ticket.firstResponseDeadline && (
            <SlaRow label="First Response" deadline={ticket.firstResponseDeadline} met={!!ticket.firstRespondedAt} timezone={timezone} />
          )}
          {ticket.resolutionDeadline && (
            <SlaRow label="Resolution" deadline={ticket.resolutionDeadline} met={!!ticket.resolvedAt} timezone={timezone} />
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
      <p className="sd-style-47c6283f">{title}</p>
      <div className="sd-style-14b4b58a">
        {children}
      </div>
    </div>
  )
}

function DetailRow({ label, value }: { label: string; value: string }) {
  return (
    <div className="sd-style-51dc5bea">
      <span className="sd-style-5cf8da51">{label}</span>
      <span className="sd-style-ea580ce1">{value}</span>
    </div>
  )
}

function SlaRow({ label, deadline, met, timezone }: { label: string; deadline: string; met: boolean; timezone: string }) {
  const [now, setNow] = useState(0)
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 30_000)
    return () => window.clearInterval(timer)
  }, [])
  const dl = new Date(deadline).getTime()
  const breached = !met && now !== 0 && dl < now
  const slaState = met ? 'met' : breached ? 'breached' : 'pending'

  return (
    <div className="sd-style-51dc5bea">
      <span className="sd-style-5872de20">{label}</span>
      <span data-sla-state={slaState} className="sd-style-eed0f8fb sla-status">
        {met ? '✓ Met' : breached ? '✗ Breached' : formatDateTimeInZone(deadline, timezone)}
      </span>
    </div>
  )
}

// ── Action Modals ─────────────────────────────────────────────────────────────

function ResolveModal({ open, onClose, ticketId, onSuccess, onConflict }: { open: boolean; onClose: () => void; ticketId: string; onSuccess: () => void; onConflict: () => void }) {
  const [category, setCategory] = useState('')
  const [notes, setNotes]       = useState('')
  const [error, setError]       = useState('')

  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const isConflict = (err: unknown) => (err as any)?.response?.status === 409

  const resolve = useMutation({
    mutationFn: () => ticketsApi.resolve(ticketId, { resolutionCategory: category, resolutionNotes: notes }),
    onSuccess,
    onError: (err) => { if (isConflict(err)) { onConflict(); return } setError(getApiError(err)) },
  })

  return (
    <Modal open={open} onClose={onClose} title="Resolve Ticket"
      footer={<>
        <Button variant="secondary" size="sm" onClick={onClose}>Cancel</Button>
        <Button variant="outline" size="sm" loading={resolve.isPending} onClick={() => resolve.mutate()}>Resolve</Button>
      </>}>
      <div className="sd-style-2c54f9d8">
        {error && <p className="sd-style-e29953df">{error}</p>}
        <Input id="resolve-category" label="Resolution Category" value={category}
          onChange={e => setCategory(e.target.value)} placeholder="e.g. Bug Fixed, User Error, Escalated" required />
        <TextArea id="resolve-notes" label="Resolution Notes" value={notes}
          onChange={e => setNotes(e.target.value)} placeholder="Describe the resolution…" rows={4} />
      </div>
    </Modal>
  )
}

function EscalateModal({ open, onClose, ticketId, onSuccess, onConflict }: { open: boolean; onClose: () => void; ticketId: string; onSuccess: () => void; onConflict: () => void }) {
  const [reason, setReason] = useState('')
  const [error, setError]   = useState('')

  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const isConflict = (err: unknown) => (err as any)?.response?.status === 409

  const escalate = useMutation({
    mutationFn: () => ticketsApi.escalate(ticketId, { reason }),
    onSuccess,
    onError: (err) => { if (isConflict(err)) { onConflict(); return } setError(getApiError(err)) },
  })

  return (
    <Modal open={open} onClose={onClose} title="Escalate Ticket"
      footer={<>
        <Button variant="secondary" size="sm" onClick={onClose}>Cancel</Button>
        <Button variant="danger" size="sm" loading={escalate.isPending} onClick={() => escalate.mutate()}>Escalate</Button>
      </>}>
      <div className="sd-style-2c54f9d8">
        {error && <p className="sd-style-e29953df">{error}</p>}
        <TextArea id="escalate-reason" label="Reason for Escalation" value={reason}
          onChange={e => setReason(e.target.value)} placeholder="Describe why this needs escalation…" rows={4} />
      </div>
    </Modal>
  )
}

function ReopenModal({ open, onClose, ticketId, onSuccess, onConflict }: { open: boolean; onClose: () => void; ticketId: string; onSuccess: () => void; onConflict: () => void }) {
  const [reason, setReason] = useState('')
  const [error, setError]   = useState('')

  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const isConflict = (err: unknown) => (err as any)?.response?.status === 409

  const reopen = useMutation({
    mutationFn: () => ticketsApi.reopen(ticketId, { reason }),
    onSuccess,
    onError: (err) => { if (isConflict(err)) { onConflict(); return } setError(getApiError(err)) },
  })

  return (
    <Modal open={open} onClose={onClose} title="Reopen Ticket"
      footer={<>
        <Button variant="secondary" size="sm" onClick={onClose}>Cancel</Button>
        <Button size="sm" loading={reopen.isPending} onClick={() => reopen.mutate()}>Reopen</Button>
      </>}>
      <div className="sd-style-2c54f9d8">
        {error && <p className="sd-style-e29953df">{error}</p>}
        <TextArea id="reopen-reason" label="Reason for Reopening" value={reason}
          onChange={e => setReason(e.target.value)} placeholder="Why is the customer reopening this ticket?" rows={3} />
      </div>
    </Modal>
  )
}

function AssignModal({ open, onClose, ticketId, onSuccess, onConflict }: { open: boolean; onClose: () => void; ticketId: string; onSuccess: () => void; onConflict: () => void }) {
  const [teamId, setTeamId]   = useState('')
  const [agentId, setAgentId] = useState('')
  const [error, setError]     = useState('')

  const { data: teamsData } = useQuery({ queryKey: ['teams'], queryFn: teamsApi.list, enabled: open })
  const { data: usersData, isLoading: usersLoading } = useQuery({ queryKey: ['org-users'], queryFn: usersApi.list, enabled: open })

  const teamOptions  = (teamsData?.data?.data ?? []).map(t => ({ value: t.id, label: t.name }))
  const agentOptions = (usersData?.data?.data ?? [])
    .filter(u => u.status === 'Active' && u.role === 'SupportAgent')
    .map(u => ({ value: u.id, label: `${u.fullName} (${u.role})` }))

  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const isConflict = (err: unknown) => (err as any)?.response?.status === 409

  const assign = useMutation({
    mutationFn: () => ticketsApi.assign(ticketId, {
      teamId: teamId || null,
      agentId: agentId || null,
    }),
    onSuccess,
    onError: (err) => { if (isConflict(err)) { onConflict(); return } setError(getApiError(err)) },
  })

  return (
    <Modal open={open} onClose={onClose} title="Assign Ticket"
      footer={<>
        <Button variant="secondary" size="sm" onClick={onClose}>Cancel</Button>
        <Button size="sm" loading={assign.isPending} disabled={assign.isPending || usersLoading || (!agentId && !teamId)} onClick={() => assign.mutate()}>Assign</Button>
      </>}>
      <div className="sd-style-2c54f9d8">
        {error && <p className="sd-style-e29953df">{error}</p>}
        <Select label="Assign to Agent" value={agentId} onChange={setAgentId}
          options={agentOptions} placeholder="— No agent —" />
        <Select label="Assign to Team" value={teamId} onChange={setTeamId}
          options={teamOptions} placeholder="— No team —" />
        <p className="sd-style-bd69e921">
          You can assign an agent, a team, or both.
        </p>
      </div>
    </Modal>
  )
}
